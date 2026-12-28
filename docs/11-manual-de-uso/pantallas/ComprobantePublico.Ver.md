---
pantalla: ComprobantePublico.Ver
titulo: Página de descarga del comprobante (la que abre el cliente)
rol: usuario
modulo: Ventas
orden: 9
permiso: ninguno; la abre el cliente con el link, sin usuario.
alias: ComprobantePublico.Descargar
revisada: 2026-12-27
---
## Para qué sirve
Es la página que ve el cliente al tocar el link que le mandaste por WhatsApp desde el [Detalle de venta](ayuda:pantalla/Ventas.DetalleVenta) el [POS](ayuda:pantalla/Ventas.POS), el [punto de expendio](ayuda:pantalla/PuntosExpendio.POS), una [cuenta corriente](ayuda:pantalla/Finanzas.CtaCtePersona) o un [pago](ayuda:pantalla/Finanzas.AddOrEditPago).

## Qué muestra
- El nombre del comercio, el número de comprobante, la fecha, el total y **Descargar PDF**. Abajo, hasta qué día sirve.
- En la **lista de precios** de un presupuesto no hay total. En una **cuenta corriente** no hay fecha ni saldo.
- No muestra el nombre, el DNI o CUIT ni la dirección del cliente. El PDF sí tiene los datos que lleve la factura.
- Al pie, un aviso de CarniSys con link a su página de presentación. Se cuenta cuánta gente llega por ahí, sin guardar quién es.

## Si dice «Este link ya no está disponible»
Venció, se anuló o está mal copiado. Mandale uno nuevo desde la misma pantalla.
