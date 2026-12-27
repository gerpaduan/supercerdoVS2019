---
pantalla: Ventas.Index
titulo: Ventas
rol: usuario
modulo: Ventas
orden: 1
permiso: Venta.VerVentas (sin el permiso se muestra "Acceso denegado"; a los usuarios de producción les pide elegir el operador de Ventas antes de entrar)
revisada: 2026-12-27
---
## Para qué sirve
Ver las **ventas de un período**, agrupadas por día, con la cantidad y el total de todas las ventas que cumplen los filtros. Tocando una venta se **despliega** su detalle sin salir de la lista.

## Ver el detalle de una venta sin salir de la lista
- Tocá una venta (o, con el teclado, Enter o Espacio sobre ella): se despliega debajo con los **artículos** (un renglón por artículo en computadora: cantidad × precio, bonificación o recargo y subtotal), el comentario completo y las marcas de **Facturada** y **nota de crédito**. El **total** y la cantidad de artículos van en el pie, a la derecha de los botones (en celular, arriba de ellos). Volvé a tocarla para cerrarla. Podés tener **varias desplegadas a la vez** para compararlas.
- El panel se ve en **dos columnas** (si hay lugar): a la izquierda los **artículos** y el **total**; a la derecha la **forma de pago** (si fue mixta, cuánto en efectivo y cuánto en el otro medio) y los botones. En una pantalla angosta (celular) pasa a una sola columna.
- Dentro del panel hay **Modificar venta** y **Cambiar forma de pago** (solo si te corresponden, con las mismas reglas que en el [detalle completo](ayuda:pantalla/Ventas.DetalleVenta)) y **Abrir detalle**, que abre la venta completa en la misma pestaña (con Ctrl+clic se abre en otra). **Facturar, imprimir o mandar por email** se hace solo desde el detalle completo; el panel lo recuerda con un aviso.
- Al volver del detalle con la flecha **Volver**, la lista queda como estaba: las mismas ventas desplegadas y en la misma posición. Esto se recuerda en el navegador por pestaña y por período; si el navegador no lo permite, la lista vuelve simplemente al principio. Los filtros de Vendedor, Cliente, Forma de pago y Tipo comprobante ya tienen su propio recuerdo (ver arriba).
- Si no se puede cargar el detalle (venta inexistente, sesión vencida, venta de otro vendedor a una cuenta corriente reservada) el panel muestra el motivo; al cerrarlo y abrirlo de nuevo se reintenta.

## La lista viene de a 100 ventas
- **De a 100 (desde 2026-12-21):** se muestran las primeras 100 ventas y, al bajar, se cargan solas las siguientes (o con **Mostrar más**). Al pie dice cuántas se ven del total (*Mostrando 100 de 685*). **Cant.** y **Total** son siempre de todo el período filtrado. Buscar con Ctrl+F del navegador encuentra solo lo ya cargado.
- Al volver de un detalle se cargan de nuevo las que ya habías visto (hasta 1.000) para quedar en la misma venta.
- Si se corta la conexión mientras carga, aparece *No se pudo cargar el listado* con **Reintentar**.

## Filtros
- **Desde / Hasta**: al cambiarlos aparece el aviso de que hay filtros sin aplicar; tocá **Buscar** para recargar.
- **Sucursal**: al cambiarla, la pantalla se recarga sola.
- **Limpiar filtros** (debajo de *Buscar*): vuelve la pantalla a como se entra: hoy, todas las sucursales y sin vendedor, cliente, forma de pago ni comprobante. También olvida los filtros recordados.
- **Vendedor** y **Cliente**: escribiendo buscás por letras; con la **lupa** (o **F9** vendedor, **F10** cliente) elegís de una lista, de a uno o varios, y filtra **exacto** por esas personas. Ver [cómo funciona el selector](ayuda:concepto/selector-cliente-vendedor-proveedor). Cliente busca por razón social o identificación.
- **Forma de pago** y **Tipo comprobante**: se tildan en el desplegable.
- Vendedor, Cliente, Forma de pago y Tipo comprobante se aplican **en el momento** sobre **todo el período** (no solo sobre las ventas que se ven) y recalculan **Cant.** y **Total**. Los filtros quedan recordados en la sesión del navegador (al volver a la pantalla siguen puestos).
- **Balanza** (desde 2026-12-07; aparece si está cargada la fecha desde la que se marca el peso de balanza o si está prendido el registro de taras, ver [Configuraciones](ayuda:referencia/configuraciones)): **Con tara** (ventas con alguna línea pesada con la balanza tarada), **Con advertencia de tara** (alguna línea registrada igual pese al aviso de tara del POS) y **Con líneas a mano** (algún producto pesable con la cantidad escrita a mano). Se aplica en el momento, como Vendedor y Cliente, pero **no** queda recordado al volver a la pantalla. Cada venta lleva la marca **Con tara**, **Tara advertida** (o **Tara posible**, en ventas del 2026-12-07 y 08) o **Peso a mano**; el detalle de cada tara está en **Actividades** (filtro «Solo taras de balanza») y por línea en [Líneas de venta](ayuda:pantalla/Ventas.Lineas).

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre las últimas 500 ventas según **cuándo se cargaron**, de la más nueva a la más vieja, tengan la fecha que tengan. Sirve para encontrar una venta que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados) y no hay **Total**. Los demás filtros buscan dentro de esas últimas.
- Si tu permiso para ver ventas está limitado por días, acá ves igual las que **cargaste vos**.
- Con **Ventas → Ver y modificar** también se pueden modificar las ventas desde acá (ver [Detalle de venta](ayuda:pantalla/Ventas.DetalleVenta)).
- Las ventas se agrupan por el día en que se cargaron (*Cargadas el 22/12/2026*) y cada una muestra su fecha completa.

