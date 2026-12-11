// Eliminar ventas cargadas por error o de prueba (2026-12-10), de a una o en lote: vista previa y borrado. Las reglas
// (quien, que ventas quedan afuera, que se deshace) estan en Negocio.Venta; aca se pide usuario y contraseña, se avisa si
// toca una caja ya cerrada y se informa que se elimino y que no. Pantalla: Views/Ventas/_EliminarVentas.cshtml +
// wwwroot/Scripts/app/eliminar-ventas.js. Ver docs/DECISIONS.md "Eliminar ventas".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class VentasController
    {
        private static readonly CultureInfo CulturaEliminacionVentas = new CultureInfo("es-AR");
        private const string MensajeVentaReservada = "Es de una cuenta corriente reservada: no la podés eliminar.";
        private const string MensajeVentaInexistente = "La venta no existe o ya fue eliminada.";

        // Para mostrar los botones. La persona que pone la clave se vuelve a validar al eliminar.
        private bool PuedeEliminarVentas()
        {
            return Negocio.Venta.PuedeEliminarVentas(_usuarioActual, _usuarioActual);
        }

        private static List<int> NormalizarIdsAEliminar(int[] ids)
        {
            return (ids ?? Array.Empty<int>()).Where(id => id > 0).Distinct().ToList();
        }

        // Vista previa de una o varias ventas: cada una trae sus bloqueos (vacio = se puede eliminar).
        [HttpGet]
        public IActionResult PrevisualizarEliminacionVentas(int[] ids)
        {
            if (!PuedeEliminarVentas())
                return Json(new { ok = false, mensaje = Negocio.Venta.MensajeSoloAdminEliminaVentas });

            var lista = NormalizarIdsAEliminar(ids);
            if (lista.Count == 0) return Json(new { ok = false, mensaje = "No se eligió ninguna venta." });
            if (lista.Count > Entidades.AuditoriaEliminacion.MaximoVentasPorLote)
                return Json(new { ok = false, mensaje = "Se pueden eliminar hasta " + Entidades.AuditoriaEliminacion.MaximoVentasPorLote + " ventas por tanda." });

            try
            {
                return Json(new { ok = true, ventas = lista.Select(VistaPreviaVentaJson).ToList() });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al leer las ventas a eliminar ({Ids})", string.Join(",", lista));
                return Json(new { ok = false, mensaje = "No se pudieron leer las ventas." });
            }
        }

        private object VistaPreviaVentaJson(int idVenta)
        {
            // De una venta reservada no se devuelve ningun dato: solo que no se puede.
            if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, idVenta))
                return new { idRegistro = idVenta, bloqueos = new List<string> { MensajeVentaReservada } };

            var vista = _oVentaN.obtenerVistaPreviaEliminacion(idVenta, IgnorarFacturasPrueba);
            if (vista == null)
                return new { idRegistro = idVenta, bloqueos = new List<string> { MensajeVentaInexistente } };

            return new
            {
                idRegistro = vista.IdRegistro,
                tipo = vista.TipoRegistro,
                fecha = vista.FechaRegistro.ToString("dd/MM/yyyy HH:mm", CulturaEliminacionVentas),
                sucursal = vista.SucursalNombre,
                persona = vista.PersonaNombre,
                importe = vista.Importe,
                importeTexto = "$ " + vista.Importe.ToString("N2", CulturaEliminacionVentas),
                bloqueos = vista.Bloqueos,
                avisos = vista.Avisos,
                lineas = vista.Lineas.Select(l => new
                {
                    codigo = l.Codigo.HasValue ? l.Codigo.Value.ToString(CulturaEliminacionVentas) : "",
                    producto = l.Producto ?? "",
                    cantKg = l.CantKg.HasValue ? l.CantKg.Value.ToString("N3", CulturaEliminacionVentas) : "",
                    precioKg = l.PrecioKg.HasValue ? l.PrecioKg.Value.ToString("N2", CulturaEliminacionVentas) : ""
                }).ToList()
            };
        }

        // Elimina las ventas pedidas, una por transaccion: si una no se puede, las demas siguen y se informa cual y por que.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EliminarVentas(int[] ids, string motivo, int idUsuarioAutoriza, string clave, bool confirmarCajaCerrada = false)
        {
            var lista = NormalizarIdsAEliminar(ids);
            try
            {
                if (!PuedeEliminarVentas())
                    return Json(new { ok = false, mensaje = Negocio.Venta.MensajeSoloAdminEliminaVentas });
                if (lista.Count == 0 || lista.Count > Entidades.AuditoriaEliminacion.MaximoVentasPorLote)
                    return Json(new { ok = false, mensaje = "Elegí entre 1 y " + Entidades.AuditoriaEliminacion.MaximoVentasPorLote + " ventas." });

                string errorMotivo = Negocio.EliminacionRegistro.ValidarMotivo(motivo, out string motivoNormalizado);
                if (errorMotivo != null) return Json(new { ok = false, mensaje = errorMotivo });

                // Usuario y contraseña en cada eliminacion (limite de intentos por sesion); una vez para todo el lote.
                var auth = ReautenticacionEliminacion.Validar(HttpContext.Session, _usuarioActual, idUsuarioAutoriza, clave, _oUsuarioN);
                if (!auth.Ok) return Json(EliminacionRegistroWeb.RevalidacionFallidaJson(auth));
                var persona = auth.Usuario!;
                if (!Negocio.Venta.PuedeEliminarVentas(persona, _usuarioActual))
                    return Json(new { ok = false, mensaje = Negocio.Venta.MensajeSoloAdminEliminaVentas });

                var noEliminadas = new List<object>();
                var eliminables = new List<Negocio.VistaPreviaEliminacion>();
                foreach (int idVenta in lista)
                {
                    if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, idVenta))
                    {
                        noEliminadas.Add(new { id = idVenta, motivo = MensajeVentaReservada });
                        continue;
                    }
                    var vista = _oVentaN.obtenerVistaPreviaEliminacion(idVenta, IgnorarFacturasPrueba);
                    if (vista == null) noEliminadas.Add(new { id = idVenta, motivo = MensajeVentaInexistente });
                    else if (vista.Bloqueos.Count > 0) noEliminadas.Add(new { id = idVenta, motivo = string.Join(" ", vista.Bloqueos) });
                    else eliminables.Add(vista);
                }

                // Eliminar una venta de una caja ya cerrada deja ese cierre inconsistente: se confirma una vez por todo el lote.
                var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
                var cajasPorVenta = eliminables.ToDictionary(
                    v => v.IdRegistro,
                    v => cajaCerradaN.Evaluar(new Negocio.CajaCerradaConsulta(v.IdUsuarioCreador, v.IdSucursal, v.FechaRegistro)));
                var cajasAfectadas = cajasPorVenta.Values.SelectMany(c => c).GroupBy(c => c.Id).Select(g => g.First()).ToList();
                if (cajasAfectadas.Count > 0 && !confirmarCajaCerrada)
                {
                    var cambios = eliminables.Where(v => cajasPorVenta[v.IdRegistro].Count > 0)
                        .Select(v => CajaCerradaRespuesta.LineaImporte("Se elimina la venta #" + v.IdRegistro, v.Importe, 0))
                        .ToList();
                    return Json(CajaCerradaRespuesta.Confirmacion(cajasAfectadas, cambios, "eliminar"));
                }

                var eliminadas = new List<int>();
                string ip = ClientIp.Obtener(HttpContext);
                foreach (var vista in eliminables)
                {
                    try
                    {
                        var resultado = _oVentaN.eliminarVenta(vista.IdRegistro, motivoNormalizado, persona, _usuarioActual, ip, IgnorarFacturasPrueba);
                        if (!resultado.Ok)
                        {
                            noEliminadas.Add(new { id = vista.IdRegistro, motivo = resultado.Mensaje });
                            continue;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error al eliminar la venta {IdVenta}", vista.IdRegistro);
                        noEliminadas.Add(new { id = vista.IdRegistro, motivo = "Error al eliminar: revisá si sigue en el listado antes de reintentar." });
                        continue;
                    }

                    eliminadas.Add(vista.IdRegistro);
                    cajaCerradaN.Registrar(
                        Entidades.AuditoriaCierreCaja.OrigenVenta, vista.IdRegistro, Entidades.AuditoriaCierreCaja.AccionEliminacion,
                        cajasPorVenta[vista.IdRegistro], persona.Id, persona.Nombre, vista.Importe, null, vista.TipoRegistro, null,
                        "Venta eliminada: " + motivoNormalizado);
                }

                return Json(new
                {
                    ok = eliminadas.Count > 0,
                    eliminadas,
                    noEliminadas,
                    mensaje = eliminadas.Count > 0 ? "" : "No se eliminó ninguna venta."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar ventas ({Ids})", string.Join(",", lista));
                return Json(new { ok = false, mensaje = "Error al eliminar. Revisá el listado antes de reintentar." });
            }
        }
    }
}
