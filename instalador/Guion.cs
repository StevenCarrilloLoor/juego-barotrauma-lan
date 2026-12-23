using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace BaroLan.Instalador;

/// <summary>
/// Que pasa al pulsar cada cosa. No sabe de dibujos: cambia el Momento y avisa. Todo corre en el hilo de la ventana salvo el motor, que va
/// en otro.
/// </summary>
internal sealed class Guion
{
    /// <summary>El motor acaba en milisegundos: cada paso suyo se ensena esto, en orden, para que se vea que ha hecho.</summary>
    private const int CadaPaso = 240;
    private const int EsperaAlJuego = 40000;
    /// <summary>Lo que tarda menos que esto no se cuenta: seria un parpadeo.</summary>
    private const int Paciencia = 400;

    private readonly Stopwatch abriendo = new();
    private Task? comprobacion;
    private int escritas;
    private bool mirando;
    /// <summary>Se volvio a la ventana mientras se miraba: hay que mirar otra vez, a fondo.</summary>
    private bool otraVez;

    public Momento M { get; set; } = new() { Fase = Fase.Buscando };
    /// <summary>Hay algo en marcha y los botones no cuentan.</summary>
    public bool Ocupado { get; private set; }
    /// <summary>El motor esta cambiando el juego: ni se cierra ni se interrumpe.</summary>
    public bool Escribiendo { get; private set; }

    public event Action? Cambio, Cierra;
    public Func<string?> Buscar { get; set; } = Motor.BuscarJuego;
    public Func<string?, Situacion> Mira { get; set; } = Motor.Mirar;
    public Func<string?> Elegir { get; set; } = () => null;
    public Action<string> AbrirTexto { get; set; } = AbrirConWindows;
    /// <summary>False si no se pudo copiar.</summary>
    public Func<string, bool> Copiar { get; set; } = _ => false;

    public async void Empezar(string? carpeta)
    {
        try { M.Marcas = Paquete.Leer().Orden.Count + 1; }
        catch (Fallo) { }
        Ocupado = true;
        Avisar();
        if (carpeta is null)
        {
            // Menos de esto seria un parpadeo.
            Task minimo = Task.Delay(700);
            try { carpeta = await Task.Run(Buscar); }
            catch (Exception) { carpeta = null; }
            await minimo;
        }
        if (await Mirar(carpeta)) { M.Fase = Fase.Mirado; }
        Ocupado = false;
        Avisar();
    }

    public async void Pulsar(Orden orden)
    {
        if (Ocupado) { return; }
        Situacion antes = M.S;
        // Se acaba de escribir otra carpeta y aun se esta mirando: lo pedido era para la de antes.
        if (comprobacion is { IsCompleted: false } t)
        {
            // Irse o elegir otra no esperan a una carpeta de red que no contesta.
            if (orden is Orden.Elegir or Orden.Cerrar) { await Task.WhenAny(t, Task.Delay(M.Revisando is null ? Paciencia : 0)); }
            else { await t; }
            if (!ReferenceEquals(antes, M.S) || Ocupado) { return; }
        }
        switch (orden)
        {
            case Orden.Cerrar:
                Cierra?.Invoke();
                return;
            case Orden.Elegir:
                DejarDeMirar();
                // Con el selector abierto los relojes siguen: sin esto, un latido haria lo pendiente en la carpeta que se esta dejando.
                Ocupado = true;
                string? elegida;
                try { elegida = Elegir(); }
                finally { Ocupado = false; }
                if (elegida is not null)
                {
                    Escribir(elegida, seguro: true);
                    return;
                }
                break;
            case Orden.ComoSeJuega:
                // En otro hilo: con el juego en una carpeta de red caida, Windows tarda en decir que no.
                try { await Task.Run(() => AbrirTexto(Path.Combine(antes.Carpeta, Motor.CarpetaMod, "LEEME.txt"))); }
                catch (Exception e)
                {
                    if (ReferenceEquals(antes, M.S) && M.Fase == Fase.Mirado && !Ocupado) { Falla(e, "leer"); }
                }
                break;
            case Orden.Copiar:
                M.Copiado = Copiar(Vistas.Detalles(M));
                break;
            case Orden.VerDetalles or Orden.Ocultar:
                M.ConDetalles = orden == Orden.VerDetalles;
                M.Copiado = null;
                break;
            case Orden.Preguntar:
                M.Fase = Fase.Preguntando;
                break;
            case Orden.Dejar:
                M.Pendiente = null;
                M.Fase = Fase.Mirado;
                break;
            case Orden.Reintentar when M.Verbo == "leer":
                M.Fase = Fase.Mirado;
                Avisar();
                Pulsar(Orden.ComoSeJuega);
                return;
            case Orden.Reintentar:
                await Hacer(M.Verbo switch { "desinstalar" => Orden.Desinstalar, "abrir" => Orden.Jugar, "instalar" or "activar" or "reparar" or "actualizar" => Orden.Instalar, _ => Orden.Dejar });
                break;
            default:
                await Hacer(orden);
                break;
        }
        Avisar();
    }

