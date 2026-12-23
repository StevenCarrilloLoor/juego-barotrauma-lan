using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace BaroLan.Instalador;

/// <summary>Lo que se mueve en la escena, de 0 a 1.</summary>
internal struct Valores
{
    public double Agua, Puerta, Amigo;
    /// <summary>La luz de fallo, la camara a oscuras y vacia, y la linterna con su punteria (Mira: arriba 0, abajo 1).</summary>
    public double Roja, Nada, Busca, Mira;
    public Luz Luz;
}

/// <summary>
/// La esclusa: tu amigo espera en una camara con agua y tu, al otro lado de la puerta. Las coordenadas y los colores son los del dibujo
/// aprobado. Cada pieza es una capa pintada una vez; un fotograma solo las vuelve a componer, en el mismo orden que el dibujo.
/// </summary>
internal sealed class Escena : IDisposable
{
    private const int Crema = 0xE4D9A7, Verde = 0x9AD5A3, Ambar = 0xF2B544, Rojo = 0xF56969, Apagada = 0x2B3F3A;

    private static readonly Tinta Pared = Tinta.Baja((0, 0x2B615D, 1), (.55, 0x1C4744, 1), (1, 0x143633, 1)), Dentro = Tinta.Baja((0, 0x1F443E, 1), (1, 0x153029, 1)),
        Metal = Tinta.Cruza((0, 0x6E9189, 1), (.18, 0x46675F, 1), (.8, 0x2E4B45, 1), (1, 0x1A302C, 1)), Viga = Tinta.Baja((0, 0x7C9E95, 1), (.22, 0x45665E, 1), (1, 0x1D3631, 1)),
        Mar = Tinta.Baja((0, 0x5FE0D8, .2), (.4, 0x1FA0A8, .24), (1, 0x0A5F6C, .27)), FondoMar = Tinta.Baja((0, 0x2FB3B3, 1), (.3, 0x1C8C93, 1), (1, 0x0B4F5C, 1)),
        Hoja = Tinta.Cruza((0, 0x5A7770, 1), (.5, 0x33504A, 1), (1, 0x20362F, 1)), Calor = Tinta.Cruza((0, 0xF2B544, .05), (1, 0xF9CB6B, .62)),
        Sala = Tinta.Cruza((0, 0xA06C20, 1), (.17, 0x5E441B, 1), (.6, 0x423419, 1), (1, 0x33301E, 1)), Foco = Tinta.Baja((0, 0xD9FFF6, .34), (1, 0xD9FFF6, 0)),
        FocoCalido = Tinta.Baja((0, 0xFFE6A6, .62), (1, 0xFFC55A, .1)), Linterna = Tinta.Cruza((0, 0xFFE6A6, .1), (1, 0xFFE6A6, .62)), Alarma = Tinta.Baja((0, 0xFF5147, .78), (1, 0xE0322D, .2));

    private readonly Medidas m;
    private readonly int marcas;
    private readonly List<Lienzo> todas = new();
    private readonly Lienzo fondo, cono, crema, verde, mojadas, abierta, calida, sala, techo, foco, atras, amigo, hoja, delante, burbujas, alarma, oscura, marco, tu, brazo, desague;
    private readonly double cx0, cx1, bx1, cy, fy, s, w, dy, lampara;
    private double brazoAmigo = double.NaN, brazoTuyo = double.NaN;

