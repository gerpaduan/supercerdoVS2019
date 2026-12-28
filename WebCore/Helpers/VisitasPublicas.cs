// Lado del visitante de "Visitas y publicidad": las dos cookies que usa la medicion y si rige en este servidor (Postgres con la
// migracion 20261230). Ninguna cookie dice quien es el visitante. Ver docs/DECISIONS.md "Visitas y publicidad".
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using WebCore.Infrastructure;

namespace WebCore.Helpers
{
    public static class VisitasPublicas
    {
        // Numero al azar para no contar dos veces el mismo equipo. Dura lo que un mes: la clave de la base tambien cambia por mes.
        private const string CookieDispositivo = "cs_visita";
        private static readonly TimeSpan DuracionDispositivo = TimeSpan.FromDays(31);

        // Comprobante desde el que toco la publicidad (el hash, no el codigo): sirve para saber que comercio trajo la visita.
        private const string CookieComprobante = "cs_visita_de";
        private static readonly TimeSpan DuracionComprobante = TimeSpan.FromMinutes(30);

        private static readonly PosOfflineDisponibilidad.Cache _cache = new PosOfflineDisponibilidad.Cache();

        // null si aca no se mide.
        public static Contratos.IVisitaWebRepository? Repositorio()
        {
            var repositorio = NegocioFactory.CrearVisitaWebRepository();
            return repositorio != null && _cache.TablaDisponible(repositorio.TablaDisponible, DateTime.UtcNow) ? repositorio : null;
        }

        public static string? LeerDispositivo(HttpContext contexto)
        {
            string? valor = contexto.Request.Cookies[CookieDispositivo];
            return valor != null && Regex.IsMatch(valor, "^[0-9A-F]{32}$") ? valor : null;
        }

        public static string AsegurarDispositivo(HttpContext contexto)
        {
            string? actual = LeerDispositivo(contexto);
            if (actual != null) return actual;
            string nuevo = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
            contexto.Response.Cookies.Append(CookieDispositivo, nuevo, Opciones(contexto, DuracionDispositivo));
            return nuevo;
        }

        public static void RecordarComprobante(HttpContext contexto, string codigoHash) =>
            contexto.Response.Cookies.Append(CookieComprobante, codigoHash, Opciones(contexto, DuracionComprobante));

        public static string? LeerComprobante(HttpContext contexto)
        {
            string? valor = contexto.Request.Cookies[CookieComprobante];
            return valor != null && Regex.IsMatch(valor, "^[0-9a-f]{64}$") ? valor : null;
        }

        // Este equipo ya abrio alguna vez el ingreso al sistema: es de un cliente (o de la casa), no alguien que recien llega.
        public static bool UsaElSistema(HttpContext contexto) =>
            contexto.Request.Cookies.ContainsKey(DispositivoNavegador.CookieToken)
            || contexto.Request.Cookies.ContainsKey(LoginCelularCookies.CookieUltimoUsuario);

        private static CookieOptions Opciones(HttpContext contexto, TimeSpan duracion) => new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = contexto.Request.IsHttps,
            MaxAge = duracion,
            Path = contexto.Request.PathBase.HasValue ? contexto.Request.PathBase.Value : "/"
        };
    }
}
