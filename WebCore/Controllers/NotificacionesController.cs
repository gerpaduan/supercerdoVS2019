// Notificaciones/advertencias para el administrador (campana del topbar) y detalle de las ventas en
// curso y de los "productos pesados sin agregar". Solo Postgres. Solo admin (mismo gate que
// ActividadesController), salvo los presupuestos vencidos: tambien para quien puede modificar presupuestos, que ve
// unicamente esos avisos y solo los de su sucursal (2026-12-23). Ver docs/DECISIONS.md "Ventas en curso: borrador en servidor y advertencias
// del POS".
//
// La deteccion de ventas interrumpidas es PEREZOSA: no hay proceso en segundo plano, se calcula cuando
// el admin consulta (Resumen). El rastro existe igual desde el primer latido y /Actividades lo muestra
// con su fecha real, aunque ningun admin haya abierto la app.
using Microsoft.AspNetCore.Mvc;
using System.Globalization;
using WebCore.Models;
using WebCore.Models.DTO;

namespace WebCore.Controllers
{
    public class NotificacionesController : Controller
    {
        // Ventana de contexto de patron (ultimos N dias) en el detalle de advertencias.
        private const int DiasContexto7 = 7;
        private const int DiasContexto30 = 30;

        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly WebCore.Services.ICertificadoArcaEstado _certificadoArca;

        public NotificacionesController(WebCore.Services.IUsuarioSesionService sesion, WebCore.Services.ICertificadoArcaEstado certificadoArca)
        {
            _sesion = sesion;
            _certificadoArca = certificadoArca;
        }

        private bool EsAdmin => _sesion.UsuarioActual.Admin;

        private Negocio.VentaBorrador CrearNegocio() => WebCore.Infrastructure.NegocioFactory.CrearVentaBorrador(_sesion.Empresa);

        // Borradores de Compras/Stock/Movimientos/Embutidos (ver docs/DECISIONS.md "Borradores de
        // Compras/Stock/Movimientos/Embutidos"). Repositorio propio, pero misma tabla fisica
        // "notificaciones" que CrearNegocio(): Resumen/Atender siguen usando Negocio.VentaBorrador para
        // leer/atender (no se duplica ese CRUD en Negocio.BorradorGenerico).
        private Negocio.BorradorGenerico CrearNegocioGenerico() => WebCore.Infrastructure.NegocioFactory.CrearBorradorGenerico(_sesion.Empresa);

        // URL del detalle de una notificacion segun su tipo.
        private string DetalleUrl(Entidades.Notificacion n)
        {
            if (n.Tipo == Entidades.Notificacion.TipoProductoSinAgregar
                && Entidades.Notificacion.TryDecodificarRefIdOperadorDia(n.RefId, out int idOperador, out DateTime dia))
            {
                return Url.Action("DetalleProductoSinAgregar", "Notificaciones",
                    new { idOperador, dia = dia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }) ?? "";
            }

            if (n.Tipo == Entidades.Notificacion.TipoPresupuestoVencido)
                return Url.Action("DetallePresupuestoVencido", "Notificaciones", new { idNotificacion = n.Id }) ?? "";

            if (n.Tipo != null && n.Tipo.StartsWith(Entidades.Notificacion.PrefijoBorradorGenericoDescartado, StringComparison.Ordinal))
            {
                string modulo = n.Tipo.Substring(Entidades.Notificacion.PrefijoBorradorGenericoDescartado.Length);
                return Url.Action("DetalleBorradorGenerico", "Notificaciones", new { id = (int)n.RefId, modulo, idNotificacion = n.Id }) ?? "";
            }

            if (n.Tipo != null && n.Tipo.StartsWith(Entidades.Notificacion.PrefijoBorradorGenericoInterrumpido, StringComparison.Ordinal))
            {
                string modulo = n.Tipo.Substring(Entidades.Notificacion.PrefijoBorradorGenericoInterrumpido.Length);
                return Url.Action("DetalleBorradorGenerico", "Notificaciones", new { id = (int)n.RefId, modulo, idNotificacion = n.Id }) ?? "";
            }

            if (WebCore.Helpers.CampanaNotificaciones.EsDeVentaEnCurso(n.Tipo))
                return Url.Action("DetalleBorrador", "Notificaciones", new { id = (int)n.RefId, idNotificacion = n.Id }) ?? "";

            // El resto, incluido un tipo nuevo: su RefId NO es el de una venta en curso, asi que va al detalle simple.
            return Url.Action("DetalleAviso", "Notificaciones", new { idNotificacion = n.Id }) ?? "";
        }

