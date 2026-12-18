// Identidad propia de la PC para "dispositivos seguros" (2026-12-16, ver docs/DECISIONS.md "Identidad propia de la PC en
// el agente de impresion"). El agente de impresion 2.2.0+ firma con una clave que no sale de la PC
// (PrintAgent/IdentidadEquipo.cs); aca se emite el desafio y se verifica la firma. La PC se guarda en dispositivosseguros
// con numero de serie "pc:<clave publica>" (no hace falta otra columna: la clave publica no es secreta, lo que prueba que
// es esa PC es la firma). Reemplaza al codigo de procesador, que se repetia entre PCs iguales y se podia tipear.
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace WebCore.Helpers
{
    // Lo que el navegador manda despues de pedirle la firma al agente (todo tal cual lo devolvio el agente, salvo el desafio,
    // que es el que emitio la pagina).
    public sealed class FirmaPc
    {
        public string Clave { get; set; } = "";
        public string Firma { get; set; } = "";
        public string Desafio { get; set; } = "";
        public string Origen { get; set; } = "";

        public bool Vacia => string.IsNullOrWhiteSpace(Clave) && string.IsNullOrWhiteSpace(Firma);
    }

    public static class IdentidadPc
    {
        public const string PrefijoSerie = "pc:";

        // Tiene que ser IGUAL a PrintAgent/IdentidadEquipo.cs (PrefijoMensaje).
        public const string PrefijoMensaje = "CarniSys.DispositivoSeguro.v1";

        // Purpose de Data Protection: aisla el desafio de cualquier otro dato protegido de la app.
        private const string Proposito = "WebCore.DispositivoSeguro.DesafioPc.v1";

        // Una pantalla de login abierta un rato sigue sirviendo; pasado esto el navegador pide otra firma al recargar.
        public static readonly TimeSpan VigenciaDesafio = TimeSpan.FromMinutes(30);

        // P-256: clave publica X||Y y firma r||s, 64 bytes cada una.
        private const int LargoClave = 64;
        private const int LargoFirma = 64;

        private const char Separador = '|';

        // Desafios ya usados (un desafio sirve una sola vez): en memoria, mismo criterio que LoginRateLimiter. Si el proceso
        // reinicia se pierde, pero los desafios emitidos antes tampoco se pueden reusar despues de su vigencia.
        private static readonly DesafiosUsados UsadosDelProceso = new DesafiosUsados();

        public static bool EsSeriePc(string? serie) => serie != null && serie.StartsWith(PrefijoSerie, StringComparison.Ordinal);

        public static bool EsSerieNavegador(string? serie) => serie != null && serie.StartsWith(Negocio.DispositivoSeguro.PrefijoToken, StringComparison.Ordinal);

        // Codigo de procesador del agente viejo: todo lo que no es PC ni navegador.
        public static bool EsCodigoProcesador(string? serie) => !string.IsNullOrWhiteSpace(serie) && !EsSeriePc(serie) && !EsSerieNavegador(serie);

        // Codigo corto para mostrar y comparar por telefono (los 8 primeros caracteres de la clave).
        public static string CodigoCorto(string serie)
        {
            if (!EsSeriePc(serie)) return "";
            string clave = serie.Substring(PrefijoSerie.Length);
            return clave.Length <= 8 ? clave : clave.Substring(0, 8);
        }

        // Emite un desafio para este navegador (serieNavegador = "web:<hash>" de su cookie): no sirve desde otro navegador.
        public static string CrearDesafio(IDataProtectionProvider proveedor, string serieNavegador)
        {
            byte[] azar = RandomNumberGenerator.GetBytes(16);
            return Protector(proveedor).Protect(Base64Url(azar) + Separador + (serieNavegador ?? ""), VigenciaDesafio);
        }

        // Verifica todo: desafio emitido aca, vigente, de este navegador y sin usar; origen permitido; firma valida con esa
        // clave. Devuelve la serie "pc:<clave>" o null. El desafio queda usado aunque la firma falle (no se puede reintentar).
        public static string? Verificar(
            IDataProtectionProvider proveedor, FirmaPc? firma, string serieNavegador, IReadOnlyCollection<string> origenesPermitidos,
            DesafiosUsados? usados = null)
        {
            if (firma == null || firma.Vacia) return null;

            string contenido;
            try
            {
                contenido = Protector(proveedor).Unprotect(firma.Desafio ?? "", out DateTimeOffset vence);
                if (!(usados ?? UsadosDelProceso).Consumir(firma.Desafio!, vence)) return null;
            }
            catch (CryptographicException)
            {
                // Desafio alterado, vencido o de otras claves de Data Protection: se trata como "sin firma".
                return null;
            }

            int corte = contenido.IndexOf(Separador);
            if (corte <= 0 || !string.Equals(contenido.Substring(corte + 1), serieNavegador ?? "", StringComparison.Ordinal))
                return null;

            string origen = (firma.Origen ?? "").TrimEnd('/');
            if (!origenesPermitidos.Contains(origen, StringComparer.OrdinalIgnoreCase))
                return null;

            return FirmaValida(firma.Clave, origen, firma.Desafio!, firma.Firma) ? PrefijoSerie + firma.Clave : null;
        }

        // Solo la criptografia: la firma de PrefijoMensaje\norigen\ndesafio con la clave publica X||Y en base64url.
        public static bool FirmaValida(string? claveB64, string origen, string desafio, string? firmaB64)
        {
            byte[]? clave = DesdeBase64Url(claveB64);
            byte[]? valor = DesdeBase64Url(firmaB64);
            if (clave == null || valor == null || clave.Length != LargoClave || valor.Length != LargoFirma)
                return false;

            try
            {
                using var ecdsa = ECDsa.Create(new ECParameters
                {
                    Curve = ECCurve.NamedCurves.nistP256,
                    Q = new ECPoint { X = clave[..32], Y = clave[32..] }
                });
                byte[] mensaje = Encoding.UTF8.GetBytes(PrefijoMensaje + "\n" + origen + "\n" + desafio);
                return ecdsa.VerifyData(mensaje, valor, HashAlgorithmName.SHA256);
            }
            catch (Exception ex) when (ex is CryptographicException || ex is PlatformNotSupportedException)
            {
                // Punto fuera de la curva u otra clave invalida: no es una PC valida. En Windows (CNG) un punto invalido
                // sale como PlatformNotSupportedException; en Linux (OpenSSL), como CryptographicException.
                return false;
            }
        }

        // Origenes validos para este pedido: los configurados o, si no hay, el del propio pedido (esquema + Host, y el
        // X-Forwarded-Host si un proxy lo manda). Ver DispositivoSeguroSettings.Origenes.
        public static IReadOnlyCollection<string> OrigenesDelPedido(HttpContext contexto)
        {
            var configurados = DispositivoSeguroSettings.Origenes;
            if (configurados.Count > 0) return configurados;

            var request = contexto.Request;
            bool https = request.IsHttps
                || string.Equals(request.Headers["X-Forwarded-Proto"].ToString(), "https", StringComparison.OrdinalIgnoreCase);
            string esquema = https ? "https" : "http";

            var origenes = new List<string>();
            if (request.Host.HasValue) origenes.Add(esquema + "://" + request.Host.Value);
            string reenviado = request.Headers["X-Forwarded-Host"].ToString().Split(',')[0].Trim();
            if (reenviado.Length > 0) origenes.Add(esquema + "://" + reenviado);
            return origenes;
        }

        private static ITimeLimitedDataProtector Protector(IDataProtectionProvider proveedor)
        {
            return proveedor.CreateProtector(Proposito).ToTimeLimitedDataProtector();
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        private static byte[]? DesdeBase64Url(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto) || texto.Length > 200) return null;
            string b64 = texto.Replace('-', '+').Replace('_', '/');
            b64 = b64.PadRight(b64.Length + (4 - b64.Length % 4) % 4, '=');
            try
            {
                return Convert.FromBase64String(b64);
            }
            catch (FormatException)
            {
                return null;
            }
        }
    }

    // Registro de desafios ya usados, hasta que vencen. Instanciable para los tests (reloj propio).
    public sealed class DesafiosUsados
    {
        private readonly ConcurrentDictionary<string, DateTimeOffset> _usados = new ConcurrentDictionary<string, DateTimeOffset>();
        private readonly Func<DateTimeOffset> _ahora;

        public DesafiosUsados(Func<DateTimeOffset>? ahora = null)
        {
            _ahora = ahora ?? (() => DateTimeOffset.UtcNow);
        }

        // true la primera vez que se usa ese desafio; false si ya se habia usado.
        public bool Consumir(string desafio, DateTimeOffset vence)
        {
            var ahora = _ahora();
            if (_usados.Count > 5000)
            {
                foreach (var par in _usados)
                {
                    if (par.Value < ahora) _usados.TryRemove(par.Key, out _);
                }
            }

            return _usados.TryAdd(desafio, vence);
        }
    }
}
