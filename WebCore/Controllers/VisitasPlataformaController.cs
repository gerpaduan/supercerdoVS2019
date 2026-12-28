// Administracion del sistema > Visitas y publicidad: cuanta gente entra a la pagina de presentacion, por donde llego y que trajeron los
// comprobantes enviados por WhatsApp. SOLO super-admin (mismo gate que SystemAdministrationController): cruza todas las empresas.
// Detalle: docs/03-modulos/administracion-sistema.md "Visitas y publicidad".
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using QRCoder;
using WebCore.Helpers;
using WebCore.Services;

namespace WebCore.Controllers
{
    public class VisitasPlataformaVm
    {
        public DateTime Mes { get; set; }
        public List<DateTime> Meses { get; set; } = new List<DateTime>();
        public Entidades.VisitasResumen? Resumen { get; set; }   // null: aca no se mide
        public List<(string Nombre, string Url, bool Qr)> Links { get; set; } = new List<(string, string, bool)>();
    }

    public class VisitasPlataformaController : Controller
    {
        private const string MarcaQr = "qr";
        private const int PixelesPorModulo = 20;
        private readonly IUsuarioSesionService _sesion;

        public VisitasPlataformaController(IUsuarioSesionService sesion)
        {
            _sesion = sesion;
        }

        public override void OnActionExecuting(ActionExecutingContext filterContext)
        {
            if (!Infrastructure.NegocioFactory.CrearSystemAdministrationRepository().EsSuperAdmin(_sesion.UsuarioActual.Id))
            {
                ViewBag.Title = "Administracion del sistema";
                ViewBag.Seccion = "Administracion del sistema";
                filterContext.Result = View("~/Views/Shared/AccesoDenegado.cshtml");
                return;
            }
            base.OnActionExecuting(filterContext);
        }

        // mes: "yyyy-MM". Sin mes, o uno que no se entiende: el actual.
        [HttpGet]
        public IActionResult Index(string? mes = null)
        {
            var actual = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            if (!DateTime.TryParseExact(mes, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var elegido) || elegido > actual)
                elegido = actual;

            var resumen = VisitasPublicas.Repositorio()?.Resumen(elegido);
            var vm = new VisitasPlataformaVm { Mes = elegido, Resumen = resumen };

            // Desde el primer mes con visitas hasta hoy. El elegido va siempre, aunque sea anterior.
            var primero = resumen?.PrimeraVisita ?? actual;
            for (var m = actual; m >= new DateTime(primero.Year, primero.Month, 1); m = m.AddMonths(-1)) vm.Meses.Add(m);
            if (!vm.Meses.Contains(elegido)) vm.Meses.Add(elegido);

            foreach (var lugar in Negocio.VisitaWeb.Publicidad)
                vm.Links.Add((lugar.Value, UrlDe(lugar.Key), lugar.Key == MarcaQr));
            return View(vm);
        }

        // Imagen para imprimir, con el link que cuenta como "QR impreso".
        [HttpGet]
        public IActionResult Qr()
        {
            using var generador = new QRCodeGenerator();
            using var contenido = generador.CreateQrCode(UrlDe(MarcaQr), QRCodeGenerator.ECCLevel.Q);
            using var qr = new PngByteQRCode(contenido);
            return File(qr.GetGraphic(PixelesPorModulo), "image/png", "qr-carnisys.png");
        }

        private string UrlDe(string marca)
        {
            string raiz = ComprobanteLinkSettings.UrlPublica;
            if (raiz == "") raiz = Request.Scheme + "://" + Request.Host + Request.PathBase;
            return raiz + "/?o=" + marca;
        }
    }
}
