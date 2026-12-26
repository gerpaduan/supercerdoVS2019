// Historial de pesadas de la balanza (2026-12-26): configuracion (App.config, claves "Pesadas:*") y si la funcion rige en este
// servidor. Necesita Postgres y las tablas de la migracion 20261227; sin eso queda apagada sola y todo lo demas sigue igual.
// Ver docs/DECISIONS.md "Historial de pesadas".
using System;
using System.Globalization;
using Utilidades;
using WebCore.Infrastructure;

namespace WebCore.Helpers
{
    public static class PesadasSettings
    {
        private const int DiasRetencionDefault = 60;
        private const int SegundosSubidaDefault = 60;

        // Freno de emergencia.
        private static bool Habilitado =>
            !string.Equals(Leer("Pesadas:Habilitado"), "false", StringComparison.OrdinalIgnoreCase);

        // Dias que se conservan. El agente guarda 60 en la PC.
        public static int DiasRetencion => LeerEntero("Pesadas:DiasRetencion", DiasRetencionDefault, 7, 365);

        // Cada cuanto el POS le pide las pesadas al agente y las sube.
        public static int SegundosSubida => LeerEntero("Pesadas:SegundosSubida", SegundosSubidaDefault, 15, 3600);

        // Las tablas se vuelven a mirar cada pocos minutos hasta que aparecen: al correr la migracion no hace falta reiniciar.
        private static readonly PosOfflineDisponibilidad.Cache _cache = new PosOfflineDisponibilidad.Cache();

        public static bool Disponible(IEmpresaContext empresa)
        {
            if (!NegocioFactory.UsarPostgres || !Habilitado) return false;
            return _cache.TablaDisponible(
                () => NegocioFactory.CrearPesadaBalanzaRepository(empresa).TablaDisponible(), DateTime.UtcNow);
        }

        private static string Leer(string clave)
        {
            return (System.Configuration.ConfigurationManager.AppSettings[clave] ?? "").Trim();
        }

        private static int LeerEntero(string clave, int porDefecto, int min, int max)
        {
            return int.TryParse(Leer(clave), NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor)
                ? Math.Clamp(valor, min, max)
                : porDefecto;
        }
    }
}
