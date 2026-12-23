using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.Automation;

namespace BaroLan.Instalador;

/// <summary>
/// «La esclusa». La escena y los textos son un solo dibujo; los botones y la casilla son controles de Windows encima. Que se ensena lo dice
/// Vistas y que pasa al pulsar, Guion: aqui solo se coloca, se pinta y se mueve.
/// </summary>
internal sealed class Ventana : Form
{
    /// <summary>
    /// Tras pulsar uno, o si cambia lo que hacen, los botones no responden. «Desinstalar» y su confirmacion estan en el mismo sitio, y «Ver
    /// detalles» y «Copiar»: sin esto, un doble clic lo quitaba o borraba lo que la persona tuviera copiado.
    /// </summary>
    private const int SinResponder = 500;

    private readonly Guion guion = new();
    private readonly Movimiento movimiento = new();
    private readonly Boton principal = new(fuerte: true), cambiar = new(fuerte: false) { Text = "Cambiar", Orden = Orden.Elegir, AccessibleName = "Cambiar la carpeta del juego" };
    private readonly Boton[] discretos = { new(fuerte: false), new(fuerte: false) };
    private readonly Casilla casilla = new();
    private readonly Detalles detalles = new();
    private readonly Rotulo leido = new(AccessibleRole.StaticText), dibujo = new(AccessibleRole.Graphic);
    private readonly Timer fotograma = new() { Interval = 15 }, latido = new() { Interval = 1500 }, escrito = new();
    private readonly bool discreta;
    private readonly double? escalaFija;

    private readonly IntPtr[] iconos = new IntPtr[2];
    private double ppp = 1, escala = 1;
    private Size borde;
    /// <summary>Maximizada o minimizada cambio la escala: el tamano que le toca al volver, en medidas del diseno.</summary>
    private Size? alVolver;
    private Medidas medidas = new(new Size(900, 660), 1);
    private Escena? escena;
    private Maqueta? maqueta;
    private Lienzo? cuadro;
    private Valores valores;
    private int marcas, bloqueadaHasta;
    private bool colocando, pegada;
    private Situacion? vista;

    /// <param name="discreta">Para las pruebas: fuera de la pantalla, sin tomar el foco y sin salir en la barra de tareas.</param>
    /// <param name="escalaFija">Para las pruebas: la escala de Windows que se imita.</param>
    public Ventana(bool discreta = false, double? escalaFija = null)
    {
        this.discreta = discreta;
        this.escalaFija = escalaFija;
        Text = "Barotrauma LAN";
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = !discreta;
        BackColor = Tinta.De(Maqueta.Suelo);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque, true);
        // Aqui dentro nacera, y con la escala de esa pantalla.
        Rectangle pantalla = Screen.FromPoint(Cursor.Position).WorkingArea;
        Bounds = new Rectangle(pantalla.X + pantalla.Width / 4, pantalla.Y + pantalla.Height / 4, 400, 300);

        Control[] orden = { leido, dibujo, detalles, casilla, cambiar, discretos[0], discretos[1], principal };
        for (int i = 0; i < orden.Length; i++) { orden[i].TabIndex = i; }
        Controls.AddRange(orden);
        AcceptButton = principal;
        foreach (Boton b in new[] { principal, cambiar, discretos[0], discretos[1] })
        {
            b.Click += (s, _) =>
            {
                if (Environment.TickCount - bloqueadaHasta < 0) { return; }
                Bloquear();
                guion.Pulsar(((Boton)s!).Orden);
            };
        }

