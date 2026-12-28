// Pagina publica del link de comprobante (2026-12-27): el cliente la abre desde WhatsApp, sin usuario. Solo conoce el codigo del link
// y lee la copia guardada en comprobantelink: no toca ventas, clientes ni facturas. Un codigo inexistente, vencido o anulado
// responde siempre lo mismo. Ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga".
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WebCore.Helpers;
using WebCore.Infrastructure;

namespace WebCore.Controllers
{
    [AllowAnonymous]
    public class ComprobantePublicoController : Controller
    {
        // Corta a proposito: viaja en el mensaje. La usa VentasController para armar el link.
        public const string Ruta = "/f/";

        private readonly ILogger<ComprobantePublicoController> _log;

        public ComprobantePublicoController(ILogger<ComprobantePublicoController> log)
        {
            _log = log;
        }

        // El codigo es la llave: que no quede en buscadores ni en caches, ni viaje como origen al tocar el link a carnisys.com.
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
            Response.Headers["Cache-Control"] = "no-store";
            Response.Headers["Referrer-Policy"] = "no-referrer";
            base.OnActionExecuting(context);
        }

        // Abrir la pagina no cuenta como descarga: WhatsApp tambien la abre solo, para la vista previa.
        [HttpGet("/f/{codigo}")]
        public IActionResult Ver(string codigo)
        {
            var link = Negocio.ComprobanteLink.CodigoValido(codigo)
                ? NegocioFactory.CrearComprobanteLinkPublicoRepository()?.Ver(Negocio.ComprobanteLink.Hash(codigo))
                : null;
            ViewBag.Codigo = codigo;
            if (link == null) return NoDisponible();

            return View("~/Views/ComprobantePublico/Ver.cshtml", link);
        }

        [HttpGet("/f/{codigo}/pdf")]
        public IActionResult Descargar(string codigo)
        {
            var link = Negocio.ComprobanteLink.CodigoValido(codigo)
                ? NegocioFactory.CrearComprobanteLinkPublicoRepository()?.Descargar(Negocio.ComprobanteLink.Hash(codigo))
                : null;
            return link == null ? NoDisponible() : File(link.Pdf, "application/pdf", link.NombreArchivo);
        }

        // Lo avisa el navegador (visita.js): la vista previa de WhatsApp no llega aca. Siempre 204: el cliente no ve errores de la medicion.
        [HttpPost("/f/{codigo}/visto")]
        [RequestSizeLimit(8192)]
        public IActionResult Visto(string codigo)
        {
            if (!Negocio.ComprobanteLink.CodigoValido(codigo) || Negocio.VisitaWeb.EsRobot(Request.Headers.UserAgent.ToString())) return NoContent();
            try
            {
                VisitasPublicas.Repositorio()?.ComprobanteVisto(Negocio.ComprobanteLink.Hash(codigo));
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "No se pudo anotar que se abrio la pagina de un comprobante.");
            }
            return NoContent();
        }

        // La publicidad del pie: lleva a la pagina de presentacion y recuerda por que comprobante llego. El codigo no viaja en la direccion.
        [HttpGet("/f/{codigo}/carnisys")]
        public IActionResult Conocer(string codigo)
        {
            if (Negocio.ComprobanteLink.CodigoValido(codigo))
                VisitasPublicas.RecordarComprobante(HttpContext, Negocio.ComprobanteLink.Hash(codigo));
            return Redirect(Url.Content("~/") + "?o=" + Negocio.VisitaWeb.Factura);
        }

        private IActionResult NoDisponible()
        {
            Response.StatusCode = 404;
            return View("~/Views/ComprobantePublico/Ver.cshtml", null);
        }
    }
}
