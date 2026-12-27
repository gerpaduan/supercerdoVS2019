---
pantalla: Stock.Lineas
titulo: Líneas de stock
rol: usuario
modulo: Stock
orden: 4
permiso: PENDIENTE (no verificado contra el código en esta revisión)
revisada: 2026-12-27
---
## Para qué sirve
Ver los **movimientos de stock con sus líneas** (producto y cantidad de cada ingreso, egreso, cierre, pesaje, control de stock o ajuste), por sucursal y fechas. Se llega desde [Stock](ayuda:pantalla/Stock.Index) con **Ver lineas**, que lleva los filtros ya aplicados.

## Filtros
- En la **computadora** (pantalla de 1200 px o más) los filtros van en **una sola fila**: **Fecha desde**, **Fecha hasta** (con hora y segundos), **Sucursal**, **Producto**, **Tipo de operación** y **Buscar**. Debajo, en una barra, van los **cuatro totales**, el texto de estado, **Ver detalles**, **Ver solo líneas** y **Volver al índice**. En una **ventana angosta con mouse** también se compactan (ver *En una ventana angosta con mouse*, más abajo); en el celular y la tablet se ven apilados, como antes.
- Ya no hay un título *Lineas de stock* en la pantalla (lo muestra la barra superior de la aplicación).
- **Fecha desde**, **Fecha hasta** y **Sucursal** consultan de nuevo: la sucursal recarga sola; las fechas esperan a **Buscar**. Mientras hay fechas sin aplicar, en la computadora el botón **Buscar** se pone **amarillo** y el texto de estado dice *Cambiaste las fechas: tocá Buscar para actualizar.* (también en una ventana angosta con mouse); en el celular y la tablet aparece la alerta amarilla.
- **Producto** (código o descripción) y **Tipo de operación** (Ingreso, Egreso, Cierre, Pesaje, Ajuste) **filtran en vivo**, sin tocar *Buscar*.

## De a 100 (desde 2026-12-21)
La pantalla muestra las primeras **100** tarjetas (en *Ver solo líneas*, 100 líneas) y trae más al bajar o al tocar **Mostrar más**; abajo dice *Mostrando 100 de …*. Los **totales de arriba, los filtros y el orden** siempre cuentan **todo el período**, no solo lo que se ve. Si se corta la conexión aparece **Reintentar**.

## Totales y lista
- Los totales (**Total Kg**, **Total pesos**, **Cantidad de lineas**, **Cantidad de registros**) siguen el filtro en vivo.
- Cada movimiento es una tarjeta con sus líneas; **Ver detalles** muestra los datos extra de todos a la vez y **Ver registro** abre el movimiento.

## Ver solo líneas (2026-12-07)
El botón **Ver solo líneas** (en la barra de los totales, junto a *Ver detalles*) cambia la pantalla de una tarjeta por registro a **una sola tabla con una fila por línea**; al tocarlo de nuevo (*Ver agrupado por registro*) se vuelve a las tarjetas. Es el mismo botón que en [Líneas de compra](ayuda:pantalla/Compras.Lineas) y [Líneas de movimientos](ayuda:pantalla/Movimientos.Lineas).
- Cada fila trae: **Fecha** del registro, **Tipo de operación**, **Sucursal**, **Usuario**, código, producto, cantidad/kg, **Signo**, observación de la línea y un ojo para **abrir el registro**. La observación del registro no se muestra en esta tabla (se ve en el registro).
- **Ordenar**: tocá el título de una columna; un segundo toque invierte el orden. Al abrir la vista viene ordenada por **Fecha**, de la más reciente a la más vieja.
- Los **filtros en vivo** (producto, tipo de operación) y los **totales** funcionan igual en las dos vistas. *Ver detalles* se oculta en la vista plana.
- El navegador **recuerda la vista elegida** al tocar *Buscar* o cambiar la sucursal.
- Verificado el 2026-12-07 con un usuario de prueba en la base local (74 registros, 984 líneas): cambio entre vistas, orden por fecha y por cantidad, filtros en vivo, totales, vista recordada al recargar, y anchos de 1100, 1366 y 1920 píxeles y celular. PENDIENTE: no se probó en modo oscuro.

## Resto de la pantalla
PENDIENTE: documentar permisos, de dónde sale cada total y qué significa *Tipo / signo* (no verificado contra el código en esta revisión).

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos** (uno solo si entran; campos y botones más bajos, etiquetas chicas) y debajo, en **una barra**, los cuatro totales como **etiquetas de una línea**, **Ver detalles** y **Volver al índice** a la derecha. Para que entren, dos totales dicen solo *Lineas* y *Registros* (sin «Cantidad de») y el botón **Ver solo líneas / Ver agrupado por registro** muestra solo su icono (con el mouse encima aparece el texto).
- El texto *Resultados actualizados.* no se muestra; el aviso de fechas sin aplicar sí, en su propio renglón, con **Buscar** en ámbar.
- Cada movimiento ocupa menos alto: el encabezado de la tarjeta es más bajo y la tabla tiene la letra un poco menor y las celdas con menos relleno.
- Lo que hay arriba del primer movimiento pasa de unos 475 a unos 150 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto; en la ventana independiente, unos 100). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Los totales van de a dos.
- Cada línea se ve como una fila corta (código, producto y cantidad; debajo el resto), sin desplazarse de costado (desde 2026-11-25). Las observaciones vacías no se muestran.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver registro** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Los filtros en vivo (producto, tipo de operación) y la vista **Ver solo líneas** también se conservan: quedan en la dirección de la página, así que sirven con **F5** o si guardás el enlace.
