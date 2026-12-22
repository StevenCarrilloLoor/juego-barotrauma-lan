# Encargo del instalador «Barotrauma LAN - Instalar.exe»

**Qué es:** el encargo completo de la ventana del instalador (estados, textos, tres direcciones, movimiento). **Cuándo leerlo:** antes de tocar
`instalador\Ventana.cs`. **Estado (2026-12-22):** dibujado y APROBADO: Steven eligió la A, «La esclusa». Leer también «Cambios hechos al dibujarlo», al final: manda. Los textos y los estados ya valen
para programar: salen del contrato de `instalador\Motor.cs`.

```
/design Instalador de un mod para el videojuego Barotrauma: una ventana de Windows que lo encuentra, instala el mod «Partida LAN / VPN», lo deja activado y abre el juego.

PARA QUIÉN: jugadores que no saben qué es un mod ni una carpeta de juego. Lo abren una vez para instalar y otra, semanas después, para actualizar o quitarlo.
TAREA PRINCIPAL: pulsar un botón y acabar jugando con sus amigos. Lo primero que se ve: en qué estado está y el único botón que toca pulsar.

FORMATO QUE NO SE TOCA
- Ventana de Windows 10 y 11 (C#, WinForms, .NET Framework 4.8). Nace a 900×660, mínimo 760×560. Se ve bien al 100, 150 y 200 % de escala y en un portátil de 1366×768.
- Todo se dibuja con polígonos, líneas, arcos, degradados lineales y formas translúcidas. No hay desenfoque, sombras difusas, vídeo ni imágenes sacadas del juego.
- Un solo tema. En español. Letras libres: las del propio juego son Bebas Neue (títulos y botón principal) y Exo 2 SemiBold (el resto).
- Una sola ventana que cambia de estado: sin asistente de «Siguiente», sin pestañas.
- UN botón principal por estado, siempre en el mismo sitio, y como mucho dos discretos.

FUNCIONES QUE SE CONSERVAN
Encontrar el juego solo · elegir la carpeta o pegar la ruta · instalar, activar, reparar y actualizar (mismo botón, otro verbo) · desinstalar · jugar · ver y copiar los detalles de un fallo · «Cómo se juega» (abre el LÉEME).
La carpeta del juego se ve siempre abajo, con «Cambiar», salvo mientras instala.

ESTADOS (son los reales; diséñalos todos). «Título» / «frase» / [botón principal] · discretos
 1. Buscando: «Buscando tu Barotrauma» / «Un momento.»
 2. No aparece: «¿Dónde está Barotrauma?» / «No lo encontramos en este equipo. Dinos en qué carpeta está.» / [Elegir la carpeta] · Debajo, tres pasos: 1. Abre Steam. 2. Clic derecho en Barotrauma > Administrar > Ver archivos locales. 3. Copia la ruta de esa ventana y pégala aquí.
 3. Carpeta equivocada: «Ahí no está Barotrauma» / «La carpeta buena tiene dentro Barotrauma.exe.» / [Elegir otra carpeta]
 4. Falta el mod: «Falta instalar el mod» / «Con él juegas con tus amigos por la red de casa o por una VPN.» / [Instalar] · Nota: «Solo añade una carpeta y la activa. No reemplaza ningún archivo del juego.»
 5. Juego abierto: «Cierra Barotrauma primero» / «Guarda tu partida y ciérralo. En cuanto se cierre, seguimos.» / sin botón principal: «Esperando a que se cierre…»
 6. Instalando: «Instalando el mod» / «7 de 12 comprobados» (el número es real: un archivo copiado y verificado cada vez) / sin botones.
 7. Listo: «Listo para jugar» / «Tus amigos también necesitan este mod y la misma versión del juego.» / [Jugar] · Desinstalar, Cómo se juega · Debajo, tres pasos: 1. La primera vez, el juego avisa de que el mod lleva código. Si te fías, pulsa «Entiendo los riesgos y quiero activar las modificaciones.» 2. En el menú, entra en Multijugador > Partida LAN / VPN. 3. Crea tu partida o elige la de tu amigo.
 8. Apagado: «El mod está apagado» / «Está instalado, pero el juego no lo tiene activado.» / [Activar] · Desinstalar
 9. Incompleto: «Al mod le faltan archivos» / «A veces los borra un antivirus. Al repararlo vuelven a su sitio.» / [Reparar] · Desinstalar
10. Actualizar: «Hay una versión nueva» / «Tienes la 1.0.0 y aquí viene la 1.1.0. Tus campañas no se tocan.» / [Actualizar] · Jugar sin actualizar, Desinstalar
11. Ya hay una más nueva: «Ya tienes una más nueva» / «Tienes la 1.2.0 y este instalador trae la 1.1.0. No hay nada que hacer.» / [Jugar]
12. Juego sin estrenar: «Abre Barotrauma una vez» / «Todavía no ha creado sus ajustes. Ábrelo, ciérralo y vuelve aquí.» / [Abrir Barotrauma]
13. Aviso que acompaña a 4, 7 y 10: «Tu juego es la 1.16.0.0 y el mod se probó con la 1.15.41.0. Puedes instalarlo: si no le sirve, el juego lo dirá.»
14. Quitar, antes de hacerlo: «¿Desinstalar el mod?» / Se quita: la opción «Partida LAN / VPN». Se queda: tu juego, tus campañas y tus otros mods. / [Dejarlo puesto] · Desinstalar
15. Quitado: «El mod ya no está» / «Tu juego y tus campañas siguen igual.» / [Cerrar] · Volver a instalarlo
16. No se pudo, sin daño: «No se pudo instalar el mod» / «Tu juego quedó como estaba.» + la causa en una frase: Windows no deja escribir en esa carpeta · otro programa está usando un archivo · no queda espacio en el disco · los ajustes del juego no se pueden leer · este instalador llegó dañado, descárgalo otra vez / [Reintentar] · Ver detalles
17. Quedó a medias: «Quedó a medias» / «Dos archivos no volvieron a su sitio. Reintenta: suele bastar.» / [Reintentar] · Ver detalles
18. Se está abriendo: «Barotrauma se está abriendo» / «Puedes cerrar esta ventana.» / [Cerrar]
Caso feo: ruta de 140 letras, letra de Windows al 200 % y causa del fallo en dos líneas.

DATOS DE EJEMPLO (inventados con forma real)
Carpeta: D:\Juegos\SteamLibrary\steamapps\common\Barotrauma · versión del juego 1.15.41.0 · versión del mod 1.0.0.

DIRECCIONES (dibuja las tres sobre el estado 6 «Instalando» y el 7 «Listo»; después, la elegida entera)
A. LA ESCLUSA (la que recomiendo). La cámara de entrada de un submarino, cortada de perfil. Tu amigo, con traje de buzo, espera dentro con el agua hasta arriba; tú estás al otro lado de la puerta. Con cada archivo comprobado baja el agua. Al terminar, la puerta se abre, entra la luz cálida del interior y los dos quedan juntos: eso es lo que hace el mod, dejar entrar a tus amigos.
   Falta: agua hasta arriba, puerta cerrada, luz fría. En marcha: el agua va por donde va el trabajo, con marcas en la pared. Listo: seco, puerta abierta, dos personas. Fallo: el agua se queda donde estaba, luz roja fija, puerta cerrada. Sin saber dónde está el juego: la cámara a oscuras y vacía.
   Fondo verde azulado muy oscuro #10231F, agua #1F6F73, luz cálida #F2B544 para lo vivo y el botón, crema #E4D9A7 para el texto, verde #9AD5A3 para lo comprobado, rojo #F56969. Franjas negras y amarillas solo en el canto de la puerta. Bebas Neue y Exo 2.
B. EL CUADRO DE CONEXIONES. De frente, la caja eléctrica del submarino con la tapa quitada. A la izquierda el borne «Tú», a la derecha «Tus amigos», y los cables sueltos en medio. Cada archivo comprobado atornilla un cable. Listo: todos puestos y la lámpara encendida. Fallo: un cable con la punta quemada y la lámpara roja. Metal gris verdoso de tono medio, cables de color, letras de plantilla.
C. LA LISTA DE TRIPULACIÓN. Un papel sujeto a una tabla, con las líneas del trabajo. Cada archivo comprobado marca una; al final, un sello enorme «A BORDO». Fallo: sello rojo «SIN ZARPAR» y la línea que falló, tachada. Fondo claro de papel, tinta oscura y naranja, títulos con Special Elite.

MOVIMIENTO de la A, de «Instalando» a «Listo» (interrumpible; lo dispara el trabajo real, nunca un reloj)
  0 ms  título, frase y botón «Jugar» ya son los de «Listo»
  0     agua: del último nivel a cero, 540 ms · dice: último archivo comprobado
  540   puerta: cerrada → abierta, 360 ms · dice: ya pueden entrar
  900   tu amigo cruza y se queda a tu lado, 420 ms · dice: para qué sirve el mod
Mientras instala, cada archivo baja el agua su parte en 240 ms. En un fallo solo cambia la luz, 260 ms, y todo queda quieto. Con los efectos de Windows desactivados, todo salta al final.

LOGO: el objeto de la dirección elegida reducido a dos formas, que se reconozca a 16 píxeles. Dibuja aparte 16 y 24.

LO QUE NO QUIERO
Un pasillo con lámparas (ya es de otro mod mío) · un radar o sónar girando · tarjetas redondeadas con sombra · fondo gris o casi negro sin luz · cinco botones iguales · emojis · barra de progreso suelta · texto que explique el diseño · palabras como «ruta de instalación», «directorio», «config», «DLL» o «servidor».

ENTREGA: las tres direcciones; de la elegida, los 18 estados a 900×660, «Listo» y «No se pudo» a 760×560, los cinco momentos de la animación, el logo, y colores, tamaños y espacios exactos.
```

