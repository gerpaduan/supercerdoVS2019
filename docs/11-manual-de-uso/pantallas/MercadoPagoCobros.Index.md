---
pantalla: MercadoPagoCobros.Index
titulo: Cobros con Mercado Pago
rol: admin
modulo: Facturación
orden: 9
alias: MercadoPagoCobros.Conciliar, MercadoPagoCobros.MarcarRevisado
permiso: Admin de la empresa
revisada: 2026-12-27
---
## Para qué sirve
Ver los **cobros hechos con los Points** desde el punto de venta (y los que el cajero ingresó a mano) y las **diferencias con Mercado Pago** que encuentra la conciliación diaria. Está en *Finanzas → Cobros Mercado Pago*; también se abre con **Ver cobros y conciliación** en [Lectores Point](ayuda:pantalla/MercadoPago.Index). Solo para el administrador de la empresa y solo con base Postgres.

## Cómo se usa
1. Elegí las fechas (hasta 62 días), la sucursal y el estado, y tocá **Buscar**.
2. Arriba, **Diferencias con Mercado Pago**: lo que hay que mirar. Cuando lo resolviste, tocá **Revisada** (deja de aparecer; tildá *Mostrar diferencias ya revisadas* para verlas).
3. **Conciliar el día**: vuelve a cruzar un día ya terminado contra Mercado Pago (por ejemplo, después de corregir algo). Sin tocar nada, la conciliación corre sola cada madrugada sobre el día anterior.
4. Abajo, **Cobros**: el número abre el [detalle del cobro](ayuda:pantalla/MercadoPagoCobros.Detalle) con todo su historial.

## Qué significan las diferencias
- **Aprobado sin venta**: Mercado Pago aprobó el cobro pero no se pudo registrar la venta (el motivo está en el detalle). Desde el detalle se reintenta.
- **Monto distinto**: Mercado Pago aprobó otro monto que el de la venta.
- **Venta con caja cerrada**: el pago se aprobó cuando la caja del vendedor ya estaba cerrada; la venta se registró igual porque la plata ya entró.
- **Venta eliminada**: la venta del cobro se eliminó pero el pago sigue en Mercado Pago (puede corresponder una devolución, que se hace desde Mercado Pago).
- **Manual: coincidencia probable**: un cobro ingresado a mano coincide en monto y horario (±15 minutos) con un pago de Mercado Pago. Verificá que sea ese.
- **Manual: sin coincidencia**: un cobro ingresado a mano no tiene un pago de Mercado Pago del mismo monto cerca de ese horario.
- **Pago sin cobro en CarniSys**: entró un pago en un Point que no corresponde a ninguna venta.

## Estados de un cobro
*Enviado* (esperando que el Point lo tome), *En el Point*, *Aprobado*, *Rechazado*, *Cancelado*, *Vencido* (nadie pagó en 15 minutos), *Para revisar* (Mercado Pago respondió algo que no cierra; se avisa por mail), *Devuelto*, *Ingresado a mano*. Columna **Conciliación**: *Conciliado*, *Probable*, *Sin coincidencia* o *Con diferencia*; vacía hasta que corre la conciliación de ese día.

## Reglas
- Un mismo pago de Mercado Pago concilia un solo cobro.
- Si el cajero cargó el número de operación al ingresar el cobro a mano, el cruce es exacto.
- PENDIENTE: no se verificó con una cuenta real de Mercado Pago (la búsqueda de pagos y si los cobros tipeados a mano en el Point aparecen en ella).

## Ayuda en pantalla y soporte
Arriba de la pantalla hay un desplegable **¿Necesitás ayuda?**: explica qué vamos a hacer, muestra una imagen y las preguntas frecuentes de esta pantalla. Desde ahí se abren las [Preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas) completas y **Contactar soporte** ([formulario](ayuda:pantalla/MercadoPagoAyuda.Contactar)), que manda tu mensaje a soporte junto con un diagnóstico (nunca contraseñas ni claves) y te da un número de caso.

Ver también: [Lectores Point](ayuda:pantalla/MercadoPago.Index), [Punto de venta](ayuda:pantalla/Ventas.POS)

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Antes la pantalla daba vuelta las fechas sola, sin avisar.
