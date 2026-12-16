// Mercado Pago Point, etapa 3 (2026-12-15): cobro de una venta del POS con el Point. Un unico camino para todo lo que
// cambia un cobro: lo usan el POS (crear, consultar, cancelar), el aviso de Mercado Pago (webhook) y la consulta de
// respaldo en segundo plano. La venta se crea recien cuando Mercado Pago confirma el pago, desde el "snapshot" del
// carrito guardado al crear el cobro (asi se crea aunque la PC se haya cerrado). Reglas y estados:
// docs/03-modulos/mercadopago-point.md "Cobro desde el POS".
using System;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using WebCore.Models.DTO;

namespace WebCore.Services.MercadoPago
{
    // Carrito validado y todo lo necesario para crear la venta sin la PC. Se guarda en mp_cobros.snapshot (jsonb).
    public sealed class MpVentaSnapshot
    {
        public int Version { get; set; } = 1;
        public FinalizarVentaRequest Request { get; set; } = new FinalizarVentaRequest();
        // Vendedor real (operador del POS) y usuario logueado (cuenta de produccion o el mismo vendedor).
        public int IdOperador { get; set; }
        public int IdUsuario { get; set; }
        public int IdSucursal { get; set; }
        // Fecha de la venta ya validada por el POS (ventana permitida) al crear el cobro.
        public DateTime FechaVenta { get; set; }
        // Clave del carrito: la venta se graba con agregarVentaConClave y esta clave, asi nunca se duplica.
        public Guid ClientId { get; set; }
        // Total calculado en el servidor con las lineas (lo que se mando al Point).
        public decimal Total { get; set; }

        private static readonly JsonSerializerOptions Opciones = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        public string AJson() => JsonSerializer.Serialize(this, Opciones);
        public static MpVentaSnapshot? DesdeJson(string? json) =>
            string.IsNullOrWhiteSpace(json) || json == "{}" ? null : JsonSerializer.Deserialize<MpVentaSnapshot>(json, Opciones);
    }

    // Venta creada para un cobro aprobado. CajaCerrada: la caja del vendedor ya estaba cerrada (se creo igual).
    public sealed class MpVentaCreada
    {
        public int IdVenta { get; set; }
        public bool CajaCerrada { get; set; }
    }

    // Crea la venta de un cobro aprobado. Lanza excepcion con un mensaje entendible si no puede (cliente borrado, etc.).
    public interface IMpVentaCreador
    {
        MpVentaCreada Crear(int idEmpresa, MpVentaSnapshot snapshot);
    }

    // Lo que pide el POS para cobrar con un Point.
    public sealed class MpCrearCobroPedido
    {
        public int IdSucursal { get; set; }
        public int IdPoint { get; set; }
        public int? IdDispositivo { get; set; }
        public int IdUsuario { get; set; }
        public string FormaPago { get; set; } = "";
        public MpVentaSnapshot Snapshot { get; set; } = new MpVentaSnapshot();
    }

    // Lo que ve el POS de un cobro.
    public sealed class MpCobroRespuesta
    {
        public bool Ok { get; set; }
        public int? IdCobro { get; set; }
        public string? Estado { get; set; }
        public decimal Monto { get; set; }
        public int? IdVenta { get; set; }
        public int? IdTitular { get; set; }
        public string Mensaje { get; set; } = "";
        // Termino: con venta (aprobado) o sin cobrar (rechazado, cancelado, vencido). El POS deja de consultar.
        public bool Final { get; set; }
        // Sin cobrar: el POS vuelve a las formas de pago con el carrito intacto.
        public bool VolverAFormaPago { get; set; }
        // La orden sigue sin llegar al Point despues de 30 s (Point apagado o sin internet).
        public bool SinTomar { get; set; }
        // Se pidio cancelar una orden que el Point ya mostraba: falta que el aparato la confirme.
        public bool CancelacionPendiente { get; set; }
        // El Point tiene otra orden abierta (de otra venta o una prueba): el POS ofrece cancelarla.
        public bool PointOcupado { get; set; }
        public int? IdCobroOcupado { get; set; }
        // Quien mando el cobro que ocupa el Point y cuando (el controller arma el cartel con el nombre del cajero).
        public int? IdUsuarioOcupado { get; set; }
        public DateTime? OcupadoDesdeUtc { get; set; }
        public decimal MontoOcupado { get; set; }
        // La venta ya existia (reintento de un carrito ya cobrado).
        public bool YaRegistrada { get; set; }