    public Escena(Medidas medidas, int marcas)
    {
        m = medidas;
        this.marcas = marcas;
        (cx0, cx1, bx1, cy, fy, s, w) = (m.Cx0, m.Cx1, m.Bx1, m.Techo, m.Suelo, m.Talla, m.W);
        dy = fy - m.Puerta;
        lampara = m.Dentro + 6;
        double ancho = cx1 - cx0, resto = w - bx1;

        fondo = Capa(0, 0, w + 1, m.H + 1, p =>
        {
            Camara(p);
            Interior(p);
            Casco(p);
            Cubierta(p);
        });
        cono = Capa(cx0, cy, ancho, fy - cy, p => p.Pol(Foco, lampara - 20, cy + 14, lampara + 20, cy + 14, lampara + 128 * s, fy, lampara - 128 * s, fy));
        crema = Escala(Crema);
        verde = Escala(Verde);
        mojadas = Escala(0xD8FFF4);
        abierta = Capa(cx0, cy, bx1 - cx0, fy - cy, Calienta);
        calida = Capa(bx1, 0, resto, fy, p =>
        {
            p.Rect(bx1, 0, resto, fy, Sala);
            p.Pol(FocoCalido, m.TuX - 15, cy + 14, m.TuX + 17, cy + 14, m.TuX + 42 * s, fy, bx1, fy, bx1, cy + 120 * s);
        });
        sala = Capa(bx1, 0, resto, fy, p => p.Rect(bx1, 0, resto, fy, Tinta.Al(.72, 0x3E1216)));
        techo = Capa(bx1, 0, resto, cy + 20, Tubos);
        foco = Capa(m.TuX - 15, cy + 13, 30, 6, p => p.Rect(m.TuX - 15, cy + 13, 30, 6, 0xFFF1C4));
        // Las dos del agua se pintan con la superficie en 0 y se bajan al componer.
        atras = Capa(cx0, 0, ancho, fy, p => p.Rect(cx0, 0, ancho, fy, FondoMar));
        delante = Capa(cx0, 0, ancho, fy, Agua);
        amigo = Capa(m.Dentro - 72 * s, fy - 225 * s, bx1 - 32 * s - m.Dentro + 187 * s, 227 * s, null);
        brazo = Capa(m.Dentro, fy - 225 * s, bx1 - 32 * s - m.Dentro + 115 * s, 227 * s, null);
        tu = Capa(m.TuX - 100 * s, fy - 225 * s, 160 * s, 227 * s, null);
        hoja = Capa(cx1 + 1, dy, 34, m.Puerta, LaHoja);
        burbujas = Capa(cx0, fy - 300 * s, ancho, 110 * s, p =>
        {
            foreach ((double x, double y, double r) in new[] { (34.0, -206.0, 4.0), (42, -228, 6), (30, -250, 3.4), (40, -272, 5), (33, -292, 2.8) })
            {
                p.Circulo(m.Dentro + x * s, fy + y * s, r * s, Tinta.Al(.25, 0xCFFBF0));
                p.Aro(m.Dentro + x * s, fy + y * s, r * s, 0xDFFFF6, 1.4);
            }
        });
        alarma = Capa(cx0, cy, ancho, fy - cy, p =>
        {
            p.Rect(cx0, cy, ancho, fy - cy, Tinta.Al(.5, 0x4A0A10));
            p.Pol(Alarma, lampara - 20, cy + 14, lampara + 20, cy + 14, cx1, fy, cx0, fy, cx0, cy + 150 * s);
        });
        oscura = Capa(cx0, cy, w - cx0, fy - cy, p =>
        {
            p.Rect(cx0, cy, ancho, fy - cy, Tinta.Al(.78, 0x061210));
            p.Rect(bx1, cy, resto, fy - cy, Tinta.Al(.3, 0x0A1916));
        });
        marco = Capa(cx1 - 5, 0, 46, dy + 2, Mamparo);
        desague = Capa(0, fy + 15, cx1 + 12, m.Cubierta - 15, Desague);
    }

    public void Dispose()
    {
        foreach (Lienzo l in todas) { l.Dispose(); }
    }

    private Lienzo Capa(double x, double y, double ancho, double alto, Action<Pincel>? pintar)
    {
        var l = new Lienzo(m.Holgada(x, y, ancho, alto));
        todas.Add(l);
        if (pintar is not null)
        {
            using Pincel p = l.Pintar(m.S);
            pintar(p);
        }
        return l;
    }

    // ---- Un fotograma ----

