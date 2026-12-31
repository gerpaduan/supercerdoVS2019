---
pantalla: Elaborados.EditarIngresoRapido
titulo: Ingreso rápido y desarme de elaborado
rol: usuario
modulo: Elaborados
orden: 3
permiso: Elaborado.IngresoEmbutidoRapido (editar) / Elaborado.VerEmbutidos (solo ver un registro existente)
revisada: 2026-12-31
---
## Para qué sirve
Registrar un elaborado (o desarmarlo) cargando **solo la cantidad final**: el sistema calcula los ingredientes con la fórmula del producto y los guarda. Se llega desde *Elaborados → Ingreso rápido* (o *Desarme de elaborado*) eligiendo un producto, o abriendo un registro existente desde el listado.

## Cursor al abrir (2026-11-13)
Al abrir un Ingreso rápido o un Desarme **nuevo**, el cursor queda en **Cantidad a elaborar** (o *a desarmar*): escribís (o llega el peso de la balanza) y **Enter guarda**. Si el registro ya existe o está anulado, no se mueve. El sistema insiste unos segundos porque otras partes de la pantalla le sacaban el foco al cargar; deja de insistir apenas tocás algo.

## Tara de la balanza (desde 2026-12-10)
- Con la balanza tarada, debajo de la cantidad se lee en ámbar «La balanza tiene una tara de 1,040 kg».
- **Guardar** (o Enter) con tara muestra una advertencia debajo de la cantidad; para guardar igual: **barra espaciadora** o el botón **Registrar igual**. Volver a tarar borra el aviso.
- **Siempre visible con la balanza conectada (desde 2026-12-11):** el texto aparece aunque el ícono de balanza esté apagado o no haya producto elegido, y es la misma tara que ven el POS y las otras pantallas de la PC. Una tara que la pantalla no vio poner aparece al levantar la bolsa (el visor la marca en negativo).
- **«No hay tara» (desde 2026-12-11):** si la balanza ya no tiene tara y la pantalla la sigue mostrando, tocá el texto «La balanza tiene una tara de X kg ×» o el botón **No hay tara** de la advertencia: la tara queda en 0.
- **Error de la balanza al tarar (desde 2026-12-12):** si la balanza da un error (código **E3**) justo al aplicar la tara, el texto dice «La balanza dio error E3 al tarar: la tara es de al menos 3,850 kg. Levantá la bolsa para corregirla.». Al levantarla se corrige sola.
- Esta pantalla no guarda la tara: carga una cantidad total y los ingredientes se calculan con la fórmula.

## Fórmula secreta
Si la fórmula del producto es [secreta](ayuda:concepto/formula-secreta), el panel **Fórmula calculada** no muestra ingredientes ni porcentajes y la **Receta** está oculta. Se ve el aviso *"La fórmula de este elaborado es secreta. Los ingredientes se calculan y se descuentan automáticamente al guardar"* y el botón **Ver fórmula**.

- **Cargar y guardar funciona igual**: ingresás la cantidad y guardás; el sistema descuenta los ingredientes de la fórmula aunque no los hayas visto.
- **Ver fórmula**: abre el selector de usuarios (el mismo de Cerrar Caja): se elige de la lista una persona (solo aparecen quienes tienen permiso sobre fórmulas) y se escribe su contraseña (se pide siempre). Si valida, aparecen la receta, los ingredientes con sus kilos (se recalculan en vivo con la cantidad) y, solo para administradores, el costeo. Aparece el botón **Ocultar**.
- La fórmula vuelve a ocultarse sola a los 5 minutos, con **Ocultar** o al salir de la pantalla. Para verla de nuevo hay que volver a ingresar usuario y contraseña.
- Los borradores de *Elaborados sin guardar* no guardan la fórmula de un producto secreto.

