// Mercado Pago Point, etapa 3 (2026-12-15): pantalla "Cobros con Mercado Pago" del admin. Lista los cobros con Point
// (integrados y manuales) con su historial, permite reintentar la venta de un cobro aprobado que no la pudo crear y
// muestra las diferencias de la conciliacion diaria (marcarlas revisadas o conciliar un dia a mano).
// Detalle: docs/03-modulos/mercadopago-point.md y docs/11-manual-de-uso/pantallas/MercadoPagoCobros.Index.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WebCore.Models;
using WebCore.Services;
using WebCore.Services.MercadoPago;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public class MercadoPagoCobrosController : Controller
    {
        // Rango maximo del listado (evita traer meses de cobros de una vez).
        private const int MaxDiasListado = 62;

        private readonly IUsuarioSesionService _sesion;
        private readonly MpCobroServicios _servicios;
        private readonly ILogger<MercadoPagoCobrosController> _log;

        public MercadoPagoCobrosController(IUsuarioSesionService sesion, MpCobroServicios servicios, ILogger<MercadoPagoCobrosController> log)
        {
            _sesion = sesion;
            _servicios = servicios;
            _log = log;
        }

        private bool EsAdmin => _sesion.UsuarioActual != null && _sesion.UsuarioActual.Admin;
        private int IdEmpresa => _sesion.Empresa.IdEmpresa;

        // Listado por dia (local) con filtros, y diferencias de la conciliacion del rango.
        [HttpGet]
        public IActionResult Index(DateTime? desde, DateTime? hasta, int? idSucursal, string? estado, bool revisadas = false)
        {
            if (!EsAdmin) return AccesoDenegado();
            var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(_sesion.Empresa);
            var conciliacion = Infrastructure.NegocioFactory.CrearMpConciliacionRepository(_sesion.Empresa);

            DateTime d = (desde ?? DateTime.Today.AddDays(-1)).Date;
            DateTime h = (hasta ?? DateTime.Today).Date;
            // Al revés no se dan vuelta: se muestran como vinieron, sin consultar, y la pantalla avisa (RangoFechas.cs).
            bool invertido = RangoFechas.Invertido(d, h);
            if ((h - d).TotalDays > MaxDiasListado) d = h.AddDays(-MaxDiasListado);

            var vm = new MercadoPagoCobrosVm
            {
                Soportado = cobros != null && conciliacion != null,
                Desde = d,
                Hasta = h,
                IdSucursal = idSucursal,
                Estado = string.IsNullOrWhiteSpace(estado) ? null : estado,
                IncluirRevisadas = revisadas
            };
            if (vm.Soportado)
            {
                DateTime desdeUtc = DateTime.SpecifyKind(d, DateTimeKind.Local).ToUniversalTime();
                DateTime hastaUtc = DateTime.SpecifyKind(h.AddDays(1), DateTimeKind.Local).ToUniversalTime();
                if (!invertido)
                {
                    vm.Cobros = cobros!.Listar(desdeUtc, hastaUtc, idSucursal, vm.Estado);
                    vm.Diferencias = conciliacion!.Listar(d, h, revisadas);
                }
                CargarNombres(vm);
            }

            ViewBag.Seccion = "Cobros Mercado Pago";
            return View("~/Views/MercadoPagoCobros/Index.cshtml", vm);
        }

        [HttpGet]
        public IActionResult Detalle(int id)
        {
            if (!EsAdmin) return AccesoDenegado();
            var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(_sesion.Empresa);
            var cobro = cobros?.Obtener(id);
            if (cobro == null) return NotFound();

            var vm = new MercadoPagoCobroDetalleVm { Cobro = cobro, Eventos = cobros!.ListarEventos(id) };
            var nombres = new MercadoPagoCobrosVm { Cobros = new List<Entidades.MpCobro> { cobro } };
            CargarNombres(nombres);
            vm.Sucursales = nombres.Sucursales;
            vm.Titulares = nombres.Titulares;
            vm.Points = nombres.Points;
            // Quien hizo cada cambio (cajero o admin): uno por usuario distinto, pocos por cobro.
            var usuarioN = Infrastructure.NegocioFactory.CrearUsuario(_sesion.Empresa);
            foreach (int idUsuario in vm.Eventos.Where(e => e.IdUsuario.HasValue).Select(e => e.IdUsuario!.Value).Append(cobro.IdUsuario).Distinct())
            {
                var u = usuarioN.getUsuarioById(idUsuario);
                if (u != null) vm.Usuarios[idUsuario] = u.Nombre ?? "";
            }
            ViewBag.Seccion = "Cobros Mercado Pago";
            return View("~/Views/MercadoPagoCobros/Detalle.cshtml", vm);
        }

        // Cobro aprobado sin venta: vuelve a intentar crearla (o consulta a Mercado Pago si sigue abierto).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reintentar(int id, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            var servicio = _servicios.Crear(IdEmpresa);
            if (servicio == null)
            {
                TempData["MercadoPagoError"] = "Mercado Pago no está configurado en este servidor.";
                return RedirectToAction("Detalle", new { id });
            }
            var r = await servicio.ProcesarAsync(id, "admin", _sesion.UsuarioActual!.Id, ct);
            if (r.IdVenta.HasValue) TempData["MercadoPagoMensaje"] = "Listo: el cobro tiene la venta #" + r.IdVenta + ".";
            else TempData["MercadoPagoAviso"] = r.Mensaje;
            return RedirectToAction("Detalle", new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult MarcarRevisado(long id, string? volver)
        {
            if (!EsAdmin) return AccesoDenegado();
            Infrastructure.NegocioFactory.CrearMpConciliacionRepository(_sesion.Empresa)?.MarcarRevisado(id, _sesion.UsuarioActual!.Id);
            TempData["MercadoPagoMensaje"] = "Diferencia marcada como revisada.";
            return Url.IsLocalUrl(volver) ? Redirect(volver!) : RedirectToAction("Index");
        }

        // Concilia a mano un dia (todos los titulares conectados de la empresa). La conciliacion automatica corre sola
        // cada madrugada sobre el dia anterior.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Conciliar(DateTime fecha, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (fecha.Date >= DateTime.Today)
            {
                TempData["MercadoPagoAviso"] = "Solo se pueden conciliar días ya terminados.";
                return RedirectToAction("Index");
            }

            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var conectadas = cuentas?.Listar().Where(c => c.Estado == Entidades.MpCuenta.EstadoConectada).ToList() ?? new List<Entidades.MpCuenta>();
            var errores = new List<string>();
            foreach (var c in conectadas)
            {
                string? error = await _servicios.ConciliarAsync(IdEmpresa, c.IdTitular, fecha.Date, ct);
                if (error != null) errores.Add(error);
            }

            if (conectadas.Count == 0) TempData["MercadoPagoAviso"] = "No hay cuentas de Mercado Pago conectadas.";
            else if (errores.Count == 0) TempData["MercadoPagoMensaje"] = "Conciliación del " + fecha.ToString("dd/MM/yyyy") + " hecha.";
            else TempData["MercadoPagoAviso"] = "No se pudo conciliar todo: " + string.Join(" ", errores.Distinct());
            return RedirectToAction("Index", new { desde = fecha.Date.ToString("yyyy-MM-dd"), hasta = fecha.Date.ToString("yyyy-MM-dd") });
        }

        // Nombres de sucursales, titulares y Points para mostrar (sin consultas por fila).
        private void CargarNombres(MercadoPagoCobrosVm vm)
        {
            vm.Sucursales = Infrastructure.NegocioFactory.CrearSucursal(_sesion.Empresa).findAll()
                .ToDictionary(s => s.IdSucursal, s => s.SucursalNombre ?? ("Sucursal " + s.IdSucursal));
            var titulares = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa);
            if (titulares != null)
                vm.Titulares = titulares.Listar(IdEmpresa, false).ToDictionary(t => t.IdTitular, t => t.RazonSocial ?? ("Titular " + t.IdTitular));
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(_sesion.Empresa);
            if (points != null)
                vm.Points = points.Listar().ToDictionary(p => p.Id, p => p.Alias ?? ("Point #" + p.Id));
        }

        private IActionResult AccesoDenegado()
        {
            ViewBag.Seccion = "Cobros Mercado Pago";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }
    }
}