        public static MpCobroRespuesta Error(string mensaje) => new MpCobroRespuesta { Ok = false, Mensaje = mensaje };
    }

    public sealed class MpCobroPosService
    {
        // La orden vence en Mercado Pago a los 15 min (default de PDV): pasado eso el Point ya no la cobra.
        public static readonly TimeSpan VencimientoOrden = TimeSpan.FromMinutes(15);
        // Si la orden sigue "created" pasado esto, el Point no la tomo (apagado, sin internet o no reiniciado).
        public static readonly TimeSpan EsperaPointToma = TimeSpan.FromSeconds(30);
        // El POS consulta cada ~2 s; a Mercado Pago se le pregunta como mucho cada 5 s por cobro.
        public static readonly TimeSpan IntervaloConsultaMp = TimeSpan.FromSeconds(5);
        // Si la orden no se pudo crear (Mercado Pago no respondio) se reintenta con la misma clave hasta este tiempo.
        public static readonly TimeSpan ReintentoCreacion = TimeSpan.FromMinutes(2);
        public const string DescripcionOrden = "Venta CarniSys";

        private static readonly string[] EstadosAbiertos = { Entidades.MpCobro.EstadoCreada, Entidades.MpCobro.EstadoEnPoint, Entidades.MpCobro.EstadoAccionRequerida };

        private readonly int _idEmpresa;
        private readonly Contratos.IMpPointRepository _points;
        private readonly Contratos.IMpCobroRepository _cobros;
        private readonly IMercadoPagoPointApi _api;
        private readonly Func<int, CancellationToken, Task<string>> _token;
        private readonly IMpVentaCreador _ventas;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger _log;
        private readonly Func<DateTime> _ahoraUtc;

        public MpCobroPosService(int idEmpresa, Contratos.IMpPointRepository points, Contratos.IMpCobroRepository cobros,
                                 IMercadoPagoPointApi api, Func<int, CancellationToken, Task<string>> token,
                                 IMpVentaCreador ventas, IMpAvisoAdmins aviso, ILogger log, Func<DateTime>? ahoraUtc = null)
        {
            _idEmpresa = idEmpresa;
            _points = points;
            _cobros = cobros;
            _api = api;
            _token = token;
            _ventas = ventas;
            _aviso = aviso;
            _log = log;
            _ahoraUtc = ahoraUtc ?? (() => DateTime.UtcNow);
        }

        // ================================================================== reglas puras

        // Monto que va al Point: el total del servidor redondeado a centavos (nunca un monto mandado por la PC).
        public static decimal MontoCobro(double importeVenta) => Math.Round((decimal)importeVenta, 2, MidpointRounding.AwayFromZero);

