// Cifrado de los tokens de Mercado Pago guardados en mp_cuentas (2026-12-15, pedido del usuario: tokens cifrados en la
// base, clave en una variable de entorno, nunca en la base). AES-256-GCM: confidencialidad + deteccion de alteraciones.
// Formato del texto guardado: "v1." + base64(nonce[12] + cifrado + tag[16]).
using System.Security.Cryptography;
using System.Text;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpTokenCipher
    {
        private const string Prefijo = "v1.";
        private const int LargoNonce = 12;   // AesGcm.NonceByteSizes.MaxSize
        private const int LargoTag = 16;     // AesGcm.TagByteSizes.MaxSize

        private readonly byte[] _clave;

        public MpTokenCipher(byte[] clave)
        {
            if (clave == null || clave.Length != 32) throw new ArgumentException("La clave de cifrado debe tener 32 bytes.", nameof(clave));
            _clave = (byte[])clave.Clone();
        }

        // Toma la clave de MERCADOPAGO_TOKEN_KEY; null si no esta configurada (la pantalla lo informa).
        public static MpTokenCipher? DesdeEntorno()
        {
            byte[]? clave = Helpers.MercadoPagoSettings.ClaveCifrado();
            return clave == null ? null : new MpTokenCipher(clave);
        }

        // contexto = datos asociados (no secretos) que atan el texto cifrado a su lugar, ej. "mp_cuentas:15:access".
        // Copiar el token cifrado de un titular a otro, o el refresh al lugar del access, hace fallar el descifrado.
        public string Cifrar(string textoPlano, string contexto)
        {
            if (textoPlano == null) throw new ArgumentNullException(nameof(textoPlano));
            byte[] plano = Encoding.UTF8.GetBytes(textoPlano);
            byte[] nonce = RandomNumberGenerator.GetBytes(LargoNonce);
            byte[] cifrado = new byte[plano.Length];
            byte[] tag = new byte[LargoTag];

            using (var aes = new AesGcm(_clave, LargoTag))
                aes.Encrypt(nonce, plano, cifrado, tag, Encoding.UTF8.GetBytes(contexto ?? ""));

            byte[] paquete = new byte[LargoNonce + cifrado.Length + LargoTag];
            Buffer.BlockCopy(nonce, 0, paquete, 0, LargoNonce);
            Buffer.BlockCopy(cifrado, 0, paquete, LargoNonce, cifrado.Length);
            Buffer.BlockCopy(tag, 0, paquete, LargoNonce + cifrado.Length, LargoTag);
            return Prefijo + Convert.ToBase64String(paquete);
        }

        // Lanza MpTokenIlegibleException si el texto no es de este formato, fue alterado, es de otro contexto o se cifro
        // con otra clave (clave perdida o cambiada: la cuenta tiene que reconectarse).
        public string Descifrar(string textoCifrado, string contexto)
        {
            if (string.IsNullOrEmpty(textoCifrado) || !textoCifrado.StartsWith(Prefijo, StringComparison.Ordinal))
                throw new MpTokenIlegibleException("Formato de token cifrado desconocido.");

            byte[] paquete;
            try
            {
                paquete = Convert.FromBase64String(textoCifrado.Substring(Prefijo.Length));
            }
            catch (FormatException ex)
            {
                throw new MpTokenIlegibleException("Token cifrado mal formado.", ex);
            }
            if (paquete.Length < LargoNonce + LargoTag) throw new MpTokenIlegibleException("Token cifrado demasiado corto.");

            int largoCifrado = paquete.Length - LargoNonce - LargoTag;
            byte[] plano = new byte[largoCifrado];
            try
            {
                using (var aes = new AesGcm(_clave, LargoTag))
                    aes.Decrypt(paquete.AsSpan(0, LargoNonce), paquete.AsSpan(LargoNonce, largoCifrado),
                        paquete.AsSpan(LargoNonce + largoCifrado, LargoTag), plano, Encoding.UTF8.GetBytes(contexto ?? ""));
            }
            catch (AuthenticationTagMismatchException ex)
            {
                throw new MpTokenIlegibleException("El token no se pudo descifrar (otra clave, otro contexto o alterado).", ex);
            }
            return Encoding.UTF8.GetString(plano);
        }

        // Contextos de cada campo cifrado de mp_cuentas.
        public static string ContextoAccess(int idTitular) => "mp_cuentas:" + idTitular + ":access";
        public static string ContextoRefresh(int idTitular) => "mp_cuentas:" + idTitular + ":refresh";
        public static string ContextoVerifier(int idTitular) => "mp_cuentas:" + idTitular + ":pkce";
    }

    // El mensaje nunca incluye el token ni la clave.
    public sealed class MpTokenIlegibleException : Exception
    {
        public MpTokenIlegibleException(string mensaje) : base(mensaje) { }
        public MpTokenIlegibleException(string mensaje, Exception interna) : base(mensaje, interna) { }
    }
}
