---
pantalla: Productos.Planilla
titulo: Edición de productos en planilla
rol: usuario
modulo: Productos
orden: 5
permiso: Producto.EditarEnPlanilla ("Edición de productos en planilla") para entrar y guardar; los administradores siempre pueden
revisada: 2026-12-25
---

## Para qué sirve
Muestra **todos los productos en una sola hoja**, como un Excel, para corregir de una vez códigos, nombres, precios y demás datos. Es para usar de vez en cuando (por ejemplo, para reordenar los códigos).

Se entra desde **Productos → Más → Edición en planilla**. Si dice **Requiere permiso**, un administrador tiene que darte *Edición de productos en planilla* en tu ficha de usuario. Ese permiso incluye cambiar precios.

## Cómo se usa
1. Escribí en las celdas. Nada se guarda todavía: lo que cambiaste queda en **amarillo** y al pasar el mouse se ve el valor anterior.
2. **Guardar** controla toda la hoja. Si hay algo mal **no se guarda nada**: aparece la lista de problemas, las celdas quedan en rojo y tocando cada renglón vas a la celda.
3. Si está todo bien, muestra una lista con el **antes y el después** de cada dato. **Confirmar y guardar** guarda todos los cambios juntos.

- **Enter** baja a la fila siguiente y **Mayús + Enter** sube; en los campos de texto también las flechas.
- Se puede **pegar** un bloque de celdas copiado de Excel: se reparte desde la celda donde estás.
- **Deshacer** (al final de la fila) vuelve esa fila a como estaba. **Descartar** vuelve toda la hoja.
- **Solo los que cambié** muestra únicamente las filas modificadas. **Columnas** agrega promedio, punto de stock, en cierre stock, independiente, ingreso rápido y los datos de despiece.

## Qué se controla
- **Código**: número entero desde 1, de hasta 15 cifras, sin repetir. Se compara con todos los productos de la empresa, también los no habilitados. Se pueden intercambiar los códigos de dos productos en el mismo guardado.
- **Nombre**: obligatorio, hasta 50 letras.
- **Precio**: solo números, con hasta 2 decimales. **El punto y la coma son los dos coma decimal**: `12.50` y `12,50` son lo mismo, y `1.234` **no** es mil doscientos treinta y cuatro. Si pegás un número con los dos (`1.234,56`), el último es el decimal.
- **Stock propio** (antes *Independiente*): prendido, el producto lleva su propio stock; apagado, se cuenta en el producto del que sale (columna **Sale de**) y **En cierre stock** se apaga solo.
  - En los productos que no salen de otro está siempre prendido; para que no aparezcan en el cierre, apagá **En cierre stock**.
  - En las **presentaciones** (desperdicio de 100 o más) está siempre apagado, y no pueden ir en el cierre.
  - Si algún producto venía mal, se corrige al guardarle cualquier cambio.
- **Tipo, marca e IVA**: se eligen de la lista. Si el valor actual ya no está en la lista, se sigue mostrando y se conserva mientras no lo cambies.

## Cosas a tener en cuenta
- **Sale de**, **%** y **Desperdicio** se ven pero no se cambian: se modifican en la ficha del producto.
- No aparecen los productos internos: código 0 (media res), códigos negativos (ajustes) y el producto genérico del punto de venta.
- Si otra persona modificó alguno de esos productos mientras tenías abierta la hoja, no se guarda nada. La hoja trae los datos nuevos y deja marcados tus cambios para que los revises y vuelvas a guardar.
- Al activar **En cierre stock** se crea el punto de stock en las sucursales que no lo tengan, igual que desde la ficha.
- Si salís con cambios sin guardar, avisa antes. La hoja no guarda borradores.
