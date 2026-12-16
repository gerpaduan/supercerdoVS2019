---
pantalla: MercadoPagoAsistente.Index
titulo: Cobros con tarjeta paso a paso: elegir el titular
rol: admin
modulo: Facturación
orden: 11
permiso: Admin de la empresa
revisada: 2026-12-16
---
## Para qué sirve
Es el **paso 1** del asistente que deja andando el cobro con **Mercado Pago Point**: elegís con qué titular de facturación vas a cobrar. Cada titular cobra con **su propia** cuenta de Mercado Pago (la plata entra a la cuenta del titular dueño del Point y la factura sale a su nombre), así que el asistente se hace **una vez por titular**. Solo para el administrador de la empresa y solo en la versión con base Postgres.

## Cómo se abre
- En [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index), la primera vez aparece el cartel **¿Es la primera vez?** con el botón **Empezar el asistente**. Después queda el botón **Asistente paso a paso** arriba.
- El botón **Asistente** de cada titular en *Cobros con tarjeta*, y **Asistente paso a paso** en [Points](ayuda:pantalla/MercadoPagoPoints.Index), van directo a los pasos de ese titular.

## Cómo se usa
Tocá el titular. Cada uno muestra cómo está: **Sin empezar**, **Empezado**, **Conectado** o **Hay que volver a conectar**. Al elegirlo, el asistente sigue en el paso que le falta (ver [Cobros con tarjeta paso a paso](ayuda:pantalla/MercadoPagoAsistente.Paso)).

**Salir del asistente** vuelve a *Cobros con tarjeta*. Lo hecho queda guardado.

## Reglas
- Solo se ofrecen titulares sin la titularidad cancelada.

Ver también: [Cobros con tarjeta paso a paso](ayuda:pantalla/MercadoPagoAsistente.Paso), [Titulares de facturación](ayuda:pantalla/TitularesFiscales.Index)
