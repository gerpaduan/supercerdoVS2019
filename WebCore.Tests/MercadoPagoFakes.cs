// Falsos de los repositorios y de la API de Mercado Pago para los tests de Point (etapas 2 y 3). Imitan las reglas de
// la base que importan a los servicios: indice unico de orden abierta por Point, cambio condicionado al estado, una
// sola venta por cobro y un pago de Mercado Pago conciliando un solo cobro.
using WebCore.Services.MercadoPago;

namespace WebCore.Tests
{

    internal sealed class FakePoints : Contratos.IMpPointRepository
    {
        public readonly List<Entidades.MpPoint> Todos = new();
        private readonly List<Entidades.MpTienda> _tiendas = new();
        internal FakeCobros? Cobros;
        private int _id;

        private static Entidades.MpPoint Copia(Entidades.MpPoint p) => (Entidades.MpPoint)p.GetType().GetMethod("MemberwiseClone",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(p, null)!;

        public List<Entidades.MpPoint> ListarPorTitular(int idTitular) => Todos.Where(p => p.IdTitular == idTitular).Select(Copia).ToList();
        public List<Entidades.MpPoint> Listar() => Todos.Select(Copia).ToList();
        public Entidades.MpPoint? Obtener(int id) => Todos.Where(p => p.Id == id).Select(Copia).FirstOrDefault();
        public Entidades.MpPoint? ObtenerPorTerminal(string t) => Todos.Where(p => p.TerminalIdMp == t).Select(Copia).FirstOrDefault();
        public int Crear(Entidades.MpPoint point) { var c = Copia(point); c.Id = ++_id; Todos.Add(c); return c.Id; }
        public void Actualizar(Entidades.MpPoint point) { Todos.RemoveAll(p => p.Id == point.Id); Todos.Add(Copia(point)); }
        public void Eliminar(int id) => Todos.RemoveAll(p => p.Id == id);
        public bool TieneCobros(int idPoint) => Cobros!.Todos.Any(c => c.IdPoint == idPoint);
        public List<Entidades.MpTienda> ListarTiendas(int idTitular) => _tiendas.Where(t => t.IdTitular == idTitular).ToList();
        public Entidades.MpTienda? ObtenerTienda(int idTitular, int idSucursal) => _tiendas.FirstOrDefault(t => t.IdTitular == idTitular && t.IdSucursal == idSucursal);
        public int CrearTienda(Entidades.MpTienda tienda) { _tiendas.Add(tienda); return _tiendas.Count; }
    }

    internal sealed class FakeCobros : Contratos.IMpCobroRepository
    {
        public const int IdEmpresa = 1;
        public readonly List<Entidades.MpCobro> Todos = new();
        private readonly List<(int IdCobro, string Estado)> _eventos = new();
        public readonly List<(int IdCobro, string Detalle)> Detalles = new();
        public int Consultas;
        public DateTime CreadoUtc = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        public bool TryCrear(Entidades.MpCobro cobro, out int idCobro)
        {
            idCobro = 0;
            // Igual que el indice unico parcial ux_mp_cobros_point_abierto.
            if (Todos.Any(c => c.IdPoint == cobro.IdPoint && (c.Modo == "integrado" || c.Modo == "prueba") && c.Abierto)) return false;
            cobro.Id = Todos.Count + 1;
            cobro.ExternalReference = "cs-" + IdEmpresa + "-" + cobro.Id;
            Todos.Add(cobro);
            idCobro = cobro.Id;
            return true;
        }
        public Entidades.MpCobro? Obtener(int id)
        {
            var c = Todos.FirstOrDefault(x => x.Id == id);
            if (c != null) c.CreadoUtc = CreadoUtc;
            return c;
        }
        public Entidades.MpCobro? ObtenerAbiertoDePoint(int idPoint) => Todos.FirstOrDefault(c => c.IdPoint == idPoint && (c.Modo == "integrado" || c.Modo == "prueba") && c.Abierto);
        public void GuardarOrden(int idCobro, string mpOrderId) => Todos.First(c => c.Id == idCobro).MpOrderId = mpOrderId;
        public bool PasoPorEstado(int idCobro, string estado) => _eventos.Any(e => e.IdCobro == idCobro && e.Estado == estado);
        public void Cambiar(int idCobro, Entidades.MpCobroCambio cambio)
        {
            var c = Todos.First(x => x.Id == idCobro);
            c.Estado = cambio.EstadoNuevo;
            c.StatusDetail = cambio.StatusDetail ?? c.StatusDetail;
            c.PaymentIdMp = cambio.PaymentIdMp ?? c.PaymentIdMp;
            c.MontoAprobado = cambio.MontoAprobado ?? c.MontoAprobado;
            c.TarjetaUltimos4 = cambio.TarjetaUltimos4 ?? c.TarjetaUltimos4;
            _eventos.Add((idCobro, cambio.EstadoNuevo));
            if (cambio.Detalle != null) Detalles.Add((idCobro, cambio.Detalle));
        }