        // "cs-{empresa}-{id}" -> (empresa, id). null si no es una referencia de CarniSys.
        public static (int IdEmpresa, int IdCobro)? LeerReferencia(string? referencia)
        {
            if (string.IsNullOrEmpty(referencia) || !referencia.StartsWith("cs-", StringComparison.Ordinal)) return null;
            var partes = referencia.Split('-');
            if (partes.Length != 3) return null;
            if (!int.TryParse(partes[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int e)) return null;
            if (!int.TryParse(partes[2], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int c)) return null;
            return e > 0 && c > 0 ? (e, c) : null;
        }

        // Estado al que pasa el cobro con la orden que devuelve Mercado Pago. Un "processed" con un monto pagado distinto
        // del cobrado no crea la venta: queda "revisar" (el admin decide). Si Mercado Pago no informa el monto se acepta
        // (el monto de una orden PDV lo fija CarniSys; el Point no lo puede cambiar) y queda anotado en la auditoria.
        public static string? EstadoSegunOrden(MpOrden orden, decimal montoCobro)
        {
            string? estado = MpPointsService.MapearEstadoOrden(orden.Status);
            if (estado == Entidades.MpCobro.EstadoAprobada && orden.MontoPagado.HasValue && orden.MontoPagado.Value != montoCobro)
                return Entidades.MpCobro.EstadoRevisar;
            return estado;
        }

        // Respuesta para el POS segun el estado guardado del cobro.
        public static MpCobroRespuesta Describir(Entidades.MpCobro c, DateTime ahoraUtc)
        {
            var r = new MpCobroRespuesta
            {
                Ok = true,
                IdCobro = c.Id,
                Estado = c.Estado,
                Monto = c.Monto,
                IdVenta = c.IdVenta,
                IdTitular = c.IdTitular
            };
            string monto = c.Monto.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-AR"));
            bool cancelando = c.StatusDetail == MpPointsService.CancelacionPedida;

            switch (c.Estado)
            {
                case Entidades.MpCobro.EstadoCreada:
                    r.SinTomar = ahoraUtc - c.CreadoUtc > EsperaPointToma;
                    r.Mensaje = string.IsNullOrEmpty(c.MpOrderId)
                        ? "Mercado Pago no respondió todavía. Reintentando…"
                        : r.SinTomar
                            ? "El Point no tomó el cobro. Revisá que esté prendido y con internet, o cancelá y cobrá de otra forma."
                            : "Enviando $ " + monto + " al Point…";
                    break;
                case Entidades.MpCobro.EstadoEnPoint:
                    r.CancelacionPendiente = cancelando;
                    r.Mensaje = cancelando
                        ? "Cancelación pedida: confirmala en el Point (no pagues)."
                        : "Esperando el pago en el Point: $ " + monto;
                    break;
                case Entidades.MpCobro.EstadoAccionRequerida:
                    r.Mensaje = "El Point pide una acción: revisá el aparato.";
                    break;
                case Entidades.MpCobro.EstadoAprobada:
                    if (c.IdVenta.HasValue)
                    {
                        r.Final = true;
                        r.Mensaje = "Pago aprobado.";
                    }
                    else
                    {
                        // Pagado pero sin venta todavia: NO se vuelve a cobrar. Se reintenta solo (y desde Verificar).
                        r.Mensaje = string.IsNullOrEmpty(c.ErrorVenta)
                            ? "Pago aprobado. Registrando la venta…"
                            : "El pago se aprobó pero no se pudo registrar la venta: " + c.ErrorVenta + " No cobres de nuevo: avisá al administrador.";
                    }
                    break;
                case Entidades.MpCobro.EstadoRevisar:
                    r.Final = true;
                    r.Mensaje = "Mercado Pago informó algo distinto de lo esperado (monto u orden). La venta no se registró y quedó para que la revise el administrador. No cobres de nuevo sin consultar.";
                    break;
                case Entidades.MpCobro.EstadoRechazada:
                    r.Final = true;
                    r.VolverAFormaPago = true;
                    r.Mensaje = "El pago fue rechazado en el Point.";
                    break;
                case Entidades.MpCobro.EstadoCancelada:
                    r.Final = true;
                    r.VolverAFormaPago = true;
                    r.Mensaje = "El cobro se canceló. No se cobró nada.";
                    break;
                case Entidades.MpCobro.EstadoVencida:
                    r.Final = true;
                    r.VolverAFormaPago = true;
                    r.Mensaje = "El cobro venció sin pagarse.";
                    break;
                case Entidades.MpCobro.EstadoDevuelta:
                    r.Final = true;
                    r.Mensaje = "El cobro fue devuelto.";
                    break;
                default:
                    r.Final = true;
                    r.Mensaje = "Estado del cobro: " + c.Estado;
                    break;
            }
            return r;
        }

        // ================================================================== crear

        public async Task<MpCobroRespuesta> CrearAsync(MpCrearCobroPedido pedido, CancellationToken ct)
        {
            if (pedido == null) throw new ArgumentNullException(nameof(pedido));
            if (!MpPosPoints.FormaVaAlPoint(pedido.FormaPago)) return MpCobroRespuesta.Error("Esa forma de pago no se cobra con el Point.");
            if (pedido.Snapshot.Total <= 0m) return MpCobroRespuesta.Error("El total de la venta tiene que ser mayor a cero.");

            var point = _points.Obtener(pedido.IdPoint);
            if (point == null || !point.Activo || !point.Vinculado)
                return MpCobroRespuesta.Error("Ese Point no está disponible. Elegí otro o cobrá de otra forma.");
            if (!point.EnModoPdv)
                return MpCobroRespuesta.Error("Ese Point no está en modo integrado. Un administrador tiene que activarlo.");
            if (point.IdSucursal != pedido.IdSucursal)
                return MpCobroRespuesta.Error("Ese Point es de otra sucursal.");

            string clientId = pedido.Snapshot.ClientId.ToString();

            // Doble clic / reintento del mismo carrito: se devuelve el cobro que ya existe.
            var previo = _cobros.ObtenerPorClientId(clientId);
            if (previo != null && (previo.Abierto || previo.Estado == Entidades.MpCobro.EstadoAccionRequerida
                                   || previo.Estado == Entidades.MpCobro.EstadoAprobada || previo.Estado == Entidades.MpCobro.EstadoRevisar))
            {
                var r = await ProcesarAsync(previo.Id, "pos", pedido.IdUsuario, ct, forzarConsulta: false);
                r.YaRegistrada = r.IdVenta.HasValue;
                return r;
            }

            // Una orden abierta por Point: si hay una, primero se actualiza (pudo terminar sin que nadie se entere).
            var abierto = _cobros.ObtenerAbiertoDePoint(point.Id);
            if (abierto != null)
            {
                if (abierto.Modo == Entidades.MpCobro.ModoIntegrado)
                    await ProcesarAsync(abierto.Id, "consulta", pedido.IdUsuario, ct, forzarConsulta: true);
                else
                    await MpPointsService.CerrarPruebaColgadaAsync(abierto, _cobros, _api, _token, _ahoraUtc(), pedido.IdUsuario, ct);
                abierto = _cobros.ObtenerAbiertoDePoint(point.Id);
                if (abierto != null) return Ocupado(abierto);
            }

            var cobro = new Entidades.MpCobro
            {
                IdEmpresa = _idEmpresa,
                IdSucursal = pedido.IdSucursal,
                IdTitular = point.IdTitular,
                IdPoint = point.Id,
                IdDispositivo = pedido.IdDispositivo,
                IdUsuario = pedido.IdUsuario,
                Modo = Entidades.MpCobro.ModoIntegrado,
                Monto = pedido.Snapshot.Total,
                FormaPago = pedido.FormaPago,
                Estado = Entidades.MpCobro.EstadoCreada,
                ExpiraUtc = _ahoraUtc().Add(VencimientoOrden),
                IdempotencyKey = Guid.NewGuid(),
                Snapshot = pedido.Snapshot.AJson(),
                ClientIdVenta = clientId
            };
            if (!_cobros.TryCrear(cobro, out int idCobro))
            {
                // Otra PC creo una orden en este Point al mismo tiempo.
                var otro = _cobros.ObtenerAbiertoDePoint(point.Id);
                return otro != null ? Ocupado(otro) : MpCobroRespuesta.Error("El Point está ocupado con otro cobro. Probá de nuevo.");
            }

            var creado = _cobros.Obtener(idCobro)!;
            _log.LogInformation("Mercado Pago: cobro {IdCobro} creado (Point {IdPoint}, empresa {IdEmpresa}).", idCobro, point.Id, _idEmpresa);
            await EnviarOrdenAsync(creado, point, pedido.IdUsuario, ct);
            return Describir(_cobros.Obtener(idCobro)!, _ahoraUtc());
        }

        private MpCobroRespuesta Ocupado(Entidades.MpCobro abierto)
        {
            bool integrado = abierto.Modo == Entidades.MpCobro.ModoIntegrado;
            return new MpCobroRespuesta
            {
                Ok = false,
                PointOcupado = true,
                IdCobroOcupado = integrado ? abierto.Id : (int?)null,
                IdUsuarioOcupado = integrado ? abierto.IdUsuario : (int?)null,
                OcupadoDesdeUtc = integrado ? abierto.CreadoUtc : (DateTime?)null,
                MontoOcupado = abierto.Monto,
                Mensaje = integrado
                    ? MensajeOcupado(abierto.Monto, null, false, _ahoraUtc() - abierto.CreadoUtc)
                    : "El Point está haciendo una prueba de $1. Esperá a que termine."
            };
        }

        // Cartel del Point ocupado: de quien es el cobro pendiente y hace cuanto se mando, para que el cajero no le cancele
        // la venta a un companero que esta cobrando (2026-12-16). cajero null = nombre desconocido.
        public static string MensajeOcupado(decimal monto, string? cajero, bool esDelMismoUsuario, TimeSpan hace)
        {
            string importe = "$ " + monto.ToString("N2", System.Globalization.CultureInfo.GetCultureInfo("es-AR"));
            string deQuien = esDelMismoUsuario ? " tuyo" : string.IsNullOrWhiteSpace(cajero) ? "" : " de " + cajero.Trim();
            string texto = "Hay un cobro pendiente en este Point: " + importe + deQuien + ", enviado " + HaceCuanto(hace) + ".";
            if (!esDelMismoUsuario && !string.IsNullOrWhiteSpace(cajero))
                texto += " Si " + cajero.Trim() + " está cobrando, no lo canceles.";
            return texto + " ¿Lo cancelás?";
        }

        // "recién", "hace 40 segundos", "hace 3 minutos", "hace 1 hora".
        public static string HaceCuanto(TimeSpan hace)
        {
            if (hace < TimeSpan.FromSeconds(5)) return "recién";
            if (hace < TimeSpan.FromMinutes(1)) return "hace " + (int)hace.TotalSeconds + " segundos";
            if (hace < TimeSpan.FromHours(1))
            {
                int minutos = (int)hace.TotalMinutes;
                return "hace " + minutos + (minutos == 1 ? " minuto" : " minutos");
            }
            int horas = (int)hace.TotalHours;
            return "hace " + horas + (horas == 1 ? " hora" : " horas");
        }

        // Manda la orden a Mercado Pago (o la reintenta con la misma clave de idempotencia: si la primera llego, Mercado
        // Pago devuelve esa misma orden y no crea otra).
        private async Task EnviarOrdenAsync(Entidades.MpCobro cobro, Entidades.MpPoint point, int? idUsuario, CancellationToken ct)
        {
            string token;
            try
            {
                token = await _token(cobro.IdTitular, ct);
            }
            catch (MpCuentaNoDisponibleException ex)
            {
                _cobros.CambiarSiEstado(cobro.Id, new[] { Entidades.MpCobro.EstadoCreada },
                    CambioSimple(Entidades.MpCobro.EstadoCancelada, "pos", idUsuario, "No se envio: " + ex.Message));
                return;
            }

            var r = await _api.CrearOrdenAsync(token, new MpOrdenPointPedido
            {
                ExternalReference = cobro.ExternalReference ?? "",
                Monto = cobro.Monto,
                TerminalId = point.TerminalIdMp ?? "",
                Descripcion = DescripcionOrden,
                Vencimiento = VencimientoOrden,
                TipoMedio = MpPosPoints.TipoPagoMp(cobro.FormaPago),
                ImprimirTicket = true
            }, cobro.IdempotencyKey, ct);

            if (r.Ok && r.Valor != null)
            {
                _cobros.GuardarOrden(cobro.Id, r.Valor.Id);
                return;
            }

            if (r.Fallo == MpApiFallo.Transitorio)
            {
                // Queda "creada" sin orden: la consulta siguiente la reintenta con la misma clave.
                _log.LogWarning("Mercado Pago: no respondio al crear la orden del cobro {IdCobro} (HTTP {Status}).", cobro.Id, r.StatusHttp);
                return;
            }

            // Rechazo (o token invalido): no hay orden en el Point.
            string detalle = "Mercado Pago rechazo la orden" + (string.IsNullOrEmpty(r.Codigo) ? "" : " (" + r.Codigo + ")") + ": "
                             + MpPointsService.MensajeError(r, "cobro");
            _cobros.CambiarSiEstado(cobro.Id, new[] { Entidades.MpCobro.EstadoCreada },
                CambioSimple(Entidades.MpCobro.EstadoCancelada, "pos", idUsuario, detalle));
            _log.LogWarning("Mercado Pago: orden rechazada para el cobro {IdCobro} (HTTP {Status}, {Codigo}).", cobro.Id, r.StatusHttp, r.Codigo);
        }

        // ================================================================== procesar (unico camino)

        // Trae el estado de la orden, actualiza el cobro y, si se aprobo, crea la venta. forzarConsulta = false respeta el
        // intervalo minimo entre consultas a Mercado Pago (el POS pregunta cada 2 s; el aviso puede haber llegado antes).
        public async Task<MpCobroRespuesta> ProcesarAsync(int idCobro, string origen, int? idUsuario, CancellationToken ct, bool forzarConsulta = true)
        {
            var c = _cobros.Obtener(idCobro);
            if (c == null) return MpCobroRespuesta.Error("El cobro no existe.");
            if (c.Modo != Entidades.MpCobro.ModoIntegrado) return Describir(c, _ahoraUtc());

            bool pendienteVenta = c.Estado == Entidades.MpCobro.EstadoAprobada && !c.IdVenta.HasValue;
            bool abierto = c.Abierto || c.Estado == Entidades.MpCobro.EstadoAccionRequerida;
            if (!abierto && !pendienteVenta) return Describir(c, _ahoraUtc());

            DateTime ahora = _ahoraUtc();
            DateTime ultima = c.UltimaConsultaMpUtc ?? c.CreadoUtc;
            bool tocaConsultar = forzarConsulta || ahora - ultima >= IntervaloConsultaMp;

            if (abierto && tocaConsultar)
                await ConsultarOrdenAsync(c, origen, idUsuario, ct);

            c = _cobros.Obtener(idCobro)!;
            if (c.Estado == Entidades.MpCobro.EstadoAprobada && !c.IdVenta.HasValue)
                CrearVenta(c, origen, idUsuario);

            return Describir(_cobros.Obtener(idCobro)!, _ahoraUtc());
        }

        private async Task ConsultarOrdenAsync(Entidades.MpCobro c, string origen, int? idUsuario, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(c.MpOrderId))
            {
                // La orden no llego a crearse (Mercado Pago no respondio): se reintenta con la misma clave un rato.
                if (_ahoraUtc() - c.CreadoUtc > ReintentoCreacion)
                {
                    _cobros.CambiarSiEstado(c.Id, new[] { Entidades.MpCobro.EstadoCreada },
                        CambioSimple(Entidades.MpCobro.EstadoCancelada, origen, idUsuario, "Mercado Pago no respondio al crear la orden"));
                    return;
                }
                var point = c.IdPoint.HasValue ? _points.Obtener(c.IdPoint.Value) : null;
                if (point != null) await EnviarOrdenAsync(c, point, idUsuario, ct);
                return;
            }

            string token;
            try
            {
                token = await _token(c.IdTitular, ct);
            }
            catch (MpCuentaNoDisponibleException ex)
            {
                // Sin token no se puede consultar; el cobro queda como esta (el aviso o la conciliacion lo resuelven).
                _log.LogWarning("Mercado Pago: sin token para consultar el cobro {IdCobro}: {Motivo}", c.Id, ex.Message);
                return;
            }

            var r = await _api.ObtenerOrdenAsync(token, c.MpOrderId!, ct);
            if (!r.Ok || r.Valor == null)
            {
                if (r.Fallo == MpApiFallo.Rechazado && (r.StatusHttp == 404 || r.StatusHttp == 403))
                {
                    // La orden no es de la cuenta de este titular: no se toca la venta, lo revisa el admin.
                    if (_cobros.CambiarSiEstado(c.Id, EstadosAbiertos,
                        CambioSimple(Entidades.MpCobro.EstadoRevisar, origen, idUsuario, "La orden no aparece en la cuenta del titular (HTTP " + r.StatusHttp + ")")))
                        _aviso.AvisarCobroARevisar(_idEmpresa, c.Id, "La orden del cobro n.º " + c.Id + " no aparece en la cuenta de Mercado Pago del titular.");
                }
                else
                {
                    _cobros.RegistrarConsulta(c.Id);
                }
                return;
            }

            var orden = r.Valor;
            // Se anota la consulta (sin fila de auditoria, para no llenarla cada 5 s): marca el intervalo minimo.
            _cobros.RegistrarConsulta(c.Id);

            string? nuevo = EstadoSegunOrden(orden, c.Monto);
            if (nuevo == null)
                _log.LogWarning("Mercado Pago: estado de orden desconocido en el cobro {IdCobro}.", c.Id);
            if (nuevo == null || nuevo == c.Estado) return;

            string? detalle = null;
            if (nuevo == Entidades.MpCobro.EstadoRevisar)
                detalle = "Monto aprobado " + orden.MontoPagado + " distinto del cobrado " + c.Monto;
            else if (nuevo == Entidades.MpCobro.EstadoAprobada && !orden.MontoPagado.HasValue)
                detalle = "Mercado Pago no informo el monto pagado; se tomo el de la orden";

            // Condicionado al estado leido: si otro camino (aviso, otra PC) ya lo cambio, no se pisa.
            bool cambio = _cobros.CambiarSiEstado(c.Id, new[] { c.Estado }, Cambio(nuevo, origen, idUsuario, detalle, orden));
            if (cambio && nuevo == Entidades.MpCobro.EstadoRevisar)
                _aviso.AvisarCobroARevisar(_idEmpresa, c.Id, "Mercado Pago aprobó un monto distinto del cobrado (cobro n.º " + c.Id + ").");
        }