    /// <summary>Lo que hay que volver a componer al pasar de unos valores a otros.</summary>
    public Rectangle Cambia(Valores a, Valores b)
    {
        Rectangle camara = m.Caja(cx0, 0, bx1 + 5 - cx0, fy), arriba = m.Caja(0, 0, w, fy);
        if (a.Luz != b.Luz) { return m.Caja(0, 0, w, m.H); }
        if (a.Puerta != b.Puerta || a.Roja != b.Roja || a.Nada != b.Nada || a.Busca != b.Busca) { return arriba; }
        Rectangle r = Rectangle.Empty;
        if (a.Agua != b.Agua || a.Mira != b.Mira) { r = camara; }
        if (a.Amigo != b.Amigo)
        {
            foreach (Lienzo l in new[] { amigo, brazo, tu }) { r = r.IsEmpty ? l.Sitio : Rectangle.Union(r, l.Sitio); }
        }
        return r;
    }

    public void Componer(Lienzo cuadro, Valores v, Rectangle zona)
    {
        double nivel = fy - (fy - m.Lleno) * v.Agua, viva = 1 - v.Nada;
        int superficie = m.Px(nivel);
        Rectangle seco = zona, mojado = zona;
        // En la ventana baja, el agua y las marcas llegan por detras de la viga del techo.
        seco.Intersect(m.Caja(0, cy, cx1, nivel - 2 - cy));
        mojado.Intersect(m.Caja(0, Math.Max(cy, nivel), cx1, fy - Math.Max(cy, nivel)));
        PonerPersonas(v);

        fondo.Copiar(cuadro.Dc, zona);
        cono.Sobre(cuadro, zona, Mezcla(1 - v.Puerta * .62, .15, Math.Max(v.Nada, v.Roja)));
        crema.Sobre(cuadro, zona, .5 * viva);
        verde.Sobre(cuadro, seco, viva);
        abierta.Sobre(cuadro, zona, v.Puerta);
        calida.Sobre(cuadro, zona, v.Puerta);
        sala.Sobre(cuadro, zona, v.Roja);
        techo.Sobre(cuadro, zona);
        foco.Sobre(cuadro, zona, v.Puerta);
        atras.Sobre(cuadro, mojado, .88 * viva, 0, superficie);
        mojadas.Sobre(cuadro, mojado, .6 * viva);
        amigo.Sobre(cuadro, zona, viva);
        hoja.Sobre(cuadro, zona, 1, 0, -m.Px(v.Puerta * (m.Puerta + 2)));
        delante.Sobre(cuadro, mojado, viva, 0, superficie);
        burbujas.Sobre(cuadro, zona, viva * Math.Max(0, Math.Min(1, (v.Agua - .62) * 6)));
        alarma.Sobre(cuadro, zona, v.Roja);
        oscura.Sobre(cuadro, zona, v.Nada);
        marco.Sobre(cuadro, zona);
        using (Pincel p = cuadro.Pintar(m.S))
        {
            p.G.SetClip(new RectangleF((float)(zona.X / m.S), (float)(zona.Y / m.S), (float)(zona.Width / m.S), (float)(zona.Height / m.S)));
            Encendidas(p, v);
        }
        tu.Sobre(cuadro, zona);
        if (v.Amigo >= .5) { brazo.Sobre(cuadro, zona, viva); }
        if (v.Luz == Luz.Marcha) { desague.Sobre(cuadro, zona); }
    }

    private static double Mezcla(double a, double b, double cuanto) => a + (b - a) * cuanto;

