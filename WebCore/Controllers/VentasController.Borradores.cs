// Ventas en curso del POS (borrador en servidor) y advertencia de "producto pesado sin agregar" --
// endpoints que llama el navegador del cajero. Ver docs/DECISIONS.md "Ventas en curso: borrador en
// servidor y advertencias del POS". Vive en un archivo aparte (VentasController es partial) para no
// engordar mas el controller principal.
//
// Puntos que conviene no perder de vista:
//  - Solo Postgres: con DataEngine=SqlServer (o PosBorrador:Habilitado=false) todo responde
//    deshabilitado=true y el POS sigue con el POSDraft local de siempre.
//  - El borrador NUNCA toca ventas/lineaventa: vive en su propia tabla (ver la migracion).
//  - Nada de lo que manda el navegador se toma como verdad para horas ni precios: las horas las fija la
//    base (now()) y nombre/precio del producto se re-resuelven por codigo en el servidor.
//  - Los errores no rompen la venta: el navegador ignora silenciosamente lo que falle aca.
using Microsoft.AspNetCore.Mvc;
using WebCore.Models.DTO;

namespace WebCore.Controllers
{
    public partial class VentasController
    {
        private static readonly System.Globalization.CultureInfo CulturaAr = new System.Globalization.CultureInfo("es-AR");

        // Respuesta comun cuando la funcion esta apagada (SqlServer o config).
        private JsonResult BorradorDeshabilitado() => Json(new { ok = false, deshabilitado = true });

        private Negocio.VentaBorrador CrearVentaBorradorN() => WebCore.Infrastructure.NegocioFactory.CrearVentaBorrador(_empresa);

        // Resuelve quien autoriza a operar sobre una venta sin cerrar de OTRO usuario. Delega en
        // WebCore.Helpers.AutorizacionSupervisorHelper (extraido de aca, reusado tambien por
        // BorradoresGenericoController -- ver docs/DECISIONS.md "Borradores de
        // Compras/Stock/Movimientos/Embutidos"). Devuelve true si se puede seguir; nombreSupervisor
        // queda con el nombre de quien autorizo (null si no hizo falta). Si no se puede, "respuesta"
        // trae el JSON para el navegador (pide supervisor).
        private bool ResolverAutorizacionSupervisor(Entidades.VentaBorrador borrador, Entidades.Usuario operador,
            SupervisorAutorizacionDto? supervisor, out string? nombreSupervisor, out JsonResult? respuesta)
        {
            var resultado = WebCore.Helpers.AutorizacionSupervisorHelper.Resolver(
                borrador.IdOperador, borrador.NombreOperador, "una venta", operador, _oUsuarioN, supervisor, ObtenerSessionIdEstable());

            nombreSupervisor = resultado.NombreSupervisor;
            if (resultado.Autorizado)
            {
                respuesta = null;
                return true;
            }

            respuesta = Json(new
            {
                ok = false,
                requiereSupervisor = resultado.RequiereSupervisor,
                bloqueado = resultado.Bloqueado,
                msg = resultado.Mensaje
            });
            return false;
        }

        // Cambio de turno (2026-11-11, ver docs/DECISIONS.md "Vigilancia de caja del POS"): true si el dueno de la venta ya
        // NO tiene caja abierta en la sucursal de la sesion. Ante cualquier falla de la consulta responde false (se sigue
        // exigiendo supervisor: ante la duda, la regla estricta de siempre).
        private bool DuenoSinCajaAbierta(int idDueno)
        {
            try
            {
                return idDueno > 0 && ObtenerCierreCajaActual(new Entidades.Usuario { Id = idDueno }) == null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("No se pudo consultar la caja del dueno " + idDueno + " de la venta sin cerrar: " + ex.Message);
                return false;
            }
        }

