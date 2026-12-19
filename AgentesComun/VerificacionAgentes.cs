// Los agentes (net472, C# 7.3) no conocen las anotaciones de nulabilidad; WebCore.Tests (net10, Nullable=enable) compila este
// archivo para los tests y sin esto lo llenaba de avisos.
#if NETCOREAPP
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Security.Cryptography;

namespace CarniSys.Agentes.Comun
{
    // Datos publicados junto a cada .exe de agente (<Agente>.json, lo escriben scripts/publicar-agente-*.ps1).
    [DataContract]
    internal sealed class ManifiestoAgente
    {
        [DataMember(Name = "version")] public string Version { get; set; }
        [DataMember(Name = "sha256")] public string Sha256 { get; set; }
        [DataMember(Name = "firma")] public string Firma { get; set; }
        [DataMember(Name = "tamano")] public long Tamano { get; set; }
        [DataMember(Name = "fecha")] public string Fecha { get; set; }
    }

    // Reglas de seguridad para que un agente baje y ejecute un .exe (actualizarse o instalar al otro agente), 2026-12-19.
    // Sin E/S ni procesos: logica pura, enlazada tambien en WebCore.Tests (VerificacionAgentesTests) para probarla.
    // Antes vivia en Carnisys.Balanza.Agent/Actualizador.cs (2026-11-20). Detalle: docs/06-datos-e-integraciones/balanzas-e-impresoras.md.
    internal static class VerificacionAgentes
    {
        // Clave PUBLICA (RSA-2048, SHA-256) con la que los dos agentes verifican lo que bajan. La privada NO esta en el repo: vive en
        // ~/hosts/carnisys-balanza-firma.env y la usan scripts/publicar-agente-balanza.ps1 y publicar-agente-impresion.ps1.
        // Es la misma clave para los dos agentes (decision del usuario, 2026-12-19; ver docs/DECISIONS.md).
        // Rotar la clave = generar un par nuevo, cambiar esta constante, publicar agentes nuevos firmados con la clave VIEJA (que los
        // instalan) y recien despues firmar con la nueva.
        public const string ClavePublicaXml = "<RSAKeyValue><Modulus>re15+9i1BQmV0VovYWaOkIHhbyllEvf+E9NJjsNMv9KcEA0XeByk+MYTwL1n4pgXka/HSKSHezC+KPcECX1y1yEwCtcnN+vIB7SnN+ADXXWsl3fFSJ/kqtFSVtXAh8hbFHrIixiYOQXczgCoa05Yc37Gj6W7PtZS1KhfjpsqLkhZydR8oqA+5hEFKvPBeO//7Bpn2LFBVXlj1kFWJb5zd62kmpKFyyhcl+9nzDvL1ya99cQH3crwx4Qgi63WfD92ABGemo02vOPbBuGo/bOYBJEC2jJscgo5fAEKTQo4BZmWFB3Ar0I4Lb5gbtCX7SgDXuhBpLd0vJypZBBYdTsVHQ==</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

        // Sitios desde los que la web puede pedirle a un agente que baje algo (Origin del navegador). Las instalaciones en red local
        // (Servidor SM, San Lorenzo) se agregan a mano en el config.json de cada agente ("actualizacion.origenesPermitidos").
        public static readonly string[] OrigenesPorDefecto = { "https://carnisys.com", "https://www.carnisys.com" };

        // Origen del que se baja: https (o http solo si es la propia PC) y presente en la lista permitida. Sin Origin (pedido que no
        // viene de un navegador) se usa el primero de la lista. La URL de descarga nunca viene en el pedido: sale de este origen.
        public static bool ResolverOrigen(string origenPedido, IEnumerable<string> permitidosConfig, out string origen, out string motivo)
        {
            origen = null;
            motivo = null;
            List<string> permitidos = (permitidosConfig ?? Enumerable.Empty<string>())
                .Select(NormalizarOrigen)
                .Where(o => o != null)
                .ToList();
            if (permitidos.Count == 0)
            {
                motivo = "No hay orígenes de actualización configurados.";
                return false;
            }

            string candidato = string.IsNullOrWhiteSpace(origenPedido) ? permitidos[0] : NormalizarOrigen(origenPedido);
            if (candidato == null || !permitidos.Contains(candidato))
            {
                motivo = "Este sitio no está autorizado para instalar o actualizar agentes.";
                return false;
            }

            Uri uri = new Uri(candidato);
            if (!uri.IsLoopback && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                motivo = "Solo se acepta por HTTPS.";
                return false;
            }

            origen = candidato;
            return true;
        }

        // "https://Carnisys.com/ruta" -> "https://carnisys.com" (esquema + autoridad en minusculas); null si no es http(s) valido.
        public static string NormalizarOrigen(string texto)
        {
            Uri uri;
            if (string.IsNullOrWhiteSpace(texto) || !Uri.TryCreate(texto.Trim(), UriKind.Absolute, out uri))
            {
                return null;
            }

            if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            {
                return null;
            }

            return uri.GetLeftPart(UriPartial.Authority).ToLowerInvariant();
        }

        // Integridad (tamano y SHA-256 del manifiesto) y autenticidad (firma RSA con SHA-256 sobre los bytes del .exe). El manifiesto
        // no esta firmado: lo que da seguridad es la firma, que solo puede producir quien tiene la clave privada.
        public static bool Verificar(byte[] datos, ManifiestoAgente manifiesto, string clavePublicaXml, out string error)
        {
            error = null;
            if (datos == null || datos.Length == 0 || manifiesto == null)
            {
                error = "No hay archivo para verificar.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(manifiesto.Sha256) || string.IsNullOrWhiteSpace(manifiesto.Firma))
            {
                error = "El servidor no publicó la firma de esta versión.";
                return false;
            }

            if (manifiesto.Tamano > 0 && manifiesto.Tamano != datos.Length)
            {
                error = "El archivo descargado está incompleto.";
                return false;
            }

            string hash;
            using (var sha = SHA256.Create())
            {
                hash = BitConverter.ToString(sha.ComputeHash(datos)).Replace("-", string.Empty).ToLowerInvariant();
            }

            if (!string.Equals(hash, manifiesto.Sha256.Trim().ToLowerInvariant(), StringComparison.Ordinal))
            {
                error = "El archivo descargado no coincide con el publicado (hash distinto).";
                return false;
            }

            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                using (var sha = SHA256.Create())
                {
                    rsa.FromXmlString(clavePublicaXml);
                    byte[] firma = Convert.FromBase64String(manifiesto.Firma);
                    if (!rsa.VerifyData(datos, sha, firma))
                    {
                        error = "La firma del archivo no es válida: no se instala.";
                        return false;
                    }
                }
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException)
            {
                error = "No se pudo verificar la firma del archivo: " + ex.Message;
                return false;
            }

            return true;
        }

        // "2.3" / "2.3.0" / "2.3.0.0" -> 2.3.0.0 (la misma version escrita distinto compara igual); null si no es una version.
        public static Version ParsearVersion(string texto)
        {
            Version v;
            if (!Version.TryParse((texto ?? string.Empty).Trim(), out v))
            {
                return null;
            }

            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        // Se instala solo si lo bajado es mas nuevo que lo instalado (instalada null = no hay nada instalado: vale cualquier version).
        // Evita que un servidor sirva un agente viejo firmado para volver atras una PC.
        public static bool EsMasNueva(Version bajada, Version instalada)
        {
            return bajada != null && (instalada == null || bajada > instalada);
        }
    }
}