## Modo vista y modo edición (2026-11-19)
Un registro existente se abre **solo para ver**; hay que tocar **Modificar** para cambiarlo. Una franja arriba del formulario dice en cuál de los dos estás:
- **Modo vista** (franja gris con candado): *«Modo vista — para cambiar este registro presioná Modificar»*, con el botón **Modificar** a la derecha de la franja (ya no está abajo). En este modo **no se muestran** el campo de cantidad, el interruptor **Balanza** ni el **Teclado**: la cantidad aparece como un dato (*«Cantidad elaborada»* o *«Cantidad desarmada»*) y la **Fórmula calculada** ocupa el ancho que queda libre.
- **Modo edición** (franja amarilla con lápiz): *«Editando — al guardar se anula el registro actual y se crea uno nuevo con los datos actualizados»*. Vuelven el campo de cantidad, la balanza y el teclado, y abajo aparecen **Guardar** y **Cancelar**.
- **Sin permiso para modificar:** la franja gris dice *«no tenés permiso para modificar este registro»*, el botón **Modificar** queda apagado. Si tu clave o la de otro usuario pueden habilitarlo, el botón queda encendido y al tocarlo las pide (ver [Guardar sin permiso](ayuda:concepto/autorizacion-de-otro-usuario)).
- **Anulado:** franja roja *«Elaborado anulado: solo lectura, no se puede modificar»*, sin botón Modificar.
- Los botones **Volver**, **Elaborados sin guardar**, **Anular** y **Cancelar** son más chicos para que no compitan con **Modificar**.

## Modificar elaborado: corregir el código o los ingredientes (2026-12-02)
Si cargaste un ingreso rápido con un **código equivocado**, el producto no se puede cambiar en esta pantalla. Para eso está el botón **Modificar elaborado**, que abre la edición completa del mismo registro ([Nuevo Elaborado / Modificar elaborado](ayuda:pantalla/Elaborados.Carga)), donde sí se puede cambiar el código.
- **Dónde está:** en la franja de arriba, tanto en modo vista (junto a **Modificar**) como en modo edición.
- **Cuándo aparece:** solo si el registro **no está anulado**, **no es un desarme**, tenés el permiso de **carga de elaborados** (`Elaborado.IngresoEmbutido`, además del de ingreso rápido) y la fórmula **no está oculta** (si es [secreta](ayuda:concepto/formula-secreta), primero hay que usar **Ver fórmula** y después **recargar la pantalla** con F5: el botón se decide al abrir la pantalla y no aparece solo al validar la clave).
- **Advertencia obligatoria antes de abrirla** (*«Atención: la lista de ingredientes puede venir vacía»*): en Modificar elaborado la fórmula se calcula **solo a partir de los ingredientes manuales que aparecen en la lista**; los *Auto* no se muestran y se recalculan solos al guardar. En un ingreso rápido la lista puede venir **vacía (0 kg)** aunque el registro tenga kilos, y hay que **cargar a mano los ingredientes base** para guardar. **Si cambiás el código**, la fórmula del producto nuevo se calcula sobre lo que haya en esa lista y los ingredientes cargados del elaborado anterior **no se borran solos**: hay que **eliminar a mano** los que no correspondan antes de guardar, o el elaborado puede quedar muy mal. El cursor arranca en **Cancelar** (con borde marcado): **Enter** solo activa el botón que tiene el foco (o sea, cancela), las flechas pasan a **Entiendo, continuar** y un clic afuera no cierra el aviso. Hay que elegir **Entiendo, continuar** a propósito para seguir.
- Al guardar en la edición completa, el registro actual se anula y se crea uno nuevo, igual que al modificar desde esta pantalla.
- **Cuidado con la lista de ingredientes (verificado 2026-12-02):** la edición completa **no muestra en la lista los ingredientes marcados *Auto* de la fórmula**; los recalcula sola a partir de los ingredientes **manuales**. En un producto de ingreso rápido cuya fórmula es toda *Auto* (la mayoría en la base local: Chicharron, Salame, Morcilla…), la lista aparece **vacía** y para guardar hay que cargar al menos un ingrediente manual (si no: «Debe agregar al menos un ingrediente manual»).
- Verificado en la pantalla real (copia local): botón en modo vista, advertencia (foco, Enter, clic afuera, Cancelar y Continuar), ida a la edición completa, cambio de código y guardado (el original queda **Anulado** y se crea el nuevo). El botón no aparece en un registro anulado.
- **Fórmula secreta (verificado 2026-12-02, Milanesa marcada secreta en la copia local):** sin elevación el botón no aparece y la pantalla no muestra ingredientes; tras **Ver fórmula** (usuario + clave) y recargar, el botón aparece. Si alguien intenta abrir ese registro directo en la edición completa sin haber visto la fórmula, el sistema lo trae acá con el aviso *«La fórmula de este elaborado es secreta: se abrió en Ingreso rápido…»* (ver [Modificar elaborado](ayuda:pantalla/Elaborados.Carga)).
- **Cuenta de producción (verificado 2026-12-02):** al abrir el registro pide primero quién opera; el botón lleva esa persona (`idUsuarioCreador`), `Modificar elaborado` abre con «Operador: <persona>» sin volver a pedirla, **Volver al ingreso rápido** la conserva, y al guardar el registro anterior queda anulado con esa persona como quien lo modificó y el nuevo se crea a su nombre. Probado con una cuenta de producción **admin**: un usuario **no admin** no pudo probarse (el login pide un dispositivo autorizado, ajuste de seguridad que no se tocó). La lista para elegir el operador pone primero a los últimos elegidos en esta PC (desde 2026-12-08; ver [los últimos de esta PC aparecen primero](ayuda:concepto/elegir-usuario-ultimos-primero)).
- PENDIENTE: usuario no admin con permisos limitados (en la tabla de permisos el formulario «Elaborados» da `IngresoEmbutido` e `IngresoEmbutidoRapido` con el mismo alcance, así que ambos coinciden salvo por elevación).