    /// <summary>Lo escrito, pegado o elegido. Sin «seguro» (a medio escribir), una carpeta que no vale no dice nada.</summary>
    public void Escribir(string carpeta, bool seguro) => comprobacion = Comprobar(carpeta, seguro);

    private async Task Comprobar(string carpeta, bool seguro)
    {
        int vez = ++escritas;
        bool deCero = M.Revisando is null;
        if (Ocupado || carpeta.Trim().Length == 0)
        {
            // Vaciarla no es elegir otra: vuelve a verse la que habia.
            M.Revisando = null;
            if (seguro || !deCero) { Avisar(); }
            return;
        }
        // Se va a otra carpeta: lo que esperaba a que se cerrase el juego era para la de antes.
        if (seguro) { M.Pendiente = null; }
        Task<Situacion> mira = Task.Run(() => Mira(carpeta));
        if (await Task.WhenAny(mira, Task.Delay(Paciencia)) != mira && vez == escritas && !Ocupado)
        {
            M.Pendiente = null;
            M.Revisando = carpeta;
            // Dicho que se esta mirando, hay que decir que se encontro.
            seguro = true;
            Avisar();
        }
        Situacion s;
        Exception? fallo = null;
        try { s = await mira; }
        catch (Exception e)
        {
            s = new Situacion { Carpeta = carpeta };
            fallo = e;
        }
        if (vez != escritas || Ocupado) { return; }
        M.Revisando = null;
        if (!seguro && (fallo is not null || s.Estado == Estado.NoEsElJuego))
        {
            if (!deCero) { Avisar(); }
            return;
        }
        M.Pendiente = null;
        M.S = s;
        M.Fase = Fase.Mirado;
        M.Jugamos = M.SinIdioma = false;
        if (fallo is not null) { Falla(fallo, "revisar"); }
        Avisar();
    }

    /// <summary>Lo que conteste la carpeta que se estaba mirando ya no cuenta. False si no habia ninguna.</summary>
    public bool DejarDeMirar()
    {
        bool habia = comprobacion is { IsCompleted: false };
        escritas++;
        comprobacion = null;
        M.Revisando = null;
        return habia;
    }

    /// <summary>Esc: deshace la pregunta o la espera. False si no habia nada que deshacer.</summary>
    public bool Volver()
    {
        if (Ocupado) { return false; }
        if (!DejarDeMirar())
        {
            if (M.Fase == Fase.Preguntando) { M.Fase = Fase.Mirado; }
            else if (M.Pendiente == Orden.Desinstalar) { M.Pendiente = null; }
            else { return false; }
        }
        Avisar();
        return true;
    }

    /// <summary>False: esta escribiendo en el juego. Se cierra sola al acabar.</summary>
    public bool PuedeCerrar()
    {
        if (!Escribiendo) { return true; }
        if (!M.CierraAlAcabar)
        {
            M.CierraAlAcabar = true;
            if (M.Fase != Fase.Trabajando) { M.Fase = Fase.Quitando; }
            Avisar();
        }
        return false;
    }

