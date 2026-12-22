using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Barotrauma;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;

namespace BarotraumaLAN;

/// <summary>
/// Crear una partida LAN. Es el «alojar servidor» del propio juego (el mismo DedicatedServer.exe, que se cierra al salir
/// el anfitrion) con tres diferencias: funciona sin Steam, usa un puerto propio y lleva la marca <see cref="Protocolo.Marca"/>.
/// </summary>
internal sealed class Anfitrion
{
    public const int MinJugadores = 2, MaxJugadores = 16;
    private const int EsperaMaximaMs = 120_000, EsperaSenalMs = 15_000, CierreMaximoMs = 10_000;

    /// <summary>El servidor del juego, junto a Barotrauma.exe.</summary>
    internal static string Ejecutable = "DedicatedServer.exe";

    private enum Paso { Parado, EsperandoSubmarinos, EsperandoServidor }
    private enum Respuesta { Listo, NoContesta, SinMod }

    private Paso paso;
    private (string Jugador, string Partida, int Maximo, string Contrasena) pedido;
    private int puerto, clave;
    private GUIMessageBox? cuadro;
    private Task<Respuesta>? contesta;
    private CancellationTokenSource corte = new();
    private GameClient? miCliente;
    private bool invitacionVista, seAnuncia;
    /// <summary>Un servidor cancelado que aun se esta cerrando: atiende la orden cuando acaba de cargar.</summary>
    private (Process Servidor, long Limite)? cierre;
    /// <summary>
    /// Los ajustes de los servidores normales, hasta que el nuestro confirma que lleva el mod. Si no lo llevara (su DLL no se pudo
    /// cargar), el juego abriria un servidor normal y los pisaria: se reponen al cerrarlo.
    /// </summary>
    private (string Fichero, byte[]? Contenido)? ajustesDeSiempre;

    public bool Creando => paso != Paso.Parado;
    /// <summary>Se esta en una partida LAN creada aqui.</summary>
    public bool EsMia => miCliente is not null && ReferenceEquals(GameMain.Client, miCliente);

    public void Crear(string jugador, string partida, int maximo, string contrasena)
    {
        if (Creando || GameMain.Client is not null) { return; }
        if (!EstaLaParteDelServidor()) { Error(T.De("error.incompleto")); return; }
        pedido = (jugador, partida, Math.Clamp(maximo, MinJugadores, MaxJugadores), contrasena);
        corte = new CancellationTokenSource();
        // Windows pregunta justo ahora, con el nombre de un programa que nadie conoce: hay que decirlo antes.
        cuadro = CuadroDeCrear(Cortafuegos.Mirar(Ejecutable) == PermisoDeRed.SinRegla);
        cuadro.Buttons[0].OnClicked = (_, _) => { Abandonar(); return true; };
        // El juego necesita tener calculadas las huellas de los submarinos para comparar los del servidor con los suyos.
        paso = Paso.EsperandoSubmarinos;
    }

    /// <summary>El aviso de mientras se crea. Aparte de <see cref="Crear"/> para poder verlo con la pregunta de Windows y sin ella.</summary>
    internal static GUIMessageBox CuadroDeCrear(bool preguntaraWindows)
    {
        var aviso = new Aviso(T.De("creando.titulo"), T.De("creando.texto"));
        if (preguntaraWindows) { aviso.Recuadro(T.De("creando.permiso"), T.De("creando.permiso.nota"), 18); }
        aviso.BotonChico(TextManager.Get("Cancel"), 214, 20);
        return aviso.Montar();
    }

    /// <summary>Una vez por fotograma, en el hilo del juego.</summary>
    public void Actualizar()
    {
        try
        {
            if (cierre is { } c && (c.Servidor.HasExited || Environment.TickCount64 > c.Limite)) { AcabarCierre(); }
            // Mientras se creaba, el juego entro en otra partida (una invitacion de Steam aceptada): manda esa.
            if (Creando && GameMain.Client is not null) { Abandonar(); }
            switch (paso)
            {
                case Paso.EsperandoSubmarinos when cierre is null && !SubmarineInfo.SavedSubmarines.Any(s => s.CalculatingHash):
                    Arrancar();
                    break;
                case Paso.EsperandoServidor when !ChildServerRelay.IsProcessAlive:
                    LocalizedString motivo = ChildServerRelay.Process?.ExitCode == Protocolo.SalidaSinMod ? T.De("error.sinmod") : ChildServerRelay.CrashMessage;
                    Abandonar();
                    Error(motivo);
                    break;
                case Paso.EsperandoServidor when contesta!.IsCompleted:
                    Respuesta r = contesta.Result;
                    if (r == Respuesta.Listo) { Entrar(); }
                    else { Abandonar(); Error(T.De(r == Respuesta.SinMod ? "error.incompleto" : "error.tarda")); }
                    break;
            }
        }
        catch (Exception e)
        {
            Abandonar();
            DebugConsole.ThrowError("[Partida LAN] No se pudo crear la partida", e);
            Error(e.Message);
        }

        if (EsMia && !invitacionVista && Screen.Selected == GameMain.NetLobbyScreen)
        {
            invitacionVista = true;
            MostrarInvitacion();
        }
    }

