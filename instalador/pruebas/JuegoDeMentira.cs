using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using BaroLan.Instalador;
using Microsoft.CSharp;
using Xunit;

// El motor tiene puntos de prueba estaticos (paquete, disco lleno): dos pruebas a la vez se los pisarian.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

/// <summary>Una carpeta con la forma del juego en %TEMP%, y el paquete que «lleva dentro» el instalador. Se borra al acabar.</summary>
public class ConJuego : IDisposable
{
    protected const string Lista = "filelist.xml", Cliente = @"Windows\BarotraumaLAN.Cliente.dll", Servidor = @"Windows\BarotraumaLAN.Servidor.dll";
    private static readonly byte[] Programa = Compilar();

    protected readonly string Base = Path.Combine(Path.GetTempPath(), "barolan-pruebas-" + Guid.NewGuid().ToString("N"));
    protected readonly string Raiz;
    protected string Mod => Path.Combine(Raiz, "LocalMods", "Barotrauma LAN");
    protected string Config => Path.Combine(Raiz, "config_player.xml");
    protected string Respaldos => Path.Combine(Raiz, "Respaldos-BarotraumaLAN");
    private readonly List<Process> abiertos = new();

    public ConJuego()
    {
        Raiz = CrearJuego("Barotrauma");
        PonerPaquete(Archivos("1.0.0"));
    }

    public void Dispose()
    {
        foreach (Process p in abiertos)
        {
            using (p)
            {
                if (!p.HasExited) { p.Kill(); }
                p.WaitForExit();
            }
        }
        Motor.Recurso = _ => null;
        Motor.EspacioLibre = Disco.Libre;
        Obra.RecienEscrito = null;
        Turno.EsperaMs = 5000;
        // Los enlaces, primero y solos: si no, se borraria lo del otro lado.
        string todo = @"\\?\" + Base;
        foreach (string d in Directory.GetDirectories(todo, "*", SearchOption.TopDirectoryOnly).SelectMany(Enlaces).ToList()) { Directory.Delete(d); }
        foreach (string e in Directory.GetFileSystemEntries(todo, "*", SearchOption.AllDirectories)) { File.SetAttributes(e, FileAttributes.Normal); }
        Directory.Delete(todo, true);
    }

