using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Steam;
using Microsoft.Xna.Framework;

namespace BarotraumaLAN;

/// <summary>
/// La opcion «Partida LAN / VPN» del menu principal: un boton bajo MULTIJUGADOR y su panel, con las piezas y los estilos
/// del propio juego. Izquierda, crear; derecha, unirse. Cada pieza va en su sitio en porcentaje del panel (<see cref="Sitio"/>), como en
/// el dibujo aprobado; lo que no quepa con la letra del jugador se acorta pieza a pieza (<see cref="Cabe"/>).
/// </summary>
internal sealed class Panel : IDisposable
{
    /// <summary>Clave propia en el diccionario de pestanas del menu (las del juego van de 0 a 11).</summary>
    internal const MainMenuScreen.Tab Pestana = (MainMenuScreen.Tab)1000;

    private readonly Preferencias preferencias;
    private readonly Anfitrion anfitrion;
    private readonly Entrada entrada;

    private MainMenuScreen? menu;
    private GUIButton? botonDelMenu, crear, unirse, actualizar;
    private GUIFrame? marco;
    private GUITextBox? jugador, partida, maximo, contrasena, direccion;
    private GUIListBox? lista, misRedes;
    private GUITextBlock? estado, destino, nombrePropuesto;
    private Buscador? buscador;
    private ulong? elegida;
    private int rondaPintada = -1;
    private long pintadaMs;
    private bool porPintar, porConstruir;
    /// <summary>La direccion la ha escrito o usado el jugador (no es la ultima, puesta de antemano): la lista no se la cambia.</summary>
    private bool direccionSuya;
    /// <summary>El nombre que tenia el juego la ultima vez que se miro: si cambia en otra pantalla, manda ese.</summary>
    private string nombreVisto = "";
    private IReadOnlyList<Red>? redesPintadas;
    private float letra;
    /// <summary>El estado de cada partida cabe en su columna; si no, baja a la segunda linea.</summary>
    private bool conColumnaDeEstado;
    /// <summary>Lo que dice ahora la linea de encima de «Unirse»: solo se rehace si cambia.</summary>
    private (string Frase, string Donde, string Nota)? destinoPintado;

    public Panel(Preferencias preferencias, Anfitrion anfitrion, Entrada entrada)
        => (this.preferencias, this.anfitrion, this.entrada) = (preferencias, anfitrion, entrada);

    private bool Visible => menu is not null && Screen.Selected == menu && menu.selectedTab == Pestana && GameMain.Client is null;

    /// <summary>Una vez por fotograma, en el hilo del juego.</summary>
    public void Actualizar()
    {
        if (GameMain.MainMenuScreen is not { } actual) { return; }
        if (!ReferenceEquals(actual, menu)) { Poner(actual); }
        // Cambiar solo el tamano de letra no avisa como la resolucion: se mira aqui.
        if (porConstruir || letra != GameSettings.CurrentConfig.Graphics.TextScale) { Construir(); }

        if (!Visible)
        {
            // Ya dentro de una partida: la direccion escrita pasa a ser «la ultima», y al volver manda lo que haya en la lista.
            if (GameMain.Client is not null && Screen.Selected != menu) { direccionSuya = false; }
            buscador?.Dispose();
            buscador = null;
            return;
        }
        if (buscador is null)
        {
            buscador = new Buscador(preferencias.Direcciones());
            rondaPintada = -1;
            // El nombre tambien se cambia en el explorador de servidores y en la sala.
            if (jugador is not null && NombreDeJugador() is { Length: > 0 } suyo && suyo != nombreVisto) { jugador.Text = nombreVisto = suyo; }
        }
        // Un fallo aqui cierra el juego entero: si faltara una pieza, el panel se queda quieto y ya esta.
        if (partida is not { } nombre || direccion is not { } escrita || lista is not { } filas || crear is not { } botonCrear || unirse is not { } botonUnirse) { return; }
        var (partidas, cambio) = buscador.Recoger();
        int ronda = Math.Min(buscador.Rondas, 1);
        // Como mucho cuatro veces por segundo: si alguien de la red contesta sin parar, el menu no lo nota.
        porPintar |= cambio;
        if (ronda != rondaPintada || (porPintar && Environment.TickCount64 - pintadaMs >= 250))
        {
            (rondaPintada, pintadaMs, porPintar) = (ronda, Environment.TickCount64, false);
            PintarLista(filas, partidas);
        }
        Elegir(filas, escrita, partidas);
        Encontrada? marcada = Elegida(partidas);
        PintarDestino(marcada, escrita.Text);
        if (nombrePropuesto is not null) { nombrePropuesto.Visible = nombre.Text.Length == 0 && !nombre.Selected; }
        if (!ReferenceEquals(redesPintadas, buscador.Redes))
        {
            redesPintadas = buscador.Redes;
            PintarRedes(redesPintadas);
        }

        bool libre = !anfitrion.Creando && !entrada.Buscando;
        botonCrear.Enabled = libre;
        // Un solo boton para las dos maneras de entrar: la fila elegida o, sin fila, la direccion escrita.
        botonUnirse.Enabled = libre && (elegida is null ? !string.IsNullOrWhiteSpace(escrita.Text) : marcada is not null && Compatible(marcada));
        if (botonUnirse.Enabled && elegida is not null && PlayerInput.DoubleClicked() && filas.SelectedComponent is { } fila && GUI.IsMouseOn(fila)) { Unirse(); }
    }