    private void Arrancar()
    {
        puerto = PuertoLibre() ?? throw new InvalidOperationException(T.De("error.puertos").Value);
        clave = RandomNumberGenerator.GetInt32(1, int.MaxValue);
        var argumentos = new List<string>
        {
            "-name", pedido.Partida,
            "-port", puerto.ToString(),
            "-public", "false",
            "-maxplayers", pedido.Maximo.ToString()
        };
        if (pedido.Contrasena.Length > 0) { argumentos.AddRange(new[] { "-password", pedido.Contrasena }); }
        else { argumentos.Add("-nopassword"); }
        argumentos.AddRange(new[] { "-ownerkey", clave.ToString(), Protocolo.Marca });

        var info = new ProcessStartInfo
        {
            FileName = Path.GetFullPath(Ejecutable),
            WorkingDirectory = Directory.GetCurrentDirectory(),
            CreateNoWindow = true,
            UseShellExecute = false,
            WindowStyle = ProcessWindowStyle.Hidden
        };
        argumentos.ForEach(info.ArgumentList.Add);

        string ajustes = Path.Combine(Path.GetDirectoryName(info.FileName)!, "serversettings.xml");
        ajustesDeSiempre = (ajustes, File.Exists(ajustes) ? File.ReadAllBytes(ajustes) : null);
        GameMain.ResetNetLobbyScreen();
        ChildServerRelay.Start(info);
        // Se entra en cuanto contesta, no tras una espera fija: con disco lento o muchos mods el servidor tarda.
        contesta = Esperar(puerto, ChildServerRelay.Process.Id, corte.Token);
        paso = Paso.EsperandoServidor;
    }

    private async Task<Respuesta> Esperar(int puerto, int proceso, CancellationToken corte)
    {
        if (!await Buscador.Contesta(new IPEndPoint(IPAddress.Loopback, puerto), EsperaMaximaMs, corte).ConfigureAwait(false)) { return Respuesta.NoContesta; }
        // Que alguien conteste no basta: podria ser un servidor sin el mod, o el de otra copia del juego que cogio el mismo puerto.
        for (long limite = Environment.TickCount64 + EsperaSenalMs; ; await Task.Delay(100, corte).ConfigureAwait(false))
        {
            if (OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(Protocolo.Senal(proceso), out EventWaitHandle? senal)) { senal.Dispose(); break; }
            if (Environment.TickCount64 > limite) { return Respuesta.SinMod; }
        }
        seAnuncia = await Buscador.SeAnuncia(puerto, 1500, corte).ConfigureAwait(false);
        return Respuesta.Listo;
    }

    /// <summary>La DLL del servidor va junto a esta: puede faltar (un antivirus, una copia a medias) o ser de otra version.</summary>
    private static bool EstaLaParteDelServidor()
    {
        Assembly esta = typeof(Anfitrion).Assembly;
        string servidor = Path.Combine(Path.GetDirectoryName(esta.Location) ?? "", "BarotraumaLAN.Servidor.dll");
        try { return AssemblyName.GetAssemblyName(servidor).Version == esta.GetName().Version; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or BadImageFormatException) { return false; }
    }

    private void Entrar()
    {
        // Antes de dar esto por acabado: si el cliente no se pudiera crear, Abandonar todavia sabe que hay un servidor que cerrar.
        GameMain.Client = miCliente = new GameClient(pedido.Jugador, new LidgrenEndpoint(IPAddress.Loopback, puerto),
            pedido.Partida, Option.Some(clave));
        paso = Paso.Parado;
        ajustesDeSiempre = null;
        cuadro?.Close();
        cuadro = null;
        invitacionVista = false;
    }

