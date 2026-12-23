using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BaroLan.Instalador;

internal enum Luz { Falta, Marcha, Listo, Fallo, Nada, Busca }

internal enum Orden { Elegir, Instalar, Jugar, Preguntar, Desinstalar, Dejar, Cerrar, ComoSeJuega, VerDetalles, Ocultar, Copiar, Reintentar }

/// <summary>En que anda la ventana. Con «Mirado», la pantalla la decide lo que dice el motor.</summary>
internal enum Fase { Buscando, Mirado, Trabajando, Quitando, Preguntando, Quitado, Fallado, Abriendo }

/// <summary>Todo lo que hace falta saber para decidir que se ensena.</summary>
internal sealed class Momento
{
    public Fase Fase = Fase.Mirado;
    public Situacion S = new();
    /// <summary>Marcas de la pared: los pasos que dara el motor.</summary>
    public int Marcas = 9;
    public Paso? Paso;
    /// <summary>Que se estaba haciendo: instalar, activar, reparar, actualizar, desinstalar, abrir (el juego), leer (el LEEME), revisar o seguir (la propia ventana).</summary>
    public string Verbo = "instalar";
    public Fallo? Fallo;
    public bool ConDetalles;
    /// <summary>Null, no se ha pedido; false, no se pudo.</summary>
    public bool? Copiado;
    /// <summary>El juego lo abrio esta ventana.</summary>
    public bool Jugamos;
    /// <summary>Se abrio y se cerro sin llegar a elegir idioma: sigue sin estrenar.</summary>
    public bool SinIdioma;
    /// <summary>Lo pedido, que espera a que se cierre el juego.</summary>
    public Orden? Pendiente;
    /// <summary>La carpeta que tarda en contestar.</summary>
    public string? Revisando;
    /// <summary>El agua que habia al empezar el trabajo: baja desde ahi, nunca sube.</summary>
    public double Partida = 1;
    /// <summary>Se pidio cerrar la ventana a mitad del trabajo.</summary>
    public bool CierraAlAcabar;
}

internal sealed class Accion
{
    public Accion(string texto, Orden orden)
    {
        Texto = texto;
        Orden = orden;
    }

    public string Texto { get; }
    public Orden Orden { get; }
}

internal enum Clase { Pasos, Nota, Aviso, Causa, Detalles, Par }

internal sealed class Bloque
{
    public Bloque(Clase clase, params string[] textos)
    {
        Clase = clase;
        Textos = textos;
    }

    public Clase Clase { get; }
    public string[] Textos { get; }
}

/// <summary>Lo que se ensena: solo datos. Los valores de la escena van de 0 a 1; null, como este.</summary>
internal sealed class Vista
{
    public string Titulo = "", Frase = "";
    /// <summary>Titulo con el cuerpo grande: hay poco mas que decir.</summary>
    public bool Grande;
    public string? Numero;
    public Bloque[] Cuerpo = Array.Empty<Bloque>();
    public Accion? Principal;
    /// <summary>En el sitio del boton, cuando lo que toca es esperar.</summary>
    public string? Espera;
    public Accion[] Discretos = Array.Empty<Accion>();
    public bool SinCarpeta, CarpetaMal, SinCambiar;
    /// <summary>Lo que se lee en la casilla vacia.</summary>
    public string Pide = "";
    /// <summary>Lo que esta pasando, abajo.</summary>
    public string? Ahora;
    public Luz Luz;
    public double? Agua, Puerta, Amigo;
    /// <summary>El dibujo, contado a quien no lo ve.</summary>
    public string Dibujo = "";
}

/// <summary>El unico sitio donde un estado se convierte en pantalla.</summary>
internal static class Vistas
{
    private const string Abrir = "abrir", Leer = "leer", Revisar = "revisar", Desinstalar = "desinstalar", Seguir = "seguir", Esperando = "Esperando a que se cierre…";
    private static readonly Accion BotonJugar = new("Jugar", Orden.Jugar), BotonCerrar = new("Cerrar", Orden.Cerrar), Quitar = new("Desinstalar", Orden.Preguntar),
        ComoSeJuega = new("Cómo se juega", Orden.ComoSeJuega), Reintentar = new("Reintentar", Orden.Reintentar);
    private static readonly Bloque ParaEncontrarla = new(Clase.Pasos, "Abre Steam.", "Clic derecho en Barotrauma > Administrar > Ver archivos locales.", "En esa ventana, clic en el hueco libre de la barra de arriba y Ctrl+C. Vuelve aquí y pulsa Ctrl+V.");
    private static readonly Bloque ParaJugar = new(Clase.Pasos,
        "La primera vez, el juego avisa de que el mod lleva código. Si te fías, pulsa «Entiendo los riesgos y quiero activar las modificaciones.»",
        "En el menú, entra en Multijugador > Partida\u00A0LAN\u00A0/\u00A0VPN.", "Crea tu partida o elige la de tu amigo.");