    public void Abrir() => menu?.SelectTab(Pestana);

    /// <summary>
    /// Cambio la resolucion. Se rehace en el fotograma siguiente: cuando el juego avisa, el marco todavia tiene las medidas
    /// viejas y el contenido se colocaria fuera de el.
    /// </summary>
    public void Rehacer() => porConstruir = true;

    // --- Montaje ----------------------------------------------------------------------------------------------------

    private void Poner(MainMenuScreen nuevo)
    {
        Quitar();
        menu = nuevo;
        botonDelMenu = new GUIButton(new RectTransform(Vector2.One, menu.hostServerButton.Parent.RectTransform), T.De("menu"),
            textAlignment: Alignment.Left, style: "MainMenuGUIButton")
        {
            ForceUpperCase = ForceUpperCase.Yes,
            UserData = Pestana,
            ToolTip = T.De("menu.ayuda"),
            OnClicked = (_, _) => { Construir(); Abrir(); return true; }
        };
        // Entre «Explorador de servidores» y «Hospedar servidor», como en el dibujo aprobado.
        botonDelMenu.RectTransform.RepositionChildInHierarchy(menu.hostServerButton.Parent.RectTransform.GetChildIndex(menu.hostServerButton.RectTransform));
        marco = new GUIFrame(new RectTransform(new Vector2(0.6f, 0.76f), menu.Frame.RectTransform, Anchor.CenterRight, Pivot.CenterRight,
            minSize: new Point(600, 430), maxSize: new Point(1500, 1100)) { RelativeOffset = new Vector2(0.05f, 0.0f) }) { Visible = false };
        menu.menuTabs[Pestana] = marco;
        menu.SetMenuTabPositioning();
        Construir();
    }

    /// <summary>Rehace el contenido conservando lo escrito (al abrir el panel y al cambiar la resolucion).</summary>
    public void Construir()
    {
        porConstruir = false;
        letra = GameSettings.CurrentConfig.Graphics.TextScale;
        if (marco is null) { return; }
        SoltarTeclado();
        string jugadorEscrito = jugador?.Text ?? (nombreVisto = NombreDeJugador());
        string partidaEscrita = partida?.Text ?? preferencias.NombrePartida;
        string claveEscrita = contrasena?.Text ?? "";
        string direccionEscrita = direccion?.Text ?? preferencias.UltimaDireccion;
        int maximoEscrito = int.TryParse(maximo?.Text, out int m) ? m : preferencias.Maximo;
        marco.ClearChildren();
        rondaPintada = -1;
        redesPintadas = null;
        destinoPintado = null;

        Texto(3.5f, 2.4f, 36, 10, T.De("titulo"), GUIStyle.LargeFont).ForceUpperCase = ForceUpperCase.Yes;
        Texto(43.8f, 3.6f, 16.7f, 4.4f, T.De("nombre"), GUIStyle.Font, lado: Alignment.CenterRight);
        jugador = Casilla(new GUITextBox(ConBorde(61.5f, 3.6f, 35, 4.4f), jugadorEscrito)
        {
            MaxTextLength = Client.MaxNameLength,
            OverflowClip = true,
            ToolTip = T.De("nombre.ayuda")
        });
        jugador.OnTextChanged += (_, _) => { ProponerNombre(); return true; };
        Texto(61.5f, 8.2f, 35, 3.4f, SiCabe("nombre.nota", "nombre.nota.corta", 35), GUIStyle.SmallFont);

        ColumnaCrear(partidaEscrita, maximoEscrito, claveEscrita);
        ColumnaUnirse(direccionEscrita);
        ProponerNombre();
    }

