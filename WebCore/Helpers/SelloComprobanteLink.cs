using Microsoft.AspNetCore.DataProtection;

namespace WebCore.Helpers
{
    // Codigo del link de descarga mientras el usuario revisa el mensaje (2026-12-27). La ventana muestra el link completo, pero en la
    // base no se guarda nada hasta que se toca "Abrir WhatsApp": cancelar no deja links sueltos. El codigo viaja al navegador y
    // vuelve sellado, asi el servidor sabe que lo genero el, y para que empresa, registro y documento.
    public static class SelloComprobanteLink
    {
        private const string Proposito = "WebCore.ComprobanteLink.v1";
        public static readonly TimeSpan Vigencia = TimeSpan.FromHours(12);
        private const char Separador = '|';

        public static string Crear(IDataProtectionProvider proveedor, int idEmpresa, string origen, int idOrigen, string documento, string codigo)
        {
            return Protector(proveedor).Protect(Contexto(idEmpresa, origen, idOrigen, documento) + codigo, Vigencia);
        }

        // El codigo, o "" si el sello falta, vencio, fue alterado o es de otra empresa, registro o documento.
        public static string Leer(IDataProtectionProvider proveedor, string sello, int idEmpresa, string origen, int idOrigen, string documento)
        {
            if (string.IsNullOrWhiteSpace(sello)) return "";

            string contenido;
            try
            {
                contenido = Protector(proveedor).Unprotect(sello);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                // Sello invalido o vencido: se trata como "sin sello" y quien llama pide volver a abrir la ventana.
                return "";
            }

            string contexto = Contexto(idEmpresa, origen, idOrigen, documento);
            if (!contenido.StartsWith(contexto, StringComparison.Ordinal)) return "";
            string codigo = contenido.Substring(contexto.Length);
            return Negocio.ComprobanteLink.CodigoValido(codigo) ? codigo : "";
        }

        private static string Contexto(int idEmpresa, string origen, int idOrigen, string documento) =>
            string.Join(Separador, idEmpresa, origen, idOrigen, documento) + Separador;

        private static ITimeLimitedDataProtector Protector(IDataProtectionProvider proveedor) =>
            proveedor.CreateProtector(Proposito).ToTimeLimitedDataProtector();
    }
}
