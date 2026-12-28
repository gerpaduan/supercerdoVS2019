// Avisos que manda el navegador del visitante (visita.js), sin usuario: entro a la pagina de presentacion o toco el boton de WhatsApp.
// Los manda el navegador y no se cuentan al servir la pagina para no sumar robots ni vistas previas. Siempre responde 204: la
// medicion nunca le muestra un error al visitante. Ver docs/DECISIONS.md "Visitas y publicidad".
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    [AllowAnonymous]
    public class VisitaPublicaController : Controller
    {
        private readonly ILogger<VisitaPublicaController> _log;

        public VisitaPublicaController(ILogger<VisitaPublicaController> log)
        {
            _log = log;
        }

        // o: marca del link (?o=instagram). r: sitio anterior segun el navegador.
        [HttpPost("/visita/entro")]
        [RequestSizeLimit(8192)]
        public IActionResult Entro([FromForm] string? o, [FromForm] string? r) => Anotar(repositorio =>
        {
            string? ip = Negocio.VisitaWeb.NormalizarIp(ClientIp.Obtener(HttpContext));
            if (ip == null) return;
            string origen = Negocio.VisitaWeb.Origen(o, r, Request.Host.Host);
            repositorio.Registrar(origen, origen == Negocio.VisitaWeb.Factura ? VisitasPublicas.LeerComprobante(HttpContext) : null,
                ip, VisitasPublicas.AsegurarDispositivo(HttpContext), VisitasPublicas.UsaElSistema(HttpContext));
        });

        [HttpPost("/visita/escribio")]
        [RequestSizeLimit(8192)]
        public IActionResult Escribio() => Anotar(repositorio =>
        {
            string? dispositivo = VisitasPublicas.LeerDispositivo(HttpContext);
            if (dispositivo != null) repositorio.Escribio(dispositivo);
        });

        private IActionResult Anotar(Action<Contratos.IVisitaWebRepository> anotar)
        {
            // Solo avisos de nuestra propia pagina: otro sitio no puede sumar visitas desde los navegadores de su gente.
            string sitio = Request.Headers["Sec-Fetch-Site"].ToString();
            bool propio = sitio == "" || sitio == "same-origin";
            if (propio && !Negocio.VisitaWeb.EsRobot(Request.Headers.UserAgent.ToString()))
            {
                try
                {
                    var repositorio = VisitasPublicas.Repositorio();
                    if (repositorio != null) anotar(repositorio);
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "No se pudo anotar una visita a la pagina de presentacion.");
                }
            }
            return NoContent();
        }
    }
}
