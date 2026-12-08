// Configuracion de la deteccion de taras de balanza (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"), leida de App.config
// (appSettings, claves "BalanzaTara:*"). El aviso al vendedor (borde rojo, pitido, doble Enter) funciona con cualquier motor; el
// registro para el admin (tablas ventataraepisodio/ventataralinea, Actividades) solo existe en Postgres.
using System;
using System.Globalization;

namespace WebCore.Helpers
{
    public static class BalanzaTaraSettings
    {
        private const int TaraMinimaGramosDefault = 20;
        private const int PausaCeroMsDefault = 500;          // confirmado por el usuario (2026-12-07)
        private const int MinutosRetroactivosDefault = 10;
        private const int MinutosHistorialDefault = 15;

        // Aviso al vendedor en el POS cuando el peso cruza de negativo a positivo sin quedarse en cero.
        public static bool AvisoHabilitado => LeerBool("BalanzaTara:AvisoHabilitado", true);

        // Registro silencioso para el admin. Solo Postgres (mismo criterio que "producto sin agregar").
        public static bool RegistroHabilitado =>
            PosBorradorSettings.SoportaNotificaciones && LeerBool("BalanzaTara:RegistroHabilitado", true);

        // Por debajo de este peso (en gramos) una lectura negativa o una tara se toma como ruido de la balanza.
        public static int TaraMinimaGramos => LeerEntero("BalanzaTara:TaraMinimaGramos", TaraMinimaGramosDefault, 5, 500);

        // Milisegundos seguidos en cero que cierran la tara (se repuso lo tarado o se borro la tara).
        public static int PausaCeroMs => LeerEntero("BalanzaTara:PausaCeroMs", PausaCeroMsDefault, 200, 5000);

        // Si no se vio el momento de la tara, cuantos minutos hacia atras se revisan las lineas pesadas al aparecer el negativo.
        public static int MinutosRetroactivos => LeerEntero("BalanzaTara:MinutosRetroactivos", MinutosRetroactivosDefault, 1, 120);

        // Cuanto recuerda el POS de taras y lineas pesadas (en memoria del navegador).
        public static int MinutosHistorial => LeerEntero("BalanzaTara:MinutosHistorial", MinutosHistorialDefault, 2, 240);

        // Desde que fecha lineaventa.pesobalanza / lineaexpendio.pesobalanza dicen de verdad si el peso salio de la balanza.
        // Antes el POS de Ventas siempre guardaba false y Expendios guardaba "producto pesable": esas lineas no muestran el
        // icono verde/gris ni entran en el filtro "Peso". Sin la clave (formato yyyy-MM-dd) no se muestra en ninguna venta vieja:
        // al desplegar hay que cargarla con la fecha del despliegue (ver docs/07-operacion-y-soporte/despliegue-y-publicacion.md).
        public static DateTime? FechaInicioMarcaBalanza
        {
            get
            {
                string valor = Leer("BalanzaTara:FechaInicioMarcaBalanza").Trim();
                return DateTime.TryParseExact(valor, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha)
                    ? fecha
                    : (DateTime?)null;
            }
        }

        // La linea de una venta de esta fecha tiene el dato de origen del peso confiable.
        public static bool MarcaBalanzaConfiable(DateTime fechaVenta)
        {
            DateTime? desde = FechaInicioMarcaBalanza;
            return desde.HasValue && fechaVenta >= desde.Value;
        }

        private static string Leer(string clave)
        {
            return System.Configuration.ConfigurationManager.AppSettings[clave] ?? "";
        }

        private static bool LeerBool(string clave, bool porDefecto)
        {
            string valor = Leer(clave).Trim();
            if (valor.Length == 0) return porDefecto;
            return string.Equals(valor, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static int LeerEntero(string clave, int porDefecto, int min, int max)
        {
            if (!int.TryParse(Leer(clave).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor))
                return porDefecto;
            if (valor < min) return min;
            if (valor > max) return max;
            return valor;
        }
    }
}
