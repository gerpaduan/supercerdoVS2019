---
pantalla: Stock.Editar
titulo: Cargar o modificar un movimiento de stock
rol: usuario
modulo: Stock
orden: 2
permiso: Stock.AddOrEditStock para guardar (PENDIENTE: en WebCore el chequeo de abrir la pantalla está omitido, ver TODO en StockController)
revisada: 2026-12-31
alias: Stock.Nuevo
---
## Para qué sirve
Cargar un movimiento de stock nuevo (ingreso, egreso, ajuste, cierre, **pesaje**, etc.) o modificar uno ya guardado. Esta página documenta por ahora solo la parte de **vincular y desvincular pesajes**; el resto de la pantalla está pendiente (ver al final).

## Pesaje «Solo productos» (sin medias de res)
Un **Pesaje** normal pide **Proveedor, Cant.Medias y Kgs.Medias** (sirven para comparar los cortes contra la media res en **Ver Porc(%)** y **Generar ajuste**). Si lo que pesás **no es de cortes de media res**, activá el interruptor **Solo productos**, que está en el renglón del título **Acción** (solo se ve con la acción Pesaje; al pasar el mouse dice para qué sirve).
- **Al activarlo** se ocultan **Proveedor, Cant.Medias, Kgs.Medias, Vincular compra, Vincular pesajes y Ver Porc(%)**, y el pesaje se guarda sin medias ni kilos. Para guardar solo hace falta cargar los productos.
- **Proveedor:** un pesaje nuevo queda con el proveedor «Indefinido». Si ya estaba guardado, conserva el proveedor que tenía.
- **Guardar con medias o kilos en cero (2026-11-19):** si el Pesaje es de medias pero todavía no sabés cuántas medias o kilos fueron, podés dejar **Cant.Medias** y/o **Kgs.Medias** vacíos y apretar Guardar: sale el aviso *«No cargaste … Se va a guardar en cero»* con **Guardar en cero** / **Volver**. Al confirmar se guarda con el proveedor y todo lo demás; lo que no cargaste queda en 0. Mientras estén en cero, **Ver Porc(%)** y **Generar ajuste** avisan que faltan las medias y los kilos. Al abrirlo de nuevo se ve normal (no como «Solo productos») porque tiene proveedor; en la lista aparece como *Proveedor | sin pesar*. Si cambiás medias o kilos después de confirmar, el aviso vuelve a salir. Con el proveedor «Indefinido» y 0/0 se sigue tomando como «Solo productos». Verificado en el navegador el 2026-11-19 (aviso, «Volver», guardado en 0 con proveedor, lista y reapertura).
- **Si intentás guardar sin medias o kilos** y el interruptor está apagado, el mensaje dice *«Si este pesaje no es de cortes de media res, active "Solo productos"»* y el interruptor se resalta en amarillo.
- **No se puede activar** si el pesaje tiene una **compra o pesajes vinculados** (primero se desvinculan) ni si ya tiene un **ajuste generado** (primero se elimina el ajuste). Estar **unificado en un Cierre de stock** no lo impide (ver *Unificar pesajes en un Cierre de stock*, más abajo).
- **Al abrir** un pesaje guardado sin medias ni kilos y sin vínculos, el interruptor aparece **activado**. Si tiene vínculos queda apagado y hay que cargar las medias o desvincular.
- **En la lista de Stock** estos pesajes muestran *Solo productos* en vez del proveedor y los ceros.
- Al cambiar la acción a otra distinta de Pesaje, el interruptor se apaga. El borrador también lo recuerda.
- PENDIENTE: el detalle desplegado de la lista de Stock sigue mostrando el botón **Ver Porc(%)** en estos pesajes; al tocarlo avisa que el pesaje no tiene medias.

## Control de stock: pesar y comparar sin tocar el stock (desde 2026-12-24; solo bases Postgres)
Sirve para controlar **algunos productos** entre dos cierres. Guardar un control **no cambia el stock**.
1. En la lista de Stock tocá **Control** y revisá **Sucursal** y **Fecha**: la fecha es el momento del pesaje.
2. Cargá los productos con lo que pesaste. Si de uno no queda nada, cargá **0**.
3. Al lado de cada uno aparece **Tendría que haber** (el último cierre más lo que entró y salió hasta la fecha) y la **Diferencia**: *Falta*, *Sobra* o *Coincide*. En **Resumen** están los totales.
4. Tocá **Guardar control**.

- Si pesás un producto en varias veces, las cargas se suman y la diferencia sale en la última.
- **Un control es de un solo día.** Para otro día, hacé otro control.
- **Tendría que haber** y **Diferencia** los ven los administradores y quien tenga el permiso **Control de stock: ver diferencia en vivo** (ficha del usuario, *Stock y producción*). Sin ese permiso se pesa y se guarda igual, sin ver nada de eso.
- **Ver diferencia (habilitar con otro usuario):** si no tenés el permiso, arriba aparece el botón **Ver diferencia**. Lo toca un usuario que sí lo tenga, se elige en la lista y pone **su clave**. Sirve al cargar y al abrir un control guardado. Vale solo para ese control, hasta que se guarda, se toca **Ocultar** o se sale de la pantalla; sin uso, vence a los 15 minutos. Queda registrado quién lo habilitó.
- *La sucursal no tiene un cierre de stock anterior…*: no hay contra qué comparar hasta que haya un Cierre.
- *No lleva stock en esta sucursal*: ese producto no se compara, porque en **Productos** no tiene marcado que entra en el cierre de stock (igual que en Stock retroactivo).

### Generar el ajuste (solo administrador)
1. En el control, tocá **Generar ajuste**. Si está sin guardar, primero se guarda y la ventana se abre sola.
2. Aparecen los productos con diferencia. Con el **tacho** dejás uno sin ajustar (queda tachado y se puede **Volver a incluir**); con el **lápiz** cambiás la cantidad: negativa si falta, positiva si sobra.
3. Las **Observaciones** se escriben solas con el resumen. Si las editás, no se pisan; **Volver a armar el resumen** las rehace.
4. Tocá **Confirmar ajuste**. Recién ahí cambia el stock, con la **fecha del control**.