        // ---- etapa 3
        public bool CambiarSiEstado(int idCobro, string[] desde, Entidades.MpCobroCambio cambio)
        {
            var c = Todos.First(x => x.Id == idCobro);
            if (desde != null && !desde.Contains(c.Estado)) return false;
            Cambiar(idCobro, cambio);
            return true;
        }
        public Entidades.MpCobro? ObtenerPorClientId(string clientIdVenta) =>
            Todos.Where(c => c.ClientIdVenta == clientIdVenta && c.Modo == "integrado").OrderByDescending(c => c.Id).FirstOrDefault();
        public Entidades.MpCobro? ObtenerPorVenta(int idVenta) => Todos.FirstOrDefault(c => c.IdVenta == idVenta);
        public bool AsignarVenta(int idCobro, int idVenta, string origen, int? idUsuario, bool cajaCerrada)
        {
            var c = Todos.First(x => x.Id == idCobro);
            if (c.IdVenta.HasValue) return false;
            c.IdVenta = idVenta;
            c.CajaCerrada = cajaCerrada;
            c.ErrorVenta = null;
            return true;
        }
        public void GuardarErrorVenta(int idCobro, string error, string origen) => Todos.First(x => x.Id == idCobro).ErrorVenta = error;
        public void MarcarRecogido(int idCobro) => Todos.First(x => x.Id == idCobro).RecogidoUtc = DateTime.UtcNow;
        public Func<DateTime> Ahora = () => DateTime.UtcNow;
        public void RegistrarConsulta(int idCobro) { Consultas++; Todos.First(x => x.Id == idCobro).UltimaConsultaMpUtc = Ahora(); }
        public List<Entidades.MpCobro> ListarSinRecoger(int idSucursal, int? idDispositivo, int idUsuario) =>
            Todos.Where(c => c.IdSucursal == idSucursal && c.IdVenta.HasValue && c.RecogidoUtc == null && c.Modo == "integrado"
                             && (idDispositivo.HasValue ? c.IdDispositivo == idDispositivo : c.IdUsuario == idUsuario)).ToList();
        public List<Entidades.MpCobro> ListarParaConsultar(DateTime antesDeUtc, int maximo) => new();
        public void RegistrarTitularFactura(int idVenta, int idTitular, int? idUsuario)
        {
            var c = Todos.FirstOrDefault(x => x.IdVenta == idVenta);
            if (c != null) c.IdTitularFactura = idTitular;
        }
        public List<Entidades.MpCobro> Listar(DateTime desdeUtc, DateTime hastaUtc, int? idSucursal, string estado) => Todos.ToList();
        public List<Contratos.MpCobroEventoFila> ListarEventos(int idCobro) => new();
        public List<Entidades.MpCobro> ListarParaConciliar(int idTitular, DateTime desdeUtc, DateTime hastaUtc) =>
            Todos.Where(c => c.IdTitular == idTitular).ToList();
        public bool MarcarConciliado(int idCobro, string resultado, string paymentIdMp)
        {
            if (paymentIdMp != null && Todos.Any(c => c.Id != idCobro && c.PaymentIdConciliado == paymentIdMp)) return false;
            var c = Todos.First(x => x.Id == idCobro);
            c.Conciliacion = resultado;
            c.PaymentIdConciliado = paymentIdMp;
            return true;
        }
    }

    internal sealed class FakeCuentas : Contratos.IMpCuentaRepository
    {
        public Entidades.MpCuenta Obtener(int idTitular) => new() { IdTitular = idTitular, MpUserId = "123", Estado = "conectada" };
        public List<Entidades.MpCuenta> Listar() => new();
        public void GuardarInicioConexion(int idTitular, string state, string verifierCifrado, DateTime venceUtc) => throw new NotSupportedException();
        public Entidades.MpCuenta ConsumirState(string state) => throw new NotSupportedException();
        public void GuardarConexion(int idTitular, Entidades.MpTokensCifrados tokens, int idUsuario) => throw new NotSupportedException();
        public void GuardarNombreCuenta(int idTitular, string nombre) => throw new NotSupportedException();
        public void GuardarPasoAsistente(int idTitular, int paso) => throw new NotSupportedException();
        public void Desconectar(int idTitular) => throw new NotSupportedException();
        public Contratos.IMpCuentaBloqueo Bloquear(int idTitular) => throw new NotSupportedException();
    }

