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
        [InlineData("/Stock/Lineas?producto=asado", "a líneas")]
        [InlineData("/Stock/Editar/12?returnUrl=%2FStock", "al registro anterior")]
        [InlineData("/Stock?idSucursal=2", "")]
        [InlineData("", "")]
        public void Nombra_el_destino_por_la_pantalla_de_origen(string ruta, string esperado) => Assert.Equal(esperado, VolverAlOrigen.Destino(ruta));

        // Del control al ajuste y de vuelta: el ajuste recibe el control (con la vuelta del control adentro) y volver no agranda la direccion.
        [Fact]
        public void Enlace_entre_registros_vuelve_al_anterior_sin_acumular()
        {
            string control = VolverAlOrigen.ConVuelta("/Stock/Editar/5", "/Stock?idSucursal=2");
            Assert.Equal("/Stock/Editar/5?returnUrl=%2FStock%3FidSucursal%3D2", control);

            string ajuste = VolverAlOrigen.Enlazar("/Stock/Editar/9", control, "/Stock?idSucursal=2");
            Assert.Equal("/Stock/Editar/9?returnUrl=" + Uri.EscapeDataString(control), ajuste);

            Assert.Equal(control, VolverAlOrigen.Enlazar("/Stock/Editar/5", ajuste, control));
            Assert.Equal("/Stock/Editar/5?ajustar=1&returnUrl=%2FStock", VolverAlOrigen.ConVuelta("/Stock/Editar/5?ajustar=1", "/Stock"));
            Assert.Equal("/Stock/Editar/5", VolverAlOrigen.ConVuelta("/Stock/Editar/5", ""));
        }

        private static string Base64(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));
    }
}
