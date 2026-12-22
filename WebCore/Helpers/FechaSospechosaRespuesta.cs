using System.Globalization;

namespace WebCore.Helpers
{
    // Arma la respuesta JSON "la fecha esta a un mes o mas de hoy, confirmala" (regla: Negocio/FechaSospechosa.cs). La muestra
    // wwwroot/Scripts/app/fecha-sospechosa-confirm.js. Mismo mecanismo que CajaCerradaRespuesta. Ver docs/DECISIONS.md (2026-12-21).
    public static class FechaSospechosaRespuesta
    {
        // null = no hay nada que confirmar. fechaAnterior: la que ya tenia el registro (null en un alta); si no cambio, no se avisa.
        // fechaConfirmada: la que el usuario ya acepto; solo vale para esa misma fecha.
        public static object? SiHaceFalta(DateTime fecha, DateTime? fechaAnterior, DateTime? fechaConfirmada, DateTime hoy)
        {
            // Sin fecha legible: lo rechaza la validación del formulario.
            if (fecha == default) return null;
            if (fechaAnterior?.Date == fecha.Date || fechaConfirmada?.Date == fecha.Date) return null;
            if (!Negocio.FechaSospechosa.Es(fecha, hoy)) return null;

            return new
            {
                ok = false,
                requiereConfirmacion = true,
                tipoConfirmacion = "fechaSospechosa",
                fecha = fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                mensaje = "Pusiste " + Texto(fecha) + " y hoy es " + Texto(hoy) + ". ¿Es correcto?"
            };
        }

        private static string Texto(DateTime fecha) => fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    }
}