- En el ajuste, cada producto muestra lo **Calculado**, lo **Ajustado** y la **Constancia**: *Calculado por el sistema*, o *Modificado a mano* con quién y cuándo.
- Cada control genera **un solo ajuste**. Para corregir el control, primero hay que eliminar ese ajuste.
- Si mientras tanto cambió el stock, el sistema no ajusta y pide volver a abrir la ventana.

## Qué se resalta y cómo ver un pesaje vinculado (desde 2026-12-24)
- **Proveedor, Cant.Medias y Kgs.Medias** van en recuadro celeste con el número más grande. Si el proveedor quedó en «Indefinido», el recuadro es **ámbar**.
- En **Resumen**, la **Acción** es una etiqueta azul y el **Usuario** lleva su inicial en un círculo.
- **Creado** muestra día, mes y hora; el año aparece solo si es distinto al del registro. Al pasar el mouse se lee la fecha completa. En un **Control de stock** esta columna solo se ve en monitores anchos.
- **Mirar no deja nada pendiente:** abrir un registro guardado, o tocar **Modificar** y salir sin cambiar nada, no genera el aviso «Quedó sin guardar» de la campana. Si cambiaste algo y salís sin guardar, sí.
- **Líneas de un pesaje vinculado:** llevan la etiqueta **#número** a la derecha del producto (las no contadas de un cierre, **No contado**).
- **Pasá el mouse por la etiqueta** para ver un resumen: fecha, proveedor, cantidad de líneas y kilos.
- **Hacé clic** (o tocala en el celular) para abrir el detalle: datos del pesaje y cada línea con sus kilos, si se pesó en balanza, la tara y la fecha y hora completas. Se cierra con **Escape** o la **X**. El número del cartel **Pesajes vinculados en esta edición** abre lo mismo.

## Vincular y desvincular pesajes
Aplica cuando el tipo del movimiento es **Pesaje**. El botón **Vincular pesajes** abre una lista de pesajes de la misma sucursal (por defecto, de los últimos 7 días; se puede cambiar con *Fecha desde / Fecha hasta* y el buscador de proveedor).

