using System;
using System.Collections.Generic;

namespace WebCore.Helpers
{
    // Periodos que el Balance Economico agrega solo: el anterior (para comparar) y las ultimas 6 semanas (grafico).
    // Ninguno muestra fechas mas viejas que las que permite el permiso del usuario ("minima"; null = sin limite).
    // Ver docs/DECISIONS.md (2026-12-26 (c)).
    public static class PeriodosBalance
    {
        public const int CantidadSemanas = 6;
        private const int DiasPorSemana = 7;

        // Periodo de igual duracion justo antes del elegido, corrido en dias enteros para conservar el horario:
        // hoy -> ayer; 14 al 20 -> 7 al 13; hoy de 9 a 13 -> ayer de 9 a 13. Null si el permiso no llega tan atras.
        public static (DateTime Desde, DateTime Hasta)? Anterior(DateTime desde, DateTime hasta, DateTime? minima)
        {
            int dias = Math.Max(1, (int)Math.Ceiling((hasta - desde).TotalDays));
            if (minima.HasValue && desde.AddDays(-dias) < minima.Value)
                return null;
            return (desde.AddDays(-dias), hasta.AddDays(-dias));
        }

        // Semanas completas de 7 dias, de la mas vieja a la mas nueva; la ultima termina el dia de "hasta".
        public static List<(DateTime Desde, DateTime Hasta)> UltimasSemanas(DateTime hasta, DateTime? minima, bool usarPostgres)
        {
            var semanas = new List<(DateTime Desde, DateTime Hasta)>();
            for (int i = CantidadSemanas - 1; i >= 0; i--)
            {
                DateTime ultimoDia = hasta.Date.AddDays(-DiasPorSemana * i);
                DateTime desde = ultimoDia.AddDays(1 - DiasPorSemana);
                if (minima.HasValue && desde < minima.Value)
                    continue;
                semanas.Add((desde, RangoFechasReporte.HastaInclusivo(RangoFechasReporte.HastaPorDefecto(ultimoDia), usarPostgres)));
            }
            return semanas;
        }
    }
}
