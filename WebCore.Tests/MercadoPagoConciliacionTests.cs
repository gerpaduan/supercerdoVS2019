using System.Text.Json.Nodes;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Mercado Pago Point, etapa 3 (2026-12-15): conciliacion diaria de los cobros contra los pagos aprobados en Mercado
    // Pago (MpConciliador) y lectura de la busqueda de pagos. Reglas: docs/03-modulos/mercadopago-point.md "Conciliacion".
    public class MercadoPagoConciliacionTests
    {
        private const int Empresa = 1;
        private const int Titular = 5;
        private static readonly DateTime Dia = new(2026, 12, 14);
        // 14/12 00:00 a 15/12 00:00 en Argentina (UTC-3).
        private static readonly DateTime DesdeUtc = new(2026, 12, 14, 3, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime HastaUtc = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Mediodia = new(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc);

        private static Entidades.MpCobro Integrado(int id, decimal monto, int? idVenta = 100, string estado = Entidades.MpCobro.EstadoAprobada) => new()
        {
            Id = id,
            Modo = Entidades.MpCobro.ModoIntegrado,
            Estado = estado,
            Monto = monto,
            IdVenta = idVenta,
            ExternalReference = "cs-1-" + id,
            CreadoUtc = Mediodia
        };

        private static Entidades.MpCobro Manual(int id, decimal monto, DateTime creadoUtc, string? nro = null) => new()
        {
            Id = id,
            Modo = Entidades.MpCobro.ModoManual,
            Estado = Entidades.MpCobro.EstadoManual,
            Monto = monto,
            IdVenta = 200 + id,
            NroOperacionManual = nro,
            CreadoUtc = creadoUtc
        };

        private static MpPago Pago(string id, decimal monto, DateTime aprobadoUtc, string? referencia = null, string? autorizacion = null) => new()
        {
            Id = id,
            Status = "approved",
            Monto = monto,
            AprobadoUtc = aprobadoUtc,
            ExternalReference = referencia,
            CodigoAutorizacion = autorizacion,
            TipoOperacion = MpConciliador.OperacionPos
        };

        private static MpConciliacionResultado Conciliar(List<MpPago> pagos, List<Entidades.MpCobro> cobros, Func<int, bool?>? ventaExiste = null) =>
            MpConciliador.Conciliar(Empresa, Titular, Dia, DesdeUtc, HastaUtc, pagos, cobros, ventaExiste ?? (_ => true));

        private static MpConciliacionMarca Marca(MpConciliacionResultado r, int idCobro) => Assert.Single(r.Marcas, m => m.IdCobro == idCobro);

        [Fact]
        public void Integrado_MismoMonto_ConciliaSinDiferencias()
        {
            var r = Conciliar(new() { Pago("P1", 1500m, Mediodia, "cs-1-10") }, new() { Integrado(10, 1500m) });
            Assert.Empty(r.Items);
            Assert.Equal(MpConciliador.ResultadoOk, Marca(r, 10).Resultado);
            Assert.Equal("P1", Marca(r, 10).PaymentId);
        }

        [Fact]
        public void Integrado_MontoDistinto_EsDiferencia()
        {
            var r = Conciliar(new() { Pago("P1", 1400m, Mediodia, "cs-1-10") }, new() { Integrado(10, 1500m) });
            var item = Assert.Single(r.Items);
            Assert.Equal(Entidades.MpConciliacionItem.TipoMontoDistinto, item.Tipo);
            Assert.Equal(1400m, item.MontoMp);
            Assert.Equal(1500m, item.MontoCarniSys);
            Assert.Equal(MpConciliador.ResultadoDiferencia, Marca(r, 10).Resultado);
        }

        [Fact]
        public void Integrado_AprobadoSinVenta_YCajaCerrada_SeListan()
        {
            var sinVenta = Integrado(10, 1500m, idVenta: null);
            sinVenta.ErrorVenta = "El cliente fue dado de baja.";
            var cajaCerrada = Integrado(11, 800m);
            cajaCerrada.CajaCerrada = true;

            var r = Conciliar(new() { Pago("P1", 1500m, Mediodia, "cs-1-10"), Pago("P2", 800m, Mediodia, "cs-1-11") },
                              new() { sinVenta, cajaCerrada });
            Assert.Contains(r.Items, i => i.Tipo == Entidades.MpConciliacionItem.TipoAprobadoSinVenta && i.IdCobro == 10 && i.Detalle!.Contains("dado de baja"));
            Assert.Contains(r.Items, i => i.Tipo == Entidades.MpConciliacionItem.TipoCajaCerrada && i.IdCobro == 11);
            // El pago existe y el monto coincide: el cobro concilia aunque falte la venta (la diferencia es la venta).
            Assert.Equal(MpConciliador.ResultadoOk, Marca(r, 10).Resultado);
        }

        [Fact]
        public void Integrado_SinPagoEnMercadoPago_QuedaSinCoincidencia()
        {
            var r = Conciliar(new(), new() { Integrado(10, 1500m) });
            Assert.Empty(r.Items);
            Assert.Equal(MpConciliador.ResultadoSinCoincidencia, Marca(r, 10).Resultado);
            Assert.Null(Marca(r, 10).PaymentId);
        }

        [Fact]
        public void Integrado_VentaEliminada_SeLista()
        {
            var r = Conciliar(new() { Pago("P1", 1500m, Mediodia, "cs-1-10") }, new() { Integrado(10, 1500m, idVenta: 77) },
                              idVenta => idVenta != 77);
            var item = Assert.Single(r.Items);
            Assert.Equal(Entidades.MpConciliacionItem.TipoVentaAnulada, item.Tipo);
            Assert.Equal(77, item.IdVenta);
        }

        [Fact]
        public void VentaNoSePudoLeer_NoSeInventaDiferencia()
        {
            var r = Conciliar(new() { Pago("P1", 1500m, Mediodia, "cs-1-10") }, new() { Integrado(10, 1500m) }, _ => null);
            Assert.Empty(r.Items);
        }

        [Fact]
        public void Manual_ConNumeroDeOperacion_CruceExactoPorAutorizacionOId()
        {
            var r = Conciliar(
                new() { Pago("P1", 900m, Mediodia.AddHours(-3), autorizacion: "AB123"), Pago("555", 700m, Mediodia.AddHours(-2)) },
                new() { Manual(20, 900m, Mediodia, nro: "ab123"), Manual(21, 700m, Mediodia, nro: "555") });
            Assert.Empty(r.Items);
            Assert.Equal("P1", Marca(r, 20).PaymentId);
            Assert.Equal(MpConciliador.ResultadoOk, Marca(r, 20).Resultado);
            Assert.Equal("555", Marca(r, 21).PaymentId);
        }

        [Fact]
        public void Manual_SinNumero_MismoMontoDentroDe15Min_EsProbable()
        {
            var r = Conciliar(new() { Pago("P1", 900m, Mediodia.AddMinutes(-14)) }, new() { Manual(20, 900m, Mediodia) });
            var item = Assert.Single(r.Items);
            Assert.Equal(Entidades.MpConciliacionItem.TipoManualProbable, item.Tipo);
            Assert.Equal("P1", item.PaymentIdMp);
            Assert.Equal(MpConciliador.ResultadoProbable, Marca(r, 20).Resultado);
        }

        [Fact]
        public void Manual_FueraDeLaVentanaOMontoDistinto_SinCoincidencia_YElPagoQuedaSinCobro()
        {
            var r = Conciliar(new() { Pago("P1", 900m, Mediodia.AddMinutes(-16)), Pago("P2", 901m, Mediodia) },
                              new() { Manual(20, 900m, Mediodia) });
            Assert.Contains(r.Items, i => i.Tipo == Entidades.MpConciliacionItem.TipoManualSinCoincidencia && i.IdCobro == 20);
            Assert.Equal(2, r.Items.Count(i => i.Tipo == Entidades.MpConciliacionItem.TipoPagoSinCobro));
            Assert.Equal(MpConciliador.ResultadoSinCoincidencia, Marca(r, 20).Resultado);
        }

        [Fact]
        public void UnPagoNoConciliaDosCobros()
        {
            // Dos cobros manuales iguales y un solo pago: uno queda probable y el otro sin coincidencia.
            var r = Conciliar(new() { Pago("P1", 900m, Mediodia) },
                              new() { Manual(20, 900m, Mediodia.AddMinutes(-2)), Manual(21, 900m, Mediodia.AddMinutes(3)) });
            Assert.Single(r.Marcas, m => m.PaymentId == "P1");
            Assert.Single(r.Items, i => i.Tipo == Entidades.MpConciliacionItem.TipoManualProbable);
            Assert.Single(r.Items, i => i.Tipo == Entidades.MpConciliacionItem.TipoManualSinCoincidencia);
        }

        [Fact]
        public void PagoDeUnCobroIntegradoNoSeUsaParaUnManual()
        {
            var r = Conciliar(new() { Pago("P1", 900m, Mediodia, "cs-1-10") },
                              new() { Manual(20, 900m, Mediodia), Integrado(10, 900m) });
            Assert.Equal("P1", Marca(r, 10).PaymentId);
            Assert.Equal(MpConciliador.ResultadoSinCoincidencia, Marca(r, 20).Resultado);
        }

        [Fact]
        public void PagoSinCobro_SoloDelDiaYDeTerminal()
        {
            var online = Pago("P3", 100m, Mediodia);
            online.TipoOperacion = "regular_payment";
            var r = Conciliar(new()
            {
                Pago("P1", 500m, Mediodia),                    // terminal, del dia: diferencia
                Pago("P2", 500m, DesdeUtc.AddMinutes(-10)),    // del dia anterior (margen de la busqueda): no
                online                                          // pago online de la misma cuenta: no
            }, new());
            var item = Assert.Single(r.Items);
            Assert.Equal(Entidades.MpConciliacionItem.TipoPagoSinCobro, item.Tipo);
            Assert.Equal("P1", item.PaymentIdMp);
            Assert.Equal(Titular, item.IdTitular);
            Assert.Equal(Dia, item.Fecha);
        }

        [Fact]
        public void CobrosNoAprobados_NoSeConcilian()
        {
            var r = Conciliar(new(), new() { Integrado(10, 500m, idVenta: null, estado: Entidades.MpCobro.EstadoDevuelta) });
            Assert.Empty(r.Items);
            Assert.Empty(r.Marcas);
        }

        // ------------------------------------------------------------------ lectura de payments/search

        [Fact]
        public void LeerPagos_TomaLosCamposDeLaConciliacion()
        {
            var json = JsonNode.Parse("""
            {"paging":{"total":2,"limit":100,"offset":0},
             "results":[
               {"id":123456789,"status":"approved","date_approved":"2026-12-14T12:01:02.000-03:00","transaction_amount":1500.5,
                "external_reference":"cs-1-10","authorization_code":"AB123","operation_type":"pos_payment"},
               {"id":"999","status":"rejected","transaction_amount":10}
             ]}
            """)!;
            var (pagos, total) = MercadoPagoPointApi.LeerPagos(json);
            Assert.Equal(2, total);
            Assert.Equal(2, pagos.Count);
            var p = pagos[0];
            Assert.Equal("123456789", p.Id);
            Assert.Equal(1500.5m, p.Monto);
            Assert.Equal(new DateTime(2026, 12, 14, 15, 1, 2, DateTimeKind.Utc), p.AprobadoUtc);
            Assert.Equal("cs-1-10", p.ExternalReference);
            Assert.Equal("AB123", p.CodigoAutorizacion);
            Assert.Equal("pos_payment", p.TipoOperacion);
            Assert.Null(pagos[1].AprobadoUtc);
        }

        [Fact]
        public void LeerPagos_RespuestaSinResultados_DevuelveVacia()
        {
            var (pagos, total) = MercadoPagoPointApi.LeerPagos(JsonNode.Parse("{}")!);
            Assert.Empty(pagos);
            Assert.Equal(0, total);
        }
    }
}