### Vincular
1. En la fila del pesaje que querés sumar, tocá **Detalle** para ver sus líneas (opcional) y **Vincular**.
2. Las líneas de ese pesaje se **agregan a este pesaje** (con la etiqueta *Pesaje vinculado #N*) y arriba aparece el aviso *Pesajes vinculados en esta edición*.
3. El vínculo queda guardado recién cuando tocás **Guardar**.

Un pesaje que está **unificado en un Cierre de stock** aparece como **No disponible** (*Está unificado en el Cierre Stock #N*) y no se puede vincular: primero hay que desunificarlo desde ese cierre. Si igual llega a Guardar (por ejemplo, desde un borrador viejo), el sistema no guarda y dice cuál es.

### Desvincular
1. Abrí **Vincular pesajes**. Los pesajes que ya están vinculados a este muestran el botón rojo **Desvincular** (antes decían "Ya vinculado"). Si el pesaje es muy viejo y no aparece, ampliá *Fecha desde*.
2. Tocá **Desvincular**. El sistema pide confirmación y dice **cuántas líneas (y cuántos kg) se van a quitar** de este pesaje.
3. Al confirmar, las líneas de ese pesaje **desaparecen de la tabla** y el pesaje deja de figurar como vinculado. **Nada queda definitivo hasta que tocás Guardar**: si salís sin guardar, todo vuelve a como estaba.
4. Si te arrepentís antes de guardar, podés **volver a vincular** el mismo pesaje desde la misma lista.

Cosas a tener en cuenta:
- Las líneas se reconocen por **producto y kilos**. Si el pesaje vinculado se **modificó después de haberlo vinculado**, o si ya borraste a mano algunas de sus líneas, el aviso dice cuántas **no se encontraron**: esas no se tocan y, si hace falta, se quitan a mano con el tacho de cada fila.
- Si este pesaje tiene dos líneas idénticas (mismo producto y kilos) y el pesaje vinculado aportó una, se quita una de las dos (son equivalentes).
- Al guardar, el pesaje desvinculado queda marcado como *modificado* (cambia su fecha y usuario de última modificación).
- La confirmación se puede cancelar sin efecto.

## Unificar pesajes en un Cierre de stock (balance por sectores)
Sirve cuando el balance de mercadería se hace **en varios sectores a la vez** (cámara, mostrador, depósito…). Al final tiene que quedar **un solo Cierre de stock** con todo lo contado. Dos cierres con la misma fecha y hora se sumarían, y el stock quedaría mal.

### Cómo se hace
1. **Cada sector** carga su conteo como un **Pesaje** con **Solo productos** activado: solo los productos y sus cantidades. Pueden hacerlo varias personas al mismo tiempo, cada una en su pesaje.
2. Cuando todos terminaron, se crea **un Cierre de stock** (o se abre el que ya está) y se toca **Unificar pesajes**, el botón al lado de *Productos no cargados*.
3. Se abre la lista de pesajes de la sucursal (por defecto, los de los últimos 7 días). En la fila de cada sector se toca **Unificar**: sus productos se copian al cierre.
   - Si un producto se contó en dos sectores, queda una línea por sector y el stock suma las dos.
   - Las líneas «no contado» no se copian.
4. Si hace falta, se usa **Productos no cargados** para completar lo que no contó ningún sector. No aparecen los productos que se cuentan en su producto maestro (desde 2026-12-25).
5. Se toca **Guardar**. Recién ahí los pesajes quedan unidos al cierre.

Solo cuenta para el stock el **Cierre de stock**. Los pesajes de los sectores no cuentan nunca, así que no se duplica nada.

### Pesajes que no se pueden unificar
En la lista aparecen con el botón **No disponible** y el motivo debajo:
- *Es un pesaje de medias*: tiene medias, kilos o un proveedor real; es de una compra, no un conteo.
- *Tiene el ajuste #N generado*: el ajuste ya cuenta para el stock.
- *Ya está vinculado al #N*: está unido a una compra, a otro pesaje o a otro cierre.
- *Tiene pesajes vinculados a él*.

Al **Guardar** el sistema vuelve a revisar lo mismo. Si algún pesaje no se puede unificar, no guarda y dice cuál y por qué.

### Desunificar
Igual que [desvincular](#desvincular): en **Unificar pesajes**, el pesaje ya unido muestra el botón rojo **Desunificar**. Al confirmar, sus líneas se quitan del cierre. Al **Guardar**, el pesaje queda suelto otra vez.

### En el pesaje de un sector ya unificado
- Arriba dice **Unificado en Cierre Stock #N**, con el enlace al cierre.
- **Los cambios que hagas en ese pesaje no pasan al cierre**. Para corregir un conteo: desunificalo desde el cierre y guardá el cierre; después corregí el pesaje y volvé a unificarlo.
- Los botones *Vincular compra* y *Vincular pesajes* quedan deshabilitados.
- Un cierre con pesajes unificados **no se puede eliminar** hasta desunificarlos.
- En la lista de Stock, el pesaje muestra el chip violeta *Unificado en Cierre #N* y el cierre muestra *N pesajes unificados*.

## Eliminar un movimiento de stock
El botón rojo **Eliminar** aparece al abrir un movimiento **ya guardado** (ingreso, egreso, cierre, ajuste o pesaje) para quien puede modificarlo. Funciona igual que en [Compras](ayuda:pantalla/Compras.Editar): resumen y líneas, **motivo obligatorio** (10 a 300 caracteres) y **usuario y contraseña en cada eliminación** (ver [eliminar registros](ayuda:concepto/eliminar-registros)).
- El registro **se borra** y el stock de la sucursal se recalcula sin él. Queda la constancia (quién, cuándo, motivo y todas las líneas) en [Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index).
- **Ajuste de stock y Cierre de stock:** solo administradores. Un **cierre** es el punto de partida del cálculo: al eliminarlo cambia el stock de la sucursal desde el cierre anterior (la ventana lo avisa).
- Un **Pesaje** con pesajes vinculados o con un **ajuste generado** no se puede eliminar: primero se desvinculan o se elimina el ajuste. Al eliminar un **ajuste**, el pesaje que ajustaba vuelve a «No realizado».
- No se puede deshacer desde el sistema.

## Si el movimiento ya está abierto en otra pestaña (2026-11-12)
Si en esta computadora y en este navegador ya tenés un movimiento de stock abierto en otra pestaña o ventana, la pantalla te avisa antes de dejarte pisar lo que cargaste.
- **Nuevo movimiento:** solo avisa si el otro nuevo es de **la misma acción** (por ejemplo, dos «Egreso Stock»). Un «Egreso Stock» y un «Cierre Stock» abiertos a la vez no se avisan entre sí. Si **cambiás la acción** dentro de la pantalla, se vuelve a chequear con la acción nueva. El aviso lista **cada movimiento abierto**. Cada fila muestra **qué es** (nuevo o edición), **dónde está** (pestaña del navegador, ventana independiente, app instalada o **dentro del POS**, menú Cargas, a la vista o minimizada), **desde qué hora** (y hace cuánto) y **qué tiene cargado** (los primeros productos con su cantidad; el resto, «y N más»).
- **Seguir con ese acá** (2026-11-21): si el otro nuevo tiene algo cargado, el aviso te deja traer lo cargado a esta pantalla y **la otra se cierra sola**: si estaba en un panel de la pantalla dividida se cierra el panel, si era una ventana independiente se cierra la ventana, y si era una pestaña del navegador (que el navegador no deja cerrar desde acá) vuelve al listado. Con varios abiertos, cada fila tiene su botón **Seguir con este acá**.
- **Empezar uno nuevo** deja todo como está: este es independiente de los otros. También podés **Volver al listado**.
- Si el otro nuevo está **vacío** (sin líneas), se **cierra solo, sin preguntar**, y ves el aviso «Cerré el movimiento de stock nuevo vacío que tenías abierto». Ojo: si solo tenía datos de cabecera sin líneas, eso se pierde.
- Una carga abierta **dentro del POS** no se cierra sola: se vuelve a ella con el botón amarillo «… en curso» de la barra del POS.
- Si abrís la pantalla con **Abrir en ventana**, la ventana nueva no te avisa de la pestaña de origen (que vuelve al listado). Un F5 de la ventana vuelve a chequear como siempre.
- **«Otro stock nuevo» (2026-12-15):** en una carga **nueva**, arriba a la derecha (antes de «… sin guardar»; con menos de 1200 px, solo el icono **＋**), el botón verde abre **otro movimiento de stock nuevo y vacío, con la misma acción que tenés elegida, sin cerrar este**. Antes muestra el aviso «Vas a abrir otro movimiento de stock nuevo» con **Cancelar** / **Abrir otro**. Desde una pestaña normal se abre en **otra pestaña**; desde una ventana independiente o la app instalada, en **otra ventana independiente**. La pantalla nueva **no te avisa** de la primera ni la cierra: son dos cargas distintas y se guardan por separado. No aparece al ver o modificar un registro guardado ni dentro del POS. Un F5 de la pantalla nueva vuelve a chequear como siempre.
- Si el aviso aparece y **parece que no hay nada abierto**, casi siempre es una carga minimizada del POS, una ventana o app instalada que no estás mirando, o una pestaña que el navegador restauró al abrirse; la fila te dice cuál. Una fila **«Una pestaña que no responde»** es una pestaña que el navegador tiene suspendida: buscala entre tus pestañas.
- **Modificar uno ya guardado:** mirarlo en dos pestañas no avisa; el aviso aparece al tocar **Modificar** si otra pestaña ya lo está modificando (**Traer la modificación a esta pestaña**, **Cargar uno nuevo aparte** o **Volver al listado**). Si cerrás el aviso, queda en solo lectura.
- Una **pestaña normal** que entrega el trabajo no se puede cerrar desde la pantalla (el navegador no lo permite): vuelve al listado de stock. Solo detecta pestañas del **mismo navegador** de esta computadora.

## Resto de la pantalla
PENDIENTE: documentar los datos del encabezado, la carga de productos (código, balanza, teclado numérico), Productos no cargados, Acumulados, Ver porcentaje de cortes y Generar ajuste, Vincular compra, borradores y las reglas por tipo de movimiento (no verificado contra el código en esta revisión).

## Tara de la balanza (desde 2026-12-10)
Con la balanza activa, la pantalla reconoce la tara igual que el [POS](ayuda:pantalla/Ventas.POS): al tarar, el peso pasa **directo a cero**.
- **Etiqueta «Tara 1,040 kg»** en ámbar: en la computadora, en la franja del título; en pantallas más angostas y en el celular, en la fila de botones del cuadro de carga. Sin tara no aparece.
- **Advertencia (frena el Enter):** un cartel ámbar debajo de **Cantidad** cuando es el primer producto pesado desde que abriste la pantalla y la balanza está tarada, cuando esa tara ya se usó en el anterior, o cuando pasó más de un minuto desde que se taró. Para registrarlo igual: **barra espaciadora** o el botón **Registrar igual**. Volver a tarar borra el aviso.
- **Siempre visible con la balanza conectada (desde 2026-12-11):** la etiqueta aparece aunque el ícono de balanza esté apagado o no haya producto elegido, y es la misma tara que ven el POS y las otras pantallas de la PC. Una tara que la pantalla no vio poner aparece al levantar la bolsa (el visor la marca en negativo).
- **«No hay tara» (desde 2026-12-11):** si la balanza ya no tiene tara y la pantalla la sigue mostrando, tocá la etiqueta «Tara X kg» (tiene una ×) o el botón **No hay tara** de la advertencia: la tara queda en 0.
- **Error de la balanza al tarar (desde 2026-12-12):** si la balanza da un error (código **E3**) justo al aplicar la tara, la etiqueta dice «Tara ≥ 3,850 kg»: la tara es de al menos ese valor (al pasar el mouse se lee el detalle). Levantá la bolsa y se corrige sola.
- **Tara de cada línea:** se ve «tara 1,040» junto al ícono de balanza, en la columna **Bal** (en el celular, junto a los kilos), y queda guardada. Ícono solo: se pesó sin tara. Celda vacía: se cargó a mano. Si la registraste pese a la advertencia, la balanza de esa línea se ve en **ámbar** hasta que guardes (después no se distingue). Si corregís los kilos a mano, la tara de la línea se quita.
- Los kilos escritos a mano no advierten ni guardan tara. Estas advertencias no van a Actividades.

## Datos del registro
- En la pantalla de un registro ya guardado, **Creado** y **Actualizado** (con el usuario debajo de cada fecha) se muestran en un bloque compacto de dos columnas, con letra chica, para ocupar poca altura.

## La última línea agregada destella (2026-11-24)
Al agregar un producto con el botón de agregar línea, su fila en la tabla **destella en verde** (un solo pulso suave y una franja verde a la izquierda, algo más de 1 segundo) para ver cuál fue la última carga, aunque la tabla esté ordenada de otra forma o en el celular se muestre «últimos primero». Si la fila queda fuera de pantalla, se acerca a la vista. Solo destella al **agregar de a una**: las cargas masivas («Agregar productos no cargados», pesajes vinculados), al abrir la pantalla, recuperar un borrador, ordenar o buscar no destellan nada. Si la búsqueda de la tabla oculta la fila nueva, no se ve el destello. Se ve igual en las filas pares (rayadas) y en las impares.

## Corregir la cantidad de una línea ya cargada (2026-11-19)
- Cada línea tiene un **lápiz** azul junto al tacho. Al tocarlo se abre debajo de la línea un panel **«Corregir línea N · producto»** con el campo **Kilos**.
- **Enter** o **Aplicar** cambia la cantidad de esa línea (el total, la tabla y los datos que se guardan se actualizan y la fila destella en verde); **Esc** o **Cancelar** cierra sin cambiar nada. Si no cambiás el valor, el panel solo se cierra.
- **Signo, igual que al agregar una línea:** en **Egreso** se escribe en positivo y queda en negativo (el campo se rotula «Kilos (egreso)»); en **Ajuste** se puede escribir con signo y no puede ser cero; en el resto tiene que ser mayor a cero. Si el valor no es válido, el panel avisa y no cierra.
- El cambio **queda en la pantalla**: se guarda recién al tocar **Guardar**. Un valor escrito en el panel y no aplicado no se guarda.
- Una línea **pesada en balanza** que se corrige a mano deja de figurar como pesada en balanza (el panel lo avisa). En un **Pesaje** el panel recuerda que **Kgs.Medias** no se recalcula solo.
- **Líneas que no se corrigen:** las de un **pesaje vinculado** y las marcadas **«No contado»** muestran el lápiz apagado (con el motivo al pasar el mouse); cambiar sus kilos descuadraría el pesaje del que vienen.
- En **modo vista** el lápiz y el **tacho** no se muestran ni funcionan (tampoco después de ordenar o buscar en la tabla; antes el tacho reaparecía al ordenar); aparecen al tocar **Modificar**. Quitar una línea con el tacho cierra el panel abierto. Dentro del panel la tecla `*` no activa la balanza.
- La columna **Acción** de la tabla es más ancha (lápiz + tacho). Detalle técnico: `linea-editor.js` / `linea-editor.css`; ver `docs/DECISIONS.md` (2026-11-19).

## Modo solo lectura: cómo se ve que no se puede editar (2026-11-13)
Al abrir un movimiento **ya guardado** la pantalla queda en **modo ver** y lo deja claro:
- Arriba aparece la etiqueta gris **Solo lectura** y, a su lado, un botón azul **Modificar** (el mismo que el de abajo a la derecha; los dos hacen lo mismo).
- El cuadro **Agregar producto** (Código, Producto, Cantidad, balanza, teclado) **no se muestra**: no hay dónde escribir. En su lugar queda una franja que dice *«Estás viendo este registro. Para cambiarlo, presioná Modificar»* y los botones que siguen funcionando en modo ver (**Ver acumulados**, **Ver Porc(%)**).
- **Cambiar** la acción y su leyenda tampoco se muestran en modo ver.
- Si igual intentás escribir (letras o números, por ejemplo con el lector de código de barras), sale un aviso *«Estás viendo este registro…»* y el botón **Modificar** late dos veces. El aviso no se repite antes de 3 segundos.
- Al tocar **Modificar** vuelve el cuadro de carga y la etiqueta desaparece. Un movimiento **nuevo** no pasa por modo ver.
- Si no tenés permiso para modificar, la etiqueta se ve igual, el botón **Modificar** queda apagado y el aviso dice solo *«Estás viendo este registro en modo lectura.»*
- Lo hace `pantalla-trabajo.js` (sección 7) y `pantalla-trabajo.css` (sección 10), igual en Movimientos y Elaborados. **Verificado** solo en una maqueta con el CSS y el JS reales (Stock); PENDIENTE probarlo en las pantallas reales (también Movimientos con Stock destino y Elaborados).

## En la computadora (pantalla de 1200 px o más)
Pensado para ver **20 líneas o más sin bajar con la rueda**: la tabla ocupa todo el alto de la ventana y crece a medida que cargás productos (en un alta nueva arranca chica); recién cuando llena la pantalla tiene su propio scroll. La página no se mueve. La tabla **termina donde empieza el pie** («© 2026 - CarniSys») y, cuando no entran todas las líneas, scrollea **solo por dentro**: la página no se mueve, así no hay dos barras de scroll. En una ventana de 1920 × 860 se ven unas **25 líneas** en un alta y unas **16** en una de 1524 × 686 (Full HD con Windows al 125 %). En un pesaje ya guardado con compra y pesajes vinculados la cabecera ocupa más y entran menos líneas a la vista.
- **Datos del registro siempre a la vista, sin etiquetas:** Sucursal, Fecha, Acción, Proveedor, Cant.Medias y Kgs.Medias se ven siempre, en su lugar de siempre, sin la etiqueta de arriba (para ganar altura). El nombre de cada campo aparece al apoyar el mouse y, en Cant.Medias y Kgs.Medias, como texto dentro del campo vacío. «Solo productos», los botones de vincular y las cajas de compra o pesaje vinculado no cambian.
- **Pesaje (computadora): más productos a la vista.** Con la acción **Pesaje** la cabecera se acomoda en menos renglones: «Solo productos» va al lado de **Cambiar**; **Proveedor** (con el CUIT al lado), **Cant.Medias** y **Kgs.Medias** (con su nombre chico adentro del campo) y los botones **Vincular compra** y **Vincular pesajes** (solo el ícono; el nombre aparece al apoyar el mouse) van en un renglón, y la **compra vinculada** se resume en una línea (al final de ese renglón o, si no entra, debajo). El estado de la balanza («Conexión balanza…») pasa al renglón de la lupa. En una ventana de 1524 × 737 se ven unos 15 productos. Si activás «Solo productos» o cambiás la acción, todo vuelve a su lugar.
- **Botones de arriba y pantalla completa (2026-11-11):** **Volver** queda a la izquierda; a la derecha, juntos, el estado del **Ajuste** (en un Pesaje), **Stock sin guardar** (antes iba pegado a Volver) y un botón con el icono de **pantalla completa**. Tocarlo (o **F11**) entra y sale de pantalla completa; al apoyar el mouse aparece *F11 · Pantalla completa*. Igual que en Elaborados y Movimientos.
- **Cuadro «Agregar producto» identificado (2026-11-11):** una franja azul con el título **AGREGAR PRODUCTO** (*uno por uno: código, producto y cantidad*) y el cuadro con fondo y borde azules, para distinguir dónde se ingresa cada producto. En modo claro es el azul de Elaborados; en modo oscuro, un celeste oscuro. En el celular no cambia.
- **Agregar producto en una fila:** **Código, Producto (con F10), Cantidad y +**, y a continuación **Balanza**, **Ver acumulados**, el teclado y los botones de la acción (**Ver Porc(%)**, **Productos no cargados**) solo con su **icono** (el nombre aparece al apoyar el mouse) y el estado de la balanza. Las etiquetas (Código, Producto, Cantidad) se ven como texto dentro del campo vacío. Si la ventana es angosta, los iconos bajan a un segundo renglón. Con el **teclado digital abierto** vuelve el cuadro de siempre (Código y Producto en un renglón, Cantidad y **+** en el siguiente) y la lista cede lugar.
- **Líneas cargadas:** una por renglón, letra de 14 px, encabezado fijo y filas alternadas. El **nombre del producto y la cantidad van en negrita** (la misma negrita que en Movimientos y Elaborados); el **código** tiene su columna y también va en **negrita**, igual que el producto (desde el 2026-11-19); la columna **#** tiene la letra un punto más chica (13 px). El producto tiene lugar para unos **30 caracteres** y la cantidad queda pegada a él; si el nombre es más largo, sigue en un segundo renglón de la misma fila.
- **Botones al pie de la columna derecha:** **Modificar** (o **Guardar stock**), **Eliminar** y **Cancelar** están debajo de Resumen, Observaciones y Datos del registro, siempre a la vista.
- **Balanza como icono:** el interruptor pasó a un **icono de balanza con «Balanza» en chiquito**, **verde** si está activada y **gris** si no (se toca, o con la tecla **`*`**, que la activa o desactiva y **deja el cursor en Cantidad**; tocar el icono hace lo mismo). Con la balanza activa, **Cantidad** queda de solo lectura pero bien visible (fondo verde con el peso); **Código y Cantidad** van en negrita y **todo campo con el cursor se marca con borde verde**. **Enter**: Código ↵ pasa a Cantidad y Cantidad ↵ **registra la línea** y vuelve a Código. En el celular el icono sigue oculto, como antes.
- **Cursor al abrir (2026-11-13):** al abrir un registro **nuevo** el cursor queda en el campo **Código** del producto. Si el registro ya existe (o la pantalla está en modo ver) no se mueve. El sistema insiste unos segundos porque otras partes de la pantalla (borradores, avisos) le sacaban el foco al cargar; deja de insistir apenas tocás algo.
- **Sucursal y Fecha en negrita (2026-11-13):** igual que en Elaborados y Movimientos.
- **Fila resaltada, # y orden:** al pasar el mouse por una fila se pinta de azul tenue. La tabla tiene una columna **#** (número de carga, no cambia al ordenar), **Código** (columna propia que **reserva 14 caracteres**; si el código es más largo sigue en el renglón de abajo), **Producto** (pegado a Cantidad), **Cantidad**, **Bal**, **Creado** y **Acción**. **Todos los encabezados ordenan con un clic** (menos Acción; otro clic invierte el sentido y la flecha ↑/↓ marca la columna): **#**, **Código**, **Producto**, **Cantidad**, **Bal** y **Creado**; arranca por **#** ascendente. (Antes el código iba debajo del nombre y se ordenaba desde un link dentro del encabezado «Producto · Código».) **Ver acumulados** también tiene **#** (orden de primera carga del producto) y se ordena por **Código**, **Producto**, **Cantidad** o **Veces**. En el modal, la columna **Veces** (la última) dice en cuántos ítems de la tabla está cargado ese producto: **×1** en gris es lo normal; **×2 o más** va en ámbar con ⚠ (posible carga duplicada). Tocando la fila (o con Enter) se despliegan las cargas una por una, con su **Ítem #** de la tabla principal, y al pie el total, que coincide con la fila. Arriba hay un resumen («N productos distintos en M ítems · ⚠ X repetidos») y el tilde **Solo repetidos** deja únicamente los repetidos. Al abrir el modal todo arranca cerrado y sin filtro.
- **Resumen, Observaciones y Datos del registro** quedan a la derecha; **Observaciones** crece con el texto mientras escribís; al mirar un registro guardado muestra el texto más un renglón, hasta 5 (con más texto aparece la barra para desplazarse).
- **PENDIENTE (no medido en el navegador):** la altura con la caja de **Pesaje vinculado** de un **Ajuste** ya guardado y el modo oscuro.

## Abrir en una ventana independiente (computadora)
El botón con el icono ↗ (arriba a la derecha, antes de *Pantalla completa*; solo con 1200 px o más) abre el stock en **otra ventana del navegador** sin menú lateral, sin barra superior y sin pie (el título empieza con **«Stock ·»**). Vuelve a estar visible desde el 2026-11-13 (estaba oculto desde el 2026-11-04) y es **el mismo comportamiento que Movimientos**:
- **Tamaño:** **un tercio del ancho de la pantalla y todo el alto** (piso de 480 px); se abre centrada. Mismo diseño compacto que Movimientos: Sucursal / Fecha / Acción en un renglón con la etiqueta chica arriba, el cuadro azul **Agregar producto** en dos renglones, la tabla sin la columna *Creado* (la hora queda en el tooltip) y debajo Resumen (ítems y cantidad), Observaciones y los botones. «Stock sin guardar» queda como icono con el número.
- **Se cierra sola al guardar (2026-11-13):** en la ventana independiente, después de guardar y cerrar el aviso «El movimiento de stock se registró correctamente» (sale en el listado y se cierra solo a los 2 s o con OK), la ventana **se cierra automáticamente** (antes volvía al listado dentro de la misma ventana). Si el navegador no deja cerrarla (por ejemplo, una pestaña común abierta con `?ventana=1`), se va al listado como antes. **Desde 2026-11-24:** si la ventana **arrancó en el listado** (la abriste desde el menú lateral con el clic derecho o la rueda, o es la app instalada), al guardar **vuelve al listado** en la misma ventana y no se cierra; solo se cierra la que abriste directo en el formulario (botón ↗ *Abrir en ventana* del editor).
- **Quién opera:** como no hay barra superior, la barra de la pantalla muestra al lado de *Volver* el **usuario con sesión** y, si es la **cuenta de producción**, una etiqueta amarilla **«Operador: <nombre>»** con el operador elegido antes de entrar. La lista para elegir el operador pone primero a los últimos elegidos en esta PC (desde 2026-12-08; ver [los últimos de esta PC aparecen primero](ayuda:concepto/elegir-usuario-ultimos-primero)).
- Si ya hay una ventana abierta de esta pantalla, se la trae al frente. Con cambios sin guardar el botón avisa y no abre (Movimientos sí puede pasar lo cargado).

## En el celular
- **Líneas cargadas:** se ven como una lista. Arriba el producto y la cantidad; abajo el código (`Cód. 132`), la **hora de carga** y el icono de **balanza** (azul = pesado en balanza, gris = no). Si la línea se cargó **otro día** que el registro, en vez de la hora aparece fecha y hora en ámbar. Las etiquetas **No contado** y **Pesaje #N** quedan junto al nombre del producto. El botón rojo de la derecha **quita la línea**. En la computadora es una tabla (ver arriba).
- **Orden:** en el celular arranca con **lo último cargado arriba**. Con el selector de la derecha se puede cambiar (primeros primero, código, producto, cantidad). En la computadora se ordena tocando los encabezados, como siempre.
- El orden en que se ven las líneas **no cambia el orden en que se guardan**: siempre se guardan en el orden en que se cargaron.
- El selector de orden y la **lupa de búsqueda** **siguen activos en el modo ver** (cuando los campos y la tabla están bloqueados): solo cambian cómo se ven las líneas.
- **Botones:** en un **Pesaje**, **Vincular compra** y **Vincular pesajes** van uno al lado del otro. En **Agregar producto**, **Ver acumulados**, **Ver Porc(%)** y **Productos no cargados** (los que corresponden a la acción elegida) son iconos a la derecha del título (desde 2026-11-25).
- **Pantalla más baja (desde 2026-11-25):** **Sucursal** y **Acción** van en un renglón (el botón de cambiar la acción es solo el icono) y la **Fecha** debajo. En **Agregar producto**, **Código** y **Producto** van juntos y debajo **Cantidad** y **+**.
- **Barra de arriba en una sola línea (2026-12-04):** **Volver** a la izquierda y, a la derecha, **Stock sin guardar** y **Pantalla completa**, en el mismo renglón; en un **Pesaje** el estado del ajuste va también ahí. El botón de borradores queda **solo con el icono del reloj y el número** de borradores (el nombre aparece al mantener apoyado el dedo). Si en un celular muy angosto no entra todo, la barra pasa a dos renglones en vez de desbordar. **En modo ver** (un registro guardado) el chip gris **Solo lectura** **no se muestra en el celular** (2026-12-04): la franja «Estás viendo este registro…» ya lo dice y el botón **Modificar** está en la misma barra, que sigue en una línea.
- **Cuadro «Agregar producto» más bajo (2026-12-04):** las etiquetas **Código**, **Producto** y **Cantidad** pasan a ser el **texto de fondo** de cada campo (se ven mientras el campo está vacío y siguen disponibles para lectores de pantalla) y las columnas son proporcionales al ancho. El cuadro mide unos **105 px de alto** (antes ~150 px).
- **Lo último agregado se ve en la lista (2026-12-04):** el resumen «N · total» junto al título y la franja verde con el último producto agregado (2026-11-25) se **quitaron** para ahorrar altura. La lista queda justo debajo del cuadro y arranca con **lo último cargado arriba**: el producto recién agregado se ve ahí (su fila destella en verde) y se corrige con el lápiz de la fila. Al agregar, la página **no se desplaza**.
- El **Enter** del teclado del teléfono en **Código** busca el producto y en **Cantidad** agrega la línea. Si la balanza no está conectada, en el celular no se muestra el aviso.
- El resumen de abajo muestra **Total items** y **Total cantidad** lado a lado; **Acción** y **Usuario** van en una línea y, si no caben juntos, el **Usuario** pasa a la línea de abajo (antes se pisaban, 2026-12-04).

## Signo de las cantidades según la acción
Al **cambiar la acción** (botón **Cambiar** junto a la acción) las cantidades **ya cargadas** se ajustan solas, y el sistema avisa con un mensaje verde sobre la tabla cuántas líneas cambiaron:

| Pasás a | Qué pasa con las líneas ya cargadas | Las que cargues después |
|---|---|---|
| **Egreso** | todas pasan a **negativas** | se cargan en negativo (tipeás el número en positivo y se convierte solo) |
| **Ingreso, Cierre o Pesaje** | todas pasan a **positivas** (también si venías de Ajuste con negativas) | deben ser mayores a cero |
| **Ajuste** | **no cambian** (si venías de Egreso quedan negativas) | positivas o negativas, como las tipees |

- El cambio es solo en pantalla: **queda definitivo al tocar Guardar**. Si cambiás de acción y volvés a la anterior, las cantidades que pasaron a positivas o negativas **no vuelven a su signo original** (por ejemplo, Ajuste → Ingreso → Ajuste deja todo positivo).
- El texto de ayuda debajo de **Cantidad** dice la regla de la acción elegida.

## Botones − / + de ancho (ventana independiente y app instalada, desde 2026-11-17)
- En la **ventana independiente** y en la **app instalada** (no en una pestaña normal) hay dos botones **−** y **+** justo a la izquierda de «… sin guardar», arriba a la derecha. Cada clic achica o agranda el **ancho de la ventana un 10 %** del ancho con que se abrió (mínimo 50 %, máximo el ancho de la pantalla). **El borde derecho de la ventana queda fijo**: crece o se achica hacia la izquierda y, si llega al borde de la pantalla, sigue creciendo hacia la derecha (desde 2026-12-31); el alto no cambia. Podés tocar varias veces sin mover el mouse: los botones quedan debajo, aunque la ventana cambie, y vuelven a su lugar al alejarlo.
- Dejá el mouse sobre un botón para ver el nivel actual. Se recuerda el último ancho de cada sección; en la app instalada lo recuerda el navegador.
- Si el navegador no deja cambiar el tamaño de la ventana, avisa «El navegador no permite cambiar el tamaño de esta ventana».
- **Marco y agarres (desde 2026-11-20):** la ventana independiente y la app instalada tienen un **marco azul con un filete naranja por fuera** (así se distingue del fondo, sea oscuro o claro). Pasá el cursor por un **lado** (se resalta en blanco y el cursor cambia) y arrastrá para cambiar el **ancho** (lados izquierdo y derecho) o el **alto** (arriba y abajo); en una **esquina** cambia los dos. El borde de enfrente queda fijo, hay un tamaño mínimo y la ventana no sale de la pantalla. Si la pantalla tiene barra de desplazamiento, el marco de ese lado queda junto a ella. No aparece en el punto de venta ni en una pestaña normal.
- **Título de la ventana (desde 2026-11-20):** en la ventana independiente y en la app instalada, arriba hay una **franja azul con el nombre de la sección** (por ejemplo «Stock» o «Movimientos») y, al lado, el nombre de la pantalla. El título del sistema (barra de título, Alt+Tab, barra de tareas) pasa a ser «Sección · Pantalla», sin el «- CarniSys» del final. La franja le resta unos 28 px de alto a la tabla. **Arrastrando la franja con el botón izquierdo del mouse se mueve la ventana** (como la barra superior del sistema); no sirve en una ventana maximizada.
- Van a la izquierda de «… sin guardar»; si ese botón no existe (con SQL Server los borradores están apagados, por ejemplo en Servidor SM), van a la izquierda de «Pantalla completa» (desde 2026-11-24; antes no aparecían). Solo en Stock, Movimientos y Elaborados (carga completa) y, desde 2026-12-31, en sus listados; no en los POS.
- Probado en la app instalada con Chrome 159 (2026-12-31). PENDIENTE: Edge.

## Desde el POS (desde 2026-11-18)
También se abre desde el botón **Cargas** del POS (ingreso, egreso, pesaje o ajuste nuevo, sin salir de la caja): minimizable, con aviso «en curso» y con la lista de lo cargado desde la apertura de la caja. Ver [Punto de venta](ayuda:pantalla/Ventas.POS), sección «Cargas desde el POS».

## Botones sin foco del teclado (2026-11-19)
- **Guardar stock**, **Cancelar** y **Modificar** (atajo: Alt+Enter para Guardar o Modificar). **no toman el foco**: Tab no se detiene en ellos y, al hacer clic, el cursor sigue donde estaba (no queda el recuadro de foco ni un Enter o Espacio posterior los vuelve a activar). Solo responden al **clic** o al **atajo** de la pantalla.
- **Enter dentro de un campo no guarda** la pantalla (antes el navegador lo trataba como un clic en Guardar). Enter sigue haciendo lo suyo en los campos que lo usan (Código, Cantidad, editor de línea).
- Detalle técnico: `sin-foco-botones.js` + atributo `data-sin-foco` en cada botón; ver `docs/DECISIONS.md` (2026-11-19).

## Balanza y la tecla * (2026-11-19)
- **Sin balanza conectada, `*` deja el campo de cantidad vacío.** Si ya habías tipeado un valor a mano (por ejemplo 1,5) y apretás `*` para leer la balanza, aparece el aviso de que no hay balanza y la cantidad queda **vacía**: así un Enter distraído no guarda el valor viejo.
- **Al desactivar la balanza** (`*` otra vez o destildar el icono) mientras se estaba leyendo, la cantidad también se **vacía**.
- **Si la balanza se desconecta sola** con la lectura activa (y solo si en algún momento desde que se abrió la pantalla se había leído la balanza), la pantalla pasa a carga manual, vacía la cantidad y avisa «Se perdió la conexión con la balanza…». Espera dos chequeos seguidos sin conexión (aprox. 1 s) para no cortar por una falla momentánea.
- Detalle técnico y motivo: `docs/DECISIONS.md` (2026-11-19, tecla * de la balanza). Verificado solo por lectura de código; PENDIENTE probarlo con una balanza real.

## Peso siempre actualizado de la balanza (2026-11-20)
- **Al abrir la pantalla con la balanza activada, el peso se lee solo y se actualiza todo el tiempo.** Antes, si el icono venía activado de entrada, **Cantidad** no se leía hasta elegir el primer producto (o tocar `*`) y quedaba el peso del momento en que se abrió la pantalla.
- **Cantidad muestra solo un peso fresco.** Si la balanza deja de mandar pesos nuevos (agente de balanza trabado o que no responde, cable flojo), en aprox. 1,5 s el campo **se vacía** y el estado de la balanza dice *«Lectura congelada (sin peso nuevo)»* o *«Agente no detectado»*; enseguida se pasa a carga manual con el aviso *«Se perdió la conexión con la balanza…»*. Nunca queda a la vista un peso viejo.
- **Enter (o +) con la balanza activa** usa el peso de la última lectura fresca de la balanza (no lo que haya quedado escrito en el campo). **No registra** y avisa si: no hay lectura fresca (*«Esperando lectura de la balanza…»*), el peso está **inestable** (*«Peso inestable: esperá a que la balanza se estabilice…»*) o la balanza marca cero.
- Si vuelve a pasar que el peso no se actualiza, ver `docs/07-operacion-y-soporte/incidencias-frecuentes.md` (2026-11-20). Detalle técnico: `docs/DECISIONS.md` (2026-11-20, «Balanza: lectura vigente»).
- Verificado el 2026-11-20 en la pantalla real con un agente de balanza simulado (peso que cambia, lectura congelada, agente colgado, peso inestable). PENDIENTE: probarlo con una balanza real.

## Leer el código con la cámara (2026-11-20)
El botón de la cámara exige **dos lecturas iguales seguidas** y ahora acepta también **UPC-A** (12 dígitos: un EAN-13 que empieza con 0; antes decía «Código inválido»). La cámara queda abierta para el siguiente producto y tras cada lectura hay una pausa de 2 s. El recuadro es más alto (120 px) y muestra el **centro** de la imagen, que es lo que se lee. Detalle y consejos: concepto «Leer códigos de barra con la cámara del celular» (`conceptos/lectura-codigo-barra-camara.md`).

- **Aviso «Salir sin guardar» (desde 2026-11-20):** el foco arranca en «No, quedarme» con borde marcado; Enter solo activa el botón con foco y las flechas pasan a «Sí, salir». Ver [aviso «Salir sin guardar»](ayuda:concepto/aviso-salir-sin-guardar).
- **Si se corta internet mientras cargás (desde 2026-12-26):** un aviso arriba dice hasta qué producto llegó la copia de seguridad y cómo recuperarla. Ver [Se cortó internet mientras cargaba](ayuda:concepto/corte-de-internet-al-cargar).

## Doble clic o Enter repetido al guardar (2026-11-26)
Un doble clic en **Guardar**, varios **Enter** / **Alt + Enter** o un reintento con **los mismos datos** (por ejemplo, después de que se cortó la conexión) guardan **una sola vez**: no se crea otro registro. Al tocar **Guardar stock** el botón pasa a **«Guardando…»** hasta que se abre el listado; si un aviso frena el guardado (código sin agregar, «Guardar en cero»), el botón sigue disponible. Si cambiás algo y volvés a guardar, sí se guarda. Ver [Un doble clic en Guardar no guarda dos veces](ayuda:concepto/guardado-unico).

## Aviso «Revisá la fecha» (desde 2026-12-22)
Si al guardar la fecha está a **un mes o más** de hoy, para atrás o para adelante, aparece *«Pusiste 22/12/2025 y hoy es 22/12/2026. ¿Es correcto?»*. **Corregir fecha** (también Enter o Esc) vuelve al campo Fecha sin guardar; **Guardar igual** guarda con esa fecha. Al modificar un registro solo avisa si cambiaste el día.

## Si no tenés permiso para la fecha (desde 2026-12-12)
Al **Guardar** sin permiso para la fecha, antes de enviar se pide tu clave y, si no alcanza, la de un usuario con permiso; las líneas cargadas quedan en pantalla. Lo mismo al tocar **Modificar** en un registro guardado. Ver [Guardar sin permiso](ayuda:concepto/autorizacion-de-otro-usuario).

## Generar el ajuste de un pesaje (desde 2026-12-21)
Lo puede generar quien tiene permiso para **cargar stock**. Sin él aparece «No tenés permiso para generar el ajuste de stock».

## Recuperar una modificación que quedó sin guardar (desde 2026-12-24; solo bases Postgres)
En **Stock sin guardar**, tocá **Cargar**. Si lo que quedó era la modificación de un movimiento ya guardado, se abre **ese movimiento**, listo para modificar y con lo que habías cargado. Al guardar se actualiza el mismo; no se crea otro.

- Un cartel amarillo avisa si alguien lo modificó después: guardar reemplaza esos cambios.
- Si no tenés permiso para modificarlo, se pide la autorización de siempre. Si cancelás, lo que quedó sin guardar sigue en la lista.
- Con otra carga a medio hacer en pantalla, primero hay que guardarla o cancelarla.

## Si otra persona guardó el movimiento mientras lo tenías abierto (desde 2026-12-24; solo bases Postgres)
Al guardar aparece un aviso con **quién lo modificó y cuándo**, por ejemplo *«Juan modificó … el 24/12/2026 a las 10:32, mientras tenías abierta esta pantalla. No se guardó nada…»*. Lo que cargaste sigue en pantalla: abrí el registro en otra pestaña para ver los datos actuales y volvé a cargar lo tuyo ahí.
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Son las ventanas **Vincular pesajes** y la de elegir la compra de un pesaje.

## A dónde vuelve (2026-12-27)

- **Volver**, **Cancelar**, **Guardar** y **Eliminar** regresan a la pantalla desde donde abriste el registro (el listado, **Líneas** u otro registro). En pantallas anchas el botón lo dice: *Volver a líneas*, *Volver al registro anterior*.
- Del control a su ajuste, o del pesaje a su cierre, **Volver** regresa al registro anterior; desde ahí, otro **Volver** regresa al listado. También después de **Generar ajuste**: el ajuste nuevo vuelve a su control.
- Una carga nueva vuelve al listado de Stock, como siempre.
