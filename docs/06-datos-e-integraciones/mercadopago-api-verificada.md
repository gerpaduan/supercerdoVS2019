# Mercado Pago Point: API verificada (Orders API)

Etapa 0 del plan de cobro con Point por titular de facturación (plan aprobado el 2026-12-15).
Este documento registra lo que se confirmó **en fuentes oficiales**, para que nadie programe la
integración de memoria (CLAUDE.md §0 y §2.7).

- **Fuentes**: Mercado Pago Developers (Argentina, es) y el SDK oficial de .NET
  (`github.com/mercadopago/sdk-dotnet`, licencia MIT). Leídas el 2026-12-15.
- **Marcas**: **CONFIRMADO** (fuente literal), **DERIVADO** (deducción propia a partir de fuentes
  confirmadas) o **PENDIENTE** (no hay fuente; se resuelve con la prueba indicada antes de la etapa
  que lo necesita).
- **Solo Orders API** (`/v1/orders`). La API vieja de Payment Intents
  (`/point/integration-api/...`) está en vía de discontinuación y no se usa
  (`/docs/mp-point-legacy/integration-configuration/integrate-with-pdv/introduction`).

Base de las URLs: `https://www.mercadopago.com.ar/developers/es`.

---

## Resumen: qué cambia en el plan

| # | Tema | Estado | Impacto en el plan |
|---|------|--------|--------------------|
| 1 | Firma `x-signature` | CONFIRMADO (SDK .NET), salvo la unidad de `ts` | Etapa 3 implementa la receta de abajo y un test con firma armada a mano |
| 2 | Sucursal y caja de MP | CONFIRMADO | **Son obligatorias.** La terminal se vincula a una caja **solo desde la app de MP** (no hay API). La etapa 2 y el asistente crean la sucursal y la caja por API y guían la vinculación física |
| 3 | Webhooks de vendedores conectados por OAuth | PENDIENTE | El respaldo por consulta periódica cubre el caso. Se verifica con tu cuenta real en la etapa 3 |
| 4 | Refresh token | CONFIRMADO: 6 meses y rota; `offline_access` obligatorio | Dónde se activa `offline_access` en la aplicación: PENDIENTE (lo vemos juntos en el panel de MP) |
| 5 | `GET /users/me` | PENDIENTE (sin página oficial) | Plan B: mostrar el `user_id` del OAuth. Se prueba con tu token real en la etapa 1 |
| 6 | QR en Orders API | CONFIRMADO lo principal | Etapa futura; requiere sucursal y caja con `external_id` |
| 7 | Conciliación | Parcial | No hay búsqueda de órdenes; se usa `/v1/payments/search`. Falta saber si un cobro manual en el Point trae la caja: se prueba con un cobro chico real |
| 8 | Órdenes, sucursales, cajas y terminales (referencia) | CONFIRMADO (2026-12-15, ver sección 8) | Etapa 2 implementada con estos campos; errores de crear orden a reconfirmar |

---

## 1. Firma del webhook (`x-signature`)

**Fuentes**: `/docs/mp-point/notifications` (sección "Validar origen") y
`sdk-dotnet/src/MercadoPago/Webhook/WebhookSignatureValidator.cs`. La página general de webhooks no
publica la receta manual completa: la receta literal sale del SDK oficial.

**Encabezado** (CONFIRMADO, doc): `x-signature: ts=1742505638683,v1=ced36ab6...5229b` y
`x-request-id: <uuid>`.

**Receta** (CONFIRMADO, SDK .NET):
1. Separar `x-signature` por `,`. En cada parte, separar en el primer `=`; clave en minúscula y
   recortada. `ts` es la marca de tiempo; `v1` es el hash. Las partes vacías se ignoran.
2. Armar el texto firmado ("manifest"), **en este orden y terminado en `;`**:
   `id:{data.id};request-id:{x-request-id};ts:{ts};`
   - `data.id` sale del **query string** (`?data.id=ORD...`), no del cuerpo.
   - Si `data.id` o `x-request-id` faltan o están vacíos, **se omite ese par entero**. `ts` va siempre.
   - Los valores se recortan pero **no se pasan a minúscula** (el SDK los usa tal cual llegan).
3. `HMAC-SHA256(clave = secreto del webhook de la aplicación en UTF-8, mensaje = manifest en UTF-8)`,
   salida en **hex minúscula**.