    /// <summary>Cada poco: el juego se pudo abrir, cerrar o acabar de crear sus ajustes. «A fondo», al volver a la ventana: mira tambien los archivos.</summary>
    public async void Latido(bool aFondo = false)
    {
        if (mirando)
        {
            otraVez |= aFondo;
            return;
        }
        if (Ocupado || M.Fase is not (Fase.Mirado or Fase.Preguntando or Fase.Abriendo) || M.S.Estado is Estado.SinCarpeta or Estado.NoEsElJuego) { return; }
        mirando = true;
        bool hay = false;
        try { hay = await Novedad(aFondo); }
        // Un archivo ocupado un momento, o que Steam esta cambiando, no es para asustar a nadie: se vuelve a mirar en el siguiente latido.
        catch (Exception) { }
        finally { mirando = false; }
        if (hay) { Avisar(); }
        if (otraVez)
        {
            otraVez = false;
            Latido(aFondo: true);
        }
    }

    private async Task<bool> Novedad(bool aFondo)
    {
        Situacion antes = M.S;
        bool abierto = await Task.Run(() => Motor.JuegoAbierto(antes.Carpeta));
        bool vence = M.Fase == Fase.Abriendo && (abierto || abriendo.ElapsedMilliseconds > EsperaAlJuego);
        if (abierto == antes.JuegoAbierto && antes.Estado != Estado.NuncaAbierto && !vence && !aFondo) { return false; }
        Situacion s = await Task.Run(() => Mira(antes.Carpeta));
        // Mientras tanto se pulso algo o se eligio otra carpeta.
        if (Ocupado || !ReferenceEquals(antes, M.S)) { return false; }
        M.S = s;
        if (vence)
        {
            M.Fase = Fase.Mirado;
            M.Jugamos = abierto;
        }
        if (!s.JuegoAbierto)
        {
            M.Jugamos = false;
            // Se abrio y se cerro, y sigue sin estrenar.
            M.SinIdioma |= antes.JuegoAbierto && s.Estado == Estado.NuncaAbierto;
            if (M.Pendiente is Orden orden) { await Hacer(orden); }
        }
        return vence || !ReferenceEquals(s, M.S) || M.Fase == Fase.Fallado || s.Estado != antes.Estado || s.JuegoAbierto != antes.JuegoAbierto;
    }

    /// <summary>
    /// Un fallo que nadie esperaba. False si ya se estaba contando otro: entonces lo que falla es la propia pantalla y hay que decirlo fuera.
    /// </summary>
    public bool Romper(Exception e)
    {
        // El motor va por su lado: al acabar se ensena como quedo.
        if (Escribiendo) { return true; }
        if (M is { Fase: Fase.Fallado, Verbo: "seguir" }) { return false; }
        DejarDeMirar();
        M.Pendiente = null;
        Ocupado = false;
        Falla(e, "seguir");
        Avisar();
        return true;
    }

    // ---- El trabajo ----

    private async Task Hacer(Orden orden)
    {
        Ocupado = true;
        try
        {
            M.Pendiente = null;
            string carpeta = M.S.Carpeta;
            if (!await Mirar(carpeta)) { return; }
            Estado e = M.S.Estado;
            M.Fase = Fase.Mirado;
            if (e is Estado.SinCarpeta or Estado.NoEsElJuego || orden == Orden.Dejar) { return; }
            if (orden == Orden.Jugar)
            {
                if (!M.S.JuegoAbierto) { await Jugar(); }
                return;
            }
            // Entre que se pinto el boton y se pulso, pudo cambiar todo: manda lo que hay ahora.
            if (orden == Orden.Instalar && e is Estado.Instalado or Estado.NuncaAbierto or Estado.VersionMasNueva) { return; }
            if (M.S.JuegoAbierto)
            {
                M.Pendiente = orden;
                return;
            }
            M.Paso = null;
            Escribiendo = true;
            if (orden == Orden.Instalar) { await Instalar(e); }
            else { await Desinstalar(); }
        }
        catch (Fallo f) when (f.Motivo == Motivo.JuegoAbierto)
        {
            // Se abrio justo entonces. El motor lo dejo todo como estaba.
            if (await Mirar(M.S.Carpeta))
            {
                M.Fase = Fase.Mirado;
                M.Pendiente = orden;
            }
        }
        catch (Exception e) { Falla(e, M.Verbo); }
        finally
        {
            Escribiendo = false;
            Ocupado = false;
            bool cierra = M.CierraAlAcabar && M.Fase != Fase.Fallado;
            M.CierraAlAcabar = false;
            if (cierra) { Cierra?.Invoke(); }
        }
    }

