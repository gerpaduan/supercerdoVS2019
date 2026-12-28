using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace Negocio
{
    // Reglas de la medicion de visitas a la pagina de presentacion: de donde vino cada una y que no es una persona.
    // Todo lo que entra viene de afuera (direccion, sitio anterior, navegador): lo que no se reconoce cae en "directo".
    // Ver docs/DECISIONS.md "Visitas y publicidad".
    public static class VisitaWeb
    {
        public const string Directo = "directo";
        public const string Factura = "factura";
        private const int LargoSitio = 100;

        // Lugares donde se publica, con su link propio (carnisys.com/?o=<clave>). Agregar uno aca alcanza para que aparezca en la pantalla.
        public static readonly IReadOnlyList<KeyValuePair<string, string>> Publicidad = new[]
        {
            new KeyValuePair<string, string>("instagram", "Instagram"),
            new KeyValuePair<string, string>("facebook", "Facebook"),
            new KeyValuePair<string, string>("whatsapp", "WhatsApp (estado o mensaje)"),
            new KeyValuePair<string, string>("qr", "QR impreso"),
            new KeyValuePair<string, string>("google", "Google")
        };

        // Buscadores y redes que se reconocen por el sitio anterior, sin link propio.
        private static readonly KeyValuePair<string, Regex>[] Sitios =
        {
            Sitio("google", @"(^|\.)google\.[a-z]{2,3}(\.[a-z]{2})?$|^com\.google\.android\."),
            Sitio("instagram", @"(^|\.)instagram\.com$"),
            Sitio("facebook", @"(^|\.)(facebook\.com|fb\.com|fb\.me)$"),
            Sitio("whatsapp", @"(^|\.)(whatsapp\.com|wa\.me)$")
        };

        private static readonly Regex Robot = new Regex(
            @"bot|crawl|spider|slurp|preview|facebookexternalhit|whatsapp/|headless|lighthouse|curl/|wget/|python|java/|okhttp|monitor",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // marca: el "o" del link. sitioAnterior: direccion completa que informa el navegador. hostPropio: el de esta pagina.
        // Manda el link propio; si no, el sitio anterior; si no se sabe, directo.
        public static string Origen(string marca, string sitioAnterior, string hostPropio)
        {
            marca = (marca ?? "").Trim().ToLowerInvariant();
            if (marca == Factura || Publicidad.Any(p => p.Key == marca)) return marca;

            if (!Uri.TryCreate(sitioAnterior, UriKind.Absolute, out var direccion)) return Directo;
            string host = direccion.Host.ToLowerInvariant();
            if (host.StartsWith("www.", StringComparison.Ordinal)) host = host.Substring(4);
            string propio = (hostPropio ?? "").ToLowerInvariant();
            if (propio.StartsWith("www.", StringComparison.Ordinal)) propio = propio.Substring(4);
            if (host == "" || host == propio || host.Length > LargoSitio) return Directo;

            string conocido = Sitios.Where(s => s.Value.IsMatch(host)).Select(s => s.Key).FirstOrDefault();
            if (conocido != null) return conocido;
            // Otro sitio: se guarda solo su nombre, nunca la direccion completa.
            return Regex.IsMatch(host, @"^[a-z0-9-]+(\.[a-z0-9-]+)+$") ? host : Directo;
        }

        public static bool EsRobot(string navegador) => string.IsNullOrWhiteSpace(navegador) || Robot.IsMatch(navegador);

        // IP en su forma simple ("::ffff:1.2.3.4" = "1.2.3.4"). null si no se conoce: esa visita no se cuenta.
        public static string NormalizarIp(string ip)
        {
            if (!IPAddress.TryParse(ip, out var direccion)) return null;
            if (direccion.IsIPv4MappedToIPv6) direccion = direccion.MapToIPv4();
            string texto = direccion.ToString();
            int zona = texto.IndexOf('%');
            return zona < 0 ? texto : texto.Substring(0, zona);
        }

        // Como se lee en la pantalla.
        public static string NombreOrigen(string origen)
        {
            if (origen == Directo) return "Directo";
            if (origen == Factura) return "Comprobante enviado";
            return Publicidad.Where(p => p.Key == origen).Select(p => p.Value).FirstOrDefault() ?? origen;
        }

        private static KeyValuePair<string, Regex> Sitio(string clave, string patron) =>
            new KeyValuePair<string, Regex>(clave, new Regex(patron, RegexOptions.CultureInvariant));
    }
}
