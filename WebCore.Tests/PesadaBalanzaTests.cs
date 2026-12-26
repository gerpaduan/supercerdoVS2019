// Historial de pesadas en el servidor: que se guarda, en que termino cada una, y los cuatro grupos de Analizar faltantes.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using Xunit;
using PesadaBalanza = Entidades.PesadaBalanza;
using Reglas = Negocio.PesadaBalanza;

namespace WebCore.Tests
{
    public class PesadaBalanzaTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 26, 18, 0, 0);
        private static readonly Guid Instalacion = Guid.NewGuid();

        private static PesadaBalanza Pesada(decimal kg, string? pantalla = "ventas", DateTime? desde = null, params long[] productos) => new PesadaBalanza
        {
            Codigo = Guid.NewGuid(), Instalacion = Instalacion, Equipo = "CAJA1", Marca = "Systel", Numero = 1, ConPantalla = pantalla != null,
            IdSucursal = 1, IdOperador = 2, Operador = "Ana", Pantalla = pantalla, Peso = kg,
            Desde = desde ?? Ahora.AddMinutes(-10), Hasta = (desde ?? Ahora.AddMinutes(-10)).AddSeconds(5),
            Productos = productos.Select(c => new ProductoPesada { Codigo = c }).ToList()
        };

        private static PesadaBalanza Con(PesadaBalanza p, params (long codigo, decimal kg, bool anulada)[] ventas)
        {
            p.Ventas = ventas.Select((v, i) => new PesadaVenta { CodigoPesada = p.Codigo, IdVenta = 100 + i, Codigo = v.codigo, Kg = v.kg, Anulada = v.anulada, VentaExiste = true }).ToList();
            return p;
        }

        // ---------------------------------------------------------------- lo que sube el navegador

        [Fact]
        public void RelojDeLaPcCorrido_SeCorrige_YConPocaDiferenciaSeRespeta()
        {
            var pc3HorasAdelantada = Reglas.Preparar(new[] { Pesada(1m, desde: Ahora.AddHours(3).AddMinutes(-10)) }, Ahora.AddHours(3), Ahora, 60).Single();
            Assert.Equal(Ahora.AddMinutes(-10), pc3HorasAdelantada.Desde);
            Assert.Equal(TimeSpan.FromSeconds(5), pc3HorasAdelantada.Hasta - pc3HorasAdelantada.Desde);

            Assert.Equal(Ahora.AddMinutes(-10), Reglas.Preparar(new[] { Pesada(1m) }, Ahora.AddSeconds(90), Ahora, 60).Single().Desde);
        }

        [Fact]
        public void LoQueQuedariaEnElFuturo_VaALaHoraActual()
        {
            Assert.Equal(Ahora, Reglas.Preparar(new[] { Pesada(1m, desde: Ahora.AddDays(2)) }, Ahora, Ahora, 60).Single().Hasta);
        }

        [Fact]
        public void DescartaLoInvalidoYLoVencido()
        {
            var sinCodigo = Pesada(1m); sinCodigo.Codigo = Guid.Empty;
            var sinFecha = Pesada(1m, desde: DateTime.MinValue);
            var alFinalDeLosTiempos = Pesada(1m, desde: DateTime.MaxValue.AddMinutes(-1));
            var validas = Reglas.Preparar(new[] { null!, sinCodigo, sinFecha, Pesada(0m), Pesada(-1m), Pesada(5000m), Pesada(1m, desde: Ahora.AddDays(-61)), Pesada(2m), alFinalDeLosTiempos },
                Ahora, Ahora, 60);
            Assert.Equal(new[] { 2m, 1m }, validas.Select(v => v.Peso));
            Assert.Empty(Reglas.Preparar(null, Ahora, Ahora, 60));
        }

        // Descartarla dejaria un hueco en la numeracion, y la pantalla avisaria que falta una pesada.
        [Theory]
        [InlineData(44 * 60, 24 * 60)] // algo quedo sobre el plato el fin de semana
        [InlineData(-5, 0)]            // atrasaron el reloj de la PC mientras se pesaba
        public void DuracionRara_SeAcortaYNoSeDescarta(int minutos, int esperados)
        {
            var p = Pesada(1m, desde: Ahora.AddDays(-3)); p.Hasta = p.Desde.AddMinutes(minutos);
            var v = Reglas.Preparar(new[] { p }, Ahora, Ahora, 60).Single();
            Assert.Equal(Ahora.AddDays(-3), v.Desde);
            Assert.Equal(TimeSpan.FromMinutes(esperados), v.Hasta - v.Desde);
        }

        [Fact]
        public void RecortaTextosYPantallaRara()
        {
            var p = Pesada(1m, "<script>", null, 5, -1); p.Equipo = new string('x', 200); p.Marca = null!;
            var v = Reglas.Preparar(new[] { p }, Ahora, Ahora, 60).Single();
            Assert.Null(v.Pantalla);
            Assert.Equal(64, v.Equipo.Length);
            Assert.Equal("", v.Marca);
            Assert.Equal(new long[] { 5 }, v.Productos.Select(x => x.Codigo));
        }

        // ---------------------------------------------------------------- resultado y totales

        [Theory]
        [InlineData(null, ResultadoPesada.SinVenta)]
        [InlineData("ventas", ResultadoPesada.SinVenta)]
        [InlineData("ventas-sin-conexion", ResultadoPesada.SinVenta)]
        [InlineData("inicio", ResultadoPesada.SinVenta)]
        [InlineData("stock", ResultadoPesada.OtraPantalla)]
        [InlineData("movimientos", ResultadoPesada.OtraPantalla)]
        [InlineData("elaborados", ResultadoPesada.OtraPantalla)]
        [InlineData("expendios", ResultadoPesada.OtraPantalla)]
        public void SinVentaSegunLaPantalla(string? pantalla, ResultadoPesada esperado) => Assert.Equal(esperado, Reglas.Clasificar(Pesada(1m, pantalla)));

        [Fact]
        public void VendidaAnuladaYDeMenos()
        {
            Assert.Equal(ResultadoPesada.Vendida, Reglas.Clasificar(Con(Pesada(1m), (1, 1m, true), (2, 1m, false))));
            Assert.Equal(ResultadoPesada.Anulada, Reglas.Clasificar(Con(Pesada(1m, "stock"), (1, 1m, true))));
            Assert.Equal(0.555m, Reglas.KgDeMenos(Con(Pesada(1.670m), (1, 1.115m, false))));
            Assert.Equal(0m, Reglas.KgDeMenos(Con(Pesada(1.670m), (1, 1m, false), (2, 0.665m, false))));   // 5 g: redondeo
            Assert.Equal(0m, Reglas.KgDeMenos(Con(Pesada(1.670m), (1, 1m, true))));
            Assert.Equal(0m, Reglas.KgDeMenos(Con(Pesada(1m), (1, 1.5m, false))));
        }

        [Fact]
        public void PorDefectoMuestraLoQueNoSeVendio_YLosTotalesCuentanTodo()
        {
            var ayer = Ahora.AddDays(-1);
            var a = Pesada(1m, desde: ayer); a.IdCierreCaja = 7;
            var b = Pesada(2m); b.IdCierreCaja = 8;
            var c = Pesada(0.5m, null); c.Operador = "";
            var lista = new[] { a, b, c, Con(Pesada(3m), (1, 3m, false)), Con(Pesada(4m), (1, 4m, true)), Pesada(5m, "stock") };

            var r = Reglas.Resumir(lista, false, 500);
            Assert.Equal(new[] { 4m, 0.5m, 2m, 1m }, r.Filas.Select(f => f.Peso));
            Assert.Equal((3, 3.5m, 1, 4m, 6), (r.SinVenta.Cantidad, r.SinVenta.Kg, r.Anuladas.Cantidad, r.Anuladas.Kg, r.TotalPesadas));
            Assert.Equal(new[] { 1m, 2.5m }, r.PorDia.Select(d => d.Kg));
            Assert.Equal(new int?[] { 7, 8, null }, r.PorCaja.Select(d => d.IdCierreCaja));
            Assert.Equal(r.SinVenta.Kg, r.PorCaja.Sum(d => d.Kg));

            Assert.Equal(6, Reglas.Resumir(lista, true, 500).Filas.Count);
            var cortada = Reglas.Resumir(lista, true, 2);
            Assert.Equal((2, 4, 6), (cortada.Filas.Count, cortada.FilasOmitidas, cortada.TotalPesadas));
        }

        [Fact]
        public void AvisaPesadasQueFaltanEHistorialReiniciado()
        {
            var salto = Pesada(1m); salto.FaltanAntes = 3;
            var nueva = Pesada(1m); nueva.HistorialReiniciado = true; nueva.Equipo = "CAJA2";
            var avisos = Reglas.Resumir(new[] { Pesada(1m), salto, nueva }, false, 500).Avisos;
            Assert.Equal(2, avisos.Count);
            Assert.StartsWith("Faltan 3 pesadas de la PC CAJA1", avisos[0]);
            Assert.StartsWith("El historial de la PC CAJA2 empezó de nuevo", avisos[1]);
            Assert.Empty(Reglas.Resumir(new[] { Pesada(1m) }, false, 500).Avisos);
        }

        [Fact]
        public void AlReabrirUnaVentaCadaLineaRecuperaSuPesada()
        {
            PesadaVenta E(long codigo, decimal kg) => new PesadaVenta { CodigoPesada = Guid.NewGuid(), Codigo = codigo, Kg = kg };
            var enlaces = new[] { E(1, 1m), E(1, 1m), E(2, 0.5m) };
            var r = Reglas.EmparejarLineas(enlaces, new Dictionary<int, PesadaVenta>
            {
                [10] = E(1, 1m), [11] = E(1, 1m), [12] = E(1, 1m), [13] = E(2, 0.7m), [14] = E(2, 0.5m)
            });
            Assert.Equal(new[] { 10, 11, 14 }, r.Keys.OrderBy(k => k));
            Assert.Equal(3, r.Values.Distinct().Count());
        }

        // ---------------------------------------------------------------- Analizar faltantes

        // Caso real del 18/11 en San Lorenzo: 2,085 kg de Matambre (16) cobrados como Osobucco (19).
        private static readonly ProductoAnalisisVm Matambre = new ProductoAnalisisVm { IdCorte = 68, Codigo = 16, Corte = "Matambre", Promedio = 0.93, Pesable = true };
        private static readonly long[] CodigosMatambre = { 16, 116 };   // 116: hijo que descuenta de su stock

        private static PesadasFaltanteVm Agrupar(params PesadaBalanza[] pesadas) =>
            AnalisisFaltantePesadas.Agrupar(pesadas, CodigosMatambre, Matambre, 2.194, new AnalisisFaltanteParametros());

        [Fact]
        public void CuatroGrupos_CadaPesadaEnUnoSolo()
        {
            var pesadas = new[]
            {
                Pesada(1.1m, "ventas", null, 16),                                   // sin vender
                Con(Pesada(1.2m), (16, 1.2m, true)),                                // se quito de la venta, sin producto en pantalla
                Pesada(1.3m, "ventas", null, 19, 116),                              // dos productos en pantalla, uno hijo
                Con(Pesada(2.085m, "ventas", null, 16), (19, 2.085m, false)),       // cobrada como otro
                Con(Pesada(1.5m, "ventas", null, 19), (16, 1m, false)),             // vendida con menos kilos
                Con(Pesada(1.5m, "ventas", null, 16), (16, 1m, false), (19, 0.5m, false)), // todo cobrado, en dos codigos
                Pesada(2.2m, null),                                                 // posible por cantidad
                Pesada(0.95m),                                                      // posible: una pieza
                Pesada(7m),                                                         // no encaja con nada
                Pesada(2.2m, "ventas", null, 19),                                   // sin venta, pero se sabe que era otro
                Con(Pesada(2.2m), (19, 2.2m, true)),                                // quitada: se sabe que era otro
                Con(Pesada(2.2m, "ventas", null, 19), (19, 2.2m, false)),           // vendida normal
                Pesada(2.2m, "stock", null, 16)                                     // no es de una venta
            };
            var g = Agrupar(pesadas);
            Assert.Equal(new[] { 1.1m, 1.2m, 1.3m }, g.SinVender.Select(x => x.Kg));
            Assert.Equal(new[] { 2.085m }, g.OtroCodigo.Select(x => x.Kg));
            Assert.Equal(new[] { 0.5m }, g.DeMenos.Select(x => x.Kg));
            Assert.Equal(new[] { (2.2m, 0), (0.95m, 1) }, g.Posibles.Select(x => (x.Kg, x.Piezas)));
            var todas = g.SinVender.Concat(g.OtroCodigo).Concat(g.DeMenos).Concat(g.Posibles).Select(x => x.Pesada).ToList();
            Assert.Equal(todas.Count, todas.Distinct().Count());
        }

        [Fact]
        public void LineaSospechosa_MuestraLaBalanzaYSiElFaltanteEstuvoEnPantalla()
        {
            LineaSospechosaVm L(int id, int venta, long codigo, double kg) => new LineaSospechosaVm { Linea = new LineaVentaAnalisisVm { IdLineaVenta = id, IdVenta = venta, Codigo = codigo, CantKg = kg } };
            var pesada = Con(Pesada(2.300m, "ventas", null, 16), (19, 2.085m, false));
            var lineas = new[] { L(1, 100, 19, 2.085), L(1, 100, 19, 2.085), L(2, 100, 19, 2.085), L(3, 100, 6, 2.085), L(4, 999, 19, 2.085) };
            AnalisisFaltantePesadas.MarcarLineas(lineas, new[] { pesada }, CodigosMatambre);
            Assert.Equal(new decimal?[] { 2.300m, 2.300m, null, null, null }, lineas.Select(l => l.KgBalanza));
            Assert.Equal(new[] { true, true, false, false, false }, lineas.Select(l => l.FaltanteEnPantalla));
        }
    }
}