## Teclado digital
Entre la **cantidad** y la **fórmula calculada** hay un teclado numérico en pantalla (7-9, 4-6, 1-3, 0 y punto; borrar y `*`), solo en pantallas grandes y solo en **modo edición** (en modo vista no se muestra). Escribe en el campo de cantidad. **Enter** del teclado guarda el ingreso (hace lo mismo que Enter en el campo o el botón *Guardar*). No escribe si el campo es de solo lectura: con la balanza leyendo el peso, o cuando se abre un registro en modo vista hasta tocar *Modificar*.

**Punto y coma decimal (2026-11-14):** en la cantidad, el **punto** (del teclado físico o del teclado en pantalla) y la **coma** son siempre el separador decimal; el punto se convierte en coma al escribirlo, y nunca se interpreta como separador de miles. Escribir `5.325` o `5,325` carga **5,325 kg**. Solo admite un separador.

## En la computadora (pantalla de 1200 px o más)
Igual para **Ingreso rápido** y **Desarme**; pensado para ver todo sin bajar con la rueda, con una fórmula de hasta **10 ingredientes** (ventana de 690 px de alto o más):
- **Pestañas y botones en un renglón:** las pestañas a la izquierda, **Volver** y **Elaborados sin guardar** a la derecha. La etiqueta *Ingreso rápido* / *Desarme* ya no se muestra (repite la pestaña activa); *Anulado* sí.
- **Sucursal, Fecha y Usuario** en una fila, con la **fecha siempre completa, con hora y segundos**. Debajo, **Código**, **Elaborado** y **Receta**. Los valores de Sucursal, Fecha, Usuario y Código se ven en **negrita**; el Código y el Elaborado con letra más grande (el Elaborado, del mismo tamaño que la cantidad).
- Tres bloques: **Cantidad** (a elaborar o a desarmar), **Teclado** (teclas más bajas) y **Fórmula calculada**. La leyenda «La fórmula se calcula automáticamente en vivo» (o «se mostrará en negativo» en el desarme) ya no aparece en pantalla.
- La tabla de la fórmula muestra **10 ingredientes** de una línea cada uno; con más, tiene su propio scroll con el encabezado fijo. Al pasar el mouse por un ingrediente, la fila se pinta de azul tenue.
- Con el **costeo** (administradores) la pantalla es más alta y puede aparecer el scroll de la página. Con una ventana de menos de 690 px de alto la página scrollea un poco.

## En ventanas medianas (de 576 a 1199 px) (2026-11-24)
Pensado para una ventana independiente o una app instalada que no ocupa toda la pantalla. La fórmula queda **al lado de la cantidad**, sin bajar:
- **De 992 a 1199 px:** Cantidad, Teclado y Fórmula en una sola fila. **Código** (angosto), **Elaborado** y **Receta** en un renglón.
- **De 576 a 991 px:** Cantidad y Fórmula lado a lado, **sin teclado** (el teclado en pantalla solo aparece desde 992 px). La **Receta** va en su propio renglón.
- **Sucursal, Fecha y Usuario** en una fila. Las **pestañas** van en un renglón (si no entran, se deslizan hacia los costados). **Volver**, **− / +** y **Elaborados sin guardar** quedan juntos a la izquierda y la etiqueta a la derecha.
- **Receta:** si el producto tiene receta se ve el texto; si no tiene, el campo dice *«Sin receta»* (en cursiva). Esto vale en todos los anchos. Con fórmula secreta oculta, la receta sigue escondida.
- **Balanza:** por debajo de 768 px de ancho el interruptor y el estado de la balanza no se muestran (es así desde 2026-09-14, `custom.css`).
- PENDIENTE: no se probó con un ingreso rápido nuevo con receta cargada ni con el costeo de administrador abierto en estos anchos.