        // Avisos agrupados por lo que piden (decidir, controlar, sin guardar).
        private List<NotificacionGrupoVm> GruposCampana(IEnumerable<Entidades.Notificacion> pendientes) =>
            WebCore.Helpers.CampanaNotificaciones.Agrupar(pendientes, DateTime.Now, DetalleUrl);

        // ===== Presupuestos por vencer o vencidos (2026-12-23 y 2026-12-24 (d), ver docs/DECISIONS.md) =====
        // Tope al contar los avisos de quien no es admin (el globo muestra "99+").
        private const int MaximoPresupuestosContados = 100;
        private const string MensajePresupuestoYaResuelto = "Este aviso ya fue resuelto o el presupuesto cambió.";

        private Contratos.IPresupuestoVencidoRepository CrearPresupuestosVencidos() =>
            WebCore.Infrastructure.NegocioFactory.CrearPresupuestoVencidoRepository(_sesion.Empresa);

        // El admin decide sobre todas las sucursales (null); el resto, solo la suya (igual que al modificar un expendio).
        private int? SucursalPresupuestos => EsAdmin ? null : _sesion.UsuarioActual.IdSucursal;

        // Deteccion perezosa, como las demas: se calcula cuando alguien consulta la campana.
        private void SincronizarPresupuestosVencidos() => CrearPresupuestosVencidos().SincronizarAvisos(
            DateTime.Today, Negocio.PresupuestosVencidos.DiasHaciaAtras, Negocio.PresupuestosVencidos.DiasDeAnticipacion,
            Negocio.SectorPuntoExpendio.DiasCaducidadPresupuestoPorDefecto);

        [HttpGet]
        public IActionResult DetallePresupuestoVencido(int idNotificacion)
        {
            if (!WebCore.Helpers.PresupuestosVencidosAcceso.Puede(_sesion)) return StatusCode(403);

            var presupuesto = ObtenerPresupuesto(idNotificacion);
            return presupuesto == null
                ? Content(MensajePresupuestoYaResuelto, "text/plain; charset=utf-8")
                : PartialView("_DetallePresupuestoVencido", presupuesto);
        }

        private Entidades.PresupuestoVencido ObtenerPresupuesto(int idNotificacion) => CrearPresupuestosVencidos().Obtener(
            idNotificacion, SucursalPresupuestos, Negocio.SectorPuntoExpendio.DiasCaducidadPresupuestoPorDefecto);

        // Extiende la validez "dias" (desde hoy, o desde el vencimiento si todavia vale), con los mismos precios, y cierra el
        // aviso para todos.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExtenderPresupuesto(int id, int dias)
        {
            if (!WebCore.Helpers.PresupuestosVencidosAcceso.Puede(_sesion)) return StatusCode(403, new { ok = false });

            var presupuesto = ObtenerPresupuesto(id);
            if (presupuesto == null) return Json(new { ok = false, msg = MensajePresupuestoYaResuelto });

            DateTime? nueva = Negocio.PresupuestosVencidos.ResolverExtension(DateTime.Today, presupuesto.CaducaEl, dias, out string error);
            if (!nueva.HasValue) return Json(new { ok = false, msg = error });

            return DecidirPresupuesto(id, () => CrearPresupuestosVencidos().Extender(id, SucursalPresupuestos, nueva.Value,
                _sesion.UsuarioActual.Id, Negocio.SectorPuntoExpendio.DiasCaducidadPresupuestoPorDefecto));
        }

        // Saca los avisos de ese presupuesto solo para quien lo descarta, para siempre.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DescartarPresupuesto(int id)
        {
            if (!WebCore.Helpers.PresupuestosVencidosAcceso.Puede(_sesion)) return StatusCode(403, new { ok = false });

            return DecidirPresupuesto(id, () => CrearPresupuestosVencidos().Descartar(id, SucursalPresupuestos, _sesion.UsuarioActual.Id));
        }

        private IActionResult DecidirPresupuesto(int id, Func<bool> accion)
        {
            try
            {
                return accion() ? Json(new { ok = true }) : Json(new { ok = false, msg = MensajePresupuestoYaResuelto });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo resolver el aviso de presupuesto vencido " + id + ": " + ex);
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo guardar. Probá de nuevo." });
            }
        }

        // Campana de quien no es admin: solo presupuestos vencidos de su sucursal.
        private IActionResult ResumenPresupuestos()
        {
            try
            {
                SincronizarPresupuestosVencidos();
                var pendientes = CrearPresupuestosVencidos().ListarPendientes(SucursalPresupuestos, _sesion.UsuarioActual.Id, MaximoPresupuestosContados);
                return Json(new { ok = true, habilitado = true, pendientes = pendientes.Count, grupos = GruposCampana(pendientes) });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudieron leer los presupuestos vencidos: " + ex);
                return StatusCode(500, new { ok = false });
            }
        }

