// Pagina publica del link de comprobante (2026-12-27): el cliente la abre desde WhatsApp, sin usuario. Solo conoce el codigo del link
// y lee la copia guardada en comprobantelink: no toca ventas, clientes ni facturas. Un codigo inexistente, vencido o anulado
// responde siempre lo mismo. Ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga".
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using WebCore.Infrastructure;

namespace WebCore.Controllers
{
    [AllowAnonymous]
    public class ComprobantePublicoController : Controller
    {
        // Corta a proposito: viaja en el mensaje. La usa VentasController para armar el link.
        public const string Ruta = "/f/";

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
            if (link == null) return NoDisponible();

            ViewBag.Codigo = codigo;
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

        private IActionResult NoDisponible()
        {
            Response.StatusCode = 404;
            return View("~/Views/ComprobantePublico/Ver.cshtml", null);
        }
    }
}
