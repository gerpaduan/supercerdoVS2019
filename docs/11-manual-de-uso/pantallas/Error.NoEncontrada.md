---
pantalla: Error.NoEncontrada
alias: Error.Estado
titulo: Esta página no existe (404)
rol: usuario
modulo: Acceso y seguridad
orden: 9
revisada: 2026-12-25
---
## Para qué sirve
Es la página que se ve cuando abrís una **dirección de CarniSys que no existe** (un enlace viejo, una dirección mal escrita o una pantalla que ya no está). Muestra el logo de CARNISYS, «404» y **Esta página no existe**, con un botón **Ir al inicio**. Se ve igual con o sin sesión iniciada.

## Cómo se usa
- Tocá **Ir al inicio**: con la sesión iniciada abre **Inicio**; sin sesión, la portada de CarniSys (desde ahí podés ingresar).
- No hay nada que configurar.

## Qué tener en cuenta
- Solo aparece al **navegar** a una dirección (escribirla, tocar un enlace o un favorito). Los pedidos que hace una pantalla por detrás (guardados, búsquedas, imágenes) no la muestran.
- Una pantalla que existe pero para la que no tenés permiso **no** es esta página: te lleva al ingreso o dice «Acceso denegado».
- Si no hay conexión, en lugar de esta página se ve la pantalla «No se pudo conectar con el servidor» (ver el manual del POS, sección «Sin conexión»).
- Código: `Controllers/ErrorController.cs` (`Estado`), `Views/Error/NoEncontrada.cshtml`, `Program.cs` (middleware de 404 y `UseStatusCodePagesWithReExecute`).
