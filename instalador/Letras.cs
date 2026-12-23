using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace BaroLan.Instalador;

/// <summary>
/// Las dos letras del diseno, incrustadas. Son OpenType con contornos CFF y GDI+ no las abre: GDI las carga y da el contorno de cada
/// texto (Uniscribe pone el ajuste entre letras, que GDI solo no aplica) y GDI+ lo rellena. Asi las medidas son las del diseno a
/// cualquier escala. Todo esto se usa solo desde el hilo de la ventana.
/// </summary>
internal sealed class Letra
{
    public static readonly Letra Titulo = new("Bebas Neue", "BaroLan.BebasNeue.otf", 400);
    public static readonly Letra Texto = new("Exo 2 Semi Bold", "BaroLan.Exo2.otf", 600);

    private const int Cuerpo = 1000;
    private const uint ConGlifos = 0x10;
    private const double Refuerzo = .7;
    private readonly IntPtr dc = CreateCompatibleDC(IntPtr.Zero);
    private readonly Dictionary<string, Escrito> hechos = new();
    private readonly Dictionary<int, IntPtr> fuentes = new();
    private readonly string cara;
    private readonly int peso, sube, baja;

    private sealed class Escrito
    {
        public GraphicsPath Trazo = new();
        public int Ancho;
    }

    private Letra(string cara, string recurso, int peso)
    {
        this.peso = peso;
        this.cara = Cargar(recurso) ? cara : "Segoe UI";
        SelectObject(dc, Crear(Cuerpo));
        var puesta = new StringBuilder(64);
        GetTextFaceW(dc, puesta.Capacity, puesta);
        Propia = puesta.ToString() == cara;
        SetBkMode(dc, 1);
        GetTextMetricsW(dc, out Metrica m);
        sube = m.Sube;
        baja = m.Baja;
    }

    /// <summary>False: no se pudo cargar y se escribe con Segoe UI.</summary>
    public bool Propia { get; }

    private static bool Cargar(string recurso)
    {
        using Stream? s = typeof(Letra).Assembly.GetManifestResourceStream(recurso);
        if (s is null) { return false; }
        var b = new byte[s.Length];
        for (int n = 0, leido; n < b.Length && (leido = s.Read(b, n, b.Length - n)) > 0; n += leido) { }
        return AddFontMemResourceEx(b, b.Length, IntPtr.Zero, out int cuantas) != IntPtr.Zero && cuantas > 0;
    }

    private IntPtr Crear(int px) => CreateFontW(-px, 0, 0, 0, peso, 0, 0, 0, 1, 0, 0, 4, 0, cara);

    /// <summary>Para las casillas de Windows, que escriben ellas.</summary>
    public IntPtr Fuente(int px) => fuentes.TryGetValue(px, out IntPtr f) ? f : fuentes[px] = Crear(px);

    /// <summary>Lo que ocupa. «aire» es el espacio anadido tras cada letra, en partes de su tamano, como en el diseno.</summary>
    public double Ancho(string t, double px, double aire = 0)
    {
        Escrito e = Preparar(t, aire);
        return e.Ancho * px / Cuerpo;
    }

    /// <summary>Donde se apoya la letra en un renglon de ese alto, contando desde arriba. En pixeles de pantalla.</summary>
    public double Apoyo(double px, double alto)
    {
        double s = Math.Round(sube * px / Cuerpo), b = Math.Round(baja * px / Cuerpo);
        // Hacia abajo, como el navegador en que se dibujo.
        return Math.Floor((alto - s - b) / 2) + s;
    }

    /// <summary>Escribe con la base en «y». Medidas en pixeles de pantalla.</summary>
    public void Escribir(Graphics g, string t, double px, int color, double x, double y, double aire = 0)
    {
        if (t.Length == 0) { return; }
        GraphicsState antes = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TranslateTransform((float)x, (float)Math.Round(y, MidpointRounding.AwayFromZero));
        g.ScaleTransform((float)(px / Cuerpo), (float)(px / Cuerpo));
        Color c = Tinta.De(color);
        using (var b = new SolidBrush(c)) { g.FillPath(b, Preparar(t, aire).Trazo); }
        // La letra clara sobre oscuro adelgaza al suavizarla. Una segunda mano a medias refuerza solo los bordes, como hacen Windows y el navegador.
        if (c.GetBrightness() > .4)
        {
            using var b = new SolidBrush(Tinta.De(color, Refuerzo));
            g.FillPath(b, Preparar(t, aire).Trazo);
        }
        g.Restore(antes);
    }

