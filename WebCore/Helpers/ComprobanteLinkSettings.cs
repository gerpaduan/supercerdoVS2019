// Comprobante por WhatsApp (2026-12-27): configuracion (App.config, claves "ComprobantesLink:*") y si la funcion rige en este
// servidor. Necesita Postgres y la tabla de la migracion 20261229; sin eso queda apagada sola y todo lo demas sigue igual.
// Ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga".
using System;
using System.Globalization;
using System.Net;
using Utilidades;
using WebCore.Infrastructure;

namespace WebCore.Helpers
{
    public static class ComprobanteLinkSettings
    {
        private const int DiasVigenciaDefault = 30;

        // Freno de emergencia: apaga el envio. Los links ya enviados siguen funcionando hasta que vencen.
        private static bool Habilitado =>
            !string.Equals(Leer("ComprobantesLink:Habilitado"), "false", StringComparison.OrdinalIgnoreCase);

        public static int DiasVigencia =>
            int.TryParse(Leer("ComprobantesLink:DiasVigencia"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dias)
                ? Math.Clamp(dias, 1, 365)
                : DiasVigenciaDefault;

        // Direccion de internet del sistema, con su subcarpeta si la tiene ("https://carnisys.com"). Vacia: la que se esta usando.
        // Hace falta donde las PC entran por la direccion de la red del local, que el cliente no puede abrir.
        public static string UrlPublica => Leer("ComprobantesLink:UrlPublica").TrimEnd('/');

        // La tabla se vuelve a mirar cada pocos minutos hasta que aparece: al correr la migracion no hace falta reiniciar.
        private static readonly PosOfflineDisponibilidad.Cache _cache = new PosOfflineDisponibilidad.Cache();

        public static bool Disponible(IEmpresaContext empresa)
        {
            if (!NegocioFactory.UsarPostgres || !Habilitado) return false;
            return _cache.TablaDisponible(
                () => NegocioFactory.CrearComprobanteLinkRepository(empresa).TablaDisponible(), DateTime.UtcNow);
        }

        // true si la direccion solo se abre desde la PC o la red del local: el cliente no podria descargar nada.
        public static bool EsDireccionLocal(string host)
        {
            host = (host ?? "").Trim('[', ']');
            if (!IPAddress.TryParse(host, out var ip))
                return !host.Contains('.') || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal;
            byte[] b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 169 && b[1] == 254);
        }

        private static string Leer(string clave)
        {
            return (System.Configuration.ConfigurationManager.AppSettings[clave] ?? "").Trim();
        }
    }
}
