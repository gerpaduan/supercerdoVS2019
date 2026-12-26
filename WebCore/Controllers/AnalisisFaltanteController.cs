// "¿Con qué código se vendió el faltante?": para una sucursal y un período (normalmente de un cierre de stock al siguiente)
// sugiere qué otro producto se cobró en lugar del que faltó. Solo lectura. Las reglas viven en Negocio.AnalisisFaltante /
// AnalisisFaltanteCalculador; acá se valida lo que llega de la pantalla (sucursal de la empresa, fechas, cantidades), se
// controla el permiso (Stock.VerStock, igual que Reportes y "Qué pedir") y se arma la vista y el resultado parcial.
// Solo Postgres (NegocioFactory.CrearAnalisisFaltante). Detalle: docs/11-manual-de-uso/pantallas/AnalisisFaltante.Index.md.
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Utilidades;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Controllers
{
    public class AnalisisFaltanteController : Controller
    {
        private const string VistaResultado = "~/Views/AnalisisFaltante/_Resultado.cshtml";
        private const string MensajeSoloPostgres = "Esta pantalla solo está disponible cuando el sistema usa Postgres.";
        // Formato de fecha exacta que viaja entre Reportes, la vista y este controller.
        private const string FormatoFechaExacta = "yyyy-MM-ddTHH:mm:ss.fff";
        // Tope de cordura para la cantidad que faltó (kg o unidades).
        private const double CantidadMaxima = 100000;

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Compra _oCompraN;
        private readonly Negocio.Usuario _oUsuarioN;
        // null si el motor de datos no es Postgres: la pantalla se muestra con un aviso y sin poder analizar.
        private readonly Negocio.AnalisisFaltante? _oAnalisisN;
        private readonly ILogger<AnalisisFaltanteController> _log;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public AnalisisFaltanteController(WebCore.Services.IUsuarioSesionService sesion, ILogger<AnalisisFaltanteController> log)
        {
            _sesion = sesion;
            _log = log;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oCompraN = WebCore.Infrastructure.NegocioFactory.CrearCompra(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _oAnalisisN = WebCore.Infrastructure.NegocioFactory.UsarPostgres
                ? WebCore.Infrastructure.NegocioFactory.CrearAnalisisFaltante(_empresa, _param)
                : null;
        }

        // Pantalla. Desde el botón de Cierre Stock llegan sucursal, fechas exactas, código y cantidad: se analiza al abrir.
        [HttpGet]
        public IActionResult Index(int idSucursal = 0, string desde = "", string hasta = "", long codigo = 0, string kg = "", bool popup = false)
        {
            var user = _usuarioActual;
            if (!TienePermiso(user))
            {
                ViewBag.Seccion = "Stock";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            var model = new AnalisisFaltanteViewModel
            {
                Disponible = _oAnalisisN != null,
                Mensaje = _oAnalisisN == null ? MensajeSoloPostgres : "",
                MargenGramos = AnalisisFaltanteSettings.MargenGramos,
                MargenUnidades = AnalisisFaltanteSettings.MargenUnidades,
                DesvioPorcPromedio = AnalisisFaltanteSettings.DesvioPorcPromedio
            };

            if (_oAnalisisN != null)
            {
                try
                {
                    model.Sucursales = SucursalesDeLaEmpresa();
                    model.Cierres = CierresDeStock();
                    model.Productos = _oAnalisisN.ObtenerProductos().OrderBy(x => x.Codigo).ToList();
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Análisis de faltantes: no se pudieron cargar las listas de la pantalla (empresa {IdEmpresa}).", _empresa.IdEmpresa);
                    model.Mensaje = "No se pudieron cargar los datos de la pantalla. Probá de nuevo; si sigue fallando, avisá a soporte.";
                }

                // Sucursal inicial: la pedida (si es de la empresa), la del usuario o la primera.
                if (model.Sucursales.Any(s => s.IdSucursal == idSucursal)) model.IdSucursal = idSucursal;
                else if (user != null && model.Sucursales.Any(s => s.IdSucursal == user.IdSucursal)) model.IdSucursal = user.IdSucursal;
                else model.IdSucursal = model.Sucursales.Select(s => s.IdSucursal).FirstOrDefault();

                // Fechas iniciales: las pedidas; si no, del anteúltimo al último cierre de la sucursal (igual que Cierre Stock).
                bool desdeValida = TryLeerFecha(desde, out DateTime fDesde);
                bool hastaValida = TryLeerFecha(hasta, out DateTime fHasta);
                bool hayFechas = desdeValida && hastaValida && fHasta > fDesde;
                var cierresSucursal = model.Cierres.Where(c => c.IdSucursal == model.IdSucursal).ToList();
                if (hayFechas)
                {
                    var cDesde = BuscarCierre(cierresSucursal, fDesde);
                    var cHasta = BuscarCierre(cierresSucursal, fHasta);
                    model.FechasLibres = cDesde == null || cHasta == null;
                    model.DesdeValor = cDesde != null ? cDesde.Valor : fDesde.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
                    model.HastaValor = cHasta != null ? cHasta.Valor : fHasta.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
                }
                else if (cierresSucursal.Count > 0)
                {
                    model.HastaValor = cierresSucursal[0].Valor;
                    model.DesdeValor = (cierresSucursal.Count > 1 ? cierresSucursal[1] : cierresSucursal[0]).Valor;
                }

                model.Codigo = codigo;
                double cantidad;
                if (TryLeerNumero(kg, out cantidad) && cantidad > 0)
                    model.Cantidad = cantidad.ToString("0.###", CultureInfo.GetCultureInfo("es-AR"));
                model.AnalizarAlAbrir = hayFechas && model.IdSucursal > 0;
            }

            ViewBag.Title = "¿Con qué código se vendió el faltante?";
            ViewBag.Seccion = "Stock";
            ViewBag.Popup = popup;
            return View("~/Views/AnalisisFaltante/Index.cshtml", model);
        }

        // Resultado (HTML parcial) para el Analizar por AJAX. codigo = 0: solo el reparto de sobrantes del período.
        [HttpGet]
        public IActionResult Buscar(int idSucursal = 0, string desde = "", string hasta = "", long codigo = 0, string kg = "",
            string margenGramos = "", string margenUnidades = "")
        {
            if (!TienePermiso(_usuarioActual))
                return StatusCode(403, "Sin permiso para ver el stock.");

            var model = new AnalisisFaltanteResultadoPantallaVm();
            if (_oAnalisisN == null)
            {
                model.Mensaje = MensajeSoloPostgres;
                return PartialView(VistaResultado, model);
            }

            try
            {
                // Validación del input (todo lo que llega de la pantalla se considera no confiable).
                var sucursal = SucursalesDeLaEmpresa().FirstOrDefault(s => s.IdSucursal == idSucursal);
                if (sucursal == null) return Invalido(model, "Elegí una sucursal.");

                DateTime fDesde, fHasta;
                if (!TryLeerFecha(desde, out fDesde) || !TryLeerFecha(hasta, out fHasta)) return Invalido(model, "Indicá las fechas desde y hasta.");
                if (fHasta <= fDesde) return Invalido(model, "La fecha hasta tiene que ser posterior a la fecha desde.");

                double cantidad = 0;
                if (codigo != 0)
                {
                    if (!TryLeerNumero(kg, out cantidad) || cantidad <= 0 || cantidad > CantidadMaxima)
                        return Invalido(model, "Indicá cuánto faltó (un número mayor que cero).");
                }

                double mGramos, mUnidades;
                if (!TryLeerNumero(margenGramos, out mGramos)) mGramos = AnalisisFaltanteSettings.MargenGramos;
                if (!TryLeerNumero(margenUnidades, out mUnidades)) mUnidades = AnalisisFaltanteSettings.MargenUnidades;
                if (mGramos < 0 || mGramos > 5000) return Invalido(model, "El margen en gramos tiene que estar entre 0 y 5000.");
                if (mUnidades < 0 || mUnidades > 1000) return Invalido(model, "El margen en unidades tiene que estar entre 0 y 1000.");

                // Si las dos fechas son cierres de la sucursal, hay balance: se usan las fechas exactas de esos cierres.
                var cierresSucursal = CierresDeStock().Where(c => c.IdSucursal == idSucursal).ToList();
                var cDesde = BuscarCierre(cierresSucursal, fDesde);
                var cHasta = BuscarCierre(cierresSucursal, fHasta);
                bool entreCierres = false;
                if (cDesde != null && cHasta != null && cHasta.Fecha > cDesde.Fecha)
                {
                    entreCierres = true;
                    fDesde = cDesde.Fecha;
                    fHasta = cHasta.Fecha;
                }

                var filtro = new Entidades.AnalisisFaltanteFiltro
                {
                    IdSucursal = idSucursal,
                    Desde = fDesde,
                    Hasta = fHasta,
                    CodigoFaltante = codigo,
                    Cantidad = cantidad,
                    PeriodoEntreCierres = entreCierres,
                    Parametros = AnalisisFaltanteSettings.Parametros(mGramos, mUnidades)
                };

                model.Resultado = _oAnalisisN.Analizar(filtro);
                AgregarPesadas(model, filtro);
                model.Sucursal = sucursal.Nombre;
                model.Desde = fDesde;
                model.Hasta = fHasta;
                return PartialView(VistaResultado, model);
            }
            catch (ArgumentException ex)
            {
                // Filtro inválido detectado por Negocio (ej. código inexistente): el mensaje ya está escrito para el usuario.
                return Invalido(model, ex.Message);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Análisis de faltantes: falló la consulta (empresa {IdEmpresa}, sucursal {IdSucursal}).", _empresa.IdEmpresa, idSucursal);
                model.Mensaje = "No se pudo hacer el análisis. Probá de nuevo; si sigue fallando, avisá a soporte.";
                return PartialView(VistaResultado, model);
            }
        }

        // ---- internos ----

        // «Qué dicen las pesadas» (2026-12-26): solo administradores, igual que la pantalla de pesadas, y si este servidor tiene el
        // historial. Un error acá se avisa y no afecta al resto del análisis.
        private void AgregarPesadas(AnalisisFaltanteResultadoPantallaVm model, Entidades.AnalisisFaltanteFiltro filtro)
        {
            if (_usuarioActual?.Admin != true || !PesadasSettings.Disponible(_empresa)) return;
            try
            {
                _oAnalisisN!.AgregarPesadas(model.Resultado, filtro, WebCore.Infrastructure.NegocioFactory.CrearPesadaBalanza(_empresa));
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Análisis de faltantes: no se pudieron leer las pesadas (empresa {IdEmpresa}, sucursal {IdSucursal}).", _empresa.IdEmpresa, filtro.IdSucursal);
                model.PesadasConError = true;
            }
        }

        // Mismo permiso que Reportes (Stock.VerStock); la pantalla solo lee.
        private bool TienePermiso(Entidades.Usuario? user)
        {
            return _oUsuarioN.tienePermiso(user, Entidades.Permisos.Stock.VerStock, DateTime.Today, -1);
        }

        private IActionResult Invalido(AnalisisFaltanteResultadoPantallaVm model, string mensaje)
        {
            model.Mensaje = mensaje;
            return PartialView(VistaResultado, model);
        }

        private List<AnalisisFaltanteSucursalVm> SucursalesDeLaEmpresa()
        {
            return (_oSucursalN.findAll() ?? new List<Entidades.Sucursal>())
                .Where(s => s != null && s.IdSucursal > 0)
                .GroupBy(s => s.IdSucursal)
                .Select(g => g.First())
                .OrderBy(s => s.SucursalNombre)
                .Select(s => new AnalisisFaltanteSucursalVm { IdSucursal = s.IdSucursal, Nombre = s.SucursalNombre })
                .ToList();
        }

        // Cierres de stock de todas las sucursales (misma fuente que Reportes.ObtenerCierresDisponibles), del más nuevo al más viejo.
        private List<AnalisisFaltanteCierreVm> CierresDeStock()
        {
            var cierres = new List<AnalisisFaltanteCierreVm>();
            DataTable dt = _oCompraN.obtenerCompras(
                0,
                Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.CierreStock),
                "",
                DateTime.Today.AddYears(-10),
                DateTime.Now.AddMinutes(1),
                null) ?? new DataTable();

            foreach (DataRow row in dt.Rows)
            {
                if (row["fechaCompra"] == DBNull.Value) continue;
                DateTime fecha = Convert.ToDateTime(row["fechaCompra"], CultureInfo.InvariantCulture);
                int idSucursal = row["idSucursal"] == DBNull.Value ? 0 : Convert.ToInt32(row["idSucursal"], CultureInfo.InvariantCulture);
                if (idSucursal <= 0) continue;
                // Cierres en el mismo minuto se suman en el balance: se muestran una sola vez.
                if (cierres.Any(c => c.IdSucursal == idSucursal && MismoMinuto(c.Fecha, fecha))) continue;
                cierres.Add(new AnalisisFaltanteCierreVm
                {
                    IdSucursal = idSucursal,
                    Fecha = fecha,
                    Valor = fecha.ToString(FormatoFechaExacta, CultureInfo.InvariantCulture),
                    Texto = fecha.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
                });
            }
            return cierres.OrderByDescending(c => c.Fecha).ToList();
        }

        // El balance compara los cierres por minuto (CierreStockWeb usa date_trunc('minute')).
        private static AnalisisFaltanteCierreVm? BuscarCierre(List<AnalisisFaltanteCierreVm> cierres, DateTime fecha)
        {
            return cierres.FirstOrDefault(c => MismoMinuto(c.Fecha, fecha));
        }

        private static bool MismoMinuto(DateTime a, DateTime b)
        {
            return a.Year == b.Year && a.Month == b.Month && a.Day == b.Day && a.Hour == b.Hour && a.Minute == b.Minute;
        }

        private static bool TryLeerFecha(string texto, out DateTime fecha)
        {
            var formatos = new[] { FormatoFechaExacta, "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm" };
            return DateTime.TryParseExact((texto ?? "").Trim(), formatos, CultureInfo.InvariantCulture, DateTimeStyles.None, out fecha);
        }

        // Acepta coma o punto decimal ("2,194" o "2.194"); sin separador de miles.
        private static bool TryLeerNumero(string texto, out double valor)
        {
            string limpio = (texto ?? "").Trim().Replace(',', '.');
            return double.TryParse(limpio, NumberStyles.Float, CultureInfo.InvariantCulture, out valor)
                   && !double.IsNaN(valor) && !double.IsInfinity(valor);
        }
    }
}
