// Mini-apps instalables (Stock, Movimientos, Elaborados, Punto de venta, Punto de expendio, Existencia): interruptor de configuracion y eleccion
// del manifest de cada pantalla. Desde 2026-12-20 estan OCULTAS por defecto (App.config, clave "Pwa:MiniAppsInstalables", default false): con la
// app general CarniSys instalada, Chrome no deja instalar las mini-apps (su scope "./" cubre las carpetas de todas), asi que ofrecerlas confundia
// al usuario. El codigo de las mini-apps queda entero para volver a usarlas prendiendo la clave. Ver docs/DECISIONS.md (2026-12-20 (c)).
namespace WebCore.Helpers
{
    public static class MiniAppsPwa
    {
        public const string ManifestGeneral = "manifest.json";

        // true = se ofrecen las mini-apps (tarjeta de Utilidades, paginas InstalarApp y manifest propio en cada pantalla). Por defecto false.
        public static bool Instalables => LeerBool("Pwa:MiniAppsInstalables", false);

        // Manifest que enlaza la pantalla y carpeta (scope) de su mini-app.
        // - CarpetaScope se devuelve SIEMPRE (con el interruptor apagado tambien): app-instalada.js la usa para que las mini-apps que ya estan
        //   instaladas en alguna PC sigan funcionando como hasta ahora (sin menu, enlaces de la propia app). En la app general no hace nada.
        // - Manifest: el de la mini-app solo si estan prendidas; si no, el general, asi Chrome solo ofrece instalar CarniSys.
        // controlador / accion: los de la ruta, en cualquier mayuscula.
        public static (string Manifest, string? CarpetaScope) Elegir(string? controlador, string? accion, bool instalables)
        {
            var c = (controlador ?? "").ToLowerInvariant();
            var a = (accion ?? "").ToLowerInvariant();
            (string Manifest, string Carpeta)? miniApp = c switch
            {
                "stock" => ("manifest-stock.json", "Stock"),
                "movimientos" => ("manifest-movimientos.json", "Movimientos"),
                "elaborados" => ("manifest-elaborados.json", "Elaborados"),
                "ventas" when a == "pos" => ("manifest-pos.json", "Ventas"),
                "puntosexpendio" when a == "pos" => ("manifest-expendio.json", "PuntosExpendio"),
                _ => null
            };
            if (miniApp == null) return (ManifestGeneral, null);
            return (instalables ? miniApp.Value.Manifest : ManifestGeneral, miniApp.Value.Carpeta);
        }

        // Manifest de una ventana que pide uno propio (ViewBag.ManifestVentana, hoy Existencia por sucursal): el pedido solo si estan prendidas.
        public static string ManifestDeVentana(string manifestPedido, bool instalables)
        {
            return instalables && !string.IsNullOrWhiteSpace(manifestPedido) ? manifestPedido : ManifestGeneral;
        }

        private static bool LeerBool(string clave, bool porDefecto)
        {
            string valor = (System.Configuration.ConfigurationManager.AppSettings[clave] ?? "").Trim();
            if (valor.Length == 0) return porDefecto;
            return string.Equals(valor, "true", System.StringComparison.OrdinalIgnoreCase);
        }
    }
}
