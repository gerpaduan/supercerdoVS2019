// Cliente HTTP del OAuth de Mercado Pago (2026-12-15): URL de autorizacion con PKCE S256, canje del codigo, renovacion
// del token y lectura (opcional) del nombre de la cuenta. Endpoints y campos verificados en
// docs/06-datos-e-integraciones/mercadopago-api-verificada.md (seccion 4). La API de Point (ordenes, terminales) va en
// otro cliente, en las etapas 2 y 3.
//
// NUNCA loguea tokens, codigos, verifiers ni cuerpos: solo el codigo HTTP y el "error" que devuelve Mercado Pago.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebCore.Services.MercadoPago
{
    public interface IMercadoPagoOAuthClient
    {
        string UrlAutorizacion(string state, string codeChallenge);
        Task<MpOAuthResultado> CanjearCodigoAsync(string code, string codeVerifier, CancellationToken ct);
        Task<MpOAuthResultado> RenovarAsync(string refreshToken, CancellationToken ct);
        // Nombre visible de la cuenta. GET /users/me no esta documentado (PENDIENTE de la etapa 0): ante cualquier
        // fallo devuelve null y la pantalla muestra "Cuenta n.º {user_id}".
        Task<string?> ObtenerNombreCuentaAsync(string accessToken, CancellationToken ct);
    }

    // Resultado del canje o de la renovacion. Tipo de fallo:
    //  - Rechazado: la autorizacion ya no sirve (invalid_grant) -> la cuenta pasa a "vencida" y hay que reconectar.
    //  - Configuracion: credenciales de la aplicacion mal (invalid_client, unauthorized_client) -> problema del servidor.
    //  - Transitorio: Mercado Pago caido, 429, 5xx, red, respuesta ilegible -> se reintenta, sin marcar vencida.
    public enum MpOAuthFallo { Ninguno, Rechazado, Configuracion, Transitorio }

    public sealed class MpOAuthResultado
    {
        public MpOAuthFallo Fallo { get; init; }
        public bool Ok => Fallo == MpOAuthFallo.Ninguno;
        public int? StatusHttp { get; init; }
        public string? CodigoError { get; init; }       // "error" de Mercado Pago, ej. invalid_grant (sin datos sensibles)

        public string AccessToken { get; init; } = "";
        public string RefreshToken { get; init; } = "";
        public long ExpiresInSegundos { get; init; }
        public string? UserId { get; init; }
        public string? Scope { get; init; }
        public bool? LiveMode { get; init; }

        public static MpOAuthResultado Error(MpOAuthFallo fallo, int? status, string? codigo) =>
            new MpOAuthResultado { Fallo = fallo, StatusHttp = status, CodigoError = codigo };
    }

    public sealed class MercadoPagoOAuthClient : IMercadoPagoOAuthClient
    {
        // Nombre del HttpClient registrado en Program.cs (timeout propio, ver alli).
        public const string NombreHttpClient = "MercadoPago";

        private readonly IHttpClientFactory _http;
        private readonly ILogger<MercadoPagoOAuthClient> _log;

        public MercadoPagoOAuthClient(IHttpClientFactory http, ILogger<MercadoPagoOAuthClient> log)
        {
            _http = http;
            _log = log;
        }

        public string UrlAutorizacion(string state, string codeChallenge)
        {
            // platform_id=mp y response_type=code: tal cual la doc oficial. El scope lo define la aplicacion en el panel
            // de Mercado Pago (offline_access); si al conectar no vuelve, la pantalla lo avisa.
            var parametros = new Dictionary<string, string>
            {
                ["client_id"] = Helpers.MercadoPagoSettings.ClientId,
                ["response_type"] = "code",
                ["platform_id"] = "mp",
                ["state"] = state,
                ["redirect_uri"] = Helpers.MercadoPagoSettings.RedirectUri,
                ["code_challenge"] = codeChallenge,
                ["code_challenge_method"] = "S256"
            };
            return Helpers.MercadoPagoSettings.AuthBaseUrl + "/authorization?" + string.Join("&",
                parametros.Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value)));
        }

        public Task<MpOAuthResultado> CanjearCodigoAsync(string code, string codeVerifier, CancellationToken ct)
        {
            return PedirTokenAsync(new Dictionary<string, string>
            {
                ["client_id"] = Helpers.MercadoPagoSettings.ClientId,
                ["client_secret"] = Helpers.MercadoPagoSettings.ClientSecret,
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = Helpers.MercadoPagoSettings.RedirectUri,
                ["code_verifier"] = codeVerifier
            }, "canje", ct);
        }

        public Task<MpOAuthResultado> RenovarAsync(string refreshToken, CancellationToken ct)
        {
            return PedirTokenAsync(new Dictionary<string, string>
            {
                ["client_id"] = Helpers.MercadoPagoSettings.ClientId,
                ["client_secret"] = Helpers.MercadoPagoSettings.ClientSecret,
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken
            }, "renovacion", ct);
        }

        // POST /oauth/token. La doc oficial muestra el cuerpo como JSON; se manda JSON.
        private async Task<MpOAuthResultado> PedirTokenAsync(Dictionary<string, string> cuerpo, string operacion, CancellationToken ct)
        {
            HttpResponseMessage respuesta;
            string texto;
            try
            {
                var cliente = _http.CreateClient(NombreHttpClient);
                using var pedido = new HttpRequestMessage(HttpMethod.Post, Helpers.MercadoPagoSettings.ApiBaseUrl + "/oauth/token")
                {
                    Content = new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json")
                };
                respuesta = await cliente.SendAsync(pedido, ct);
                texto = await respuesta.Content.ReadAsStringAsync(ct);
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                // Red caida o timeout: transitorio. Se loguea el tipo, no el pedido (lleva el secreto de la aplicacion).
                _log.LogWarning("Mercado Pago OAuth {Operacion}: sin respuesta ({Tipo}).", operacion, ex.GetType().Name);
                return MpOAuthResultado.Error(MpOAuthFallo.Transitorio, null, "sin_respuesta");
            }

            int status = (int)respuesta.StatusCode;
            if (!respuesta.IsSuccessStatusCode)
            {
                string? codigo = LeerCodigoError(texto);
                var fallo = ClasificarError(respuesta.StatusCode, codigo);
                _log.LogWarning("Mercado Pago OAuth {Operacion}: HTTP {Status} error={Codigo} -> {Fallo}.", operacion, status, codigo, fallo);
                return MpOAuthResultado.Error(fallo, status, codigo);
            }

            TokenRespuesta? datos;
            try
            {
                datos = JsonSerializer.Deserialize<TokenRespuesta>(texto);
            }
            catch (JsonException)
            {
                _log.LogWarning("Mercado Pago OAuth {Operacion}: HTTP {Status} con cuerpo ilegible.", operacion, status);
                return MpOAuthResultado.Error(MpOAuthFallo.Transitorio, status, "respuesta_ilegible");
            }
            if (datos == null || string.IsNullOrEmpty(datos.AccessToken) || string.IsNullOrEmpty(datos.RefreshToken))
            {
                // Sin refresh token no se puede renovar nunca: se trata como respuesta invalida (no se guarda nada).
                _log.LogWarning("Mercado Pago OAuth {Operacion}: HTTP {Status} sin access_token o refresh_token.", operacion, status);
                return MpOAuthResultado.Error(MpOAuthFallo.Transitorio, status, "respuesta_incompleta");
            }

            return new MpOAuthResultado
            {
                Fallo = MpOAuthFallo.Ninguno,
                StatusHttp = status,
                AccessToken = datos.AccessToken,
                RefreshToken = datos.RefreshToken,
                ExpiresInSegundos = datos.ExpiresIn,
                UserId = LeerUserId(datos.UserId),
                Scope = datos.Scope,
                LiveMode = datos.LiveMode
            };
        }

        // Clasificacion pura (con tests): que errores invalidan la cuenta y cuales se reintentan.
        public static MpOAuthFallo ClasificarError(HttpStatusCode status, string? codigo)
        {
            if (string.Equals(codigo, "invalid_grant", StringComparison.OrdinalIgnoreCase)) return MpOAuthFallo.Rechazado;
            if (string.Equals(codigo, "invalid_client", StringComparison.OrdinalIgnoreCase)
                || string.Equals(codigo, "unauthorized_client", StringComparison.OrdinalIgnoreCase)) return MpOAuthFallo.Configuracion;
            // Cualquier otra cosa (429 local_rate_limited, 5xx, 4xx sin codigo conocido): reintentar, nunca marcar vencida.
            return MpOAuthFallo.Transitorio;
        }

        public static string? LeerCodigoError(string cuerpo)
        {
            if (string.IsNullOrWhiteSpace(cuerpo)) return null;
            try
            {
                using var doc = JsonDocument.Parse(cuerpo);
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                {
                    string valor = error.GetString() ?? "";
                    // Solo un identificador corto: evita volcar al log texto arbitrario de la respuesta.
                    return valor.Length <= 60 ? valor : valor.Substring(0, 60);
                }
            }
            catch (JsonException)
            {
                // Cuerpo no JSON (ej. pagina de error de un proxy): sin codigo, el estado HTTP decide.
            }
            return null;
        }

        // user_id llega como numero en la doc; se acepta tambien como texto por las dudas.
        private static string? LeerUserId(JsonElement? valor)
        {
            if (valor == null) return null;
            var v = valor.Value;
            return v.ValueKind switch
            {
                JsonValueKind.Number => v.GetRawText(),
                JsonValueKind.String => v.GetString(),
                _ => null
            };
        }

        public async Task<string?> ObtenerNombreCuentaAsync(string accessToken, CancellationToken ct)
        {
            try
            {
                var cliente = _http.CreateClient(NombreHttpClient);
                using var pedido = new HttpRequestMessage(HttpMethod.Get, Helpers.MercadoPagoSettings.ApiBaseUrl + "/users/me");
                pedido.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken);
                using var respuesta = await cliente.SendAsync(pedido, ct);
                if (!respuesta.IsSuccessStatusCode)
                {
                    _log.LogInformation("Mercado Pago /users/me: HTTP {Status}; se muestra el numero de cuenta.", (int)respuesta.StatusCode);
                    return null;
                }
                using var doc = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(ct));
                return ArmarNombreCuenta(doc.RootElement);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                // Dato cosmetico: si falla, la pantalla usa el user_id. Se registra el tipo para saber si el endpoint existe.
                _log.LogInformation("Mercado Pago /users/me no disponible ({Tipo}); se muestra el numero de cuenta.", ex.GetType().Name);
                return null;
            }
        }

        // Campos que devuelve /users/me segun las guias (no hay referencia oficial): nickname y, si estan, nombre y
        // apellido. Se arma "NICKNAME (Nombre Apellido)" o lo que haya.
        public static string? ArmarNombreCuenta(JsonElement raiz)
        {
            if (raiz.ValueKind != JsonValueKind.Object) return null;
            string Campo(string nombre) => raiz.TryGetProperty(nombre, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
            string nick = Campo("nickname");
            string nombre = (Campo("first_name") + " " + Campo("last_name")).Trim();
            string resultado = nick.Length > 0 && nombre.Length > 0 ? nick + " (" + nombre + ")" : (nick.Length > 0 ? nick : nombre);
            if (resultado.Length == 0) return null;
            return resultado.Length <= 120 ? resultado : resultado.Substring(0, 120);
        }

        // ------------------------------------------------------------------ PKCE (RFC 7636)

        // code_verifier: 32 bytes aleatorios en base64url = 43 caracteres (el minimo del RFC).
        public static string NuevoCodeVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

        // state anti-CSRF: 32 bytes aleatorios en base64url.
        public static string NuevoState() => Base64Url(RandomNumberGenerator.GetBytes(32));

        // code_challenge = BASE64URL(SHA256(ASCII(code_verifier))).
        public static string CodeChallengeS256(string codeVerifier) =>
            Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private sealed class TokenRespuesta
        {
            [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
            [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
            [JsonPropertyName("expires_in")] public long ExpiresIn { get; set; }
            [JsonPropertyName("user_id")] public JsonElement? UserId { get; set; }
            [JsonPropertyName("scope")] public string? Scope { get; set; }
            [JsonPropertyName("live_mode")] public bool? LiveMode { get; set; }
        }
    }
}
