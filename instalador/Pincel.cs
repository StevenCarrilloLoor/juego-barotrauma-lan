using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

namespace BaroLan.Instalador;

/// <summary>Un color con su opacidad, o un degradado que va de lado a lado de la pieza que rellena.</summary>
internal sealed class Tinta
{
    private readonly int color;
    private readonly double opaca;
    private readonly bool tumbado;
    private readonly (double Donde, int Color, double Opaca)[]? pasos;

    private Tinta(int color, double opaca, bool tumbado = false, (double, int, double)[]? pasos = null)
    {
        this.color = color;
        this.opaca = opaca;
        this.tumbado = tumbado;
        this.pasos = pasos;
    }

    public static implicit operator Tinta(int color) => new(color, 1);
    public static Tinta Al(double opaca, int color) => new(color, opaca);
    public static Tinta Baja(params (double, int, double)[] pasos) => new(0, 1, false, pasos);
    public static Tinta Cruza(params (double, int, double)[] pasos) => new(0, 1, true, pasos);

    public static Color De(int color, double opaca = 1) => Color.FromArgb((int)Math.Round(255 * Math.Max(0, Math.Min(1, opaca))), Color.FromArgb(color));

    public Brush Brocha(RectangleF caja, double grupo)
    {
        if (pasos is null) { return new SolidBrush(De(color, opaca * grupo)); }
        // GDI+ mezcla los colores ya multiplicados por su opacidad y el diseno sin multiplicar: con pasos intermedios da igual.
        (double Donde, int Color, double Opaca)[] p = pasos.Any(x => x.Opaca != pasos[0].Opaca) ? Enumerable.Range(0, 17).Select(i => En(i / 16.0)).ToArray() : pasos;
        var b = new LinearGradientBrush(caja.Location, tumbado ? new PointF(caja.Right, caja.Y) : new PointF(caja.X, caja.Bottom), Color.Black, Color.White)
        {
            WrapMode = WrapMode.TileFlipXY,
            InterpolationColors = new ColorBlend
            {
                Positions = p.Select(x => (float)x.Donde).ToArray(),
                Colors = p.Select(x => De(x.Color, x.Opaca * grupo)).ToArray()
            }
        };
        return b;
    }

    private (double, int, double) En(double donde)
    {
        int i = 1;
        while (pasos![i].Donde < donde) { i++; }
        (double x, int c, double o) = pasos[i - 1];
        (double x2, int c2, double o2) = pasos[i];
        double k = (donde - x) / (x2 - x);
        int Canal(int bits) => (int)Math.Round((c >> bits & 0xFF) + ((c2 >> bits & 0xFF) - (c >> bits & 0xFF)) * k) << bits;
        return (donde, Canal(16) | Canal(8) | Canal(0), o + (o2 - o) * k);
    }
}

/// <summary>Las cuatro formas del dibujo sobre GDI+, en las medidas del diseno.</summary>
internal sealed class Pincel : IDisposable
{
    public readonly Graphics G;
    /// <summary>Multiplica a todo lo que se pinte. Solo vale para piezas que no se tapan entre si; si se tapan, hace falta un Lienzo.</summary>
    public double Grupo = 1;

    public Pincel(Graphics g, double escala, Point origen)
    {
        G = g;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        // Un rectangulo de medida entera llena pixeles enteros, como en el diseno.
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TranslateTransform(-origen.X, -origen.Y);
        g.ScaleTransform((float)escala, (float)escala);
    }

    public void Dispose() => G.Dispose();

    public void Rect(double x, double y, double ancho, double alto, Tinta t, double radio = 0)
    {
        if (ancho <= 0 || alto <= 0) { return; }
        var r = new RectangleF((float)x, (float)y, (float)ancho, (float)alto);
        using Brush b = t.Brocha(r, Grupo);
        if (radio <= 0) { G.FillRectangle(b, r); return; }
        using GraphicsPath c = Redondo(r, radio);
        G.FillPath(b, c);
    }

    public static GraphicsPath Redondo(RectangleF r, double radio)
    {
        var c = new GraphicsPath();
        float w = Math.Min((float)radio * 2, r.Width), h = Math.Min((float)radio * 2, r.Height);
        c.AddArc(r.X, r.Y, w, h, 180, 90);
        c.AddArc(r.Right - w, r.Y, w, h, 270, 90);
        c.AddArc(r.Right - w, r.Bottom - h, w, h, 0, 90);
        c.AddArc(r.X, r.Bottom - h, w, h, 90, 90);
        c.CloseFigure();
        return c;
    }

    public void Pol(Tinta t, params double[] xy)
    {
        var c = new GraphicsPath();
        c.AddPolygon(Enumerable.Range(0, xy.Length / 2).Select(i => new PointF((float)xy[2 * i], (float)xy[2 * i + 1])).ToArray());
        Camino(t, c);
    }

    public void Camino(Tinta t, GraphicsPath c)
    {
        using (c)
        using (Brush b = t.Brocha(c.GetBounds(), Grupo)) { G.FillPath(b, c); }
    }

