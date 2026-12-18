---
pantalla: MercadoPagoCobros.Detalle
titulo: Detalle de un cobro con Mercado Pago
rol: admin
modulo: Facturación
orden: 10
alias: MercadoPagoCobros.Reintentar
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Ver todo de un cobro con Point: monto, sucursal, cajero, titular que cobró y titular de la factura, Point, venta, tarjeta (solo marca y últimos 4 números), conciliación y el **historial** completo (quién, cuándo y qué cambió). Se abre desde [Cobros con Mercado Pago](ayuda:pantalla/MercadoPagoCobros.Index).

## Cómo se usa
- Si arriba dice *Mercado Pago aprobó el cobro pero no se pudo registrar la venta*, corregí el motivo (por ejemplo, el cliente dado de baja) y tocá **Consultar a Mercado Pago y registrar la venta**: crea la venta con el carrito que se cobró. Nunca la duplica.
- El mismo botón sirve para un cobro que quedó *Enviado* o *En el Point*: pregunta a Mercado Pago cómo está.

## Reglas
- *Titular de la factura* distinto del que cobró queda registrado en el historial.
- *(con la caja ya cerrada)* junto a la venta: el pago se aprobó con la caja del vendedor cerrada.

Ver también: [Cobros con Mercado Pago](ayuda:pantalla/MercadoPagoCobros.Index)