4. Comparar contra `v1` en **tiempo constante** (`CryptographicOperations.FixedTimeEquals`). Si el
   largo no coincide, es inválida.

**Ejemplo de la doc** (CONFIRMADO): `POST /test?data.id=ORD01JQ4S4KY8HWQ6NA5PXB65B3D3&type=order`,
`X-Request-Id: 2066ca19-c6f1-498a-be75-1923005edd06`,
`X-Signature: ts=1742505638683,v1=ced36ab6d33566bb1e16c125819b8d840d6b8ef136b0b9127c76064466f5229b`.
- Manifest (DERIVADO):
  `id:ORD01JQ4S4KY8HWQ6NA5PXB65B3D3;request-id:2066ca19-c6f1-498a-be75-1923005edd06;ts:1742505638683;`
- El secreto del ejemplo no está publicado, así que **el hash de la doc no se puede reproducir**. El
  test de la etapa 3 firma con un secreto propio y verifica que una firma alterada falle.

**Tolerancia de tiempo**:
- La doc no fija una. El SDK recomienda "una tolerancia corta, como cinco minutos".
- **PENDIENTE: unidad de `ts`.** El ejemplo de la doc trae 13 dígitos (milisegundos), pero el código del
  SDK lo trata como segundos. Hasta verlo con un aviso real: si tiene 13 dígitos se interpreta en ms,
  si tiene 10 en segundos, con tolerancia de 5 min. El evento crudo se guarda igual para poder auditarlo.

**Otros datos del aviso** (CONFIRMADO, `/docs/mp-point/notifications`):
- `type: "order"`.
- Acciones: `order.processed`, `order.canceled`, `order.refunded`, `order.action_required`,
  `order.failed`, `order.expired`.
- El cuerpo trae `user_id`, `live_mode`, `data.id` (id de la orden), `data.external_reference`,
  `data.status` y `data.transactions`. El campo `id` de primer nivel es el id **del aviso**, no de la orden.
- Hay que responder 200 o 201 en menos de **22 s**. Si no, reintenta cada 15 min.
- El secreto está en Tus integraciones > aplicación > Webhooks > Configurar notificaciones. No vence
  ("Restablecer" lo regenera).
- Los avisos de **QR Code no van firmados** (dato para la etapa futura de QR).

## 2. Sucursal y caja de Mercado Pago para el Point

**Fuente**: `/docs/mp-point/configure-terminal`, y las referencias de terminales, sucursales
(`/reference/in-person-payments/point/stores/create-store/post`) y cajas
(`/reference/in-person-payments/point/pos/create-pos/post`).

**Qué está CONFIRMADO**
- **Hacen falta una sucursal y una caja de MP antes de usar el Point integrado.** La doc pide
  "crear y configurar una sucursal y una caja". Sin ellas, `PATCH /terminals/v1/setup` devuelve
  `store_pos_not_found`.
