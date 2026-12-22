using WebCore.Helpers;
using WebCore.Models;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    // Pantallas Lineas de a 100 (Services/LineasListado.cs): totales de todo lo filtrado, orden en el servidor y corte sin repetir.
    public class LineasListadoTests
    {
        private static CompraLineaDetalleVm Linea(string codigo, string producto, decimal kg, decimal total) =>
            new() { Codigo = codigo, Producto = producto, CantidadKg = kg, Total = total };

        private static CompraLineasGrupoVm Compra(int id, int dia, string proveedor, params CompraLineaDetalleVm[] lineas) => new()
        {
            IdCompra = id,
            FechaCompra = new DateTime(2026, 12, dia),
            Campos = new List<CabeceraDetalleCampoVm> { new() { Etiqueta = "Proveedor", Valor = proveedor } },
            Lineas = lineas.ToList()
        };

        private static List<CompraLineasGrupoVm> Compras() => new()
        {
            Compra(3, 20, "Zeta", Linea("10", "Asado", 5, 50), Linea("2", "vacío", 1, 10)),
            Compra(2, 19, "-", Linea("-", "Media res", 80, 800)),
            Compra(1, 18, "ángel", Linea("1", "Bife", 5, 60))
        };

        private static string[] Productos(string orden, string dir) =>
            LineasListados.Compras.Preparar(Compras(), new LineasVista { Vista = "lineas", Orden = orden, Dir = dir }, null)
                .Registros.Select(g => Assert.Single(g.Lineas).Producto).ToArray();

        [Fact]
        public void Agrupado_CortaPorRegistro_YTotalizaTodo()
        {
            var (registros, tramo) = LineasListados.Compras.Preparar(Compras(), null, new TramoPedido { Cantidad = 1 });

            Assert.Equal(3, Assert.Single(registros).IdCompra);
            Assert.Equal((1, 3, "registros"), (tramo.Mostradas, tramo.Total, tramo.Unidad));
            Assert.Equal((3, 4, 91m, 920m), (tramo.Totales!.Registros, tramo.Totales.Lineas, tramo.Totales.Kg, tramo.Totales.Importe));
        }

        [Fact]
        public void SoloLineas_UnaTarjetaPorLinea_ConLosMismosTotales()
        {
            var compras = Compras();
            var (filas, tramo) = LineasListados.Compras.Preparar(compras, new LineasVista { Vista = "lineas" }, null);

            Assert.Equal(4, filas.Count);
            Assert.All(filas, f => Assert.Single(f.Lineas));
            Assert.Equal((4, 3, 4), (tramo.Total, tramo.Totales!.Registros, tramo.Totales.Lineas));
            // La copia no toca el registro original.
            Assert.Equal(2, compras[0].Lineas.Count);
        }

        [Theory]
        [InlineData("fecha", "desc", "Asado,vacío,Media res,Bife")]
        [InlineData("fecha", "asc", "Bife,Media res,Asado,vacío")]
        [InlineData("cualquiera", "desc", "Asado,vacío,Media res,Bife")]
        // Empate en 5 kg: conserva el orden del listado en los dos sentidos.
        [InlineData("kg", "asc", "vacío,Asado,Bife,Media res")]
        [InlineData("kg", "desc", "Media res,Asado,Bife,vacío")]
        // 2 antes que 10, y sin codigo siempre al final.
        [InlineData("codigo", "asc", "Bife,vacío,Asado,Media res")]
        [InlineData("codigo", "desc", "Asado,vacío,Bife,Media res")]
        [InlineData("producto", "asc", "Asado,Bife,Media res,vacío")]
        // Sin mirar acentos ni mayusculas.
        [InlineData("campo:Proveedor", "asc", "Bife,Asado,vacío,Media res")]
        [InlineData("campo:Proveedor", "desc", "Asado,vacío,Bife,Media res")]
        public void SoloLineas_Ordena(string orden, string dir, string esperado) =>
            Assert.Equal(esperado, string.Join(",", Productos(orden, dir)));

        [Fact]
        public void SoloLineas_RecorridoDeADos_NoRepiteNiSaltea()
        {
            var vista = new LineasVista { Vista = "lineas", Orden = "total", Dir = "desc" };
            var vistas = new List<string>();
            var pedido = new TramoPedido { Tramo = true, Cantidad = 2 };
            TramoListadoVm tramo;
            do
            {
                (var filas, tramo) = LineasListados.Compras.Preparar(Compras(), vista, pedido);
                vistas.AddRange(filas.Select(f => f.Lineas[0].Producto));
                pedido = new TramoPedido { Tramo = true, Cantidad = 2, DespuesDe = tramo.UltimoId, Omitir = tramo.Mostradas };
            } while (tramo.HayMas);

            Assert.Equal(new[] { "Media res", "Bife", "Asado", "vacío" }, vistas);
        }

        [Fact]
        public void SinRegistros_TotalesEnCero()
        {
            var (registros, tramo) = LineasListados.Compras.Preparar(new List<CompraLineasGrupoVm>(), new LineasVista { Vista = "lineas" }, null);

            Assert.Empty(registros);
            Assert.False(tramo.HayMas);
            Assert.Equal((0, 0, 0m), (tramo.Totales!.Registros, tramo.Totales.Lineas, tramo.Totales.Kg));
        }

        [Fact]
        public void UrlDePagina_SacaLosParametrosDelTramo_YConservaLosFiltros()
        {
            var contexto = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            contexto.Request.Path = "/Ventas/Lineas";
            contexto.Request.QueryString = new Microsoft.AspNetCore.Http.QueryString("?producto=a%26b&vista=lineas&orden=kg&dir=asc&tramo=true&despuesDe=9&omitir=100&cantidad=5&cantidadMin=1");

            Assert.Equal("/Ventas/Lineas?producto=a%26b&vista=lineas&cantidadMin=1", TramoPedido.UrlDePagina(contexto.Request));
        }
    }
}
