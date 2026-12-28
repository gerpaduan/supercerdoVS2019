---
pantalla: Movimientos.Lineas
titulo: Líneas de movimiento
rol: usuario
modulo: Movimientos
orden: 3
permiso: PENDIENTE (no se revisó el permiso exacto para entrar)
revisada: 2026-12-28
---
## Para qué sirve
Ver **cada movimiento entre sucursales con sus líneas** (producto, cantidad, unidades y si se pesó en balanza), con una tarjeta por movimiento, de un período. Se llega desde [Movimientos](ayuda:pantalla/Movimientos.Index) con **Ver lineas**, que lleva las sucursales y fechas ya aplicadas.

## Arriba de la pantalla
- El título **Líneas de movimiento** figura solo en la barra superior (ya no se repite como subtítulo).
- **Volver** (en la barra debajo de los filtros, a la derecha) regresa a Movimientos con las mismas sucursales y fechas.

## Filtros
- **Sucursal origen / destino**: al cambiarlas la pantalla se recarga sola. **Fecha desde / hasta**: al cambiarlas aparece el aviso; tocá **Buscar** para recargar.
- **Producto** (código o descripción) y **Estado**: se aplican en el momento y los totales de arriba se recalculan.
- **Ver detalles**: muestra en cada movimiento la fecha, las sucursales, el estado, el usuario y las observaciones.

## Líneas
Cada tarjeta lista las líneas con: **Código producto**, **Producto**, **Cantidad / kg**, **Total unidades**, **Balanza** (*Sí* si la línea se cargó con el peso de la balanza, *No* si no) y **Observación línea** (*Permite ingreso* si el operador forzó la línea aunque los kilos no coincidían con las unidades; *-* si no). El peso por balanza ya no figura dentro de la observación: tiene su propia columna.

## Ver solo líneas (2026-11-11)
El botón **Ver solo líneas** (debajo de los filtros, junto a *Ver detalles*) cambia la pantalla de una tarjeta por movimiento a **una sola tabla con una fila por línea**; al tocarlo de nuevo (*Ver agrupado por movimiento*) se vuelve a las tarjetas. Es el mismo botón que en [Líneas de compra](ayuda:pantalla/Compras.Lineas).
- Cada fila trae: **Fecha** del movimiento, **Sucursal origen**, **Sucursal destino**, **Estado**, **Usuario**, código, producto, cantidad/kg, total de unidades, **Balanza**, observación de la línea y un ojo para **abrir el movimiento**. Las observaciones del movimiento no se muestran en esta tabla (se ven en el movimiento).
- **Ordenar**: tocá el título de una columna; un segundo toque invierte el orden. Al abrir la vista viene ordenada por **Fecha**, de la más reciente a la más vieja.
- Los **filtros en vivo y los totales** funcionan igual en las dos vistas. *Ver detalles* se oculta en la vista plana.
- El navegador **recuerda la vista elegida** al tocar *Buscar* o cambiar una sucursal.

## De a 100 (desde 2026-12-21)
La pantalla muestra las primeras **100** tarjetas (en *Ver solo líneas*, 100 líneas) y trae más al bajar o al tocar **Mostrar más**; abajo dice *Mostrando 100 de …*. Los **totales de arriba, los filtros y el orden** siempre cuentan **todo el período**, no solo lo que se ve. Si se corta la conexión aparece **Reintentar**.

## Totales
Cuatro tarjetas: **Total Kg**, **Total unidades**, **Cantidad de líneas** y **Cantidad de registros** (movimientos), de todo lo que cumple los filtros.

## Verificado y pendiente
- Verificado el 2026-11-11 con un usuario de prueba en la base local: sin subtítulo, botón *Volver* chico, columna *Balanza*, cambio entre las dos vistas, orden por cantidad, filtro en vivo por producto y totales.
- PENDIENTE: no se probó con una línea cargada en balanza (los datos de prueba no tenían ninguna), en modo oscuro ni en celular.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos**: campos y botones más bajos, con la etiqueta chica arriba de cada campo. **Ver detalles** y **Ver solo líneas** quedan al final, a la derecha, junto a **Volver**.
- El aviso de fechas sin aplicar aparece en su propio renglón.
- Los cuatro totales van como **etiquetas de una línea** (*Total Kg*, *Total unidades*, *Lineas* y *Registros*: sin «Cantidad de», para que entren) y cada movimiento ocupa menos alto (encabezado más bajo, tabla con la letra un poco menor).
- Lo que hay arriba del primer movimiento pasa de unos 535 a unos 185 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). Las pantallas de 1200 píxeles o más se compactaron el 2026-12-25 (abajo).

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Los totales van de a dos.
- Cada línea se ve como una fila corta (código, producto y cantidad; debajo el resto), sin desplazarse de costado (desde 2026-11-25). Las observaciones vacías no se muestran.

## Pantalla compacta (desde el 2026-12-25)
- En la computadora todos los filtros van en **una sola fila** y debajo hay una barra con los cuatro totales, **Ver detalles**, **Ver solo líneas** y **Volver**. Cada movimiento lleva su encabezado en un renglón: **fecha, origen, destino y estado**.
- Al cambiar las fechas, el aviso es el texto *Cambiaste las fechas: tocá Buscar para actualizar* y el botón **Buscar** en amarillo. En el celular y la tablet sigue siendo el cartel amarillo.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver registro** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Si no tenés permiso para ver ese registro, sale el aviso y te quedás en este listado, igual que estaba (2026-12-28).
- Los filtros en vivo (producto, estado) y la vista **Ver solo líneas** también se conservan: quedan en la dirección de la página, así que sirven con **F5** o si guardás el enlace.
