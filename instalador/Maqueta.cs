using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace BaroLan.Instalador;

/// <summary>Una vista repartida en una ventana de cierto tamano: donde va cada texto y cada boton, y los textos ya pintados.</summary>
internal sealed class Maqueta : IDisposable
{
    public const int Crema = 0xE4D9A7, Claro = 0xF4ECC8, Verde = 0x9AD5A3, Ambar = 0xF2B544, Rojo = 0xF56969, Borde = 0x6E9189, Hundido = 0x050D0B, Escrito = 0xD3EFE0, Suelo = 0x0B1A17;

    private sealed class Trozo
    {
        public Letra Letra = Letra.Texto;
        public string Texto = "";
        public double Px, X, Y, Alto, Aire;
        public int Color;
    }

    private readonly Medidas m;
    private readonly List<Trozo> trozos = new();
    private readonly List<(double X, double Y, double Ancho, double Alto, int Relleno, int Borde)> cajas = new();
    private readonly Lienzo arriba, abajo;
    private readonly bool espera;

    public Maqueta(Vista vista, Medidas medidas)
    {
        Vista = vista;
        m = medidas;
        double limite = m.Suelo - 14, pie = 0;
        // Un texto mas largo que los del diseno se reduce antes que taparse con los botones.
        for (double k = 1; k > .6; k -= .04)
        {
            pie = Repartir(k);
            if (pie <= limite)
            {
                if (k < 1) { Pegas.Add($"los textos van al {k:P0} para que quepan"); }
                break;
            }
        }
        if (pie > limite) { Pegas.Add($"el texto acaba en {pie:0} y la cubierta empieza en {m.Suelo:0}"); }
        Cuerpo = m.Holgada(m.TextoX, m.TextoY, m.TextoAncho, pie - m.TextoY);

        double y = m.Suelo + m.Entre(84, 76, 62), alto = m.Entre(56, 54, 50), yCasilla = m.Suelo + m.Entre(27, 24, 20), altoCasilla = m.Entre(40, 38, 34);
        Grande = m.Caja(m.TextoX, y, m.Principal, alto);
        espera = vista.Espera is not null;
        if (vista.Espera is string e) { Linea(Letra.Texto, e, 17, Crema, m.TextoX + (m.Principal - Letra.Texto.Ancho(e, 17)) / 2, y, alto); }
        if (vista.Ahora is string a) { Linea(Letra.Texto, a, 17, Crema, m.TextoX, m.Suelo + Math.Round(m.Cubierta * .52) - 14, 28); }
        double x = 26;
        Discretos = vista.Discretos.Select(d =>
        {
            double ancho = Letra.Texto.Ancho(d.Texto, 15) + 34;
            Rectangle r = m.Caja(x, y + (alto - 44) / 2, ancho, 44);
            x += ancho + 10;
            return r;
        }).ToArray();
        if (Discretos.Length > 0 && x - 10 > m.TextoX - 8) { Pegas.Add("los botones de la izquierda llegan al principal"); }
        if (!vista.SinCarpeta)
        {
            Linea(Letra.Texto, "Carpeta del juego", 15, Crema, 26, yCasilla, altoCasilla);
            Casilla = m.Caja(164, yCasilla, m.W - 190 - (vista.SinCambiar ? 0 : 112), altoCasilla);
            Cambiar = vista.SinCambiar ? Rectangle.Empty : m.Caja(m.W - 126, yCasilla, 100, altoCasilla);
        }

        arriba = new Lienzo(Rectangle.FromLTRB(m.Px(m.TextoX) - 4, m.Px(m.TextoY) - 8, m.Px(m.W), m.Px(m.Suelo)));
        abajo = new Lienzo(m.Caja(0, m.Suelo + 15, m.W, m.Cubierta - 15));
        Pintar();
    }

    public Vista Vista { get; }
    /// <summary>Lo que no cabe o se pisa. Vacia, todo bien.</summary>
    public List<string> Pegas { get; } = new();
    public Rectangle Grande { get; }
    public Rectangle Casilla { get; }
    public Rectangle Cambiar { get; }
    public Rectangle Detalles { get; private set; }
    public Rectangle Cuerpo { get; }
    public Rectangle[] Discretos { get; }

