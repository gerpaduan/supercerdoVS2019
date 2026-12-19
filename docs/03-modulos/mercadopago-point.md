# Mercado Pago Point por titular de facturación

Estado al 2026-12-18: **etapas 1, 2, 3, 4 y 5 hechas** (modelo de datos + conexión OAuth de la cuenta de cada titular; alta de
Points con sucursal/caja de Mercado Pago, modo integrado y prueba de $1; cobro desde el POS, avisos de Mercado Pago,
pantalla de cobros y conciliación diaria; asistente paso a paso; ayuda en pantalla, preguntas frecuentes y contacto con soporte). Nada publicado todavía. Plan aprobado y decisiones del
usuario: `docs/DECISIONS.md` "Mercado Pago Point por titular". API de Mercado Pago verificada (fuente de verdad de
endpoints, campos y PENDIENTEs): [mercadopago-api-verificada.md](../06-datos-e-integraciones/mercadopago-api-verificada.md).

Solo **WebCore + Postgres**, solo la VPS carnisys.com. **No reusa nada** del intento anterior del Web clásico
(`Negocio/MercadoPago*`, `DatosPostgres/MercadoPago*Pg.cs`, `TerminalMercadoPagoPg.cs`, `Contratos/IMercadoPago*`,
`Entidades/MercadoPago*`, migraciones `20260831-*`/`20260901-*`): ese código queda solo para el clásico congelado; sus
tablas se borran con `20261215-Drop_mercadopago_heredado.sql`.

## Responsabilidad

- Una cuenta de Mercado Pago por **titular de facturación** (`titulares_fiscales`), conectada por OAuth con PKCE S256.
- Guardar los tokens **cifrados** (AES-256-GCM) y renovarlos antes de que venzan (180 días; se renueva con < 30).
- Points por titular: cargarlos desde la cuenta de MP o crearles sucursal y caja de MP, ponerlos en modo integrado
  (PDV) y probarlos con $1 (etapa 2).
- Cobro desde el POS con la Orders API (`/v1/orders`), webhook + consulta de respaldo, conciliación diaria (etapa 3).

## Piezas (etapa 1)

| Pieza | Archivo |
|---|---|
| Migraciones | `DatosPostgres/DB-Migrations/20261215-Drop_mercadopago_heredado.sql`, `20261215b-Create_mp_point_por_titular.sql`, `20261215c-Alter_sucursal_dispositivos_mp_point.sql`, `20261215d-Create_carnisys_mp_tokens_job_role.sql` |
| Entidad / contrato | `Entidades/MpCuenta.cs` (`MpCuenta`, `MpTokensCifrados`), `Contratos/IMpCuentaRepository.cs` (`IMpCuentaRepository`, `IMpCuentaJobRepository`, `IMpCuentaBloqueo`) |
| Repositorio | `DatosPostgres/MpCuentaPg.cs` (`MpCuentaPg` con RLS, `MpCuentaJobPg` con el rol del job, `MpCuentaBloqueoPg` = fila con `FOR UPDATE`) |
| Configuración | `WebCore/Helpers/MercadoPagoSettings.cs` (variables de entorno) |
| Cifrado | `WebCore/Services/MercadoPago/MpTokenCipher.cs` |
| Cliente OAuth | `WebCore/Services/MercadoPago/MercadoPagoOAuthClient.cs` (HttpClient con nombre `MercadoPago`, timeout 20 s) |
| Renovación | `WebCore/Services/MercadoPago/MpTokenService.cs` (perezosa + la usa el job), `MpTokenRenewalService.cs` (BackgroundService diario), `MpAvisoAdmins.cs` (mail) |
| Pantalla | `WebCore/Controllers/MercadoPagoController.cs`, `WebCore/Views/MercadoPago/Index.cshtml`, `WebCore/Models/MercadoPagoVm.cs`; aviso ⚠ del menú `WebCore/Helpers/MpAvisoMenu.cs` |
| Tests | `WebCore.Tests/MercadoPagoTokensTests.cs` |

## Piezas (etapa 2)