    private void ColumnaCrear(string nombre, int cuantos, string clave)
    {
        const float x = 5.2f, ancho = 35;
        Bloque(3.5f, 38.5f);
        Texto(x, 14.9f, ancho, 4.4f, T.De("crear.titulo"), GUIStyle.SubHeadingFont);
        Texto(x, 19.1f, ancho, 3.4f, T.De("crear.frase"), GUIStyle.SmallFont, Piezas.Verde);

        Texto(x, 24.4f, ancho, 4.6f, T.De("crear.nombre"), GUIStyle.Font);
        partida = Casilla(new GUITextBox(ConBorde(x, 29, ancho, 4.4f), nombre) { MaxTextLength = NetConfig.ServerNameMaxLength, OverflowClip = true });
        nombrePropuesto = new GUITextBlock(new RectTransform(Vector2.One, partida.RectTransform), "", textColor: new Color(partida.TextColor, 0.75f)) { CanBeFocused = false };

        Texto(x, 35, ancho, 4.6f, TextManager.Get("MaxPlayers"), GUIStyle.Font);
        var numero = new GUIFrame(Sitio(x, 39.6f, ancho, 4.8f), style: null) { CanBeFocused = false };
        BotonDeNumero(numero, Anchor.CenterLeft, "GUIMinusButton", -1);
        float cuadrado = (float)numero.Rect.Height / Math.Max(numero.Rect.Width, 1);
        maximo = Casilla(new GUITextBox(new RectTransform(new Vector2(1.0f - 2 * (cuadrado + 0.04f), 1.0f), numero.RectTransform, Anchor.Center),
            textAlignment: Alignment.Center, createPenIcon: false) { MaxTextLength = 2, Text = Ajustado(cuantos) });
        maximo.OnDeselected += (caja, _) => caja.Text = Ajustado(Cuantos());
        maximo.OnEnterPressed += (caja, _) => { caja.Deselect(); return true; };
        BotonDeNumero(numero, Anchor.CenterRight, "GUIPlusButton", 1);

        Texto(x, 46, ancho, 4.6f, T.De("crear.contrasena"), GUIStyle.Font);
        contrasena = Casilla(new GUITextBox(ConBorde(x, 50.6f, ancho, 4.4f), clave) { OverflowClip = true, Censor = true, MaxTextLength = 64 });

        Texto(x, 57, ancho, 4.4f, T.De("crear.quien"), GUIStyle.Font);
        misRedes = new GUIListBox(ConBorde(x, 61.4f, ancho, 17.6f))
        {
            Padding = new Vector4(10, 2, 10, 2),
            CurrentSelectMode = GUIListBox.SelectMode.None,
            HoverCursor = CursorState.Default
        };
        misRedes.UpdateDimensions();

        Texto(x, 80, ancho, 3.8f, SiCabe("crear.nota", "crear.nota.corta", ancho), GUIStyle.SmallFont, lado: Alignment.Center);
        crear = BotonGrande(x, ancho, "crear.boton", Crear);
    }

    private void ColumnaUnirse(string escrita)
    {
        const float x = 45.5f, ancho = 49.3f;
        Bloque(43.8f, 52.7f);
        Texto(x, 14.9f, 42, 4.4f, T.De("unirse.titulo"), GUIStyle.SubHeadingFont);
        estado = Texto(x, 19.1f, 44, 3.4f, "", GUIStyle.SmallFont, Piezas.Verde);
        actualizar = new GUIButton(Sitio(90.6f, 15.3f, 4.2f, 5.9f), style: "GUIButtonRefresh")
        {
            ToolTip = T.De("unirse.actualizar"),
            OnClicked = (_, _) => { buscador?.Actualizar(); return true; }
        };
        // El dibujo, mas chico que lo que se puede pulsar.
        actualizar.Frame.RectTransform.SetPosition(Anchor.Center);
        actualizar.Frame.RectTransform.RelativeSize = new Vector2(0.68f);

        lista = new GUIListBox(ConBorde(x, 24.4f, ancho, 41.8f))
        {
            Padding = new Vector4(2),
            PlaySoundOnSelect = true,
            OnSelected = (_, dato) =>
            {
                if (dato is not ulong id) { return false; }
                elegida = id;
                // Fila o direccion, nunca las dos: asi se ve a donde lleva «Unirse».
                if (direccion is { Text.Length: > 0 }) { direccion.Text = ""; }
                return true;
            }
        };
        lista.UpdateDimensions();
        conColumnaDeEstado = true;      // se mide con los huecos anchos
        conColumnaDeEstado = lista.Content.Rect.Width - ColumnasFijas() - AnchoDeEstado() >= 12 * GUIStyle.Font.Size
            && AltoDeDosLineas() <= lista.Content.Rect.Height * 0.2f;

        Texto(x, 67.6f, ancho, 4.8f, T.De("unirse.direccion"), GUIStyle.Font);
        direccion = Casilla(new GUITextBox(ConBorde(x, 72.4f, ancho, 4.4f), escrita, createClearButton: true) { OverflowClip = true, MaxTextLength = 400 });
        direccion.OnTextChanged += (_, texto) =>
        {
            direccionSuya = texto.Length > 0;
            if (direccionSuya) { elegida = null; lista?.Deselect(); }
            return true;
        };
        direccion.OnEnterPressed += (_, _) => { Conectar(); return true; };

        destino = Texto(x, 80, ancho, 3.8f, "", GUIStyle.Font, lado: Alignment.Center);
        unirse = BotonGrande(x, ancho, "unirse.boton", Unirse);
    }

