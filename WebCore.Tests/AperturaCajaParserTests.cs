using System;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Apertura editable al modificar un cierre de caja.
    public class AperturaCajaParserTests
    {
        [Theory]
        [InlineData("2026-12-26T08:05", 0)]
        [InlineData("2026-12-26T08:05:30", 30)]
        public void FechaValida_SeLee(string texto, int segundos)
        {
            Assert.True(AperturaCajaParser.TryParse(texto, out DateTime apertura));
            Assert.Equal(new DateTime(2026, 12, 26, 8, 5, segundos), apertura);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("2026-12-26")]
        [InlineData("26/12/2026 08:05")]
        [InlineData("0026-12-26T08:05")]
        [InlineData("2026-02-30T08:05")]
        public void FechaInvalida_SeRechaza(string texto)
        {
            Assert.False(AperturaCajaParser.TryParse(texto, out _));
        }
    }
}
