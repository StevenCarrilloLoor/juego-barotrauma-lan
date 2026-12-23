using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BaroLan.Instalador;

/// <summary>
/// La ventana de verdad, pulsada por codigo sobre un juego de mentira en la carpeta temporal. Tras cada paso se mira lo que ensena Y lo que
/// hay en disco. «Jugar» no se pulsa: abriria Steam. Va en un escritorio de Windows aparte: ni se ve ni puede ponerse delante de lo que la
/// persona este haciendo.
/// </summary>
internal sealed partial class Recorrido
{
    private readonly List<string> informe = new();
    private readonly string salida, taller, juego, vacia, config, mod, testigo;
    private readonly byte[] ajustes;
    private Ventana v = null!;
    private bool todo = true;

    public Recorrido(string salida)
    {
        this.salida = salida;
        taller = Path.Combine(Path.GetTempPath(), "barolan-recorrido-" + Guid.NewGuid().ToString("N"));
        juego = Path.Combine(taller, "Barotrauma");
        vacia = Path.Combine(taller, "Mis descargas");
        config = Path.Combine(juego, Motor.Config);
        mod = Path.Combine(juego, Motor.CarpetaMod);
        testigo = Path.Combine(taller, "abierto");
        ajustes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(
            "<config\r\n  language=\"Latinamerican Spanish\">\r\n  <contentpackages>\r\n    <corepackage\r\n      path=\"Content/ContentPackages/Vanilla.xml\" />\r\n    <regularpackages />\r\n  </contentpackages>\r\n</config>")).ToArray();
    }

    public int Hacer()
    {
        Directory.CreateDirectory(vacia);
        Fingir(juego);
        bool delante = false;
        try
        {
            IntPtr escritorio = CreateDesktopW("barolan-recorrido", null, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero);
            var hilo = new Thread(() =>
            {
                if (escritorio != IntPtr.Zero && SetThreadDesktop(escritorio)) { EnMarcha(); }
                else { Ver($"hay un escritorio aparte (error {Marshal.GetLastWin32Error()})", false); }
            });
            hilo.SetApartmentState(ApartmentState.STA);
            hilo.Start();
            while (!hilo.Join(100)) { delante |= Mia(GetForegroundWindow()); }
            CloseDesktop(escritorio);
            Ver("en ningun momento se puso delante de lo que hacia la persona", !delante);
        }
        finally
        {
            // El «juego» puede tardar un momento en irse.
            File.Delete(testigo);
            for (int n = 0; n < 20 && Directory.Exists(taller); n++)
            {
                try { Directory.Delete(taller, true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(150); }
            }
            Ver("no deja nada en la carpeta temporal", !Directory.Exists(taller));
        }
        informe.Add("RECORRIDO: " + (todo ? "TODO BIEN" : "HAY FALLOS"));
        File.WriteAllLines(Path.Combine(salida, "recorrido.txt"), informe, new UTF8Encoding(false));
        return todo ? 0 : 1;
    }

    private void EnMarcha()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        v = new Ventana(discreta: true);
        Programa.Vigilar(v, e => Ver("sin fallos que la ventana no sepa contar: " + e, false));
        v.Shown += async (_, _) =>
        {
            try { await Pasos(); }
            catch (Exception e) { Ver("sin fallos inesperados: " + e, false); }
            if (!v.IsDisposed) { v.Dispose(); }
            Application.ExitThread();
        };
        // Sin darle la ventana: cerrarla es parte del recorrido y no debe acabarlo.
        v.Show();
        Application.Run();
    }

    private static void Fingir(string carpeta)
    {
        Directory.CreateDirectory(Path.Combine(carpeta, @"Content\ContentPackages"));
        File.Copy(Application.ExecutablePath, Path.Combine(carpeta, "Barotrauma.exe"));
        File.WriteAllText(Path.Combine(carpeta, @"Content\ContentPackages\Vanilla.xml"), "<contentpackage />");
    }

    private async Task Pasos()
    {
        v.Guion.Buscar = () => null;
        v.Empezar(null);
        await Ensena("busca y no lo encuentra", "¿Dónde está Barotrauma?", "Elegir la carpeta");

        v.Pegar(juego);
        await Ensena("al pegar la carpeta pasa solo; el juego no se ha estrenado", "Abre Barotrauma una vez", "Abrir Barotrauma");
        await ElJuego(() => Ver("   dice lo que toca ahora", v.Maqueta!.Vista.Titulo == "Llega al menú y cierra Barotrauma"));
        await Ensena("se cerro sin elegir idioma: dice que falto", "Abre Barotrauma otra vez", "Abrir Barotrauma");
        await ElJuego(() => File.WriteAllBytes(config, ajustes));
        await Ensena("creados los ajustes y cerrado el juego, sigue solo", "Falta instalar el mod", "Instalar");
        Ver("todavia no ha tocado nada", !Directory.Exists(mod) && Disco.Iguales(File.ReadAllBytes(config), ajustes));

        Pulsar("Instalar");
        await Ensena("instala, y lo ensena paso a paso", "Instalando el mod", null);
        var vistos = new List<int>();
        while (v.Maqueta!.Vista.Numero is string n)
        {
            if (vistos.LastOrDefault() != int.Parse(n)) { vistos.Add(int.Parse(n)); }
            await Task.Delay(15);
        }
        Ver("pasos ensenados: " + string.Join(" ", vistos), vistos.SequenceEqual(Enumerable.Range(1, v.Guion.M.Marcas - 1)));
        await Listo("instalado");
        await Quieta("seca, puerta abierta y los dos juntos", 0, 1, 1);

        string? abierto = null;
        v.Guion.AbrirTexto = ruta => abierto = ruta;
        Pulsar("Cómo se juega");
        Ver("«Cómo se juega» abre el LEEME del mod instalado", await Hasta(() => abierto is not null, 2000) && abierto == Path.Combine(mod, "LEEME.txt") && File.Exists(abierto));

        Pulsar("Desinstalar");
        await Ensena("pregunta antes de quitarlo", "¿Desinstalar el mod?", "Dejarlo puesto");
        await Task.Delay(550);
        Pulsar("Dejarlo puesto", yaEsperado: true);
        await Listo("lo deja puesto");
        await Teclado();
        await Task.Delay(550);
        Pulsar("Desinstalar", yaEsperado: true);
        Pulsar("Desinstalar", yaEsperado: true);
        Ver("un doble clic no lo quita: la confirmacion no responde al momento", v.Guion.M.Fase == Fase.Preguntando && !v.Guion.Ocupado && File.Exists(Path.Combine(mod, Paquete.Lista)));
        await Task.Delay(550);
        Pulsar("Desinstalar", yaEsperado: true);
        await Quitado();
        await Quieta("la puerta se cierra y vuelve el agua", 1, 0, 0);

        Pulsar("Volver a instalarlo");
        await Listo("lo vuelve a instalar");
        // A media animacion: lo pulsado cuenta igual.
        await Task.Delay(520);
        Ver("la escena sigue moviendose", !v.Movimiento.Quieto);
        Pulsar("Desinstalar", yaEsperado: true);
        await Ensena("pulsar durante la animacion funciona", "¿Desinstalar el mod?", "Dejarlo puesto");
        Pulsar("Dejarlo puesto");
        await Listo("y vuelve a su sitio");

        string roto = Path.Combine(mod, @"Textos\English.xml");
        File.WriteAllText(roto, "roto");
        v.Guion.Latido(aFondo: true);
        await Ensena("ve el archivo roto al volver a la ventana", "Al mod le faltan archivos", "Reparar");
        Pulsar("Reparar");
        await Ensena("lo dice con su verbo", "Reparando el mod", null);
        await Listo("reparado");

        v.Guion.Elegir = () => vacia;
        Pulsar("Cambiar");
        await Ensena("carpeta equivocada", "Ahí no está Barotrauma", "Elegir otra carpeta");
        Ver("y no ha escrito nada en ella", !Directory.EnumerateFileSystemEntries(vacia).Any());
        await Quieta("viniendo de «Listo», tambien a oscuras, vacia y con la puerta cerrada", 1, 0, 0);
        Clic();
        v.Pegar("\"" + Path.Combine(juego, "Barotrauma.exe") + "\"");
        await Listo("clic en la casilla y pegada la buena, entre comillas y con el .exe");

        File.WriteAllText(roto, "roto otra vez");
        v.Guion.Latido(aFondo: true);
        await Ensena("otra vez incompleto", "Al mod le faltan archivos", "Reparar");
        using (new FileStream(roto, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Pulsar("Reparar");
            await Ensena("con un archivo ocupado, falla y lo explica", "No se pudo reparar el mod", "Reintentar");
            Ver("dice la causa y que hacer", Dice("Otro programa está usando") && v.Guion.M.Fallo!.SinDeshacer.Count == 0);
            Ver("no cambio nada", File.ReadAllText(roto) == "roto otra vez" && Motor.Mirar(juego) is { Estado: Estado.Incompleto, Faltan.Count: 1 });
            string? copiado = null;
            bool libre = false;
            v.Guion.Copiar = t =>
            {
                copiado = t;
                return libre;
            };
            Pulsar("Ver detalles");
            Pulsar("Copiar los detalles", yaEsperado: true);
            Ver("un doble clic en «Ver detalles» no copia nada", copiado is null);
            Pulsar("Copiar los detalles");
            Ver("si no se pudo copiar, no dice que si", copiado is not null && Boton("Copiados") is null);
            libre = true;
            Pulsar("No se copió: repite");
            Ver("copia los detalles solo al pulsarlo", copiado?.Contains(@"Textos\English.xml") == true && Boton("Copiados") is not null);
            Pulsar("Ocultarlos");
        }
        Pulsar("Reintentar");
        await Listo("al reintentar lo arregla");

        Pulsar("Desinstalar");
        await Ensena("pregunta", "¿Desinstalar el mod?", "Dejarlo puesto");
        await Task.Delay(550);
        await ElJuego(() => Ver("con el juego abierto no quita nada", File.Exists(Path.Combine(mod, Paquete.Lista))), () =>
        {
            Pulsar("Desinstalar", yaEsperado: true);
            return Task.CompletedTask;
        });
        await Quitado();

        await Tropiezos();
        Pantallas();
        Pulsar("Volver a instalarlo");
        await Ensena("instala otra vez", "Instalando el mod", null);
        v.Close();
        Ver("cerrar a medias no la cierra: lo dice", !v.IsDisposed && v.Maqueta!.Vista.Ahora == "La ventana se cierra sola al terminar");
        await Hasta(() => v.IsDisposed || !v.Visible, 8000);
        Ver("se cierra sola, con el mod entero", (v.IsDisposed || !v.Visible) && Motor.Mirar(juego).Estado == Estado.Instalado);
    }

    /// <summary>Las teclas se mandan solo a esta ventana, por su cola de mensajes.</summary>
    private async Task Teclado()
    {
        var orden = new List<string>();
        for (Control? c = v.GetNextControl(v, true); c is not null; c = v.GetNextControl(c, true)) { if (c.TabStop && c.Visible && c.CanSelect) { orden.Add(c.AccessibleName ?? c.Text); } }
        Ver("   Tab recorre: " + string.Join(" > ", orden), orden.SequenceEqual(new[] { "Carpeta del juego", "Cambiar la carpeta del juego", "Desinstalar", "Cómo se juega", "Jugar" }));
        Pulsar("Desinstalar");
        Tecla(Intro);
        await Task.Delay(100);
        Ver("   Intro, nada mas cambiar de estado, no hace nada", v.Guion.M.Fase == Fase.Preguntando);
        await Task.Delay(500);
        Tecla(Intro);
        Ver("   Intro pulsa el principal", await Hasta(() => v.Guion.M.Fase == Fase.Mirado, 1000) && File.Exists(Path.Combine(mod, Paquete.Lista)));
        Pulsar("Desinstalar");
        Tecla(Esc);
        Ver("   Esc deshace la pregunta y no cierra", await Hasta(() => v.Guion.M.Fase == Fase.Mirado, 1000) && v.Visible);
    }

    /// <summary>Lo que manda Windows al pasar la ventana a una pantalla con otra escala, y como nace la ventana de verdad en esta.</summary>
    private void Pantallas()
    {
        double antes = Nativo.Escala(v.Handle);
        foreach (double escala in new[] { 1.5, 2, antes })
        {
            OtraEscala(v, escala);
            Ver($"   a una pantalla al {escala:P0}: {v.ClientSize.Width}x{v.ClientSize.Height}", v.ClientSize == new Size((int)(900 * escala), (int)(660 * escala)) && v.Maqueta!.Pegas.Count == 0
                && v.Controls.OfType<Boton>().Where(b => b.Visible).All(b => b.S == escala && v.ClientRectangle.Contains(b.Bounds)));
        }
        using var normal = new Ventana();
        normal.Show();
        Rectangle trabajo = Screen.FromHandle(normal.Handle).WorkingArea;
        Ver($"   en esta pantalla nace a {normal.ClientSize.Width}x{normal.ClientSize.Height}, entera dentro de {trabajo.Width}x{trabajo.Height} al {antes:P0}", trabajo.Contains(normal.Bounds));
        OtraEscala(normal, 1.25);
        Size toca = normal.ClientSize;
        foreach (FormWindowState como in new[] { FormWindowState.Maximized, FormWindowState.Minimized })
        {
            using var otra = new Ventana();
            otra.Show();
            otra.WindowState = como;
            OtraEscala(otra, 1.25);
            otra.WindowState = FormWindowState.Normal;
            Ver($"   si la escala cambia con la ventana {(como == FormWindowState.Maximized ? "maximizada" : "minimizada")}, al volver queda a {otra.ClientSize.Width}x{otra.ClientSize.Height}, entera", otra.ClientSize == toca && trabajo.Contains(otra.Bounds));
        }
        int objetos = Objetos();
        for (int n = 0; n < 40; n++) { OtraEscala(normal, n % 2 == 0 ? 1.5 : 1.25); }
        Ver($"   cambiar 40 veces de escala no deja nada sin soltar ({objetos} > {Objetos()})", Objetos() - objetos < 10);
    }

    /// <summary>El aviso de Windows de que la ventana paso a una pantalla con otra escala.</summary>
    private static void OtraEscala(Ventana cual, double escala)
    {
        int ppp = (int)(escala * 96);
        var r = new Nativo.Caja { Izquierda = cual.Left, Arriba = cual.Top, Derecha = cual.Left + (int)(cual.Width * escala), Abajo = cual.Top + (int)(cual.Height * escala) };
        IntPtr sitio = Marshal.AllocHGlobal(Marshal.SizeOf(r));
        Marshal.StructureToPtr(r, sitio, false);
        Nativo.SendMessage(cual.Handle, 0x02E0, new IntPtr(ppp | ppp << 16), sitio);
        Marshal.FreeHGlobal(sitio);
    }

    /// <summary>Los de dibujo y los de ventana que Windows cuenta a este programa.</summary>
    private static int Objetos() => GetGuiResources(Process.GetCurrentProcess().Handle, 0) + GetGuiResources(Process.GetCurrentProcess().Handle, 1);

    // ---- Comprobar ----

    private void Ver(string que, bool bien)
    {
        todo &= bien;
        informe.Add((bien ? "BIEN  " : "MAL   ") + que);
    }

    private static async Task<bool> Hasta(Func<bool> que, int ms)
    {
        var c = Stopwatch.StartNew();
        while (!que() && c.ElapsedMilliseconds < ms) { await Task.Delay(15); }
        return que();
    }

    private async Task Ensena(string que, string titulo, string? boton)
    {
        if (v.IsDisposed) { throw new InvalidOperationException("la ventana se cerro antes de tiempo"); }
        bool bien = await Hasta(() => v.Maqueta!.Vista.Titulo == titulo && v.Maqueta.Vista.Principal?.Texto == boton, 12000);
        List<string> visibles = v.Controls.OfType<Boton>().Where(b => b.Visible).Select(b => b.Text).ToList();
        Vista x = v.Maqueta!.Vista;
        bien &= visibles.Count == (x.Principal is null ? 0 : 1) + x.Discretos.Length + (x.SinCarpeta || x.SinCambiar ? 0 : 1) && v.Maqueta.Pegas.Count == 0;
        Ver($"{que} · «{x.Titulo}» [{string.Join(", ", visibles)}]", bien);
    }

    private async Task Listo(string que)
    {
        await Ensena(que, "Listo para jugar", "Jugar");
        string texto = File.ReadAllText(config);
        Situacion s = Motor.Mirar(juego);
        Ver("   en disco: " + s.Estado + ", activo una vez", s.Estado == Estado.Instalado && texto.IndexOf(Ajustes.Linea, StringComparison.Ordinal) is int i and > 0 && texto.IndexOf(Ajustes.Linea, i + 1, StringComparison.Ordinal) < 0);
    }

    private async Task Quitado()
    {
        await Ensena("lo quita", "El mod ya no está", "Cerrar");
        Ver("   en disco: sin carpeta y con los ajustes identicos a los de antes", !Directory.Exists(mod) && Disco.Iguales(File.ReadAllBytes(config), ajustes));
    }

    private async Task Quieta(string que, double agua, double puerta, double amigo)
    {
        await Hasta(() => v.Movimiento.Quieto, 4000);
        Valores x = v.Movimiento.Ahora;
        Ver("   escena: " + que, v.Movimiento.Quieto && x.Agua == agua && x.Puerta == puerta && x.Amigo == amigo);
    }

    /// <summary>Abre el «juego», espera a que la ventana pida cerrarlo, hace lo suyo y lo cierra.</summary>
    private async Task ElJuego(Action mientras, Func<Task>? antes = null)
    {
        File.WriteAllText(testigo, "");
        using Process p = Process.Start(new ProcessStartInfo(Path.Combine(juego, "Barotrauma.exe"), $"{Ensayo.JuegoDeMentira} \"{testigo}\"") { UseShellExecute = false })!;
        await Hasta(() => Motor.JuegoAbierto(juego), 5000);
        if (antes is not null) { await antes(); }
        bool visto = await Hasta(() => v.Maqueta!.Vista.Espera == "Esperando a que se cierre…", 6000);
        Ver($"con el juego abierto · «{v.Maqueta!.Vista.Titulo}» ({v.Maqueta.Vista.Espera})", visto);
        mientras();
        File.Delete(testigo);
        await Hasta(() => p.HasExited, 5000);
    }

    private Boton? Boton(string texto) => v.Controls.OfType<Boton>().FirstOrDefault(b => b.Visible && b.Text == texto);

    private void Pulsar(string texto, bool yaEsperado = false)
    {
        // Lo que tarda una persona en ver que ha cambiado.
        if (!yaEsperado) { Correr(520); }
        if (Boton(texto) is Boton b) { b.PerformClick(); }
        else { Ver($"hay un boton «{texto}»", false); }
    }

    /// <summary>Pasa el tiempo con la ventana viva, como mientras hay un cuadro de Windows abierto encima.</summary>
    private static void Correr(int ms)
    {
        for (var c = Stopwatch.StartNew(); c.ElapsedMilliseconds < ms; Thread.Sleep(1)) { Application.DoEvents(); }
    }

    private static bool Mia(IntPtr ventana)
    {
        GetWindowThreadProcessId(ventana, out int proceso);
        return proceso == Process.GetCurrentProcess().Id;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string nombre, string? nada, IntPtr nada2, int como, uint permisos, IntPtr nada3);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr escritorio);
    [DllImport("user32.dll")]
    private static extern bool CloseDesktop(IntPtr escritorio);
    [DllImport("user32.dll")]
    private static extern int GetGuiResources(IntPtr proceso, int cuales);
    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr h, out int proceso);
}
