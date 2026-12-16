using WebCore.Controllers;
using WebCore.Models;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Asistente "Cobros con tarjeta paso a paso" (Mercado Pago Point, etapa 4, 2026-12-16): en que paso se retoma, hasta
    // donde se puede avanzar y que cuenta como hecho. Ver Services/MercadoPago/MpAsistente.cs.
    public class MercadoPagoAsistenteTests
    {
        private static MpAsistenteEstado Estado(bool conectada = true, int vinculados = 1, int listos = 1, bool prueba = true,
                                                bool hayPcs = true, bool pcConPoint = true, int alcanzado = 0) => new()
        {
            Conectada = conectada,
            PointsVinculados = vinculados,
            PointsListos = listos,
            PruebaCorrecta = prueba,
            HayPcs = hayPcs,
            AlgunaPcConPoint = pcConPoint,
            PasoAlcanzado = alcanzado
        };

        [Fact]
        public void Retomar_PrimeraVez_EmpiezaPorAntesDeEmpezar() =>
            Assert.Equal(MpPasoAsistente.AntesDeEmpezar,
                MpAsistente.PasoParaRetomar(Estado(conectada: false, vinculados: 0, listos: 0, prueba: false, pcConPoint: false)));

        [Fact]
        public void Retomar_YaPasoAntesDeEmpezarSinConectar_VaAConectar() =>
            Assert.Equal(MpPasoAsistente.Conectar,
                MpAsistente.PasoParaRetomar(Estado(conectada: false, vinculados: 0, listos: 0, alcanzado: 3)));

        [Fact]
        public void Retomar_ConectadaDesdeElPanel_NoMuestraAntesDeEmpezar() =>
            Assert.Equal(MpPasoAsistente.Points, MpAsistente.PasoParaRetomar(Estado(vinculados: 0, listos: 0, alcanzado: 0)));

        [Fact]
        public void Retomar_ConPointVinculadoSinActivar_VaADejarlosListos() =>
            Assert.Equal(MpPasoAsistente.DejarListos, MpAsistente.PasoParaRetomar(Estado(listos: 0)));

        [Fact]
        public void Retomar_SinPruebaCorrecta_VaALaPrueba() =>
            Assert.Equal(MpPasoAsistente.Prueba, MpAsistente.PasoParaRetomar(Estado(prueba: false, alcanzado: 6)));

        [Fact]
        public void Retomar_PruebaSalteada_NoVuelveALaPrueba() =>
            Assert.Equal(MpPasoAsistente.PorCaja, MpAsistente.PasoParaRetomar(Estado(prueba: false, pcConPoint: false, alcanzado: 7)));

        [Fact]
        public void Retomar_PointPorPcSalteado_VaAlResumen() =>
            Assert.Equal(MpPasoAsistente.Resumen, MpAsistente.PasoParaRetomar(Estado(prueba: false, pcConPoint: false, alcanzado: 8)));

        [Fact]
        public void Retomar_SinPcsAutorizadas_NoPideElPointPorPc() =>
            Assert.Equal(MpPasoAsistente.Resumen, MpAsistente.PasoParaRetomar(Estado(hayPcs: false, pcConPoint: false, alcanzado: 7)));

        [Fact]
        public void Retomar_CuentaVencidaDespuesDeTerminar_VuelveAConectar() =>
            Assert.Equal(MpPasoAsistente.Conectar, MpAsistente.PasoParaRetomar(Estado(conectada: false, alcanzado: 8)));

        [Theory]
        [InlineData(8, false, 0, 0, 3)]  // sin conectar: hasta Conectar
        [InlineData(8, true, 0, 0, 4)]   // sin Points vinculados: hasta Points
        [InlineData(8, true, 1, 0, 5)]   // sin Points listos: hasta Dejarlos listos
        [InlineData(8, true, 1, 1, 8)]   // todo lo obligatorio: hasta el Resumen
        [InlineData(6, true, 1, 1, 6)]   // un paso permitido se muestra tal cual
        [InlineData(1, true, 1, 1, 2)]   // el paso 1 es otra pantalla
        [InlineData(99, true, 1, 1, 8)]  // fuera de rango: el maximo
        [InlineData(-3, true, 1, 1, 2)]
        public void PasoAMostrar_NoPasaDeUnObligatorioSinCumplir(int pedido, bool conectada, int vinculados, int listos, int esperado) =>
            Assert.Equal((MpPasoAsistente)esperado,
                MpAsistente.PasoAMostrar(pedido, Estado(conectada: conectada, vinculados: vinculados, listos: listos)));

        [Fact]
        public void PuedeSeguir_ObligatoriosPidenEstarCumplidos()
        {
            var nada = Estado(conectada: false, vinculados: 0, listos: 0, prueba: false, pcConPoint: false);
            Assert.True(MpAsistente.PuedeSeguir(MpPasoAsistente.AntesDeEmpezar, nada));
            Assert.False(MpAsistente.PuedeSeguir(MpPasoAsistente.Conectar, nada));
            Assert.False(MpAsistente.PuedeSeguir(MpPasoAsistente.Points, nada));
            Assert.False(MpAsistente.PuedeSeguir(MpPasoAsistente.DejarListos, nada));
            Assert.True(MpAsistente.PuedeSeguir(MpPasoAsistente.Prueba, nada));
            Assert.True(MpAsistente.PuedeSeguir(MpPasoAsistente.PorCaja, nada));
            Assert.False(MpAsistente.PuedeSeguir(MpPasoAsistente.Resumen, Estado()));
        }

        [Fact]
        public void OfrecerAlEntrar_SoloSiNadieEmpezoNiConecto()
        {
            Assert.True(MpAsistente.OfrecerAlEntrar(new List<Entidades.MpCuenta>()));
            Assert.True(MpAsistente.OfrecerAlEntrar(new[] { new Entidades.MpCuenta { Estado = "sin_conectar" } }));
            Assert.False(MpAsistente.OfrecerAlEntrar(new[] { new Entidades.MpCuenta { AsistentePaso = 3 } }));
            Assert.False(MpAsistente.OfrecerAlEntrar(new[] { new Entidades.MpCuenta { AccessTokenCifrado = "x", RefreshTokenCifrado = "y", Estado = "conectada" } }));
        }

        [Theory]
        [InlineData(MpPointsService.PruebaCobrada, true)]
        [InlineData(MpPointsService.PruebaDevuelta, true)]
        [InlineData(MpPointsService.PruebaCancelada, true)]
        [InlineData("El Point no tomó la orden. Revisá que esté prendido, con internet y reiniciado después de activarlo.", false)]
        [InlineData("Falló: Mercado Pago no respondió.", false)]
        [InlineData(null, false)]
        public void PruebaFueCorrecta_ReconoceLosTextosDeUnaPruebaBuena(string? resultado, bool esperado) =>
            Assert.Equal(esperado, MpPointsService.PruebaFueCorrecta(resultado));

        [Fact]
        public void EstadoFinal_UsaLosTextosQueReconoceElAsistente()
        {
            var cancelada = MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "cancelada" }, pasoPorPoint: true);
            Assert.True(MpPointsService.PruebaFueCorrecta(cancelada.Mensaje));
            var cobrada = MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "aprobada" }, pasoPorPoint: true);
            Assert.True(MpPointsService.PruebaFueCorrecta(cobrada.Mensaje));
            var noTomada = MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "cancelada" }, pasoPorPoint: false);
            Assert.False(MpPointsService.PruebaFueCorrecta(noTomada.Mensaje));
        }

        [Fact]
        public void EstadoDelTitular_CuentaSoloSusPointsYLasPcsConUnoDeEllos()
        {
            var vm = new MercadoPagoAsistenteVm
            {
                Datos = new MercadoPagoPointsVm
                {
                    IdTitular = 5,
                    CuentaUsable = true,
                    Cuenta = new Entidades.MpCuenta { AsistentePaso = 4 },
                    Points = new()
                    {
                        new Entidades.MpPoint { Id = 1, IdTitular = 5, TerminalIdMp = "T1", Activo = true, ModoOperacion = "PDV", UltimaPruebaResultado = MpPointsService.PruebaCancelada },
                        new Entidades.MpPoint { Id = 2, IdTitular = 5, TerminalIdMp = "T2", Activo = false, ModoOperacion = "STANDALONE" },
                        new Entidades.MpPoint { Id = 3, IdTitular = 5 }
                    }
                },
                // La PC 20 tiene un Point de otro titular (9): no cuenta para este.
                Pcs = new() { new Entidades.MpDispositivoConfig { IdDispositivo = 20, IdPointPredeterminado = 9 } }
            };
            var e = MercadoPagoAsistenteController.Estado(vm);
            Assert.True(e.Conectada);
            Assert.Equal(2, e.PointsVinculados);
            Assert.Equal(1, e.PointsListos);
            Assert.True(e.PruebaCorrecta);
            Assert.True(e.HayPcs);
            Assert.False(e.AlgunaPcConPoint);
            Assert.Equal(4, e.PasoAlcanzado);
        }
    }
}