    public static Vista De(Momento m)
    {
        Vista v = m.Revisando is not null ? new Vista
        {
            Titulo = "Mirando esa carpeta", Frase = "Si está en otro equipo de la red, puede tardar.", Principal = new Accion("Elegir otra carpeta", Orden.Elegir), SinCambiar = true, Luz = Luz.Busca
        }
        : m.Fase switch
        {
            Fase.Buscando => new Vista { Titulo = "Buscando tu Barotrauma", Frase = "Un momento.", SinCarpeta = true, Ahora = "Mirando en las carpetas de Steam", Luz = Luz.Busca },
            Fase.Trabajando => Trabajando(m),
            Fase.Quitando => new Vista { Titulo = "Quitando el mod", Frase = m.CierraAlAcabar ? "La ventana se cierra sola al terminar." : "Un momento.", SinCarpeta = true },
            Fase.Preguntando => Preguntando(m),
            Fase.Quitado => new Vista
            {
                Titulo = "El mod ya no está", Frase = "Tu juego y tus campañas siguen igual.", Principal = BotonCerrar,
                Discretos = new[] { new Accion("Volver a instalarlo", Orden.Instalar) }, Agua = 1, Puerta = 0, Amigo = 0
            },
            Fase.Fallado => Fallado(m),
            Fase.Abriendo when m.S.Estado == Estado.NuncaAbierto => SinEstrenar("Barotrauma se está abriendo", "Si pregunta el idioma, elígelo y espera a llegar al menú.", "Esperando a que se abra…"),
            Fase.Abriendo => Junta(new Vista { Titulo = "Barotrauma se está abriendo", Frase = "Puedes cerrar esta ventana.", Principal = BotonCerrar }, m),
            _ => Mirado(m)
        };
        v.Grande = v.Grande || v.Cuerpo.Length == 0 && v.Numero is null;
        v.Dibujo = v.Luz switch
        {
            Luz.Busca => "Dibujo: con una linterna, buscas en la cámara a oscuras de un submarino.",
            Luz.Nada => "Dibujo: la cámara de entrada de un submarino, a oscuras y vacía.",
            Luz.Marcha => "Dibujo: tu amigo, con traje de buzo, espera en la cámara de entrada mientras baja el agua.",
            Luz.Listo => "Dibujo: la puerta está abierta y tu amigo, con traje de buzo, está a tu lado.",
            Luz.Fallo => "Dibujo: una luz roja en la cámara de entrada del submarino.",
            _ => "Dibujo: tu amigo, con traje de buzo, espera en la cámara de entrada de un submarino. Tú estás al otro lado de la puerta cerrada."
        };
        return v;
    }

