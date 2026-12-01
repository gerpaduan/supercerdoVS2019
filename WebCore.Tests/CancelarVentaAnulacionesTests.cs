// "Cancelar venta" (POS normal y sin conexion): toda linea queda anulada y CompletarAnulacionesVenta agrega la linea en negativo
// de cada una, asi la suma de CantKg * PrecioKg de la venta da 0. Ver docs/DECISIONS.md (2026-12-01).
// CompletarAnulacionesVenta es privado y no usa estado del controlador: se invoca por reflexion sobre una instancia sin construir.
using System.Reflection;
using System.Runtime.CompilerServices;
using Entidades;
using WebCore.Controllers;

namespace WebCore.Tests
{
    public class CancelarVentaAnulacionesTests
    {
        private static LineaVenta Linea(float cantKg, float precioKg, int estado, float bonificacion = 0f)
        {
            return new LineaVenta
            {
                Corte = new Corte(),
                CantKg = cantKg,
                KgsTotalCalculado = cantKg,
                PrecioKg = precioKg,
                Bonificacion = bonificacion,
                Estado = estado,
                IndexAnulado = -1
            };
        }

        private static void CompletarAnulaciones(List<LineaVenta> lineas)
        {
            var controlador = RuntimeHelpers.GetUninitializedObject(typeof(VentasController));
            var metodo = typeof(VentasController).GetMethod("CompletarAnulacionesVenta", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(metodo);
            metodo!.Invoke(controlador, new object[] { lineas });
        }

        private static double Total(IEnumerable<LineaVenta> lineas) => lineas.Sum(l => (double)l.CantKg * (double)l.PrecioKg);

        [Fact]
        public void VentaCancelada_ConLineasVariasYUnaConDescuento_SumaCero()
        {
            // Todas anuladas, como las deja "Cancelar venta": una con descuento y cantidad con decimales.
            var lineas = new List<LineaVenta>
            {
                Linea(1.250f, 9000f, LineaVenta.getIdEstado(LineaVenta.estados.Anulado)),
                Linea(2f, 3675f, LineaVenta.getIdEstado(LineaVenta.estados.Anulado), bonificacion: 10f),
                Linea(0.333f, 53.66f, LineaVenta.getIdEstado(LineaVenta.estados.Anulado))
            };

            CompletarAnulaciones(lineas);

            Assert.Equal(6, lineas.Count);
            Assert.Equal(0d, Total(lineas), 6);
            // Cada original apunta a su linea en negativo (que va al final) y viceversa; las originales vuelven a estado normal.
            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(LineaVenta.getIdEstado(LineaVenta.estados.NoAnulado), lineas[i].Estado);
                var contra = lineas[lineas[i].IndexAnulado];
                Assert.True(LineaVenta.esAnulado(contra.Estado));
                Assert.Equal(-lineas[i].CantKg, contra.CantKg);
                Assert.Equal(i, contra.IndexAnulado);
            }
        }

        [Fact]
        public void VentaCancelada_ConUnaLineaYaAnuladaAntes_NoLaDuplicaYSumaCero()
        {
            // Una linea ya anulada (con su vinculo) y otra activa que se anula al cancelar: la ya anulada no se vuelve a compensar.
            var anulada = Linea(1f, 500f, LineaVenta.getIdEstado(LineaVenta.estados.NoAnulado));
            var contraDeLaAnulada = Linea(-1f, 500f, LineaVenta.getIdEstado(LineaVenta.estados.Anulado));
            contraDeLaAnulada.IndexAnulado = 0;
            anulada.IndexAnulado = 1;
            var lineas = new List<LineaVenta>
            {
                anulada,
                contraDeLaAnulada,
                Linea(2f, 1000f, LineaVenta.getIdEstado(LineaVenta.estados.Anulado))
            };

            CompletarAnulaciones(lineas);

            Assert.Equal(4, lineas.Count);
            Assert.Equal(0d, Total(lineas), 6);
        }

        [Fact]
        public void VentaSinAnuladas_NoAgregaNada()
        {
            var lineas = new List<LineaVenta> { Linea(1f, 100f, LineaVenta.getIdEstado(LineaVenta.estados.NoAnulado)) };
            CompletarAnulaciones(lineas);
            Assert.Single(lineas);
            Assert.Equal(100d, Total(lineas), 6);
        }
    }
}
