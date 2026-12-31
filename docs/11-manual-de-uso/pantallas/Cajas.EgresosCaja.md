---
pantalla: Cajas.EgresosCaja
titulo: Egresos de caja
rol: usuario
modulo: Caja
orden: 1
permiso: EgresoCaja.VerEgresosCaja (ver el listado y marcar atendido) / EgresoCaja.AddOrEditEgresoCaja (cargar). Desde el POS no pide el permiso de carga. Eliminar: solo administradores
revisada: 2026-12-31
---

## Para qué sirve
Registrar la **salida de dinero de la caja** (gastos, retiros, etc.) y consultarlas. El listado se filtra por sucursal, usuario, tipo, texto (**Descripción / Detalle** busca en los dos, así se encuentra también por la observación), gasto, atención y fechas con hora (sin segundos: **Hasta 13:00** incluye todo el minuto 13:00; **Hasta 00:00** incluye el día entero). El formulario de carga también se abre desde el POS y desde las actividades de una caja.

## Cómo se usa
1. Tocá para crear un egreso nuevo (o **Modificar** en uno existente: se abre en solo lectura).
2. Completá **Sucursal, Fecha, Tipo, Descripción y Monto**. **Detalle** es opcional (se activa con el interruptor). Al abrir un egreso nuevo el cursor arranca en **Sucursal** (si el formulario la muestra; en el POS y en el egreso de una caja puntual no hay selector y arranca en Fecha o Tipo). **Enter** pasa al campo siguiente en ese orden (Sucursal, Fecha, Tipo, Descripción, Monto, Detalle); en **Tipo** también, después de elegir la opción.
3. Guardá con **Guardar egreso** (Alt+Enter). Al guardar se abre una ventana para el comprobante (ver abajo). Mientras se guarda, el botón queda deshabilitado: un doble clic o un Enter repetido no carga el egreso dos veces (lo mismo en **Calcular comisiones electrónicas**).
4. **Cargar en Lote** (interruptor a la izquierda de **Guardar egreso**, solo en un egreso nuevo): con el interruptor prendido, al guardar **no** se abre el comprobante ni se cierra la ventana; aparece un aviso corto («Egreso guardado») y vuelve el formulario vacío para el próximo, con la **fecha y hora del último egreso cargado** y el cursor en **Sucursal** (si el formulario la muestra) o, si no, en **Fecha**. Para terminar, cerrá la ventana. Los egresos cargados en lote se pueden imprimir después desde el listado. El interruptor vuelve a quedar apagado cada vez que abrís **Nuevo Egreso**. **PENDIENTE:** el recorrido completo no se probó todavía en el navegador.
5. El formulario de nuevo egreso y el de **Calcular comisiones electrónicas** usan letra y campos compactos (mismo tamaño que el resto de las pantallas).
6. **Calcular comisiones electrónicas** tiene dos filas de campos: **Sucursal, Desde, Hasta y Fecha del egreso**; y debajo **Tipo de egreso, % para todas, Aplicar y Recalcular**. Si tu usuario tiene sucursal fija, el campo Sucursal muestra el nombre sin desplegable. **PENDIENTE:** el aspecto en pantalla no se verificó todavía en el navegador.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 egresos según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un egreso que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados) y no hay **Total**. Los demás filtros buscan dentro de esos últimos.
- Si tu permiso para ver egresos está limitado por días, acá ves igual los que **cargaste vos**.
- No incluye los *Pago Electronico* ni los de cuenta corriente que genera cada venta.
- El historial y **Marcar atendido** de un egreso con fecha vieja siguen pidiendo el permiso de siempre.

## Aviso «Revisá la fecha» (desde 2026-12-22)
Si al guardar la fecha está a **un mes o más** de hoy, para atrás o para adelante, aparece *«Pusiste 22/12/2025 y hoy es 22/12/2026. ¿Es correcto?»*. **Corregir fecha** (también Enter o Esc) vuelve al campo Fecha sin guardar; **Guardar igual** guarda con esa fecha. Al modificar un egreso solo avisa si cambiaste el día. Desde el POS o dentro de una caja no aparece: ahí la fecha tiene que caer en la caja abierta.

