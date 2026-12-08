---
pantalla: Actividades.Index
titulo: Actividades
rol: admin
modulo: Ventas
orden: 9
permiso: solo administradores (verificado en `ActividadesController.Index`: sin `Admin` muestra "Acceso denegado")
revisada: 2026-12-08
---
## Para qué sirve
Ver en una sola lista, ordenada por fecha, lo que pasó en el negocio que conviene revisar (cambios de precio, anulaciones, bonificaciones, gastos de caja, movimientos de stock, advertencias del POS). **Esta ayuda cubre solo los cambios en egresos de caja y el filtro de taras de balanza.** El resto de la pantalla está PENDIENTE de documentar.

## Cambios en egresos de caja (desde 2026-12-08)
Las filas **Cambio en egreso** muestran quién modificó un egreso (y qué cambió), lo marcó o le quitó el atendido, cambió la fecha de atención o lo eliminó (con el motivo). Las correcciones que hace el sistema al corregir una compra o un pago figuran como automáticas. El detalle de un egreso puntual está en su **Historial** ([Egresos de caja](ayuda:pantalla/Cajas.EgresosCaja)).

## Solo taras de balanza (desde 2026-12-07)
- Tildá **Solo taras de balanza** (al lado de *Solo anomalías*) y tocá el botón de buscar: la lista muestra solo los casos en que el POS de Ventas o el de los puntos de expendio vio una **tara de la balanza** mal usada (por ejemplo: se taró un producto, se lo sacó y la balanza quedó en −1,000, y después se vendió otro producto con ese kilo de menos).
- La casilla aparece solo con la base Postgres y el registro de taras prendido (configuración, ver [Configuraciones](ayuda:referencia/configuraciones)).
- Estos casos **no** van a la campanita ni a las últimas actividades del Inicio: solo se ven acá.
- Arriba de la lista, **¿Cómo funcionan las advertencias de tara de balanza?** explica cada tipo con los números de la configuración vigente.
- **Ver detalle** abre una ventana con: pantalla (Venta o Expendio), operador, sucursal, la **línea de tiempo** (cuándo se taró, cuándo apareció el negativo, cuándo cruzó a positivo, cuándo terminó) y las **líneas**: hora, estado, producto, **Kg cobrados**, **Kg real posible** (kg + tara), **Cobrado** y **Posible diferencia**. Cada línea vendida desde el POS de Ventas tiene el número de su venta, que la abre en otra pestaña; si la venta no se terminó dice «Sin cerrar» y en los puntos de expendio, «Expendio».
- **Confirmada**: el producto se agregó con la balanza en negativo o con el aviso rojo del POS. **Posible**: el producto se pesó con la tara puesta, pero el negativo apareció después; puede estar bien.
- Marcá cada caso como **Justificada** o **Sospechosa**, con un comentario opcional. Nada se borra.
- Las líneas de los puntos de expendio todavía no se enlazan con el expendio guardado: se identifican por operador, sucursal y hora.
- Puede haber falsos positivos: una bandeja o un papel tarados y retirados a propósito también la disparan.
- Para buscar las ventas afectadas por línea, ver [Líneas de venta](ayuda:pantalla/Ventas.Lineas) (filtro **Tara de balanza**) y [Ventas](ayuda:pantalla/Ventas.Index) (filtro **Balanza**). Qué ve el vendedor en el POS: [Punto de venta](ayuda:pantalla/Ventas.POS), «Tara de la balanza».
- Verificado el 2026-12-07 en la pantalla real con login y una balanza simulada.
