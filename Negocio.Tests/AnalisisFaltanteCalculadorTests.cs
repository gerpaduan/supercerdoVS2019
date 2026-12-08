using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using Xunit;

namespace NegocioTests
{
    // Cubre las reglas de "¿Con qué código se vendió el faltante?" (Negocio.AnalisisFaltanteCalculador, docs/DECISIONS.md
    // 2026-12-07). El caso central es el real que dio el usuario: San Lorenzo, 18/11/2026 18:40, se cobraron 2,085 kg como
    // Osobucco (cód. 19) y era Matambre (cód. 16); el balance 16/11 -> 23/11 dio Matambre +2,194 y Osobucco -2,045.
    public class AnalisisFaltanteCalculadorTests
    {
        private static readonly DateTime Dia = new DateTime(2026, 11, 18);

        private static readonly ProductoAnalisisVm Matambre = Prod(68, 16, "Matambre", 19864, 0.93);
        private static readonly ProductoAnalisisVm Osobucco = Prod(53, 19, "Osobucco", 6480.49, 0);
        private static readonly ProductoAnalisisVm Pechito = Prod(24, 24, "Pechito", 17848, 0.94);
        private static readonly ProductoAnalisisVm Milanesa = Prod(17, 17, "Milanesa", 9991, 0);
        private static readonly ProductoAnalisisVm Colita = Prod(6, 6, "Colita de Cuadril", 10280, 0.75);
        private static readonly ProductoAnalisisVm PulpaBondiola = Prod(27, 27, "Pulpa Bondiola", 13700, 0.40);
        private static readonly ProductoAnalisisVm BolsonPerro = Prod(99, 99, "Bolson perro", 500, 0, pesable: false);

        private static ProductoAnalisisVm Prod(int id, long codigo, string nombre, double precio, double promedio, bool pesable = true, string tipo = "Corte")
        {
            return new ProductoAnalisisVm { IdCorte = id, Codigo = codigo, Corte = nombre, PrecioKg = precio, Promedio = promedio, Pesable = pesable, Tipo = tipo, IdCorteMaestro = 44 };
        }

        private static BalanceCorteVm Bal(ProductoAnalisisVm p, double faltante)
        {
            return new BalanceCorteVm { IdCorte = p.IdCorte, Codigo = p.Codigo, Corte = p.Corte, Faltante = faltante, Pesable = p.Pesable };
        }

        private static int _idLinea = 1000;

        private static LineaVentaAnalisisVm Linea(ProductoAnalisisVm p, double kg, double precio, int idVenta, DateTime fecha, int vendedor = 22)
        {
            return new LineaVentaAnalisisVm
            {
                IdLineaVenta = ++_idLinea, IdVenta = idVenta, FechaVenta = fecha, IdVendedor = vendedor, Vendedor = "Usuario " + vendedor,
                IdCorte = p.IdCorte, Codigo = p.Codigo, Corte = p.Corte, CantKg = kg, PrecioKg = precio,
                Promedio = p.Promedio, Pesable = p.Pesable, IdCorteStock = p.IdCorte, Factor = 1
            };
        }

        private static Dictionary<int, ProductoAnalisisVm> Catalogo()
        {
            return new[] { Matambre, Osobucco, Pechito, Milanesa, Colita, PulpaBondiola, BolsonPerro }.ToDictionary(x => x.IdCorte);
        }

        private static List<BalanceCorteVm> BalanceReal()
        {
            return new List<BalanceCorteVm>
            {
                Bal(Colita, 2.235), Bal(Matambre, 2.194), Bal(Osobucco, -2.045), Bal(Pechito, -1.635), Bal(Milanesa, -3.571)
            };
        }

        private static List<LineaVentaAnalisisVm> LineasReales()
        {
            return new List<LineaVentaAnalisisVm>
            {
                Linea(Milanesa, 2.045, 9990, 1390170, Dia.AddDays(-1).AddHours(12), 24),
                Linea(Osobucco, 2.085, 6476.11, 1390245, Dia.AddHours(18).AddMinutes(40)),
                Linea(Pechito, 2.145, 17848.05, 1390249, Dia.AddHours(18).AddMinutes(57)),
                Linea(Osobucco, 0.6, 6476.11, 1390300, Dia.AddDays(1)),
                Linea(BolsonPerro, 2, 500, 1390211, Dia.AddHours(10), 24)
            };
        }

        private static AnalisisFaltanteParametros Param()
        {
            return new AnalisisFaltanteParametros(); // margen 200 g, ±25 %, hasta 3 piezas
        }

