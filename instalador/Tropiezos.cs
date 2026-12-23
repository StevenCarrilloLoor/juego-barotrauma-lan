using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace BaroLan.Instalador;

/// <summary>Lo que ya fallo una vez, provocado otra vez. Empieza y acaba con el mod quitado.</summary>
internal sealed partial class Recorrido
{
    private const int Intro = 13, Esc = 27;

    private async Task Tropiezos()
    {
        await OtraCarpetaMientrasEspera();
        await Arrepentirse();
        await Leeme();
        await CarpetaLenta();
        await Inesperado();
        await Reparaciones();
        Dibujo();

        Pulsar("Desinstalar");
        await Ensena("pregunta", "¿Desinstalar el mod?", "Dejarlo puesto");
        Pulsar("Desinstalar");
        await Quitado();
    }

    /// <summary>El juego se cierra con el selector de carpetas abierto: lo que esperaba era para la carpeta que se esta dejando.</summary>
    private async Task OtraCarpetaMientrasEspera()
    {
        string otro = Path.Combine(taller, @"Otro\Barotrauma");
        Fingir(otro);
        File.WriteAllBytes(Path.Combine(otro, Motor.Config), ajustes);
        v.Guion.Elegir = () =>
        {
            File.Delete(testigo);
            Correr(3500);
            return otro;
        };
        await ElJuego(() => Pulsar("Cambiar"), () =>
        {
            Pulsar("Volver a instalarlo");
            return Task.CompletedTask;
        });
        await Ensena("con el selector abierto no instala en la carpeta que se deja", "Falta instalar el mod", "Instalar");
        Ver("   y se queda en la elegida", v.Guion.M.S.Carpeta == otro && !Directory.Exists(mod) && !Directory.Exists(Path.Combine(otro, Motor.CarpetaMod)));
        v.Pegar(juego);
        await Hasta(() => v.Guion.M.S.Carpeta == juego, 3000);
        Pulsar("Instalar");
        await Listo("instala en la de siempre");
    }

    private async Task Arrepentirse()
    {
        await ElJuego(() =>
        {
            Ver("   dice que lo que espera es quitarlo", v.Maqueta!.Vista.Frase.EndsWith("quitamos el mod.", StringComparison.Ordinal));
            Pulsar("Mejor no");
            Ver("   «Mejor no» lo olvida", v.Maqueta.Vista.Titulo == "Barotrauma está abierto");
        }, async () =>
        {
            await Ensena("con el juego abierto y el mod puesto", "Barotrauma está abierto", "Cerrar");
            Pulsar("Desinstalar");
            await Ensena("   se puede pedir quitarlo", "¿Desinstalar el mod?", "Dejarlo puesto");
            Pulsar("Desinstalar");
        });
        await Listo("al cerrarse el juego, el mod sigue");
    }

    private async Task Leeme()
    {
        int veces = 0, ventana = Environment.CurrentManagedThreadId;
        v.Guion.AbrirTexto = _ => veces += Environment.CurrentManagedThreadId == ventana ? 100 : 1;
        Pulsar("Cómo se juega");
        Pulsar("Cómo se juega", yaEsperado: true);
        await Task.Delay(200);
        Ver("un doble clic en «Cómo se juega» lo abre una vez, y sin parar la ventana", veces == 1);
        v.Guion.AbrirTexto = _ => throw new FileNotFoundException("No está el archivo.");
        Pulsar("Cómo se juega");
        await Ensena("sin el LEEME, lo dice", "No se pudo abrir el LÉEME", "Reintentar");
        Ver("   y los detalles no hablan de la instalacion de antes", !Vistas.Detalles(v.Guion.M).StartsWith("Archivo", StringComparison.Ordinal));
        v.Guion.AbrirTexto = _ => { };
        Pulsar("Reintentar");
        await Listo("al reintentar, vuelve");
        Ver("al elegir carpeta no se pregunta por una de red", Carpetas.DeRed(@"\\192.0.2.10\Juegos\Barotrauma") && !Carpetas.DeRed(juego));
    }

