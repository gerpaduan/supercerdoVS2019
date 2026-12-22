using System.Data;
using System.Linq;
using WebCore.Helpers;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    // Listados de a 100 (Helpers/ListadoPorTramos.cs) y filtros de Ventas resueltos en el servidor (Services/VentasListadoFiltro.cs).
    public class ListadoPorTramosTests
    {
        private static int[] Ids(int cantidad) => Enumerable.Range(1, cantidad).Reverse().ToArray();

        [Fact]
        public void PrimerTramo_TraeCienYDiceQueHayMas()
        {
            var (filas, tramo) = ListadoPorTramos.Cortar(Ids(250), x => x, new TramoPedido());

            Assert.Equal(100, filas.Count);
            Assert.Equal(151, tramo.UltimoId);
            Assert.Equal((100, 250, true), (tramo.Mostradas, tramo.Total, tramo.HayMas));
        }

        [Fact]
        public void RecorrerTodosLosTramos_NoRepiteNiSaltea_AunqueEntrenRegistrosNuevosArriba()
        {
            var original = Ids(250);
            var vistos = new List<int>();
            var pedido = new TramoPedido();
            var actuales = original;
            while (true)
            {
                var (filas, tramo) = ListadoPorTramos.Cortar(actuales, x => x, pedido);
                vistos.AddRange(filas);
                if (!tramo.HayMas) break;
                pedido = new TramoPedido { DespuesDe = tramo.UltimoId, Omitir = tramo.Mostradas };
                actuales = new[] { actuales[0] + 1 }.Concat(actuales).ToArray(); // entra uno nuevo entre pedido y pedido
            }

            Assert.Equal(original, vistos);
        }

        [Fact]
        public void SiLaUltimaFilaYaNoEsta_SiguePorPosicion()
        {
            var (filas, _) = ListadoPorTramos.Cortar(Ids(250), x => x, new TramoPedido { DespuesDe = 9999, Omitir = 100 });

            Assert.Equal(150, filas[0]);
        }

        [Theory]
        [InlineData(300, 300)]
        [InlineData(999999, ListadoPorTramos.MaximoPorPedido)]
        [InlineData(-5, ListadoPorTramos.FilasPorTramo)]
        public void Cantidad_TieneTope(int pedida, int esperada)
        {
            Assert.Equal(esperada, ListadoPorTramos.Cortar(Ids(3000), x => x, new TramoPedido { Cantidad = pedida }).Filas.Count);
        }

        [Fact]
        public void SinRegistros_NoFalla()
        {
            var (filas, tramo) = ListadoPorTramos.Cortar(Array.Empty<int>(), x => x, new TramoPedido { DespuesDe = 5, Omitir = 100 });

            Assert.Empty(filas);
            Assert.False(tramo.HayMas);
        }

        [Fact]
        public void DataTable_ConservaColumnasYValores()
        {
            var tabla = new DataTable();
            tabla.Columns.Add("idCompra", typeof(int));
            tabla.Columns.Add("estado", typeof(string));
            for (int i = 150; i > 0; i--) tabla.Rows.Add(i, i % 2 == 0 ? null : "Alta");

            var (filas, tramo) = ListadoPorTramos.Cortar(tabla, f => (int)f["idCompra"], new TramoPedido { DespuesDe = 51, Omitir = 100 });

            Assert.Equal(50, filas.Rows.Count);
            Assert.Equal(50, filas.Rows[0]["idCompra"]);
            Assert.Equal(DBNull.Value, filas.Rows[0]["estado"]);
            Assert.False(tramo.HayMas);
        }

        private static Entidades.Venta Venta(int id, int idPersona, string razon, string identificacion, int idVendedor, string vendedor, string formaPago, char tipo) => new()
        {
            IdVenta = id, IdPersona = idPersona, IdVendedor = idVendedor, FormaPago = formaPago, TipoComprobante = tipo,
            Persona = new Entidades.Persona { RazonSocial = razon, Identificacion = identificacion },
            Vendedor = new Entidades.Usuario { Nombre = vendedor }
        };

        private static readonly List<Entidades.Venta> Ventas = new()
        {
            Venta(1, 10, "Juan Perez", "El Turco", 7, "Ana", "Efectivo", 'X'),
            Venta(2, 11, "Ana Gomez", "Ana Gomez", 8, "Luis", "Debito", 'B'),
            Venta(3, 12, "Turco SRL", "Turco SRL", 7, "Ana", "QR", 'A')
        };

        private static int[] Filtrar(VentasListadoFiltro filtro) => filtro.Aplicar(Ventas).Select(v => v.IdVenta).ToArray();

        [Fact]
        public void Ventas_SinFiltros_DevuelveTodas() => Assert.Equal(new[] { 1, 2, 3 }, Filtrar(new VentasListadoFiltro()));

        [Fact]
        public void Ventas_ClientePorTexto_MiraRazonSocialEIdentificacion() =>
            Assert.Equal(new[] { 1, 3 }, Filtrar(new VentasListadoFiltro { Cliente = "turco" }));

        [Fact]
        public void Ventas_ConIds_ElTextoNoCuenta() =>
            Assert.Equal(new[] { 2 }, Filtrar(new VentasListadoFiltro { IdsCliente = "11", Cliente = "turco" }));

        [Fact]
        public void Ventas_LosFiltrosSeCombinan()
        {
            Assert.Equal(new[] { 1, 3 }, Filtrar(new VentasListadoFiltro { IdsVendedor = "7" }));
            Assert.Equal(new[] { 3 }, Filtrar(new VentasListadoFiltro { Vendedor = "ana", FormasPago = "qr,debito" }));
            Assert.Equal(new[] { 2, 3 }, Filtrar(new VentasListadoFiltro { TiposComprobante = "a,B" }));
            Assert.Empty(Filtrar(new VentasListadoFiltro { IdsVendedor = "8", FormasPago = "Efectivo" }));
        }

        [Fact]
        public void Ventas_Balanza()
        {
            var confirmada = new LineasVentaMarcaVenta { Tara = LineasVentaClasificacion.TaraConfirmada };
            var posible = new LineasVentaMarcaVenta { Tara = LineasVentaClasificacion.TaraPosible };
            var aMano = new LineasVentaMarcaVenta { ConLineasAMano = true };
            bool Coincide(string? balanza, LineasVentaMarcaVenta? marca) => new VentasListadoFiltro { Balanza = balanza }.CoincideBalanza(marca);

            Assert.True(Coincide("", null));
            Assert.True(Coincide("tara", posible));
            Assert.False(Coincide("tara", aMano));
            Assert.True(Coincide("confirmada", confirmada));
            Assert.False(Coincide("confirmada", posible));
            Assert.True(Coincide("mano", aMano));
            Assert.False(Coincide("mano", null));
        }
    }
}
