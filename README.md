# Barotrauma LAN

Mod para jugar a **Barotrauma** con tus amigos por la **red de casa** o por una **VPN** (ZeroTier, Radmin, Hamachi,
Tailscale…), con internet o sin él, con Steam abierto o cerrado. Añade la opción **Partida LAN / VPN** al menú principal:
uno crea la partida y a los demás les aparece en la lista.

Es un mod del propio juego: **solo añade una carpeta, no reemplaza ningún archivo**. No reparte el juego: cada persona
necesita el suyo instalado.

## Qué hace falta

- Windows 10 u 11 y **Barotrauma 1.15.41** o más nuevo (las versiones anteriores no admiten mods de este tipo).
- **Todos** los que jueguen, con este mod y con la misma versión del juego.
- Estar en la misma red: el mismo Wi-Fi o cable, o la misma VPN. Con una VPN no basta con tener el mismo programa: uno crea
  una red en ZeroTier, Radmin, Hamachi… y los demás entran en **esa misma red** antes de abrir el juego.

La versión de tu juego se ve abajo a la izquierda, en el menú principal.

## Instalación

**Descarga:** todavía no hay ninguna versión publicada. Cuando la haya, el zip estará en
[Releases](https://github.com/StevenCarrilloLoor/juego-barotrauma-lan/releases). El botón verde *Code → Download ZIP* baja el
código, no el mod.

1. Cierra Barotrauma y descomprime el zip del mod (clic derecho → *Extraer todo*).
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

**Cómo saber que funciona:** en el menú principal, debajo de *Hospedar servidor*, aparece **Partida LAN / VPN**.

## Jugar

**Quien crea la partida:** *Partida LAN / VPN* → *Crear partida*. La primera vez, Windows pregunta por `DedicatedServer`:
marca **las dos casillas** (redes privadas y públicas) y acepta; si no, los demás no podrán entrar. Si no ves la ventana,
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
| No sale *Partida LAN / VPN* en el menú | *Modificaciones*: comprueba que **Barotrauma LAN** está a la izquierda, pulsa *Aplicar* y acepta el aviso. Si no está en ninguna lista, la carpeta no quedó donde dice el paso 3 |
| La partida no aparece a los demás | Que peguen la dirección en la casilla de abajo. En Tailscale y algunas VPN es lo normal |
| «No contesta nadie» | La dirección está incompleta o es de otro día, la partida está cerrada, no están en la misma red o VPN, o Windows la bloquea (fila siguiente) |
| Windows bloquea la partida | En el PC de quien la creó: menú Inicio → escribe *Permitir una aplicación* → ábrelo → *Cambiar la configuración* → busca `DedicatedServer` y marca *Privada* y *Pública* |
| La partida sale en rojo | Tiene otra versión del juego. Actualicen los dos |
| «El nombre ya está en uso» | Cambia tu *Nombre de jugador* |
| «Este mod no funciona con tu versión de Barotrauma» | El juego se actualizó. Busca una versión más nueva del mod en *Releases* |

## Quitarlo o actualizarlo

- **Desactivarlo:** *Modificaciones*, doble clic en **Barotrauma LAN** para pasarlo a la derecha, *Aplicar*. El menú vuelve
  a quedar como estaba.
- **Quitarlo:** desactívalo, cierra el juego y borra la carpeta `LocalMods\Barotrauma LAN`. Tus campañas no se tocan.
- **Actualizarlo:** cierra el juego, borra esa carpeta y copia la nueva. El juego vuelve a pedir permiso una vez.

## Seguridad

- Nadie comprueba quién es quién: quien esté en tu red o tu VPN puede entrar con el nombre que quiera, o anunciar una
  partida con el nombre de la tuya. Pon contraseña si compartes la red con gente que no conoces, no uses ahí una contraseña
  de otra cosa y no abras estos puertos en el router.
- La contraseña de la partida queda escrita en `serversettings_lan.xml`, en la carpeta del juego, igual que hace el juego con sus
  servidores.
- El mod no se conecta a ningún sitio de internet, no pide administrador y no cambia el cortafuegos: solo mira si Windows
  bloquea la partida para avisarte.
- Usa los puertos UDP 27715 (la partida) y 27716 (que aparezca en la lista).

## Cómo se comprobó

Con el juego real 1.15.41 y dos copias abiertas a la vez, manejadas por sus botones: crear, encontrar, entrar por la lista y
por dirección, contraseña, nombre repetido, sala llena, puertos ocupados, ronda, campaña guardada y retomada, cancelar o cerrar
el juego a medio crear, un equipo que inunda la red de respuestas falsas y desactivar el mod con el juego abierto. **Todavía no se probó entre dos equipos distintos.**

## Para desarrollar

`compilar.ps1` compila las dos partes y deja el mod en `obra\Barotrauma LAN`; `dotnet test fuente\pruebas` pasa las pruebas
que no necesitan el juego. Hace falta el SDK de .NET 9. Lo demás, en `AGENTS.md`. La carpeta `guiones-0.1` es la
primera versión, hecha con guiones de Windows: ya no se usa ni se mantiene.

Mod de aficionados, sin relación con Undertow Games, FakeFish ni Daedalic Entertainment.
