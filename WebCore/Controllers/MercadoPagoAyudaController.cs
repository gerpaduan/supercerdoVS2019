// Ayuda y soporte de Cobros con tarjeta (Mercado Pago Point por titular, etapa 5, 2026-12-18):
//   Preguntas  -> preguntas frecuentes (textos de Recursos/Ayuda/mercadopago.es.json). Las puede abrir cualquier usuario
//                 logueado: es solo texto y le sirve al cajero tanto como al admin.
//   Contactar / Enviar -> mail a la casilla de soporte (appSettings "MercadoPago:SoporteEmail") con el mensaje del admin y un
//                 diagnostico de lista blanca (Services/MercadoPago/MpSoporte.cs: nunca tokens ni claves). Solo admin de la
//                 empresa, con antiforgery y limite de pedidos por empresa. Al admin le queda un numero de caso.
// El desplegable "¿Necesitás ayuda?" de cada pantalla es el parcial Views/Shared/_MpAyuda.cshtml. Detalle en
// docs/03-modulos/mercadopago-point.md (seccion "Ayuda y soporte").
using Microsoft.AspNetCore.Mvc;
using WebCore.Models;
using WebCore.Services;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    public class MercadoPagoAyudaController : Controller
    {
        private const string TempCaso = "MercadoPagoCaso";

        private readonly IUsuarioSesionService _sesion;
        private readonly IMpAyudaTextos _textos;
        private readonly IMpSoporteMail _mail;
        private readonly MpSoporteLimite _limite;
        private readonly ILogger<MercadoPagoAyudaController> _log;

        public MercadoPagoAyudaController(IUsuarioSesionService sesion, IMpAyudaTextos textos, IMpSoporteMail mail,
                                          MpSoporteLimite limite, ILogger<MercadoPagoAyudaController> log)
        {
            _sesion = sesion;
            _textos = textos;
            _mail = mail;
            _limite = limite;
            _log = log;
        }

        private bool EsAdmin => _sesion.UsuarioActual != null && _sesion.UsuarioActual.Admin;

        // Preguntas frecuentes. "desde" = contexto de la pantalla de la que se vino: sus preguntas van primero y abiertas.
        [HttpGet]
        public IActionResult Preguntas(string? desde)
        {
            string pantalla = MpSoporte.PantallaValida(desde, _textos.Claves);
            var destacadas = _textos.PreguntasDe(pantalla).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            var vm = new MercadoPagoPreguntasVm
            {
                Desde = pantalla,
                Destacadas = destacadas,
                // Primero las del contexto, despues el resto en el orden del archivo.
                Preguntas = _textos.Preguntas.OrderBy(p => destacadas.Contains(p.Id) ? 0 : 1).ToList(),
                PuedeContactar = EsAdmin
            };
            ViewBag.Title = "Preguntas frecuentes de Cobros con tarjeta";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        [HttpGet]
        public IActionResult Contactar(string? desde, int? idTitular)
        {
            if (!EsAdmin) return AccesoDenegado();
            return View(ArmarVm(desde, idTitular, "", null));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Enviar(string? desde, int? idTitular, string? mensaje)
        {
            if (!EsAdmin) return AccesoDenegado();

            var (texto, error) = MpSoporte.ValidarMensaje(mensaje);
            string destino = Helpers.MercadoPagoSettings.SoporteEmail;
            if (string.IsNullOrEmpty(destino) || !_mail.Disponible)
                error = "El envío de mails a soporte no está configurado en este servidor.";
            if (error != null)
                return View("Contactar", ArmarVm(desde, idTitular, texto, error));

            var usuario = _sesion.UsuarioActual;
            int idEmpresa = _sesion.Empresa.IdEmpresa;
            // Limite por empresa: se corta ANTES de armar y mandar el mail.
            if (!_limite.TryRegistrar(idEmpresa, DateTime.UtcNow))
                return View("Contactar", ArmarVm(desde, idTitular, texto,
                    "Ya mandaste varios pedidos en poco tiempo. Esperá unos minutos y volvé a intentar."));

            var vm = ArmarVm(desde, idTitular, texto, null, out var diagnostico);
            string caso = MpSoporte.NuevoCaso(DateTime.Now);
            string nombre = usuario?.Nombre ?? "";
            string? email = usuario?.Email;
            var (asunto, cuerpo) = MpSoporte.ArmarMail(caso, diagnostico, texto, nombre, email);
            try
            {
                _mail.Enviar(destino, asunto, cuerpo, email, nombre);
            }
            catch (Exception ex)
            {
                // El texto del admin no se loguea (puede traer datos del negocio): solo empresa y caso.
                _log.LogError(ex, "Mercado Pago: no se pudo mandar el pedido de soporte {Caso} (empresa {IdEmpresa}).", caso, idEmpresa);
                vm.Error = "No pudimos mandar el mail. Tu mensaje no se perdió: copialo y volvé a intentar en unos minutos.";
                return View("Contactar", vm);
            }

            _log.LogInformation("Mercado Pago: pedido de soporte {Caso} enviado (empresa {IdEmpresa}, usuario {IdUsuario}, pantalla {Pantalla}).",
                caso, idEmpresa, usuario?.Id, vm.Desde);
            TempData[TempCaso] = caso;
            return RedirectToAction(nameof(Contactar), new { desde = vm.Desde, idTitular = vm.IdTitular });
        }

        // ------------------------------------------------------------------ auxiliares

        private MercadoPagoContactoVm ArmarVm(string? desde, int? idTitular, string mensaje, string? error)
            => ArmarVm(desde, idTitular, mensaje, error, out _);

        // diagnostico: el mismo objeto del que sale la lista que ve el admin, para mandar exactamente eso y no otra cosa.
        private MercadoPagoContactoVm ArmarVm(string? desde, int? idTitular, string mensaje, string? error, out MpSoporteDiagnostico diagnostico)
        {
            string pantalla = MpSoporte.PantallaValida(desde, _textos.Claves);
            var titular = TitularDeLaEmpresa(idTitular);
            diagnostico = DiagnosticoDe(pantalla, titular?.IdTitular);
            if (TempData[TempCaso] is string caso)
                ViewBag.Caso = caso;
            return new MercadoPagoContactoVm
            {
                Desde = pantalla,
                IdTitular = titular?.IdTitular,
                NombreTitular = titular?.RazonSocial ?? "",
                Mensaje = mensaje,
                Error = error,
                Disponible = !string.IsNullOrEmpty(Helpers.MercadoPagoSettings.SoporteEmail) && _mail.Disponible,
                Diagnostico = diagnostico.Lineas()
            };
        }

        // Titular pedido, solo si es de esta empresa (el id viene del navegador: no se confia en el).
        private Entidades.TitularFiscal? TitularDeLaEmpresa(int? idTitular)
        {
            if (!idTitular.HasValue) return null;
            var t = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa)?.Obtener(idTitular.Value);
            return t == null || t.IdEmpresa != _sesion.Empresa.IdEmpresa ? null : t;
        }

        // Arma el diagnostico (lista blanca) con lo que hay hoy. Si la base falla, se manda igual lo basico: pedir ayuda
        // nunca tiene que quedar trabado por el mismo problema que se quiere reportar.
        private MpSoporteDiagnostico DiagnosticoDe(string pantalla, int? idTitular)
        {
            var empresa = _sesion.Empresa;
            string version = "compilación " + System.IO.File.GetLastWriteTimeUtc(typeof(MercadoPagoAyudaController).Assembly.Location)
                .ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            int? idUsuario = _sesion.UsuarioActual?.Id;
            try
            {
                var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(empresa);
                var points = Infrastructure.NegocioFactory.CrearMpPointRepository(empresa);
                var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(empresa);
                var config = Infrastructure.NegocioFactory.CrearMpPosConfigRepository(empresa);

                var cuenta = cuentas != null && idTitular.HasValue ? cuentas.Obtener(idTitular.Value) : null;
                var propios = (points?.Listar() ?? new List<Entidades.MpPoint>())
                    .Where(p => !idTitular.HasValue || p.IdTitular == idTitular.Value).ToList();
                var idsPropios = propios.Select(p => p.Id).ToHashSet();
                var ahora = DateTime.UtcNow;
                var recientes = cobros?.Listar(ahora.AddDays(-7), ahora.AddMinutes(1), null, "") ?? new List<Entidades.MpCobro>();
                int pcs = config?.ListarDispositivos().Count(d => d.IdPointPredeterminado.HasValue && idsPropios.Contains(d.IdPointPredeterminado.Value)) ?? 0;

                return MpSoporte.ArmarDiagnostico(version, empresa.IdEmpresa, idUsuario, pantalla, idTitular, cuenta, propios, recientes, pcs,
                    Helpers.MercadoPagoSettings.OAuthConfigurado, Helpers.MercadoPagoSettings.Faltantes());
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Mercado Pago: no se pudo armar el diagnostico de soporte (empresa {IdEmpresa}); se manda el basico.", empresa.IdEmpresa);
                return MpSoporte.ArmarDiagnostico(version, empresa.IdEmpresa, idUsuario, pantalla, idTitular, null,
                    Array.Empty<Entidades.MpPoint>(), Array.Empty<Entidades.MpCobro>(), 0,
                    Helpers.MercadoPagoSettings.OAuthConfigurado, Helpers.MercadoPagoSettings.Faltantes());
            }
        }

        private IActionResult AccesoDenegado()
        {
            ViewBag.Seccion = "Cobros con tarjeta";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }
    }
}