    private async Task Instalar(Estado desde)
    {
        M.Verbo = desde switch { Estado.Apagado => "activar", Estado.Incompleto => "reparar", Estado.VersionVieja => "actualizar", _ => "instalar" };
        M.Partida = Vistas.Nivel(M);
        M.Fase = Fase.Trabajando;
        Avisar();
        var pasos = new System.Collections.Concurrent.ConcurrentQueue<Paso>();
        string carpeta = M.S.Carpeta;
        Task obra = Task.Run(() => Motor.Instalar(carpeta, pasos.Enqueue));
        await Task.Delay(CadaPaso);
        while (!M.CierraAlAcabar && !(obra.IsCompleted && pasos.IsEmpty))
        {
            if (!pasos.TryDequeue(out Paso? p))
            {
                await Task.Delay(15);
                continue;
            }
            M.Paso = p;
            M.Marcas = p.Total;
            // El ultimo ya es «Listo»: baja el agua que quedaba y se abre la puerta.
            if (p.Hecho == p.Total) { break; }
            Avisar();
            await Task.Delay(CadaPaso);
        }
        await obra;
        if (await Mirar(carpeta)) { M.Fase = Fase.Mirado; }
    }

    private async Task Desinstalar()
    {
        M.Verbo = "desinstalar";
        string carpeta = M.S.Carpeta;
        Paso? ultimo = null;
        Task obra = Task.Run(() => Motor.Desinstalar(carpeta, p => ultimo = p));
        if (await Task.WhenAny(obra, Task.Delay(Paciencia)) != obra)
        {
            M.Fase = Fase.Quitando;
            Avisar();
        }
        try { await obra; }
        finally { M.Paso = ultimo; }
        if (await Mirar(carpeta)) { M.Fase = Fase.Quitado; }
    }

    private async Task Jugar()
    {
        M.Verbo = "abrir";
        string carpeta = M.S.Carpeta;
        await Task.Run(() => Motor.Jugar(carpeta));
        abriendo.Restart();
        M.Fase = Fase.Abriendo;
    }

    /// <summary>Pone en M.S lo que hay. False si no se pudo mirar: la pantalla ya es la del fallo.</summary>
    private async Task<bool> Mirar(string? carpeta)
    {
        try
        {
            M.S = await Task.Run(() => Mira(carpeta));
            return true;
        }
        catch (Exception e)
        {
            if (M.S.Carpeta.Length == 0) { M.S = new Situacion { Carpeta = carpeta ?? "" }; }
            Falla(e, "revisar");
            return false;
        }
    }

    private void Falla(Exception e, string verbo)
    {
        M.Fallo = Disco.ComoFallo(e, M.S.Carpeta);
        // El ultimo paso solo viene a cuento si lo que fallo era cambiar el juego.
        if (verbo is "revisar" or "abrir" or "leer" or "seguir") { M.Paso = null; }
        M.Verbo = verbo;
        M.ConDetalles = Vistas.ConDetallesDeEntrada(M.Fallo);
        M.Copiado = null;
        M.Fase = Fase.Fallado;
    }

    private void Avisar() => Cambio?.Invoke();

    private static void AbrirConWindows(string ruta)
    {
        if (!File.Exists(ruta)) { throw new FileNotFoundException("No está el archivo.", ruta); }
        try { Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true })?.Dispose(); }
        // Un equipo sin programa elegido para los .txt.
        catch (System.ComponentModel.Win32Exception) { Process.Start("notepad.exe", "\"" + ruta + "\"")?.Dispose(); }
    }
}
