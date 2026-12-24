# Barotrauma LAN

Juega a **Barotrauma** con tus amigos por la **red de casa** o por una **VPN** (ZeroTier, Radmin, Hamachi, Tailscale…), con
internet o sin él, con Steam abierto o cerrado. Uno crea la partida y a los demás les aparece en la lista.

### [Descargar el instalador](https://github.com/StevenCarrilloLoor/juego-barotrauma-lan/releases/latest/download/Barotrauma-LAN-Instalar.exe)

Para Windows 10 y 11. Pesa medio mega. Este enlace baja siempre la última versión. No uses el botón verde *Code*: baja el código, no el
instalador.

![El instalador cuando ya está todo listo: «Listo para jugar», los tres pasos para empezar y el botón «Jugar»](docs/instalador.png)

## Instalar

Lo hace **cada jugador** en su PC. Todos necesitan este mod, la misma versión del juego y haber abierto Barotrauma al menos una vez.

1. **Descarga** `Barotrauma-LAN-Instalar.exe` con el enlace de arriba. Si el navegador avisa de que no es una descarga habitual,
   abre el menú de esa descarga (los tres puntos) y elige **Conservar**. Si vuelve a preguntar, **Mostrar más** → **Conservar de todos
   modos**.
2. Cierra Barotrauma y **abre el archivo**. Si Windows dice que protegió tu PC, pulsa **Más información** y luego **Ejecutar de todas
   formas**: sale porque el programa no está firmado. No pide administrador ni internet.
3. Pulsa **Instalar**. Encuentra el juego solo; si no, te dice cómo buscar la carpeta.
4. Cuando diga *Listo para jugar*, pulsa **Jugar**. La primera vez, el juego avisa de que el mod lleva código. Es un aviso para todos
   los mods de este tipo; el código de este está aquí, a la vista. Si te fías, pulsa **Entiendo los riesgos y quiero activar las
   modificaciones**. Si pulsas *Cancelar*, el juego se abre esa vez sin **ninguno** de tus mods.

**Cómo saber que funciona:** en el menú principal, debajo de *Explorador de servidores*, aparece **Partida LAN / VPN**.

![El panel «Partida LAN / VPN» dentro del juego: a la izquierda se crea una partida y a la derecha se elige una de la lista](docs/panel.png)

**Solo añade una carpeta: no reemplaza ningún archivo del juego.** Tampoco reparte el juego: cada persona necesita el suyo.

**Qué cambia en tu juego:** añade la carpeta `LocalMods\Barotrauma LAN` y una línea en `config_player.xml`, la lista de mods
activos. Guarda antes una copia en `Respaldos-BarotraumaLAN`, comprueba archivo por archivo que quedó bien y, si algo falla,
lo deja como estaba.

<details>
<summary>Instalarlo a mano, sin el instalador</summary>

