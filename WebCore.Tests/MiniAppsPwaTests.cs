using WebCore.Helpers;

namespace WebCore.Tests
{
    // Carpeta (scope) de la mini-app de cada pantalla e interruptor de Utilidades (WebCore/Helpers/MiniAppsPwa.cs, 2026-12-31).
    public class MiniAppsPwaTests
    {
        [Theory]
        [InlineData("Stock", "Index", "Stock")]
        [InlineData("Movimientos", "Editar", "Movimientos")]
        [InlineData("Elaborados", "Carga", "Elaborados")]
        [InlineData("Ventas", "POS", "Ventas")]
        [InlineData("PuntosExpendio", "POS", "PuntosExpendio")]
        [InlineData("VENTAS", "pos", "Ventas")]   // mayusculas no importan
        public void Pantalla_de_una_mini_app_publica_su_carpeta(string controlador, string accion, string carpeta)
        {
            Assert.Equal(carpeta, MiniAppsPwa.CarpetaScope(controlador, accion));
        }

        [Theory]
        [InlineData("Ventas", "Index")]          // solo la accion POS es mini-app
        [InlineData("PuntosExpendio", "Index")]
        [InlineData("Home", "Utilidades")]
        [InlineData("Reportes", "Index")]
        [InlineData(null, null)]
        public void Las_demas_pantallas_no_son_mini_app(string? controlador, string? accion)
        {
            Assert.Null(MiniAppsPwa.CarpetaScope(controlador, accion));
        }

        [Fact]
        public void Sin_la_clave_en_la_configuracion_se_ofrecen()
        {
            // El proyecto de tests no tiene la clave Pwa:MiniAppsInstalables: vale el valor por defecto.
            Assert.True(MiniAppsPwa.Instalables);
        }
    }
}
