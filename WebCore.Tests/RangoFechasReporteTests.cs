using System;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Rango de fechas de los reportes de ventas (2026-12-07): por defecto hoy 00:00 a 23:59, y la fecha hasta incluye
    // todo su minuto sin pasar al minuto siguiente, en cada motor.
    public class RangoFechasReporteTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 7, 15, 42, 10);

        [Fact]
        public void Defaults_HoyDeCeroA2359()
        {
            Assert.Equal(new DateTime(2026, 12, 7, 0, 0, 0), RangoFechasReporte.DesdePorDefecto(Hoy));
            Assert.Equal(new DateTime(2026, 12, 7, 23, 59, 0), RangoFechasReporte.HastaPorDefecto(Hoy));
        }

        [Fact]
        public void SqlServer_2359_LlegaA59997()
        {
            var hasta = RangoFechasReporte.HastaInclusivo(new DateTime(2026, 12, 7, 23, 59, 0), usarPostgres: false);
            Assert.Equal(new DateTime(2026, 12, 7, 23, 59, 59, 997), hasta);
        }

        [Fact]
        public void SqlServer_NoSeRedondeaAlDiaSiguiente()
        {
            // System.Data.SqlTypes.SqlDateTime aplica el mismo redondeo que el parametro "datetime" de SQL Server.
            var hasta = RangoFechasReporte.HastaInclusivo(new DateTime(2026, 12, 7, 23, 59, 0), usarPostgres: false);
            var comoLoGuardaSqlServer = new System.Data.SqlTypes.SqlDateTime(hasta).Value;
            Assert.Equal(new DateTime(2026, 12, 7), comoLoGuardaSqlServer.Date);
            Assert.Equal(hasta, comoLoGuardaSqlServer);
        }

        [Fact]
        public void Postgres_2359_LlegaAlUltimoMicrosegundo()
        {
            var hasta = RangoFechasReporte.HastaInclusivo(new DateTime(2026, 12, 7, 23, 59, 0), usarPostgres: true);
            Assert.Equal(new DateTime(2026, 12, 8).AddTicks(-10), hasta);
            Assert.Equal(0, hasta.Ticks % 10);
        }

        [Fact]
        public void MinutoIntermedio_IncluyeTodoEseMinuto()
        {
            var hasta = RangoFechasReporte.HastaInclusivo(new DateTime(2026, 12, 7, 14, 30, 0), usarPostgres: false);
            Assert.Equal(new DateTime(2026, 12, 7, 14, 30, 59, 997), hasta);
        }

        [Fact]
        public void FechaConSegundos_SeRespeta()
        {
            var conSegundos = new DateTime(2026, 12, 7, 14, 30, 15);
            Assert.Equal(conSegundos, RangoFechasReporte.HastaInclusivo(conSegundos, usarPostgres: false));
            Assert.Equal(conSegundos, RangoFechasReporte.HastaInclusivo(conSegundos, usarPostgres: true));
        }
    }
}