    private static Vista Mirado(Momento m)
    {
        Situacion s = m.S;
        if (s.Estado == Estado.SinCarpeta)
        {
            return new Vista
            {
                Titulo = "¿Dónde está Barotrauma?", Frase = "No lo encontramos en este equipo. Dinos en qué carpeta está.", Cuerpo = new[] { ParaEncontrarla },
                Principal = new Accion("Elegir la carpeta", Orden.Elegir), SinCambiar = true, Pide = "Pega aquí la ruta: se comprueba sola", Luz = Luz.Nada
            };
        }
        if (s.Estado == Estado.NoEsElJuego)
        {
            return new Vista
            {
                Titulo = "Ahí no está Barotrauma", Frase = "La carpeta buena tiene dentro Barotrauma.exe.", Cuerpo = new[] { ParaEncontrarla },
                Principal = new Accion("Elegir otra carpeta", Orden.Elegir), SinCambiar = true, CarpetaMal = true, Pide = "Pega aquí la ruta: se comprueba sola", Luz = Luz.Nada
            };
        }
        if (s.JuegoAbierto)
        {
            if (s.Estado == Estado.NuncaAbierto) { return SinEstrenar("Llega al menú y cierra Barotrauma", "Si pregunta el idioma, elígelo. En cuanto se cierre, seguimos.", Esperando); }
            // Con el mod puesto no hay nada que cerrar: a jugar.
            if (m.Pendiente is null && (m.Jugamos || s.Estado is Estado.Instalado or Estado.VersionMasNueva))
            {
                return Junta(new Vista { Titulo = "Barotrauma está abierto", Frase = "Puedes cerrar esta ventana.", Principal = BotonCerrar, Discretos = s.Estado == Estado.Instalado ? new[] { Quitar, ComoSeJuega } : Array.Empty<Accion>() }, m);
            }
            return Abierto(m);
        }
        Bloque[] aviso = s.JuegoProbado || s.VersionJuego is null ? Array.Empty<Bloque>() : new[]
        {
            new Bloque(Clase.Aviso, s.JuegoViejo ? $"Tu juego es la {s.VersionJuego} y el mod necesita la {s.VersionProbada} o una más nueva. Actualízalo en Steam antes de jugar."
                : $"Tu juego es la {s.VersionJuego} y el mod se probó con la {s.VersionProbada}. "
                + (s.Estado == Estado.Instalado ? "Si no le sirve, el juego lo dirá." : "Puedes instalarlo: si no le sirve, el juego lo dirá."))
        };
        switch (s.Estado)
        {
            case Estado.NuncaAbierto:
                Vista nunca = m.SinIdioma ? SinEstrenar("Abre Barotrauma otra vez", "Faltó elegir el idioma. Ábrelo, elígelo y ciérralo cuando salga el menú.")
                    : SinEstrenar("Abre Barotrauma una vez", "Todavía no ha creado sus ajustes. Ábrelo, ciérralo y vuelve aquí.");
                nunca.Principal = new Accion("Abrir Barotrauma", Orden.Jugar);
                return nunca;
            case Estado.Instalado:
                return Junta(new Vista
                {
                    Titulo = "Listo para jugar", Frase = "Tus amigos también necesitan este mod y la misma versión del juego.", Cuerpo = new[] { ParaJugar }.Concat(aviso).ToArray(),
                    Principal = BotonJugar, Discretos = new[] { Quitar, ComoSeJuega }
                }, m);
            case Estado.Apagado:
                return Junta(new Vista { Titulo = "El mod está apagado", Frase = "Está instalado, pero el juego no lo tiene activado.", Principal = new Accion("Activar", Orden.Instalar), Discretos = new[] { Quitar } }, m);
            case Estado.Incompleto:
                return Junta(new Vista { Titulo = "Al mod le faltan archivos", Frase = "A veces los borra un antivirus. Al repararlo vuelven a su sitio.", Principal = new Accion("Reparar", Orden.Instalar), Discretos = new[] { Quitar } }, m);
            case Estado.VersionVieja:
                return Junta(new Vista
                {
                    Titulo = "Hay una versión nueva", Frase = $"Tienes la {s.VersionInstalada} y aquí viene la {s.VersionMod}. Tus campañas no se tocan.", Cuerpo = aviso, Grande = true,
                    Principal = new Accion("Actualizar", Orden.Instalar), Discretos = s.Activo ? new[] { new Accion("Jugar sin actualizar", Orden.Jugar), Quitar } : new[] { Quitar }
                }, m);
            case Estado.VersionMasNueva:
                // Apagada no la puede encender este instalador, que es mas viejo.
                return Junta(new Vista
                {
                    Titulo = "Ya tienes una más nueva", Principal = BotonJugar,
                    Frase = s.Activo ? $"Tienes la {s.VersionInstalada} y este instalador trae la {s.VersionMod}. No hay nada que hacer." : $"Tienes la {s.VersionInstalada}, pero está apagada. Actívala en el juego, en Modificaciones."
                }, m);
            default:
                return Junta(new Vista
                {
                    Titulo = "Falta instalar el mod", Frase = "Con él juegas con tus amigos por la red de casa o por una VPN.", Grande = aviso.Length == 0,
                    Cuerpo = new[] { new Bloque(Clase.Nota, "Solo añade una carpeta y la activa. No reemplaza ningún archivo del juego.") }.Concat(aviso).ToArray(),
                    Principal = new Accion("Instalar", Orden.Instalar)
                }, m);
        }
    }

    private static Vista Abierto(Momento m)
    {
        // El juego puede cerrarse horas despues: que se sepa que entonces se quita, y como arrepentirse.
        bool quita = m.Pendiente == Orden.Desinstalar;
        return Junta(new Vista
        {
            Titulo = "Cierra Barotrauma primero", Frase = "Guarda tu partida y ciérralo. En cuanto se cierre, " + (quita ? "quitamos el mod." : "seguimos."), Espera = Esperando,
            Discretos = quita ? new[] { new Accion("Mejor no", Orden.Dejar) } : Array.Empty<Accion>()
        }, m);
    }

