using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace BaroLan.Instalador;

public enum Estado
{
    /// <summary>No se ha dado ninguna carpeta: no se encontro el juego.</summary>
    SinCarpeta,
    /// <summary>La carpeta no tiene Barotrauma.exe y Content\ContentPackages\Vanilla.xml.</summary>
    NoEsElJuego,
    /// <summary>El juego no ha creado aun sus ajustes, o se cerro sin elegir idioma. Ver <see cref="Ajustes.SinEstrenar"/>.</summary>
    NuncaAbierto,
    SinInstalar,
    Instalado,
    /// <summary>Los archivos estan bien, pero el mod no esta en la lista de activos.</summary>
    Apagado,
    /// <summary>Falta o cambio algun archivo de la misma version.</summary>
    Incompleto,
    VersionVieja,
    VersionMasNueva
}

public enum Motivo { JuegoAbierto, SinPermiso, ArchivoOcupado, SinEspacio, ConfigIlegible, NoEsElJuego, PaqueteDanado, NoSePudoComprobar, OtraVentana, Enlace, Otro }

public sealed class Situacion
{
    public Estado Estado { get; set; }
    /// <summary>La del juego, ya corregida (sin comillas ni subcarpeta). Si no es el juego, lo que se escribio.</summary>
    public string Carpeta { get; set; } = "";
    public string? VersionJuego { get; set; }
    public string? VersionInstalada { get; set; }
    public string VersionMod { get; set; } = "";
    public string VersionProbada { get; set; } = "";
    public bool JuegoProbado { get; set; }
    /// <summary>Es anterior al de las pruebas: puede no saber cargar mods con codigo, y entonces nadie avisaria dentro del juego.</summary>
    public bool JuegoViejo { get; set; }
    public bool JuegoAbierto { get; set; }
    /// <summary>El juego tiene el mod en su lista, una sola vez. Cuenta tambien con una version vieja o mas nueva, donde Estado no lo dice.</summary>
    public bool Activo { get; set; }
    /// <summary>Archivos del mod que faltan o cambiaron, relativos a su carpeta. Solo si la version instalada es la de aqui o no se sabe.</summary>
    public IReadOnlyList<string> Faltan { get; set; } = Array.Empty<string>();
    public bool SePuedeEscribir { get; set; }
}

/// <summary>Avance real: un paso por archivo ya escrito y releido (o solo comprobado, si estaba bien) y por cada cambio.</summary>
public sealed class Paso
{
    public int Hecho { get; set; }
    public int Total { get; set; }
    /// <summary>Lo que se acaba de hacer, relativo a la carpeta del juego.</summary>
    public string Que { get; set; } = "";
}

/// <summary>El mensaje es tecnico, para «Ver detalles». Lo que lee la persona lo pone la ventana segun el motivo.</summary>
public sealed class Fallo : Exception
{
    public Fallo(Motivo motivo, string detalle, string? ruta = null, IReadOnlyList<string>? sinDeshacer = null, Exception? causa = null)
        : base(detalle, causa)
    {
        Motivo = motivo;
        Ruta = ruta;
        SinDeshacer = sinDeshacer ?? Array.Empty<string>();
    }

    public Motivo Motivo { get; }
    public string? Ruta { get; }
    /// <summary>Lo que no se pudo devolver a como estaba, relativo a la carpeta del juego. Vacio: no cambio nada.</summary>
    public IReadOnlyList<string> SinDeshacer { get; }
}

/// <summary>
/// Pone y quita el mod en una carpeta de Barotrauma. Toca tres cosas y ninguna mas: LocalMods\Barotrauma LAN, nuestra linea en
/// config_player.xml y las copias de Respaldos-BarotraumaLAN. Data\approvedassemblies.xml no se escribe nunca: el aviso de que
/// el mod lleva codigo lo acepta la persona dentro del juego.
/// </summary>
public static class Motor
{
    internal const string NombreMod = "Barotrauma LAN";
    internal const string Config = "config_player.xml";
    internal const string CarpetaRespaldos = "Respaldos-BarotraumaLAN";
    internal static readonly string CarpetaMod = Path.Combine("LocalMods", NombreMod);
    private const string AppId = "602960";

    /// <summary>Se cambian en las pruebas: un disco lleno o un paquete danado no se pueden fabricar de verdad.</summary>
    internal static Func<string, long> EspacioLibre = Disco.Libre;
    internal static Func<string, Stream?> Recurso = nombre => typeof(Motor).Assembly.GetManifestResourceStream(nombre);

    /// <summary>
    /// Solo lee. Lanza Fallo unicamente si no puede leer lo que necesita (PaqueteDanado, ArchivoOcupado, SinPermiso). Unos ajustes
    /// ilegibles cuentan como «sin el mod»: el juego tampoco los lee y los rehace; Instalar es quien lo dice (ConfigIlegible).
    /// </summary>
    public static Situacion Mirar(string? carpeta)
    {
        Paquete paquete = Paquete.Leer();
        var s = new Situacion { Carpeta = SinComillas(carpeta), VersionMod = paquete.Version, VersionProbada = paquete.Juego };
        if (s.Carpeta.Length == 0) { return s; }
        if (Raiz(carpeta) is not string raiz)
        {
            s.Estado = Estado.NoEsElJuego;
            return s;
        }
        s.Carpeta = raiz;
        s.VersionJuego = VersionDelJuego(raiz);
        s.JuegoProbado = Comparar(s.VersionJuego, paquete.Juego) == 0;
        s.JuegoViejo = s.VersionJuego is not null && Comparar(s.VersionJuego, paquete.Juego) < 0;
        s.JuegoAbierto = JuegoAbierto(raiz);
        s.SePuedeEscribir = SePuedeEscribir(raiz);

        string mod = Path.Combine(raiz, CarpetaMod);
        bool hayMod = Disco.Archivos(mod, seguirSiHayEnlaces: true).Any();
        s.VersionInstalada = VersionDe(Disco.Leer(Path.Combine(mod, Paquete.Lista)));
        int? edad = Comparar(s.VersionInstalada, paquete.Version);
        if (hayMod && edad is null or 0)
        {
            s.Faltan = paquete.Archivos.Keys.Where(a => Disco.Leer(Path.Combine(mod, a)) is not byte[] b || Disco.Huella(b) != paquete.Huellas[a]).ToList();
        }

        bool estrenado = false;
        if (Disco.Leer(Path.Combine(raiz, Config)) is byte[] config)
        {
            estrenado = true;
            try
            {
                Ajustes a = Ajustes.Leer(config);
                estrenado = !a.SinEstrenar;
                s.Activo = a.Activo;
            }
            catch (Fallo f) when (f.Motivo == Motivo.ConfigIlegible) { }
        }

        s.Estado = !estrenado ? Estado.NuncaAbierto
            : !hayMod ? Estado.SinInstalar
            : edad > 0 ? Estado.VersionMasNueva
            : edad < 0 ? Estado.VersionVieja
            : s.Faltan.Count > 0 ? Estado.Incompleto
            : s.Activo ? Estado.Instalado
            : Estado.Apagado;
        return s;
    }

