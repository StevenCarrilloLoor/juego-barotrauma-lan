using System;
using System.Diagnostics;

namespace BaroLan.Instalador;

/// <summary>
/// Lleva la escena de una vista a otra. Cada valor sale de donde este en ese momento, asi que se puede interrumpir. Lo dispara siempre un
/// cambio de vista; el reloj solo dice por donde va.
/// </summary>
internal sealed class Movimiento
{
    private enum Que { Agua, Puerta, Amigo, Roja, Nada, Busca }

    private const int Cuantos = 6;
    private readonly double[] desde = new double[Cuantos], hasta = new double[Cuantos], inicio = new double[Cuantos], dura = new double[Cuantos];
    private readonly Stopwatch crono = Stopwatch.StartNew();
    private double busqueda;
    private Luz luz = Luz.Nada;

    public Movimiento()
    {
        Reloj = () => crono.Elapsed.TotalMilliseconds;
        hasta[(int)Que.Nada] = hasta[(int)Que.Agua] = 1;
    }

    /// <summary>En milisegundos. Se cambia para dibujar un momento exacto.</summary>
    public Func<double> Reloj { get; set; }
    /// <summary>Con las animaciones de Windows apagadas, todo salta al final.</summary>
    public bool Apagado { get; set; }

    public Valores Ahora
    {
        get
        {
            double t = Reloj();
            // La linterna sube y baja despacio; parada, apunta a donde la dibujo el diseno.
            double mira = Apagado ? .42 : .5 - .42 * Math.Cos(Math.Acos(.19) + (t - busqueda) / 5200 * 2 * Math.PI);
            return new Valores { Agua = En(Que.Agua, t), Puerta = En(Que.Puerta, t), Amigo = En(Que.Amigo, t), Roja = En(Que.Roja, t), Nada = En(Que.Nada, t), Busca = En(Que.Busca, t), Mira = luz == Luz.Busca ? mira : .42, Luz = luz };
        }
    }

    public bool Barre => luz == Luz.Busca && !Apagado;

    public bool Quieto
    {
        get
        {
            double t = Reloj();
            for (int i = 0; i < Cuantos; i++)
            {
                if (t < inicio[i] + dura[i]) { return false; }
            }
            return true;
        }
    }

    public void Ir(Vista v)
    {
        double t = Reloj(), sigue = t;
        if (v.Luz == Luz.Busca && luz != Luz.Busca) { busqueda = t; }
        luz = v.Luz;

        void Mover(Que que, double meta, double ms, bool enFila)
        {
            int i = (int)que;
            if (hasta[i] != meta)
            {
                desde[i] = En(que, t);
                hasta[i] = meta;
                inicio[i] = enFila ? sigue : t;
                dura[i] = Apagado ? 0 : ms;
            }
            if (enFila) { sigue = Math.Max(sigue, inicio[i] + dura[i]); }
        }

        bool nada = v.Luz is Luz.Nada or Luz.Busca;
        if (nada)
        {
            // La camara vacia se ve siempre igual, se venga de donde se venga: se cierra y se apaga a la vez.
            Mover(Que.Agua, 1, 260, false);
            Mover(Que.Puerta, 0, 260, false);
            Mover(Que.Amigo, 0, 260, false);
        }
        else
        {
            double agua = v.Agua ?? hasta[(int)Que.Agua], puerta = v.Puerta ?? hasta[(int)Que.Puerta], amigo = v.Amigo ?? hasta[(int)Que.Amigo];
            if (En(Que.Nada, t) == 1)
            {
                // A oscuras no se veia nada: aparece ya en su sitio.
                Poner(Que.Agua, v.Agua ?? 1);
                Poner(Que.Puerta, v.Puerta ?? 0);
                Poner(Que.Amigo, v.Amigo ?? 0);
            }
            else if (puerta > En(Que.Puerta, t) || amigo > En(Que.Amigo, t))
            {
                Mover(Que.Agua, agua, 540, true);
                Mover(Que.Puerta, puerta, 360, true);
                Mover(Que.Amigo, amigo, 420, true);
            }
            else
            {
                Mover(Que.Amigo, amigo, 300, true);
                Mover(Que.Puerta, puerta, 260, true);
                Mover(Que.Agua, agua, v.Luz == Luz.Marcha ? 240 : 540, true);
            }
        }
        Mover(Que.Roja, v.Luz == Luz.Fallo ? 1 : 0, 260, false);
        Mover(Que.Nada, nada ? 1 : 0, 260, false);
        Mover(Que.Busca, v.Luz == Luz.Busca ? 1 : 0, 260, false);
    }

    private void Poner(Que que, double valor)
    {
        desde[(int)que] = hasta[(int)que] = valor;
        inicio[(int)que] = dura[(int)que] = 0;
    }

    private double En(Que que, double t)
    {
        int i = (int)que;
        if (dura[i] <= 0 || t >= inicio[i] + dura[i]) { return hasta[i]; }
        double falta = 1 - Math.Max(0, t - inicio[i]) / dura[i];
        return desde[i] + (hasta[i] - desde[i]) * (1 - falta * falta * falta);
    }
}