    /// <summary>Reparte en renglones por los espacios; el espacio duro (\u00A0) no parte.</summary>
    public List<string> Partir(string t, double px, double ancho, double aire = 0)
    {
        var renglones = new List<string>();
        string va = "";
        foreach (string palabra in t.Split(' '))
        {
            string junto = va.Length == 0 ? palabra : va + " " + palabra;
            if (va.Length > 0 && Ancho(junto, px, aire) > ancho)
            {
                renglones.Add(va);
                va = palabra;
            }
            else { va = junto; }
        }
        renglones.Add(va);
        return renglones;
    }

    /// <summary>Los mismos renglones que Partir, pero de largo parecido: el menor ancho con el que no hace falta uno mas.</summary>
    public List<string> Equilibrar(string t, double px, double ancho, double aire = 0)
    {
        List<string> mejor = Partir(t, px, ancho, aire);
        double de = 0, a = ancho;
        while (mejor.Count > 1 && a - de > 1)
        {
            double medio = (de + a) / 2;
            List<string> r = Partir(t, px, medio, aire);
            if (r.Count == mejor.Count && r.All(x => Ancho(x, px, aire) <= medio))
            {
                mejor = r;
                a = medio;
            }
            else { de = medio; }
        }
        return mejor;
    }

    /// <summary>Cortado por el medio si no cabe: el final de una carpeta es lo que la identifica.</summary>
    public string Cortar(string t, double px, double ancho)
    {
        if (Ancho(t, px) <= ancho) { return t; }
        // Las dos ultimas carpetas enteras, si dejan sitio para el principio.
        int cola = t.Length;
        for (int i = t.Length - 1, barras = 0; i > 0 && barras < 2; i--)
        {
            if (t[i] != '\\') { continue; }
            if (Ancho(t.Substring(i), px) > ancho * 0.75) { break; }
            cola = i;
            barras++;
        }
        cola = Math.Min(cola, t.Length - Mayor(t.Length - 1, n => Ancho(t.Substring(t.Length - n), px) < ancho * 0.6));
        int cabeza = Mayor(cola, n => Ancho(t.Substring(0, n) + "…" + t.Substring(cola), px) <= ancho);
        return t.Substring(0, cabeza) + "…" + t.Substring(cola);
    }

    /// <summary>El mayor numero de letras que cumple. Por mitades: de una en una, un texto largo pegado por error congelaba la ventana.</summary>
    public static int Mayor(int tope, Func<int, bool> cumple)
    {
        int si = 0, no = tope + 1;
        while (no - si > 1)
        {
            int medio = (si + no) / 2;
            if (cumple(medio)) { si = medio; }
            else { no = medio; }
        }
        return si;
    }

    private Escrito Preparar(string t, double aire)
    {
        string clave = aire + "|" + t;
        if (hechos.TryGetValue(clave, out Escrito? e)) { return e; }
        // Mientras se escribe una carpeta se mide cada tecla.
        if (hechos.Count > 400)
        {
            foreach (Escrito viejo in hechos.Values) { viejo.Trazo.Dispose(); }
            hechos.Clear();
        }
        hechos[clave] = e = new Escrito();
        if (t.Length == 0) { return e; }
        (ushort[] glifos, int[] avances) = Formar(t.Replace('\u00A0', ' '));
        for (int i = 0; i < avances.Length; i++) { avances[i] += (int)Math.Round(aire * Cuerpo); }
        e.Ancho = avances.Sum();
        e.Trazo = Contorno(glifos, avances);
        return e;
    }

