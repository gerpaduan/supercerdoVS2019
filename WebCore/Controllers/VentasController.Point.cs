// Mercado Pago Point, etapa 3 (2026-12-15): cobro de la venta del POS con el Point del titular. El monto lo calcula
// siempre el servidor con las lineas validadas (PrepararVentaPos, igual que FinalizarVenta); la venta NO se guarda
// aca: se crea cuando Mercado Pago confirma el pago (MpCobroPosService). Sin Points habilitados en la sucursal el POS
// no llama a nada de esto (camino de siempre). Detalle: docs/03-modulos/mercadopago-point.md "Cobro desde el POS".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebCore.Models.DTO;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    public partial class VentasController
    {
        // Point elegido en el POS: vale hasta el logout (decision 8), por eso vive en la Session del usuario.
        private const string SesionPointElegido = "MpPointElegidoPOS";

        private MpCobroServicios? ServiciosPoint() => HttpContext.RequestServices.GetService<MpCobroServicios>();

        // PC autorizada desde la que se usa el POS (cookie de dispositivo seguro). null si no esta autorizada.
        // Limite conocido: una PC autorizada solo por el numero de serie del agente de impresion (sin la cookie autorizada)
        // no se reconoce aca; el POS funciona igual, sin Point predeterminado ni "ultimo usado" de esa PC.
        private int? DispositivoActualId()
        {
            string? token = Request.Cookies[WebCore.Helpers.DispositivoNavegador.CookieToken];
            if (string.IsNullOrEmpty(token)) return null;
            try
            {
                var dispositivo = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(_empresa)
                    .ObtenerPorSerie(Negocio.DispositivoSeguro.SerieDeToken(token), _empresa.IdEmpresa);
                return dispositivo == null || dispositivo.Bloqueado ? (int?)null : dispositivo.Id;
            }
            catch (Exception ex)
            {
                // Sin PC identificada el POS sigue: solo se pierde el Point predeterminado y el ultimo usado.
                _logger.LogWarning(ex, "Mercado Pago: no se pudo identificar la PC autorizada del POS.");
                return null;
            }
        }

        // Contexto de la sucursal para MpPosPoints (Points, cuentas, titulares que pueden facturar). null si no aplica.
        private MpPosContexto? ContextoPointsPos(int idSucursal)
        {
            var points = WebCore.Infrastructure.NegocioFactory.CrearMpPointRepository(_empresa);
            var config = WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa);
            var cuentas = WebCore.Infrastructure.NegocioFactory.CrearMpCuentaRepository(_empresa);
            if (points == null || config == null || cuentas == null || _oTitularN == null || idSucursal <= 0) return null;

            // Sin ningun Point activo en la sucursal no se consulta nada mas (el caso de casi todas las empresas).
            var lista = points.Listar().Where(p => p.Activo && p.IdSucursal == idSucursal).ToList();
            if (lista.Count == 0) return null;

            var sucursal = _oSucursalN.findById(idSucursal);
            if (sucursal == null) return null;
            var principal = _oTitularN.ObtenerPrincipal(_empresa.IdEmpresa);
            var titulares = _oTitularN.Listar(_empresa.IdEmpresa, false);

            var ctx = new MpPosContexto
            {
                IdSucursal = idSucursal,
                IdTitularSucursal = _oTitularN.ObtenerIdTitularDeSucursal(idSucursal),
                IdTitularPrincipal = principal?.IdTitular ?? 0,
                PermiteOtrosTitulares = config.PermiteOtrosTitulares(idSucursal),
                Points = lista,
                NombreTitular = titulares.ToDictionary(t => t.IdTitular, t => t.RazonSocial ?? ("titular #" + t.IdTitular)),
                TitularesFacturables = new HashSet<int>(sucursal.Empresa == null
                    ? Enumerable.Empty<int>()
                    : _oTitularN.OpcionesParaSucursal(sucursal.Empresa, sucursal).Where(o => o.Disponible).Select(o => o.IdTitular))
            };
            foreach (int idTitular in lista.Select(p => p.IdTitular).Distinct())
                ctx.EstadoCuenta[idTitular] = cuentas.Obtener(idTitular)?.Estado ?? Entidades.MpCuenta.EstadoSinConectar;
            return ctx;
        }

        // Datos de Points para el POS (se embeben en la vista: sin Points no hay ninguna llamada nueva). "" = sin Points.
        private string PointsPosJson(int idSucursal)
        {
            try
            {
                var ctx = ContextoPointsPos(idSucursal);
                if (ctx == null) return "";
                var lista = MpPosPoints.Listar(ctx);
                if (!MpPosPoints.HayHabilitados(lista)) return "";

                return System.Text.Json.JsonSerializer.Serialize(DatosPointsPos(ctx, lista));
            }
            catch (Exception ex)
            {
                // Un fallo armando la lista no puede romper el POS: se vende como siempre (sin Point integrado).
                _logger.LogError(ex, "Mercado Pago: no se pudo armar la lista de Points del POS (sucursal {IdSucursal}).", idSucursal);
                return "";
            }
        }

        // Lista de Points y el preseleccionado, tal como los lee pos-point.js. ctx null = la sucursal no tiene Points activos.
        private object DatosPointsPos(MpPosContexto? ctx, List<MpPosPoint> lista)
        {
            if (ctx == null) return new { points = Array.Empty<object>(), elegido = (int?)null, idTitularActivo = 0 };

            int? dispositivo = DispositivoActualId();
            var config = WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa)!;
            int activo = MpPosPoints.TitularActivo(ctx);
            int? ultimo = dispositivo.HasValue ? config.UltimoPoint(dispositivo.Value, activo) : null;
            int? predeterminado = dispositivo.HasValue ? config.ObtenerDispositivo(dispositivo.Value)?.IdPointPredeterminado : null;
            int? elegido = MpPosPoints.Elegir(lista, HttpContext.Session.GetInt32(SesionPointElegido), ultimo, predeterminado);

            return new
            {
                points = lista.Select(p => new
                {
                    id = p.IdPoint,
                    alias = p.Alias,
                    idTitular = p.IdTitular,
                    titular = p.NombreTitular,
                    otroTitular = p.OtroTitular,
                    habilitado = p.Habilitado,
                    motivo = p.Motivo
                }),
                elegido,
                idTitularActivo = activo
            };
        }

        // ------------------------------------------------------------------ endpoints del POS

        // Crea el cobro y manda el monto al Point. Mismas validaciones que FinalizarVenta (PrepararVentaPos); si el carrito
        // ya era una venta registrada devuelve esa venta como FinalizarVenta (yaRegistrada).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearCobroPoint([FromBody] CrearCobroPointRequest pedido, CancellationToken ct)
        {
            try
            {
                var request = pedido?.Venta;
                if (request == null || pedido!.IdPoint <= 0) return Json(new { point = true, ok = false, msg = "Falta el Point o la venta." });

                // Solo venta nueva, pago simple con Debito/Credito/Qr (pago mixto y cobro de saldo siguen manuales en v1).
                if (request.IdVenta > 0 || request.SoloFormaPago || request.EsPagoMixto || request.CobroSaldo != null
                    || !MpPosPoints.FormaVaAlPoint(request.FormaPago))
                    return Json(new { point = true, ok = false, msg = "Esta venta no se puede cobrar con el Point integrado. Cobrala de la forma de siempre." });

                var servicios = ServiciosPoint();
                var servicio = servicios?.Crear(_empresa.IdEmpresa);
                if (servicio == null) return Json(new { point = true, ok = false, msg = "Mercado Pago no está configurado en este servidor." });

                // Sin clave de carrito (cliente viejo) se genera una: es la que evita duplicar la venta al aprobarse.
                if (!request.ClientId.HasValue) request.ClientId = Guid.NewGuid();

                var corte = PrepararVentaPos(request, out var prep);
                if (corte != null) return corte;

                // El Point tiene que estar entre los habilitados para esta sucursal (titular que puede facturar, cuenta
                // conectada, modo integrado). Es la misma lista que ve el POS.
                var ctx = ContextoPointsPos(prep.User.IdSucursal);
                var lista = ctx == null ? new List<MpPosPoint>() : MpPosPoints.Listar(ctx);
                var opcion = lista.FirstOrDefault(p => p.IdPoint == pedido.IdPoint);
                // El POS pudo quedar abierto con una lista vieja (Point movido de sucursal, desactivado, cuenta vencida):
                // se le manda la lista de ahora ("pos") para que la actualice sin recargar.
                if (opcion == null || !opcion.Habilitado)
                    return Json(new
                    {
                        point = true,
                        ok = false,
                        msg = opcion?.Motivo ?? "Ese Point ya no está disponible en esta sucursal.",
                        pos = DatosPointsPos(ctx, lista)
                    });

                decimal total = MpCobroPosService.MontoCobro(prep.Venta.getImporteVenta(prep.Venta));
                var r = await servicio.CrearAsync(new MpCrearCobroPedido
                {
                    IdSucursal = prep.User.IdSucursal,
                    IdPoint = pedido.IdPoint,
                    IdDispositivo = DispositivoActualId(),
                    IdUsuario = prep.User.Id,
                    FormaPago = request.FormaPago,
                    Snapshot = new MpVentaSnapshot
                    {
                        Request = request,
                        IdOperador = prep.Operador.Id,
                        IdUsuario = prep.User.Id,
                        IdSucursal = prep.User.IdSucursal,
                        FechaVenta = prep.Venta.FechaVenta,
                        ClientId = request.ClientId!.Value,
                        Total = total
                    }
                }, ct);

                if (r.Ok) HttpContext.Session.SetInt32(SesionPointElegido, pedido.IdPoint);
                if (r.PointOcupado && r.IdUsuarioOcupado.HasValue && r.OcupadoDesdeUtc.HasValue)
                    r.Mensaje = MpCobroPosService.MensajeOcupado(r.MontoOcupado,
                        NombreCajero(r.IdUsuarioOcupado.Value), r.IdUsuarioOcupado.Value == prep.User.Id,
                        DateTime.UtcNow - r.OcupadoDesdeUtc.Value);
                return Json(RespuestaCobro(r));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mercado Pago: error al crear el cobro con Point.");
                Response.StatusCode = 500;
                return Json(new { point = true, ok = false, msg = "No se pudo enviar el cobro al Point. Probá de nuevo o cobrá de otra forma." });
            }
        }

        // Estado del cobro para el POS (consulta cada ~2 s). Si hace mas de 5 s que no se pregunta a Mercado Pago, se pregunta.
        [HttpGet]
        public async Task<IActionResult> EstadoCobroPoint(int idCobro, bool verificar, CancellationToken ct)
        {
            var (servicio, error) = ServicioParaCobro(idCobro);
            if (servicio == null) return Json(new { point = true, ok = false, msg = error });
            var r = await servicio.ProcesarAsync(idCobro, "pos", _usuarioActual.Id, ct, forzarConsulta: verificar);
            return Json(RespuestaCobro(r));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarCobroPoint(int idCobro, CancellationToken ct)
        {
            var (servicio, error) = ServicioParaCobro(idCobro);
            if (servicio == null) return Json(new { point = true, ok = false, msg = error });
            var r = await servicio.CancelarAsync(idCobro, _usuarioActual.Id, ct);
            return Json(RespuestaCobro(r));
        }

        // El POS levanto el cobro aprobado y paso a facturacion: se marca recogido, termina la autorizacion provisoria de
        // bonificar (como al finalizar una venta) y se recuerda el Point como ultimo usado en esta PC.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RecogerCobroPoint(int idCobro, string posInstanceId)
        {
            var cobros = WebCore.Infrastructure.NegocioFactory.CrearMpCobroRepository(_empresa);
            var cobro = cobros?.Obtener(idCobro);
            if (cobro == null || cobro.IdSucursal != _usuarioActual.IdSucursal || !cobro.IdVenta.HasValue)
                return Json(new { ok = false });

            cobros!.MarcarRecogido(idCobro);
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(
                HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId,
                Negocio.AutorizacionesProvisoriasPos.AccionBonificar, null, "guardado");

            try
            {
                int? dispositivo = DispositivoActualId();
                var ctx = ContextoPointsPos(cobro.IdSucursal);
                if (dispositivo.HasValue && ctx != null && cobro.IdPoint.HasValue)
                    WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa)!
                        .GuardarUltimoPoint(dispositivo.Value, MpPosPoints.TitularActivo(ctx), cobro.IdPoint.Value);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mercado Pago: no se pudo guardar el ultimo Point usado (cobro {IdCobro}).", idCobro);
            }
            return Json(new { ok = true, ventaId = cobro.IdVenta, idTitular = cobro.IdTitular });
        }

        // Cambio de Point desde el selector del POS: vale hasta el logout.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ElegirPointPOS(int idPoint)
        {
            var ctx = ContextoPointsPos(_usuarioActual.IdSucursal);
            var opcion = ctx == null ? null : MpPosPoints.Listar(ctx).FirstOrDefault(p => p.IdPoint == idPoint && p.Habilitado);
            if (opcion == null) return Json(new { point = true, ok = false, msg = "Ese Point no está disponible." });
            HttpContext.Session.SetInt32(SesionPointElegido, idPoint);
            return Json(new { ok = true });
        }

        // Al abrir el POS: cobros aprobados de esta PC (o de este usuario) que todavia no pasaron a facturacion.
        [HttpGet]
        public IActionResult CobrosPointSinRecoger()
        {
            var cobros = WebCore.Infrastructure.NegocioFactory.CrearMpCobroRepository(_empresa);
            if (cobros == null) return Json(new { ok = true, cobros = Array.Empty<object>() });
            var lista = cobros.ListarSinRecoger(_usuarioActual.IdSucursal, DispositivoActualId(), _usuarioActual.Id);
            return Json(new
            {
                ok = true,
                cobros = lista.Select(c => new { idCobro = c.Id, ventaId = c.IdVenta, idTitular = c.IdTitular, monto = c.Monto, clientId = c.ClientIdVenta })
            });
        }

        // ------------------------------------------------------------------ auxiliares

        // Nombre del cajero para el cartel de Point ocupado. null si no se encuentra (el cartel sale sin nombre).
        private string? NombreCajero(int idUsuario)
        {
            try
            {
                return _oUsuarioN.getUsuarioById(idUsuario)?.Nombre;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mercado Pago: no se pudo leer el cajero {IdUsuario} del cobro que ocupa el Point.", idUsuario);
                return null;
            }
        }

        // Servicio de cobro para un cobro de la sucursal del usuario (los de otra sucursal no se tocan desde este POS).
        private (MpCobroPosService? Servicio, string Error) ServicioParaCobro(int idCobro)
        {
            var cobro = WebCore.Infrastructure.NegocioFactory.CrearMpCobroRepository(_empresa)?.Obtener(idCobro);
            if (cobro == null) return (null, "El cobro no existe.");
            if (cobro.IdSucursal != _usuarioActual.IdSucursal) return (null, "El cobro es de otra sucursal.");
            var servicio = ServiciosPoint()?.Crear(_empresa.IdEmpresa);
            return servicio == null ? (null, "Mercado Pago no está configurado en este servidor.") : (servicio, "");
        }

        // Nombres explicitos (minuscula): el POS los lee tal cual.
        // point = true: respuesta del cobro con Point (no un rechazo de la venta misma, que arma PrepararVentaPos).
        private static object RespuestaCobro(MpCobroRespuesta r) => new
        {
            point = true,
            ok = r.Ok,
            msg = r.Mensaje,
            idCobro = r.IdCobro,
            estado = r.Estado,
            monto = r.Monto,
            ventaId = r.IdVenta,
            idTitular = r.IdTitular,
            final = r.Final,
            volverAFormaPago = r.VolverAFormaPago,
            sinTomar = r.SinTomar,
            cancelacionPendiente = r.CancelacionPendiente,
            pointOcupado = r.PointOcupado,
            idCobroOcupado = r.IdCobroOcupado,
            yaRegistrada = r.YaRegistrada
        };

        // "Ingresé el cobro manualmente" (la venta ya se guardo por el camino de siempre): registra el cobro manual para
        // la conciliacion y cancela la orden pendiente si la habia. Mejor esfuerzo: un fallo aca no deshace la venta.
        private void RegistrarCobroPointManual(FinalizarVentaRequest request, Entidades.Venta venta, int idVenta, Entidades.Usuario user)
        {
            try
            {
                var servicio = ServiciosPoint()?.Crear(_empresa.IdEmpresa);
                if (servicio == null) return;
                var manual = request.PointManual!;
                int idSucursal = user.IdSucursal;
                int? dispositivo = DispositivoActualId();

                // Point a registrar: el elegido en el POS, si no el predeterminado de la PC; el titular es el de ese Point
                // o, sin Point, el activo de la sucursal.
                var points = WebCore.Infrastructure.NegocioFactory.CrearMpPointRepository(_empresa)!;
                int? idPoint = manual.IdPoint;
                if (!idPoint.HasValue && dispositivo.HasValue)
                    idPoint = WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa)?.ObtenerDispositivo(dispositivo.Value)?.IdPointPredeterminado;
                var point = idPoint.HasValue ? points.Obtener(idPoint.Value) : null;
                if (point != null && point.IdSucursal != idSucursal) point = null;
                int idTitular = point?.IdTitular
                                ?? _oTitularN?.ObtenerIdTitularDeSucursal(idSucursal)
                                ?? _oTitularN?.ObtenerPrincipal(_empresa.IdEmpresa)?.IdTitular
                                ?? 0;
                if (idTitular <= 0) return;

                decimal monto = MpCobroPosService.MontoCobro(venta.getImporteVenta(venta));
                servicio.RegistrarManual(idSucursal, idTitular, point?.Id, dispositivo, user.Id, request.FormaPago, monto, idVenta, manual.NroOperacion);

                if (manual.IdCobroPendiente.HasValue)
                    servicio.CancelarAsync(manual.IdCobroPendiente.Value, user.Id, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Mercado Pago: la venta {IdVenta} se guardo pero no se pudo registrar el cobro manual del Point.", idVenta);
            }
        }

        // La factura de una venta cobrada con Point: guarda con que titular se facturo (auditado si no es el que cobro).
        private void RegistrarTitularFacturaPoint(int idVenta, int? idTitular)
        {
            if (!idTitular.HasValue || idTitular.Value <= 0) return;
            try
            {
                WebCore.Infrastructure.NegocioFactory.CrearMpCobroRepository(_empresa)?.RegistrarTitularFactura(idVenta, idTitular.Value, _usuarioActual?.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Mercado Pago: no se pudo registrar el titular de la factura de la venta {IdVenta}.", idVenta);
            }
        }
    }
}
