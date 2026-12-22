using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace BarotraumaLAN;

/// <summary>Una partida que ha contestado, con la mejor direccion para entrar.</summary>
internal sealed class Encontrada
{
    public required Anuncio Anuncio;
    public required IPEndPoint Direccion;
    public TipoDeRed? Red;          // null: este mismo PC
    public long VistaMs;            // cuando contesto por ultima vez desde Direccion
}

/// <summary>
/// Busca partidas LAN. La red va en tareas de fondo; el menu la lee con <see cref="Recoger"/> desde el hilo del juego.
/// Como pregunta: difusion en cada red (red local, ZeroTier, Radmin, Hamachi la reparten), uno a uno en las redes de casa
/// (hay puntos de acceso que no pasan la difusion), los companeros de Tailscale (no tiene difusion) y las direcciones
/// donde ya se jugo.
/// </summary>
internal sealed class Buscador : IDisposable
{
    private const int CadaMs = 2500, CaducaMs = 9000, CalladaMs = 6000, TailscaleCadaMs = 30_000;
    // Topes para que un equipo de la red que conteste sin parar no pueda llenar la lista ni la memoria.
    private const int MaxPartidas = 60, MaxPorEquipo = 4, MaxEnCola = 300;

    private readonly ConcurrentQueue<(Anuncio Anuncio, IPEndPoint Origen)> llegadas = new();
    private readonly ConcurrentDictionary<ulong, long> preguntas = new();   // ficha -> cuando se mando
    private readonly CancellationTokenSource fin = new();
    private readonly List<IPAddress> conocidas;
    private readonly Dictionary<ulong, Encontrada> partidas = new();
    private volatile IReadOnlyList<IPAddress> tailscale = Array.Empty<IPAddress>();
    /// <summary>Donde estan las partidas de la lista: se les pregunta en cada ronda, no solo cuando se barre la red.</summary>
    private volatile IReadOnlyList<IPAddress> vistas = Array.Empty<IPAddress>();
    private volatile bool barrer = true;
    private long tailscaleMs;       // cuando se le pregunto por ultima vez; 0: hacerlo ya
    private volatile int rondas;
    private volatile List<Red> redes = new();

    /// <summary>Rondas terminadas: hasta la primera, el menu dice «buscando» y no «no hay ninguna».</summary>
    public int Rondas => rondas;
    /// <summary>Las redes de este PC, vistas en la ultima ronda (encender una VPN con el menu abierto se nota solo).</summary>
    public IReadOnlyList<Red> Redes => redes;

    public Buscador(IEnumerable<IPAddress> conocidas)
    {
        this.conocidas = conocidas.Distinct().Take(24).ToList();
        Task.Run(Bucle);
    }

    /// <summary>Volver a preguntar tambien uno a uno en la red de casa y a Tailscale (boton Actualizar).</summary>
    public void Actualizar()
    {
        Interlocked.Exchange(ref tailscaleMs, 0);
        barrer = true;
    }

