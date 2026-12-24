using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using Xunit;

namespace NegocioTests
{
    // Reglas del control de stock provisorio (Negocio.ControlStock, docs/DECISIONS.md 2026-12-24 (c)).
    public class ControlStockTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 24, 10, 40, 0);
        private static readonly Entidades.Usuario Admin = new Entidades.Usuario { Id = 7 };

        private static ControlStockLineaVm Linea(int id, decimal cantidad) => new ControlStockLineaVm { IdCorte = id, Cantidad = cantidad };

        private static MapaCorteStockVm Mapa(int origen, int stock, decimal factor = 1m) =>
            new MapaCorteStockVm { IdCorteOrigen = origen, IdCorteStock = stock, Factor = factor };

        private static StockTeoricoVm Teorico(int id, decimal teorico) =>
            new StockTeoricoVm { IdCorte = id, Codigo = id.ToString(), Producto = "P" + id, Teorico = teorico };

        // Producto 1: faltan 2,5. Producto 2: sobra 1. Producto 3: coincide.
        private static ControlStockResultadoVm TresProductos() => ControlStock.Comparar(
            new[] { Linea(1, 7.5m), Linea(2, 11m), Linea(3, 4m) },
            new[] { Mapa(1, 1), Mapa(2, 2), Mapa(3, 3) },
            new[] { Teorico(1, 10m), Teorico(2, 10m), Teorico(3, 4m) });

        private static List<CortePorCompra> Armar(params ControlStockAjusteItemVm[] items) =>
            ControlStock.ArmarLineasAjuste(TresProductos(), items, new Entidades.Compra { CreadoPor = Admin }, Ahora);

        private static ControlStockAjusteItemVm Item(int id, decimal calculado, decimal cantidad) =>
            new ControlStockAjusteItemVm { IdCorte = id, Calculado = calculado, Cantidad = cantidad };

        [Fact]
        public void SumaLasCargasRepetidas_YNegativoEsMercaderiaQueFalta()
        {
            var r = ControlStock.Comparar(new[] { Linea(1, 3m), Linea(1, 4.5m) }, new[] { Mapa(1, 1) }, new[] { Teorico(1, 10m) });

            var fila = Assert.Single(r.Filas);
            Assert.Equal(7.5m, fila.Pesado);
            Assert.Equal(-2.5m, fila.Diferencia);
            Assert.Equal(new[] { 1 }, fila.Origenes);
        }

        [Fact]
        public void SoloSalenLosProductosPesados_InclusoEnCero()
        {
            var r = ControlStock.Comparar(new[] { Linea(1, 0m) }, new[] { Mapa(1, 1) }, new[] { Teorico(1, 5m), Teorico(2, 8m) });
            Assert.Equal(-5m, r.Filas.Single().Diferencia);
        }

        [Fact]
        public void ProductoHijo_SeConvierteAlQueLlevaElStock_YSeSumaConEl()
        {
            var r = ControlStock.Comparar(new[] { Linea(1, 2m), Linea(5, 4m) }, new[] { Mapa(1, 1), Mapa(5, 1, 1.25m) }, new[] { Teorico(1, 7m) });

            var fila = Assert.Single(r.Filas);
            Assert.Equal(7m, fila.Pesado);
            Assert.Equal(0m, fila.Diferencia);
            Assert.Equal(new[] { 1, 5 }, fila.Origenes);
        }

        [Fact]
        public void ProductoSinStock_SeInformaAparte()
        {
            var r = ControlStock.Comparar(new[] { Linea(9, 1m) }, new MapaCorteStockVm[0], new[] { Teorico(1, 7m) });
            Assert.Empty(r.Filas);
            Assert.Equal(9, Assert.Single(r.SinComparar));
        }

        [Fact]
        public void ElAjustePropioSeDescuenta_YLaDiferenciaSigueSiendoLaOriginal()
        {
            // El ajuste de -2,5 ya dejó el teórico en 7,5: sin descontarlo parecería que coincide.
            var teorico = new[] { Teorico(1, 7.5m) };
            ControlStock.DescontarAjustePropio(teorico, new Dictionary<int, decimal> { [1] = -2.5m });
            var r = ControlStock.Comparar(new[] { Linea(1, 7.5m) }, new[] { Mapa(1, 1) }, teorico);
            Assert.Equal(-2.5m, r.Filas.Single().Diferencia);
        }

        [Fact]
        public void Ajuste_SoloLosElegidos_YSinTocarNoLlevaConstanciaDeCambio()
        {
            var linea = Assert.Single(Armar(Item(1, -2.5m, -2.5m)));
            Assert.Equal(1, linea.Corte.IdCorte);
            Assert.Equal(-2.5f, linea.CantKgs);
            Assert.Equal(-2.5m, linea.CantCalculada);
            Assert.Null(linea.IdModificadoPor);
            Assert.Null(linea.ModificadoFecha);
        }

        [Fact]
        public void Ajuste_ModificadoAMano_GuardaLoCalculadoQuienYCuando()
        {
            var linea = Assert.Single(Armar(Item(1, -2.5m, -2m)));
            Assert.Equal(-2f, linea.CantKgs);
            Assert.Equal(-2.5m, linea.CantCalculada);
            Assert.Equal(7, linea.IdModificadoPor);
            Assert.Equal(Ahora, linea.ModificadoFecha);
        }

        [Fact]
        public void Ajuste_SeRechaza_SiNoHayProductos_Repite_EsCero_OCambioLaDiferencia()
        {
            Assert.Throws<ControlStockException>(() => Armar());
            Assert.Throws<ControlStockException>(() => Armar(Item(1, -2.5m, -2.5m), Item(1, -2.5m, -1m)));
            Assert.Throws<ControlStockException>(() => Armar(Item(1, -2.5m, 0m)));
            Assert.Throws<ControlStockException>(() => Armar(Item(1, -2.4m, -2.4m)));
            Assert.Throws<ControlStockException>(() => Armar(Item(3, 0m, 1m)));
            Assert.Throws<ControlStockException>(() => Armar(Item(99, 1m, 1m)));
        }

        [Fact]
        public void ModificarUnAjusteGuardado_ConservaLaConstancia()
        {
            var ayer = Ahora.AddDays(-1);
            CortePorCompra L(int id, float cant) => new CortePorCompra { Corte = new Entidades.Corte { IdCorte = id }, CantKgs = cant };
            CortePorCompra Previa(int id, float cant, decimal calculada, int? quien = null)
            {
                var l = L(id, cant);
                l.CantCalculada = calculada;
                l.IdModificadoPor = quien;
                l.ModificadoFecha = quien == null ? (DateTime?)null : ayer;
                return l;
            }
            var previas = new[] { Previa(1, -2f, -2.5m, 3), Previa(2, 1f, 1m), Previa(4, -5f, -6m, 3) };
            var nuevas = new[] { L(1, -2f), L(2, 1.2f), L(4, -6f), L(8, 3f) };

            ControlStock.ConservarConstancia(previas, nuevas, Admin, Ahora);

            // Igual que antes: sigue la constancia original.
            Assert.Equal(3, nuevas[0].IdModificadoPor);
            Assert.Equal(ayer, nuevas[0].ModificadoFecha);
            // Cambiada ahora.
            Assert.Equal(1m, nuevas[1].CantCalculada);
            Assert.Equal(7, nuevas[1].IdModificadoPor);
            // Volvió a lo calculado.
            Assert.Equal(-6m, nuevas[2].CantCalculada);
            Assert.Null(nuevas[2].IdModificadoPor);
            // Agregada a mano: sin cantidad calculada.
            Assert.Null(nuevas[3].CantCalculada);
            Assert.Equal(7, nuevas[3].IdModificadoPor);
        }

        [Fact]
        public void MezclaDias_RechazaDosDias_PeroNoElQueCruzaLaMedianoche()
        {
            var noche = new DateTime(2026, 12, 23, 23, 30, 0);
            Assert.False(ControlStock.MezclaDias(new DateTime[0]));
            Assert.False(ControlStock.MezclaDias(new[] { noche, noche.AddHours(-12) }));
            Assert.False(ControlStock.MezclaDias(new[] { noche, noche.AddHours(2) }));
            Assert.True(ControlStock.MezclaDias(new[] { noche, noche.AddHours(10) }));
        }
    }
}
