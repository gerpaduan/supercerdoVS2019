using Microsoft.Extensions.Logging.Abstractions;
using WebCore.Models.DTO;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Mercado Pago Point, etapa 3 (2026-12-15): que Points ofrece el POS (decisiones 2, 3, 4 y 8 del plan) y el cobro de
    // la venta con el Point (crear, procesar, cancelar, manual). Ver docs/03-modulos/mercadopago-point.md.
    public class MercadoPagoPosPointsTests
    {
        private const int Sucursal = 3;
        private const int TitularA = 5;
        private const int TitularB = 8;

        private static Entidades.MpPoint Point(int id, int idTitular, string alias, bool activo = true, string? terminal = "T", string modo = "PDV", int sucursal = Sucursal) =>
            new() { Id = id, IdTitular = idTitular, Alias = alias, Activo = activo, TerminalIdMp = terminal, ModoOperacion = modo, IdSucursal = sucursal };

        private static MpPosContexto Contexto(int? titularSucursal, bool permiteOtros, params Entidades.MpPoint[] points) => new()
        {
            IdSucursal = Sucursal,
            IdTitularSucursal = titularSucursal,
            IdTitularPrincipal = TitularA,
            PermiteOtrosTitulares = permiteOtros,
            Points = points.ToList(),
            EstadoCuenta = new() { [TitularA] = "conectada", [TitularB] = "conectada" },
            NombreTitular = new() { [TitularA] = "Carnes A", [TitularB] = "Carnes B" },
            TitularesFacturables = new() { TitularA, TitularB }
        };

        [Fact]
        public void SucursalConTitular_SinPermitirOtros_SoloSusPoints()
        {
            var lista = MpPosPoints.Listar(Contexto(TitularA, false, Point(1, TitularA, "Caja 1"), Point(2, TitularB, "Caja B")));
            var p = Assert.Single(lista);
            Assert.Equal(1, p.IdPoint);
            Assert.False(p.OtroTitular);
            Assert.True(p.Habilitado);
        }

        [Fact]
        public void SucursalConTitular_PermitiendoOtros_MuestraLosDeOtroTitularAlFinal()
        {
            var lista = MpPosPoints.Listar(Contexto(TitularA, true, Point(2, TitularB, "Caja B"), Point(1, TitularA, "Caja 1")));
            Assert.Equal(new[] { 1, 2 }, lista.Select(x => x.IdPoint));
            Assert.True(lista[1].OtroTitular);
            Assert.Equal("Carnes B", lista[1].NombreTitular);
        }

        [Fact]
        public void SucursalSinTitular_MuestraTodos_YElActivoEsElPrincipal()
        {
            var ctx = Contexto(null, false, Point(1, TitularA, "Caja 1"), Point(2, TitularB, "Caja B"));
            Assert.Equal(TitularA, MpPosPoints.TitularActivo(ctx));
            var lista = MpPosPoints.Listar(ctx);
            Assert.Equal(2, lista.Count);
            Assert.True(lista.Single(x => x.IdPoint == 2).OtroTitular);
        }

        [Fact]
        public void PointDeOtroTitularQueNoPuedeFacturar_SeVePeroNoSePuedeElegir()
        {
            var ctx = Contexto(TitularA, true, Point(2, TitularB, "Caja B"));
            ctx.TitularesFacturables.Remove(TitularB);
            var p = Assert.Single(MpPosPoints.Listar(ctx));
            Assert.False(p.Habilitado);
            Assert.Contains("no puede facturar", p.Motivo);
        }

        [Theory]
        [InlineData("vencida", "necesita reconectarse")]
        [InlineData("error", "necesita reconectarse")]
        [InlineData(null, "no está conectada")]
        public void CuentaNoConectada_PointDeshabilitadoConMotivo(string? estado, string motivo)
        {
            var ctx = Contexto(TitularA, false, Point(1, TitularA, "Caja 1"));
            if (estado == null) ctx.EstadoCuenta.Remove(TitularA); else ctx.EstadoCuenta[TitularA] = estado;
            var p = Assert.Single(MpPosPoints.Listar(ctx));
            Assert.False(p.Habilitado);
            Assert.Contains(motivo, p.Motivo);
            Assert.False(MpPosPoints.HayHabilitados(MpPosPoints.Listar(ctx)));
        }

        [Fact]
        public void PointSinModoIntegrado_Deshabilitado()
        {
            var p = Assert.Single(MpPosPoints.Listar(Contexto(TitularA, false, Point(1, TitularA, "Caja 1", modo: "STANDALONE"))));
            Assert.False(p.Habilitado);
            Assert.Contains("modo integrado", p.Motivo);
        }

        [Fact]
        public void InactivoSinVincularODeOtraSucursal_NoAparecen()
        {
            var lista = MpPosPoints.Listar(Contexto(TitularA, false,
                Point(1, TitularA, "Inactivo", activo: false),
                Point(2, TitularA, "Sin aparato", terminal: null),
                Point(3, TitularA, "Otra sucursal", sucursal: 99)));
            Assert.Empty(lista);
            Assert.False(MpPosPoints.HayHabilitados(lista));
        }

        [Fact]
        public void Elegir_SesionLuegoUltimoLuegoPredeterminadoLuegoUnico()
        {
            var lista = MpPosPoints.Listar(Contexto(TitularA, false, Point(1, TitularA, "Caja 1"), Point(2, TitularA, "Caja 2"), Point(3, TitularA, "Caja 3")));
            Assert.Equal(1, MpPosPoints.Elegir(lista, 1, 2, 3));
            Assert.Equal(2, MpPosPoints.Elegir(lista, null, 2, 3));
            Assert.Equal(3, MpPosPoints.Elegir(lista, null, null, 3));
            // Uno que ya no esta (o no se puede elegir) se saltea.
            Assert.Equal(3, MpPosPoints.Elegir(lista, 99, null, 3));
            // Varios y ninguna pista: elige el cajero.
            Assert.Null(MpPosPoints.Elegir(lista, null, null, null));

            var unico = MpPosPoints.Listar(Contexto(TitularA, false, Point(7, TitularA, "Unica")));
            Assert.Equal(7, MpPosPoints.Elegir(unico, null, null, null));
        }

        [Fact]
        public void Elegir_NoDevuelveUnPointDeshabilitado()
        {
            var ctx = Contexto(TitularA, true, Point(1, TitularA, "Caja 1"), Point(2, TitularB, "Caja B"));
            ctx.TitularesFacturables.Remove(TitularB);
            var lista = MpPosPoints.Listar(ctx);
            Assert.Equal(1, MpPosPoints.Elegir(lista, 2, 2, 2));
        }

        [Theory]
        [InlineData("Debito", true)]
        [InlineData("Credito", true)]
        [InlineData("Qr", true)]
        [InlineData("Efectivo", false)]
        [InlineData("CtaCte", false)]
        [InlineData("Transferencia", false)]
        [InlineData(null, false)]
        public void FormaVaAlPoint_SoloTarjetaYQr(string? forma, bool va) => Assert.Equal(va, MpPosPoints.FormaVaAlPoint(forma));

        [Fact]
        public void TipoPagoMp_PorForma()
        {
            Assert.Equal("debit_card", MpPosPoints.TipoPagoMp("Debito"));
            Assert.Equal("credit_card", MpPosPoints.TipoPagoMp("Credito"));
            Assert.Equal("qr", MpPosPoints.TipoPagoMp("Qr"));
        }
    }

    public class MercadoPagoCobroPosTests
    {
        private const int Sucursal = 3;
        private const int TitularA = 5;

        private readonly FakePoints _points = new();
        private readonly FakeCobros _cobros = new();
        private readonly FakeApi _api = new();
        private readonly FakeVentas _ventas = new();
        private readonly FakeAvisoCobros _aviso = new();
        private DateTime _ahora = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        private bool _cuentaCaida;

        public MercadoPagoCobroPosTests()
        {
            _points.Cobros = _cobros;
            _cobros.CreadoUtc = _ahora;
            _cobros.Ahora = () => _ahora;
        }

        private MpCobroPosService Servicio() => new(FakeCobros.IdEmpresa, _points, _cobros, _api,
            (id, _) => _cuentaCaida ? throw new MpCuentaNoDisponibleException("La cuenta de Mercado Pago necesita reconectarse.") : Task.FromResult("TOKEN-" + id),
            _ventas, _aviso, NullLogger.Instance, () => _ahora);

        private Entidades.MpPoint PointListo()
        {
            var p = new Entidades.MpPoint
            {
                IdTitular = TitularA, IdSucursal = Sucursal, Alias = "Caja 1", TerminalIdMp = "NEWLAND_N950__X1",
                ModoOperacion = "PDV", StoreIdMp = "S1", PosIdMp = "P1", Activo = true
            };
            p.Id = _points.Crear(p);
            return p;
        }

        private static MpCrearCobroPedido Pedido(int idPoint, Guid? clientId = null, string forma = "Debito", decimal total = 1234.5m) => new()
        {
            IdSucursal = Sucursal,
            IdPoint = idPoint,
            IdDispositivo = 40,
            IdUsuario = 9,
            FormaPago = forma,
            Snapshot = new MpVentaSnapshot
            {
                Request = new FinalizarVentaRequest
                {
                    IdPersona = 77,
                    FormaPago = forma,
                    IdSucursalPOS = Sucursal,
                    LineasVenta = new List<LineaVentaDto> { new() { Codigo = 10, CantKg = 1.5f, PrecioKg = 823f } }
                },
                IdOperador = 12,
                IdUsuario = 9,
                IdSucursal = Sucursal,
                FechaVenta = new DateTime(2026, 12, 15, 9, 0, 0),
                ClientId = clientId ?? Guid.NewGuid(),
                Total = total
            }
        };

        // ------------------------------------------------------------------ reglas puras

        [Fact]
        public void MontoCobro_RedondeaACentavos() => Assert.Equal(1234.57m, MpCobroPosService.MontoCobro(1234.565));

        [Theory]
        [InlineData("cs-1-77", 1, 77)]
        [InlineData("cs-12-5", 12, 5)]
        public void LeerReferencia_Valida(string referencia, int empresa, int cobro) =>
            Assert.Equal((empresa, cobro), MpCobroPosService.LeerReferencia(referencia));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("cs-1")]
        [InlineData("cs-1-2-3")]
        [InlineData("cs-x-2")]
        [InlineData("cs--1-2")]
        [InlineData("cs-0-2")]
        [InlineData("otro-1-2")]
        public void LeerReferencia_Invalida(string? referencia) => Assert.Null(MpCobroPosService.LeerReferencia(referencia));

        [Fact]
        public void EstadoSegunOrden_MontoDistinto_QuedaParaRevisar()
        {
            Assert.Equal("aprobada", MpCobroPosService.EstadoSegunOrden(new MpOrden { Status = "processed", MontoPagado = 100m }, 100m));
            Assert.Equal("revisar", MpCobroPosService.EstadoSegunOrden(new MpOrden { Status = "processed", MontoPagado = 99.99m }, 100m));
            Assert.Equal("aprobada", MpCobroPosService.EstadoSegunOrden(new MpOrden { Status = "processed" }, 100m));
            Assert.Equal("en_point", MpCobroPosService.EstadoSegunOrden(new MpOrden { Status = "at_terminal" }, 100m));
        }

        [Fact]
        public void Snapshot_IdaYVueltaEnJson()
        {
            var original = Pedido(1).Snapshot;
            var copia = MpVentaSnapshot.DesdeJson(original.AJson())!;
            Assert.Equal(original.ClientId, copia.ClientId);
            Assert.Equal(original.Total, copia.Total);
            Assert.Equal(12, copia.IdOperador);
            Assert.Equal(10L, Assert.Single(copia.Request.LineasVenta).Codigo);
            Assert.Null(MpVentaSnapshot.DesdeJson("{}"));
        }

        [Fact]
        public void Describir_OrdenSinTomarPasados30Segundos()
        {
            var c = new Entidades.MpCobro { Estado = "creada", MpOrderId = "ORD1", Monto = 10, CreadoUtc = _ahora };
            Assert.False(MpCobroPosService.Describir(c, _ahora.AddSeconds(10)).SinTomar);
            var r = MpCobroPosService.Describir(c, _ahora.AddSeconds(31));
            Assert.True(r.SinTomar);
            Assert.Contains("no tomó", r.Mensaje);
        }

        // ------------------------------------------------------------------ crear

        [Fact]
        public async Task Crear_MandaElTotalDelServidorAlPointConLaClaveDelCobro()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id, forma: "Credito"), default);
            Assert.True(r.Ok, r.Mensaje);
            var c = Assert.Single(_cobros.Todos);
            Assert.Equal("integrado", c.Modo);
            Assert.Equal("creada", c.Estado);
            Assert.Equal("ORD1", c.MpOrderId);
            Assert.Equal(1234.5m, c.Monto);
            var orden = Assert.Single(_api.OrdenesCreadas);
            Assert.Equal(1234.5m, orden.Monto);
            Assert.Equal("credit_card", orden.TipoMedio);
            Assert.Equal("NEWLAND_N950__X1", orden.TerminalId);
            Assert.Equal(c.ExternalReference, orden.ExternalReference);
            Assert.Equal(c.IdempotencyKey, Assert.Single(_api.ClavesCrear));
            Assert.NotNull(MpVentaSnapshot.DesdeJson(c.Snapshot));
        }

        [Fact]
        public async Task Crear_DobleClicDelMismoCarrito_DevuelveElMismoCobro()
        {
            var p = PointListo();
            var cliente = Guid.NewGuid();
            var r1 = await Servicio().CrearAsync(Pedido(p.Id, cliente), default);
            var r2 = await Servicio().CrearAsync(Pedido(p.Id, cliente), default);
            Assert.Equal(r1.IdCobro, r2.IdCobro);
            Assert.Single(_cobros.Todos);
            Assert.Single(_api.OrdenesCreadas);
        }

        [Fact]
        public async Task Crear_PointConOtroCobroAbierto_OfreceCancelarlo()
        {
            var p = PointListo();
            var r1 = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "at_terminal" };
            var r2 = await Servicio().CrearAsync(Pedido(p.Id), default);
            Assert.False(r2.Ok);
            Assert.True(r2.PointOcupado);
            Assert.Equal(r1.IdCobro, r2.IdCobroOcupado);
            Assert.Contains("¿Lo cancelás?", r2.Mensaje);
            // Datos para que el POS diga de quien es y hace cuanto (el nombre lo pone el controller).
            Assert.Equal(_cobros.Todos[0].IdUsuario, r2.IdUsuarioOcupado);
            Assert.Equal(_ahora, r2.OcupadoDesdeUtc);
            Assert.Equal(_cobros.Todos[0].Monto, r2.MontoOcupado);
        }

        // Una prueba de $1 abandonada no puede dejar al Point sin vender (2026-12-16). El cobro 1 no tiene orden: es el
        // caso de un corte entre crear la orden y guardar su numero.
        [Theory]
        [InlineData(1, false)]
        [InlineData(3, true)]
        public async Task Crear_PruebaAbandonadaEnElPoint_SeLiberaCuandoVence(int minutos, bool seCobra)
        {
            var p = PointListo();
            _cobros.TryCrear(new Entidades.MpCobro
            {
                IdPoint = p.Id, IdTitular = TitularA, Modo = "prueba", Estado = "creada", Monto = 1m,
                ExpiraUtc = _ahora.AddMinutes(2), IdempotencyKey = Guid.NewGuid()
            }, out _);

            _ahora = _ahora.AddMinutes(minutos);
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);

            Assert.Equal(seCobra, r.Ok);
            Assert.Equal(seCobra ? "vencida" : "creada", _cobros.Todos[0].Estado);
        }

        [Theory]
        [InlineData(2, "recién")]
        [InlineData(40, "hace 40 segundos")]
        [InlineData(60, "hace 1 minuto")]
        [InlineData(185, "hace 3 minutos")]
        [InlineData(3700, "hace 1 hora")]
        [InlineData(7300, "hace 2 horas")]
        public void HaceCuanto_TextoParaElCajero(int segundos, string esperado)
        {
            Assert.Equal(esperado, MpCobroPosService.HaceCuanto(TimeSpan.FromSeconds(segundos)));
        }

        [Fact]
        public void MensajeOcupado_DiceDeQuienEsYHaceCuanto()
        {
            var otro = MpCobroPosService.MensajeOcupado(2750.10m, "Juan", false, TimeSpan.FromSeconds(40));
            Assert.Contains("$ 2.750,10 de Juan, enviado hace 40 segundos.", otro);
            Assert.Contains("Si Juan está cobrando, no lo canceles.", otro);
            Assert.EndsWith("¿Lo cancelás?", otro);

            var propio = MpCobroPosService.MensajeOcupado(100m, "Juan", true, TimeSpan.FromMinutes(5));
            Assert.Contains("$ 100,00 tuyo, enviado hace 5 minutos.", propio);
            Assert.DoesNotContain("no lo canceles", propio);

            var sinNombre = MpCobroPosService.MensajeOcupado(100m, null, false, TimeSpan.FromSeconds(1));
            Assert.Contains("$ 100,00, enviado recién.", sinNombre);
        }

        [Fact]
        public async Task Crear_ElCobroAbiertoYaVencioEnMercadoPago_SeActualizaYSeCreaElNuevo()
        {
            var p = PointListo();
            await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "expired" };
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            Assert.True(r.Ok, r.Mensaje);
            Assert.Equal(2, _cobros.Todos.Count);
            Assert.Equal("vencida", _cobros.Todos[0].Estado);
        }

        [Theory]
        [InlineData("Efectivo")]
        [InlineData("CtaCte")]
        public async Task Crear_FormaQueNoVaAlPoint_SeRechaza(string forma)
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id, forma: forma), default);
            Assert.False(r.Ok);
            Assert.Empty(_cobros.Todos);
        }

        [Fact]
        public async Task Crear_PointSinModoIntegradoODeOtraSucursal_SeRechaza()
        {
            var p = PointListo();
            p.ModoOperacion = "STANDALONE";
            _points.Actualizar(p);
            Assert.Contains("modo integrado", (await Servicio().CrearAsync(Pedido(p.Id), default)).Mensaje);

            p.ModoOperacion = "PDV";
            p.IdSucursal = 99;
            _points.Actualizar(p);
            Assert.Contains("otra sucursal", (await Servicio().CrearAsync(Pedido(p.Id), default)).Mensaje);
            Assert.Empty(_cobros.Todos);
        }

        [Fact]
        public async Task Crear_CuentaQueNecesitaReconectarse_CobroCanceladoYVuelveAFormaPago()
        {
            var p = PointListo();
            _cuentaCaida = true;
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            Assert.Equal("cancelada", r.Estado);
            Assert.True(r.VolverAFormaPago);
            Assert.Empty(_api.OrdenesCreadas);
        }

        [Fact]
        public async Task Crear_MercadoPagoRechazaLaOrden_CobroCancelado()
        {
            var p = PointListo();
            _api.FalloCrearOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Rechazado, 409, "already_queued_order_on_terminal");
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            Assert.Equal("cancelada", r.Estado);
            Assert.True(r.VolverAFormaPago);
        }

        [Fact]
        public async Task Crear_MercadoPagoNoResponde_SeReintentaConLaMismaClaveYDespuesSeCancela()
        {
            var p = PointListo();
            _api.FalloCrearOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Transitorio, null, "sin_respuesta");
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            Assert.Equal("creada", r.Estado);
            Assert.False(r.Final);

            // Reintento con la misma clave: si la primera llego, Mercado Pago devuelve la misma orden.
            _api.FalloCrearOrden = null;
            _ahora = _ahora.AddSeconds(10);
            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "pos", 9, default);
            Assert.Equal("ORD1", _cobros.Obtener(r.IdCobro.Value)!.MpOrderId);
            Assert.Equal(2, _api.ClavesCrear.Count);
            Assert.Single(_api.ClavesCrear.Distinct());
            Assert.False(r2.Final);

            // Sin respuesta durante mas de 2 minutos: se cancela (nunca llego al Point).
            var p2 = PointListo();
            _api.FalloCrearOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Transitorio, null, "sin_respuesta");
            var r3 = await Servicio().CrearAsync(Pedido(p2.Id), default);
            _ahora = _ahora.AddMinutes(3);
            var r4 = await Servicio().ProcesarAsync(r3.IdCobro!.Value, "pos", 9, default);
            Assert.Equal("cancelada", r4.Estado);
            Assert.True(r4.VolverAFormaPago);
        }

        // ------------------------------------------------------------------ procesar

        [Fact]
        public async Task Procesar_Aprobado_CreaLaVentaUnaSolaVez()
        {
            var p = PointListo();
            var pedido = Pedido(p.Id);
            var r = await Servicio().CrearAsync(pedido, default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", PaymentId = "PAY1", MontoPagado = 1234.5m, Ultimos4 = "4321" };

            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "webhook", null, default);
            Assert.True(r2.Final);
            Assert.Equal(500, r2.IdVenta);
            Assert.Equal(TitularA, r2.IdTitular);
            var creada = Assert.Single(_ventas.Creadas);
            Assert.Equal(pedido.Snapshot.ClientId, creada.ClientId);
            Assert.Equal(FakeCobros.IdEmpresa, _ventas.Empresa);

            // El POS consulta despues: no se vuelve a crear la venta ni a preguntar a Mercado Pago.
            int consultas = _api.ConsultasOrden;
            var r3 = await Servicio().ProcesarAsync(r.IdCobro.Value, "pos", 9, default);
            Assert.Equal(500, r3.IdVenta);
            Assert.Single(_ventas.Creadas);
            Assert.Equal(consultas, _api.ConsultasOrden);
            Assert.False(_cobros.Obtener(r.IdCobro.Value).CajaCerrada);
        }

        [Fact]
        public async Task Procesar_CajaCerradaMientrasSeCobraba_CreaLaVentaIgualYQuedaMarcada()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", PaymentId = "PAY1", MontoPagado = 1234.5m };
            _ventas.CajaCerrada = true;

            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "webhook", null, default);
            Assert.Equal(500, r2.IdVenta);
            Assert.True(_cobros.Obtener(r.IdCobro.Value).CajaCerrada);
        }

        [Fact]
        public async Task Procesar_MontoDistinto_NoCreaVentaYAvisaAlAdmin()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", MontoPagado = 1.00m };
            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "webhook", null, default);
            Assert.Equal("revisar", r2.Estado);
            Assert.True(r2.Final);
            Assert.False(r2.VolverAFormaPago);
            Assert.Empty(_ventas.Creadas);
            Assert.Single(_aviso.Cobros);
        }

        [Fact]
        public async Task Procesar_LaVentaNoSePuedeCrear_QuedaAprobadaSinVentaYSeReintenta()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", MontoPagado = 1234.5m };
            _ventas.Falla = "El cliente de la venta ya no existe.";

            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "webhook", null, default);
            Assert.Equal("aprobada", r2.Estado);
            Assert.False(r2.Final);
            Assert.False(r2.VolverAFormaPago);
            Assert.Contains("No cobres de nuevo", r2.Mensaje);
            Assert.Equal("El cliente de la venta ya no existe.", _cobros.Obtener(r.IdCobro.Value)!.ErrorVenta);

            // Segundo intento fallido: no se vuelve a mandar el mail.
            await Servicio().ProcesarAsync(r.IdCobro.Value, "consulta", null, default);
            Assert.Single(_aviso.Cobros);

            _ventas.Falla = null;
            var r3 = await Servicio().ProcesarAsync(r.IdCobro.Value, "pos", 9, default);
            Assert.True(r3.Final);
            Assert.Equal(500, r3.IdVenta);
            Assert.Null(_cobros.Obtener(r.IdCobro.Value)!.ErrorVenta);
        }

        [Theory]
        [InlineData("failed", "rechazada")]
        [InlineData("canceled", "cancelada")]
        [InlineData("expired", "vencida")]
        public async Task Procesar_SinCobrar_VuelveAFormaPagoSinVenta(string status, string estado)
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = status };
            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "pos", 9, default);
            Assert.Equal(estado, r2.Estado);
            Assert.True(r2.VolverAFormaPago);
            Assert.Empty(_ventas.Creadas);
            // El Point queda libre para otro cobro.
            Assert.Null(_cobros.ObtenerAbiertoDePoint(p.Id));
        }

        [Fact]
        public async Task Procesar_ElPosConsultaSeguido_AMercadoPagoSeLePreguntaCada5Segundos()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "at_terminal" };

            await Servicio().ProcesarAsync(r.IdCobro!.Value, "pos", 9, default, forzarConsulta: false);
            int primera = _api.ConsultasOrden;
            _ahora = _ahora.AddSeconds(2);
            await Servicio().ProcesarAsync(r.IdCobro.Value, "pos", 9, default, forzarConsulta: false);
            Assert.Equal(primera, _api.ConsultasOrden);
            _ahora = _ahora.AddSeconds(4);
            await Servicio().ProcesarAsync(r.IdCobro.Value, "pos", 9, default, forzarConsulta: false);
            Assert.Equal(primera + 1, _api.ConsultasOrden);
            // "Verificar cobro" pregunta siempre.
            await Servicio().ProcesarAsync(r.IdCobro.Value, "pos", 9, default, forzarConsulta: true);
            Assert.Equal(primera + 2, _api.ConsultasOrden);
        }

        [Fact]
        public async Task Procesar_OrdenQueNoEsDeLaCuenta_QuedaParaRevisar()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.FalloObtenerOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Rechazado, 404, "order_not_found");
            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "webhook", null, default);
            Assert.Equal("revisar", r2.Estado);
            Assert.Single(_aviso.Cobros);
            Assert.Empty(_ventas.Creadas);
        }

        [Fact]
        public async Task Procesar_MercadoPagoCaido_ElCobroSigueEsperando()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.FalloObtenerOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Transitorio, 503, null);
            var r2 = await Servicio().ProcesarAsync(r.IdCobro!.Value, "pos", 9, default);
            Assert.Equal("creada", r2.Estado);
            Assert.False(r2.Final);
        }

        // ------------------------------------------------------------------ cancelar

        [Fact]
        public async Task Cancelar_OrdenEnElPoint_UsaElHeaderYQuedaPendienteDelAparato()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "at_terminal" };
            _api.RespuestaCancelar = new MpOrden { Id = "ORD1", Status = "at_terminal" };
            var r2 = await Servicio().CancelarAsync(r.IdCobro!.Value, 9, default);
            Assert.Equal(new[] { true }, _api.Cancelaciones);
            Assert.True(r2.CancelacionPendiente);
            Assert.False(r2.Final);
        }

        [Fact]
        public async Task Cancelar_OrdenQueTodaviaNoLlego_SeCancelaEnElMomento()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            var r2 = await Servicio().CancelarAsync(r.IdCobro!.Value, 9, default);
            Assert.Equal(new[] { false }, _api.Cancelaciones);
            Assert.Equal("cancelada", r2.Estado);
            Assert.True(r2.VolverAFormaPago);
        }

        [Fact]
        public async Task Cancelar_LaOrdenYaSePago_NoSeCancelaYSeCreaLaVenta()
        {
            var p = PointListo();
            var r = await Servicio().CrearAsync(Pedido(p.Id), default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", MontoPagado = 1234.5m };
            var r2 = await Servicio().CancelarAsync(r.IdCobro!.Value, 9, default);
            Assert.Empty(_api.Cancelaciones);
            Assert.Equal(500, r2.IdVenta);
        }

        // ------------------------------------------------------------------ manual

        [Fact]
        public void RegistrarManual_GuardaElCobroParaLaConciliacion()
        {
            var p = PointListo();
            int? id = Servicio().RegistrarManual(Sucursal, TitularA, p.Id, 40, 9, "Debito", 1500m, 321, "  12345678901234567890123456789012345678901234  ");
            var c = _cobros.Obtener(id!.Value)!;
            Assert.Equal("manual", c.Modo);
            Assert.Equal("manual", c.Estado);
            Assert.Equal(321, c.IdVenta);
            Assert.Equal(40, c.NroOperacionManual!.Length);
            // Un cobro manual no ocupa el Point.
            Assert.Null(_cobros.ObtenerAbiertoDePoint(p.Id));
        }

        [Fact]
        public void RegistrarManual_EfectivoNoSeRegistra() =>
            Assert.Null(Servicio().RegistrarManual(Sucursal, TitularA, null, null, 9, "Efectivo", 100m, 1, null));

        // ------------------------------------------------------------------ falsos

        private sealed class FakeVentas : IMpVentaCreador
        {
            public readonly List<MpVentaSnapshot> Creadas = new();
            public int Empresa;
            public string? Falla;
            public bool CajaCerrada;
            public MpVentaCreada Crear(int idEmpresa, MpVentaSnapshot snapshot)
            {
                if (Falla != null) throw new InvalidOperationException(Falla);
                Empresa = idEmpresa;
                Creadas.Add(snapshot);
                return new MpVentaCreada { IdVenta = 500, CajaCerrada = CajaCerrada };
            }
        }

        private sealed class FakeAvisoCobros : IMpAvisoAdmins
        {
            public readonly List<int> Cobros = new();
            public void AvisarCuentaVencida(int idEmpresa, int idTitular, string motivo) { }
            public void AvisarCobroARevisar(int idEmpresa, int idCobro, string motivo) => Cobros.Add(idCobro);
        }
    }
}

