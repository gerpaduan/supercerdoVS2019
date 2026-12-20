using WebCore.Helpers;

namespace WebCore.Tests
{
    // Eleccion del manifest de cada pantalla (WebCore/Helpers/MiniAppsPwa.cs, 2026-12-20). Con las mini-apps ocultas (por defecto) toda pantalla enlaza el
    // manifest general, asi Chrome solo ofrece instalar CarniSys; el scope de la mini-app se sigue publicando para las que ya estan instaladas.
    public class MiniAppsPwaTests
    {
        [Theory]
        [InlineData("Stock", "Index", "manifest-stock.json", "Stock")]
        [InlineData("Movimientos", "Editar", "manifest-movimientos.json", "Movimientos")]
        [InlineData("Elaborados", "Carga", "manifest-elaborados.json", "Elaborados")]
        [InlineData("Ventas", "POS", "manifest-pos.json", "Ventas")]
        [InlineData("PuntosExpendio", "POS", "manifest-expendio.json", "PuntosExpendio")]
        public void Prendidas_cada_mini_app_enlaza_su_manifest(string controlador, string accion, string manifest, string carpeta)
        {
            var r = MiniAppsPwa.Elegir(controlador, accion, instalables: true);
            Assert.Equal(manifest, r.Manifest);
            Assert.Equal(carpeta, r.CarpetaScope);
        }

        [Theory]
        [InlineData("Stock", "Index", "Stock")]
        [InlineData("Movimientos", "Editar", "Movimientos")]
        [InlineData("Elaborados", "Carga", "Elaborados")]
        [InlineData("Ventas", "POS", "Ventas")]
        [InlineData("PuntosExpendio", "POS", "PuntosExpendio")]
        public void Ocultas_todas_enlazan_el_general_pero_conservan_el_scope(string controlador, string accion, string carpeta)
        {
            var r = MiniAppsPwa.Elegir(controlador, accion, instalables: false);
            Assert.Equal(MiniAppsPwa.ManifestGeneral, r.Manifest);
            Assert.Equal(carpeta, r.CarpetaScope);   // las mini-apps ya instaladas siguen funcionando (app-instalada.js)
        }

        [Theory]
        [InlineData("Ventas", "Index")]          // solo la accion POS es mini-app
        [InlineData("PuntosExpendio", "Sectores")]
        [InlineData("Home", "Index")]
        [InlineData("Compras", "Editar")]
        [InlineData(null, null)]
        public void Pantallas_sin_mini_app_usan_el_general_y_no_tienen_scope(string? controlador, string? accion)
        {
            foreach (var instalables in new[] { true, false })
            {
                var r = MiniAppsPwa.Elegir(controlador, accion, instalables);
                Assert.Equal(MiniAppsPwa.ManifestGeneral, r.Manifest);
                Assert.Null(r.CarpetaScope);
            }
        }

        [Fact]
        public void Mayusculas_no_importan()
        {
            Assert.Equal("manifest-pos.json", MiniAppsPwa.Elegir("VENTAS", "pos", true).Manifest);
        }

        [Fact]
        public void Ventana_con_manifest_propio_Existencia_solo_si_estan_prendidas()
        {
            Assert.Equal("manifest-existencia.json", MiniAppsPwa.ManifestDeVentana("manifest-existencia.json", true));
            Assert.Equal(MiniAppsPwa.ManifestGeneral, MiniAppsPwa.ManifestDeVentana("manifest-existencia.json", false));
            Assert.Equal(MiniAppsPwa.ManifestGeneral, MiniAppsPwa.ManifestDeVentana("", true));
        }

        [Fact]
        public void Sin_la_clave_en_la_configuracion_estan_ocultas()
        {
            // El proyecto de tests no tiene la clave Pwa:MiniAppsInstalables: vale el valor por defecto.
            Assert.False(MiniAppsPwa.Instalables);
        }
    }
}
