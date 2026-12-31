// Mini-apps instalables (Stock, Movimientos, Elaborados, Punto de venta, Punto de expendio, Existencia): interruptor de configuracion y carpeta de
// cada una. Se instalan desde Utilidades (utilidades-instalar-apps.js), que le pasa al navegador la ficha de la app (wwwroot/manifest-*.json); por
// eso las pantallas enlazan SIEMPRE el manifest general y Chrome, por su cuenta, solo ofrece instalar CarniSys. Ver docs/DECISIONS.md (2026-12-31).
namespace WebCore.Helpers
{
    public static class MiniAppsPwa
    {
        // true (por defecto) = Utilidades ofrece instalarlas. "Pwa:MiniAppsInstalables"=false en App.config las oculta; las ya instaladas siguen andando.
        public static bool Instalables => LeerBool("Pwa:MiniAppsInstalables", true);

        // Carpeta (scope) de la mini-app a la que pertenece la pantalla, o null si no es de ninguna. La usa app-instalada.js para que la app instalada
        // funcione sin menu y solo con sus enlaces; en la app general no hace nada. controlador / accion: los de la ruta, en cualquier mayuscula.
        public static string? CarpetaScope(string? controlador, string? accion)
        {
            var a = (accion ?? "").ToLowerInvariant();
            return (controlador ?? "").ToLowerInvariant() switch
            {
                "stock" => "Stock",
                "movimientos" => "Movimientos",
                "elaborados" => "Elaborados",
                "ventas" when a == "pos" => "Ventas",
                "puntosexpendio" when a == "pos" => "PuntosExpendio",
                _ => null
            };
        }

        private static bool LeerBool(string clave, bool porDefecto)
        {
            string valor = (System.Configuration.ConfigurationManager.AppSettings[clave] ?? "").Trim();
            if (valor.Length == 0) return porDefecto;
            return string.Equals(valor, "true", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
