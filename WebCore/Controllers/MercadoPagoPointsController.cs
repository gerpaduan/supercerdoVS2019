// Configuracion > Cobros con tarjeta > Points de un titular: cargar los Points de su cuenta de Mercado Pago, crear la
// sucursal y la caja de Mercado Pago, vincular, activar (modo integrado) y la prueba de $1. Etapa 2 de Mercado Pago
// Point por titular (2026-12-15) -- detalle en docs/03-modulos/mercadopago-point.md. La logica vive en
// Services/MercadoPago/MpPointsService; aca solo permisos, validacion de formulario y armado de pantallas.
// Solo el administrador de la empresa. Solo Postgres.
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using WebCore.Models;
using WebCore.Services;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    public class MercadoPagoPointsController : Controller
    {
        private const string TempMensaje = "MercadoPagoMensaje";
        private const string TempError = "MercadoPagoError";

        private readonly IUsuarioSesionService _sesion;
        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly IMercadoPagoPointApi _api;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger<MercadoPagoPointsController> _log;

        public MercadoPagoPointsController(IUsuarioSesionService sesion, IMercadoPagoOAuthClient oauth, IMercadoPagoPointApi api,
                                           IMpAvisoAdmins aviso, ILogger<MercadoPagoPointsController> log)
        {
            _sesion = sesion;
            _oauth = oauth;
            _api = api;
            _aviso = aviso;
            _log = log;
        }

        private bool EsAdmin => _sesion.UsuarioActual != null && _sesion.UsuarioActual.Admin;
        private int IdEmpresa => _sesion.Empresa.IdEmpresa;
        private int IdUsuario => _sesion.UsuarioActual!.Id;

        // ------------------------------------------------------------------ pantalla

        // Points del titular. buscar=true consulta ademas la lista de terminales de su cuenta de Mercado Pago.
        [HttpGet]
        public async Task<IActionResult> Index(int idTitular, bool buscar, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            var titular = Titular(idTitular);
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(_sesion.Empresa);
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            if (titular == null || points == null || cuentas == null)
                return VolverCuentas("El titular no existe, tiene la titularidad cancelada o el ambiente no es Postgres.");

            var vm = ArmarVm(_sesion.Empresa, titular, cuentas, points);

            if (buscar && vm.CuentaUsable)
            {
                var servicio = Servicio();
                if (servicio == null) vm.ErrorTraer = "Mercado Pago no está configurado en este servidor. Avisá a soporte.";
                else (vm.Importables, vm.ErrorTraer) = await servicio.TraerTerminalesAsync(idTitular, ct);
            }

            ViewBag.Title = "Points de " + vm.NombreTitular;
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        // ------------------------------------------------------------------ alta de Points

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Importar(int idTitular, string terminalId, string alias, int idSucursal, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (Titular(idTitular) == null) return VolverCuentas("El titular no existe.");
            if (!SucursalValida(idSucursal)) return Volver(idTitular, error: "Elegí la sucursal donde está el Point.");
            var servicio = Servicio();
            if (servicio == null) return Volver(idTitular, error: NoConfigurado);
            return Resultado(idTitular, await servicio.ImportarAsync(idTitular, terminalId ?? "", alias, idSucursal, ct));
        }

        // Pide confirmacion en la pantalla (confirm del navegador); sin confirmar=true no mueve.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Mover(int idTitular, int idPoint, bool confirmar, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (Titular(idTitular) == null) return VolverCuentas("El titular no existe.");
            if (!confirmar) return Volver(idTitular, error: "Para mover el Point hay que confirmarlo.");
            var servicio = Servicio();
            if (servicio == null) return Volver(idTitular, error: NoConfigurado);
            return Resultado(idTitular, await servicio.MoverAsync(idPoint, idTitular, ct));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Agregar(int idTitular, int idSucursal, string alias, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (Titular(idTitular) == null) return VolverCuentas("El titular no existe.");
            if (!SucursalValida(idSucursal)) return Volver(idTitular, error: "Elegí la sucursal donde está el Point.");
            var servicio = Servicio();
            if (servicio == null) return Volver(idTitular, error: NoConfigurado);
            return Resultado(idTitular, await servicio.AgregarNuevoAsync(idTitular, idSucursal, alias, ct));
        }

        // ------------------------------------------------------------------ sucursal de Mercado Pago

        [HttpGet]
        public IActionResult Tienda(int idTitular, int idSucursal)
        {
            if (!EsAdmin) return AccesoDenegado();
            var titular = Titular(idTitular);
            if (titular == null) return VolverCuentas("El titular no existe.");
            var sucursal = Infrastructure.NegocioFactory.CrearSucursal(_sesion.Empresa).findById(idSucursal);
            if (sucursal == null || !SucursalValida(idSucursal)) return Volver(idTitular, error: "La sucursal no existe.");

            // Se precarga con los datos de la sucursal de CarniSys; el admin los corrige (Mercado Pago pide la direccion exacta).
            var (calle, numero) = SepararDireccion(sucursal.Direccion);
            var vm = new MercadoPagoTiendaVm
            {
                IdTitular = idTitular,
                NombreTitular = titular.RazonSocial ?? "",
                IdSucursal = idSucursal,
                NombreSucursal = sucursal.sucursal ?? "",
                Calle = calle,
                Numero = numero,
                Ciudad = sucursal.Localidad ?? "",
                Provincia = sucursal.Provincia ?? "",
                Latitud = sucursal.Latitud?.ToString(CultureInfo.InvariantCulture) ?? "",
                Longitud = sucursal.Longitud?.ToString(CultureInfo.InvariantCulture) ?? "",
                AsistentePaso = PasoAsistente()
            };
            ViewBag.Title = "Sucursal de Mercado Pago";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Tienda(MercadoPagoTiendaVm form, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            var titular = Titular(form.IdTitular);
            if (titular == null) return VolverCuentas("El titular no existe.");
            var sucursal = Infrastructure.NegocioFactory.CrearSucursal(_sesion.Empresa).findById(form.IdSucursal);
            if (sucursal == null || !SucursalValida(form.IdSucursal)) return Volver(form.IdTitular, error: "La sucursal no existe.");
            form.NombreTitular = titular.RazonSocial ?? "";
            form.NombreSucursal = sucursal.sucursal ?? "";

            form.Error = ValidarTienda(form, out decimal lat, out decimal lng);
            if (form.Error == null)
            {
                var servicio = Servicio();
                if (servicio == null) form.Error = NoConfigurado;
                else
                {
                    var r = await servicio.CrearTiendaAsync(form.IdTitular, form.IdSucursal, form.NombreSucursal, new MpTiendaPedido
                    {
                        Calle = form.Calle.Trim(),
                        Numero = form.Numero.Trim(),
                        Ciudad = form.Ciudad.Trim(),
                        Provincia = form.Provincia.Trim(),
                        Latitud = lat,
                        Longitud = lng,
                        Referencia = string.IsNullOrWhiteSpace(form.Referencia) ? null : form.Referencia.Trim()
                    }, IdUsuario, ct);
                    if (r.Ok) return Volver(form.IdTitular, mensaje: r.Mensaje);
                    form.Error = r.Mensaje;
                }
            }
            ViewBag.Title = "Sucursal de Mercado Pago";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(form);
        }

        // Validacion del formulario (pura, con tests). Largos: los de la columna en mp_tiendas.
        public static string? ValidarTienda(MercadoPagoTiendaVm f, out decimal latitud, out decimal longitud)
        {
            latitud = 0; longitud = 0;
            if (string.IsNullOrWhiteSpace(f.Calle) || f.Calle.Trim().Length > 120) return "Poné la calle (hasta 120 letras).";
            if (string.IsNullOrWhiteSpace(f.Numero) || f.Numero.Trim().Length > 20) return "Poné el número de la dirección.";
            if (string.IsNullOrWhiteSpace(f.Ciudad) || f.Ciudad.Trim().Length > 80) return "Poné la ciudad.";
            if (string.IsNullOrWhiteSpace(f.Provincia) || f.Provincia.Trim().Length > 80) return "Poné la provincia.";
            if ((f.Referencia ?? "").Trim().Length > 120) return "La referencia puede tener hasta 120 letras.";
            if (!LeerCoordenada(f.Latitud, 90, out latitud) || !LeerCoordenada(f.Longitud, 180, out longitud) || (latitud == 0 && longitud == 0))
                return "Poné la latitud y la longitud de la sucursal (por ejemplo -32.9468 y -60.6393). Las podés copiar de Google Maps.";
            return null;
        }

        // Acepta punto o coma decimal; rango +-limite.
        public static bool LeerCoordenada(string? texto, decimal limite, out decimal valor)
        {
            valor = 0;
            if (string.IsNullOrWhiteSpace(texto)) return false;
            if (!decimal.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor)) return false;
            valor = decimal.Round(valor, 7);
            return valor >= -limite && valor <= limite;
        }

        // "Av. Pellegrini 1234" -> ("Av. Pellegrini", "1234"). Si no termina en numero, todo va a la calle.
        public static (string Calle, string Numero) SepararDireccion(string? direccion)
        {
            string d = (direccion ?? "").Trim();
            var m = Regex.Match(d, @"^(.*?)[\s,]+(\d+[A-Za-z]?)$");
            return m.Success ? (m.Groups[1].Value.Trim().TrimEnd(','), m.Groups[2].Value) : (d, "");
        }

        // ------------------------------------------------------------------ acciones sobre un Point

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> CrearCaja(int idPoint, CancellationToken ct) =>
            ConPoint(idPoint, (s, _) => s.CrearCajaAsync(idPoint, ct));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> BuscarVinculado(int idPoint, CancellationToken ct) =>
            ConPoint(idPoint, (s, _) => s.BuscarVinculadoAsync(idPoint, ct));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Activar(int idPoint, CancellationToken ct) =>
            ConPoint(idPoint, (s, _) => s.ActivarAsync(idPoint, ct));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Desactivar(int idPoint) =>
            ConPoint(idPoint, (s, _) => Task.FromResult(s.Desactivar(idPoint)));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Eliminar(int idPoint) =>
            ConPoint(idPoint, (s, _) => Task.FromResult(s.Eliminar(idPoint)));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Guardar(int idPoint, string alias, int? idSucursal, bool cambiarEnMp, CancellationToken ct)
        {
            if (idSucursal.HasValue && !SucursalValida(idSucursal.Value))
                return ConPoint(idPoint, (_, _) => Task.FromResult(MpOperacion.Mal("La sucursal no existe.")));
            return ConPoint(idPoint, (s, _) => s.GuardarAsync(idPoint, alias, idSucursal, cambiarEnMp, ct));
        }

        // ------------------------------------------------------------------ prueba de $1 (JSON, la pantalla consulta cada 2 s)

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> IniciarPrueba(int idPoint, CancellationToken ct)
        {
            if (!EsAdmin) return Forbid();
            var servicio = Servicio();
            if (servicio == null) return Json(new { ok = false, mensaje = NoConfigurado });
            var (idCobro, mensaje) = await servicio.IniciarPruebaAsync(idPoint, IdUsuario, ct);
            return Json(new { ok = idCobro.HasValue, idCobro, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EstadoPrueba(int idCobro, CancellationToken ct)
        {
            if (!EsAdmin) return Forbid();
            var servicio = Servicio();
            if (servicio == null) return Json(new MpEstadoPrueba { IdCobro = idCobro, Final = true, Mensaje = NoConfigurado });
            return Json(await servicio.ConsultarPruebaAsync(idCobro, IdUsuario, ct));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelarPrueba(int idCobro, CancellationToken ct)
        {
            if (!EsAdmin) return Forbid();
            var servicio = Servicio();
            if (servicio == null) return Json(new MpEstadoPrueba { IdCobro = idCobro, Final = true, Mensaje = NoConfigurado });
            return Json(await servicio.CancelarPruebaAsync(idCobro, IdUsuario, ct));
        }

        // Devolucion del $1 si la prueba se llego a pagar: exige confirmar=true (confirmacion explicita del admin).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DevolverPrueba(int idCobro, bool confirmar, CancellationToken ct)
        {
            if (!EsAdmin) return Forbid();
            if (!confirmar) return Json(new { ok = false, mensaje = "Para devolver el $1 hay que confirmarlo." });
            var servicio = Servicio();
            if (servicio == null) return Json(new { ok = false, mensaje = NoConfigurado });
            var r = await servicio.DevolverPruebaAsync(idCobro, IdUsuario, ct);
            return Json(new { ok = r.Ok, mensaje = r.Mensaje });
        }

        // ------------------------------------------------------------------ auxiliares

        private const string NoConfigurado = "Mercado Pago no está configurado en este servidor. Avisá a soporte.";

        private MpPointsService? Servicio() => MpPointsService.ParaEmpresa(_sesion.Empresa, _oauth, _api, _aviso, _log);

        // Ejecuta una accion sobre un Point de la empresa y vuelve a la pantalla de su titular.
        private async Task<IActionResult> ConPoint(int idPoint, Func<MpPointsService, Entidades.MpPoint, Task<MpOperacion>> accion)
        {
            if (!EsAdmin) return AccesoDenegado();
            var point = Infrastructure.NegocioFactory.CrearMpPointRepository(_sesion.Empresa)?.Obtener(idPoint);
            if (point == null) return VolverCuentas("El Point no existe.");
            var servicio = Servicio();
            if (servicio == null) return Volver(point.IdTitular, error: NoConfigurado);
            return Resultado(point.IdTitular, await accion(servicio, point));
        }

        private Entidades.TitularFiscal? Titular(int idTitular)
        {
            var t = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa)?.Obtener(idTitular);
            return t == null || t.IdEmpresa != IdEmpresa || t.Revocado ? null : t;
        }

        // Datos de la pantalla de Points de un titular, sin la lista de Mercado Pago (Importables). Tambien los usa el
        // asistente (MercadoPagoAsistenteController, etapa 4).
        internal static MercadoPagoPointsVm ArmarVm(Utilidades.IEmpresaContext empresa, Entidades.TitularFiscal titular,
                                                    Contratos.IMpCuentaRepository cuentas, Contratos.IMpPointRepository points)
        {
            var cuenta = cuentas.Obtener(titular.IdTitular);
            var tiendas = points.ListarTiendas(titular.IdTitular).ToDictionary(t => t.IdSucursal);
            return new MercadoPagoPointsVm
            {
                IdTitular = titular.IdTitular,
                NombreTitular = titular.RazonSocial ?? "",
                Cuit = titular.Cuit,
                Cuenta = cuenta,
                CuentaUsable = cuenta != null && cuenta.TieneTokens && cuenta.Estado != Entidades.MpCuenta.EstadoVencida,
                Points = points.ListarPorTitular(titular.IdTitular),
                Sucursales = Sucursales(empresa).Select(s => new MercadoPagoSucursalVm
                {
                    IdSucursal = s.Id,
                    Nombre = s.Nombre,
                    Tienda = tiendas.TryGetValue(s.Id, out var t) ? t : null
                }).ToList(),
                NombresTitulares = Infrastructure.NegocioFactory.CrearTitularFiscal(empresa)!
                    .Listar(empresa.IdEmpresa, false).ToDictionary(t => t.IdTitular, t => t.RazonSocial ?? "")
            };
        }

        private List<(int Id, string Nombre)> Sucursales() => Sucursales(_sesion.Empresa);

        internal static List<(int Id, string Nombre)> Sucursales(Utilidades.IEmpresaContext empresa) =>
            Infrastructure.NegocioFactory.CrearSucursal(empresa).findAll()
                .Select(s => (s.idSucursal, s.sucursal ?? ("Sucursal " + s.idSucursal))).OrderBy(s => s.Item2).ToList();

        private bool SucursalValida(int idSucursal) => Sucursales().Any(s => s.Id == idSucursal);

        private IActionResult Resultado(int idTitular, MpOperacion r) =>
            r.Ok ? Volver(idTitular, mensaje: r.Mensaje) : Volver(idTitular, error: r.Mensaje);

        private IActionResult Volver(int idTitular, string? mensaje = null, string? error = null)
        {
            if (mensaje != null) TempData[TempMensaje] = mensaje;
            if (error != null) TempData[TempError] = error;
            int? paso = PasoAsistente();
            if (paso.HasValue) return RedirectToAction("Paso", "MercadoPagoAsistente", new { idTitular, paso });
            return RedirectToAction(nameof(Index), new { idTitular });
        }

        // Paso del asistente desde el que se disparo la accion (campo asistentePaso del formulario o de la URL); null =
        // se uso esta pantalla. Solo un numero de paso valido: nunca una URL (no hay redireccion abierta).
        private int? PasoAsistente()
        {
            string? texto = Request.HasFormContentType ? Request.Form["asistentePaso"].ToString() : null;
            if (string.IsNullOrEmpty(texto)) texto = Request.Query["asistentePaso"].ToString();
            return int.TryParse(texto, out int paso) && paso >= MpAsistente.PrimerPaso && paso <= MpAsistente.UltimoPaso ? paso : null;
        }

        private IActionResult VolverCuentas(string error)
        {
            TempData[TempError] = error;
            return RedirectToAction("Index", "MercadoPago");
        }

        private IActionResult AccesoDenegado()
        {
            ViewBag.Seccion = "Cobros con tarjeta";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }
    }
}
