// Mercado Pago Point, etapa 3 (2026-12-15): validacion de la firma x-signature de los avisos (webhooks) de Mercado
// Pago. Receta confirmada con el SDK oficial de .NET: docs/06-datos-e-integraciones/mercadopago-api-verificada.md
// seccion 1. Logica pura (sin HTTP) para probarla entera.
using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace WebCore.Services.MercadoPago
{
    public static class MpWebhookFirma
    {
        // El SDK recomienda "una tolerancia corta, como cinco minutos" (la doc no fija una).
        public static readonly TimeSpan Tolerancia = TimeSpan.FromMinutes(5);

        // Separa "ts=...,v1=..." en sus partes. Claves en minuscula y recortadas; partes vacias se ignoran.
        public static (string? Ts, string? V1) Leer(string? xSignature)
        {
            string? ts = null, v1 = null;
            if (string.IsNullOrWhiteSpace(xSignature)) return (null, null);
            foreach (var parte in xSignature.Split(','))
            {
                int igual = parte.IndexOf('=');
                if (igual <= 0) continue;
                string clave = parte.Substring(0, igual).Trim().ToLowerInvariant();
                string valor = parte.Substring(igual + 1).Trim();
                if (clave == "ts") ts = valor;
                else if (clave == "v1") v1 = valor;
            }
            return (ts, v1);
        }

        // Texto firmado: "id:{data.id};request-id:{x-request-id};ts:{ts};" omitiendo los pares que faltan (ts va siempre).
        public static string Manifest(string? dataId, string? xRequestId, string ts)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(dataId)) sb.Append("id:").Append(dataId.Trim()).Append(';');
            if (!string.IsNullOrWhiteSpace(xRequestId)) sb.Append("request-id:").Append(xRequestId.Trim()).Append(';');
            sb.Append("ts:").Append(ts).Append(';');
            return sb.ToString();
        }

        // HMAC-SHA256 en hex minuscula.
        public static string Firmar(string manifest, string secreto)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secreto));
            return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(manifest))).ToLowerInvariant();
        }

        // Momento del aviso segun ts. PENDIENTE (doc vs SDK): 13 digitos = milisegundos, 10 = segundos. null si no se entiende.
        public static DateTime? MomentoUtc(string? ts)
        {
            if (string.IsNullOrEmpty(ts) || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out long n)) return null;
            try
            {
                if (ts.Length == 13) return DateTimeOffset.FromUnixTimeMilliseconds(n).UtcDateTime;
                if (ts.Length == 10) return DateTimeOffset.FromUnixTimeSeconds(n).UtcDateTime;
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
            return null;
        }

        // true si la firma corresponde al secreto y el aviso no es viejo (proteccion contra reenvios). Sin secreto
        // configurado ningun aviso es valido.
        public static bool Validar(string? xSignature, string? xRequestId, string? dataIdQuery, string? secreto, DateTime ahoraUtc)
        {
            if (string.IsNullOrEmpty(secreto)) return false;
            var (ts, v1) = Leer(xSignature);
            if (string.IsNullOrEmpty(ts) || string.IsNullOrEmpty(v1)) return false;

            var momento = MomentoUtc(ts);
            if (momento == null || (ahoraUtc - momento.Value).Duration() > Tolerancia) return false;

            byte[] esperado = Encoding.ASCII.GetBytes(Firmar(Manifest(dataIdQuery, xRequestId, ts), secreto));
            byte[] recibido = Encoding.ASCII.GetBytes(v1);
            return esperado.Length == recibido.Length && CryptographicOperations.FixedTimeEquals(esperado, recibido);
        }
    }
}
