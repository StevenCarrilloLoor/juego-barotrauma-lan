using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using HarmonyLib;

[assembly: IgnoresAccessChecksTo("BarotraumaCore")]
[assembly: IgnoresAccessChecksTo("DedicatedServer")]

namespace BarotraumaLAN;

/// <summary>
/// Parte del servidor. Solo actua si el servidor lo arranco «Partida LAN» (argumento -barolan); en cualquier otro
/// servidor (alojar por Steam, dedicado normal) no toca nada.
/// Lo que cambia, y por que:
///  1. RequireAuthentication = false: el ajuste del propio juego para red local. Sin el, quien no tiene Steam conectado
///     no puede entrar.
///  2. Los ajustes, el karma y los vetados se leen y guardan en ficheros propios (<see cref="Parches.Propio"/>), no en los de
///     siempre: alojar una partida LAN no debe cambiar tus otros servidores, ni dejar ahi uno que no pide autenticacion.
///  3. Al dueno de la sala no se le pide su propia contrasena.
///  4. Contesta a «hay alguna partida?» en la red.
///  5. No inicia Steam. Si lo iniciara, quien tenga Steam abierto entraria con su cuenta y quien no, con su nombre: la
///     misma persona perderia su personaje de campana segun el dia. Asi todos entran siempre por el nombre.
///  6. Los permisos duran lo que la partida: aqui se reconoce por el nombre, y guardados los heredaria cualquiera que
///     otro dia entrase con el nombre del anfitrion.
/// Sin 1, 2, 5 y 6 el servidor no sigue: el juego descargaria el mod y abriria uno normal sobre los ajustes del jugador.
/// </summary>
public sealed class ComplementoServidor : IBarotraumaPlugin
{
    private IDebugConsole consola = null!;
    private ISimpleHookService ganchos = null!;
    private Respondedor? respondedor;
    private EventWaitHandle? senal;
    private bool activo;

    public void Init()
    {
        activo = Environment.GetCommandLineArgs().Contains(Protocolo.Marca, StringComparer.OrdinalIgnoreCase);
        if (!activo) { return; }

        try { Preparar(); }
        catch (Exception e)
        {
            Console.WriteLine($"[Partida LAN] Esta version del mod no funciona con Barotrauma {GameMain.Version}: {e}");
            Environment.Exit(Protocolo.SalidaSinMod);
        }
    }

    private void Preparar()
    {
        consola = PluginServiceProvider.GetService<IDebugConsole>();
        ganchos = PluginServiceProvider.GetService<ISimpleHookService>();
        Harmony harmony = PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony();
        // El karma parte del que ya hay: ese fichero trae tambien los modos de fabrica («estricto»…).
        string karma = Parches.Propio(KarmaManager.ConfigFile);
        if (!File.Exists(karma) && File.Exists(KarmaManager.ConfigFile)) { File.Copy(KarmaManager.ConfigFile, karma); }
        var ficherosPropios = new HarmonyMethod(typeof(Parches), nameof(Parches.FicherosPropios));
        foreach (MethodBase metodo in new MethodBase[]
        {
            AccessTools.Method(typeof(ServerSettings), "SaveSettings"), AccessTools.Method(typeof(ServerSettings), "LoadSettings"),
            AccessTools.Method(typeof(GameMain), nameof(GameMain.StartServer)),
            AccessTools.Constructor(typeof(KarmaManager)), AccessTools.Method(typeof(KarmaManager), nameof(KarmaManager.Save)),
            AccessTools.Method(typeof(BanList), "InitProjectSpecific"), AccessTools.Method(typeof(BanList), "LoadLegacyBanList"),
            AccessTools.Method(typeof(BanList), "LoadBanList"), AccessTools.Method(typeof(BanList), nameof(BanList.Save))
        }) { harmony.Patch(metodo, transpiler: ficherosPropios); }
        harmony.Patch(AccessTools.Method(typeof(GameServer), nameof(GameServer.StartServer)), prefix: new HarmonyMethod(typeof(Parches), nameof(Parches.SinSteam)));
        harmony.Patch(AccessTools.Method(typeof(ServerSettings), "LoadClientPermissions"), prefix: new HarmonyMethod(typeof(Parches), nameof(Parches.PermisosEnBlanco)));
        harmony.Patch(AccessTools.Method(typeof(ServerSettings), "SaveClientPermissions"), prefix: new HarmonyMethod(typeof(Parches), nameof(Parches.PermisosSinGuardar)));
        // Los de arriba son obligatorios; este es comodidad: si una version nueva del juego lo rompe, el dueno teclea su
        // contrasena y ya esta.
        try
        {
            harmony.Patch(AccessTools.Method(typeof(ServerPeer), "ShouldAskForPassword"),
                postfix: new HarmonyMethod(typeof(Parches), nameof(Parches.AlDuenoNoSeLePideContrasena)));
        }
        catch (Exception e) { consola.NewMessage($"[Partida LAN] Al dueno se le pedira su contrasena: {e.Message}"); }

        ganchos.RegisterHook<PluginOnPreUpdateDelegate>(AntesDeCadaVuelta);
    }

