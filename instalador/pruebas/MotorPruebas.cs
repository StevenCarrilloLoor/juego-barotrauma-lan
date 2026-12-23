using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using BaroLan.Instalador;
using Xunit;

public class InstalarPruebas : ConJuego
{
    [Fact]
    public void InstalaActivaYAlQuitarloQuedaTodoComoEstaba()
    {
        Dictionary<string, string> antes = Foto();
        Assert.Equal(Estado.SinInstalar, Estado);
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
        EsElPaquete(Archivos("1.0.0"));
        Assert.Equal(new[] { Configs.Nuestra }, Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));
        // Fuera de la carpeta del mod, la linea y la copia, nada: tampoco Data\approvedassemblies.xml.
        Dictionary<string, string> despues = Foto(conRespaldos: false, conMod: false);
        Assert.Equal(antes.Keys.OrderBy(k => k), despues.Keys.OrderBy(k => k));
        Assert.Equal(new[] { "config_player.xml" }, antes.Where(a => despues[a.Key] != a.Value).Select(a => a.Key));

        Motor.Desinstalar(Raiz, null);
        Assert.Equal(Estado.SinInstalar, Estado);
        Assert.Equal(antes, Foto(conRespaldos: false));
    }

    [Fact]
    public void ElAvanceEsRealYLlegaAlTotal()
    {
        var pasos = new List<(int, int, string)>();
        Motor.Instalar(Raiz, p =>
        {
            // Lo que se anuncia ya esta en su sitio.
            Assert.True(File.Exists(Path.Combine(Raiz, p.Que)));
            pasos.Add((p.Hecho, p.Total, p.Que));
        });
        Assert.Equal(Enumerable.Range(1, 6).Select(i => (i, 6)), pasos.Select(p => (p.Item1, p.Item2)));
        Assert.Equal("config_player.xml", pasos.Last().Item3);
        pasos.Clear();
        Motor.Instalar(Raiz, p => pasos.Add((p.Hecho, p.Total, p.Que)));
        Assert.Equal(6, pasos.Count);
        pasos.Clear();
        Motor.Desinstalar(Raiz, p => pasos.Add((p.Hecho, p.Total, p.Que)));
        Assert.Equal((6, 6), (pasos.Last().Item1, pasos.Last().Item2));
        Assert.Equal("config_player.xml", pasos.First().Item3);
    }

    [Fact]
    public void RepetirloNoCambiaNadaNiHaceOtraCopia()
    {
        Motor.Instalar(Raiz, null);
        Dictionary<string, string> antes = Foto();
        DateTime fecha = File.GetLastWriteTimeUtc(Config);
        Motor.Instalar(Raiz, null);
        Assert.Equal(antes, Foto());
        Assert.Equal(fecha, File.GetLastWriteTimeUtc(Config));
    }

    [Fact]
    public void SinLocalModsLaCreaYSiFallaNoLaDeja()
    {
        Directory.Delete(Path.Combine(Raiz, "LocalMods"), true);
        Dictionary<string, string> antes = Foto();
        Obra.RecienEscrito = f => { if (f == Config) { File.Delete(f); } };
        Falla(Motivo.NoSePudoComprobar, () => Motor.Instalar(Raiz, null));
        Assert.Equal(antes, Foto());
        Obra.RecienEscrito = null;
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void ConUnaRutaDe140Letras()
    {
        string larga = CrearJuego(new string('l', 140 - Base.Length - 1));
        Assert.Equal(140, larga.Length);
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(larga, null);
        PonerPaquete(Archivos("1.0.0"));
        Motor.Instalar(larga, null);
        Assert.Equal(Estado.Instalado, Motor.Mirar(larga).Estado);
        Motor.Desinstalar(larga, null);
        Assert.Equal(Configs.DelJuego(), File.ReadAllBytes(Path.Combine(larga, "config_player.xml")));
    }

    [Fact]
    public void ConUnaRutaDe185LetrasTambienSeActualizaYSeQuita()
    {
        // La copia guardada tiene la ruta mas larga que el propio mod: se instalaba y despues no habia forma de quitarlo.
        string larga = CrearJuego(new string('l', 185 - Base.Length - 1));
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(larga, null);
        PonerPaquete(Archivos("1.0.0"));
        Motor.Instalar(larga, null);
        Assert.Equal(Estado.Instalado, Motor.Mirar(larga).Estado);
        for (int i = 0; i < 3; i++)
        {
            Motor.Desinstalar(larga, null);
            Assert.Equal(Configs.DelJuego(), File.ReadAllBytes(Path.Combine(larga, "config_player.xml")));
            Motor.Instalar(larga, null);
        }
        Assert.Equal(5, Directory.GetDirectories(Path.Combine(larga, "Respaldos-BarotraumaLAN")).Length);
    }

    [Fact]
    public void QueLaVentanaFalleNoDejaElJuegoAMedias()
    {
        Motor.Instalar(Raiz, _ => throw new ObjectDisposedException("ventana"));
        Assert.Equal(Estado.Instalado, Estado);
    }

    // ---- Regla 1: con el juego abierto no se cambia nada ----

    [Theory, InlineData("Barotrauma.exe"), InlineData("DedicatedServer.exe")]
    public void ConElJuegoAbiertoNoSeTocaNada(string exe)
    {
        Abrir(Path.Combine(Raiz, exe));
        Dictionary<string, string> antes = Foto();
        Assert.True(Motor.JuegoAbierto(Raiz));
        Assert.True(Motor.Mirar(Raiz).JuegoAbierto);
        Falla(Motivo.JuegoAbierto, () => Motor.Instalar(Raiz, null));
        Falla(Motivo.JuegoAbierto, () => Motor.Desinstalar(Raiz, null));
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void OtraCopiaDelJuegoAbiertaNoCuenta()
    {
        // «Barotrauma 2» empieza igual que «Barotrauma»: no basta con comparar el principio de la ruta.
        string otra = CrearJuego("Barotrauma 2");
        Abrir(Path.Combine(otra, "Barotrauma.exe"));
        Assert.True(Motor.JuegoAbierto(otra));
        Assert.False(Motor.JuegoAbierto(Raiz));
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void AbiertoCuentaAunqueSeLlegueALaCarpetaPorOtroCamino()
    {
        string enlace = Path.Combine(Base, "atajo");
        Enlazar("/J", enlace, Raiz);
        Abrir(Path.Combine(Raiz, "Barotrauma.exe"));
        Assert.True(Motor.JuegoAbierto(enlace));
        Falla(Motivo.JuegoAbierto, () => Motor.Instalar(enlace, null));
    }

    [Fact]
    public void SiSeAbreAMitadSeDeshace()
    {
        Dictionary<string, string> antes = Foto();
        Fallo f = Falla(Motivo.JuegoAbierto, () => Motor.Instalar(Raiz, p => { if (p.Hecho == 2) { Abrir(Path.Combine(Raiz, "Barotrauma.exe")); } }));
        Assert.Empty(f.SinDeshacer);
        Assert.Equal(antes, Foto());
    }

    // ---- Regla 2: se comprueba todo antes de tocar nada ----

    [Fact]
    public void AjustesDeSoloLecturaSeDicenAntesDeTocarNada()
    {
        File.SetAttributes(Config, FileAttributes.ReadOnly);
        Dictionary<string, string> antes = Foto();
        Assert.False(Motor.Mirar(Raiz).SePuedeEscribir);
        int pasos = 0;
        Fallo f = Falla(Motivo.SinPermiso, () => Motor.Instalar(Raiz, _ => pasos++));
        Assert.Equal((Config, 0), (f.Ruta, pasos));
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void UnArchivoAbiertoPorOtroProgramaSeDiceAntesDeTocarNada()
    {
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(Raiz, null);
        PonerPaquete(Archivos("1.0.0"));
        Dictionary<string, string> antes = Foto();
        string dll = Path.Combine(Mod, Servidor);
        int pasos = 0;
        using (new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(dll, Falla(Motivo.ArchivoOcupado, () => Motor.Instalar(Raiz, _ => pasos++)).Ruta);
            Assert.Equal(dll, Falla(Motivo.ArchivoOcupado, () => Motor.Desinstalar(Raiz, _ => pasos++)).Ruta);
        }
        Assert.Equal(0, pasos);
        Assert.Equal(antes, Foto());
    }

    [Theory, InlineData(""), InlineData("LocalMods")]
    public void SinPermisoEnUnaCarpetaSeDiceAntesDeTocarNada(string rel)
    {
        Dictionary<string, string> antes = Foto();
        string carpeta = Path.Combine(Raiz, rel).TrimEnd('\\');
        var regla = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.CreateFiles | FileSystemRights.CreateDirectories, AccessControlType.Deny);
        DirectorySecurity acl = Directory.GetAccessControl(carpeta);
        acl.AddAccessRule(regla);
        Directory.SetAccessControl(carpeta, acl);
        try
        {
            Assert.False(Motor.Mirar(Raiz).SePuedeEscribir);
            int pasos = 0;
            Fallo f = Falla(Motivo.SinPermiso, () => Motor.Instalar(Raiz, _ => pasos++));
            Assert.Equal((carpeta, 0), (f.Ruta, pasos));
        }
        finally
        {
            acl.RemoveAccessRule(regla);
            Directory.SetAccessControl(carpeta, acl);
        }
        Assert.Equal(antes, Foto());
        Assert.True(Motor.Mirar(Raiz).SePuedeEscribir);
    }

    [Fact]
    public void SinEspacioNoSeTocaNada()
    {
        Dictionary<string, string> antes = Foto();
        Motor.EspacioLibre = _ => 1000;
        Falla(Motivo.SinEspacio, () => Motor.Instalar(Raiz, null));
        Assert.Equal(antes, Foto());
    }

    // ---- Regla 3: solo nuestra linea ----

    public static IEnumerable<object[]> Formas => Configs.Formas.Keys.Select(k => new object[] { k });

    [Theory, MemberData(nameof(Formas))]
    public void PonerYQuitarDejaLosAjustesIdenticos(string forma)
    {
        byte[] antes = Configs.Formas[forma];
        File.WriteAllBytes(Config, antes);
        List<string> mods = Configs.LoQueActivaElJuego(antes);
        Assert.Equal(Estado.SinInstalar, Estado);

        Motor.Instalar(Raiz, null);
        byte[] puesto = File.ReadAllBytes(Config);
        Assert.Equal(mods.Concat(new[] { Configs.Nuestra }), Configs.LoQueActivaElJuego(puesto));
        Assert.Equal(Estado.Instalado, Estado);
        SoloSeAnadio(antes, puesto);

        Motor.Instalar(Raiz, null);
        Assert.Equal(puesto, File.ReadAllBytes(Config));

        Motor.Desinstalar(Raiz, null);
        Assert.Equal(antes, File.ReadAllBytes(Config));
    }

    /// <summary>Lo nuevo es lo viejo con un solo trozo metido, o con una etiqueta cerrada que hubo que abrir.</summary>
    private static void SoloSeAnadio(byte[] antes, byte[] despues)
    {
        int cabeza = 0, cola = 0;
        while (cabeza < antes.Length && antes[cabeza] == despues[cabeza]) { cabeza++; }
        while (cola < antes.Length - cabeza && antes[antes.Length - 1 - cola] == despues[despues.Length - 1 - cola]) { cola++; }
        string perdido = Encoding.ASCII.GetString(antes, cabeza, antes.Length - cabeza - cola).Replace("\0", "").Trim();
        Assert.True(perdido is "" or "/" or "/>", "Se perdio: " + perdido);
    }

    [Fact]
    public void QuedaComoLoEscribiriaElJuego()
    {
        foreach (string[] otros in new[] { new string[0], new[] { "LocalMods/Otro mod/filelist.xml" } })
        {
            File.WriteAllBytes(Config, Configs.DelJuego(otros));
            Motor.Instalar(Raiz, null);
            XDocument doc = XDocument.Load(new MemoryStream(Configs.DelJuego(otros)));
            doc.Root!.Element("contentpackages")!.Element("regularpackages")!.Add(new XComment("Barotrauma LAN"), new XElement("package", new XAttribute("path", Configs.Nuestra)));
            Assert.Equal(Configs.Escribir(doc), File.ReadAllBytes(Config));
            Motor.Desinstalar(Raiz, null);
        }
    }

    [Fact]
    public void SiElJuegoReescribioSusAjustesSeQuitaSoloLaNuestra()
    {
        Motor.Instalar(Raiz, null);
        // Otro mod activado desde el juego, detras del nuestro, y el nuestro con su comentario.
        XDocument doc = XDocument.Load(new MemoryStream(Configs.DelJuego("LocalMods/Uno/filelist.xml")));
        XElement lista = doc.Root!.Element("contentpackages")!.Element("regularpackages")!;
        lista.Add(new XComment("Barotrauma LAN"), new XElement("package", new XAttribute("path", Configs.Nuestra)), new XComment("LocalMods/Dos/filelist.xml"), new XElement("package", new XAttribute("path", "LocalMods/Dos/filelist.xml")));
        File.WriteAllBytes(Config, Configs.Escribir(doc));
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(Configs.DelJuego("LocalMods/Uno/filelist.xml", "LocalMods/Dos/filelist.xml"), File.ReadAllBytes(Config));

        // Y si era el unico, la lista vuelve a quedar cerrada.
        Directory.Delete(Respaldos, true);
        File.WriteAllBytes(Config, Configs.DelJuego());
        Motor.Instalar(Raiz, null);
        Directory.Delete(Respaldos, true);
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(Configs.DelJuego(), File.ReadAllBytes(Config));
    }

    [Theory]
    [InlineData("path=\"localmods\\BAROTRAUMA LAN\\FileList.xml\"")]
    [InlineData("PATH=\"file:LocalMods//Barotrauma LAN/filelist.xml\"")]
    [InlineData("name=\"barotrauma lan\"")]
    public void NoSeDuplicaAunqueEsteEscritaDeOtraManera(string atributo)
    {
        byte[] activo = Encoding.UTF8.GetBytes($"<config language=\"English\"><contentpackages><regularpackages><package {atributo} /></regularpackages></contentpackages></config>");
        File.WriteAllBytes(Config, activo);
        Motor.Instalar(Raiz, null);
        Assert.Equal(activo, File.ReadAllBytes(Config));
        Assert.Equal(Estado.Instalado, Estado);
        Motor.Desinstalar(Raiz, null);
        Assert.Empty(Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));
    }

    [Fact]
    public void DosVecesEnLaListaSeDejaUna()
    {
        // Con el mismo mod dos veces, el juego se cierra al cargar (ContentPackageManager.ThrowIfDuplicates).
        const string Otro = "LocalMods/Otro mod/filelist.xml";
        Motor.Instalar(Raiz, null);
        File.WriteAllBytes(Config, Configs.DelJuego(Configs.Nuestra, Otro, Configs.Nuestra.ToUpperInvariant(), Configs.Nuestra));
        Assert.Equal((Estado.Apagado, false), (Estado, Motor.Mirar(Raiz).Activo));
        Motor.Instalar(Raiz, null);
        Assert.Equal(new[] { Configs.Nuestra, Otro }, Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));
        Assert.Equal(Estado.Instalado, Estado);
        // La copia tiene las lineas repetidas: no son «los ajustes de antes de instalar».
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(new[] { Otro }, Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));

        File.WriteAllBytes(Config, Configs.DelJuego(Configs.Nuestra, Otro, Configs.Nuestra));
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(new[] { Otro }, Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("esto no es xml")]
    [InlineData("<config language=\"English\"><contentpackages>")]
    [InlineData("<config language=\"English\" language=\"French\" />")]
    [InlineData("<!DOCTYPE config [<!ENTITY a \"b\">]><config language=\"English\">&a;</config>")]
    public void AjustesIlegiblesSeDicenSinTocarNada(string texto)
    {
        Motor.Instalar(Raiz, null);
        File.WriteAllText(Config, texto);
        Dictionary<string, string> antes = Foto();
        Assert.Equal(Estado.Apagado, Estado);
        Assert.Equal(Config, Falla(Motivo.ConfigIlegible, () => Motor.Instalar(Raiz, null)).Ruta);
        Falla(Motivo.ConfigIlegible, () => Motor.Desinstalar(Raiz, null));
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void UnTextoMalCodificadoNoSeToca()
    {
        // Un byte suelto de otra codificacion, y una marca japonesa que se lee como nada: al volver a escribirlo saldria otra cosa.
        foreach ((string cabecera, byte[] letra) in new[] { ("", new byte[] { 0xF1 }), ("<?xml version=\"1.0\" encoding=\"iso-2022-jp\"?>", new byte[] { 0x1B, 0x28, 0x42 }) })
        {
            byte[] config = Encoding.ASCII.GetBytes(cabecera + "<config language=\"English\" a=\"").Concat(letra).Concat(Encoding.ASCII.GetBytes("\" />")).ToArray();
            File.WriteAllBytes(Config, config);
            Falla(Motivo.ConfigIlegible, () => Motor.Instalar(Raiz, null));
            Assert.Equal(config, File.ReadAllBytes(Config));
        }
    }

    [Fact]
    public void SiLosAjustesSeEstropeanAlEscribirlosSeReponen()
    {
        Dictionary<string, string> antes = Foto();
        bool roto = false;
        Obra.RecienEscrito = f =>
        {
            if (f != Config || roto) { return; }
            roto = true;
            File.WriteAllText(f, "<config");
        };
        Fallo f = Falla(Motivo.NoSePudoComprobar, () => Motor.Instalar(Raiz, null));
        Assert.True(roto);
        Assert.Equal((Config, 0), (f.Ruta, f.SinDeshacer.Count));
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void AjustesAlAzarSiempreVuelvenASuSitio()
    {
        var azar = new Random(7);
        string Uno(params string[] v) => v[azar.Next(v.Length)];
        for (int i = 0; i < 400; i++)
        {
            string n = Uno("\r\n", "\n");
            string b() => Uno("", " ", n, n + "  ", n + "    ", "\t");
            string Mod() => Uno($"<!--Otro-->{b()}", "", "<!-- <package/> -->") + $"<package{Uno(" ", n + "      ")}path={Uno("\"LocalMods/A > B/filelist.xml\"", "'x\"y'", "\"LocalMods/Barotrauma LAN 2/filelist.xml\"")}{b()}{Uno("/>", "></package>")}";
            string lista = Uno("<regularpackages />", "<regularpackages/>", "<regularpackages x='>' />", $"<regularpackages>{b()}{string.Concat(Enumerable.Range(0, azar.Next(4)).Select(_ => Mod() + b()))}</regularpackages>", "");
            string seccion = Uno($"<contentpackages>{b()}<!--Vanilla-->{b()}<corepackage path=\"Content/ContentPackages/Vanilla.xml\" />{b()}{lista}{b()}</contentpackages>", "<contentpackages />", "");
            string texto = Uno("", "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + n) + $"<config language=\"English\">{b()}<audio a=\"ñ/>\" />{b()}{seccion}{b()}<player />{b()}</config>{b()}";
            byte[] antes = (azar.Next(2) == 0 ? new UTF8Encoding(true).GetPreamble() : new byte[0]).Concat(Encoding.UTF8.GetBytes(texto)).ToArray();
            Ajustes a = Ajustes.Leer(antes);
            Assert.False(a.Activo);
            byte[] puesto = a.Poner();
            Assert.Equal(Configs.LoQueActivaElJuego(antes).Concat(new[] { Configs.Nuestra }), Configs.LoQueActivaElJuego(puesto));
            SoloSeAnadio(antes, puesto);
            byte[] quitado = Ajustes.Leer(puesto).Quitar();
            Assert.Equal(Configs.LoQueActivaElJuego(antes), Configs.LoQueActivaElJuego(quitado));
            // Con algun mod en la lista no hace falta la copia: el texto vuelve a ser el mismo.
            if (Configs.LoQueActivaElJuego(antes).Count > 0) { Assert.Equal(antes, quitado); }
        }
    }

    // ---- Regla 4: copias y escritura de golpe ----

    [Fact]
    public void LoQueSeCambiaOSeQuitaQuedaCopiado()
    {
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(Raiz, null);
        Directory.Delete(Respaldos, true);
        File.WriteAllText(Path.Combine(Mod, "suelto.txt"), "de la version vieja");
        byte[] config = Configs.DelJuego();
        File.WriteAllBytes(Config, config);

        PonerPaquete(Archivos("1.0.0"));
        Motor.Instalar(Raiz, null);
        string copia = Assert.Single(Directory.GetDirectories(Respaldos));
        Assert.Matches(@"^\d{8}-\d{6}$", Path.GetFileName(copia));
        Assert.Equal(config, File.ReadAllBytes(Path.Combine(copia, "config_player.xml")));
        Assert.Equal("cliente 0.9.0", File.ReadAllText(Path.Combine(copia, "LocalMods", "Barotrauma LAN", Cliente)));
        Assert.Equal("de la version vieja", File.ReadAllText(Path.Combine(copia, "LocalMods", "Barotrauma LAN", "suelto.txt")));
        // Lo que no cambia no se copia.
        Assert.False(File.Exists(Path.Combine(copia, "LocalMods", "Barotrauma LAN", "PluginInfo.xml")));
    }

    [Fact]
    public void LosAjustesSeCambianDeGolpeYNoPorPartes()
    {
        // El mismo archivo con otro nombre: si se escribiera encima, cambiaria tambien aqui.
        string gemelo = Path.Combine(Base, "gemelo.xml");
        byte[] antes = File.ReadAllBytes(Config);
        Enlazar("/H", gemelo, Config);
        Motor.Instalar(Raiz, null);
        Assert.Equal(antes, File.ReadAllBytes(gemelo));
        Assert.NotEqual(antes, File.ReadAllBytes(Config));
        Assert.Empty(Directory.GetFiles(Raiz, "*.barolan-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void SeGuardanCincoCopiasYSoloSeBorranLasNuestras()
    {
        // Lo que no es nuestro ni cuenta entre las cinco ni se borra: con nombre de fecha (vieja o futura), con otro nombre, vacia, y
        // un archivo que la persona dejo dentro de una nuestra.
        foreach (string ajena in new[] { "20200101-000000", "20990101-000000" })
        {
            Directory.CreateDirectory(Path.Combine(Respaldos, ajena));
            File.WriteAllText(Path.Combine(Respaldos, ajena, "mio.txt"), "mio");
        }
        Directory.CreateDirectory(Path.Combine(Respaldos, "20200102-000000"));
        Directory.CreateDirectory(Path.Combine(Respaldos, "mis cosas"));
        Motor.Instalar(Raiz, null);
        string primera = Directory.GetDirectories(Respaldos).Single(d => File.Exists(Path.Combine(d, "respaldo.txt")));
        File.WriteAllText(Path.Combine(primera, "nota.txt"), "mia");
        for (int i = 0; i < 4; i++)
        {
            Motor.Desinstalar(Raiz, null);
            Motor.Instalar(Raiz, null);
        }
        List<string> nuestras = Directory.GetDirectories(Respaldos).Where(d => File.Exists(Path.Combine(d, "respaldo.txt"))).ToList();
        Assert.Equal(5, nuestras.Count);
        Assert.DoesNotContain(primera, nuestras);
        Assert.Equal(new[] { "nota.txt" }, Directory.GetFileSystemEntries(primera).Select(Path.GetFileName));
        Assert.True(File.Exists(Path.Combine(Respaldos, "20200101-000000", "mio.txt")));
        Assert.True(Directory.Exists(Path.Combine(Respaldos, "20200102-000000")));
        Assert.True(Directory.Exists(Path.Combine(Respaldos, "mis cosas")));
        // Quedan las ultimas, y la de ahora entre ellas: guarda los ajustes de antes de volver a instalar.
        Assert.Contains(nuestras, d => File.ReadAllBytes(Path.Combine(d, "config_player.xml")).SequenceEqual(Configs.DelJuego()));
    }

    [Fact]
    public void UnaCopiaCortadaAMediasSeBorraEntera()
    {
        string copia = CopiaDeUno();
        File.WriteAllText(Path.Combine(copia, "config_player.xml.barolan-nuevo"), "<conf");
        File.Delete(Path.Combine(copia, "config_player.xml"));
        BaroLan.Instalador.Respaldos.Borrar(copia);
        Assert.False(Directory.Exists(copia));

        string CopiaDeUno()
        {
            string sitio = BaroLan.Instalador.Respaldos.Sitio(Raiz);
            BaroLan.Instalador.Respaldos.Crear(sitio, new[] { new Tarea("config_player.xml", new byte[] { 1 }, new byte[] { 2 }) }, new Stack<string>());
            return sitio;
        }
    }

    // ---- Regla 5: todo o nada ----

    [Fact]
    public void SiFallaAMitadSeDeshaceArchivoAArchivo()
    {
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(Raiz, null);
        File.WriteAllText(Path.Combine(Mod, "sobra.txt"), "x");
        Dictionary<string, string> antes = Foto();
        PonerPaquete(Archivos("1.0.0"));
        FileStream? tapon = null;
        try
        {
            // Pasa el ensayo y, ya empezado, otro programa coge el ultimo archivo.
            Fallo f = Falla(Motivo.ArchivoOcupado, () => Motor.Instalar(Raiz, p => { if (p.Hecho == 3) { tapon = new FileStream(Path.Combine(Mod, Lista), FileMode.Open, FileAccess.Read, FileShare.Read); } }));
            Assert.NotNull(tapon);
            Assert.Equal(Path.Combine(Mod, Lista), f.Ruta);
            Assert.Empty(f.SinDeshacer);
        }
        finally { tapon?.Dispose(); }
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void SiFallaAlDesinstalarVuelveTodo()
    {
        Motor.Instalar(Raiz, null);
        Dictionary<string, string> antes = Foto();
        FileStream? tapon = null;
        try
        {
            Falla(Motivo.ArchivoOcupado, () => Motor.Desinstalar(Raiz, p => { if (p.Hecho == 2) { tapon = new FileStream(Path.Combine(Mod, Servidor), FileMode.Open, FileAccess.Read, FileShare.Read); } }));
        }
        finally { tapon?.Dispose(); }
        Assert.Equal(antes, Foto());
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void DiceLoQueNoPudoDevolverYGuardaLaCopia()
    {
        PonerPaquete(Archivos("0.9.0"));
        Motor.Instalar(Raiz, null);
        Directory.Delete(Respaldos, true);
        PonerPaquete(Archivos("1.0.0"));
        var tapones = new List<FileStream>();
        FileStream Tapar(string rel) => new(Path.Combine(Mod, rel), FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            // El del cliente ya se cambio cuando otro programa lo coge; luego falla el ultimo.
            Fallo f = Falla(Motivo.ArchivoOcupado, () => Motor.Instalar(Raiz, p =>
            {
                if (p.Que.EndsWith(Cliente, StringComparison.Ordinal)) { tapones.AddRange(new[] { Tapar(Cliente), Tapar(Lista) }); }
            }));
            Assert.Equal(new[] { @"LocalMods\Barotrauma LAN\" + Cliente }, f.SinDeshacer);
        }
        finally { tapones.ForEach(t => t.Dispose()); }
        // Los demas si volvieron, y del que no, queda la copia.
        Assert.Equal("servidor 0.9.0", File.ReadAllText(Path.Combine(Mod, Servidor)));
        Assert.Equal("cliente 0.9.0", File.ReadAllText(Path.Combine(Directory.GetDirectories(Respaldos).Single(), "LocalMods", "Barotrauma LAN", Cliente)));
        // Reintentar lo arregla.
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void SiUnAntivirusQuitaUnArchivoSeDiceYSeDeshace()
    {
        Dictionary<string, string> antes = Foto();
        string dll = Path.Combine(Mod, Cliente);
        Obra.RecienEscrito = f => { if (f == dll) { File.Delete(f); } };
        Assert.Equal(dll, Falla(Motivo.NoSePudoComprobar, () => Motor.Instalar(Raiz, null)).Ruta);
        Assert.Equal(antes, Foto());

        // Tambien si lo quita despues, cuando ya se habia comprobado.
        Obra.RecienEscrito = f => { if (f == Config) { File.Delete(dll); } };
        Assert.Equal(dll, Falla(Motivo.NoSePudoComprobar, () => Motor.Instalar(Raiz, null)).Ruta);
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void UnArchivoDondeVaUnaCarpetaVuelveSiFalla()
    {
        Directory.CreateDirectory(Mod);
        File.WriteAllText(Path.Combine(Mod, "Textos"), "un archivo");
        Dictionary<string, string> antes = Foto();
        Obra.RecienEscrito = f => { if (f == Config) { File.Delete(f); } };
        Assert.Empty(Falla(Motivo.NoSePudoComprobar, () => Motor.Instalar(Raiz, null)).SinDeshacer);
        Assert.Equal(antes, Foto());
        Obra.RecienEscrito = null;
        Motor.Instalar(Raiz, null);
        EsElPaquete(Archivos("1.0.0"));
    }

    // ---- Regla 6: la carpeta, igual que la del paquete, y sin salirse de ella ----

    [Fact]
    public void AlActualizarNoQuedaNadaDeLaVieja()
    {
        Dictionary<string, byte[]> vieja = Archivos("0.9.0");
        vieja["Viejo.dll"] = new byte[] { 1 };
        vieja[@"Carpeta vieja\dentro\x.xml"] = new byte[] { 2 };
        PonerPaquete(vieja);
        Motor.Instalar(Raiz, null);
        PonerPaquete(Archivos("1.0.0"));
        Situacion s = Motor.Mirar(Raiz);
        Assert.Equal((Estado.VersionVieja, "0.9.0", "1.0.0"), (s.Estado, s.VersionInstalada, s.VersionMod));
        Motor.Instalar(Raiz, null);
        EsElPaquete(Archivos("1.0.0"));
        Assert.Equal(new[] { "Textos", "Windows" }, Directory.GetDirectories(Mod, "*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(d => d));
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void ReparaLoQueFaltaYLoQueCambio()
    {
        Motor.Instalar(Raiz, null);
        File.Delete(Path.Combine(Mod, Cliente));
        // Mismo tamano: solo el contenido lo delata.
        File.WriteAllText(Path.Combine(Mod, Servidor), "servidor 1.0.X");
        Situacion s = Motor.Mirar(Raiz);
        Assert.Equal(Estado.Incompleto, s.Estado);
        Assert.Equal(new[] { Cliente, Servidor }, s.Faltan.OrderBy(f => f));
        Motor.Instalar(Raiz, null);
        EsElPaquete(Archivos("1.0.0"));
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void UnaCarpetaDondeVaUnArchivoSeRepara()
    {
        Directory.CreateDirectory(Path.Combine(Mod, "PluginInfo.xml", "vacia"));
        File.WriteAllText(Path.Combine(Mod, "PluginInfo.xml", "dentro.txt"), "x");
        Assert.Equal(Estado.Incompleto, Estado);
        Motor.Instalar(Raiz, null);
        EsElPaquete(Archivos("1.0.0"));
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Theory, InlineData("LocalMods"), InlineData(@"LocalMods\Barotrauma LAN"), InlineData(@"LocalMods\Barotrauma LAN\Textos"), InlineData("Respaldos-BarotraumaLAN")]
    public void ATravesDeUnEnlaceNoSeTocaNada(string rel)
    {
        string otra = Path.Combine(Base, "de otra cosa"), enlace = Path.Combine(Raiz, rel);
        Directory.CreateDirectory(Path.Combine(otra, "Barotrauma LAN"));
        File.WriteAllText(Path.Combine(otra, "importante.txt"), "importante");
        File.WriteAllText(Path.Combine(otra, "Barotrauma LAN", "importante.txt"), "importante");
        if (rel == "LocalMods") { Directory.Delete(enlace, true); }
        Directory.CreateDirectory(Path.GetDirectoryName(enlace)!);
        Enlazar("/J", enlace, otra);
        byte[] config = File.ReadAllBytes(Config);

        Assert.Equal(enlace, Falla(Motivo.Enlace, () => Motor.Instalar(Raiz, null)).Ruta);
        Assert.Equal(enlace, Falla(Motivo.Enlace, () => Motor.Desinstalar(Raiz, null)).Ruta);
        Assert.Equal(new[] { "Barotrauma LAN", "importante.txt" }, Directory.GetFileSystemEntries(otra).Select(Path.GetFileName).OrderBy(f => f));
        Assert.Equal(new[] { "importante.txt" }, Directory.GetFileSystemEntries(Path.Combine(otra, "Barotrauma LAN")).Select(Path.GetFileName));
        Assert.Equal(config, File.ReadAllBytes(Config));
        Motor.Mirar(Raiz);
    }

    [Theory]
    [InlineData(@"..\fuera.txt"), InlineData(@"Textos\..\..\..\fuera.txt"), InlineData(@"C:\fuera.txt"), InlineData(@"\fuera.txt"), InlineData("filelist.xml:oculto"), InlineData("NUL"), InlineData(@"Textos\con.xml"), InlineData("punto.")]
    public void UnPaqueteQueSeSaleDeSuCarpetaNoVale(string ruta)
    {
        Dictionary<string, string> antes = Foto();
        Dictionary<string, byte[]> malo = Archivos("1.0.0");
        malo[ruta] = new byte[] { 1 };
        PonerPaquete(malo);
        Falla(Motivo.PaqueteDanado, () => Motor.Instalar(Raiz, null));
        Assert.Equal(antes, Foto());
    }

    [Fact]
    public void UnPaqueteDanadoNoSeInstala()
    {
        byte[] bueno = Zip(Archivos("1.0.0"));
        void Con(byte[]? zip, string? huella)
        {
            Motor.Recurso = n => n == Paquete.Zip ? (zip is null ? null : new MemoryStream(zip)) : huella is null ? null : new MemoryStream(Encoding.ASCII.GetBytes(huella));
            Falla(Motivo.PaqueteDanado, () => Motor.Instalar(Raiz, null));
            Falla(Motivo.PaqueteDanado, () => Motor.Mirar(Raiz));
        }
        Dictionary<string, string> antes = Foto();
        Con(null, null);
        Con(new byte[] { 1, 2, 3 }, null);
        Con(bueno.Take(bueno.Length / 2).ToArray(), null);
        // Una letra cambiada en un zip sin comprimir: se abre sin quejas, y solo la huella lo ve.
        byte[] suelto = Zip(Archivos("1.0.0"), CompressionLevel.NoCompression), cambiado = (byte[])suelto.Clone();
        cambiado[Encoding.ASCII.GetString(suelto).IndexOf("cliente 1.0.0", StringComparison.Ordinal)] = (byte)'C';
        Con(cambiado, Disco.Huella(suelto));
        Dictionary<string, byte[]> cojo = Archivos("1.0.0");
        cojo.Remove(@"Textos\English.xml");
        Con(Zip(cojo), null);
        Assert.Equal(antes, Foto());
        Motor.Recurso = n => new MemoryStream(n == Paquete.Zip ? bueno : Encoding.ASCII.GetBytes(Disco.Huella(bueno)));
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    // ---- Regla 7: no se baja de version ----

    [Fact]
    public void UnaMasNuevaNoSeBaja()
    {
        PonerPaquete(Archivos("1.10.0"));
        Motor.Instalar(Raiz, null);
        PonerPaquete(Archivos("1.9.0"));
        Dictionary<string, string> antes = Foto();
        Assert.Equal((Estado.VersionMasNueva, true), (Estado, Motor.Mirar(Raiz).Activo));
        Falla(Motivo.Otro, () => Motor.Instalar(Raiz, null));
        Assert.Equal(antes, Foto());
        Motor.Desinstalar(Raiz, null);
        Motor.Instalar(Raiz, null);
        Assert.Equal((Estado.Instalado, "1.9.0"), (Estado, Motor.Mirar(Raiz).VersionInstalada));
    }

    // ---- Regla 8: un juego sin estrenar ----

    [Fact]
    public void SinAjustesSoloSeCopiaLaCarpetaYLuegoSeActiva()
    {
        File.Delete(Config);
        Assert.Equal((Estado.NuncaAbierto, null), (Estado, Motor.Mirar(Raiz).VersionInstalada));
        Motor.Instalar(Raiz, null);
        EsElPaquete(Archivos("1.0.0"));
        Assert.False(File.Exists(Config));
        Situacion s = Motor.Mirar(Raiz);
        Assert.Equal((Estado.NuncaAbierto, "1.0.0", 0), (s.Estado, s.VersionInstalada, s.Faltan.Count));
        // La persona lo abre y lo cierra.
        File.WriteAllBytes(Config, Configs.DelJuego());
        Assert.Equal(Estado.Apagado, Estado);
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void CerradoSinElegirIdiomaEsComoSinEstrenar()
    {
        // El juego guardaria la lista vacia al elegirlo, antes de leerla: activar ahora se perderia.
        byte[] config = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Configs.DelJuego()).Replace("Latinamerican Spanish", "None"));
        File.WriteAllBytes(Config, config);
        Assert.Equal(Estado.NuncaAbierto, Estado);
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.NuncaAbierto, Estado);
        Assert.Equal(config, File.ReadAllBytes(Config));
    }

    [Fact]
    public void SinElAtributoDelIdiomaTambienEsSinEstrenar()
    {
        // Si falta, el juego se queda con el de fabrica, que es «None», y lo pregunta (StructSerialization.cs:120).
        byte[] config = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Configs.DelJuego()).Replace("language=\"Latinamerican Spanish\"", ""));
        File.WriteAllBytes(Config, config);
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.NuncaAbierto, Estado);
        Assert.Equal(config, File.ReadAllBytes(Config));
    }

    // ---- Regla 9: desinstalar ----

    [Fact]
    public void DesinstalaLoQueHayaSinTocarLoDemas()
    {
        Dictionary<string, string> antes = Foto();
        Dictionary<string, byte[]> otra = Archivos("7.0.0");
        otra[@"Otra carpeta\cosa.dll"] = new byte[] { 9 };
        PonerPaquete(otra);
        Motor.Instalar(Raiz, null);
        File.Delete(Path.Combine(Mod, Lista));
        // Ni siquiera hace falta que el instalador este sano.
        Motor.Recurso = _ => null;
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(antes, Foto(conRespaldos: false));

        // Y si no hay nada que quitar, no pasa nada.
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(antes, Foto(conRespaldos: false));
    }

    [Fact]
    public void QuitaLaCarpetaAunqueTengaElAtributoDeSoloLectura()
    {
        // Windows se lo pone a las carpetas con icono propio: no impide escribir dentro, pero si borrarlas.
        Dictionary<string, string> antes = Foto();
        Motor.Instalar(Raiz, null);
        foreach (string d in new[] { Mod, Path.Combine(Mod, "Textos") }) { File.SetAttributes(d, FileAttributes.Directory | FileAttributes.ReadOnly); }
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(antes, Foto(conRespaldos: false));
    }

    [Fact]
    public void SinPoderVerLasCopiasTambienSeQuita()
    {
        Dictionary<string, string> antes = Foto();
        Motor.Instalar(Raiz, null);
        var regla = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        DirectorySecurity acl = Directory.GetAccessControl(Respaldos);
        acl.AddAccessRule(regla);
        Directory.SetAccessControl(Respaldos, acl);
        try { Motor.Desinstalar(Raiz, null); }
        finally
        {
            acl.RemoveAccessRule(regla);
            Directory.SetAccessControl(Respaldos, acl);
        }
        Assert.Equal(antes, Foto(conRespaldos: false));
    }

    [Fact]
    public void QuitaLaLineaAunqueLaCarpetaYaNoEste()
    {
        Dictionary<string, string> antes = Foto();
        Motor.Instalar(Raiz, null);
        Directory.Delete(Mod, true);
        Situacion s = Motor.Mirar(Raiz);
        Assert.Equal((Estado.SinInstalar, true), (s.Estado, s.Activo));
        Motor.Desinstalar(Raiz, null);
        Assert.Equal(antes, Foto(conRespaldos: false));
    }

    // ---- Regla 10: versiones ----

    [Theory, InlineData("1.15.41.0", true, false), InlineData("1.15.41", true, false), InlineData("1.15.40.0", false, false), InlineData("1.16.0.0", false, true)]
    public void OtraVersionDelJuegoAvisaPeroNoImpide(string probada, bool igual, bool viejo)
    {
        PonerPaquete(Archivos("1.0.0", probada));
        Situacion s = Motor.Mirar(Raiz);
        Assert.Equal(("1.15.41.0", probada, igual, viejo), (s.VersionJuego, s.VersionProbada, s.JuegoProbado, s.JuegoViejo));
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }

    [Fact]
    public void ApagadoSeActiva()
    {
        Motor.Instalar(Raiz, null);
        File.WriteAllBytes(Config, Configs.DelJuego("LocalMods/Otro mod/filelist.xml"));
        Assert.Equal((Estado.Apagado, false), (Estado, Motor.Mirar(Raiz).Activo));
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
        Assert.Equal(new[] { "LocalMods/Otro mod/filelist.xml", Configs.Nuestra }, Configs.LoQueActivaElJuego(File.ReadAllBytes(Config)));
    }

    // ---- Regla 11: una ventana a la vez por carpeta ----

    [Fact]
    public void DosVentanasNoEscribenALaVezEnLaMismaCarpeta()
    {
        string otra = CrearJuego("Otra");
        Dictionary<string, string> antes = Foto();
        Turno.EsperaMs = 200;
        using var cogido = new ManualResetEventSlim();
        using var soltar = new ManualResetEventSlim();
        var ventana = new Thread(() =>
        {
            using var turno = new Turno(Raiz);
            cogido.Set();
            soltar.Wait();
        });
        ventana.Start();
        cogido.Wait();
        try
        {
            Falla(Motivo.OtraVentana, () => Motor.Instalar(Raiz.ToUpperInvariant() + "\\", null));
            Falla(Motivo.OtraVentana, () => Motor.Desinstalar(Raiz, null));
            Assert.Equal(antes, Foto());
            Motor.Instalar(otra, null);
        }
        finally
        {
            soltar.Set();
            ventana.Join();
        }
        Motor.Instalar(Raiz, null);
        Assert.Equal(Estado.Instalado, Estado);
    }
}

public class BuscarPruebas : ConJuego
{
    [Fact]
    public void ReconoceLaCarpetaSeEscribaComoSeEscriba()
    {
        foreach (string dada in new[] { Raiz, Raiz + "\\", "\"" + Raiz + "\"", "  \"" + Path.Combine(Raiz, "Barotrauma.exe") + "\" ", Path.Combine(Raiz, "LocalMods"), Path.Combine(Raiz, "LocalMods") + "\\", Raiz.Replace('\\', '/') })
        {
            Situacion s = Motor.Mirar(dada);
            Assert.Equal((Estado.SinInstalar, Raiz), (s.Estado, s.Carpeta));
        }
        Motor.Instalar("\"" + Path.Combine(Raiz, "Barotrauma.exe") + "\"", null);
        Assert.Equal(Estado.Instalado, Motor.Mirar(Mod).Estado);
    }

    [Fact]
    public void LoQueNoEsElJuegoSeDice()
    {
        foreach (string? nada in new[] { null, "", "  ", "\"\"" }) { Assert.Equal(Estado.SinCarpeta, Motor.Mirar(nada).Estado); }
        foreach (string mala in new[] { Base, Path.Combine(Base, "no existe"), "a|b<>", "C:\\", new string('x', 400) })
        {
            Situacion s = Motor.Mirar(mala);
            Assert.Equal((Estado.NoEsElJuego, "1.0.0"), (s.Estado, s.VersionMod));
            Falla(Motivo.NoEsElJuego, () => Motor.Instalar(mala, null));
            Falla(Motivo.NoEsElJuego, () => Motor.Desinstalar(mala, null));
        }
        // Le falta el contenido: no es el juego entero.
        File.Delete(Path.Combine(Raiz, @"Content\ContentPackages\Vanilla.xml"));
        Assert.Equal(Estado.NoEsElJuego, Estado);
    }

    private string Biblioteca(string nombre, string? carpeta, string? manifiesto)
    {
        string b = Path.Combine(Base, nombre), comun = Path.Combine(b, @"steamapps\common");
        Directory.CreateDirectory(comun);
        if (carpeta is not null) { Directory.Move(CrearJuego("temporal"), Path.Combine(comun, carpeta)); }
        if (manifiesto is not null) { File.WriteAllText(Path.Combine(b, @"steamapps\appmanifest_602960.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"602960\"\n\t\"installdir\"\t\t\"" + manifiesto + "\"\n}"); }
        return b;
    }

    private static void Vdf(string steam, params string[] bibliotecas)
        => File.WriteAllText(Path.Combine(steam, @"steamapps\libraryfolders.vdf"), "\"libraryfolders\"\n{\n" + string.Concat(bibliotecas.Select((b, i) => $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{b.Replace("\\", "\\\\")}\"\n\t}}\n")) + "}");

    [Fact]
    public void LoEncuentraDondeSteamDiceQueEsta()
    {
        string steam = Biblioteca("Steam", null, null), resto = Biblioteca("Resto", "Barotrauma", null), buena = Biblioteca("Buena", "Barotrauma", "Barotrauma");
        Vdf(steam, steam, resto, buena, Path.Combine(Base, "disco quitado"));
        Assert.Equal(Path.Combine(buena, @"steamapps\common\Barotrauma"), Motor.Buscar(new[] { steam.Replace('\\', '/').ToLowerInvariant() }, new string[0]), ignoreCase: true);
        // Sin el manifiesto vale la carpeta de siempre.
        File.Delete(Path.Combine(buena, @"steamapps\appmanifest_602960.acf"));
        Assert.Equal(Path.Combine(resto, @"steamapps\common\Barotrauma"), Motor.Buscar(new[] { steam }, new string[0]));
        // Y sin Steam, una biblioteca en la raiz de un disco.
        string disco = Path.Combine(Base, "disco");
        Directory.CreateDirectory(disco);
        Assert.Null(Motor.Buscar(new[] { Path.Combine(Base, "no hay") }, new[] { disco }));
        Directory.Move(resto, Path.Combine(disco, "SteamLibrary"));
        Assert.Equal(Path.Combine(disco, @"SteamLibrary\steamapps\common\Barotrauma"), Motor.Buscar(new string[0], new[] { disco }));
    }

    [Fact]
    public void EntiendeElFormatoViejoDeSteam()
    {
        string steam = Biblioteca("Steam", null, null), otra = Biblioteca("Otra", "Barotrauma", "Barotrauma");
        File.WriteAllText(Path.Combine(steam, @"steamapps\libraryfolders.vdf"), "\"LibraryFolders\"\n{\n\t\"TimeNextStatsReport\"\t\t\"1600000000\"\n\t\"1\"\t\t\"" + otra.Replace("\\", "\\\\") + "\"\n}");
        Assert.Equal(Path.Combine(otra, @"steamapps\common\Barotrauma"), Motor.Buscar(new[] { steam }, new string[0]));
    }

    [Fact]
    public void UnaBibliotecaEnLaRaizDeUnDiscoNoSeBuscaDondeEsteElInstalador()
    {
        // «D:» sin barra no es la raiz: es la carpeta en la que este el programa dentro de D:.
        string aqui = Environment.CurrentDirectory;
        Environment.CurrentDirectory = Biblioteca("Descargas", "Barotrauma", "Barotrauma");
        try { Assert.Null(Motor.Buscar(new[] { Path.GetPathRoot(Base)! }, new string[0])); }
        finally { Environment.CurrentDirectory = aqui; }
    }

    [Fact]
    public void UnaRutaImposibleEnElRegistroNoImpideSeguirBuscando()
    {
        string buena = Biblioteca("Buena", "Barotrauma", "Barotrauma");
        Assert.Equal(Path.Combine(buena, @"steamapps\common\Barotrauma"), Motor.Buscar(new[] { "\"C:\\Steam\"", buena }, new string[0]));
    }

    [Fact]
    public void SeJuegaPorSteamSoloSiEsLaSuya()
    {
        string b = Biblioteca("Steam", "Barotrauma", "Barotrauma"), suya = Path.Combine(b, @"steamapps\common\Barotrauma");
        Assert.Equal("steam://rungameid/602960", Motor.ComoSeJuega(suya).FileName);
        // Una copia al lado de la de Steam, o fuera de el: Steam abriria la otra.
        string copia = Path.Combine(b, @"steamapps\common\Barotrauma copia");
        Directory.Move(Raiz, copia);
        foreach (string r in new[] { copia, @"C:\", @"C:\Barotrauma" })
        {
            Assert.Equal((Path.Combine(r, "Barotrauma.exe"), r), (Motor.ComoSeJuega(r).FileName, Motor.ComoSeJuega(r).WorkingDirectory));
        }
    }

    [Theory, InlineData("1.0", "1.0.0.0", 0), InlineData("1.10.0", "1.9.9", 1), InlineData("v1.0.0", "1.0.1", -1), InlineData("nada", "1.0", null), InlineData(null, "1.0", null)]
    public void LasVersionesSeComparanPorNumeros(string? a, string b, int? orden) => Assert.Equal(orden, Motor.Comparar(a, b));
}
