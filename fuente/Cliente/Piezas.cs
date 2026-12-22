using Barotrauma;
using Microsoft.Xna.Framework;

namespace BarotraumaLAN;

/// <summary>Lo que comparten el panel y los avisos del mod: colores del juego y piezas suyas sin los margenes de serie.</summary>
internal static class Piezas
{
    /// <summary>El recuadro negro con borde fino que usa el juego en listas y casillas.</summary>
    public const string Recuadro = "GUIFrameListBox";
    /// <summary>El verde agua de lo elegido. El brillo de fila del juego casi no se ve sobre negro.</summary>
    public static readonly Color Agua = new(120, 220, 180);

    public static Color Crema => GUIStyle.TextColorNormal;
    public static Color Verde => GUIStyle.Green;
    public static Color Naranja => GUIStyle.Orange;
    public static Color Rojo => GUIStyle.Red;

    /// <summary>Texto sin margen propio (el juego le pone 10 pixeles): empieza donde empieza su sitio. No recibe el raton.</summary>
    public static GUITextBlock Texto(RectTransform sitio, RichString texto, GUIFont letra, Color color, Alignment lado = Alignment.CenterLeft, bool partir = false)
        => new(sitio, texto, textColor: color, font: letra, textAlignment: lado, wrap: partir) { Padding = Vector4.Zero, CanBeFocused = false };

    /// <summary>El estilo del juego fija el alto de botones y casillas segun la pantalla. Aqui lo manda el sitio que ocupan.</summary>
    public static void AltoLibre(params GUIComponent[] piezas)
    {
        foreach (GUIComponent pieza in piezas)
        {
            pieza.RectTransform.MinSize = Point.Zero;
            pieza.RectTransform.MaxSize = RectTransform.MaxPoint;
        }
    }

    public static float Ancho(LocalizedString texto, GUIFont letra) => letra.MeasureString(texto).X;

    public static float Alto(GUIFont letra) => letra.LineHeight;
}