## Tipos de egreso
Con **Tipos Egresos** se ve la lista y se crean tipos (**Nuevo**). **Editar** (o doble clic en la fila) abre el tipo **en solo lectura**: tocá **Modificar** para cambiarlo y después **Guardar cambios**. **Volver** regresa a la lista. Los tipos marcados **Sistema** no se editan ni se eliminan.

## Marcar atendido (desde 2026-12-08)
Sirve para controlar que alguien se haya ocupado de un egreso (por ejemplo, que se retiró el dinero guardado en el cajón).

**Qué egresos lo piden:** los de un tipo marcado **Requiere atención**. Se marca en **Tipos Egresos** (al crear o modificar el tipo) y es **independiente de «Es gasto»**. La lista de tipos tiene la columna **Atención**.
- Al instalar la función ningún tipo viene marcado.
- Solo piden atención los egresos **cargados desde que se marcó el tipo**; los anteriores no.
- Si se desmarca el tipo, los pendientes dejan de pedirla y los ya atendidos conservan la marca.
- Los tipos que carga el sistema (**Compra**, **Cta Cte**, **Pago Electrónico**, **Pago | Cobro**) no se pueden editar, así que no piden atención.

**Cómo se marca:** en la columna **Atención** de la tabla (o en la tarjeta, en pantalla angosta) tocá **Marcar atendido**. Se abre una ventana con el tipo, la fecha del egreso, el importe, la hora y tu nombre: **OK** (o Enter) confirma. Con **Cambiar fecha de atención** podés indicar otra fecha y hora: no puede ser anterior al egreso ni futura.
- **Observación (queda en el Detalle), opcional:** es el **Detalle** del egreso. Si ya tiene, aparece cargada y podés agregarle, corregirla o borrarla (hasta 500 caracteres); se ve también en el comprobante. En el **Historial** queda quién la cambió, con el texto anterior y el nuevo. No marca el egreso como *Modificado*. Si otra persona la cambió mientras tenías la ventana abierta, avisa y no guarda: cerrala y volvé a abrirla.
- Puede marcar **cualquier persona que pueda ver este listado**. Queda guardado quién marcó, la fecha de atención y cuándo se marcó.
- Una vez atendido, la fila muestra **quién y cuándo**. Al tocarlo se ven los datos y, solo para **quien lo marcó o un administrador**, **Cambiar fecha de atención** y **Quitar atendido**. Este último muestra la observación, por si querés corregirla, y se confirma con el botón rojo **Quitar atendido**.
- Al marcar o quitar aparece por 2,5 segundos un **aviso** con el tipo, el importe y la fecha del egreso. Se cierra antes con la **X** (en el celular, también tocándolo); en la computadora no se va mientras tengas el mouse encima.
- Si después de atendido se cambia el **importe**, no se bloquea: aparece **Modificado después de atendido**.
- El programa de escritorio no muestra la marca.

**Buscar pendientes:** el filtro **Atención** ofrece *Todos*, *Requieren atención*, *Sin atender* y *Atendidos*; Items y Total corresponden a lo filtrado. El cartel **Sin atender: N en total** (al lado de Items y Total) cuenta los pendientes de **todas las fechas** que podés ver en la sucursal elegida; al tocarlo se muestran todos, con los demás filtros en blanco.

## Historial de un egreso (desde 2026-12-08)
Desplegá la fila (flecha) y tocá **Historial**: lista cada modificación (importe, tipo, fecha, sucursal, descripción, detalle, conteo), cada vez que se marcó o se quitó el atendido y cada cambio de fecha de atención, con usuario y fecha. No se puede editar ni borrar.
- Incluye las correcciones automáticas que hace el sistema al corregir una compra o un pago.
- Empieza a registrar desde que se instaló la función: lo anterior no está.
- **No** registra los cambios hechos desde el programa de escritorio, ni el cambio de sucursal que se hace al mover una caja entera de sucursal.
- Los administradores ven los mismos cambios en [Actividades](ayuda:pantalla/Actividades.Index).

## Eliminar un egreso (solo administradores)
Botón del tacho en la fila (**Eliminar** en la tarjeta). Pide **motivo**, usuario y contraseña. Si el egreso cae en una **caja ya cerrada**, pide confirmarlo y queda el aviso en ese cierre.
- Solo aparece en egresos **sin vínculo**: no se pueden eliminar los de una **compra**, los de **cuenta corriente** (pagos o cobros) ni los **pagos electrónicos** de una venta. Un egreso de tipo *Compra* cargado a mano, sin compra detrás, sí se puede.
- Lo eliminado queda en [Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index) (botón **Ver eliminados** de esta pantalla) y en [Actividades](ayuda:pantalla/Actividades.Index). **No se recupera**: si hace falta, se carga de nuevo.
- No se envía mail de aviso.
- Con la cuenta de producción no se puede eliminar.