    /// <summary>
    /// Deja el mod entero y activo, venga de donde venga: sin instalar, viejo, incompleto o apagado. Si el juego no se ha estrenado,
    /// solo copia la carpeta (ver <see cref="Ajustes.SinEstrenar"/>) y Mirar sigue diciendo NuncaAbierto.
    /// </summary>
    public static void Instalar(string carpeta, Action<Paso>? avance)
    {
        string raiz = RaizObligada(carpeta);
        Paquete paquete = Paquete.Leer();
        using var turno = new Turno(raiz);
        Cerrado(raiz);
        SinEnlaces(raiz);
        Dictionary<string, byte[]> puestos = Puestos(raiz);
        puestos.TryGetValue(Path.Combine(CarpetaMod, Paquete.Lista), out byte[]? lista);
        if (Comparar(VersionDe(lista), paquete.Version) > 0)
        {
            throw new Fallo(Motivo.Otro, $"Ya hay una version mas nueva ({VersionDe(lista)}) que la de este instalador ({paquete.Version}).", Path.Combine(raiz, CarpetaMod));
        }

        var tareas = new List<Tarea>();
        var delPaquete = new HashSet<string>(paquete.Orden.Select(a => Path.Combine(CarpetaMod, a.Key)), StringComparer.OrdinalIgnoreCase);
        // Lo que sobra se quita antes: una version vieja pudo tener un archivo donde ahora va una carpeta.
        tareas.AddRange(puestos.Where(p => !delPaquete.Contains(p.Key)).Select(p => new Tarea(p.Key, p.Value, null)));
        foreach (KeyValuePair<string, byte[]> a in paquete.Orden)
        {
            string rel = Path.Combine(CarpetaMod, a.Key);
            puestos.TryGetValue(rel, out byte[]? antes);
            tareas.Add(new Tarea(rel, antes, a.Value));
        }

        // La linea va lo ultimo: el juego no debe encontrar activo un mod a medio copiar.
        bool activar = false;
        string rutaConfig = Path.Combine(raiz, Config);
        if (Disco.Leer(rutaConfig) is byte[] config)
        {
            Ajustes ajustes = Ajustes.Leer(config, rutaConfig);
            activar = !ajustes.SinEstrenar;
            if (activar) { tareas.Add(new Tarea(Config, config, ajustes.Poner())); }
        }

        Obra.Hacer(raiz, tareas, avance, () =>
        {
            Dictionary<string, byte[]> queda = Puestos(raiz);
            string? mal = queda.Keys.FirstOrDefault(q => !delPaquete.Contains(q))
                ?? paquete.Huellas.Where(h => !queda.TryGetValue(Path.Combine(CarpetaMod, h.Key), out byte[]? b) || Disco.Huella(b) != h.Value)
                    .Select(h => Path.Combine(CarpetaMod, h.Key)).FirstOrDefault();
            if (mal is not null) { throw new Fallo(Motivo.NoSePudoComprobar, "La carpeta del mod no quedo igual que la del paquete: " + mal, Path.Combine(raiz, mal)); }
            if (activar) { ComprobarAjustes(rutaConfig, activo: true); }
        });
    }

    /// <summary>
    /// Quita la carpeta del mod, sea de la version que sea o este incompleta, y su linea. Partidas, campanas, serversettings*.xml y
    /// Data\*_lan.xml no se tocan.
    /// </summary>
    public static void Desinstalar(string carpeta, Action<Paso>? avance)
    {
        string raiz = RaizObligada(carpeta);
        using var turno = new Turno(raiz);
        Cerrado(raiz);
        SinEnlaces(raiz);
        var tareas = new List<Tarea>();
        string rutaConfig = Path.Combine(raiz, Config);
        byte[]? config = Disco.Leer(rutaConfig);
        // La linea, lo primero: por el mismo motivo por el que al instalar va lo ultimo.
        if (config is not null && Ajustes.Leer(config, rutaConfig) is { Veces: > 0 } ajustes)
        {
            tareas.Add(new Tarea(Config, config, Respaldos.ConfigDeAntes(raiz, config) ?? ajustes.Quitar()));
        }
        tareas.AddRange(Puestos(raiz).Select(p => new Tarea(p.Key, p.Value, null)));
        Obra.Hacer(raiz, tareas, avance, () =>
        {
            if (Puestos(raiz).Keys.FirstOrDefault() is string queda)
            {
                throw new Fallo(Motivo.NoSePudoComprobar, "Sigue habiendo archivos en la carpeta del mod: " + queda, Path.Combine(raiz, queda));
            }
            if (config is not null) { ComprobarAjustes(rutaConfig, activo: false); }
        });
    }

    /// <summary>
    /// El juego o su servidor, abiertos DESDE esa carpeta: puede haber otras copias en el equipo. Si no se puede saber de donde es
    /// un proceso con ese nombre, cuenta: el juego reescribe sus ajustes al cerrarse y se llevaria nuestra linea.
    /// </summary>
    public static bool JuegoAbierto(string carpeta)
    {
        string real = Disco.Real(Raiz(carpeta) ?? SinComillas(carpeta));
        foreach (string nombre in new[] { "Barotrauma", "DedicatedServer" })
        {
            foreach (Process p in Process.GetProcessesByName(nombre))
            {
                using (p)
                {
                    if (!Disco.RutaDelProceso(p.Id, out string? exe)) { continue; }
                    if (exe is null || Disco.Dentro(Disco.Real(Path.GetDirectoryName(exe)!), real)) { return true; }
                }
            }
        }
        return false;
    }

    /// <summary>Abre el juego: por Steam si la carpeta es de una biblioteca suya; si no, el ejecutable.</summary>
    public static void Jugar(string carpeta)
    {
        string raiz = RaizObligada(carpeta);
        try { Process.Start(ComoSeJuega(raiz))?.Dispose(); }
        // Una biblioteca de Steam copiada a un equipo sin Steam: nadie atiende «steam://».
        catch (Exception e) when (e is Win32Exception or FileNotFoundException)
        {
            try { Process.Start(ElEjecutable(raiz))?.Dispose(); }
            catch (Exception otra) when (otra is Win32Exception or FileNotFoundException)
            {
                throw new Fallo(Motivo.Otro, "Windows no abre el juego: " + otra.Message, Path.Combine(raiz, "Barotrauma.exe"), null, otra);
            }
        }
    }

    internal static ProcessStartInfo ComoSeJuega(string raiz)
    {
        string? comun = Path.GetDirectoryName(raiz), steamapps = comun is null ? null : Path.GetDirectoryName(comun);
        bool deSteam = comun is not null && steamapps is not null
            && Path.GetFileName(comun).Equals("common", StringComparison.OrdinalIgnoreCase)
            && string.Equals(CarpetaSegunSteam(steamapps), Path.GetFileName(raiz), StringComparison.OrdinalIgnoreCase);
        return deSteam ? new ProcessStartInfo("steam://rungameid/" + AppId) { UseShellExecute = true } : ElEjecutable(raiz);
    }

    private static ProcessStartInfo ElEjecutable(string raiz)
        => new(Path.Combine(raiz, "Barotrauma.exe")) { WorkingDirectory = raiz, UseShellExecute = true };

    // ---- Encontrar el juego ----

