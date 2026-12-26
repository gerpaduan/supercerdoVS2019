// Lectura de la apertura que el encargado cambia al modificar un cierre de caja (campo datetime-local, al minuto).
using System;
using System.Globalization;

namespace WebCore.Helpers
{
    public static class AperturaCajaParser
    {
        // Formato del campo datetime-local, el mismo con el que se le manda el valor actual.
        public const string Formato = "yyyy-MM-ddTHH:mm";
        // Algunos navegadores agregan los segundos.
        private static readonly string[] FormatosAceptados = { Formato, "yyyy-MM-ddTHH:mm:ss" };
        // Un anio menor es una fecha a medio escribir ("0026-12-26").
        private const int AnioMinimo = 2000;

        public static bool TryParse(string texto, out DateTime apertura)
        {
            return DateTime.TryParseExact(texto, FormatosAceptados, CultureInfo.InvariantCulture, DateTimeStyles.None, out apertura)
                && apertura.Year >= AnioMinimo;
        }
    }
}