    /// <summary>Lo que cambia de color: la lampara de la camara, el piloto de la puerta y la linterna.</summary>
    private void Encendidas(Pincel p, Valores v)
    {
        if (v.Busca > 0)
        {
            double x = cx0 + 74 * s, y = cy + 60 * s + v.Mira * (fy - cy - 120 * s), lx = cx1 + 10, ly = fy - 152 * s, mano = m.TuX - 61 * s;
            p.Grupo = v.Busca;
            p.Pol(Linterna, lx, ly - 4, lx, ly + 4, x, y + 50 * s, x, y - 50 * s);
            p.Circulo(x, y, 50 * s, Tinta.Al(.2, 0xFFE6A6));
            p.Circulo(x, y, 36 * s, Tinta.Al(.2, 0xFFE6A6));
            p.Rect(mano - 10 * s, ly - 6 * s, 32 * s, 12 * s, 0xC2503F, 3 * s);
            p.Rect(mano - 17 * s, ly - 9 * s, 10 * s, 18 * s, 0x9DBDB4, 2 * s);
            p.Rect(mano - 20 * s, ly - 8 * s, 4 * s, 16 * s, 0xFFF1C4, 2 * s);
            p.Grupo = 1;
        }
        bool nada = v.Nada > .5, roja = v.Roja > .5;
        // Empieza dos mas arriba, tapada por la viga.
        p.Pol(0x2B4841, lampara - 27, cy, lampara + 27, cy, lampara + 20, cy + 14, lampara - 20, cy + 14);
        p.Rect(lampara - 20, cy + 11, 40, 6, nada ? Apagada : roja ? 0xFF6A60 : v.Puerta > .5 ? 0xFFE6A6 : 0xD9FFF6);
        p.Circulo(cx1 + 18, dy - 34, 8, v.Busca > .5 ? Ambar : nada ? Apagada : roja ? Rojo : v.Luz switch { Luz.Listo => Verde, Luz.Marcha => Ambar, _ => 0x3E6E68 });
        p.Circulo(cx1 + 15.5, dy - 37, 2.4, Tinta.Al(.55, 0xFFFFFF));
    }

    // ---- La camara ----

    private void Camara(Pincel p)
    {
        double alto = fy - cy;
        p.Rect(0, 0, w + 1, m.H + 1, 0x10231F);
        p.Rect(cx0, cy, cx1 - cx0, alto, Pared);
        foreach (double k in new[] { .36, .7 })
        {
            p.Linea(cx0, cy + alto * k, cx1, cy + alto * k, 0x0E2A28, 2);
            p.Linea(cx0, cy + alto * k + 2, cx1, cy + alto * k + 2, 0x3D7A74, 1, .6);
        }
        foreach (double x in new[] { cx0 + 50, cx1 - 40 })
        {
            p.Rect(x, cy, 9, alto, 0x17403D);
            p.Rect(x, cy, 2, alto, Tinta.Al(.7, 0x3E7C76));
            for (int i = 0; i < 9; i++) { p.Circulo(x + 4.5, cy + 22 + i * (alto - 40) / 8, 2.1, 0x5E958D); }
        }
        OjoDeBuey(p, lampara, cy + alto * .2, 43 * s);

        // Tubo de desague, con su llave.
        p.Rect(cx1 - 24, cy, 13, alto, 0x2F5A54);
        p.Rect(cx1 - 22, cy, 3, alto, 0x6FA39A);
        p.Rect(cx1 - 28, fy - 74 * s, 21, 12, 0x54807A, 2);
        p.Rect(cx1 - 28, cy + 66 * s, 21, 10, 0x54807A, 2);
        double tx = cx1 - 17.5;
        p.Aro(tx, fy - 238 * s, 11 * s, 0xC2503F, 4);
        p.Linea(tx - 11 * s, fy - 238 * s, tx + 11 * s, fy - 238 * s, 0xC2503F, 3);
        p.Linea(tx, fy - 249 * s, tx, fy - 227 * s, 0xC2503F, 3);
    }

