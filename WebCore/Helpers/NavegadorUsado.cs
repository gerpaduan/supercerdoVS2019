// Navegador y sistema de quien hace el pedido, en palabras ("Chrome en Windows"), a partir del User-Agent. Sirve para
// reconocer la misma PC y nombrarla en un aviso (Negocio.PosInstalacion); no es un dato confiable ni decide permisos.
namespace WebCore.Helpers
{
    public static class NavegadorUsado
    {
        public static string Describir(string? userAgent)
        {
            string ua = userAgent ?? "";
            return Navegador(ua) + " en " + Sistema(ua);
        }

        // El orden importa: Edge y Opera tambien dicen "Chrome", y Chrome tambien dice "Safari".
        private static string Navegador(string ua)
        {
            if (Tiene(ua, "Edg")) return "Edge";
            if (Tiene(ua, "OPR/")) return "Opera";
            if (Tiene(ua, "SamsungBrowser")) return "Samsung Internet";
            if (Tiene(ua, "Firefox/") || Tiene(ua, "FxiOS")) return "Firefox";
            if (Tiene(ua, "Chrome/") || Tiene(ua, "CriOS")) return "Chrome";
            return Tiene(ua, "Safari/") ? "Safari" : "otro navegador";
        }

        // Android tambien dice "Linux", y iPhone tambien dice "Mac OS X".
        private static string Sistema(string ua)
        {
            if (Tiene(ua, "Windows")) return "Windows";
            if (Tiene(ua, "Android")) return "Android";
            if (Tiene(ua, "iPhone")) return "iPhone";
            if (Tiene(ua, "iPad")) return "iPad";
            if (Tiene(ua, "Mac OS X")) return "Mac";
            return Tiene(ua, "Linux") ? "Linux" : "otro sistema";
        }

        private static bool Tiene(string ua, string texto) => ua.Contains(texto, System.StringComparison.Ordinal);
    }
}
