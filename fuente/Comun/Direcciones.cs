using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace BarotraumaLAN;

public enum TipoDeRed { RedLocal, ZeroTier, Radmin, Hamachi, Tailscale, OtraVpn }

/// <summary>Una direccion de este PC por la que pueden llegar los demas.</summary>
public sealed record Red(TipoDeRed Tipo, IPAddress Ip, int Prefijo, string Adaptador)
{
    /// <summary>Direccion de difusion de su subred, o null si no tiene (Tailscale da /32).</summary>
    public IPAddress? Difusion => Prefijo is >= 1 and <= 30 ? Direcciones.Desde(Direcciones.Numero(Ip) | ~Direcciones.Mascara(Prefijo)) : null;

    public bool Contiene(IPAddress otra)
        => otra.AddressFamily == AddressFamily.InterNetwork
           && (Direcciones.Numero(otra) & Direcciones.Mascara(Prefijo)) == (Direcciones.Numero(Ip) & Direcciones.Mascara(Prefijo));

    /// <summary>Las demas direcciones de una red pequena (casa: 254). Vacio en las grandes: preguntarlas una a una seria un barrido.</summary>
    public IEnumerable<IPAddress> Vecinos()
    {
        if (Prefijo is < 24 or > 30) { yield break; }
        uint yo = Direcciones.Numero(Ip), red = yo & Direcciones.Mascara(Prefijo), fin = red | ~Direcciones.Mascara(Prefijo);
        for (uint n = red + 1; n < fin; n++) { if (n != yo) { yield return Direcciones.Desde(n); } }
    }
}

/// <summary>Que redes tiene este PC y como se escriben y se leen las invitaciones. Sin nada del juego.</summary>
public static class Direcciones
{
    private static readonly Regex Virtuales = new(
        "hyper-v|vethernet|virtualbox|vmware|docker|wsl|teredo|bluetooth|npcap|loopback|wi-fi direct", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Vpn = new(
        "wireguard|wintun|tap-windows|openvpn|nordlynx|vpn|tunnel", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Redes utiles, en el orden en que conviene probarlas.</summary>
    public static List<Red> DeEstePc()
    {
        var redes = new List<Red>();
        NetworkInterface[] adaptadores;
        try { adaptadores = NetworkInterface.GetAllNetworkInterfaces(); }
        catch (NetworkInformationException) { return redes; }
        foreach (NetworkInterface i in adaptadores)
        {
            try
            {
                if (i.OperationalStatus != OperationalStatus.Up) { continue; }
                foreach (UnicastIPAddressInformation u in i.GetIPProperties().UnicastAddresses)
                {
                    if (Clasificar(i.Name, i.Description, i.NetworkInterfaceType, u.Address) is { } tipo)
                    {
                        redes.Add(new Red(tipo, u.Address, u.PrefixLength, i.Name));
                    }
                }
            }
            catch (NetworkInformationException) { }   // la VPN se apago mientras se leia
        }
        return redes.OrderBy(r => r.Tipo).ToList();
    }

    /// <summary>
    /// Que red es, o null si no sirve para jugar. Una tarjeta normal es «red local» tenga la direccion que tenga: hay
    /// routers que reparten direcciones que no son de las privadas.
    /// </summary>
    public static TipoDeRed? Clasificar(string nombre, string descripcion, NetworkInterfaceType clase, IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) { return null; }
        byte[] b = ip.GetAddressBytes();
        if (b[0] == 0 || (b[0] == 169 && b[1] == 254)) { return null; }
        string t = nombre + " " + descripcion;
        if (Tiene(t, "zerotier")) { return TipoDeRed.ZeroTier; }
        if (Tiene(t, "tailscale")) { return TipoDeRed.Tailscale; }
        if (Tiene(t, "hamachi")) { return TipoDeRed.Hamachi; }
        if (Tiene(t, "radmin")) { return TipoDeRed.Radmin; }
        if (clase == NetworkInterfaceType.Loopback || Virtuales.IsMatch(t)) { return null; }
        if (Vpn.IsMatch(t) || clase is NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp) { return TipoDeRed.OtraVpn; }
        return TipoDeRed.RedLocal;
    }

    private static bool Tiene(string texto, string que) => texto.Contains(que, StringComparison.OrdinalIgnoreCase);

    public static uint Mascara(int prefijo) => prefijo <= 0 ? 0u : uint.MaxValue << (32 - prefijo);

    public static uint Numero(IPAddress ip)
    {
        byte[] b = ip.GetAddressBytes();
        return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
    }

    public static IPAddress Desde(uint n) => new(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n });

    // --- Invitaciones ---------------------------------------------------------------------------------------------

    private static readonly Regex ConIp = new(@"(?<![\d.])(\d{1,3}(?:\.\d{1,3}){3})(?![\d.])(?::(\d{1,5}))?", RegexOptions.Compiled);
    public const int MaxDirecciones = 12;

    /// <summary>Texto para mandar a un amigo. Lo lee <see cref="Leer"/> tal cual, aunque llegue pegado con otras cosas.</summary>
    public static string Invitacion(IEnumerable<Red> redes, int puerto)
        => string.Join(" ", redes.Select(r => $"{r.Ip}:{puerto}").Distinct().Take(MaxDirecciones));

    /// <summary>Saca todas las direcciones IPv4 (con o sin puerto) de lo que se haya escrito o pegado, sin repetir y en orden.</summary>
    public static List<IPEndPoint> Leer(string? texto, int puertoPorDefecto = Protocolo.PuertoPartida)
    {
        var lista = new List<IPEndPoint>();
        foreach (Match m in ConIp.Matches(texto ?? ""))
        {
            string[] partes = m.Groups[1].Value.Split('.');
            // Sin ceros delante: IPAddress.Parse leeria 010 como octal.
            if (partes.Any(p => !byte.TryParse(p, out byte v) || p != v.ToString())) { continue; }
            int puerto = puertoPorDefecto;
            if (m.Groups[2].Success && (!int.TryParse(m.Groups[2].Value, out puerto) || puerto is < 1 or > 65535)) { continue; }
            var ip = IPAddress.Parse(m.Groups[1].Value);
            if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.Broadcast)) { continue; }
            var punto = new IPEndPoint(ip, puerto);
            if (!lista.Contains(punto)) { lista.Add(punto); }
            if (lista.Count == MaxDirecciones) { break; }
        }
        return lista;
    }

    /// <summary>Nombre de equipo «solo» (sin espacios ni IP dentro), por si alguien usa el nombre del PC. Null si no lo parece.</summary>
    public static (string Nombre, int Puerto)? LeerNombre(string? texto, int puertoPorDefecto = Protocolo.PuertoPartida)
    {
        Match m = Regex.Match((texto ?? "").Trim(), @"^([A-Za-z0-9](?:[A-Za-z0-9\-]{0,62})(?:\.[A-Za-z0-9\-]{1,63})*)(?::(\d{1,5}))?$");
        if (!m.Success || m.Groups[1].Value.All(c => char.IsDigit(c) || c == '.')) { return null; }
        int puerto = puertoPorDefecto;
        if (m.Groups[2].Success && (!int.TryParse(m.Groups[2].Value, out puerto) || puerto is < 1 or > 65535)) { return null; }
        return (m.Groups[1].Value, puerto);
    }
}
