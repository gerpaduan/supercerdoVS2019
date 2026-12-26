// Configuracion de las reglas de tara de balanza (2026-12-07, reglas 2026-12-09; ver docs/DECISIONS.md "Taras de balanza"), leida
// de App.config (appSettings, claves "BalanzaTara:*"). El aviso al vendedor (ambar, Espacio o "Registrar igual") funciona con
// cualquier motor; el registro para el admin (tablas ventataraepisodio/ventataralinea, Actividades) solo existe en Postgres.
using System;
using System.Globalization;

namespace WebCore.Helpers
{
    public static class BalanzaTaraSettings
    {
        private const int TaraMinimaGramosDefault = 5;       // un paso de la Systel: cuentan las bolsas livianas (2026-12-09)
        private const int VentanaTaraSegundosDefault = 60;   // pedido del usuario (2026-12-09)
        private const int MinutosTaraRecordadaDefault = 15;

        // Aviso al vendedor en el POS cuando el producto rompe una regla de tara (y el aviso informativo de la tara guardada).
        public static bool AvisoHabilitado => LeerBool("BalanzaTara:AvisoHabilitado", true);

        // Registro silencioso para el admin. Solo Postgres (mismo criterio que "producto sin agregar").
        public static bool RegistroHabilitado =>
            PosBorradorSettings.SoportaNotificaciones && LeerBool("BalanzaTara:RegistroHabilitado", true);

        // Por debajo de este peso (en gramos) una tara se toma como ruido de la balanza.
        public static int TaraMinimaGramos => LeerEntero("BalanzaTara:TaraMinimaGramos", TaraMinimaGramosDefault, 5, 500);

        // Ventana de la tara: pasado este tiempo desde que se taro (o desde que se movio la bolsa) el producto advierte; una bolsa
        // levantada y vuelta a apoyar dentro de este tiempo reinicia el reloj.
        public static int VentanaTaraSegundos => LeerEntero("BalanzaTara:VentanaTaraSegundos", VentanaTaraSegundosDefault, 10, 600);

        // Cuanto recuerda la pestana del POS la tara guardada despues de recargar (sessionStorage).
        public static int MinutosTaraRecordada => LeerEntero("BalanzaTara:MinutosTaraRecordada", MinutosTaraRecordadaDefault, 1, 240);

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

        // Primer dia completo con la tara guardada en cada linea en todos los servidores (se publico entre el 2026-12-10 y el
        // 2026-12-11). Antes de esa fecha una linea sin tara puede ser "no se guardaba".
        private static readonly DateTime FechaInicioTaraLinea = new DateTime(2026, 12, 12);

        // En una venta de esta fecha, una linea de balanza sin tarakg quiere decir "se peso sin tara". Con el detector apagado el
        // POS no guarda taras: no se puede afirmar.
        public static bool SinTaraConfiable(DateTime fechaVenta)
        {
            return AvisoHabilitado && fechaVenta >= FechaInicioTaraLinea && MarcaBalanzaConfiable(fechaVenta);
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
