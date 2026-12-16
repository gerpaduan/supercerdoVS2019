using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using WebCore.Controllers;
using WebCore.Models;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Mercado Pago Point por titular, etapa 2 (2026-12-15): API de Point (cuerpos y lectura de respuestas segun la
    // referencia oficial), reglas de alta/mover/activar de Points y la prueba de $1. Ver docs/03-modulos/mercadopago-point.md.
    public class MercadoPagoPointApiTests
    {
        // Pedido HTTP real de "Cambiarlo también en Mercado Pago" (2026-12-16): PATCH /v2/pos/{pos_id} con store_id, segun
        // la referencia "Actualizar caja". Se intercepta el HttpClient: no sale nada a la red.
        private sealed class HandlerAnotador : HttpMessageHandler
        {
            public HttpMethod? Metodo;
            public string? Url;
            public string? Cuerpo;
            public string? Autorizacion;
            public HttpStatusCode Respuesta = HttpStatusCode.OK;

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Metodo = request.Method;
                Url = request.RequestUri!.ToString();
                Autorizacion = request.Headers.Authorization?.ToString();
                Cuerpo = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
                return new HttpResponseMessage(Respuesta) { Content = new StringContent(Respuesta == HttpStatusCode.OK ? "{\"id\":\"P1\"}" : "{\"code\":\"store_not_found\"}") };
            }
        }

        private sealed class FabricaHttp : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public FabricaHttp(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new HttpClient(_handler, disposeHandler: false);
        }

        [Fact]
        public async Task MoverCaja_MandaPatchAV2PosConElStoreNuevo()
        {
            var handler = new HandlerAnotador();
            var api = new MercadoPagoPointApi(new FabricaHttp(handler), NullLogger<MercadoPagoPointApi>.Instance);

            var r = await api.MoverCajaAsync("TOKEN", "123", "456", default);

            Assert.True(r.Ok);
            Assert.Equal(HttpMethod.Patch, handler.Metodo);
            Assert.EndsWith("/v2/pos/123", handler.Url);
            Assert.Equal("Bearer TOKEN", handler.Autorizacion);
            Assert.Equal("456", JsonNode.Parse(handler.Cuerpo!)!["store_id"]!.GetValue<string>());
        }

        [Fact]
        public async Task MoverCaja_SucursalInexistente_DevuelveElCodigoDeMercadoPago()
        {
            var handler = new HandlerAnotador { Respuesta = HttpStatusCode.NotFound };
            var api = new MercadoPagoPointApi(new FabricaHttp(handler), NullLogger<MercadoPagoPointApi>.Instance);

            var r = await api.MoverCajaAsync("TOKEN", "123", "999", default);

            Assert.False(r.Ok);
            Assert.Equal(MpApiFallo.Rechazado, r.Fallo);
            Assert.Equal("store_not_found", r.Codigo);
        }

        [Fact]
        public void Monto_UsaPuntoYDosDecimales_AunqueLaCulturaSeaEsAr()
        {
            var anterior = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("es-AR");
                Assert.Equal("1.00", MercadoPagoPointApi.Monto(1m));
                Assert.Equal("1234.50", MercadoPagoPointApi.Monto(1234.5m));
                Assert.Equal("10.01", MercadoPagoPointApi.Monto(10.005m));
            }
            finally { CultureInfo.CurrentCulture = anterior; }
        }

        [Fact]
        public void DuracionIso_EnSegundos() => Assert.Equal("PT120S", MercadoPagoPointApi.DuracionIso(TimeSpan.FromMinutes(2)));

        [Fact]
        public void CuerpoOrden_TienePointTerminalYMontoComoTexto()
        {
            var cuerpo = MercadoPagoPointApi.ArmarCuerpoOrden(new MpOrdenPointPedido
            {
                ExternalReference = "cs-1-77",
                Monto = 1m,
                TerminalId = "NEWLAND_N950__SBX0000001",
                Descripcion = "Prueba",
                Vencimiento = TimeSpan.FromMinutes(2),
                TipoMedio = "debit_card",
                ImprimirTicket = false
            });
            Assert.Equal("point", (string?)cuerpo["type"]);
            Assert.Equal("cs-1-77", (string?)cuerpo["external_reference"]);
            Assert.Equal("PT120S", (string?)cuerpo["expiration_time"]);
            Assert.Equal("1.00", (string?)cuerpo["transactions"]!["payments"]![0]!["amount"]);
            Assert.Equal("NEWLAND_N950__SBX0000001", (string?)cuerpo["config"]!["point"]!["terminal_id"]);
            Assert.Equal("no_ticket", (string?)cuerpo["config"]!["point"]!["print_on_terminal"]);
            Assert.Equal("debit_card", (string?)cuerpo["config"]!["payment_method"]!["default_type"]);
        }

        [Fact]
        public void CuerpoOrden_SinTipoMedio_NoMandaPaymentMethod()
        {
            var cuerpo = MercadoPagoPointApi.ArmarCuerpoOrden(new MpOrdenPointPedido { ExternalReference = "x", Monto = 5, TerminalId = "T", Vencimiento = TimeSpan.FromMinutes(1) });
            Assert.Null(cuerpo["config"]!["payment_method"]);
        }

        [Fact]
        public void LeerTerminales_EjemploDeLaReferencia()
        {
            // Ejemplo de la referencia oficial de terminals/v1/list (2026-12-15): data.terminals[], pos_id numerico.
            var json = JsonNode.Parse("{\"data\":{\"terminals\":[{\"id\":\"NEWLAND_N950__SBX0000001\",\"pos_id\":47792476,\"store_id\":\"47792478\",\"external_pos_id\":\"SUC0101POS\",\"operating_mode\":\"PDV\"}]},\"paging\":{\"total\":1,\"offset\":0,\"limit\":50}}")!;
            var (lista, total) = MercadoPagoPointApi.LeerTerminales(json);
            Assert.Equal(1, total);
            var t = Assert.Single(lista);
            Assert.Equal("NEWLAND_N950__SBX0000001", t.Id);
            Assert.Equal("47792476", t.PosId);
            Assert.Equal("47792478", t.StoreId);
            Assert.Equal("PDV", t.OperatingMode);
        }

        [Fact]
        public void LeerOrden_DatosDelPrimerPago()
        {
            var json = JsonNode.Parse("{\"id\":\"ORD01\",\"status\":\"processed\",\"status_detail\":\"accredited\",\"external_reference\":\"cs-1-5\"," +
                "\"transactions\":{\"payments\":[{\"id\":\"PAY01\",\"status\":\"processed\",\"status_detail\":\"accredited\",\"paid_amount\":\"1.00\"," +
                "\"payment_method\":{\"id\":\"debvisa\",\"installments\":1},\"card\":{\"last_digits\":\"4242\"}}]}}")!;
            var o = MercadoPagoPointApi.LeerOrden(json)!;
            Assert.Equal("ORD01", o.Id);
            Assert.Equal("processed", o.Status);
            Assert.Equal("PAY01", o.PaymentId);
            Assert.Equal(1.00m, o.MontoPagado);
            Assert.Equal("debvisa", o.Marca);
            Assert.Equal("4242", o.Ultimos4);
            Assert.Equal(1, o.Cuotas);
        }

        [Fact]
        public void LeerOrden_SinId_DevuelveNull() => Assert.Null(MercadoPagoPointApi.LeerOrden(JsonNode.Parse("{\"status\":\"created\"}")!));

        [Theory]
        [InlineData("{\"errors\":[{\"code\":\"already_queued_order_for_terminal\",\"message\":\"x\"}]}", "already_queued_order_for_terminal")]
        [InlineData("{\"code\":\"store_pos_not_found\"}", "store_pos_not_found")]
        [InlineData("{\"error\":\"bad_request\",\"message\":\"...\"}", "bad_request")]
        [InlineData("<html>502</html>", null)]
        [InlineData("", null)]
        public void LeerCodigoError_FormasHabituales(string cuerpo, string? esperado) =>
            Assert.Equal(esperado, MercadoPagoPointApi.LeerCodigoError(cuerpo));

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized, MpApiFallo.TokenInvalido)]
        [InlineData(HttpStatusCode.TooManyRequests, MpApiFallo.Transitorio)]
        [InlineData(HttpStatusCode.InternalServerError, MpApiFallo.Transitorio)]
        [InlineData(HttpStatusCode.BadRequest, MpApiFallo.Rechazado)]
        [InlineData(HttpStatusCode.Conflict, MpApiFallo.Rechazado)]
        [InlineData(HttpStatusCode.Forbidden, MpApiFallo.Rechazado)]
        public void ClasificarError(HttpStatusCode status, MpApiFallo esperado) =>
            Assert.Equal(esperado, MercadoPagoPointApi.ClasificarError(status));
    }

    public class MercadoPagoPointsReglasTests
    {
        [Theory]
        [InlineData("created", "creada")]
        [InlineData("at_terminal", "en_point")]
        [InlineData("processed", "aprobada")]
        [InlineData("canceled", "cancelada")]
        [InlineData("expired", "vencida")]
        [InlineData("failed", "rechazada")]
        [InlineData("refunded", "devuelta")]
        [InlineData("action_required", "accion_requerida")]
        [InlineData("otra_cosa", null)]
        public void MapearEstadoOrden(string status, string? esperado) => Assert.Equal(esperado, MpPointsService.MapearEstadoOrden(status));

        private static readonly DateTime Creado = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Prueba_CreadaRecien_Espera() =>
            Assert.Equal(MpAccionPrueba.Esperar, MpPointsService.DecidirPrueba(new MpOrden { Status = "created" }, Creado, Creado.AddSeconds(10), false));

        [Fact]
        public void Prueba_CreadaHaceMasDe30s_SeCancelaPorqueElPointNoLaTomo() =>
            Assert.Equal(MpAccionPrueba.CancelarSinTomar, MpPointsService.DecidirPrueba(new MpOrden { Status = "created" }, Creado, Creado.AddSeconds(31), false));

        [Fact]
        public void Prueba_EnElPoint_SeCancela() =>
            Assert.Equal(MpAccionPrueba.CancelarEnPoint, MpPointsService.DecidirPrueba(new MpOrden { Status = "at_terminal" }, Creado, Creado, false));

        [Fact]
        public void Prueba_EnElPointConCancelacionYaPedida_NoSePideDeNuevo()
        {
            Assert.Equal(MpAccionPrueba.Esperar, MpPointsService.DecidirPrueba(new MpOrden { Status = "at_terminal" }, Creado, Creado, true));
            Assert.Equal(MpAccionPrueba.Esperar, MpPointsService.DecidirPrueba(
                new MpOrden { Status = "at_terminal", PaymentStatusDetail = MpPointsService.CancelacionPedida }, Creado, Creado, false));
        }

        [Theory]
        [InlineData("processed", MpAccionPrueba.Cobrada)]
        [InlineData("canceled", MpAccionPrueba.Terminada)]
        [InlineData("expired", MpAccionPrueba.Terminada)]
        [InlineData("failed", MpAccionPrueba.Terminada)]
        [InlineData("action_required", MpAccionPrueba.Esperar)]
        public void Prueba_EstadosFinales(string status, MpAccionPrueba esperada) =>
            Assert.Equal(esperada, MpPointsService.DecidirPrueba(new MpOrden { Status = status }, Creado, Creado.AddMinutes(5), false));

        [Fact]
        public void EstadoFinal_CanceladaDespuesDeMostrarse_EsExitosa()
        {
            var r = MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "cancelada" }, pasoPorPoint: true);
            Assert.True(r.Final);
            Assert.True(r.Exitosa);
            Assert.False(r.PuedeDevolver);
        }

        [Fact]
        public void EstadoFinal_CanceladaSinMostrarse_NoEsExitosa() =>
            Assert.False(MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "cancelada" }, pasoPorPoint: false).Exitosa);

        [Fact]
        public void EstadoFinal_CanceladaEnElAparato_EsExitosa() =>
            Assert.True(MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "cancelada", StatusDetail = "canceled_on_terminal" }, false).Exitosa);

        [Fact]
        public void EstadoFinal_Cobrada_OfreceDevolver()
        {
            var r = MpPointsService.EstadoFinal(new Entidades.MpCobro { Estado = "aprobada" }, false);
            Assert.True(r.Exitosa);
            Assert.True(r.PuedeDevolver);
        }

        [Fact]
        public void Clasificar_NuevaDeEsteYDeOtroTitular()
        {
            var terminales = new[]
            {
                new MpTerminal { Id = "A__1", StoreId = "S1" },
                new MpTerminal { Id = "B__2" },
                new MpTerminal { Id = "C__3" }
            };
            var registrados = new[]
            {
                new Entidades.MpPoint { Id = 10, IdTitular = 5, TerminalIdMp = "b__2" },   // mismo aparato, distinta mayuscula
                new Entidades.MpPoint { Id = 11, IdTitular = 8, TerminalIdMp = "C__3" },
                new Entidades.MpPoint { Id = 12, IdTitular = 5 }                            // sin vincular: no cuenta
            };
            var tiendas = new[] { new Entidades.MpTienda { StoreIdMp = "S1", IdSucursal = 3 } };
            var r = MpPointsService.Clasificar(terminales, registrados, tiendas, 5);
            Assert.Equal(MpTerminalSituacion.Nueva, r[0].Situacion);
            Assert.Equal(3, r[0].IdSucursalSugerida);
            Assert.Equal(MpTerminalSituacion.DeEsteTitular, r[1].Situacion);
            Assert.Equal(MpTerminalSituacion.DeOtroTitular, r[2].Situacion);
            Assert.Equal(11, r[2].Existente!.Id);
        }

        [Fact]
        public void ExternalIds_SonAlfanumericosYCortos()
        {
            string caja = MpPointsService.ExternalIdCaja(123456, 9999999);
            Assert.Matches("^[A-Za-z0-9]+$", caja);
            Assert.True(caja.Length <= 40);
            Assert.Matches("^[A-Za-z0-9]+$", MpPointsService.ExternalIdTienda(1, 5, 3));
        }

        [Theory]
        [InlineData("Caja 1", "Caja 1")]
        [InlineData("Mostrador ñandú #2", "Mostrador and 2")]
        [InlineData("   ", "Point")]
        [InlineData("1234567890123456789012345678901234567890123456789", "123456789012345678901234567890123456789012345")]
        public void NombreCaja_RespetaLasReglasDeMercadoPago(string alias, string esperado) =>
            Assert.Equal(esperado, MpPointsService.NombreCaja(alias));

        [Theory]
        [InlineData("Av. Pellegrini 1234", "Av. Pellegrini", "1234")]
        [InlineData("San Martín, 450B", "San Martín", "450B")]
        [InlineData("Ruta 9 km 300", "Ruta 9 km", "300")]
        [InlineData("Sin número", "Sin número", "")]
        [InlineData(null, "", "")]
        public void SepararDireccion(string? direccion, string calle, string numero)
        {
            var (c, n) = MercadoPagoPointsController.SepararDireccion(direccion);
            Assert.Equal(calle, c);
            Assert.Equal(numero, n);
        }

        [Theory]
        [InlineData("-32.9468", 90, true, -32.9468)]
        [InlineData("-32,9468", 90, true, -32.9468)]
        [InlineData("91", 90, false, 0)]
        [InlineData("abc", 90, false, 0)]
        [InlineData("", 90, false, 0)]
        public void LeerCoordenada(string texto, int limite, bool ok, double esperado)
        {
            Assert.Equal(ok, MercadoPagoPointsController.LeerCoordenada(texto, limite, out decimal v));
            if (ok) Assert.Equal((decimal)esperado, v);
        }

        [Fact]
        public void ValidarTienda_PideCoordenadas()
        {
            var f = new MercadoPagoTiendaVm { Calle = "San Martín", Numero = "100", Ciudad = "Rosario", Provincia = "Santa Fe", Latitud = "0", Longitud = "0" };
            Assert.NotNull(MercadoPagoPointsController.ValidarTienda(f, out _, out _));
            f.Latitud = "-32.95"; f.Longitud = "-60.64";
            Assert.Null(MercadoPagoPointsController.ValidarTienda(f, out var lat, out var lng));
            Assert.Equal(-32.95m, lat);
            Assert.Equal(-60.64m, lng);
        }

        [Fact]
        public void MensajeError_TokenInvalido_PideReconectar() =>
            Assert.Contains("Volvé a conectar", MpPointsService.MensajeError(MpApiResultado<bool>.Error(MpApiFallo.TokenInvalido, 401, null), "x"));

        [Fact]
        public void MensajeError_412_UnaTerminalPorCaja() =>
            Assert.Contains("un solo Point", MpPointsService.MensajeError(MpApiResultado<bool>.Error(MpApiFallo.Rechazado, 412, null), "x"));
    }

    // Servicio completo contra repositorios y API falsos.
    public class MercadoPagoPointsServiceTests
    {
        private const int Empresa = 1;
        private const int TitularA = 5;
        private const int TitularB = 8;

        private readonly FakePoints _points = new();
        private readonly FakeCobros _cobros = new();
        private readonly FakeCuentas _cuentas = new();
        private readonly FakeApi _api = new();
        private DateTime _ahora = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        private readonly List<int> _tokensPedidos = new();

        private MpPointsService Servicio() => new(Empresa, _cuentas, _points, _cobros, _api,
            (id, _) => { _tokensPedidos.Add(id); return Task.FromResult("TOKEN-" + id); }, NullLogger.Instance, () => _ahora);

        private Entidades.MpPoint PointListo(int idTitular = TitularA, bool activo = true)
        {
            var p = new Entidades.MpPoint
            {
                IdTitular = idTitular, IdSucursal = 3, Alias = "Caja 1", TerminalIdMp = "NEWLAND_N950__X1",
                ModoOperacion = "PDV", StoreIdMp = "S1", PosIdMp = "P1", Activo = activo
            };
            p.Id = _points.Crear(p);
            return p;
        }

        // ------------------------------------------------------------------ cambio de sucursal tambien en Mercado Pago (2026-12-16)

        private Entidades.MpPoint PointConTiendaDestino()
        {
            var p = PointListo();
            _points.CrearTienda(new Entidades.MpTienda { IdTitular = TitularA, IdSucursal = 3, StoreIdMp = "S1" });
            _points.CrearTienda(new Entidades.MpTienda { IdTitular = TitularA, IdSucursal = 4, StoreIdMp = "S2" });
            _api.Terminales = new() { new MpTerminal { Id = "NEWLAND_N950__X1", PosId = "P1", StoreId = "S1", OperatingMode = "PDV" } };
            return p;
        }

        [Fact]
        public async Task CambiarSucursalEnMp_ElAparatoSigueALaCaja_CambiaTodoYLoConfirma()
        {
            var p = PointConTiendaDestino();
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: true, default);
            Assert.True(r.Ok);
            Assert.Contains("ya figura en la sucursal nueva", r.Mensaje);
            Assert.Equal(new[] { ("P1", "S2") }, _api.CajasMovidas);
            var guardado = _points.Obtener(p.Id)!;
            Assert.Equal(4, guardado.IdSucursal);
            Assert.Equal("S2", guardado.StoreIdMp);
        }

        [Fact]
        public async Task CambiarSucursalEnMp_ElAparatoNoSigueALaCaja_AvisaQueHayQueRevisarlo()
        {
            var p = PointConTiendaDestino();
            _api.AparatoSigueALaCaja = false;
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: true, default);
            Assert.False(r.Ok);
            Assert.Contains("todavía muestra el aparato en la sucursal anterior", r.Mensaje);
            // La caja si se movio: CarniSys queda igual que Mercado Pago.
            Assert.Equal(4, _points.Obtener(p.Id)!.IdSucursal);
        }

        [Fact]
        public async Task CambiarSucursalEnMp_SinSucursalDeMercadoPagoEnElDestino_NoCambiaNada()
        {
            var p = PointListo();
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: true, default);
            Assert.False(r.Ok);
            Assert.Contains("Crear en Mercado Pago", r.Mensaje);
            Assert.Empty(_api.CajasMovidas);
            Assert.Equal(3, _points.Obtener(p.Id)!.IdSucursal);
        }

        [Fact]
        public async Task CambiarSucursalEnMp_MercadoPagoRechaza_NoCambiaNada()
        {
            var p = PointConTiendaDestino();
            _api.FalloMoverCaja = MpApiResultado<bool>.Error(MpApiFallo.Rechazado, 404, "store_not_found");
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: true, default);
            Assert.False(r.Ok);
            Assert.EndsWith("No se cambió nada.", r.Mensaje);
            var guardado = _points.Obtener(p.Id)!;
            Assert.Equal(3, guardado.IdSucursal);
            Assert.Equal("S1", guardado.StoreIdMp);
        }

        [Fact]
        public async Task CambiarSucursalEnMp_ConCobroEnCurso_SeRechaza()
        {
            var p = PointConTiendaDestino();
            _cobros.TryCrear(new Entidades.MpCobro { IdPoint = p.Id, Modo = "integrado", Estado = "en_point" }, out _);
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: true, default);
            Assert.False(r.Ok);
            Assert.Contains("cobro en curso", r.Mensaje);
            Assert.Empty(_api.CajasMovidas);
        }

        [Fact]
        public async Task CambiarSucursalSinLaCasilla_SoloCambiaCarniSysYLoAvisa()
        {
            var p = PointConTiendaDestino();
            var r = await Servicio().GuardarAsync(p.Id, "Caja 1", 4, cambiarEnMp: false, default);
            Assert.True(r.Ok);
            Assert.Contains("En Mercado Pago el Point sigue en la sucursal anterior", r.Mensaje);
            Assert.Empty(_api.CajasMovidas);
            Assert.Equal("S1", _points.Obtener(p.Id)!.StoreIdMp);
        }

        [Fact]
        public void VerificarAparatoMovido_SinAparatoEnLaCaja_PideVincularlo()
        {
            var r = MpPointsService.VerificarAparatoMovido(null, "S2");
            Assert.False(r.Ok);
            Assert.Contains("Vinculalo de nuevo", r.Mensaje);
        }

        [Fact]
        public async Task Importar_TerminalQueNoEstaEnLaCuenta_SeRechaza()
        {
            _api.Terminales = new() { new MpTerminal { Id = "OTRO__1" } };
            var r = await Servicio().ImportarAsync(TitularA, "NEWLAND_N950__X1", "Caja 1", 3, default);
            Assert.False(r.Ok);
            Assert.Empty(_points.Todos);
        }

        [Fact]
        public async Task Importar_CargaConSucursalYCajaDeMercadoPago()
        {
            _api.Terminales = new() { new MpTerminal { Id = "NEWLAND_N950__X1", StoreId = "S1", PosId = "P1", ExternalPosId = "E1", OperatingMode = "STANDALONE" } };
            var r = await Servicio().ImportarAsync(TitularA, "newland_n950__x1", " Caja 1 ", 3, default);
            Assert.True(r.Ok, r.Mensaje);
            var p = Assert.Single(_points.Todos);
            Assert.Equal("NEWLAND_N950__X1", p.TerminalIdMp);
            Assert.Equal("Caja 1", p.Alias);
            Assert.Equal("P1", p.PosIdMp);
            Assert.False(p.Activo);
            Assert.Equal(new[] { TitularA }, _tokensPedidos.Distinct());
        }

        [Fact]
        public async Task Importar_PointDeOtroTitular_SeRechazaYOfreceMover()
        {
            PointListo(TitularB);
            _api.Terminales = new() { new MpTerminal { Id = "NEWLAND_N950__X1" } };
            var r = await Servicio().ImportarAsync(TitularA, "NEWLAND_N950__X1", "Caja", 3, default);
            Assert.False(r.Ok);
            Assert.Contains("Mover", r.Mensaje);
            Assert.Single(_points.Todos);
        }

        [Fact]
        public async Task Mover_ConCobroAbierto_NoSeMueve()
        {
            var p = PointListo(TitularB);
            _cobros.TryCrear(new Entidades.MpCobro { IdPoint = p.Id, Modo = "integrado", Estado = "en_point", IdempotencyKey = Guid.NewGuid() }, out _);
            _api.Terminales = new() { new MpTerminal { Id = p.TerminalIdMp! } };
            var r = await Servicio().MoverAsync(p.Id, TitularA, default);
            Assert.False(r.Ok);
            Assert.Equal(TitularB, _points.Obtener(p.Id)!.IdTitular);
        }

        [Fact]
        public async Task Mover_SiNoApareceEnLaCuentaDestino_NoSeMueve()
        {
            var p = PointListo(TitularB);
            _api.Terminales = new();
            var r = await Servicio().MoverAsync(p.Id, TitularA, default);
            Assert.False(r.Ok);
            Assert.Equal(TitularB, _points.Obtener(p.Id)!.IdTitular);
        }

        [Fact]
        public async Task Mover_CambiaTitularYQuedaInactivo()
        {
            var p = PointListo(TitularB, activo: true);
            _api.Terminales = new() { new MpTerminal { Id = p.TerminalIdMp!, StoreId = "S9", PosId = "P9", OperatingMode = "PDV" } };
            var r = await Servicio().MoverAsync(p.Id, TitularA, default);
            Assert.True(r.Ok, r.Mensaje);
            var movido = _points.Obtener(p.Id)!;
            Assert.Equal(TitularA, movido.IdTitular);
            Assert.Equal("P9", movido.PosIdMp);
            Assert.False(movido.Activo);
        }

        [Fact]
        public async Task Activar_FueraDePdv_PasaAModoIntegradoYAvisaReiniciar()
        {
            var p = PointListo(activo: false);
            p.ModoOperacion = "STANDALONE"; _points.Actualizar(p);
            var r = await Servicio().ActivarAsync(p.Id, default);
            Assert.True(r.Ok, r.Mensaje);
            Assert.Contains("Reinicialo", r.Mensaje);
            Assert.Equal(new[] { "NEWLAND_N950__X1" }, _api.ModoPdvPedido);
            Assert.True(_points.Obtener(p.Id)!.Activo);
            Assert.Equal("PDV", _points.Obtener(p.Id)!.ModoOperacion);
        }

        [Fact]
        public async Task Activar_ModeloNoAdmitido_QuedaInactivo()
        {
            var p = PointListo(activo: false);
            p.ModoOperacion = "STANDALONE"; _points.Actualizar(p);
            _api.FalloModoPdv = MpApiResultado<bool>.Error(MpApiFallo.Rechazado, 403, "terminal_not_allowed_action");
            var r = await Servicio().ActivarAsync(p.Id, default);
            Assert.False(r.Ok);
            Assert.Contains("no admite", r.Mensaje);
            Assert.False(_points.Obtener(p.Id)!.Activo);
        }

        [Fact]
        public async Task AgregarNuevo_CreaLaCajaConClaveDeIdempotenciaDelPoint()
        {
            _points.CrearTienda(new Entidades.MpTienda { IdTitular = TitularA, IdSucursal = 3, StoreIdMp = "S1" });
            var r = await Servicio().AgregarNuevoAsync(TitularA, 3, "Caja #2", default);
            Assert.True(r.Ok, r.Mensaje);
            var p = Assert.Single(_points.Todos);
            Assert.Equal("POS-NUEVO", p.PosIdMp);
            Assert.False(p.Vinculado);
            var (store, nombre, externalId, clave) = Assert.Single(_api.CajasPedidas);
            Assert.Equal("S1", store);
            Assert.Equal("Caja 2", nombre);
            Assert.Equal(MpPointsService.ExternalIdCaja(Empresa, p.Id), externalId);
            Assert.Equal(MpPointsService.IdempotenciaCaja(Empresa, p.Id), clave);
        }

        [Fact]
        public async Task BuscarVinculado_TomaLaTerminalDeLaCaja()
        {
            var p = new Entidades.MpPoint { IdTitular = TitularA, IdSucursal = 3, Alias = "Caja", StoreIdMp = "S1", PosIdMp = "P7" };
            p.Id = _points.Crear(p);
            _api.Terminales = new() { new MpTerminal { Id = "PAX_A910__Z", PosId = "P7", StoreId = "S1", OperatingMode = "STANDALONE" } };
            var r = await Servicio().BuscarVinculadoAsync(p.Id, default);
            Assert.True(r.Ok, r.Mensaje);
            Assert.Equal("P7", _api.UltimoPosIdListado);
            Assert.Equal("PAX_A910__Z", _points.Obtener(p.Id)!.TerminalIdMp);
        }

        [Fact]
        public async Task Prueba_ConOrdenAbiertaEnElPoint_NoArranca()
        {
            var p = PointListo();
            _cobros.TryCrear(new Entidades.MpCobro { IdPoint = p.Id, Modo = "integrado", Estado = "creada", IdempotencyKey = Guid.NewGuid() }, out _);
            var (id, mensaje) = await Servicio().IniciarPruebaAsync(p.Id, 9170, default);
            Assert.Null(id);
            Assert.Contains("cobro en curso", mensaje);
            Assert.Empty(_api.OrdenesCreadas);
        }

        // Prueba abandonada: se salio de la pantalla antes de que terminara (2026-12-16).
        [Theory]
        [InlineData("expired", "vencida")]
        [InlineData("at_terminal", "vencida")]
        [InlineData("processed", "aprobada")]
        public async Task Prueba_AbandonadaYVencida_SeCierraYDejaProbarDeNuevo(string estadoMp, string esperado)
        {
            var p = PointListo();
            var s = Servicio();
            var (primera, _) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = estadoMp };

            // Todavia dentro del plazo de la orden: el Point sigue ocupado.
            _ahora = _ahora.AddMinutes(1);
            Assert.Null((await s.IniciarPruebaAsync(p.Id, 9170, default)).IdCobro);

            _ahora = _ahora.AddMinutes(2);
            var (segunda, mensaje) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            Assert.True(segunda.HasValue, mensaje);
            Assert.Equal(esperado, _cobros.Obtener(primera!.Value)!.Estado);
        }

        [Fact]
        public async Task Prueba_FlujoCompleto_ElPointLaMuestraYSeCancelaSinCobrar()
        {
            var p = PointListo();
            var s = Servicio();
            var (id, _) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            Assert.NotNull(id);
            var pedido = Assert.Single(_api.OrdenesCreadas);
            Assert.Equal(1.00m, pedido.Monto);
            Assert.Equal("cs-1-" + id, pedido.ExternalReference);

            // 1) todavia no la tomo
            _api.Orden = new MpOrden { Id = "ORD1", Status = "created" };
            Assert.False((await s.ConsultarPruebaAsync(id!.Value, 9170, default)).Final);
            Assert.Empty(_api.Cancelaciones);

            // 2) la muestra: se pide cancelar (en el Point -> 202, pendiente)
            _api.Orden = new MpOrden { Id = "ORD1", Status = "at_terminal" };
            _api.RespuestaCancelar = new MpOrden { Id = "ORD1", Status = "at_terminal", PaymentStatusDetail = "cancellation_requested" };
            var e2 = await s.ConsultarPruebaAsync(id.Value, 9170, default);
            Assert.False(e2.Final);
            Assert.True(e2.Exitosa);
            Assert.Equal(new[] { true }, _api.Cancelaciones);

            // 3) sigue en el Point (sin el detalle en el GET): NO se vuelve a pedir
            await s.ConsultarPruebaAsync(id.Value, 9170, default);
            Assert.Single(_api.Cancelaciones);

            // 4) el Point confirma la cancelacion
            _api.Orden = new MpOrden { Id = "ORD1", Status = "canceled", PaymentStatusDetail = "canceled_by_api" };
            var fin = await s.ConsultarPruebaAsync(id.Value, 9170, default);
            Assert.True(fin.Final);
            Assert.True(fin.Exitosa);
            Assert.False(fin.PuedeDevolver);
            Assert.Equal("cancelada", _cobros.Obtener(id.Value)!.Estado);
            Assert.StartsWith("Prueba correcta", _points.Obtener(p.Id)!.UltimaPruebaResultado);

            // 5) una consulta tardia de la pantalla da el mismo resultado (sale de la auditoria)
            Assert.True((await s.ConsultarPruebaAsync(id.Value, 9170, default)).Exitosa);
        }

        [Fact]
        public async Task Prueba_CancelacionInmediata_EsExitosa()
        {
            var p = PointListo();
            var s = Servicio();
            var (id, _) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "at_terminal" };
            _api.RespuestaCancelar = new MpOrden { Id = "ORD1", Status = "canceled" };
            var fin = await s.ConsultarPruebaAsync(id!.Value, 9170, default);
            Assert.True(fin.Final);
            Assert.True(fin.Exitosa);
        }

        [Fact]
        public async Task Prueba_ElPointNoLaToma_SeCancelaALos30s()
        {
            var p = PointListo();
            var s = Servicio();
            var (id, _) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "created" };
            _api.RespuestaCancelar = new MpOrden { Id = "ORD1", Status = "canceled" };
            _ahora = _ahora.AddSeconds(31);
            _cobros.CreadoUtc = _ahora.AddSeconds(-31);
            var fin = await s.ConsultarPruebaAsync(id!.Value, 9170, default);
            Assert.True(fin.Final);
            Assert.False(fin.Exitosa);
            Assert.Equal(new[] { false }, _api.Cancelaciones);
        }

        [Fact]
        public async Task Prueba_SeLlegaAPagar_OfreceDevolverYDevuelveConLaClaveDelCobro()
        {
            var p = PointListo();
            var s = Servicio();
            var (id, _) = await s.IniciarPruebaAsync(p.Id, 9170, default);
            _api.Orden = new MpOrden { Id = "ORD1", Status = "processed", PaymentId = "PAY1", MontoPagado = 1m, Marca = "debvisa", Ultimos4 = "4242" };
            var fin = await s.ConsultarPruebaAsync(id!.Value, 9170, default);
            Assert.True(fin.PuedeDevolver);
            var cobro = _cobros.Obtener(id.Value)!;
            Assert.Equal("aprobada", cobro.Estado);
            Assert.Equal(1m, cobro.MontoAprobado);
            Assert.Equal("4242", cobro.TarjetaUltimos4);

            var r = await s.DevolverPruebaAsync(id.Value, 9170, default);
            Assert.True(r.Ok, r.Mensaje);
            Assert.Equal(cobro.IdempotencyKey, Assert.Single(_api.Devoluciones));
            Assert.Equal("devuelta", _cobros.Obtener(id.Value)!.Estado);
            Assert.StartsWith("Prueba correcta. El $1 se devolvió", _points.Obtener(p.Id)!.UltimaPruebaResultado);
            Assert.False((await s.DevolverPruebaAsync(id.Value, 9170, default)).Ok);
        }

        [Fact]
        public async Task Prueba_MercadoPagoNoResponde_QuedaParaRevisarYNoBloqueaElPoint()
        {
            var p = PointListo();
            _api.FalloCrearOrden = MpApiResultado<MpOrden>.Error(MpApiFallo.Transitorio, null, "sin_respuesta");
            var (id, mensaje) = await Servicio().IniciarPruebaAsync(p.Id, 9170, default);
            Assert.Null(id);
            Assert.Contains("cancelalo en el aparato", mensaje);
            Assert.Equal("revisar", _cobros.Todos.Single().Estado);
            Assert.Null(_cobros.ObtenerAbiertoDePoint(p.Id));
        }

        [Fact]
        public void Eliminar_ConCobros_SoloDesactiva()
        {
            var p = PointListo();
            _cobros.TryCrear(new Entidades.MpCobro { IdPoint = p.Id, Modo = "prueba", Estado = "cancelada", IdempotencyKey = Guid.NewGuid() }, out _);
            var r = Servicio().Eliminar(p.Id);
            Assert.True(r.Ok);
            Assert.NotNull(_points.Obtener(p.Id));
            Assert.False(_points.Obtener(p.Id)!.Activo);
        }

        [Fact]
        public void Eliminar_SinCobros_Borra()
        {
            var p = PointListo();
            Assert.True(Servicio().Eliminar(p.Id).Ok);
            Assert.Null(_points.Obtener(p.Id));
        }

        public MercadoPagoPointsServiceTests()
        {
            _points.Cobros = _cobros;
        }
    }
}