    // --- Piezas en su sitio -----------------------------------------------------------------------------------------

    /// <summary>Un sitio del panel, en porcentaje de su ancho y de su alto.</summary>
    private RectTransform Sitio(float x, float y, float ancho, float alto)
        => new(new Vector2(ancho, alto) / 100.0f, marco?.RectTransform) { RelativeOffset = new Vector2(x, y) / 100.0f };

    /// <summary>Igual, para casillas y listas: su dibujo deja unos dos pixeles vacios alrededor y el borde no quedaria a ras de los textos.</summary>
    private RectTransform ConBorde(float x, float y, float ancho, float alto)
    {
        RectTransform sitio = Sitio(x, y, ancho, alto);
        sitio.Resize(new Point(sitio.Rect.Width + 4, sitio.Rect.Height + 4));
        sitio.AbsoluteOffset = new Point(-2, -2);
        return sitio;
    }

    private GUITextBlock Texto(float x, float y, float ancho, float alto, RichString texto, GUIFont letra, Color? color = null, Alignment lado = Alignment.CenterLeft)
    {
        GUITextBlock t = Piezas.Texto(Sitio(x, y, ancho, alto), texto, letra, color ?? Piezas.Crema, lado);
        t.AutoScaleHorizontal = true;       // ultimo recurso, para idiomas o letras que aqui no se han visto
        return t;
    }

    private void Bloque(float x, float ancho) => new GUIFrame(Sitio(x, 13.2f, ancho, 83), style: "InnerFrame") { CanBeFocused = false };

    private GUIButton BotonGrande(float x, float ancho, string texto, Action accion)
    {
        var boton = new GUIButton(Sitio(x, 84.3f, ancho, 10.2f), T.De(texto), style: "GUIButtonLarge") { OnClicked = (_, _) => { accion(); return true; } };
        Piezas.AltoLibre(boton, boton.Frame);
        boton.TextBlock.AutoScaleHorizontal = true;
        return boton;
    }

    private void BotonDeNumero(GUIFrame padre, Anchor lado, string estilo, int paso)
        => new GUIButton(new RectTransform(Vector2.One, padre.RectTransform, lado, scaleBasis: ScaleBasis.BothHeight), style: estilo)
        {
            ClickSound = paso > 0 ? GUISoundType.Increase : GUISoundType.Decrease,
            OnClicked = (_, _) => { if (maximo is not null) { maximo.Text = Ajustado(Cuantos() + paso); } return true; }
        };

    /// <summary>La casilla, al alto de su sitio; el lapiz y la cruz de borrar, del tamano de la letra, y lo escrito sin meterse debajo.</summary>
    private static GUITextBox Casilla(GUITextBox caja)
    {
        Piezas.AltoLibre(caja, caja.Frame);
        float alto = Math.Max(caja.Rect.Height, 1), lado = Math.Min(GUIStyle.Font.Size * 1.1f, alto * 0.7f), derecha = alto * 0.25f;
        foreach (GUIComponent? icono in new GUIComponent?[] { caja.Frame.GetChild<GUIButton>(), caja.icon })
        {
            if (icono is null) { continue; }
            icono.RectTransform.RelativeSize = new Vector2(lado / alto);
            icono.RectTransform.AbsoluteOffset = new Point((int)derecha, 0);
            derecha += lado * 1.5f;
        }
        caja.TextBlock.RectTransform.MaxSize = new Point((int)(caja.Rect.Width - (caja.icon is null ? 0 : derecha)), int.MaxValue);
        return caja;
    }

    private bool Cabe(LocalizedString texto, GUIFont letra, float ancho) => marco is not null && Piezas.Ancho(texto, letra) <= marco.Rect.Width * ancho / 100.0f;