        // Contador + notificaciones pendientes, agrupadas, para la campana. Lo consulta el navegador cada ~60 s mientras la
        // pestana esta visible.
        [HttpGet]
        public IActionResult Resumen()
        {
            if (!EsAdmin)
                return WebCore.Helpers.PresupuestosVencidosAcceso.Puede(_sesion) ? ResumenPresupuestos() : StatusCode(403, new { ok = false });
            // La campana muestra notificaciones de ventas en curso (POS) y de borradores de Compras/
            // Stock/Movimientos/Embutidos, dos features con flags independientes que escriben en la
            // misma tabla: se abre si cualquiera de las dos esta habilitada Y el motor tiene tabla de
            // notificaciones (Postgres; en SQL Server es etapa 2).
            if (!WebCore.Helpers.PosBorradorSettings.CampanaAdminHabilitada)
                return Json(new { ok = true, habilitado = false, pendientes = 0, grupos = Array.Empty<object>() });

            try
            {
                // Deteccion perezosa de borradores interrumpidos (Compras/Stock/Movimientos/Embutidos):
                // inserta las notificaciones nuevas ANTES de listar/contar, misma tabla fisica que usa
                // ResumenParaCampana de abajo.
                if (WebCore.Helpers.BorradorGenericoSettings.Habilitado)
                {
                    CrearNegocioGenerico().CrearNotificacionesInterrumpidas(WebCore.Helpers.BorradorGenericoSettings.MinutosSinLatidoInterrumpida);
                }

                // Aviso de certificado ARCA por vencer (evaluacion limitada a 1/hora, ver
                // CertificadoArcaEstadoService): mismo mecanismo perezoso que los borradores.
                _certificadoArca.EvaluarAviso(_certificadoArca.EmpresaActual());

                // Presupuestos vencidos: si falla se loguea y la campana sigue mostrando el resto.
                try { SincronizarPresupuestosVencidos(); }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError("No se pudieron evaluar los presupuestos vencidos: " + ex); }

                // PC que perdio los datos del POS (2026-12-26): las que hay que esperar para saber se deciden aca. Mismo criterio.
                try
                {
                    if (WebCore.Helpers.PosOfflineDisponibilidad.InstalacionesDisponibles(_sesion.Empresa))
                    {
                        WebCore.Infrastructure.NegocioFactory.CrearPosInstalacion(_sesion.Empresa).EvaluarPendientes(
                            WebCore.Helpers.PosOfflineSettings.OpcionesInstalacion, aviso => CrearNegocio().RegistrarNotificacion(aviso, false));
                    }
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError("No se pudieron evaluar las PC del POS: " + ex); }

                int pendientes = CrearNegocio().ResumenParaCampana(
                    WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida, WebCore.Helpers.CampanaNotificaciones.MaximoLeidos, out var ultimas);

                // Presupuestos que este administrador descarto: si falla se loguea y se muestran.
                try
                {
                    var descartados = CrearPresupuestosVencidos().IdsDescartados(_sesion.UsuarioActual.Id);
                    ultimas.RemoveAll(n => descartados.Contains(n.Id));
                    pendientes -= descartados.Count;
                }
                catch (Exception ex) { System.Diagnostics.Trace.TraceError("No se pudieron leer los presupuestos descartados: " + ex); }

                return Json(new { ok = true, habilitado = true, pendientes, grupos = GruposCampana(ultimas) });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, error = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Atender(int id)
        {
            if (!EsAdmin) return StatusCode(403, new { ok = false });
            if (!WebCore.Helpers.PosBorradorSettings.CampanaAdminHabilitada)
                return Json(new { ok = false });

            try
            {
                bool atendida = CrearNegocio().AtenderNotificacion(id, _sesion.UsuarioActual.Id);
                return Json(new { ok = atendida });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, error = ex.Message });
            }
        }

        // Detalle de una venta en curso: items, cliente, total, linea de tiempo de eventos y estado final.
        [HttpGet]
        public IActionResult DetalleBorrador(int id, int idNotificacion = 0)
        {
            if (!EsAdmin) return StatusCode(403);
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado) return NotFound();

            var negocio = CrearNegocio();
            var borrador = negocio.ObtenerPorId(id);
            if (borrador == null) return NotFound();

            int minutos = WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida;
            var sinConexion = WebCore.Services.BorradorPosPayload.LeerSinConexion(borrador.Payload);