## Salir de un registro existente
**Volver**, si abriste el registro desde otra pantalla (por ejemplo el [Tablero diario](ayuda:pantalla/Home.Index)), te devuelve a esa pantalla (2026-12-27). Lo mismo hacen **Cancelar**, guardar y anular. Abierto desde el listado de elaborados, se vuelve al listado.

Un registro existente se abre en **modo vista**. Mientras no se toque **Modificar**, se puede salir (Volver, Cancelar o cualquier enlace) sin ningún aviso, porque no hay nada que perder. Al tocar **Modificar**, el aviso de *salir sin guardar* solo aparece si después se cambió algo.

Al tocar **Modificar**, el campo de cantidad trae la **cantidad guardada** (corregido el 2026-12-24: en los productos que no van por peso aparecía vacío). La **balanza arranca apagada**, así corregir la fecha u otro dato no cambia el peso guardado. Para volver a pesar, prendela con `*` o con el interruptor **Balanza**: el peso de la balanza reemplaza la cantidad. En modo vista `*` no hace nada. En una carga nueva la balanza arranca prendida, como siempre.

## Si ya tenés ingresos rápidos o desarmes abiertos en otras pestañas (2026-11-12)
Al abrir un **ingreso rápido o desarme nuevo**, si en este navegador ya tenés otros abiertos, aparece un aviso con la **lista**: nombre del elaborado, si es nuevo o edición, y la cantidad cargada. Cada fila muestra **qué es** (nuevo o edición), **dónde está** (pestaña del navegador, ventana independiente, app instalada o **dentro del POS**, menú Cargas, a la vista o minimizada), **desde qué hora** (y hace cuánto) y **qué tiene cargado** (los primeros productos con su cantidad; el resto, «y N más»).
- **Seguir con ese acá** (2026-11-21): si el otro nuevo tiene algo cargado y es del **mismo elaborado y del mismo modo** (ingreso o desarme), el aviso te deja traer lo cargado a esta pantalla y **la otra se cierra sola**: si estaba en un panel de la pantalla dividida se cierra el panel, si era una ventana independiente se cierra la ventana, y si era una pestaña del navegador (que el navegador no deja cerrar desde acá) vuelve al listado. Con varios abiertos, cada fila tiene su botón **Seguir con este acá**.
- **Empezar uno nuevo** deja todo como está: esta carga es independiente de las otras. También podés **Volver al listado**.
- Si el otro nuevo está **vacío** (sin líneas), se **cierra solo, sin preguntar**, y ves el aviso «Cerré el … nuevo vacío que tenías abierto». Ojo: si solo tenía datos de cabecera u observaciones sin líneas, eso se pierde.
- **Señalar** (hace titilar el título de esa pestaña o ventana) queda solo para las **ediciones** abiertas que se listan, que no se pueden traer.
- Una carga abierta **dentro del POS** no se cierra sola ni se puede señalar: se vuelve a ella con el botón amarillo «… en curso» de la barra del POS.
- Si abrís la pantalla con **Abrir en ventana**, la ventana nueva no te avisa de la pestaña de origen (que vuelve al listado). Un F5 de la ventana vuelve a chequear como siempre.
- Si el aviso aparece y **parece que no hay nada abierto**, casi siempre es una carga minimizada del POS, una ventana o app instalada que no estás mirando, o una pestaña que el navegador restauró al abrirse; la fila te dice cuál.
- Al tocar **Modificar** en uno ya guardado, si otra pestaña lo está modificando, el aviso te deja traer esa modificación.
- Solo detecta pestañas del **mismo navegador** de esta computadora.

## Resto de la pantalla
PENDIENTE: documentar sucursal, fecha, balanza, desarme, modificar/anular y costeo (no verificado contra el código en esta revisión).

