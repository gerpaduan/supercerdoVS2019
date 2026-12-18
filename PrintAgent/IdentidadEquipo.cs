// Identidad propia de la PC para "dispositivos seguros" (2026-12-16, ver docs/DECISIONS.md "Identidad propia de la PC
// en el agente de impresion"). Reemplaza al ProcessorId de Win32_Processor, que describe el MODELO de procesador (se
// repite en PCs iguales) y que cualquiera podia tipear en el login.
//
// Como funciona: la primera vez el agente crea un par de claves ECDSA P-256 en el almacen de claves de Windows del
// usuario (CNG, Microsoft Software Key Storage Provider), marcado como NO exportable: la clave privada no sale de la PC
// ni la ve el agente. El servidor manda un desafio distinto en cada pantalla; el agente firma
// "CarniSys.DispositivoSeguro.v1\n<origen>\n<desafio>" y devuelve la clave publica + la firma. El servidor guarda la
// clave publica como numero de serie ("pc:<clave>") y verifica la firma (WebCore/Helpers/IdentidadPc.cs).
// El <origen> es el encabezado Origin del navegador (una pagina no lo puede falsificar): una firma pedida por otro
// sitio no sirve en CarniSys. Archivo compartido con WebCore.Tests (prueba que lo que firma el agente lo verifica el
// servidor): mantenerlo sin dependencias de otras clases del agente.
#nullable disable
using System;
using System.Security.Cryptography;
using System.Text;

namespace CarniSys.PrintAgent
{
    internal static class IdentidadEquipo
    {
        // Tiene que ser IGUAL a WebCore/Helpers/IdentidadPc.cs (PrefijoMensaje): si cambia, cambiar los dos a la vez.
        public const string PrefijoMensaje = "CarniSys.DispositivoSeguro.v1";

        // Topes de lo que llega por HTTP (el desafio del servidor ronda los 150 caracteres).
        public const int LargoMaximoDesafio = 512;
        public const int LargoMaximoOrigen = 200;

        // Creacion de la clave: dos pedidos simultaneos la primera vez no deben crear dos claves.
        private static readonly object BloqueoCreacion = new object();

        public sealed class Firma
        {
            // Clave publica: X||Y de la curva P-256 (64 bytes).
            public byte[] ClavePublica { get; set; }

            // Firma ECDSA SHA-256 en formato IEEE P1363 (r||s, 64 bytes), el formato por defecto de .NET.
            public byte[] Valor { get; set; }
        }

        // Firma el desafio del servidor para ese origen con la clave de la PC (la crea si no existe).
        // nombreClave: nombre de la clave en el almacen de Windows (uno por carpeta del agente, ver AgentPaths).
        // Lanza ArgumentException si el origen o el desafio no son validos y CryptographicException si Windows falla.
        public static Firma FirmarDesafio(string nombreClave, string origen, string desafio)
        {
            if (!OrigenValido(origen)) throw new ArgumentException("Origen inválido.", nameof(origen));
            if (!DesafioValido(desafio)) throw new ArgumentException("Desafío inválido.", nameof(desafio));

            using (CngKey clave = AbrirOCrear(nombreClave))
            using (var ecdsa = new ECDsaCng(clave))
            {
                byte[] mensaje = Encoding.UTF8.GetBytes(Mensaje(origen, desafio));
                return new Firma
                {
                    ClavePublica = ClavePublicaXY(clave),
                    Valor = ecdsa.SignData(mensaje, HashAlgorithmName.SHA256)
                };
            }
        }

        // Texto exacto que se firma (el servidor arma el mismo para verificar).
        public static string Mensaje(string origen, string desafio)
        {
            return PrefijoMensaje + "\n" + origen + "\n" + desafio;
        }

        // Origen de navegador: "http(s)://host[:puerto]", sin ruta ni espacios.
        public static bool OrigenValido(string origen)
        {
            if (string.IsNullOrEmpty(origen) || origen.Length > LargoMaximoOrigen) return false;
            if (!origen.StartsWith("http://", StringComparison.Ordinal) && !origen.StartsWith("https://", StringComparison.Ordinal)) return false;

            int inicioHost = origen.IndexOf("://", StringComparison.Ordinal) + 3;
            if (inicioHost >= origen.Length || origen.IndexOf('/', inicioHost) >= 0) return false;

            foreach (char c in origen)
            {
                if (c <= ' ' || c > '~') return false;
            }

            return true;
        }

        // El desafio es texto de Data Protection (base64url): solo letras, digitos, '-' y '_'.
        public static bool DesafioValido(string desafio)
        {
            if (string.IsNullOrEmpty(desafio) || desafio.Length > LargoMaximoDesafio) return false;

            foreach (char c in desafio)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                if (!ok) return false;
            }

            return true;
        }

        public static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        }

        // Clave persistente del usuario de Windows: sobrevive a reinstalar el agente, al navegador y a la PWA. Se pierde
        // al reinstalar Windows o con otro usuario de Windows (hay que autorizar la PC de nuevo).
        private static CngKey AbrirOCrear(string nombreClave)
        {
            if (string.IsNullOrWhiteSpace(nombreClave)) throw new ArgumentException("Falta el nombre de la clave.", nameof(nombreClave));

            lock (BloqueoCreacion)
            {
                if (CngKey.Exists(nombreClave))
                    return CngKey.Open(nombreClave);

                return CngKey.Create(CngAlgorithm.ECDsaP256, nombreClave, new CngKeyCreationParameters
                {
                    // No exportable: ni el agente ni otro programa pueden leer la clave privada para copiarla a otra PC.
                    ExportPolicy = CngExportPolicies.None,
                    KeyUsage = CngKeyUsages.Signing
                });
            }
        }

        // La exportacion publica de CNG (BCRYPT_ECCKEY_BLOB) es: magic (4 bytes) + largo de coordenada (4) + X + Y.
        private static byte[] ClavePublicaXY(CngKey clave)
        {
            byte[] blob = clave.Export(CngKeyBlobFormat.EccPublicBlob);
            int largoCoordenada = BitConverter.ToInt32(blob, 4);
            if (largoCoordenada != 32 || blob.Length < 8 + 64)
                throw new CryptographicException("La clave de la PC no es P-256.");

            byte[] xy = new byte[64];
            Buffer.BlockCopy(blob, 8, xy, 0, 64);
            return xy;
        }
    }
}
