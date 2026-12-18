# Configuracion de entorno

## Objetivo

Registrar requisitos, configuraciones locales y puntos necesarios para ejecutar o mantener el sistema.

## Secciones

- Herramienta o componente
- Configuracion
- Ubicacion
- Observaciones

## Levantar WebCore en local (recompilacion limpia + localhost)

Script: `Scripts\webcore-run.cmd` (doble clic; envuelve a `Scripts\webcore-run.ps1`). Alta: 2026-10-21.

```
Scripts\webcore-run.cmd                       # clean + build + levanta + abre el navegador
Scripts\webcore-run.cmd -Incremental          # sin clean (~5 s en vez de ~20-40 s)
Scripts\webcore-run.cmd -NoBrowser            # no abre el navegador
Scripts\webcore-run.cmd -Perfil https         # otro perfil de launchSettings.json (por defecto 'http')
Scripts\webcore-rapido.cmd                    # atajo de doble clic: igual que "webcore-run.cmd -Incremental" (alta 2026-10-28)
```

- Orden: (1) detiene el WebCore anterior **de este checkout** (procesos con binarios en `WebCore\bin\`; no toca otros `dotnet`, ni un WebCore de otro checkout: si otro proceso ocupa el puerto, aborta con el nombre y el PID); (2) `dotnet clean` + `dotnet build` de `WebCore\WebCore.csproj` (Debug); (3) `dotnet run --no-build --no-launch-profile` con la URL y las variables de `WebCore\Properties\launchSettings.json` (hoy `http://localhost:5270`, `ASPNETCORE_ENVIRONMENT=Development`); abre el navegador cuando el puerto responde.
- Ctrl+C o cerrar la ventana detiene el servidor. Si la compilacion falla no se levanta nada.
- La consola muestra solo errores + resumen de la compilacion (la solucion arrastra ~1.200 warnings previos, nullable y APIs obsoletas, que tapaban los errores reales).
- Por que compila siempre: las vistas Razor van precompiladas dentro de `WebCore.dll`; reiniciar el proceso no toma un `.cshtml` editado (ver `docs/DECISIONS.md`, gotcha de `dotnet run --no-build`). Los archivos de `wwwroot` (JS/CSS) se sirven desde disco, no requieren compilar.
- Arranque de WebCore con otro puerto o dos instancias a la vez: ver `incidencias-frecuentes.md` ("Dos WebCore de prueba en `localhost`..."), las cookies de `localhost` no distinguen puertos.
- Alternativa no incluida: `dotnet watch run --project WebCore/WebCore.csproj` (recarga en caliente); PENDIENTE de evaluar si sirve con las vistas precompiladas de este proyecto.

## Mercado Pago Point: variables de entorno

Alta 2026-12-15 (etapa 1 de [Mercado Pago Point](../03-modulos/mercadopago-point.md)). Es lo unico de WebCore que se lee de **variables de entorno** y no de `WebCore.dll.config` (pedido del usuario: credenciales y clave de cifrado fuera de archivos que se copian con el sitio). Lo lee `WebCore/Helpers/MercadoPagoSettings.cs`.

| Variable | Valor | Obligatoria |
|---|---|---|
| `MERCADOPAGO_CLIENT_ID` | Client ID de la aplicacion de Mercado Pago (panel de desarrolladores de MP) | si |
| `MERCADOPAGO_CLIENT_SECRET` | Client secret de esa aplicacion | si |
| `MERCADOPAGO_REDIRECT_URI` | `https://carnisys.com/MercadoPago/Callback` (identica a la URL de redireccion registrada en la aplicacion de MP) | si |
| `MERCADOPAGO_TOKEN_KEY` | Clave AES-256 de los tokens: 32 bytes en base64, generada con `openssl rand -base64 32` en el servidor | si |
| `MERCADOPAGO_WEBHOOK_SECRET` | Clave secreta de las notificaciones (webhook) de la aplicacion de MP. Sin ella todos los avisos se rechazan (401) y el cobro sigue funcionando por consulta (mas lento) | si, desde la etapa 3 |
| `MERCADOPAGO_API_BASE_URL`, `MERCADOPAGO_AUTH_BASE_URL` | Solo para pruebas con un Mercado Pago falso; vacias = `https://api.mercadopago.com` / `https://auth.mercadopago.com` | no |

- **Donde viven**: VPS luden -> `/srv/carnisys/mercadopago.env` (chmod 600, una `VARIABLE=valor` por linea), pasado al contenedor `web` por `env_file` en `deploy/luden/docker-compose.yml` (`required: false`). Es un archivo **aparte** del `.env` de la stack para que el contenedor web no reciba `POSTGRES_PASSWORD`. Copia de los valores en `~/hosts/` (la hace el usuario). Local: variables de entorno del proceso (sin ellas la pantalla *Cobros con tarjeta* dice que falta configurar y el job no hace nada).
- **Aplicar un cambio**: editar el archivo y `cd /srv/carnisys && docker compose up -d web` (recrea el contenedor; un `restart` NO relee `env_file`).
- **Verificar sin exponer valores**: `docker compose exec web printenv | cut -d= -f1 | grep MERCADOPAGO` (solo nombres). La pantalla *Configuracion > Cobros con tarjeta* lista los nombres que faltan.
- **Si se pierde o cambia `MERCADOPAGO_TOKEN_KEY`**: los tokens guardados no se pueden descifrar. Efecto: la proxima renovacion marca cada cuenta como *vencida* y manda mail a los admins. Procedimiento: generar una clave nueva, cargarla, `up -d web`, y que el admin de cada empresa toque *Volver a conectar* en cada titular. No hay forma de recuperar los tokens viejos (por diseno: la clave nunca se guarda en la base).
- **Rotar el client secret**: cambiarlo en el panel de MP y en `mercadopago.env`, `up -d web`. Las cuentas conectadas siguen funcionando (el secret se usa al conectar y al renovar).
- **Aplicacion de MP**: debe tener habilitado `offline_access` (sin eso no se renueva el token; la pantalla avisa por cuenta). Donde se activa en el panel de MP: PENDIENTE (se ve con el usuario).
- **Casilla de soporte (etapa 5, 2026-12-18)**: la clave `MercadoPago:SoporteEmail` NO es una variable de entorno (no es secreto): va en `appSettings` de `WebCore.dll.config` (en la VPS luden: `/srv/carnisys/WebCore.dll.config`; plantilla `WebCore/App.config.example`), junto al SMTP (`SmtpHost`/`SmtpFromEmail`). Vacia o invalida = *Contactar soporte* no manda nada y avisa. Valor a cargar: PENDIENTE (lo define el usuario). Se aplica con `docker compose up -d web` como cualquier cambio de ese archivo.
