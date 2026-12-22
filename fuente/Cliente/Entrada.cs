using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Barotrauma;
using Barotrauma.Networking;

namespace BarotraumaLAN;

/// <summary>
/// Entrar en una partida por direccion. Antes de conectar pregunta si hay alguien: asi una direccion equivocada se dice en
/// cuatro segundos y con las causas, en vez del «tiempo agotado» del juego; y si te pasan varias direcciones (red de casa,
/// VPN) se entra por la primera que funcione.
/// </summary>
internal sealed class Entrada
{
    private const int EsperaMs = 4000;

    private readonly Preferencias preferencias;
    private Task<IPEndPoint?>? busqueda;
    private CancellationTokenSource corte = new();
    private GUIMessageBox? cuadro;
    private string jugador = "", escrito = "";

    /// <summary>Al desconectarse hay que volver al panel LAN y no al explorador de servidores.</summary>
    public bool VolverAlPanel { get; private set; }

    public Entrada(Preferencias preferencias) => this.preferencias = preferencias;

    public bool Buscando => busqueda is not null;

    /// <summary>Devuelve false si en el texto no hay ninguna direccion.</summary>
    public bool PorTexto(string jugador, string texto)
    {
        if (Buscando || GameMain.Client is not null) { return true; }
        List<IPEndPoint> direcciones = Direcciones.Leer(texto);
        var nombre = direcciones.Count == 0 ? Direcciones.LeerNombre(texto) : null;
        if (direcciones.Count == 0 && nombre is null) { return false; }

        this.jugador = jugador;
        escrito = Protocolo.Limpio(texto, 120);
        corte = new CancellationTokenSource();
        CancellationToken ficha = corte.Token;
        busqueda = Task.Run(async () =>
        {
            if (nombre is { } n)
            {
                try
                {
                    IPAddress[] ips = await Dns.GetHostAddressesAsync(n.Nombre, AddressFamily.InterNetwork, ficha).ConfigureAwait(false);
                    direcciones = ips.Take(Direcciones.MaxDirecciones).Select(ip => new IPEndPoint(ip, n.Puerto)).ToList();
                }
                catch (SocketException) { return null; }
            }
            return await Buscador.QuienContesta(direcciones, EsperaMs, ficha).ConfigureAwait(false);
        }, ficha);
        var aviso = new Aviso(T.De("buscando.titulo"), escrito);
        aviso.BotonChico(TextManager.Get("Cancel"), 214, 20).OnClicked = (_, _) => { Abandonar(); return true; };
        cuadro = aviso.Montar();
        return true;
    }

    public void Entrar(string jugador, IPEndPoint direccion, string partida)
    {
        if (GameMain.Client is not null) { return; }
        preferencias.Recordar(direccion);
        try
        {
            GameMain.Client = new GameClient(jugador, new LidgrenEndpoint(direccion), partida, Option<int>.None());
            VolverAlPanel = true;
        }
        catch (Exception e)     // como hace el juego en su explorador: sin esto, un fallo de red al abrir la conexion cerraria el juego
        {
            DebugConsole.ThrowError("[Partida LAN] No se pudo abrir la conexion", e);
            Aviso.Decir(TextManager.Get("Error"), e.Message);
        }
    }

    /// <summary>Una vez por fotograma, en el hilo del juego.</summary>
    public void Actualizar()
    {
        if (busqueda is { IsCompleted: true } lista)
        {
            busqueda = null;
            cuadro?.Close();
            cuadro = null;
            if (lista.IsCanceled) { return; }
            if (lista.IsCompletedSuccessfully && lista.Result is { } direccion) { Entrar(jugador, direccion, ""); }
            else { Aviso.Decir(T.De("error.nadie.titulo"), T.De("error.nadie.texto", ("[direccion]", escrito)), Alignment.TopLeft); }
        }
        // Ya de vuelta en el menu por otro camino: el explorador de servidores vuelve a ser el de siempre.
        else if (VolverAlPanel && GameMain.Client is null) { YaVolvio(); }
        else if (VolverAlPanel && GameMain.Client is { } cliente && SinPartida(cliente))
        {
            cliente.Quit();
            GameMain.Client = null;
        }
    }

    /// <summary>
    /// Se cancelo «la partida esta llena» (o la cola). El juego deja ahi su cliente, ya sin conexion, porque cuenta con que se
    /// salga de su explorador, que lo limpia. Aqui no se ha salido del menu: con el puesto, el panel no hace nada.
    /// </summary>
    private static bool SinPartida(GameClient cliente)
        => cliente.ClientPeer is { IsActive: false } && Screen.Selected == GameMain.MainMenuScreen
           && !CoroutineManager.IsCoroutineRunning("WaitInServerQueue") && GUIMessageBox.VisibleBox is null;

    public void Abandonar()
    {
        corte.Cancel();
        busqueda = null;
        cuadro?.Close();
        cuadro = null;
    }

    /// <summary>
    /// Se acabo esa partida. Si se estaba en su cola y la cerraron, el juego no para la cola: seguiria llamando a una partida que
    /// ya no existe y, al rendirse, echaria al jugador de la siguiente.
    /// </summary>
    public void YaVolvio()
    {
        VolverAlPanel = false;
        CoroutineManager.StopCoroutines("WaitInServerQueue");
    }
}