    private static void OjoDeBuey(Pincel p, double x, double y, double r)
    {
        p.Circulo(x, y, r + 10, 0x24403B);
        p.Circulo(x, y, r + 8, 0x5F8B82);
        p.Circulo(x, y, r + 2, 0x1B322E);
        p.Circulo(x, y, r, 0x0A3A44);
        p.Pol(0x072A31, x - r * .86, y + r * .5, x - r * .2, y + r * .1, x + r * .35, y + r * .36, x + r * .88, y + r * .46, x + r * .45, y + r * .89, x - r * .4, y + r * .91);
        p.Pol(Tinta.Al(.28, 0x8FD9D2), x - r * .6, y - r * .2, x - r * .05, y - r * .88, x + r * .2, y - r * .9, x - r * .42, y + r * .02);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4 + .4;
            p.Circulo(x + Math.Cos(a) * (r + 5), y + Math.Sin(a) * (r + 5), 1.8, 0x24403B);
        }
    }

    /// <summary>Una marca por paso del motor. Se ve en crema lo que falta, en verde lo comprobado y clara la que esta bajo el agua.</summary>
    private Lienzo Escala(int color) => Capa(cx0, Math.Max(cy, m.Lleno - 2), 40, fy - Math.Max(cy, m.Lleno - 2), p =>
    {
        double paso = (fy - m.Lleno) / marcas;
        for (int i = 0; i <= marcas; i++) { p.Rect(cx0 + 4, m.Lleno + i * paso - 1.5, i % 3 == 0 ? 30 : 17, 3, color); }
        p.Rect(cx0 + 4, m.Lleno, 3, fy - m.Lleno, color);
    });

    private void Agua(Pincel p)
    {
        double ancho = cx1 - cx0;
        p.Rect(cx0, 0, ancho, fy, Mar);
        p.Pol(Tinta.Al(.09, 0xC9FFF4), cx0 + 60, 0, cx0 + 104, 0, cx0 + 20, fy, cx0 - 60, fy);
        p.Pol(Tinta.Al(.08, 0xC9FFF4), cx0 + 150, 0, cx0 + 176, 0, cx0 + 126, fy, cx0 + 64, fy);
        p.Pol(Tinta.Al(.07, 0xC9FFF4), cx0 + 226, 0, cx0 + 282, 0, cx0 + 262, fy, cx0 + 176, fy);
        p.Rect(cx0, 0, ancho, 9, Tinta.Al(.55, 0xA8EFE4));
        p.Rect(cx0, 0, ancho, 3, Tinta.Al(.9, 0xDFFFF6));
        foreach ((double x, double y, double largo) in new[] { (24.0, 14.0, 46.0), (118, 16, 70), (214, 13, 38) }) { p.Rect(cx0 + x, y, largo, 2, Tinta.Al(.5, 0xDFFFF6), 1); }
    }

    /// <summary>La luz de dentro, que entra en la camara al subir la puerta.</summary>
    private void Calienta(Pincel p)
    {
        GraphicsState antes = p.G.Save();
        p.G.SetClip(new RectangleF(0, 0, (float)cx1, (float)fy));
        p.Rect(cx0, cy, cx1 - cx0, fy - cy, Tinta.Al(.07, 0xF2B544));
        p.Pol(Calor, bx1, dy + 4, bx1, fy, cx0, fy, cx0, fy - 96 * s);
        p.Grupo = .55;
        p.Pol(Calor, bx1, dy + 4, bx1, fy, cx0 + 110 * s, fy);
        p.Grupo = 1;
        p.G.Restore(antes);
        p.Rect(cx1, dy, 36, m.Puerta, 0x8A6322);
        p.Rect(cx1, dy, 36, m.Puerta, Calor);
    }

    // ---- La sala, la puerta y el casco ----

    private void Interior(Pincel p)
    {
        double ancho = w - bx1;
        p.Rect(bx1, 0, ancho, fy, Dentro);
        p.Rect(bx1, cy + 30, ancho, 1.5, 0x0F2722);
        p.Rect(bx1, fy - 34, ancho, 34, 0x142C27);
        p.Rect(bx1, fy - 35, ancho, 2, 0x33584F);
        foreach (double x in new[] { bx1 + ancho * .5, w - 14 }) { p.Rect(x, cy + 31, 1.5, fy - cy - 66, 0x122A25); }
        p.Rect(cx1, dy, 36, m.Puerta, 0x0C1E1A);
    }

    private void Tubos(Pincel p)
    {
        double ancho = w - bx1, x = m.TuX;
        p.Rect(bx1, 0, ancho, 14, 0x19342F);
        p.Rect(bx1, 14, ancho, 11, 0x3C6058);
        p.Rect(bx1, 16, ancho, 3, 0x6C948A);
        p.Rect(bx1, 27, ancho, 5, 0x2A4841);
        foreach (double b in new[] { bx1 + 110 * s, bx1 + ancho * .62, w - 60 }) { p.Rect(b, 11, 12, 23, 0x53776E, 2); }
        p.Pol(0x53776E, x - 22, 32, x + 22, 32, x + 15, cy + 15, x - 15, cy + 15);
        p.Rect(x - 22, 32, 44, 3, 0x7E9F96);
        p.Rect(x - 15, cy + 13, 30, 5, 0x87A79E);
    }

    private void LaHoja(Pincel p)
    {
        double alto = m.Puerta;
        p.Rect(cx1 + 1, dy, 34, alto, Hoja);
        p.Rect(cx1 + 22, dy, 11, alto, 0x1B1408);
        for (int i = 0; i <= Math.Ceiling(alto / 20); i++)
        {
            double y = dy + i * 20;
            p.Pol(Ambar, cx1 + 22, y - 6, cx1 + 33, y - 16, cx1 + 33, y - 6, cx1 + 22, y + 4);
        }
        p.Rect(cx1 + 6, dy + 44 * s, 11, 62 * s, 0x0E2523, 4);
        p.Rect(cx1 + 8, dy + 46 * s, 7, 58 * s, Tinta.Al(.75, 0x7CC4BC), 3);
        p.Rect(cx1 + 5, dy + alto * .62, 13, 5, 0x8FB0A7, 2);
        p.Rect(cx1 + 5, dy + alto * .8, 13, 5, 0x8FB0A7, 2);
    }

    private void Mamparo(Pincel p)
    {
        p.Rect(cx1, 0, 36, dy, Metal);
        p.Rect(cx1 - 5, dy - 13, 46, 15, 0x5A7D74, 2);
        p.Rect(cx1 - 5, dy - 13, 46, 3, 0x9DBDB4, 1.5);
        foreach (double y in new[] { 54, 54 + (dy - 120) / 2, dy - 66 }) { p.Circulo(cx1 + 18, y, 2.6, 0x93B3AA); }
        p.Circulo(cx1 + 18, dy - 34, 11, 0x1B302B);
    }

    private void Casco(Pincel p)
    {
        p.Rect(0, 0, cx0, fy, Metal);
        p.Rect(cx0 - 9, dy, 9, m.Puerta, 0x27423C);
        p.Rect(cx0 - 9, dy, 2, m.Puerta, 0x7E9F96);
        p.Rect(0, 0, bx1, cy, Viga);
        for (int i = 0; i < 8; i++)
        {
            double y = cy + 18 + i * (fy - cy - 30) / 7;
            p.Circulo(11, y, 2.6, 0x8FB0A7);
            p.Circulo(11.6, y + .8, 1.7, 0x2E4B45);
        }
        for (int i = 0; i < (int)((cx1 - 20) / 36); i++) { p.Circulo(28 + i * 36, 12, 2.4, 0xA3C1B8); }
    }

    private void Cubierta(Pincel p)
    {
        p.Rect(0, fy, w + 1, m.Cubierta + 1, 0x0B1A17);
        p.Rect(0, fy, w + 1, 12, Viga);
        p.Rect(0, fy + 12, w + 1, 3, 0x060F0D);
        for (int i = 0; i < (int)(w / 60); i++) { p.Circulo(30 + i * 60, fy + 6, 2, 0xB4CFC7); }
    }

    /// <summary>Por donde se va el agua mientras instala.</summary>
    private void Desague(Pincel p)
    {
        double px = cx1 - 17.5, py = fy + Math.Round(m.Cubierta * .52);
        void Tubo(int color, double grueso, double desde, double opaca = 1, double x = 0, double y = 0)
        {
            using var c = new GraphicsPath();
            using var pluma = new Pen(Tinta.De(color, opaca), (float)grueso);
            PointF P(double a, double b) => new((float)(a + x), (float)(b + y));
            c.AddLine(P(px, desde), P(px, py - 16));
            // La curva de un solo punto de control del dibujo, en la de dos de GDI+.
            c.AddBezier(P(px, py - 16), P(px, py - 16.0 / 3), P(px - 16.0 / 3, py), P(px - 16, py));
            c.AddLine(P(px - 16, py), P(-4, py));
            p.G.DrawPath(pluma, c);
        }
        Tubo(0x3F665E, 30, fy + 15);
        Tubo(0x6E9189, 4, fy + 38, .5, -1, -11);
        Tubo(0x0A2226, 18, fy + 15);
        Tubo(0x17909A, 13, fy + 15);
        using (var flecha = new Pen(Tinta.De(0xA8F2EA), 2.6f))
        {
            for (int i = 0; i < (int)((px - 40) / 30); i++)
            {
                float x = (float)(px - 34 - i * 30), y = (float)py;
                p.G.DrawLines(flecha, new[] { new PointF(x, y - 5), new PointF(x - 6, y), new PointF(x, y + 5) });
            }
        }
        p.Rect(px - 15, fy + 15, 30, 11, 0x5A7D74, 2);
        p.Rect(px - 120, py - 19, 14, 38, 0x5A7D74, 2);
        p.Rect(30, py - 19, 14, 38, 0x5A7D74, 2);
    }

    // ---- Los dos ----

    private void PonerPersonas(Valores v)
    {
        double a = v.Amigo;
        if (a != brazoAmigo)
        {
            brazoAmigo = a;
            double x = m.Dentro + (bx1 - 32 * s - m.Dentro) * a;
            // Ya dentro, su brazo pasa por delante de ti.
            Repintar(amigo, x, p => Buzo(p, a < .5 ? p2 => BrazoDeBuzo(p2, a) : null));
            if (a >= .5) { Repintar(brazo, x, p => BrazoDeBuzo(p, a)); }
        }
        double alza = Mezcla(Mezcla(136 - 120 * a, 14, v.Nada), 118, v.Busca), codo = Mezcla(Mezcla(26 - 16 * a, 8, v.Nada), 0, v.Busca);
        if (alza != brazoTuyo)
        {
            brazoTuyo = alza;
            Repintar(tu, m.TuX, p => Tu(p, alza, codo));
        }
    }

    private void Repintar(Lienzo l, double x, Action<Pincel> pintar)
    {
        using Pincel p = l.Pintar(m.S);
        p.G.Clear(Color.Transparent);
        p.Movido(x, fy, s, () => pintar(p));
    }

    private static void BrazoDeBuzo(Pincel p, double amigo) => p.Girado(-142 + 94 * amigo, 20, -126, () =>
    {
        p.Rect(11, -133, 18, 40, 0xD98F3B, 9);
        p.Girado(-24 - 60 * amigo, 20, -98, () =>
        {
            p.Rect(11, -104, 18, 34, 0xE09A45, 9);
            p.Rect(9, -78, 22, 20, 0x39423D, 8);
        });
    });

    private static void Buzo(Pincel p, Action<Pincel>? brazo)
    {
        p.Rect(-40, -142, 22, 66, 0x7C948E, 9);
        p.Rect(-36, -136, 5, 54, 0xA9BFB8, 2.5);
        p.Rect(-21, -74, 19, 62, 0xA8682A, 8);
        p.Rect(3, -74, 20, 62, 0xC57F33, 8);
        p.Rect(-25, -17, 25, 17, 0x2C332F, 5);
        p.Rect(2, -17, 28, 17, 0x39423D, 5);
        p.Rect(-29, -142, 57, 80, 0xD98F3B, 15);
        p.Rect(-29, -142, 18, 80, 0xB87430, 13);
        p.Rect(-28, -82, 56, 9, 0x4B3A22);
        p.Rect(-2, -83, 12, 11, 0xC9B26B, 2);
        p.Movido(-6, 3, 1, () =>
        {
            p.Rect(-6, -122, 26, 24, 0x3A3324, 3);
            p.Circulo(1, -110, 6, 0xE4D9A7);
            p.Linea(1, -110, 4, -114, 0x7A2E1D, 1.6);
            p.Rect(11, -117, 5, 14, 0x6FB48A, 1.5);
        });
        p.Girado(38, -20, -128, () =>
        {
            p.Rect(-29, -134, 18, 56, 0xC57F33, 9);
            p.Rect(-30, -86, 20, 19, 0x2C332F, 7);
        });
        brazo?.Invoke(p);
        p.Rect(-24, -146, 47, 11, 0x8D7B52, 4);
        p.Circulo(-1, -164, 28, 0xD98F3B);
        p.Circulo(-8, -170, 17, Tinta.Al(.55, 0xEBAA58));
        p.Rect(-10, -181, 37, 34, 0x6B5B3A, 14);
        p.Rect(-6, -177, 31, 26, 0x12383B, 11);
        p.Rect(5, -172, 17, 19, 0xC99472, 8);
        p.Rect(5, -174, 17, 7, 0x4A2F20, 3.5);
        p.Circulo(16.5, -162, 1.6, 0x1B1408);
        p.Pol(Tinta.Al(.35, 0xBFE9E2), -3, -155, 6, -174, 10, -174, 1, -155);
        p.Rect(8, -197, 17, 10, 0x5C6B65, 3);
        p.Rect(22, -196, 6, 8, 0xFFF1C4, 2);
    }

    private static void Tu(Pincel p, double brazo, double codo)
    {
        p.Rect(-17, -78, 16, 66, 0x1E3A40, 7);
        p.Rect(1, -78, 17, 66, 0x29505A, 7);
        p.Rect(-23, -14, 22, 14, 0x20190F, 5);
        p.Rect(-3, -14, 22, 14, 0x2D2416, 5);
        p.Rect(-23, -140, 45, 72, 0xE4D9A7, 13);
        p.Rect(8, -138, 14, 68, 0xBFB380, 9);
        p.Rect(-22, -81, 43, 8, 0x5A3F22);
        p.Rect(-13, -82, 10, 10, 0xF2B544, 2);
        p.Linea(-3, -134, -3, -84, 0xA3986A, 1.6);
        p.Circulo(-8, -118, 1.7, 0x8A7A45);
        p.Circulo(-8, -104, 1.7, 0x8A7A45);
        p.Girado(-14, 15, -128, () =>
        {
            p.Rect(8, -133, 15, 54, 0xCFC38E, 7.5);
            p.Rect(9, -85, 13, 14, 0xC08A66, 6);
        });
        p.Girado(brazo, -16, -127, () =>
        {
            p.Rect(-24, -133, 15, 36, 0xE4D9A7, 7.5);
            p.Girado(codo, -16, -102, () =>
            {
                p.Rect(-24, -107, 15, 30, 0xEFE6BC, 7.5);
                p.Rect(-23, -84, 13, 16, 0xD39E79, 6);
            });
        });
        p.Rect(-6, -150, 13, 16, 0xB57F5C, 4);
        p.Rect(-16, -174, 31, 31, 0xD39E79, 13);
        p.Rect(3, -172, 13, 24, 0x4A2F20, 6);
        p.Rect(-18, -182, 35, 14, 0x1F3B45, 6);
        p.Rect(-26, -172, 28, 5, 0x152A31, 2.5);
        p.Rect(-12, -179, 8, 7, 0xF2B544, 2);
        p.Circulo(-10, -160, 1.6, 0x1B1408);
    }
}
