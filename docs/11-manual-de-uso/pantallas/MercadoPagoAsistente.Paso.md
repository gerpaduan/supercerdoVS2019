---
pantalla: MercadoPagoAsistente.Paso
titulo: Cobros con tarjeta paso a paso
rol: admin
modulo: Facturación
orden: 12
alias: MercadoPagoAsistente.Avanzar
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Guía, una pantalla por paso, para que un titular de facturación cobre con **Mercado Pago Point**: al terminar, cuando en el [punto de venta](ayuda:pantalla/Ventas.POS) elegís *Débito*, *Crédito* o *QR*, el monto va solo al Point. Se abre desde [el paso 1](ayuda:pantalla/MercadoPagoAsistente.Index) o con el botón **Asistente** del titular. Solo para el administrador de la empresa.

## Cómo se usa
Arriba está la **barra de pasos**: el paso actual en azul, los hechos con **✓**. Se puede ir a cualquier paso ya habilitado tocándolo. Abajo, **‹ Atrás** y **Siguiente ›**.

Si salís y volvés, el asistente **sigue en el paso que falta**, mirando cómo están de verdad la cuenta, los Points y las PCs. Por ejemplo, si la cuenta ya estaba conectada desde *Cobros con tarjeta*, salta directo a *Points*.

1. **Titular**: ver [el paso 1](ayuda:pantalla/MercadoPagoAsistente.Index).
2. **Antes de empezar**: qué se va a hacer y qué tener a mano: el usuario y la clave de la cuenta de Mercado Pago **de ese titular**, los Points prendidos con internet y, si alguno es nuevo, el celular con la app de Mercado Pago y la dirección exacta de la sucursal.
3. **Conectar**: **Conectar con Mercado Pago** lleva a la página de Mercado Pago. Iniciá sesión con la cuenta del titular y tocá *Autorizar*: volvés solo a este paso con **✓ Conectada a la cuenta …**. Tenés 10 minutos. CarniSys nunca ve la contraseña.
4. **Points**: cargá al menos un Point **vinculado al aparato**. Dos caminos:
   - *Si el Point ya lo usás con la app de Mercado Pago*: **Buscar mis Points**, poné un nombre (por ejemplo *Caja 1*) y la sucursal, y **Cargar**. Si el aparato está cargado en otro titular, aparece **Pasarlo a …** (pide confirmar).
   - *Si es nuevo o no aparece*: primero **crearla en Mercado Pago** en la sucursal donde va a estar (pide la dirección, ver [Sucursal de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Tienda); al guardar volvés al asistente). Después elegí la sucursal, poné el nombre y **Agregar Point nuevo**. Seguí los pasos que aparecen para vincularlo con la app del celular y tocá **Ya lo vinculé: buscar**.
5. **Dejarlos listos**: **Dejarlo listo** en cada Point. Si el aparato cobraba tipeando el importe, apagalo y prendelo una vez.
6. **Prueba de $1**: **Probar $1** manda $1 al Point. Cuando el Point lo muestra, la prueba se cancela sola y **no se cobra nada**. Si alguien llega a pagar, aparece **Devolver el $1** (pide confirmar). Se puede **Saltear por ahora**.
   - Esperá a que termine antes de seguir. Si salís antes, el Point queda ocupado y se libera solo en unos 3 minutos.
7. **Point de cada PC**: si en una sucursal hay más de un Point, elegí la sucursal y el Point de cada PC autorizada y tocá **Guardar** en esa fila. Es lo mismo que *Cobro con Point por PC* en [Dispositivos seguros](ayuda:pantalla/DispositivosSeguros.Index). Si no hay PCs autorizadas, el paso lo explica. Se puede **Saltear por ahora**.
8. **Resumen**: la cuenta conectada y cada Point con su sucursal, si está listo, si se probó y en cuántas PCs es el predeterminado. **Terminar** vuelve a *Cobros con tarjeta*.

## Reglas
- **Siguiente** no se habilita en los pasos obligatorios hasta cumplirlos: conectar (3), tener un Point vinculado (4) y tener un Point listo (5). La prueba (6) y el Point de cada PC (7) se pueden saltear.
- La barra no deja ir más allá del primer paso obligatorio que falta.
- Si después la conexión vence, el asistente vuelve a *Conectar*.

## Avisos y errores
- *Mercado Pago todavía no está configurado en este servidor*: lo resuelve soporte. Hasta entonces no se puede conectar.
- Los mensajes de cada botón (por ejemplo *El Point no está vinculado…* o *Ese Point no está disponible*) son los mismos que en [Points](ayuda:pantalla/MercadoPagoPoints.Index) y en [Dispositivos seguros](ayuda:pantalla/DispositivosSeguros.Index).

*PENDIENTE: no probado con una cuenta y un Point reales de Mercado Pago.*

## Ayuda en pantalla y soporte
Arriba de la pantalla hay un desplegable **¿Necesitás ayuda?**: explica qué vamos a hacer, muestra una imagen y las preguntas frecuentes de esta pantalla. Desde ahí se abren las [Preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas) completas y **Contactar soporte** ([formulario](ayuda:pantalla/MercadoPagoAyuda.Contactar)), que manda tu mensaje a soporte junto con un diagnóstico (nunca contraseñas ni claves) y te da un número de caso.

Ver también: [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index), [Points de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Index), [Cobros con Mercado Pago](ayuda:pantalla/MercadoPagoCobros.Index)