| Pieza | Archivo |
|---|---|
| Migración | `DatosPostgres/DB-Migrations/20261215e-Create_mp_tiendas_y_cobros_prueba.sql` |
| Entidades / contratos | `Entidades/MpPoint.cs` (`MpPoint`, `MpTienda`, `MpCobro`, `MpCobroCambio`), `Contratos/IMpPointRepository.cs` (`IMpPointRepository`, `IMpCobroRepository`) |
| Repositorios | `DatosPostgres/MpPointPg.cs` (`MpPointPg`, `MpCobroPg`; ambos con RLS) |
| Cliente API de Point | `WebCore/Services/MercadoPago/MercadoPagoPointApi.cs` (terminales, sucursales, cajas, órdenes; mismo HttpClient `MercadoPago`) |
| Lógica | `WebCore/Services/MercadoPago/MpPointsService.cs` (alta/mover/activar/baja, prueba de $1; reglas puras estáticas) |
| Pantallas | `WebCore/Controllers/MercadoPagoPointsController.cs`, `WebCore/Views/MercadoPagoPoints/Index.cshtml` y `Tienda.cshtml`; botón **Lectores Point** por titular conectado en `Views/MercadoPago/Index.cshtml` |
| Tests | `WebCore.Tests/MercadoPagoPointsTests.cs` |

## Piezas (etapa 3)

| Pieza | Archivo |
|---|---|
| Migración | `DatosPostgres/DB-Migrations/20261215f-Alter_mp_cobros_pos_y_conciliacion.sql` (requiere `20261126-Create_posclaveunica.sql`) |
| Entidades / contratos | `Entidades/MpPoint.cs` (`MpCobro` ampliado, `MpConciliacionItem`, `MpWebhookEvento`, `MpDispositivoConfig`), `Contratos/IMpPointRepository.cs` (`IMpCobroRepository` ampliado, `IMpPosConfigRepository`, `IMpWebhookEventoRepository`, `IMpConciliacionRepository`) |
| Repositorios | `DatosPostgres/MpPointPg.cs` (`MpCobroPg`), `DatosPostgres/MpPosPg.cs` (`MpPosConfigPg`, `MpWebhookEventoPg`, `MpConciliacionPg`) |
| Points que ofrece el POS | `WebCore/Services/MercadoPago/MpPosPoints.cs` (pura) |
| Cobro | `WebCore/Services/MercadoPago/MpCobroPosService.cs` (crear, procesar, cancelar, manual), `MpVentaCreador.cs` (crea la venta desde el carrito guardado), `MpCobroServicios.cs` (arma el servicio por empresa; conciliación de un día) |
| Avisos de MP | `WebCore/Controllers/MercadoPagoWebhookController.cs`, `Services/MercadoPago/MpWebhookFirma.cs`, `MpEventosService.cs` (BackgroundService) |
| Conciliación | `WebCore/Services/MercadoPago/MpConciliacion.cs` (`MpConciliador` puro + `MpConciliacionService` diario); `MercadoPagoPointApi.BuscarPagosAprobadosAsync` |
| POS | `WebCore/Controllers/VentasController.Point.cs`, `WebCore/Helpers/PosVentaLineas.cs` (armado de líneas compartido con `FinalizarVenta`), `Views/Ventas/_PointCobroModal.cshtml`, `wwwroot/Scripts/app/pos-point.js`, rama Point en `forma-pago.js` |
| Configuración | `Sucursal/Editar` (casilla *Points de otros titulares*), `DispositivosSeguros/Index` (tarjeta *Cobro con Point por PC*) |
| Pantalla de cobros | `WebCore/Controllers/MercadoPagoCobrosController.cs`, `Views/MercadoPagoCobros/Index.cshtml` y `Detalle.cshtml` |
| Tests | `WebCore.Tests/MercadoPagoCobroPosTests.cs`, `MercadoPagoConciliacionTests.cs`, `MercadoPagoFakes.cs`, `WebCore.Tests/js/pos-point.test.js` |

## Tablas (migración 20261215b)

Todas con RLS estricta por `idempresa` (patrón de `titulares_fiscales`) salvo `mp_webhook_eventos`.

- `mp_cuentas` (PK `idtitular`): estado `sin_conectar | conectada | vencida | error`, `mpuserid`, `nombrecuenta`,
  `accesstokencifrado`, `refreshtokencifrado`, `tokenexpirautc`, `scope`, `livemode`, errores
  (`ultimoerror[utc]`, `proximoreintentoutc`), flujo OAuth en curso (`oauthstate` único, `oauthverifiercifrado`,
  `oauthvenceutc`), `asistentepaso`.
- `mp_points` (etapa 2): un Point por fila, único por `(idempresa, terminalidmp)` cuando está vinculado; `storeidmp`,
  `posidmp`, `externalposidmp` (migración `20261215e`), `activo`, `modooperacion`, `origen` (`api` = cargado desde la
  cuenta de MP, `manual` = creado por CarniSys) y la última prueba.
