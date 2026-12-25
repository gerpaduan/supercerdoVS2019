using System;

namespace Entidades
{
    // Hasta donde llega el filtro «Hasta» de Ventas > Facturas. Una sola copia de la regla para Postgres (VentaPg) y SQL Server (Datos.Venta).
    public static class LimiteHastaFacturas
    {
        // Devuelve el limite EXCLUSIVO (fechaEmisionAfip < limite). La pantalla elige hasta el minuto, asi que ese minuto entra entero:
        // 10:00 incluye 10:00:59 y 23:59 llega al fin del dia. Las 00:00 son el comienzo del dia y no lo incluyen (hay facturas guardadas
        // sin hora, a las 00:00, que si no aparecerian de mas), salvo que «Desde» sea la misma medianoche: ahi se pide ese dia entero.
        public static DateTime Exclusivo(DateTime fechaDesde, DateTime fechaHasta)
        {
            if (fechaHasta.TimeOfDay == TimeSpan.Zero)
                return fechaDesde == fechaHasta ? fechaHasta.AddDays(1) : fechaHasta;

            return fechaHasta.Date.AddHours(fechaHasta.Hour).AddMinutes(fechaHasta.Minute + 1);
        }
    }
}