- **Cada caja admite una sola terminal** (412 "Only one pos-store with PDV mode ON or SUSPENDED is
  allowed").
- **La terminal se vincula a la caja solo desde la app de Mercado Pago en el celular.** No hay
  endpoint para hacerlo. Pasos de la doc:
  1. Prender el Point; pide iniciar sesión.
  2. Escanear con la app de MP el QR que muestra el Point.
  3. Elegir la sucursal y la caja.
  4. Confirmar la dirección.
  5. Poner la clave de la terminal.
- **Crear la sucursal**: `POST https://api.mercadopago.com/users/{user_id}/stores`.
  - `name` es obligatorio.
  - `location` es obligatorio: `street_number`, `street_name`, `city_name`, `state_name`, `latitude`,
    `longitude`, `reference`. La doc pide una dirección exacta por motivos fiscales.
  - `external_id` es opcional (hasta 60 caracteres, único).
  - `business_hours`: **PENDIENTE**. La referencia de Point no lo marca obligatorio y la guía de QR sí.
    Se manda un horario por defecto editable para no fallar.
  - Devuelve `id`.
- **Crear la caja**: `POST https://api.mercadopago.com/v2/pos`.
  - El header `X-Idempotency-Key` es obligatorio.
  - `store_id` (o `external_store_id`).
  - `name` (hasta 45 caracteres).
  - `external_id` (hasta 40, único; obligatorio si después se usa QR).
- **Modo integrado**: `PATCH https://api.mercadopago.com/terminals/v1/setup`, con cuerpo
  `{"terminals":[{"id":"NEWLAND_N950__SERIAL","operating_mode":"PDV"}]}`.
  - Valores: `PDV`, `STANDALONE`, `SELF_SERVICE`.
  - Modelos admitidos según la referencia: NEWLAND_N950, INGENICO_MOVE2500 y PAX_A910.
  - La doc pide **reiniciar la terminal** después.
- **Listar terminales**: `GET https://api.mercadopago.com/terminals/v1/list`.
  - Filtros: `limit` (1 a 50), `offset`, `store_id`, `pos_id`.
  - Devuelve `id`, `pos_id`, `store_id`, `external_pos_id` y `operating_mode`.

**PENDIENTE**
- Qué devuelve `terminals/v1/list` para una terminal que todavía no está vinculada a una caja (si
  aparece con `pos_id` vacío o no aparece). Se ve con tu Point real en la etapa 2.
- Si tu modelo de Point Smart está en la lista de modelos admitidos para el modo PDV. Se ve con el
  `id` real de tu terminal.

**Impacto en el plan (etapa 2 y asistente)**
- Por cada sucursal de CarniSys que cobre con Points de un titular, se crea **una sucursal de MP en la
  cuenta de ese titular**, con la dirección cargada por el admin (no se adivina a partir del campo
  libre `Sucursal.Direccion`).
- Por cada Point se crea **una caja de MP**.
- El asistente agrega un paso guiado y no técnico: "Vinculá el aparato con la app de Mercado Pago".
  Muestra los 5 pasos de la doc, y después el sistema detecta solo la terminal vinculada
  (`terminals/v1/list?pos_id=`) y la pasa a modo integrado.
- `mp_points` guarda `storeidmp` y `posidmp`. Ya estaba previsto.

## 3. Avisos de vendedores conectados por OAuth

- **PENDIENTE**: la doc no dice si los avisos `order` de los vendedores que autorizaron la aplicación
  llegan a la URL de la aplicación. Tampoco hay guía de validación específica para ese caso.
- CONFIRMADO: el cuerpo trae `user_id` (el vendedor). La doc sugiere agregar `?client=<nombre>` a la URL
  para distinguir vendedores. La página general escribe `?cliente=` y la de Point `?client=`: no
  coinciden.
- **Decisión**: el titular se identifica por `external_reference` (`cs-{idempresa}-{idcobro}`) y se
  verifica contra `mporderid` y `user_id` = `mp_cuentas.mpuserid`. No se depende de `?client=`.
- **Cómo se cierra**: en la etapa 3, con tu cuenta conectada, una orden real. Si el aviso no llega, la
  venta se crea igual por la consulta periódica, que es el respaldo ya previsto.

## 4. OAuth: refresh token y `offline_access`

**CONFIRMADO** (`/docs/security/oauth`, `/oauth/creation`, `/oauth/renewal`, `/reference/oauth/_oauth_token/post`):
- **Autorización**:
  `https://auth.mercadopago.com/authorization?client_id=…&response_type=code&platform_id=mp&state=…&redirect_uri=…`
  - Con PKCE se suman `code_challenge` y `code_challenge_method=S256`. MP anunció que serán obligatorios.
  - El código de autorización dura **10 minutos** y es de un solo uso.
- **Canje del código**: `POST https://api.mercadopago.com/oauth/token`, con `client_id`, `client_secret`,
  `grant_type=authorization_code`, `code`, `redirect_uri` y `code_verifier`.
  - Devuelve `access_token`, `refresh_token`, `expires_in` (15552000), `user_id`, `scope` y `live_mode`.
  - `test_token=true` es solo para sandbox.
- **Duración**: el access token dura **180 días**; el refresh token, **6 meses**.
- **Renovación**: mismo endpoint, con `grant_type=refresh_token`.
  - **Cada renovación devuelve un refresh token nuevo**, y hay que guardarlo.
  - La doc de introducción dice que el refresh "puede ser reutilizado" y la referencia dice que es de
    un solo uso. **Se trata como de un solo uso**: guardar el nuevo en la misma transacción, con la
    fila bloqueada (ya está en el plan).
- **Requisito**: la renovación solo funciona si la respuesta trae `scope` con `offline_access` y el
  vendedor lo autorizó.
- **Errores**:
  - 400 `invalid_grant`: código o refresh inválido, vencido o revocado. La cuenta pasa a "vencida".
  - `invalid_client`, `unauthorized_client`.
  - 429 `local_rate_limited`: se reintenta, sin marcar la cuenta vencida.
  - En la API de Point, 401 `unauthorized` = token inválido o vencido.

**PENDIENTE**
- **Dónde se activa `offline_access`** en la aplicación de MP, y si hace falta agregar `scope` a la URL
  de autorización. Se ve juntos en el panel de la aplicación antes de la etapa 1.
- **Cómo se cierra**: después del primer `Conectar`, el sistema guarda el `scope` devuelto. Si no
  incluye `offline_access`, la pantalla avisa que la renovación automática no va a funcionar.

## 5. Nombre de la cuenta (`GET /users/me`)

- **PENDIENTE**: no hay página oficial que lo documente; la URL supuesta de la referencia da 404.
- **Plan B**:
  - Mostrar "Cuenta de Mercado Pago n.º {user_id}", que viene confirmado en el OAuth.
  - Además, en la etapa 1 se prueba `GET https://api.mercadopago.com/users/me` con el token real de tu
    cuenta (solo lectura). Si devuelve `nickname`, `first_name` o `email`, se usa para mostrar el nombre.
  - Si falla, queda el plan B, sin error para el usuario.

## 6. QR en Orders API (etapa futura)

**CONFIRMADO** (`/reference/in-person-payments/point/orders/create-order/post`,
`/docs/qr-code/overview`, `/reference/in-person-payments/qr-code/orders/create-order/post`):
- **En el Point**: con `config.payment_method.default_type: "qr"`, "la terminal aceptará
  exclusivamente pagos con código QR". Solo funciona en modo PDV. Esto ya entra en la v1 (botón QR del
  POS).
