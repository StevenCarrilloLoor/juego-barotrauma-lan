using System.Linq;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

[assembly: IgnoresAccessChecksTo("BarotraumaCore")]
[assembly: IgnoresAccessChecksTo("Barotrauma")]

namespace BarotraumaLAN;

/// <summary>Parte del cliente: pone la opcion «Partida LAN / VPN» en el menu principal.</summary>
public sealed class ComplementoCliente : IBarotraumaPlugin
{
    private static readonly Identifier CambioDePantalla = "BarotraumaLAN.Panel".ToIdentifier();

    /// <summary>El complemento vivo; los parches de Harmony son estaticos y llegan por aqui.</summary>
    internal static ComplementoCliente? Vivo;

    internal Panel Panel = null!;
    internal Anfitrion Anfitrion = null!;
    internal Entrada Entrada = null!;
    private ISimpleHookService ganchos = null!;
    private IGameScreen pantalla = null!;
    /// <summary>El de «Invitar amigos». El juego guarda su menu de pausa incluso ya cerrado: hay que quitarlo al desactivar el mod.</summary>
    internal GUIButton? BotonInvitar;

    // Los servicios del juego no existen todavia en el constructor («Failed to find plugin data for the calling assembly»).
    public void Init()
    {
        ganchos = PluginServiceProvider.GetService<ISimpleHookService>();
        pantalla = PluginServiceProvider.GetService<IGameScreen>();
        var preferencias = Preferencias.Cargar(PluginServiceProvider.GetService<ISettingsService>().SaveFolder);
        Anfitrion = new Anfitrion();
        Entrada = new Entrada(preferencias);
        Panel = new Panel(preferencias, Anfitrion, Entrada);
        Vivo = this;
        Harmony harmony = PluginServiceProvider.GetService<IHarmonyProvider>().GetHarmony();
        harmony.Patch(AccessTools.Method(typeof(ServerListScreen), nameof(ServerListScreen.Select)),
            prefix: new HarmonyMethod(typeof(Parches), nameof(Parches.VolverAlPanelLan)));
        harmony.Patch(AccessTools.Method(typeof(GUI), nameof(GUI.TogglePauseMenu), System.Type.EmptyTypes),
            postfix: new HarmonyMethod(typeof(Parches), nameof(Parches.InvitarEnElMenuDePausa)));
        var cerrarYa = new HarmonyMethod(typeof(Parches), nameof(Parches.CerrarLoPendiente));
        harmony.Patch(AccessTools.Method(typeof(GameMain), "OnExiting"), prefix: cerrarYa);
        harmony.Patch(AccessTools.Method(typeof(MainMenuScreen), "StartServer"), prefix: cerrarYa);
        harmony.Patch(AccessTools.Method(typeof(KarmaManager), nameof(KarmaManager.Save)),
            prefix: new HarmonyMethod(typeof(Parches), nameof(Parches.KarmaDeSiempre)));
        ganchos.RegisterHook<PluginOnPreUpdateDelegate>(EnCadaFotograma);
        pantalla.RegisterResolutionChangeEvent(CambioDePantalla, Panel.Rehacer);
    }

    public void OnContentLoaded() { }

    private void EnCadaFotograma(float deltaTime)
    {
        Anfitrion.Actualizar();
        Entrada.Actualizar();
        Panel.Actualizar();
    }

    public void Dispose()
    {
        ganchos.DeregisterHook<PluginOnPreUpdateDelegate>(EnCadaFotograma);
        pantalla.DeregisterResolutionChangeEvent(CambioDePantalla);
        Anfitrion.CerrarYa();
        Entrada.Abandonar();
        Panel.Dispose();
        if (BotonInvitar is not null)
        {
            BotonInvitar.OnClicked = null;
            BotonInvitar.RectTransform.Parent = null;
            BotonInvitar = null;
        }
        Vivo = null;
    }
}

internal static class Parches
{
    /// <summary>El juego manda al explorador de servidores a quien se desconecta; quien entro por aqui, vuelve aqui.</summary>
    internal static bool VolverAlPanelLan()
    {
        if (ComplementoCliente.Vivo is not { Entrada.VolverAlPanel: true } vivo) { return true; }
        vivo.Entrada.YaVolvio();
        GameMain.MainMenuScreen.Select();
        vivo.Panel.Abrir();
        return false;
    }

    /// <summary>Al salir del juego o al hospedar por la via normal: que no quede un servidor LAN a medio abrir.</summary>
    internal static void CerrarLoPendiente() => ComplementoCliente.Vivo?.Anfitrion.CerrarYa();

    /// <summary>
    /// Al cerrar los ajustes con el karma «Personalizado», el juego lo guarda tambien desde el cliente, en el fichero de los
    /// servidores normales. En una partida LAN ya lo guarda el servidor, en el suyo: aqui no se escribe.
    /// </summary>
    internal static bool KarmaDeSiempre() => ComplementoCliente.Vivo is not { } vivo || !(vivo.Anfitrion.EsMia || vivo.Entrada.VolverAlPanel);

    /// <summary>Quien creo la partida puede volver a ver la direccion para sus amigos en cualquier momento (Esc).</summary>
    internal static void InvitarEnElMenuDePausa()
    {
        if (ComplementoCliente.Vivo is not { Anfitrion.EsMia: true } vivo || !GUI.PauseMenuOpen || GUI.PauseMenu is null) { return; }
        if (GUI.PauseMenu.GetAllChildren<GUILayoutGroup>().FirstOrDefault() is not { } botones) { return; }
        GUIButton boton = vivo.BotonInvitar = new GUIButton(new RectTransform(new Vector2(1.0f, 0.1f), botones.RectTransform), T.De("invitar.boton"))
        {
            OnClicked = (_, _) =>
            {
                GUI.PauseMenuOpen = false;
                vivo.Anfitrion.MostrarInvitacion();
                return true;
            }
        };
        boton.RectTransform.SetAsFirstChild();
        boton.RectTransform.RepositionChildInHierarchy(1);   // tras «Reanudar»
        RectTransform marco = botones.Parent.RectTransform;
        marco.MinSize = new Point(marco.MinSize.X, marco.MinSize.Y + (int)((boton.Rect.Height + botones.AbsoluteSpacing) / botones.RectTransform.RelativeSize.Y));
    }
}
