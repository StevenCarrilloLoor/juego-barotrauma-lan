using System;
using System.Drawing;

namespace BaroLan.Instalador;

/// <summary>
/// Donde va cada cosa para un tamano de ventana. El diseno aprobado son tres: GRANDE 900x660, MINIMA 760x560 y BAJA 900x430. Lo de en
/// medio sale del plano que pasa por las tres, asi que en cada una da sus medidas exactas. Mas ancha, crece la camara y el texto; mas
/// grande por los dos lados, crece todo junto.
/// </summary>
internal sealed class Medidas
{
    public const int AnchoGrande = 900, AltoGrande = 660, AnchoMinimo = 760, AltoMinimo = 560, AltoBajo = 430;

    private readonly double grande, minima, baja;

    /// <summary>Pixeles de pantalla por cada uno del diseno.</summary>
    public readonly double S;
    public readonly double W, H;
    /// <summary>Alto de la cubierta y donde empieza (el suelo de la escena).</summary>
    public readonly double Cubierta, Suelo;
    public readonly double Cx0, Cx1, Bx1, Techo = 34;
    /// <summary>Tamano de las personas, y del resto de la escena que va con ellas.</summary>
    public readonly double Talla;
    public readonly double Lleno, Puerta, TuX, Dentro;
    public readonly double TextoX, TextoAncho, TextoY;
    /// <summary>Ancho del boton principal: hasta donde acaban la casilla y «Cambiar», que tiene encima.</summary>
    public readonly double Principal;

    /// <param name="cliente">En pixeles de pantalla.</param>
    /// <param name="escala">La de Windows: 1, 1,5, 2…</param>
    public Medidas(Size cliente, double escala)
    {
        S = escala * Math.Max(1, Math.Min(cliente.Width / (AnchoGrande * escala), cliente.Height / (AltoGrande * escala)));
        W = cliente.Width / S;
        H = cliente.Height / S;
        double ancho = Math.Min(W, AnchoGrande);
        // Mas alta de lo que toca a su ancho, sobra pared: agrandar las letras las sacaria por el lado.
        double alto = Math.Min(H, AltoMinimo + Math.Max(0, ancho - AnchoMinimo) * (AltoGrande - AltoMinimo) / (AnchoGrande - AnchoMinimo));
        minima = (AnchoGrande - ancho) / (AnchoGrande - AnchoMinimo);
        grande = (alto - AltoMinimo * minima - AltoBajo * (1 - minima)) / (AltoGrande - AltoBajo);
        baja = 1 - minima - grande;
        double deMas = Math.Max(0, W - AnchoGrande) / 3;

        Suelo = Entero(H - Entre(160, 150, 126));
        Cubierta = H - Suelo;
        Cx0 = Entero(30);
        Cx1 = Entero(Entre(330, 262, 300) + deMas);
        Bx1 = Cx1 + 36;
        Talla = Entre(1, .86, .7);
        Lleno = 52 * Math.Min(1, Suelo / 500);
        Puerta = 236 * Talla + 12;
        TuX = Bx1 + 48 * Talla;
        Dentro = Cx1 * .47;
        TextoX = Entero(Entre(468, 386, 424) + deMas);
        Principal = W - 26 - TextoX;
        // Con tope, para que se lea bien en una ventana muy ancha.
        TextoAncho = Math.Min(600, Entre(402, 348, 450) + 2 * deMas);
        TextoY = Entre(50, 44, 40);
    }

    public double Entre(double enGrande, double enMinima, double enBaja) => grande * enGrande + minima * enMinima + baja * enBaja;

    /// <summary>En un pixel entero: ahi se juntan piezas que no deben dejar rendija.</summary>
    private double Entero(double v) => Math.Round(v * S) / S;

    public int Px(double v) => (int)Math.Round(v * S);

    public Rectangle Caja(double x, double y, double ancho, double alto) => Rectangle.FromLTRB(Px(x), Px(y), Px(x + ancho), Px(y + alto));

    /// <summary>La que contiene entera una pieza de bordes sueltos.</summary>
    public Rectangle Holgada(double x, double y, double ancho, double alto)
        => Rectangle.FromLTRB((int)Math.Floor(x * S), (int)Math.Floor(y * S), (int)Math.Ceiling((x + ancho) * S), (int)Math.Ceiling((y + alto) * S));
}