## Con la cuenta de producción (ver y marcar atendido)
- Si entrás con la **cuenta compartida de producción**, al abrir **Egresos de caja** se pide **autorizarte**: elegís tu usuario y escribís tu contraseña. Tu usuario tiene que tener el permiso **Ver egresos de caja**; si no, aparece *«Ese usuario no tiene permiso para ver egresos de caja»*. Si te equivocás de contraseña varias veces, se bloquea por un rato.
- Una vez adentro es **de consulta**: se ve el listado y se puede filtrar, desplegar el detalle y el historial, **imprimir el comprobante** y **marcar atendido** (queda a nombre de quien se autorizó), pero **no** están **Nuevo Egreso**, **Calcular comisiones electrónicas**, **Tipos Egresos**, **Modificar**, **Eliminar** ni **Ver eliminados**. Arriba aparece *«Consulta como (tu nombre)»*. Los límites de días de tu permiso se aplican a las fechas que puedas ver.
- **La autorización termina apenas cambiás de pantalla** (cualquier otra, incluso *Cajas abiertas*); para volver hay que autorizarse de nuevo. Si la sesión se vence con la pantalla abierta, al buscar aparece un aviso y la página se recarga para pedir la autorización otra vez.
- Un usuario común (no la cuenta de producción) entra directo, como siempre.
- **PENDIENTE:** el recorrido completo (login, tabla y caducidad al navegar) no se probó todavía en el navegador.

## En la computadora (pantalla de 1200 px o más)
Modo compacto del listado de **Egresos de caja** (el que se abre desde el menú, no el del POS ni *Mis actividades*):
- **Filtros arriba, con las fechas primero** (Desde, Hasta, Sucursal, Usuario, Tipo, Descripción / Detalle, Gasto, Atención y Buscar). En ventanas de menos de ~1550 px van en **dos filas**; desde ~1550 px, en **una sola**. La fecha se ve siempre completa, con hora y minutos.
- **Una sola barra debajo de los filtros** con **Items y Total** (se recalculan al buscar), el estado de la búsqueda, **Vista completa** y los botones **Nuevo Egreso**, **Calcular comisiones electrónicas** y **Tipos Egresos** (los administradores además **Ver eliminados**, que por debajo de ~1550 px es solo el ícono del tacho). Con egresos sin atender, en ventanas de 1200 a ~1300 px la barra ocupa dos renglones. En ventanas de 1200 a 1400 px el texto «Resultados actualizados» no se muestra para dejar lugar a los botones.
- **Si cambiás las fechas y todavía no buscaste**, no aparece la alerta amarilla de siempre: **Buscar se pone amarillo** y la barra dice *«Cambió la fecha: presioná Buscar para actualizar»*. Al buscar vuelve a lo normal.
- **Tabla:** una línea por fila (la Descripción baja de renglón solo si es larga). El **Monto** se ve con la **misma letra que las demás columnas** (antes iba más grande y en negrita), en todos los anchos. En **Creado** la fecha y el usuario van en la misma línea (el nombre se corta si es largo; el nombre completo está en la fila desplegable).
- El **Detalle** de la tabla muestra la primera línea cortada a ~9 rem (el texto completo está en la fila desplegable).
- Con una ventana de **1200 px** la tabla puede tener scroll horizontal propio (no entran las 9 columnas con el menú lateral abierto).
- **Menos de 1200 px:** ver abajo. La tabla sigue siendo tabla entre 768 y 1199 px; por debajo de 768 px se ve como tarjetas.