    private LocalizedString SiCabe(string larga, string corta, float ancho) => T.De(Cabe(T.De(larga), GUIStyle.SmallFont, ancho) ? larga : corta);

    private int Cuantos() => int.TryParse(maximo?.Text, out int n) ? n : preferencias.Maximo;

    private static string Ajustado(int n) => Math.Clamp(n, Anfitrion.MinJugadores, Anfitrion.MaxJugadores).ToString();

    // --- Lista de partidas --------------------------------------------------------------------------------------------

    private static float ColumnaDeCandado => GUIStyle.Font.Size * 1.9f;
    // Sin columna para el estado es que falta sitio: los huecos se encogen y lo que sobra se lo lleva el nombre.
    private float Hueco => GUIStyle.Font.Size * (conColumnaDeEstado ? 0.6f : 0.25f);
    private float Orilla => GUIStyle.Font.Size * (conColumnaDeEstado ? 0.9f : 0.6f);
    private float ColumnaDeGente => Math.Max(conColumnaDeEstado ? GUIStyle.Font.Size * 3.4f : 0, Piezas.Ancho("16/16", GUIStyle.SubHeadingFont));
    /// <summary>Lo que ocupan el candado, los que hay dentro y los huecos entre columnas.</summary>
    private float ColumnasFijas() => ColumnaDeCandado + ColumnaDeGente + 3 * Hueco + 2 * Orilla;
    private static float AnchoDeEstado() => new[] { "unirse.sala", "unirse.llena", "unirse.jugando", "unirse.otra" }.Max(e => Piezas.Ancho(T.De(e), GUIStyle.Font));
    private static float AltoDeDosLineas() => Piezas.Alto(GUIStyle.Font) + Piezas.Alto(GUIStyle.SmallFont);

    private void PintarLista(GUIListBox lista, List<Encontrada> partidas)
    {
        if (estado is not null)
        {
            estado.Text = partidas.Count > 0 ? T.De("unirse.cuantas", ("[n]", partidas.Count.ToString()))
                : rondaPintada == 0 ? T.De("unirse.buscando") : T.De("unirse.ninguna");
        }
        lista.ClearChildren();
        if (partidas.Count == 0 && rondaPintada > 0)
        {
            var sitio = new RectTransform(Vector2.One, lista.Content.RectTransform);
            var consejo = Piezas.Texto(sitio, T.De("unirse.revisa"), GUIStyle.Font, Piezas.Crema, Alignment.Center, partir: true);
            consejo.Padding = new Vector4(lista.Content.Rect.Width * 0.08f, 0, lista.Content.Rect.Width * 0.08f, 0);
        }
        // Cinco filas a la vista. Con la letra grande crecen, para que quepan sus dos lineas, y lo demas se ve con la barra.
        int alto = (int)Math.Max(lista.Content.Rect.Height * 0.2f, AltoDeDosLineas() * (conColumnaDeEstado ? 1.0f : 1.2f));
        // La barra, antes que las filas: si saliera despues, los nombres ya se habrian cortado para un ancho que no es.
        lista.ScrollBarVisible = alto * partidas.Count > lista.Content.Rect.Height;
        lista.UpdateDimensions();
        foreach (Encontrada p in partidas) { PintarFila(lista, p, alto); }
    }

