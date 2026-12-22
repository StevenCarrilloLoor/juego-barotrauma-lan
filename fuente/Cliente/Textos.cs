using Barotrauma;

namespace BarotraumaLAN;

/// <summary>Los textos viven en paquete\Textos\*.xml. Sin el fichero de un idioma, el juego usa el ingles.</summary>
internal static class T
{
    public static LocalizedString De(string clave) => TextManager.Get("barolan." + clave);

    public static LocalizedString De(string clave, params (string Hueco, string Valor)[] huecos)
        => TextManager.GetWithVariables("barolan." + clave, huecos);

    public static LocalizedString Red(TipoDeRed? tipo) => tipo switch
    {
        null => De("red.estepc"),
        TipoDeRed.RedLocal => De("red.local"),
        TipoDeRed.OtraVpn => De("red.vpn"),
        TipoDeRed.Radmin => "Radmin VPN",
        _ => tipo.ToString()!
    };

    /// <summary>A quien le sirve esa red: a los de casa o a los que esten en la misma red de la VPN.</summary>
    public static LocalizedString Quien(TipoDeRed tipo) => De(tipo == TipoDeRed.RedLocal ? "red.casa" : "red.tured");
}
