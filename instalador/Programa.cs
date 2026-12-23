using System;
using System.Windows.Forms;

namespace BaroLan.Instalador;

internal static class Programa
{
    public static string Version => typeof(Programa).Assembly.GetName().Version.ToString(3);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        string orden = args.Length == 0 ? "" : args[0].ToLowerInvariant();
        if (orden is "--captura" or "--fotogramas" or "--recorrido" or Ensayo.JuegoDeMentira) { return Ensayo.Atender(orden, args); }
        string? carpeta = orden == "--carpeta" && args.Length == 2 ? args[1] : null;
        if (carpeta is null && Ordenes.Atender(args) is int salida) { return salida; }

        var ventana = new Ventana();
        Vigilar(ventana, e =>
        {
            MessageBox.Show("El instalador falló y se va a cerrar. Tu juego no se queda a medias: ábrelo otra vez y volverá a mirarlo.\r\n\r\n" + e.GetType().Name + ": " + e.Message, "Barotrauma LAN", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.Exit(1);
        });
        ventana.Shown += (_, _) => ventana.Empezar(carpeta);
        Application.Run(ventana);
        return 0;
    }

    /// <summary>Lo que nadie esperaba se cuenta en la propia ventana, y si tampoco puede, «sinRemedio». Sin esto sale el cuadro de .NET, en ingles.</summary>
    internal static void Vigilar(Ventana ventana, Action<Exception> sinRemedio)
        => Application.ThreadException += (_, e) =>
        {
            try { if (ventana.Guion.Romper(e.Exception)) { return; } }
            catch (Exception) { }
            sinRemedio(e.Exception);
        };
}