    private void PintarFila(GUIListBox lista, Encontrada p, int alto)
    {
        bool vale = Compatible(p);
        Color color = !vale ? Piezas.Rojo : Llena(p) ? Piezas.Naranja : p.Anuncio.EnRonda ? Piezas.Verde : Piezas.Crema;
        LocalizedString comoEsta = T.De(!vale ? "unirse.otra" : Llena(p) ? "unirse.llena" : p.Anuncio.EnRonda ? "unirse.jugando" : "unirse.sala");
        var fila = new GUIFrame(new RectTransform(new Vector2(1.0f, 0.0f), lista.Content.RectTransform, minSize: new Point(0, alto), maxSize: new Point(int.MaxValue, alto)), style: "ListBoxElementSquare")
        {
            UserData = p.Anuncio.Id,
            SelectedColor = Color.Transparent,      // el brillo de serie casi no se ve sobre negro: la elegida se pinta aqui debajo
            ToolTip = !vale ? T.De("unirse.version", ("[suya]", p.Anuncio.Version), ("[mia]", GameMain.Version.ToString()))
                : p.Anuncio.EnRonda ? T.De("unirse.enronda") : p.Direccion.ToString()
        };
        new GUICustomComponent(new RectTransform(Vector2.One, fila.RectTransform), onDraw: (lienzo, pieza) =>
        {
            if (!ReferenceEquals(lista.SelectedComponent, fila)) { return; }
            GUI.DrawRectangle(lienzo, pieza.Rect, Piezas.Agua * 0.2f, isFilled: true);
            GUI.DrawRectangle(lienzo, pieza.Rect, Piezas.Agua, thickness: Math.Max(2, GUI.IntScale(2)));
        }) { CanBeFocused = false };

        float x = Orilla, ancho = lista.Content.Rect.Width;
        if (p.Anuncio.ConContrasena)
        {
            int lado = (int)Math.Min(GUIStyle.Font.Size * 1.8f, alto * 0.8f);
            new GUIImage(new RectTransform(new Point(lado, lado), fila.RectTransform, Anchor.CenterLeft, isFixedSize: true) { AbsoluteOffset = new Point((int)x, 0) }, style: "LockIcon", scaleToFit: true) { CanBeFocused = false };
        }
        x += ColumnaDeCandado + Hueco;

        // Desde la derecha: los que hay dentro y, si cabe, como esta la partida.
        float derecha = Orilla;
        DesdeLaDerecha($"{p.Anuncio.Jugadores}/{p.Anuncio.Maximo}", GUIStyle.SubHeadingFont, ColumnaDeGente);
        if (conColumnaDeEstado) { DesdeLaDerecha(comoEsta, GUIStyle.Font, Piezas.Ancho(comoEsta, GUIStyle.Font) + 1); }

        int libre = (int)(ancho - x - derecha);
        Color tenue(Color c) => vale ? c : Color.Lerp(Color.Black, c, 0.72f);     // en la que no se puede entrar, el nombre se aparta
        int primera = (int)Piezas.Alto(GUIStyle.Font), segunda = (int)Piezas.Alto(GUIStyle.SmallFont), arriba = (alto - primera - segunda) / 2;
        Linea(Nombre(p), GUIStyle.Font, tenue(Piezas.Crema), arriba, primera);
        Linea(Detalle(p, vale, comoEsta, libre), GUIStyle.SmallFont, conColumnaDeEstado ? tenue(Piezas.Crema) : color, arriba + primera, segunda);

        void Linea(string texto, GUIFont letra, Color tinta, int y, int altoDeLinea)
            => Piezas.Texto(new RectTransform(new Point(libre, altoDeLinea), fila.RectTransform, isFixedSize: true) { AbsoluteOffset = new Point((int)x, y) },
                ToolBox.LimitString(texto, letra, libre), letra, tinta);

        void DesdeLaDerecha(LocalizedString texto, GUIFont letra, float anchoDeColumna)
        {
            var sitio = new RectTransform(new Point((int)anchoDeColumna, alto), fila.RectTransform, Anchor.CenterRight, isFixedSize: true) { AbsoluteOffset = new Point((int)derecha, 0) };
            Piezas.Texto(sitio, texto, letra, color, Alignment.CenterRight).AutoScaleHorizontal = true;
            derecha += anchoDeColumna + Hueco;
        }
    }

    /// <summary>Quien podra entrar: cada red de este equipo y a que amigos les sirve.</summary>
    private void PintarRedes(IReadOnlyList<Red> redes)
    {
        if (misRedes is not { } caja) { return; }
        caja.ClearChildren();
        if (redes.Count == 0) { Nota("invitar.sinred", 1.0f); return; }
        List<TipoDeRed> tipos = redes.Select(r => r.Tipo).Distinct().OrderBy(t => t != TipoDeRed.RedLocal).ToList();
        int alto = caja.Content.Rect.Height / 4, ancho = caja.Content.Rect.Width;
        bool cabeLaLetra = Piezas.Alto(GUIStyle.Font) <= alto * 1.1f;
        bool conQuien = cabeLaLetra && tipos.All(t => Piezas.Ancho(T.Red(t), GUIStyle.Font) + Hueco + Piezas.Ancho(T.Quien(t), GUIStyle.SmallFont) <= ancho);
        foreach (TipoDeRed tipo in tipos)
        {
            var fila = new GUIFrame(new RectTransform(new Vector2(1.0f, 0.0f), caja.Content.RectTransform, minSize: new Point(0, alto), maxSize: new Point(int.MaxValue, alto)), style: null) { CanBeFocused = false };
            Piezas.Texto(new RectTransform(Vector2.One, fila.RectTransform), T.Red(tipo), cabeLaLetra ? GUIStyle.Font : GUIStyle.SmallFont, Piezas.Crema);
            if (conQuien) { Piezas.Texto(new RectTransform(Vector2.One, fila.RectTransform), T.Quien(tipo), GUIStyle.SmallFont, Piezas.Verde, Alignment.CenterRight); }
        }
        if (tipos is [TipoDeRed.RedLocal]) { Nota("crear.sinvpn", 0.74f); }

        void Nota(string texto, float parte)
        {
            var nota = Piezas.Texto(new RectTransform(new Vector2(1.0f, parte), caja.Content.RectTransform), T.De(texto), GUIStyle.SmallFont, Piezas.Crema, Alignment.TopLeft, partir: true);
            nota.AutoScaleVertical = true;
        }
    }