    private static IEnumerable<string> Enlaces(string d)
        => (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0 ? new[] { d } : Directory.GetDirectories(d).SelectMany(Enlaces);

    protected string CrearJuego(string nombre)
    {
        string raiz = Path.Combine(Base, nombre);
        void Escribir(string rel, string texto)
        {
            string f = Path.Combine(raiz, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(f)!);
            File.WriteAllText(f, texto);
        }
        Escribir(@"Content\ContentPackages\Vanilla.xml", "<contentpackage name=\"Vanilla\" />");
        Escribir(@"LocalMods\info.txt", "Place your local mods here.");
        Escribir(@"LocalMods\Otro mod\filelist.xml", "<contentpackage name=\"Otro mod\" />");
        Escribir(@"Data\approvedassemblies.xml", "<approvedassemblies />");
        Escribir(@"Data\karmasettings_lan.xml", "<karma />");
        Escribir(@"Data\bannedplayers_lan.xml", "<banned />");
        Escribir("serversettings.xml", "<serversettings />");
        Escribir("serversettings_lan.xml", "<serversettings name=\"lan\" />");
        File.WriteAllBytes(Path.Combine(raiz, "Barotrauma.exe"), Programa);
        File.WriteAllBytes(Path.Combine(raiz, "DedicatedServer.exe"), Programa);
        File.WriteAllBytes(Path.Combine(raiz, "config_player.xml"), Configs.DelJuego());
        return raiz;
    }

    /// <summary>Un programa sin ventana que no hace nada, con la version de archivo del juego.</summary>
    private static byte[] Compilar()
    {
        string exe = Path.Combine(Path.GetTempPath(), "barolan-pruebas-" + Guid.NewGuid().ToString("N") + ".exe");
        var opciones = new CompilerParameters { GenerateExecutable = true, OutputAssembly = exe, CompilerOptions = "/target:winexe" };
        using var csc = new CSharpCodeProvider();
        CompilerResults r = csc.CompileAssemblyFromSource(opciones,
            "[assembly: System.Reflection.AssemblyFileVersion(\"1.15.41.0\")] class P { static void Main() { System.Threading.Thread.Sleep(60000); } }");
        if (r.Errors.HasErrors) { throw new InvalidOperationException(r.Errors[0].ToString()); }
        byte[] b = File.ReadAllBytes(exe);
        File.Delete(exe);
        return b;
    }

    protected void Abrir(string exe)
    {
        var p = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true })!;
        abiertos.Add(p);
    }

    protected static Dictionary<string, byte[]> Archivos(string version, string juego = "1.15.41.0") => new()
    {
        [Lista] = Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<ContentPackage name=\"Barotrauma LAN\" modversion=\"{version}\" gameversion=\"{juego}\" corepackage=\"false\">\r\n"
            + "  <PluginInfo file=\"%ModDir%/PluginInfo.xml\" />\r\n  <Text file=\"%ModDir%/Textos/English.xml\" />\r\n</ContentPackage>"),
        ["PluginInfo.xml"] = Encoding.UTF8.GetBytes("<PluginInfo />"),
        [@"Textos\English.xml"] = Encoding.UTF8.GetBytes("<infotexts version=\"" + version + "\" />"),
        [Cliente] = Encoding.UTF8.GetBytes("cliente " + version),
        [Servidor] = Encoding.UTF8.GetBytes("servidor " + version)
    };

    protected static byte[] Zip(IEnumerable<KeyValuePair<string, byte[]>> archivos, CompressionLevel nivel = CompressionLevel.Optimal)
    {
        var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
        {
            foreach (KeyValuePair<string, byte[]> a in archivos)
            {
                using Stream s = z.CreateEntry(a.Key.Replace('\\', '/'), nivel).Open();
                s.Write(a.Value, 0, a.Value.Length);
            }
        }
        return m.ToArray();
    }

    protected static void PonerPaquete(IEnumerable<KeyValuePair<string, byte[]>> archivos)
    {
        byte[] zip = Zip(archivos);
        Motor.Recurso = n => n == Paquete.Zip ? new MemoryStream(zip) : null;
    }

    /// <summary>Todo lo que hay en la carpeta: cada archivo con su contenido, y las carpetas.</summary>
    protected Dictionary<string, string> Foto(bool conRespaldos = true, bool conMod = true)
    {
        var d = new Dictionary<string, string>();
        foreach (string e in Directory.GetFileSystemEntries(Raiz, "*", SearchOption.AllDirectories))
        {
            string rel = e.Substring(Raiz.Length + 1);
            if (!conRespaldos && rel.StartsWith("Respaldos-BarotraumaLAN", StringComparison.Ordinal)) { continue; }
            if (!conMod && rel.StartsWith(@"LocalMods\Barotrauma LAN", StringComparison.Ordinal)) { continue; }
            d[rel] = Directory.Exists(e) ? "carpeta" : Convert.ToBase64String(File.ReadAllBytes(e));
        }
        return d;
    }

    /// <summary>La carpeta del mod es, archivo a archivo, la de ese paquete.</summary>
    protected void EsElPaquete(Dictionary<string, byte[]> paquete)
    {
        Assert.Equal(paquete.Keys.OrderBy(k => k, StringComparer.Ordinal), Directory.GetFiles(Mod, "*", SearchOption.AllDirectories).Select(f => f.Substring(Mod.Length + 1)).OrderBy(k => k, StringComparer.Ordinal));
        foreach (KeyValuePair<string, byte[]> a in paquete) { Assert.Equal(a.Value, File.ReadAllBytes(Path.Combine(Mod, a.Key))); }
    }

    protected Estado Estado => Motor.Mirar(Raiz).Estado;

    protected static Fallo Falla(Motivo motivo, Action hacer)
    {
        Fallo f = Assert.Throws<Fallo>(hacer);
        Assert.True(motivo == f.Motivo, $"Se esperaba {motivo} y fue {f.Motivo}: {f.Message} ({f.Ruta})");
        return f;
    }

    /// <summary>mklink: /J (carpeta) y /H (otro nombre del mismo archivo) no piden permisos.</summary>
    protected static void Enlazar(string tipo, string enlace, string destino)
    {
        using Process p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink {tipo} \"{enlace}\" \"{destino}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
    }
}