    /// <summary>Hilo del juego. Devuelve las partidas vigentes y si algo cambio desde la ultima vez.</summary>
    public (List<Encontrada> Partidas, bool Cambio) Recoger()
    {
        bool cambio = false;
        long ahora = Environment.TickCount64;
        while (llegadas.TryDequeue(out var l))
        {
            TipoDeRed? red = IPAddress.IsLoopback(l.Origen.Address) || redes.Any(r => r.Ip.Equals(l.Origen.Address))
                ? null
                : redes.FirstOrDefault(r => r.Contiene(l.Origen.Address))?.Tipo
                  ?? (tailscale.Contains(l.Origen.Address) ? TipoDeRed.Tailscale : TipoDeRed.OtraVpn);
            if (!partidas.TryGetValue(l.Anuncio.Id, out Encontrada? e))
            {
                if (partidas.Count >= MaxPartidas || !Cabe(l.Origen)) { continue; }
                partidas[l.Anuncio.Id] = new Encontrada { Anuncio = l.Anuncio, Direccion = l.Origen, Red = red, VistaMs = ahora };
                cambio = true;
                continue;
            }
            // La misma partida por otra red: gana la primera de la lista de redes (local antes que VPN) o, si la que habia ya no
            // contesta, la que contesta. Una respuesta por otro camino no da por viva la direccion que se ensena.
            bool misma = l.Origen.Equals(e.Direccion);
            if (!misma && ((Orden(red) >= Orden(e.Red) && ahora - e.VistaMs < CalladaMs) || !Cabe(l.Origen))) { continue; }
            cambio |= !misma || e.Anuncio != l.Anuncio;
            (e.Anuncio, e.Direccion, e.Red, e.VistaMs) = (l.Anuncio, l.Origen, red, ahora);
        }
        foreach (var vieja in partidas.Where(p => ahora - p.Value.VistaMs > CaducaMs).Select(p => p.Key).ToList())
        {
            partidas.Remove(vieja);
            cambio = true;
        }
        if (cambio) { vistas = partidas.Values.Select(p => p.Direccion.Address).Distinct().ToList(); }
        return (partidas.Values.OrderBy(p => p.Anuncio.Nombre, StringComparer.CurrentCultureIgnoreCase).ToList(), cambio);

        static int Orden(TipoDeRed? r) => r is null ? -1 : (int)r;
        bool Cabe(IPEndPoint origen) => partidas.Values.Count(p => p.Direccion.Address.Equals(origen.Address)) < MaxPorEquipo;
    }

