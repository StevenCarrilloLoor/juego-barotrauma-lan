using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using BarotraumaLAN;
using Xunit;

public class ProtocoloPruebas
{
    private static readonly Anuncio Uno = new(7, "Los del submarino", "1.15.41.0", 27715, 2, 8, true, false);

    [Theory]
    [InlineData(false, false), InlineData(true, false), InlineData(false, true), InlineData(true, true)]
    public void LoQueSeEscribeSeLeeIgual(bool clave, bool ronda)
    {
        Anuncio a = Uno with { ConContrasena = clave, EnRonda = ronda };
        Assert.True(Protocolo.LeerRespuesta(Protocolo.Respuesta(99, a), out ulong ficha, out Anuncio? leido));
        Assert.Equal((99ul, a), (ficha, leido));
    }

    [Fact]
    public void LaPreguntaSoloValeEntera()
    {
        byte[] p = Protocolo.Pregunta(123);
        Assert.True(Protocolo.LeerPregunta(p, out ulong ficha));
        Assert.Equal(123ul, ficha);
        Assert.False(Protocolo.LeerPregunta(p[..^1], out _));
        Assert.False(Protocolo.LeerPregunta(new byte[Protocolo.TamanoPregunta], out _));
        Assert.False(Protocolo.LeerPregunta(Array.Empty<byte>(), out _));
    }

    [Fact]
    public void LaRespuestaNuncaEsMayorQueLaPregunta()
    {
        // Si lo fuera, cualquiera podria usar un servidor para multiplicar trafico contra otro.
        var a = Uno with { Nombre = new string('家', 5000), Version = new string('é', 5000) };
        Assert.InRange(Protocolo.Respuesta(1, a).Length, 1, Protocolo.TamanoPregunta);
    }

    [Fact]
    public void LaBasuraNoRompeNiCuela()
    {
        var azar = new Random(1);
        byte[] buena = Protocolo.Respuesta(1, Uno);
        for (int corte = 0; corte < buena.Length; corte++) { Assert.False(Protocolo.LeerRespuesta(buena[..corte], out _, out _)); }
        for (int i = 0; i < 20000; i++)
        {
            byte[] mala = (byte[])buena.Clone();
            for (int k = azar.Next(1, 6); k > 0; k--) { mala[azar.Next(mala.Length)] = (byte)azar.Next(256); }
            if (Protocolo.LeerRespuesta(mala, out _, out Anuncio? a))
            {
                Assert.InRange(a!.Puerto, 1, 65535);
                Assert.True(a.Nombre.Length <= Protocolo.MaxNombre && !a.Nombre.Any(char.IsControl) && !a.Nombre.Contains('\u2016'));
            }
        }
        Assert.False(Protocolo.LeerRespuesta(Protocolo.Respuesta(1, Uno with { Puerto = 0 }), out _, out _));
        Assert.False(Protocolo.LeerRespuesta(new byte[1500], out _, out _));
    }

    [Fact]
    public void ElNombreLlegaSinMarcasDeColorNiSaltos()
        => Assert.Equal("color:255,0,0Rojoend", Protocolo.Limpio(" \u2016color:255,0,0\u2016Ro\njo\u2016end\u2016\t", 60));
}

public class DireccionesPruebas
{
    private static TipoDeRed? Clase(string nombre, string descripcion, string ip, NetworkInterfaceType t = NetworkInterfaceType.Ethernet)
        => Direcciones.Clasificar(nombre, descripcion, t, IPAddress.Parse(ip));