## En ventana angosta (menos de 1200 px)
Desde el 2026-11-16, igual que **Movimientos**, **Stock** y **Elaborados**:
- **Computadora con mouse y ventana de menos de 1200 px:** los botones **Nuevo Egreso**, **Calcular comisiones electrónicas** y **Tipos Egresos** van en **un solo renglón**, y los filtros en **tres renglones compactos** con la etiqueta a la izquierda de cada campo: *Desde / Hasta*, *Sucursal / Usuario / Tipo* y, en el último, *Descripción / Detalle*, *Gasto*, *Atención* y *Buscar*. Items, Total y **Vista completa** quedan en una línea. Si cambiás las fechas y todavía no buscaste, **Buscar se pone amarillo** y aparece el aviso de siempre en su propio renglón (no la alerta grande). En una tablet los filtros siguen como antes.
- **Celular (menos de 768 px, desde 2026-12-08, como Movimientos):** los botones van en un renglón (**Nuevo Egreso** ancho; comisiones y Tipos Egresos solo con el ícono). Los filtros arrancan **plegados** en la barra **Filtros: …** (muestra la hora solo si el rango no es el día entero). Al abrirla: **Desde** y **Hasta** en un renglón cada uno, después *Sucursal / Usuario*, *Tipo / Gasto*, *Atención / Descripción* y **Buscar**. Items, Total y **Vista completa** van en un renglón y el cartel *Sin atender* debajo. Verificado el 2026-12-08 en el navegador con emulación de celular. **PENDIENTE:** celular real.
- **Menos de 768 px (celular o ventana muy angosta):** cada egreso del listado es una **tarjeta** con el mismo estilo que Movimientos: arriba la **fecha** y, a la derecha en gris, el **número de egreso**; abajo **Tipo y Monto**, la **Descripción**, el **Detalle** (si tiene), **Sucursal y Creado** (con la etiqueta **Modificado** si corresponde) la **atención** (si la requiere) y una fila de botones **Detalle**, **Imprimir**, **Modificar** y **Eliminar** (los dos últimos solo si se puede). **Detalle** despliega los datos completos debajo de la tarjeta. **Vista completa** los despliega todos. *Mis actividades* y *Actividades* del POS conservan sus tarjetas de siempre.
- Verificado el 2026-11-16 en el navegador con sesión real: filtros y tarjetas a 1000, 600 y 1500 px, **Detalle** y el filtro **Gasto** en tarjeta. **PENDIENTE:** modo oscuro y celular real (el panel emula táctil por debajo de 768 px, así que los renglones compactos de los filtros se vieron solo a 1000 px).

## Ver los pagos electrónicos (control)
- «Todos» **no** lista los pagos electrónicos ni la cuenta corriente: son movimientos que genera el sistema con cada venta y ensuciarían el listado.
- Para verlos, elegí **Pago Electronico** en **Tipo** y buscá. Muestra un renglón por venta cobrada con débito, crédito, QR o transferencia (la parte en efectivo de un pago mixto no entra).
- **La venta de cada pago** (desde 2026-12-31; solo bases Postgres): la fila dice, por ejemplo, **Venta Mixta · Venta #118432**. Tocá **Venta #…** para abrir el detalle completo de la venta; **Volver** te trae de nuevo al listado con los mismos filtros.
- **Al desplegar la fila** se ve la venta: productos, total, forma de pago (si fue mixta, cuánto en cada medio) y los botones **Modificar venta**, **Cambiar forma de pago** (los dos según tu permiso) y **Abrir detalle**. Abajo quedan la sucursal, quién lo cargó, el número de egreso y el **Historial**. **Eliminar** la venta se hace desde Ventas.
- Con **Vista completa**, cada venta se carga recién cuando aparece en la pantalla.
- Si cambiás la forma de pago, el pago anterior sigue en la lista y se agrega otro renglón **Anulado:** que lo descuenta. Los tres llevan a la misma venta.
- Si la venta ya no existe, el recuadro dice **No se encontró la venta**. Un pago electrónico cargado a mano, sin venta, se despliega como cualquier egreso.
- Con la cuenta compartida de producción, el recuadro pide identificarse: tocá **Venta #…** en la fila.
- **Rango máximo: 31 días.** Si elegís más, aparece un aviso amarillo y no se muestra nada hasta que achiques las fechas. Para ver solo la cantidad: **Items** y **Total** de la barra.
- No se modifican desde acá (se cambian desde Ventas). Los que no tienen venta asociada (cargados a mano en el pasado) también se ven y tampoco se pueden editar.

