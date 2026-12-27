using System;
using System.Text;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Direccion de vuelta de los registros abiertos desde otra pantalla (Helpers/VolverAlOrigen.cs).
    public class VolverAlOrigenTests
    {
        [Theory]
        [InlineData("/Home/Index?periodo=mes&idSucursal=2")]
        [InlineData("/CarniSysWeb/Finanzas/CtaCtePersona?idPersona=5&returnUrl=%2FHome%2FIndex")]
        [InlineData("/")]
        public void Acepta_rutas_de_este_sistema(string ruta) => Assert.Equal(ruta, VolverAlOrigen.Normalizar(ruta));

        [Theory]
        [InlineData(null)]
        [InlineData("  ")]
        [InlineData("https://otro.com/Home")]
        [InlineData("//otro.com")]
        [InlineData("/\\otro.com")]
        [InlineData("/\t/otro.com")]
        [InlineData("javascript:alert(1)")]
        [InlineData("Home/Index")]
        public void Descarta_lo_que_no_es_una_ruta_propia(string? ruta) => Assert.Equal("", VolverAlOrigen.Normalizar(ruta));

        [Fact]
        public void Base64_se_decodifica_y_se_valida_igual()
        {
            Assert.Equal("/Ventas?x=1", VolverAlOrigen.Normalizar(Base64("/Ventas?x=1")));
            Assert.Equal("", VolverAlOrigen.Normalizar(Base64("https://otro.com")));
        }

        [Theory]
        [InlineData("/Home/Index?periodo=hoy", "al tablero")]
        [InlineData("/CarniSysWeb/Home/Index", "al tablero")]
        [InlineData("/Finanzas/CtaCtePersona?idPersona=5&returnUrl=/Home/Index", "a la cuenta corriente")]
        [InlineData("/Ventas/Index?returnUrl=/Home/Index", "")]
        [InlineData("", "")]
        public void Nombra_el_destino_por_la_pantalla_de_origen(string ruta, string esperado) => Assert.Equal(esperado, VolverAlOrigen.Destino(ruta));

        private static string Base64(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));
    }
}