    public void OnContentLoaded() { }

    public void Dispose()
    {
        if (!activo) { return; }
        ganchos.DeregisterHook<PluginOnPreUpdateDelegate>(AntesDeCadaVuelta);
        respondedor?.Dispose();
        respondedor = null;
        senal?.Dispose();
        senal = null;
    }

    private void AntesDeCadaVuelta(float deltaTime)
    {
        if (GameMain.Server?.ServerSettings is not { } ajustes) { return; }
        // Antes de la primera vuelta del servidor: ningun cliente ha podido llegar todavia.
        if (ajustes.RequireAuthentication) { ajustes.RequireAuthentication = false; }

        if (respondedor is null)
        {
            respondedor = new Respondedor(Protocolo.PuertoBusqueda);
            consola.NewMessage(respondedor.Error is null
                ? $"[Partida LAN] Servidor en UDP {ajustes.Port}; visible en la red por UDP {Protocolo.PuertoBusqueda}."
                : $"[Partida LAN] Servidor en UDP {ajustes.Port}; no sale en la lista de los demas ({respondedor.Error}). Se puede entrar por IP.");
            // El puerto ya esta abierto y es de este proceso: quien lo creo puede entrar.
            senal = new EventWaitHandle(true, EventResetMode.ManualReset, Protocolo.Senal(Environment.ProcessId));
        }
        respondedor.Actual = new Anuncio(
            respondedor.Id,
            ajustes.ServerName,
            GameMain.Version.ToString(),
            ajustes.Port,
            GameMain.Server.ConnectedClients.Count,
            ajustes.MaxPlayers,
            ajustes.HasPassword,
            GameMain.Server.GameStarted);
    }
}

internal static class Parches
{
    /// <summary>Los ficheros que comparten todos los servidores de este PC. Los permisos van aparte: no se guardan.</summary>
    private static readonly string[] Comunes = { "serversettings.xml", "karmasettings.xml", "bannedplayers.xml", "bannedplayers.txt" };

    /// <summary>El fichero de las partidas LAN que toca en vez de ese: serversettings.xml -> serversettings_lan.xml.</summary>
    internal static string Propio(string texto)
        => Comunes.Aggregate(texto, (t, f) => t.Replace(f, Path.GetFileNameWithoutExtension(f) + "_lan" + Path.GetExtension(f)));

    /// <summary>Cambia en el metodo parcheado los ficheros comunes por los de las partidas LAN.</summary>
    internal static IEnumerable<CodeInstruction> FicherosPropios(IEnumerable<CodeInstruction> codigo, MethodBase original)
    {
        int cambios = 0;
        foreach (CodeInstruction i in codigo)
        {
            string? texto = i.opcode == OpCodes.Ldstr ? i.operand as string
                : i.opcode == OpCodes.Ldsfld && i.operand is FieldInfo { Name: nameof(KarmaManager.ConfigFile) } ? KarmaManager.ConfigFile
                : null;
            if (texto is not null && Propio(texto) is var propio && propio != texto)
            {
                (i.opcode, i.operand) = (OpCodes.Ldstr, propio);
                cambios++;
            }
            yield return i;
        }
        if (cambios == 0) { throw new InvalidOperationException($"no encuentro el fichero que usa {original.DeclaringType?.Name}.{original.Name}"); }
    }

    internal static void SinSteam(ref bool registerToServerList) => registerToServerList = false;

    internal static bool PermisosEnBlanco(ServerSettings __instance)
    {
        __instance.ClientPermissions.Clear();
        return false;
    }

    internal static bool PermisosSinGuardar() => false;

    internal static void AlDuenoNoSeLePideContrasena(object __instance, NetworkConnection connection, ref bool __result)
    {
        if (!__result || __instance is not LidgrenServerPeer par || connection is not LidgrenConnection lidgren) { return; }
        if (!IPAddress.IsLoopback(lidgren.NetConnection.RemoteEndPoint.Address)) { return; }
        var pendiente = par.pendingClients.FirstOrDefault(p => ReferenceEquals(p.Connection, connection));
        if (pendiente is not null && par.ownerKey.IsSome() && pendiente.OwnerKey == par.ownerKey) { __result = false; }
    }
}