## Aviso de búsqueda pesada
Antes de cargar un período grande (desde **5.000 ventas**, configurable) aparece *Esta búsqueda puede demorar* con la cantidad.
- **Cambiar el período**: no carga nada; ajustá las fechas.
- **Buscar igual**: carga. La pantalla puede dejar de responder: esperá, sin cerrar ni recargar.

Aparece al tocar *Buscar*, al cambiar la sucursal, al entrar con un período recordado y en *Ver lineas* (que cuenta **líneas**, desde 1.500). Si no se puede contar, busca sin preguntar. Solo con base Postgres.

## Botones de arriba
- **Facturas**: abre el listado de [facturas](ayuda:pantalla/Ventas.Facturas) del mismo período y sucursal (no lleva Vendedor ni Cliente).
- **Ver líneas**: abre las [líneas de venta](ayuda:pantalla/Ventas.Lineas) con los mismos filtros (fechas, sucursal, vendedor, cliente y formas de pago). Si elegiste personas de la lista viajan **esas** personas; si escribiste, viaja el texto.

## Eliminar ventas cargadas por error o de prueba (solo administradores)
Es para ventas **mal cargadas o de prueba**. Una venta **con factura electrónica** o **en cuenta corriente** no se elimina: se anula como siempre, agregando la línea opuesta.

**Una sola:** tocá la venta y, en el panel (o en el [detalle completo](ayuda:pantalla/Ventas.DetalleVenta)), **Eliminar**.

**Varias:**
1. Arriba, **Seleccionar**. Cada venta muestra una casilla; tocarla la marca (no se despliega). Abajo aparece la barra con la cantidad y el total, **Seleccionar todas** (las ya cargadas en pantalla: la lista viene de a 100), **Cancelar** y **Eliminar**. Hasta 50 por tanda. Una venta que los filtros ocultan no cuenta.
2. **Eliminar** muestra la **advertencia**: cuántas ventas, por cuánto, cuáles son y **cuáles quedan afuera y por qué**. Tocá **Continuar**.
3. Elegí el **motivo**, poné **tu contraseña** y tocá **Eliminar N ventas definitivamente**.

**Motivo** (obligatorio): *Venta de prueba*, *Venta cargada dos veces*, *Error al cargar producto, peso o precio*, *La venta no se concretó* u *Otro* (se escribe, mínimo 10 caracteres). A los cuatro primeros se les puede agregar un detalle.

**Qué pasa al eliminar:**
- La venta deja de existir: no cuenta en totales, caja ni stock.
- Si se cobró con tarjeta, QR o transferencia, en la caja queda el asiento **Anulado** con la fecha de la venta.
- Si cobró **expendios**, vuelven a quedar pendientes.
- Si la **caja ya estaba cerrada**, pide confirmar (**Eliminar igual**) y deja el aviso en ese cierre.
- **No se puede deshacer.** Queda la copia completa con quién, cuándo y por qué en **Ver eliminadas** ([Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index)).

Solo con **tu usuario administrador**: con la cuenta compartida de producción no aparece. Tras 5 contraseñas erróneas se bloquea unos minutos.

## Notas
- PENDIENTE: no se verificó en esta revisión qué permiso muestra la entrada de esta pantalla en el menú.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos** (campos y botones más bajos, con la etiqueta chica arriba): 1) *Desde*, *Hasta* y **Buscar**; 2) *Sucursal* y **Limpiar filtros**; 3) *Vendedor* y *Cliente*; 4) *Forma de pago* y *Tipo comprobante*. El bloque conserva su ancho (el 60 % de la pantalla), por eso van de a dos.
- El texto *Resultados actualizados.* no se muestra (mientras busca, el botón dice *Cargando...*). El aviso amarillo de fechas sin aplicar sí, en su propio renglón debajo de los filtros.
- **Facturas** y **Ver lineas** (arriba) y la franja de cantidad y total quedan un poco más bajos.
- Lo que hay arriba de la lista pasa de unos 475 a unos 325 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Las fechas van una debajo de otra.
- Cada venta ocupa dos renglones: comprobante, forma de pago y cliente; abajo la caja y el id. El importe y la hora quedan a la derecha (desde 2026-11-25).

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
