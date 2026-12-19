---
pantalla: MercadoPagoPoints.Tienda
titulo: Sucursal de Mercado Pago
rol: admin
modulo: Facturación
orden: 8
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Crear, en la cuenta de Mercado Pago de un titular, la **sucursal** donde van a estar sus Points. Mercado Pago la exige para usar un Point en modo integrado. Se abre con **Crear en Mercado Pago** en [Lectores Point de un titular](ayuda:pantalla/MercadoPagoPoints.Index), o con **crearla en Mercado Pago** en el paso *Points* del [asistente](ayuda:pantalla/MercadoPagoAsistente.Paso): en ese caso el botón de arriba dice **Volver al asistente** y al guardar se vuelve ahí. Se hace **una sola vez** por titular y sucursal. Si los Points ya están configurados con la app de Mercado Pago, no hace falta.

## Cómo se usa
1. Revisá **calle, número, ciudad y provincia**: vienen de la sucursal de CarniSys. Mercado Pago pide la dirección exacta del local.
2. Cargá **latitud y longitud**: en Google Maps, clic derecho sobre el local y copiá los dos números que aparecen arriba (por ejemplo -32.9468 y -60.6393). Se aceptan con punto o con coma.
3. **Referencia** es opcional (por ejemplo *frente a la plaza*).
4. Tocá **Crear en Mercado Pago**. Volvés a la pantalla de Points con la sucursal marcada **Creada**.

## Avisos y errores
- *Poné la latitud y la longitud…*: faltan o no son números válidos (0 no vale).
- *Mercado Pago no aceptó la dirección*: revisá calle, número, ciudad, provincia y coordenadas.
- *Esta sucursal ya tiene su sucursal de Mercado Pago*: ya se creó antes para ese titular.

## Reglas
- El horario de atención se carga por defecto de 07:00 a 22:00 todos los días; se cambia desde la app de Mercado Pago.
- Desde CarniSys no se modifica ni se borra la sucursal de Mercado Pago una vez creada.

Ver también: [Lectores Point de un titular](ayuda:pantalla/MercadoPagoPoints.Index)
