---
pantalla: MercadoPago.Index
titulo: Cobros con tarjeta (Mercado Pago Point)
rol: admin
modulo: Facturación
orden: 6
alias: MercadoPago.Callback
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Conectar la **cuenta de Mercado Pago de cada titular de facturación** y, desde el botón **Points**, cargar sus aparatos, para que el monto de cada venta aparezca solo en el Point al cobrar desde el [punto de venta](ayuda:pantalla/Ventas.POS). El botón **Ver cobros y conciliación** abre [Cobros con Mercado Pago](ayuda:pantalla/MercadoPagoCobros.Index). Cada titular cobra con **su propia** cuenta: la plata de la venta entra a la cuenta del titular dueño del Point. Está en *Configuración → Cobros con tarjeta* y en el botón **Cobros con tarjeta** de cada fila de [Titulares de facturación](ayuda:pantalla/TitularesFiscales.Index). Solo para el administrador de la empresa y solo en la versión con base Postgres.

## Cómo se usa
**Asistente paso a paso**: la primera vez aparece arriba el cartel **¿Es la primera vez?** con **Empezar el asistente**, que guía todo: conectar, cargar los Points, dejarlos listos, probarlos y elegir el Point de cada PC. Después queda el botón **Asistente paso a paso** arriba y **Asistente** en cada titular (sigue desde el paso que le falta). Ver [Cobros con tarjeta paso a paso](ayuda:pantalla/MercadoPagoAsistente.Index). También se puede hacer todo a mano, como sigue:

1. Tocá **Conectar** en la fila del titular. Se abre la página de **Mercado Pago**: iniciá sesión con la cuenta **de ese titular** (no con la de otro) y autorizá a CarniSys. CarniSys nunca ve la contraseña de Mercado Pago.
2. Mercado Pago te devuelve a esta pantalla con el cartel *Cuenta de Mercado Pago conectada* y la fila pasa a **Conectada**, con el nombre o el número de la cuenta.
3. Tenés **10 minutos** desde que tocás *Conectar* para terminar en Mercado Pago. Si tardás más, o volvés atrás y reusás la página, el sistema pide empezar de nuevo.
4. **Points**: aparece cuando la cuenta está *Conectada*. Abre [Points de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Index) de ese titular, donde se cargan, activan y prueban sus aparatos.
5. **Volver a conectar**: repite el paso 1 (por ejemplo, para cambiar de cuenta o si la conexión venció). Mientras no termines, sigue funcionando la conexión anterior.
6. **Desconectar**: borra la autorización guardada. Los Points de ese titular dejan de recibir el monto automáticamente (se puede seguir cobrando tipeando el importe en el Point). El permiso dado a CarniSys se quita además desde la cuenta de Mercado Pago.

## Qué significan los estados
- **Sin conectar**: el titular todavía no conectó su cuenta.
- **Conectada**: funciona. La conexión **se renueva sola** antes de vencer (dura 6 meses; el sistema la renueva cuando le quedan menos de 30 días).
- **Con problemas**: Mercado Pago no respondió al renovar. El sistema reintenta solo al día siguiente; no hace falta hacer nada.
- **Hay que volver a conectar**: Mercado Pago rechazó la autorización (por ejemplo, se quitó el permiso desde la cuenta de Mercado Pago). Se avisa por mail a los administradores de la empresa y en el menú aparece **⚠** junto a *Cobros con tarjeta*. Tocá *Volver a conectar*.
- **Sin renovación automática (offline_access)**: la cuenta se conectó pero Mercado Pago no dio permiso para renovarla sola; va a haber que reconectarla a mano a los 6 meses. Avisá a soporte (se corrige en la aplicación de Mercado Pago del servidor).
- **Prueba**: la cuenta es de prueba de Mercado Pago (no cobra de verdad).
- **Es la misma cuenta que usa …**: dos titulares quedaron conectados a la misma cuenta de Mercado Pago. Casi siempre es un error: cada titular debería cobrar con la suya.

## Avisos y errores
- *Mercado Pago todavía no está configurado en este servidor*: faltan las credenciales de la aplicación en el servidor (debajo dice cuáles). Lo resuelve soporte; no se puede conectar ninguna cuenta hasta entonces.
- *El enlace de conexión no es válido, ya se usó o es de otra empresa* / *Pasaron más de 10 minutos…*: empezá de nuevo desde *Conectar*.
- *Mercado Pago no autorizó la conexión*: cancelaste en la página de Mercado Pago o no se completó.
- *Mercado Pago no respondió*: probá de nuevo en unos minutos.

## Reglas
- Solo se ofrecen titulares sin la titularidad cancelada. Un titular deshabilitado se puede conectar igual (queda listo para cuando se lo habilite).
- **PENDIENTE verificar con la cuenta real de Mercado Pago**: el nombre de la cuenta (si Mercado Pago no lo informa se muestra "Cuenta n.º …") y que la conexión traiga *offline_access*.

## Ayuda en pantalla y soporte
Arriba de la pantalla hay un desplegable **¿Necesitás ayuda?**: explica qué vamos a hacer, muestra una imagen y las preguntas frecuentes de esta pantalla. Desde ahí se abren las [Preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas) completas y **Contactar soporte** ([formulario](ayuda:pantalla/MercadoPagoAyuda.Contactar)), que manda tu mensaje a soporte junto con un diagnóstico (nunca contraseñas ni claves) y te da un número de caso.

Ver también: [Titulares de facturación](ayuda:pantalla/TitularesFiscales.Index), [Points de Mercado Pago](ayuda:pantalla/MercadoPagoPoints.Index), [Cobros con tarjeta paso a paso](ayuda:pantalla/MercadoPagoAsistente.Index)
