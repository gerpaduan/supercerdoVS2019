using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    public class TaraLineaTests
    {
        [Theory]
        [InlineData(1040, 1.040)]
        [InlineData(5, 0.005)]
        public void AKg_convierte_gramos(int gramos, double kg) => Assert.Equal((decimal)kg, TaraLinea.AKg(gramos));

        [Theory]
        [InlineData(0)]
        [InlineData(-10)]
        [InlineData(100001)]
        public void AKg_sin_tara_o_fuera_de_rango_es_null(int gramos) => Assert.Null(TaraLinea.AKg(gramos));

        [Fact]
        public void AGramos_ida_y_vuelta()
        {
            Assert.Equal(1040, TaraLinea.AGramos(TaraLinea.AKg(1040)));
            Assert.Equal(0, TaraLinea.AGramos(null));
        }
    }
}