- `mp_cobros` + `mp_cobros_eventos`: en la etapa 2 solo con `modo = 'prueba'` (la prueba de $1). Índice único parcial
  `ux_mp_cobros_point_abierto`: **una orden abierta por Point** contando integrados y pruebas (`20261215e`).
  `external_reference = cs-{idempresa}-{id}` se escribe en el mismo INSERT. Cada cambio de estado deja su fila de
  auditoría en la misma sentencia (`MpCobroPg.Cambiar`); los datos del pago solo se completan (COALESCE), nunca se borran.
- `mp_tiendas` (etapa 2, `20261215e`): la sucursal de MP creada por CarniSys en la cuenta de un titular para una
  sucursal de CarniSys (única por titular + sucursal), con la dirección que cargó el admin.
- `mp_ultimo_point_dispositivo` (etapa 3): último Point usado por PC y titular.
- `mp_webhook_eventos`: **sin RLS a propósito** (el aviso llega anónimo; la empresa se resuelve al procesarlo). Sin datos
  personales; acceso por GRANT a `carnisys_user`/`cs_admin_pg`.
- `sucursal.permitirpointsotrostitulares` (default false), `dispositivosseguros.idsucursal`, `.idpointpredeterminado`
  (migración `20261215c`; se usan desde la etapa 3).
- Etapa 3 (`20261215f`): `mp_cobros.errorventa` (por qué no se pudo crear la venta), `cajacerrada` (la venta se creó con
  la caja del vendedor ya cerrada), `paymentidconciliado` + `conciliacion` (`ok | probable | sin_coincidencia |
  diferencia`) + `conciliacionutc`; índice único parcial: **un pago de MP concilia un solo cobro**. Tabla
  `mp_conciliacion_items` (RLS) con las diferencias por titular y día; las revisadas se conservan al reconciliar.

Fechas en `timestamptz` (UTC); Npgsql 8 exige `DateTimeKind.Utc` al escribir (`MpCuentaPg.Utc`).

## Rol del job: `carnisys_mp_tokens_job` (migración 20261215d)

- `NOLOGIN`, **sin** `BYPASSRLS`. `GRANT SELECT, UPDATE ON mp_cuentas` y una policy propia `mp_cuentas_job ... TO
  carnisys_mp_tokens_job USING (true)`: ve todas las cuentas y nada más (sin GRANT en ninguna otra tabla).
- Membresía `GRANT ... TO carnisys_user WITH INHERIT FALSE, SET TRUE`. **El `INHERIT FALSE` es obligatorio**: una policy
  `TO rol` alcanza a los miembros que heredan el rol, y con la membresía común `carnisys_user` veía las cuentas de todas
  las empresas aun con el tenant fijado (encontrado probando la migración, 2026-12-15). Se asume con
  `SET LOCAL ROLE carnisys_mp_tokens_job` (`MpCuentaJobPg.AbrirComoJob`).
- Se corre como **superusuario** (`carnisys_admin` no tiene `CREATEROLE`).

## Flujo de conexión (OAuth)

1. `POST /MercadoPago/Conectar` (admin, antiforgery): `state` y `code_verifier` aleatorios (32 bytes, base64url); guarda
   el state y el verifier **cifrado** con vencimiento a 10 min (`VigenciaConexion`); redirige a
   `{AUTH}/authorization?client_id&response_type=code&platform_id=mp&state&redirect_uri&code_challenge&code_challenge_method=S256`.
2. `GET /MercadoPago/Callback?code&state` (requiere la sesión del admin): `ConsumirState` borra state+verifier en un solo
   `UPDATE ... RETURNING` (un solo uso; RLS: un state de otra empresa no se encuentra); `ValidarVuelta` rechaza
   inexistente/usado, vencido, `error=` de MP o sin `code`.
3. `POST {API}/oauth/token` (`grant_type=authorization_code` + `code_verifier`); guarda tokens cifrados, `expires_in`,
   `scope`, `user_id`, `live_mode`. Intenta `GET /users/me` para el nombre (no documentado: si falla queda "Cuenta n.º").
4. Si `scope` no incluye `offline_access` → aviso en pantalla (la renovación no va a funcionar).
5. `POST /MercadoPago/Desconectar`: borra tokens (no revoca en MP: no hay endpoint documentado).

## Renovación de tokens

- **Perezosa** (`MpTokenService.ObtenerAccessTokenAsync`, la usan los Points desde la etapa 2): si quedan < 30 días, `Bloquear`
  (`SELECT ... FOR UPDATE`), re-chequea bloqueada, renueva, **guarda el refresh nuevo en la misma transacción** y recién
  `Confirmar()` suelta el bloqueo. Si MP falla y el token aún no venció, se sigue usando.
- **Job diario** (`MpTokenRenewalService`): primera pasada 5 min después de arrancar, después cada 24 h; lista con
  `ListarParaRenovar` (estado `conectada|error`, vence en < 30 días, sin reintento futuro) y renueva cada una bloqueada.