## Columna Creado
- Antes de **Acciones** (en el listado, en **Mis actividades** y en **Actividades**) hay una columna **Creado**: fecha y hora en que se cargó el egreso y, debajo en gris, quién lo cargó (en el listado de escritorio compacto, en la misma línea).
- Si el egreso se **modificó**, aparece la etiqueta amarilla **Modificado** con la fecha y hora de la modificación y debajo el usuario que lo modificó. No se marca en los movimientos que el sistema actualiza solo (Pago | Cobro, Cta Cte, Pago electrónico) ni en las anulaciones.

## Mis actividades y Actividades (POS y Cerrar caja)
- La tabla **no muestra la columna Detalle**: el texto (o el conteo de billetes) se ve **desplegando la fila** con la flecha o con doble clic. Si no hay nada cargado, la flecha se ve más tenue.
- **Botones** (desde el 2026-12-31): en la computadora son solo íconos, siempre en el mismo lugar: **Ver detalle** (flecha), **Modificar** (lápiz azul, solo si se puede) e **Imprimir**. Al pasar el mouse aparece el nombre. Quedan fijos a la derecha aunque la ventana sea angosta.
- **Creado** muestra fecha, hora y usuario en un renglón; si el egreso se modificó, abajo va **Modificado** con la fecha (y el usuario, si fue otro). En una ventana angosta la columna se oculta: la etiqueta **Modificado** pasa debajo de la descripción y el resto se ve al desplegar la fila.
- El listado completo de Egresos de caja sí conserva la columna **Detalle** y sus botones de siempre.
- **Venta vinculada** (desde el 2026-11-14): las filas **Pago Electronico** y **Cta Cte** de una venta muestran en Descripción solo el nombre de la venta (**Venta Mixta**, **Venta Debito**, **Venta Credito**…; en cuenta corriente, **Venta Cta Cte · nombre del cliente**), sin importes. Desde el 2026-12-31 los **Pago Electronico** suman **Venta #…**, que abre el detalle de la venta en la misma ventana; la flecha de volver del detalle regresa a estas actividades (con el filtro en **Todos**). Al **desplegar la fila** aparece el recuadro **Venta vinculada #N** (en cuenta corriente, con el **Cliente**: la razón social y, en gris y más chico, el nombre corto si es distinto) en **dos columnas** (desde el 2026-11-16): a la izquierda los productos y el total; a la derecha la **forma de pago** (si fue mixta, cuánto en efectivo y cuánto en el otro medio) y los botones **Modificar venta**, **Cambiar forma de pago** (solo si corresponden) y **Abrir detalle**, con el aviso de que facturar, imprimir o mandar por email se hace desde el detalle. En una ventana angosta pasa a una sola columna. La venta se carga recién al desplegar. En esas filas **no se muestra** el texto automático «Detalle: | Kgs | Precio | TOT» (lo reemplaza el recuadro de la venta, que ya trae los productos y el comentario). Si la venta no se puede leer, el recuadro muestra el motivo. No aparece en egresos de otro tipo ni con el motor SQL Server. (Verificado contra el código 2026-11-14; PENDIENTE probarlo en pantalla.)
- **Compras eliminadas:** al eliminar una compra hecha desde el POS aparece un egreso **ELIMINADO: …** (importe en negativo, o $ 0,00 si era en cuenta corriente). El egreso original queda con el aviso «Compra eliminada: ver el egreso ELIMINADO» y sin botón de modificar. En **Mis actividades** del POS las compras propias de la caja abierta tienen **Modificar** (ver [Ventas.POS](ayuda:pantalla/Ventas.POS)).
- **Actividades** (desde Cajas abiertas / Cerrar caja) usa el mismo formato compacto que **Mis actividades** del POS, para que Acciones y el resto de las columnas entren en pantalla.
- **Mi cierre** (solo en **Mis actividades** del POS, con tu caja abierta): abre una ventana para **contar tu caja** con el contador de billetes y dejar cargado el efectivo que tenés. Guardá con **Guardar mi cierre**. Al guardar aparece el aviso **"Se guardó correctamente el conteo de tu cierre de caja"** con las opciones de comprobante (cerrar, ticket térmico, PDF o mail) y después se cierra la ventana. El encargado lo ve al cerrar tu caja (ver [Cajas abiertas](ayuda:pantalla/Cajas.CajasAbiertas)). No es un egreso: no suma a los egresos ni cambia la diferencia. Solo disponible en empresas con base Postgres.
- **Modo actualizar:** si ya cargaste tu cierre, el botón pasa a **Actualizar mi cierre** (amarillo) y la ventana dice **Modo actualizar** con el importe y la hora de lo que cargaste antes. Lo que guardes lo reemplaza, y podés hacerlo hasta que el encargado cierre la caja.
- **Si cambiás el importe a mano** y ya hay un conteo de billetes que no coincide con ese importe, la ventana avisa en rojo que **el conteo de billetes se va a borrar**. Para guardar así hay que tocar de nuevo el botón (**Confirmar: guardar y borrar el conteo**). Si volvés a poner el importe del conteo, el aviso desaparece.

