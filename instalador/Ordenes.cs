using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace BaroLan.Instalador;

/// <summary>
/// El instalador sin ventana, para pruebas y guiones. Lineas «clave=valor»; salida 0 si fue bien, 1 si no se pudo, 2 si la orden no se
/// entiende. Como es un programa de ventana, Windows no espera por el ni le da consola: el resultado va al archivo que se pida y, si
/// se puede, a la consola desde la que se llamo.
/// </summary>
internal static class Ordenes
{
    private const string Uso = "--estado <juego> [salida.txt] | --instalar <juego> [salida.txt] | --desinstalar <juego> [salida.txt] | --buscar [salida.txt] | --autoprueba [informe.txt]";

    /// <summary>Null si no hay ninguna orden: toca abrir la ventana.</summary>
    public static int? Atender(string[] args)
    {
        if (args.Length == 0) { return null; }
        var lineas = new List<string>();
        int salida;
        string? archivo = null;
        try
        {
            switch (args[0].ToLowerInvariant())
            {
                case "--estado" when args.Length is 2 or 3:
                    archivo = args.ElementAtOrDefault(2);
                    lineas.AddRange(Contar(Motor.Mirar(args[1])));
                    salida = 0;
                    break;
                case "--instalar" when args.Length is 2 or 3:
                    archivo = args.ElementAtOrDefault(2);
                    Motor.Instalar(args[1], p => lineas.Add($"paso={p.Hecho}/{p.Total} {p.Que}"));
                    lineas.AddRange(Contar(Motor.Mirar(args[1])));
                    salida = 0;
                    break;
                case "--desinstalar" when args.Length is 2 or 3:
                    archivo = args.ElementAtOrDefault(2);
                    Motor.Desinstalar(args[1], p => lineas.Add($"paso={p.Hecho}/{p.Total} {p.Que}"));
                    lineas.AddRange(Contar(Motor.Mirar(args[1])));
                    salida = 0;
                    break;
                case "--buscar" when args.Length is 1 or 2:
                    archivo = args.ElementAtOrDefault(1);
                    string? juego = Motor.BuscarJuego();
                    lineas.Add("carpeta=" + juego);
                    salida = juego is null ? 1 : 0;
                    break;
                case "--autoprueba" when args.Length is 1 or 2:
                    archivo = args.ElementAtOrDefault(1);
                    salida = Autoprueba(lineas) ? 0 : 1;
                    break;
                default:
                    lineas.Add(Uso);
                    salida = 2;
                    break;
            }
        }
        catch (Fallo f)
        {
            lineas.Add("fallo=" + f.Motivo);
            lineas.Add("ruta=" + f.Ruta);
            lineas.Add("sin_deshacer=" + string.Join("|", f.SinDeshacer));
            lineas.Add("detalle=" + f.Message.Replace("\r", " ").Replace("\n", " "));
            salida = 1;
        }
        // Sin esto, Windows ensenaria su ventana de error y el guion que llama se quedaria esperando.
        catch (Exception e)
        {
            lineas.Add("fallo=" + Motivo.Otro);
            lineas.Add("detalle=" + e.ToString().Replace("\r", " ").Replace("\n", " "));
            salida = 1;
        }
        return Decir(string.Join("\r\n", lineas) + "\r\n", archivo) ? salida : 2;
    }

    private static IEnumerable<string> Contar(Situacion s) => new[]
    {
        "estado=" + s.Estado,
        "carpeta=" + s.Carpeta,
        "version_juego=" + s.VersionJuego,
        "version_probada=" + s.VersionProbada,
        "juego_probado=" + Si(s.JuegoProbado),
        "juego_abierto=" + Si(s.JuegoAbierto),
        "version_instalada=" + s.VersionInstalada,
        "version_mod=" + s.VersionMod,
        "activo=" + Si(s.Activo),
        "se_puede_escribir=" + Si(s.SePuedeEscribir),
        "faltan=" + string.Join("|", s.Faltan)
    };

    private static string Si(bool b) => b ? "si" : "no";