- Resultado (`MpTokenService.RenovarBloqueadaAsync`):
  - OK → `conectada`, tokens nuevos.
  - `invalid_grant` (o token que no se puede descifrar por clave cambiada) → `vencida` + mail a los admins activos de
    la empresa (`MpAvisoAdminsMail`; un fallo del mail se loguea y no deshace el estado) + ⚠ en el menú.
  - Cualquier otro error (5xx, 429, red, `invalid_client`) → **no** se marca vencida: `conectada` si el token sigue
    vigente, `error` si ya venció; `proximoreintentoutc = ahora + 1 día`.
- Nunca se loguean tokens, codes, verifiers ni cuerpos: solo código HTTP y el `error` de MP.

## Points (etapa 2)

Pantalla `/MercadoPagoPoints?idTitular=N` (admin). Reglas confirmadas en la referencia oficial (API verificada, secciones
2 y 8):

- **Sucursal y caja de MP son obligatorias** para el modo integrado, y **la terminal solo se vincula a una caja desde la app
  de Mercado Pago** (no hay API). Hay dos caminos:
  1. *Buscar Points en Mercado Pago* (`GET /terminals/v1/list`, paginado de a 50): aparatos ya vinculados en la cuenta del
     titular. Se cargan con nombre y sucursal de CarniSys (se sugiere la sucursal si la sucursal de MP la creó CarniSys).
  2. *Point nuevo*: CarniSys crea la sucursal de MP (`POST /users/{user_id}/stores`, una vez por titular + sucursal,
     con dirección y coordenadas que carga el admin, precargadas de `sucursal`; `business_hours` por defecto 07:00-22:00
     todos los días) y una caja por Point (`POST /v2/pos`, `external_id = CS{empresa}P{idpoint}`, nombre saneado a las
     reglas de MP, `X-Idempotency-Key = cs-caja-{empresa}-{idpoint}` para que reintentar no cree dos). El admin vincula el
     aparato con la app y toca *Ya lo vinculé: buscar* (`terminals/v1/list?pos_id=`).
- **Un aparato ya cargado en otro titular se rechaza**; *Mover a este titular* pide confirmación, exige que no tenga orden
  abierta y que el aparato aparezca en la cuenta de MP del titular destino (no se confía en el formulario). Queda inactivo.
- **Activar**: si no está en `PDV`, `PATCH /terminals/v1/setup` con `operating_mode: PDV` y aviso de reiniciar el aparato.
- **Quitar**: si el Point tiene cobros (de cualquier modo) solo se desactiva; si no, se borra. No toca Mercado Pago.
- **Editar → cambiar de sucursal** (2026-12-16). Sin la casilla solo cambia CarniSys y se avisa que en Mercado Pago
  sigue en la anterior. Con *Cambiarlo también en Mercado Pago* (`MpPointsService.GuardarAsync`; solo si el Point tiene caja):
  exige sin cobro abierto y la sucursal de MP del titular en la sucursal destino (`mp_tiendas`); hace `PATCH /v2/pos/{pos_id}`
  con el `store_id` nuevo y **solo si MP acepta** guarda la sucursal y el `storeidmp` en CarniSys (si falla, no cambia nada).
  Después mira el aparato con `terminals/v1/list?pos_id=`: en el `store_id` nuevo → listo; en el anterior o fuera de la
  caja → aviso de revisarlo o vincularlo de nuevo con la app. La doc **no garantiza** que el aparato siga a la caja
  (PENDIENTE con un Point real).
- **Prueba de $1** (solo admin; bloqueada si el Point tiene una orden abierta): `POST /v1/orders` (`type: point`, monto
  `"1.00"` como texto, vence en 2 min, sin ticket, débito). La pantalla consulta cada 2 s (`EstadoPrueba`, que hace
  `GET /v1/orders/{id}`):
  - `at_terminal` → el Point mostró el monto: se cancela sola con `x-allow-cancelable-status: at_terminal` (202 =
    pendiente del aparato; se marca `cancellation_requested` para no pedirla de nuevo).
  - Sigue `created` a los 30 s → el Point no la tomó: se cancela y se avisa.
  - `processed` (alguien pagó) → se ofrece **Devolver el $1** con confirmación explícita (`POST /v1/orders/{id}/refund`
    con cuerpo vacío = total; clave de idempotencia = la del cobro).
  - Si MP no responde al crearla, el cobro queda `revisar` (no bloquea el Point) y se pide mirar el aparato.
  - El resultado final sale de la auditoría (pasó por `en_point`) y queda en *Última prueba* del Point.
