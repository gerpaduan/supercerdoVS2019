using System;
using System.Linq;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Balance Economico: periodo anterior y ultimas 6 semanas, sin pasar los dias que permite el permiso (2026-12-26).
    public class PeriodosBalanceTests
    {
        private static DateTime Fin(int mes, int dia) =>
            RangoFechasReporte.HastaInclusivo(new DateTime(2026, mes, dia, 23, 59, 0), usarPostgres: true);

        [Fact]
        public void Anterior_DeUnaSemana_EsLaSemanaPrevia()
        {
            var anterior = PeriodosBalance.Anterior(new DateTime(2026, 12, 14), Fin(12, 20), null);
            Assert.Equal((new DateTime(2026, 12, 7), Fin(12, 13)), anterior);
        }

        [Fact]
        public void Anterior_DeUnDia_EsAyer_YConservaElHorario()
        {
            Assert.Equal((new DateTime(2026, 12, 19), Fin(12, 19)), PeriodosBalance.Anterior(new DateTime(2026, 12, 20), Fin(12, 20), null));
            Assert.Equal((new DateTime(2026, 12, 19, 9, 0, 0), new DateTime(2026, 12, 19, 13, 0, 0)),
                PeriodosBalance.Anterior(new DateTime(2026, 12, 20, 9, 0, 0), new DateTime(2026, 12, 20, 13, 0, 0), null));
        }

        [Fact]
        public void Anterior_MasViejoQueElPermiso_NoSeMuestra()
        {
            Assert.Null(PeriodosBalance.Anterior(new DateTime(2026, 12, 20), Fin(12, 20), new DateTime(2026, 12, 20)));
            Assert.NotNull(PeriodosBalance.Anterior(new DateTime(2026, 12, 20), Fin(12, 20), new DateTime(2026, 12, 19)));
        }

        [Fact]
        public void Semanas_SonSeisSeguidas_YLaUltimaTerminaElDiaElegido()
        {
            var semanas = PeriodosBalance.UltimasSemanas(new DateTime(2026, 12, 20, 14, 30, 0), null, usarPostgres: true);

            Assert.Equal(6, semanas.Count);
            Assert.Equal((new DateTime(2026, 12, 14), Fin(12, 20)), semanas[5]);
            Assert.Equal(new DateTime(2026, 11, 9), semanas[0].Desde);
            // Sin huecos ni dias repetidos entre una semana y la siguiente.
            Assert.All(semanas.Skip(1).Zip(semanas), par => Assert.Equal(par.First.Desde.Date, par.Second.Hasta.Date.AddDays(1)));
        }

        [Fact]
        public void Semanas_NoMuestranLasMasViejasQueElPermiso()
        {
            var semanas = PeriodosBalance.UltimasSemanas(Fin(12, 20), new DateTime(2026, 12, 7), usarPostgres: true);
            Assert.Equal(new[] { new DateTime(2026, 12, 7), new DateTime(2026, 12, 14) }, semanas.Select(x => x.Desde));
            Assert.Empty(PeriodosBalance.UltimasSemanas(Fin(12, 20), new DateTime(2026, 12, 20), usarPostgres: true));
        }
    }
}
