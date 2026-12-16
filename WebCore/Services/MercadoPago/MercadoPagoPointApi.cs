// Cliente HTTP de la API de Point de Mercado Pago (Orders API, terminales, sucursales y cajas), con el access token del
// titular. Etapa 2 de Mercado Pago Point por titular (2026-12-15). Endpoints, campos y codigos de error verificados en
// docs/06-datos-e-integraciones/mercadopago-api-verificada.md (seccion 8, referencia oficial leida el 2026-12-15).
//
// NUNCA loguea tokens ni cuerpos: solo operacion, codigo HTTP y el codigo de error corto de Mercado Pago.
// Montos SIEMPRE con InvariantCulture ("1.00"): el contenedor corre en es-AR y la API los quiere como texto con punto.

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WebCore.Services.MercadoPago
{
    // Resultado de una llamada: el valor o la clase de falla, para que la pantalla diga algo util.
    public enum MpApiFallo
    {
        Ninguno,
        TokenInvalido,      // 401: la conexion del titular ya no sirve (hay que reconectar)
        Rechazado,          // 4xx con codigo de negocio (ver Codigo): el pedido no se puede hacer asi
        Transitorio         // red, timeout, 429, 5xx: reintentar mas tarde
    }

    public sealed class MpApiResultado<T>
    {
        public MpApiFallo Fallo { get; init; }
        public bool Ok => Fallo == MpApiFallo.Ninguno;
        public int? StatusHttp { get; init; }
        public string? Codigo { get; init; }
        public T? Valor { get; init; }

        public static MpApiResultado<T> Exito(T valor, int status) => new() { Fallo = MpApiFallo.Ninguno, Valor = valor, StatusHttp = status };
        public static MpApiResultado<T> Error(MpApiFallo fallo, int? status, string? codigo) => new() { Fallo = fallo, StatusHttp = status, Codigo = codigo };
    }

    // Terminal tal como la lista terminals/v1/list (data.terminals[]).
    public sealed class MpTerminal
    {
        public string Id { get; init; } = "";               // TIPO__SERIAL
        public string? PosId { get; init; }
        public string? StoreId { get; init; }
        public string? ExternalPosId { get; init; }
        public string? OperatingMode { get; init; }          // PDV | STANDALONE | SELF_SERVICE | UNDEFINED
    }

    public sealed class MpCajaCreada
    {
        public string Id { get; init; } = "";
        public string? ExternalId { get; init; }
    }

    // Direccion de la sucursal de Mercado Pago (location de POST /users/{id}/stores).
    public sealed class MpTiendaPedido
    {
        public string Nombre { get; init; } = "";
        public string ExternalId { get; init; } = "";
        public string Calle { get; init; } = "";
        public string Numero { get; init; } = "";
        public string Ciudad { get; init; } = "";
        public string Provincia { get; init; } = "";
        public decimal Latitud { get; init; }
        public decimal Longitud { get; init; }
        public string? Referencia { get; init; }
    }

    public sealed class MpOrdenPointPedido
    {
        public string ExternalReference { get; init; } = "";
        public decimal Monto { get; init; }
        public string TerminalId { get; init; } = "";
        public string Descripcion { get; init; } = "";
        public TimeSpan Vencimiento { get; init; }
        // debit_card | credit_card | qr; null = el Point deja elegir.
        public string? TipoMedio { get; init; }
        public bool ImprimirTicket { get; init; }
    }

    // Lo que interesa de una orden (GET/POST /v1/orders...). Los datos del pago salen de transactions.payments[0].
    public sealed class MpOrden
    {
        public string Id { get; init; } = "";
        public string? Status { get; init; }
        public string? StatusDetail { get; init; }
        public string? ExternalReference { get; init; }
        public string? PaymentId { get; init; }
        public string? PaymentStatus { get; init; }
        public string? PaymentStatusDetail { get; init; }
        public decimal? MontoPagado { get; init; }
        public string? Marca { get; init; }
        public string? Ultimos4 { get; init; }
        public int? Cuotas { get; init; }
    }

    public interface IMercadoPagoPointApi
    {
        Task<MpApiResultado<List<MpTerminal>>> ListarTerminalesAsync(string accessToken, string? posId, CancellationToken ct);
        Task<MpApiResultado<string>> CrearTiendaAsync(string accessToken, string mpUserId, MpTiendaPedido pedido, CancellationToken ct);
        Task<MpApiResultado<MpCajaCreada>> CrearCajaAsync(string accessToken, string storeId, string nombre, string externalId, string idempotencyKey, CancellationToken ct);
        // Pasa la caja a otra sucursal de Mercado Pago (PATCH /v2/pos/{pos_id} con store_id).
        Task<MpApiResultado<bool>> MoverCajaAsync(string accessToken, string posId, string storeId, CancellationToken ct);
        Task<MpApiResultado<bool>> ActivarModoPdvAsync(string accessToken, string terminalId, CancellationToken ct);
        Task<MpApiResultado<MpOrden>> CrearOrdenAsync(string accessToken, MpOrdenPointPedido pedido, Guid idempotencyKey, CancellationToken ct);
        Task<MpApiResultado<MpOrden>> ObtenerOrdenAsync(string accessToken, string orderId, CancellationToken ct);
        // enPoint = la orden ya esta en el aparato (at_terminal): exige el header x-allow-cancelable-status y la
        // cancelacion queda pendiente (202) hasta que el Point la confirma.
        Task<MpApiResultado<MpOrden>> CancelarOrdenAsync(string accessToken, string orderId, bool enPoint, Guid idempotencyKey, CancellationToken ct);
        // Devolucion TOTAL (cuerpo vacio). Solo ordenes processed.
        Task<MpApiResultado<MpOrden>> DevolverOrdenAsync(string accessToken, string orderId, Guid idempotencyKey, CancellationToken ct);
        // Pagos aprobados de la cuenta entre desde y hasta (conciliacion diaria; GET /v1/payments/search con
        // range=date_approved, todas las paginas). El estado se filtra aca: la API no lo admite como filtro.
        Task<MpApiResultado<List<MpPago>>> BuscarPagosAprobadosAsync(string accessToken, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct);
    }

    // Pago de Mercado Pago (lo que usa la conciliacion). Campos de la referencia de /v1/payments/{id}.
    public sealed class MpPago
    {
        public string Id { get; set; } = "";
        public string? Status { get; set; }
        public DateTime? AprobadoUtc { get; set; }
        public decimal? Monto { get; set; }
        public string? ExternalReference { get; set; }
        public string? CodigoAutorizacion { get; set; }
        // "pos_payment" = cobrado en una terminal de punto de venta.
        public string? TipoOperacion { get; set; }
    }

    public sealed class MercadoPagoPointApi : IMercadoPagoPointApi
    {
        // Tope de la API para terminals/v1/list (1 a 50) y de paginas a recorrer (una cuenta normal tiene pocos Points).
        public const int TerminalesPorPagina = 50;
        private const int MaxPaginasTerminales = 20;
        // Horario por defecto de la sucursal de Mercado Pago: la referencia de Point no dice si business_hours es
        // obligatorio (PENDIENTE en la doc verificada); se manda uno amplio para no fallar. Se edita en la app de MP.
        private const string HoraApertura = "07:00";
        private const string HoraCierre = "22:00";
        private static readonly string[] DiasSemana = { "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday" };

        private readonly IHttpClientFactory _http;
        private readonly ILogger<MercadoPagoPointApi> _log;

        public MercadoPagoPointApi(IHttpClientFactory http, ILogger<MercadoPagoPointApi> log)
        {
            _http = http;
            _log = log;
        }

        private static string Api => Helpers.MercadoPagoSettings.ApiBaseUrl;

        // ------------------------------------------------------------------ terminales

        public async Task<MpApiResultado<List<MpTerminal>>> ListarTerminalesAsync(string accessToken, string? posId, CancellationToken ct)
        {
            var todas = new List<MpTerminal>();
            for (int pagina = 0; pagina < MaxPaginasTerminales; pagina++)
            {
                string url = Api + "/terminals/v1/list?limit=" + TerminalesPorPagina + "&offset=" + (pagina * TerminalesPorPagina)
                             + (string.IsNullOrEmpty(posId) ? "" : "&pos_id=" + Uri.EscapeDataString(posId));
                var r = await EnviarAsync(HttpMethod.Get, url, accessToken, null, null, "terminales", ct);
                if (r.Fallo != MpApiFallo.Ninguno) return MpApiResultado<List<MpTerminal>>.Error(r.Fallo, r.Status, r.Codigo);

                var (terminales, total) = LeerTerminales(r.Cuerpo!);
                todas.AddRange(terminales);
                if (terminales.Count < TerminalesPorPagina || todas.Count >= total) break;
            }
            return MpApiResultado<List<MpTerminal>>.Exito(todas, 200);
        }

        // Respuesta: {"data":{"terminals":[{id,pos_id,store_id,external_pos_id,operating_mode}]},"paging":{total,...}}.
        public static (List<MpTerminal> Terminales, int Total) LeerTerminales(JsonNode raiz)
        {
            var lista = new List<MpTerminal>();
            if (raiz["data"]?["terminals"] is JsonArray arr)
            {
                foreach (var t in arr)
                {
                    string? id = Texto(t?["id"]);
                    if (string.IsNullOrEmpty(id)) continue;
                    lista.Add(new MpTerminal
                    {
                        Id = id,
                        PosId = Texto(t?["pos_id"]),
                        StoreId = Texto(t?["store_id"]),
                        ExternalPosId = Texto(t?["external_pos_id"]),
                        OperatingMode = Texto(t?["operating_mode"])
                    });
                }
            }
            int total = raiz["paging"]?["total"] is JsonValue v && v.TryGetValue<int>(out int n) ? n : lista.Count;
            return (lista, total);
        }

        public async Task<MpApiResultado<bool>> ActivarModoPdvAsync(string accessToken, string terminalId, CancellationToken ct)
        {
            var cuerpo = new JsonObject
            {
                ["terminals"] = new JsonArray(new JsonObject { ["id"] = terminalId, ["operating_mode"] = Entidades.MpPoint.ModoPdv })
            };
            var r = await EnviarAsync(HttpMethod.Patch, Api + "/terminals/v1/setup", accessToken, cuerpo, null, "modo_pdv", ct);
            return r.Fallo == MpApiFallo.Ninguno
                ? MpApiResultado<bool>.Exito(true, r.Status ?? 200)
                : MpApiResultado<bool>.Error(r.Fallo, r.Status, r.Codigo);
        }

        // ------------------------------------------------------------------ sucursal y caja de Mercado Pago

        public async Task<MpApiResultado<string>> CrearTiendaAsync(string accessToken, string mpUserId, MpTiendaPedido pedido, CancellationToken ct)
        {
            var horario = new JsonObject();
            foreach (var dia in DiasSemana)
                horario[dia] = new JsonArray(new JsonObject { ["open"] = HoraApertura, ["close"] = HoraCierre });

            var cuerpo = new JsonObject
            {
                ["name"] = pedido.Nombre,
                ["external_id"] = pedido.ExternalId,
                ["business_hours"] = horario,
                ["location"] = new JsonObject
                {
                    ["street_number"] = pedido.Numero,
                    ["street_name"] = pedido.Calle,
                    ["city_name"] = pedido.Ciudad,
                    ["state_name"] = pedido.Provincia,
                    // numeros JSON (la referencia los define como number)
                    ["latitude"] = JsonValue.Create(pedido.Latitud),
                    ["longitude"] = JsonValue.Create(pedido.Longitud),
                    ["reference"] = pedido.Referencia ?? ""
                }
            };
            var r = await EnviarAsync(HttpMethod.Post, Api + "/users/" + Uri.EscapeDataString(mpUserId) + "/stores",
                                      accessToken, cuerpo, null, "crear_sucursal", ct);
            if (r.Fallo != MpApiFallo.Ninguno) return MpApiResultado<string>.Error(r.Fallo, r.Status, r.Codigo);

            // El id viene como numero en el ejemplo y como texto en el esquema: se aceptan los dos.
            string? id = Texto(r.Cuerpo!["id"]);
            return string.IsNullOrEmpty(id)
                ? MpApiResultado<string>.Error(MpApiFallo.Transitorio, r.Status, "respuesta_sin_id")
                : MpApiResultado<string>.Exito(id, r.Status ?? 200);
        }

        public async Task<MpApiResultado<MpCajaCreada>> CrearCajaAsync(string accessToken, string storeId, string nombre, string externalId,
                                                                      string idempotencyKey, CancellationToken ct)
        {
            var cuerpo = new JsonObject
            {
                ["name"] = nombre,
                ["store_id"] = storeId,
                ["external_id"] = externalId
            };
            var r = await EnviarAsync(HttpMethod.Post, Api + "/v2/pos", accessToken, cuerpo, idempotencyKey, "crear_caja", ct);
            if (r.Fallo != MpApiFallo.Ninguno) return MpApiResultado<MpCajaCreada>.Error(r.Fallo, r.Status, r.Codigo);

            string? id = Texto(r.Cuerpo!["id"]);
            return string.IsNullOrEmpty(id)
                ? MpApiResultado<MpCajaCreada>.Error(MpApiFallo.Transitorio, r.Status, "respuesta_sin_id")
                : MpApiResultado<MpCajaCreada>.Exito(new MpCajaCreada { Id = id, ExternalId = Texto(r.Cuerpo!["external_id"]) }, r.Status ?? 201);
        }

        // Referencia "Actualizar caja" (/reference/pos/_pos_id/put, metodo PATCH): store_id es "la sucursal a la que
        // pertenecera el punto de venta tras la actualizacion". La doc NO dice si la terminal vinculada sigue a la caja:
        // quien llama lo verifica despues con terminals/v1/list (PENDIENTE confirmar con un Point real).
        public async Task<MpApiResultado<bool>> MoverCajaAsync(string accessToken, string posId, string storeId, CancellationToken ct)
        {
            var cuerpo = new JsonObject { ["store_id"] = storeId };
            var r = await EnviarAsync(HttpMethod.Patch, Api + "/v2/pos/" + Uri.EscapeDataString(posId), accessToken, cuerpo, null, "mover_caja", ct);
            return r.Fallo == MpApiFallo.Ninguno
                ? MpApiResultado<bool>.Exito(true, r.Status ?? 200)
                : MpApiResultado<bool>.Error(r.Fallo, r.Status, r.Codigo);
        }

        // ------------------------------------------------------------------ ordenes

        public async Task<MpApiResultado<MpOrden>> CrearOrdenAsync(string accessToken, MpOrdenPointPedido pedido, Guid idempotencyKey, CancellationToken ct)
        {
            var r = await EnviarAsync(HttpMethod.Post, Api + "/v1/orders", accessToken, ArmarCuerpoOrden(pedido),
                                      idempotencyKey.ToString(), "crear_orden", ct);
            return ResultadoOrden(r);
        }

        // Cuerpo de POST /v1/orders para Point (pura, con tests).
        public static JsonObject ArmarCuerpoOrden(MpOrdenPointPedido pedido)
        {
            var config = new JsonObject
            {
                ["point"] = new JsonObject
                {
                    ["terminal_id"] = pedido.TerminalId,
                    ["print_on_terminal"] = pedido.ImprimirTicket ? "seller_ticket" : "no_ticket"
                }
            };
            if (!string.IsNullOrEmpty(pedido.TipoMedio))
                config["payment_method"] = new JsonObject { ["default_type"] = pedido.TipoMedio };

            return new JsonObject
            {
                ["type"] = "point",
                ["external_reference"] = pedido.ExternalReference,
                ["expiration_time"] = DuracionIso(pedido.Vencimiento),
                ["description"] = pedido.Descripcion,
                ["transactions"] = new JsonObject
                {
                    ["payments"] = new JsonArray(new JsonObject { ["amount"] = Monto(pedido.Monto) })
                },
                ["config"] = config
            };
        }

        // "1.00": dos decimales, punto, sin separador de miles (la API pide texto).
        public static string Monto(decimal monto) => decimal.Round(monto, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

        // Duracion ISO 8601 en segundos enteros ("PT120S"). La API admite de PT30S a PT3H.
        public static string DuracionIso(TimeSpan duracion) => "PT" + (int)Math.Round(duracion.TotalSeconds) + "S";

        public async Task<MpApiResultado<MpOrden>> ObtenerOrdenAsync(string accessToken, string orderId, CancellationToken ct)
        {
            var r = await EnviarAsync(HttpMethod.Get, Api + "/v1/orders/" + Uri.EscapeDataString(orderId), accessToken, null, null, "consultar_orden", ct);
            return ResultadoOrden(r);
        }

        public async Task<MpApiResultado<MpOrden>> CancelarOrdenAsync(string accessToken, string orderId, bool enPoint, Guid idempotencyKey, CancellationToken ct)
        {
            var extra = enPoint ? new Dictionary<string, string> { ["x-allow-cancelable-status"] = "at_terminal" } : null;
            var r = await EnviarAsync(HttpMethod.Post, Api + "/v1/orders/" + Uri.EscapeDataString(orderId) + "/cancel", accessToken,
                                      null, idempotencyKey.ToString(), "cancelar_orden", ct, extra);
            return ResultadoOrden(r);
        }

        public async Task<MpApiResultado<MpOrden>> DevolverOrdenAsync(string accessToken, string orderId, Guid idempotencyKey, CancellationToken ct)
        {
            // Devolucion total: la referencia pide el cuerpo vacio.
            var r = await EnviarAsync(HttpMethod.Post, Api + "/v1/orders/" + Uri.EscapeDataString(orderId) + "/refund", accessToken,
                                      null, idempotencyKey.ToString(), "devolver_orden", ct);
            return ResultadoOrden(r);
        }

        private static MpApiResultado<MpOrden> ResultadoOrden(Respuesta r)
        {
            if (r.Fallo != MpApiFallo.Ninguno) return MpApiResultado<MpOrden>.Error(r.Fallo, r.Status, r.Codigo);
            var orden = LeerOrden(r.Cuerpo!);
            return orden == null
                ? MpApiResultado<MpOrden>.Error(MpApiFallo.Transitorio, r.Status, "respuesta_sin_id")
                : MpApiResultado<MpOrden>.Exito(orden, r.Status ?? 200);
        }

        // Orden de la API -> MpOrden (pura, con tests). Los datos del pago salen del primer pago (Point admite uno solo).
        public static MpOrden? LeerOrden(JsonNode raiz)
        {
            string? id = Texto(raiz["id"]);
            if (string.IsNullOrEmpty(id)) return null;
            var pago = raiz["transactions"]?["payments"] is JsonArray pagos && pagos.Count > 0 ? pagos[0] : null;
            return new MpOrden
            {
                Id = id,
                Status = Texto(raiz["status"]),
                StatusDetail = Texto(raiz["status_detail"]),
                ExternalReference = Texto(raiz["external_reference"]),
                PaymentId = Texto(pago?["id"]),
                PaymentStatus = Texto(pago?["status"]),
                PaymentStatusDetail = Texto(pago?["status_detail"]),
                MontoPagado = Decimal(pago?["paid_amount"]),
                Marca = Texto(pago?["payment_method"]?["id"]),
                Ultimos4 = Texto(pago?["card"]?["last_digits"]),
                Cuotas = pago?["payment_method"]?["installments"] is JsonValue c && c.TryGetValue<int>(out int n) ? n : null
            };
        }

        // ------------------------------------------------------------------ pagos (conciliacion)

        // Tope de la API para payments/search y de paginas por dia (un comercio chico tiene pocos cientos de pagos).
        public const int PagosPorPagina = 100;
        private const int MaxPaginasPagos = 50;

        public async Task<MpApiResultado<List<MpPago>>> BuscarPagosAprobadosAsync(string accessToken, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct)
        {
            var lista = new List<MpPago>();
            for (int pagina = 0; pagina < MaxPaginasPagos; pagina++)
            {
                string url = Api + "/v1/payments/search?sort=date_approved&criteria=asc&range=date_approved"
                             + "&begin_date=" + Uri.EscapeDataString(desde.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
                             + "&end_date=" + Uri.EscapeDataString(hasta.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture))
                             + "&limit=" + PagosPorPagina.ToString(CultureInfo.InvariantCulture)
                             + "&offset=" + (pagina * PagosPorPagina).ToString(CultureInfo.InvariantCulture);
                var r = await EnviarAsync(HttpMethod.Get, url, accessToken, null, null, "buscar_pagos", ct);
                if (r.Fallo != MpApiFallo.Ninguno) return MpApiResultado<List<MpPago>>.Error(r.Fallo, r.Status, r.Codigo);

                var (pagos, total) = LeerPagos(r.Cuerpo!);
                lista.AddRange(pagos.Where(p => p.Status == "approved"));
                if (pagos.Count < PagosPorPagina || (pagina + 1) * PagosPorPagina >= total) break;
            }
            return MpApiResultado<List<MpPago>>.Exito(lista, 200);
        }

        // Respuesta de payments/search -> pagos y total (pura, con tests). PENDIENTE: el envoltorio results/paging no
        // figura en la doc verificada (seccion 7); es el formato de las busquedas de Mercado Pago. Verificar con un GET real.
        public static (List<MpPago> Pagos, int Total) LeerPagos(JsonNode raiz)
        {
            var lista = new List<MpPago>();
            if (raiz["results"] is JsonArray resultados)
            {
                foreach (var p in resultados)
                {
                    if (p == null) continue;
                    string? id = Texto(p["id"]);
                    if (string.IsNullOrEmpty(id)) continue;
                    lista.Add(new MpPago
                    {
                        Id = id,
                        Status = Texto(p["status"]),
                        AprobadoUtc = DateTimeOffset.TryParse(Texto(p["date_approved"]), CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.UtcDateTime : null,
                        Monto = Decimal(p["transaction_amount"]),
                        ExternalReference = Texto(p["external_reference"]),
                        CodigoAutorizacion = Texto(p["authorization_code"]),
                        TipoOperacion = Texto(p["operation_type"])
                    });
                }
            }
            int total = raiz["paging"]?["total"] is JsonValue t && t.TryGetValue<int>(out int n) ? n : lista.Count;
            return (lista, total);
        }

        // ------------------------------------------------------------------ transporte

        private sealed record Respuesta(MpApiFallo Fallo, int? Status, string? Codigo, JsonNode? Cuerpo);

        private async Task<Respuesta> EnviarAsync(HttpMethod metodo, string url, string accessToken, JsonNode? cuerpo,
                                                  string? idempotencyKey, string operacion, CancellationToken ct,
                                                  Dictionary<string, string>? headersExtra = null)
        {
            HttpResponseMessage respuesta;
            string texto;
            try
            {
                var cliente = _http.CreateClient(MercadoPagoOAuthClient.NombreHttpClient);
                using var pedido = new HttpRequestMessage(metodo, url);
                pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                if (!string.IsNullOrEmpty(idempotencyKey)) pedido.Headers.Add("X-Idempotency-Key", idempotencyKey);
                if (headersExtra != null) foreach (var h in headersExtra) pedido.Headers.Add(h.Key, h.Value);
                if (cuerpo != null) pedido.Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");
                respuesta = await cliente.SendAsync(pedido, ct);
                texto = await respuesta.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                _log.LogWarning("Mercado Pago Point {Operacion}: sin respuesta ({Tipo}).", operacion, ex.GetType().Name);
                return new Respuesta(MpApiFallo.Transitorio, null, "sin_respuesta", null);
            }

            int status = (int)respuesta.StatusCode;
            if (!respuesta.IsSuccessStatusCode)
            {
                string? codigo = LeerCodigoError(texto);
                var fallo = ClasificarError(respuesta.StatusCode);
                _log.LogWarning("Mercado Pago Point {Operacion}: HTTP {Status} codigo={Codigo} -> {Fallo}.", operacion, status, codigo, fallo);
                return new Respuesta(fallo, status, codigo, null);
            }

            JsonNode? json = null;
            if (!string.IsNullOrWhiteSpace(texto))
            {
                try { json = JsonNode.Parse(texto); }
                catch (JsonException)
                {
                    _log.LogWarning("Mercado Pago Point {Operacion}: HTTP {Status} con cuerpo ilegible.", operacion, status);
                    return new Respuesta(MpApiFallo.Transitorio, status, "respuesta_ilegible", null);
                }
            }
            _log.LogInformation("Mercado Pago Point {Operacion}: HTTP {Status}.", operacion, status);
            return new Respuesta(MpApiFallo.Ninguno, status, null, json ?? new JsonObject());
        }

        // Clasificacion pura (con tests).
        public static MpApiFallo ClasificarError(HttpStatusCode status)
        {
            int s = (int)status;
            if (s == 401) return MpApiFallo.TokenInvalido;
            if (s == 429 || s >= 500) return MpApiFallo.Transitorio;
            return MpApiFallo.Rechazado;
        }

        // Codigo corto del error. La forma del cuerpo de error no esta en la referencia de Point (PENDIENTE en la doc
        // verificada): se buscan los campos habituales de Mercado Pago, en este orden: errors[0].code, code, error.
        public static string? LeerCodigoError(string cuerpo)
        {
            if (string.IsNullOrWhiteSpace(cuerpo)) return null;
            try
            {
                var raiz = JsonNode.Parse(cuerpo);
                if (raiz is not JsonObject obj) return null;
                string? codigo = (obj["errors"] is JsonArray errores && errores.Count > 0 ? Texto(errores[0]?["code"]) : null)
                                 ?? Texto(obj["code"]) ?? Texto(obj["error"]);
                if (string.IsNullOrEmpty(codigo)) return null;
                // Solo un identificador corto: evita volcar al log texto arbitrario de la respuesta.
                return codigo.Length <= 60 ? codigo : codigo.Substring(0, 60);
            }
            catch (JsonException)
            {
                // Cuerpo no JSON (pagina de error de un proxy): sin codigo, decide el estado HTTP.
                return null;
            }
        }

        private static string? Texto(JsonNode? nodo)
        {
            if (nodo is not JsonValue v) return null;
            if (v.TryGetValue<string>(out var s)) return s;
            if (v.TryGetValue<long>(out var l)) return l.ToString(CultureInfo.InvariantCulture);
            if (v.TryGetValue<decimal>(out var d)) return d.ToString(CultureInfo.InvariantCulture);
            return null;
        }

        private static decimal? Decimal(JsonNode? nodo)
        {
            if (nodo is not JsonValue v) return null;
            if (v.TryGetValue<decimal>(out var d)) return d;
            if (v.TryGetValue<string>(out var s) && decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var p)) return p;
            return null;
        }
    }
}
