// "Volver" a la pantalla desde donde se abrio un registro (2026-12-27, docs/DECISIONS.md "Volver al origen").
// Quien abre un registro manda su propia direccion en returnUrl; aca se valida y se le pone nombre para el boton.
// Sin dependencias: lo usan los controllers de Ventas, Finanzas, Movimientos y Elaborados y sus vistas.
using System;
using System.Text;

namespace WebCore.Helpers
{
    public static class VolverAlOrigen
    {
        // Devuelve la ruta a la que se puede volver, o "" si no vino o no es de este sistema (el navegador es input hostil: una
        // direccion externa en returnUrl mandaria a la persona a otro sitio desde un boton propio).
        // Acepta tambien la ruta en base64, que es como la mandaban los links viejos de Finanzas y Ventas.
        public static string Normalizar(string? returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl)) return "";
            if (EsRutaLocal(returnUrl)) return returnUrl;

            var bytes = new byte[returnUrl.Length];
            if (!Convert.TryFromBase64String(returnUrl, bytes, out int cantidad)) return "";

            string decodificada = Encoding.UTF8.GetString(bytes, 0, cantidad);
            return EsRutaLocal(decodificada) ? decodificada : "";
        }

        // Mismo criterio que IUrlHelper.IsLocalUrl para rutas "/...": "//host" y "/\host" son otro sitio, y los caracteres de control
        // se rechazan porque el navegador los descarta (una barra, un tab y otra barra terminan siendo "//").
        private static bool EsRutaLocal(string ruta)
        {
            if (ruta.Length == 0 || ruta[0] != '/') return false;
            if (ruta.Length > 1 && (ruta[1] == '/' || ruta[1] == '\\')) return false;
            foreach (char c in ruta)
                if (char.IsControl(c)) return false;
            return true;
        }

        // Complemento del boton Volver segun el origen: "al tablero", "a la cuenta corriente", o "" (el boton queda como siempre).
        public static string Destino(string? ruta)
        {
            if (string.IsNullOrEmpty(ruta)) return "";

            int corte = ruta.IndexOfAny(new[] { '?', '#' });
            string camino = (corte >= 0 ? ruta.Substring(0, corte) : ruta).TrimEnd('/');

            if (camino.EndsWith("/Home/Index", StringComparison.OrdinalIgnoreCase)
                || camino.EndsWith("/Home", StringComparison.OrdinalIgnoreCase)) return "al tablero";
            if (camino.EndsWith("/Finanzas/CtaCtePersona", StringComparison.OrdinalIgnoreCase)) return "a la cuenta corriente";
            return "";
        }
    }
}