## Lo que el encargo da por hecho
- **La esclusa y no otra cosa:** contesta sola a «falta, en marcha, listo y roto», y su imagen final es la promesa del mod. Descartadas por obvias: sónar,
  silueta del submarino, volante de una escotilla. Descartada por repetir «La luz» de Escape the Backrooms: ventanas que se encienden.
- **El título «Listo para jugar» manda sobre el aviso de versión (13):** avisa, no impide, igual que el motor.
- **El aviso de código lo acepta la persona dentro del juego.** El instalador lo anuncia con sus palabras exactas (`codemodwarning.accept` del juego) y nunca
  escribe `Data\approvedassemblies.xml`.

## Cambios hechos al dibujarlo (2026-12-22, tras una revisión independiente). Mandan sobre lo de arriba

Pendientes del sí de Steven, como el resto del dibujo. Lo dibujado y sus medidas: `obra\lienzo-instalador\` (capturas y fuente).

| Estado | Cambio | Por qué |
|---|---|---|
| 1 Buscando | Una linterna recorre la cámara a oscuras; abajo, «Mirando en las carpetas de Steam» | Parecía apagado o colgado |
| 2 y 3 | La casilla dice «Pega aquí la ruta: se comprueba sola»: al pegar una carpeta buena se pasa de estado sin pulsar nada | El único botón es «Elegir la carpeta» y no se sabía qué hacer tras pegar |
| 3 Carpeta equivocada | Conserva los tres pasos del 2 | Desaparecían justo al equivocarse |
| 10 Actualizar | Agua a 2/12, no llena | El mod funciona; se confundía con «Falta el mod» |
| 14 ¿Desinstalar? | Al cambiar de estado, los botones no responden 500 ms | «Desinstalar» y su confirmación están en el mismo sitio: un doble clic lo quitaba |
| 16 No se pudo | Cada causa dice qué hacer. Permiso: «Windows no deja escribir en esa carpeta. Cierra esta ventana y ábrela con clic derecho > Ejecutar como administrador.» · Archivo ocupado: «Otro programa está usando un archivo del mod. Suele ser el antivirus: espera a que termine de revisarlo y pulsa Reintentar.» · Espacio: «No queda espacio en el disco. Libera un poco y pulsa Reintentar.» · Ajustes: «Los ajustes del juego no se pueden leer. Abre Barotrauma, ciérralo y pulsa Reintentar.» · Dañado: «Este instalador llegó dañado. Descárgalo otra vez.» | Solo con la causa, Reintentar volvía al mismo sitio |
| Todos | El mínimo de 760×560 baja hasta 430 de alto si la pantalla no da más (al 200 % en 1920×1080 quedan unos 460 útiles) | El botón principal quedaba bajo la barra de tareas |
| Todos | Una carpeta larga se corta por el medio | El final es lo que la identifica |