    /// <summary>False si no se pudo escribir en el archivo pedido.</summary>
    private static bool Decir(string texto, string? archivo)
    {
        bool bien = true;
        if (archivo is not null)
        {
            try { File.WriteAllText(archivo, texto, new UTF8Encoding(false)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                bien = false;
                texto += "detalle=" + e.Message + "\r\n";
            }
        }
        try
        {
            // Con la salida redirigida (un guion que la recoge) ya hay donde escribir; si no, la consola de quien llamo, con sus letras.
            bool redirigida = GetFileType(GetStdHandle(-11)) is 1 or 3;
            if (!redirigida && !AttachConsole(-1)) { return bien; }
            byte[] b = (redirigida ? new UTF8Encoding(false) : Console.OutputEncoding).GetBytes(texto);
            using Stream s = Console.OpenStandardOutput();
            s.Write(b, 0, b.Length);
        }
        catch (IOException) { }
        return bien;
    }

    /// <summary>
    /// Que ESTE .exe, con el mod que lleva dentro, hace lo suyo en este equipo: sobre un juego de mentira en la carpeta temporal,
    /// que se borra al acabar. No toca el juego de verdad.
    /// </summary>
    private static bool Autoprueba(List<string> lineas)
    {
        bool todo = true;
        void Ver(string que, bool bien)
        {
            todo &= bien;
            lineas.Add((bien ? "BIEN  " : "MAL   ") + que);
        }

        string juego = Path.Combine(Path.GetTempPath(), "barolan-autoprueba-" + Guid.NewGuid().ToString("N"));
        string config = Path.Combine(juego, Motor.Config), mod = Path.Combine(juego, Motor.CarpetaMod);
        try
        {
            Directory.CreateDirectory(Path.Combine(juego, @"Content\ContentPackages"));
            File.WriteAllText(Path.Combine(juego, "Barotrauma.exe"), "");
            File.WriteAllText(Path.Combine(juego, @"Content\ContentPackages\Vanilla.xml"), "<contentpackage />");
            byte[] antes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(
                "<config\r\n  language=\"Latinamerican Spanish\">\r\n  <contentpackages>\r\n    <!--Vanilla-->\r\n    <corepackage\r\n      path=\"Content/ContentPackages/Vanilla.xml\" />\r\n    <regularpackages />\r\n  </contentpackages>\r\n</config>")).ToArray();
            File.WriteAllBytes(config, antes);

            using (Stream? huella = Motor.Recurso(Paquete.HuellaZip)) { Ver("lleva el mod y su huella", huella is not null); }
            Ver("empieza sin instalar", Motor.Mirar(juego).Estado == Estado.SinInstalar);
            int pasos = 0, total = 0;
            Motor.Instalar(juego, p => { pasos++; total = p.Total; });
            Situacion s = Motor.Mirar(juego);
            Ver($"instala ({pasos} de {total} pasos, version {s.VersionInstalada})", s.Estado == Estado.Instalado && pasos == total && total > 1);
            string dll = Directory.GetFiles(mod, "*.dll", SearchOption.AllDirectories).First();
            File.Delete(dll);
            Ver("ve lo que falta", Motor.Mirar(juego).Estado == Estado.Incompleto);
            Motor.Instalar(juego, null);
            Ver("lo repara", Motor.Mirar(juego).Estado == Estado.Instalado && File.Exists(dll));
            Motor.Desinstalar(juego, null);
            Ver("desinstala", Motor.Mirar(juego).Estado == Estado.SinInstalar && !Directory.Exists(mod));
            Ver("los ajustes del juego quedan identicos", Disco.Iguales(File.ReadAllBytes(config), antes));
        }
        catch (Exception e) { Ver("sin fallos: " + e.GetType().Name + ": " + e.Message, false); }
        finally
        {
            try { Directory.Delete(juego, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        lineas.Add("AUTOPRUEBA: " + (todo ? "TODO BIEN" : "HAY FALLOS"));
        return todo;
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int proceso);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetStdHandle(int cual);
    [DllImport("kernel32.dll")]
    private static extern int GetFileType(IntPtr h);
}