        guion.Cambio += Ensenar;
        guion.Cierra += Close;
        guion.Elegir = () => Carpetas.Elegir(Handle, guion.M.S.Estado is Estado.SinCarpeta or Estado.NoEsElJuego ? "" : guion.M.S.Carpeta);
        guion.Copiar = Copiar;
        casilla.Pegado += () => { pegada = true; Escribiendo(120); };
        casilla.Cambiado += () => { pegada = false; Escribiendo(600); };
        casilla.Dejado += Dejada;
        escrito.Tick += (_, _) =>
        {
            escrito.Stop();
            guion.Escribir(casilla.Texto, seguro: pegada);
        };
        fotograma.Tick += (_, _) => Avanzar();
        latido.Tick += (_, _) => guion.Latido();
        movimiento.Apagado = !Nativo.Animaciones();
    }

    public Guion Guion => guion;
    public Movimiento Movimiento => movimiento;
    public Maqueta? Maqueta => maqueta;
    public Valores Valores => valores;
    public bool Moviendose => fotograma.Enabled;

    public void Empezar(string? carpeta) => guion.Empezar(carpeta);

    /// <summary>En pruebas: el mensaje de pegar que manda Windows, sin tocar el portapapeles.</summary>
    public void Pegar(string ruta) => casilla.Pegar(ruta);

    // ---- Nacer, tamano y escala ----

    protected override bool ShowWithoutActivation => discreta;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams p = base.CreateParams;
            // WS_EX_NOACTIVATE
            if (discreta) { p.ExStyle |= 0x08000000; }
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Nativo.Tenir(Handle, Maqueta.Suelo, Maqueta.Crema);
        ppp = escalaFija ?? Nativo.Escala(Handle);
        Nativo.PonerIcono(Handle, ppp, iconos);
        Medir(new Size(900, 660), centrada: true);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        latido.Start();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        guion.Latido(aFondo: true);
    }

    /// <summary>Los limites de esta pantalla y, dentro de ellos, el tamano pedido (en medidas del diseno).</summary>
    private void Medir(Size pedido, bool centrada)
    {
        borde = Nativo.Borde(Handle);
        // En las pruebas, una pantalla en la que solo cabe lo pedido.
        Rectangle sitio = discreta ? new Rectangle(new Point(-20000, -20000), new Size((int)Math.Round(pedido.Width * ppp), (int)Math.Round(pedido.Height * ppp)) + borde) : Screen.FromHandle(Handle).WorkingArea;
        int libreX = sitio.Width - borde.Width, libreY = sitio.Height - borde.Height;
        Escalar(libreX, libreY);
        int minimo = (int)Math.Max(Medidas.AltoBajo * escala, Math.Min(Medidas.AltoMinimo * escala, libreY));
        var cliente = new Size((int)Math.Min(libreX, Math.Round(pedido.Width * escala)), (int)Math.Min(libreY, Math.Round(pedido.Height * escala)));
        colocando = true;
        MinimumSize = Size.Empty;
        Size toda = cliente + borde;
        Point donde = centrada ? new Point(sitio.X + (sitio.Width - toda.Width) / 2, sitio.Y + (sitio.Height - toda.Height) / 2) : new Point(Entre(Left, sitio.X, sitio.Right - toda.Width), Entre(Top, sitio.Y, sitio.Bottom - toda.Height));
        Bounds = new Rectangle(donde, toda);
        MinimumSize = new Size((int)(Medidas.AnchoMinimo * escala) + borde.Width, minimo + borde.Height);
        colocando = false;
        Rehacer();
    }

    /// <summary>Si ni al minimo cabe, se encoge todo antes que dejar el boton debajo de la barra de tareas.</summary>
    private void Escalar(int libreX, int libreY) => escala = Math.Min(ppp, Math.Min(libreX / (double)Medidas.AnchoMinimo, libreY / (double)Medidas.AltoBajo));

    private static int Entre(int v, int min, int max) => Math.Max(min, Math.Min(v, max));

    /// <summary>En pruebas: la ventana a un tamano exacto, en medidas del diseno.</summary>
    public void Tamano(int ancho, int alto) => Medir(new Size(ancho, alto), centrada: true);

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        bool espera = WindowState == FormWindowState.Minimized || WindowState == FormWindowState.Normal && alVolver is not null;
        if (!colocando && !espera && IsHandleCreated && ClientSize.Height > 0) { Rehacer(); }
    }

    /// <summary>La misma ventana en la otra pantalla: igual de grande a la vista.</summary>
    private void CambiarEscala(double nueva, Rectangle sitio)
    {
        bool suelta = WindowState == FormWindowState.Normal;
        Size cliente = suelta ? ClientSize : RestoreBounds.Size - borde;
        Size pedido = alVolver ?? new Size((int)Math.Round(cliente.Width / escala), (int)Math.Round(cliente.Height / escala));
        ppp = nueva;
        Nativo.PonerIcono(Handle, ppp, iconos);
        colocando = true;
        if (suelta)
        {
            MinimumSize = Size.Empty;
            Bounds = sitio;
        }
        else if (WindowState == FormWindowState.Maximized) { Nativo.Mover(Handle, sitio); }
        colocando = false;
        if (suelta)
        {
            Medir(pedido, centrada: false);
            return;
        }
        alVolver = pedido;
        Size libre = Screen.FromHandle(Handle).WorkingArea.Size - Nativo.Borde(Handle);
        Escalar(libre.Width, libre.Height);
        if (WindowState == FormWindowState.Maximized) { Rehacer(); }
    }

    protected override void WndProc(ref Message m)
    {
        const int CambioEscala = 0x02E0, CambioAjustes = 0x001A, CambioSitio = 0x0047;
        if (m.Msg == CambioEscala && escalaFija is null)
        {
            Nativo.Caja r = Marshal.PtrToStructure<Nativo.Caja>(m.LParam);
            CambiarEscala((m.WParam.ToInt64() & 0xFFFF) / 96.0, Rectangle.FromLTRB(r.Izquierda, r.Arriba, r.Derecha, r.Abajo));
            m.Result = IntPtr.Zero;
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == CambioAjustes) { movimiento.Apagado = !Nativo.Animaciones(); }
        // Aqui y no antes: WinForms acaba de devolverle el tamano de siempre, que es el de la otra escala.
        if (m.Msg == CambioSitio && alVolver is Size pedido && WindowState == FormWindowState.Normal)
        {
            alVolver = null;
            Medir(pedido, centrada: false);
        }
    }

    // ---- Ensenar un estado ----

    private void Rehacer()
    {
        medidas = new Medidas(ClientSize, escala);
        escena?.Dispose();
        cuadro?.Dispose();
        cuadro = new Lienzo(ClientRectangle);
        marcas = guion.M.Marcas;
        escena = new Escena(medidas, marcas);
        Colocar(maqueta?.Vista ?? Vistas.De(guion.M));
        Todo();
    }

    public void Ensenar()
    {
        // Cerrada, aun puede llegar lo ultimo que se estaba mirando.
        if (escena is null || IsDisposed) { return; }
        Vista v = Vistas.De(guion.M), antes = maqueta?.Vista ?? new Vista();
        bool nueva = v.Titulo != antes.Titulo || v.Principal?.Texto != antes.Principal?.Texto;
        if (nueva || v.Discretos.Zip(antes.Discretos, (a, b) => a.Orden != b.Orden).Any(otra => otra)) { Bloquear(); }
        if (guion.M.Marcas != marcas)
        {
            marcas = guion.M.Marcas;
            escena.Dispose();
            escena = new Escena(medidas, marcas);
        }
        movimiento.Ir(v);
        Colocar(v);
        bool sigue = Sigue;
        Todo();
        fotograma.Enabled = sigue;
        if (nueva && Visible) { Anunciar(maqueta!.Leido); }
    }

    private void Bloquear() => bloqueadaHasta = Environment.TickCount + SinResponder;

    /// <summary>Se pregunta siempre antes de leer los valores: al reves, un tiron del equipo dejaba la escena parada sin pintar el final.</summary>
    private bool Sigue => !movimiento.Quieto || movimiento.Barre;

    /// <summary>Textos y controles de la vista. Los que no cambian no se tocan: moverlos o repintarlos parpadea.</summary>
    private void Colocar(Vista v)
    {
        maqueta?.Dispose();
        maqueta = new Maqueta(v, medidas);
        leido.Decir(maqueta.Leido, maqueta.Cuerpo);
        dibujo.Decir(v.Dibujo, medidas.Caja(medidas.Cx0, medidas.Techo, medidas.Cx1 - medidas.Cx0, medidas.Suelo - medidas.Techo));

        Situacion s = guion.M.S;
        // Lo que se esta escribiendo es suyo; lo pegado ya esta comprobado y se ensena corregido.
        if (!casilla.Editando || pegada && !ReferenceEquals(s, vista)) { casilla.Texto = guion.M.Revisando ?? s.Carpeta; }
        if (!ReferenceEquals(s, vista)) { pegada = false; }
        vista = s;
        string? texto = v.Cuerpo.FirstOrDefault(b => b.Clase == Clase.Detalles)?.Textos[0];
        var ponen = new List<Control>();
        void Boton(Boton b, Accion? a, Rectangle donde)
        {
            if (a is null) { return; }
            ponen.Add(b);
            b.Orden = a.Orden;
            Encajar(b, donde);
            if (b.S == medidas.S && b.Text == a.Texto) { return; }
            b.S = medidas.S;
            b.Text = a.Texto;
            b.Invalidate();
        }
        Boton(principal, v.Principal, maqueta.Grande);
        for (int i = 0; i < discretos.Length; i++) { Boton(discretos[i], v.Discretos.ElementAtOrDefault(i), i < v.Discretos.Length ? maqueta.Discretos[i] : default); }
        Boton(cambiar, v.SinCarpeta || v.SinCambiar ? null : new Accion(cambiar.Text, Orden.Elegir), maqueta.Cambiar);
        if (!v.SinCarpeta)
        {
            ponen.Add(casilla);
            Encajar(casilla, maqueta.Casilla);
            casilla.Vestir(medidas.S, v.Pide, v.CarpetaMal);
        }
        if (texto is not null)
        {
            ponen.Add(detalles);
            Encajar(detalles, maqueta.Detalles);
            detalles.Poner(texto, medidas.S);
        }

        foreach (Control c in ponen) { c.Visible = true; }
        // El foco se lleva a su sitio antes de esconder a quien lo tenga: si no, Windows elige el siguiente.
        if (!discreta && !(casilla.Editando && ponen.Contains(casilla)) && (ActiveControl is null || !ponen.Contains(ActiveControl) || ActiveControl is Boton { Orden: Orden.Desinstalar })) { ActiveControl = v.Principal is null ? null : principal; }
        foreach (Control c in new Control[] { principal, discretos[0], discretos[1], cambiar, casilla, detalles }) { if (!ponen.Contains(c)) { c.Visible = false; } }
    }

    private static void Encajar(Control c, Rectangle donde)
    {
        if (c.Bounds != donde) { c.Bounds = donde; }
    }

    private void Anunciar(string texto)
        => leido.AccessibilityObject.RaiseAutomationNotification(AutomationNotificationKind.ActionCompleted, AutomationNotificationProcessing.MostRecent, texto);

    // ---- Pintar ----

    public void Avanzar()
    {
        bool sigue = Sigue;
        Valores ahora = movimiento.Ahora;
        Rectangle zona = escena!.Cambia(valores, ahora);
        valores = ahora;
        if (!zona.IsEmpty)
        {
            Componer(zona);
            Invalidate(zona);
            Update();
        }
        fotograma.Enabled = sigue;
    }

    private void Todo()
    {
        valores = movimiento.Ahora;
        Componer(ClientRectangle);
        Invalidate();
    }

    public void Componer(Rectangle zona)
    {
        escena!.Componer(cuadro!, valores, zona);
        maqueta!.Sobre(cuadro!, zona);
    }

    protected override void OnPaint(PaintEventArgs e) => Volcar(e.Graphics, e.ClipRectangle);

    public void Volcar(Graphics g, Rectangle? zona = null)
    {
        if (cuadro is null) { return; }
        IntPtr dc = g.GetHdc();
        cuadro.Copiar(dc, zona ?? ClientRectangle);
        g.ReleaseHdc(dc);
    }

    // ---- La carpeta y el teclado ----

    private void Escribiendo(int espera)
    {
        escrito.Stop();
        escrito.Interval = espera;
        escrito.Start();
    }

    /// <summary>Al salir de la casilla o pulsar Intro ya no esta a medias.</summary>
    private void Dejada()
    {
        escrito.Stop();
        if (casilla.Texto.Trim() == guion.M.S.Carpeta || casilla.Texto == guion.M.Revisando || guion.Ocupado) { return; }
        guion.Escribir(casilla.Texto, seguro: true);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys tecla)
    {
        if (tecla == Keys.Enter && (casilla.Editando || detalles.Focused))
        {
            if (casilla.Editando) { Dejada(); }
            return true;
        }
        if (tecla == Keys.Escape)
        {
            if (casilla.Editando && casilla.Texto != guion.M.S.Carpeta)
            {
                casilla.Texto = guion.M.S.Carpeta;
                escrito.Stop();
                if (guion.DejarDeMirar()) { Ensenar(); }
            }
            // Mientras cambia el juego, solo la X: cerraria la ventana al acabar, sin que se viera «Listo para jugar».
            else if (!guion.Escribiendo && !guion.Volver()) { Close(); }
            return true;
        }
        // En «¿Donde esta?» lo que se pide es pegar: vale sin pulsar antes la casilla.
        if (tecla is (Keys.Control | Keys.V) or (Keys.Shift | Keys.Insert) && casilla.Visible && !casilla.Editando)
        {
            casilla.Enfocar();
            casilla.Pegar();
            return true;
        }
        return base.ProcessCmdKey(ref msg, tecla);
    }

    private static bool Copiar(string texto)
    {
        // Otro programa puede tener el portapapeles cogido un momento.
        try { Clipboard.SetDataObject(texto, true, 5, 60); }
        catch (ExternalException) { return false; }
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (!guion.PuedeCerrar()) { e.Cancel = true; }
    }

    protected override void Dispose(bool todo)
    {
        if (todo)
        {
            foreach (Timer t in new[] { fotograma, latido, escrito }) { t.Dispose(); }
            escena?.Dispose();
            maqueta?.Dispose();
            cuadro?.Dispose();
        }
        base.Dispose(todo);
        Nativo.SoltarIconos(iconos);
    }
}

