using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace BarotraumaLAN;

/// <summary>
/// Un cuadro del juego con la forma de los avisos del mod: titulo grande, una frase y, debajo, lo que se le vaya apilando
/// (recuadro negro, botones, notas). Sigue siendo un <see cref="GUIMessageBox"/>: se abre, se tapa y se cierra como los demas.
/// Todo va a medida del texto: crece con la letra de las opciones del juego y, si no cupiera, encoge la lista, que tiene barra.
/// </summary>
internal sealed class Aviso
{
    private const int Lado = 40, Arriba = 27, Abajo = 29;
    private const float LetraDeDireccion = 20f / 14f;

    /// <summary>El ancho de los avisos de una frase, en partes del de la pantalla.</summary>
    public const float AnchoNormal = 0.355f;

    private static readonly Color Fondo = new(20, 28, 25);

    private readonly List<(GUIComponent Pieza, int Hueco)> pila = new();
    private readonly int dentro;
    private GUIListBox? lista;

    public GUIMessageBox Cuadro { get; }

    /// <param name="parte">Ancho, en partes del de la pantalla.</param>
    /// <param name="minimo">Lo que necesita por dentro la pieza mas ancha.</param>
    /// <param name="lado">A la izquierda si la frase es una lista de pasos.</param>
    public Aviso(LocalizedString titulo, LocalizedString frase, float parte = AnchoNormal, float minimo = 0, Alignment lado = Alignment.Center)
    {
        int ancho = (int)Math.Min(Math.Max(GUI.UIWidth * parte, minimo + 2 * E(Lado)), GUI.UIWidth * 0.95f);
        dentro = ancho - 2 * E(Lado);
        Cuadro = new GUIMessageBox(titulo, frase, Array.Empty<LocalizedString>());
        Cuadro.InnerFrame.ClearChildren();
        Cuadro.InnerFrame.RectTransform.Resize(new Point(ancho, E(200)));
        Cuadro.Header = Poner(Medido(Piezas.Texto(Sitio(dentro, 0), titulo, GUIStyle.LargeFont, Piezas.Crema, Alignment.Center, partir: true)), 0);
        Cuadro.Header.ForceUpperCase = ForceUpperCase.Yes;
        Cuadro.Text = Parrafo(frase, GUIStyle.Font, Piezas.Crema, 13, lado);
    }

    /// <summary>Un aviso que solo se lee: se cierra con su boton o con Enter, como los del juego.</summary>
    public static void Decir(LocalizedString titulo, LocalizedString texto, Alignment lado = Alignment.Center)
    {
        var aviso = new Aviso(titulo, texto, lado: lado);
        aviso.BotonChico("OK", 214, 20).OnClicked = aviso.Cuadro.Close;
        aviso.Cuadro.OnEnterPressed = () => aviso.Cuadro.Close(null, null);
        aviso.Montar();
    }

    /// <summary>Pixeles a 1920x1080, llevados a esta pantalla.</summary>
    public static int E(float n) => (int)MathF.Round(n * GameMain.GraphicsHeight / 1080f);

    public GUITextBlock Parrafo(LocalizedString texto, GUIFont letra, Color color, int hueco, Alignment lado = Alignment.Center)
        => Poner(Medido(Piezas.Texto(Sitio(dentro, 0), texto, letra, color, lado, partir: true)), hueco);

    /// <summary>Recuadro negro con lo importante en naranja y, debajo, el porque.</summary>
    public void Recuadro(LocalizedString importante, LocalizedString? nota, int hueco)
    {
        var marco = new GUIFrame(Sitio(dentro, E(40)), style: Piezas.Recuadro) { CanBeFocused = false };
        int y = E(20);
        Linea(importante, GUIStyle.Font, Piezas.Naranja);
        if (nota is not null) { y += E(9); Linea(nota, GUIStyle.SmallFont, Piezas.Crema); }
        marco.RectTransform.Resize(new Point(dentro, y + E(18)));
        Poner(marco, hueco);

        void Linea(LocalizedString texto, GUIFont letra, Color color)
        {
            var sitio = new RectTransform(new Point(dentro - 2 * E(20), 0), marco.RectTransform, isFixedSize: true) { AbsoluteOffset = new Point(E(20), y) };
            y += Medido(Piezas.Texto(sitio, texto, letra, color, Alignment.TopLeft, partir: true)).Rect.Height;
        }
    }

