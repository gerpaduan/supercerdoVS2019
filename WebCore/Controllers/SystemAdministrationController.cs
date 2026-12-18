// Port de Web/Controllers/SystemAdministrationController.cs (ver docs/DECISIONS.md, migracion
// ASP.NET Core) -- Modulo 1 completo: Empresas, Sucursales, Usuarios y Alta rapida. Gate real
// portado 2026-09-06 (Batch 4 del plan de login/permisos reales, ver docs/DECISIONS.md): mismo
// criterio que SystemAdministrationAccessHelper.PuedeAdministrarSistema del clasico (Web/Helpers/
// SystemAdministrationAccessHelper.cs), pero via IUsuarioSesionService.UsuarioActual en vez de
// Session["Usuario"]. El original tambien puebla ViewBag.AlicuotasIva/CondicionesIva en
// OnActionExecuting para todo el controller; aca se puebla accion por accion donde se necesita
// (EditarEmpresa/GuardarEmpresa/AltaRapidaEmpresa/GuardarAltaRapidaEmpresa), mismo resultado.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Controllers
{
    public class SystemAdministrationController : Controller
    {
        // Hibrido SQL Server/Postgres (2026-09-05, ver docs/DECISIONS.md "Postgres es la base
        // oficial y unica" y docs/10-migracion-aspnet-core/gaps.md): antes instanciaba
        // SystemAdministrationRepository directo (siempre SQL Server), el unico controller que no
        // seguia el switch de WebCore.Infrastructure.NegocioFactory.
        private readonly ISystemAdministrationRepository _repo = WebCore.Infrastructure.NegocioFactory.CrearSystemAdministrationRepository();
        private readonly WebCore.Services.IUsuarioSesionService _sesion;

        public SystemAdministrationController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
        }

        // Gate real de super-admin de plataforma -- EsSuperAdmin (columna Usuarios.superadmin, NO
        // el sistema de Permisos/tienePermiso) resuelto contra el usuario real de la cookie, mismo
        // criterio que SystemAdministrationAccessHelper.PuedeAdministrarSistema del clasico.
        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            if (!_repo.EsSuperAdmin(_sesion.UsuarioActual.Id))
            {
                ViewBag.Title = "Administracion del sistema";
                ViewBag.Seccion = "Administracion del sistema";
                filterContext.Result = View("~/Views/Shared/AccesoDenegado.cshtml");
                return;
            }

            base.OnActionExecuting(filterContext);
        }

        public IActionResult Empresas()
        {
            var model = new SystemAdministrationEmpresaIndexVm
            {
                Items = _repo.ObtenerEmpresas()
            };

            ViewBag.Title = "Empresas";
            return View(model);
        }

        [HttpGet]
        public IActionResult EditarEmpresa(int id = 0)
        {
            var model = id > 0
                ? _repo.ObtenerEmpresa(id)
                : new SystemAdministrationEmpresaEditVm { Activa = true };

            if (model == null)
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Empresas";
                TempData["AlertMsg"] = "No se encontro la empresa seleccionada.";
                return RedirectToAction("Empresas");
            }

            model.EsEdicion = id > 0;
            CargarEmpresasDemo(model);
            ViewBag.Title = model.EsEdicion ? "Modificar empresa" : "Nueva empresa";
            ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
            ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarEmpresa(SystemAdministrationEmpresaEditVm model)
        {
            ValidarEmpresa(model);

            if (!ModelState.IsValid)
            {
                ViewBag.Title = model.IdEmpresa > 0 ? "Modificar empresa" : "Nueva empresa";
                model.EsEdicion = model.IdEmpresa > 0;
                CargarEmpresasDemo(model);
                ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
                ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
                return View("EditarEmpresa", model);
            }

            try
            {
                if (model.IdEmpresa > 0)
                {
                    _repo.ActualizarEmpresa(model);
                    TempData["AlertMsg"] = "La empresa se actualizo correctamente.";
                }
                else
                {
                    _repo.CrearEmpresa(model);
                    TempData["AlertMsg"] = "La empresa se creo correctamente.";
                }

                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Empresas";
                return RedirectToAction("Empresas");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.Message);
                ViewBag.Title = model.IdEmpresa > 0 ? "Modificar empresa" : "Nueva empresa";
                model.EsEdicion = model.IdEmpresa > 0;
                CargarEmpresasDemo(model);
                ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
                ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
                return View("EditarEmpresa", model);
            }
        }

        public IActionResult Sucursales(int idEmpresa = 0)
        {
            var model = new SystemAdministrationSucursalIndexVm
            {
                FiltroEmpresaId = idEmpresa,
                Empresas = _repo.ObtenerEmpresasSelectList(idEmpresa, true),
                Items = _repo.ObtenerSucursales(0),
                TieneTelefono = _repo.TablaSucursalTieneTelefono(),
                TieneActiva = _repo.TablaSucursalTieneActiva()
            };

            ViewBag.Title = "Sucursales";
            return View(model);
        }

        [HttpGet]
        public IActionResult EditarSucursal(int id = 0, int idEmpresa = 0)
        {
            var model = id > 0
                ? _repo.ObtenerSucursal(id)
                : new SystemAdministrationSucursalEditVm
                {
                    IdEmpresa = idEmpresa,
                    TieneTelefono = _repo.TablaSucursalTieneTelefono(),
                    TieneActiva = _repo.TablaSucursalTieneActiva(),
                    Activa = true
                };

            if (model == null)
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Sucursales";
                TempData["AlertMsg"] = "No se encontro la sucursal seleccionada.";
                return RedirectToAction("Sucursales");
            }

            model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
            model.EsEdicion = id > 0;

            if (!model.EsEdicion && model.IdEmpresa > 0)
            {
                model.SucursalesParaCopiarPuntoStock = _repo.ObtenerSucursalesSelectList(model.IdEmpresa);
            }

            ViewBag.Title = model.EsEdicion ? "Modificar sucursal" : "Nueva sucursal";
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarSucursal(SystemAdministrationSucursalEditVm model)
        {
            ValidarSucursal(model);

            if (!ModelState.IsValid)
            {
                model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
                model.TieneTelefono = _repo.TablaSucursalTieneTelefono();
                model.TieneActiva = _repo.TablaSucursalTieneActiva();
                model.EsEdicion = model.IdSucursal > 0;
                if (!model.EsEdicion)
                {
                    model.SucursalesParaCopiarPuntoStock = _repo.ObtenerSucursalesSelectList(model.IdEmpresa);
                }
                ViewBag.Title = model.EsEdicion ? "Modificar sucursal" : "Nueva sucursal";
                return View("EditarSucursal", model);
            }

            try
            {
                if (model.IdSucursal > 0)
                {
                    _repo.ActualizarSucursal(model);
                    TempData["AlertMsg"] = "La sucursal se actualizo correctamente.";
                }
                else
                {
                    _repo.CrearSucursal(model);
                    TempData["AlertMsg"] = "La sucursal se creo correctamente.";
                }

                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Sucursales";
                return RedirectToAction("Sucursales", new { idEmpresa = model.IdEmpresa });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.Message);
                model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
                model.TieneTelefono = _repo.TablaSucursalTieneTelefono();
                model.TieneActiva = _repo.TablaSucursalTieneActiva();
                model.EsEdicion = model.IdSucursal > 0;
                if (!model.EsEdicion)
                {
                    model.SucursalesParaCopiarPuntoStock = _repo.ObtenerSucursalesSelectList(model.IdEmpresa);
                }
                ViewBag.Title = model.EsEdicion ? "Modificar sucursal" : "Nueva sucursal";
                return View("EditarSucursal", model);
            }
        }

        public IActionResult Usuarios(int idEmpresa = 0)
        {
            var model = new SystemAdministrationUsuarioIndexVm
            {
                FiltroEmpresaId = idEmpresa,
                Empresas = _repo.ObtenerEmpresasSelectList(idEmpresa, true),
                Items = _repo.ObtenerUsuarios(0)
            };

            ViewBag.Title = "Usuarios";
            return View(model);
        }

        [HttpGet]
        public IActionResult EditarUsuario(int id = 0, int idEmpresa = 0)
        {
            var model = id > 0
                ? _repo.ObtenerUsuario(id)
                : new SystemAdministrationUsuarioEditVm
                {
                    IdEmpresa = idEmpresa,
                    Activo = true
                };

            if (model == null)
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Usuarios";
                TempData["AlertMsg"] = "No se encontro el usuario seleccionado.";
                return RedirectToAction("Usuarios");
            }

            model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
            model.Sucursales = _repo.ObtenerSucursalesSelectList(model.IdEmpresa, model.IdSucursalUser);
            model.EsEdicion = id > 0;

            ViewBag.Title = model.EsEdicion ? "Modificar usuario" : "Nuevo usuario";
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarUsuario(SystemAdministrationUsuarioEditVm model)
        {
            ValidarUsuario(model);

            if (!ModelState.IsValid)
            {
                model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
                model.Sucursales = _repo.ObtenerSucursalesSelectList(model.IdEmpresa, model.IdSucursalUser);
                model.EsEdicion = model.Id > 0;
                ViewBag.Title = model.EsEdicion ? "Modificar usuario" : "Nuevo usuario";
                return View("EditarUsuario", model);
            }

            try
            {
                if (model.Id > 0)
                {
                    _repo.ActualizarUsuario(model);
                    TempData["AlertMsg"] = "El usuario se actualizo correctamente.";
                }
                else
                {
                    _repo.CrearUsuario(model);
                    TempData["AlertMsg"] = "El usuario se creo correctamente.";
                }

                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Usuarios";
                return RedirectToAction("Usuarios", new { idEmpresa = model.IdEmpresa });
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.Message);
                model.Empresas = _repo.ObtenerEmpresasSelectList(model.IdEmpresa);
                model.Sucursales = _repo.ObtenerSucursalesSelectList(model.IdEmpresa, model.IdSucursalUser);
                model.EsEdicion = model.Id > 0;
                ViewBag.Title = model.EsEdicion ? "Modificar usuario" : "Nuevo usuario";
                return View("EditarUsuario", model);
            }
        }

        [HttpGet]
        public IActionResult AltaRapidaEmpresa()
        {
            var model = new SystemAdministrationAltaRapidaVm
            {
                TieneTelefonoSucursal = _repo.TablaSucursalTieneTelefono(),
                TieneActivaSucursal = _repo.TablaSucursalTieneActiva()
            };

            CargarEmpresasDemo(model.Empresa);
            ViewBag.Title = "Alta rapida de empresa";
            ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
            ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarAltaRapidaEmpresa(SystemAdministrationAltaRapidaVm model)
        {
            model = model ?? new SystemAdministrationAltaRapidaVm();
            model.TieneTelefonoSucursal = _repo.TablaSucursalTieneTelefono();
            model.TieneActivaSucursal = _repo.TablaSucursalTieneActiva();

            ValidarEmpresa(model.Empresa);
            ValidarSucursal(model.Sucursal, true);
            ValidarUsuario(model.Usuario, true);

            if (!ModelState.IsValid)
            {
                CargarEmpresasDemo(model.Empresa);
                ViewBag.Title = "Alta rapida de empresa";
                ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
                ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
                return View("AltaRapidaEmpresa", model);
            }

            try
            {
                _repo.CrearAltaRapida(model);
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Alta rapida";
                TempData["AlertMsg"] = "La empresa, la sucursal inicial y el usuario administrador se crearon correctamente.";
                return RedirectToAction("Empresas");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", ex.Message);
                CargarEmpresasDemo(model.Empresa);
                ViewBag.Title = "Alta rapida de empresa";
                ViewBag.AlicuotasIva = _repo.ObtenerAlicuotasIva();
                ViewBag.CondicionesIva = _repo.ObtenerCondicionesIva();
                return View("AltaRapidaEmpresa", model);
            }
        }

        [HttpGet]
        public JsonResult SucursalesPorEmpresa(int idEmpresa)
        {
            var items = _repo.ObtenerSucursalesSelectList(idEmpresa)
                .Select(x => new
                {
                    value = x.Value,
                    text = x.Text
                })
                .ToList();

            return Json(items);
        }

        // ------------------------------------------------------------------ Eliminar empresa
        // Borrado completo de una empresa (2026-12-18, ver docs/03-modulos/administracion-sistema.md "Borrado
        // de empresas"). Solo superadministrador (gate de OnActionExecuting) y solo Postgres. Doble validacion:
        // escribir el CUIT o la razon social + la contraseña del propio superadministrador. Una demo se borra
        // directo; una real tiene que estar desactivada y con copia bajada en las ultimas horas configuradas.
        // Las reglas duras las vuelve a verificar la funcion empresa_borrar de la base.

        private const string MensajeBorradoSoloPostgres = "Eliminar empresas solo funciona con la base Postgres.";

        [HttpGet]
        public IActionResult EliminarEmpresa(int id)
        {
            var datos = WebCore.Infrastructure.NegocioFactory.CrearBorradoEmpresa();
            if (datos == null)
                return VolverAEmpresas("warning", MensajeBorradoSoloPostgres);

            var model = ArmarEliminarEmpresa(datos, id);
            if (model == null)
                return VolverAEmpresas("error", "No se encontro la empresa seleccionada.");

            ViewBag.Title = "Eliminar empresa";
            return View(model);
        }

        // Baja la copia completa (.zip) y la registra: eso habilita el borrado de una empresa real. POST con
        // antiforgery porque deja registro (cambia estado).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DescargarCopiaEmpresa(int id)
        {
            var datos = WebCore.Infrastructure.NegocioFactory.CrearBorradoEmpresa();
            if (datos == null)
                return VolverAEmpresas("warning", MensajeBorradoSoloPostgres);

            var empresa = id > 0 ? _repo.ObtenerEmpresa(id) : null;
            if (empresa == null)
                return VolverAEmpresas("error", "No se encontro la empresa seleccionada.");

            long.TryParse(empresa.Cuit, out long cuit);
            DateTime ahoraUtc = DateTime.UtcNow;
            string rutaTemporal = System.IO.Path.GetTempFileName();
            try
            {
                List<DatosPostgres.BorradoEmpresaPg.FilasTabla> copiadas;
                using (var archivo = System.IO.File.Create(rutaTemporal))
                    copiadas = BorradoEmpresaCopia.EscribirZip(datos, id, empresa.RazonSocialAfip, cuit, archivo, ahoraUtc);

                // Recien con el zip completo se deja constancia de la copia.
                var usuario = _sesion.UsuarioActual;
                datos.RegistrarCopia(id, usuario.Id, usuario.User, copiadas);

                // El archivo temporal se borra solo al terminar de mandarlo (DeleteOnClose).
                var lectura = new System.IO.FileStream(rutaTemporal, System.IO.FileMode.Open, System.IO.FileAccess.Read,
                    System.IO.FileShare.Read | System.IO.FileShare.Delete, 81920, System.IO.FileOptions.DeleteOnClose);
                return File(lectura, "application/zip", BorradoEmpresaCopia.NombreArchivo(id, cuit, ahoraUtc));
            }
            catch (Exception ex)
            {
                // Se informa en pantalla con el motivo; el temporal a medio escribir no sirve.
                TryBorrarArchivo(rutaTemporal);
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Eliminar empresa";
                TempData["AlertMsg"] = "No se pudo armar la copia: " + ex.Message;
                return RedirectToAction("EliminarEmpresa", new { id });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ConfirmarEliminarEmpresa(int id, string confirmacion, string clave)
        {
            var datos = WebCore.Infrastructure.NegocioFactory.CrearBorradoEmpresa();
            if (datos == null)
                return VolverAEmpresas("warning", MensajeBorradoSoloPostgres);

            var model = ArmarEliminarEmpresa(datos, id);
            if (model == null)
                return VolverAEmpresas("error", "No se encontro la empresa seleccionada.");
            ViewBag.Title = "Eliminar empresa";

            if (model.Motivos.Count > 0)
            {
                model.Error = "Todavía no se puede eliminar: revisá los motivos de arriba.";
                return View("EliminarEmpresa", model);
            }

            // 1) Que escribio el nombre o el CUIT de ESTA empresa (evita borrar otra por un clic equivocado).
            long.TryParse(model.Cuit, out long cuit);
            if (!BorradoEmpresaReglas.ConfirmacionCoincide(confirmacion, cuit, model.RazonSocial))
            {
                model.Error = "Lo que escribiste no coincide con el CUIT ni con la razón social de la empresa.";
                return View("EliminarEmpresa", model);
            }

            // 2) La contraseña del propio superadministrador, con limite de intentos por sesion.
            string sessionId = ObtenerSessionIdEstable();
            if (BorradoEmpresaStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
            {
                model.Error = "Demasiados intentos. Esperá un momento antes de volver a probar.";
                model.SegundosBloqueo = (int)Math.Ceiling(retryAfter.TotalSeconds);
                return View("EliminarEmpresa", model);
            }

            var usuario = _sesion.UsuarioActual;
            var validado = string.IsNullOrWhiteSpace(clave)
                ? null
                : WebCore.Infrastructure.NegocioFactory.CrearUsuario(_sesion.Empresa, _sesion.Parametros).ValidarUsuarioWeb(usuario.User, clave);
            if (validado == null || validado.Id != usuario.Id)
            {
                var fallo = BorradoEmpresaStepUpRateLimiter.RegisterFailure(sessionId);
                model.Error = fallo.SeBloqueo
                    ? "Demasiados intentos. Esperá un momento antes de volver a probar."
                    : fallo.ConAviso("La contraseña es incorrecta.");
                model.SegundosBloqueo = fallo.SeBloqueo ? fallo.SegundosBloqueo : 0;
                return View("EliminarEmpresa", model);
            }
            BorradoEmpresaStepUpRateLimiter.Reset(sessionId);

            // 3) Borrado en una sola transaccion. Si la base rechaza (regla dura), no se borra nada y se muestra
            //    el motivo que da la funcion.
            List<DatosPostgres.BorradoEmpresaPg.FilasTabla> borradas;
            try
            {
                borradas = datos.Borrar(id, usuario.Id, usuario.User, HorasValidezCopia());
            }
            catch (Npgsql.PostgresException ex)
            {
                model.Error = "La base no permitió eliminar la empresa: " + ex.MessageText;
                return View("EliminarEmpresa", model);
            }

            long total = borradas.Sum(b => b.Filas);
            return VolverAEmpresas("success",
                "Se eliminó la empresa \"" + model.RazonSocial + "\" (" + total + " filas en " + borradas.Count + " tablas).");
        }

        // Arma la pantalla: datos, vista previa y motivos. null si la empresa no existe.
        private SystemAdministrationEliminarEmpresaVm ArmarEliminarEmpresa(DatosPostgres.BorradoEmpresaPg datos, int id)
        {
            var empresa = id > 0 ? _repo.ObtenerEmpresa(id) : null;
            if (empresa == null)
                return null;

            int horas = HorasValidezCopia();
            DateTime? ultimaCopia = datos.UltimaCopiaUtc(id);
            var filas = datos.ContarFilas(id)
                .Select(f => new SystemAdministrationFilasTablaVm { Tabla = f.Tabla, Filas = f.Filas })
                .ToList();

            var estado = new BorradoEmpresaReglas.EstadoEmpresa
            {
                IdEmpresa = empresa.IdEmpresa,
                EsDemo = empresa.EsDemo,
                Activa = empresa.Activa,
                EmpresaPropia = empresa.EmpresaPropia,
                UltimaCopiaUtc = ultimaCopia
            };

            return new SystemAdministrationEliminarEmpresaVm
            {
                IdEmpresa = empresa.IdEmpresa,
                RazonSocial = empresa.RazonSocialAfip ?? "",
                NombreFantasia = empresa.NombreFantasia ?? "",
                Cuit = empresa.Cuit ?? "",
                EsDemo = empresa.EsDemo,
                Activa = empresa.Activa,
                UltimaCopiaUtc = ultimaCopia,
                HorasValidezCopia = horas,
                Filas = filas,
                TotalFilas = filas.Sum(f => f.Filas),
                Motivos = BorradoEmpresaReglas.MotivosBloqueo(estado, _sesion.UsuarioActual.IdEmpresa, DateTime.UtcNow, horas)
            };
        }

        private static int HorasValidezCopia()
        {
            string valor = System.Configuration.ConfigurationManager.AppSettings["SystemAdministration:BorradoEmpresaHorasValidezCopia"];
            return int.TryParse(valor, out int horas) && horas > 0 && horas <= 24 * 30
                ? horas
                : BorradoEmpresaReglas.HorasValidezCopiaPorDefecto;
        }

        private IActionResult VolverAEmpresas(string tipo, string mensaje)
        {
            TempData["AlertType"] = tipo;
            TempData["AlertTitle"] = "Empresas";
            TempData["AlertMsg"] = mensaje;
            return RedirectToAction("Empresas");
        }

        private static void TryBorrarArchivo(string ruta)
        {
            try
            {
                if (System.IO.File.Exists(ruta)) System.IO.File.Delete(ruta);
            }
            catch (System.IO.IOException ex)
            {
                // No es grave (queda un temporal huerfano), pero se deja rastro.
                System.Diagnostics.Trace.TraceWarning("No se pudo borrar el temporal de la copia de empresa " + ruta + ": " + ex.Message);
            }
        }

        // Ver ComprasController.ObtenerSessionIdEstable: Session no manda la cookie hasta el primer write, y sin
        // eso el limite de intentos por sesion nunca acumula.
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(Microsoft.AspNetCore.Http.SessionExtensions.GetString(HttpContext.Session, "_estable")))
                Microsoft.AspNetCore.Http.SessionExtensions.SetString(HttpContext.Session, "_estable", "1");
            return HttpContext.Session.Id;
        }

        private void ValidarSucursal(SystemAdministrationSucursalEditVm model, bool permitirEmpresaPendiente = false)
        {
            if (model == null)
            {
                ModelState.AddModelError("", "No se recibieron datos de la sucursal.");
                return;
            }

            model.Sucursal = (model.Sucursal ?? "").Trim();
            if (!permitirEmpresaPendiente && model.IdEmpresa <= 0)
                ModelState.AddModelError("IdEmpresa", "Debe seleccionar una empresa.");
        }

        private void ValidarUsuario(SystemAdministrationUsuarioEditVm model, bool permitirEmpresaPendiente = false)
        {
            if (model == null)
            {
                ModelState.AddModelError("", "No se recibieron datos del usuario.");
                return;
            }

            model.Nombre = (model.Nombre ?? "").Trim();
            model.Usuario = (model.Usuario ?? "").Trim();
            model.Email = (model.Email ?? "").Trim();
            model.Clave = model.Clave ?? "";
            model.ConfirmarClave = model.ConfirmarClave ?? "";

            if (!permitirEmpresaPendiente && model.IdEmpresa <= 0)
                ModelState.AddModelError("IdEmpresa", "Debe seleccionar una empresa.");

            if (model.Id == 0 && string.IsNullOrWhiteSpace(model.Clave))
                ModelState.AddModelError("Clave", "La clave es obligatoria para un usuario nuevo.");

            if (!string.IsNullOrWhiteSpace(model.Clave) && !string.Equals(model.Clave, model.ConfirmarClave, StringComparison.Ordinal))
                ModelState.AddModelError("ConfirmarClave", "La confirmacion de clave no coincide.");

            // Politica de clave segura (ver Negocio.PoliticaClave).
            if (!string.IsNullOrWhiteSpace(model.Clave))
            {
                string? errorClave = Negocio.PoliticaClave.ValidarClave(model.Clave, model.Usuario);
                if (errorClave != null)
                    ModelState.AddModelError("Clave", errorClave);
            }

            if (_repo.ExisteUsuario(model.Usuario, model.Id))
                ModelState.AddModelError("Usuario", "Ya existe un usuario con ese nombre de acceso.");

            if (!string.IsNullOrWhiteSpace(model.Email))
            {
                var usuarioValidador = new Entidades.Usuario();
                if (!usuarioValidador.EsEmailValido(model.Email))
                    ModelState.AddModelError("Email", "El email no es valido.");
                else if (_repo.ExisteEmail(model.Email, model.Id))
                    ModelState.AddModelError("Email", "Ya existe un usuario con ese email.");
            }
        }

        private void ValidarEmpresa(SystemAdministrationEmpresaEditVm model)
        {
            if (model == null)
            {
                ModelState.AddModelError("", "No se recibieron datos de la empresa.");
                return;
            }

            model.RazonSocialAfip = (model.RazonSocialAfip ?? "").Trim();
            model.Cuit = (model.Cuit ?? "").Trim();
            model.CondicionIVA = (model.CondicionIVA ?? "").Trim();
            model.Email = (model.Email ?? "").Trim();

            long cuit;
            if (!long.TryParse(model.Cuit, out cuit) || cuit <= 0)
                ModelState.AddModelError("Cuit", "El CUIT no es valido.");
            else if (_repo.ExisteCuit(cuit, model.IdEmpresa))
                ModelState.AddModelError("Cuit", "Ya existe una empresa con ese CUIT.");

            if (!string.IsNullOrWhiteSpace(model.Email))
            {
                var usuarioValidador = new Entidades.Usuario();
                if (!usuarioValidador.EsEmailValido(model.Email))
                    ModelState.AddModelError("Email", "El email no es valido.");
            }

            ValidarDemoYCopiaProductos(model);
        }

        // Empresas demo (2026-12-18, ver docs/DECISIONS.md "Empresas demo para mostrar a clientes").
        // - Una demo factura SIEMPRE en homologacion: se fuerza aca, ignorando lo que venga del form
        //   (la base ademas lo exige con el CHECK ck_empresas_demo_solo_homologacion).
        // - La copia de productos solo existe en el alta y solo desde una empresa demo.
        // - Las dos cosas usan columnas que solo existen en Postgres.
        private void ValidarDemoYCopiaProductos(SystemAdministrationEmpresaEditVm model)
        {
            if (model.IdEmpresa > 0)
                model.IdEmpresaOrigenProductos = 0;

            if ((model.EsDemo || model.IdEmpresaOrigenProductos > 0) && !WebCore.Infrastructure.NegocioFactory.UsarPostgres)
            {
                ModelState.AddModelError("EsDemo", "Las empresas demo y la copia de productos requieren Postgres.");
                return;
            }

            if (model.EsDemo)
                model.EntornoHomoProd = AFIP.AfipEntorno.Homologacion;

            if (model.IdEmpresaOrigenProductos > 0
                && !_repo.ObtenerEmpresas().Any(e => e.IdEmpresa == model.IdEmpresaOrigenProductos && e.EsDemo))
                ModelState.AddModelError("IdEmpresaOrigenProductos", "Solo se pueden copiar productos de una empresa demo.");
        }

        // Opciones del selector "Copiar productos de" (solo en el alta): las empresas demo existentes.
        private void CargarEmpresasDemo(SystemAdministrationEmpresaEditVm model)
        {
            if (model == null || model.IdEmpresa > 0) return;

            model.EmpresasDemo = _repo.ObtenerEmpresas()
                .Where(e => e.EsDemo)
                .Select(e => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Value = e.IdEmpresa.ToString(),
                    Text = string.IsNullOrWhiteSpace(e.NombreFantasia) ? e.RazonSocialAfip : e.NombreFantasia,
                    Selected = e.IdEmpresa == model.IdEmpresaOrigenProductos
                })
                .ToList();
        }
    }
}
