---
pantalla: Elaborados.Lineas
titulo: Líneas de elaborado
rol: usuario
modulo: Elaborados
orden: 6
permiso: PENDIENTE
revisada: 2026-12-28
---
## Para qué sirve
Listado de **cada ingrediente utilizado** en los elaborados registrados (una fila por ingrediente de cada registro), por sucursal y fechas.

## Filtros
- En la **computadora** (pantalla de 1200 px o más) los filtros van en **una sola fila**: **Fecha desde**, **Fecha hasta** (calendario y botón de hora), **Sucursal**, **Descripcion** y **Buscar**. Debajo, en una barra, van los totales, el aviso de anuladas y el interruptor **Filtrar solo ingredientes**. En una **ventana angosta con mouse** también se compactan (ver *En una ventana angosta con mouse*, más abajo); en el celular y la tablet se ven apilados, como antes.
- Al cambiar la **sucursal** o las **fechas** hay que tocar **Buscar**. Mientras tanto, en la computadora, el botón **Buscar** se pone **amarillo** y el texto de estado dice *Cambiaste sucursal o fechas: tocá Buscar para actualizar.* (también en una ventana angosta con mouse); en el celular y la tablet aparece la alerta amarilla de siempre.
- **Descripcion** y **Filtrar solo ingredientes** filtran en vivo, sin tocar Buscar.

## Tarjetas de totales
- **Total Kg lineas** y **Total lineas**: suma de cantidades y cantidad de filas de la búsqueda, **sin contar las anuladas** (las que tienen algo en *Estado*).
- Las anuladas siguen apareciendo en la tabla (fila amarilla). Si hay alguna en la búsqueda, junto a las tarjetas (en la computadora, también en una ventana angosta con mouse) o debajo de ellas (en el celular y la tablet), en letra chica, dice cuántas *"anuladas excluidas del total de Kg y de lineas"*.
- Las tarjetas y el aviso **siguen el filtro en vivo**: se recalculan al escribir en *Descripcion* y al marcar *Filtrar solo ingredientes*, con las líneas que quedan visibles.

## Fórmula secreta
De los registros cuyo producto tiene una fórmula [secreta](ayuda:concepto/formula-secreta), no se muestran los ingredientes: aparece **una sola fila por registro** con *"Fórmula secreta"* y el total de kilos (el total general de la pantalla no cambia). El botón de la llave (**Ver fórmula**) abre el selector de usuarios (el mismo de Cerrar Caja): se elige de la lista una persona (solo aparecen quienes tienen permiso sobre fórmulas) y se escribe su contraseña; si valida, la pantalla se recarga con las líneas reales y las filas de ese producto muestran el botón **Ocultar fórmula**. Visible 5 minutos como máximo.

## Resto de la pantalla
PENDIENTE: documentar qué hace exactamente "Filtrar solo ingredientes" y el botón *Seleccionar* (no verificado contra el código en esta revisión).

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos** (campos y botones más bajos, con la etiqueta chica arriba de cada campo) y debajo, en **una barra**, los dos totales como **etiquetas de una línea**, el aviso de anuladas en letra chica (si no entra completo, termina en «…») y **Filtrar solo ingredientes** a la derecha. Es el mismo arreglo que [Elaborados](ayuda:pantalla/Elaborados.Index) en ese ancho.
- El texto *Resultados actualizados.* no se muestra; el aviso de sucursal o fechas sin aplicar sí, en su propio renglón, con **Buscar** en ámbar.
- Lo que hay arriba de la tabla (contando las pestañas) pasa de unos 570 a unos 220 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- **Pestañas de arriba (desde 2026-12-25):** si no entran todas, una flecha en el borde avisa que hay más de ese lado. Tocala, o deslizá las pestañas con el dedo.
- **Desde y Hasta (desde 2026-12-25):** la fecha se elige con el mismo calendario que en Compras y la hora con el botón de al lado, que abre una sola ventana con las horas y los minutos. Es igual en la computadora y en el celular. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Los totales van de a dos.
- Cada línea es una tarjeta: fecha y sucursal, elaborado, ingrediente y kilos, y el botón **Seleccionar** (desde 2026-11-25).

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Seleccionar** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Si no tenés permiso para ver ese registro, sale el aviso y te quedás en este listado, igual que estaba (2026-12-28).
- El texto escrito en el filtro sin tocar **Buscar** no se conserva.