        // true si "operador" puede tomar esa venta SIN supervisor: el dueno ya no tiene caja abierta y quien la toma si.
        // La condicion de venta interrumpida (no en uso) la sigue exigiendo Negocio.VentaBorrador.Recuperar.
        private bool PuedeTomarPorCajaCerrada(Entidades.VentaBorrador borrador, Entidades.Usuario operador)
        {
            if (!DuenoSinCajaAbierta(borrador.IdOperador)) return false;
            try
            {
                return ObtenerCierreCajaActual(operador) != null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("No se pudo consultar la caja del operador " + operador.Id + " al tomar una venta sin cerrar: " + ex.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------------------------
        // Guardado del carrito y latido
        // ------------------------------------------------------------------------------------

        // Guarda (o solo late) la venta en curso. Lo llama el POS en cada cambio del carrito (con debounce)
        // y cada PosBorradorSettings.LatidoSegundos mientras haya lineas.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarBorradorPOS([FromBody] GuardarBorradorRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return BorradorDeshabilitado();

            try
            {
                if (request == null || request.ClientId == Guid.Empty)
                    return Json(new { ok = false, msg = "Falta el identificador del carrito." });

                var user = _usuarioActual;
                if (user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal)
                    return Json(new { ok = false, motivo = "sucursal" });

                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                var negocio = CrearVentaBorradorN();

                if (request.SoloLatido)
                {
                    // Si no hay fila (todavia no se guardo, o ya se cerro) el navegador reenvia el carrito entero.
                    bool late = negocio.RegistrarLatido(request.ClientId, operador.Id, user.IdSucursal);
                    return Json(new { ok = true, necesitaGuardar = !late });
                }

                // Limites de sanidad antes de parsear nada.
                int maxBytes = WebCore.Helpers.PosBorradorSettings.MaxPayloadKb * 1024;
                string crudo = request.Payload.ValueKind == System.Text.Json.JsonValueKind.Undefined ? "" : request.Payload.GetRawText();
                if (crudo.Length == 0)
                    return Json(new { ok = false, msg = "Falta el carrito." });
                if (crudo.Length > maxBytes)
                    return Json(new { ok = false, motivo = "payload_grande" });

                if (!WebCore.Services.BorradorPosPayload.TryResumir(request.Payload, out var resumen))
                    return Json(new { ok = false, msg = "El carrito no tiene el formato esperado." });
                if (resumen.LineasTotales > WebCore.Helpers.PosBorradorSettings.MaxLineas)
                    return Json(new { ok = false, motivo = "muchas_lineas" });

                var borrador = new Entidades.VentaBorrador
                {
                    ClientId = request.ClientId,
                    IdSucursal = user.IdSucursal,
                    IdOperador = operador.Id,
                    IdUsuarioSesion = user.Id,
                    PosInstanceId = string.IsNullOrWhiteSpace(request.PosInstanceId) ? null : request.PosInstanceId,
                    IdPersona = resumen.IdPersona,
                    RazonSocial = resumen.RazonSocial,
                    CantLineas = resumen.LineasActivas,
                    Total = resumen.Total,
                    Payload = crudo
                    // IdCierreCaja queda null: reservado, no se completa hoy (evita una consulta de caja por cada guardado).
                };

                var resultado = negocio.Guardar(borrador);
                switch (resultado)
                {
                    case Entidades.ResultadoGuardarBorrador.Guardado:
                        // Cierre de pestana junto con el guardado: el evento va DESPUES del upsert (que fija
                        // ultimolatido = now()), asi la venta queda interrumpida de inmediato.
                        if (request.CierrePestana)
                            negocio.RegistrarCierrePestana(request.ClientId, operador.Id, user.IdSucursal, operador.Id);
                        return Json(new { ok = true });
                    case Entidades.ResultadoGuardarBorrador.YaCerrado:
                        // Ya se finalizo o se descarto: el navegador debe abandonar ese carrito.
                        return Json(new { ok = true, cerrado = true });
                    default:
                        return Json(new { ok = false, ajeno = true });
                }
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo resguardar la venta en curso.", error = ex.Message });
            }
        }

        // El navegador avisa (pagehide, via fetch keepalive) que se cierra la pestana con la venta sin finalizar.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EventoBorradorPOS([FromBody] EventoBorradorRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return BorradorDeshabilitado();

            try
            {
                if (request == null || request.ClientId == Guid.Empty) return Json(new { ok = false });

                var user = _usuarioActual;
                if (user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal) return Json(new { ok = false });

                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                bool registrado = CrearVentaBorradorN().RegistrarCierrePestana(request.ClientId, operador.Id, user.IdSucursal, operador.Id);
                return Json(new { ok = registrado });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, error = ex.Message });
            }
        }

        // ------------------------------------------------------------------------------------
        // Producto pesado sin agregar (advertencia silenciosa para el cajero)
        // ------------------------------------------------------------------------------------

        // El POS detecto un producto con cantidad estable en pantalla que salio sin agregarse. Se registra
        // como advertencia para el admin. Nunca devuelve un error visible: el cajero no debe enterarse.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RegistrarProductoSinAgregarPOS([FromBody] ProductoSinAgregarRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.AdvertenciaProductoSinAgregarHabilitada) return BorradorDeshabilitado();