        // Crea la venta del cobro aprobado desde el snapshot. Si falla, el cobro queda aprobado sin venta con el motivo
        // (se reintenta en la proxima consulta o desde la pantalla de cobros) y se avisa al admin una sola vez.
        private void CrearVenta(Entidades.MpCobro c, string origen, int? idUsuario)
        {
            try
            {
                var snapshot = MpVentaSnapshot.DesdeJson(c.Snapshot)
                               ?? throw new InvalidOperationException("El cobro no tiene los datos de la venta.");
                var creada = _ventas.Crear(_idEmpresa, snapshot);
                _cobros.AsignarVenta(c.Id, creada.IdVenta, origen, idUsuario, creada.CajaCerrada);
                _log.LogInformation("Mercado Pago: venta {IdVenta} creada para el cobro {IdCobro}{Caja}.", creada.IdVenta, c.Id,
                    creada.CajaCerrada ? " (caja ya cerrada)" : "");
            }
            catch (Exception ex)
            {
                string motivo = ex.GetBaseException().Message;
                if (motivo.Length > 300) motivo = motivo.Substring(0, 300);
                bool primeraVez = string.IsNullOrEmpty(c.ErrorVenta);
                _cobros.GuardarErrorVenta(c.Id, motivo, origen);
                // Marca el intento: la consulta de respaldo espera un rato antes de reintentar.
                _cobros.RegistrarConsulta(c.Id);
                _log.LogError(ex, "Mercado Pago: el cobro {IdCobro} se aprobo pero no se pudo crear la venta.", c.Id);
                if (primeraVez)
                    _aviso.AvisarCobroARevisar(_idEmpresa, c.Id, "Se cobró con el Point pero no se pudo registrar la venta (cobro n.º " + c.Id + "): " + motivo);
            }
        }

