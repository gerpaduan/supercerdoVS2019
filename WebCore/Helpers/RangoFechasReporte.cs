using System;

namespace WebCore.Helpers
{
    // Rango de fechas de los reportes de ventas (Ventas por Producto, Proyeccion Ventas vs Stock, Balance), pedido
    // 2026-12-07: por defecto "hoy 00:00" a "hoy 23:59", y la fecha hasta (que la pantalla elige al minuto, sin segundos)
    // incluye todo ese minuto, hasta el ultimo instante antes del minuto siguiente. Ver docs/DECISIONS.md (2026-12-07).
    public static class RangoFechasReporte
    {
        // SQL Server: los parametros y la columna fechaVenta son "datetime", que guarda en pasos de 1/300 s
        // (.000/.003/.007). El ultimo valor antes del minuto siguiente es :59.997; :59.999 se redondea al minuto
        // siguiente y metia las ventas de las 00:00:00 del otro dia.
        private static readonly TimeSpan UltimoInstanteSqlServer = TimeSpan.FromMilliseconds(3);

        // Postgres: "timestamp" guarda microsegundos; :59.999999 es el ultimo valor exacto (sin redondeo de Npgsql).
        private static readonly TimeSpan UltimoInstantePostgres = TimeSpan.FromTicks(10);

        // Desde por defecto: hoy a las 00:00.
        public static DateTime DesdePorDefecto(DateTime hoy) => hoy.Date;

        // Hasta por defecto: hoy a las 23:59 (lo que muestra el campo; al consultar se extiende con HastaInclusivo).
        public static DateTime HastaPorDefecto(DateTime hoy) => hoy.Date.AddDays(1).AddMinutes(-1);

        // Convierte la fecha hasta elegida al minuto (segundos y fraccion en cero) en el ultimo instante de ese minuto,
        // segun el motor: 23:59 -> 23:59:59.997 (SQL Server) o 23:59:59.999999 (Postgres). Los SP y consultas comparan
        // con BETWEEN / <=, asi que asi entra todo el minuto y nada del siguiente. Si la fecha ya trae segundos o
        // fraccion (llamada desde codigo, no desde la pantalla) se respeta tal cual.
        public static DateTime HastaInclusivo(DateTime hasta, bool usarPostgres)
        {
            if (hasta.Ticks % TimeSpan.TicksPerMinute != 0)
                return hasta;

            return hasta.AddMinutes(1) - (usarPostgres ? UltimoInstantePostgres : UltimoInstanteSqlServer);
        }
    }
}
