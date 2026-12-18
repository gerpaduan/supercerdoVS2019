---
pantalla: MercadoPagoPoints.Index
titulo: Points de Mercado Pago de un titular
rol: admin
modulo: Facturación
orden: 7
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Cargar los **Points** (los aparatos de Mercado Pago para cobrar con tarjeta) de un titular de facturación, dejarlos en **modo integrado** y probarlos con **$1**. En modo integrado, el monto de la venta aparece solo en el Point al cobrar desde el [punto de venta](ayuda:pantalla/Ventas.POS) (corregido el 2026-12-16: antes decía que llegaba en una etapa posterior). Se abre con el botón **Points** de [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index), en la fila de un titular con la cuenta **Conectada**. Solo para el administrador de la empresa. El botón **Asistente paso a paso** de arriba hace lo mismo guiado (ver [Cobros con tarjeta paso a paso](ayuda:pantalla/MercadoPagoAsistente.Paso)).

## Cómo se usa
**Si el Point ya está configurado con la app de Mercado Pago** de ese titular:
1. Tocá **Buscar Points en Mercado Pago**. Aparece la lista de aparatos de la cuenta.
2. En cada uno poné un **nombre** (por ejemplo *Caja 1*) y la **sucursal** de CarniSys, y tocá **Cargar**.

**Si el Point es nuevo o todavía no está en ninguna caja de Mercado Pago:**
1. En *Sucursales en Mercado Pago*, tocá **Crear en Mercado Pago** en la sucursal donde va a estar el Point (una sola vez por sucursal). Ver [Sucursal de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Tienda).
2. Abajo, en *Agregar Points*, elegí la sucursal, poné un nombre y tocá **Agregar Point nuevo**. CarniSys le crea una **caja** en Mercado Pago con ese nombre.
3. En la fila del Point tocá **Cómo vincular** y seguí los pasos: en la app de Mercado Pago, con la cuenta del titular, vinculá el aparato a la caja que tiene el mismo nombre.
4. Tocá **Ya lo vinculé: buscar**. Si el aparato aparece en esa caja, queda cargado.

**Dejarlo listo y probarlo:**
1. Tocá **Activar**. Si el Point no estaba en modo integrado, CarniSys lo cambia: **apagá y prendé el Point** para que tome el cambio.
2. Tocá **Probar $1**. CarniSys manda $1 al Point:
   - Si el Point muestra el $1, la prueba se **cancela sola** sin cobrar y dice *Prueba correcta*.
   - Si en 30 segundos el Point no la toma, se cancela y avisa que revises que esté prendido, con internet y reiniciado.
   - Si alguien paga el $1 igual, aparece **Devolver el $1**: pide confirmación y devuelve el total.
3. El resultado queda en la columna **Última prueba**.
4. Esperá a que termine antes de salir de la pantalla. Si salís antes, el Point queda ocupado y se **libera solo en unos 3 minutos**.

**Otras acciones:** **Editar** (nombre y sucursal; ver *Cambiar un Point de sucursal* abajo), **Desactivar** (deja de usarse para cobrar), **Quitar** (si ya tuvo cobros, solo se desactiva, para no perder la historia; en Mercado Pago no se borra nada).

## Point cargado en otro titular
Si al buscar aparece un aparato *Cargado en …* otro titular, no se puede cargar dos veces. **Mover a este titular** pide confirmación y lo pasa a este titular, **desactivado** (hay que activarlo y probarlo de nuevo). Solo se puede si el aparato ya está en la cuenta de Mercado Pago de este titular y no tiene un cobro en curso.

## Avisos y errores
- *Primero conectá la cuenta de Mercado Pago de este titular*: hacelo en [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index).
- *Mercado Pago rechazó la conexión de este titular*: volvé a conectar la cuenta.
- *Este modelo de Point no admite el modo integrado*: el aparato no puede recibir el monto desde el sistema; se sigue cobrando tipeando el importe.
- *El Point no está vinculado a una sucursal y caja de Mercado Pago*: vinculalo con la app de Mercado Pago (o creá sucursal y caja desde acá).
- *Primero creá la sucursal de Mercado Pago para esta sucursal*: paso 1 de *Point nuevo*.
- *Esa caja de Mercado Pago ya tiene otro Point en modo integrado*: Mercado Pago permite uno solo por caja.
- *El Point tiene un cobro en curso* / *tiene un cobro pendiente*: esperá a que termine o cancelalo (en el aparato, sin pagar) antes de probar o mover.
- *Mercado Pago no respondió*: probá de nuevo en unos minutos. Si pasó al mandar la prueba, mirá el Point antes de reintentar.

## Reglas
- Cada Point pertenece a un solo titular; el cobro entra en la cuenta de Mercado Pago de ese titular.
- Una sola orden por vez en cada Point (prueba o venta).
- **PENDIENTE verificar con un Point real**: que la lista traiga un aparato recién vinculado y qué modelos acepta el modo integrado.

## Cambiar un Point de sucursal

En **Editar**, elegí la sucursal nueva. Si el Point ya tiene caja en Mercado Pago aparece la casilla **Cambiarlo también en Mercado Pago**:

- **Sin tildarla**: cambia solo en CarniSys (el punto de venta de la sucursal nueva lo ve). En Mercado Pago sigue en la sucursal anterior; el mensaje lo recuerda.
- **Tildada**: pide confirmar y pasa la caja del Point a esa sucursal en la cuenta de Mercado Pago del titular. Antes hay que crear la sucursal en Mercado Pago (**Crear en Mercado Pago**; en la lista dice *falta crearla en Mercado Pago*) y el Point no puede tener un cobro en curso. Si Mercado Pago no acepta el cambio, **no se cambia nada**.
- Después CarniSys mira dónde quedó el aparato: si ya figura en la sucursal nueva, listo. Si no, el mensaje te pide revisarlo en la app de Mercado Pago o vincularlo de nuevo y tocar **Ya lo vinculé: buscar**.

*PENDIENTE: no probado con un Point real; Mercado Pago no documenta si el aparato se muda solo junto con su caja.*

## Ayuda en pantalla y soporte
Arriba de la pantalla hay un desplegable **¿Necesitás ayuda?**: explica qué vamos a hacer, muestra una imagen y las preguntas frecuentes de esta pantalla. Desde ahí se abren las [Preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas) completas y **Contactar soporte** ([formulario](ayuda:pantalla/MercadoPagoAyuda.Contactar)), que manda tu mensaje a soporte junto con un diagnóstico (nunca contraseñas ni claves) y te da un número de caso.

Ver también: [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index), [Sucursal de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Tienda)