        // ================================================================== cancelar

        public async Task<MpCobroRespuesta> CancelarAsync(int idCobro, int idUsuario, CancellationToken ct)
        {
            var c = _cobros.Obtener(idCobro);
            if (c == null || c.Modo != Entidades.MpCobro.ModoIntegrado) return MpCobroRespuesta.Error("El cobro no existe.");
            if (!(c.Abierto || c.Estado == Entidades.MpCobro.EstadoAccionRequerida)) return Describir(c, _ahoraUtc());

            if (string.IsNullOrEmpty(c.MpOrderId))
            {
                _cobros.CambiarSiEstado(c.Id, EstadosAbiertos,
                    CambioSimple(Entidades.MpCobro.EstadoCancelada, "pos", idUsuario, "Cancelado antes de llegar a Mercado Pago"));
                return Describir(_cobros.Obtener(idCobro)!, _ahoraUtc());
            }

            string token;
            try
            {
                token = await _token(c.IdTitular, ct);
            }
            catch (MpCuentaNoDisponibleException ex)
            {
                return MpCobroRespuesta.Error(ex.Message + " Cancelá el cobro en el Point (sin pagar).");
            }

            // Primero se mira si la orden ya esta en el Point: ahi hace falta el header que lo permite.
            var actual = await _api.ObtenerOrdenAsync(token, c.MpOrderId!, ct);
            if (actual.Ok && actual.Valor != null && actual.Valor.Status != "created" && actual.Valor.Status != "at_terminal")
            {
                // Ya termino (pagada, vencida...): se procesa en vez de cancelar.
                return await ProcesarAsync(idCobro, "pos", idUsuario, ct);
            }
            bool enPoint = actual.Ok && actual.Valor?.Status == "at_terminal";

            var r = await _api.CancelarOrdenAsync(token, c.MpOrderId!, enPoint, Guid.NewGuid(), ct);
            if (r.Ok)
            {
                if (r.StatusHttp == 202 || r.Valor?.Status == "at_terminal")
                {
                    // Pendiente del aparato: se anota para no volver a pedirla; el POS sigue consultando.
                    var cambio = Cambio(Entidades.MpCobro.EstadoEnPoint, "pos", idUsuario, "Cancelacion pedida (pendiente del Point)", r.Valor);
                    cambio.StatusDetail = MpPointsService.CancelacionPedida;
                    _cobros.CambiarSiEstado(c.Id, EstadosAbiertos, cambio);
                }
                else
                {
                    _cobros.CambiarSiEstado(c.Id, EstadosAbiertos,
                        Cambio(Entidades.MpCobro.EstadoCancelada, "pos", idUsuario, "Cancelado desde el POS", r.Valor));
                }
                return Describir(_cobros.Obtener(idCobro)!, _ahoraUtc());
            }

            if (r.Codigo == "order_already_canceled" || r.Codigo == "cannot_cancel_order")
                return await ProcesarAsync(idCobro, "pos", idUsuario, ct);

            var resp = Describir(_cobros.Obtener(idCobro)!, _ahoraUtc());
            resp.Ok = false;
            resp.Mensaje = MpPointsService.MensajeError(r, "pedido de cancelación");
            return resp;
        }