/// <summary>config_player.xml en todas las formas en que puede estar.</summary>
public static class Configs
{
    public const string Nuestra = "LocalMods/Barotrauma LAN/filelist.xml";
    private const string Vanilla = "Content/ContentPackages/Vanilla.xml";

    /// <summary>Escrito como lo escribe el juego (GameSettings.SaveCurrentConfig): mismo escritor y mismos ajustes.</summary>
    public static byte[] DelJuego(params string[] mods) => Escribir(new XDocument(new XElement("config",
        new XAttribute("version", "1.15.41.0"), new XAttribute("language", "Latinamerican Spanish"), new XAttribute("savepath", ""),
        new XAttribute("remotemainmenucontenturl", "https://www.barotraumagame.com/gamedata/"), new XAttribute("raro", "a > b & \"c\" ñ 家"),
        new XElement("graphicssettings", new XAttribute("width", "1920"), new XAttribute("height", "1080")),
        new XElement("contentpackages", new XComment("Vanilla"), new XElement("corepackage", new XAttribute("path", Vanilla)),
            new XElement("regularpackages", mods.SelectMany(m => new XNode[] { new XComment(m), new XElement("package", new XAttribute("path", m)) }))),
        new XElement("serverfilters"),
        new XElement("player", new XAttribute("name", "Jugador"), new XElement("job", new XAttribute("identifier", "captain"))))));

