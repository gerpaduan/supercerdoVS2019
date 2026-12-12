---
pantalla: SeleccionUsuario.ClaveParaModificar
titulo: Ingresá tu clave para modificar el registro
rol: operador
modulo: Producción
orden: 9
permiso: ninguno propio; se muestra solo a la cuenta de producción que ya eligió su nombre (Movimientos, Stock y Elaborados)
revisada: 2026-12-12
---
## Para qué sirve
La sala de producción trabaja con **una cuenta compartida**: cada persona elige su nombre (sin clave) y recién ahí carga o abre registros. Hasta ahora, al abrir un registro **anterior a la fecha de hoy** la pantalla decía "no tiene permisos" aunque **la persona elegida sí pudiera** modificar registros de esa fecha, porque se miraban los permisos de la cuenta compartida y no los de la persona.

Esta pantalla pide **la clave de esa persona** para verificar **su** permiso por fecha.

## Cómo se usa
1. Abrí un registro anterior a hoy en **Movimientos**, **Stock** (ojo del listado) o **Elaborados**, y elegí tu nombre si te lo pide.
2. Si la cuenta de producción no alcanza para ese registro, aparece esta pantalla: **"Ingresá tu clave para modificar el registro"**, con tu nombre.
3. Escribí **tu clave** y tocá **Continuar**.
   - Si es correcta, volvés al registro y se aplica **tu** permiso: si podés modificar registros de esa fecha, el registro queda editable; si solo podés consultarlo, se abre en modo vista.
   - Si es incorrecta, lo avisa y podés probar de nuevo. Tenés **5 intentos**; desde el 3.º el mensaje dice cuántos te quedan, y al 5.º se bloquea 5 minutos (el mismo límite que el cambio de vendedor del POS y de Ventas y Compras; ver [intentos de clave al autorizar](ayuda:concepto/intentos-de-clave-al-autorizar)).
   - Si tu usuario **no tiene permiso para esa fecha**, te avisa: *"<nombre> no tiene permiso para modificar registros con una fecha anterior a la de su permiso"* y, si tu permiso tiene un límite de días, desde qué fecha sí podés.
4. **Cancelar** vuelve al listado sin hacer nada.

## Registros que se abren en modo vista
Si la cuenta de producción **sí** puede consultar el registro pero no modificarlo, se abre en modo vista y, desde 2026-12-12, la clave se pide en un cuadro sobre el mismo registro al tocar **Modificar** (ver [Guardar sin permiso](ayuda:concepto/autorizacion-de-otro-usuario)). Esta pantalla queda para cuando la cuenta de producción **no puede ni verlo**.

## Cuánto dura la clave
Solo para la persona elegida y para **una acción**: alcanza para abrir el registro y guardarlo sin pedirla dos veces, y **se gasta al guardar** (desde 2026-12-12). Sin guardar, vence a los 15 minutos, por módulo (Movimientos, Stock y Elaborados cuentan por separado). Si elegís otro nombre, se pide de nuevo. La clave no se guarda.

## Notas
- Solo aplica a registros **anteriores a hoy** y a la **cuenta de producción**. Un usuario que entra con su propio usuario y clave no ve esta pantalla: se le aplica su permiso directamente.
- La clave de la persona **suma** permisos a los de la cuenta de producción; nunca los quita.
- PENDIENTE: la pantalla de Compras y Ventas usa otro mecanismo (autorizar al operador una vez por sesión); no cambió.