    private async Task CarpetaLenta()
    {
        string lenta = Path.Combine(taller, "lenta");
        // Contesta cuando lo dice la prueba, y no a los tantos segundos: con el equipo cargado, un reloj da fallos que no son.
        using var contesta = new SemaphoreSlim(0);
        int contestadas = 0;
        v.Guion.Mira = c =>
        {
            if (c == lenta)
            {
                contesta.Wait(60000);
                Interlocked.Increment(ref contestadas);
            }
            return Motor.Mirar(c);
        };
        v.Guion.Elegir = () => juego;
        v.Pegar(lenta);
        await Ensena("una carpeta que tarda: lo dice", "Mirando esa carpeta", "Elegir otra carpeta");
        Ver("   y se sigue leyendo cual", Escrito == lenta);
        Pulsar("Elegir otra carpeta");
        await Listo("se puede elegir otra sin esperarla");
        Ver("   cuando aun no habia contestado", Volatile.Read(ref contestadas) == 0);
        contesta.Release();
        await Hasta(() => Volatile.Read(ref contestadas) == 1, 5000);
        await Task.Delay(300);
        Ver("   y lo que contesta tarde ya no cuenta", v.Maqueta!.Vista.Titulo == "Listo para jugar" && Escrito == juego);

        v.Pegar(lenta);
        await Ensena("otra vez", "Mirando esa carpeta", "Elegir otra carpeta");
        Tecla(Esc);
        await Listo("Esc deja de mirarla");
        Ver("   con la carpeta de antes en su sitio", Escrito == juego && v.Visible);
        contesta.Release();
        await Hasta(() => Volatile.Read(ref contestadas) == 2, 5000);

        v.Pegar(lenta);
        await Ensena("y si se la espera", "Mirando esa carpeta", "Elegir otra carpeta");
        contesta.Release();
        await Ensena("   al contestar dice que hay", "Ahí no está Barotrauma", "Elegir otra carpeta");
        Clic();
        v.Pegar(juego);
        await Listo("de vuelta en la buena");
    }

    private async Task Inesperado()
    {
        v.Guion.Mira = _ => throw new FileNotFoundException();
        v.Guion.Latido(aFondo: true);
        await Task.Delay(400);
        Ver("un archivo que desaparece justo al mirarlo no molesta a nadie", v.Maqueta!.Vista.Titulo == "Listo para jugar");
        v.Guion.Mira = Motor.Mirar;
        v.Guion.Elegir = () => throw new InvalidOperationException("de prueba");
        Pulsar("Cambiar");
        await Ensena("lo que nadie esperaba se cuenta en la ventana", "Algo falló en esta ventana", "Reintentar");
        Pulsar("Reintentar");
        await Listo("y se sale de ahi");
    }