1. Descarga [`Barotrauma-LAN-a-mano.zip`](https://github.com/StevenCarrilloLoor/juego-barotrauma-lan/releases/latest/download/Barotrauma-LAN-a-mano.zip),
   cierra Barotrauma y descomprímelo (clic derecho → *Extraer todo*).
2. En Steam: clic derecho en Barotrauma → *Administrar* → *Ver archivos locales*. Se abre la carpeta del juego.
3. Entra en `LocalMods` y copia ahí la carpeta `Barotrauma LAN` que salió del zip. Debe quedar así:

   ```
   Barotrauma\
   ├─ Barotrauma.exe
   └─ LocalMods\
      └─ Barotrauma LAN\
         ├─ filelist.xml
         ├─ PluginInfo.xml
         ├─ LEEME.txt
         ├─ Textos\
         └─ Windows\
   ```

4. Abre el juego → **Modificaciones**. En la lista de la derecha (desactivadas) haz doble clic en **Barotrauma LAN**: pasa
   a la izquierda. Pulsa **Aplicar**.
5. El juego avisa de que el mod lleva código. Es un aviso para todos los mods de este tipo; el código de este está aquí,
   a la vista. Si te fías, pulsa **Entiendo los riesgos y quiero activar las modificaciones**.

</details>

## Antes de jugar

- **La misma red:** el mismo Wi-Fi o cable, o la misma VPN. Con una VPN no basta con tener el mismo programa: uno crea una red en
  ZeroTier, Radmin, Hamachi… y los demás entran en **esa misma red** antes de abrir el juego. En ZeroTier, quien la creó te pasa el
  número de la red y, cuando entras, tiene que **autorizarte** en la web de ZeroTier; si no, parece que entraste y no te ves con nadie.
- **La misma versión del juego:** la 1.15.41 o más nueva (las anteriores no admiten mods de este tipo). Se ve abajo a la izquierda, en el
  menú principal. Para actualizarlo: Steam → *Biblioteca* → Barotrauma → *Actualizar*.

## Jugar

**Quien crea la partida:** *Partida LAN / VPN* → *Crear partida*. La primera vez, Windows pregunta por `DedicatedServer`:
**permítelo** y, si salen dos casillas (redes privadas y públicas), marca las dos; si no, los demás no podrán entrar. Si no ves la ventana,
puede estar detrás del juego (Alt+Tab). Al entrar en la sala salen las direcciones para mandar a tus amigos; vuelven a
estar en *Esc* → *Invitar amigos*.

**Los demás:** *Partida LAN / VPN*. La partida aparece sola en unos segundos: elígela y pulsa *Unirse*. Si no aparece, pega
en la casilla de abajo lo que te mandó quien la creó, todo seguido: el juego prueba cada dirección y entra por la que
funcione.

- **Usa siempre el mismo nombre de jugador.** En estas partidas se te reconoce por el nombre, tengas Steam abierto o no.
- Los permisos que des a alguien (expulsar, elegir submarino…) valen para esa partida: en la siguiente se vuelven a dar.
- La partida se cierra cuando sale quien la creó. Las campañas quedan guardadas en su equipo.
- Los ajustes, el karma y los vetados de estas partidas se guardan aparte (`serversettings_lan.xml`, `karmasettings_lan.xml` y
  `bannedplayers_lan.xml`): los de tus otros servidores no cambian.

## Si algo falla

| Qué pasa | Qué hacer |
|---|---|
| Windows bloquea el instalador y no deja abrirlo de ninguna forma | Es el *Control inteligente de aplicaciones* de Windows 11, que no admite excepciones para programas sin firmar. Puedes copiar el mod a mano (arriba, «Instalarlo a mano»); no hemos comprobado si también bloquea el mod |
| No sale *Partida LAN / VPN* en el menú | *Modificaciones*: comprueba que **Barotrauma LAN** está a la izquierda, pulsa *Aplicar* y acepta el aviso. Si no está en ninguna lista, abre el instalador: dirá qué falta. Si lo copiaste a mano, `filelist.xml` tiene que quedar en `LocalMods\Barotrauma LAN\`, sin otra carpeta en medio. Si tu juego es anterior a la 1.15.41, actualízalo |
| Pulsaste *Cancelar* en el aviso y ya no están tus otros mods | Lo hace el juego, no este mod: si después cambias un ajuste, guarda la lista vacía. No se borró nada: en *Modificaciones*, pásalos otra vez a la izquierda y pulsa *Aplicar*. Si no cambiaste nada, basta con cerrar el juego y volver a abrirlo |
| La partida no aparece a los demás | Que peguen la dirección en la casilla de abajo. En Tailscale y algunas VPN es lo normal |
| «No contesta nadie» | La dirección está incompleta o es de otro día, la partida está cerrada, no están en la misma red o VPN (en ZeroTier, puede faltar que te autoricen), o Windows la bloquea (fila siguiente) |
| Windows bloquea la partida | En el PC de quien la creó: menú Inicio → escribe *Permitir una aplicación* → ábrelo → *Cambiar la configuración* → busca `DedicatedServer` y marca *Privada* y *Pública* |
| La partida sale en rojo | Tiene otra versión del juego. Actualicen los dos |
| «El nombre ya está en uso» | Cambia *Tu nombre*, arriba en el panel |
| «Este mod no funciona con tu versión de Barotrauma» | El juego se actualizó. Descarga otra vez el instalador con el enlace de arriba: si ya hay una versión que sirve, es esa |

## Quitarlo o actualizarlo

Con el juego cerrado, abre el instalador. Si ya no lo tienes, descárgalo otra vez con el enlace de arriba.

- **Quitarlo:** *Desinstalar*. Quita la carpeta del mod y su línea; tus campañas y tus otros mods no se tocan. Se quedan las copias de
  `Respaldos-BarotraumaLAN` y los ajustes de tus partidas LAN (los archivos `*_lan.xml` del juego y `partida-lan.json`, junto a tus
  partidas guardadas); si quieres, bórralos a mano.
- **Actualizarlo:** descarga el instalador otra vez, ábrelo y pulsa *Actualizar*. El juego vuelve a pedir permiso una vez. A mano: borra la
  carpeta vieja y copia la nueva.
- **Le faltan archivos** (a veces los borra un antivirus): *Reparar*.

Para apagarlo sin quitarlo: en el juego, *Modificaciones*, doble clic en **Barotrauma LAN** para pasarlo a la derecha,
*Aplicar*. A mano se quita igual, y después se borra la carpeta `LocalMods\Barotrauma LAN`.

## Seguridad

- Nadie comprueba quién es quién: quien esté en tu red o tu VPN puede entrar con el nombre que quiera, o anunciar una
  partida con el nombre de la tuya. Pon contraseña si compartes la red con gente que no conoces, no uses ahí una contraseña
  de otra cosa y no abras estos puertos en el router.
- La contraseña de la partida queda escrita en `serversettings_lan.xml`, en la carpeta del juego, igual que hace el juego con sus
  servidores.
- El mod no se conecta a ningún sitio de internet, no pide administrador y no cambia el cortafuegos: solo mira si Windows
  bloquea la partida para avisarte.
- Usa los puertos UDP 27715 (la partida; si está ocupado, el siguiente libre hasta el 27734) y 27716 (que aparezca en la lista).

## Cómo se comprobó

Con el juego real 1.15.41 y dos copias abiertas a la vez, manejadas por sus botones: crear, encontrar, entrar por la lista y
por dirección, contraseña, nombre repetido, sala llena, puertos ocupados, ronda, campaña guardada y retomada, cancelar o cerrar
el juego a medio crear, un equipo que inunda la red de respuestas falsas y desactivar el mod con el juego abierto. Entre dos PC distintos, por una VPN, el
segundo jugador entró en la sala. **Todavía no se probó una ronda entera ni una campaña entre dos PC.**

## Para desarrollar

`compilar.ps1` compila las dos partes y deja el mod en `obra\Barotrauma LAN`; `dotnet test fuente\pruebas` pasa las pruebas
que no necesitan el juego. `instalador\compilar.ps1` mete ese mod en `obra\Barotrauma-LAN-Instalar.exe` y
`dotnet test instalador\pruebas` prueba el instalador con juegos de mentira. Hace falta el SDK de .NET 9. Lo demás, en `AGENTS.md`.

Las letras del instalador, Bebas Neue y Exo 2, llevan la licencia libre SIL OFL 1.1 (`recursos\letras\LICENCIA.txt`).

Mod de aficionados, sin relación con Undertow Games, FakeFish ni Daedalic Entertainment.