- **QR propio por venta** (sin Point): `POST /v1/orders` con `type: "qr"`.
  - Campos: `total_amount`, `external_reference` (único), `transactions.payments[0].amount` y
    `config.qr.external_pos_id`, obligatorio (= `external_id` de la caja de MP).
  - Con `config.qr.mode: "dynamic"`, la respuesta trae `type_response.qr_data`, y el sistema dibuja el QR.
  - Vence a los 15 min por defecto.
  - Requiere sucursal y caja creadas antes. Si no, devuelve 404 `pos_not_found`.
- **Avisos**: mismo tema `order` (`processed`, `canceled`, `refunded`, `expired`), **sin firma**.
  `GET /v1/orders/{id}` solo funciona para órdenes de los últimos 3 meses.
- **PENDIENTE para esa etapa**:
  - Si `items` es obligatorio: la referencia lo marca así y la guía no.
  - Qué muestra el Point con `default_type: qr`.

## 7. Conciliación diaria

**CONFIRMADO**
- **No hay búsqueda de órdenes** de Point ni de QR. Solo existen crear, obtener por id, cancelar,
  reembolsar y simular.
- **Búsqueda de pagos** (`/reference/payments/_payments_search/get`):
  `GET https://api.mercadopago.com/v1/payments/search`.
  - Filtros: `sort` (obligatorio: `date_approved`, `date_created`…), `criteria`, `range`
    (`date_approved`…), `begin_date` y `end_date` (ISO 8601), `external_reference`, `store_id` y `pos_id`.
  - Paginado con `limit` y `offset`. El rango tiene que ser menor a 365 días.
  - `status` **no figura como filtro**: se filtra del lado del sistema.