    /// <summary>Donde Steam dice que esta; si no lo dice, en las bibliotecas de siempre de cada disco. Null si no aparece.</summary>
    public static string? BuscarJuego()
    {
        var steam = new List<string>();
        foreach ((RegistryKey clave, string ruta, string valor) in new[]
        {
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath"),
            (Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
        })
        {
            try
            {
                using RegistryKey? k = clave.OpenSubKey(ruta);
                if (k?.GetValue(valor) is string s && s.Length > 0) { steam.Add(s); }
            }
            catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { }
        }
        var discos = new List<string>();
        foreach (DriveInfo d in DriveInfo.GetDrives())
        {
            // Las unidades de red pueden tardar medio minuto en contestar que no estan.
            if (d.DriveType is DriveType.Fixed or DriveType.Removable && d.IsReady) { discos.Add(d.RootDirectory.FullName); }
        }
        return Buscar(steam, discos);
    }

    internal static string? Buscar(IEnumerable<string> steam, IEnumerable<string> discos)
    {
        var bibliotecas = new List<string>();
        void Apuntar(string b)
        {
            try
            {
                b = Path.GetFullPath(b);
                // «D:\» se queda con su barra: «D:steamapps» seria la carpeta en la que este el instalador, no la raiz.
                if (b.Length > 3) { b = b.TrimEnd('\\'); }
                b = char.ToUpperInvariant(b[0]) + b.Substring(1);
                if (Directory.Exists(Path.Combine(b, "steamapps")) && !bibliotecas.Contains(b, StringComparer.OrdinalIgnoreCase)) { bibliotecas.Add(b); }
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { }
        }

        foreach (string s in steam)
        {
            Apuntar(s);
            // «"path" "D:\\Juegos"» en las de ahora; «"1" "D:\\Juegos"» en las de antes de 2021. Clave y valor van en la misma linea.
            foreach (Match m in Regex.Matches(Texto(s, @"steamapps\libraryfolders.vdf"), "\"(?:path|\\d+)\"[ \\t]+\"((?:[^\"\\\\]|\\\\.)+)\""))
            {
                Apuntar(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
        }
        foreach (string d in discos)
        {
            foreach (string c in new[] { "SteamLibrary", "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam", @"Games\Steam", @"Games\SteamLibrary", @"Juegos\Steam", @"Juegos\SteamLibrary" })
            {
                Apuntar(Path.Combine(d, c));
            }
        }

        // Primero donde Steam lo da por instalado: una carpeta «Barotrauma» suelta puede ser el resto de una biblioteca vieja.
        return bibliotecas.Select(b => (Biblioteca: b, Nombre: CarpetaSegunSteam(Path.Combine(b, "steamapps"))))
            .OrderBy(x => x.Nombre is null)
            .Select(x => Path.Combine(x.Biblioteca, @"steamapps\common", x.Nombre ?? "Barotrauma"))
            .FirstOrDefault(EsElJuego);
    }

    private static string? CarpetaSegunSteam(string steamapps)
    {
        Match m = Regex.Match(Texto(steamapps, $"appmanifest_{AppId}.acf"), "\"installdir\"\\s+\"([^\"\\\\/:]+)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string Texto(string carpeta, string archivo)
    {
        try
        {
            string ruta = Path.Combine(carpeta, archivo);
            return File.Exists(ruta) ? File.ReadAllText(ruta) : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return ""; }
    }

    // ---- Reconocer lo que hay ----

    internal static bool EsElJuego(string carpeta)
        => File.Exists(Path.Combine(carpeta, "Barotrauma.exe")) && File.Exists(Path.Combine(carpeta, @"Content\ContentPackages\Vanilla.xml"));

    /// <summary>«Copiar como ruta de acceso» la da entre comillas.</summary>
    private static string SinComillas(string? dada) => (dada ?? "").Trim().Trim('"').Trim();

    /// <summary>La carpeta del juego a partir de lo que se escribio: ella misma, Barotrauma.exe, LocalMods o la del propio mod.</summary>
    internal static string? Raiz(string? dada)
    {
        string limpia = SinComillas(dada);
        if (limpia.Length == 0) { return null; }
        try
        {
            string completa = Path.GetFullPath(limpia);
            if (completa.Length > 3) { completa = completa.TrimEnd('\\'); }
            if (!Directory.Exists(completa) && !File.Exists(completa)) { return null; }
            string? c = completa;
            for (int subir = 0; subir < 3 && c is not null; subir++, c = Path.GetDirectoryName(c))
            {
                if (EsElJuego(c)) { return c; }
            }
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException or SecurityException) { }
        return null;
    }

    private static string RaizObligada(string carpeta)
        => Raiz(carpeta) ?? throw new Fallo(Motivo.NoEsElJuego, "En esa carpeta no estan Barotrauma.exe y Content\\ContentPackages\\Vanilla.xml.", SinComillas(carpeta));

    internal static void Cerrado(string raiz)
    {
        if (JuegoAbierto(raiz)) { throw new Fallo(Motivo.JuegoAbierto, "Hay un Barotrauma.exe o DedicatedServer.exe abierto desde esta carpeta.", raiz); }
    }

    /// <summary>A traves de un enlace se escribiria o se borraria en otra carpeta, que puede ser de otra cosa.</summary>
    private static void SinEnlaces(string raiz)
    {
        foreach (string r in new[] { "LocalMods", CarpetaMod, Config, CarpetaRespaldos })
        {
            string ruta = Path.Combine(raiz, r);
            if (Disco.EsEnlace(ruta)) { throw Disco.PorEnlace(ruta); }
        }
    }

    /// <summary>Todo lo que hay en la carpeta del mod, relativo a la del juego.</summary>
    private static Dictionary<string, byte[]> Puestos(string raiz)
    {
        var d = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (string f in Disco.Archivos(Path.Combine(raiz, CarpetaMod), seguirSiHayEnlaces: false))
        {
            if (Disco.Leer(f) is byte[] b) { d[f.Substring(raiz.TrimEnd('\\').Length + 1)] = b; }
        }
        return d;
    }

    private static void ComprobarAjustes(string ruta, bool activo)
    {
        if (Disco.Leer(ruta) is not byte[] b || Ajustes.Leer(b, ruta).Veces != (activo ? 1 : 0))
        {
            throw new Fallo(Motivo.NoSePudoComprobar, "El mod no quedo " + (activo ? "en" : "fuera de") + " la lista de activos.", ruta);
        }
    }

    private static string? VersionDe(byte[]? lista)
    {
        if (lista is null) { return null; }
        try
        {
            using XmlReader r = XmlReader.Create(new MemoryStream(lista), Ajustes.Lectura);
            r.MoveToContent();
            return r.GetAttribute("modversion") is string v && v.Trim().Length > 0 ? v.Trim() : null;
        }
        catch (XmlException) { return null; }
    }

    private static string? VersionDelJuego(string raiz)
    {
        foreach (string f in new[] { "Barotrauma.dll", "Barotrauma.exe" })
        {
            string ruta = Path.Combine(raiz, f);
            if (!File.Exists(ruta)) { continue; }
            FileVersionInfo v = FileVersionInfo.GetVersionInfo(ruta);
            if ((v.FileMajorPart | v.FileMinorPart | v.FileBuildPart | v.FilePrivatePart) != 0)
            {
                return $"{v.FileMajorPart}.{v.FileMinorPart}.{v.FileBuildPart}.{v.FilePrivatePart}";
            }
        }
        return null;
    }

    /// <summary>1.0 y 1.0.0.0 son la misma. Null si alguna de las dos no se entiende.</summary>
    internal static int? Comparar(string? a, string? b)
    {
        static Version? Leer(string? v)
        {
            Match m = Regex.Match(v ?? "", @"^\s*v?(\d{1,9})(?:\.(\d{1,9}))?(?:\.(\d{1,9}))?(?:\.(\d{1,9}))?", RegexOptions.IgnoreCase);
            int Parte(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            return m.Success ? new Version(Parte(1), Parte(2), Parte(3), Parte(4)) : null;
        }
        return Leer(a) is Version x && Leer(b) is Version y ? x.CompareTo(y) : null;
    }

    /// <summary>Se pregunta a Windows abriendo para escribir, sin escribir nada.</summary>
    private static bool SePuedeEscribir(string raiz)
    {
        string mod = Path.Combine(raiz, CarpetaMod), config = Path.Combine(raiz, Config);
        return new[] { raiz, Path.Combine(raiz, "LocalMods"), mod }.Where(Directory.Exists).All(c => Disco.ProbarCarpeta(c) == 0)
            && Disco.Archivos(mod, seguirSiHayEnlaces: true).Concat(new[] { config }.Where(File.Exists)).All(f => Disco.ProbarArchivo(f, soloParaNosotros: false) == 0);
    }
}

/// <summary>Un archivo que comprobar y, si Antes y Despues difieren, que cambiar. Null: no existe.</summary>
internal sealed class Tarea
{
    public Tarea(string rel, byte[]? antes, byte[]? despues)
    {
        Rel = rel;
        Antes = antes;
        Despues = despues;
    }

    public string Rel { get; }
    public byte[]? Antes { get; }
    public byte[]? Despues { get; }
    public bool Cambia => !Disco.Iguales(Antes, Despues);
}

/// <summary>Hace todos los cambios o ninguno.</summary>
internal static class Obra
{
    /// <summary>Solo para las pruebas: lo que haria un antivirus con un archivo recien escrito.</summary>
    internal static Action<string>? RecienEscrito = null;

    public static void Hacer(string raiz, IReadOnlyList<Tarea> tareas, Action<Paso>? avance, Action comprobar)
    {
        List<Tarea> cambios = tareas.Where(t => t.Cambia).ToList();
        Ensayar(raiz, cambios);

        string? respaldo = null;
        string ruta = raiz;
        var hechos = new Stack<Tarea>();
        var creadas = new Stack<string>();
        try
        {
            if (cambios.Any(c => c.Antes is not null))
            {
                respaldo = Respaldos.Sitio(raiz);
                Respaldos.Crear(respaldo, cambios, creadas);
            }
            for (int i = 0; i < tareas.Count; i++)
            {
                Tarea t = tareas[i];
                ruta = Path.Combine(raiz, t.Rel);
                if (t.Cambia)
                {
                    // Pudo abrirse mientras copiabamos, y al cerrarse escribiria sus ajustes encima de los nuestros.
                    if (t.Rel == Motor.Config) { Motor.Cerrado(raiz); }
                    hechos.Push(t);
                    if (t.Despues is null) { Disco.Quitar(ruta); }
                    else
                    {
                        Disco.CrearCarpeta(Path.GetDirectoryName(ruta)!, creadas);
                        Disco.Escribir(ruta, t.Despues);
                    }
                    RecienEscrito?.Invoke(ruta);
                }
                if (!Disco.Iguales(Disco.Leer(ruta), t.Despues)) { throw new Fallo(Motivo.NoSePudoComprobar, "Al releerlo no es lo que se escribio: " + t.Rel, ruta); }
                if (i == tareas.Count - 1) { comprobar(); }
                Avisar(avance, i + 1, tareas.Count, t.Rel);
            }
            if (tareas.Count == 0) { comprobar(); }
        }
        catch (Exception e)
        {
            Fallo f = Disco.ComoFallo(e, ruta);
            var pegados = new List<string>();
            // Uno que no se pueda devolver no impide devolver los demas.
            while (hechos.Count > 0)
            {
                Tarea t = hechos.Pop();
                if (!Devolver(Path.Combine(raiz, t.Rel), t.Antes)) { pegados.Add(t.Rel); }
            }
            // Con algo sin devolver, la copia es lo unico que queda de ello.
            if (respaldo is not null && pegados.Count == 0) { Respaldos.Borrar(respaldo); }
            while (creadas.Count > 0) { Disco.QuitarSiVacia(creadas.Pop()); }
            throw new Fallo(f.Motivo, f.Message, f.Ruta, pegados, e);
        }

        // De aqui en adelante el trabajo esta hecho: que no se pueda limpiar algo no es un fallo.
        Disco.QuitarVacias(Path.Combine(raiz, Motor.CarpetaMod));
        if (respaldo is not null) { Respaldos.Podar(raiz, respaldo); }
    }

    /// <summary>Todo lo que podria impedirlo, mirado antes de cambiar nada.</summary>
    private static void Ensayar(string raiz, List<Tarea> cambios)
    {
        if (cambios.Count == 0) { return; }
        var carpetas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Apuntar(string? c)
        {
            while (c is not null && !Directory.Exists(c)) { c = Path.GetDirectoryName(c); }
            if (c is not null) { carpetas.Add(c); }
        }

        foreach (Tarea t in cambios)
        {
            string ruta = Path.Combine(raiz, t.Rel);
            Apuntar(Path.GetDirectoryName(ruta));
            if (t.Antes is null) { continue; }
            Apuntar(Path.Combine(raiz, Motor.CarpetaRespaldos));
            // Un antivirus lo suelta en un momento; un programa que lo tenga abierto, no.
            int error = 0;
            for (int intento = 0; intento < 5 && (error = Disco.ProbarArchivo(ruta, soloParaNosotros: true)) != 0; intento++) { Thread.Sleep(100); }
            if (error != 0) { throw Disco.ComoFallo(error, ruta); }
        }
        foreach (string c in carpetas)
        {
            int error = Disco.ProbarCarpeta(c);
            if (error != 0) { throw Disco.ComoFallo(error, c); }
        }
        const long Holgura = 1024 * 1024;
        long falta = cambios.Sum(t => (long)(t.Antes?.Length ?? 0) + (t.Despues?.Length ?? 0)) + Holgura, libre = Motor.EspacioLibre(raiz);
        if (libre < falta) { throw new Fallo(Motivo.SinEspacio, $"Hacen falta {falta} bytes y quedan {libre}.", raiz); }
    }

    private static bool Devolver(string ruta, byte[]? antes)
    {
        try
        {
            if (!Disco.Iguales(Disco.Leer(ruta), antes))
            {
                if (antes is null) { Disco.Quitar(ruta); }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ruta)!);
                    Disco.Escribir(ruta, antes);
                }
            }
            Disco.LimpiarRestos(ruta);
            return Disco.Iguales(Disco.Leer(ruta), antes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Fallo) { return false; }
    }

    private static void Avisar(Action<Paso>? avance, int hecho, int total, string que)
    {
        // La ventana pudo cerrarse a la mitad: eso no es motivo para dejar el juego a medias.
        try { avance?.Invoke(new Paso { Hecho = hecho, Total = total, Que = que }); }
        catch (Exception) { }
    }
}

/// <summary>
/// Lo que se cambia o se quita, en Respaldos-BarotraumaLAN\fecha-hora\ con la misma ruta que en el juego. Cada copia lleva
/// respaldo.txt con lo que contiene: solo se borra lo que consta ahi, nunca lo que otra persona haya dejado en la carpeta.
/// </summary>
internal static class Respaldos
{
    internal const int Maximo = 5;
    internal const string Indice = "respaldo.txt";
    private const string Firma = "Barotrauma LAN - Instalar";

    /// <summary>
    /// Sin el tope de 260 letras de Windows: la copia de un archivo tiene la ruta unas 40 mas larga que el archivo. Con el juego en una
    /// carpeta de 145 o mas se instalaba bien y despues, sin poder hacer la copia, no se podia ni actualizar ni quitar.
    /// </summary>
    private static string Todas(string raiz)
    {
        string todas = Path.Combine(raiz, Motor.CarpetaRespaldos);
        return todas.StartsWith(@"\\?\", StringComparison.Ordinal) ? todas : todas.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + todas.Substring(2) : @"\\?\" + todas;
    }

    /// <summary>Una carpeta que aun no existe, con la fecha y hora.</summary>
    public static string Sitio(string raiz)
    {
        string primera = Path.Combine(Todas(raiz), DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)), copia = primera;
        for (int n = 2; Directory.Exists(copia); n++) { copia = primera + "-" + n; }
        return copia;
    }

    public static void Crear(string copia, IEnumerable<Tarea> cambios, Stack<string> creadas)
    {
        Disco.CrearCarpeta(copia, creadas);
        List<Tarea> viejos = cambios.Where(c => c.Antes is not null).ToList();
        var indice = new List<string> { Firma, "Lo que habia antes de un cambio. Para volver atras: cierra el juego y copia esto encima de su carpeta." };
        indice.AddRange(viejos.Select(c => Disco.Huella(c.Antes!) + "  " + c.Rel));
        // El indice va primero: si se corta la luz a la mitad, la copia sigue siendo reconocible.
        Disco.Escribir(Path.Combine(copia, Indice), Encoding.UTF8.GetBytes(string.Join("\r\n", indice) + "\r\n"));
        foreach (Tarea c in viejos)
        {
            string destino = Path.Combine(copia, c.Rel);
            Disco.CrearCarpeta(Path.GetDirectoryName(destino)!, creadas);
            Disco.Escribir(destino, c.Antes!);
        }
    }

    /// <summary>
    /// Los ajustes tal como estaban, si lo unico que ha cambiado desde entonces es nuestra linea. Quitarla del texto deja lo mismo que
    /// escribiria el juego, pero no puede saber si alguien lo tenia escrito de otra manera; la copia, si.
    /// </summary>
    public static byte[]? ConfigDeAntes(string raiz, byte[] ahora)
    {
        foreach (string copia in Nuestras(raiz))
        {
            try
            {
                if (Disco.Leer(Path.Combine(copia, Motor.Config)) is byte[] b && Ajustes.Leer(b) is { Veces: 0 } a && Disco.Iguales(a.Poner(), ahora)) { return b; }
            }
            catch (Fallo) { }
        }
        return null;
    }

    public static void Podar(string raiz, string reciente)
    {
        foreach (string copia in Nuestras(raiz).Where(c => !c.Equals(reciente, StringComparison.OrdinalIgnoreCase)).Skip(Maximo - 1)) { Borrar(copia); }
    }

    public static void Borrar(string copia)
    {
        try
        {
            string indice = Path.Combine(copia, Indice);
            var suyos = new HashSet<string>(Contenido(indice).Select(r => Path.Combine(copia, r)), StringComparer.OrdinalIgnoreCase);
            foreach (string f in Disco.Archivos(copia, seguirSiHayEnlaces: false).Where(suyos.Contains).ToList()) { Disco.Quitar(f); }
            // La copia pudo cortarse a medio escribir un archivo.
            foreach (string f in suyos) { Disco.LimpiarRestos(f); }
            Disco.Quitar(indice);
            Disco.QuitarVacias(copia);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Fallo) { }
    }

    /// <summary>Las que hizo este programa, de la mas reciente a la mas vieja.</summary>
    private static List<string> Nuestras(string raiz)
    {
        string todas = Todas(raiz);
        if (!Directory.Exists(todas) || Disco.EsEnlace(todas)) { return new(); }
        string[] carpetas;
        // Sin poder mirarlas se puede quitar el mod igual, y al acabar no se borra ninguna.
        try { carpetas = Directory.GetDirectories(todas); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
        return carpetas
            .Select(c => (Ruta: c, Nombre: Regex.Match(Path.GetFileName(c), @"^(\d{8}-\d{6})(?:-(\d{1,6}))?$")))
            .Where(c => c.Nombre.Success && !Disco.EsEnlace(c.Ruta) && Lineas(Path.Combine(c.Ruta, Indice)).FirstOrDefault() == Firma)
            .OrderByDescending(c => c.Nombre.Groups[1].Value, StringComparer.Ordinal)
            .ThenByDescending(c => c.Nombre.Groups[2].Success ? int.Parse(c.Nombre.Groups[2].Value) : 1)
            .Select(c => c.Ruta).ToList();
    }

    private static IEnumerable<string> Contenido(string indice)
        => Lineas(indice).Select(l => Regex.Match(l, "^[0-9A-F]{64}  (.+)$")).Where(m => m.Success).Select(m => m.Groups[1].Value).Where(Paquete.RutaSana);

    private static string[] Lineas(string indice)
    {
        try { return Disco.Leer(indice) is byte[] b ? Encoding.UTF8.GetString(b).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None) : Array.Empty<string>(); }
        catch (Fallo) { return Array.Empty<string>(); }
    }
}

/// <summary>El mod que lleva dentro el instalador.</summary>
internal sealed class Paquete
{
    internal const string Lista = "filelist.xml";
    internal const string Zip = "BaroLan.Mod.zip", HuellaZip = "BaroLan.Mod.sha256";

    /// <summary>Ruta dentro de la carpeta del mod (con \) y contenido. filelist.xml va el ultimo: es lo que lee el juego para saber que hay un mod.</summary>
    public List<KeyValuePair<string, byte[]>> Orden { get; } = new();
    public Dictionary<string, byte[]> Archivos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Huellas { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string Version { get; private set; } = "";
    /// <summary>La version del juego con la que se probo.</summary>
    public string Juego { get; private set; } = "";

    public static Paquete Leer()
    {
        try
        {
            byte[] zip = Entero(Motor.Recurso(Zip)) ?? throw new InvalidDataException("El instalador no lleva el mod dentro.");
            // El lector de zip de .NET Framework no comprueba el CRC de lo que saca.
            if (Entero(Motor.Recurso(HuellaZip)) is byte[] h && !Encoding.ASCII.GetString(h).Trim().Equals(Disco.Huella(zip), StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("El mod que lleva dentro el instalador no es el que se compilo.");
            }
            return Abrir(zip);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or XmlException or NotSupportedException or ArgumentException)
        {
            throw new Fallo(Motivo.PaqueteDanado, e.Message, null, null, e);
        }
    }

    private static Paquete Abrir(byte[] zip)
    {
        var leidos = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        using (var z = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry e in z.Entries)
            {
                string rel = e.FullName.Replace('/', '\\');
                if (rel.EndsWith("\\", StringComparison.Ordinal) && RutaSana(rel.TrimEnd('\\'))) { continue; }
                if (!RutaSana(rel) || leidos.ContainsKey(rel)) { throw new InvalidDataException("Ruta que no vale dentro del paquete: " + e.FullName); }
                leidos.Add(rel, Entero(e.Open())!);
            }
        }
        if (!leidos.TryGetValue(Lista, out byte[]? lista)) { throw new InvalidDataException("Al paquete le falta " + Lista); }

        var p = new Paquete();
        using (XmlReader r = XmlReader.Create(new MemoryStream(lista), Ajustes.Lectura))
        {
            r.MoveToContent();
            if (r.GetAttribute("name") != Motor.NombreMod) { throw new InvalidDataException("El paquete no es el de " + Motor.NombreMod); }
            p.Version = r.GetAttribute("modversion") ?? "";
            p.Juego = r.GetAttribute("gameversion") ?? "";
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.Element && r.GetAttribute("file") is string f && !leidos.ContainsKey(f.Replace("%ModDir%/", "").Replace('/', '\\')))
                {
                    throw new InvalidDataException($"{Lista} nombra un archivo que no esta: {f}");
                }
            }
        }
        if (Motor.Comparar(p.Version, p.Juego) is null) { throw new InvalidDataException("El paquete no dice su version."); }
        foreach (KeyValuePair<string, byte[]> a in leidos.OrderBy(a => a.Key.Equals(Lista, StringComparison.OrdinalIgnoreCase)).ThenBy(a => a.Key, StringComparer.OrdinalIgnoreCase))
        {
            p.Archivos.Add(a.Key, a.Value);
            p.Orden.Add(a);
            p.Huellas.Add(a.Key, Disco.Huella(a.Value));
        }
        return p;
    }

    /// <summary>Que se quede dentro de su carpeta: ni «..», ni rutas completas, ni nombres que Windows entiende de otra manera.</summary>
    internal static bool RutaSana(string rel)
        => rel.Length > 0 && rel.Split('\\').All(p => p.Length > 0 && p.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !p.EndsWith(".", StringComparison.Ordinal)
            && !p.EndsWith(" ", StringComparison.Ordinal) && !Regex.IsMatch(p, @"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase));

    private static byte[]? Entero(Stream? s)
    {
        if (s is null) { return null; }
        using (s)
        {
            var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
    }
}

/// <summary>
/// config_player.xml, donde el juego guarda sus ajustes y la lista de mods activos. Se lee con un lector XML para saber donde esta cada
/// cosa y se cambia el texto: volver a escribir el documento entero cambiaria lo que no es nuestro.
/// </summary>
internal sealed class Ajustes
{
    internal const string Linea = "LocalMods/Barotrauma LAN/filelist.xml";
    /// <summary>Las mismas reglas que el juego (XMLExtensions.ReaderSettings).</summary>
    internal static readonly XmlReaderSettings Lectura = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private sealed class Nodo
    {
        public string Nombre = "";
        /// <summary>Inicio: su «menor que». FinAbre: tras la etiqueta de apertura. Cierre: el «menor que» de la de cierre. Fin: tras ella.</summary>
        public int Inicio, FinAbre, Cierre, Fin;
        public bool Vacio;
        public readonly List<Nodo> Hijos = new();
        // El juego busca nombres de elementos y de atributos sin mirar las mayusculas, y se queda con el primero.
        public readonly Dictionary<string, string> Atributos = new(StringComparer.OrdinalIgnoreCase);
        public Nodo? Hijo(string nombre) => Hijos.FirstOrDefault(h => h.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase));
        public string Atributo(string nombre) => Atributos.TryGetValue(nombre, out string? v) ? v : "";
    }

    private readonly byte[] bytes;
    private readonly int marca;
    private readonly Encoding letras;
    private readonly string texto;
    private readonly string salto;
    private readonly Nodo raiz;

    private Ajustes(byte[] bytes)
    {
        this.bytes = bytes;
        (letras, marca) = Codificacion(bytes);
        texto = letras.GetString(bytes, marca, bytes.Length - marca);
        // Si al volver a escribirlo no sale lo mismo, no se puede prometer que lo demas quede intacto.
        if (!Disco.Iguales(Codificar(texto), bytes)) { throw new XmlException("La codificacion del archivo no se reconoce."); }
        // Como lo lee el juego, desde los bytes; abajo se lee otra vez desde el texto para saber las posiciones.
        using (XmlReader r = XmlReader.Create(new MemoryStream(bytes), Lectura)) { while (r.Read()) { } }
        int n = texto.IndexOf('\n');
        salto = n > 0 && texto[n - 1] == '\r' ? "\r\n" : n >= 0 ? "\n" : texto.IndexOf('\r') >= 0 ? "\r" : "\r\n";
        raiz = Situar(texto);
    }

    public static Ajustes Leer(byte[] bytes, string? ruta = null)
    {
        // Las letras que no encajan en su codificacion salen como ArgumentException.
        try { return new Ajustes(bytes); }
        catch (Exception e) when (e is XmlException or ArgumentException or NotSupportedException)
        {
            throw new Fallo(Motivo.ConfigIlegible, e.Message, ruta, null, e);
        }
    }

    /// <summary>
    /// El juego cogera el mod: lo busca por la ruta y, si la linea no la trae, por el nombre (ContentPackageManager.cs:670-679). Dos
    /// veces no vale: el juego se cierra al cargar y desactiva todos los mods (ContentPackageManager.cs:220-230, Program.cs:145-165).
    /// </summary>
    public bool Activo => Veces == 1;
    public int Veces => Nuestras.Count();

    /// <summary>
    /// El juego nunca llego a preguntar el idioma. Escribir la linea ahora no serviria: por eso, sin config_player.xml, no se crea uno.
    /// Uno minimo se lee bien (cada ajuste que falta toma su valor de fabrica: GameSettings.cs:116-150), pero sin idioma el
    /// juego lo pregunta y guarda los ajustes (GameMain.cs:496-512) ANTES de leer la lista de mods (GameMain.cs:530): con cero mods
    /// cargados, escribe la lista vacia (GameSettings.cs:722-728) y nuestra linea se pierde sin que nadie lo note. Poner el idioma
    /// nosotros lo evitaria, pero le quitaria a la persona la pregunta. El juego escribe «None» si no se eligio y, si falta el
    /// atributo, tambien pregunta (StructSerialization.cs:120); vacio, no.
    /// </summary>
    public bool SinEstrenar => !raiz.Atributos.ContainsKey("language") || raiz.Atributo("language").Trim().Equals("None", StringComparison.OrdinalIgnoreCase);

    private IEnumerable<Nodo> Nuestras => raiz.Hijo("contentpackages")?.Hijo("regularpackages")?.Hijos.Where(EsNuestra) ?? Enumerable.Empty<Nodo>();

    private static bool EsNuestra(Nodo n)
    {
        if (!n.Nombre.Equals("package", StringComparison.OrdinalIgnoreCase)) { return false; }
        // La misma limpieza que ToolBox.CleanUpPathCrossPlatform.
        string ruta = Regex.Replace(n.Atributo("path").Replace('\\', '/'), "^file:", "", RegexOptions.IgnoreCase);
        ruta = Regex.Replace(ruta, "/{2,}", "/");
        return ruta.Length > 0 ? ruta.Equals(Linea, StringComparison.OrdinalIgnoreCase) : n.Atributo("name").Equals(Motor.NombreMod, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>El archivo con el mod activo, el ultimo de la lista. Si ya lo estaba, el mismo; si estaba repetido, queda la primera linea.</summary>
    public byte[] Poner()
    {
        if (Activo) { return bytes; }
        if (Veces > 1) { return Revisado(Dejar(1), activo: true); }
        Nodo? paquetes = raiz.Hijo("contentpackages"), lista = paquetes?.Hijo("regularpackages");
        // Cada linea con su nivel de sangrado, escrita como la escribe el juego: un atributo por linea.
        var nuestra = new List<(int Nivel, string Texto)> { (0, $"<!--{Motor.NombreMod}-->"), (0, "<package"), (1, $"path=\"{Linea}\" />") };
        if (lista is null)
        {
            nuestra = Envolver("regularpackages", nuestra);
            // Tras un fallo al cargar, el juego quita la seccion entera (Program.cs:152-164).
            if (paquetes is null)
            {
                nuestra.InsertRange(0, new[] { (0, "<!--Vanilla-->"), (0, "<corepackage"), (1, "path=\"Content/ContentPackages/Vanilla.xml\" />") });
                nuestra = Envolver("contentpackages", nuestra);
            }
        }
        return Revisado(Meter(lista ?? paquetes ?? raiz, nuestra), activo: true);
    }

    /// <summary>El archivo sin nuestra linea y sin su comentario.</summary>
    public byte[] Quitar() => Revisado(Dejar(0), activo: false);

    private string Dejar(int cuantas)
    {
        Ajustes a = this;
        while (a.Nuestras.Skip(cuantas).FirstOrDefault() is Nodo n) { a = new Ajustes(Codificar(a.Sin(n))); }
        return a.texto;
    }

    private static List<(int, string)> Envolver(string nombre, List<(int Nivel, string Texto)> dentro)
        => dentro.Select(l => (l.Nivel + 1, l.Texto)).Prepend((0, $"<{nombre}>")).Append((0, $"</{nombre}>")).ToList();

    private string Meter(Nodo padre, List<(int Nivel, string Texto)> lineas)
    {
        string? sangria = Sangria(padre);
        string unidad = sangria?.IndexOf('\t') >= 0 ? "\t" : "  ";
        var cuerpo = new StringBuilder();
        foreach ((int nivel, string linea) in lineas)
        {
            if (sangria is not null) { cuerpo.Append(salto).Append(sangria).Append(string.Concat(Enumerable.Repeat(unidad, nivel + 1))); }
            else if (linea[0] != '<') { cuerpo.Append(' '); }
            cuerpo.Append(linea);
        }
        if (!padre.Vacio)
        {
            int donde = AntesDelBlanco(padre.Cierre, padre.FinAbre);
            return texto.Insert(donde, cuerpo.ToString());
        }
        // <regularpackages /> tiene que abrirse.
        int barra = AntesDelBlanco(padre.FinAbre - 2, padre.Inicio);
        if (sangria is not null) { cuerpo.Append(salto).Append(sangria); }
        return texto.Substring(0, barra) + ">" + cuerpo + "</" + padre.Nombre + ">" + texto.Substring(padre.FinAbre);
    }

    private string Sin(Nodo n)
    {
        Nodo lista = raiz.Hijo("contentpackages")!.Hijo("regularpackages")!;
        int desde = n.Inicio, previo = AntesDelBlanco(desde, lista.FinAbre);
        if (previo - 3 >= lista.FinAbre && string.CompareOrdinal(texto, previo - 3, "-->", 0, 3) == 0)
        {
            int abre = texto.LastIndexOf("<!--", previo - 3, StringComparison.Ordinal);
            if (abre >= lista.FinAbre && texto.Substring(abre + 4, previo - 3 - abre - 4).Trim().Equals(Motor.NombreMod, StringComparison.OrdinalIgnoreCase)) { desde = abre; }
        }
        desde = AntesDelBlanco(desde, lista.FinAbre);
        string detras = texto.Substring(n.Fin, lista.Cierre - n.Fin);
        // Sin mods, el juego la escribe cerrada.
        if (desde == lista.FinAbre && Sangria(lista) is string s && detras == salto + s)
        {
            return texto.Substring(0, AntesDelBlanco(lista.FinAbre - 1, lista.Inicio)) + " />" + texto.Substring(lista.Fin);
        }
        return texto.Remove(desde, n.Fin - desde);
    }

    /// <summary>Se comprueba antes de escribirlo: que se lea, que este como se quiere y que lo demas siga igual.</summary>
    private byte[] Revisado(string nuevo, bool activo)
    {
        byte[] b = Codificar(nuevo);
        var a = new Ajustes(b);
        if (a.Veces != (activo ? 1 : 0) || a.LoDemas() != LoDemas()) { throw new Fallo(Motivo.NoSePudoComprobar, "El cambio de " + Motor.Config + " no salio como debia."); }
        return b;
    }

    private string LoDemas()
    {
        var s = new StringBuilder();
        void Contar(Nodo n, int nivel)
        {
            bool mio = EsNuestra(n) || nivel is 1 or 2 && new[] { "contentpackages", "regularpackages", "corepackage" }.Contains(n.Nombre.ToLowerInvariant());
            if (!mio) { s.Append(nivel).Append('<').Append(n.Nombre).Append('>').Append(string.Join("\n", n.Atributos.Select(x => x.Key + "=" + x.Value))).Append('\n'); }
            foreach (Nodo h in n.Hijos) { Contar(h, nivel + 1); }
        }
        Contar(raiz, 0);
        return s.ToString();
    }

    /// <summary>Lo que hay delante del nodo en su linea, si es solo sangrado; null si comparte linea con otra cosa.</summary>
    private string? Sangria(Nodo n)
    {
        int i = n.Inicio;
        while (i > 0 && texto[i - 1] is ' ' or '\t') { i--; }
        return i == 0 || texto[i - 1] is '\n' or '\r' ? texto.Substring(i, n.Inicio - i) : null;
    }

    private int AntesDelBlanco(int donde, int minimo)
    {
        while (donde > minimo && texto[donde - 1] is ' ' or '\t' or '\r' or '\n') { donde--; }
        return donde;
    }

    private byte[] Codificar(string t)
    {
        byte[] cuerpo = letras.GetBytes(t), todo = new byte[marca + cuerpo.Length];
        Array.Copy(bytes, todo, marca);
        cuerpo.CopyTo(todo, marca);
        return todo;
    }

    private static (Encoding, int) Codificacion(byte[] b)
    {
        bool Empieza(params byte[] m) => b.Length >= m.Length && m.Select((x, i) => b[i] == x).All(x => x);
        if (Empieza(0xEF, 0xBB, 0xBF)) { return (new UTF8Encoding(false, true), 3); }
        if (Empieza(0xFF, 0xFE)) { return (new UnicodeEncoding(false, false, true), 2); }
        if (Empieza(0xFE, 0xFF)) { return (new UnicodeEncoding(true, false, true), 2); }
        Match m = Regex.Match(Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 200)), "^<\\?xml[^>]*?encoding\\s*=\\s*[\"']([A-Za-z0-9._-]+)[\"']");
        return (m.Success ? Encoding.GetEncoding(m.Groups[1].Value, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback) : new UTF8Encoding(false, true), 0);
    }

    private static Nodo Situar(string texto)
    {
        var lineas = new List<int> { 0 };
        for (int i = 0; i < texto.Length; i++)
        {
            if (texto[i] == '\n' || texto[i] == '\r' && (i + 1 == texto.Length || texto[i + 1] != '\n')) { lineas.Add(i + 1); }
        }

        Nodo? primero = null;
        var abiertos = new Stack<Nodo>();
        using XmlReader r = XmlReader.Create(new StringReader(texto), Lectura);
        var donde = (IXmlLineInfo)r;
        // El lector senala el nombre, justo detras de «<» o «</».
        int Posicion(string abre)
        {
            int i = lineas[donde.LineNumber - 1] + donde.LinePosition - 1 - abre.Length;
            if (i < 0 || string.CompareOrdinal(texto, i, abre + r.Name, 0, abre.Length + r.Name.Length) != 0) { throw new XmlException("No se encuentra la etiqueta " + r.Name); }
            return i;
        }
        while (r.Read())
        {
            if (r.NodeType == XmlNodeType.Element)
            {
                int i = Posicion("<");
                var n = new Nodo { Nombre = r.Name, Inicio = i, FinAbre = FinDeEtiqueta(texto, i), Vacio = r.IsEmptyElement };
                n.Cierre = n.Fin = n.FinAbre;
                while (r.MoveToNextAttribute()) { if (!n.Atributos.ContainsKey(r.Name)) { n.Atributos.Add(r.Name, r.Value); } }
                if (abiertos.Count > 0) { abiertos.Peek().Hijos.Add(n); }
                primero ??= n;
                if (!n.Vacio) { abiertos.Push(n); }
            }
            else if (r.NodeType == XmlNodeType.EndElement)
            {
                Nodo n = abiertos.Pop();
                n.Cierre = Posicion("</");
                n.Fin = FinDeEtiqueta(texto, n.Cierre);
            }
        }
        return primero ?? throw new XmlException("No tiene ningun elemento.");
    }

    private static int FinDeEtiqueta(string texto, int i)
    {
        // Dentro de un valor puede haber un «>».
        for (char comilla = '\0'; i < texto.Length; i++)
        {
            char c = texto[i];
            if (comilla != '\0') { if (c == comilla) { comilla = '\0'; } }
            else if (c is '"' or '\'') { comilla = c; }
            else if (c == '>') { return i + 1; }
        }
        throw new XmlException("Etiqueta sin cerrar.");
    }
}

/// <summary>Una sola ventana cambiando cada carpeta: dos a la vez se pisarian los ajustes y las copias.</summary>
internal sealed class Turno : IDisposable
{
    internal static int EsperaMs = 5000;
    private readonly Mutex mutex;

    public Turno(string raiz)
    {
        string nombre = @"Local\BaroLan.Instalador." + Disco.Huella(Encoding.UTF8.GetBytes(Disco.Real(raiz).ToUpperInvariant())).Substring(0, 32);
        // Sin permiso: la otra ventana se abrio como administrador.
        try { mutex = new Mutex(false, nombre); }
        catch (UnauthorizedAccessException e) { throw Ocupado(raiz, e); }
        bool mio;
        // La otra se cerro a la fuerza: el turno es nuestro, y Instalar parte siempre de lo que encuentra.
        try { mio = mutex.WaitOne(EsperaMs); }
        catch (AbandonedMutexException) { mio = true; }
        if (mio) { return; }
        mutex.Dispose();
        throw Ocupado(raiz, null);
    }

    private static Fallo Ocupado(string raiz, Exception? e) => new(Motivo.OtraVentana, "Otra ventana del instalador esta cambiando esta carpeta.", raiz, null, e);

    public void Dispose()
    {
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}

/// <summary>Archivos y carpetas, con los fallos de Windows traducidos a <see cref="Fallo"/>.</summary>
internal static class Disco
{
    private const string Nuevo = ".barolan-nuevo", Viejo = ".barolan-viejo";

    /// <summary>Null si no existe, o si es una carpeta. No estorba a quien lo tenga abierto.</summary>
    public static byte[]? Leer(string ruta)
    {
        for (int intento = 0; ; intento++)
        {
            try
            {
                using var s = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var m = new MemoryStream();
                s.CopyTo(m);
                return m.ToArray();
            }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException || Directory.Exists(ruta)) { return null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (intento == 4) { throw ComoFallo(e, ruta); }
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>
    /// Se escribe al lado y se cambia de golpe: si se corta la luz queda el de antes o el nuevo, nunca medio. Con copia intermedia,
    /// porque sin ella un fallo de ReplaceFile puede dejar el sitio vacio (ERROR_UNABLE_TO_MOVE_REPLACEMENT). Si falla, lo de al
    /// lado lo quita quien deshace, con LimpiarRestos.
    /// </summary>
    public static void Escribir(string ruta, byte[] contenido)
    {
        LimpiarRestos(ruta);
        // Una carpeta con el nombre del archivo, ya vacia: lo de dentro se quito antes, o se acaba de deshacer.
        QuitarVacias(ruta);
        using (var s = new FileStream(ruta + Nuevo, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            s.Write(contenido, 0, contenido.Length);
            s.Flush(true);
        }
        Insistir(() =>
        {
            if (File.Exists(ruta)) { File.Replace(ruta + Nuevo, ruta, ruta + Viejo, ignoreMetadataErrors: true); }
            else { File.Move(ruta + Nuevo, ruta); }
        });
        Quitar(ruta + Viejo);
    }

    public static void Quitar(string ruta) => Insistir(() => { if (File.Exists(ruta)) { File.Delete(ruta); } });

    public static void LimpiarRestos(string ruta)
    {
        Quitar(ruta + Nuevo);
        Quitar(ruta + Viejo);
    }

    /// <summary>Un antivirus o el indexador retienen un momento lo recien escrito.</summary>
    private static void Insistir(Action hacer)
    {
        for (int intento = 0; ; intento++)
        {
            try
            {
                hacer();
                return;
            }
            catch (Exception e) when (intento < 4 && e is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }

    public static void CrearCarpeta(string carpeta, Stack<string> creadas)
    {
        var faltan = new Stack<string>();
        for (string? c = carpeta; c is not null && !Directory.Exists(c); c = Path.GetDirectoryName(c)) { faltan.Push(c); }
        while (faltan.Count > 0)
        {
            creadas.Push(faltan.Peek());
            Directory.CreateDirectory(faltan.Pop());
        }
    }

    public static void QuitarSiVacia(string carpeta)
    {
        // Sin «recursive»: Windows se niega si dentro hay algo, y eso es lo que se quiere.
        try
        {
            Insistir(() =>
            {
                if (!Directory.Exists(carpeta) || Directory.EnumerateFileSystemEntries(carpeta).Any()) { return; }
                // Las carpetas con icono propio llevan «solo lectura», y asi no se dejan borrar.
                File.SetAttributes(carpeta, FileAttributes.Directory);
                Directory.Delete(carpeta);
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>La carpeta y las de dentro, si no tienen ningun archivo. No entra en enlaces.</summary>
    public static void QuitarVacias(string carpeta)
    {
        if (!Directory.Exists(carpeta) || EsEnlace(carpeta)) { return; }
        try { foreach (string c in Directory.GetDirectories(carpeta)) { QuitarVacias(c); } }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        QuitarSiVacia(carpeta);
    }

    /// <summary>Todos los archivos de dentro. A un enlace no se entra nunca: o se salta, o es un Fallo.</summary>
    public static IEnumerable<string> Archivos(string carpeta, bool seguirSiHayEnlaces)
    {
        if (!Directory.Exists(carpeta)) { yield break; }
        string[] entradas;
        try { entradas = Directory.GetFileSystemEntries(carpeta); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw ComoFallo(e, carpeta); }
        foreach (string e in entradas)
        {
            if (EsEnlace(e))
            {
                if (seguirSiHayEnlaces) { continue; }
                throw PorEnlace(e);
            }
            if (!Directory.Exists(e)) { yield return e; }
            else { foreach (string f in Archivos(e, seguirSiHayEnlaces)) { yield return f; } }
        }
    }

    public static bool EsEnlace(string ruta)
    {
        try { return (File.GetAttributes(ruta) & FileAttributes.ReparsePoint) != 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static Fallo PorEnlace(string ruta) => new(Motivo.Enlace, "Es un enlace a otra carpeta y no se toca lo que hay al otro lado.", ruta);

    public static bool Iguales(byte[]? a, byte[]? b) => a is null || b is null ? a is null && b is null : a.Length == b.Length && a.SequenceEqual(b);

    public static string Huella(byte[] b)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "");
    }

    public static bool Dentro(string ruta, string carpeta)
        => ruta.Equals(carpeta, StringComparison.OrdinalIgnoreCase) || ruta.StartsWith(carpeta.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    // ---- Fallos ----

    public static Fallo ComoFallo(Exception e, string ruta) => e switch
    {
        Fallo f => f,
        UnauthorizedAccessException or SecurityException => new Fallo(Motivo.SinPermiso, e.Message, ruta, null, e),
        IOException => new Fallo(Por(e.HResult & 0xFFFF), e.Message, ruta, null, e),
        _ => new Fallo(Motivo.Otro, e.GetType().Name + ": " + e.Message, ruta, null, e)
    };

    public static Fallo ComoFallo(int error, string ruta) => new(Por(error), new Win32Exception(error).Message, ruta);

    private static Motivo Por(int error) => error switch
    {
        5 or 19 => Motivo.SinPermiso,                               // ACCESS_DENIED, WRITE_PROTECT
        32 or 33 or 1175 or 1224 => Motivo.ArchivoOcupado,          // SHARING y LOCK_VIOLATION, UNABLE_TO_REMOVE_REPLACED, USER_MAPPED_FILE
        39 or 112 => Motivo.SinEspacio,                             // HANDLE_DISK_FULL, DISK_FULL
        _ => Motivo.Otro
    };

    // ---- Preguntas a Windows ----

    private const uint Borrar = 0x10000, LeerGenerico = 0x80000000, EscribirGenerico = 0x40000000, CrearArchivo = 0x2, CrearSubcarpeta = 0x4;
    private const uint ComoCarpeta = 0x02000000;
    private const FileShare Todos = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>0 si se puede escribir y borrar. Solo lo abre: no cambia ni la fecha.</summary>
    public static int ProbarArchivo(string ruta, bool soloParaNosotros)
        => Probar(ruta, LeerGenerico | EscribirGenerico | Borrar, soloParaNosotros ? FileShare.None : Todos);

    public static int ProbarCarpeta(string ruta) => Probar(ruta, CrearArchivo | CrearSubcarpeta, Todos);

    private static int Probar(string ruta, uint acceso, FileShare compartir)
    {
        using SafeFileHandle h = CreateFileW(ruta, acceso, compartir, IntPtr.Zero, 3, ComoCarpeta, IntPtr.Zero);
        return h.IsInvalid ? Marshal.GetLastWin32Error() : 0;
    }

    public static long Libre(string carpeta) => GetDiskFreeSpaceExW(carpeta, out long libre, out _, out _) ? libre : long.MaxValue;

    /// <summary>La ruta de verdad: sin enlaces, unidades «subst» ni nombres cortos, para comparar carpetas.</summary>
    public static string Real(string carpeta)
    {
        try
        {
            using SafeFileHandle h = CreateFileW(carpeta, 0, Todos, IntPtr.Zero, 3, ComoCarpeta, IntPtr.Zero);
            var s = new StringBuilder(1024);
            if (!h.IsInvalid && GetFinalPathNameByHandleW(h, s, s.Capacity, 0) is > 0 and < 1024)
            {
                string r = s.ToString();
                r = r.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + r.Substring(8) : r.StartsWith(@"\\?\", StringComparison.Ordinal) ? r.Substring(4) : r;
                return r.TrimEnd('\\');
            }
            return Path.GetFullPath(carpeta).TrimEnd('\\');
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return carpeta; }
    }

    /// <summary>False si ese proceso ya termino. Ruta null: sigue abierto y no se puede saber cual es.</summary>
    public static bool RutaDelProceso(int pid, out string? ruta)
    {
        const int ConsultaLimitada = 0x1000, NoExiste = 87, SigueVivo = 259;
        ruta = null;
        IntPtr h = OpenProcess(ConsultaLimitada, false, pid);
        if (h == IntPtr.Zero) { return Marshal.GetLastWin32Error() != NoExiste; }
        try
        {
            if (GetExitCodeProcess(h, out int salida) && salida != SigueVivo) { return false; }
            var s = new StringBuilder(32768);
            int largo = s.Capacity;
            if (QueryFullProcessImageNameW(h, 0, s, ref largo)) { ruta = s.ToString(); }
            return true;
        }
        finally { CloseHandle(h); }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string ruta, uint acceso, FileShare compartir, IntPtr seguridad, uint modo, uint marcas, IntPtr plantilla);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder ruta, int largo, int marcas);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDiskFreeSpaceExW(string carpeta, out long libre, out long total, out long libreTotal);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int acceso, bool heredar, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr h, int marcas, StringBuilder ruta, ref int largo);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetExitCodeProcess(IntPtr h, out int salida);
    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr h);
}