        private static List<CandidatoFaltanteVm> Analizar(ProductoAnalisisVm faltante, double kg, List<BalanceCorteVm> balance,
            List<LineaVentaAnalisisVm> lineas, Dictionary<int, double> historico = null, double dias = 7.2)
        {
            var reparto = AnalisisFaltanteCalculador.Repartir(balance, Param());
            return AnalisisFaltanteCalculador.Analizar(faltante, kg, balance, reparto, lineas, historico, dias, Catalogo(), Param());
        }

        // ---- Reparto ----

        [Fact]
        public void Repartir_CadaVendidoDeMasExplicaUnSoloFaltante_ElMasParecidoPrimero()
        {
            var reparto = AnalisisFaltanteCalculador.Repartir(BalanceReal(), Param());

            var matambre = reparto.Single(r => r.Faltante.IdCorte == Matambre.IdCorte);
            Assert.True(matambre.Explicado);
            Assert.Equal(Osobucco.IdCorte, matambre.Sobrante.IdCorte);
            Assert.Equal(0.149, matambre.Diferencia, 3);

            // La colita también entraba en el margen con el osobuco (dif. 190 g), pero el matambre está más cerca.
            var colita = reparto.Single(r => r.Faltante.IdCorte == Colita.IdCorte);
            Assert.False(colita.Explicado);
            Assert.Null(colita.Sobrante);
            Assert.Equal(Osobucco.IdCorte, colita.MejorAlternativa.IdCorte);
            Assert.True(colita.MejorAlternativaYaAsignada);
        }

        [Fact]
        public void Repartir_FueraDelMargen_NoSeExplica()
        {
            var reparto = AnalisisFaltanteCalculador.Repartir(new[] { Bal(Matambre, 2.194), Bal(Pechito, -1.635) }, Param());

            Assert.False(reparto.Single().Explicado);
            Assert.Equal(Pechito.IdCorte, reparto.Single().MejorAlternativa.IdCorte);
            Assert.False(reparto.Single().MejorAlternativaYaAsignada);
        }

        [Fact]
        public void Repartir_NoMezclaKilosConUnidades()
        {
            var huevo = Prod(304, 304, "Huevo", 300, 0, pesable: false);
            var reparto = AnalisisFaltanteCalculador.Repartir(new[] { Bal(huevo, 2), Bal(Osobucco, -2) }, Param());

            Assert.False(reparto.Single().Explicado);
            Assert.Null(reparto.Single().MejorAlternativa);
        }

        [Fact]
        public void Repartir_NoPesables_UsanElMargenEnUnidades()
        {
            var huevo = Prod(304, 304, "Huevo", 300, 0, pesable: false);
            var reparto = AnalisisFaltanteCalculador.Repartir(new[] { Bal(huevo, 12), Bal(BolsonPerro, -11) }, Param());

            Assert.True(reparto.Single().Explicado); // margen 1 unidad
        }

        // Prueba en pantalla del 2026-12-08: con margen 200 g, Lomo Env./Vacío +0,055 quedaba "explicado" por Codeguín −0,001.
        [Fact]
        public void Repartir_FaltanteChico_NoLoExplicaUnSobranteDesproporcionado()
        {
            var lomo = Prod(70, 70, "Lomo Env./Vacio", 20000, 0);
            var codeguin = Prod(43, 43, "Codeguín", 9000, 0);
            var reparto = AnalisisFaltanteCalculador.Repartir(new[] { Bal(lomo, 0.055), Bal(codeguin, -0.001) }, Param());

            Assert.False(reparto.Single().Explicado);
            Assert.Equal(codeguin.IdCorte, reparto.Single().MejorAlternativa.IdCorte); // queda como pista
        }

        [Fact]
        public void Repartir_FaltanteChico_ProporcionalSiSeExplica()
        {
            var churrasquito = Prod(9, 9, "Churrasquito", 15000, 0);
            var bondiolaFeteada = Prod(81, 81, "Bondiola Feteada", 15000, 0);
            var reparto = AnalisisFaltanteCalculador.Repartir(new[] { Bal(churrasquito, 0.284), Bal(bondiolaFeteada, -0.28) }, Param());

            Assert.True(reparto.Single().Explicado);
        }

        [Theory]
        [InlineData(0.055, 0.001, false)] // dentro del margen pero 2 % de lo que faltó
        [InlineData(0.100, 0.050, true)]  // justo la mitad
        [InlineData(0.100, 0.049, false)]
        [InlineData(2.194, 2.045, true)]  // caso real: manda el margen
        [InlineData(2.194, 1.900, false)] // proporcional pero fuera del margen
        public void Encaja_MargenYProporcion(double faltante, double comparado, bool esperado)
        {
            Assert.Equal(esperado, AnalisisFaltanteCalculador.Encaja(comparado, faltante, 0.2, 0.5));
        }