namespace WebCore.Tests
{
    // Firma x-signature de los avisos de Mercado Pago (receta del SDK oficial, doc verificada seccion 1) y lectura del aviso.
    public class MercadoPagoWebhookTests
    {
        private const string Secreto = "secreto-de-prueba";
        private const string OrderId = "ORD01JQ4S4KY8HWQ6NA5PXB65B3D3";
        private const string RequestId = "2066ca19-c6f1-498a-be75-1923005edd06";
        private static readonly DateTime Ahora = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        private static string TsMs(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

        private static string Firma(string ts, string? dataId = OrderId, string? requestId = RequestId, string secreto = Secreto) =>
            "ts=" + ts + ",v1=" + WebCore.Services.MercadoPago.MpWebhookFirma.Firmar(WebCore.Services.MercadoPago.MpWebhookFirma.Manifest(dataId, requestId, ts), secreto);

        [Fact]
        public void Manifest_EjemploDeLaDoc() =>
            Assert.Equal("id:" + OrderId + ";request-id:" + RequestId + ";ts:1742505638683;",
                WebCore.Services.MercadoPago.MpWebhookFirma.Manifest(OrderId, RequestId, "1742505638683"));

        [Fact]
        public void Manifest_OmiteLosParesQueFaltan() =>
            Assert.Equal("ts:1;", WebCore.Services.MercadoPago.MpWebhookFirma.Manifest(null, " ", "1"));

        [Fact]
        public void Leer_ToleraEspaciosYMayusculas()
        {
            var (ts, v1) = WebCore.Services.MercadoPago.MpWebhookFirma.Leer(" TS=123 , ,V1=abc");
            Assert.Equal("123", ts);
            Assert.Equal("abc", v1);
        }

        [Fact]
        public void Validar_FirmaCorrecta()
        {
            string ts = TsMs(Ahora);
            Assert.True(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(Firma(ts), RequestId, OrderId, Secreto, Ahora));
        }

        [Fact]
        public void Validar_TsEnSegundosTambien()
        {
            string ts = new DateTimeOffset(Ahora).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            Assert.True(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(Firma(ts), RequestId, OrderId, Secreto, Ahora));
        }

        [Fact]
        public void Validar_Rechaza_DatosCambiadosOtroSecretoOAvisoViejo()
        {
            string ts = TsMs(Ahora);
            string firma = Firma(ts);
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(firma, RequestId, "ORD-OTRA", Secreto, Ahora));
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(firma, "otro-request", OrderId, Secreto, Ahora));
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(firma, RequestId, OrderId, "otro-secreto", Ahora));
            // El hash en mayusculas no es el que firma Mercado Pago (hex minuscula).
            string hash = firma.Substring(firma.IndexOf("v1=", StringComparison.Ordinal) + 3);
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar("ts=" + ts + ",v1=" + hash.ToUpperInvariant(), RequestId, OrderId, Secreto, Ahora));
            // Mas de 5 minutos de diferencia (reenvio de un aviso viejo).
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(firma, RequestId, OrderId, Secreto, Ahora.AddMinutes(6)));
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(firma, RequestId, OrderId, Secreto, Ahora.AddMinutes(-6)));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("v1=abc")]
        [InlineData("ts=abc,v1=abc")]
        [InlineData("ts=12345,v1=abc")]
        public void Validar_Rechaza_EncabezadoMalArmado(string? encabezado) =>
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(encabezado, RequestId, OrderId, Secreto, Ahora));

        [Fact]
        public void Validar_SinSecretoConfigurado_NadaEsValido()
        {
            string ts = TsMs(Ahora);
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(Firma(ts), RequestId, OrderId, "", Ahora));
            Assert.False(WebCore.Services.MercadoPago.MpWebhookFirma.Validar(Firma(ts), RequestId, OrderId, null, Ahora));
        }

        [Fact]
        public void AvisoOrden_LeeIdYReferencia()
        {
            var aviso = WebCore.Services.MercadoPago.MpAvisoOrden.Leer(
                "{\"action\":\"order.processed\",\"type\":\"order\",\"user_id\":\"123\",\"data\":{\"id\":\"ORD1\",\"external_reference\":\"cs-1-7\",\"status\":\"processed\"}}", "ORD1")!;
            Assert.Equal("ORD1", aviso.OrderId);
            Assert.Equal("cs-1-7", aviso.ExternalReference);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("no es json")]
        [InlineData("[1,2]")]
        [InlineData("{\"data\":{}}")]
        public void AvisoOrden_CuerpoRaro_Null(string? cuerpo) => Assert.Null(WebCore.Services.MercadoPago.MpAvisoOrden.Leer(cuerpo, null));
    }
}
