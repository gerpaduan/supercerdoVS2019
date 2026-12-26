// Pagina "Esta pagina no existe" (2026-12-25). Program.cs re-ejecuta aca cualquier navegacion (GET con Accept text/html)
// que termine en 404 sin cuerpo, para que una direccion inexistente muestre una pantalla de la marca con salida al inicio
// en vez de la pagina en blanco del navegador. Para otros codigos (401, 403, 400...) responde el mismo codigo vacio,
// igual que antes de existir esto. Detalle en docs/DECISIONS.md (2026-12-25).
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace WebCore.Controllers;

// AllowAnonymous: la pagina tiene que verse tambien sin sesion (el FallbackPolicy global de Program.cs exige login).
[AllowAnonymous]
public class ErrorController : Controller
{
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Estado(int codigo)
    {
        // Solo el 404 tiene pantalla propia; el resto conserva su comportamiento (codigo sin cuerpo).
        if (codigo != StatusCodes.Status404NotFound)
            return StatusCode(codigo);

        // La re-ejecucion conserva el 404 original; se fija igual para que abrir /Error/Estado?codigo=404 a mano tambien lo devuelva.
        Response.StatusCode = StatusCodes.Status404NotFound;

        // «Ir al inicio»: con sesion va al Inicio de la app; sin sesion, a la portada publica (raiz del sitio, respeta PathBase).
        var inicio = User.Identity?.IsAuthenticated == true
            ? Url.Action("Index", "Home")
            : Url.Content("~/");
        ViewBag.UrlInicio = inicio;
        return View("NoEncontrada");
    }
}
