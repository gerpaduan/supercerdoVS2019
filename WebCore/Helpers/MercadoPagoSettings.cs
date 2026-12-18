// Configuracion de Mercado Pago Point (2026-12-15, ver docs/DECISIONS.md "Mercado Pago Point por titular"). Es lo PRIMERO
// de WebCore que se lee de variables de entorno y no de WebCore.dll.config: pedido del usuario, las credenciales de la
// aplicacion y la clave de cifrado de los tokens nunca van a un archivo que se copia con el sitio. En la VPS viven en
// /srv/carnisys/.env (chmod 600), que docker compose pasa al contenedor con env_file (ver docs RUNBOOK / despliegue).
using System.Security.Cryptography;

namespace WebCore.Helpers
{
    public static class MercadoPagoSettings
    {
        // Nombres de las variables (solo los nombres viven en el codigo y en la doc; los valores, en el servidor).
        public const string VarClientId = "MERCADOPAGO_CLIENT_ID";
        public const string VarClientSecret = "MERCADOPAGO_CLIENT_SECRET";
        public const string VarRedirectUri = "MERCADOPAGO_REDIRECT_URI";
        public const string VarWebhookSecret = "MERCADOPAGO_WEBHOOK_SECRET";
        public const string VarTokenKey = "MERCADOPAGO_TOKEN_KEY";
        // Opcionales: solo para apuntar a un Mercado Pago falso en pruebas locales (etapa 3). Vacias = las oficiales.
        public const string VarApiBaseUrl = "MERCADOPAGO_API_BASE_URL";
        public const string VarAuthBaseUrl = "MERCADOPAGO_AUTH_BASE_URL";

        // URLs oficiales (docs/06-datos-e-integraciones/mercadopago-api-verificada.md, seccion 4).
        public const string ApiBaseUrlOficial = "https://api.mercadopago.com";
        public const string AuthBaseUrlOficial = "https://auth.mercadopago.com";

        // Casilla de soporte que recibe "Contactar soporte" (etapa 5). NO es secreto: va en App.config (appSettings
        // "MercadoPago:SoporteEmail", como el resto de la configuracion comun de WebCore) y no en el entorno. Vacia o
        // invalida = el formulario no manda nada y lo explica.
        public const string ClaveSoporteEmail = "MercadoPago:SoporteEmail";

        public static string SoporteEmail
        {
            get
            {
                string valor = (System.Configuration.ConfigurationManager.AppSettings[ClaveSoporteEmail] ?? "").Trim();
                return Utilidades.SmtpMailHelper.IsValidEmail(valor) ? valor : "";
            }
        }

        public static string ClientId => Leer(VarClientId);
        public static string ClientSecret => Leer(VarClientSecret);
        public static string RedirectUri => Leer(VarRedirectUri);
        public static string WebhookSecret => Leer(VarWebhookSecret);
        public static string ApiBaseUrl => SinBarraFinal(Leer(VarApiBaseUrl), ApiBaseUrlOficial);
        public static string AuthBaseUrl => SinBarraFinal(Leer(VarAuthBaseUrl), AuthBaseUrlOficial);

        // La conexion de cuentas necesita las credenciales de la aplicacion, la URL de retorno y una clave valida.
        // Sin esto la pantalla explica que falta configurar el servidor y no ofrece "Conectar".
        public static bool OAuthConfigurado =>
            !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret)
            && Uri.TryCreate(RedirectUri, UriKind.Absolute, out _) && ClaveCifrado() != null;

        // Que variables faltan o estan mal (solo NOMBRES, para mostrar al admin y loguear sin exponer valores).
        public static List<string> Faltantes()
        {
            var faltan = new List<string>();
            if (string.IsNullOrWhiteSpace(ClientId)) faltan.Add(VarClientId);
            if (string.IsNullOrWhiteSpace(ClientSecret)) faltan.Add(VarClientSecret);
            if (!Uri.TryCreate(RedirectUri, UriKind.Absolute, out _)) faltan.Add(VarRedirectUri);
            if (ClaveCifrado() == null) faltan.Add(VarTokenKey + " (32 bytes en base64)");
            return faltan;
        }

        // Clave AES-256 de los tokens: 32 bytes en base64 (generarla con: openssl rand -base64 32). null si falta o no
        // tiene 32 bytes. Si se pierde o cambia, los tokens guardados no se pueden descifrar y hay que reconectar las
        // cuentas (procedimiento en el RUNBOOK); nunca se guarda en la base.
        public static byte[]? ClaveCifrado()
        {
            string texto = Leer(VarTokenKey);
            if (string.IsNullOrWhiteSpace(texto)) return null;
            try
            {
                byte[] clave = Convert.FromBase64String(texto.Trim());
                return clave.Length == 32 ? clave : null;
            }
            catch (FormatException)
            {
                // Valor mal formado: se trata igual que ausente (Faltantes() lo informa); el valor no se loguea.
                return null;
            }
        }

        private static string Leer(string nombre) => Environment.GetEnvironmentVariable(nombre)?.Trim() ?? "";

        private static string SinBarraFinal(string valor, string porDefecto) =>
            (string.IsNullOrWhiteSpace(valor) ? porDefecto : valor).TrimEnd('/');
    }
}