    /// <summary>
    /// Deja de crear. El servidor que ya hubiera arrancado se cierra por la via del juego, pero sin esperarlo aqui: la
    /// espera del juego (AttemptGracefulShutDown) deja la pantalla congelada dos segundos.
    /// </summary>
    public void Abandonar()
    {
        bool conServidor = paso == Paso.EsperandoServidor;
        paso = Paso.Parado;
        corte.Cancel();
        cuadro?.Close();
        cuadro = null;
        if (!conServidor || ChildServerRelay.Process is not { } servidor) { return; }
        cierre = (servidor, Environment.TickCount64 + CierreMaximoMs);
        ChildServerRelay.status = ChildServerRelay.StatusEnum.RequestedShutDown;
        ChildServerRelay.writeManualResetEvent?.Set();
    }

    private void AcabarCierre()
    {
        if (cierre is not { } c) { return; }
        cierre = null;
        if (ReferenceEquals(ChildServerRelay.Process, c.Servidor)) { ChildServerRelay.ForceShutDown(); }
        ReponerAjustes();
    }

    /// <summary>Con el servidor ya cerrado. Si llevaba el mod no los ha tocado y aqui no se escribe nada.</summary>
    private void ReponerAjustes()
    {
        if (ajustesDeSiempre is not var (fichero, contenido)) { return; }
        ajustesDeSiempre = null;
        try
        {
            byte[]? ahora = File.Exists(fichero) ? File.ReadAllBytes(fichero) : null;
            if (contenido is null) { if (ahora is not null) { File.Delete(fichero); } }
            else if (ahora is null || !ahora.AsSpan().SequenceEqual(contenido)) { File.WriteAllBytes(fichero, contenido); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            DebugConsole.ThrowError($"[Partida LAN] No se pudieron reponer los ajustes de {fichero}", e);
        }
    }

    /// <summary>El juego se cierra, se quita el mod o se va a abrir otro servidor: aqui ya no se puede dejar nada a medias.</summary>
    public void CerrarYa()
    {
        Abandonar();
        if (cierre is null) { return; }
        ChildServerRelay.AttemptGracefulShutDown();
        cierre = null;
        ReponerAjustes();
    }

    private static void Error(LocalizedString texto) => Aviso.Decir(T.De("error.crear"), texto);

    /// <summary>El primer puerto UDP libre desde el de siempre. Se salta el de busqueda.</summary>
    internal static int? PuertoLibre()
    {
        var ocupados = IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Select(p => p.Port).ToHashSet();
        for (int p = Protocolo.PuertoPartida; p < Protocolo.PuertoPartida + 20; p++)
        {
            if (p != Protocolo.PuertoBusqueda && !ocupados.Contains(p)) { return p; }
        }
        return null;
    }

    /// <summary>Como entran los demas: direcciones para mandar y si Windows los deja pasar.</summary>
    public void MostrarInvitacion()
    {
        List<Red> redes = Direcciones.DeEstePc();
        string invitacion = Direcciones.Invitacion(redes, puerto);
        var filas = redes.Take(Direcciones.MaxDirecciones).Select(r => ($"{r.Ip}:{puerto}", $"{T.Red(r.Tipo)}: {T.Quien(r.Tipo)}")).ToList();
        var aviso = new Aviso(T.De("invitar.titulo"), T.De("invitar.frase"), 0.375f, Aviso.AnchoDeFilas(filas));
        aviso.Cuadro.UserData = "barolan.invitar";
        if (filas.Count > 0) { aviso.Direcciones(filas, 12); }
        else { aviso.Recuadro(T.De("invitar.sinred"), null, 12); }
        GUIButton copiar = aviso.BotonGrande(T.De("invitar.copiar"), 15);
        copiar.Enabled = redes.Count > 0;
        copiar.OnClicked = (boton, _) =>
        {
            Clipboard.SetText(invitacion);
            boton.Text = T.De("invitar.copiado");
            return true;
        };
        string? permiso = Cortafuegos.Mirar(Ejecutable) switch
        {
            PermisoDeRed.Permitido => null,
            PermisoDeRed.Bloqueado => "invitar.bloqueado",
            PermisoDeRed.SoloEnParte => "invitar.enparte",
            null => "invitar.nosesabe",
            _ => "invitar.sinregla"
        };
        // Lo que impide entrar, en naranja y antes que la nota: sin arreglarlo, las direcciones no sirven.
        if (permiso is not null) { aviso.Parrafo(T.De(permiso), GUIStyle.Font, Piezas.Naranja, 14); }
        if (!seAnuncia) { aviso.Parrafo(T.De("invitar.nolista"), GUIStyle.Font, Piezas.Naranja, 14); }
        aviso.Parrafo(T.De(seAnuncia ? "invitar.nota" : "invitar.otravez"), GUIStyle.SmallFont, Piezas.Crema, 16);
        aviso.BotonChico(TextManager.Get("Close"), 190, 14).OnClicked = aviso.Cuadro.Close;
        aviso.Montar();
    }
}
