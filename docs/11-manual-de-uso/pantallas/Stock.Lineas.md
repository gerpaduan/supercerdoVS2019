---
pantalla: Stock.Lineas
titulo: Líneas de stock
rol: usuario
modulo: Stock
orden: 4
permiso: PENDIENTE (no verificado contra el código en esta revisión)
revisada: 2026-12-07
---
## Para qué sirve
Ver los **movimientos de stock con sus líneas** (producto y cantidad de cada ingreso, egreso, cierre, pesaje o ajuste), por sucursal y fechas. Se llega desde [Stock](ayuda:pantalla/Stock.Index) con **Ver lineas**, que lleva los filtros ya aplicados.

## Filtros
- En la **computadora** (pantalla de 1200 px o más) los filtros van en **una sola fila**: **Fecha desde**, **Fecha hasta** (con hora y segundos), **Sucursal**, **Producto**, **Tipo de operación** y **Buscar**. Debajo, en una barra, van los **cuatro totales**, el texto de estado, **Ver detalles** y **Volver al índice**. En una **ventana angosta con mouse** también se compactan (ver *En una ventana angosta con mouse*, más abajo); en el celular y la tablet se ven apilados, como antes.
- Ya no hay un título *Lineas de stock* en la pantalla (lo muestra la barra superior de la aplicación).
- **Fecha desde**, **Fecha hasta** y **Sucursal** consultan de nuevo: la sucursal recarga sola; las fechas esperan a **Buscar**. Mientras hay fechas sin aplicar, en la computadora el botón **Buscar** se pone **amarillo** y el texto de estado dice *Cambiaste las fechas: tocá Buscar para actualizar.* (también en una ventana angosta con mouse); en el celular y la tablet aparece la alerta amarilla.
- **Producto** (código o descripción) y **Tipo de operación** (Ingreso, Egreso, Cierre, Pesaje, Ajuste) **filtran en vivo** lo que ya está cargado, sin consultar de nuevo.

## Totales y lista
- Los totales (**Total Kg**, **Total pesos**, **Cantidad de lineas**, **Cantidad de registros**) siguen el filtro en vivo.
- Cada movimiento es una tarjeta con sus líneas; **Ver detalles** muestra los datos extra de todos a la vez y **Ver registro** abre el movimiento.

## Resto de la pantalla
PENDIENTE: documentar permisos, de dónde sale cada total y qué significa *Tipo / signo* (no verificado contra el código en esta revisión).

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos** (uno solo si entran; campos y botones más bajos, etiquetas chicas) y debajo, en **una barra**, los cuatro totales como **etiquetas de una línea**, **Ver detalles** y **Volver al índice** a la derecha. Para que entren, dos totales dicen solo *Lineas* y *Registros* (sin «Cantidad de»).
- El texto *Resultados actualizados.* no se muestra; el aviso de fechas sin aplicar sí, en su propio renglón, con **Buscar** en ámbar.
- Cada movimiento ocupa menos alto: el encabezado de la tarjeta es más bajo y la tabla tiene la letra un poco menor y las celdas con menos relleno.
- Lo que hay arriba del primer movimiento pasa de unos 475 a unos 150 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto; en la ventana independiente, unos 100). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Los totales van de a dos.
- Cada línea se ve como una fila corta (código, producto y cantidad; debajo el resto), sin desplazarse de costado (desde 2026-11-25). Las observaciones vacías no se muestran.