        [Fact]
        public void Cercania_Desproporcionado_BajaEnProporcion()
        {
            Assert.Equal(1, AnalisisFaltanteCalculador.Cercania(0.05, 0.1, 0.2, 0.5), 6);
            Assert.Equal(0.02, AnalisisFaltanteCalculador.Cercania(0.001, 0.1, 0.2, 0.5), 6); // cociente 0,01 / 0,5
            Assert.Equal(1, AnalisisFaltanteCalculador.Cercania(0.001, 0.1, 0.2), 6);          // sin proporción, como antes
        }

        [Fact]
        public void Analizar_FaltanteChico_UnaLineaDesproporcionadaNoEsPesadaQueCoincide()
        {
            var faltante = Prod(70, 70, "Lomo Env./Vacio", 20000, 0);
            var catalogo = Catalogo(); catalogo[faltante.IdCorte] = faltante;
            var lineas = new List<LineaVentaAnalisisVm> { Linea(Osobucco, 0.010, 6476, 1, Dia), Linea(Pechito, 0.060, 17848, 2, Dia) };
            var balance = new List<BalanceCorteVm> { Bal(faltante, 0.055) };

            var candidatos = AnalisisFaltanteCalculador.Analizar(faltante, 0.055, balance,
                AnalisisFaltanteCalculador.Repartir(balance, Param()), lineas, null, 7, catalogo, Param());

            Assert.DoesNotContain(candidatos, c => c.Producto.IdCorte == Osobucco.IdCorte && c.SenalPesada > 0);
            Assert.Contains(candidatos, c => c.Producto.IdCorte == Pechito.IdCorte && c.SenalPesada == 1);
        }

        // ---- Piezas y códigos ----

        [Theory]
        [InlineData(1.0, true, 1)]
        [InlineData(0.8, true, 1)]
        [InlineData(0.6, false, 0)]   // ejemplo del usuario: con promedio 1 kg, 600 g es sospechoso
        [InlineData(1.5, false, 0)]   // ejemplo del usuario: 1,5 kg tampoco es ni 1 ni 2 piezas
        [InlineData(2.1, true, 2)]
        [InlineData(3.2, true, 3)]
        [InlineData(4.0, false, 0)]   // 4 piezas supera el máximo de 3
        public void EncajaEnPiezas_UnaOVariasPiezasConDesvioPorRaizDeN(double kg, bool encaja, int piezas)
        {
            int n;
            Assert.Equal(encaja, AnalisisFaltanteCalculador.EncajaEnPiezas(kg, 1.0, 0.25, 3, out n));
            Assert.Equal(piezas, n);
        }

        [Fact]
        public void EncajaEnPiezas_SinPromedioNuncaEncaja()
        {
            int n;
            Assert.False(AnalisisFaltanteCalculador.EncajaEnPiezas(1, 0, 0.25, 3, out n));
        }

        [Fact]
        public void EncajaEnPiezas_CasoReal_2085EsDosMatambres()
        {
            int n;
            Assert.True(AnalisisFaltanteCalculador.EncajaEnPiezas(2.085, 0.93, 0.25, 3, out n));
            Assert.Equal(2, n);
        }

        [Theory]
        [InlineData(16, 19, true)]    // un dígito cambiado
        [InlineData(123, 132, true)]  // dígitos vecinos invertidos
        [InlineData(16, 160, true)]   // un dígito de más
        [InlineData(16, 24, false)]
        [InlineData(16, 16, false)]   // el mismo código no es "parecido"
        public void CodigoParecido_ErroresDeTipeo(long a, long b, bool esperado)
        {
            Assert.Equal(esperado, AnalisisFaltanteCalculador.CodigoParecido(a, b));
        }

        // ---- Ranking ----

        [Fact]
        public void Analizar_CasoReal_OsobuccoPrimeroConLaLineaDeLas1840()
        {
            var candidatos = Analizar(Matambre, 2.194, BalanceReal(), LineasReales());

            var primero = candidatos.First();
            Assert.Equal(Osobucco.IdCorte, primero.Producto.IdCorte);
            Assert.Equal(1, primero.SenalBalance);
            Assert.Equal(1, primero.SenalPesada);
            Assert.Equal(1, primero.SenalCodigo);

            // Solo la línea que coincide; la de 0,6 kg no pesa como matambre ni coincide.
            var linea = primero.LineasSospechosas.Single();
            Assert.Equal(1390245, linea.Linea.IdVenta);
            Assert.True(linea.Coincide);
            Assert.Equal(2, linea.PiezasDelFaltante);
            Assert.Equal(2.085 * (19864 - 6476.11), linea.ImpactoPesos, 2);
            Assert.Equal(linea.ImpactoPesos, primero.ImpactoPesos, 2);
            Assert.True(AnalisisFaltanteCalculador.HayExplicacion(candidatos));
        }