    private async Task Bucle()
    {
        var zocalos = new List<(Socket Zocalo, Red? Red)>();
        try
        {
            Abrir(IPAddress.Loopback, null);
            while (!fin.IsCancellationRequested)
            {
                try { await Ronda().ConfigureAwait(false); }
                // Pase lo que pase con una tarjeta de red, la busqueda sigue en la ronda siguiente.
                catch (Exception e) when (e is not OperationCanceledException) { await Task.Delay(1000, fin.Token).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) { }
        finally { foreach (var z in zocalos) { z.Zocalo.Dispose(); } }

        async Task Ronda()
        {
            List<Red> ahora = Direcciones.DeEstePc();
            if (!ahora.SequenceEqual(redes)) { redes = ahora; }
            // Un zocalo por red: con uno solo, Windows manda la difusion por la tarjeta que el quiera. El que no se pueda abrir se
            // intenta en cada ronda: la direccion de una VPN recien encendida tarda unos segundos en valer.
            foreach (var z in zocalos.Where(z => z.Red is not null && !ahora.Contains(z.Red)).ToList())
            {
                z.Zocalo.Dispose();
                zocalos.Remove(z);
            }
            foreach (Red r in ahora.Where(r => zocalos.All(z => z.Red != r)).ToList()) { barrer |= Abrir(r.Ip, r); }
            // El amigo puede conectarse a Tailscale con el panel ya abierto.
            long reloj = Environment.TickCount64, preguntado = Interlocked.Read(ref tailscaleMs);
            if ((preguntado == 0 || reloj - preguntado > TailscaleCadaMs) && ahora.Any(r => r.Tipo == TipoDeRed.Tailscale))
            {
                Interlocked.Exchange(ref tailscaleMs, reloj);
                _ = Task.Run(BuscarEnTailscale);
            }
            bool uno_a_uno = barrer;
            barrer = false;
            foreach (var (zocalo, red) in zocalos)
            {
                foreach (IPAddress destino in Destinos(red, uno_a_uno)) { Preguntar(zocalo, destino); }
            }
            await Task.Delay(700, fin.Token).ConfigureAwait(false);
            rondas++;
            for (int t = 700; t < CadaMs && !barrer; t += 100) { await Task.Delay(100, fin.Token).ConfigureAwait(false); }
            long limite = Environment.TickCount64 - CaducaMs;
            foreach (var p in preguntas) { if (p.Value < limite) { preguntas.TryRemove(p.Key, out _); } }
        }

        bool Abrir(IPAddress ip, Red? red)
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
            try
            {
                if (OperatingSystem.IsWindows()) { s.IOControl(unchecked((int)0x9800000C), new byte[4], null); }
                s.Bind(new IPEndPoint(ip, 0));
            }
            catch (SocketException) { s.Dispose(); return false; }   // una VPN que se apaga en este momento no estropea las demas
            zocalos.Add((s, red));
            _ = Escuchar(s);
            return true;
        }
    }

    private IEnumerable<IPAddress> Destinos(Red? red, bool unoAUno)
    {
        // Si el punto de acceso no pasa la difusion, solo se la encontro barriendo: sin esto se iria de la lista a los 9 segundos.
        foreach (IPAddress v in vistas) { if (red is null ? IPAddress.IsLoopback(v) : red.Contiene(v)) { yield return v; } }
        if (red is null) { yield return IPAddress.Loopback; yield break; }
        if (red.Difusion is { } difusion) { yield return difusion; }
        if (red.Tipo == TipoDeRed.Tailscale) { foreach (IPAddress a in tailscale) { yield return a; } }
        foreach (IPAddress c in conocidas) { if (red.Contiene(c)) { yield return c; } }
        if (unoAUno && red.Tipo == TipoDeRed.RedLocal) { foreach (IPAddress v in red.Vecinos()) { yield return v; } }
    }

    private void Preguntar(Socket zocalo, IPAddress destino)
    {
        ulong ficha = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        preguntas[ficha] = Environment.TickCount64;
        try { zocalo.SendTo(Protocolo.Pregunta(ficha), new IPEndPoint(destino, Protocolo.PuertoBusqueda)); }
        catch (SocketException) { }          // red inalcanzable: se nota en que no contesta nadie
        catch (ObjectDisposedException) { }
    }

    private async Task Escuchar(Socket zocalo)
    {
        byte[] bufer = new byte[65536];   // como en Respondedor: uno que no cupiera daria error y pausaria a las partidas de verdad
        while (!fin.IsCancellationRequested)
        {
            try
            {
                var r = await zocalo.ReceiveFromAsync(bufer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), fin.Token).ConfigureAwait(false);
                if (Protocolo.LeerRespuesta(bufer.AsSpan(0, r.ReceivedBytes).ToArray(), out ulong ficha, out Anuncio? anuncio)
                    && preguntas.ContainsKey(ficha) && llegadas.Count < MaxEnCola)
                {
                    // La IP es la de quien contesta y no la que diga el: nadie puede mandarte a otro sitio.
                    llegadas.Enqueue((anuncio!, new IPEndPoint(((IPEndPoint)r.RemoteEndPoint).Address, anuncio!.Puerto)));
                }
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { await Task.Delay(50).ConfigureAwait(false); }
        }
    }

    /// <summary>Tailscale no reparte difusion: se le pregunta a su propio programa quien esta conectado (solo leer).</summary>
    private void BuscarEnTailscale()
    {
        try
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tailscale", "tailscale.exe");
            if (!File.Exists(exe)) { return; }
            using Process p = Process.Start(new ProcessStartInfo(exe, "status --json") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            Task<string> salida = p.StandardOutput.ReadToEndAsync();
            if (!p.WaitForExit(4000)) { p.Kill(); return; }
            List<IPAddress> ahora = CompanerosDeTailscale(salida.Result);
            if (ahora.SequenceEqual(tailscale)) { return; }
            tailscale = ahora;
            barrer = true;
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException or AggregateException) { }
    }

    internal static List<IPAddress> CompanerosDeTailscale(string json)
    {
        var lista = new List<IPAddress>();
        using JsonDocument doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Peer", out JsonElement companeros) || companeros.ValueKind != JsonValueKind.Object) { return lista; }
        foreach (JsonProperty c in companeros.EnumerateObject())
        {
            if (c.Value.TryGetProperty("Online", out JsonElement en) && en.ValueKind == JsonValueKind.False) { continue; }
            if (!c.Value.TryGetProperty("TailscaleIPs", out JsonElement ips) || ips.ValueKind != JsonValueKind.Array) { continue; }
            foreach (JsonElement ip in ips.EnumerateArray())
            {
                if (IPAddress.TryParse(ip.GetString(), out IPAddress? a) && a.AddressFamily == AddressFamily.InterNetwork) { lista.Add(a); }
            }
        }
        return lista.Take(64).ToList();
    }

    public void Dispose() => fin.Cancel();

    /// <summary>
    /// Pregunta a la vez a varias direcciones si hay un servidor del juego en ese puerto. Gana la primera que conteste; si
    /// contestan casi a la vez, la que va antes en la lista (la red de casa antes que una VPN). Null si ninguna.
    /// </summary>
    public static async Task<IPEndPoint?> QuienContesta(IReadOnlyList<IPEndPoint> direcciones, int plazoMs, CancellationToken corte)
    {
        using var resto = CancellationTokenSource.CreateLinkedTokenSource(corte);
        Task<bool>[] intentos = direcciones.Select(d => Contesta(d, plazoMs, resto.Token)).ToArray();
        var pendientes = new List<Task<bool>>(intentos);
        while (pendientes.Count > 0)
        {
            Task<bool> hecho = await Task.WhenAny(pendientes).ConfigureAwait(false);
            pendientes.Remove(hecho);
            if (!await hecho.ConfigureAwait(false)) { continue; }
            try { await Task.Delay(MargenMs, corte).ConfigureAwait(false); }
            catch (OperationCanceledException) { return null; }
            int gana = Array.FindIndex(intentos, i => i.IsCompletedSuccessfully && i.Result);
            resto.Cancel();
            return direcciones[gana];
        }
        return null;
    }

    /// <summary>¿La partida de este equipo en ese puerto se anuncia, o solo se podra entrar por direccion?</summary>
    public static async Task<bool> SeAnuncia(int puerto, int plazoMs, CancellationToken corte)
    {
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(corte);
        plazo.CancelAfter(plazoMs);
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        byte[] bufer = new byte[1500];
        try
        {
            s.Connect(IPAddress.Loopback, Protocolo.PuertoBusqueda);
            while (true)
            {
                using var turno = CancellationTokenSource.CreateLinkedTokenSource(plazo.Token);
                turno.CancelAfter(300);
                try
                {
                    s.Send(Protocolo.Pregunta(1));
                    int n = await s.ReceiveAsync(bufer, SocketFlags.None, turno.Token).ConfigureAwait(false);
                    if (Protocolo.LeerRespuesta(bufer.AsSpan(0, n).ToArray(), out _, out Anuncio? a)) { return a!.Puerto == puerto; }
                }
                catch (OperationCanceledException) when (!plazo.IsCancellationRequested) { }
                catch (SocketException) { await Task.Delay(200, plazo.Token).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) { return false; }
    }

    private const int MargenMs = 250;

    public static async Task<bool> Contesta(IPEndPoint direccion, int plazoMs, CancellationToken corte)
    {
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(corte);
        plazo.CancelAfter(plazoMs);
        using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            s.Connect(direccion);
            Task reintentos = Task.Run(async () =>
            {
                while (!plazo.IsCancellationRequested) { s.Send(SondaPartida.Saludo()); await Task.Delay(400, plazo.Token).ConfigureAwait(false); }
            }, plazo.Token);
            byte[] bufer = new byte[1500];
            while (true)
            {
                try
                {
                    int n = await s.ReceiveAsync(bufer, SocketFlags.None, plazo.Token).ConfigureAwait(false);
                    if (SondaPartida.EsRespuesta(bufer.AsSpan(0, n))) { plazo.Cancel(); return true; }
                }
                // Puerto cerrado: puede ser que el servidor aun este arrancando. Se sigue hasta el plazo.
                catch (SocketException) { await Task.Delay(100, plazo.Token).ConfigureAwait(false); }
            }
        }
        catch (OperationCanceledException) { return false; }
        catch (SocketException) { return false; }
    }
}