        // ================================================================== cobro manual

        // "Ingresé el cobro manualmente": la venta ya se guardo por el camino de siempre; se registra el cobro para la
        // conciliacion. idPoint: el elegido en el POS, o el predeterminado de la PC, o null (titular activo).
        public int? RegistrarManual(int idSucursal, int idTitular, int? idPoint, int? idDispositivo, int idUsuario,
                                    string formaPago, decimal monto, int idVenta, string? nroOperacion)
        {
            if (!MpPosPoints.FormaVaAlPoint(formaPago) || monto <= 0m) return null;
            string? nro = string.IsNullOrWhiteSpace(nroOperacion) ? null : nroOperacion.Trim();
            if (nro != null && nro.Length > 40) nro = nro.Substring(0, 40);

            var cobro = new Entidades.MpCobro
            {
                IdEmpresa = _idEmpresa,
                IdSucursal = idSucursal,
                IdTitular = idTitular,
                IdPoint = idPoint,
                IdDispositivo = idDispositivo,
                IdUsuario = idUsuario,
                Modo = Entidades.MpCobro.ModoManual,
                Monto = monto,
                FormaPago = formaPago,
                Estado = Entidades.MpCobro.EstadoManual,
                IdempotencyKey = Guid.NewGuid(),
                Snapshot = "{}",
                NroOperacionManual = nro,
                IdVenta = idVenta
            };
            return _cobros.TryCrear(cobro, out int id) ? id : (int?)null;
        }

        // ================================================================== auxiliares

        private static Entidades.MpCobroCambio CambioSimple(string estado, string origen, int? idUsuario, string? detalle) =>
            new Entidades.MpCobroCambio { EstadoNuevo = estado, Origen = origen, IdUsuario = idUsuario, Detalle = detalle };

        private static Entidades.MpCobroCambio Cambio(string estado, string origen, int? idUsuario, string? detalle, MpOrden? orden)
        {
            string? ultimos4 = orden?.Ultimos4;
            if (ultimos4 != null && ultimos4.Length > 4) ultimos4 = ultimos4.Substring(ultimos4.Length - 4);
            return new Entidades.MpCobroCambio
            {
                EstadoNuevo = estado,
                StatusDetail = orden?.PaymentStatusDetail ?? orden?.StatusDetail,
                PaymentIdMp = orden?.PaymentId,
                MontoAprobado = orden?.Status == "processed" ? orden.MontoPagado : null,
                TarjetaMarca = orden?.Marca,
                TarjetaUltimos4 = ultimos4,
                Cuotas = orden?.Cuotas,
                Origen = origen,
                IdUsuario = idUsuario,
                Detalle = detalle
            };
        }
    }
}
