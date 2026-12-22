// Identificacion de un usuario en la cuenta compartida de produccion para las pantallas que antes daban "Acceso denegado":
// Cuentas Corrientes, Pagos, Cheques, Reportes, Expendios generados y Formulas (docs/DECISIONS.md, 2026-12-22).
// El operador queda en Session como "OperadorModulo_<modulo>" y caduca al salir del modulo (PermisosHelper). Aca solo se
// valida usuario y clave: lo que puede ver lo decide cada pantalla con los permisos de esa persona.
using System.Data;
using Microsoft.AspNetCore.Mvc;

namespace WebCore.Controllers
{
    public class OperadorModuloController : Controller
    {
        // Modulo (= nombre del controller que lo usa) -> titulo que ve el usuario.
        private static readonly Dictionary<string, string> Modulos = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Finanzas"] = "Finanzas",
            ["Reportes"] = "Reportes",
            ["PuntosExpendio"] = "Puntos de expendio",
            ["Elaborados"] = "Fórmulas"
        };

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly Negocio.Usuario _oUsuarioN;

        public OperadorModuloController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(sesion.Empresa);
        }

        [HttpGet]
        public IActionResult Autorizar(string modulo, string returnUrl)
        {
            // Solo rutas locales: el destino viene de la URL y no puede mandar a otro sitio.
            string destino = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Action("Index", "Home")!;
            if (!_sesion.UsuarioActual.EsUsuarioProduccion || !Modulos.TryGetValue(modulo ?? "", out var titulo))
                return LocalRedirect(destino);

            ViewBag.Modulo = modulo;
            ViewBag.ModuloTitulo = titulo;
            ViewBag.ReturnUrlModulo = destino;
            ViewBag.UsuariosActivosEmpresa = UsuariosActivos();
            ViewBag.Title = "Autorizar operador";
            ViewBag.Seccion = titulo;
            return View("~/Views/OperadorModulo/Autorizar.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult Validar(string modulo, int idUsuario, string clave)
        {
            // Sin este write la cookie de sesion no viaja y el limite de intentos nunca acumula.
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            string sessionId = HttpContext.Session.Id;

            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            JsonResult Fallo() => Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId)
                .ComoRespuestaJson("Usuario o contraseña incorrectos."));

            if (!Modulos.ContainsKey(modulo ?? "") || idUsuario <= 0 || string.IsNullOrWhiteSpace(clave)) return Fallo();

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo) return Fallo();
            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (validado == null || !validado.Activo) return Fallo();

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            WebCore.Helpers.PermisosHelper.RegistrarOperadorModulo(HttpContext.Session, modulo, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        private List<object> UsuariosActivos()
        {
            var dt = _oUsuarioN.obtenerUsuarios(true);
            if (dt == null || !dt.Columns.Contains("id") || !dt.Columns.Contains("nombre")) return new List<object>();

            return dt.AsEnumerable()
                .Select(row => new
                {
                    id = row["id"] == DBNull.Value ? 0 : Convert.ToInt32(row["id"]),
                    nombre = row["nombre"] == DBNull.Value ? "" : Convert.ToString(row["nombre"])
                })
                .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }
    }
}
