// Port parcial de Web/Controllers/PuntosExpendioController.cs (1286 lineas, 20 acciones) para el
// Modulo 8 (Ventas y POS) -- ver docs/DECISIONS.md y docs/10-migracion-aspnet-core/README.md. Este
// slice porta SOLO: ExpendiosGenerados/ExpendiosGeneradosData (listado de solo lectura de
// expendios ya generados) y Sectores/GuardarSector/EliminarSector (catalogo simple de sectores,
// mismo perfil de riesgo que TiposEgresoCaja de Modulo 7 -- CRUD chico, sin dinero involucrado).
//
// AGREGADO (2026-09-03, ver docs/DECISIONS.md): ImprimirPdf (PDF con QuestPDF, reemplazo de
// iTextSharp elegido por el usuario) y ObtenerDatosEmailExpendio/EnviarComprobanteEmailExpendio
// (envio real de email, autorizado explicitamente) -- portados, ver mas abajo.
//
// AGREGADO (2026-09-04, PLAN-POS.md batch 7): FinalizarPOS -- el endpoint transaccional que crea
// el expendio real (Negocio.Venta.agregarExpendio/agregarLineaExprendio), mismo patron y mismo
// nivel de verificacion que VentasController.FinalizarVenta (HTTP directo + sqlcmd, sin UI propia
// todavia). ResolverOperadorPOS/AutorizarOperadorPOS/CerrarOperadorPOS portados 2026-09-06
// (retomado del Batch 5 del plan de login/permisos reales, ver docs/DECISIONS.md) --
// exigirPermisoVentas=false a diferencia de Ventas: cualquier usuario activo puede operar
// Expendio, no solo quien tiene Ventas > Editar.
//
// Las acciones restantes del original siguen sin portar en este slice:
//  - Abrir, Guardar, BuscarProducto, BuscarProductoPorCodigo, MisExpendiosPOS.
//  - DescargarAgenteImpresion.
// ImprimirTicketHtml/ImprimirTicketPayload portados 2026-09-30 (opcion "Imprimir ticket" del modal
// post-expendio). El boton "Imprimir" de cada card de ExpendiosGenerados sigue excluido; se
// agregan botones nuevos "PDF" y "Email" en su lugar.
//
// Usuario/empresa reales via IUsuarioSesionService (login real, ver docs/DECISIONS.md
// 2026-09-06) -- ya no hay stub hardcodeado. PermisosHelper.TienePermiso(Session,
// Permisos.Venta.NuevaVenta, ...) del original (gate de ExpendiosGenerados/Guardar) se sigue
// omitiendo -- son permisos de "ver"/"nueva venta" generales del modulo, no del mecanismo de
// usuario de produccion (ya portado arriba); TODO(claude): revisar si hace falta portarlos aparte.
using Entidades;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Utilidades;
using WebCore.Models;
using WebCore.Models.DTO;
using WebCore.Services;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class PuntosExpendioController : Controller
    {
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;

        private readonly Negocio.Venta _oVentaN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Usuario _oUsuarioN;
        private readonly Negocio.Corte _oCorteN;
        private readonly Negocio.Persona _oPersonaN;
        private readonly Negocio.BarcodeInterpreter _oBarcodeInterpreter;
        private readonly Contratos.IPermisoSectoresExpendioRepository _permisoSectoresRepo;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public PuntosExpendioController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oVentaN = WebCore.Infrastructure.NegocioFactory.CrearVenta(_empresa, _param);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _oCorteN = WebCore.Infrastructure.NegocioFactory.CrearCorte(_empresa, _param);
            _oPersonaN = WebCore.Infrastructure.NegocioFactory.CrearPersona(_empresa, _param);
            _oBarcodeInterpreter = WebCore.Infrastructure.NegocioFactory.CrearBarcodeInterpreter(_empresa, _param);
            _permisoSectoresRepo = WebCore.Infrastructure.NegocioFactory.CrearPermisoSectoresExpendioRepository(_empresa);
        }

        // ===== Sectores permitidos (2026-12-22, ver docs/DECISIONS.md "Permisos: Cuentas corrientes, Ventas y puntos de
        // expendio") =====
        private const string MensajeSinPermisoExpendio = "No tenés permiso para usar los puntos de expendio (permiso Puntos de expendio).";

        // Sectores que puede usar esa persona: null = todos; vacio = ninguno. "Ventas" (modificar) sigue valiendo para todos.
        // Con SQL Server el permiso por sector no existe: null (no filtra) y rigen los chequeos de siempre.
        private HashSet<string> SectoresDe(Entidades.Usuario quien)
        {
            if (_permisoSectoresRepo == null) return null;
            bool porVentas = quien != null && _oUsuarioN.tienePermiso(quien, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, quien.Id);
            bool tiene = !porVentas && Negocio.PermisoPuntosExpendio.Tiene(quien);
            return Negocio.PermisoPuntosExpendio.Sectores(porVentas, tiene, tiene ? _permisoSectoresRepo.obtenerSectoresDeUsuario(quien.Id) : null);
        }

        // ===== Cambiar precios en el expendio (2026-12-23, ver docs/DECISIONS.md "Precios y autorizacion en el punto de
        // expendio") ===== Un solo lugar decide quien puede; el servidor lo exige al guardar (solo Postgres).
        // Vale "POS - Bonificar precios" (compartido con el POS) o, con Postgres, la casilla "Puede cambiar precios" del permiso
        // Puntos de expendio.
        private bool PuedeBonificarExpendio(Entidades.Usuario quien) =>
            quien != null && (_oUsuarioN.tienePermiso(quien, Entidades.Permisos.Venta.Bonificar, DateTime.Today, -1)
                || (WebCore.Infrastructure.NegocioFactory.UsarPostgres && Negocio.PermisoPuntosExpendio.PuedeCambiarPrecios(quien)));

        private Contratos.IAutorizacionPosRepository CrearAutorizacionPosRepo() =>
            WebCore.Infrastructure.NegocioFactory.CrearAutorizacionPosRepository(_empresa);

        // Con el permiso del operador o con la autorizacion vigente de otro usuario para esa pestaña.
        private bool PuedeBonificarExpendio(Entidades.Usuario operador, string posInstanceId) =>
            PuedeBonificarExpendio(operador)
            || WebCore.Helpers.AutorizacionProvisoriaPosHelper.Autorizante(
                HttpContext.Session, _oUsuarioN, posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionBonificar, 0, enExpendio: true) != null;

        // Precios que ese cliente tiene en presupuestos vigentes: aplicarlos no es "cambiar el precio" (pedido del usuario,
        // 2026-12-23). Si no se pueden leer, se loguea y no se acepta ninguno: se pide autorizacion, como sin presupuesto.
        private List<Negocio.PresupuestoCliente> PresupuestosVigentesDe(int? idPersona)
        {
            var repositorio = idPersona > 0 ? WebCore.Infrastructure.NegocioFactory.CrearPresupuestoClienteRepository(_empresa) : null;
            if (repositorio == null) return new List<Negocio.PresupuestoCliente>();
            try
            {
                var presupuestos = Negocio.PresupuestosCliente.Armar(repositorio.obtenerPresupuestosPorCliente(idPersona.Value));
                Negocio.PresupuestosCliente.Evaluar(presupuestos, DateTime.Now);
                return presupuestos;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudieron leer los presupuestos del cliente " + idPersona + ": " + ex);
                return new List<Negocio.PresupuestoCliente>();
            }
        }

        private static bool SinSectores(HashSet<string> sectores) => sectores != null && sectores.Count == 0;

        // Entrar a Expendios generados (y sus exports).
        private bool PuedeConsultarExpendios(Entidades.Usuario quien) =>
            _permisoSectoresRepo != null
                ? !SinSectores(SectoresDe(quien))
                : _oUsuarioN.tienePermiso(quien, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, quien.Id);

        // ===== "Usuario de produccion" para el POS de Expendio (2026-09-06, retomado del Batch 5
        // del plan de login/permisos reales, ver docs/DECISIONS.md) -- mismo patron que
        // VentasController, sin centralizar (ningun base controller comun entre ambos en WebCore).
        // Diferencia real respecto a Ventas: exigirPermisoVentas=false (no pide Ventas > Editar, ver
        // Web/Controllers/BaseController.cs:328-330; con Postgres si pide tener al menos un sector permitido, 2026-12-22) y PuedeBonificarPuntoExpendio se recalcula
        // contra el operador resuelto (antes hardcodeado a true bajo el stub). =====
        private Entidades.Usuario ResolverOperadorPOS(string posInstanceId, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;
            return ObtenerOperadorPOS(posInstanceId) ?? usuarioSesion;
        }

        private static string ClaveSessionOperadorPOS(string posInstanceId) => "OperadorPOS_" + (posInstanceId ?? "");

        private void RegistrarOperadorPOS(string posInstanceId, Entidades.Usuario operador)
        {
            HttpContext.Session.SetString(ClaveSessionOperadorPOS(posInstanceId), System.Text.Json.JsonSerializer.Serialize(operador));
        }

        private Entidades.Usuario ObtenerOperadorPOS(string posInstanceId)
        {
            var json = HttpContext.Session.GetString(ClaveSessionOperadorPOS(posInstanceId));
            return string.IsNullOrEmpty(json) ? null : System.Text.Json.JsonSerializer.Deserialize<Entidades.Usuario>(json);
        }

        private void LimpiarOperadorPOS(string posInstanceId)
        {
            HttpContext.Session.Remove(ClaveSessionOperadorPOS(posInstanceId));
        }

        // "Duplicar POS" con la cuenta de produccion (2026-11-14): el duplicado hereda al operador ya autorizado del original
        // (originalInstanceId viene en la URL del duplicado) para no volver a pedir la identificacion. Ver el helper gemelo en
        // VentasController.HeredarOperadorDelOriginalPOS.
        private void HeredarOperadorDelOriginalPOS(string modoPos, string posInstanceIdDuplicado, string originalInstanceId)
        {
            if (!string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase)) return;
            if (string.IsNullOrWhiteSpace(originalInstanceId)) return;
            string idOriginal = originalInstanceId.Trim();
            if (string.Equals(idOriginal, posInstanceIdDuplicado, StringComparison.Ordinal)) return;
            if (ObtenerOperadorPOS(posInstanceIdDuplicado) != null) return;

            var operadorOriginal = ObtenerOperadorPOS(idOriginal);
            if (operadorOriginal != null) RegistrarOperadorPOS(posInstanceIdDuplicado, operadorOriginal);
        }

        // Ver comentario identico en VentasController.ObtenerSessionIdEstable -- ASP.NET Core
        // Session no manda el Set-Cookie hasta el primer write, asi que sin esto el rate-limit
        // por sesion nunca acumula.
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }

        // exigirPermisoVentas=false: a diferencia de Ventas, no pide el permiso Ventas. Con Postgres quien se identifica tiene
        // que tener algun sector permitido (SectoresDe): el aviso sale al entrar y no recien al guardar (2026-12-22).
        private JsonResult ValidarOperadorPOS(int idUsuario, string clave, string posInstanceId, bool exigirPermisoVentas = false)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            const string mensajeGenerico = "Usuario o contraseña incorrectos, o el usuario no tiene permiso de Ventas.";

            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave) || string.IsNullOrWhiteSpace(posInstanceId))
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            bool tienePermiso = !exigirPermisoVentas ||
                (validado != null && _oUsuarioN.tienePermiso(validado, Entidades.Permisos.Venta.NuevaVenta, DateTime.Now, validado.Id));
            if (validado == null || !validado.Activo || !tienePermiso)
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            if (SinSectores(SectoresDe(validado)))
                return Json(new { ok = false, msg = validado.Nombre + " no tiene permiso para usar los puntos de expendio (permiso Puntos de expendio)." });
            // Un operador nuevo en la pestaña no hereda lo que otro usuario le autorizo al anterior.
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, null, null, "cerrado");
            RegistrarOperadorPOS(posInstanceId, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        // Taras de balanza del POS de Expendios (registro silencioso para el admin, ver docs/DECISIONS.md "Taras de balanza").
        // Mismo servicio que Ventas/POS; aca no hay venta en curso (sin clientid). Nunca devuelve un error visible.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RegistrarTaraBalanzaPOS([FromBody] WebCore.Models.DTO.TaraBalanzaRequest request)
        {
            if (!WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado) return Json(new { ok = false, deshabilitado = true });

            try
            {
                var user = _usuarioActual;
                if (request == null || user.IdSucursal == 0 || request.IdSucursalPOS != user.IdSucursal) return Json(new { ok = false });

                int idEmpresaSesion = user.IdEmpresa;
                var operador = ResolverOperadorPOS(request.PosInstanceId, user);
                int id = WebCore.Services.TaraBalanzaRegistroService.Registrar(request, Entidades.TaraBalanzaEpisodio.PantallaExpendio, user, operador,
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
                System.Diagnostics.Trace.TraceWarning("Tara de balanza descartada (PuntosExpendio/POS): " + ex.Message);
                return Json(new { ok = false });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo registrar una tara de balanza del POS de Expendios: " + ex);
                Response.StatusCode = 500;
                return Json(new { ok = false });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperadorPOS(int idUsuario, string clave, string posInstanceId)
        {
            return ValidarOperadorPOS(idUsuario, clave, posInstanceId, exigirPermisoVentas: false);
        }

        [HttpPost]
        public JsonResult CerrarOperadorPOS(string posInstanceId)
        {
            LimpiarOperadorPOS(posInstanceId);
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, null, null, "cerrado");
            return Json(new { ok = true });
        }

        // Port de Web/Controllers/BaseController.cs:272-285.
        private List<object> ObtenerUsuariosActivosEmpresaParaCombo()
        {
            var dt = _oUsuarioN.obtenerUsuarios(true);
            if (dt == null || !dt.Columns.Contains("id") || !dt.Columns.Contains("nombre"))
                return new List<object>();

            return dt.AsEnumerable()
                .Select(row => new { id = ValorInt(row, "id"), nombre = ValorString(row, "nombre") })
                .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }

        private int ValorInt(DataRow row, string columna)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return 0;

            int valor;
            return int.TryParse(Convert.ToString(row[columna]), out valor) ? valor : 0;
        }

        private string ValorString(DataRow row, string columna)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return "";

            return Convert.ToString(row[columna]) ?? "";
        }

        // Port de PuntosExpendioController.MisExpendiosPOS (F6 "Mis expendios", 2026-09-06,
        // retomado -- ver docs/DECISIONS.md). Diferencia real respecto al original: sin
        // imprimirUrl/imprimirPayloadUrl/whatsappTexto (ticket ESC/POS via agente local, no
        // portado en ningun lugar de esta migracion) -- el boton "Imprimir" de este listado abre
        // el mismo modal PDF+email ya usado al finalizar un expendio (_ModalPostPuntoExpendioBasico
        // .cshtml), reusando pdfUrl (ImprimirPdf, ya portado) en vez del ticket.
        [HttpGet]
        public JsonResult MisExpendiosPOS(string fechaDesde = null, string fechaHasta = null, int top = 100, string posInstanceId = null)
        {
            var user = _usuarioActual;
            if (user.IdSucursal == 0)
                return Json(new { ok = false, mensaje = "Sesión inválida o sucursal no seleccionada." });

            var operador = ResolverOperadorPOS(posInstanceId, user);

            try
            {
                DateTime? fechaDesdeFiltro = DateTime.TryParse(fechaDesde, out var fechaDesdeValue) ? fechaDesdeValue.Date : (DateTime?)null;
                DateTime? fechaHastaFiltro = DateTime.TryParse(fechaHasta, out var fechaHastaValue) ? fechaHastaValue.Date : (DateTime?)null;
                if (RangoFechas.Invertido(fechaDesdeFiltro, fechaHastaFiltro))
                    return Json(new { ok = false, mensaje = RangoFechas.Mensaje });
                DataTable dt = _oVentaN.obtenerExpendiosPorUsuario(user.IdSucursal, operador.Id, top <= 0 ? 100 : top, fechaDesdeFiltro, fechaHastaFiltro);
                string sucursalNombre = user.Sucursal != null ? user.Sucursal.SucursalNombre : "";
                var sectoresPermitidos = SectoresDe(operador);

                var items = dt.AsEnumerable()
                    .Where(row => Negocio.PermisoPuntosExpendio.Incluye(sectoresPermitidos, ValorString(row, "sector")))
                    .Select(row =>
                    {
                        DateTime fechaExpendio = row["fechaExpendio"] != DBNull.Value ? Convert.ToDateTime(row["fechaExpendio"]) : DateTime.MinValue;
                        int idExpendio = row["idExpendio"] != DBNull.Value ? Convert.ToInt32(row["idExpendio"]) : 0;
                        int idVenta = row["idVenta"] != DBNull.Value ? Convert.ToInt32(row["idVenta"]) : 0;
                        var expendio = idExpendio > 0 ? _oVentaN.getExpedioById(idExpendio) : null;
                        var lineas = (expendio != null ? expendio.LineasVenta : null) ?? new List<Entidades.LineaVenta>();
                        string pdfUrl = idExpendio > 0 ? Url.Action("ImprimirPdf", "PuntosExpendio", new { id = idExpendio }) : "";

                        return new
                        {
                            fecha = fechaExpendio != DateTime.MinValue ? fechaExpendio.ToString("dd/MM/yyyy") : "",
                            hora = fechaExpendio != DateTime.MinValue ? fechaExpendio.ToString("HH:mm") : "",
                            idExpendio = idExpendio,
                            identificacionExpendio = Convert.ToString(row["identificacionExpendio"] ?? ""),
                            nroRemito = ValorString(row, "nroremito"),
                            sucursal = sucursalNombre,
                            sector = Convert.ToString(row["sector"] ?? ""),
                            cantItems = Convert.ToString(row["cantItems"] ?? "0"),
                            totalKg = row["totalKg"] != DBNull.Value ? Convert.ToDecimal(row["totalKg"]) : 0m,
                            totalImporte = row["importe"] != DBNull.Value ? Convert.ToDecimal(row["importe"]) : 0m,
                            vendedor = Convert.ToString(row["vendedor"] ?? ""),
                            idVenta = idVenta,
                            estado = idVenta > 0 && idVenta != idExpendio ? "Asignado" : "Pendiente",
                            pdfUrl = pdfUrl,
                            lineas = lineas.Select(l => new
                            {
                                codigo = l.Corte != null ? l.Corte.Codigo : 0,
                                producto = l.Corte != null ? (!string.IsNullOrWhiteSpace(l.Corte.corte) ? l.Corte.corte : l.Corte.CorteDesc) : "",
                                cantKg = l.CantKg,
                                precioKg = l.PrecioKg,
                                total = l.CantKg * l.PrecioKg
                            }).ToList()
                        };
                    })
                    .ToList();

                return Json(new { ok = true, items = items });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = "No se pudieron consultar los expendios: " + ex.Message });
            }
        }

        // Port de PuntosExpendioController.POS (batch UI de Expendios, ver
        // docs/10-migracion-aspnet-core/PLAN-POS-EXPENDIOS-UI.md). Login de operador de produccion
        // portado 2026-09-06 (retomado del Batch 5 del plan de login/permisos reales, ver
        // docs/DECISIONS.md) -- exigirPermisoVentas=false, a diferencia de Ventas/POS: cualquier
        // usuario activo puede operar Expendio (Web/Controllers/BaseController.cs:328-330). Sin
        // AsegurarSucursalUsuario (no aplica: la sucursal del usuario logueado ya es fija).
        [HttpGet]
        public IActionResult POS(string sector = "", string modoPos = "original", string posInstanceId = "", string originalInstanceId = "")
        {
            var user = _usuarioActual;

            string modoPosNormalizado = string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase)
                ? "duplicado"
                : "original";
            string posInstanceIdNormalizado = string.IsNullOrWhiteSpace(posInstanceId)
                ? Guid.NewGuid().ToString("N")
                : posInstanceId.Trim();

            // Port literal de Web/Controllers/PuntosExpendioController.cs:90-100.
            var operador = user;
            bool requiereOperadorPOS = false;
            if (user.EsUsuarioProduccion)
            {
                HeredarOperadorDelOriginalPOS(modoPosNormalizado, posInstanceIdNormalizado, originalInstanceId);
                operador = ObtenerOperadorPOS(posInstanceIdNormalizado);
                // Si le sacaron el permiso despues de identificarse, se pide otro usuario.
                requiereOperadorPOS = operador == null || SinSectores(SectoresDe(operador));
            }
            operador = operador ?? user;
            ViewBag.OperadorPOSNombre = (user.EsUsuarioProduccion && !requiereOperadorPOS) ? operador.Nombre : null;

            // Sin ningun sector permitido no se entra: el aviso sale aca y no recien al guardar (2026-12-22).
            var sectoresPermitidos = SectoresDe(operador);
            if (!user.EsUsuarioProduccion && SinSectores(sectoresPermitidos))
            {
                ViewBag.Seccion = "Punto de expendio";
                ViewBag.MensajePermiso = MensajeSinPermisoExpendio;
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            // Un sector no permitido que venga en la URL se ignora: queda "sin seleccionar" y elige entre los suyos.
            string sectorNormalizado = (sector ?? "").Trim();
            if (!requiereOperadorPOS && sectorNormalizado != "" && !Negocio.PermisoPuntosExpendio.Incluye(sectoresPermitidos, sectorNormalizado))
                sectorNormalizado = "";

            // Topbar por modulo (2026-09-07, pedido explicito del usuario -- ver docs/DECISIONS.md):
            // port literal de Web/Views/PuntosExpendio/POS.cshtml -- _LayoutPOS.cshtml usa estos dos
            // ViewBag para mostrar "Punto de expendio" + el sector elegido en vez de la marca
            // generica de Ventas/POS (empresa real).
            ViewBag.PosBrandLabel = "Punto de expendio";
            ViewBag.PosBrandName = string.IsNullOrWhiteSpace(sectorNormalizado) ? "Sin seleccionar" : sectorNormalizado;
            var model = new PuntoExpendioEditVm
            {
                Sector = sectorNormalizado,
                FechaExpendio = DateTime.Now,
                IdentificacionCliente = "",
                Observaciones = "",
                EsGuardado = false,
                SectoresDisponibles = ObtenerSectores().Where(s => Negocio.PermisoPuntosExpendio.Incluye(sectoresPermitidos, s)).ToList(),
                PermiteEditarPrecio = Negocio.SectorPuntoExpendio.EsPresupuesto(sectorNormalizado),
                VendedorNombre = user.Nombre ?? "",
                SucursalNombre = user.Sucursal?.SucursalNombre ?? ""
            };

            // Sector REMITOS: se sugiere el proximo numero de remito de la sucursal (editable en el POS).
            if (Negocio.SectorPuntoExpendio.EsRemitos(sectorNormalizado) && user.IdSucursal > 0)
                model.NroRemito = _oVentaN.proximoNroRemito(user.IdSucursal);

            ViewBag.IdConsumidorFinal = _oPersonaN.getConsumidorFinal()?.idPersona ?? 0;
            // -1 = Utilidades.ValoresParametrosMetodos.IdCreadorNulo() (chequeo de "ver", no de
            // edicion) -- esa clase vive en Utilidades.csproj (WinForms), no en Utilidades.Core,
            // que es lo unico que WebCore referencia; se usa el literal directo.
            bool puedeBonificar = !requiereOperadorPOS && PuedeBonificarExpendio(operador);
            ViewBag.PuedeBonificarPuntoExpendio = puedeBonificar;
            // Sin el permiso se ofrece que autorice otro usuario (solo Postgres: ahi el servidor exige el permiso al guardar).
            bool ofrecerAutorizacion = !puedeBonificar && !requiereOperadorPOS && WebCore.Infrastructure.NegocioFactory.UsarPostgres;
            ViewBag.OfrecerAutorizacionBonificar = ofrecerAutorizacion;
            if (user.EsUsuarioProduccion || ofrecerAutorizacion)
                ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();
            // Alta rapida de producto desde el POS: GuardarRapidoPOS exige Producto.NuevoCorte sobre el
            // usuario de sesion. Se calcula aca (mismo permiso, mismo usuario) para avisar al cajero al
            // apretar "Si, dar de alta" y no recien al guardar. El server igual revalida al guardar.
            ViewBag.PuedeAltaRapidaProducto = _oUsuarioN.tienePermisoEdicion(user, Entidades.Permisos.Producto.NuevoCorte);
            ViewBag.IdSucursalPOS = user.IdSucursal;
            ViewBag.IdUsuarioPOS = user.Id;
            ViewBag.PosModoInstancia = modoPosNormalizado;
            ViewBag.PosInstanceId = posInstanceIdNormalizado;
            ViewBag.EsUsuarioProduccion = user.EsUsuarioProduccion;
            ViewBag.RequiereOperadorPOS = requiereOperadorPOS;

            // Bloqueo por inactividad del POS (2026-10-15, ver docs/DECISIONS.md "Bloqueo por inactividad").
            ViewBag.MinutosBloqueoPOS = requiereOperadorPOS ? 0 : WebCore.Helpers.BloqueoPosHelper.MinutosPara(User, operador);
            ViewBag.VendedorBloqueoPOS = operador?.Nombre ?? "";
            // Token del operador de esta pestana: lo devuelve el desbloqueo si la Session lo perdio (ver VentasController.DesbloquearPOS).
            ViewBag.TokenOperadorBloqueoPOS = (user.EsUsuarioProduccion && !requiereOperadorPOS)
                ? WebCore.Helpers.TokenOperadorPos.Crear(HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), posInstanceIdNormalizado, operador.Id)
                : "";

            return View("~/Views/PuntosExpendio/POS.cshtml", model);
        }

        // Port de PuntosExpendioController.BuscarProductoPOS -- mismo motor que
        // VentasController.BuscarProducto (Negocio.BarcodeInterpreter, codigos genericos G/G1 y
        // codigos internos de balanza 20-29), sin cambios de logica.
        [HttpGet]
        public IActionResult BuscarProductoPOS(string codigo, bool ingresoCantidadX = false)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigo))
                    return Json(new { success = false, message = "Código inválido." });

                codigo = codigo.Replace(",", ".");
                int idEmpresaSesion = _usuarioActual.IdEmpresa;

                var generico = _oBarcodeInterpreter.InterpretarCodigoGenerico(
                    codigo, ingresoCantidadX, _param.GetLong(ParamKeys.CodProdGenerico, 0L));

                if (generico.FormatoInvalido)
                    return Json(new { success = false, message = "Formato de código inválido." });

                Entidades.Corte corte;
                decimal? cantidadSugerida = null;

                if (generico.EsGenerico)
                {
                    corte = idEmpresaSesion > 0
                        ? _oCorteN.findCorteByCodigoEmpresa(generico.CodigoProducto, idEmpresaSesion, false)
                        : _oCorteN.findCorteByCodigo(generico.CodigoProducto, false);

                    if (corte == null || corte.IdCorte <= 0)
                        return Json(new { success = false, message = "No existe el código genérico." });

                    corte.PrecioKg = generico.PrecioManual.Value;
                }
                else
                {
                    var interno = _oBarcodeInterpreter.Interpretar(codigo, idEmpresaSesion);

                    if (interno.EsCodigoInterno)
                    {
                        if (interno.Caso == Entidades.CasoInterpretacionBarcode.EstructuraInvalida)
                            return Json(new { success = false, message = interno.MensajeDiagnostico });

                        if (interno.Caso == Entidades.CasoInterpretacionBarcode.ProductoNoEncontrado)
                            return Json(new { success = false, message = "No se encontró el producto." });

                        corte = interno.Producto;
                        if (interno.TipoValor == Entidades.TipoValorCodigoBarras.Precio)
                            corte.PrecioKg = (float)interno.Valor.Value;
                        else
                            cantidadSugerida = interno.Valor;
                    }
                    else
                    {
                        if (!long.TryParse(codigo, out long codigoBuscado) || codigoBuscado <= 0)
                            return Json(new { success = false, message = "Código inválido." });

                        corte = idEmpresaSesion > 0
                            ? _oCorteN.findCorteByCodigoEmpresa(codigoBuscado, idEmpresaSesion, false)
                            : _oCorteN.findCorteByCodigo(codigoBuscado, false);

                        if (corte == null || corte.IdCorte <= 0)
                            return Json(new { success = false, message = "No se encontró el producto." });
                    }
                }

                // El servidor recuerda que precio informo: al guardar, ese precio no cuenta como "cambiado" (etiqueta con
                // precio, codigo generico o una lista que cambio mientras se cargaba). Ver Helpers/PrecioExpendio.cs.
                // Sin producto generico configurado, "precioG7" pondria cualquier precio al producto 7: ese no se recuerda.
                if (WebCore.Infrastructure.NegocioFactory.UsarPostgres
                    && (!generico.EsGenerico || _param.GetLong(ParamKeys.CodProdGenerico, 0L) > 0))
                    WebCore.Helpers.PrecioExpendio.Recordar(HttpContext.Session, corte.IdCorte, corte.PrecioKg);

                return Json(new
                {
                    id = corte.IdCorte,
                    codigo = corte.codigo.ToString(),
                    nombre = !string.IsNullOrWhiteSpace(corte.corte) ? corte.corte : corte.CorteDesc,
                    precioKg = corte.PrecioKg,
                    precioOriginal = corte.PrecioKg,
                    pesable = corte.Pesable,
                    balanza = corte.Pesable,
                    cantidadSugerida
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        public IActionResult ExpendiosGenerados()
        {
            // Port de Web/Controllers/PuntosExpendioController.cs:146-152.
            // Con la cuenta de produccion decide la persona identificada (2026-12-22).
            var user = OperadorExpendios();
            if (user == null)
                return WebCore.Helpers.PermisosHelper.PedirOperador(this, "PuntosExpendio");
            if (!PuedeConsultarExpendios(user))
            {
                if (_usuarioActual.EsUsuarioProduccion)
                {
                    ViewBag.UrlOtroUsuario = WebCore.Helpers.PermisosHelper.UrlOtroOperador(this, _usuarioActual, "PuntosExpendio");
                    ViewBag.Seccion = "Expendios generados";
                    return View("~/Views/Shared/AccesoDenegado.cshtml");
                }

                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Permisos";
                TempData["AlertMsg"] = "No tiene permisos para consultar expendios generados.";
                return RedirectToAction("Index", "Home");
            }

            var sectoresPermitidos = SectoresDe(user);
            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            _oUsuarioN.obtenerUsuarios(true);
            var usuarios = (_oUsuarioN.listaUsuario() ?? new List<Entidades.Usuario>())
                .Where(x => x != null && x.Activo)
                .OrderBy(x => x.Nombre ?? "")
                .ToList();

            ViewBag.Title = "Expendios generados";
            ViewBag.FechaHoy = DateTime.Today.ToString("yyyy-MM-ddTHH:mm:ss");
            // Cada persona ve solo sus sectores (2026-12-22); el listado y los exports aplican el mismo limite.
            ViewBag.SectoresExpendio = ObtenerSectores()
                .Where(s => Negocio.PermisoPuntosExpendio.Incluye(sectoresPermitidos, s))
                .Select(s => new SelectListItem { Value = s, Text = s })
                .ToList();
            ViewBag.SucursalesExpendio = sucursales
                .Where(s => s != null && s.idSucursal > 0)
                .OrderBy(s => s.sucursal ?? "")
                .Select(s => new SelectListItem { Value = s.sucursal ?? "", Text = s.sucursal ?? "" })
                .ToList();
            ViewBag.UsuariosExpendio = usuarios
                .Where(u => u.Id > 0)
                .Select(u => new SelectListItem { Value = u.Nombre ?? "", Text = u.Nombre ?? "" })
                .ToList();

            return View("~/Views/PuntosExpendio/ExpendiosGenerados.cshtml");
        }

        // Quien consulta expendios generados: el usuario de la sesion o, con la cuenta de produccion, la persona
        // identificada (null si todavia no hay ninguna).
        private Entidades.Usuario OperadorExpendios() =>
            WebCore.Helpers.PermisosHelper.OperadorDe(HttpContext.Session, _usuarioActual, "PuntosExpendio");

        // Tope de expendios por consulta. Cada uno carga sus lineas con una consulta propia (getExpedioById): sin tope
        // un rango largo seria muy lento. Con filtro de persona se filtra ANTES de cargar las lineas, asi que el
        // tope puede ser mayor. Si se alcanza, la pantalla y los exports avisan (truncado).
        private const int TopExpendiosGenerados = 300;
        private const int TopExpendiosGeneradosPorPersona = 5000;

        // Lee los expendios del rango con sus lineas. idsCliente (CSV del selector de personas) deja solo los expendios
        // de esas personas: los que tienen guardado su id O cuya Identificacion cliente es igual a la identificacion de
        // la persona (misma regla que ExpendioClientePg; ver ExpendiosGeneradosFiltro.CoincidePersona). truncado =
        // la consulta llego al tope y puede haber expendios mas viejos sin mostrar.
        private List<ExpendioGeneradoVm> ObtenerExpendiosGenerados(string fechaDesde, string fechaHasta, string idsCliente, out bool truncado)
        {
            DateTime fechaDesdeValue;
            DateTime fechaHastaValue;
            DateTime? fechaDesdeFiltro = DateTime.TryParse(fechaDesde, out fechaDesdeValue) ? (DateTime?)fechaDesdeValue : null;
            DateTime? fechaHastaFiltro = null;
            if (DateTime.TryParse(fechaHasta, out fechaHastaValue))
            {
                fechaHastaFiltro = fechaHastaValue.TimeOfDay == TimeSpan.Zero
                    ? fechaHastaValue.AddDays(1).AddSeconds(-1)
                    : fechaHastaValue;
            }

            // idsCliente viene de la querystring: solo enteros > 0 (ParsearIds). Se resuelven sus identificaciones.
            var idsPersona = new HashSet<int>(FiltroPickerService.ParsearIds(idsCliente));
            var identificaciones = new HashSet<string>();
            foreach (int idPersona in idsPersona)
            {
                var persona = _oPersonaN.findById(idPersona);
                string identificacion = ExpendiosGeneradosFiltro.NormalizarIdentificacion(persona != null ? persona.Identificacion : "");
                if (identificacion.Length > 0)
                    identificaciones.Add(identificacion);
            }

            // Sectores de quien consulta: se filtra antes de cargar las lineas, igual que la persona.
            var sectoresPermitidos = SectoresDe(OperadorExpendios());
            bool filtraPersona = idsPersona.Count > 0;
            int top = filtraPersona || sectoresPermitidos != null ? TopExpendiosGeneradosPorPersona : TopExpendiosGenerados;
            DataTable dt = _oVentaN.obtenerExpendiosEmpresa(top, fechaDesdeFiltro, fechaHastaFiltro);
            truncado = dt.Rows.Count >= top;

            // expendios.idpersona solo viene en Postgres; en SQL Server la persona se reconoce por identificacion.
            bool traeIdPersona = dt.Columns.Contains("idpersona");
            Func<DataRow, int?> leerIdPersona = row =>
                traeIdPersona && row["idpersona"] != DBNull.Value ? (int?)Convert.ToInt32(row["idpersona"]) : null;

            IEnumerable<DataRow> filas = dt.AsEnumerable();
            if (filtraPersona)
            {
                filas = filas.Where(row => ExpendiosGeneradosFiltro.CoincidePersona(
                    leerIdPersona(row), Convert.ToString(row["identificacionExpendio"] ?? ""), idsPersona, identificaciones));
            }

            if (sectoresPermitidos != null)
                filas = filas.Where(row => Negocio.PermisoPuntosExpendio.Incluye(sectoresPermitidos, Convert.ToString(row["sector"] ?? "")));

            return filas.Select(row =>
            {
                DateTime fechaExpendio = row["fechaExpendio"] != DBNull.Value
                    ? Convert.ToDateTime(row["fechaExpendio"])
                    : DateTime.MinValue;

                int idExpendio = row["idExpendio"] != DBNull.Value ? Convert.ToInt32(row["idExpendio"]) : 0;
                int idVenta = row["idVenta"] != DBNull.Value ? Convert.ToInt32(row["idVenta"]) : 0;
                var expendio = idExpendio > 0 ? _oVentaN.getExpedioById(idExpendio) : null;
                var lineas = (expendio != null ? expendio.LineasVenta : null) ?? new List<Entidades.LineaVenta>();

                return new ExpendioGeneradoVm
                {
                    FechaExpendio = fechaExpendio != DateTime.MinValue ? fechaExpendio.ToString("yyyy-MM-ddTHH:mm:ss") : "",
                    Fecha = fechaExpendio != DateTime.MinValue ? fechaExpendio.ToString("dd/MM/yyyy") : "",
                    Hora = fechaExpendio != DateTime.MinValue ? fechaExpendio.ToString("HH:mm") : "",
                    IdExpendio = idExpendio,
                    IdentificacionExpendio = Convert.ToString(row["identificacionExpendio"] ?? ""),
                    NroRemito = ValorString(row, "nroremito"),
                    Sucursal = Convert.ToString(row["sucursal"] ?? ""),
                    Sector = Convert.ToString(row["sector"] ?? ""),
                    Usuario = Convert.ToString(row["vendedor"] ?? ""),
                    CantItems = Convert.ToString(row["cantItems"] ?? "0"),
                    TotalKg = row["totalKg"] != DBNull.Value ? Convert.ToDecimal(row["totalKg"]) : 0m,
                    TotalImporte = row["importe"] != DBNull.Value ? Convert.ToDecimal(row["importe"]) : 0m,
                    IdVenta = idVenta,
                    Estado = idVenta > 0 && idVenta != idExpendio ? "Asignado" : "Pendiente",
                    PdfUrl = idExpendio > 0 ? Url.Action("ImprimirPdf", "PuntosExpendio", new { id = idExpendio }) ?? "" : "",
                    EmailUrl = idExpendio > 0 ? Url.Action("ObtenerDatosEmailExpendio", "PuntosExpendio", new { idExpendio }) ?? "" : "",
                    IdPersona = leerIdPersona(row),
                    Lineas = lineas.Select(l => new ExpendioGeneradoLineaVm
                    {
                        Codigo = l.Corte != null ? l.Corte.Codigo : 0,
                        Producto = l.Corte != null
                            ? (!string.IsNullOrWhiteSpace(l.Corte.corte) ? l.Corte.corte : l.Corte.CorteDesc) ?? ""
                            : "",
                        CantKg = Convert.ToDecimal(l.CantKg),
                        PrecioKg = Convert.ToDecimal(l.PrecioKg),
                        Total = Convert.ToDecimal(l.CantKg * l.PrecioKg)
                    }).ToList()
                };
            }).ToList();
        }

        // Listado que consume la pantalla. Solo filtra por rango de fechas y por persona (idsCliente): el resto de los
        // filtros se aplican en el navegador sobre lo cargado.
        [HttpGet]
        public IActionResult ExpendiosGeneradosData(string fechaDesde = null, string fechaHasta = null, string idsCliente = "")
        {
            var user = _usuarioActual;
            if (user.IdSucursal == 0)
                return Json(new { ok = false, mensaje = "Sesión inválida o sucursal no seleccionada." });
            if (OperadorExpendios() == null)
                return Json(new { ok = false, mensaje = "Tu autorización venció. Recargá la página e ingresá de nuevo con tu usuario." });
            if (SinSectores(SectoresDe(OperadorExpendios())))
                return Json(new { ok = false, mensaje = MensajeSinPermisoExpendio });
            if (RangoExpendiosInvertido(fechaDesde, fechaHasta))
                return Json(new { ok = false, mensaje = RangoFechas.Mensaje });

            try
            {
                var items = ObtenerExpendiosGenerados(fechaDesde, fechaHasta, idsCliente, out bool truncado);
                return Json(new { ok = true, items = items, truncado = truncado });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = "No se pudieron consultar los expendios: " + ex.Message });
            }
        }

        // Exporta a PDF lo que muestra la pantalla (mismo PDF que Ventas > Lineas, con textos de expendios). Recibe el
        // rango y la persona (los que consulta el servidor) y los filtros en vivo, y aplica exactamente los mismos
        // filtros que el navegador (ExpendiosGeneradosFiltro). Ver docs/DECISIONS.md 2026-10-29.
        [HttpGet]
        public IActionResult ExpendiosGeneradosPdf(string fechaDesde = null, string fechaHasta = null, string idsCliente = "",
            string estado = "", string sucursal = "", string sector = "", string usuario = "", string texto = "", string producto = "")
        {
            var rechazo = RechazarSiNoPuedeConsultarExpendios();
            if (rechazo != null) return rechazo;
            if (RangoExpendiosInvertido(fechaDesde, fechaHasta)) return BadRequest(RangoFechas.Mensaje);

            var reporte = ConstruirReporteExpendiosGenerados(fechaDesde, fechaHasta, idsCliente, new ExpendiosGeneradosFiltros
            {
                Estado = estado, Sucursal = sucursal, Sector = sector, Usuario = usuario, Texto = texto, Producto = producto
            });
            byte[] pdf = GenerarDocsCore.GenerarPdfLineasVenta(reporte.Modelo, reporte.Sucursal, reporte.Textos);
            return File(pdf, "application/pdf", NombreArchivoExpendiosGenerados("pdf"));
        }

        // Idem ExpendiosGeneradosPdf a .xlsx (GenerarExcelCore).
        [HttpGet]
        public IActionResult ExpendiosGeneradosExcel(string fechaDesde = null, string fechaHasta = null, string idsCliente = "",
            string estado = "", string sucursal = "", string sector = "", string usuario = "", string texto = "", string producto = "")
        {
            var rechazo = RechazarSiNoPuedeConsultarExpendios();
            if (rechazo != null) return rechazo;
            if (RangoExpendiosInvertido(fechaDesde, fechaHasta)) return BadRequest(RangoFechas.Mensaje);

            var reporte = ConstruirReporteExpendiosGenerados(fechaDesde, fechaHasta, idsCliente, new ExpendiosGeneradosFiltros
            {
                Estado = estado, Sucursal = sucursal, Sector = sector, Usuario = usuario, Texto = texto, Producto = producto
            });
            byte[] excel = GenerarExcelCore.GenerarExcelLineasVenta(reporte.Modelo, reporte.Sucursal, reporte.Textos);
            return File(excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", NombreArchivoExpendiosGenerados("xlsx"));
        }

        // Hasta anterior a Desde, leyendo las fechas igual que ObtenerExpendiosGenerados (un Hasta sin hora es todo ese día).
        private static bool RangoExpendiosInvertido(string fechaDesde, string fechaHasta) =>
            DateTime.TryParse(fechaDesde, out var desde) && DateTime.TryParse(fechaHasta, out var hasta)
            && RangoFechas.Invertido(desde, RangoFechas.FinDelDiaSiNoTieneHora(hasta));

        // Mismo gate de la pantalla (PuedeConsultarExpendios) para los exports; null = puede.
        private IActionResult RechazarSiNoPuedeConsultarExpendios()
        {
            var user = OperadorExpendios();
            if (_usuarioActual.IdSucursal != 0 && user != null && PuedeConsultarExpendios(user))
                return null;

            TempData["AlertType"] = "warning";
            TempData["AlertTitle"] = "Permisos";
            TempData["AlertMsg"] = "No tiene permisos para consultar expendios generados.";
            return RedirectToAction("Index", "Home");
        }

        // Nombre del archivo exportado: Expendios_generados_yyyyMMdd_HHmm.<extension> (sin datos personales).
        private static string NombreArchivoExpendiosGenerados(string extension)
        {
            return "Expendios_generados_" + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + "." + extension;
        }

        // Arma el modelo de los exports con la misma forma que Ventas > Lineas (un "registro" por expendio con sus
        // lineas) para reutilizar sus generadores de PDF y Excel.
        private (VentaLineasIndexVm Modelo, LineasExportTextos Textos, string Sucursal) ConstruirReporteExpendiosGenerados(
            string fechaDesde, string fechaHasta, string idsCliente, ExpendiosGeneradosFiltros filtros)
        {
            var expendios = ObtenerExpendiosGenerados(fechaDesde, fechaHasta, idsCliente, out _);

            // Con personas elegidas el texto escrito no se usa (en pantalla el input queda de solo lectura).
            var idsPersona = FiltroPickerService.ParsearIds(idsCliente);
            var personas = idsPersona.Count > 0
                ? new FiltroPickerService(_oPersonaN, _oUsuarioN).ResolverPersonas(idsPersona)
                : new List<FiltroPickerItem>();
            if (idsPersona.Count > 0)
                filtros.Texto = "";

            expendios = ExpendiosGeneradosFiltro.Aplicar(expendios, filtros);

            DateTime desde = DateTime.TryParse(fechaDesde, out var desdeValue) ? desdeValue : DateTime.Today;
            DateTime hasta = DateTime.TryParse(fechaHasta, out var hastaValue)
                ? (hastaValue.TimeOfDay == TimeSpan.Zero ? hastaValue.AddDays(1).AddSeconds(-1) : hastaValue)
                : desde;

            var modelo = new VentaLineasIndexVm { FechaDesde = desde, FechaHasta = hasta };
            foreach (var expendio in expendios)
            {
                var grupo = new VentaLineasGrupoVm
                {
                    IdVenta = expendio.IdExpendio,
                    ResumenCompacto = (expendio.Fecha + " " + expendio.Hora).Trim(),
                    ResumenSecundario = "Expendio #" + expendio.IdExpendio + "  ·  " + expendio.Estado,
                    TotalImporte = expendio.TotalImporte,
                    TotalKg = expendio.TotalKg
                };
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Cliente", Valor = string.IsNullOrWhiteSpace(expendio.IdentificacionExpendio) ? "Consumidor final" : expendio.IdentificacionExpendio });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Estado", Valor = expendio.Estado });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sector", Valor = expendio.Sector });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Usuario", Valor = expendio.Usuario });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sucursal", Valor = expendio.Sucursal });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Nro remito", Valor = expendio.NroRemito });

                foreach (var linea in expendio.Lineas)
                {
                    grupo.Lineas.Add(new VentaLineaDetalleVm
                    {
                        Codigo = linea.Codigo > 0 ? linea.Codigo.ToString(CultureInfo.InvariantCulture) : "-",
                        Producto = linea.Producto,
                        CantidadKg = linea.CantKg,
                        Precio = linea.PrecioKg,
                        Total = linea.Total
                    });
                }

                modelo.Ventas.Add(grupo);
            }

            var textos = new LineasExportTextos
            {
                Titulo = "Expendios generados",
                MensajeSinRegistros = "No se encontraron expendios para los filtros seleccionados.",
                EtiquetasDatos = new[] { "Cliente", "Estado", "Sector", "Usuario", "Sucursal", "Nro remito" },
                Filtros = ExpendiosGeneradosFiltro.TextoFiltros(filtros, personas.Select(p => p.Nombre))
            };

            string sucursalNombre = string.IsNullOrWhiteSpace(filtros.Sucursal) ? "Todas" : filtros.Sucursal.Trim();
            return (modelo, textos, sucursalNombre);
        }

        public IActionResult Sectores(string editar = "")
        {
            // Port de Web/Controllers/PuntosExpendioController.cs:923-929.
            var user = _usuarioActual;
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, user.Id))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Permisos";
                TempData["AlertMsg"] = "No tiene permisos para administrar sectores.";
                return RedirectToAction("Index", "Home");
            }

            var model = new SectorAbmVm
            {
                SectorOriginal = editar ?? "",
                Nombre = editar ?? ""
            };

            CargarSectores(model);
            ViewBag.Title = "Sectores";
            return View("~/Views/PuntosExpendio/Sectores.cshtml", model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarSector(SectorAbmVm model)
        {
            string nombre = (model != null ? model.Nombre : "") ?? "";
            string nombreNormalizado = nombre.Trim();
            string sectorOriginal = (model != null ? model.SectorOriginal : "") ?? "";

            // Port de Web/Controllers/PuntosExpendioController.cs:955-961.
            var user = _usuarioActual;
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, user.Id))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Permisos";
                TempData["AlertMsg"] = "No tiene permisos para administrar sectores.";
                return RedirectToAction("Sectores");
            }

            if (string.IsNullOrWhiteSpace(nombreNormalizado))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "Debe ingresar un nombre de sector.";
                return RedirectToAction("Sectores", new { editar = sectorOriginal });
            }

            // PRESUPUESTO y REMITOS son sectores globales reservados: no se crean, renombran ni
            // se les puede poner de nombre a otro sector (ver Negocio.SectorPuntoExpendio).
            if (Negocio.SectorPuntoExpendio.EsReservado(sectorOriginal) || Negocio.SectorPuntoExpendio.EsReservado(nombreNormalizado))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "PRESUPUESTO y REMITOS son sectores del sistema: no se pueden crear, modificar ni usar como nombre de otro sector.";
                return RedirectToAction("Sectores");
            }

            if (_oVentaN.existeSector(nombreNormalizado, sectorOriginal))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "Ya existe otro sector con ese nombre en esta empresa.";
                return RedirectToAction("Sectores", new { editar = sectorOriginal });
            }

            if (string.IsNullOrWhiteSpace(sectorOriginal))
            {
                _oVentaN.agregarSector(nombreNormalizado);
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "El sector se creó correctamente.";
            }
            else
            {
                _oVentaN.modificarSector(sectorOriginal, nombreNormalizado);
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "El sector se actualizó correctamente.";
            }

            return RedirectToAction("Sectores");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EliminarSector(string sector)
        {
            // Port de Web/Controllers/PuntosExpendioController.cs:1005-1011.
            var user = _usuarioActual;
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, user.Id))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Permisos";
                TempData["AlertMsg"] = "No tiene permisos para administrar sectores.";
                return RedirectToAction("Sectores");
            }

            string nombre = (sector ?? "").Trim();
            if (string.IsNullOrWhiteSpace(nombre))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "No se recibió un sector válido para eliminar.";
                return RedirectToAction("Sectores");
            }

            if (Negocio.SectorPuntoExpendio.EsReservado(nombre))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "PRESUPUESTO y REMITOS son sectores del sistema: no se pueden eliminar.";
                return RedirectToAction("Sectores");
            }

            if (_oVentaN.sectorEstaEnUso(nombre))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sectores";
                TempData["AlertMsg"] = "No se puede eliminar el sector porque está en uso en puntos de expendio.";
                return RedirectToAction("Sectores");
            }

            _oVentaN.eliminarSector(nombre);
            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Sectores";
            TempData["AlertMsg"] = "El sector se eliminó correctamente.";
            return RedirectToAction("Sectores");
        }

        // Port de PuntosExpendioController.FinalizarPOS (2026-09-04, PLAN-POS.md batch 7) -- crea
        // el expendio real (Venta con TipoVenta="Caja", FormaPago=Nulo, TipoComprobante=X) y sus
        // lineas. Sin cambios de logica respecto al original mas alla de: Session["Usuario"] ->
        // _usuarioActual; ResolverOperadorPOS omitido (ver header del archivo); [FromBody] porque
        // el body es JSON (mismo motivo que VentasController.FinalizarVenta).
        [HttpPost]
        public IActionResult FinalizarPOS([FromBody] FinalizarPuntoExpendioRequest request)
        {
            var user = _usuarioActual;
            // Fecha del expendio segun el sector: PRESUPUESTO admite futura (con tope), REMITOS
            // nunca futura, el resto siempre "ahora" (ver Negocio.SectorPuntoExpendio). Se valida
            // aca en el servidor: el chip del POS es solo UX y no se puede confiar en el cliente.
            string sectorSolicitado = request != null ? (request.Sector ?? "").Trim() : "";
            DateTime fecha = Negocio.SectorPuntoExpendio.ResolverFecha(
                sectorSolicitado, request != null ? request.FechaExpendio : null, DateTime.Now, out string errorFecha);
            if (!string.IsNullOrEmpty(errorFecha))
                return Json(new { ok = false, mensaje = errorFecha });

            // Caducidad del presupuesto (2026-10-04): el POS manda DIAS y aca se calcula la fecha
            // (vigencia + dias, 90 por defecto). Solo PRESUPUESTO; en otros sectores es null.
            DateTime? fechaCaducidad = Negocio.SectorPuntoExpendio.ResolverCaducidad(
                sectorSolicitado, fecha, request != null ? request.DiasCaducidad : null, out string errorCaducidad);
            if (!string.IsNullOrEmpty(errorCaducidad))
                return Json(new { ok = false, mensaje = errorCaducidad });

            // El expendio se guarda en la sucursal ACTUAL del usuario: si la cambiaron desde otra pestaña o PC con esta pantalla abierta, se rechaza
            // en vez de guardarlo en la otra sin avisar (2026-12-30; mismo criterio que VentasController.FinalizarVenta).
            int idSucursalPos = request != null ? request.IdSucursalPOS : 0;
            if (!WebCore.Helpers.SucursalDelPos.Coincide(idSucursalPos, user.IdSucursal))
                return Json(new
                {
                    ok = false,
                    mensaje = WebCore.Helpers.SucursalDelPos.MensajeCambio(_oSucursalN.findById(idSucursalPos)?.SucursalNombre, user.Sucursal?.SucursalNombre)
                });

            var operador = ResolverOperadorPOS(request?.PosInstanceId, user);

            // Port de Web/Controllers/PuntosExpendioController.cs:198-204 (accion "Guardar" del
            // flujo legado, nunca portado a WebCore -- FinalizarPOS es el equivalente moderno,
            // ver el "POS"/FinalizarPOS actual). Reusa Permisos.Venta.NuevaVenta, chequeado contra
            // el operador resuelto (igual criterio que Compras -- para produccion, la persona
            // real ya identificada; para un usuario normal, es el mismo user sin cambios).
            // Con Postgres alcanza el permiso "Puntos de expendio" con ese sector (2026-12-22).
            if (!_oUsuarioN.tienePermiso(operador, Entidades.Permisos.Venta.NuevaVenta, fecha, operador.Id))
            {
                if (_permisoSectoresRepo == null || !Negocio.PermisoPuntosExpendio.Tiene(operador))
                    return Json(new { ok = false, mensaje = "No tiene permisos para guardar puntos de expendio." });
                if (sectorSolicitado != "" && !Negocio.PermisoPuntosExpendio.Incluye(SectoresDe(operador), sectorSolicitado))
                    return Json(new { ok = false, mensaje = "No tenés permiso para el sector " + sectorSolicitado + "." });
            }

            var model = new PuntoExpendioEditVm
            {
                FechaExpendio = fecha,
                Sector = request != null ? request.Sector : "",
                IdentificacionCliente = request != null ? request.IdentificacionCliente : "",
                Observaciones = request != null ? request.Observaciones : "",
                // El numero de remito solo aplica al sector REMITOS; en los demas se descarta.
                NroRemito = request != null && Negocio.SectorPuntoExpendio.EsRemitos(request.Sector) ? Negocio.NroRemito.Normalizar(request.NroRemito) : "",
                Lineas = new List<PuntoExpendioLineaVm>()
            };

            foreach (var linea in (request != null ? request.LineasVenta : null) ?? new List<LineaVentaDto>())
            {
                if (linea == null || Entidades.LineaVenta.esAnulado(linea.Estado))
                    continue;

                model.Lineas.Add(new PuntoExpendioLineaVm
                {
                    IdCorte = linea.IdCorte,
                    Codigo = linea.Codigo,
                    Producto = linea.Descripcion ?? "",
                    CantKg = linea.CantKg,
                    PrecioKg = linea.PrecioKg,
                    PesoBalanza = linea.Balanza,
                    TaraKg = linea.Balanza ? VentasController.TaraKgValida(linea.TaraKg) : null,
                    Total = linea.Importe
                });
            }

            NormalizarLineas(model);

            string error = ValidarModelo(model);
            if (!string.IsNullOrWhiteSpace(error))
                return Json(new { ok = false, mensaje = error });

            var consumidorFinal = _oPersonaN.getConsumidorFinal() ?? new Entidades.Persona();

            // Cliente real fijado en el POS (2026-10-04, cualquier sector). Se valida contra la base
            // (findById respeta la empresa por RLS): el id del request no se acepta a ciegas.
            // Consumidor Final y 0 (cliente manual) no se guardan: quedan como cliente NULL.
            int idPersonaSolicitada = request != null ? request.IdPersona : 0;
            int? idPersonaExpendio = null;
            if (idPersonaSolicitada > 0 && idPersonaSolicitada != consumidorFinal.IdPersona)
            {
                var personaElegida = _oPersonaN.findById(idPersonaSolicitada);
                if (personaElegida == null || personaElegida.IdPersona <= 0)
                    return Json(new { ok = false, mensaje = "No se encontró el cliente seleccionado." });

                idPersonaExpendio = personaElegida.IdPersona;
            }

            var sucursal = user.Sucursal ?? _oSucursalN.findById(user.IdSucursal);
            if (sucursal == null)
                return Json(new { ok = false, mensaje = "No se encontró la sucursal activa del usuario." });

            // REMITOS: el numero no puede repetirse en la sucursal (tambien lo garantiza un indice unico
            // en la base, por si dos usuarios toman el mismo numero a la vez). Se devuelve el siguiente
            // libre para que el POS lo cargue.
            // Modificacion de un expendio ya guardado: debe existir, ser del mismo sector y (lo verifica
            // la capa de datos) de esta sucursal y sin venta asociada.
            int idExpendioModificar = request != null ? request.IdExpendioModificar : 0;
            Entidades.Venta expendioActual = null;
            if (idExpendioModificar > 0)
            {
                expendioActual = _oVentaN.getExpedioById(idExpendioModificar);
                if (expendioActual == null || expendioActual.IdExpendio <= 0
                    || !string.Equals((expendioActual.Sector ?? "").Trim(), (model.Sector ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                    return Json(new { ok = false, mensaje = "No se encontró el expendio a modificar." });
            }

            // Al modificar, conservar el mismo numero de remito no es un duplicado.
            bool remitoSinCambios = expendioActual != null && string.Equals((expendioActual.NroRemito ?? "").Trim(), model.NroRemito ?? "", StringComparison.Ordinal);
            if (Negocio.SectorPuntoExpendio.EsRemitos(model.Sector) && !remitoSinCambios && _oVentaN.existeNroRemito(sucursal.idSucursal, model.NroRemito))
                return Json(new
                {
                    ok = false,
                    mensaje = "El número de remito " + model.NroRemito + " ya existe en esta sucursal. Se sugiere el " + _oVentaN.proximoNroRemito(sucursal.idSucursal) + ".",
                    nroRemitoSugerido = _oVentaN.proximoNroRemito(sucursal.idSucursal)
                });

            var expendio = new Entidades.Venta
            {
                IdVenta = 0,
                Persona = consumidorFinal,
                Sucursal = sucursal,
                TipoVenta = "Caja",
                FechaVenta = model.FechaExpendio,
                Turno = "",
                DiaFestivo = "",
                TotalImporte = model.Lineas.Sum(l => l.Total),
                AcumRedondeoImporte = 0,
                AcumRedondeoKgs = 0,
                LineasVenta = new List<Entidades.LineaVenta>(),
                FormaPago = Entidades.Venta.formaPagoEnum.Nulo.ToString(),
                TipoComprobante = Convert.ToChar(Entidades.Venta.tipoComprobanteEnum.X.ToString()),
                IdentificacionExpendio = model.IdentificacionCliente ?? "",
                Sector = (model.Sector ?? "").Trim(),
                CantItems = model.Lineas.Count.ToString(CultureInfo.InvariantCulture),
                Observaciones = model.Observaciones ?? "",
                NroRemito = model.NroRemito,
                IdPersonaExpendio = idPersonaExpendio,
                FechaCaducidad = fechaCaducidad,
                SerialCPU = "",
                Vendedor = operador
            };

            try
            {
                // Se resuelven y validan todos los productos ANTES de escribir nada: asi un producto
                // invalido no deja un expendio a medio crear (ni uno modificado a medias).
                var itemsExpendio = new List<Entidades.LineaVenta>();
                bool controlarPrecio = WebCore.Infrastructure.NegocioFactory.UsarPostgres && !PuedeBonificarExpendio(operador, request?.PosInstanceId);
                var presupuestosCliente = controlarPrecio ? PresupuestosVigentesDe(idPersonaExpendio) : null;
                foreach (var linea in model.Lineas)
                {
                    int idEmpresaSesionLinea = user.IdEmpresa;
                    var corte = linea.IdCorte > 0
                        ? _oCorteN.findCorteById(linea.IdCorte, false)
                        : (linea.Codigo > 0
                            ? (idEmpresaSesionLinea > 0
                                ? _oCorteN.findCorteByCodigoEmpresa(linea.Codigo, idEmpresaSesionLinea, false)
                                : _oCorteN.findCorteByCodigo(linea.Codigo, false))
                            : null);

                    if (corte == null || corte.IdCorte <= 0 || (idEmpresaSesionLinea > 0 && corte.IdEmpresa != idEmpresaSesionLinea))
                        return Json(new { ok = false, mensaje = "No se encontró uno de los productos cargados." });

                    // No alcanza con ocultar el boton: un precio cambiado exige el permiso o la autorizacion de otro usuario.
                    if (controlarPrecio && !WebCore.Helpers.PrecioExpendio.SinCambio(linea.PrecioKg, corte.PrecioKg,
                            WebCore.Helpers.PrecioExpendio.Recordados(HttpContext.Session, corte.IdCorte)
                                .Concat(Negocio.PresupuestosCliente.PreciosAplicables(presupuestosCliente, corte.IdCorte))
                                .Concat((expendioActual?.LineasVenta ?? new List<Entidades.LineaVenta>())
                                    .Where(l => l?.Corte != null && l.Corte.IdCorte == corte.IdCorte).Select(l => l.PrecioKg))))
                        return Json(new
                        {
                            ok = false,
                            mensaje = "No tenés permiso para cambiar precios. El precio de " + linea.Producto + " no es el de lista ni el de un presupuesto vigente del cliente.",
                            requiereAutorizacion = true
                        });

                    var item = new Entidades.LineaVenta
                    {
                        Venta = expendio,
                        Corte = new Entidades.Corte { IdCorte = corte.IdCorte },
                        CantKg = linea.CantKg,
                        KgsTotalCalculado = linea.CantKg,
                        PrecioKg = linea.PrecioKg,
                        PesoBalanza = linea.PesoBalanza,
                        TaraKg = linea.TaraKg,
                        Estado = Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado),
                        IndexAnulado = Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado)
                    };

                    itemsExpendio.Add(item);
                }

                if (idExpendioModificar > 0)
                {
                    expendio.IdVenta = expendio.IdExpendio = idExpendioModificar;
                    if (!_oVentaN.actualizarExpendio(expendio, itemsExpendio))
                        return Json(new { ok = false, mensaje = "El expendio no se puede modificar (ya tiene una venta asociada o pertenece a otra sucursal)." });
                }
                else
                {
                    expendio.IdVenta = expendio.IdExpendio = _oVentaN.agregarExpendio(expendio);
                    foreach (var item in itemsExpendio)
                        _oVentaN.agregarLineaExprendio(item);
                }

                // Guardado el expendio termina la autorizacion de otro usuario: el proximo la vuelve a pedir.
                WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(HttpContext.Session, CrearAutorizacionPosRepo(),
                    request?.PosInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionBonificar, null, "guardado");

                return Json(new
                {
                    ok = true,
                    idExpendio = expendio.IdExpendio,
                    redirectUrl = Url.Action("POS", "PuntosExpendio", new { sector = expendio.Sector, posInstanceId = request != null ? request.PosInstanceId : null }),
                    pdfUrl = Url.Action("ImprimirPdf", "PuntosExpendio", new { id = expendio.IdExpendio })
                    // imprimirUrl/imprimirPayloadUrl/whatsappTexto excluidos -- ImprimirTicket
                    // (agente de impresion local) sigue sin portar, ver header del archivo.
                });
            }
            catch (Exception ex)
            {
                // Dos usuarios tomaron el mismo numero de remito a la vez: salta el indice unico.
                if (Negocio.SectorPuntoExpendio.EsRemitos(model.Sector) && ex.ToString().Contains("ux_expendios_nroremito"))
                    return Json(new
                    {
                        ok = false,
                        mensaje = "El número de remito " + model.NroRemito + " acaba de ser usado en esta sucursal. Se sugiere el " + _oVentaN.proximoNroRemito(sucursal.idSucursal) + ".",
                        nroRemitoSugerido = _oVentaN.proximoNroRemito(sucursal.idSucursal)
                    });

                return Json(new { ok = false, mensaje = ex.Message });
            }
        }

        // Proximo numero de remito de la sucursal del usuario (para refrescar la sugerencia del POS).
        [HttpGet]
        public IActionResult ProximoNroRemito()
        {
            var user = _usuarioActual;
            if (user.IdSucursal == 0)
                return Json(new { ok = false, mensaje = "Sesión inválida o sucursal no seleccionada." });

            return Json(new { ok = true, nroRemito = _oVentaN.proximoNroRemito(user.IdSucursal) });
        }

        private string ValidarModelo(PuntoExpendioEditVm model)
        {
            if (model == null)
                return "No se recibieron datos del punto de expendio.";

            model.Sector = (model.Sector ?? "").Trim();
            if (string.IsNullOrWhiteSpace(model.Sector))
                return "Debe seleccionar un sector para el punto de expendio.";

            if (!ObtenerSectores().Any(s => string.Equals(s, model.Sector, StringComparison.OrdinalIgnoreCase)))
                return "El sector seleccionado no existe o ya no está disponible.";

            // REMITOS: el numero de remito es obligatorio (se sugiere solo en el POS, pero puede borrarse).
            if (Negocio.SectorPuntoExpendio.EsRemitos(model.Sector))
            {
                if (string.IsNullOrWhiteSpace(model.NroRemito))
                    return "Debe indicar el número de remito.";

                if (model.NroRemito.Length > Negocio.NroRemito.LargoMaximo)
                    return "El número de remito no puede superar los " + Negocio.NroRemito.LargoMaximo + " caracteres.";
            }

            if (model.Lineas == null || model.Lineas.Count == 0)
                return "Debe cargar al menos un producto en el punto de expendio.";

            for (int i = 0; i < model.Lineas.Count; i++)
            {
                PuntoExpendioLineaVm linea = model.Lineas[i];
                if (linea == null || linea.IdCorte <= 0)
                    return "Hay una línea sin producto válido.";

                if (linea.CantKg <= 0)
                    return "La cantidad en kilos debe ser mayor a cero en todas las líneas.";

                if (linea.PrecioKg <= 0)
                    return "El precio por kilo debe ser mayor a cero en todas las líneas.";
            }

            return null;
        }

        private void NormalizarLineas(PuntoExpendioEditVm model)
        {
            if (model == null || model.Lineas == null)
                return;

            foreach (var linea in model.Lineas)
            {
                if (linea == null)
                    continue;

                linea.Producto = (linea.Producto ?? "").Trim();
                linea.Total = linea.CantKg * linea.PrecioKg;
            }
        }

        [HttpGet]
        public IActionResult ImprimirPdf(int id, string formato = null)
        {
            var expendio = _oVentaN.getExpedioById(id);
            if (expendio == null || expendio.IdExpendio <= 0)
                return NotFound();

            // formato=precios solo aplica a PRESUPUESTO (lista de precios sin cantidades ni totales).
            byte[] bytes = GenerarPdfExpendio(expendio, EsFormatoSoloPrecios(formato));
            string prefijoArchivo = Negocio.SectorPuntoExpendio.EsPresupuesto(expendio.Sector) ? "Presupuesto_" : "PuntoExpendio_";
            return File(bytes, "application/pdf", prefijoArchivo + id + ".pdf");
        }

        // Ticket termico HTML del expendio (58/80 mm). Lo usa el modal post-expendio (opcion 2) via
        // ticket-print.js: si hay agente local manda ImprimirTicketPayload, si no imprime este HTML en
        // un iframe oculto. Port de Web/Controllers/PuntosExpendioController.cs (ImprimirTicket).
        [HttpGet]
        public IActionResult ImprimirTicketHtml(int id, int mm = 80)
        {
            var expendio = _oVentaN.getExpedioById(id);
            if (expendio == null || expendio.IdExpendio <= 0)
                return NotFound();

            int ticketMm = mm == 58 ? 58 : 80;
            ViewBag.TicketMm = ticketMm;
            // Sin formato ESC/POS: este HTML lo imprime el navegador y mostraria los caracteres de control.
            ViewBag.TicketLineas = string.Join("\n", ConstruirLineasTicketPuntoExpendio(expendio, ticketMm, false));
            return View("_TicketPuntoExpendio", expendio);
        }

        // Mismo contenido del ticket en JSON para el agente de impresion ESC/POS local.
        [HttpGet]
        public IActionResult ImprimirTicketPayload(int id, int mm = 80)
        {
            var expendio = _oVentaN.getExpedioById(id);
            if (expendio == null || expendio.IdExpendio <= 0)
                return Json(new { ok = false, mensaje = "No se encontró el expendio." });

            int ticketMm = mm == 58 ? 58 : 80;
            return Json(new
            {
                ok = true,
                ticketMm,
                barcodeValue = "PE" + expendio.IdExpendio + "F",
                barcodeHeader = (expendio.Sector ?? "") + "\nTOTAL $ " + expendio.TotalImporte.ToString("F2", CultureInfo.InvariantCulture),
                ticketLines = ConstruirLineasTicketPuntoExpendio(expendio, ticketMm, true)
            });
        }

        // Lineas de texto del ticket (32-43 caracteres segun el papel). Port literal del clasico
        // (ConstruirLineasTicketPuntoExpendio); 30 caracteres a 58 mm, 43 a 80 mm.
        private static List<string> ConstruirLineasTicketPuntoExpendio(Entidades.Venta expendio, int mm, bool formatoEscPos)
        {
            int cantMaxChar = mm == 80 ? 43 : 30;
            var lineasTicket = new List<string>();

            string Truncar(string texto)
            {
                string valor = texto ?? "";
                return valor.Length <= cantMaxChar ? valor : valor.Substring(0, cantMaxChar);
            }

            string Centrar(string texto, int ancho)
            {
                string valor = texto ?? "";
                if (valor.Length > ancho) valor = valor.Substring(0, ancho);
                return new string(' ', Math.Max(0, ancho - valor.Length) / 2) + valor;
            }

            string Extremos(string izquierda, string derecha)
            {
                string i = izquierda ?? "";
                string d = derecha ?? "";
                if (i.Length > 18) i = i.Substring(0, 18);
                if (d.Length > 18) d = d.Substring(0, 18);
                return i + new string(' ', Math.Max(1, cantMaxChar - i.Length - d.Length)) + d;
            }

            var culturaAr = new CultureInfo("es-AR");
            var lineasVenta = expendio.LineasVenta ?? new List<Entidades.LineaVenta>();

            // Sector en doble tamaño (como el titulo del ticket de venta del WinForms); en doble
            // tamaño entran la mitad de caracteres por linea.
            // (formatoEscPos=false para el HTML del navegador: ahi va el sector normal, ancho completo.)
            lineasTicket.Add(formatoEscPos
                ? WebCore.Services.EscPosFormato.DobleTamano(Centrar(expendio.Sector, WebCore.Services.EscPosFormato.AnchoDobleTamano(cantMaxChar)))
                : Centrar(expendio.Sector, cantMaxChar));
            lineasTicket.Add("");
            lineasTicket.Add(Truncar("Nro Expendio: " + expendio.IdExpendio));
            lineasTicket.Add(Truncar("Id.Cliente: " + (expendio.IdentificacionExpendio ?? "")));
            lineasTicket.Add(Extremos("Fecha: " + expendio.FechaVenta.ToString("dd/MM/yyyy"), "Hora: " + expendio.FechaVenta.ToString("HH:mm:ss")));
            lineasTicket.Add(new string('-', 20));

            foreach (var item in lineasVenta)
            {
                string nombre = item.Corte != null
                    ? (!string.IsNullOrWhiteSpace(item.Corte.corte) ? item.Corte.corte : item.Corte.CorteDesc)
                    : "";
                // Solo el nombre del producto, sin codigo (pedido del usuario 2026-09-30; igual que el ticket de venta).
                // Descripcion arriba (ancho completo) y debajo "cantidad x precio ... importe".
                lineasTicket.Add(Truncar(nombre.Trim()));

                string detalleLinea = item.CantKg.ToString("F3", culturaAr) + " x " + item.PrecioKg.ToString("N2", culturaAr);
                string totalLinea = (item.CantKg * item.PrecioKg).ToString("N2", culturaAr);
                lineasTicket.Add(detalleLinea + new string(' ', Math.Max(1, cantMaxChar - detalleLinea.Length - totalLinea.Length)) + totalLinea);
            }

            string totalTexto = expendio.TotalImporte.ToString("N2", culturaAr);
            lineasTicket.Add("-------".PadLeft(cantMaxChar));
            string lineaTotal = "Total" + new string(' ', Math.Max(1, cantMaxChar - "Total".Length - totalTexto.Length)) + totalTexto;
            lineasTicket.Add(formatoEscPos ? WebCore.Services.EscPosFormato.Negrita(lineaTotal) : lineaTotal);
            lineasTicket.Add("");
            lineasTicket.Add(Truncar("Articulos: " + lineasVenta.Count));
            lineasTicket.Add(Truncar("Cajero: " + (expendio.Vendedor != null ? expendio.Vendedor.Id.ToString() : "")));
            lineasTicket.Add(Centrar("Gracias por su visita", cantMaxChar));
            lineasTicket.Add(" ");
            lineasTicket.Add(" ");
            lineasTicket.Add(" ");
            return lineasTicket;
        }

        private static bool EsFormatoSoloPrecios(string formato)
        {
            return string.Equals((formato ?? "").Trim(), FormatoPdfPrecios, StringComparison.OrdinalIgnoreCase);
        }

        // Valor del parametro `formato` que pide la lista de precios (sin cantidades ni totales).
        private const string FormatoPdfPrecios = "precios";

        // Reemplazo de "Enviar por WhatsApp" en el modal post-expendio (ver docs/DECISIONS.md).
        // El punto de expendio no tiene factura electronica ni nota de credito, y el cliente es
        // texto libre (sin Persona.Email confiable) -- por eso el email destino arranca vacio, a
        // cargar a mano.
        [HttpGet]
        public IActionResult ObtenerDatosEmailExpendio(int idExpendio)
        {
            try
            {
                var expendio = _oVentaN.getExpedioById(idExpendio);
                if (expendio == null || expendio.IdExpendio <= 0)
                    return Json(new { ok = false, msg = "Punto de expendio no encontrado." });

                string nombreEmpresa = ObtenerNombreEmpresaExpendio(expendio);
                string asunto = "Punto de expendio " + expendio.IdExpendio + " - " + nombreEmpresa;
                string cuerpo =
                    "Hola:\n\n" +
                    "Adjuntamos el comprobante del punto de expendio Nro " + expendio.IdExpendio + ".\n\n" +
                    "Este correo fue generado automáticamente. Ante cualquier consulta, podés responderlo directamente.\n\n" +
                    "Atentamente,\n" +
                    nombreEmpresa;

                // Presupuesto: va dirigido al cliente con el texto de "nuevos precios".
                if (Negocio.SectorPuntoExpendio.EsPresupuesto(expendio.Sector))
                {
                    asunto = "Presupuesto - " + nombreEmpresa;
                    cuerpo =
                        "Hola:\n\n" +
                        TextoPresentacionPresupuesto(expendio, nombreEmpresa) + "\n\n" +
                        "Adjuntamos el detalle en PDF. Ante cualquier consulta, pueden responder este correo directamente.\n\n" +
                        "Atentamente,\n" +
                        nombreEmpresa;
                }

                return Json(new { ok = true, email = "", asunto, mensaje = cuerpo });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        [HttpPost]
        public IActionResult EnviarComprobanteEmailExpendio(int idExpendio, string emailDestino, string asunto, string mensaje, string formato = null)
        {
            try
            {
                var expendio = _oVentaN.getExpedioById(idExpendio);
                if (expendio == null || expendio.IdExpendio <= 0)
                    return Json(new { ok = false, msg = "Punto de expendio no encontrado." });

                emailDestino = (emailDestino ?? "").Trim();
                asunto = (asunto ?? "").Trim();
                mensaje = (mensaje ?? "").Trim();

                if (string.IsNullOrWhiteSpace(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email destino." });

                if (!SmtpMailHelper.IsValidEmail(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email válido." });

                if (string.IsNullOrWhiteSpace(asunto))
                    return Json(new { ok = false, msg = "Ingrese un asunto." });

                string nombreEmpresa = ObtenerNombreEmpresaExpendio(expendio);
                var empresaExpendio = ObtenerEmpresaExpendio(expendio);
                byte[] pdfBytes = GenerarPdfExpendio(expendio, EsFormatoSoloPrecios(formato));
                string nombreAdjunto = (Negocio.SectorPuntoExpendio.EsPresupuesto(expendio.Sector) ? "Presupuesto_" : "PuntoExpendio_") + expendio.IdExpendio + ".pdf";
                string fromName = SmtpMailHelper.BuildTenantFromName(nombreEmpresa);
                string replyToEmail = empresaExpendio != null ? (empresaExpendio.Email ?? "").Trim() : "";

                SmtpMailHelper.SendMail(
                    toEmail: emailDestino,
                    toName: "",
                    subject: asunto,
                    bodyHtml: ConvertirTextoAHtmlExpendio(mensaje),
                    attachmentFileName: nombreAdjunto,
                    attachmentBytes: pdfBytes,
                    attachmentContentType: "application/pdf",
                    fromNameOverride: fromName,
                    replyToEmail: SmtpMailHelper.IsValidEmail(replyToEmail) ? replyToEmail : null,
                    replyToName: nombreEmpresa
                );

                return Json(new { ok = true, msg = "El comprobante se envió correctamente." });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo enviar el email. " + ex.Message });
            }
        }

        private Entidades.Empresa ObtenerEmpresaExpendio(Entidades.Venta expendio)
        {
            return (expendio != null && expendio.Sucursal != null ? expendio.Sucursal.Empresa : null)
                ?? _usuarioActual.Empresa;
        }

        private string ObtenerNombreEmpresaExpendio(Entidades.Venta expendio)
        {
            var empresaExpendio = ObtenerEmpresaExpendio(expendio);
            string nombre = empresaExpendio != null
                ? (!string.IsNullOrWhiteSpace(empresaExpendio.NombreFantasia) ? empresaExpendio.NombreFantasia : empresaExpendio.RazonSocialAfip)
                : "";
            return !string.IsNullOrWhiteSpace(nombre)
                ? nombre.Trim()
                : "CarniSys";
        }

        private string ConvertirTextoAHtmlExpendio(string texto)
        {
            string safe = System.Net.WebUtility.HtmlEncode(texto ?? "");
            safe = safe.Replace("\r\n", "\n").Replace("\r", "\n");
            string cuerpoHtml = "<p>" + safe.Replace("\n\n", "</p><p>").Replace("\n", "<br />") + "</p>";
            string pieHtml =
                "<div style=\"margin-top:24px; padding-top:12px; border-top:1px solid #ddd; font-size:11px; color:#777; line-height:1.4;\">" +
                "<p>CarniSys es un software de gestión comercial para pequeños y medianos comercios, diseñado para administrar ventas, stock y facturación, con integración a balanzas para agilizar la atención en productos pesables.</p>" +
                "</div>";

            return cuerpoHtml + pieHtml;
        }

        // Texto de presentacion del presupuesto (PDF y email): plantilla fija, decision del
        // usuario 2026-09-26 (ver docs/DECISIONS.md). La fecha es la del expendio, o sea la que
        // se eligio en el POS (puede ser futura), no la de hoy.
        private static string TextoPresentacionPresupuesto(Entidades.Venta expendio, string nombreEmpresa)
        {
            return "Nos dirigimos a ustedes desde " + nombreEmpresa +
                   ", con el fin de hacerles llegar los nuevos precios a partir del " +
                   expendio.FechaVenta.ToString("dd/MM/yyyy") + ".";
        }

        // PDF de un expendio (todos los sectores), con el mismo formato visual que el comprobante
        // de venta (GenerarDocsCore.GenerarFacturaPDF): nombre de fantasia en rojo, letra central,
        // datos a la derecha, encabezado de tabla rosado y lineas grises. Pedido del usuario
        // 2026-09-26: los demas sectores usan el mismo diseno que el presupuesto (letra "X" y
        // titulo "EXPENDIO" en vez de "P" / "PRESUPUESTO", con el sector y el nro de remito).
        // Solo PRESUPUESTO admite la lista de precios (soloPrecios) y el texto de presentacion.
        //  - soloPrecios=true (lista de precios, solo presupuesto): Codigo, Descripcion, Precio (sin cantidades ni
        //    totales, sin sucursal ni vendedor); con texto de presentacion y datos fiscales de la empresa.
        //  - soloPrecios=false (Ver / imprimir): ademas Cantidad e Importe y totales, con sucursal y
        //    vendedor; sin texto de presentacion, vigencia, CUIT, IIBB, razon social ni cond. IVA.
        // La columna se llama "Precio" (no "por kg") porque un producto no pesable se vende por unidad.
        // Es un documento no fiscal (letra + leyenda, como la "X" de los comprobantes internos).
        private byte[] GenerarPdfExpendio(Entidades.Venta expendio, bool soloPrecios)
        {
            bool esPresupuesto = Negocio.SectorPuntoExpendio.EsPresupuesto(expendio.Sector);
            soloPrecios = soloPrecios && esPresupuesto;   // la lista de precios es solo del presupuesto
            string tituloDocumento = esPresupuesto ? "PRESUPUESTO" : "EXPENDIO";
            string letraDocumento = esPresupuesto ? "P" : "X";
            string nroDocumentoTexto = (esPresupuesto ? "N° Presupuesto: " : "N° Expendio: ") + expendio.IdExpendio;
            string sector = (expendio.Sector ?? "").Trim();
            string nroRemito = (expendio.NroRemito ?? "").Trim();

            const string ColorMarca = "#AE0000";      // rojo de marca del comprobante de venta
            const string ColorEncabezadoTabla = "#FFC8C8";

            var lineas = expendio.LineasVenta ?? new List<Entidades.LineaVenta>();
            var culturaAr = new CultureInfo("es-AR");
            var empresa = ObtenerEmpresaExpendio(expendio);
            string nombreEmpresa = ObtenerNombreEmpresaExpendio(expendio);
            string razonSocial = empresa != null ? (empresa.RazonSocialAfip ?? "").Trim() : "";
            string domicilio = empresa != null
                ? ((empresa.Domicilio ?? "").Trim() + (string.IsNullOrWhiteSpace(empresa.Ciudad) ? "" : " - " + empresa.Ciudad.Trim()))
                : "";
            string contacto = empresa != null
                ? string.Join("  |  ", new[] { (empresa.Telefono ?? "").Trim(), (empresa.Email ?? "").Trim() }.Where(x => x.Length > 0))
                : "";
            string cliente = (expendio.IdentificacionExpendio ?? "").Trim();
            string vendedor = expendio.Vendedor != null ? (expendio.Vendedor.Nombre ?? "") : "";
            string sucursal = expendio.Sucursal != null ? (expendio.Sucursal.SucursalNombre ?? "") : "";
            string observaciones = (expendio.Observaciones ?? "").Trim();

            var documento = Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(24, Unit.Point);
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Content().Column(col =>
                    {
                        col.Spacing(6);

                        // ===== CABECERA =====
                        col.Item().Row(row =>
                        {
                            row.RelativeItem().Column(izq =>
                            {
                                izq.Item().Text(nombreEmpresa).FontSize(20).FontColor(ColorMarca).Bold();
                                // Razon social y condicion de IVA solo en la lista de precios; el PDF
                                // completo (Ver / imprimir) los omite, pedido del usuario 2026-09-26.
                                if (soloPrecios && !string.IsNullOrWhiteSpace(razonSocial) && !string.Equals(razonSocial, nombreEmpresa, StringComparison.OrdinalIgnoreCase))
                                    izq.Item().PaddingTop(6).Text("Razón Social: " + razonSocial);
                                if (!string.IsNullOrWhiteSpace(domicilio))
                                    izq.Item().Text(domicilio);
                                if (!string.IsNullOrWhiteSpace(contacto))
                                    izq.Item().Text(contacto);
                                // Condicion derivada del flag esRRII de la empresa, no del texto libre (puede estar vacio).
                                if (soloPrecios && empresa != null)
                                    izq.Item().Text("Cond. IVA: " + Entidades.EmisorFiscal.TextoCondicionIva(empresa.EsRRII));
                            });

                            row.RelativeItem().AlignCenter().Column(centro =>
                            {
                                centro.Item().AlignCenter().Text(letraDocumento).FontSize(34).Bold();
                                centro.Item().AlignCenter().Text("- Documento no válido como factura -").FontSize(7);
                            });

                            row.RelativeItem().AlignRight().Column(der =>
                            {
                                der.Item().AlignRight().Text(tituloDocumento).FontSize(12).Bold();
                                der.Item().AlignRight().Text(nroDocumentoTexto).Bold();
                                der.Item().AlignRight().Text("Fecha: " + expendio.FechaVenta.ToString(esPresupuesto ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm"));
                                if (soloPrecios && empresa != null && empresa.Cuit > 0)
                                    der.Item().AlignRight().Text("CUIT: " + empresa.Cuit);
                                if (soloPrecios && empresa != null && empresa.Iibb > 0)
                                    der.Item().AlignRight().Text("IIBB: " + empresa.Iibb);
                            });
                        });

                        col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);

                        // ===== CLIENTE / DATOS =====
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(4.5f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(2.5f);
                            });

                            table.Cell().Text("Cliente:").Bold();
                            table.Cell().Text(string.IsNullOrWhiteSpace(cliente) ? "-" : cliente);

                            if (soloPrecios)
                            {
                                // Lista de precios: sin sucursal ni vendedor, con la fecha desde la que rigen.
                                table.Cell().Text("Vigencia desde:").Bold();
                                table.Cell().Text(expendio.FechaVenta.ToString("dd/MM/yyyy"));
                            }
                            else
                            {
                                // PDF completo (Ver / imprimir): sin vigencia; conserva sucursal y vendedor.
                                // Los demas sectores muestran el sector a la derecha del cliente.
                                if (esPresupuesto)
                                {
                                    table.Cell();
                                    table.Cell();
                                }
                                else
                                {
                                    table.Cell().Text("Sector:").Bold();
                                    table.Cell().Text(string.IsNullOrWhiteSpace(sector) ? "-" : sector);
                                }

                                table.Cell().Text("Sucursal:").Bold();
                                table.Cell().Text(string.IsNullOrWhiteSpace(sucursal) ? "-" : sucursal);
                                table.Cell().Text("Vendedor:").Bold();
                                table.Cell().Text(string.IsNullOrWhiteSpace(vendedor) ? "-" : vendedor);

                                // Sector REMITOS: numero de remito (ver Negocio.NroRemito).
                                if (!esPresupuesto && nroRemito.Length > 0)
                                {
                                    table.Cell().Text("Nro remito:").Bold();
                                    table.Cell().Text(nroRemito).Bold();
                                    table.Cell();
                                    table.Cell();
                                }
                            }
                        });

                        col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);

                        // ===== TEXTO DE PRESENTACION (solo lista de precios) =====
                        if (soloPrecios)
                            col.Item().PaddingTop(12).PaddingBottom(10).Text(TextoPresentacionPresupuesto(expendio, nombreEmpresa)).FontSize(10);

                        // ===== PRODUCTOS =====
                        // Lista de precios: tabla angosta (Producto [codigo] + Precio) en vez de ocupar toda la hoja.
                        var contenedorProductos = col.Item();
                        if (soloPrecios)
                            contenedorProductos = contenedorProductos.MaxWidth(360);

                        contenedorProductos.Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                if (soloPrecios)
                                {
                                    c.RelativeColumn(6f);
                                }
                                else
                                {
                                    c.RelativeColumn(1.5f);
                                    c.RelativeColumn(6f);
                                    c.RelativeColumn(2f);
                                }
                                c.RelativeColumn(2.2f);
                                if (!soloPrecios)
                                    c.RelativeColumn(2.2f);
                            });

                            table.Header(h =>
                            {
                                if (soloPrecios)
                                {
                                    h.Cell().Background(ColorEncabezadoTabla).Padding(4).Text("Producto").Bold();
                                }
                                else
                                {
                                    h.Cell().Background(ColorEncabezadoTabla).Padding(4).Text("Código").Bold();
                                    h.Cell().Background(ColorEncabezadoTabla).Padding(4).Text("Descripción").Bold();
                                }
                                if (!soloPrecios)
                                    h.Cell().Background(ColorEncabezadoTabla).Padding(4).AlignRight().Text("Cantidad").Bold();
                                h.Cell().Background(ColorEncabezadoTabla).Padding(4).AlignRight().Text("Precio").Bold();
                                if (!soloPrecios)
                                    h.Cell().Background(ColorEncabezadoTabla).Padding(4).AlignRight().Text("Importe").Bold();
                            });

                            foreach (var linea in lineas)
                            {
                                string nombreProducto = linea.Corte != null
                                    ? (!string.IsNullOrWhiteSpace(linea.Corte.corte) ? linea.Corte.corte : linea.Corte.CorteDesc)
                                    : "";

                                // Filita gris fina entre productos para que la lista de precios se lea de corrido.
                                string codigoProducto = linea.Corte != null ? linea.Corte.Codigo.ToString() : "";
                                if (soloPrecios)
                                {
                                    // "Nombre [cod: N]" en una sola columna.
                                    // El codigo va un punto mas chico y en gris para que destaque el nombre.
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(t =>
                                    {
                                        t.Span(nombreProducto);
                                        if (codigoProducto.Length > 0)
                                            t.Span(" [cod: " + codigoProducto + "]").FontSize(8).FontColor(Colors.Grey.Darken1);
                                    });
                                }
                                else
                                {
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(codigoProducto);
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(nombreProducto);
                                }
                                if (!soloPrecios)
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(linea.CantKg.ToString("F3"));
                                table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(linea.PrecioKg.ToString("$ #,##0.00", culturaAr));
                                if (!soloPrecios)
                                    table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text((linea.CantKg * linea.PrecioKg).ToString("$ #,##0.00", culturaAr));
                            }
                        });

                        // ===== TOTALES (solo formato completo) =====
                        if (!soloPrecios)
                        {
                            col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);
                            col.Item().Row(row =>
                            {
                                row.RelativeItem(5).Text("Items: " + lineas.Count + "   |   Kilos: " + lineas.Sum(x => x.CantKg).ToString("F3", culturaAr));
                                row.RelativeItem(1).AlignRight().Text("TOTAL:").Bold();
                                row.RelativeItem(1.4f).AlignRight().Text(expendio.TotalImporte.ToString("$ #,##0.00", culturaAr)).Bold();
                            });
                            col.Item().LineHorizontal(1).LineColor(Colors.Grey.Medium);
                        }

                        if (!string.IsNullOrWhiteSpace(observaciones))
                        {
                            col.Item().Text(t =>
                            {
                                t.DefaultTextStyle(x => x.FontSize(8));
                                t.Span("Obs: ").Bold();
                                t.Span(observaciones);
                            });
                        }
                    });

                    // Pie en cada hoja: empresa y numeracion de paginas.
                    page.Footer().Row(row =>
                    {
                        row.RelativeItem().Text(nombreEmpresa + " — " + (esPresupuesto ? "Presupuesto" : "Expendio") + " N° " + expendio.IdExpendio).FontSize(7).FontColor(Colors.Grey.Darken1);
                        row.RelativeItem().AlignRight().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(7).FontColor(Colors.Grey.Darken1));
                            t.Span("Página ");
                            t.CurrentPageNumber();
                            t.Span(" de ");
                            t.TotalPages();
                        });
                    });
                });
            });

            return documento.GeneratePdf();
        }

        private List<string> ObtenerSectores()
        {
            DataTable dt = _oVentaN.obtenerSectores() ?? new DataTable();
            return dt.Rows
                .Cast<DataRow>()
                .Select(r => Convert.ToString(r["sector"] ?? "").Trim())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(s => s)
                .ToList();
        }

        private void CargarSectores(SectorAbmVm model)
        {
            if (model == null)
                return;

            model.Sectores = ObtenerSectores()
                .Select(s => new SectorResumenVm
                {
                    Nombre = s,
                    EnUso = _oVentaN.sectorEstaEnUso(s)
                })
                .ToList();
        }
    }
}