    public static byte[] Escribir(XDocument doc)
    {
        var m = new MemoryStream();
        using (XmlWriter w = XmlWriter.Create(m, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true, NewLineOnAttributes = true })) { doc.WriteTo(w); }
        return m.ToArray();
    }

    /// <summary>Lo que hace el juego tras un fallo al cargar (Program.cs:153-163): quita contentpackages y deja un «core».</summary>
    public static byte[] TrasUnFallo()
    {
        XElement viejo = XDocument.Load(new MemoryStream(DelJuego("LocalMods/Otro mod/filelist.xml"))).Root!;
        var nuevo = new XElement(viejo.Name, viejo.Attributes(), viejo.Elements().Where(e => e.Name != "contentpackages"), new XElement("core", new XAttribute("path", Vanilla)));
        var m = new MemoryStream();
        new XDocument(nuevo).Save(m);
        return m.ToArray();
    }

    /// <summary>Los mods que el juego activaria, leidos como los lee el (ContentPackageManager.cs:667-725), sin nada del motor.</summary>
    public static List<string> LoQueActivaElJuego(byte[] config)
    {
        static XElement? Hijo(XElement? e, string n) => e?.Elements().FirstOrDefault(h => h.Name.ToString().Equals(n, StringComparison.OrdinalIgnoreCase));
        using XmlReader r = XmlReader.Create(new MemoryStream(config), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreWhitespace = true });
        XElement? lista = Hijo(Hijo(XDocument.Load(r).Root, "ContentPackages"), "regularpackages");
        return lista is null ? new() : lista.Elements().Where(e => e.Name.ToString().Equals("package", StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Attributes().FirstOrDefault(a => a.Name.ToString().Equals("path", StringComparison.OrdinalIgnoreCase))?.Value.Replace('\\', '/') ?? "").ToList();
    }

    public static readonly Dictionary<string, byte[]> Formas = Todas();

    private static Dictionary<string, byte[]> Todas()
    {
        static byte[] U(string s) => new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(s)).ToArray();
        static byte[] S(string s) => Encoding.UTF8.GetBytes(s);
        string juego = Encoding.UTF8.GetString(DelJuego()).TrimStart('\uFEFF'), conOtro = Encoding.UTF8.GetString(DelJuego("LocalMods/Otro mod/filelist.xml")).TrimStart('\uFEFF');
        return new()
        {
            ["del juego, sin mods"] = DelJuego(),
            ["del juego, con otros dos"] = DelJuego("LocalMods/Otro mod/filelist.xml", "D:/Mods/Installed/123/filelist.xml"),
            ["tras un fallo al cargar"] = TrasUnFallo(),
            ["sin marca"] = S(juego),
            ["saltos de Linux"] = U(conOtro.Replace("\r\n", "\n")),
            ["saltos de Mac viejo"] = U(conOtro.Replace("\r\n", "\r")),
            ["tabuladores"] = U(conOtro.Replace("  ", "\t")),
            ["UTF-16"] = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(juego)).ToArray(),
            ["UTF-16 al reves"] = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(juego)).ToArray(),
            ["Windows-1252 declarado"] = Encoding.GetEncoding(1252).GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?>\r\n<config language=\"Español\">\r\n  <contentpackages>\r\n    <regularpackages />\r\n  </contentpackages>\r\n</config>"),
            ["lista cerrada sin espacio"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages/>\r\n  </contentpackages>\r\n</config>\r\n"),
            ["lista abierta y vacia"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages></regularpackages>\r\n  </contentpackages>\r\n</config>"),
            ["lista abierta y vacia en dos lineas"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages>\r\n    </regularpackages>\r\n  </contentpackages>\r\n</config>"),
            ["lista con un comentario suelto"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages>\r\n      <!-- mis mods -->\r\n    </regularpackages>\r\n  </contentpackages>\r\n</config>"),
            ["seccion sin lista"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <corepackage path=\"Content/ContentPackages/Vanilla.xml\" />\r\n  </contentpackages>\r\n</config>"),
            ["seccion cerrada"] = U("<config language=\"English\">\r\n  <contentpackages />\r\n</config>"),
            ["raiz cerrada"] = U("<config\r\n  version=\"1.15.41.0\"\r\n  language=\"English\" />"),
            ["todo en una linea"] = U("<config language=\"English\"><contentpackages><corepackage path=\"Content/ContentPackages/Vanilla.xml\"/><regularpackages><package path=\"LocalMods/Otro mod/filelist.xml\" /></regularpackages></contentpackages></config>"),
            ["todo en una linea, sin mods"] = U("<config language=\"English\"><contentpackages><regularpackages /></contentpackages></config>"),
            ["mayusculas"] = U("<Config Language=\"English\">\r\n  <ContentPackages>\r\n    <RegularPackages>\r\n      <Package Path=\"LocalMods/Otro mod/filelist.xml\" />\r\n    </RegularPackages>\r\n  </ContentPackages>\r\n</Config>"),
            ["una seccion comentada antes"] = U("<config language=\"English\">\r\n  <!-- <contentpackages><regularpackages /></contentpackages> -->\r\n  <contentpackages>\r\n    <regularpackages />\r\n  </contentpackages>\r\n</config>"),
            ["signos dentro de los valores"] = U("<config language=\"English\" a='x>'\tb=\"/>\" c=\"&lt;/regularpackages>\">\r\n  <contentpackages>\r\n    <regularpackages x='>'>\r\n      <package path='LocalMods/Raro > &amp; mod/filelist.xml'></package>\r\n    </regularpackages>\r\n  </contentpackages>\r\n</config>"),
            ["signos dentro de una lista cerrada"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages x=\"a > b\" y='/>' />\r\n  </contentpackages>\r\n</config>"),
            ["elemento con cierre aparte"] = U("<config language=\"English\">\r\n  <contentpackages>\r\n    <regularpackages>\r\n      <package path=\"LocalMods/Otro mod/filelist.xml\">\r\n      </package>   \r\n\r\n    </regularpackages>\r\n  </contentpackages>\r\n</config>\r\n\r\n")
        };
    }
}
