// Port de Web/Controllers/DispositivosSegurosController.cs (ver docs/DECISIONS.md, migracion
// ASP.NET Core, Modulo 6 -- Reportes y administracion). Registro de PCs conocidas (numero de
// serie via agente local) que saltan el bloqueo por IP del login. Usuario/empresa reales via
// IUsuarioSesionService (login real, ver docs/DECISIONS.md 2026-09-06) -- ya no hay stub
// hardcodeado.
//
// Acceso (2026-10-22, ver docs/DECISIONS.md): el menu Configuracion -> Dispositivos seguros lo ve todo
// usuario, pero la pantalla solo opera con un ADMINISTRADOR: si la sesion es admin entra directo; si no
// (usuario de produccion o comun) se pide usuario y clave de un admin ("operador", mismo login que Ventas/
// Compras) y queda activo en Session hasta salir de la pantalla (PermisosHelper.LimpiarOperadorModuloSiSalioDelModulo).
// Lo que se hace en la pantalla queda a nombre del operador, no de la cuenta de sesion.
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Controllers
{
    public class DispositivosSegurosController : Controller
    {
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly Negocio.DispositivoSeguro _oDispositivoN;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public DispositivosSegurosController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
            _empresa = sesion.Empresa;
            _oDispositivoN = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(_empresa);
        }

        // Clave del operador en Session ("OperadorModulo_DispositivosSeguros"): el nombre del modulo debe ser
        // igual al del controller para que el layout lo limpie al salir de la pantalla.
        private const string ModuloOperador = "DispositivosSeguros";

        // Quien opera la pantalla: el usuario de sesion si es admin; si no, el admin que se logueo como
        // operador (null si todavia no lo hizo).
        private Entidades.Usuario OperadorActivo
        {
            get
            {
                if (PuedeAdministrar(_usuarioActual)) return _usuarioActual;
                return PermisosHelper.ObtenerOperadorModulo(HttpContext.Session, ModuloOperador);
            }
        }

        [HttpGet]
        public IActionResult Index()
        {
            // Sin admin (de sesion u operador) no se muestra nada: se pide el login de un administrador.
            if (!PuedeAdministrar(OperadorActivo))
                return RedirectToAction("AutorizarModulo", new { returnUrl = Url.Action("Index", "DispositivosSeguros") });

            var model = new DispositivosSegurosIndexVm
            {
                PuedeAdministrar = true,
                Items = _oDispositivoN.Listar(_empresa.IdEmpresa)
            };

            // Solicitudes pendientes (Fase 1c). Solo las ve quien puede administrar. Si la tabla todavia no
            // existe en este servidor (script pendiente), la pantalla sigue funcionando sin la seccion.
            if (model.PuedeAdministrar)
            {
                try
                {
                    model.Solicitudes = _oDispositivoN.ListarSolicitudesPendientes(_empresa.IdEmpresa);
                }
                catch (Exception ex)
                {
                    HttpContext.RequestServices.GetRequiredService<ILogger<DispositivosSegurosController>>()
                        .LogWarning(ex, "No se pudieron listar las solicitudes de dispositivo pendientes.");
                }
            }

            CargarPoints(model);

            ViewBag.Title = "Dispositivos seguros";
            ViewBag.Seccion = "Dispositivos seguros";
            return View("~/Views/DispositivosSeguros/Index.cshtml", model);
        }

        // Seccion "Cobro con Point" (Mercado Pago Point, etapa 3, 2026-12-15): solo si la empresa tiene Points cargados.
        private void CargarPoints(DispositivosSegurosIndexVm model)
        {
            var points = WebCore.Infrastructure.NegocioFactory.CrearMpPointRepository(_empresa);
            var config = WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa);
            if (points == null || config == null) return;
            var lista = points.Listar().Where(p => p.Activo && p.Vinculado).ToList();
            if (points.Listar().Count == 0) return;

            model.PointsOpciones = lista
                .OrderBy(p => p.Alias, StringComparer.CurrentCultureIgnoreCase)
                .Select(p => new DispositivoPointOpcionVm { Id = p.Id, Nombre = p.Alias ?? ("Point #" + p.Id), IdSucursal = p.IdSucursal })
                .ToList();
            model.Sucursales = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa).findAll()
                .Select(s => new DispositivoPointOpcionVm { Id = s.IdSucursal, Nombre = s.SucursalNombre ?? ("Sucursal " + s.IdSucursal) })
                .ToList();
            model.Points = config.ListarDispositivos()
                .Select(d => new DispositivoPointFilaVm
                {
                    IdDispositivo = d.IdDispositivo,
                    Descripcion = d.Descripcion ?? "",
                    IdSucursal = d.IdSucursal,
                    IdPointPredeterminado = d.IdPointPredeterminado
                })
                .ToList();
        }

        // Sucursal y Point predeterminado de una PC autorizada (la "caja", decision 8 del plan). El Point tiene que ser de
        // esa sucursal; sin sucursal elegida se toma la del Point. Vacio = sin predeterminado.
        // asistenteTitular: se guardo desde el paso "Point de cada PC" del asistente de Mercado Pago (etapa 4) y vuelve ahi.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarPointDispositivo(int idDispositivo, int? idSucursal, int? idPoint, int? asistenteTitular)
        {
            if (!PuedeAdministrar(OperadorActivo))
                return RedirectToAction("AutorizarModulo", new { returnUrl = Url.Action("Index", "DispositivosSeguros") });

            var points = WebCore.Infrastructure.NegocioFactory.CrearMpPointRepository(_empresa);
            var config = WebCore.Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_empresa);
            string? error = null;
            if (points == null || config == null) error = "Mercado Pago no está disponible en este servidor.";

            Entidades.MpPoint? point = null;
            if (error == null && idPoint.HasValue && idPoint.Value > 0)
            {
                point = points!.Obtener(idPoint.Value);
                if (point == null || !point.Activo || !point.Vinculado) error = "Ese Point no está disponible.";
                else if (idSucursal.HasValue && idSucursal.Value > 0 && point.IdSucursal != idSucursal) error = "El Point elegido es de otra sucursal.";
            }
            int? sucursal = idSucursal.HasValue && idSucursal.Value > 0 ? idSucursal : point?.IdSucursal;
            if (error == null && sucursal.HasValue)
            {
                var suc = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa).findById(sucursal.Value);
                if (suc == null || suc.IdEmpresa != _empresa.IdEmpresa) error = "La sucursal no existe.";
            }

            if (error == null)
            {
                try
                {
                    config!.GuardarDispositivo(idDispositivo, sucursal, point?.Id);
                }
                catch (InvalidOperationException ex)
                {
                    error = ex.Message;
                }
            }

            if (asistenteTitular.HasValue)
            {
                TempData[error == null ? "MercadoPagoMensaje" : "MercadoPagoError"] = error ?? "Se guardó el Point de la PC.";
                return RedirectToAction("Paso", "MercadoPagoAsistente",
                    new { idTitular = asistenteTitular.Value, paso = (int)WebCore.Services.MercadoPago.MpPasoAsistente.PorCaja });
            }
            TempData["AlertType"] = error == null ? "success" : "danger";
            TempData["AlertTitle"] = "Cobro con Point";
            TempData["AlertMsg"] = error ?? "Se guardó el Point predeterminado de la PC.";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Agregar(string numeroSerie, string descripcion)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para agregar dispositivos seguros.";
                return RedirectToAction("Index");
            }

            numeroSerie = (numeroSerie ?? "").Trim();
            if (string.IsNullOrWhiteSpace(numeroSerie))
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Dispositivos seguros";
                TempData["AlertMsg"] = "El número de serie es obligatorio.";
                return RedirectToAction("Index");
            }

            // Codigo de procesador del agente viejo (2026-12-16): se repite entre PCs con el mismo procesador. Cuando se
            // apaga DispositivoSeguro:AceptarCodigoProcesador el login ya no lo usa, asi que tampoco se deja cargar.
            if (!DispositivoSeguroSettings.AceptarCodigoProcesador && IdentidadPc.EsCodigoProcesador(numeroSerie))
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Dispositivos seguros";
                TempData["AlertMsg"] = "Ese código es del método anterior (código de procesador) y ya no se acepta. Pedile al usuario que, desde esa PC, use la opción \"Autorizar esta PC\" del menú, o que ingrese y te mande la solicitud.";
                return RedirectToAction("Index");
            }

            try
            {
                _oDispositivoN.Agregar(new Entidades.DispositivoSeguro
                {
                    IdEmpresa = _empresa.IdEmpresa,
                    NumeroSerie = numeroSerie,
                    Descripcion = (descripcion ?? "").Trim(),
                    IdUsuarioCreador = OperadorActivo.Id
                });

                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Dispositivos seguros";
                TempData["AlertMsg"] = "El dispositivo se agregó correctamente.";
            }
            catch (Exception ex)
            {
                TempData["AlertType"] = "error";
                TempData["AlertTitle"] = "Dispositivos seguros";
                TempData["AlertMsg"] = "No se pudo agregar el dispositivo: " + ex.Message;
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para eliminar dispositivos seguros.";
                return RedirectToAction("Index");
            }

            _oDispositivoN.Eliminar(id, _empresa.IdEmpresa);

            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = "El dispositivo se eliminó correctamente.";
            return RedirectToAction("Index");
        }

        // Bloquear / desbloquear un dispositivo (login solo desde dispositivos seguros, 2026-09-19).
        // Un dispositivo bloqueado no cuenta como seguro y no se puede re-autorizar por mail; para
        // que el usuario vuelva a usarlo hay que desbloquearlo aca.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CambiarBloqueo(int id, bool bloquear)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para bloquear dispositivos seguros.";
                return RedirectToAction("Index");
            }

            _oDispositivoN.SetBloqueado(id, _empresa.IdEmpresa, bloquear);

            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = bloquear ? "El dispositivo se bloqueó: ya no puede usarse para ingresar." : "El dispositivo se desbloqueó.";
            return RedirectToAction("Index");
        }

        // Solicitudes de autorizacion de dispositivo (2026-10-02, Fase 1c, ver docs/DECISIONS.md "Login
        // por CUIT, clave rapida (PIN) y politica de clave"). Aprobar da de alta el dispositivo
        // (Origen="Solicitud"); la descripcion se puede editar antes de aprobar. Ambas acciones dejan
        // constancia en la auditoria de accesos.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AprobarSolicitud(int id, string? descripcion)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para autorizar dispositivos.";
                return RedirectToAction("Index");
            }

            var solicitud = _oDispositivoN.ObtenerSolicitud(id, _empresa.IdEmpresa);
            var operador = OperadorActivo;
            bool aprobada = _oDispositivoN.AprobarSolicitud(id, _empresa.IdEmpresa, operador.Id, descripcion ?? "");
            if (aprobada && solicitud != null)
                RegistrarEventoSolicitud(solicitud, "Dispositivo autorizado por administrador (" + (operador.User ?? "") + "): " + solicitud.Nombre);

            TempData["AlertType"] = aprobada ? "success" : "warning";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = aprobada
                ? "Dispositivo autorizado. El usuario ya puede ingresar desde ahí."
                : "No se pudo aprobar: la solicitud ya fue resuelta o el dispositivo está bloqueado (desbloquealo primero desde el listado).";
            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RechazarSolicitud(int id)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para rechazar solicitudes.";
                return RedirectToAction("Index");
            }

            var solicitud = _oDispositivoN.ObtenerSolicitud(id, _empresa.IdEmpresa);
            var operador = OperadorActivo;
            bool rechazada = _oDispositivoN.RechazarSolicitud(id, _empresa.IdEmpresa, operador.Id);
            if (rechazada && solicitud != null)
                RegistrarEventoSolicitud(solicitud, "Solicitud de dispositivo rechazada por administrador (" + (operador.User ?? "") + "): " + solicitud.Nombre);

            TempData["AlertType"] = rechazada ? "success" : "warning";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = rechazada ? "Solicitud rechazada." : "La solicitud ya fue resuelta.";
            return RedirectToAction("Index");
        }

        // Auditoria de accesos (loginubicacionlog), a nombre del usuario que hizo la solicitud: asi el
        // listado de "Auditoria de accesos" muestra quien pidio y quien resolvio. Nunca debe impedir la
        // accion del admin: si falla, solo se deja en el log.
        private void RegistrarEventoSolicitud(Entidades.DispositivoSolicitud solicitud, string motivo)
        {
            try
            {
                WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa).RegistrarLoginUbicacion(new Entidades.LoginUbicacionLog
                {
                    IdUsuario = solicitud.IdUsuario,
                    FechaHora = DateTime.Now,
                    Permitido = true,
                    Motivo = motivo.Length > 300 ? motivo.Substring(0, 300) : motivo,
                    Ip = WebCore.Helpers.ClientIp.Obtener(HttpContext)
                });
            }
            catch (Exception ex)
            {
                HttpContext.RequestServices.GetRequiredService<ILogger<DispositivosSegurosController>>()
                    .LogWarning(ex, "No se pudo registrar el evento de auditoria de la solicitud {IdSolicitud}.", solicitud.Id);
            }
        }

        // Fichaje de jornada (2026-09-29, ver docs/DECISIONS.md): independiente de CambiarBloqueo.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CambiarHabilitadoFichaje(int id, bool habilitar)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para habilitar dispositivos para fichaje.";
                return RedirectToAction("Index");
            }

            _oDispositivoN.SetHabilitadoFichaje(id, _empresa.IdEmpresa, habilitar);

            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = habilitar
                ? "El dispositivo quedó habilitado para fichar entrada/salida."
                : "El dispositivo ya no está habilitado para fichar.";
            return RedirectToAction("Index");
        }

        // Bloqueo por inactividad (2026-10-15, ver docs/DECISIONS.md): "No bloquear sesion" para la PC
        // propia de un admin. Rige desde el proximo login desde ese dispositivo (viaja como claim).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CambiarNoBloquearSesion(int id, bool noBloquear)
        {
            if (!PuedeAdministrar(OperadorActivo))
            {
                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Sin permiso";
                TempData["AlertMsg"] = "No tiene permisos para cambiar el bloqueo de sesión de dispositivos.";
                return RedirectToAction("Index");
            }

            _oDispositivoN.SetNoBloquearSesion(id, _empresa.IdEmpresa, noBloquear);

            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Dispositivos seguros";
            TempData["AlertMsg"] = noBloquear
                ? "La sesión ya no se bloqueará por inactividad en este dispositivo (rige desde el próximo inicio de sesión)."
                : "La sesión volverá a bloquearse por inactividad en este dispositivo (rige desde el próximo inicio de sesión).";
            return RedirectToAction("Index");
        }

        // ===== Login del administrador (operador) para usuarios no admin =====
        // Mismo patron que ComprasController/VentasController.AutorizarModulo (pantalla dedicada + modal de
        // seleccion de usuario con clave + limite de intentos por sesion), con una regla extra: el operador
        // DEBE ser administrador de esta empresa.
        [HttpGet]
        public IActionResult AutorizarModulo(string? returnUrl)
        {
            // Ya hay admin (de sesion u operador): no hay nada que autorizar.
            string destino = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action("Index", "DispositivosSeguros")!;
            if (PuedeAdministrar(OperadorActivo)) return LocalRedirect(destino);

            ViewBag.UsuariosAdminEmpresa = ObtenerAdministradoresParaCombo();
            ViewBag.ReturnUrlModulo = destino;
            ViewBag.Title = "Autorizar administrador";
            ViewBag.Seccion = "Dispositivos seguros";
            return View("~/Views/DispositivosSeguros/AutorizarModulo.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperador(int idUsuario, string? clave)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            // Mensaje unico para usuario inexistente, clave mala o usuario que no es admin: no dar pistas.
            const string mensajeGenerico = "Usuario o contraseña incorrectos.";
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave))
                return Json(PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            var usuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa);
            var candidato = usuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
                return Json(PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            var validado = usuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (validado == null || !validado.Activo || !PuedeAdministrar(validado))
                return Json(PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            PosOperadorStepUpRateLimiter.Reset(sessionId);
            PermisosHelper.RegistrarOperadorModulo(HttpContext.Session, ModuloOperador, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        // ASP.NET Core Session no manda el Set-Cookie hasta el primer write: sin esto el rate-limit por
        // sesion nunca acumula (ver el mismo helper en VentasController/ComprasController).
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }

        // Solo administradores activos de la empresa (columna "admin"): son los unicos que pueden autorizar.
        // OJO: el parametro soloAdmin de obtenerUsuarios NO sirve aca, trae unicamente la cuenta global
        // "admin". Si la consulta no trae las columnas esperadas, el combo queda vacio y no se puede entrar
        // (falla cerrado).
        private List<object> ObtenerAdministradoresParaCombo()
        {
            var dt = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa).obtenerUsuarios(true);
            if (dt == null || !dt.Columns.Contains("id") || !dt.Columns.Contains("nombre") || !dt.Columns.Contains("admin"))
                return new List<object>();

            return dt.AsEnumerable()
                .Where(row => row["id"] != DBNull.Value && row["nombre"] != DBNull.Value
                    && row["admin"] != DBNull.Value && Convert.ToBoolean(row["admin"]))
                .Select(row => new { id = Convert.ToInt32(row["id"]), nombre = Convert.ToString(row["nombre"]) ?? "" })
                .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }

        private bool PuedeAdministrar(Entidades.Usuario usuario)
        {
            return usuario != null && usuario.IdEmpresa == _empresa.IdEmpresa && usuario.Admin;
        }

        // ---------------------------------------------------------------------------------
        // Menu de usuario "Autorizar esta PC" (modal _ModalMiDispositivo, 2026-12-16, ver docs/DECISIONS.md "Identidad
        // propia de la PC en el agente de impresion"). Para CUALQUIER usuario logueado (no exige admin): solo consulta el
        // estado de la PC desde la que se esta usando el sistema y deja una solicitud pendiente para los administradores.
        // La PC se identifica por la firma del agente de impresion 2.2.0+ (Helpers/IdentidadPc.cs), nunca por un codigo
        // que mande el navegador. Flujo: DesafioEsteEquipo -> el agente firma -> EstadoEsteEquipo; para pedir la
        // autorizacion se repite el desafio y la firma (cada desafio sirve una sola vez) -> SolicitarEsteEquipo.
        // ---------------------------------------------------------------------------------

        // Desafio para que el agente lo firme. Atado a la cookie de este navegador y valido 30 minutos.
        [HttpGet]
        public IActionResult DesafioEsteEquipo()
        {
            string serieNavegador = Negocio.DispositivoSeguro.SerieDeToken(DispositivoNavegador.AsegurarToken(HttpContext));
            return Json(new { ok = true, desafio = IdentidadPc.CrearDesafio(ProveedorProteccion(), serieNavegador) });
        }

        // Estado de la PC firmada: autorizado / bloqueado / pendiente / sin_autorizar, o error si la firma no vale.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EstadoEsteEquipo(string? clave, string? firma, string? desafio, string? origen)
        {
            string? seriePc = VerificarFirmaEsteEquipo(clave, firma, desafio, origen);
            if (seriePc == null)
                return Json(new { ok = false, error = MensajeFirmaInvalida });

            try
            {
                return Json(EstadoDe(seriePc));
            }
            catch (Exception ex)
            {
                Logger().LogError(ex, "No se pudo consultar el estado de la PC para el menu Autorizar esta PC.");
                return Json(new { ok = false, error = "No pudimos consultar el estado de esta PC. Probá de nuevo en unos minutos." });
            }
        }

        // Deja la solicitud pendiente para los administradores (bandeja de /DispositivosSeguros + mail si hay SMTP).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SolicitarEsteEquipo(string? clave, string? firma, string? desafio, string? origen, string? nombre, string? mensaje)
        {
            string? seriePc = VerificarFirmaEsteEquipo(clave, firma, desafio, origen);
            if (seriePc == null)
                return Json(new { ok = false, error = MensajeFirmaInvalida });

            var usuario = _usuarioActual;
            try
            {
                // Si ya esta autorizada, bloqueada o pedida, no se crea otra solicitud: se devuelve ese estado.
                var estado = EstadoDe(seriePc);
                if (estado.estado != EstadoSinAutorizar)
                    return Json(estado);

                int pendientesDelUsuario = _oDispositivoN.ListarSolicitudesPendientes(_empresa.IdEmpresa).Count(s => s.IdUsuario == usuario.Id);
                if (pendientesDelUsuario >= Negocio.DispositivoSeguro.MaxSolicitudesPendientesPorUsuario)
                    return Json(new { ok = false, error = "Ya tenés varias solicitudes pendientes. Esperá a que un administrador las resuelva." });

                var solicitud = new Entidades.DispositivoSolicitud
                {
                    IdEmpresa = _empresa.IdEmpresa,
                    IdUsuario = usuario.Id,
                    Serie = seriePc,
                    Nombre = nombre ?? "",
                    Mensaje = mensaje ?? "",
                    Ip = ClientIp.Obtener(HttpContext)
                };
                solicitud.Id = _oDispositivoN.CrearSolicitud(solicitud);

                RegistrarEventoSolicitud(solicitud, "Autorización de PC solicitada desde el menú (Autorizar esta PC): " + solicitud.Nombre);
                AvisoSolicitudDispositivo.Enviar(WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa), usuario, solicitud.Nombre,
                    Url.Action("Index", "DispositivosSeguros", null, Request.Scheme) ?? "", Logger());

                return Json(EstadoDe(seriePc));
            }
            catch (ArgumentException ex)
            {
                // Dato invalido tipeado por el usuario (nombre vacio o demasiado largo): se le muestra.
                return Json(new { ok = false, error = ex.Message });
            }
            catch (Exception ex)
            {
                Logger().LogError(ex, "No se pudo registrar la solicitud de autorizacion de PC del usuario {IdUsuario}.", usuario.Id);
                return Json(new { ok = false, error = "No pudimos enviar la solicitud. Intentá de nuevo en unos minutos o avisale a tu administrador." });
            }
        }

        private const string EstadoSinAutorizar = "sin_autorizar";
        private const string MensajeFirmaInvalida = "No pudimos confirmar la identidad de esta PC. Cerrá este aviso y probá de nuevo.";

        // Estado para el modal. codigo: primeros caracteres de la clave, para que el admin la reconozca en su pantalla.
        private EstadoEquipoRespuesta EstadoDe(string seriePc)
        {
            string codigo = IdentidadPc.CodigoCorto(seriePc);
            var dispositivo = _oDispositivoN.ObtenerPorSerie(seriePc, _empresa.IdEmpresa);
            if (dispositivo != null)
                return new EstadoEquipoRespuesta(dispositivo.Bloqueado ? "bloqueado" : "autorizado", dispositivo.Descripcion ?? "", codigo);

            var pendiente = _oDispositivoN.ListarSolicitudesPendientes(_empresa.IdEmpresa).FirstOrDefault(s => s.Serie == seriePc);
            if (pendiente != null)
                return new EstadoEquipoRespuesta("pendiente", pendiente.Nombre ?? "", codigo);

            return new EstadoEquipoRespuesta(EstadoSinAutorizar, "", codigo);
        }

        // Respuesta JSON del modal (propiedades en minuscula: las lee el JS tal cual).
        private sealed record EstadoEquipoRespuesta(string estado, string nombre, string codigo)
        {
            public bool ok => true;
        }

        private string? VerificarFirmaEsteEquipo(string? clave, string? firma, string? desafio, string? origen)
        {
            var datos = new FirmaPc { Clave = clave ?? "", Firma = firma ?? "", Desafio = desafio ?? "", Origen = origen ?? "" };
            string serieNavegador = Negocio.DispositivoSeguro.SerieDeToken(DispositivoNavegador.AsegurarToken(HttpContext));
            var origenes = IdentidadPc.OrigenesDelPedido(HttpContext);
            string? serie = IdentidadPc.Verificar(ProveedorProteccion(), datos, serieNavegador, origenes);
            if (serie == null && !datos.Vacia)
            {
                // Sin datos secretos: el origen y la lista permitida sirven para diagnosticar un proxy que cambia el Host.
                Logger().LogWarning("Firma de PC rechazada en Autorizar esta PC (origen informado {Origen}; permitidos {Permitidos}).",
                    datos.Origen, string.Join(",", origenes));
            }
            return serie;
        }

        private Microsoft.AspNetCore.DataProtection.IDataProtectionProvider ProveedorProteccion() =>
            HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();

        private ILogger<DispositivosSegurosController> Logger() =>
            HttpContext.RequestServices.GetRequiredService<ILogger<DispositivosSegurosController>>();
    }
}