/// <summary>Lo que solo sabe Windows.</summary>
internal static class Nativo
{
    [StructLayout(LayoutKind.Sequential)]
    public struct Caja { public int Izquierda, Arriba, Derecha, Abajo; }

    /// <summary>1 es el 100 %. Antes de Windows 10 1607 no hay escala por pantalla.</summary>
    public static double Escala(IntPtr ventana)
    {
        try { return Math.Max(96, GetDpiForWindow(ventana)) / 96.0; }
        catch (EntryPointNotFoundException)
        {
            using Graphics g = Graphics.FromHwnd(ventana);
            return g.DpiX / 96;
        }
    }

    /// <summary>Lo que ocupan la barra de titulo y los bordes en su pantalla.</summary>
    public static Size Borde(IntPtr ventana)
    {
        var r = new Caja();
        int estilo = GetWindowLongW(ventana, -16), extra = GetWindowLongW(ventana, -20);
        try { AdjustWindowRectExForDpi(ref r, estilo, false, extra, (int)Math.Round(Escala(ventana) * 96)); }
        catch (EntryPointNotFoundException) { AdjustWindowRectEx(ref r, estilo, false, extra); }
        return new Size(r.Derecha - r.Izquierda, r.Abajo - r.Arriba);
    }

    /// <summary>La barra de titulo del color de la ventana. En Windows 10 solo se puede pedir oscura; donde no exista, no pasa nada.</summary>
    public static void Tenir(IntPtr ventana, int fondo, int letra)
    {
        static int Bgr(int c) => (c & 0xFF) << 16 | c & 0xFF00 | c >> 16 & 0xFF;
        foreach ((int que, int valor) in new[] { (19, 1), (20, 1), (35, Bgr(fondo)), (36, Bgr(letra)) })
        {
            int v = valor;
            DwmSetWindowAttribute(ventana, que, ref v, 4);
        }
    }

