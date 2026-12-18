---
pantalla: Login.DispositivoNoAutorizado
titulo: Este dispositivo no está autorizado
rol: usuario
modulo: Acceso y seguridad
orden: 2
revisada: 2026-12-18
---
## Para qué sirve
Tu empresa pidió que solo se pueda ingresar desde **dispositivos autorizados**. Pusiste bien tu contraseña, pero este dispositivo todavía no está en la lista. Acá lo autorizás (una sola vez por dispositivo). Ver [qué es un dispositivo seguro](ayuda:concepto/dispositivo-seguro).

## Qué se autoriza
- **PC con el agente de impresión de CarniSys (versión 2.2.0 o posterior):** la pantalla dice *"Esta PC tiene el agente de CarniSys"*. Lo que autorices queda para **la PC**, con cualquier navegador.
- **Cualquier otro caso:** se autoriza **este navegador**. Si es una PC del local, la pantalla busca el agente y ofrece **Descargar el agente** (avisa si no lo encontró o si el que tiene es una versión anterior). Después de instalarlo, volvé a ingresar para que se autorice la PC.

## Cómo se usa: elegí un camino
1. **Pedirle autorización a mi administrador** (sirve en cualquier dispositivo):
   - Escribí un **nombre** para este dispositivo (ej. *"Celular de Juan"*) y, si querés, un mensaje.
   - Tocá **Enviar solicitud**. Tu administrador recibe el pedido y lo aprueba; cuando lo haga, volvé a ingresar con tu usuario y contraseña.
   - Si ya enviaste una solicitud, la pantalla te lo avisa: no hace falta repetirla.
   - Abajo se muestra el **código de este dispositivo** con el botón *Copiar*, por si preferís mandárselo a tu administrador por otro medio.
2. **Autorizarlo yo con un código por mail:** tocá **Enviarme un código por mail**; te llega un código de 6 dígitos (vale 10 minutos). Escribilo, ponele un nombre al dispositivo y listo: queda autorizado **sin esperar a nadie**. Requiere que tu usuario tenga un mail cargado.

## Reglas y efectos
- Si se autorizó **el navegador**: si borrás sus datos, usás otro navegador o una ventana de incógnito, hay que autorizarlo de nuevo. Si se autorizó **la PC**: hay que hacerlo de nuevo solo si se reinstala Windows o se entra con otro usuario de Windows.
- Si tu administrador **bloqueó** este dispositivo, no se puede volver a autorizar por mail ni por solicitud hasta que él lo desbloquee.
- Si **no fuiste vos** quien intentó ingresar, avisale a tu administrador: alguien conoce tu contraseña. Conviene [cambiarla](ayuda:pantalla/Login.ChangePassword).
- Esta pantalla vence a los pocos minutos: si te muestra *"La autorización venció"*, volvé a ingresar tu usuario y contraseña.

Ver también: [ingreso al sistema](ayuda:pantalla/Login.Index).
