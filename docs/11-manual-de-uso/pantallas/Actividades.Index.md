---
pantalla: Actividades.Index
titulo: Actividades
rol: admin
modulo: Ventas
orden: 9
permiso: solo administradores (verificado en `ActividadesController.Index`: sin `Admin` muestra "Acceso denegado")
revisada: 2026-12-27
---
## Para qué sirve
Ver en una sola lista, ordenada por fecha, lo que pasó en el negocio que conviene revisar (cambios de precio, anulaciones, bonificaciones, gastos de caja, movimientos de stock, advertencias del POS). **Esta ayuda cubre solo los cambios en egresos de caja y el filtro de taras de balanza.** El resto de la pantalla está PENDIENTE de documentar.

## Cambios en egresos de caja (desde 2026-12-08)
Las filas **Cambio en egreso** muestran quién modificó un egreso (y qué cambió), lo marcó o le quitó el atendido, cambió la fecha de atención o lo eliminó (con el motivo). Las correcciones que hace el sistema al corregir una compra o un pago figuran como automáticas. El detalle de un egreso puntual está en su **Historial** ([Egresos de caja](ayuda:pantalla/Cajas.EgresosCaja)).

## Solo taras de balanza (desde 2026-12-07; advertencias nuevas desde 2026-12-09)
- Tildá **Solo taras de balanza** (al lado de *Solo anomalías*) y tocá el botón de buscar: la lista muestra solo las **advertencias de tara** del POS de Ventas o del de los puntos de expendio: la tara ya se había usado en el producto anterior, se repitió, pasó más de un minuto o era el primer producto pesado de la venta con la balanza tarada (ver [Punto de venta](ayuda:pantalla/Ventas.POS), «Tara de la balanza»).
- La casilla aparece solo con la base Postgres y el registro de taras prendido (configuración, ver [Configuraciones](ayuda:referencia/configuraciones)).
- Estos casos **no** van a la campanita ni a las últimas actividades del Inicio: solo se ven acá.
- Arriba de la lista, **¿Cómo funcionan las advertencias de tara de balanza?** explica cada tipo con los números de la configuración vigente.
- **Ver detalle** abre una ventana con: pantalla (Venta o Expendio), operador, sucursal, **qué pasó** (el tipo de advertencia y la tara que tenía la balanza), **qué hizo el cajero** (lo registró igual con la barra espaciadora o con el botón, lo descartó volviendo a tarar o cambiando de producto, o cerró la pestaña), la **línea de tiempo** y, si lo registró igual, la **línea**: hora, producto, **Kg cobrados**, **Kg real posible** (kg + tara), **Cobrado** y **Posible diferencia**. Cada línea vendida desde el POS de Ventas tiene el número de su venta, que la abre en otra pestaña; si la venta no se terminó dice «Sin cerrar» y en los puntos de expendio, «Expendio».
- Los casos del 2026-12-07 y 08 (aviso anterior de «cruce sin cero», con estados **Confirmada** y **Posible**) se siguen viendo con su formato de entonces.
- Marcá cada caso como **Justificada** o **Sospechosa**, con un comentario opcional. Nada se borra.
- Las líneas de los puntos de expendio todavía no se enlazan con el expendio guardado: se identifican por operador, sucursal y hora.
- Una advertencia no siempre es un error: el cajero puede tener un motivo para registrar igual. Por eso queda cómo la resolvió.
- Para buscar las ventas afectadas por línea, ver [Líneas de venta](ayuda:pantalla/Ventas.Lineas) (filtro **Tara de balanza**) y [Ventas](ayuda:pantalla/Ventas.Index) (filtro **Balanza**). Qué ve el vendedor en el POS: [Punto de venta](ayuda:pantalla/Ventas.POS), «Tara de la balanza».
- Verificado el 2026-12-07 y el 2026-12-09 en la pantalla real con login y una balanza simulada.

## Autorizaciones de registros (desde 2026-12-12)
El tipo **Autorización de registro** muestra quién cargó, modificó o anuló un elaborado, stock, movimiento o compra con el permiso de otro usuario, o que se autorizó y no se guardó. Ver [Guardar sin permiso](ayuda:concepto/autorizacion-de-otro-usuario).

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