    private async Task Reparaciones()
    {
        string roto = Path.Combine(mod, @"Textos\English.xml"), mods = Path.Combine(juego, "LocalMods"), fuera = Path.Combine(taller, "Mods en otro sitio");
        // Se rompe cuando ya se habia mirado y, antes de que eso acabe, se vuelve a la ventana.
        using (var soltar = new ManualResetEventSlim())
        {
            int veces = 0;
            v.Guion.Mira = carpeta =>
            {
                Situacion s = Motor.Mirar(carpeta);
                if (Interlocked.Increment(ref veces) == 1) { soltar.Wait(5000); }
                return s;
            };
            await Hasta(() => { v.Guion.Latido(aFondo: true); return Volatile.Read(ref veces) > 0; }, 2000);
            File.WriteAllText(roto, "roto");
            v.Guion.Latido(aFondo: true);
            soltar.Set();
            await Ensena("volver a la ventana mientras se estaba mirando no se pierde", "Al mod le faltan archivos", "Reparar");
            v.Guion.Mira = Motor.Mirar;
        }
        int espera = Turno.EsperaMs;
        Turno.EsperaMs = 300;
        using (new Turno(juego))
        {
            Pulsar("Reparar");
            await Ensena("con otra ventana trabajando en ese juego", "No se pudo reparar el mod", "Reintentar");
            Ver("   dice que es eso", Dice("Otra ventana de este instalador"));
        }
        Turno.EsperaMs = espera;

        Directory.Move(mods, fuera);
        using (Process p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{mods}\" \"{fuera}\"") { UseShellExecute = false, CreateNoWindow = true })!) { p.WaitForExit(); }
        Pulsar("Reintentar");
        await Hasta(() => v.Maqueta!.Vista.Titulo != "No se pudo reparar el mod", 1000);
        await Ensena("con la carpeta de mods en otro sitio", "No se pudo reparar el mod", "Reintentar");
        Ver("   dice que es un enlace", Dice("Parte de la carpeta del juego es un enlace"));
        // Quita el enlace, no lo que hay al otro lado.
        Directory.Delete(mods);
        Directory.Move(fuera, mods);
        await Task.Delay(600);
        double antes = Vistas.Nivel(v.Guion.M), sube = 0;
        Pulsar("Reintentar");
        await Hasta(() => v.Maqueta!.Vista.Titulo == "Reparando el mod", 2000);
        Tecla(Esc);
        while (v.Maqueta!.Vista.Titulo == "Reparando el mod")
        {
            sube = Math.Max(sube, v.Movimiento.Ahora.Agua);
            await Task.Delay(15);
        }
        await Listo("Esc a mitad del trabajo no cierra la ventana");
        Ver($"   y el agua baja desde donde estaba, sin subir antes ({antes:0.00}, maximo {sube:0.00})", v.Visible && sube > 0 && sube <= antes + .001);
    }

    /// <summary>Sin reloj de verdad: miles de cambios de vista a destiempo y tirones del equipo.</summary>
    private void Dibujo()
    {
        var azar = new Random(20261222);
        double t = 0, paso = 0;
        var m = new Movimiento { Reloj = () => t };
        int malas = 0;
        for (int n = 0; n < 4000; n++)
        {
            Luz luz = (Luz)azar.Next(6);
            bool nada = luz is Luz.Nada or Luz.Busca, deja = luz == Luz.Fallo;
            var vista = new Vista { Luz = luz, Agua = nada || deja ? null : azar.Next(10) / 9.0, Puerta = nada || deja ? null : azar.Next(2), Amigo = nada || deja ? null : azar.Next(2) };
            m.Apagado = azar.Next(20) == 0;
            m.Ir(vista);
            for (int i = azar.Next(1, 6); i > 0; i--)
            {
                t += azar.Next(200);
                Valores x = m.Ahora;
                if (!new[] { x.Agua, x.Puerta, x.Amigo, x.Roja, x.Nada, x.Busca, x.Mira }.All(y => y >= 0 && y <= 1)) { malas++; }
            }
            if (n % 10 != 0) { continue; }
            t += 5000;
            Valores fin = m.Ahora;
            bool llega = nada ? fin is { Agua: 1, Puerta: 0, Amigo: 0, Nada: 1 } : deja ? fin is { Roja: 1, Nada: 0 } : fin.Agua == vista.Agua && fin.Puerta == vista.Puerta && fin.Amigo == vista.Amigo && fin.Nada == 0;
            if (!llega || !m.Quieto) { malas++; }
        }
        Ver($"4000 cambios de vista a destiempo: la escena siempre tiene sentido y acaba donde dice ({malas} malas)", malas == 0);

        using Ventana w = Ensayo.Oculta(1, 900, 660);
        w.Movimiento.Reloj = () => t += paso;
        var medias = new List<double>();
        foreach (double tiron in new[] { 13.0, 31, 47, 83, 120, 200, 310 })
        {
            paso = 0;
            Ensayo.Ensenar(w, Ensayo.Marcha(11, "filelist.xml"));
            t += 5000;
            Ensayo.Ensenar(w, Ensayo.Con(Estado.Instalado));
            paso = tiron;
            for (int n = 0; n < 1000 && w.Moviendose; n++) { w.Avanzar(); }
            if (w.Valores is not { Agua: 0, Puerta: 1, Amigo: 1 } || w.Moviendose) { medias.Add(tiron); }
        }
        Ver("con el equipo a tirones, la escena no se queda a medias" + (medias.Count == 0 ? "" : ": " + string.Join(", ", medias)), medias.Count == 0);

        var c = Stopwatch.StartNew();
        string corto = Letra.Texto.Cortar(string.Concat(Enumerable.Repeat("esto no es una carpeta, es un mensaje. ", 27)), 15, 570);
        Ver($"un mensaje largo pegado por error no la congela ({c.ElapsedMilliseconds} ms)", c.ElapsedMilliseconds < 400 && Letra.Texto.Ancho(corto, 15) <= 570 && Letra.Texto.Ancho(corto, 15) > 540);
    }

    // ---- Con lo que se pulsa y se mira ----

    private string Escrito => v.Controls.OfType<Casilla>().Single().Texto;

    private bool Dice(string causa) => v.Maqueta!.Vista.Cuerpo.Any(b => b.Clase == Clase.Causa && b.Textos[0].StartsWith(causa, StringComparison.Ordinal));

    /// <summary>Las teclas se mandan solo a esta ventana, por su cola de mensajes.</summary>
    private void Tecla(int t) => PostMessage(v.Handle, 0x100, new IntPtr(t), new IntPtr(1));

    /// <summary>Clic en mitad de lo escrito en la casilla: deja ahi el cursor, sin nada elegido.</summary>
    private void Clic()
    {
        IntPtr linea = v.Controls.OfType<Casilla>().Single().Controls[0].Handle, donde = new(90 | 8 << 16);
        Nativo.SendMessage(linea, 0x201, new IntPtr(1), donde);
        Nativo.SendMessage(linea, 0x202, IntPtr.Zero, donde);
    }
}
