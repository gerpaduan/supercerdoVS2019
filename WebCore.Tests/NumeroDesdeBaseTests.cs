// Conversion de numeros que llegan de la base (DataTable): no deben depender de la cultura del servidor.
// Con es-AR (la VPS usa LC_ALL es_AR) pasarlos por texto convertia 0,6 en 6 (modal Expendios del POS, 2026-12-09).
using System.Globalization;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    public class NumeroDesdeBaseTests
    {
        // Ejecuta la accion con el servidor en es-AR y restaura la cultura anterior.
        private static void ConCulturaArgentina(Action accion)
        {
            var anterior = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("es-AR");
            try { accion(); }
            finally { CultureInfo.CurrentCulture = anterior; }
        }

        [Fact]
        public void NumeroTipado_NoCambiaConCulturaArgentina() => ConCulturaArgentina(() =>
        {
            Assert.Equal(0.6m, NumeroDesdeBase.ADecimal(0.6m));
            Assert.Equal(5500.20m, NumeroDesdeBase.ADecimal(5500.20m));
            Assert.Equal(8250.3m, NumeroDesdeBase.ADecimal(8250.3000000000001d));
            Assert.Equal(2.5m, NumeroDesdeBase.ADecimal(2.5f));
            Assert.Equal(9167m, NumeroDesdeBase.ADecimal(9167));
        });

        [Fact]
        public void ColumnaReal_ConservaElNumeroGuardado() => ConCulturaArgentina(() =>
        {
            Assert.Equal(1234567.9m, NumeroDesdeBase.ADecimal(1234567.9f));
            Assert.Equal(0.1m, NumeroDesdeBase.ADecimal(0.1f));
        });

        // Quien llama distingue "no hay numero" de "vale cero" (prueba otra columna o muestra el valor crudo).
        [Fact]
        public void TryADecimal_SinNumero_DevuelveFalse()
        {
            Assert.False(NumeroDesdeBase.TryADecimal(null, out _));
            Assert.False(NumeroDesdeBase.TryADecimal(DBNull.Value, out _));
            Assert.False(NumeroDesdeBase.TryADecimal("abc", out _));
            Assert.False(NumeroDesdeBase.TryADecimal(double.NaN, out _));
            Assert.True(NumeroDesdeBase.TryADecimal(0m, out _));
        }

        [Theory]
        [InlineData("0,600", "0.600")]
        [InlineData("5500.20", "5500.20")]
        [InlineData("8.250,30", "8250.30")]
        [InlineData("8,250.30", "8250.30")]
        [InlineData("1.234.567", "1234567")]
        [InlineData(" -12,5 ", "-12.5")]
        [InlineData("", "0")]
        [InlineData("abc", "0")]
        public void Texto_AceptaComaOPuntoDecimal(string texto, string esperado) => ConCulturaArgentina(() =>
            Assert.Equal(decimal.Parse(esperado, CultureInfo.InvariantCulture), NumeroDesdeBase.ADecimal(texto)));

        [Fact]
        public void SinValor_EsCero()
        {
            Assert.Equal(0m, NumeroDesdeBase.ADecimal(null));
            Assert.Equal(0m, NumeroDesdeBase.ADecimal(DBNull.Value));
        }
    }
}
