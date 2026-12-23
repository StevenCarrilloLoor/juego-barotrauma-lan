using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BaroLan.Instalador;

/// <summary>Un boton de Windows (teclado, foco y lector de pantalla son los suyos) con la cara del diseno.</summary>
internal sealed class Boton : Button
{
    private readonly bool fuerte;
    private bool encima, hundido;

    public Boton(bool fuerte)
    {
        this.fuerte = fuerte;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        Visible = false;
        Cursor = Cursors.Hand;
    }

    /// <summary>Pixeles de pantalla por cada uno del diseno.</summary>
    public double S { get; set; } = 1;
    public Orden Orden { get; set; }

    protected override void OnMouseEnter(EventArgs e) { encima = true; base.OnMouseEnter(e); Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { encima = false; base.OnMouseLeave(e); Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { hundido = e.Button == MouseButtons.Left; base.OnMouseDown(e); Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { hundido = false; base.OnMouseUp(e); Invalidate(); }
    protected override void OnKeyDown(KeyEventArgs e) { hundido |= e.KeyCode == Keys.Space; base.OnKeyDown(e); Invalidate(); }
    protected override void OnKeyUp(KeyEventArgs e) { hundido = false; base.OnKeyUp(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { hundido = false; base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Tinta.De(Maqueta.Suelo));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var todo = new RectangleF(0, 0, Width, Height);
        float radio = (float)(3 * S), fino = (float)Math.Max(1, Math.Round(S));
        using GraphicsPath forma = Pincel.Redondo(todo, radio);
        double y;
        int letra;
        if (fuerte)
        {
            // Apretado, el canto de abajo se esconde y el texto baja con el.
            float luz = (float)Math.Round((hundido ? 1.5 : 3) * S), canto = Height - (float)Math.Round((hundido ? 1.5 : 4) * S);
            using Region antes = g.Clip;
            // Las tres franjas son la misma forma: recortar por ella dejaria las esquinas en escalera.
            void Franja(int color, float desde, float hasta)
            {
                g.SetClip(new RectangleF(0, desde, Width, hasta - desde));
                using var b = new SolidBrush(Tinta.De(color));
                g.FillPath(b, forma);
            }
            Franja(0xFFDF9A, 0, luz);
            Franja(encima && !hundido ? 0xFFC65C : 0xF2B544, luz, canto);
            Franja(0xB27A1C, canto, Height);
            g.Clip = antes;
            letra = 0x1B1408;
            y = Height / 2.0 + (hundido ? 2 : 1) * S - .5;
        }
        else
        {
            using (var b = new SolidBrush(Tinta.De(encima ? 0x9DBDB4 : Maqueta.Borde))) { g.FillPath(b, forma); }
            using GraphicsPath dentro = Pincel.Redondo(RectangleF.Inflate(todo, -fino, -fino), radio - fino);
            using (var b = new SolidBrush(Tinta.De(hundido ? 0x0F221E : encima ? 0x1E4038 : 0x142C27))) { g.FillPath(b, dentro); }
            letra = Maqueta.Crema;
            y = Height / 2.0 + (hundido ? S : 0);
        }
        if (Focused && ShowFocusCues)
        {
            float lejos = (float)((fuerte ? 7 : 4) * S), grueso = (float)(2 * S);
            using var p = new Pen(Tinta.De(letra), grueso);
            using GraphicsPath aro = Pincel.Redondo(RectangleF.Inflate(todo, -lejos, -lejos), (float)(2 * S));
            g.DrawPath(p, aro);
        }
        (Letra con, double px, double aire) = fuerte ? (Letra.Titulo, 31 * S, .03) : (Letra.Texto, 15 * S, 0.0);
        con.Escribir(g, Text, px, letra, (Width - con.Ancho(Text, px, aire)) / 2, y - px / 2 + con.Apoyo(px, px), aire);
    }
}

/// <summary>
/// La casilla de la carpeta. Mientras se escribe es la de Windows tal cual; el resto del tiempo se pinta aqui, porque la suya ni corta por
/// el medio ni ensena lo que pide con un color que se lea.
/// </summary>
internal sealed class Casilla : Control
{
    private sealed class Linea : TextBox
    {
        public double S = 1;
        public string Pide = "";
        /// <summary>En pruebas, lo que se pega en vez de lo que haya en el portapapeles.</summary>
        public string? PegaDeMentira;
        public event Action? Pegado;

        public Linea()
        {
            BorderStyle = BorderStyle.None;
            AutoSize = false;
            MaxLength = 1024;
            BackColor = Tinta.De(Maqueta.Hundido);
            ForeColor = Tinta.De(Maqueta.Escrito);
            AccessibleName = "Carpeta del juego";
            Vestir();
        }

        private bool Escribiendo => Focused && TextLength > 0;

        private void Vestir()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, !Escribiendo);
            Invalidate();
        }

        public void PonerLetra()
        {
            if (IsHandleCreated) { Nativo.SendMessage(Handle, 0x30, Letra.Texto.Fuente((int)Math.Round(15 * S)), new IntPtr(1)); }
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); PonerLetra(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Vestir(); Parent?.Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Vestir(); Parent?.Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { Vestir(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            double px = 15 * S;
            string t = TextLength > 0 ? Letra.Texto.Cortar(Text, px, Width) : Pide;
            Letra.Texto.Escribir(e.Graphics, t, px, TextLength > 0 ? Maqueta.Escrito : 0x9DBDB4, 0, Letra.Texto.Apoyo(px, Height));
        }

        protected override void WndProc(ref Message m)
        {
            const int Pegar = 0x302;
            if (m.Msg != Pegar)
            {
                base.WndProc(ref m);
                return;
            }
            // Lo que se pega es una carpeta entera: en medio de la que ya habia no valdria ninguna de las dos.
            SelectAll();
            if (PegaDeMentira is null) { base.WndProc(ref m); }
            else { SelectedText = PegaDeMentira; }
            Pegado?.Invoke();
        }
    }

    private readonly Linea linea = new();
    private bool mal, poniendo;

    public Casilla()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Visible = false;
        Cursor = Cursors.IBeam;
        AccessibleRole = AccessibleRole.Grouping;
        Controls.Add(linea);
        linea.TextChanged += (_, _) => { if (!poniendo) { Cambiado?.Invoke(); } };
        linea.Pegado += () => Pegado?.Invoke();
        linea.LostFocus += (_, _) => Dejado?.Invoke();
    }

    /// <summary>Cambiado y Pegado, solo por la persona.</summary>
    public event Action? Cambiado, Pegado, Dejado;

    public string Texto
    {
        get => linea.Text;
        set
        {
            if (linea.Text == value) { return; }
            poniendo = true;
            linea.Text = value;
            linea.SelectionStart = value.Length;
            poniendo = false;
        }
    }

    public bool Editando => linea.Focused;

    public void Vestir(double s, string pide, bool esMala)
    {
        if (linea.S != s)
        {
            linea.S = s;
            linea.PonerLetra();
        }
        linea.Pide = pide;
        mal = esMala;
        int lado = (int)Math.Round(13 * s), alto = (int)Math.Round(20 * s);
        linea.SetBounds(lado, (Height - alto) / 2, Math.Max(1, Width - 2 * lado), alto);
        linea.AccessibleDescription = esMala ? "En esa carpeta no está Barotrauma." : pide;
        Invalidate(true);
    }

    public void Enfocar() => linea.Focus();
    public void Pegar(string? deMentira = null)
    {
        linea.PegaDeMentira = deMentira;
        linea.Paste();
    }

    protected override void OnMouseDown(MouseEventArgs e) { linea.Focus(); base.OnMouseDown(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Tinta.De(Maqueta.Suelo));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        double s = linea.S;
        float borde = (float)Math.Max(1, Math.Round((mal || linea.Focused ? 2 : 1) * s));
        var todo = new RectangleF(0, 0, Width, Height);
        using GraphicsPath fuera = Pincel.Redondo(todo, 3 * s), dentro = Pincel.Redondo(RectangleF.Inflate(todo, -borde, -borde), 3 * s - borde);
        using var orilla = new SolidBrush(Tinta.De(mal ? Maqueta.Rojo : linea.Focused ? Maqueta.Crema : Maqueta.Borde));
        using var fondo = new SolidBrush(linea.BackColor);
        g.FillPath(orilla, fuera);
        g.FillPath(fondo, dentro);
    }
}

/// <summary>Los detalles de un fallo: solo se leen. Se puede llegar con Tab y bajar con las flechas o la rueda.</summary>
internal sealed class Detalles : Control
{
    private double s = 1;
    private List<string> renglones = new();
    private int primero;

    public Detalles()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque | ControlStyles.Selectable, true);
        TabStop = true;
        Visible = false;
        AccessibleRole = AccessibleRole.Text;
        AccessibleName = "Detalles";
    }

    private double Alto => 14 * s * 1.45;
    private int Caben => Math.Max(1, (int)((Height - 20 * s) / Alto + .3));
    /// <summary>Los renglones que no se ven de entrada.</summary>
    public int Sobran => Math.Max(0, renglones.Count - Caben);

    public void Poner(string texto, double escala)
    {
        if (Text != texto) { primero = 0; }
        Text = texto;
        AccessibleDescription = texto;
        s = escala;
        renglones = Repartir(texto, 14 * s, Width - 36 * s);
        Bajar(0);
    }

    /// <summary>En renglones de ese ancho. Una ruta se parte por sus barras, no por los espacios de los nombres.</summary>
    public static List<string> Repartir(string texto, double px, double ancho)
    {
        var renglones = new List<string>();
        foreach (string r in texto.Replace("\r", "").Split('\n').SelectMany(l => l.IndexOf('\\') > 0 && l.IndexOf('\\') < (l + " ").IndexOf(' ') ? new List<string> { l } : Letra.Texto.Partir(l, px, ancho)))
        {
            string queda = r;
            while (Letra.Texto.Ancho(queda, px) > ancho)
            {
                string toda = queda;
                int n = Math.Max(1, Letra.Mayor(queda.Length - 1, k => Letra.Texto.Ancho(toda.Substring(0, k), px) <= ancho));
                int barra = queda.LastIndexOf('\\', n - 1);
                if (barra > n / 3) { n = barra + 1; }
                renglones.Add(queda.Substring(0, n));
                queda = queda.Substring(n);
            }
            renglones.Add(queda);
        }
        return renglones;
    }

    private void Bajar(int cuantos)
    {
        primero = Math.Max(0, Math.Min(Sobran, primero + cuantos));
        Invalidate();
    }

    protected override bool IsInputKey(Keys k) => k is Keys.Up or Keys.Down or Keys.PageUp or Keys.PageDown || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        Bajar(e.KeyCode switch { Keys.Up => -1, Keys.Down => 1, Keys.PageUp => -Caben, Keys.PageDown => Caben, Keys.Home => -primero, Keys.End => Sobran, _ => 0 });
        base.OnKeyDown(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) { Bajar(-Math.Sign(e.Delta)); base.OnMouseWheel(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        bool foco = Focused && ShowFocusCues;
        int borde = (int)Math.Max(1, Math.Round((foco ? 2 : 1) * s));
        e.Graphics.Clear(Tinta.De(foco ? Maqueta.Crema : Maqueta.Borde));
        using (var b = new SolidBrush(Tinta.De(Maqueta.Hundido))) { e.Graphics.FillRectangle(b, borde, borde, Width - 2 * borde, Height - 2 * borde); }
        double px = 14 * s, y = 11 * s;
        for (int i = primero; i < Math.Min(renglones.Count, primero + Caben); i++, y += Alto) { Letra.Texto.Escribir(e.Graphics, renglones[i], px, Maqueta.Escrito, 13 * s, y + Letra.Texto.Apoyo(px, Alto)); }
        if (Sobran == 0) { return; }
        float carril = Height - 2 * borde, largo = carril * Caben / renglones.Count;
        using var tirador = new SolidBrush(Tinta.De(Maqueta.Borde));
        e.Graphics.FillRectangle(tirador, Width - borde - (float)(6 * s), borde + (carril - largo) * primero / Sobran, (float)(6 * s), largo);
    }
}

/// <summary>
/// Lo que esta pintado, para un lector de pantalla: ocupa su sitio, pero tiene la region vacia y no se ve ni recibe clics.
/// </summary>
internal sealed class Rotulo : Control
{
    public Rotulo(AccessibleRole papel)
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        AccessibleRole = papel;
        Region = new Region(new Rectangle(-9, -9, 1, 1));
    }

    public void Decir(string texto, Rectangle donde)
    {
        Bounds = donde;
        if (AccessibleName == texto) { return; }
        AccessibleName = texto;
        AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
    }

    protected override void WndProc(ref Message m)
    {
        // WM_PRINT: las capturas no miran la region.
        if (m.Msg != 0x317) { base.WndProc(ref m); }
    }
}

/// <summary>El selector de carpetas de Windows; el de WinForms en .NET Framework es el arbol de Windows XP.</summary>
internal static class Carpetas
{
    /// <summary>Null si se cancelo.</summary>
    public static string? Elegir(IntPtr ventana, string desde)
    {
        var dialogo = (IFileOpenDialog)new FileOpenDialog();
        try
        {
            dialogo.GetOptions(out uint opciones);
            // PICKFOLDERS, FORCEFILESYSTEM y PATHMUSTEXIST.
            dialogo.SetOptions(opciones | 0x20 | 0x40 | 0x800);
            dialogo.SetTitle("Elige la carpeta de Barotrauma");
            dialogo.SetOkButtonLabel("Elegir esta carpeta");
            Guid tipo = typeof(IShellItem).GUID;
            if (desde.Length > 0 && !DeRed(desde) && SHCreateItemFromParsingName(desde, IntPtr.Zero, ref tipo, out IShellItem? sitio) == 0 && sitio is not null) { dialogo.SetFolder(sitio); }
            if (dialogo.Show(ventana) != 0) { return null; }
            dialogo.GetResult(out IShellItem elegida);
            elegida.GetDisplayName(0x80058000, out string ruta);
            return ruta;
        }
        finally { Marshal.FinalReleaseComObject(dialogo); }
    }