    /// <summary>Todo lo que hay escrito arriba, para quien usa un lector de pantalla.</summary>
    public string Leido => string.Join(" ", new[] { Vista.Titulo + (Vista.Titulo.EndsWith("?", StringComparison.Ordinal) ? "" : "."), (Vista.Numero is string n ? n + " " : "") + Vista.Frase }
        .Concat(Vista.Cuerpo.Where(b => b.Clase != Clase.Detalles).SelectMany(b => b.Textos)).Append(Vista.Espera ?? Vista.Ahora ?? "").Where(t => t.Length > 0));

    public void Sobre(Lienzo cuadro, Rectangle zona)
    {
        arriba.Sobre(cuadro, zona);
        abajo.Sobre(cuadro, zona);
    }

    public void Dispose()
    {
        arriba.Dispose();
        abajo.Dispose();
    }

    // ---- Repartir ----

    /// <summary>Coloca el titulo y el cuerpo con las letras a escala «k» y devuelve donde acaban.</summary>
    private double Repartir(double k)
    {
        trozos.Clear();
        cajas.Clear();
        Pegas.Clear();
        Detalles = Rectangle.Empty;
        double y = m.TextoY, x = m.TextoX, ancho = m.TextoAncho, normal = k * m.Entre(15, 14, 14), grande = k * (Vista.Grande ? m.Entre(80, 66, 42) : m.Entre(58, 50, 42)), alto = Vista.Grande ? .92 : .96;
        double palabra = Vista.Titulo.Split(' ').Max(p => Letra.Titulo.Ancho(p, grande, .01));
        if (palabra > ancho) { grande *= ancho / palabra; }
        y = Parrafo(Letra.Titulo, Letra.Titulo.Equilibrar(Vista.Titulo, grande, ancho, .01), grande, alto, Claro, x, y, .01);
        if (Vista.Numero is string numero)
        {
            double cifra = k * m.Entre(300, 190, 148), pie = k * m.Entre(24, 20, 20);
            y += k * m.Entre(34, 22, 14);
            y = Parrafo(Letra.Titulo, new List<string> { numero }, cifra, .74, Claro, x, y) + k * m.Entre(20, 14, 14);
            return Parrafo(Letra.Texto, Letra.Texto.Partir(Vista.Frase, pie, ancho), pie, 1.2, Verde, x, y);
        }
        if (Vista.Frase.Length > 0)
        {
            double frase = k * m.Entre(17, 16, 15);
            y = Parrafo(Letra.Texto, Letra.Texto.Partir(Vista.Frase, frase, ancho), frase, 1.42, Crema, x, y + k * m.Entre(12, 9, 6));
        }
        for (int i = 0; i < Vista.Cuerpo.Length; i++)
        {
            Bloque b = Vista.Cuerpo[i];
            double estrecho = m.Entre(14, 12, 12);
            switch (b.Clase)
            {
                case Clase.Pasos:
                    y += k * m.Entre(22, 15, 11);
                    for (int n = 0; n < b.Textos.Length; n++)
                    {
                        if (n > 0) { y += k * m.Entre(12, 9, 6); }
                        Linea(Letra.Titulo, (n + 1).ToString(), 26 * k, Ambar, x, y + 1, 20 * k);
                        y = Parrafo(Letra.Texto, Letra.Texto.Partir(b.Textos[n], normal, ancho - 30), normal, 1.36, Crema, x + 30, y);
                    }
                    break;
                case Clase.Nota:
                    y = Parrafo(Letra.Texto, Letra.Texto.Partir(b.Textos[0], normal, ancho), normal, 1.4, Verde, x, y + k * m.Entre(20, 20, 10));
                    break;
                case Clase.Aviso:
                    y = Recuadro(b.Textos[0], normal, 0xF8D48A, 0x231C0C, Ambar, y + k * m.Entre(20, 20, 10), k * m.Entre(11, 11, 7), estrecho);
                    break;
                case Clase.Causa:
                    y = Recuadro(b.Textos[0], normal, 0xFFC4BC, 0x2C1212, Rojo, y + k * m.Entre(20, 13, 9), k * m.Entre(11, 7, 7), estrecho);
                    break;
                case Clase.Detalles:
                    y += k * m.Entre(12, 8, 8);
                    // La altura del diseno y, si hay mas que leer, la que quede libre.
                    double cabe = Math.Max(m.Entre(124, 100, 62), Math.Min(m.Suelo - 14 - y, 22 + 14 * 1.45 * Instalador.Detalles.Repartir(b.Textos[0], 14, ancho - 36).Count));
                    Detalles = m.Caja(x, y, ancho, cabe);
                    y += cabe;
                    break;
                case Clase.Par:
                    y += k * 20;
                    y = Parrafo(Letra.Titulo, new List<string> { b.Textos[0] }, 27 * k, 1, i == 0 ? 0xF8D48A : Verde, x, y, .02) + 5 * k;
                    y = Parrafo(Letra.Texto, Letra.Texto.Partir(b.Textos[1], 16 * k, ancho), 16 * k, 1.42, Crema, x, y);
                    break;
            }
        }
        return y;
    }

