---
pantalla: Compras.Lineas
titulo: Líneas de compra
rol: usuario
modulo: Compras
orden: 2
permiso: Compra.VerCompras (sin el permiso se muestra "Acceso denegado")
revisada: 2026-12-27
---
## Para qué sirve
Ver **cada compra con sus líneas** (producto, cantidad, precio y total), con una tarjeta por compra, de un período.

## Filtros
- **Sucursal**: al cambiarla, la pantalla se recarga sola.
- **Fecha desde / Fecha hasta**: al cambiarlas aparece el aviso; tocá **Buscar** para recargar los datos.
- **Producto** (código o descripción) y **Tipo de compra**: se aplican en el momento, y los totales de arriba se recalculan.
- **Proveedor**: escribiendo buscás por letras; con la **lupa** (o **F9**) elegís de una lista, de a uno o varios, y filtra **exacto**. Ver [cómo funciona el selector](ayuda:concepto/selector-cliente-vendedor-proveedor). Si venís de [Compras](ayuda:pantalla/Compras.Index), ya llega con el proveedor que tenías elegido.
- **Ver detalles**: muestra en cada compra la fecha, el proveedor, la sucursal, el tipo y el número de comprobante.

## Cuenta de producción
- Usa la **misma identificación que Compras**: si todavía no te identificaste, se pide usuario y contraseña al entrar. Se ven las compras que permite **tu usuario**.

## De a 100 (desde 2026-12-21)
La pantalla muestra las primeras **100** compras (en *Ver solo líneas*, 100 líneas) y trae más al bajar o al tocar **Mostrar más**; abajo dice *Mostrando 100 de …*. Los **totales de arriba, los filtros y el orden** siempre cuentan **todo el período**, no solo lo que se ve. Si se corta la conexión aparece **Reintentar**.

## Totales
Cuatro tarjetas: **Total Kg**, **Total pesos**, **Cantidad de líneas** y **Cantidad de registros** (compras), de todo lo que cumple los filtros.

## Ver solo líneas
El botón **Ver solo líneas** (debajo de los filtros) cambia la pantalla de una tarjeta por compra a **una sola tabla con una fila por línea**; al tocarlo de nuevo (*Ver agrupado por compra*) volvés a las tarjetas.
- Cada fila trae: **Fecha**, **Creado** (cuándo se cargó el registro, con segundos), proveedor, sucursal, tipo de compra, nro/comprobante, código, producto, cantidad/kg, precio y total de la línea, y un ojo para **abrir la compra**.
- **Ordenar**: tocá el título de una columna (Fecha, Creado, Código, Producto, Proveedor, etc.); un segundo toque invierte el orden. La flecha ▲▼ marca la columna activa. Al abrir la vista viene ordenada por **Fecha**, de la más reciente a la más vieja. Las líneas sin código (*-*, p. ej. media res sin tropa) quedan siempre al final.
- Los **filtros en vivo y los totales** de arriba funcionan igual en las dos vistas. *Ver detalles* se oculta en la vista plana (ya se ven todos los datos).
- El navegador **recuerda la vista elegida** (para esta pantalla) al tocar *Buscar* o cambiar la sucursal.
- Con muchas columnas, en pantallas angostas la tabla se desplaza hacia los costados dentro de su recuadro.

## Notas
- Al tocar **Buscar** (o cambiar la sucursal) se conserva el proveedor elegido de la lista; el texto escrito en **Proveedor**, **Producto** y **Tipo de compra** se vuelve a empezar.
- El campo **Proveedor** arranca con lo que se escribió en **Descripción** de Compras (es un comportamiento anterior, no cambió).

## Titular (desde 2026-11-09; solo bases Postgres)
- Con 2 o más titulares, el detalle de cada compra de cortes o media res muestra **Titular** (a nombre de quién se compró) junto a proveedor, sucursal y tipo.

## Pantalla compacta (desde el 2026-12-25)
- En la computadora todos los filtros van en **una sola fila** y debajo hay una barra con los cuatro totales, **Ver detalles**, **Ver solo líneas** y **Volver**. Cada compra lleva su encabezado en un renglón: **fecha, proveedor y tipo de compra**.
- Al cambiar las fechas, el aviso es el texto *Cambiaste las fechas: tocá Buscar para actualizar* y el botón **Buscar** en amarillo. En el celular y la tablet sigue siendo el cartel amarillo.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos**: campos y botones más bajos, con la etiqueta chica arriba de cada campo. **Ver detalles** y **Ver solo líneas** quedan al final, a la derecha.
- **Volver** queda chico, a la derecha, sin el título *Lineas de compra* al lado (ya figura en la barra superior).
- El texto *Resultados actualizados.* no se muestra; el aviso de fechas sin aplicar sí, en su propio renglón.
- Los cuatro totales van como **etiquetas de una línea** (*Total Kg*, *Total pesos*, *Lineas* y *Registros*: sin «Cantidad de», para que entren) y cada compra ocupa menos alto (encabezado más bajo, tabla con la letra un poco menor).
- Lo que hay arriba de la primera compra pasa de unos 575 a unos 185 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). Las pantallas de 1200 píxeles o más se compactaron el 2026-12-25 (abajo).

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Los totales van de a dos.
- Cada línea se ve como una fila corta (código, producto y cantidad; debajo el resto), sin desplazarse de costado (desde 2026-11-25).

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver registro** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Los filtros en vivo (tipo de compra, proveedor, producto) y la vista **Ver solo líneas** también se conservan: quedan en la dirección de la página, así que sirven con **F5** o si guardás el enlace.