    /// <summary>Si esa red no contesta, preguntar por la carpeta congela la ventana 40 segundos. Esto no la toca: solo mira la letra.</summary>
    internal static bool DeRed(string ruta) => ruta.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(ruta)).DriveType == DriveType.Network;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string ruta, IntPtr nada, ref Guid tipo, out IShellItem? sitio);

    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    private class FileOpenDialog { }

    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d);
        void GetParent(out IShellItem padre);
        void GetDisplayName(uint forma, [MarshalAs(UnmanagedType.LPWStr)] out string nombre);
        void GetAttributes(uint cuales, out uint puestos);
        void Compare(IShellItem otro, uint como, out int orden);
    }

    // El orden de los metodos es el de Windows; los que no se usan solo guardan el sitio.
    [ComImport, Guid("D57C7288-D4AD-4768-BE02-9D969532D960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOpenDialog
    {
        [PreserveSig] int Show(IntPtr ventana);
        void SetFileTypes(uint cuantos, IntPtr tipos);
        void SetFileTypeIndex(uint cual);
        void GetFileTypeIndex(out uint cual);
        void Advise(IntPtr quien, out uint galleta);
        void Unadvise(uint galleta);
        void SetOptions(uint opciones);
        void GetOptions(out uint opciones);
        void SetDefaultFolder(IShellItem sitio);
        void SetFolder(IShellItem sitio);
        void GetFolder(out IShellItem sitio);
        void GetCurrentSelection(out IShellItem sitio);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string nombre);
        void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string nombre);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string titulo);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string texto);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string texto);
        void GetResult(out IShellItem elegida);
    }
}
