# AGENTS.md — Barotrauma LAN (mod 1.0)

**Qué es:** el mod propio de Steven que añade «Partida LAN / VPN» al menú de Barotrauma. **Cuándo leerlo:** antes de tocar
`fuente\`, `paquete\` o de compilar. **Estado (2026-12-22):** funciona en el juego real 1.15.41 con dos copias a la vez en
un PC; sin probar entre dos equipos; sin publicar. **En pausa con dos casos en rojo: ver «Dónde se paró», al final.**

Para la gente está `README.md`. El juego real se maneja desde `..\Barotrauma Laboratorio` (leer su `AGENTS.md` primero).

> **Repositorio PÚBLICO:** https://github.com/StevenCarrilloLoor/juego-barotrauma-lan. Antes de cada `git push`,
> `revisar_secretos.py <esta carpeta> --todo` y `--historia` con salida 0. Nada de IP reales, id de ZeroTier, SteamID,
> nombres de amigos ni rutas de usuario; para ejemplos, `192.0.2.x` y `198.51.100.x` (reservadas para documentación).
> `.gitattributes` conserva CRLF en `.bat`, `.ps1` y `.txt`: no quitarlo.

## Órdenes

| Para | Orden (desde esta carpeta) | Debe salir |
|---|---|---|
| Compilar y montar el mod | `powershell -NoProfile -ExecutionPolicy Bypass -File compilar.ps1` | `Paquete 1.0.0 … obra\Barotrauma LAN` |
| Pruebas sin juego (`fuente\Comun`) | `dotnet test fuente\pruebas` | `Failed: 0` |
| Ponerlo en el laboratorio y abrir dos juegos | en el laboratorio: `"$PY" ensayos/lan_preparar.py` | `['c1', 'c2']` |
| Ver el panel en nueve tamaños y dos idiomas | en el laboratorio: `"$PY" ensayos/lan_vistas.py` (y `estados` para los avisos) | 18 líneas `BIEN`; capturas en `D:\BarotraumaLaboratorio\capturas-lan\vistas\` |
| Casos con dos juegos reales | en el laboratorio: `"$PY" ensayos/lan_casos.py <casos>` (lista en su cabecera) | `BIEN <caso>` y salida 0 |

## Mapa

| Dónde | Qué |
|---|---|
| `fuente\Comun\` | Sin nada del juego, con pruebas: `Protocolo` (anuncio por UDP), `Direcciones` (redes del PC, leer lo que se pega), `SondaPartida` (¿hay servidor en ese puerto?), `Cortafuegos` (solo lee el registro) |
| `fuente\Cliente\` | `Complemento` (arranque, parches), `Panel` (menú y panel), `Anfitrion` (crear), `Entrada` (unirse), `Buscador` (descubrir partidas), `Preferencias`, `Textos` |
| `fuente\Servidor\` | `Complemento` (solo actúa con `-barolan`) y `Respondedor` (contesta en UDP 27716) |
| `paquete\` | `filelist.xml`, `PluginInfo.xml`, `LEEME.txt` y textos. El español de España se genera del latinoamericano al compilar |
| `obra\` | Lo compilado. Fuera de git |
| `guiones-0.1\` | Primera versión, con guiones `.bat`. Retirada: no mantener ni recomendar |

## Cómo funciona

1. **Crear:** `Anfitrion` lanza el `DedicatedServer.exe` del propio juego (como «Hospedar servidor») con `-public false
   -ownerkey … -barolan`, espera a que conteste y entra por `127.0.0.1`. Al salir el anfitrión, el servidor se cierra solo.
2. **En el servidor**, con `-barolan`:
   - `RequireAuthentication=false` (el ajuste del juego para red local) y **sin iniciar Steam**: todos entran por el nombre.
     Si lo iniciara, quien tuviera Steam abierto entraría con su cuenta y otro día, sin él, perdería su personaje.
   - Ajustes, karma y vetados en ficheros propios (`serversettings_lan.xml`, `Data\karmasettings_lan.xml`,
     `Data\bannedplayers_lan.xml`; `Parches.FicherosPropios`); permisos sin leer ni guardar (`clientpermissions.xml` se guarda por nombre y otro día los heredaría cualquiera que entrase con el del anfitrión).
   - Si algo de esto no se puede aplicar, el servidor **se cierra con el código 71** y el cliente dice que el mod no vale
     para esa versión. Sin eso, el juego descarga el mod y abre un servidor normal que pisa los ajustes del jugador.
   - Cuando ya escucha, crea el objeto de Windows `Protocolo.Senal(pid)`. El cliente no entra sin verlo: que alguien conteste en
     el puerto no prueba que sea su servidor ni que lleve el mod. Si no aparece en 15 s, lo cierra, lo dice (`error.incompleto`) y
     repone `serversettings.xml`. Y si a la carpeta le falta `BarotraumaLAN.Servidor.dll`, lo dice sin arrancar nada.
   - Al dueño no se le pide su contraseña (comodidad: si falla, sigue) y se contesta a quien pregunta «¿hay partida?».
3. **Unirse:** `Buscador` pregunta en cada red (difusión, una a una en redes /24, las ya conocidas y los compañeros que
   dice `tailscale status`). La IP de una partida es la de quien contesta, nunca la que diga el mensaje. Topes contra quien
   conteste sin parar: 4 partidas por equipo, 60 en total, 300 respuestas en cola y la lista se repinta cada 250 ms.
4. **Un solo «Unirse»:** entra en la fila marcada o, si no hay ninguna, en la dirección escrita. Usar una quita la otra. Con una
   sola partida compatible sale ya marcada, salvo que se esté usando la casilla. Lo decide `Panel.Elegir` en cada fotograma.
5. Puertos: 27715 la partida (si está ocupado, el siguiente libre hasta 27734, sin usar 27716) y 27716 la búsqueda.

## Trampas ya pisadas

| Si haces esto | Pasa esto | Haz esto |
|---|---|---|
| Pedir servicios (`PluginServiceProvider`) en el constructor o en un campo | «Failed to find plugin data for the calling assembly» y el mod no carga | Pedirlos en `Init()` |
| Parchear con Harmony un método heredado (`ServerPeer<T>.ShouldAskForPassword`) | «You can only patch implemented methods» y el servidor se queda sin el mod | Parchear el tipo que lo declara (`ServerPeer`) |
| Serializar clases del mod con `JsonSerializer` | .NET guarda el tipo para siempre y, al desactivar el mod, el juego avisa de que no se descargó | Leer y escribir con `JsonObject`. Nada estático que guarde tipos del mod |
| Usar el estilo de fila `ListBoxElement` | La fila elegida no se distingue sobre negro | `ListBoxElementSquare` con `SelectedColor` propio |
| Preguntar a las direcciones por orden | 4 s perdidos por cada una que no contesta | `QuienContesta`: gana la primera que responda |
| Clasificar las redes por el rango de su IP | Se pierde una red de casa cuyo router reparte direcciones no privadas | Mirar el adaptador, no la IP (`Direcciones.Clasificar`) |
| Cerrar el servidor con `ChildServerRelay.AttemptGracefulShutDown` | El juego se queda congelado hasta 2 s | `Anfitrion.Abandonar` pide el cierre y lo vigila por fotogramas; `CerrarYa` (con espera) solo al salir del juego, quitar el mod u hospedar por la vía normal |
| Reconstruir el panel dentro del aviso de cambio de resolución | El marco aún tiene las medidas viejas: el contenido se coloca fuera y no se puede pulsar ni escribir | `Panel.Rehacer` lo apunta y se reconstruye en el fotograma siguiente |
| Quitar de la pantalla una caja de texto con el teclado cogido | Se queda con el teclado y las demás no reciben lo que se escribe | `SoltarTeclado()` (llama a `Deselect`) antes de rehacer o quitar |
| Dar un alto fijo a una fila con dos líneas | Con la letra grande de los ajustes del juego se cortan | Alto calculado con `LineHeight` de las dos fuentes |
| Llamar a `GUIListBox.Select` con la fila (un `GUIComponent`) | Encaja la versión que compara por `UserData`: no marca nada ni avisa, y «Unirse» lleva a un sitio distinto del que se ve | Pasar el dato: `lista.Select((object)id, …)` |
| Vaciar la lista con `lista.Content.ClearChildren()` | La lista recuerda como elegida una fila que ya no está | `lista.ClearChildren()` |
| Decidir qué fila está elegida solo al repintar | La única partida se queda sin elegir y «Unirse» apagado hasta que cambie algo en la red | `Elegir` en cada fotograma |
| Dejar el teclado en la casilla al conectar | El Enter que cierra «No contesta nadie» vuelve a buscar | `direccion.Deselect()` en `Conectar` |
| Esperar `ResolutionChanged` al cambiar solo el tamaño de letra | El juego no lo lanza | `Actualizar` compara `TextScale` |
| Un fallo dentro de `Panel.Actualizar` | Cierra el juego entero (corre en cada fotograma) y al reabrir el juego señala al mod | Nada de `!` sobre algo que pueda faltar con el panel abierto |
| Dejar colgado de `GUI.PauseMenu` un botón del mod | El juego guarda ese menú aunque esté cerrado: al desactivar el mod sale «the code in the following mods still hasn't unloaded» | Quitarlo en `Dispose` (`BotonInvitar`) |
| Recibir UDP con un búfer menor que el datagrama | Windows da error y la pausa de 50 ms deja sin sitio a las respuestas buenas | Búfer de 65536 |
| Contar el ping como cambio de la lista | Se rehacen las filas a cada ronda y se pierde el clic que caiga en medio | Solo repintar por lo que se ve |
| Tirar el `Cambio` que devuelve `Buscador.Recoger` | Avisa una sola vez: la lista se queda con una fila muerta | Sumarlo a `porPintar` |
| Publicar una compilación nueva | El juego vuelve a enseñar el aviso de código a cada usuario (compara la huella) | Decirlo en las notas. **Nunca** escribir en `Data\approvedassemblies.xml` por él |

## Comprobado y sin comprobar

MEDIDO el 2026-12-22 (juego 1.15.41, sin Steam, c1 y c2 en un PC, clics simulados dentro del juego): crear en 6–8 s;
verla en la lista en menos de 2 s; entrar por la lista en 0,3 s y por cada dirección del equipo (red local, ZeroTier, Radmin,
Tailscale) en 0,6 s; contraseña mala y buena; dirección que no contesta (aviso a los 5 s); nombre repetido; sala llena;
cancelar mientras crea (0,17 s, sin congelar); los dos puertos ocupados; veinte partidas con nombres y datos hostiles; un
equipo que contesta miles de veces; ronda; salir y volver a entrar con la ronda empezada; cierre del anfitrión; campaña
guardada, todo cerrado y retomada con cada uno su personaje; entrar en otra partida mientras se crea una; cerrar el juego a
medio crear (sin servidor huérfano); un servidor donde el mod no puede cargar; ajustes y permisos normales intactos;
desactivar y reactivar el mod con el juego abierto; un servidor normal del juego con el mod puesto
(sigue exigiendo Steam, no contesta al buscador y al salir se va a donde manda el juego); lo que se ve elegido es a donde lleva
«Unirse» aunque la lista cambie; cambiar la resolución y el tamaño de letra con el panel abierto (de 1024×576 a 2560×1440 y
ultrapanorámica, letra hasta 150 %, inglés y español): nada se corta ni se sale y lo escrito se conserva.

LEÍDO, sin medir: que quien tiene Steam abierto entra igual (el servidor no tiene con qué comprobar su boleto y lo trata por el
nombre). Lo impide la decisión de Steven de probar «por ahora» sin Steam.

Riesgo aceptado: en la misma red, alguien puede anunciar una partida haciéndose pasar por otra. No hay a quién preguntar quién es
quién sin Steam; está dicho en `README.md`, «Seguridad».

SIN COMPROBAR: dos equipos distintos (y por tanto la difusión y el cortafuegos de verdad); el botón
«Copiar direcciones» (escribiría en el portapapeles de Steven); Hamachi y otras VPN; Linux y macOS (el mod es solo Windows).

## Antes de publicar

- Instalador `.exe` con logo (regla de Steven: instalarlo es más que copiar una carpeta). Que **no** acepte por el usuario el
  aviso de código del juego.
- Diseño aprobado por Steven con `/design`.
- Prueba entre dos equipos.

## Dónde se paró (2026-12-22, 13:46, pausa pedida por Steven)

Una revisión independiente del código dio 8 fallos menores, todos confirmados. Arreglados en esta compilación (la instalada en s1, c1 y c2):
servidor sin su DLL, karma y vetados compartidos, botón que impedía descargar el mod, paquetes enormes, ping, `Recoger`, puerto cogido por otra copia
del juego y nombre cambiado fuera del panel.

| Caso del laboratorio | Con los arreglos |
|---|---|
| `sin_pieza`, `sin_steam`, `desactivar`, `enormes`, `ping` | BIEN; con la versión anterior los cinco fallaban |
| `nombre_cambiado` | **MAL**: «sale el nuevo: false». SUPUESTO: la prueba no llega a salir del panel (`Visible` sigue en true), y el nombre se relee al volver a abrirlo. Comprobarlo yendo de verdad al explorador de servidores |
| `nombre` (corrido justo después) | **MAL**: en 20 s no llegó «el rechazo». Antes de estos arreglos pasaba. Causa SIN averiguar: correrlo solo, recién abiertos los juegos, para saber si es arrastre del caso anterior o un fallo de `Panel.TomarNombre` / `Entrada.Entrar`, que cambiaron |
| Los demás casos y `lan_vistas.py` | BIEN antes de estos arreglos; **sin repetir** después. El puerto cogido por otra copia y `Recoger` no tienen prueba propia |

Para retomar, desde `..\Barotrauma Laboratorio` (Git Bash):

```bash
export PYTHONIOENCODING=utf-8 PYTHONUNBUFFERED=1 PY=/d/BarotraumaLaboratorio/venv/Scripts/python.exe
"$PY" ensayos/lan_preparar.py --misma && "$PY" ensayos/lan_casos.py nombre
```

Después, en este orden: arreglar esos dos; la batería entera y `lan_vistas.py`; `revisar_secretos.py` y `git push` de los dos repositorios (hay commits
locales sin subir); informe a Steven con el encargo de `/design` (`diseno\ENCARGO.md`, cambiando `<RUTA COMPLETA DE ESTE PROYECTO>`; las capturas ya
son las nuevas); mover el proyecto a `Juegos\Barotrauma\Mods\` con la sesión de GitHub y carpetas; preguntar por la licencia.
