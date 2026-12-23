// Control de precios del punto de expendio (2026-12-23, ver docs/DECISIONS.md "Precios y autorizacion en el punto de
// expendio"). Cambiar el precio de un item exige el permiso de bonificar (o la autorizacion de otro usuario); esto decide si
// el precio que manda el navegador ES un cambio. No lo es si coincide con la lista, con lo que el servidor le informo a esta
// sesion al buscar el producto (etiqueta de balanza con precio, codigo generico, lista de hace un rato) o con lo que el
// expendio que se modifica ya tenia guardado.
using System.Globalization;

namespace WebCore.Helpers
{
    public static class PrecioExpendio
    {
        // El navegador redondea a 2 decimales.
        private const double Tolerancia = 0.011;
        private const string ClaveSession = "PreciosInformadosExpendio";
        // Precios recordados por sesion: alcanza para varios expendios seguidos sin que la sesion crezca sin limite.
        private const int MaximoRecordados = 300;

        public static bool SinCambio(float precio, float precioLista, IEnumerable<float> preciosAceptados)
        {
            if (Iguales(precio, precioLista)) return true;
            return preciosAceptados != null && preciosAceptados.Any(p => Iguales(precio, p));
        }

        // Agrega "idCorte:precio" al estado. Los mas viejos se descartan al pasar el maximo.
        public static string Recordar(string estado, int idCorte, float precio)
        {
            string entrada = idCorte.ToString(CultureInfo.InvariantCulture) + ":" + precio.ToString("R", CultureInfo.InvariantCulture);
            var entradas = (estado ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Where(e => e != entrada).ToList();
            entradas.Add(entrada);
            return string.Join(";", entradas.Skip(Math.Max(0, entradas.Count - MaximoRecordados)));
        }

        // Una entrada ilegible se ignora: nunca habilita un precio.
        public static List<float> Recordados(string estado, int idCorte)
        {
            string prefijo = idCorte.ToString(CultureInfo.InvariantCulture) + ":";
            var precios = new List<float>();
            foreach (var entrada in (estado ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
                if (entrada.StartsWith(prefijo, StringComparison.Ordinal)
                    && float.TryParse(entrada.AsSpan(prefijo.Length), NumberStyles.Float, CultureInfo.InvariantCulture, out float precio))
                    precios.Add(precio);
            return precios;
        }

        public static void Recordar(ISession session, int idCorte, float precio) =>
            session.SetString(ClaveSession, Recordar(session.GetString(ClaveSession) ?? "", idCorte, precio));

        public static List<float> Recordados(ISession session, int idCorte) =>
            Recordados(session.GetString(ClaveSession) ?? "", idCorte);

        public static bool Iguales(float a, float b)
        {
            if (!float.IsFinite(a) || !float.IsFinite(b)) return false;
            return Math.Abs((double)a - b) <= Math.Max(Tolerancia, Math.Abs((double)b) * 1e-6);
        }
    }
}