    /// <summary>Las direcciones para mandar, en grande, y a quien le sirve cada una.</summary>
    public void Direcciones(IReadOnlyList<(string Direccion, string Quien)> filas, int hueco)
    {
        int alto = AltoDeFila(), margen = E(8);
        var caja = new GUIListBox(Sitio(dentro, alto * filas.Count + 2 * margen))
        {
            Padding = new Vector4(E(20), margen, E(20), margen),
            CurrentSelectMode = GUIListBox.SelectMode.None,
            HoverCursor = CursorState.Default
        };
        caja.UpdateDimensions();
        foreach (var (direccion, quien) in filas)
        {
            // El alto, fijo; el ancho, el que deje la barra si llega a hacer falta.
            var fila = new GUIFrame(new RectTransform(new Vector2(1.0f, 0.0f), caja.Content.RectTransform, minSize: new Point(0, alto), maxSize: new Point(int.MaxValue, alto)), style: null) { CanBeFocused = false };
            Piezas.Texto(new RectTransform(Vector2.One, fila.RectTransform), direccion, GUIStyle.UnscaledSmallFont, Piezas.Crema).TextScale = EscalaDeDireccion();
            Piezas.Texto(new RectTransform(Vector2.One, fila.RectTransform), quien, GUIStyle.Font, Piezas.Verde, Alignment.CenterRight);
        }
        lista = Poner(caja, hueco);
    }

    /// <summary>Lo que hace falta por dentro para que ninguna fila de <see cref="Direcciones"/> se pise.</summary>
    public static float AnchoDeFilas(IEnumerable<(string Direccion, string Quien)> filas)
        => filas.Select(f => AnchoDeDireccion(f.Direccion) + Piezas.Ancho(f.Quien, GUIStyle.Font)).DefaultIfEmpty(0).Max() + E(24 + 2 * 20) + 4;

    /// <summary>El boton principal: a todo el ancho y con la letra grande.</summary>
    public GUIButton BotonGrande(LocalizedString texto, int hueco)
        => Boton(texto, dentro, (int)Math.Max(GameMain.GraphicsHeight * 0.07f + 4, Piezas.Alto(GUIStyle.LargeFont)), "GUIButtonLarge", hueco);

    public GUIButton BotonChico(LocalizedString texto, int ancho, int hueco)
        => Boton(texto, (int)Math.Min(dentro, Math.Max(E(ancho), Piezas.Ancho(texto, GUIStyle.SubHeadingFont) * 1.3f + 20)),
            (int)Math.Max(E(38), Piezas.Alto(GUIStyle.SubHeadingFont)), "GUIButton", hueco);

    /// <summary>Coloca lo apilado y ajusta el cuadro. Al final, cuando ya no se le anade nada.</summary>
    public GUIMessageBox Montar()
    {
        int alto = E(Arriba) + E(Abajo) + pila.Sum(p => p.Hueco + p.Pieza.Rect.Height);
        int sobra = alto - (int)(GameMain.GraphicsHeight * 0.97f);
        if (sobra > 0 && lista is { } larga)
        {
            int antes = larga.Rect.Height;
            larga.RectTransform.Resize(new Point(dentro, Math.Max(antes - sobra, AltoDeFila() + 2 * E(8))));
            larga.UpdateDimensions();
            alto -= antes - larga.Rect.Height;
        }
        Cuadro.InnerFrame.RectTransform.Resize(new Point(Cuadro.InnerFrame.Rect.Width, alto));
        // El marco del juego deja ver lo de detras, y aqui detras hay textos que se mezclarian con los del aviso.
        var fondo = new GUIFrame(new RectTransform(Cuadro.InnerFrame.Rect.Size - new Point(8, 8), Cuadro.RectTransform, Anchor.Center, isFixedSize: true), style: null, color: Fondo) { CanBeFocused = false };
        fondo.SetAsFirstChild();
        int y = E(Arriba);
        foreach (var (pieza, hueco) in pila)
        {
            y += hueco;
            pieza.RectTransform.AbsoluteOffset = new Point(0, y);
            y += pieza.Rect.Height;
        }
        return Cuadro;
    }

    private GUIButton Boton(LocalizedString texto, int ancho, int alto, string estilo, int hueco)
    {
        var boton = new GUIButton(Sitio(ancho, alto), texto, style: estilo);
        Piezas.AltoLibre(boton, boton.Frame);
        boton.RectTransform.Resize(new Point(ancho, alto));
        boton.TextBlock.AutoScaleHorizontal = true;
        Cuadro.Buttons.Add(boton);
        return Poner(boton, hueco);
    }

    private RectTransform Sitio(int ancho, int alto)
        => new(new Point(ancho, alto), Cuadro.InnerFrame.RectTransform, Anchor.TopCenter, isFixedSize: true);

    private TPieza Poner<TPieza>(TPieza pieza, int hueco) where TPieza : GUIComponent
    {
        pila.Add((pieza, E(hueco)));
        return pieza;
    }

    /// <summary>Le da el alto de su texto. Hay que pedirlo despues de quitarle los margenes: con ellos se parte antes de tiempo.</summary>
    private static GUITextBlock Medido(GUITextBlock texto)
    {
        texto.CalculateHeightFromText();
        return texto;
    }

    private static float EscalaDeDireccion() => GUIStyle.Font.Size * LetraDeDireccion / Math.Max(GUIStyle.UnscaledSmallFont.Size, 1);

    private static float AnchoDeDireccion(string direccion) => Piezas.Ancho(direccion, GUIStyle.UnscaledSmallFont) * EscalaDeDireccion();

    private static int AltoDeFila() => (int)(Piezas.Alto(GUIStyle.UnscaledSmallFont) * EscalaDeDireccion()) + E(19);
}