## Botones − / + de ancho (ventana independiente y app instalada, desde 2026-11-17)
- En la **ventana independiente** y en la **app instalada** (no en una pestaña normal) hay dos botones **−** y **+** justo a la izquierda de «… sin guardar», arriba a la derecha. Cada clic achica o agranda el **ancho de la ventana un 10 %** del ancho con que se abrió (mínimo 50 %, máximo el ancho de la pantalla). **El borde derecho de la ventana queda fijo**: crece o se achica hacia la izquierda y, si llega al borde de la pantalla, sigue creciendo hacia la derecha (desde 2026-12-31); el alto no cambia. Podés tocar varias veces sin mover el mouse: los botones quedan debajo, aunque la ventana cambie, y vuelven a su lugar al alejarlo.
- Dejá el mouse sobre un botón para ver el nivel actual. Se recuerda el último ancho de cada sección; en la app instalada lo recuerda el navegador.
- Si el navegador no deja cambiar el tamaño de la ventana, avisa «El navegador no permite cambiar el tamaño de esta ventana».
- **Marco y agarres (desde 2026-11-20):** la ventana independiente y la app instalada tienen un **marco azul con un filete naranja por fuera** (así se distingue del fondo, sea oscuro o claro). Pasá el cursor por un **lado** (se resalta en blanco y el cursor cambia) y arrastrá para cambiar el **ancho** (lados izquierdo y derecho) o el **alto** (arriba y abajo); en una **esquina** cambia los dos. El borde de enfrente queda fijo, hay un tamaño mínimo y la ventana no sale de la pantalla. Si la pantalla tiene barra de desplazamiento, el marco de ese lado queda junto a ella. No aparece en el punto de venta ni en una pestaña normal.
- **Título de la ventana (desde 2026-11-20):** en la ventana independiente y en la app instalada, arriba hay una **franja azul con el nombre de la sección** (por ejemplo «Stock» o «Movimientos») y, al lado, el nombre de la pantalla. El título del sistema (barra de título, Alt+Tab, barra de tareas) pasa a ser «Sección · Pantalla», sin el «- CarniSys» del final. La franja le resta unos 28 px de alto a la tabla. **Arrastrando la franja con el botón izquierdo del mouse se mueve la ventana** (como la barra superior del sistema); no sirve en una ventana maximizada.
- Solo aparecen donde está el botón de registros sin guardar (si ese botón está apagado en el sistema, tampoco aparecen).
- Probado en la app instalada con Chrome 159 (2026-12-31). PENDIENTE: Edge.

## Desde el POS (desde 2026-11-18)
También se abre desde el botón **Cargas** del POS (un ingreso rápido nuevo, sin salir de la caja): minimizable, con aviso «en curso» y con la lista de lo cargado desde la apertura de la caja. Ver [Punto de venta](ayuda:pantalla/Ventas.POS), sección «Cargas desde el POS».

## Botones sin foco del teclado (2026-11-19)
- **Guardar ingreso rápido / desarme**, **Cancelar**, **Modificar** y **Anular** (atajo: Alt+Enter para Guardar o Modificar). Se mantiene el guardado con Enter en el campo **Cantidad** (y el Enter del teclado digital), que es parte del flujo de pesada. **no toman el foco**: Tab no se detiene en ellos y, al hacer clic, el cursor sigue donde estaba (no queda el recuadro de foco ni un Enter o Espacio posterior los vuelve a activar). Solo responden al **clic** o al **atajo** de la pantalla.
- **Enter dentro de un campo no guarda** la pantalla (antes el navegador lo trataba como un clic en Guardar). Enter sigue haciendo lo suyo en los campos que lo usan (Código, Cantidad, editor de línea).
- Detalle técnico: `sin-foco-botones.js` + atributo `data-sin-foco` en cada botón; ver `docs/DECISIONS.md` (2026-11-19).

## Balanza y la tecla * (2026-11-19)
- **Sin balanza conectada, `*` deja el campo de cantidad vacío.** Si ya habías tipeado un valor a mano (por ejemplo 1,5) y apretás `*` para leer la balanza, aparece el aviso de que no hay balanza y la cantidad queda **vacía**: así un Enter distraído no guarda el valor viejo.
- **Al desactivar la balanza** (`*` otra vez o destildar el icono) mientras se estaba leyendo, la cantidad también se **vacía**.
- **Si la balanza se desconecta sola** con la lectura activa (y solo si en algún momento desde que se abrió la pantalla se había leído la balanza), la pantalla pasa a carga manual, vacía la cantidad y avisa «Se perdió la conexión con la balanza…». Espera dos chequeos seguidos sin conexión (aprox. 1 s) para no cortar por una falla momentánea.
- Detalle técnico y motivo: `docs/DECISIONS.md` (2026-11-19, tecla * de la balanza). Verificado solo por lectura de código; PENDIENTE probarlo con una balanza real.