    /// <summary>Encima de «Unirse», a donde lleva: el nombre de la partida o la direccion, y lo que va a pedir.</summary>
    private void PintarDestino(Encontrada? p, string escrita)
    {
        if (destino is null) { return; }
        (string Frase, string Donde, string Nota) ahora = p is null
            ? string.IsNullOrWhiteSpace(escrita) ? ("destino.ninguno", "", "") : ("destino.va", escrita, "")
            : !Compatible(p) ? ("destino.version", "", "")
            : ("destino.va", Nombre(p), p.Anuncio.ConContrasena ? "destino.clave" : Llena(p) ? "destino.cola" : "");
        if (ahora == destinoPintado) { return; }
        destinoPintado = ahora;
        string frase = T.De(ahora.Frase).Value, donde = "", nota = ahora.Nota.Length > 0 ? " " + T.De(ahora.Nota).Value : "";
        if (ahora.Donde.Length > 0)
        {
            frase += " ";
            float queda = destino.Rect.Width - Piezas.Ancho(frase, destino.Font) - 2;
            // Antes de dejar el nombre en nada, se calla la nota: el candado y «llena» ya se ven en la fila.
            if (nota.Length > 0 && queda - Piezas.Ancho(nota, destino.Font) < 8 * destino.Font.Size) { nota = ""; }
            donde = ToolBox.LimitString(Protocolo.Limpio(ahora.Donde, 120), destino.Font, (int)(queda - Piezas.Ancho(nota, destino.Font))).Value;
        }
        destino.Text = frase + donde + nota;
        // Por posicion y no con las marcas de color del juego: el nombre lo escribe otra persona y podria llevarlas dentro.
        destino.OverrideRichTextData = donde.Length == 0 ? null
            : ImmutableArray.Create(new RichTextData { StartIndex = frase.Length, EndIndex = frase.Length + donde.Length - 1, Color = Piezas.Agua });
    }

    /// <summary>
    /// La fila marcada es siempre la que usa «Unirse»: se vuelve a marcar tras cada repintado, se suelta si la partida se cerro
    /// y, si solo hay una en la que se puede entrar, sale ya elegida (salvo que se este usando la casilla de la direccion).
    /// </summary>
    private void Elegir(GUIListBox lista, GUITextBox direccion, List<Encontrada> partidas)
    {
        if (Elegida(partidas) is null) { elegida = null; }
        ulong? toca = elegida;
        if (toca is null && !direccionSuya && !(direccion.Selected && direccion.Text.Length > 0)
            && partidas.Where(Compatible).Take(2).ToList() is [var unica]) { toca = unica.Anuncio.Id; }
        // (object): por el dato de la fila. Es OnSelected quien apunta `elegida` y quita la direccion.
        if (toca is { } id && !Equals(lista.SelectedData, id)) { lista.Select((object)id, GUIListBox.Force.No, GUIListBox.AutoScroll.Disabled); }
    }

    private static string Nombre(Encontrada p) => p.Anuncio.Nombre.Length > 0 ? p.Anuncio.Nombre : p.Direccion.ToString();

    /// <summary>La segunda linea de la fila: por donde se llega o por que no se puede entrar; y como esta, si no tiene su columna.</summary>
    private string Detalle(Encontrada p, bool vale, LocalizedString comoEsta, int ancho)
    {
        if (vale) { return T.Red(p.Red).Value + (conColumnaDeEstado ? "" : " · " + comoEsta.Value.ToLowerInvariant()); }
        LocalizedString larga = T.De("unirse.versiones", ("[suya]", p.Anuncio.Version), ("[mia]", GameMain.Version.ToString()));
        return (conColumnaDeEstado && Piezas.Ancho(larga, GUIStyle.SmallFont) <= ancho ? larga : T.De("unirse.otraversion", ("[suya]", p.Anuncio.Version))).Value;
    }

    private Encontrada? Elegida(List<Encontrada> partidas) => partidas.FirstOrDefault(p => p.Anuncio.Id == elegida);