    internal sealed class FakeApi : IMercadoPagoPointApi
    {
        public List<MpTerminal> Terminales = new();
        public string? UltimoPosIdListado;
        public readonly List<string> ModoPdvPedido = new();
        public MpApiResultado<bool>? FalloModoPdv;
        public readonly List<(string Store, string Nombre, string ExternalId, string Clave)> CajasPedidas = new();
        public readonly List<MpOrdenPointPedido> OrdenesCreadas = new();
        public MpApiResultado<MpOrden>? FalloCrearOrden;
        public MpApiResultado<MpOrden>? FalloObtenerOrden;
        public MpApiResultado<MpOrden>? FalloCancelar;
        public readonly List<Guid> ClavesCrear = new();
        public int ConsultasOrden;
        public MpOrden Orden = new() { Id = "ORD1", Status = "created" };
        public MpOrden RespuestaCancelar = new() { Id = "ORD1", Status = "canceled" };
        public readonly List<bool> Cancelaciones = new();
        public readonly List<Guid> Devoluciones = new();

        public Task<MpApiResultado<List<MpTerminal>>> ListarTerminalesAsync(string token, string? posId, CancellationToken ct)
        {
            UltimoPosIdListado = posId;
            var lista = posId == null ? Terminales : Terminales.Where(t => t.PosId == posId).ToList();
            return Task.FromResult(MpApiResultado<List<MpTerminal>>.Exito(lista, 200));
        }
        public Task<MpApiResultado<string>> CrearTiendaAsync(string token, string userId, MpTiendaPedido pedido, CancellationToken ct) =>
            Task.FromResult(MpApiResultado<string>.Exito("STORE-NUEVA", 200));
        public Task<MpApiResultado<MpCajaCreada>> CrearCajaAsync(string token, string storeId, string nombre, string externalId, string clave, CancellationToken ct)
        {
            CajasPedidas.Add((storeId, nombre, externalId, clave));
            return Task.FromResult(MpApiResultado<MpCajaCreada>.Exito(new MpCajaCreada { Id = "POS-NUEVO", ExternalId = externalId }, 201));
        }
        public readonly List<(string Pos, string Store)> CajasMovidas = new();
        public MpApiResultado<bool>? FalloMoverCaja;
        // true = Mercado Pago muda el aparato junto con la caja (lo que no garantiza la doc).
        public bool AparatoSigueALaCaja = true;
        public Task<MpApiResultado<bool>> MoverCajaAsync(string token, string posId, string storeId, CancellationToken ct)
        {
            if (FalloMoverCaja != null) return Task.FromResult(FalloMoverCaja);
            CajasMovidas.Add((posId, storeId));
            if (AparatoSigueALaCaja)
                Terminales = Terminales.Select(t => t.PosId == posId
                    ? new MpTerminal { Id = t.Id, PosId = t.PosId, StoreId = storeId, ExternalPosId = t.ExternalPosId, OperatingMode = t.OperatingMode }
                    : t).ToList();
            return Task.FromResult(MpApiResultado<bool>.Exito(true, 200));
        }
        public Task<MpApiResultado<bool>> ActivarModoPdvAsync(string token, string terminalId, CancellationToken ct)
        {
            if (FalloModoPdv != null) return Task.FromResult(FalloModoPdv);
            ModoPdvPedido.Add(terminalId);
            return Task.FromResult(MpApiResultado<bool>.Exito(true, 200));
        }
        public Task<MpApiResultado<MpOrden>> CrearOrdenAsync(string token, MpOrdenPointPedido pedido, Guid clave, CancellationToken ct)
        {
            ClavesCrear.Add(clave);
            if (FalloCrearOrden != null) return Task.FromResult(FalloCrearOrden);
            OrdenesCreadas.Add(pedido);
            return Task.FromResult(MpApiResultado<MpOrden>.Exito(new MpOrden { Id = "ORD1", Status = "created" }, 201));
        }
        public Task<MpApiResultado<MpOrden>> ObtenerOrdenAsync(string token, string orderId, CancellationToken ct)
        {
            ConsultasOrden++;
            return Task.FromResult(FalloObtenerOrden ?? MpApiResultado<MpOrden>.Exito(Orden, 200));
        }
        public Task<MpApiResultado<MpOrden>> CancelarOrdenAsync(string token, string orderId, bool enPoint, Guid clave, CancellationToken ct)
        {
            Cancelaciones.Add(enPoint);
            if (FalloCancelar != null) return Task.FromResult(FalloCancelar);
            return Task.FromResult(MpApiResultado<MpOrden>.Exito(RespuestaCancelar, RespuestaCancelar.Status == "canceled" ? 200 : 202));
        }
        public List<MpPago> Pagos = new();
        public Task<MpApiResultado<List<MpPago>>> BuscarPagosAprobadosAsync(string token, DateTimeOffset desde, DateTimeOffset hasta, CancellationToken ct) =>
            Task.FromResult(MpApiResultado<List<MpPago>>.Exito(Pagos, 200));
        public Task<MpApiResultado<MpOrden>> DevolverOrdenAsync(string token, string orderId, Guid clave, CancellationToken ct)
        {
            Devoluciones.Add(clave);
            return Task.FromResult(MpApiResultado<MpOrden>.Exito(new MpOrden { Id = orderId, Status = "refunded" }, 201));
        }
    }
}
