# AGENTS.md — Barotrauma LAN (mod 1.0)

**Qué es:** el mod propio de Steven que añade «Partida LAN / VPN» al menú de Barotrauma. **Cuándo leerlo:** antes de tocar
`fuente\`, `paquete\`, `instalador\` o de compilar. **Estado (2026-12-22):** funciona en el juego real 1.15.41 con dos copias a la vez en
un PC (29 de 29 casos y 18 de 18 vistas, con el panel nuevo); con instalador propio, puesto en el juego de Steven y **publicado (1.0.0)** en Releases; entre dos equipos por VPN, entrar en la sala funciona y falta jugar una ronda. Lo siguiente: «Qué falta», al final.

Para la gente está `README.md`. El juego real se maneja desde `..\Barotrauma Laboratorio` (leer su `AGENTS.md` primero).

> **Repositorio PÚBLICO:** https://github.com/StevenCarrilloLoor/juego-barotrauma-lan. Antes de cada `git push`,
> `revisar_secretos.py <esta carpeta> --todo` y `--historia` con salida 0. Nada de IP reales, id de ZeroTier, SteamID,
> nombres de amigos ni rutas de usuario; para ejemplos, `192.0.2.x` y `198.51.100.x` (reservadas para documentación).
> `.gitattributes` conserva CRLF en `.bat`, `.ps1` y `.txt`: no quitarlo.

## Órdenes

| Para | Orden (desde esta carpeta) | Debe salir |
|---|---|---|
| Compilar y montar el mod | `powershell -NoProfile -ExecutionPolicy Bypass -File compilar.ps1` | `Paquete 1.0.0 … obra\Barotrauma LAN` |
| Compilar el instalador (después del mod: usa el que haya en `obra\Barotrauma LAN`) | `powershell -NoProfile -ExecutionPolicy Bypass -File instalador\compilar.ps1` | la autoprueba en verde e `Instalador 1.0.0 … obra\Barotrauma-LAN-Instalar.exe` |
| Pruebas del instalador, con juegos de mentira en `%TEMP%` | `dotnet test instalador\pruebas` | `Failed: 0` |
| La ventana, pulsada por código sobre juegos de mentira (escritorio de Windows aparte: ni se ve ni quita el foco) | `& "obra\Barotrauma-LAN-Instalar.exe" --recorrido obra\ventana\recorrido` | salida 0; en `recorrido.txt`, 116 `BIEN` y `RECORRIDO: TODO BIEN` |
| Ver sus 42 pantallas | `& "obra\Barotrauma-LAN-Instalar.exe" --captura <carpeta> [100\|150\|200] [ancho alto]` (y `--fotogramas <carpeta>` para el movimiento) | `TODO CABE` en `medidas.txt` a 900×660 |
| Pruebas sin juego (`fuente\Comun`) | `dotnet test fuente\pruebas` | `Failed: 0` |
| Ponerlo en el laboratorio y abrir dos juegos | en el laboratorio: `"$PY" ensayos/lan_preparar.py` | `['c1', 'c2']` |
| Ver el panel en nueve tamaños y dos idiomas | en el laboratorio: `"$PY" ensayos/lan_vistas.py` (y `estados` para los avisos) | 18 líneas `BIEN` (`estados`: 19); capturas en `D:\BarotraumaLaboratorio\capturas-lan\vistas\` |
| El instalador contra el juego real, con una sola copia (2 min) | en el laboratorio: `"$PY" ensayos/lan_instalador.py` | 10 `BIEN`, `TODO BIEN` y salida 0; deja c1 cerrada y con el mod |
| Casos con dos juegos reales | en el laboratorio: `"$PY" ensayos/lan_casos.py <casos>` (lista en su cabecera) | `BIEN <caso>` y salida 0 |

## Mapa

| Dónde | Qué |
|---|---|
| `fuente\Comun\` | Sin nada del juego, con pruebas: `Protocolo` (anuncio por UDP), `Direcciones` (redes del PC, leer lo que se pega), `SondaPartida` (¿hay servidor en ese puerto?), `Cortafuegos` (solo lee el registro) |
| `fuente\Cliente\` | `Complemento` (arranque, parches), `Panel` (menú y panel), `Aviso` (todos los cuadros del mod), `Piezas` (rótulos, cajas y botones comunes), `Anfitrion` (crear), `Entrada` (unirse), `Buscador` (descubrir partidas), `Preferencias`, `Textos` |
| `fuente\Servidor\` | `Complemento` (solo actúa con `-barolan`) y `Respondedor` (contesta en UDP 27716) |
| `paquete\` | `filelist.xml`, `PluginInfo.xml`, `LEEME.txt` y textos. El español de España se genera del latinoamericano al compilar |
| `instalador\` | `Motor` (todo lo que lee y escribe en disco, sin ventana), `Ordenes` (`--estado`, `--instalar`, `--desinstalar`, `--buscar`, `--autoprueba`) y la ventana «La esclusa»: `Vistas` (qué se enseña en cada estado, el único sitio con textos), `Guion` (qué pasa al pulsar), `Ventana`, `Escena` (el dibujo), `Movimiento`, `Maqueta` y `Medidas` (dónde va cada cosa), `Piezas`, `Pincel`, `Letras`; y sus pruebas: `Ensayo`, `Recorrido`, `Tropiezos`. .NET Framework 4.8, un solo exe con el mod dentro |
| `recursos\` | `logo.ico` y sus dibujos en `logo\`; las letras del instalador en `letras\`, con su licencia OFL |
| `diseno\` | Encargo de la ventana del instalador: estados, textos y movimiento |
| `obra\` | Lo compilado y las capturas de los dos lienzos. Fuera de git |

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
3. **Unirse:** `Buscador` pregunta en cada red (difusión, una a una en redes /24, las ya conocidas, las que están en la lista
   y los compañeros que dice `tailscale status`, que se repite cada 30 s y al pulsar Actualizar). La IP de una partida es la de
   quien contesta, nunca la que diga el mensaje. Topes contra quien conteste sin parar: 4 partidas por equipo, 60 en total, 300 respuestas en cola y la lista se repinta cada 250 ms.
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
| Dar por viva una partida porque conteste por otra red | La fila se queda para siempre con la dirección muerta y «Unirse» no entra | `VistaMs` es solo de `Direccion`; a los 6 s callada, pasa a la que conteste |
| Fiarse de que el juego limpia `GameMain.Client` al rechazar una partida llena | Lo deja puesto, sin conexión (cuenta con que se salga de su explorador): los botones del panel se ven encendidos y no hacen nada | `Entrada.SinPartida` lo suelta cuando ya no hay cuadro ni cola |
| Dejar que el juego acabe solo con la cola de una partida llena | Si el anfitrión la cierra, la cola sigue llamando y a los 200 s echa al jugador de la partida siguiente (LEÍDO; que sigue viva, medido) | `Entrada.YaVolvio` para `WaitInServerQueue` |
| Encontrar una partida barriendo la red y no volver a preguntarle | Si el punto de acceso no pasa la difusión, se va de la lista a los 9 s | `Buscador.vistas`: a las de la lista se les pregunta en cada ronda |
| Cambiar solo `MultiplayerPreferences.PlayerName` | El explorador del juego tiene su casilla propia y, al pasar por allí, escribe con ella el nombre: el jugador perdería su personaje de la campaña | `TomarNombre` pone también `ServerListScreen.ClientNameBox` |
| Proteger los ajustes solo en el servidor | Al cerrar los ajustes con karma «Personalizado», el cliente escribe `Data\karmasettings.xml` | `Parches.KarmaDeSiempre` |
| Abrir los zócalos solo cuando cambia la lista de redes | Si el de una VPN recién encendida falla, no se reintenta | `Ronda` abre en cada vuelta los que falten |
| Tirar el `Cambio` que devuelve `Buscador.Recoger` | Avisa una sola vez: la lista se queda con una fila muerta | Sumarlo a `porPintar` |
| Abrir un aviso con `new GUIMessageBox` | Es medio transparente: los textos del panel se leen por detrás | `Aviso`, que pone un fondo opaco. `lan_vistas.py estados` lo comprueba por píxeles |
| Dar un alto a botones y casillas del juego | Su estilo lo fija según la pantalla y se ignora | `Piezas.AltoLibre` |
| Poner color dentro de un texto que lleva un nombre ajeno | El nombre puede traer marcas de color del juego | `OverrideRichTextData` por posición (`Panel.PintarDestino`) |
| Publicar una compilación nueva | El juego vuelve a enseñar el aviso de código a cada usuario (compara la huella) | Decirlo en las notas. **Nunca** escribir en `Data\approvedassemblies.xml` por él |
| Pulsar «Cancelar» en el aviso de código (MEDIDO en c1 el 2026-12-24) | El juego sigue esa sesión sin **ningún** mod, tampoco los ajenos. Cerrarlo sin guardar nada no cambia la lista y vuelve a preguntar; aplicar cualquier ajuste guarda `<regularpackages />` y se pierde entera | Es del juego, no del mod. Está en `README.md`; en la próxima versión, decirlo también en `paquete\LEEME.txt` y en el paso 1 de «Listo para jugar» |

## El instalador (`instalador\`)

- **Qué cambia en el juego:** la carpeta `LocalMods\Barotrauma LAN` y nuestra línea en `<regularpackages>` de `config_player.xml`. Lo demás de ese archivo
  queda byte a byte igual; poner y quitar lo devuelve idéntico. Copia previa en `<juego>\Respaldos-BarotraumaLAN\<fecha>\` (las cinco últimas).
- **Todo o nada:** ensaya permisos, espacio y archivos ocupados antes de tocar nada; si falla a mitad, deshace. `Fallo.SinDeshacer` dice lo que no pudo devolver.
- `Mirar`, `--buscar` y `--estado` solo leen: se pueden usar contra el juego real. `Mirar` también puede lanzar `Fallo`.
- `Instalar` y `Desinstalar`, fuera del hilo de la ventana. `Paso.Total` es el número real de pasos (hoy 9: ocho archivos y la línea).

| Si haces esto | Pasa esto | Haz esto |
|---|---|---|
| Crear `config_player.xml` en un juego sin estrenar | Al abrirlo pregunta el idioma y guarda la lista de mods vacía: el mod desaparece sin avisar (`GameMain.cs:496-530`, LEÍDO) | Copiar solo la carpeta; `Mirar` sigue en `NuncaAbierto` hasta que haya idioma |
| Dejar la línea del mod dos veces | El juego aborta la carga y desactiva todos los mods (`ContentPackageManager.cs:220-230`, LEÍDO) | Contar como `Apagado`; `Instalar` deja una |
| Unir `D:` con `steamapps` | Busca en la carpeta del instalador, no en la raíz del disco | `D:\` conserva su barra |
| Copiar a los respaldos con la ruta entera | Con el juego a más de 141 letras no se podía actualizar ni quitar | Rutas largas en la copia. Tope medido para instalar: 185 letras; quitar, siempre |
| Abrir el `.exe` sin órdenes para probarlo | Sale en la pantalla de Steven y puede quitarle el foco | `--recorrido` y `--captura` |
| Hacer algo pendiente («en cuanto se cierre el juego») sin mirar si se cambió de carpeta | Instala o quita en la que se dejó | `Guion.Elegir` y `Comprobar` sueltan `Pendiente` |
| Dejar pulsable un botón que acaba de cambiar de función | Un doble clic en «Ver detalles» copiaba encima de lo que la persona tuviera copiado | `Ventana.Bloquear`: 500 ms |
| Tocar una carpeta de red desde el hilo de la ventana | 21 s parada si el equipo no contesta | Todo por `Task.Run`; a los 400 ms sale «Mirando esa carpeta» |
| Descartar una revisión porque ya hay otra en marcha (`Guion.Latido`) | Se volvía a la ventana y seguía «Listo para jugar» con un archivo borrado; en `--recorrido`, solo fallaba con el equipo cargado | Apuntarla (`otraVez`) y hacerla al acabar |
| Medir con el reloj en `--recorrido` | Falla con el equipo cargado sin que haya fallo | Que la prueba diga cuándo contesta lo lento (`SemaphoreSlim`) |
| Un fallo nuevo en `Motor` con `Motivo.Otro` | La ventana dice «No sabemos por qué» | Un `Motivo` propio y su frase en `Vistas.Causa` |

Añadido a lo aprobado: el botón «Mejor no», para arrepentirse de desinstalar mientras se espera a que se cierre el juego, y las pantallas que faltaban en el
encargo (carpeta que tarda, faltó el idioma, otra ventana, enlace, la ventana falló).

Sin resolver: la búsqueda del juego al abrir no tiene tope de tiempo; archivos del mod en solo lectura (dice que no hay permiso y no cambia nada) y el mismo mod copiado a mano con otro nombre de carpeta (no se detecta).

Conocido, para la próxima versión: con un salto de línea dentro de una etiqueta de cierre (`</b` + salto + `>`) justo en el borde de 4096 letras, el lector de .NET da mal la
línea y la columna, y `Ajustes.Situar` no encuentra la etiqueta. **Se niega y no escribe nada.** MEDIDO el 2026-12-23 sobre el `Motor.cs` publicado, en memoria: con la forma que escribe
el juego (el `config_player.xml` de Steven desplazado letra a letra, 13.200 casos), ninguno; con ese salto puesto a propósito, 6 de 18.000; al azar, 7 de 24.000; daño, ninguno. A veces
sale como `XmlException` o `ArgumentOutOfRangeException` sin traducir (desde `Revisado`), y la ventana dice «No sabemos por qué» en vez de culpar a los ajustes. Arreglo: situar
sobre una copia con cada salto cambiado por un espacio (mismo largo, una sola línea) y traducir ahí la excepción. Quien lo cuente antes: que abra y cierre el juego, que reescribe el archivo.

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

Instalador, MEDIDO el 2026-12-22: 106 pruebas; 42 cambios a propósito en el código, cazados los 42; 30.000 ajustes al azar sin daño; 75 cortes a media
instalación, siempre recuperable; `--buscar` y `--estado` contra el juego real de Steven lo encuentran y no cambian nada. En una copia
(`lan_instalador.py`): el juego carga el mod con los ajustes que deja el instalador, crea partida, lo conserva al reescribir sus ajustes y, desinstalado, abre sin
el botón ni avisos; con el juego abierto, ni instala ni desinstala.

SIN COMPROBAR: del instalador, «Jugar», el portapapeles y el selector de carpetas reales, dos monitores con escalas distintas, lector de pantalla, Windows 10 y el
aviso de SmartScreen. Del mod, una ronda y una campaña entre dos equipos, y si allí la partida sale sola en la lista (difusión); el botón
«Copiar direcciones» (escribiría en el portapapeles de Steven); Hamachi y otras VPN; Linux y macOS (el mod es solo Windows).

## Publicar una versión

El camino que pidió Steven (22-dic-2026): le pasa a su amigo el enlace del repositorio, descarga el `.exe` y lo abre. Por eso el nombre no lleva espacios (GitHub
los cambia por puntos) y `README.md` enlaza a `releases/latest/download/<archivo>`: **no cambiar los nombres de los dos archivos** ni marcarla como preliminar (`latest` la ignora).

1. Subir `Version` en `fuente\Directory.Build.props` (el instalador la lee de ahí), **aunque solo cambie un texto del mod**: con el mismo número, a quien ya lo tiene le sale
   «Al mod le faltan archivos» y no «Hay una versión nueva». Compilar el mod y luego el instalador; pruebas del motor, `--recorrido` y, si cambió
   el mod, los casos del laboratorio.
2. `git push` con `revisar_secretos.py` delante. `obra\` no se revisa sola: buscar en los dos archivos el nombre de usuario y las rutas de este PC.
3. `gh release create v<versión> obra/Barotrauma-LAN-Instalar.exe obra/Barotrauma-LAN-a-mano.zip --target main --title "Barotrauma LAN <versión>" --notes-file <notas>`: notas con
   qué cambia, que el juego volverá a pedir permiso, lo que no se probó y el SHA-256 del `.exe`.
4. Comprobarlo como lo hará su amigo: bajar los dos enlaces de `README.md` sin sesión, comparar la huella y pasar `--autoprueba` al archivo bajado.
5. Ponerla en el juego de Steven (cerrado) con `--instalar <juego>`, decírselo y, en el laboratorio, `lab.py centinela --base`.
6. Mirar el análisis de SonarCloud, que corre solo en cada `push`: `gh api repos/StevenCarrilloLoor/juego-barotrauma-lan/commits/main/check-runs`.
   Solo lee PowerShell y XML (medido el 22-dic-2026): su visto bueno no dice nada del C#.

El `.exe` y el zip salen idénticos byte a byte al compilar un clon limpio (`.gitattributes` fija los saltos de línea).

El instalador no acepta por el usuario el aviso de código del juego, y así se queda. Un cambio visual grande vuelve a pasar por `/design`.

## Qué falta (2026-12-22, tarde)

Hecho hoy: dos revisiones independientes del código y todos sus fallos confirmados, arreglados y con su caso en el laboratorio. Los dos rojos de la
pausa (`nombre` y `nombre_cambiado`) eran de las pruebas. Batería entera y vistas repetidas sobre la última compilación: todo BIEN.

En este orden:

1. **Panel del juego: HECHO** (22-dic-2026) según el lienzo aprobado (capturas en `obra\lienzo-panel\`); revisado por quien no lo escribió, 29 casos y 18 + 19
   vistas bien sobre la última compilación.
2. **Instalador: HECHO** (22-dic-2026) según la dirección A, «La esclusa»: motor (106 pruebas) y ventana (116 pasos), revisados por quien no los escribió.
   Capturas de la última compilación en `obra\ventana\`; el dibujo, en `obra\lienzo-instalador\`.
3. **Instalado en el juego de Steven: HECHO** (22-dic-2026, 19:16) con ese instalador: cambió solo `config_player.xml` (cinco líneas), más los ocho archivos del
   mod y la copia previa. A las 20:53, los archivos de la 1.0.0 publicada (solo cambiaron cuatro de texto). A las 21:13 lo abrió y aceptó el aviso de código.
4. Prueba entre dos equipos: **entrar, HECHO** (22-dic-2026, 21:14, juego real de Steven con Steam): aceptó el aviso de código, creó la partida, Windows quedó con permiso para
   `DedicatedServer` en redes privadas y públicas, y otro PC entró en la sala por ZeroTier (visto en `ServerLogs`; estuvo 35 s y no se empezó ronda). Falta: ronda, campaña, si le
   salió sola en la lista o pegó la dirección, y «Copiar direcciones».
5. **Publicado: HECHO** (22-dic-2026): [v1.0.0](https://github.com/StevenCarrilloLoor/juego-barotrauma-lan/releases/tag/v1.0.0), bajado sin sesión y comprobado. Un lector sin contexto
   recorrió la página antes y se corrigió lo que lo paraba. Falta la licencia (decide Steven). Los guiones `.bat` de la 0.1 se borraron el 22-dic-2026 con su sí:
   confundían a quien llegaba. Están en el historial, hasta el commit `2730272`.
6. Mudar el proyecto a `Juegos\Barotrauma\Mods\` con la sesión de GitHub y carpetas.

Sin caso propio: reintentar el zócalo de una VPN recién encendida (habría que apagar y encender la de Steven). Conocido y sin arreglar: si otra copia del
juego coge el puerto justo al crear, sale el aviso del juego «The server process has crashed»; a la segunda se crea (`puerto_robado`). Y quien entre en
una partida LAN por la conexión directa del explorador del juego, no por el panel, y cambie el karma «Personalizado», escribe el suyo de siempre.