    private (ushort[], int[]) Formar(string t)
    {
        var glifos = new List<ushort>();
        var avances = new List<int>();
        var trozos = new Trozo[t.Length + 2];
        if (ScriptItemize(t, t.Length, t.Length + 1, IntPtr.Zero, IntPtr.Zero, trozos, out int cuantos) != 0) { cuantos = 0; }
        IntPtr cache = IntPtr.Zero;
        for (int i = 0; i < cuantos; i++)
        {
            string s = t.Substring(trozos[i].Desde, trozos[i + 1].Desde - trozos[i].Desde);
            short analisis = trozos[i].Analisis;
            var g = new ushort[s.Length * 2 + 16];
            var visual = new ushort[g.Length];
            if (ScriptShape(dc, ref cache, s, s.Length, g.Length, ref analisis, g, new ushort[s.Length], visual, out int n) != 0) { continue; }
            var a = new int[n];
            if (ScriptPlace(dc, ref cache, g, n, visual, ref analisis, a, new int[2 * n], new int[3]) != 0) { continue; }
            glifos.AddRange(g.Take(n));
            avances.AddRange(a);
        }
        ScriptFreeCache(ref cache);
        return (glifos.ToArray(), avances.ToArray());
    }

    private GraphicsPath Contorno(ushort[] glifos, int[] avances)
    {
        BeginPath(dc);
        // Con la base en cero: TA_BASELINE.
        SetTextAlign(dc, 24);
        ExtTextOutW(dc, 0, 0, ConGlifos, IntPtr.Zero, glifos, glifos.Length, avances);
        EndPath(dc);
        int n = GetPath(dc, null, null, 0);
        if (n <= 0) { return new GraphicsPath(); }
        var puntos = new Point[n];
        var tipos = new byte[n];
        GetPath(dc, puntos, tipos, n);
        for (int i = 0; i < n; i++)
        {
            // PT_MOVETO 6, PT_LINETO 2, PT_BEZIERTO 4 y PT_CLOSEFIGURE 1, a los de GDI+.
            int tipo = tipos[i] & ~1;
            tipos[i] = (byte)((tipo == 6 ? 0 : tipo == 2 ? 1 : 3) | ((tipos[i] & 1) != 0 ? 0x80 : 0));
        }
        return new GraphicsPath(puntos, tipos, FillMode.Winding);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Trozo
    {
        public int Desde;
        public short Analisis, Estado;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Metrica
    {
        public int Alto, Sube, Baja, Dentro, Fuera, AnchoMedio, AnchoMaximo, Peso, Vuelo, AspectoX, AspectoY;
        public char Primera, Ultima, Falta, Corte;
        public byte Cursiva, Subrayada, Tachada, Paso, Juego;
    }

    [DllImport("gdi32.dll")]
    private static extern IntPtr AddFontMemResourceEx(byte[] letra, int largo, IntPtr nada, out int cuantas);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int alto, int ancho, int e, int o, int peso, uint cursiva, uint subrayada, uint tachada, uint juego, uint salida, uint recorte, uint calidad, uint familia, string cara);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr objeto);
    [DllImport("gdi32.dll")]
    private static extern int SetBkMode(IntPtr dc, int modo);
    [DllImport("gdi32.dll")]
    private static extern uint SetTextAlign(IntPtr dc, uint como);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetTextFaceW(IntPtr dc, int largo, StringBuilder cara);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetTextMetricsW(IntPtr dc, out Metrica m);
    [DllImport("gdi32.dll")]
    private static extern bool ExtTextOutW(IntPtr dc, int x, int y, uint opciones, IntPtr caja, ushort[] glifos, int cuantos, int[] avances);
    [DllImport("gdi32.dll")]
    private static extern bool BeginPath(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern bool EndPath(IntPtr dc);
    [DllImport("gdi32.dll")]
    private static extern int GetPath(IntPtr dc, [Out] Point[]? puntos, [Out] byte[]? tipos, int cuantos);
    [DllImport("usp10.dll", CharSet = CharSet.Unicode)]
    private static extern int ScriptItemize(string t, int largo, int maximo, IntPtr control, IntPtr estado, [Out] Trozo[] trozos, out int cuantos);
    [DllImport("usp10.dll", CharSet = CharSet.Unicode)]
    private static extern int ScriptShape(IntPtr dc, ref IntPtr cache, string t, int largo, int maximo, ref short analisis, [Out] ushort[] glifos, [Out] ushort[] logico, [Out] ushort[] visual, out int cuantos);
    [DllImport("usp10.dll")]
    private static extern int ScriptPlace(IntPtr dc, ref IntPtr cache, ushort[] glifos, int cuantos, ushort[] visual, ref short analisis, [Out] int[] avances, [Out] int[] desvios, [Out] int[] abc);
    [DllImport("usp10.dll")]
    private static extern int ScriptFreeCache(ref IntPtr cache);
}
