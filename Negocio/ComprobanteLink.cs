// Reglas del comprobante por WhatsApp (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga"): codigo
// del link, renglon del saldo y numero de telefono. Sin base ni sesion, para poder probarlas solas.
using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Negocio
{
    public static class ComprobanteLink
    {
        private const int BytesCodigo = 32;
        // 32 bytes en base64 de URL, sin relleno.
        private const int LargoCodigo = 43;

        // Codigo del link: 256 bits al azar, imposible de adivinar probando.
        public static string CrearCodigo()
        {
            var azar = new byte[BytesCodigo];
            using (var generador = RandomNumberGenerator.Create()) generador.GetBytes(azar);
            return Convert.ToBase64String(azar).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        public static bool CodigoValido(string codigo)
        {
            return codigo != null && codigo.Length == LargoCodigo
                && codigo.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_');
        }

        // Lo que se guarda en la base en lugar del codigo.
        public static string Hash(string codigo)
        {
            using (var sha = SHA256.Create())
                return string.Concat(sha.ComputeHash(Encoding.ASCII.GetBytes(codigo)).Select(b => b.ToString("x2")));
        }

        // Renglon del saldo en el mensaje del resumen de cuenta corriente, dicho para el cliente. Signo de MovCtaCte: negativo = nos debe.
        public static string TextoSaldo(decimal saldo, DateTime hoy)
        {
            decimal redondeado = CalculoSaldoCliente.Redondear(saldo);
            string que = redondeado < 0m ? "Saldo pendiente" : (redondeado > 0m ? "Saldo a tu favor" : "Saldo");
            return que + " al " + hoy.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) + ": $ "
                 + Math.Abs(redondeado).ToString("N2", CultureInfo.GetCultureInfo("es-AR")) + ".";
        }
    }

    // Celular argentino como lo pide WhatsApp: 54 + 9 + codigo de area + numero, sin 0 ni 15 (13 digitos).
    // https://faq.whatsapp.com/1294841057948784
    public static class TelefonoWhatsApp
    {
        private const int DigitosLocales = 10;
        private const string Prefijo = "549";

        // Acepta el numero como se lo escribe habitualmente (0, 15, +54, espacios, guiones). Devuelve "" si no quedan los 10 digitos
        // de codigo de area + numero: sin codigo de area no se adivina.
        public static string Normalizar(string escrito)
        {
            string n = new string((escrito ?? "").Where(c => c >= '0' && c <= '9').ToArray());
            if (n.StartsWith("00")) n = n.Substring(2);
            if (n.Length > DigitosLocales && n.StartsWith("54")) n = n.Substring(2);
            if (n.Length > DigitosLocales && n.StartsWith("9")) n = n.Substring(1);
            if (n.StartsWith("0")) n = n.Substring(1);
            n = Quitar15(n);
            return n.Length == DigitosLocales && n[0] != '0' ? Prefijo + n : "";
        }

        // El 15 va despues del codigo de area (2, 3 o 4 digitos). Con 12 digitos sobran exactamente esos dos.
        private static string Quitar15(string n)
        {
            if (n.Length != DigitosLocales + 2) return n;
            int area = n.StartsWith("11") ? 2 : (n.Substring(3, 2) == "15" ? 3 : 4);
            return n.Substring(area, 2) == "15" ? n.Remove(area, 2) : n;
        }
    }
}
