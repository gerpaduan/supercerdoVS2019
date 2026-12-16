// Alta y gestion de los Points de un titular y prueba de $1. Etapa 2 de Mercado Pago Point por titular (2026-12-15) --
// detalle y flujo en docs/03-modulos/mercadopago-point.md (seccion "Points").
//
// Reglas (plan aprobado 2026-12-15 + doc verificada, seccion 2 y 8):
//  - Un Point ya cargado en otro titular se rechaza; se puede MOVER con confirmacion, si no tiene orden abierta y si el
//    aparato aparece en la cuenta de Mercado Pago del titular destino (no se confia en el formulario).
//  - Sin sucursal y caja de Mercado Pago el Point no se puede usar integrado. CarniSys crea la sucursal (con la direccion
//    que carga el admin) y una caja por Point; la terminal se vincula a la caja SOLO desde la app de Mercado Pago.
//  - Activar = modo PDV por API + aviso de reiniciar el aparato.
//  - Prueba de $1: solo admin, bloqueada si el Point tiene una orden abierta; cuando el Point la muestra se cancela sola.
//    Si igual se paga, la devolucion la confirma el admin.
// La logica de decision es estatica y pura (tests en WebCore.Tests/MercadoPagoPointsTests.cs).

using System.Text.RegularExpressions;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpOperacion
    {
        public bool Ok { get; init; }
        public string Mensaje { get; init; } = "";
        public static MpOperacion Bien(string mensaje) => new() { Ok = true, Mensaje = mensaje };
        public static MpOperacion Mal(string mensaje) => new() { Ok = false, Mensaje = mensaje };
    }

    public enum MpTerminalSituacion { Nueva, DeEsteTitular, DeOtroTitular }

    public sealed class MpTerminalImportable
    {
        public MpTerminal Terminal { get; init; } = new();
        public MpTerminalSituacion Situacion { get; init; }
        public Entidades.MpPoint? Existente { get; init; }
        // Sucursal de CarniSys deducida por la sucursal de Mercado Pago (si la creo CarniSys).
        public int? IdSucursalSugerida { get; init; }
    }

    public enum MpAccionPrueba { Esperar, CancelarEnPoint, CancelarSinTomar, Cobrada, Terminada }

    public sealed class MpEstadoPrueba
    {
        public int IdCobro { get; init; }
        public string Estado { get; init; } = "";
        public bool Final { get; init; }
        public bool Exitosa { get; init; }
        public bool PuedeDevolver { get; init; }
        public string Mensaje { get; init; } = "";
    }

    public sealed class MpPointsService
    {
        public const decimal MontoPrueba = 1.00m;
        // La orden de prueba vence sola a los 2 minutos (la API admite de 30 s a 3 h).
        public static readonly TimeSpan VencimientoPrueba = TimeSpan.FromMinutes(2);
        // Si la orden sigue "creada" pasado este tiempo, el Point no la tomo (apagado, sin red o no esta en modo PDV).
        public static readonly TimeSpan EsperaPointToma = TimeSpan.FromSeconds(30);
        // La pantalla de Points es la unica que cierra una prueba. Si se salio de ella antes de que terminara, el cobro
        // quedaba abierto para siempre y el Point bloqueado tambien para vender (visto probando, 2026-12-16). Pasado el
        // vencimiento de la orden mas este margen, se cierra desde donde moleste.
        public static readonly TimeSpan MargenPruebaColgada = TimeSpan.FromSeconds(30);
        // status_detail del pago cuando ya se pidio cancelar una orden que esta en el Point (respuesta 202).
        public const string CancelacionPedida = "cancellation_requested";
        public const int MaxAlias = 60;

        private readonly int _idEmpresa;
        private readonly Contratos.IMpCuentaRepository _cuentas;
        private readonly Contratos.IMpPointRepository _points;
        private readonly Contratos.IMpCobroRepository _cobros;
        private readonly IMercadoPagoPointApi _api;
        private readonly Func<int, CancellationToken, Task<string>> _token;
        private readonly ILogger _log;
        private readonly Func<DateTime> _ahoraUtc;

        // token: access token en claro del titular (MpTokenService.ObtenerAccessTokenAsync); lanza
        // MpCuentaNoDisponibleException si la cuenta no sirve.
        public MpPointsService(int idEmpresa, Contratos.IMpCuentaRepository cuentas, Contratos.IMpPointRepository points,
                               Contratos.IMpCobroRepository cobros, IMercadoPagoPointApi api,
                               Func<int, CancellationToken, Task<string>> token, ILogger log, Func<DateTime>? ahoraUtc = null)
        {
            _idEmpresa = idEmpresa;
            _cuentas = cuentas;
            _points = points;
            _cobros = cobros;
            _api = api;
            _token = token;
            _log = log;
            _ahoraUtc = ahoraUtc ?? (() => DateTime.UtcNow);
        }

        // ================================================================== reglas puras

        // Estado de la orden de Mercado Pago -> estado propio de mp_cobros. null = valor desconocido (no se toca nada).
        // Servicio para la empresa de la sesion, con el token de cada titular (lo renueva si hace falta). null si el
        // ambiente no es Postgres o falta la clave de cifrado. Lo usan Points y el asistente (etapa 4).
        public static MpPointsService? ParaEmpresa(Utilidades.IEmpresaContext empresa, IMercadoPagoOAuthClient oauth,
                                                   IMercadoPagoPointApi api, IMpAvisoAdmins aviso, ILogger log)
        {
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(empresa);
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(empresa);
            var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(empresa);
            var cipher = MpTokenCipher.DesdeEntorno();
            if (cuentas == null || points == null || cobros == null || cipher == null) return null;
            var tokens = new MpTokenService(oauth, cipher, aviso, log);
            return new MpPointsService(empresa.IdEmpresa, cuentas, points, cobros, api,
                                       (idTitular, ct) => tokens.ObtenerAccessTokenAsync(cuentas, idTitular, ct), log);
        }

        public static string? MapearEstadoOrden(string? status) => status switch
        {
            "created" => Entidades.MpCobro.EstadoCreada,
            "at_terminal" => Entidades.MpCobro.EstadoEnPoint,
            "processed" => Entidades.MpCobro.EstadoAprobada,
            "canceled" => Entidades.MpCobro.EstadoCancelada,
            "expired" => Entidades.MpCobro.EstadoVencida,
            "failed" => Entidades.MpCobro.EstadoRechazada,
            "refunded" => Entidades.MpCobro.EstadoDevuelta,
            "action_required" => Entidades.MpCobro.EstadoAccionRequerida,
            _ => null
        };

        // Que hacer con la prueba segun la orden que devuelve Mercado Pago.
        // cancelacionPedida: ya se pidio cancelar la orden que esta en el Point (202); no se vuelve a pedir.
        public static MpAccionPrueba DecidirPrueba(MpOrden orden, DateTime creadoUtc, DateTime ahoraUtc, bool cancelacionPedida)
        {
            switch (orden.Status)
            {
                case "created":
                    return ahoraUtc - creadoUtc > EsperaPointToma ? MpAccionPrueba.CancelarSinTomar : MpAccionPrueba.Esperar;
                case "at_terminal":
                    // El Point ya muestra el monto: eso es la prueba. Se cancela una sola vez; despues se espera la
                    // confirmacion del aparato.
                    return cancelacionPedida || orden.PaymentStatusDetail == CancelacionPedida ? MpAccionPrueba.Esperar : MpAccionPrueba.CancelarEnPoint;
                case "processed":
                    return MpAccionPrueba.Cobrada;
                case "canceled":
                case "expired":
                case "failed":
                case "refunded":
                    return MpAccionPrueba.Terminada;
                default:
                    // action_required o un valor nuevo: no se decide nada, se sigue mirando.
                    return MpAccionPrueba.Esperar;
            }
        }

        // Terminales de la cuenta del titular cruzadas con los Points ya cargados en la empresa.
        public static List<MpTerminalImportable> Clasificar(IEnumerable<MpTerminal> terminales, IEnumerable<Entidades.MpPoint> registrados,
                                                            IEnumerable<Entidades.MpTienda> tiendas, int idTitular)
        {
            var porTerminal = registrados.Where(p => p.Vinculado)
                                         .GroupBy(p => p.TerminalIdMp!, StringComparer.OrdinalIgnoreCase)
                                         .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var tiendaPorStore = tiendas.GroupBy(t => t.StoreIdMp).ToDictionary(g => g.Key, g => g.First().IdSucursal);

            var lista = new List<MpTerminalImportable>();
            foreach (var t in terminales)
            {
                porTerminal.TryGetValue(t.Id, out var existente);
                int? sucursal = t.StoreId != null && tiendaPorStore.TryGetValue(t.StoreId, out int s) ? s : null;
                lista.Add(new MpTerminalImportable
                {
                    Terminal = t,
                    Existente = existente,
                    Situacion = existente == null ? MpTerminalSituacion.Nueva
                              : existente.IdTitular == idTitular ? MpTerminalSituacion.DeEsteTitular
                              : MpTerminalSituacion.DeOtroTitular,
                    IdSucursalSugerida = sucursal
                });
            }
            return lista;
        }

        // external_id propios. Sucursal de MP: hasta 60, alfanumerico; caja: hasta 40, SOLO alfanumerico (referencia).
        public static string ExternalIdTienda(int idEmpresa, int idTitular, int idSucursal) => $"CS{idEmpresa}T{idTitular}S{idSucursal}";
        public static string ExternalIdCaja(int idEmpresa, int idPoint) => $"CS{idEmpresa}P{idPoint}";
        // Clave de idempotencia de la caja derivada del Point: reintentar "Crear caja" no crea dos (dentro de 24 h).
        public static string IdempotenciaCaja(int idEmpresa, int idPoint) => $"cs-caja-{idEmpresa}-{idPoint}";

        // Nombre de caja: hasta 45, alfanumerico con espacios internos, guion y guion bajo (referencia de /v2/pos).
        public static string NombreCaja(string alias)
        {
            string limpio = Regex.Replace(alias ?? "", "[^A-Za-z0-9 _-]", "");
            limpio = Regex.Replace(limpio, " {2,}", " ").Trim();
            if (limpio.Length > 45) limpio = limpio.Substring(0, 45).Trim();
            return limpio.Length == 0 ? "Point" : limpio;
        }

        // Mensaje para el admin segun el error de Mercado Pago (codigos de la referencia oficial).
        public static string MensajeError<T>(MpApiResultado<T> r, string queHacia)
        {
            if (r.Fallo == MpApiFallo.TokenInvalido)
                return "Mercado Pago rechazó la conexión de este titular. Volvé a conectar la cuenta desde Cobros con tarjeta.";
            if (r.Fallo == MpApiFallo.Transitorio)
                return "Mercado Pago no respondió al " + queHacia + ". Probá de nuevo en unos minutos.";
            string? c = r.Codigo;
            if (r.StatusHttp == 412)
                return "Esa caja de Mercado Pago ya tiene otro Point en modo integrado. Cada caja admite un solo Point.";
            return c switch
            {
                "store_pos_not_found" => "El Point no está vinculado a una sucursal y caja de Mercado Pago. Vinculalo con la app de Mercado Pago.",
                "terminal_not_allowed_action" => "Este modelo de Point no admite el modo integrado.",
                "unsupported_site" => "El modo integrado no está disponible para el país de esta cuenta.",
                "pos_already_exists" => "Ya existe una caja con ese identificador en la cuenta de Mercado Pago. Avisá a soporte.",
                "already_queued_order_for_terminal" => "El Point tiene un cobro pendiente. Terminalo o cancelalo en el aparato y probá de nuevo.",
                "minimum_amount_not_met" => "Mercado Pago no acepta un monto tan chico en esta cuenta.",
                "forbidden_checking_terminal_owner" => "Ese Point no pertenece a la cuenta de Mercado Pago de este titular.",
                "cannot_cancel_order" => "Mercado Pago no permitió cancelar la orden desde el sistema. Cancelala en el Point (no pagues).",
                "order_already_canceled" => "La orden ya estaba cancelada.",
                "INVALID_STATE_NAME" or "INVALID_LOCATION" or "INVALID_CITY_NAME" or "INVALID_STREET_NAME" or "INVALID_STREET_NUMBER"
                    => "Mercado Pago no aceptó la dirección (" + c + "). Revisá calle, número, ciudad, provincia y coordenadas.",
                _ => "Mercado Pago rechazó el " + queHacia + (string.IsNullOrEmpty(c) ? "" : " (" + c + ")") + "."
            };
        }

        // ================================================================== Points

        private async Task<(string? Token, string? Error)> TokenAsync(int idTitular, CancellationToken ct)
        {
            try
            {
                return (await _token(idTitular, ct), null);
            }
            catch (MpCuentaNoDisponibleException ex)
            {
                return (null, ex.Message);
            }
        }

        // Terminales de la cuenta de Mercado Pago del titular, clasificadas contra lo cargado.
        public async Task<(List<MpTerminalImportable>? Lista, string? Error)> TraerTerminalesAsync(int idTitular, CancellationToken ct)
        {
            var (token, error) = await TokenAsync(idTitular, ct);
            if (token == null) return (null, error);
            var r = await _api.ListarTerminalesAsync(token, null, ct);
            if (!r.Ok) return (null, MensajeError(r, "pedido de la lista de Points"));
            return (Clasificar(r.Valor!, _points.Listar(), _points.ListarTiendas(idTitular), idTitular), null);
        }

        // Carga un Point que ya existe en la cuenta de Mercado Pago del titular (vinculado desde la app de MP).
        public async Task<MpOperacion> ImportarAsync(int idTitular, string terminalId, string alias, int idSucursal, CancellationToken ct)
        {
            alias = (alias ?? "").Trim();
            if (alias.Length == 0 || alias.Length > MaxAlias) return MpOperacion.Mal("Poné un nombre para el Point (hasta " + MaxAlias + " letras).");

            var (lista, error) = await TraerTerminalesAsync(idTitular, ct);
            if (lista == null) return MpOperacion.Mal(error!);
            // El aparato tiene que estar en la cuenta de ESTE titular: no se confia en lo que manda el formulario.
            var item = lista.FirstOrDefault(i => string.Equals(i.Terminal.Id, terminalId, StringComparison.OrdinalIgnoreCase));
            if (item == null) return MpOperacion.Mal("Ese Point no aparece en la cuenta de Mercado Pago de este titular.");
            if (item.Situacion == MpTerminalSituacion.DeEsteTitular) return MpOperacion.Mal("Ese Point ya está cargado en este titular.");
            if (item.Situacion == MpTerminalSituacion.DeOtroTitular)
                return MpOperacion.Mal("Ese Point ya está cargado en otro titular. Usá \"Mover a este titular\".");

            var point = new Entidades.MpPoint
            {
                IdTitular = idTitular,
                IdSucursal = idSucursal,
                TerminalIdMp = item.Terminal.Id,
                Alias = alias,
                Activo = false,
                ModoOperacion = item.Terminal.OperatingMode,
                StoreIdMp = item.Terminal.StoreId,
                PosIdMp = item.Terminal.PosId,
                ExternalPosIdMp = item.Terminal.ExternalPosId,
                Origen = Entidades.MpPoint.OrigenApi
            };
            point.Id = _points.Crear(point);
            _log.LogInformation("Mercado Pago: Point {IdPoint} cargado desde la cuenta del titular {IdTitular} (empresa {IdEmpresa}).", point.Id, idTitular, _idEmpresa);
            return MpOperacion.Bien("Point \"" + alias + "\" cargado. Activalo para usarlo desde el punto de venta.");
        }

        // Pasa un Point cargado en otro titular a este. Requiere confirmacion en la pantalla (la hace el controller).
        public async Task<MpOperacion> MoverAsync(int idPoint, int idTitularDestino, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (point.IdTitular == idTitularDestino) return MpOperacion.Mal("El Point ya es de este titular.");
            if (_cobros.ObtenerAbiertoDePoint(idPoint) != null)
                return MpOperacion.Mal("El Point tiene un cobro en curso. Esperá a que termine o cancelalo antes de moverlo.");

            var (lista, error) = await TraerTerminalesAsync(idTitularDestino, ct);
            if (lista == null) return MpOperacion.Mal(error!);
            var item = lista.FirstOrDefault(i => string.Equals(i.Terminal.Id, point.TerminalIdMp, StringComparison.OrdinalIgnoreCase));
            if (item == null)
                return MpOperacion.Mal("El Point no aparece en la cuenta de Mercado Pago de este titular. Primero vinculalo a esa cuenta con la app de Mercado Pago.");

            int anterior = point.IdTitular;
            point.IdTitular = idTitularDestino;
            point.StoreIdMp = item.Terminal.StoreId;
            point.PosIdMp = item.Terminal.PosId;
            point.ExternalPosIdMp = item.Terminal.ExternalPosId;
            point.ModoOperacion = item.Terminal.OperatingMode;
            // Cambia la cuenta que cobra: se desactiva hasta que el admin lo vuelva a activar y probar.
            point.Activo = false;
            point.UltimaPruebaUtc = null;
            point.UltimaPruebaResultado = null;
            _points.Actualizar(point);
            _log.LogInformation("Mercado Pago: Point {IdPoint} movido del titular {Anterior} al {Nuevo} (empresa {IdEmpresa}).", idPoint, anterior, idTitularDestino, _idEmpresa);
            return MpOperacion.Bien("Point \"" + point.Alias + "\" movido a este titular. Activalo y probalo de nuevo.");
        }

        // Crea la sucursal de Mercado Pago del titular para una sucursal de CarniSys.
        public async Task<MpOperacion> CrearTiendaAsync(int idTitular, int idSucursal, string nombreSucursal, MpTiendaPedido datos, int idUsuario, CancellationToken ct)
        {
            if (_points.ObtenerTienda(idTitular, idSucursal) != null)
                return MpOperacion.Mal("Esta sucursal ya tiene su sucursal de Mercado Pago.");
            var cuenta = _cuentas.Obtener(idTitular);
            if (cuenta == null || string.IsNullOrEmpty(cuenta.MpUserId))
                return MpOperacion.Mal("Primero conectá la cuenta de Mercado Pago de este titular.");

            var (token, error) = await TokenAsync(idTitular, ct);
            if (token == null) return MpOperacion.Mal(error!);

            var pedido = new MpTiendaPedido
            {
                Nombre = nombreSucursal,
                ExternalId = ExternalIdTienda(_idEmpresa, idTitular, idSucursal),
                Calle = datos.Calle,
                Numero = datos.Numero,
                Ciudad = datos.Ciudad,
                Provincia = datos.Provincia,
                Latitud = datos.Latitud,
                Longitud = datos.Longitud,
                Referencia = datos.Referencia
            };
            var r = await _api.CrearTiendaAsync(token, cuenta.MpUserId, pedido, ct);
            if (!r.Ok) return MpOperacion.Mal(MensajeError(r, "alta de la sucursal"));

            _points.CrearTienda(new Entidades.MpTienda
            {
                IdTitular = idTitular,
                IdSucursal = idSucursal,
                StoreIdMp = r.Valor!,
                ExternalId = pedido.ExternalId,
                Nombre = pedido.Nombre,
                Calle = pedido.Calle,
                Numero = pedido.Numero,
                Ciudad = pedido.Ciudad,
                Provincia = pedido.Provincia,
                Latitud = pedido.Latitud,
                Longitud = pedido.Longitud,
                Referencia = pedido.Referencia,
                IdUsuario = idUsuario
            });
            _log.LogInformation("Mercado Pago: sucursal de MP creada para titular {IdTitular}, sucursal {IdSucursal} (empresa {IdEmpresa}).", idTitular, idSucursal, _idEmpresa);
            return MpOperacion.Bien("Sucursal creada en Mercado Pago. Ya podés agregar los Points de esta sucursal.");
        }

        // Point nuevo (todavia sin vincular): se guarda y se le crea su caja en Mercado Pago.
        public async Task<MpOperacion> AgregarNuevoAsync(int idTitular, int idSucursal, string alias, CancellationToken ct)
        {
            alias = (alias ?? "").Trim();
            if (alias.Length == 0 || alias.Length > MaxAlias) return MpOperacion.Mal("Poné un nombre para el Point (hasta " + MaxAlias + " letras).");
            var tienda = _points.ObtenerTienda(idTitular, idSucursal);
            if (tienda == null) return MpOperacion.Mal("Primero creá la sucursal de Mercado Pago para esta sucursal.");

            var point = new Entidades.MpPoint
            {
                IdTitular = idTitular,
                IdSucursal = idSucursal,
                Alias = alias,
                Activo = false,
                StoreIdMp = tienda.StoreIdMp,
                Origen = Entidades.MpPoint.OrigenManual
            };
            point.Id = _points.Crear(point);
            return await CrearCajaAsync(point, ct);
        }

        // Crea (o reintenta crear) la caja de Mercado Pago del Point.
        public async Task<MpOperacion> CrearCajaAsync(int idPoint, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (!string.IsNullOrEmpty(point.PosIdMp)) return MpOperacion.Mal("El Point ya tiene su caja en Mercado Pago.");
            if (string.IsNullOrEmpty(point.StoreIdMp)) return MpOperacion.Mal("Falta la sucursal de Mercado Pago del Point.");
            return await CrearCajaAsync(point, ct);
        }

        private async Task<MpOperacion> CrearCajaAsync(Entidades.MpPoint point, CancellationToken ct)
        {
            var (token, error) = await TokenAsync(point.IdTitular, ct);
            if (token == null) return MpOperacion.Mal("Point guardado, pero falta crear su caja: " + error);

            string externalId = ExternalIdCaja(_idEmpresa, point.Id);
            var r = await _api.CrearCajaAsync(token, point.StoreIdMp!, NombreCaja(point.Alias), externalId, IdempotenciaCaja(_idEmpresa, point.Id), ct);
            if (!r.Ok)
                return MpOperacion.Mal("Point guardado, pero no se pudo crear su caja en Mercado Pago: " + MensajeError(r, "alta de la caja")
                                       + " Usá \"Crear caja\" para reintentar.");

            point.PosIdMp = r.Valor!.Id;
            point.ExternalPosIdMp = r.Valor.ExternalId ?? externalId;
            _points.Actualizar(point);
            _log.LogInformation("Mercado Pago: caja creada para el Point {IdPoint} (empresa {IdEmpresa}).", point.Id, _idEmpresa);
            return MpOperacion.Bien("Point \"" + point.Alias + "\" agregado. Ahora vinculá el aparato con la app de Mercado Pago (pasos en la fila del Point).");
        }

        // Despues de vincular el aparato con la app de MP: busca la terminal en la caja del Point.
        public async Task<MpOperacion> BuscarVinculadoAsync(int idPoint, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (string.IsNullOrEmpty(point.PosIdMp)) return MpOperacion.Mal("El Point todavía no tiene caja en Mercado Pago. Usá \"Crear caja\".");

            var (token, error) = await TokenAsync(point.IdTitular, ct);
            if (token == null) return MpOperacion.Mal(error!);
            var r = await _api.ListarTerminalesAsync(token, point.PosIdMp, ct);
            if (!r.Ok) return MpOperacion.Mal(MensajeError(r, "pedido de la lista de Points"));

            var terminal = r.Valor!.FirstOrDefault(t => t.PosId == point.PosIdMp);
            if (terminal == null)
                return MpOperacion.Mal("Todavía no aparece ningún Point en esa caja. Terminá la vinculación en la app de Mercado Pago y volvé a buscar.");

            var otro = _points.ObtenerPorTerminal(terminal.Id);
            if (otro != null && otro.Id != point.Id)
                return MpOperacion.Mal("Ese aparato ya está cargado como \"" + otro.Alias + "\". Borrá uno de los dos.");

            point.TerminalIdMp = terminal.Id;
            point.ModoOperacion = terminal.OperatingMode;
            point.StoreIdMp = terminal.StoreId ?? point.StoreIdMp;
            _points.Actualizar(point);
            return MpOperacion.Bien("Point vinculado. Activalo para usarlo desde el punto de venta.");
        }

        // Pone el Point en modo integrado (PDV) y lo habilita.
        public async Task<MpOperacion> ActivarAsync(int idPoint, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (!point.Vinculado) return MpOperacion.Mal("Primero vinculá el aparato con la app de Mercado Pago.");
            if (!point.IdSucursal.HasValue) return MpOperacion.Mal("Elegí la sucursal donde está el Point.");

            bool cambioModo = false;
            if (!point.EnModoPdv)
            {
                var (token, error) = await TokenAsync(point.IdTitular, ct);
                if (token == null) return MpOperacion.Mal(error!);
                var r = await _api.ActivarModoPdvAsync(token, point.TerminalIdMp!, ct);
                if (!r.Ok) return MpOperacion.Mal(MensajeError(r, "cambio a modo integrado"));
                point.ModoOperacion = Entidades.MpPoint.ModoPdv;
                cambioModo = true;
            }
            point.Activo = true;
            _points.Actualizar(point);
            _log.LogInformation("Mercado Pago: Point {IdPoint} activado (cambio de modo: {Cambio}) (empresa {IdEmpresa}).", idPoint, cambioModo, _idEmpresa);
            return MpOperacion.Bien(cambioModo
                ? "Point activado en modo integrado. Reinicialo (apagar y prender) antes de usarlo y después hacé la prueba de $1."
                : "Point activado. Hacé la prueba de $1 para confirmar que recibe el monto.");
        }

        public MpOperacion Desactivar(int idPoint)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            point.Activo = false;
            _points.Actualizar(point);
            return MpOperacion.Bien("Point desactivado: ya no aparece en el punto de venta.");
        }

        public MpOperacion Guardar(int idPoint, string alias, int? idSucursal)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            alias = (alias ?? "").Trim();
            if (alias.Length == 0 || alias.Length > MaxAlias) return MpOperacion.Mal("Poné un nombre para el Point (hasta " + MaxAlias + " letras).");
            bool cambioSucursal = point.IdSucursal != idSucursal;
            point.Alias = alias;
            point.IdSucursal = idSucursal;
            _points.Actualizar(point);
            return MpOperacion.Bien(cambioSucursal && !string.IsNullOrEmpty(point.PosIdMp)
                ? "Cambios guardados. En Mercado Pago el Point sigue en la sucursal anterior."
                : "Cambios guardados.");
        }

        // Guardar con "Cambiarlo también en Mercado Pago" (2026-12-16): ademas de la sucursal de CarniSys, pasa la caja del
        // Point a la sucursal de Mercado Pago del titular en la sucursal nueva y despues mira donde quedo el aparato.
        // Primero Mercado Pago: si falla, no se cambia nada (CarniSys y Mercado Pago quedan iguales que antes).
        // La doc no garantiza que el aparato siga a la caja: si no lo sigue, se avisa que hay que vincularlo con la app.
        public async Task<MpOperacion> GuardarAsync(int idPoint, string alias, int? idSucursal, bool cambiarEnMp, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (!cambiarEnMp || point.IdSucursal == idSucursal) return Guardar(idPoint, alias, idSucursal);

            alias = (alias ?? "").Trim();
            if (alias.Length == 0 || alias.Length > MaxAlias) return MpOperacion.Mal("Poné un nombre para el Point (hasta " + MaxAlias + " letras).");
            if (!idSucursal.HasValue) return MpOperacion.Mal("Elegí la sucursal a la que pasa el Point.");
            if (string.IsNullOrEmpty(point.PosIdMp))
                return MpOperacion.Mal("El Point todavía no tiene caja en Mercado Pago: no hay nada que cambiar allá. Guardá sin tildar la casilla.");
            if (_cobros.ObtenerAbiertoDePoint(idPoint) != null)
                return MpOperacion.Mal("El Point tiene un cobro en curso. Esperá a que termine o cancelalo antes de cambiarlo de sucursal.");
            var tienda = _points.ObtenerTienda(point.IdTitular, idSucursal.Value);
            if (tienda == null)
                return MpOperacion.Mal("Esa sucursal todavía no existe en Mercado Pago para este titular. Creala con \"Crear en Mercado Pago\" y volvé a guardar. No se cambió nada.");

            var (token, error) = await TokenAsync(point.IdTitular, ct);
            if (token == null) return MpOperacion.Mal(error! + " No se cambió nada.");
            var r = await _api.MoverCajaAsync(token, point.PosIdMp!, tienda.StoreIdMp, ct);
            if (!r.Ok) return MpOperacion.Mal(MensajeError(r, "cambio de sucursal de la caja") + " No se cambió nada.");

            int? anterior = point.IdSucursal;
            point.Alias = alias;
            point.IdSucursal = idSucursal;
            point.StoreIdMp = tienda.StoreIdMp;
            _points.Actualizar(point);
            _log.LogInformation("Mercado Pago: caja del Point {IdPoint} pasada de la sucursal {Anterior} a la {Nueva} (empresa {IdEmpresa}).",
                idPoint, anterior, idSucursal, _idEmpresa);

            if (!point.Vinculado)
                return MpOperacion.Bien("Point cambiado de sucursal en CarniSys y en Mercado Pago. Falta vincular el aparato con la app de Mercado Pago.");

            // Donde quedo el aparato segun Mercado Pago.
            var t = await _api.ListarTerminalesAsync(token, point.PosIdMp, ct);
            if (!t.Ok)
                return MpOperacion.Mal("Point cambiado de sucursal en CarniSys y en Mercado Pago, pero no se pudo comprobar dónde quedó el aparato ("
                                       + MensajeError(t, "pedido de la lista de Points") + "). Usá \"Ya lo vinculé: buscar\" en un rato.");
            var terminal = t.Valor!.FirstOrDefault(x => string.Equals(x.Id, point.TerminalIdMp, StringComparison.OrdinalIgnoreCase));
            return VerificarAparatoMovido(terminal, tienda.StoreIdMp);
        }

        // Resultado de mirar el aparato despues de mover la caja (regla pura, con tests).
        public static MpOperacion VerificarAparatoMovido(MpTerminal? terminal, string storeNuevo)
        {
            const string hecho = "Point cambiado de sucursal en CarniSys y en Mercado Pago";
            if (terminal == null)
                return MpOperacion.Mal(hecho + ", pero el aparato ya no aparece en su caja. Vinculalo de nuevo con la app de Mercado Pago (sucursal nueva) y tocá \"Ya lo vinculé: buscar\".");
            if (!string.Equals(terminal.StoreId, storeNuevo, StringComparison.Ordinal))
                return MpOperacion.Mal(hecho + ", pero Mercado Pago todavía muestra el aparato en la sucursal anterior. Revisalo en la app de Mercado Pago; si hace falta, vinculalo de nuevo.");
            return MpOperacion.Bien(hecho + ". El aparato ya figura en la sucursal nueva.");
        }

        // Baja: si ya cobro algo se desactiva (los cobros lo referencian); si no, se borra. No toca Mercado Pago.
        public MpOperacion Eliminar(int idPoint)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return MpOperacion.Mal("El Point no existe.");
            if (_points.TieneCobros(idPoint))
            {
                point.Activo = false;
                _points.Actualizar(point);
                return MpOperacion.Bien("El Point tiene cobros registrados: quedó desactivado en lugar de borrarse.");
            }
            _points.Eliminar(idPoint);
            return MpOperacion.Bien("Point \"" + point.Alias + "\" quitado de CarniSys (en Mercado Pago sigue igual).");
        }

        // ================================================================== prueba de $1

        public async Task<(int? IdCobro, string Mensaje)> IniciarPruebaAsync(int idPoint, int idUsuario, CancellationToken ct)
        {
            var point = _points.Obtener(idPoint);
            if (point == null) return (null, "El Point no existe.");
            if (!point.Vinculado) return (null, "Primero vinculá el aparato con la app de Mercado Pago.");
            if (!point.EnModoPdv) return (null, "Primero activá el Point (modo integrado).");
            if (!point.IdSucursal.HasValue) return (null, "Elegí la sucursal donde está el Point.");

            var (token, error) = await TokenAsync(point.IdTitular, ct);
            if (token == null) return (null, error!);

            var cobro = new Entidades.MpCobro
            {
                IdSucursal = point.IdSucursal.Value,
                IdTitular = point.IdTitular,
                IdPoint = point.Id,
                IdUsuario = idUsuario,
                Modo = Entidades.MpCobro.ModoPrueba,
                Monto = MontoPrueba,
                FormaPago = Entidades.MpCobro.FormaDebito,
                Estado = Entidades.MpCobro.EstadoCreada,
                ExpiraUtc = _ahoraUtc().Add(VencimientoPrueba),
                IdempotencyKey = Guid.NewGuid(),
                Snapshot = "{}"
            };
            var colgada = _cobros.ObtenerAbiertoDePoint(point.Id);
            if (colgada != null)
                await CerrarPruebaColgadaAsync(colgada, _cobros, _api, _token, _ahoraUtc(), idUsuario, ct);
            if (!_cobros.TryCrear(cobro, out int idCobro))
                return (null, "El Point tiene un cobro en curso o una prueba sin terminar. Esperá a que termine (una prueba se libera sola en unos 3 minutos) o cancelá el cobro antes de probar.");
            var creado = _cobros.Obtener(idCobro)!;

            var r = await _api.CrearOrdenAsync(token, new MpOrdenPointPedido
            {
                ExternalReference = creado.ExternalReference!,
                Monto = MontoPrueba,
                TerminalId = point.TerminalIdMp!,
                Descripcion = "Prueba CarniSys",
                Vencimiento = VencimientoPrueba,
                TipoMedio = "debit_card",
                ImprimirTicket = false
            }, cobro.IdempotencyKey, ct);

            if (!r.Ok)
            {
                // Sin orden confirmada no queda nada abierto. Si fue un corte (Transitorio) la orden PUDO crearse: se marca
                // para revisar y se avisa que mire el Point.
                string estado = r.Fallo == MpApiFallo.Transitorio ? Entidades.MpCobro.EstadoRevisar : Entidades.MpCobro.EstadoCancelada;
                _cobros.Cambiar(idCobro, Cambio(estado, "admin", idUsuario, "No se creo la orden: " + (r.Codigo ?? r.StatusHttp?.ToString() ?? "sin respuesta")));
                GuardarResultadoPrueba(point, "Falló: " + MensajeError(r, "cobro de prueba"));
                string extra = r.Fallo == MpApiFallo.Transitorio ? " Si el Point muestra $1, cancelalo en el aparato." : "";
                return (null, MensajeError(r, "cobro de prueba") + extra);
            }

            _cobros.GuardarOrden(idCobro, r.Valor!.Id);
            _log.LogInformation("Mercado Pago: prueba de $1 {IdCobro} enviada al Point {IdPoint} (empresa {IdEmpresa}).", idCobro, idPoint, _idEmpresa);
            return (idCobro, "Orden de $1 enviada al Point.");
        }

        // Cierra una prueba de $1 que quedo sin terminar, con el estado que diga Mercado Pago (o "vencida" si no lo dice:
        // pasado el vencimiento la orden ya no se puede pagar). Devuelve false si el cobro no es una prueba colgada.
        public static async Task<bool> CerrarPruebaColgadaAsync(Entidades.MpCobro cobro, Contratos.IMpCobroRepository cobros,
            IMercadoPagoPointApi api, Func<int, CancellationToken, Task<string>> token, DateTime ahoraUtc, int idUsuario,
            CancellationToken ct)
        {
            if (cobro.Modo != Entidades.MpCobro.ModoPrueba || !cobro.Abierto) return false;
            if (!cobro.ExpiraUtc.HasValue || ahoraUtc <= cobro.ExpiraUtc.Value + MargenPruebaColgada) return false;

            string estado = Entidades.MpCobro.EstadoVencida;
            MpOrden? orden = null;
            if (!string.IsNullOrEmpty(cobro.MpOrderId))
            {
                try
                {
                    var r = await api.ObtenerOrdenAsync(await token(cobro.IdTitular, ct), cobro.MpOrderId, ct);
                    string? real = r.Ok && r.Valor != null ? MapearEstadoOrden(r.Valor.Status) : null;
                    // Una prueba pagada tiene que quedar como aprobada, para que se pueda devolver y conciliar.
                    if (real == Entidades.MpCobro.EstadoAprobada || real == Entidades.MpCobro.EstadoCancelada
                        || real == Entidades.MpCobro.EstadoRechazada || real == Entidades.MpCobro.EstadoDevuelta)
                    {
                        estado = real;
                        orden = r.Valor;
                    }
                }
                catch (MpCuentaNoDisponibleException)
                {
                    // Sin token no se puede preguntar; la orden vencio igual, se libera el Point.
                }
            }
            cobros.CambiarSiEstado(cobro.Id, new[] { Entidades.MpCobro.EstadoCreada, Entidades.MpCobro.EstadoEnPoint },
                Cambio(estado, "consulta", idUsuario, "La prueba quedo sin terminar", orden));
            return true;
        }

        // Lo llama la pantalla cada pocos segundos: consulta la orden y hace lo que corresponde.
        public async Task<MpEstadoPrueba> ConsultarPruebaAsync(int idCobro, int idUsuario, CancellationToken ct)
        {
            var cobro = _cobros.Obtener(idCobro);
            if (cobro == null || cobro.Modo != Entidades.MpCobro.ModoPrueba)
                return new MpEstadoPrueba { IdCobro = idCobro, Final = true, Mensaje = "La prueba no existe." };
            if (!cobro.Abierto) return EstadoFinal(cobro, _cobros.PasoPorEstado(cobro.Id, Entidades.MpCobro.EstadoEnPoint));
            if (string.IsNullOrEmpty(cobro.MpOrderId))
                return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado, Mensaje = "Enviando la orden al Point…" };

            var (token, error) = await TokenAsync(cobro.IdTitular, ct);
            if (token == null) return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado, Mensaje = error! };

            var r = await _api.ObtenerOrdenAsync(token, cobro.MpOrderId, ct);
            if (!r.Ok)
                return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado, Mensaje = "Consultando a Mercado Pago… (" + MensajeError(r, "consulta") + ")" };
            var orden = r.Valor!;

            switch (DecidirPrueba(orden, cobro.CreadoUtc, _ahoraUtc(), cobro.StatusDetail == CancelacionPedida))
            {
                case MpAccionPrueba.CancelarEnPoint:
                {
                    // El Point muestra el monto: prueba lograda. Se registra y se cancela para no cobrar.
                    _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoEnPoint, "consulta", idUsuario, "El Point mostro el monto", orden));
                    var c = await _api.CancelarOrdenAsync(token, cobro.MpOrderId, true, Guid.NewGuid(), ct);
                    if (c.Ok && c.Valor?.Status == "canceled")
                    {
                        _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoCancelada, "consulta", idUsuario, "Cancelada desde el sistema", c.Valor));
                        return Finalizar(idCobro);
                    }
                    if (c.Ok)
                    {
                        // 202: la cancelacion queda pendiente del aparato. Se marca para no pedirla de nuevo.
                        var pendiente = Cambio(Entidades.MpCobro.EstadoEnPoint, "consulta", idUsuario, "Cancelacion pedida (pendiente del Point)", c.Valor);
                        pendiente.StatusDetail = CancelacionPedida;
                        _cobros.Cambiar(idCobro, pendiente);
                    }
                    else
                        return new MpEstadoPrueba { IdCobro = idCobro, Estado = Entidades.MpCobro.EstadoEnPoint, Exitosa = true,
                            Mensaje = "El Point muestra $1. " + MensajeError(c, "pedido de cancelación") };
                    return new MpEstadoPrueba { IdCobro = idCobro, Estado = Entidades.MpCobro.EstadoEnPoint, Exitosa = true,
                        Mensaje = "El Point muestra $1. Cancelando… (no pagues)" };
                }
                case MpAccionPrueba.CancelarSinTomar:
                {
                    var c = await _api.CancelarOrdenAsync(token, cobro.MpOrderId, false, Guid.NewGuid(), ct);
                    string detalle = "El Point no tomo la orden en " + (int)EsperaPointToma.TotalSeconds + " s";
                    if (c.Ok)
                    {
                        _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoCancelada, "consulta", idUsuario, detalle, c.Valor));
                        return Finalizar(idCobro);
                    }
                    // Pudo tomarla justo ahora: se sigue mirando.
                    return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado, Mensaje = "Esperando que el Point tome la orden…" };
                }
                case MpAccionPrueba.Cobrada:
                    _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoAprobada, "consulta", idUsuario, "Se pago la prueba", orden));
                    return Finalizar(idCobro);
                case MpAccionPrueba.Terminada:
                    _cobros.Cambiar(idCobro, Cambio(MapearEstadoOrden(orden.Status)!, "consulta", idUsuario, null, orden));
                    return Finalizar(idCobro);
                default:
                {
                    string? nuevo = MapearEstadoOrden(orden.Status);
                    if (nuevo != null && nuevo != cobro.Estado && (nuevo == Entidades.MpCobro.EstadoCreada || nuevo == Entidades.MpCobro.EstadoEnPoint))
                        _cobros.Cambiar(idCobro, Cambio(nuevo, "consulta", idUsuario, null, orden));
                    bool enPoint = orden.Status == "at_terminal";
                    return new MpEstadoPrueba
                    {
                        IdCobro = idCobro,
                        Estado = nuevo ?? cobro.Estado,
                        Exitosa = enPoint,
                        Mensaje = enPoint ? "El Point muestra $1. Cancelando… (no pagues)"
                                : orden.Status == "action_required" ? "El Point pide una acción en la pantalla del aparato."
                                : "Esperando que el Point muestre $1…"
                    };
                }
            }
        }

        // Cancelacion pedida por el admin (boton "Cancelar prueba").
        public async Task<MpEstadoPrueba> CancelarPruebaAsync(int idCobro, int idUsuario, CancellationToken ct)
        {
            var cobro = _cobros.Obtener(idCobro);
            if (cobro == null || cobro.Modo != Entidades.MpCobro.ModoPrueba)
                return new MpEstadoPrueba { IdCobro = idCobro, Final = true, Mensaje = "La prueba no existe." };
            if (!cobro.Abierto || string.IsNullOrEmpty(cobro.MpOrderId)) return EstadoFinal(cobro, _cobros.PasoPorEstado(cobro.Id, Entidades.MpCobro.EstadoEnPoint));

            var (token, error) = await TokenAsync(cobro.IdTitular, ct);
            if (token == null) return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado, Mensaje = error! };
            var c = await _api.CancelarOrdenAsync(token, cobro.MpOrderId, cobro.Estado == Entidades.MpCobro.EstadoEnPoint, Guid.NewGuid(), ct);
            if (c.Ok && c.Valor?.Status == "canceled")
            {
                _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoCancelada, "admin", idUsuario, "Cancelada por el admin", c.Valor));
                return Finalizar(idCobro);
            }
            return new MpEstadoPrueba { IdCobro = idCobro, Estado = cobro.Estado,
                Mensaje = c.Ok ? "Cancelación pedida: esperá la confirmación del Point." : MensajeError(c, "pedido de cancelación") };
        }

        // Devolucion de una prueba que se llego a pagar. La confirmacion explicita del admin la exige el controller.
        public async Task<MpOperacion> DevolverPruebaAsync(int idCobro, int idUsuario, CancellationToken ct)
        {
            var cobro = _cobros.Obtener(idCobro);
            if (cobro == null || cobro.Modo != Entidades.MpCobro.ModoPrueba) return MpOperacion.Mal("La prueba no existe.");
            if (cobro.Estado != Entidades.MpCobro.EstadoAprobada || string.IsNullOrEmpty(cobro.MpOrderId))
                return MpOperacion.Mal("Solo se puede devolver una prueba que se cobró.");

            var (token, error) = await TokenAsync(cobro.IdTitular, ct);
            if (token == null) return MpOperacion.Mal(error!);
            // Clave derivada del cobro: si el admin toca dos veces, Mercado Pago devuelve la misma devolucion.
            var r = await _api.DevolverOrdenAsync(token, cobro.MpOrderId, cobro.IdempotencyKey, ct);
            if (!r.Ok) return MpOperacion.Mal(MensajeError(r, "pedido de devolución"));

            _cobros.Cambiar(idCobro, Cambio(Entidades.MpCobro.EstadoDevuelta, "admin", idUsuario, "Devolucion total pedida por el admin", r.Valor));
            // Actualiza "Ultima prueba" del Point (si no, seguia diciendo "Podes devolver el $1"; visto probando, 2026-12-15).
            Finalizar(idCobro);
            _log.LogInformation("Mercado Pago: prueba {IdCobro} devuelta por el usuario {IdUsuario} (empresa {IdEmpresa}).", idCobro, idUsuario, _idEmpresa);
            return MpOperacion.Bien("Devolución de $1 pedida a Mercado Pago. Puede tardar unos minutos en verse en la cuenta.");
        }

        // ------------------------------------------------------------------ auxiliares

        private MpEstadoPrueba Finalizar(int idCobro)
        {
            var cobro = _cobros.Obtener(idCobro)!;
            var resultado = EstadoFinal(cobro, _cobros.PasoPorEstado(idCobro, Entidades.MpCobro.EstadoEnPoint));
            if (cobro.IdPoint.HasValue)
            {
                var point = _points.Obtener(cobro.IdPoint.Value);
                if (point != null) GuardarResultadoPrueba(point, resultado.Mensaje);
            }
            return resultado;
        }

        // Textos de una prueba correcta. Se guardan en mp_points.ultimapruebaresultado y el asistente (etapa 4) los
        // reconoce con PruebaFueCorrecta: si se cambia uno, sigue funcionando porque los dos usan estas constantes
        // (las pruebas guardadas con un texto viejo cuentan como no hechas y se pide repetirla).
        public const string PruebaCobrada = "Se cobró $1 en el Point. La conexión funciona. Podés devolver el $1.";
        public const string PruebaDevuelta = "Prueba correcta. El $1 se devolvió.";
        public const string PruebaCancelada = "Prueba correcta: el Point mostró $1 y se canceló sin cobrar.";

        public static bool PruebaFueCorrecta(string? ultimaPruebaResultado) =>
            ultimaPruebaResultado is PruebaCobrada or PruebaDevuelta or PruebaCancelada;

        // Mensaje final (pura, con tests). La prueba salio bien si el Point llego a mostrar el monto (paso por en_point,
        // segun la auditoria del cobro), si lo cancelaron en el aparato o si se llego a pagar.
        public static MpEstadoPrueba EstadoFinal(Entidades.MpCobro cobro, bool pasoPorPoint)
        {
            bool mostro = pasoPorPoint || cobro.StatusDetail == "canceled_on_terminal"
                          || cobro.Estado == Entidades.MpCobro.EstadoAprobada || cobro.Estado == Entidades.MpCobro.EstadoDevuelta;
            string mensaje = cobro.Estado switch
            {
                Entidades.MpCobro.EstadoAprobada => PruebaCobrada,
                Entidades.MpCobro.EstadoDevuelta => PruebaDevuelta,
                Entidades.MpCobro.EstadoCancelada when mostro => PruebaCancelada,
                Entidades.MpCobro.EstadoCancelada => "El Point no tomó la orden. Revisá que esté prendido, con internet y reiniciado después de activarlo.",
                Entidades.MpCobro.EstadoVencida => "La orden venció sin que el Point la tomara.",
                Entidades.MpCobro.EstadoRechazada => "El Point rechazó la orden.",
                Entidades.MpCobro.EstadoRevisar => "No se pudo confirmar la orden con Mercado Pago. Revisá el Point.",
                _ => "Prueba terminada (" + cobro.Estado + ")."
            };
            return new MpEstadoPrueba
            {
                IdCobro = cobro.Id,
                Estado = cobro.Estado,
                Final = true,
                Exitosa = mostro,
                PuedeDevolver = cobro.Estado == Entidades.MpCobro.EstadoAprobada,
                Mensaje = mensaje
            };
        }

        private void GuardarResultadoPrueba(Entidades.MpPoint point, string resultado)
        {
            point.UltimaPruebaUtc = _ahoraUtc();
            point.UltimaPruebaResultado = resultado.Length > 300 ? resultado.Substring(0, 300) : resultado;
            _points.Actualizar(point);
        }

        // Cambio de estado con los datos del pago (si hay orden). Nunca se guardan datos completos de tarjeta: solo marca
        // y ultimos 4 que ya vienen recortados de Mercado Pago.
        private static Entidades.MpCobroCambio Cambio(string estado, string origen, int idUsuario, string? detalle, MpOrden? orden = null)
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