    [Theory]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", "192.168.1.20", TipoDeRed.RedLocal)]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz", "198.51.100.7", TipoDeRed.RedLocal)]     // router con direcciones que no son privadas
    [InlineData("ZeroTier One [abc]", "ZeroTier Virtual Port", "10.1.2.3", TipoDeRed.ZeroTier)]
    [InlineData("Tailscale", "Tailscale Tunnel", "100.64.0.9", TipoDeRed.Tailscale)]
    [InlineData("Radmin VPN", "Famatech Radmin VPN Ethernet Adapter", "26.1.2.3", TipoDeRed.Radmin)]
    [InlineData("Hamachi", "LogMeIn Hamachi Virtual Ethernet Adapter", "25.1.2.3", TipoDeRed.Hamachi)]
    [InlineData("oficina", "WireGuard Tunnel", "10.9.0.2", TipoDeRed.OtraVpn)]
    [InlineData("Ethernet 5", "TAP-Windows Adapter V9", "10.8.0.2", TipoDeRed.OtraVpn)]
    public void CadaRedConSuNombre(string nombre, string descripcion, string ip, TipoDeRed tipo) => Assert.Equal(tipo, Clase(nombre, descripcion, ip));

    [Theory]
    [InlineData("vEthernet (WSL)", "Hyper-V Virtual Ethernet Adapter", "172.20.0.1")]
    [InlineData("VMware Network Adapter VMnet8", "VMware Virtual Ethernet Adapter", "192.168.80.1")]
    [InlineData("Ethernet", "Realtek", "169.254.10.10")]
    [InlineData("Ethernet", "Realtek", "127.0.0.1")]
    [InlineData("Ethernet", "Realtek", "fe80::1")]
    public void LoQueNoSirveParaJugarNoSeOfrece(string nombre, string descripcion, string ip) => Assert.Null(Clase(nombre, descripcion, ip));

    private static string Leidas(string? t) => string.Join(" ", Direcciones.Leer(t));

    [Theory]
    [InlineData("192.168.1.20", "192.168.1.20:27715")]
    [InlineData("192.168.1.20:28000", "192.168.1.20:28000")]
    [InlineData("entra aqui: 10.0.0.5:27715 o 26.1.2.3, ¿vale?", "10.0.0.5:27715 26.1.2.3:27715")]
    [InlineData("10.0.0.5 10.0.0.5:27715", "10.0.0.5:27715")]
    [InlineData("http://10.0.0.5:27717/", "10.0.0.5:27717")]
    [InlineData("256.1.1.1 1.2.3 1.2.3.4.5 010.0.0.1 0.0.0.0 255.255.255.255 1.2.3.4:0 1.2.3.4:70000", "")]
    [InlineData("", ""), InlineData(null, ""), InlineData("hola que tal", "")]
    public void LeeLoQueSePega(string? texto, string esperado) => Assert.Equal(esperado, Leidas(texto));

    [Fact]
    public void LaInvitacionSeLeeTalCual()
    {
        var redes = new[] { "192.168.1.20", "10.1.2.3", "26.1.2.3" }.Select(i => new Red(TipoDeRed.RedLocal, IPAddress.Parse(i), 24, "x")).ToList();
        Assert.Equal(redes.Select(r => new IPEndPoint(r.Ip, 27719)), Direcciones.Leer(Direcciones.Invitacion(redes, 27719)));
    }

    [Theory]
    [InlineData("pc-de-ana", "pc-de-ana", 27715), InlineData(" localhost:27717 ", "localhost", 27717), InlineData("casa.ejemplo.net", "casa.ejemplo.net", 27715)]
    public void TambienValeElNombreDelEquipo(string texto, string nombre, int puerto) => Assert.Equal((nombre, puerto), Direcciones.LeerNombre(texto));

    [Theory]
    [InlineData("hola que tal"), InlineData("1.2.3"), InlineData("pc:99999"), InlineData("-malo"), InlineData(""), InlineData(null)]
    public void LoQueNoEsUnNombreNo(string? texto) => Assert.Null(Direcciones.LeerNombre(texto));

    [Fact]
    public void DifusionYVecinos()
    {
        var casa = new Red(TipoDeRed.RedLocal, IPAddress.Parse("192.168.1.20"), 24, "x");
        Assert.Equal("192.168.1.255", casa.Difusion!.ToString());
        Assert.Equal(253, casa.Vecinos().Count());
        Assert.DoesNotContain(casa.Ip, casa.Vecinos());
        Assert.True(casa.Contiene(IPAddress.Parse("192.168.1.99")));
        Assert.False(casa.Contiene(IPAddress.Parse("192.168.2.99")));
        Assert.Empty(new Red(TipoDeRed.Radmin, IPAddress.Parse("26.1.2.3"), 8, "x").Vecinos());        // 16 millones: jamas una a una
        Assert.Null(new Red(TipoDeRed.Tailscale, IPAddress.Parse("100.64.0.9"), 32, "x").Difusion);
    }
}

public class CortafuegosPruebas
{
    private const string Exe = @"C:\Juegos\Barotrauma\DedicatedServer.exe";
    private static string Regla(string accion = "Allow", string perfil = "", string dir = "In", string activa = "TRUE", string protocolo = "17", string app = Exe)
        => $"v2.32|Action={accion}|Active={activa}|Dir={dir}|Protocol={protocolo}|{perfil}App={app}|Name=x|";

    private static PermisoDeRed Con(params string[] reglas) => Cortafuegos.Evaluar(reglas, Exe);

    [Fact]
    public void CadaCasoDeWindows()
    {
        Assert.Equal(PermisoDeRed.SinRegla, Con());
        Assert.Equal(PermisoDeRed.Permitido, Con(Regla()));
        Assert.Equal(PermisoDeRed.SoloEnParte, Con(Regla(perfil: "Profile=Private|")));
        Assert.Equal(PermisoDeRed.SoloEnParte, Con(Regla(perfil: "Profile=Public|")));
        Assert.Equal(PermisoDeRed.Permitido, Con(Regla(perfil: "Profile=Private|"), Regla(perfil: "Profile=Public|")));
        Assert.Equal(PermisoDeRed.Permitido, Con(Regla(perfil: "Profile=Private|Profile=Public|")));
        // En Windows gana el bloqueo, pero solo en el tipo de red de su regla: en casa se puede jugar aunque la publica no deje.
        Assert.Equal(PermisoDeRed.SoloEnParte, Con(Regla(), Regla("Block", "Profile=Public|")));
        Assert.Equal(PermisoDeRed.SoloEnParte, Con(Regla("Block", "Profile=Public|")));
        Assert.Equal(PermisoDeRed.Bloqueado, Con(Regla(), Regla("Block")));
        Assert.Equal(PermisoDeRed.Bloqueado, Con(Regla(), Regla("Block", "Profile=Public|"), Regla("Block", "Profile=Private|")));
    }

    [Fact]
    public void LasReglasQueNoTocanLaPartidaNoCuentan()
        => Assert.Equal(PermisoDeRed.SinRegla, Con(Regla(dir: "Out"), Regla(activa: "FALSE"), Regla(protocolo: "6"), Regla("Block", app: @"D:\Otro\DedicatedServer.exe"), "basura", ""));
}

public class SondaPruebas
{
    [Fact]
    public void ElSaludoTieneLaFormaDeLidgren()
    {
        byte[] s = SondaPartida.Saludo();
        Assert.Equal(131, s[0]);
        Assert.Equal((s.Length - 5) * 8, BitConverter.ToUInt16(s, 3));
        Assert.Contains("barolan-sonda", Encoding.ASCII.GetString(s));
        Assert.False(SondaPartida.EsRespuesta(s));
        Assert.True(SondaPartida.EsRespuesta(new byte[] { 135, 0, 0, 0, 0 }));
        Assert.False(SondaPartida.EsRespuesta(new byte[] { 135 }));
    }
}
