// Atencion ("Marcar atendido"), historial y eliminacion de Egresos de Caja. Las reglas estan en Negocio.CierreCaja y
// EgresoCajaReglas; aca solo se resuelve quien es la persona, que puede ver y como se responde a la pantalla.
// Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class CajasController
    {
        private const string MensajeOperadorVencido = "Tu autorización venció. Recargá la página e ingresá de nuevo con tu usuario.";

        private bool PuedeEliminarEgresos()
        {
            return _usuarioActual.Admin && !_usuarioActual.EsUsuarioProduccion;
        }

        private static List<int> IdsDeEgresos(DataTable dt)
        {
            if (dt == null || !dt.Columns.Contains("id")) return new List<int>();
            return dt.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["id"])).Where(id => id > 0).ToList();
        }

        // Datos que la tabla del listado necesita para la columna Atencion y el boton Eliminar. Devuelve las filas que pasan el
        // filtro Atencion (se filtra aca para que Items y Total coincidan con lo que se ve).
        private DataTable PrepararAtencionEgresos(DataTable dt, string filtroAtencion, Entidades.Usuario persona, int idSucursal)
        {
            var atenciones = _oCierreN.obtenerAtencionEgresos(IdsDeEgresos(dt));

            dt = EgresosCajaListado.FiltrarPorAtencion(dt, atenciones, filtroAtencion);

            ViewBag.Atenciones = atenciones;
            ViewBag.FiltroAtencion = filtroAtencion;
            ViewBag.IdPersonaAtencion = persona.Id;
            ViewBag.NombrePersonaAtencion = persona.Nombre ?? "";
            ViewBag.PersonaAtencionAdmin = persona.Admin;
            ViewBag.SinAtenderTotal = _oCierreN.obtenerResumenSinAtender(idSucursal, EgresosCajaListado.PrimeraFechaVisible(persona, DateTime.Today)).Cantidad;

            var eliminables = new HashSet<int>();
            if (PuedeEliminarEgresos())
            {
                // El listado no trae Tabla / IdTabla: se leen para saber cuales son egresos "puros".
                foreach (var egreso in _oCierreN.getEgresosCajaByIds(IdsDeEgresos(dt)))
                {
                    if (egreso != null && Negocio.EgresoCajaReglas.MotivoNoEliminable(egreso) == null)
                        eliminables.Add(egreso.Id);
                }
            }
            ViewBag.IdsEgresosEliminables = eliminables;

            return dt;
        }

        // ===== Atencion =====
        // Quien esta mirando los egresos: con la cuenta compartida de produccion, el operador que se autentico para entrar.
        private Entidades.Usuario? PersonaEnEgresos()
        {
            return _usuarioActual.EsUsuarioProduccion ? ObtenerOperadorEgresosCaja() : _usuarioActual;
        }

        // null si la persona puede ver ese egreso; si no, el motivo.
        private string? MotivoSinAccesoAEgreso(Entidades.Usuario? persona, int idEgreso)
        {
            if (persona == null) return MensajeOperadorVencido;

            var egreso = _oCierreN.obtenerEgresoConVinculo(idEgreso);
            if (egreso == null) return "El egreso de caja no existe.";

            return _oUsuarioN.tienePermiso(persona, Entidades.Permisos.EgresoCaja.VerEgresosCaja, egreso.Fecha.Date, -1)
                ? null
                : "No tiene permisos para ver este egreso de caja.";
        }

        private JsonResult CambiarAtencion(int id, Func<Entidades.Usuario, Negocio.ResultadoEgreso> accion)
        {
            try
            {
                var persona = PersonaEnEgresos();
                string? sinAcceso = MotivoSinAccesoAEgreso(persona, id);
                if (sinAcceso != null) return Json(new { ok = false, mensaje = sinAcceso });

                var resultado = accion(persona!);
                return Json(new { ok = resultado.Ok, mensaje = resultado.Mensaje });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Error al cambiar la atencion del egreso " + id + ": " + ex);
                return Json(new { ok = false, mensaje = "No se pudo guardar la atención del egreso." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult MarcarEgresoAtendido(int id, DateTime? fecha = null, string? observacion = null, string? observacionVista = null)
        {
            return CambiarAtencion(id, persona => _oCierreN.marcarEgresoAtendido(id, fecha, persona, DateTime.Now, observacion, observacionVista));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult CambiarFechaAtencionEgreso(int id, DateTime? fecha)
        {
            if (!fecha.HasValue) return Json(new { ok = false, mensaje = "Ingresá la fecha y hora de atención." });
            return CambiarAtencion(id, persona => _oCierreN.cambiarFechaAtencionEgreso(id, fecha.Value, persona, DateTime.Now));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult QuitarEgresoAtendido(int id, string? observacion = null, string? observacionVista = null)
        {
            return CambiarAtencion(id, persona => _oCierreN.quitarEgresoAtendido(id, persona, observacion, observacionVista));
        }

        [HttpGet]
        public JsonResult HistorialEgresoCaja(int id)
        {
            var persona = PersonaEnEgresos();
            string? sinAcceso = MotivoSinAccesoAEgreso(persona, id);
            if (sinAcceso != null) return Json(new { ok = false, mensaje = sinAcceso });

            var lineas = _oCierreN.obtenerHistorialEgreso(id)
                .Select(l => new { fecha = Negocio.EgresoCajaReglas.Fecha(l.Fecha), texto = Negocio.EgresoCajaReglas.Texto(l) })
                .ToList();
            return Json(new { ok = true, lineas });
        }

        // ===== Eliminacion (solo administradores, solo egresos sin compra ni cuenta corriente) =====
        // Mismo flujo y mismo script que Compras / Stock / Movimientos (wwwroot/Scripts/app/eliminar-registro.js).
        [HttpGet]
        public JsonResult PrevisualizarEliminacionEgreso(int id)
        {
            if (!PuedeEliminarEgresos())
                return Json(new { ok = false, mensaje = "Solo un administrador puede eliminar egresos de caja." });

            var egreso = _oCierreN.obtenerEgresoConVinculo(id);
            if (egreso == null)
                return Json(new { ok = false, mensaje = "El egreso de caja no existe o ya fue eliminado." });

            var culturaAr = new CultureInfo("es-AR");
            var bloqueos = new List<string>();
            string? bloqueo = Negocio.EgresoCajaReglas.MotivoNoEliminable(egreso);
            if (bloqueo != null) bloqueos.Add(bloqueo);

            var avisos = new List<string>();
            if (_oCierreN.obtenerAtencionEgresos(new[] { id }).TryGetValue(id, out var atencion) && atencion.Atendido)
                avisos.Add("Está marcado atendido por " + atencion.Usuario + " (" + Negocio.EgresoCajaReglas.Fecha(atencion.FechaAtencion!.Value) + ").");

            int idSucursal = egreso.Sucursal != null ? egreso.Sucursal.idSucursal : 0;
            return Json(new
            {
                ok = true,
                modulo = Entidades.AuditoriaEliminacion.ModuloEgreso,
                idRegistro = id,
                tipo = _oCierreN.NombreTipoEgreso(egreso.IdTipoEgresoCaja),
                fecha = egreso.Fecha.ToString("dd/MM/yyyy HH:mm", culturaAr),
                sucursal = idSucursal > 0 ? _oSucursalN.findById(idSucursal)?.SucursalNombre ?? "" : "",
                importeTexto = "$ " + ((double)egreso.Monto).ToString("N2", culturaAr),
                descripcion = egreso.Descripcion ?? "",
                bloqueos,
                avisos,
                lineas = Array.Empty<object>()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EliminarEgreso(int id, string motivo, int idUsuarioAutoriza, string clave, bool confirmarCajaCerrada = false)
        {
            try
            {
                if (!PuedeEliminarEgresos())
                    return Json(new { ok = false, mensaje = "Solo un administrador puede eliminar egresos de caja." });

                // Usuario y contraseña en cada eliminacion (limite de intentos por sesion).
                var auth = WebCore.Helpers.ReautenticacionEliminacion.Validar(HttpContext.Session, _usuarioActual, idUsuarioAutoriza, clave, _oUsuarioN);
                if (!auth.Ok) return Json(WebCore.Helpers.EliminacionRegistroWeb.RevalidacionFallidaJson(auth));
                var persona = auth.Usuario!;

                var egreso = _oCierreN.obtenerEgresoConVinculo(id);
                if (egreso == null)
                    return Json(new { ok = false, mensaje = "El egreso de caja no existe o ya fue eliminado." });

                string? bloqueo = Negocio.EgresoCajaReglas.MotivoNoEliminable(egreso);
                if (bloqueo != null) return Json(new { ok = false, mensaje = bloqueo });

                // Eliminar un egreso de una caja ya cerrada deja ese cierre inconsistente: se confirma y se registra.
                var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
                var cajasCerradas = cajaCerradaN.Evaluar(new Negocio.CajaCerradaConsulta(
                    egreso.CreadoPor, egreso.Sucursal != null ? egreso.Sucursal.idSucursal : 0, egreso.Fecha));
                if (cajasCerradas.Count > 0 && !confirmarCajaCerrada)
                {
                    return Json(WebCore.Helpers.CajaCerradaRespuesta.Confirmacion(
                        cajasCerradas,
                        new List<string> { WebCore.Helpers.CajaCerradaRespuesta.LineaImporte("Se elimina el egreso #" + id, egreso.Monto, 0) },
                        "eliminar"));
                }

                var resultado = _oCierreN.eliminarEgreso(id, persona, _usuarioActual, motivo, WebCore.Helpers.ClientIp.Obtener(HttpContext));
                if (!resultado.Ok) return Json(new { ok = false, mensaje = resultado.Mensaje });

                cajaCerradaN.Registrar(
                    Entidades.AuditoriaCierreCaja.OrigenEgreso, id, Entidades.AuditoriaCierreCaja.AccionEliminacion,
                    cajasCerradas, persona.Id, persona.Nombre, egreso.Monto, null, null, null,
                    "Egreso de caja: " + (egreso.Descripcion ?? ""));

                return Json(new { ok = true, mensaje = resultado.Mensaje });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Error al eliminar el egreso de caja " + id + ": " + ex);
                return Json(new { ok = false, mensaje = "Error al eliminar el egreso de caja." });
            }
        }
    }
}