            string estado;
            if (borrador.Estado == Entidades.VentaBorrador.EstadoFinalizada)
                estado = "Finalizada como venta #" + (borrador.IdVenta?.ToString(CultureInfo.InvariantCulture) ?? "?");
            else if (borrador.Estado == Entidades.VentaBorrador.EstadoDescartada)
                estado = "Descartada";
            else if (borrador.EstaInterrumpida(minutos) && sinConexion != null)
                estado = "Hecha sin conexión y no terminada: última señal de esa PC el "
                    + (sinConexion.UltimaSenalPc ?? borrador.UltimoLatido).ToString("dd/MM/yyyy HH:mm:ss", CulturaAr);
            else if (borrador.EstaInterrumpida(minutos))
                estado = "Interrumpida: sin señal desde el " + borrador.UltimoLatido.ToString("dd/MM/yyyy HH:mm:ss", CulturaAr) + " (posible corte de luz o de red)";
            else
                estado = "En curso (el cajero la está armando)";

            var modelo = new DetalleBorradorVm
            {
                Borrador = borrador,
                Items = WebCore.Services.BorradorPosPayload.ConstruirItems(borrador.Payload ?? ""),
                Eventos = negocio.ListarEventosPorBorrador(id),
                SinConexion = sinConexion,
                EstadoTexto = estado,
                Notificacion = idNotificacion > 0 ? negocio.ObtenerNotificacion(idNotificacion) : null,
                MinutosSinLatido = minutos
            };

