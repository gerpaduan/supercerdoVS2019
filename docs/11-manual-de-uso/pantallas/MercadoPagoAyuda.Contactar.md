---
pantalla: MercadoPagoAyuda.Contactar
titulo: Contactar soporte (Cobros con tarjeta)
rol: admin
modulo: Facturación
orden: 14
alias: MercadoPagoAyuda.Enviar
permiso: Admin de la empresa
revisada: 2026-12-18
---
## Para qué sirve
Escribirle a soporte cuando algo del cobro con **Mercado Pago Point** no anda y las [preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas) no lo resolvieron. CarniSys manda un mail a la casilla de soporte con tu mensaje y un **diagnóstico** del estado de Mercado Pago de tu empresa, así soporte no te pregunta lo básico. Se abre con **Contactar soporte** del desplegable **¿Necesitás ayuda?** de cada pantalla de [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index). Solo para el administrador de la empresa.

## Cómo se usa
1. Escribí qué estabas haciendo, qué esperabas y qué pasó (entre 10 y 2000 letras). **No escribas contraseñas ni claves.**
2. Abajo, **Datos de diagnóstico que se envían junto con tu mensaje** muestra exactamente qué más viaja: versión, números de empresa y usuario, estado de la cuenta de Mercado Pago, cantidad de Points (cargados, vinculados, listos, probados), pasos del asistente, variables que faltan en el servidor y cantidad de cobros de los últimos 7 días por estado.
3. Tocá **Enviar a soporte**. Aparece el **número de caso** (formato `MP-20261218-K7Q2X`): anotalo y mencionalo si volvés a escribir. Soporte te responde por mail a la dirección de tu usuario.

## Qué NO se envía nunca
Contraseñas, permisos (tokens) de Mercado Pago, claves, el nombre ni el número de la cuenta de Mercado Pago, ni los números de los aparatos. El diagnóstico es una lista fija: solo viajan los datos que se ven en pantalla.

## Avisos y errores
- *El envío de mails a soporte no está configurado en este servidor*: falta cargar la casilla de soporte (`MercadoPago:SoporteEmail`) o el correo saliente. Se resuelve en el servidor; mientras tanto, comunicate con soporte por tu canal habitual y pasale el diagnóstico de esta pantalla.
- *Contanos qué pasó con un poco más de detalle*: el mensaje tiene menos de 10 letras.
- *Ya mandaste varios pedidos en poco tiempo*: se pueden mandar hasta 3 pedidos cada 10 minutos por empresa. Esperá un rato.
- *No pudimos mandar el mail*: el servidor de correo no respondió. El mensaje queda escrito en la pantalla para que lo copies y reintentes.

## Reglas
- El número de caso **no se guarda** en CarniSys: vive en el mail y en el registro del servidor (decisión del 2026-12-18, ver DECISIONS).
- Solo el administrador puede enviar; el resto de los usuarios solo lee las preguntas frecuentes.

Ver también: [Preguntas frecuentes](ayuda:pantalla/MercadoPagoAyuda.Preguntas), [Cobros con tarjeta](ayuda:pantalla/MercadoPago.Index)