    private static Vista SinEstrenar(string titulo, string frase, string? espera = null) => new() { Titulo = titulo, Frase = frase, Espera = espera, Agua = 1, Puerta = 0, Amigo = 0 };

    /// <summary>La escena de lo que hay puesto: seca y con los dos juntos si el mod sirve; si no, tanta agua como falta.</summary>
    private static Vista Junta(Vista v, Momento m)
    {
        bool sirve = m.S.Estado == Estado.Instalado || m.S is { Estado: Estado.VersionMasNueva, Activo: true };
        v.Luz = sirve ? Luz.Listo : Luz.Falta;
        v.Puerta = v.Amigo = sirve ? 1 : 0;
        v.Agua = sirve ? 0 : Nivel(m);
        return v;
    }

    /// <summary>El agua cuando el mod no sirve todavia.</summary>
    public static double Nivel(Momento m)
        => m.S.Estado switch { Estado.Apagado or Estado.VersionMasNueva => 1, Estado.VersionVieja => 2, Estado.Incompleto => 3, _ => m.Marcas } / (double)m.Marcas;

    private static Vista Preguntando(Momento m) => Junta(new Vista
    {
        Titulo = "¿Desinstalar el mod?", Principal = new Accion("Dejarlo puesto", Orden.Dejar), Discretos = new[] { new Accion("Desinstalar", Orden.Desinstalar) },
        Cuerpo = new[] { new Bloque(Clase.Par, "Se quita", "La opción «Partida\u00A0LAN\u00A0/\u00A0VPN»."), new Bloque(Clase.Par, "Se queda", "Tu juego, tus campañas y tus otros mods.") }
    }, m);

    private static Vista Trabajando(Momento m)
    {
        int hecho = m.Paso?.Hecho ?? 0;
        string que = m.Verbo switch { "activar" => "Activando", "reparar" => "Reparando", "actualizar" => "Actualizando", _ => "Instalando" };
        return new Vista
        {
            Titulo = que + " el mod", Numero = hecho.ToString(), Frase = $"de {m.Marcas} comprobados", SinCarpeta = true, Luz = Luz.Marcha, Puerta = 0, Amigo = 0,
            Agua = m.Partida * (1 - hecho / (double)m.Marcas), Ahora = m.CierraAlAcabar ? "La ventana se cierra sola al terminar" : Haciendo(m.Paso?.Que)
        };
    }

    /// <summary>El motor cuenta archivos; a la persona se le dice para que sirve cada uno.</summary>
    internal static string Haciendo(string? que)
    {
        if (que is null) { return "Preparando el mod"; }
        string nombre = Path.GetFileName(que).ToLowerInvariant();
        return nombre switch
        {
            Motor.Config => "Activando el mod",
            Paquete.Lista => "Comprobando el mod",
            "plugininfo.xml" => "Comprobando sus datos",
            "leeme.txt" => "Comprobando el LÉEME",
            "english.xml" => "Comprobando los textos en inglés",
            _ when nombre.EndsWith("spanish.xml", StringComparison.Ordinal) => "Comprobando los textos en español",
            _ when nombre.Contains("cliente") => "Comprobando la parte del menú",
            _ when nombre.Contains("servidor") => "Comprobando la parte de la partida",
            _ => "Comprobando lo demás"
        };
    }

    private static Vista Fallado(Momento m)
    {
        Fallo f = m.Fallo!;
        var v = new Vista { Luz = Luz.Fallo, Principal = Reintentar };
        bool conCausa = f.SinDeshacer.Count == 0;
        // Cuando no hay una causa que contar, lo util son los detalles: salen ya abiertos (la ventana los pide asi).
        string copiar = m.Copiado switch { true => "Copiados", false => "No se copió: repite", _ => "Copiar los detalles" };
        v.Discretos = m.ConDetalles ? new[] { new Accion(copiar, Orden.Copiar), new Accion("Ocultarlos", Orden.Ocultar) } : new[] { new Accion("Ver detalles", Orden.VerDetalles) };
        if (conCausa)
        {
            v.Titulo = m.Verbo switch { Abrir => "No se pudo abrir Barotrauma", Leer => "No se pudo abrir el LÉEME", Revisar => "No se pudo revisar el juego", Seguir => "Algo falló en esta ventana", _ => $"No se pudo {m.Verbo} el mod" };
            v.Frase = m.Verbo switch
            {
                Abrir => "Prueba a abrirlo desde Steam.", Leer => "Está en la carpeta del mod, dentro del juego.", Revisar => "No hemos cambiado nada.", Seguir => "Al reintentar, volvemos a mirar cómo está tu juego.",
                _ => "Tu juego quedó como estaba."
            };
        }
        else
        {
            v.Titulo = "Quedó a medias";
            v.Frase = f.SinDeshacer.Count == 1 ? "Un archivo no volvió a su sitio. Reintenta: suele bastar." : Cuantos(f.SinDeshacer.Count) + " archivos no volvieron a su sitio. Reintenta: suele bastar.";
        }
        var cuerpo = new List<Bloque>();
        if (conCausa && m.Verbo is not (Abrir or Leer)) { cuerpo.Add(new Bloque(Clase.Causa, Causa(f))); }
        if (m.ConDetalles) { cuerpo.Add(new Bloque(Clase.Detalles, Detalles(m))); }
        v.Cuerpo = cuerpo.ToArray();
        v.Grande = !m.ConDetalles;
        return v;
    }

