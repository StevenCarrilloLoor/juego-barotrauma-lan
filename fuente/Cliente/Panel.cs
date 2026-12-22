using System;
using System.Collections.Generic;
using System.Linq;
using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Steam;
using Microsoft.Xna.Framework;

namespace BarotraumaLAN;

/// <summary>
/// La opcion «Partida LAN / VPN» del menu principal: un boton bajo MULTIJUGADOR y su panel, con las piezas y los estilos
/// del propio juego. Izquierda, crear; derecha, unirse.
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
    private GUIListBox? lista;
    private GUITextBlock? estado, misRedes, nombrePropuesto;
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
            if (NombreDeJugador() is { Length: > 0 } suyo && suyo != nombreVisto) { jugador!.Text = nombreVisto = suyo; }
        }
        var (partidas, cambio) = buscador.Recoger();
        int ronda = Math.Min(buscador.Rondas, 1);
        // Como mucho cuatro veces por segundo: si alguien de la red contesta sin parar, el menu no lo nota.
        porPintar |= cambio;
        if (ronda != rondaPintada || (porPintar && Environment.TickCount64 - pintadaMs >= 250))
        {
            (rondaPintada, pintadaMs, porPintar) = (ronda, Environment.TickCount64, false);
            PintarLista(partidas);
        }
        Elegir(partidas);
        nombrePropuesto!.Visible = partida!.Text.Length == 0 && !partida.Selected;
        if (!ReferenceEquals(redesPintadas, buscador.Redes))
        {
            redesPintadas = buscador.Redes;
            misRedes!.Text = redesPintadas.Count == 0
                ? T.De("invitar.sinred")
                : T.De("crear.redes", ("[redes]", string.Join(", ", redesPintadas.Select(r => T.Red(r.Tipo).Value).Distinct())));
        }

        bool libre = !anfitrion.Creando && !entrada.Buscando;
        crear!.Enabled = libre;
        // Un solo boton para las dos maneras de entrar: la fila elegida o, sin fila, la direccion escrita.
        unirse!.Enabled = libre && (elegida is null ? !string.IsNullOrWhiteSpace(direccion!.Text) : Elegida(partidas) is { } p && Compatible(p));
        if (unirse.Enabled && elegida is not null && PlayerInput.DoubleClicked() && lista!.SelectedComponent is { } fila && GUI.IsMouseOn(fila)) { Unirse(); }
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

        var todo = new GUILayoutGroup(new RectTransform(new Vector2(0.93f, 0.92f), marco.RectTransform, Anchor.Center)) { Stretch = true, RelativeSpacing = 0.015f };

        Fijo(new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.075f), todo.RectTransform), T.De("titulo"),
            font: GUIStyle.LargeFont, textAlignment: Alignment.Center) { ForceUpperCase = ForceUpperCase.Yes });

        var filaNombre = Fijo(new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.07f), todo.RectTransform), isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.02f });
        new GUITextBlock(new RectTransform(new Vector2(0.22f, 1.0f), filaNombre.RectTransform), TextManager.Get("YourName"), font: GUIStyle.SubHeadingFont) { AutoScaleHorizontal = true };
        jugador = new GUITextBox(new RectTransform(new Vector2(0.36f, 1.0f), filaNombre.RectTransform), jugadorEscrito)
        {
            MaxTextLength = Client.MaxNameLength,
            OverflowClip = true,
            ToolTip = T.De("nombre.ayuda")
        };
        jugador.OnTextChanged += (_, _) => { ProponerNombre(); return true; };
        new GUITextBlock(new RectTransform(new Vector2(0.38f, 1.0f), filaNombre.RectTransform), T.De("nombre.nota"),
            font: GUIStyle.SmallFont, wrap: true);

        var columnas = new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.8f), todo.RectTransform), isHorizontal: true) { Stretch = true, RelativeSpacing = 0.02f };
        // Los anchos y el hueco suman 1: si se pasaran, las columnas encogerian despues y las casillas se quedarian mas anchas.
        ColumnaCrear(Columna(columnas, 0.41f, "crear.titulo", "crear.boton", Crear, out crear), partidaEscrita, maximoEscrito, claveEscrita);
        ColumnaUnirse(Columna(columnas, 0.57f, "unirse.titulo", "unirse.boton", Unirse, out unirse), direccionEscrita);
        todo.Recalculate();
        ProponerNombre();
    }

    /// <summary>Media ventana: titulo arriba, el contenido en medio y su boton grande abajo, a la misma altura en las dos.</summary>
    private static GUILayoutGroup Columna(GUILayoutGroup padre, float ancho, string titulo, string boton, Action accion, out GUIButton grande)
    {
        var caja = new GUIFrame(new RectTransform(new Vector2(ancho, 1.0f), padre.RectTransform), style: "InnerFrame");
        var columna = new GUILayoutGroup(new RectTransform(new Vector2(0.92f, 0.8f), caja.RectTransform, Anchor.TopCenter) { RelativeOffset = new Vector2(0.0f, 0.03f) }) { Stretch = true, RelativeSpacing = 0.02f };
        Fijo(new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.1f), columna.RectTransform), T.De(titulo), font: GUIStyle.SubHeadingFont));
        grande = new GUIButton(new RectTransform(new Vector2(0.92f, 0.115f), caja.RectTransform, Anchor.BottomCenter) { RelativeOffset = new Vector2(0.0f, 0.03f) }, T.De(boton), style: "GUIButtonLarge")
        {
            OnClicked = (_, _) => { accion(); return true; }
        };
        return columna;
    }

    private void ColumnaCrear(GUILayoutGroup columna, string nombre, int cuantos, string clave)
    {
        partida = new GUITextBox(Campo(columna, T.De("crear.nombre")), nombre) { MaxTextLength = NetConfig.ServerNameMaxLength, OverflowClip = true };
        nombrePropuesto = new GUITextBlock(new RectTransform(Vector2.One, partida.RectTransform), "", textColor: (Color)GUIStyle.TextColorNormal * 0.6f) { CanBeFocused = false };

        var numero = new GUILayoutGroup(Campo(columna, TextManager.Get("MaxPlayers")), isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true, RelativeSpacing = 0.05f };
        BotonDeNumero(numero, "GUIMinusButton", -1);
        maximo = new GUITextBox(new RectTransform(new Vector2(0.6f, 1.0f), numero.RectTransform), textAlignment: Alignment.Center, createPenIcon: false) { MaxTextLength = 2, Text = Ajustado(cuantos) };
        maximo.OnDeselected += (_, _) => maximo.Text = Ajustado(Cuantos());
        maximo.OnEnterPressed += (_, _) => { maximo.Deselect(); return true; };
        BotonDeNumero(numero, "GUIPlusButton", 1);

        contrasena = new GUITextBox(Campo(columna, T.De("crear.contrasena")), clave) { OverflowClip = true, Censor = true, MaxTextLength = 64 };

        misRedes = new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.3f), columna.RectTransform), "", font: GUIStyle.SmallFont, textAlignment: Alignment.TopLeft, wrap: true);
    }

    private void ColumnaUnirse(GUILayoutGroup columna, string escrita)
    {
        var fila = Fijo(new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.075f), columna.RectTransform), isHorizontal: true, childAnchor: Anchor.CenterLeft) { Stretch = true });
        estado = new GUITextBlock(new RectTransform(new Vector2(0.9f, 1.0f), fila.RectTransform), "", font: GUIStyle.SmallFont);
        actualizar = new GUIButton(new RectTransform(Vector2.One, fila.RectTransform, scaleBasis: ScaleBasis.BothHeight), style: "GUIButtonRefresh")
        {
            ToolTip = TextManager.Get("ServerListRefresh"),
            OnClicked = (_, _) => { buscador?.Actualizar(); return true; }
        };

        lista = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.5f), columna.RectTransform))
        {
            PlaySoundOnSelect = true,
            OnSelected = (_, dato) =>
            {
                if (dato is not ulong id) { return false; }
                elegida = id;
                // Fila o direccion, nunca las dos: asi se ve a donde lleva «Unirse».
                if (direccion!.Text.Length > 0) { direccion.Text = ""; }
                return true;
            }
        };

        direccion = new GUITextBox(Campo(columna, T.De("unirse.direccion"), GUIStyle.SmallFont), escrita, createClearButton: true) { OverflowClip = true, MaxTextLength = 400 };
        direccion.OnTextChanged += (_, texto) =>
        {
            direccionSuya = texto.Length > 0;
            if (direccionSuya) { elegida = null; lista.Deselect(); }
            return true;
        };
        direccion.OnEnterPressed += (_, _) => { Conectar(); return true; };
    }

    /// <summary>Etiqueta y, debajo, hueco para el control a todo el ancho. La etiqueta cabe con cualquier tamano de letra.</summary>
    private static RectTransform Campo(GUILayoutGroup columna, LocalizedString texto, GUIFont? letra = null)
    {
        const float parteDeLaEtiqueta = 0.42f;
        letra ??= GUIStyle.Font;
        var campo = Fijo(new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.16f), columna.RectTransform) { MinSize = new Point(0, (int)(letra.LineHeight * 1.1f / parteDeLaEtiqueta)) }));
        new GUITextBlock(new RectTransform(new Vector2(1.0f, parteDeLaEtiqueta), campo.RectTransform), texto, font: letra) { AutoScaleHorizontal = true };
        return new RectTransform(new Vector2(1.0f, 1.0f - parteDeLaEtiqueta), campo.RectTransform);
    }

    private void BotonDeNumero(GUILayoutGroup padre, string estilo, int paso)
        => new GUIButton(new RectTransform(Vector2.One, padre.RectTransform, scaleBasis: ScaleBasis.BothHeight), style: estilo)
        {
            ClickSound = paso > 0 ? GUISoundType.Increase : GUISoundType.Decrease,
            OnClicked = (_, _) => { maximo!.Text = Ajustado(Cuantos() + paso); return true; }
        };

    private static TComponente Fijo<TComponente>(TComponente c) where TComponente : GUIComponent
    {
        c.RectTransform.IsFixedSize = true;
        return c;
    }

    private int Cuantos() => int.TryParse(maximo!.Text, out int n) ? n : preferencias.Maximo;

    private static string Ajustado(int n) => Math.Clamp(n, Anfitrion.MinJugadores, Anfitrion.MaxJugadores).ToString();

    // --- Lista de partidas --------------------------------------------------------------------------------------------

    private void PintarLista(List<Encontrada> partidas)
    {
        estado!.Text = partidas.Count > 0 ? T.De("unirse.cuantas", ("[n]", partidas.Count.ToString()))
            : rondaPintada == 0 ? T.De("unirse.buscando") : T.De("unirse.ninguna");
        lista!.ClearChildren();
        // Las dos lineas tienen que caber tambien con la letra grande de las opciones del juego.
        int alto = Math.Max(GUI.IntScale(46), (int)((GUIStyle.Font.LineHeight + GUIStyle.SmallFont.LineHeight) * 1.25f));
        if (partidas.Count == 0 && rondaPintada > 0)
        {
            new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.6f), lista.Content.RectTransform), T.De("unirse.revisa"),
                font: GUIStyle.SmallFont, textAlignment: Alignment.Center, wrap: true) { CanBeFocused = false };
        }
        foreach (Encontrada p in partidas)
        {
            bool vale = Compatible(p);
            Color? color = vale ? null : (Color)GUIStyle.Red;
            Color? cupo = vale && Llena(p) ? (Color)GUIStyle.Orange : color;
            var fila = new GUIFrame(new RectTransform(new Vector2(1.0f, 0.2f), lista.Content.RectTransform) { MinSize = new Point(0, alto) }, style: "ListBoxElementSquare")
            {
                UserData = p.Anuncio.Id,
                SelectedColor = new Color(120, 220, 180, 190),   // el brillo de serie casi no se ve sobre negro
                ToolTip = !vale ? T.De("unirse.version", ("[suya]", p.Anuncio.Version), ("[mia]", GameMain.Version.ToString()))
                    : p.Anuncio.EnRonda ? T.De("unirse.enronda") : p.Direccion.ToString()
            };
            var datos = new GUILayoutGroup(new RectTransform(new Vector2(0.97f, 0.86f), fila.RectTransform, Anchor.Center), isHorizontal: true, childAnchor: Anchor.CenterLeft) { RelativeSpacing = 0.01f };
            var hueco = new GUIFrame(new RectTransform(new Vector2(0.07f, 1.0f), datos.RectTransform), style: null) { CanBeFocused = false };
            if (p.Anuncio.ConContrasena)
            {
                new GUIImage(new RectTransform(new Vector2(0.7f), hueco.RectTransform, Anchor.Center, scaleBasis: ScaleBasis.Smallest), style: "LockIcon", scaleToFit: true) { CanBeFocused = false };
            }
            var textos = new GUILayoutGroup(new RectTransform(new Vector2(0.76f, 1.0f), datos.RectTransform)) { CanBeFocused = false };
            Dato(textos, new Vector2(1.0f, 0.55f), p.Anuncio.Nombre.Length > 0 ? p.Anuncio.Nombre : p.Direccion.ToString(), GUIStyle.Font, Alignment.CenterLeft, color);
            Dato(textos, new Vector2(1.0f, 0.45f), Detalle(p, vale), GUIStyle.SmallFont, Alignment.CenterLeft, cupo);
            Dato(datos, new Vector2(0.14f, 1.0f), $"{p.Anuncio.Jugadores}/{p.Anuncio.Maximo}", GUIStyle.Font, Alignment.CenterRight, cupo);

            void Dato(GUILayoutGroup donde, Vector2 tamano, LocalizedString texto, GUIFont letra, Alignment lado, Color? color)
            {
                var t = new GUITextBlock(new RectTransform(tamano, donde.RectTransform), "", textColor: color, font: letra, textAlignment: lado) { CanBeFocused = false, Padding = Vector4.Zero };
                t.Text = ToolBox.LimitString(texto.Value, t.Font, t.Rect.Width);
            }
        }
    }

    /// <summary>
    /// La fila marcada es siempre la que usa «Unirse»: se vuelve a marcar tras cada repintado, se suelta si la partida se cerro
    /// y, si solo hay una en la que se puede entrar, sale ya elegida (salvo que se este usando la casilla de la direccion).
    /// </summary>
    private void Elegir(List<Encontrada> partidas)
    {
        if (Elegida(partidas) is null) { elegida = null; }
        ulong? toca = elegida;
        if (toca is null && !direccionSuya && !(direccion!.Selected && direccion.Text.Length > 0)
            && partidas.Where(Compatible).Take(2).ToList() is [var unica]) { toca = unica.Anuncio.Id; }
        // (object): por el dato de la fila. Es OnSelected quien apunta `elegida` y quita la direccion.
        if (toca is { } id && !Equals(lista!.SelectedData, id)) { lista.Select((object)id, GUIListBox.Force.No, GUIListBox.AutoScroll.Disabled); }
    }

    /// <summary>La segunda linea de la fila: por donde se llega y lo que conviene saber antes de entrar.</summary>
    private static LocalizedString Detalle(Encontrada p, bool vale)
        => !vale ? T.De("unirse.otraversion", ("[suya]", p.Anuncio.Version))
            : Llena(p) ? T.Red(p.Red) + " · " + T.De("unirse.llena")
            : p.Anuncio.EnRonda ? T.Red(p.Red) + " · " + T.De("unirse.jugando")
            : T.Red(p.Red);

    private Encontrada? Elegida(List<Encontrada> partidas) => partidas.FirstOrDefault(p => p.Anuncio.Id == elegida);

    private static bool Llena(Encontrada p) => p.Anuncio.Jugadores >= p.Anuncio.Maximo;

    private static bool Compatible(Encontrada p) => p.Anuncio.Version == GameMain.Version.ToString();

    // --- Acciones -----------------------------------------------------------------------------------------------------

    private void Crear()
    {
        if (!TomarNombre(out string yo)) { return; }
        string nombre = Protocolo.Limpio(partida!.Text, Protocolo.MaxNombre);
        if (nombre.Length == 0) { nombre = NombrePropuesto(yo); }
        preferencias.NombrePartida = nombre;
        preferencias.Maximo = Math.Clamp(Cuantos(), Anfitrion.MinJugadores, Anfitrion.MaxJugadores);
        preferencias.Guardar();
        anfitrion.Crear(yo, nombre, preferencias.Maximo, contrasena!.Text.Trim());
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
        if (string.IsNullOrWhiteSpace(direccion!.Text) || !TomarNombre(out string yo)) { return; }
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
        if (nombrePropuesto is not { } n) { return; }
        string yo = jugador!.Text.Trim();
        n.Text = yo.Length == 0 ? "" : ToolBox.LimitString(NombrePropuesto(yo), n.Font, (int)(n.Rect.Width * 0.88f));
    }

    private bool TomarNombre(out string nombre)
    {
        nombre = jugador!.Text.Trim();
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