- Errores de MP traducidos a mensajes (`MpPointsService.MensajeError`): 401 → reconectar la cuenta; 412 → una terminal
  por caja; `terminal_not_allowed_action`, `store_pos_not_found`, `already_queued_order_for_terminal`, `INVALID_*` de
  dirección, etc. La forma del cuerpo de error no está documentada: se lee `errors[0].code`, `code` o `error`.

**Prueba abandonada** (2026-12-16): la prueba la cierra la pantalla. Si se sale antes, `MpPointsService.CerrarPruebaColgadaAsync` la cierra cuando pasaron `VencimientoPrueba` + `MargenPruebaColgada` (2 min + 30 s), preguntando a Mercado Pago cómo terminó (si no lo dice: `vencida`). La llaman **Probar $1** y el cobro del POS cuando encuentran ocupado el Point; no hay tarea de fondo.

## Cobro desde el POS (etapa 3)

**Sin Points habilitados para la sucursal el POS queda exactamente como antes**: la vista no incluye el modal ni
`pos-point.js` (`ViewBag.PointsPosJson` vacío) y `finalizarVenta` manda el mismo payload (tests de regresión en
`pos-point.test.js`, que fija el conjunto de campos, y en C#). Points habilitados (`MpPosPoints.Listar`): activos, en PDV,
vinculados, de la sucursal, con la cuenta del titular conectada; los de otro titular solo si la sucursal no tiene titular
propio o tiene tildado *Permitir Points de otros titulares*, y bloqueados si ese titular no puede facturar en la sucursal.

Va al Point: Débito, Crédito y QR, sin pago mixto, sin cobro de saldo, sin editar venta y sin "solo forma de pago".
Flujo:

1. `POST /Ventas/CrearCobroPoint` con el mismo `FinalizarVentaRequest`. El servidor lo valida igual que `FinalizarVenta`
   (`PrepararVentaPos`, extraído sin cambios), **calcula el monto** (nunca lo toma de la PC), guarda el carrito validado
   (`mp_cobros.snapshot`) y crea la orden con `X-Idempotency-Key` = la del cobro. Mismo `clientIdVenta` = devuelve el
   cobro existente (doble clic). Point ocupado → el POS ofrece cancelar el otro cobro;
   el cartel dice de qué cajero es y hace cuánto (`MensajeOcupado`, nombre puesto en `CrearCobroPoint`), y tras
   cancelar informa lo que pasó de verdad (si ya estaba pagado se registró esa venta; `mensajeTrasCancelarOcupado`).
2. El POS consulta `EstadoCobroPoint` cada 2 s; el servidor pregunta a MP como mucho cada 5 s (o al tocar *Verificar*).
3. `MpCobroPosService.ProcesarAsync` es el **único camino** (webhook, consulta del POS, respaldo, admin): `processed` con
   el mismo monto → crea la venta desde el carrito guardado (`agregarVentaConClave`, idempotente por `clientIdVenta`) y
   la ata al cobro. Monto distinto → `revisar` + mail a los admins, sin venta. Si la venta falla, el cobro queda
   aprobado con `errorventa` (mail la primera vez) y se reintenta. Caja cerrada mientras se cobraba → la venta se
   crea igual y queda marcada (`cajacerrada`).
4. Aprobado → el POS sigue como cualquier venta (factura automática si la forma de pago la exige, si no post-venta),
   con el **titular del Point preseleccionado** en la factura y editable; `RecogerCobroPoint` marca `recogidoutc`.
   Rechazado / cancelado / vencido (15 min) → vuelve al modal de formas de pago con el carrito intacto.
5. Al abrir el POS, los cobros aprobados de esa PC o usuario sin recoger van a facturación (`CobrosPointSinRecoger`).
   `pos-point.js` espera a que exista el modal de factura (`VentasFacturaModal`) antes de avisar y marcar recogido:
   la primera carga puede ser solo la apertura de caja (bug corregido en la prueba del 2026-12-16).

**Point movido (2026-12-16):** si el Point pedido ya no está en la sucursal o no está habilitado, `CrearCobroPoint`
responde con la lista actual (`pos`) y `pos-point.js` la reemplaza sin recargar. Sin ninguno, oculta *Enviar* y el
POS vuelve a guardar como siempre. Mientras el monto puede estar en un aparato (`creada`/`en_point`) se muestra
«¿No ves el monto en el aparato …? Tocá Cancelar»: CarniSys no sabe dónde está físicamente. En `at_terminal` la
cancelación queda pendiente hasta que el aparato la confirma.

Modal: selector de Point (orden: elegido en la sesión, último usado por PC + titular, predeterminado de la PC, único
habilitado), *Cancelar* (con `x-allow-cancelable-status` si la orden está en el aparato), *Verificar* e *Ingresé el
cobro manualmente*: guarda la venta por el camino normal (`FinalizarVenta` con `pointManual`) y registra un
`mp_cobros` `modo = 'manual'` (Point elegido, si no el predeterminado de la PC; titular de ese Point o el de la
sucursal; número de operación opcional) y cancela el cobro pendiente si había.

**Identificación de la PC**: por la cookie `cs_dev` del dispositivo seguro. Límite conocido: una PC autorizada solo por
el serial del agente no se reconoce en el POS (no tiene Point predeterminado ni último usado; elige el cajero).

## Avisos de Mercado Pago (webhook)

`POST /MercadoPago/Webhook`, anónimo, sin antiforgery, cuerpo hasta 64 KB. Valida `x-signature` con
`MERCADOPAGO_WEBHOOK_SECRET` (`MpWebhookFirma`: manifest `id:{data.id};request-id:{x-request-id};ts:{ts};` omitiendo lo
que falte, HMAC-SHA256 hex, tolerancia 5 min, `ts` en ms o s según los dígitos). Guarda el aviso crudo en
`mp_webhook_eventos` (repetido por `x-request-id` = se ignora) y responde 200; firma inválida → se guarda con
`firmavalida = false` (id `invalido:{guid}`, cuerpo recortado a 2 KB) y 401. **No confía en el cuerpo**:
`MpEventosService` (cada 2 s) resuelve el cobro por `external_reference`, verifica la orden y consulta
`GET /v1/orders/{id}` con el token del titular. Respaldo cada 30 s: cobros abiertos de todas las cuentas conectadas que
no se consultaron en los últimos 20 s. Sin límite de pedidos por IP en el webhook (riesgo aceptado: cada aviso solo
dispara una consulta a MP del cobro que nombra).

## Conciliación (etapa 3)

`MpConciliacionService` corre desde las 05:00 (hora del servidor) sobre el día anterior, una vez por día, para cada
titular conectado; el admin puede conciliar un día a mano desde *Cobros con Mercado Pago*. Trae los pagos aprobados
(`GET /v1/payments/search`, `range=date_approved`, todas las páginas, con 15 min de margen a cada lado) y aplica
`MpConciliador` (puro, con tests):

- **Integrados**: por `external_reference`. Mismo monto → `ok`; distinto → *Monto distinto*. Además: *Aprobado sin
  venta*, *Venta con caja cerrada*, *Venta eliminada*. Sin pago en MP → `sin_coincidencia` (sin diferencia listada).
- **Manuales**: con número de operación → cruce exacto con `authorization_code` o el id del pago; si no, mismo monto y
  ±15 min (el más cercano) → *Manual: coincidencia probable*; nada → *Manual: sin coincidencia*.
- **Un pago concilia un solo cobro** (también en la base: índice único).
- Pagos de terminal (`operation_type = pos_payment`) o con referencia `cs-` del día sin cobro → *Pago sin cobro*.

Las diferencias se reemplazan por titular y día (las marcadas *Revisada* se conservan). PENDIENTE: el envoltorio
`results`/`paging` de `payments/search` y si los cobros tipeados a mano aparecen ahí (API verificada, sección 7).

## Piezas (etapa 4)

| Pieza | Archivo |
|---|---|
| Reglas de pasos | `WebCore/Services/MercadoPago/MpAsistente.cs` (`MpPasoAsistente`, `MpAsistenteEstado`, `MpAsistente`: puras) |
| Pantallas | `WebCore/Controllers/MercadoPagoAsistenteController.cs` (`Index` = paso 1, `Paso`, `Avanzar`), `Views/MercadoPagoAsistente/Index.cshtml`, `Paso.cshtml`, `_Progreso.cshtml`; `MercadoPagoAsistenteVm` en `Models/MercadoPagoVm.cs` |
| Compartido con Points | `Views/MercadoPagoPoints/_PruebaPoint.cshtml` (panel + script de la prueba de $1), `MercadoPagoPointsController.ArmarVm`, `MpPointsService.ParaEmpresa` |
| Paso guardado | `mp_cuentas.asistentepaso` (ya estaba en 20261215b) vía `IMpCuentaRepository.GuardarPasoAsistente` (upsert con `GREATEST`) |
| Tests | `WebCore.Tests/MercadoPagoAsistenteTests.cs` |

## Asistente (etapa 4)

`/MercadoPagoAsistente` (admin). Una pantalla por paso: 1 Titular, 2 Antes de empezar, 3 Conectar, 4 Points, 5 Dejarlos
listos, 6 Prueba de $1, 7 Point de cada PC, 8 Resumen. **No tiene acciones propias sobre Mercado Pago**: sus formularios
postean a las de siempre con un campo que las hace volver al paso:

- `MercadoPago/Conectar` con `desdeAsistente=true`: guarda el titular en TempData (`MercadoPagoAsistenteTitular`) porque
  entre el *Conectar* y el *Callback* el navegador pasa por Mercado Pago; `Volver` lo lee y redirige al paso 3. Conectar
  sin el campo y Desconectar lo borran (un intento abandonado no desvía una conexión hecha desde el panel).
- `MercadoPagoPoints/*` (Importar, Mover, Agregar, CrearCaja, BuscarVinculado, Activar, Tienda GET/POST) con
  `asistentePaso=N`: `Volver` redirige a `MercadoPagoAsistente/Paso?paso=N`. Solo se acepta un número de paso 1-8 (no
  una URL: sin redirección abierta).
- `DispositivosSeguros/GuardarPointDispositivo` con `asistenteTitular`: vuelve al paso 7.
- La prueba de $1 usa el mismo parcial y las mismas acciones JSON que la pantalla de Points.

**Retomar** (`MpAsistente.PasoParaRetomar`): se calcula del estado real (cuenta usable, Points vinculados, Points listos =
activos y en PDV, prueba correcta, PCs con un Point del titular) más `asistentepaso` = paso más alto alcanzado con
*Siguiente* / *Saltear* (no baja al volver atrás). Conectar, Points y Dejarlos listos son obligatorios: la barra y
`Avanzar` no dejan pasar de ellos (`PasoMaximo`). La prueba y el Point de cada PC se pueden saltear y no se vuelve a
ellos. "Antes de empezar" se omite si la cuenta ya está conectada. **Prueba correcta** = `mp_points.ultimapruebaresultado`
igual a uno de los textos `MpPointsService.PruebaCobrada` / `PruebaDevuelta` / `PruebaCancelada` (mismas constantes que
lo escriben; no hay columna propia).

**Se ofrece** arriba de *Lectores Point* solo si ningún titular de la empresa está conectado ni lo empezó
(`MpAsistente.OfrecerAlEntrar`); además, botón *Asistente paso a paso* arriba, *Asistente* por titular y en la pantalla de
Points.

## Piezas (etapa 5)

| Pieza | Archivo |
|---|---|
| Textos | `WebCore/Recursos/Ayuda/mercadopago.es.json` (embebido con `WithCulture="false"`, ver DECISIONS 2026-12-18), leído por `WebCore/Services/MercadoPago/MpAyudaTextos.cs` (`IMpAyudaTextos`) |
| Desplegable | `WebCore/Views/Shared/_MpAyuda.cshtml` (modelo `MpAyudaPanelVm`); imágenes en `WebCore/wwwroot/ayuda/media/MercadoPagoAsistente/paso-N.svg` |
| Pantallas | `WebCore/Controllers/MercadoPagoAyudaController.cs` (`Preguntas`, `Contactar`, `Enviar`), `Views/MercadoPagoAyuda/Preguntas.cshtml` y `Contactar.cshtml` |
| Soporte | `WebCore/Services/MercadoPago/MpSoporte.cs` (diagnóstico de lista blanca, número de caso, validación, armado del mail, `MpSoporteLimite`, `IMpSoporteMail` / `MpSoporteMailSmtp`) |
| Configuración | `MercadoPago:SoporteEmail` en `appSettings` (`WebCore/App.config.example`), leída por `MercadoPagoSettings.SoporteEmail` |
| Tests | `WebCore.Tests/MercadoPagoAyudaSoporteTests.cs` |

## Ayuda y soporte (etapa 5)

- **Desplegable "¿Necesitás ayuda?"** arriba de *Lectores Point*, *Lectores Point de un titular*, *Cobros con Mercado Pago* y cada paso del asistente (claves de contexto: `asistente-1` a `asistente-8`, `cobros-tarjeta`, `points`, `cobros`). Muestra "qué vamos a hacer", la ayuda, la imagen y las preguntas del contexto; `{titular}` en los textos se reemplaza por el nombre. Un contexto que no está en el JSON no dibuja nada. Todo el texto sale codificado (no se interpreta HTML).
- **Preguntas frecuentes** (`GET /MercadoPagoAyuda/Preguntas?desde=<contexto>`): cualquier usuario logueado; las del contexto de origen van primero y abiertas. `desde` solo se acepta si es una clave conocida (si no, "otra").
- **Contactar soporte** (`GET /MercadoPagoAyuda/Contactar`, `POST /MercadoPagoAyuda/Enviar`): solo admin, antiforgery. Valida el mensaje (10 a 2000 letras, sin caracteres de control), limita a 3 pedidos cada 10 min por empresa y manda un mail a `MercadoPago:SoporteEmail` (Reply-To = mail del usuario). Sin casilla válida o sin SMTP no manda nada y lo dice. Al enviar queda un número de caso `MP-AAAAMMDD-XXXXX` (sin tabla: vive en el mail, la pantalla y el log).
- **Diagnóstico = lista blanca** (`MpSoporteDiagnostico.Lineas()`): versión (fecha de compilación), empresa y usuario, pantalla, titular, estado de la cuenta, si es real o de prueba, si permite renovar, cuándo vence la conexión, fecha del último error, paso del asistente, Points (cargados / vinculados / listos / probados), PCs con Point, si el servidor está configurado y qué variables faltan (solo nombres), cobros de 7 días por estado. **Nunca** tokens, `ultimoerror`, nombre o número de la cuenta de MP ni ids de aparatos. Si la base falla al armarlo, se manda lo básico (pedir ayuda no queda trabado por lo mismo que se reporta).
- **Pruebas locales**: `IMpSoporteMail` se reemplaza en los tests (el SMTP del entorno local es real); sin `MercadoPago:SoporteEmail` en el `App.config` local no sale ningún mail.

## Pantalla "Cobros con Mercado Pago"

`/MercadoPagoCobros` (admin; menú *Finanzas → Cobros Mercado Pago* y botón *Ver cobros y conciliación* en *Lectores Point*): cobros por fecha, sucursal y
estado; diferencias de la conciliación (marcar revisada, conciliar un día); detalle con el historial completo
(`mp_cobros_eventos`: quién, cuándo, de qué estado a cuál) y *Consultar a Mercado Pago y registrar la venta* para un
cobro aprobado sin venta (pasa por `ProcesarAsync`, nunca duplica).

## Configuración (variables de entorno)

Primera configuración de WebCore leída del entorno (el resto sigue en `WebCore.dll.config`). Nombres:
`MERCADOPAGO_CLIENT_ID`, `MERCADOPAGO_CLIENT_SECRET`, `MERCADOPAGO_REDIRECT_URI` (`https://<sitio>/MercadoPago/Callback`,
igual a la registrada en la aplicación de MP), `MERCADOPAGO_WEBHOOK_SECRET` (etapa 3), `MERCADOPAGO_TOKEN_KEY` (32 bytes en
base64: `openssl rand -base64 32`). Opcionales para pruebas con un MP falso: `MERCADOPAGO_API_BASE_URL`,
`MERCADOPAGO_AUTH_BASE_URL`. Dónde viven y qué pasa si se pierde la clave:
[configuracion-de-entorno.md](../07-operacion-y-soporte/configuracion-de-entorno.md#mercado-pago-point-variables-de-entorno).
Sin las variables, la pantalla dice qué falta (solo nombres) y el job no hace nada.

## Dependencias

- `titulares_fiscales` / `Negocio.TitularFiscal` (titulares de la empresa), `Negocio.Usuario.ListarAdministradoresActivos`
  y `Utilidades.SmtpMailHelper` (aviso de vencida).
- `sucursal` (lista y dirección/coordenadas para precargar la sucursal de MP).
- `Negocio.Venta.agregarVentaConClave` / `posclaveunica` (venta idempotente), `Negocio.CierreCaja.validarCajaAbiertaVendedor`,
  dispositivos seguros (cookie `cs_dev`).
- Pantallas de manual: [MercadoPago.Index](../11-manual-de-uso/pantallas/MercadoPago.Index.md),
  [MercadoPagoCobros.Index](../11-manual-de-uso/pantallas/MercadoPagoCobros.Index.md),
  [MercadoPagoCobros.Detalle](../11-manual-de-uso/pantallas/MercadoPagoCobros.Detalle.md),
  [Ventas.POS](../11-manual-de-uso/pantallas/Ventas.POS.md),
  [MercadoPagoPoints.Index](../11-manual-de-uso/pantallas/MercadoPagoPoints.Index.md),
  [MercadoPagoPoints.Tienda](../11-manual-de-uso/pantallas/MercadoPagoPoints.Tienda.md),
  [MercadoPagoAyuda.Preguntas](../11-manual-de-uso/pantallas/MercadoPagoAyuda.Preguntas.md),
  [MercadoPagoAyuda.Contactar](../11-manual-de-uso/pantallas/MercadoPagoAyuda.Contactar.md).
