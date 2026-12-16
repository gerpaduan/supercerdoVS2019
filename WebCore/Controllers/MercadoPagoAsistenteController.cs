// Configuracion > Cobros con tarjeta > Asistente paso a paso (Mercado Pago Point por titular, etapa 4, 2026-12-16): guia
// al admin, una pantalla por paso, desde elegir el titular hasta dejar los Points cobrando. No tiene acciones propias
// sobre Mercado Pago: sus botones usan las de MercadoPago (conectar), MercadoPagoPoints (cargar, activar, prueba de $1)
// y DispositivosSeguros (Point de cada PC), que vuelven al paso desde el que se tocaron. El paso en el que se retoma
// sale del estado real (reglas en Services/MercadoPago/MpAsistente.cs). Detalle en docs/03-modulos/mercadopago-point.md.
// Solo el administrador de la empresa. Solo Postgres.
using Microsoft.AspNetCore.Mvc;
using WebCore.Models;
using WebCore.Services;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    public class MercadoPagoAsistenteController : Controller
    {
        private const string TempError = "MercadoPagoError";

        private readonly IUsuarioSesionService _sesion;
        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly IMercadoPagoPointApi _api;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger<MercadoPagoAsistenteController> _log;

        public MercadoPagoAsistenteController(IUsuarioSesionService sesion, IMercadoPagoOAuthClient oauth, IMercadoPagoPointApi api,
                                              IMpAvisoAdmins aviso, ILogger<MercadoPagoAsistenteController> log)
        {
            _sesion = sesion;
            _oauth = oauth;
            _api = api;
            _aviso = aviso;
            _log = log;
        }

        private bool EsAdmin => _sesion.UsuarioActual != null && _sesion.UsuarioActual.Admin;
        private int IdEmpresa => _sesion.Empresa.IdEmpresa;

        // Paso 1: elegir el titular que va a cobrar con Point. Con idTitular va directo al paso que le falta.
        [HttpGet]
        public IActionResult Index(int? idTitular)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (idTitular.HasValue) return RedirectToAction(nameof(Paso), new { idTitular = idTitular.Value });

            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var titulares = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa);
            var vm = new MercadoPagoAsistenteTitularesVm { Soportado = cuentas != null && titulares != null };
            if (vm.Soportado)
            {
                var porTitular = cuentas!.Listar().ToDictionary(c => c.IdTitular);
                // Mismo criterio que Cobros con tarjeta: los titulares con la titularidad cancelada no facturan.
                foreach (var t in titulares!.Listar(IdEmpresa, false).Where(t => !t.Revocado)
                             .OrderByDescending(t => t.EsPredeterminado).ThenBy(t => t.RazonSocial))
                {
                    porTitular.TryGetValue(t.IdTitular, out var cuenta);
                    vm.Titulares.Add(new MercadoPagoTitularVm
                    {
                        IdTitular = t.IdTitular,
                        Nombre = t.RazonSocial ?? "",
                        Cuit = t.Cuit,
                        EsPrincipal = t.EsPredeterminado,
                        Habilitado = t.Habilitado,
                        Cuenta = cuenta
                    });
                }
            }
            ViewBag.Title = "Cobros con tarjeta paso a paso";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        // Pasos 2 a 8 de un titular. Sin paso: el que le falta (retomar). Con paso: ese, sin pasar de uno obligatorio sin
        // cumplir. buscar=true (paso Points) trae ademas los aparatos de su cuenta de Mercado Pago.
        [HttpGet]
        public async Task<IActionResult> Paso(int idTitular, int? paso, bool buscar, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            var titular = Titular(idTitular);
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(_sesion.Empresa);
            var config = Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_sesion.Empresa);
            if (titular == null || cuentas == null || points == null || config == null)
                return VolverAlInicio("El titular no existe, tiene la titularidad cancelada o el ambiente no es Postgres.");

            var vm = new MercadoPagoAsistenteVm
            {
                Configurado = Helpers.MercadoPagoSettings.OAuthConfigurado,
                Datos = MercadoPagoPointsController.ArmarVm(_sesion.Empresa, titular, cuentas, points),
                Pcs = config.ListarDispositivos(),
                PointsEmpresa = points.Listar().Where(p => p.Activo && p.Vinculado).ToList()
            };
            vm.Estado = Estado(vm);
            vm.Paso = paso.HasValue ? MpAsistente.PasoAMostrar(paso.Value, vm.Estado) : MpAsistente.PasoParaRetomar(vm.Estado);

            if (buscar && vm.Paso == MpPasoAsistente.Points && vm.Datos.CuentaUsable)
            {
                var servicio = MpPointsService.ParaEmpresa(_sesion.Empresa, _oauth, _api, _aviso, _log);
                if (servicio == null) vm.Datos.ErrorTraer = "Mercado Pago no está configurado en este servidor. Avisá a soporte.";
                else (vm.Datos.Importables, vm.Datos.ErrorTraer) = await servicio.TraerTerminalesAsync(idTitular, ct);
            }

            ViewBag.Title = "Cobros con tarjeta paso a paso";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        // "Siguiente" (o "Saltear" en la prueba y en el Point de cada PC): guarda el paso alcanzado y va al siguiente.
        // Los pasos obligatorios no dejan seguir si no estan cumplidos.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Avanzar(int idTitular, int paso, bool saltear)
        {
            if (!EsAdmin) return AccesoDenegado();
            var titular = Titular(idTitular);
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(_sesion.Empresa);
            var config = Infrastructure.NegocioFactory.CrearMpPosConfigRepository(_sesion.Empresa);
            if (titular == null || cuentas == null || points == null || config == null)
                return VolverAlInicio("El titular no existe, tiene la titularidad cancelada o el ambiente no es Postgres.");

            var vm = new MercadoPagoAsistenteVm
            {
                Datos = MercadoPagoPointsController.ArmarVm(_sesion.Empresa, titular, cuentas, points),
                Pcs = config.ListarDispositivos(),
                PointsEmpresa = points.Listar().Where(p => p.Activo && p.Vinculado).ToList()
            };
            var estado = Estado(vm);
            var actual = MpAsistente.PasoAMostrar(paso, estado);
            bool salteable = actual is MpPasoAsistente.Prueba or MpPasoAsistente.PorCaja;
            if (actual == MpPasoAsistente.Resumen || !(saltear && salteable) && !MpAsistente.PuedeSeguir(actual, estado))
            {
                TempData[TempError] = FaltaParaSeguir(actual);
                return RedirectToAction(nameof(Paso), new { idTitular, paso = (int)actual });
            }

            int siguiente = (int)actual + 1;
            cuentas.GuardarPasoAsistente(idTitular, siguiente);
            _log.LogInformation("Mercado Pago: asistente del titular {IdTitular} (empresa {IdEmpresa}) paso {Paso} -> {Siguiente}{Salteado}.",
                idTitular, IdEmpresa, (int)actual, siguiente, saltear ? " (salteado)" : "");
            return RedirectToAction(nameof(Paso), new { idTitular, paso = siguiente });
        }

        // ------------------------------------------------------------------ auxiliares

        // Estado real del titular para las reglas del asistente.
        public static MpAsistenteEstado Estado(MercadoPagoAsistenteVm vm)
        {
            var propios = vm.Datos.Points;
            var idsPropios = propios.Select(p => p.Id).ToHashSet();
            return new MpAsistenteEstado
            {
                Conectada = vm.Datos.CuentaUsable,
                PointsVinculados = propios.Count(p => p.Vinculado),
                PointsListos = propios.Count(p => p.Vinculado && p.Activo && p.EnModoPdv),
                PruebaCorrecta = propios.Any(p => MpPointsService.PruebaFueCorrecta(p.UltimaPruebaResultado)),
                HayPcs = vm.Pcs.Count > 0,
                AlgunaPcConPoint = vm.Pcs.Any(d => d.IdPointPredeterminado.HasValue && idsPropios.Contains(d.IdPointPredeterminado.Value)),
                PasoAlcanzado = vm.Datos.Cuenta?.AsistentePaso ?? 0
            };
        }

        private static string FaltaParaSeguir(MpPasoAsistente paso) => paso switch
        {
            MpPasoAsistente.Conectar => "Para seguir, primero conectá la cuenta de Mercado Pago.",
            MpPasoAsistente.Points => "Para seguir, cargá al menos un Point que ya esté vinculado al aparato.",
            MpPasoAsistente.DejarListos => "Para seguir, dejá listo al menos un Point.",
            _ => "Ya estás en el último paso."
        };

        private Entidades.TitularFiscal? Titular(int idTitular)
        {
            var t = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa)?.Obtener(idTitular);
            return t == null || t.IdEmpresa != IdEmpresa || t.Revocado ? null : t;
        }

        private IActionResult VolverAlInicio(string error)
        {
            TempData[TempError] = error;
            return RedirectToAction(nameof(Index));
        }

        private IActionResult AccesoDenegado()
        {
            ViewBag.Seccion = "Cobros con tarjeta";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }
    }
}
