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

        // Las consultas del balance le suman un dia a la fecha hasta: con ese dia sumado el corte tiene que caer justo en
        // la hora elegida, sin sumar nada del minuto (o del dia) siguiente (Balance Economico, 2026-12-22).
        [Theory]
        [InlineData(true, 23, 59)]
        [InlineData(false, 23, 59)]
        [InlineData(true, 14, 30)]
        [InlineData(false, 14, 30)]
        public void Balance_ConElDiaQueSumanLasConsultas_CortaEnLaHoraElegida(bool usarPostgres, int hora, int minuto)
        {
            var elegida = new DateTime(2026, 11, 30, hora, minuto, 0);
            var inclusivo = RangoFechasReporte.HastaInclusivo(elegida, usarPostgres);

            // Compras: BETWEEN, el limite entra. Totales: "menor que", el limite es el minuto siguiente exacto.
            Assert.Equal(inclusivo, RangoFechasReporte.HastaParaObtenerCompras(inclusivo).AddDays(1));
            Assert.Equal(elegida.AddMinutes(1), RangoFechasReporte.HastaParaTotalesBalance(inclusivo, usarPostgres).AddDays(1));
        }

        [Fact]
        public void Balance_RangoTexto_MuestraLaHoraSoloSiNoSonDiasCompletos()
        {
            var periodo = new WebCore.Models.ReporteBalancePeriodoVm
            {
                FechaDesde = new DateTime(2026, 11, 28),
                FechaHasta = RangoFechasReporte.HastaInclusivo(new DateTime(2026, 11, 29, 23, 59, 0), usarPostgres: true)
            };
            Assert.Equal("28/11/2026 - 29/11/2026", periodo.RangoTexto);

            periodo.FechaDesde = new DateTime(2026, 11, 28, 14, 0, 0);
            Assert.Equal("28/11/2026 14:00 - 29/11/2026 23:59", periodo.RangoTexto);
        }
    }
}