    private static bool Llena(Encontrada p) => p.Anuncio.Jugadores >= p.Anuncio.Maximo;

    private static bool Compatible(Encontrada p) => p.Anuncio.Version == GameMain.Version.ToString();

    // --- Acciones -----------------------------------------------------------------------------------------------------

    private void Crear()
    {
        if (!TomarNombre(out string yo)) { return; }
        string nombre = Protocolo.Limpio(partida?.Text ?? "", Protocolo.MaxNombre);
        if (nombre.Length == 0) { nombre = NombrePropuesto(yo); }
        preferencias.NombrePartida = nombre;
        preferencias.Maximo = Math.Clamp(Cuantos(), Anfitrion.MinJugadores, Anfitrion.MaxJugadores);
        preferencias.Guardar();
        anfitrion.Crear(yo, nombre, preferencias.Maximo, contrasena?.Text.Trim() ?? "");
    }

    private void Unirse()
    {
        if (elegida is null) { Conectar(); return; }
        if (buscador is null) { return; }
        var (partidas, cambio) = buscador.Recoger();
        porPintar |= cambio;        // Recoger avisa de cada cambio una sola vez
        if (Elegida(partidas) is not { } p || !Compatible(p) || !TomarNombre(out string yo)) { return; }
        entrada.Entrar(yo, p.Direccion, p.Anuncio.Nombre);
    }

    private void Conectar()
    {
        if (direccion is null || string.IsNullOrWhiteSpace(direccion.Text) || !TomarNombre(out string yo)) { return; }
        if (!entrada.PorTexto(yo, direccion.Text)) { Senalar(direccion); return; }
        direccionSuya = true;
        direccion.Deselect();       // si no, el Enter que cierra el aviso de «no contesta nadie» volveria a buscar
        preferencias.UltimaDireccion = direccion.Text.Trim();
        preferencias.Guardar();
    }

    private static string NombrePropuesto(string jugador) => T.De("crear.pordefecto", ("[jugador]", jugador)).Value;

    /// <summary>En gris, el nombre que tendra la partida si no se escribe otro.</summary>
    private void ProponerNombre()
    {
        if (nombrePropuesto is not { } n || jugador is null) { return; }
        string yo = jugador.Text.Trim();
        n.Text = yo.Length == 0 ? "" : ToolBox.LimitString(NombrePropuesto(yo), n.Font, (int)(n.Rect.Width * 0.88f));
    }

    private bool TomarNombre(out string nombre)
    {
        nombre = jugador?.Text.Trim() ?? "";
        if (jugador is null) { return false; }
        if (nombre.Length == 0) { Senalar(jugador); return false; }
        nombreVisto = nombre;
        if (MultiplayerPreferences.Instance.PlayerName != nombre)
        {
            MultiplayerPreferences.Instance.PlayerName = nombre;
            GameSettings.SaveCurrentConfig();
        }
        // El explorador de servidores tiene su propia casilla y escribe con ella el nombre del juego: vacia o con el de antes, al
        // pasar por alli se perderia este, y en una campana LAN el nombre es quien eres.
        if (GameMain.ServerListScreen?.ClientNameBox is { } suya && suya.Text != nombre) { suya.Text = nombre; }
        return true;
    }

    private static string NombreDeJugador()
        => MultiplayerPreferences.Instance.PlayerName is { Length: > 0 } n ? n : SteamManager.GetUsername();

    private static void Senalar(GUITextBox caja)
    {
        caja.Flash();
        caja.Select();
        SoundPlayer.PlayUISound(GUISoundType.PickItemFail);
    }

    // --- Fin ------------------------------------------------------------------------------------------------------------

    /// <summary>Una caja que ya no esta en pantalla no puede seguir recibiendo lo que se teclea.</summary>
    private void SoltarTeclado()
    {
        foreach (GUITextBox? caja in new[] { jugador, partida, maximo, contrasena, direccion })
        {
            if (caja is { Selected: true }) { caja.Deselect(); }
        }
    }

    private void Quitar()
    {
        SoltarTeclado();
        if (menu is not null)
        {
            if (menu.selectedTab == Pestana) { menu.SelectTab(MainMenuScreen.Tab.Empty); }
            menu.menuTabs.Remove(Pestana);
        }
        if (marco is not null) { marco.RectTransform.Parent = null; }
        if (botonDelMenu is not null) { botonDelMenu.RectTransform.Parent = null; }
        marco = null;
        botonDelMenu = null;
        menu = null;
    }

    public void Dispose()
    {
        buscador?.Dispose();
        buscador = null;
        Quitar();
    }
}