    private static string Cuantos(int n) => n switch { 2 => "Dos", 3 => "Tres", 4 => "Cuatro", 5 => "Cinco", 6 => "Seis", 7 => "Siete", 8 => "Ocho", 9 => "Nueve", _ => n.ToString() };

    /// <summary>Que lo impidio y que hacer, en una frase.</summary>
    internal static string Causa(Fallo f) => f.Motivo switch
    {
        Motivo.OtraVentana => "Otra ventana de este instalador está trabajando en ese juego. Espera a que acabe y pulsa Reintentar.",
        Motivo.Enlace => "Parte de la carpeta del juego es un enlace a otro sitio, y ahí no tocamos nada. Quita el enlace y pulsa Reintentar, o hazlo a mano.",
        Motivo.NoEsElJuego => "En esa carpeta ya no está Barotrauma. Si lo moviste, pulsa Cambiar y elige la nueva.",
        Motivo.SinPermiso => "Windows no deja escribir en esa carpeta. Cierra esta ventana y ábrela con clic derecho > Ejecutar como administrador.",
        Motivo.ArchivoOcupado => "Otro programa está usando un archivo del mod. Suele ser el antivirus: espera a que termine de revisarlo y pulsa Reintentar.",
        Motivo.SinEspacio => "No queda espacio en el disco. Libera un poco y pulsa Reintentar.",
        Motivo.ConfigIlegible => "Los ajustes del juego no se pueden leer. Abre Barotrauma, ciérralo y pulsa Reintentar.",
        Motivo.PaqueteDanado => "Este instalador llegó dañado. Descárgalo otra vez.",
        Motivo.NoSePudoComprobar => "Al revisarlo, algo no quedó como debía. Pulsa Reintentar. Si se repite, copia estos detalles y mándaselos a quien te pasó este instalador.",
        _ => "No sabemos por qué. Pulsa Reintentar. Si se repite, copia estos detalles y mándaselos a quien te pasó este instalador."
    };

    /// <summary>Sin una causa conocida, los detalles se ensenan sin pedirlos.</summary>
    public static bool ConDetallesDeEntrada(Fallo f) => f.SinDeshacer.Count == 0 && f.Motivo is Motivo.Otro or Motivo.Enlace or Motivo.NoSePudoComprobar;

    internal static string Detalles(Momento m)
    {
        Fallo f = m.Fallo!;
        var lineas = new List<string>();
        if (m.Paso is not null) { lineas.Add($"Archivo {Math.Min(m.Paso.Hecho + 1, m.Paso.Total)} de {m.Paso.Total}, al {(m.Verbo == Desinstalar ? "quitarlo" : "copiarlo")}"); }
        // Dentro del juego basta con lo de dentro: la ruta entera ya se ve abajo, y puede llevar el nombre de la persona.
        if (f.Ruta is string r) { lineas.Add(m.S.Carpeta.Length > 0 && Disco.Dentro(r, m.S.Carpeta) && r.Length > m.S.Carpeta.Length + 1 ? r.Substring(m.S.Carpeta.Length).TrimStart('\\') : r); }
        // El 0x80131500 es «una excepcion cualquiera» y no ayuda a nadie.
        int codigo = f.InnerException is Fallo ? 0 : f.InnerException?.HResult ?? 0;
        lineas.Add(f.Message.Trim() + (codigo is 0 or unchecked((int)0x80131500) ? "" : $" (0x{codigo:X8})"));
        if (f.SinDeshacer.Count > 0)
        {
            lineas.Add("No volvieron a su sitio:");
            lineas.AddRange(f.SinDeshacer);
        }
        lineas.Add($"Instalador {Programa.Version}" + (m.S.VersionJuego is string v ? $" · Barotrauma {v}" : ""));
        return string.Join("\r\n", lineas);
    }
}