    private double Recuadro(string texto, double px, int color, int relleno, int borde, double y, double aire, double lado)
    {
        List<string> renglones = Letra.Texto.Partir(texto, px, m.TextoAncho - 2 * lado - 2);
        double alto = 2 + 2 * aire + 1 + renglones.Count * px * 1.4;
        cajas.Add((m.TextoX, y, m.TextoAncho, alto, relleno, borde));
        Parrafo(Letra.Texto, renglones, px, 1.4, color, m.TextoX + 1 + lado, y + 1 + aire);
        return y + alto;
    }

    private double Parrafo(Letra letra, List<string> renglones, double px, double alto, int color, double x, double y, double aire = 0)
    {
        // El navegador en que se dibujo mide en sesenta y cuatroavos y corta el resto: sin eso, un borde cae a veces un pixel mas abajo.
        alto = Math.Floor(px * alto * 64) / 64;
        foreach (string r in renglones)
        {
            Linea(letra, r, px, color, x, y, alto, aire);
            y += alto;
        }
        return y;
    }

    private void Linea(Letra letra, string texto, double px, int color, double x, double y, double alto, double aire = 0)
    {
        trozos.Add(new Trozo { Letra = letra, Texto = texto, Px = px, Color = color, X = x, Y = y, Alto = alto, Aire = aire });
        double acaba = x + letra.Ancho(texto, px, aire), tope = x < m.TextoX - 1 ? 160 : m.TextoX + m.TextoAncho + 1;
        if (acaba > tope) { Pegas.Add($"«{texto}» llega a {acaba:0} y el tope es {tope:0}"); }
    }

    // ---- Pintar ----

    private void Pintar()
    {
        double fino = Math.Max(1, Math.Round(m.S)) / m.S;
        foreach (Lienzo l in new[] { arriba, abajo })
        {
            using Pincel p = l.Pintar(m.S);
            if (l == arriba)
            {
                foreach (var c in cajas)
                {
                    Rectangle r = m.Caja(c.X, c.Y, c.Ancho, c.Alto);
                    double x = r.X / m.S, y = r.Y / m.S, ancho = r.Width / m.S, alto = r.Height / m.S;
                    p.Rect(x, y, ancho, alto, c.Borde);
                    p.Rect(x + fino, y + fino, ancho - 2 * fino, alto - 2 * fino, c.Relleno);
                }
            }
            else if (espera)
            {
                using var pluma = new Pen(Tinta.De(0x7FA79E), 2) { DashPattern = new[] { 3f, 2.97f } };
                using GraphicsPath c = Pincel.Redondo(new RectangleF((float)(Grande.X / m.S) + 1, (float)(Grande.Y / m.S) + 1, (float)(Grande.Width / m.S) - 2, (float)(Grande.Height / m.S) - 2), 2);
                p.G.DrawPath(pluma, c);
            }
            // El texto se mide y se apoya en pixeles de pantalla.
            p.G.ResetTransform();
            p.G.TranslateTransform(-l.Sitio.X, -l.Sitio.Y);
            foreach (Trozo t in trozos.Where(t => t.Y < m.Suelo == (l == arriba)))
            {
                t.Letra.Escribir(p.G, t.Texto, t.Px * m.S, t.Color, t.X * m.S, t.Y * m.S + t.Letra.Apoyo(t.Px * m.S, t.Alto * m.S), t.Aire);
            }
        }
    }
}