- **Pago** (`/reference/payments/_payments_id/get`): `id`, `status`, `status_detail`, `date_approved`,
  `transaction_amount`, `external_reference`, `payment_method_id`, `installments`,
  `authorization_code` (6 dígitos) y `operation_type` (`pos_payment` = "procesado a través de un
  terminal de Punto de Venta").
- **Reportes** como alternativa (`/docs/mp-point/resources/reports/account-money/report-fields`):
  traen `POS_ID`, `STORE_ID`, `EXTERNAL_REFERENCE`, `LAST_FOUR_DIGITS`, `AUTHORIZATION_CODE`,
  `TRANSACTION_AMOUNT` y `POI_ID` ("número de serie del lector"). Se generan de forma asíncrona:
  crear, consultar y descargar.

**PENDIENTE**
- Si un **cobro tipeado a mano** en el Point aparece en `/v1/payments/search` y con qué identificador
  de caja o terminal. El objeto del pago no documenta `pos_id` ni `point_of_interaction`, aunque la
  búsqueda filtra por `pos_id`.
- Si `card.last_four_digits` viene en el pago (la referencia solo muestra `card: {}`).
- **Cómo se cierra**: con tu OK, un cobro manual chico en tu Point (lo hacés vos) y un `GET` de solo
  lectura a `payments/search` con tu token.

**Diseño que resulta**
- La conciliación de cada titular consulta `payments/search` con `range=date_approved` sobre el día
  anterior.
  - Los pagos integrados se cruzan por `external_reference` (`cs-…`).
  - Los manuales se cruzan por `pos_id` (si viene), monto y ±15 min, o por `authorization_code` cuando
    el cajero cargó el número de operación.
- Si `pos_id` no viene en los manuales, se usa el reporte de "Todas las transacciones" (`POI_ID` /
  `POS_ID`). Esa alternativa se decide recién cuando se vea el dato real.

**Implementado en la etapa 3 (2026-12-15)**: `MercadoPagoPointApi.BuscarPagosAprobadosAsync` (`sort=date_approved`,
`criteria=asc`, `range=date_approved`, fechas ISO 8601 con offset, `limit=100` + `offset`, hasta 50 páginas;
`status = approved` se filtra en CarniSys). Los manuales se cruzan por `authorization_code`/id o monto ±15 min, **sin**
`pos_id` (no está documentado en el pago); los pagos sin cobro se limitan a `operation_type = pos_payment` o
referencia `cs-`. **PENDIENTE**: el envoltorio de la respuesta se lee como `results` + `paging.total` (formato de las
búsquedas de MP, no visto en la referencia de esta búsqueda); se confirma con el primer `GET` real.

## 8. Referencia de Orders, sucursales, cajas y terminales (leída el 2026-12-15)

**Fuentes** (todas bajo `/reference/in-person-payments/point/`): `orders/create-order/post`, `orders/get-order/get`,
`orders/cancel-order/post`, `orders/refund-order/post`, `orders/simulate-order/post`, `stores/create-store/post`,
`pos/create-pos/post`, `terminals/get-terminals/get`, `terminals/update-operation-mode/patch`. Host
`https://api.mercadopago.com`, `Authorization: Bearer` en todas.

**Crear orden** — `POST /v1/orders` (201). CONFIRMADO:
- `X-Idempotency-Key` obligatorio (reusarla devuelve el recurso anterior; con otro cuerpo dentro de 24 h:
  409 `idempotency_key_already_used`).
- `type: "point"`; `external_reference` obligatorio, hasta 64, solo letras, dígitos, `-` y `_`, único, sin datos
  personales; `expiration_time` ISO 8601 de `PT30S` a `PT3H` (por defecto 15 min en PDV).
- `transactions.payments[0].amount` es **texto** (dos decimales o ninguno); una sola transacción por orden Point.
- `config.point.terminal_id` (`TIPO__SERIE`), `config.point.print_on_terminal` (`seller_ticket` por defecto, o
  `no_ticket`); `config.payment_method.default_type` `debit_card` | `credit_card` | `qr`; `description` hasta 150.
- La respuesta trae `id` (`ORD...`), `status: created`. **A reconfirmar en la página** (la lectura tomó estos datos de
  un resumen, no del texto literal): la lista de errores, incluidos 409 `already_queued_order_for_terminal`,
  400 `minimum_amount_not_met`, 403 `forbidden_checking_terminal_owner`, 404 `pos_not_found`.

**Consultar orden** — `GET /v1/orders/{id}` (solo órdenes de los últimos 3 meses). Estados de la orden: `created`,
`at_terminal`, `canceled`, `processed`, `failed`, `refunded`, `action_required` (solo PDV); `expired` aparece en la
simulación. El pago está en `transactions.payments[0]`: `id`, `status`, `status_detail` (`accredited`,
`canceled_by_api`, `canceled_on_terminal`, `cancellation_requested`, rechazos...), `paid_amount` (texto),
`payment_method.id` (marca) e `installments`, `card.last_digits`. El ejemplo de la página es incoherente (orden
`refunded` con pago `created`): no tomarlo como regla.

**Cancelar** — `POST /v1/orders/{id}/cancel`, `X-Idempotency-Key` obligatorio, sin cuerpo. Solo `created` (200, queda
`canceled`) o `at_terminal` con el header `x-allow-cancelable-status: at_terminal` (202: pendiente hasta que el aparato
la confirma; el pago queda `cancellation_requested`). Sin el header, o con un aparato que no lo admite: 409
`cannot_cancel_order`.

**Devolver** — `POST /v1/orders/{id}/refund`, `X-Idempotency-Key` obligatorio. **Cuerpo vacío = devolución total**;
parcial con `transactions[{id, amount}]`. Solo órdenes `processed`, hasta 90 días.

**Simular** (solo credenciales de prueba) — `POST /v1/orders/{id}/events` con `status` (`processed`, `canceled`,
`expired`, `failed`, `refunded`, `action_required`), 204. No interactúa con el aparato.

**Sucursal** — `POST /users/{user_id}/stores`: `name` y `location` (`street_number`, `street_name`, `city_name`,
`state_name`, `latitude` y `longitude` **numéricos**, `reference`) obligatorios; `external_id` hasta 60, alfanumérico,
único; `business_hours` por día (`monday`...) con hasta 4 franjas `{open, close}` "HH:MM". Sin header de idempotencia.
El `id` de la respuesta figura como texto en el esquema y como número en el ejemplo (se aceptan los dos). Errores 400
`INVALID_*` / `VALIDATION_ERROR` (incluye "The business_hours field can't be null").

**Caja** — `POST /v2/pos` (201): `X-Idempotency-Key` obligatorio (1 a 64); `store_id` (texto, solo dígitos) o
`external_store_id`; `name` hasta 45 (alfanumérico, espacios internos, `-`, `_`); `external_id` hasta 40, **solo
alfanumérico**, único. Respuesta: `id` numérico. Errores: 404 `store_not_found`, 409 `pos_already_exists`.

**Actualizar caja** (leída el 2026-12-16, `/reference/pos/_pos_id/put`, el método es **PATCH**): `PATCH /v2/pos/{pos_id}`,
todos los campos opcionales; `store_id` es la sucursal a la que pertenecerá la caja tras la actualización. Errores 404
`store_not_found` y `pos_not_found`. **No dice** si la terminal vinculada sigue a la caja, ni hay endpoint para
vincular o desvincular terminales (la guía de configuración solo describe vincular desde la app; "solo es posible asociar
una terminal por caja"). CarniSys lo usa en *Cambiarlo también en Mercado Pago* y verifica después con `terminals/v1/list`.

**Terminales** — `GET /terminals/v1/list` (`limit` 1-50, `offset`, `store_id`, `pos_id`): respuesta
`data.terminals[]` (`id`, `pos_id` numérico, `store_id` texto, `external_pos_id`, `operating_mode` `PDV` |
`STANDALONE` | `SELF_SERVICE` | `UNDEFINED`) y `paging.total`. `PATCH /terminals/v1/setup` con
`{"terminals":[{"id","operating_mode"}]}`: errores 403 `terminal_not_allowed_action` (la página dice que solo
PAX_A910 y NEWLAND_N950; la introducción suma INGENICO_MOVE2500), 403 `store_pos_not_found`, 412 una sola terminal PDV
por caja.

**PENDIENTE** (sin fuente): la forma exacta del cuerpo de error de estas APIs. El cliente busca `errors[0].code`, `code`
o `error`, y si no hay ninguno decide por el código HTTP.

---

## Pendientes que bloquean y cuándo se cierran

| Pendiente | Bloquea | Cómo se cierra |
|-----------|---------|----------------|
| Dónde se activa `offline_access` | Etapa 1 (renovación) | Juntos en el panel de la aplicación de MP |
| `GET /users/me` | Nada (hay plan B) | Prueba con tu token en la etapa 1 |
| `terminals/list` sin vincular y modelo admitido | Etapa 2 | Tu Point real |
| `business_hours` obligatorio | Etapa 2 | Primera creación de sucursal; se manda por defecto |
| Unidad de `ts` en la firma | Etapa 3 (tolerancia) | Primer aviso real; mientras tanto, ms o s según los dígitos |
| Avisos de vendedores por OAuth | Nada (hay respaldo) | Orden real en la etapa 3 |
| Cobro manual en `payments/search` | Conciliación de manuales (etapa 3) | Cobro manual chico real + consulta de solo lectura |
| Envoltorio `results`/`paging` de `payments/search` | Conciliación (etapa 3) | Primer `GET` real de solo lectura con tu token |
| Si el aparato sigue a la caja al cambiarla de sucursal (`PATCH /v2/pos`) | *Cambiarlo también en Mercado Pago* (avisa si no) | Mover tu Point real y mirar `terminals/v1/list` |