    public void Linea(double x1, double y1, double x2, double y2, int color, double grueso, double opaca = 1)
    {
        using var p = new Pen(Tinta.De(color, opaca * Grupo), (float)grueso);
        G.DrawLine(p, (float)x1, (float)y1, (float)x2, (float)y2);
    }

    public void Circulo(double x, double y, double radio, Tinta t)
    {
        var r = new RectangleF((float)(x - radio), (float)(y - radio), (float)(2 * radio), (float)(2 * radio));
        using Brush b = t.Brocha(r, Grupo);
        G.FillEllipse(b, r);
    }

    public void Aro(double x, double y, double radio, int color, double grueso)
    {
        using var p = new Pen(Tinta.De(color, Grupo), (float)grueso);
        G.DrawEllipse(p, (float)(x - radio), (float)(y - radio), (float)(2 * radio), (float)(2 * radio));
    }

    public void Girado(double grados, double x, double y, Action pintar)
    {
        GraphicsState antes = G.Save();
        G.TranslateTransform((float)x, (float)y);
        G.RotateTransform((float)grados);
        G.TranslateTransform((float)-x, (float)-y);
        pintar();
        G.Restore(antes);
    }

    public void Movido(double x, double y, double escala, Action pintar)
    {
        GraphicsState antes = G.Save();
        G.TranslateTransform((float)x, (float)y);
        G.ScaleTransform((float)escala, (float)escala);
        pintar();
        G.Restore(antes);
    }
}

/// <summary>
/// Una capa del dibujo: pinta en ella GDI+ una vez y la compone GDI (AlphaBlend) en cada fotograma, que es unas diez veces mas rapido
/// que volver a rellenar los degradados. Ponerla con una opacidad es exactamente la opacidad de grupo del diseno.
/// </summary>
internal sealed class Lienzo : IDisposable
{
    public readonly Rectangle Sitio;
    public readonly IntPtr Dc;
    private readonly IntPtr mapa, anterior;
    private readonly Bitmap bits;

    /// <param name="sitio">Donde va, en pixeles de la ventana.</param>
    public Lienzo(Rectangle sitio)
    {
        Sitio = new Rectangle(sitio.X, sitio.Y, Math.Max(1, sitio.Width), Math.Max(1, sitio.Height));
        // Alto negativo: la primera fila, arriba.
        var cabecera = new Cabecera { Largo = 40, Ancho = Sitio.Width, Alto = -Sitio.Height, Planos = 1, Bits = 32 };
        Dc = CreateCompatibleDC(IntPtr.Zero);
        mapa = CreateDIBSection(IntPtr.Zero, ref cabecera, 0, out IntPtr memoria, IntPtr.Zero, 0);
        if (mapa == IntPtr.Zero) { throw new OutOfMemoryException("Windows no da memoria para el dibujo."); }
        anterior = SelectObject(Dc, mapa);
        bits = new Bitmap(Sitio.Width, Sitio.Height, Sitio.Width * 4, PixelFormat.Format32bppPArgb, memoria);
    }

    public Pincel Pintar(double escala)
    {
        GdiFlush();
        return new Pincel(Graphics.FromImage(bits), escala, Sitio.Location);
    }

    /// <summary>La compone sobre otro lienzo, solo dentro de «recorte» y movida si hace falta.</summary>
    public void Sobre(Lienzo destino, Rectangle recorte, double opaca = 1, int dx = 0, int dy = 0)
    {
        Rectangle r = Sitio;
        r.Offset(dx, dy);
        r.Intersect(recorte);
        r.Intersect(destino.Sitio);
        int alfa = (int)Math.Round(255 * opaca);
        if (r.Width <= 0 || r.Height <= 0 || alfa <= 0) { return; }
        // AC_SRC_OVER, opacidad de grupo y AC_SRC_ALPHA.
        AlphaBlend(destino.Dc, r.X - destino.Sitio.X, r.Y - destino.Sitio.Y, r.Width, r.Height, Dc, r.X - Sitio.X - dx, r.Y - Sitio.Y - dy, r.Width, r.Height, alfa << 16 | 1 << 24);
    }

    public void Copiar(IntPtr destino, Rectangle r)
    {
        r.Intersect(Sitio);
        BitBlt(destino, r.X, r.Y, r.Width, r.Height, Dc, r.X - Sitio.X, r.Y - Sitio.Y, 0x00CC0020);
    }

    public void Dispose()
    {
        bits.Dispose();
        SelectObject(Dc, anterior);
        DeleteObject(mapa);
        DeleteDC(Dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Cabecera
    {
        public int Largo, Ancho, Alto;
        public short Planos, Bits;
        public int Compresion, Tamano, X, Y, Usados, Importantes;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref Cabecera c, uint uso, out IntPtr bits, IntPtr seccion, uint desde);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr objeto);
    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr objeto);
    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();
    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr destino, int x, int y, int ancho, int alto, IntPtr origen, int ox, int oy, uint como);
    [DllImport("msimg32.dll")]
    private static extern bool AlphaBlend(IntPtr destino, int x, int y, int ancho, int alto, IntPtr origen, int ox, int oy, int anchoOrigen, int altoOrigen, int como);
}
