// Tests de la clasificacion de lineas para los filtros de descuento/recargo y anulaciones de Ventas > Lineas.
using System.Collections.Generic;
using System.Linq;
using Entidades;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    public class LineasVentaClasificacionTests
    {
        private static LineaVenta Linea(int id, float kg = 1, float bonificacion = 0, float ajuste = 0, int estado = 0, int anulaA = 0)
            => new LineaVenta { IdLineaVenta = id, CantKg = kg, PrecioKg = 100, Bonificacion = bonificacion, AjustePrecio = ajuste, Estado = estado, IndexAnulado = anulaA };

        [Theory]
        [InlineData(10f, -10f, "desc", "Desc. 10 %")]
        [InlineData(-5f, 5f, "rec", "Rec. 5 %")]
        [InlineData(0f, -350f, "precio", "Lista - $ 350,00")]
        [InlineData(0f, 12.5f, "precio", "Lista + $ 12,50")]
        [InlineData(0f, 0f, "", "")]
        [InlineData(0.001f, 0.004f, "", "")]   // ruido de float
        public void Descuento_ElPorcentajeMandaYSinElDecideElAjuste(float bonificacion, float ajuste, string tipo, string texto)
        {
            Assert.Equal(tipo, LineasVentaClasificacion.TipoDescuento(bonificacion, ajuste));
            Assert.Equal(texto, LineasVentaClasificacion.TextoDescuento(bonificacion, ajuste));
        }

        [Fact]
        public void Anulacion_MarcaLaOriginalYSuContraYSoloMuestraUnaFilaPorItem()
        {
            var normal = Linea(1);
            var original = Linea(2, kg: 2);
            var contra = Linea(3, kg: -2, estado: 1, anulaA: 2);

            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { normal, original, contra });

            Assert.True(marcas.ConAnulacion);
            Assert.False(marcas.Cancelada);
            Assert.Equal("", marcas.Lineas[normal].TipoAnulacion);
            Assert.Equal("original", marcas.Lineas[original].TipoAnulacion);
            Assert.Equal("contra", marcas.Lineas[contra].TipoAnulacion);
            Assert.Equal(new[] { original }, new[] { normal, original, contra }.Where(l => marcas.Lineas[l].SoloAnulado));
        }

        [Fact]
        public void VentaCancelada_CuandoTodoQuedoAnulado()
        {
            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { Linea(1), Linea(2, kg: -1, estado: 1, anulaA: 1) });

            Assert.True(marcas.Cancelada);
        }

        [Fact]
        public void ContraSinOriginal_NoSePierdeEnSoloAnulado_NiMarcaLaVentaComoCancelada()
        {
            var suelta = Linea(5, kg: -1, estado: 1, anulaA: -1);

            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { suelta });

            Assert.True(marcas.Lineas[suelta].SoloAnulado);
            Assert.True(marcas.ConAnulacion);
            Assert.False(marcas.Cancelada);
        }

        [Fact]
        public void VentaSinAnulaciones_NoSeMarca()
        {
            // IndexAnulado = 0 es el valor de una linea normal (no apunta a ninguna).
            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { Linea(1), Linea(2) });

            Assert.False(marcas.ConAnulacion);
            Assert.False(marcas.Cancelada);
            Assert.DoesNotContain(marcas.Lineas.Values, m => m.SoloAnulado);
        }

        [Theory]
        [InlineData("desc", "", false, false, false)]    // la linea no tiene descuento
        [InlineData("", "", false, false, true)]
        [InlineData("", "ventas", false, false, false)]
        [InlineData("", "ventas", true, false, true)]
        [InlineData("", "solo", true, false, false)]
        [InlineData("", "solo", true, true, true)]
        public void Coincide_CombinaLosDosFiltros(string descuento, string anulaciones, bool ventaConAnulacion, bool soloAnulado, bool esperado)
        {
            var linea = new LineaVentaMarcas { SoloAnulado = soloAnulado };

            Assert.Equal(esperado, LineasVentaClasificacion.Coincide(linea, ventaConAnulacion, descuento, anulaciones));
        }

        [Theory]
        [InlineData(" DESC ", "desc", "")]
        [InlineData("solo", "", "solo")]
        [InlineData("cualquiera", "", "")]
        [InlineData(null, "", "")]
        public void FiltrosDeLaUrl_SoloSeAceptanLosConocidos(string? valor, string descuento, string anulaciones)
        {
            Assert.Equal(descuento, LineasVentaClasificacion.NormalizarFiltroDescuento(valor));
            Assert.Equal(anulaciones, LineasVentaClasificacion.NormalizarFiltroAnulaciones(valor));
        }

        // ---- Taras de balanza (2026-12-07, ver docs/DECISIONS.md "Taras de balanza") ----

        private static LineaVenta Pesada(int id, int idCorte, float kg, bool balanza, bool pesable = true)
            => new LineaVenta { IdLineaVenta = id, CantKg = kg, PrecioKg = 100, PesoBalanza = balanza, Corte = new Corte { IdCorte = idCorte, Pesable = pesable } };

        private static TaraBalanzaLinea Tara(int idCorte, decimal kg, string estado, decimal taraKg = 1m)
            => new TaraBalanzaLinea { IdCorte = idCorte, CantKg = kg, KgRealPosible = kg + taraKg, Estado = estado };

        [Fact]
        public void Peso_SoloConDatoConfiableYProductoPesable()
        {
            var balanza = Pesada(1, 10, 1.2f, balanza: true);
            var mano = Pesada(2, 11, 0.5f, balanza: false);
            var unidad = Pesada(3, 12, 2f, balanza: false, pesable: false);

            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { balanza, mano, unidad }, marcaBalanzaConfiable: true);
            Assert.Equal("bal", marcas.Lineas[balanza].Peso);
            Assert.Equal("mano", marcas.Lineas[mano].Peso);
            Assert.Equal("", marcas.Lineas[unidad].Peso);
            Assert.True(marcas.ConLineasAMano);

            // Venta vieja (antes de la fecha de corte): sin marca, aunque el dato diga balanza.
            var vieja = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { balanza, mano });
            Assert.Equal("", vieja.Lineas[balanza].Peso);
            Assert.False(vieja.ConLineasAMano);
        }

        [Fact]
        public void Tara_GuardadaEnLaLineaMarcaConTaraYAdvertenciaMantieneConfirmada()
        {
            // 2026-12-09: lineaventa.tarakg marca "con" (los dos motores); con advertencia registrada sigue "confirmada"
            // y el valor sale de la columna.
            var conTara = Pesada(1, 10, 0.8f, balanza: true);
            conTara.TaraKg = 0.010m;
            var advertida = Pesada(2, 11, 0.5f, balanza: true);
            advertida.TaraKg = 0.810m;
            var sinTara = Pesada(3, 12, 0.3f, balanza: true);

            var marcas = LineasVentaClasificacion.Clasificar(new[] { conTara, advertida, sinTara }, true,
                new List<TaraBalanzaLinea> { Tara(11, 0.5m, TaraBalanzaLinea.EstadoConfirmada) });

            Assert.Equal("con", marcas.Lineas[conTara].Tara);
            Assert.Equal(0.010m, marcas.Lineas[conTara].TaraKg);
            Assert.Equal("confirmada", marcas.Lineas[advertida].Tara);
            Assert.Equal(0.810m, marcas.Lineas[advertida].TaraKg);
            Assert.Equal("", marcas.Lineas[sinTara].Tara);
            Assert.True(LineasVentaClasificacion.Coincide(marcas.Lineas[conTara], false, "", "", "", "con"));
            Assert.False(LineasVentaClasificacion.Coincide(marcas.Lineas[conTara], false, "", "", "", "confirmada"));
        }

        [Fact]
        public void SinTara_SoloPesadaEnBalanzaSinTaraYConDatoConfiable()
        {
            var sinTara = Pesada(1, 10, 0.3f, balanza: true);
            var conTara = Pesada(2, 11, 0.8f, balanza: true);
            conTara.TaraKg = 0.010m;
            var advertida = Pesada(3, 12, 0.5f, balanza: true);
            var mano = Pesada(4, 13, 0.4f, balanza: false);
            var unidad = Pesada(5, 14, 2f, balanza: false, pesable: false);
            var lineas = new List<LineaVenta> { sinTara, conTara, advertida, mano, unidad };
            var taras = new List<TaraBalanzaLinea> { Tara(12, 0.5m, TaraBalanzaLinea.EstadoConfirmada) };

            var marcas = LineasVentaClasificacion.Clasificar(lineas, true, taras, sinTaraConfiable: true);
            Assert.Equal(new[] { sinTara }, lineas.Where(l => LineasVentaClasificacion.Coincide(marcas.Lineas[l], false, "", "", "", "sin")));

            // Venta anterior a la tara por linea: no se puede afirmar que no hubo tara.
            var vieja = LineasVentaClasificacion.Clasificar(lineas, true, taras);
            Assert.DoesNotContain(vieja.Lineas.Values, m => m.SinTara);
        }

        [Fact]
        public void Tara_SeEnlazaPorProductoYKgPrefiriendoLaLineaDeBalanza()
        {
            var otra = Pesada(1, 10, 0.1f, balanza: false);
            var vendida = Pesada(2, 10, 0.1f, balanza: true);
            var distinta = Pesada(3, 10, 0.25f, balanza: true);

            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { otra, vendida, distinta }, true,
                new List<TaraBalanzaLinea> { Tara(10, 0.1m, TaraBalanzaLinea.EstadoConfirmada) });

            Assert.Equal("confirmada", marcas.Lineas[vendida].Tara);
            Assert.Equal(1m, marcas.Lineas[vendida].TaraKg);
            Assert.Equal("", marcas.Lineas[otra].Tara);
            Assert.Equal("", marcas.Lineas[distinta].Tara);
            Assert.True(marcas.ConTara);
            Assert.True(marcas.ConTaraConfirmada);
        }

        [Fact]
        public void Tara_DosRegistrosIgualesMarcanDosLineasYConfirmadaVaPrimero()
        {
            var a = Pesada(1, 10, 0.3f, balanza: true);
            var b = Pesada(2, 10, 0.3f, balanza: true);

            var marcas = LineasVentaClasificacion.Clasificar(new List<LineaVenta> { a, b }, true, new List<TaraBalanzaLinea>
            {
                Tara(10, 0.3m, TaraBalanzaLinea.EstadoPosible),
                Tara(10, 0.3m, TaraBalanzaLinea.EstadoConfirmada)
            });

            Assert.Equal("confirmada", marcas.Lineas[a].Tara);
            Assert.Equal("posible", marcas.Lineas[b].Tara);
        }

        [Theory]
        [InlineData("bal", "", true)]
        [InlineData("mano", "", false)]
        [InlineData("", "con", true)]
        [InlineData("", "confirmada", false)]
        [InlineData("bal", "con", true)]
        public void Coincide_FiltrosDePesoYTara(string filtroPeso, string filtroTara, bool esperado)
        {
            var marcas = new LineaVentaMarcas { Peso = "bal", Tara = "posible" };
            Assert.Equal(esperado, LineasVentaClasificacion.Coincide(marcas, false, "", "", filtroPeso, filtroTara));
        }

        [Theory]
        [InlineData("BAL", "bal")]
        [InlineData("mano", "mano")]
        [InlineData("otro", "")]
        [InlineData(null, "")]
        public void NormalizarFiltroPeso_SoloValoresConocidos(string? valor, string esperado)
            => Assert.Equal(esperado, LineasVentaClasificacion.NormalizarFiltroPeso(valor));

        [Theory]
        [InlineData("con", "con")]
        [InlineData("Confirmada", "confirmada")]
        [InlineData("Sin", "sin")]
        [InlineData("posible", "")]
        public void NormalizarFiltroTara_SoloValoresConocidos(string valor, string esperado)
            => Assert.Equal(esperado, LineasVentaClasificacion.NormalizarFiltroTara(valor));

        // Filtro "Cantidad / kg" (2026-12-12): limites por querystring.
        [Theory]
        [InlineData("1.5", "1.5")]
        [InlineData("1,5", "1.5")]
        [InlineData(" 2 ", "2")]
        [InlineData("0.12345", "0.123")]
        [InlineData("0.0005", "0.001")]
        [InlineData("", null)]
        [InlineData(null, null)]
        [InlineData("-1", null)]
        [InlineData("abc", null)]
        [InlineData("1.000,5", null)]
        public void NormalizarCantidad_PuntoOComaYLoInvalidoEsSinLimite(string? valor, string? esperado)
            => Assert.Equal(esperado == null ? (decimal?)null : decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture),
                LineasVentaClasificacion.NormalizarCantidad(valor));

        [Theory]
        [InlineData(1.5, 1.0, 2.0, true)]
        [InlineData(1.0, 1.0, 2.0, true)]      // limites inclusive
        [InlineData(2.0, 1.0, 2.0, true)]
        [InlineData(2.001, 1.0, 2.0, false)]
        [InlineData(0.999, 1.0, 2.0, false)]
        [InlineData(1.9999, 1.0, 2.0, true)]   // se ve 2,000: entra
        [InlineData(-1.5, 1.0, 2.0, true)]     // renglon de anulacion: valor absoluto
        [InlineData(5.0, 1.0, null, true)]     // solo minimo
        [InlineData(0.5, null, 1.0, true)]     // solo maximo
        [InlineData(7.0, null, null, true)]    // sin limites
        [InlineData(1.5, 2.0, 1.0, false)]     // minimo > maximo: nada
        public void CoincideCantidad_RangoInclusiveSobreLaCantidadQueSeVe(double cantidad, double? minima, double? maxima, bool esperado)
            => Assert.Equal(esperado, LineasVentaClasificacion.CoincideCantidad((decimal)cantidad,
                minima.HasValue ? (decimal)minima.Value : null, maxima.HasValue ? (decimal)maxima.Value : null));

        [Fact]
        public void CoincideCantidad_UnaVentaConAnulacionQuedaConSuPareja()
        {
            var original = Linea(1, kg: 1.25f);
            var contra = Linea(2, kg: -1.25f, estado: 1, anulaA: 1);
            var otra = Linea(3, kg: 4f);
            var lineas = new List<LineaVenta> { original, contra, otra }
                .Where(l => LineasVentaClasificacion.CoincideCantidad(System.Convert.ToDecimal(l.CantKg), 1m, 2m))
                .ToList();
            Assert.Equal(new[] { 1, 2 }, lineas.Select(l => l.IdLineaVenta));
        }
    }
}
