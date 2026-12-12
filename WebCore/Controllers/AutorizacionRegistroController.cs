using System;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Utilidades;

namespace WebCore.Controllers
{
    // Los dos pasos del modal de "no tiene permiso" de Elaborados, Stock, Movimientos y Compras (2026-12-12, ver
    // docs/DECISIONS.md "Autorizacion de otro usuario al guardar"): la clave de la persona elegida en la cuenta de
    // produccion, y la de otro usuario que autoriza. Que se esta autorizando sale SIEMPRE del pedido que dejo en Session
    // el guardado rechazado (PermisoRegistroHelper), nunca de lo que mande el navegador.
    public class AutorizacionRegistroController : Controller
    {
        private const string MensajeCredenciales = "Usuario o contraseña incorrectos.";
        private const string MensajeVencio = "La solicitud venció. Cerrá este cuadro y volvé a guardar.";

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;
        private readonly Negocio.Usuario _oUsuarioN;
        private readonly ILogger<AutorizacionRegistroController> _log;

        public AutorizacionRegistroController(WebCore.Services.IUsuarioSesionService sesion, ILogger<AutorizacionRegistroController> log)
        {
            _sesion = sesion;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _log = log;
        }

        // Paso 1 (solo cuenta de produccion): la persona elegida pone SU clave.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult ClaveOperador(int idUsuario, string clave, string modulo, string accion, int idRegistro = 0)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Bloqueado(retryAfter);

            var pedido = LeerPedidoDeLaSesion(modulo, accion, idRegistro);
            if (pedido == null || !pedido.SesionEsProduccion || pedido.IdOperador != idUsuario)
                return Json(new { ok = false, msg = MensajeVencio });

            var validado = ValidarClave(idUsuario, clave);
            if (validado == null)
                return Fallo(sessionId, MensajeCredenciales);

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            WebCore.Helpers.ElevacionRegistroHelper.Registrar(HttpContext.Session, pedido.Modulo, validado);

            // Se avisa si con SU permiso alcanza; si no, el navegador abre el paso 2 con estos datos.
            bool alcanza = _oUsuarioN.tienePermiso(validado, pedido.Permiso, pedido.Fecha, pedido.IdCreador ?? validado.Id);
            return Json(new
            {
                ok = true,
                nombre = validado.Nombre,
                alcanza,
                aviso = alcanza ? "" : WebCore.Helpers.PermisoRegistroHelper.AvisoAutorizante(pedido),
                usuarios = alcanza ? null : WebCore.Helpers.PermisoRegistroHelper.UsuariosParaAutorizar(_oUsuarioN, pedido)
            });
        }

        // Paso 2: otro usuario con permiso (o administrador) autoriza esta accion sobre este registro.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Autorizar(int idUsuario, string clave, string modulo, string accion, int idRegistro = 0)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Bloqueado(retryAfter);

            var pedido = LeerPedidoDeLaSesion(modulo, accion, idRegistro);
            if (pedido == null)
                return Json(new { ok = false, msg = MensajeVencio });

            // Con la cuenta de produccion, primero se tiene que haber identificado quien esta cargando.
            if (!pedido.OperadorConClave
                && WebCore.Helpers.ElevacionRegistroHelper.Obtener(HttpContext.Session, pedido.Modulo, pedido.IdOperador) == null)
                return Json(new { ok = false, msg = MensajeVencio });

            var autorizante = ValidarClave(idUsuario, clave);
            if (autorizante == null)
                return Fallo(sessionId, MensajeCredenciales);

            // Clave correcta: ya probo ser esa persona, se le dice por que no sirve. Igual cuenta como intento.
            string nombre = string.IsNullOrWhiteSpace(autorizante.Nombre) ? "Ese usuario" : autorizante.Nombre;
            if (autorizante.Id == pedido.IdOperador)
                return Fallo(sessionId, "Tiene que autorizar otro usuario, no el que está cargando.");

            if (!WebCore.Helpers.PermisoRegistroHelper.PuedeAutorizar(_oUsuarioN, autorizante, pedido))
                return Fallo(sessionId, MensajeSinPermiso(autorizante, nombre, pedido));

            try
            {
                var repo = WebCore.Infrastructure.NegocioFactory.CrearAutorizacionRegistroRepository(_empresa);
                int idAuditoria = repo.Registrar(pedido.Modulo, pedido.Accion, pedido.IdRegistro, pedido.Fecha, pedido.Permiso,
                    pedido.IdOperador, autorizante.Id, pedido.IdSesion);
                WebCore.Helpers.PermisoRegistroHelper.RegistrarAutorizacion(HttpContext.Session, pedido, autorizante.Id, idAuditoria);
            }
            catch (Exception ex)
            {
                // Falla cerrado: sin constancia en la auditoria no se autoriza.
                _log.LogError(ex, "No se pudo registrar la autorizacion de {Autorizante} para {Operador} en {Modulo}",
                    autorizante.Id, pedido.IdOperador, pedido.Modulo);
                return Json(new { ok = false, msg = "No se pudo registrar la autorización. Avisá al administrador." });
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            return Json(new { ok = true, nombre });
        }

        // Al salir de la pantalla sin guardar. Va con sendBeacon (sin antiforgery): solo quita, nunca habilita.
        [HttpPost]
        public IActionResult Revocar(string modulo, int idRegistro = 0)
        {
            WebCore.Helpers.PermisoRegistroHelper.Revocar(HttpContext.Session, modulo, idRegistro);
            return Ok();
        }

        // El pedido tiene que ser de ESTA sesion de usuario (si se cambio de login, no vale).
        private WebCore.Helpers.PedidoPermisoRegistro LeerPedidoDeLaSesion(string modulo, string accion, int idRegistro)
        {
            if (!Negocio.AutorizacionesRegistro.EsModuloValido(modulo) || !Negocio.AutorizacionesRegistro.EsAccionValida(accion))
                return null;

            var pedido = WebCore.Helpers.PermisoRegistroHelper.LeerPedido(HttpContext.Session, modulo, accion, idRegistro);
            var usuario = _sesion.UsuarioActual;
            return pedido != null && usuario != null && pedido.IdSesion == usuario.Id ? pedido : null;
        }

        // El usuario elegido en el selector, validado con su clave. Null si algo no coincide.
        private Entidades.Usuario ValidarClave(int idUsuario, string clave)
        {
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave)) return null;

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo || candidato.IdEmpresa != _sesion.UsuarioActual.IdEmpresa) return null;

            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            return validado != null && validado.Activo && validado.Id == candidato.Id ? validado : null;
        }

        // Por que no puede autorizar: la fecha minima de su permiso cuando es eso lo que lo frena.
        private static string MensajeSinPermiso(Entidades.Usuario autorizante, string nombre, WebCore.Helpers.PedidoPermisoRegistro pedido)
        {
            var minima = WebCore.Helpers.PermisosHelper.ObtenerFechaMinimaPermitida(autorizante, pedido.Permiso, 0);
            return minima.HasValue && minima.Value.Date > pedido.Fecha.Date
                ? WebCore.Helpers.ElevacionRegistroHelper.MensajeSinPermisoFecha(autorizante, pedido.Permiso, false)
                : nombre + " tampoco tiene permiso para esta acción. Elegí a un usuario que lo tenga.";
        }

        private JsonResult Fallo(string sessionId, string mensaje) =>
            Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensaje));

        private JsonResult Bloqueado(TimeSpan retryAfter) =>
            Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

        // Session no manda el Set-Cookie hasta el primer write: sin esto el limite por sesion nunca acumula.
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }
    }
}