## Peso siempre actualizado de la balanza (2026-11-20)
- **Al abrir la pantalla con la balanza activada, el peso se lee solo y se actualiza todo el tiempo.** Antes, si el icono venía activado de entrada, **Cantidad a elaborar** podía quedar fijo con el peso del momento en que se abrió la pantalla hasta tocar `*`: por eso a veces aparecía el peso del ingrediente anterior.
- **Cantidad a elaborar muestra solo un peso fresco.** Si la balanza deja de mandar pesos nuevos (agente de balanza trabado o que no responde, cable flojo), en aprox. 1,5 s el campo **se vacía** y el estado de la balanza dice *«Lectura congelada (sin peso nuevo)»* o *«Agente no detectado»*; enseguida se pasa a carga manual con el aviso *«Se perdió la conexión con la balanza…»*. Nunca queda a la vista un peso viejo.
- **Guardar (o Enter) con la balanza activa** usa el peso de la última lectura fresca de la balanza (no lo que haya quedado escrito en el campo). **No registra** y avisa si: no hay lectura fresca (*«Esperando lectura de la balanza…»*), el peso está **inestable** (*«Peso inestable: esperá a que la balanza se estabilice…»*) o la balanza marca cero.
- El peso se vuelve a controlar **justo antes de enviar** (por ejemplo después de elegir el usuario de producción), porque mientras tanto la balanza sigue escribiendo la cantidad.
- Si vuelve a pasar que el peso no se actualiza, ver `docs/07-operacion-y-soporte/incidencias-frecuentes.md` (2026-11-20). Detalle técnico: `docs/DECISIONS.md` (2026-11-20, «Balanza: lectura vigente»).
- Verificado el 2026-11-20 en la pantalla real con un agente de balanza simulado (peso que cambia, lectura congelada, agente colgado, peso inestable). PENDIENTE: probarlo con una balanza real.

- **Mirar no deja nada pendiente (2026-12-24):** abrir un registro guardado, o tocar **Modificar** y salir sin cambiar nada, no genera el aviso «Quedó sin guardar» de la campana. Si cambiaste algo y salís sin guardar, sí.
- **Aviso «Salir sin guardar» (desde 2026-11-20):** el foco arranca en «No, quedarme» con borde marcado; Enter solo activa el botón con foco y las flechas pasan a «Sí, salir». Ver [aviso «Salir sin guardar»](ayuda:concepto/aviso-salir-sin-guardar).
- **Si se corta internet mientras cargás (desde 2026-12-26):** un aviso arriba dice hasta qué producto llegó la copia de seguridad y cómo recuperarla. Ver [Se cortó internet mientras cargaba](ayuda:concepto/corte-de-internet-al-cargar).

## En el celular
- (desde 2026-11-25) Las pestañas de Elaborados van en un renglón que se desliza; **Sucursal** y **Usuario** van juntos y la **Fecha** debajo; **Código** y **Elaborado** en un renglón.
- El **Enter** del teclado del teléfono en la cantidad guarda. El aviso de balanza no detectada no se muestra en el celular.

## Doble clic o Enter repetido al guardar (2026-11-26)
Un doble clic en **Guardar**, varios **Enter** / **Alt + Enter** o un reintento con **los mismos datos** (por ejemplo, después de que se cortó la conexión) guardan **una sola vez**: no se crea otro registro. Si cambiás algo y volvés a guardar, sí se guarda. Ver [Un doble clic en Guardar no guarda dos veces](ayuda:concepto/guardado-unico).

## Aviso «Revisá la fecha» (desde 2026-12-22)
Si al guardar la fecha está a **un mes o más** de hoy, para atrás o para adelante, aparece *«Pusiste 22/12/2025 y hoy es 22/12/2026. ¿Es correcto?»*. **Corregir fecha** (también Enter o Esc) vuelve al campo Fecha sin guardar; **Guardar igual** guarda con esa fecha. Al modificar un registro solo avisa si cambiaste el día.

## Si no tenés permiso para la fecha (desde 2026-12-12)
Al **Guardar** o **Anular** sin permiso para la fecha no se pierde lo cargado: se pide tu clave y, si no alcanza, la de un usuario con permiso. Ver [Guardar sin permiso](ayuda:concepto/autorizacion-de-otro-usuario).
- **Pestañas de arriba (desde 2026-12-25):** si no entran todas, una flecha en el borde avisa que hay más de ese lado. Tocala, o deslizá las pestañas con el dedo.
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
