using System;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Hasta anterior a Desde (2026-12-27): misma regla que rango-fechas.js (WebCore.Tests/js/rango-fechas.test.js).
    public class RangoFechasTests
    {
        private static readonly DateTime Desde = new DateTime(2026, 12, 27, 8, 0, 0);

        [Fact]
        public void HastaAnterior_EsInvertido()
        {
            Assert.True(RangoFechas.Invertido(Desde, Desde.AddDays(-1)));
            Assert.True(RangoFechas.Invertido(Desde, Desde.AddMinutes(-1)));
        }

        [Fact]
        public void IgualOPosterior_NoEsInvertido()
        {
            Assert.False(RangoFechas.Invertido(Desde, Desde));
            Assert.False(RangoFechas.Invertido(Desde, Desde.AddSeconds(1)));
        }

        [Fact]
        public void SinAlgunaDeLasDos_NoHayNadaQueComparar()
        {
            Assert.False(RangoFechas.Invertido(null, Desde));
            Assert.False(RangoFechas.Invertido(Desde, null));
            Assert.False(RangoFechas.Invertido(null, null));
        }

        [Fact]
        public void HastaSinHora_ValePorTodoElDia()
        {
            Assert.Equal(new DateTime(2026, 12, 27, 23, 59, 59), RangoFechas.FinDelDiaSiNoTieneHora(Desde.Date));
            Assert.Equal(Desde, RangoFechas.FinDelDiaSiNoTieneHora(Desde));
            Assert.False(RangoFechas.Invertido(Desde, RangoFechas.FinDelDiaSiNoTieneHora(Desde.Date)));
        }
    }
}