        [Fact]
        public void Analizar_UnVendidoDeMasYaUsadoPorOtroFaltanteNoSumaBalance()
        {
            var candidatos = Analizar(Colita, 2.235, BalanceReal(), LineasReales());

            var osobucco = candidatos.Single(c => c.Producto.IdCorte == Osobucco.IdCorte);
            Assert.Equal(0, osobucco.SenalBalance);
            Assert.Equal(Matambre.IdCorte, osobucco.SobranteAsignadoA.IdCorte);
            Assert.True(osobucco.VendidoDeMas > 0);
        }

        [Fact]
        public void Analizar_NoComparaConProductosDeOtraUnidad()
        {
            var candidatos = Analizar(Matambre, 2.0, BalanceReal(), LineasReales());

            Assert.DoesNotContain(candidatos, c => c.Producto.IdCorte == BolsonPerro.IdCorte);
        }

        [Fact]
        public void Analizar_SinEvidenciaDeVenta_NoHayCandidatosNiExplicacion()
        {
            var candidatos = Analizar(Matambre, 5.0, new List<BalanceCorteVm> { Bal(Matambre, 5.0) }, new List<LineaVentaAnalisisVm>());

            Assert.Empty(candidatos);
            Assert.False(AnalisisFaltanteCalculador.HayExplicacion(candidatos));
        }

        [Fact]
        public void Analizar_LineaFueraDeSuPromedioQuePesaComoPiezaDelFaltante()
        {
            // Pulpa Bondiola promedio 0,40: 0,95 kg no es 1, 2 ni 3 piezas suyas, pero sí 1 matambre (0,93 ± 25 %).
            var lineas = new List<LineaVentaAnalisisVm> { Linea(PulpaBondiola, 0.95, 13700, 1390400, Dia) };
            var candidatos = Analizar(Matambre, 2.194, new List<BalanceCorteVm>(), lineas);

            var pulpa = candidatos.Single();
            Assert.Equal(1, pulpa.SenalPieza);
            Assert.Equal(0, pulpa.SenalPesada);
            var linea = pulpa.LineasSospechosas.Single();
            Assert.True(linea.FueraDePromedioPropio);
            Assert.Equal(1, linea.PiezasDelFaltante);
        }

        [Fact]
        public void Analizar_VentasPorEncimaDeSuRitmo()
        {
            // Milanesa vende 1 kg/día normalmente; en 7 días vendió 9,2 kg: 2,2 kg de más, lo que faltó de matambre.
            var lineas = Enumerable.Range(0, 4).Select(i => Linea(Milanesa, 2.3, 9990, 1390500 + i, Dia.AddDays(i))).ToList();
            var candidatos = Analizar(Matambre, 2.2, new List<BalanceCorteVm>(), lineas,
                new Dictionary<int, double> { { Milanesa.IdCorte, 1.0 } }, 7);

            var milanesa = candidatos.Single();
            Assert.Equal(2.2, milanesa.ExcesoRitmo, 3);
            Assert.Equal(1, milanesa.SenalRitmo);
        }

        [Fact]
        public void Analizar_UnaLineaQueRepartoStockEnDosProductosNoSeDuplica()
        {
            var linea = Linea(Osobucco, 2.1, 6476, 1390600, Dia);
            var copia = Linea(Osobucco, 2.1, 6476, 1390600, Dia);
            copia.IdLineaVenta = linea.IdLineaVenta;
            var candidatos = Analizar(Matambre, 2.1, new List<BalanceCorteVm>(), new List<LineaVentaAnalisisVm> { linea, copia });

            Assert.Single(candidatos.Single().LineasSospechosas);
        }

        [Fact]
        public void Analizar_CantidadCeroEsError()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Analizar(Matambre, 0, BalanceReal(), LineasReales()));
        }

        [Fact]
        public void MargenPara_GramosEnPesablesYUnidadesEnLosDemas()
        {
            var p = new AnalisisFaltanteParametros { MargenGramos = 150, MargenUnidades = 2 };
            Assert.Equal(0.15, p.MargenPara(true), 6);
            Assert.Equal(2, p.MargenPara(false), 6);
        }
    }
}
