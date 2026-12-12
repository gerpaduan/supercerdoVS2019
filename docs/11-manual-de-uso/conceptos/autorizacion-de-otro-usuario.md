---
titulo: Guardar sin permiso: tu clave o la de otro usuario (Elaborados, Stock, Movimientos, Compras)
rol: usuario
modulo: Acceso y seguridad
orden: 36
revisada: 2026-12-12
---
# Guardar sin permiso: tu clave o la de otro usuario

## Cuándo aparece
Cuando vas a **guardar** (o **anular** un elaborado, o **modificar** un registro ya guardado) y tu permiso no alcanza para esa **fecha** o ese registro. Lo que cargaste **queda en pantalla**: no hace falta cerrar ni volver a cargar.

## Los pasos
1. **Tu clave** (solo en la cuenta de producción). Se abre *«Ingresá tu clave»* con tu nombre ya elegido. Si tu permiso alcanza, se guarda.
2. **Otro usuario.** Si tu permiso no alcanza (o entrás con tu propio usuario y no lo tenés), se abre *«Autorizar con otro usuario»* con el motivo. Esa persona elige su nombre y escribe **su** clave. Tiene que ser **administrador** o tener ese permiso **para esa fecha**.
3. Se guarda **a tu nombre**. Queda anotado quién lo autorizó.

**Cancelar** cierra el cuadro y deja todo como estaba.

## Para qué sirve la autorización
- Vale para **una sola acción** sobre **ese** registro y esa fecha. Se gasta al guardar.
- Si más tarde abrís ese registro para cambiarlo y tu permiso no alcanza, **se pide de nuevo**.
- Si salís de la pantalla sin guardar, se anula. Sin salir, vence a los 15 minutos. Si recargás la misma pantalla, puede que **Modificar** no pregunte, pero al guardar la pide igual.
- Si a quien autorizó le sacan el permiso antes de que guardes, deja de valer.

## Dónde queda la constancia
- Al abrir el registro, debajo de los datos: *«Cargado / Modificado / Anulado por A con autorización de B el dd/mm/aaaa hh:mm»*.
- En [Actividades](ayuda:pantalla/Actividades.Index), con el tipo **Autorización de registro**. Si se autorizó pero el guardado no se llegó a hacer, lo dice.
- Cuando alcanza con **tu** clave (paso 1) no queda una anotación aparte.

## Qué no cubre
- **Eliminar** una compra, una operación de stock o un movimiento: lo sigue haciendo quien tiene el permiso ([eliminar registros](ayuda:concepto/eliminar-registros)).
- La compra cargada **dentro del POS** o desde la cuenta corriente del proveedor: se muestra el aviso de siempre.
- Ventas y pagos del POS tienen su propia autorización.

## Intentos de clave
El mismo límite que el resto: 5 errores bloquean 5 minutos ([intentos de clave al autorizar](ayuda:concepto/intentos-de-clave-al-autorizar)).

PENDIENTE: no se probó en las instalaciones con SQL Server (Servidor SM y San Lorenzo).
