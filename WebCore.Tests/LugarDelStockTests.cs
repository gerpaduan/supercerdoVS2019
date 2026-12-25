// Donde se lleva el stock de un producto (Entidades.LugarDelStock, docs/DECISIONS.md 2026-12-25 (d)).
using System.Reflection;
using Entidades;
using WebCore.Controllers;
using Xunit;

namespace WebCore.Tests
{
    public class LugarDelStockTests
    {
        private static Corte Producto(int idMaestro, bool presentacion, bool propio, bool cierre) => new Corte
        {
            CorteMaestro = idMaestro > 0 ? new Corte { IdCorte = idMaestro } : null,
            Presentacion = presentacion,
            Independiente = propio ? 1 : 0,
            EnCierreStock = cierre
        };

        [Theory]
        [InlineData(0, false, false, true, true, true)]    // sin maestro: siempre propio
        [InlineData(0, false, true, false, true, false)]   // el cierre lo elige el usuario
        [InlineData(5, false, true, true, true, true)]     // con maestro: se respeta lo elegido
        [InlineData(5, false, true, false, true, false)]
        [InlineData(5, false, false, true, false, false)]  // en el maestro: fuera del cierre
        [InlineData(5, true, true, true, false, false)]    // presentacion: nunca propio
        public void Aplicar_DejaElProductoSegunLaRegla(int idMaestro, bool presentacion, bool propio, bool cierre, bool quedaPropio, bool quedaCierre)
        {
            var producto = Producto(idMaestro, presentacion, propio, cierre);
            LugarDelStock.Aplicar(producto);
            Assert.Equal((quedaPropio ? 1 : 0, quedaCierre), (producto.Independiente, producto.EnCierreStock));
        }

        [Theory]
        [InlineData(true, true, true, true, true)]
        [InlineData(true, true, true, false, false)]
        [InlineData(true, true, false, false, false)]
        [InlineData(false, true, false, false, true)] // cierre mal guardado en el producto: no cuenta como distinto
        public void SucursalIgualQueElProducto(bool propio, bool cierre, bool propioSucursal, bool cierreSucursal, bool esperado) =>
            Assert.Equal(esperado, LugarDelStock.IgualQueElProducto(Producto(5, false, propio, cierre), propioSucursal, cierreSucursal));

        // Se guarda 100 y 100 x (unidades - 1): la de 2 unidades da justo 100.
        [Theory]
        [InlineData(2)]
        [InlineData(5)]
        [InlineData(30)]
        public void PresentacionSeReconoceAlVolverALeerla(int unidades)
        {
            var producto = new Corte();
            float desperdicio = producto.SetearValoresPresentacion(unidades)[1];
            Assert.True(producto.EsPresentacion(desperdicio));
            Assert.True(new CatalogoGlobalProducto().EsPresentacion(desperdicio));
            Assert.Equal(unidades, producto.getCantPresentacion(desperdicio));
        }

        [Fact]
        public void DesperdicioDeUnCorteNoEsPresentacion() => Assert.False(new Corte().EsPresentacion(99.9f));

        // El alta desde el catalogo global copia el producto: tiene que salir con la misma regla.
        [Theory]
        [InlineData(typeof(Corte))]
        [InlineData(typeof(CatalogoGlobalProducto))]
        public void CatalogoGlobal_PresentacionNoLlevaStockPropio(System.Type tipo)
        {
            object global = tipo == typeof(Corte)
                ? new Corte { CorteMaestro = new Corte { IdCorte = 7 }, Presentacion = true, Independiente = 1, EnCierreStock = true }
                : new CatalogoGlobalProducto { CorteMaestro = new CatalogoGlobalProducto { IdCorte = 7 }, Presentacion = true, Independiente = 1, EnCierreStock = true };
            var clonar = typeof(ProductosController).GetMethod("ClonarProductoGlobal", BindingFlags.NonPublic | BindingFlags.Static, new[] { tipo, typeof(long), typeof(float) });
            var nuevo = Assert.IsType<Corte>(clonar!.Invoke(null, new object[] { global, 10L, 5f }));
            Assert.Equal((0, false), (nuevo.Independiente, nuevo.EnCierreStock));
        }
    }
}
