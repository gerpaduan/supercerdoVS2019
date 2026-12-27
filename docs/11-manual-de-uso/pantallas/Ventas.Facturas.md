---
pantalla: Ventas.Facturas
titulo: Facturas
rol: usuario
modulo: Ventas
orden: 2
permiso: Venta.VerVentas (sin el permiso se muestra "Acceso denegado")
revisada: 2026-12-27
---
## Para qué sirve
Ver las **facturas electrónicas emitidas** (con CAE) de un período: factura, nota de crédito, a quién y cuánto. Desde acá también se puede cargar una **nueva factura** sin venta.

## Filtros
- **Desde / Hasta** y **Sucursal**: tocá **Aplicar** para recargar; al cambiar la sucursal se recarga sola.
- **Hasta** llega hasta la fecha y hora elegidas, con ese minuto incluido (desde 2026-12-25; antes traía un día de más). Con 00:00 no incluye el día que empieza; para un solo día dejá *Hasta* a las 23:59.
- **Vendedor** y **Cliente**: escribiendo buscás por letras (el cliente también por la razón social y el número de documento con que se facturó). Con la **lupa** (o **F9** vendedor, **F10** cliente) elegís de una lista, de a uno o varios, y filtra **exacto** por esas personas. Ver [cómo funciona el selector](ayuda:concepto/selector-cliente-vendedor-proveedor).
- **Forma de pago** y **Tipo comprobante** (Factura A/B/C y Notas de crédito A/B/C): se tildan en el desplegable.
- **Entorno** (Producción / Pruebas / Todas): solo aparece si la empresa tiene alguna factura emitida en homologación; por defecto muestra solo Producción.
- Los filtros se aplican **en el servidor**: la lista se actualiza sola un instante después de escribir o tildar.

## Totales y lista
- **Cant.** y **Total** son los de **todo el filtro**, no solo de lo que ya se ve. Las notas de crédito **restan**.
- La lista carga de a 50: al bajar con el scroll se piden las siguientes.

## Ver el detalle de una factura sin salir de la lista
- Tocá una factura: se **despliega** con el **monto facturado**, el **porcentaje de facturación**, el **CAE** y su vencimiento, la factura o nota de crédito asociada, la observación del comprobante y las **líneas de la venta asociada**; el **total de la venta** va en el pie, junto a **Abrir detalle**. Podés dejar varias desplegadas.
- **Abrir detalle** abre el detalle completo de la factura en la misma pestaña; con **Volver** la lista queda con las mismas facturas desplegadas y en el mismo lugar (solo las que estaban entre las primeras cargadas; las que se habían cargado al bajar con el scroll vuelven cerradas).
- El panel no tiene acciones: para ver el comprobante completo y operar, abrí el detalle.

## Notas
- **Quién puede facturar (desde 2026-12-21):** emitir una factura o una **nota de crédito**, cargar una **nueva factura** sin venta o cerrar una venta sin facturar lo puede hacer cualquiera que pueda vender: con algún permiso **POS - …**, o con **Puede editar** en *Ventas*. Con solo **ver** Ventas aparece «No tenés permiso para emitir facturas ni notas de crédito».
- PENDIENTE: no se verificó en esta revisión qué permiso muestra la entrada de esta pantalla en el menú ni el detalle del botón **Nueva factura**.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, los filtros van en **renglones compactos** (campos y botones más bajos, con la etiqueta chica arriba): 1) *Desde*, *Hasta* y **Aplicar**; 2) *Sucursal* (y *Entorno*, si hay facturas de prueba); 3) *Vendedor* y *Cliente*; 4) *Forma de pago* y *Tipo comprobante*. El bloque conserva su ancho (el 60 % de la pantalla), por eso van de a dos.
- El texto *Resultados actualizados.* no se muestra. El aviso amarillo de fechas sin aplicar sí, en su propio renglón debajo de los filtros.
- **Ventas** (volver) y **Nueva factura** (arriba) y la franja de cantidad y total quedan un poco más bajos.
- Lo que hay arriba de la lista pasa de unos 475 a unos 310 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Antes los campos se ponían rojos sin decir por qué. En esta pantalla el botón se llama **Aplicar**.