    /// <summary>El icono del exe al tamano exacto de esta pantalla: escalado por Windows sale borroso. «Puestos» son los de antes y pasan a ser estos.</summary>
    public static void PonerIcono(IntPtr ventana, double escala, IntPtr[] puestos)
    {
        IntPtr exe = GetModuleHandleW(null);
        var antes = (IntPtr[])puestos.Clone();
        foreach ((int cual, int lado) in new[] { (0, 16), (1, 32) })
        {
            int px = (int)Math.Round(lado * escala);
            // 32512 es el numero que da el compilador a ApplicationIcon.
            puestos[cual] = LoadImageW(exe, new IntPtr(32512), 1, px, px, 0);
            if (puestos[cual] != IntPtr.Zero) { SendMessage(ventana, 0x80, new IntPtr(cual), puestos[cual]); }
        }
        SoltarIconos(antes);
    }

    public static void SoltarIconos(IntPtr[] iconos)
    {
        foreach (IntPtr i in iconos) { DestroyIcon(i); }
        Array.Clear(iconos, 0, iconos.Length);
    }

    /// <summary>A donde diga Windows, sin que WinForms lo tome por el tamano al que volver.</summary>
    public static void Mover(IntPtr ventana, Rectangle r) => SetWindowPos(ventana, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14);

    /// <summary>Configuracion > Accesibilidad > Efectos de animacion.</summary>
    public static bool Animaciones() => !SystemParametersInfoW(0x1042, 0, out bool si, 0) || si;

    [DllImport("user32.dll")]
    public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")]
    private static extern int GetDpiForWindow(IntPtr h);
    [DllImport("user32.dll")]
    private static extern int GetWindowLongW(IntPtr h, int cual);
    [DllImport("user32.dll")]
    private static extern bool AdjustWindowRectExForDpi(ref Caja r, int estilo, bool menu, int extra, int ppp);
    [DllImport("user32.dll")]
    private static extern bool AdjustWindowRectEx(ref Caja r, int estilo, bool menu, int extra);
    [DllImport("user32.dll")]
    private static extern bool SystemParametersInfoW(int que, int n, out bool valor, int como);
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icono);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr h, IntPtr tras, int x, int y, int ancho, int alto, uint como);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr modulo, IntPtr nombre, int tipo, int ancho, int alto, int como);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? nombre);
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr h, int que, ref int valor, int largo);
}
