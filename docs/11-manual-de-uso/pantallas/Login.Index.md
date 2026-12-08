---
pantalla: Login.Index
titulo: Ingreso al sistema
rol: usuario
modulo: Acceso y seguridad
orden: 1
revisada: 2026-12-08
---
## Para qué sirve
Es la pantalla para entrar al sistema. Funciona igual desde la dirección general (`/Login`) y desde la dirección de tu empresa (`/Login/<CUIT>`, ver [ingresar con la dirección de tu empresa](ayuda:concepto/login-por-cuit)).

## Cómo se usa
1. **Elegí tu usuario**:
   - En un **dispositivo autorizado** con la dirección de tu empresa ves una **lista de nombres**: escribí unas letras en *"Buscá tu nombre"* y tocá el tuyo.
   - En cualquier otro caso escribí tu **usuario o tu email**. Con la dirección de tu empresa, debajo del campo aparece el aviso *"En un dispositivo autorizado por tu empresa podés elegir tu usuario de una lista"* (con `/Login` a secas no aparece).
   - La lista incluye a los administradores. Si no figurás en ella tocá **"Ingresar con otro usuario o email"**.
2. Escribí tu **contraseña**. En un dispositivo autorizado también podés usar tu [clave rápida (PIN)](ayuda:concepto/clave-rapida-pin).
3. Tocá **Ingresar**.
4. Si tu equipo lo permite, el botón **"Ingresar con huella"** (arriba) entra sin escribir nada.

## En el celular (desde 2026-12-08)
- **La huella aparece sola:** si en ese celular ya entraste con huella (o la registraste desde *Mi huella*), al abrir la pantalla de ingreso el celular te pide la huella sin tocar nada. Si la cancelás, ingresás con usuario y contraseña como siempre. No aparece sola justo después de tocar **Cerrar sesión** (para que salir no te vuelva a entrar), ni si la pantalla muestra un error; el botón sigue estando. Si el sistema te sacó por [inactividad](ayuda:concepto/bloqueo-por-inactividad), sí aparece.
- **Recuerda tu usuario:** después de entrar bien desde el celular, la próxima vez la pantalla muestra tu usuario y pide **solo la contraseña** (o el PIN, o la huella). Para entrar con otra cuenta tocá **Cambiar usuario**.
- En **PCs y tablets** (equipos que suelen compartirse) nada de esto cambia: no se recuerda el usuario y la huella se pide con el botón.
- Si el celular está con la sesión todavía abierta, la app entra directo, sin pedir nada.
- Algunos celulares no dejan pedir la huella sin un toque: en ese caso tocá **"Ingresar con huella"**. PENDIENTE: confirmar en Android e iPhone reales.

## Reglas y efectos
- Tenés **7 intentos** por usuario; desde el 3.er error el sistema avisa cuántos quedan. Al agotarlos el usuario se bloquea y aparece **"Desbloquear usuario por mail"**. Ver [bloqueo de usuarios](ayuda:concepto/bloqueo-de-usuarios).
- Si tu empresa **exige dispositivo seguro** y entrás desde un dispositivo no autorizado, después de poner bien la contraseña verás [una pantalla para autorizarlo](ayuda:pantalla/Login.DispositivoNoAutorizado). Los administradores no pasan por ese paso.
- Fuera del **horario laboral** de la empresa los empleados (no administradores) no pueden iniciar sesión.
- Si **olvidaste la contraseña**, usá *"¿Olvidaste tu contraseña?"* ([ayuda](ayuda:pantalla/Login.ForgotPassword)).
- Desde tu usuario ya ingresado podés [cambiar tu contraseña](ayuda:pantalla/Login.ChangePassword) o [configurar tu PIN](ayuda:pantalla/Login.ChangePin).
- **Adónde entrás (desde 2026-11-21):** normalmente a **Inicio**. Si el ingreso aparece **dentro de la ventana de una app instalada** desde [Utilidades](ayuda:pantalla/Home.Utilidades) (Punto de venta, Punto de expendio, Stock, Movimientos, Elaborados o Existencia), por ejemplo después de **cerrar sesión** o de un cierre por inactividad, volvés a **esa app**. En el Punto de venta la cuenta de producción ve directo la elección de operador; en el Punto de expendio, operador y después sector. En una pestaña del navegador o en la app general **CarniSys** se sigue entrando a Inicio.

## Instalar como app en el celular
Desde el navegador del celular o la tablet podés instalar CarniSys como una app (ícono en la pantalla de inicio y sin barra del navegador): en Chrome/Android, menú ⋮ → *Instalar app*; en iPhone/iPad (Safari), compartir → *Agregar a pantalla de inicio*. No hace falta reinstalar cuando el sistema se actualiza: se actualiza sola al abrirla. Al abrir la app instalada, la pantalla de ingreso muestra el formulario directo (sin el texto de presentación). Funciona solo con conexión. El navegador solo ofrece instalar si la dirección es **https con certificado válido** (hoy `carnisys.com`); en las instalaciones que se abren por IP con certificado propio (Servidor SM, San Lorenzo) aparece "no se puede instalar". En iPhone/iPad la app instalada guarda su propia sesión, así que hay que ingresar de nuevo y el dispositivo puede pedir autorización otra vez. PENDIENTE: confirmar el texto exacto de los menús en un celular real.

## Configuraciones relacionadas
[Dispositivo seguro](ayuda:concepto/dispositivo-seguro) · [mapa de configuraciones](ayuda:referencia/configuraciones)