## Contador de billetes y conteo
- El botón de billetes junto al **Monto** (Alt+B) abre el contador. Al aceptar, el **total pasa al Monto** y el detalle del conteo se guarda en el campo **Conteo de billetes**.
- **Conteo de billetes** es de **solo lectura** y **no se mezcla con el Detalle**. Mientras está **vacío** aparece **plegado** (una línea con la etiqueta *vacío*); si tiene datos —al aceptar el contador, o en un egreso que ya lo trae— se **despliega solo**. Se puede abrir o cerrar a mano tocando el encabezado; **Limpiar contador** (visible con el conteo desplegado) lo vacía y lo vuelve a plegar. Cada aceptación del contador **reemplaza** el conteo anterior (si el total es 0 queda vacío).
- **Limpiar contador** deja el conteo vacío (no toca el monto).
- Cancelar o cerrar el contador sin aceptar no cambia nada.
- En el listado, el conteo se ve en la fila desplegable (flecha) de cada egreso. La letra del conteo es 2 pt más chica que la del resto (en el formulario y en el listado).

## Al guardar: comprobante
Se muestra una ventana con cuatro opciones (teclas **1** a **4**):
1. **Cerrar sin imprimir.**
2. **Imprimir ticket térmico:** **58 mm** u **80 mm** (se recuerda el último).
3. **Generar PDF:** se abre en otra pestaña.
4. **Enviar por mail:** el egreso no tiene persona asociada, así que el **email destino se escribe a mano**; asunto y mensaje vienen precargados y se adjunta el PDF.

**Reimprimir un egreso ya guardado:** con el egreso abierto en **modo vista** hay un botón **Imprimir** junto a **Modificar** (desaparece al activar la modificación, porque al guardar se ofrece de nuevo el comprobante). También en cada fila del listado (y en cada tarjeta en pantallas angostas) el botón de la impresora abre esta misma ventana (cerrar / ticket / PDF / mail).

El ticket respeta el que ya imprimía el sistema de escritorio: *Egreso Caja*, sucursal, vendedor, id, fecha, **tipo**, descripción, **monto**, detalle, el **conteo de efectivo** (nuevo, después del detalle), y fechas de creación / modificación. A diferencia del sistema de escritorio, el detalle sale completo (allá se cortaba en 5 renglones).

## Reglas y efectos
- Algunos egresos los genera el sistema (por un pago, una compra o una venta) y tienen reglas propias de modificación; **PENDIENTE** detallarlas en esta ayuda.
- Los egresos guardados **antes** de este cambio conservan el texto del conteo dentro del Detalle; no se migra.
- **Egreso de una caja ya cerrada:** si cargás un egreso con una fecha que cae dentro de una caja que **ya fue cerrada**, o modificás (monto, tipo, fecha o sucursal) uno que está en una caja cerrada, aparece el aviso *"Esta caja ya fue cerrada… el cierre va a quedar inconsistente"* y tenés que confirmar. Queda un aviso en el cierre de esa caja (ver [Cajas abiertas](ayuda:pantalla/Cajas.CajasAbiertas)). Desde el POS no pasa: ahí la fecha tiene que caer en la caja abierta.
- **PENDIENTE:** impresión física en la térmica y envío real de mail no verificados.

Ver también: [mapa de configuraciones](ayuda:referencia/configuraciones)

- **Aviso «Salir sin guardar» (desde 2026-11-20):** el foco arranca en «No, quedarme» con borde marcado; Enter solo activa el botón con foco y las flechas pasan a «Sí, salir». Ver [aviso «Salir sin guardar»](ayuda:concepto/aviso-salir-sin-guardar).

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- También en **Calcular comisiones electrónicas**: no recalcula con las fechas al revés.
