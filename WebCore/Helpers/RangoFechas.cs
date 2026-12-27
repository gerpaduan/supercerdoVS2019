using System;

namespace WebCore.Helpers
{
    // Control de «Desde / Hasta» en el servidor (2026-12-27): la misma regla que rango-fechas.js, para un enlace guardado o una direccion escrita a
    // mano. Con el rango al reves la accion no consulta ni cambia las fechas: devuelve la pantalla vacia y el aviso lo muestra el navegador.
    // Se compara lo que la accion va a usar de verdad (con sus fechas por defecto y con el Hasta ya llevado al fin del dia, si lo hace).
    public static class RangoFechas
    {
        public const string Mensaje = "La fecha hasta no puede ser anterior a la fecha desde.";

        // true si Hasta es anterior a Desde. Iguales vale. Sin alguna de las dos no hay nada que comparar.
        public static bool Invertido(DateTime? desde, DateTime? hasta) => desde.HasValue && hasta.HasValue && hasta.Value < desde.Value;

        // Para las pantallas donde un Hasta sin hora (00:00) vale por todo ese dia.
        public static DateTime FinDelDiaSiNoTieneHora(DateTime hasta) =>
            hasta.TimeOfDay == TimeSpan.Zero ? hasta.AddDays(1).AddSeconds(-1) : hasta;
    }
}