            return PartialView("_DetalleBorradorVenta", modelo);
        }

        // Detalle de un borrador de Compras/Stock/Movimientos/Embutidos: resumen, linea de tiempo de
        // eventos y estado final. Sin desglose de items (ver DetalleBorradorGenericoVm): la vista muestra
        // el payload crudo, de solo lectura.
        // Detalle (en el modal de la campana) del aviso de una venta o apertura de caja sin conexion cuyo vendedor ya no
        // esta habilitado: el mensaje ya trae todo; solo se puede marcar como atendido.
        [HttpGet]
        public IActionResult DetalleAviso(int idNotificacion)
        {
            if (!EsAdmin) return StatusCode(403);
            if (!WebCore.Helpers.PosBorradorSettings.CampanaAdminHabilitada) return NotFound();

            var notificacion = CrearNegocio().ObtenerNotificacion(idNotificacion);
            if (notificacion == null) return NotFound();
            return PartialView("~/Views/Notificaciones/_DetalleAviso.cshtml", notificacion);
        }

        [HttpGet]
        public IActionResult DetalleBorradorGenerico(int id, string modulo, int idNotificacion = 0)
        {
            if (!EsAdmin) return StatusCode(403);
            if (!WebCore.Helpers.BorradorGenericoSettings.Habilitado) return NotFound();

            var negocio = CrearNegocioGenerico();
            var borrador = negocio.ObtenerPorId(id);
            if (borrador == null || borrador.Modulo != modulo) return NotFound();

            int minutos = WebCore.Helpers.BorradorGenericoSettings.MinutosSinLatidoInterrumpida;

            string estado;
            if (borrador.Estado == Entidades.BorradorGenerico.EstadoFinalizada)
                estado = "Guardado como #" + (borrador.IdResultado?.ToString(CultureInfo.InvariantCulture) ?? "?");
            else if (borrador.Estado == Entidades.BorradorGenerico.EstadoDescartada)
                estado = "Descartado";
            else if (borrador.EstaInterrumpida(minutos))
                estado = "Interrumpido: sin señal desde el " + borrador.UltimoLatido.ToString("dd/MM/yyyy HH:mm:ss", CulturaAr) + " (posible corte de luz o de red)";
            else
                estado = "En curso (el operador lo está armando)";

            var modelo = new DetalleBorradorGenericoVm
            {
                Borrador = borrador,
                Eventos = negocio.ListarEventosPorBorrador(id),
                EstadoTexto = estado,
                // Misma tabla fisica que Negocio.VentaBorrador: se reusa CrearNegocio() solo para leer
                // esta notificacion puntual (no se duplica ObtenerNotificacion en Negocio.BorradorGenerico).
                Notificacion = idNotificacion > 0 ? CrearNegocio().ObtenerNotificacion(idNotificacion) : null,
                MinutosSinLatido = minutos
            };

            return PartialView("_DetalleBorradorGenerico", modelo);
        }

        // Advertencias "producto pesado sin agregar" de un operador en un dia, con contexto de patron.
        [HttpGet]
        public IActionResult DetalleProductoSinAgregar(int idOperador, string dia)
        {
            if (!EsAdmin) return StatusCode(403);
            // "Producto sin agregar" solo existe en Postgres (etapa 2 en SQL Server).
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado || !WebCore.Helpers.PosBorradorSettings.SoportaNotificaciones) return NotFound();

            if (!DateTime.TryParseExact(dia ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime fecha))
                fecha = DateTime.Today;
            fecha = fecha.Date;

            var negocio = CrearNegocio();
            var eventos = negocio.ListarProductoSinAgregarDelDia(idOperador, fecha);

            DateTime manana = fecha.AddDays(1);
            long refId = Entidades.Notificacion.RefIdOperadorDia(idOperador, fecha);
            var notificacion = negocio.ListarNotificaciones(false, 200)
                .FirstOrDefault(n => n.Tipo == Entidades.Notificacion.TipoProductoSinAgregar && n.RefId == refId);

            var modelo = new DetalleProductoSinAgregarVm
            {
                IdOperador = idOperador,
                NombreOperador = eventos.Count > 0 && !string.IsNullOrWhiteSpace(eventos[0].NombreOperador) ? eventos[0].NombreOperador : ("Usuario #" + idOperador),
                Dia = fecha,
                Eventos = eventos,
                Ultimos7Dias = negocio.ResumirProductoSinAgregar(idOperador, manana.AddDays(-DiasContexto7), manana),
                Ultimos30Dias = negocio.ResumirProductoSinAgregar(idOperador, manana.AddDays(-DiasContexto30), manana),
                Notificacion = notificacion,
                SegundosUmbral = WebCore.Helpers.PosBorradorSettings.SegundosProductoSinAgregar,
                SegundosCantidadCero = WebCore.Helpers.PosBorradorSettings.SegundosCantidadCeroConfirmacion
            };

            return PartialView("_DetalleProductoSinAgregar", modelo);
        }

        // Detalle de un episodio de tara de balanza del POS (ver docs/DECISIONS.md "Taras de balanza"): linea de tiempo,
        // lineas vendidas con la tara y revision del admin. Se abre desde /Actividades (no hay notificacion).
        [HttpGet]
        public IActionResult DetalleTaraBalanza(int id)
        {
            if (!EsAdmin) return StatusCode(403);
            if (!WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado) return NotFound();

            var episodio = WebCore.Infrastructure.NegocioFactory.CrearTaraBalanza(_sesion.Empresa).Obtener(id);
            if (episodio == null) return NotFound();
            return PartialView("_DetalleTaraBalanza", episodio);
        }

        // Revision del admin sobre un episodio de tara (Justificada / Sospechosa + comentario). Mismo boton y JS que
        // "producto sin agregar" (advertencias-admin.js), con la URL en data-url.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RevisarTaraBalanza([FromBody] RevisionProductoSinAgregarRequest request)
        {
            if (!EsAdmin) return StatusCode(403, new { ok = false });
            if (!WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado) return Json(new { ok = false });

            try
            {
                if (request == null || request.Id <= 0) return Json(new { ok = false, msg = "Falta la advertencia." });

                bool ok = WebCore.Infrastructure.NegocioFactory.CrearTaraBalanza(_sesion.Empresa)
                    .Revisar(request.Id, request.Revision, request.Comentario, _sesion.UsuarioActual.Id);
                return ok ? Json(new { ok = true, revisor = _sesion.UsuarioActual.Nombre }) : Json(new { ok = false, msg = "No existe la advertencia." });
            }
            catch (ArgumentException)
            {
                return Json(new { ok = false, msg = "Revisión no válida." });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo guardar la revision de una tara de balanza: " + ex);
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo guardar la revisión." });
            }
        }

        // Guarda la revision del admin sobre una advertencia (Justificada / Sospechosa + comentario).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RevisarProductoSinAgregar([FromBody] RevisionProductoSinAgregarRequest request)
        {
            if (!EsAdmin) return StatusCode(403, new { ok = false });
            if (!WebCore.Helpers.PosBorradorSettings.Habilitado || !WebCore.Helpers.PosBorradorSettings.SoportaNotificaciones) return Json(new { ok = false });

            try
            {
                if (request == null || request.Id <= 0) return Json(new { ok = false, msg = "Falta la advertencia." });

                bool ok = CrearNegocio().RevisarProductoSinAgregar(
                    request.Id, request.Revision, request.Comentario, _sesion.UsuarioActual.Id, out string? error);
                return ok ? Json(new { ok = true, revisor = _sesion.UsuarioActual.Nombre }) : Json(new { ok = false, msg = error });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo guardar la revisión.", error = ex.Message });
            }
        }
    }
}
