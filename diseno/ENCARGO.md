# Encargo de diseño: panel «Partida LAN / VPN»

**Qué es:** el texto que Steven pega en `/design` para aprobar el panel del mod. **Cuándo leerlo:** al lanzar o rehacer el diseño.
**Estado (2026-12-22):** pendiente de lanzar (antes de pegarlo, cambiar `<RUTA COMPLETA…>` por la de este equipo). El panel ya existe y funciona; las capturas de `capturas\` son del juego real.

```
/design

Repasa y mejora el panel «Partida LAN / VPN», una pantalla que mi mod añade al menú principal del videojuego Barotrauma. Ya existe y funciona dentro del juego: quiero verlo mejor resuelto, no otro distinto.

PARA QUIÉN Y PARA QUÉ
Lo usa un jugador que no sabe de redes ni de puertos, unas pocas veces por semana, para jugar con sus amigos por la red de casa o una VPN. Lo más importante de la vista son los dos botones grandes: «Crear partida» y «Unirse».
Recorridos:
1. Encontrar «Partida LAN / VPN» en el menú, bajo Multijugador.
2. Crear: revisar nombre, máximo de jugadores y contraseña, pulsar «Crear partida» y mandar la dirección a los amigos.
3. Unirse: elegir una partida de la lista y pulsar «Unirse», distinguiendo la llena, la que pide contraseña y la que usa otra versión del juego.
4. Si no sale en la lista: pegar la dirección que mandó el amigo y pulsar el mismo «Unirse».

CAPTURAS DEL JUEGO REAL (míralas antes de diseñar)
<RUTA COMPLETA DE ESTE PROYECTO>\diseno\capturas\
1-menu.jpg · 2-panel-con-partidas.jpg · 3-panel-sin-partidas.jpg · 4-creando.jpg · 5-partida-abierta.jpg · 6-no-contesta-nadie.jpg · 7-panel-1366x768-letra-grande.jpg

LO QUE NO SE TOCA
- Tiene que parecer parte de Barotrauma: solo sus piezas (marco metálico, cajas negras de borde verde agua, listas, botones grandes de metal claro, botones redondos − y +, candado, icono de recargar). No hay imágenes propias ni efectos nuevos.
- Letras: Exo 2 SemiBold para todo y Bebas Neue para el título y los botones grandes.
- Colores: texto 228,217,167 · verde 154,213,163 · naranja 243,162,50 · rojo 245,105,105 · fila elegida verde agua 120,220,180 sobre negro.
- El panel ocupa el 60 % del ancho y el 76 % del alto de la pantalla, mínimo 600×430, pegado a la derecha del menú. Crear a la izquierda y unirse a la derecha, en el mismo panel.
- Tiene que caber desde 1024×576 hasta 2560×1440 y con la letra del juego al 150 %.
- Un solo botón «Unirse» para la lista y para la dirección pegada. Los nombres de las redes (ZeroTier, Radmin VPN, Tailscale) se quedan.

QUÉ QUIERO QUE RESUELVAS
- Que en dos segundos se vea que hay dos caminos, crear o unirse, y cuál es el botón de cada uno.
- La mitad izquierda tiene un hueco vacío grande bajo el texto de las redes: decide qué hacer con ese espacio.
- La lista: que nombre, estado (llena, jugando, con contraseña, otra versión) y jugadores se lean de un vistazo.
- La opción del menú: que se encuentre sin destacar más que las del propio juego.
- El aviso «Tu partida está abierta»: que «Copiar direcciones» sea lo primero que se vea.

ESTADOS (en español, tal como son hoy)
- Buscando: «Buscando partidas en tu red y en tus VPN…»
- Vacía: «Todavía no aparece ninguna. Se sigue buscando.» y dentro de la lista «Comprueba que tu amigo ya creó la partida y que los dos están en la misma red, o dentro de la misma red de la VPN.»
- Con partidas y una elegida: Campaña de los viernes 3/8 con candado · Los de siempre 4/4 «llena» en naranja · Los del submarino 1/4 elegida · Partida de Ana 2/6 «Usa otra versión: 1.14.2.0» en rojo · Prueba de mods 5/16 jugando una ronda.
- Con dirección escrita: 192.0.2.10:27715, ninguna fila elegida y «Unirse» encendido.
- Creando la partida, con el aviso de Windows sobre «DedicatedServer».
- Tu partida está abierta, con Red local 192.0.2.10:27715 y ZeroTier 198.51.100.7:27715.

LO QUE NO QUIERO
Aspecto de página web o de aplicación moderna, degradados, tarjetas redondeadas, sombras, emojis, iconos nuevos, tecnicismos («IP», «puerto», «servidor»), pestañas o pasos de asistente, ni animaciones.

ENTREGA
Lienzo a 1920×1080 con el panel sobre el menú y los estados de arriba, y el mismo panel a 1280×720. Con las medidas en porcentaje del panel, para poder pasarlo al juego.
```

## Después de aprobarlo

1. Pasar el lienzo a `fuente\Cliente\Panel.cs` con las piezas del juego y a `paquete\Textos\` si cambia algún texto.
2. `lan_vistas.py` (18 líneas `BIEN`), `lan_vistas.py estados` y comparar las capturas con el lienzo.
3. Renovar `capturas\` si el panel cambió.