            try
            {
                if (request == null) return Json(new { ok = false });

                var user = _usuarioActual;
                if (user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal) return Json(new { ok = false });

                // Se re-resuelve el producto en el servidor (no se confia en nombre/precio del navegador).
                if (!long.TryParse((request.Codigo ?? "").Trim(), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out long codigoProducto))
                    return Json(new { ok = false });

                int idEmpresaSesion = user.IdEmpresa;
                var corte = idEmpresaSesion > 0
                    ? _oCorteN.findCorteByCodigoEmpresa(codigoProducto, idEmpresaSesion, false)
                    : _oCorteN.findCorteByCodigo(codigoProducto, false);
                if (corte == null || (idEmpresaSesion > 0 && corte.IdEmpresa != idEmpresaSesion))
                    return Json(new { ok = false });

                var operador = ResolverOperadorPOS(request.PosInstanceId, user);

                var producto = new Entidades.ProductoSinAgregar
                {
                    IdSucursal = user.IdSucursal,
                    IdOperador = operador.Id,
                    IdUsuarioSesion = user.Id,
                    ClientId = request.ClientId,
                    Codigo = corte.codigo.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    Producto = corte.CorteDesc ?? "",
                    PrecioKg = Math.Round((decimal)corte.PrecioKg, 2, MidpointRounding.AwayFromZero),
                    CantidadKg = Math.Round(request.CantidadKg, 3, MidpointRounding.AwayFromZero),
                    SegundosEnPantalla = request.SegundosEnPantalla,
                    SegundosEstables = request.SegundosEstables,
                    SegundosDesdeSalida = request.SegundosDesdeSalida,
                    Origen = (request.Origen ?? "").Trim().ToUpperInvariant(),
                    Motivo = (request.Motivo ?? "").Trim().ToUpperInvariant()
                };

                int id = CrearVentaBorradorN().RegistrarProductoSinAgregar(
                    producto, WebCore.Helpers.PosBorradorSettings.SegundosProductoSinAgregar, operador.Nombre);
                return Json(new { ok = id > 0 });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, error = ex.Message });
            }
        }

        // ------------------------------------------------------------------------------------
        // Taras de balanza (registro silencioso para el admin, ver docs/DECISIONS.md "Taras de balanza")
        // ------------------------------------------------------------------------------------

        // El POS cerro un episodio de tara (negativo en la balanza, cruce sin parar en cero, ventas con la tara puesta).
        // Se guarda para Actividades, sin notificacion. Nunca devuelve un error visible: el cajero no debe enterarse.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RegistrarTaraBalanzaPOS([FromBody] WebCore.Models.DTO.TaraBalanzaRequest request)
        {
            if (!WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado) return BorradorDeshabilitado();

            try
            {
                var user = _usuarioActual;
                if (request == null || user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal) return Json(new { ok = false });

                int idEmpresaSesion = user.IdEmpresa;
                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                int id = WebCore.Services.TaraBalanzaRegistroService.Registrar(request, Entidades.TaraBalanzaEpisodio.PantallaVenta, user, operador,
                    codigo =>
                    {
                        var corte = idEmpresaSesion > 0
                            ? _oCorteN.findCorteByCodigoEmpresa(codigo, idEmpresaSesion, false)
                            : _oCorteN.findCorteByCodigo(codigo, false);
                        return corte == null || (idEmpresaSesion > 0 && corte.IdEmpresa != idEmpresaSesion) ? null : corte;
                    },
                    _empresa);
                return Json(new { ok = true, id });
            }
            catch (ArgumentException ex)
            {
                // Datos fuera de rango: se descarta el registro (el navegador no reintenta).
                _logger.LogWarning("Tara de balanza descartada (Ventas/POS): {Motivo}", ex.Message);
                return Json(new { ok = false });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo registrar una tara de balanza del POS de Ventas");
                Response.StatusCode = 500;
                return Json(new { ok = false });
            }
        }

        // ------------------------------------------------------------------------------------
        // Listado, recuperacion y descarte ("Ver ventas sin cerrar", panel de Ayuda F1)
        // ------------------------------------------------------------------------------------

        // Ventas sin cerrar de toda la sucursal, con usuario e items. No incluye el carrito de esta misma
        // pestana. Devuelve ademas cuantas estan interrumpidas (para el badge) y, si el carrito local ya se
        // habia convertido en venta real, el id de esa venta.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ListarBorradoresPOS([FromBody] ListarBorradoresRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return BorradorDeshabilitado();

            try
            {
                var user = _usuarioActual;
                if (user.IdSucursal == 0) return Json(new { ok = true, pendientes = Array.Empty<object>(), interrumpidas = 0 });

                var operador = ResolverOperadorPOS(request?.PosInstanceId, user);
                var negocio = CrearVentaBorradorN();
                int minutos = WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida;

                int? ventaLocalFinalizada = request?.ClientIdLocal != null && request.ClientIdLocal != Guid.Empty
                    ? negocio.ObtenerIdVentaSiYaFinalizada(request.ClientIdLocal.Value)
                    : null;

                // Si el carrito local de esta pestana ya lo tomo OTRO cajero (cambio de turno: recuperada desde una caja
                // nueva), el navegador lo descarta para no registrar la misma venta dos veces (ver pos-borrador.js).
                string? ventaLocalTomadaPor = null;
                if (request?.ClientIdLocal != null && request.ClientIdLocal != Guid.Empty)
                {
                    var delCarritoLocal = negocio.ObtenerPorClientId(request.ClientIdLocal.Value);
                    if (delCarritoLocal != null && delCarritoLocal.Estado == Entidades.VentaBorrador.EstadoActiva
                        && delCarritoLocal.IdSucursal == user.IdSucursal && delCarritoLocal.IdOperador != operador.Id)
                    {
                        ventaLocalTomadaPor = string.IsNullOrWhiteSpace(delCarritoLocal.NombreOperador)
                            ? ("el usuario #" + delCarritoLocal.IdOperador)
                            : delCarritoLocal.NombreOperador;
                    }
                }

                var lista = negocio.ListarSucursal(user.IdSucursal, WebCore.Helpers.PosBorradorSettings.DiasRetencionFinalizadas);

                // Cambio de turno: la caja de cada dueno distinto se consulta una sola vez; la del operador, tambien.
                var duenoSinCajaPorId = new Dictionary<int, bool>();
                bool? operadorConCaja = null;

                var pendientes = new List<object>();
                int interrumpidas = 0;
                // Del mas reciente al mas antiguo (por hora de inicio). Se ordena aca y no en el repositorio:
                // el orden del contrato (creado ASC) lo usan otros consumidores y sus tests.
                foreach (var borrador in lista.OrderByDescending(b => b.Creado))
                {
                    // El carrito de esta misma pestana no se ofrece a si mismo; los vacios tampoco.
                    if (request?.ClientIdLocal != null && borrador.ClientId == request.ClientIdLocal.Value) continue;
                    if (borrador.CantLineas <= 0) continue;

                    bool enUso = Negocio.VentaBorrador.EstaEnUso(borrador, minutos);
                    if (!enUso) interrumpidas++;

                    bool esMia = borrador.IdOperador == operador.Id;
                    // Solo para las ajenas e interrumpidas: "Caja cerrada, podes tomarla" (la regla real la aplica
                    // RecuperarBorradorPOS al tomarla).
                    bool tomableSinSupervisor = false;
                    if (!esMia && !enUso)
                    {
                        if (!duenoSinCajaPorId.TryGetValue(borrador.IdOperador, out bool duenoSinCaja))
                        {
                            duenoSinCaja = DuenoSinCajaAbierta(borrador.IdOperador);
                            duenoSinCajaPorId[borrador.IdOperador] = duenoSinCaja;
                        }
                        if (duenoSinCaja)
                        {
                            operadorConCaja ??= PuedeTomarPorCajaCerrada(borrador, operador);
                            tomableSinSupervisor = operadorConCaja.Value;
                        }
                    }

                    // Venta hecha sin conexion que no se termino (2026-12-25): se muestran las horas de la PC, no las de recepcion.
                    var datosPc = WebCore.Services.BorradorPosPayload.LeerSinConexion(borrador.Payload);

                    pendientes.Add(new
                    {
                        id = borrador.Id,
                        sinConexion = datosPc != null,
                        operador = string.IsNullOrWhiteSpace(borrador.NombreOperador) ? ("Usuario #" + borrador.IdOperador) : borrador.NombreOperador,
                        esMia,
                        tomableSinSupervisor,
                        estado = enUso ? "En uso" : "Interrumpida",
                        puedeCargar = !enUso,
                        // Propia y "en uso": se puede cargar igual con confirmacion (corte de luz/cuelgue, sin esperar el umbral).
                        puedeForzar = enUso && borrador.IdOperador == operador.Id,
                        inicio = (datosPc?.InicioPc ?? borrador.Creado).ToString("dd/MM/yyyy HH:mm:ss", CulturaAr),
                        ultimoLatido = (datosPc?.UltimaSenalPc ?? borrador.UltimoLatido).ToString("dd/MM/yyyy HH:mm:ss", CulturaAr),
                        sinLatido = TextoSinLatido(borrador.SegundosSinLatido),
                        cliente = string.IsNullOrWhiteSpace(borrador.RazonSocial) ? "Consumidor Final" : borrador.RazonSocial,
                        total = "$ " + borrador.Total.ToString("N2", CulturaAr),
                        cantLineas = borrador.CantLineas,
                        items = WebCore.Services.BorradorPosPayload.ConstruirItems(borrador.Payload ?? "")
                    });
                }

                return Json(new
                {
                    ok = true,
                    pendientes,
                    interrumpidas,
                    ventaLocalFinalizada,
                    ventaLocalTomadaPor
                });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo consultar las ventas sin cerrar.", error = ex.Message });
            }
        }

        private static string TextoSinLatido(int segundos)
        {
            if (segundos < 60) return "hace " + segundos + " s";
            if (segundos < 3600) return "hace " + (segundos / 60) + " min";
            if (segundos < 86400) return "hace " + (segundos / 3600) + " h";
            return "hace " + (segundos / 86400) + " d";
        }

        // Carga al carrito una venta sin cerrar: la pasa al operador actual y devuelve el payload para que
        // el POS lo aplique. Si es de otro usuario pide autorizacion de supervisor.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RecuperarBorradorPOS([FromBody] AccionBorradorRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return BorradorDeshabilitado();

            try
            {
                if (request == null || request.Id <= 0) return Json(new { ok = false, msg = "Falta la venta a recuperar." });

                var user = _usuarioActual;
                if (user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal)
                    return Json(new { ok = false, msg = "La venta pertenece a otra sucursal o no hay sucursal seleccionada." });

                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                var negocio = CrearVentaBorradorN();

                var existente = negocio.ObtenerPorId(request.Id);
                if (existente == null || existente.IdSucursal != user.IdSucursal || existente.Estado != Entidades.VentaBorrador.EstadoActiva)
                    return Json(new { ok = false, msg = "Esa venta ya no está disponible." });

                // Cambio de turno (2026-11-11, ver docs/DECISIONS.md "Vigilancia de caja del POS"): una venta cuyo dueno ya
                // no tiene caja abierta la puede tomar otro cajero CON caja abierta, sin supervisor.
                bool traspasoPorCajaCerrada = existente.IdOperador != operador.Id && PuedeTomarPorCajaCerrada(existente, operador);

                string? nombreSupervisor = null;
                if (!traspasoPorCajaCerrada
                    && !ResolverAutorizacionSupervisor(existente, operador, request.Supervisor, out nombreSupervisor, out JsonResult? respuesta))
                    return respuesta!;

                var borrador = negocio.Recuperar(request.Id, operador.Id, user.Id, operador.Id, nombreSupervisor,
                    WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida, request.ConfirmarEnUso, out string? error,
                    traspasoPorCajaCerrada);
                if (borrador == null) return Json(new { ok = false, msg = error });

                return Json(new
                {
                    ok = true,
                    clientId = borrador.ClientId,
                    payload = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(borrador.Payload ?? "{}")
                });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo recuperar la venta.", error = ex.Message });
            }
        }

        // Descarta una venta sin cerrar (motivo obligatorio). Siempre avisa al admin.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DescartarBorradorPOS([FromBody] AccionBorradorRequest request)
        {
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return BorradorDeshabilitado();

            try
            {
                if (request == null || request.Id <= 0) return Json(new { ok = false, msg = "Falta la venta a descartar." });

                var user = _usuarioActual;
                if (user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal)
                    return Json(new { ok = false, msg = "La venta pertenece a otra sucursal o no hay sucursal seleccionada." });

                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                var negocio = CrearVentaBorradorN();

                var existente = negocio.ObtenerPorId(request.Id);
                if (existente == null || existente.IdSucursal != user.IdSucursal || existente.Estado != Entidades.VentaBorrador.EstadoActiva)
                    return Json(new { ok = false, msg = "Esa venta ya no está disponible." });

                if (!ResolverAutorizacionSupervisor(existente, operador, request.Supervisor, out string? nombreSupervisor, out JsonResult? respuesta))
                    return respuesta!;

                bool descartada = negocio.Descartar(request.Id, request.Motivo, operador.Id, operador.Id, operador.Nombre, nombreSupervisor,
                    WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida, out string? error);
                return descartada ? Json(new { ok = true }) : Json(new { ok = false, msg = error });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo descartar la venta.", error = ex.Message });
            }
        }
    }
}
