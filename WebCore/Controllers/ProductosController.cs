// Port PARCIAL de Web/Controllers/ProductosController.cs (ver docs/DECISIONS.md, migracion
// ASP.NET Core, Modulo 3 -- Productos). El original tiene 2515 lineas y 24 acciones (Index,
// alta/edicion con "carga continua", Marcas, Tipos, Catalogo Global, PDF de etiquetas). Portado
// en varios turnos, confirmado con el usuario dado el tamano real del modulo (ver
// docs/10-migracion-aspnet-core/README.md): turno 1 = Index() (listado); turno 2 = AddOrEdit()/
// Guardar() (alta/edicion, con atajos de teclado y flujo de codigo de barras -- la pieza que mas
// le importaba al pedido original) + las 4 acciones AJAX que esa vista consume directamente
// (FindCorteByCodigo, BuscarProductoGlobalParaAlta, BuscarMarca, ListarProductos); turno 3 =
// Marcas/Tipos (CRUD completo) + Eliminar (borrar producto, boton ya presente en Index.cshtml).
// GenerarEtiquetasPdf (2026-09-04) -- el bloqueante de iTextSharp ya no aplica (QuestPDF, ver
// docs/10-migracion-aspnet-core/README.md); EditPrecioCorte/GuardarPuntosStockSucursal/
// findCorteById tambien portados (turnos previos, esta cabecera habia quedado desactualizada).
//
// El modal "Ver catalogo global" (VerGlobales/BuscarGlobales/ImportarSeleccionados +
// equivalentes de Tipos) tambien esta portado (esta cabecera decia lo contrario, drift viejo) --
// ImportarSeleccionados/ImportarTiposProductoSeleccionados (las 2 escrituras reales) quedan sin
// probar con un POST real, ver docs/10-migracion-aspnet-core/README.md.
//
// Empresa real via IUsuarioSesionService (login real, ver docs/DECISIONS.md 2026-09-06). Permisos
// reales portados 2026-09-09 (Batch B, ver docs/DECISIONS.md "Batch B: permisos reales + operador
// de produccion"): Permisos.Producto.NuevoCorte (Index flags/AddOrEdit/Guardar) y
// Permisos.Producto.ModificarPrecios (EditPrecioCorte) via _oUsuarioN.tienePermiso. Los permisos de
// Marcas (VerCortes/NuevoCorte), Tipos de Producto (VerTiposProducto/AddOrEditTipoProducto), punto
// de stock por sucursal (GuardarPuntosStockSucursal, gap real no documentado) y los 2 catalogos
// globales (Productos/Tipos: VerGlobales*/BuscarGlobales*/Importar*Seleccionados, todos con
// NuevoCorte o AddOrEditTipoProducto segun corresponda) se portaron en la tercera ronda de pedidos
// (2026-09-10, ver docs/DECISIONS.md) -- BuscarMarca queda sin gate a proposito, el clasico
// (Web/Controllers/ProductosController.cs:2116) tampoco lo tiene. De paso se resolvieron 2
// TODO(claude) desactualizados en ImportarSeleccionados/ImportarTiposProductoSeleccionados que
// pasaban idUsuario=null "por falta de sesion real" -- esa sesion ya existe desde 2026-09-06.
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using System.Data.SqlClient;
using Utilidades;
using WebCore.Models;

namespace WebCore.Controllers
{
    public partial class ProductosController : Controller
    {
        private const int CatalogoGlobalTamanoPagina = 50;

        private readonly IRazorViewEngine _viewEngine;
        private readonly ITempDataProvider _tempDataProvider;
        private readonly IWebHostEnvironment _env;
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        // Negocio.Parametros (implementa IParametrosContext): ademas de leer, GuardarValores lo usa
        // el modal "Ajuste por forma de pago".
        private readonly Negocio.Parametros _param;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Corte _oCorteN;
        private readonly Negocio.Persona _oPersonaN;
        private readonly Negocio.CortePuntoStockSucursal _oCortePuntoStockSucursalN;
        private readonly Negocio.CorteJerarquiaSucursal _oCorteJerarquiaSucursalN;
        private readonly Negocio.Usuario _oUsuarioN;

        // IWebHostEnvironment: mismo criterio ya establecido en VentasController para AFIP -- lee
        // el logo de GenerarEtiquetasPdf desde WebRootPath, GenerarDocsCore.cs se mantiene libre
        // de acceso a disco.
        public ProductosController(IRazorViewEngine viewEngine, ITempDataProvider tempDataProvider, IWebHostEnvironment env, WebCore.Services.IUsuarioSesionService sesion)
        {
            _viewEngine = viewEngine;
            _tempDataProvider = tempDataProvider;
            _env = env;
            _sesion = sesion;
            _empresa = sesion.Empresa;

            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oCorteN = WebCore.Infrastructure.NegocioFactory.CrearCorte(_empresa, _param);
            _oPersonaN = WebCore.Infrastructure.NegocioFactory.CrearPersona(_empresa, _param);
            _oCortePuntoStockSucursalN = WebCore.Infrastructure.NegocioFactory.CrearCortePuntoStockSucursal(_empresa, _param);
            _oCorteJerarquiaSucursalN = WebCore.Infrastructure.NegocioFactory.CrearCorteJerarquiaSucursal(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
        }

        private Negocio.CatalogoGlobalProducto ObtenerGestorCatalogoGlobal()
        {
            return WebCore.Infrastructure.NegocioFactory.CrearCatalogoGlobalProducto(new EmpresaContextNulo(), null);
        }

        public IActionResult Index(
            int SucursalId = 0,
            string tipo = "",
            int marcaId = 0,
            int proveedorId = 0,
            long? codigoDesde = null,
            long? codigoHasta = null,
            DateTime? fechaDesde = null,
            DateTime? fechaHasta = null,
            int familiaId = 0,
            bool familiaHijos = false,
            bool familiaPadres = false)
        {
            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
            var listadoCompleto = (_oCorteN.ObtenerCortesListado(idEmpresaSesion, SucursalId) ?? new List<Entidades.Corte>())
                .Where(x => x != null)
                .ToList();
            var productos = listadoCompleto
                .Where(x => x.Codigo >= 0)
                .ToList();

            // Filtro "Familia de producto" (2026-10-21): el elegido mas sus hijos/nietos... y/o padres/abuelos...
            // La cadena se arma sobre el listado completo de la empresa (antes de los demas filtros) para que un
            // eslabon intermedio que otro filtro dejaria afuera no corte la cadena.
            if (familiaId > 0)
            {
                var maestroPorCorte = new Dictionary<int, int>();
                foreach (var corte in listadoCompleto)
                    maestroPorCorte[corte.IdCorte] = corte.CorteMaestro != null ? corte.CorteMaestro.IdCorte : 0;

                var idsFamilia = WebCore.Services.JerarquiaProductos.ObtenerFamilia(maestroPorCorte, familiaId, familiaHijos, familiaPadres);
                productos = productos
                    .Where(x => idsFamilia.Contains(x.IdCorte))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(tipo))
            {
                string tipoFiltro = tipo.Trim();
                productos = productos
                    .Where(x => string.Equals(x.Tipo ?? "", tipoFiltro, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (marcaId > 0)
            {
                productos = productos
                    .Where(x => x.Marca != null && x.Marca.IdPersona == marcaId)
                    .ToList();
            }

            if (codigoDesde.HasValue)
            {
                productos = productos
                    .Where(x => x.Codigo >= codigoDesde.Value)
                    .ToList();
            }

            if (codigoHasta.HasValue)
            {
                productos = productos
                    .Where(x => x.Codigo <= codigoHasta.Value)
                    .ToList();
            }

            if (proveedorId > 0)
            {
                var idsCortesProveedor = ObtenerIdsCortesPorProveedor(proveedorId);
                productos = productos
                    .Where(x => idsCortesProveedor.Contains(x.IdCorte))
                    .ToList();
            }

            if (fechaDesde.HasValue)
            {
                DateTime desde = fechaDesde.Value;
                productos = productos
                    .Where(x => ObtenerFechaFiltroProducto(x) >= desde)
                    .ToList();
            }

            if (fechaHasta.HasValue)
            {
                DateTime hasta = fechaHasta.Value;
                if (hasta.TimeOfDay == TimeSpan.Zero)
                    hasta = hasta.AddDays(1).AddSeconds(-1);
                productos = productos
                    .Where(x => ObtenerFechaFiltroProducto(x) <= hasta)
                    .ToList();
            }

            var sucursales = _oSucursalN.findAll();

            ViewBag.Sucursales = sucursales;
            // Punto de stock real de cada producto en cada sucursal (cortepuntostocksucursal), para el detalle de la
            // grilla: Corte.PuntoStock es solo el valor general del producto y no refleja lo cargado por sucursal.
            // Forma: idSucursal -> (idCorte -> puntoStock). Una consulta por sucursal, sin SQL nuevo.
            var puntosStockPorSucursal = new Dictionary<int, Dictionary<int, int>>();
            foreach (var sucursal in sucursales ?? new List<Entidades.Sucursal>())
                puntosStockPorSucursal[sucursal.IdSucursal] = _oCortePuntoStockSucursalN.FindPorSucursal(sucursal.IdSucursal);
            ViewBag.PuntosStockPorSucursal = puntosStockPorSucursal;
            ViewBag.SucursalId = SucursalId;
            ViewBag.Tipos = ObtenerListaTipos();
            ViewBag.Marcas = ObtenerListaMarcas();
            ViewBag.Proveedores = ObtenerListaProveedores();
            // Opciones del selector de "Familia de producto": todos los productos, no solo los del filtro actual.
            ViewBag.ProductosFamilia = listadoCompleto
                .Where(x => x.Codigo >= 0)
                .Select(x => new SelectListItem { Value = x.IdCorte.ToString(), Text = x.Codigo + " - " + x.CorteDesc })
                .ToList();
            ViewBag.FamiliaId = familiaId;
            ViewBag.FamiliaHijos = familiaHijos;
            ViewBag.FamiliaPadres = familiaPadres;
            // Port de Web/Controllers/ProductosController.cs:125-127 (2026-09-09, Batch B, ver
            // docs/DECISIONS.md "Batch B: permisos reales + operador de produccion"). "Eliminar"
            // reusa el mismo permiso NuevoCorte que Editar -- no hay un permiso separado en
            // clasico.
            var usuarioIndex = _sesion.UsuarioActual;
            bool puedeEditarProductoIndex = _oUsuarioN.tienePermisoEdicion(usuarioIndex, Entidades.Permisos.Producto.NuevoCorte);
            ViewBag.PuedeEditarProducto = puedeEditarProductoIndex;
            ViewBag.PuedeModificarPreciosProducto = _oUsuarioN.tienePermisoEdicion(usuarioIndex, Entidades.Permisos.Producto.ModificarPrecios);
            ViewBag.PuedeEliminarProducto = puedeEditarProductoIndex;
            // "Etiquetas (PDF)": permiso propio formEtiquetas (2026-11-10). El servidor lo vuelve a validar en GenerarEtiquetasPdf.
            ViewBag.PuedeGenerarEtiquetas = _oUsuarioN.tienePermiso(usuarioIndex, Entidades.Permisos.Etiqueta.Etiquetas, DateTime.Today, -1);

            // Edicion en planilla: sin el permiso la opcion se muestra bloqueada; con SQL Server no existe.
            ViewBag.HayPlanilla = WebCore.Infrastructure.NegocioFactory.UsarPostgres;
            ViewBag.PuedeEditarEnPlanilla = PuedeEditarEnPlanilla();

            return View(productos);
        }

        private static DateTime ObtenerFechaFiltroProducto(Entidades.Corte producto)
        {
            if (producto == null)
                return DateTime.MinValue;

            return producto.Actualizado ?? producto.Creado;
        }

        private IEnumerable<SelectListItem> ObtenerListaMarcas()
        {
            DataTable dt = _oPersonaN.buscarPersona("", true);
            if (dt == null || dt.Rows.Count == 0)
                return new List<SelectListItem>();

            return dt.AsEnumerable()
                .Where(row => row["idPersona"] != DBNull.Value)
                .Select(row => new SelectListItem
                {
                    Value = row["idPersona"].ToString(),
                    Text = row["Marca"].ToString()
                })
                .OrderBy(x => x.Text)
                .ToList();
        }

        private IEnumerable<SelectListItem> ObtenerListaTipos()
        {
            DataTable dt = _oCorteN.obtenerTiposProducto(false);
            var lista = dt.AsEnumerable()
               .Select(row => new SelectListItem
               {
                   Value = row["tipo"].ToString(),
                   Text = row["tipo"].ToString()
               }).ToList();

            return lista;
        }

        private IEnumerable<SelectListItem> ObtenerListaProveedores()
        {
            DataTable dt = _oPersonaN.obtenerProveedoresConCompras();
            if (dt == null || dt.Rows.Count == 0)
                return new List<SelectListItem>();

            return dt.AsEnumerable()
                .Where(row => row["idPersona"] != DBNull.Value)
                .Select(row => new SelectListItem
                {
                    Value = row["idPersona"].ToString(),
                    Text = row["razonSocial"].ToString()
                })
                .OrderBy(x => x.Text)
                .ToList();
        }

        private HashSet<int> ObtenerIdsCortesPorProveedor(int proveedorId)
        {
            if (proveedorId <= 0)
                return new HashSet<int>();

            DataTable dtCortes = _oCorteN.obtenerCortesPorProveedor(proveedorId);
            return dtCortes
                .AsEnumerable()
                .Where(row => row["idCorte"] != DBNull.Value)
                .Select(row => Convert.ToInt32(row["idCorte"]))
                .ToHashSet();
        }

        public IActionResult Crear()
        {
            return AddOrEdit(id: 0);
        }

        public IActionResult Edit(int id)
        {
            return AddOrEdit(id: id);
        }

        private static string ToStr(object o)
            => o == null || o == DBNull.Value ? "" : o.ToString();

        private static int ToInt(object o)
        {
            int v;
            int.TryParse(ToStr(o), out v);
            return v;
        }

        private static float ParseAlicuotaDesdeTextoIva(string ivaTexto)
        {
            if (string.IsNullOrWhiteSpace(ivaTexto)) return 0;

            var m = Regex.Match(ivaTexto, @"(\d+(?:[.,]\d+)?)");
            if (!m.Success) return 0;

            var s = m.Groups[1].Value.Replace(",", ".");
            float v;
            float.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v);
            return v;
        }

        private void LoadCombos(CorteUpsertVM vm)
        {
            DataTable dtTipos = _oCorteN.obtenerTiposProducto(false);
            var tiposList = new List<SelectListItem>();

            if (dtTipos != null)
            {
                foreach (DataRow r in dtTipos.Rows)
                {
                    string tipo = ToStr(r["tipo"]);

                    tiposList.Add(new SelectListItem
                    {
                        Value = tipo,
                        Text = tipo,
                        Selected = string.Equals(tipo, vm.Tipo ?? "", StringComparison.OrdinalIgnoreCase)
                    });
                }
            }

            vm.Tipos = tiposList;

            DataTable dtIva = _oCorteN.obtenerAlicuotasIva(false);
            var ivaList = new List<SelectListItem>();

            if (dtIva != null)
            {
                foreach (DataRow r in dtIva.Rows)
                {
                    int idIva = ToInt(r["idIva"]);
                    string desc = ToStr(r["iva"]);

                    ivaList.Add(new SelectListItem
                    {
                        Value = idIva.ToString(),
                        Text = desc,
                        Selected = (idIva == vm.IdAlicuotaIva)
                    });
                }
            }

            vm.AlicuotasIva = ivaList;
        }

        private float ObtenerAlicuotaPorcentajeDesdeDT(int idIvaBuscado)
        {
            DataTable dt = _oCorteN.obtenerAlicuotasIva(false);
            if (dt == null) return 0;

            foreach (DataRow r in dt.Rows)
            {
                int id = ToInt(r["idIva"]);
                if (id == idIvaBuscado)
                {
                    string ivaTexto = ToStr(r["iva"]);
                    return ParseAlicuotaDesdeTextoIva(ivaTexto);
                }
            }

            return 0;
        }

        // embed=true: la vista se muestra dentro de un <iframe> (alta completa de producto desde
        // Compras/Editar) con _LayoutEmbed, sin carga continua, y "codigo" precarga el codigo de
        // barra escaneado (la propia vista lo autocompleta desde el catalogo global si existe).
        public IActionResult AddOrEdit(int id = 0, bool cargaContinua = false, bool productoGuardado = false, int? ultimoProductoContinuoId = null, int? retomarProductoId = null, string flujoBaseContinuo = null, bool embed = false, long codigo = 0)
        {
            // Port de Web/Controllers/ProductosController.cs:884-888.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
            {
                if (embed)
                    return Content("<div style=\"font-family:sans-serif;padding:1rem\">No tenés permisos para realizar la acción seleccionada.</div>", "text/html");

                TempData["FlashError"] = "No tenés permisos para realizar la acción seleccionada.";
                return RedirectToAction("Index");
            }

            Entidades.Corte entity = (id == 0)
                ? new Entidades.Corte()
                : _oCorteN.findCorteById(id, true);

            if (id > 0 && entity == null) return NotFound();

            var vm = BuildVM(entity);
            vm.CargaContinua = embed ? false : cargaContinua;
            vm.UltimoProductoContinuoId = ultimoProductoContinuoId;
            vm.RetomarProductoId = retomarProductoId;
            vm.FlujoBaseContinuo = !string.IsNullOrWhiteSpace(flujoBaseContinuo)
                ? flujoBaseContinuo
                : (id > 0 ? "edicion" : "alta");
            vm.Embed = embed;
            if (embed && id == 0 && codigo > 0)
                vm.Codigo = codigo;

            LoadCombos(vm);
            ViewBag.ProductoGuardadoContinuo = productoGuardado;
            ViewBag.FlashSuccessContinuo = TempData["FlashSuccessContinuo"] as string;

            // Seccion "Por sucursal" (2026-09-17 y 2026-12-25 (d), ver docs/DECISIONS.md): donde se lleva el stock en cada sucursal.
            // Solo para un producto ya guardado que sale de un maestro; una presentacion lleva siempre el stock en el maestro.
            if (id > 0 && entity != null && entity.CorteMaestro != null && entity.CorteMaestro.IdCorte > 0 && !entity.Presentacion)
            {
                int idEmpresaSesionJerarquia = _empresa != null ? _empresa.IdEmpresa : 0;
                var excepciones = _oCorteJerarquiaSucursalN.ListarExcepcionesPorCorte(idEmpresaSesionJerarquia, id);
                var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();

                ViewBag.JerarquiaSucursales = sucursales.Select(s =>
                {
                    // Sin excepcion, la sucursal usa lo del producto.
                    var valor = excepciones.TryGetValue(s.IdSucursal, out var excepcion) ? excepcion : (independiente: entity.Independiente != 0, enCierreStock: entity.EnCierreStock);
                    return new WebCore.Models.CorteJerarquiaSucursalItemVm
                    {
                        IdSucursal = s.IdSucursal,
                        SucursalNombre = s.SucursalNombre,
                        IndependienteEfectivo = valor.independiente,
                        EnCierreStockEfectivo = Entidades.LugarDelStock.EnCierre(valor.independiente, valor.enCierreStock)
                    };
                }).ToList();
            }

            // Punto de stock real por sucursal del producto (solo lectura en la tarjeta "Stock y estado"). Reusa
            // FindPorSucursal (idcorte -> punto, una consulta por sucursal): no hay metodo por producto y alcanza
            // para la cantidad de sucursales; si hubiera muchas, conviene agregar uno al repositorio.
            if (id > 0)
            {
                var sucursalesPuntoStock = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
                ViewBag.PuntosStockSucursalProducto = sucursalesPuntoStock
                    .Select(s => new WebCore.Models.PuntoStockSucursalProductoVm
                    {
                        IdSucursal = s.IdSucursal,
                        SucursalNombre = s.SucursalNombre,
                        // Sin fila para la sucursal = 0 (mismo criterio que Cierre de Stock y el detalle del Index).
                        PuntoStock = _oCortePuntoStockSucursalN.FindPorSucursal(s.IdSucursal).TryGetValue(id, out var punto) ? punto : 0
                    })
                    .ToList();
            }

            return View("AddOrEdit", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Guardar(CorteUpsertVM vm)
        {
            // Port de Web/Controllers/ProductosController.cs:921-925.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
            {
                if (vm.Embed)
                    return Content("<div style=\"font-family:sans-serif;padding:1rem\">No tenés permisos para realizar la acción seleccionada.</div>", "text/html");

                TempData["FlashError"] = "No tenés permisos para realizar la acción seleccionada.";
                return RedirectToAction("Index");
            }

            if (vm.Embed)
                vm.CargaContinua = false;

            NormalizarFloatsDesdeRequest(vm);

            bool esEdicionFormulario = string.Equals(Request.Form["EsEdicionFormulario"], "1", StringComparison.Ordinal);
            if (!esEdicionFormulario)
            {
                vm.IdCorte = 0;
            }

            if (vm.Codigo > 0)
            {
                int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
                var existente = idEmpresaSesion > 0
                    ? _oCorteN.findCorteByCodigoEmpresa(vm.Codigo, idEmpresaSesion, false)
                    : _oCorteN.findCorteByCodigo(vm.Codigo, false);

                if (existente != null && existente.IdCorte != vm.IdCorte)
                {
                    ModelState.AddModelError("Codigo", $"El código ya existe para el producto: {existente.CorteDesc}");
                }
            }

            ValidarModoCorte(vm);

            if (!ModelState.IsValid)
            {
                LoadCombos(vm);
                return View("AddOrEdit", vm);
            }

            int idEmpresaSesionActual = _empresa != null ? _empresa.IdEmpresa : 0;
            bool altaDesdeCatalogoGlobal = false;

            if (vm.IdCorte <= 0 && idEmpresaSesionActual > 0 && vm.Codigo > 0)
            {
                bool codigoExisteEnCatalogoGlobal = ObtenerGestorCatalogoGlobal().findCorteGlobalByCodigo(vm.Codigo, false) != null;
                if (codigoExisteEnCatalogoGlobal)
                {
                    altaDesdeCatalogoGlobal = true;
                }
            }

            var entity = (vm.IdCorte > 0)
                ? _oCorteN.findCorteById(vm.IdCorte, true)
                : new Entidades.Corte();

            if (vm.IdCorte > 0 && entity == null)
                return NotFound();

            bool enCierreStockAntesDeEditar = vm.IdCorte > 0 && entity != null && entity.EnCierreStock;

            if (vm.IdCorte > 0 && entity != null)
            {
                if (entity.IdEmpresa == 0)
                {
                    var productoGlobalBase = entity;
                    altaDesdeCatalogoGlobal = true;
                    vm.IdCorte = 0;
                    entity = ClonarProductoGlobal(productoGlobalBase, vm.Codigo, vm.PrecioKg);
                }
                else if (idEmpresaSesionActual > 0 && entity.IdEmpresa != idEmpresaSesionActual)
                {
                    TempData["FlashError"] = "Solo puede modificar productos de la empresa actual.";
                    return RedirectToAction("Index");
                }
            }

            vm.AlicuotaIva = ObtenerAlicuotaPorcentajeDesdeDT(vm.IdAlicuotaIva);

            MapToEntity(vm, entity);

            entity.IdEmpresa = idEmpresaSesionActual;

            bool esAltaNueva = vm.IdCorte <= 0;

            if (vm.IdCorte <= 0)
            {
                entity.IdCorte = 0;
            }

            if (altaDesdeCatalogoGlobal)
            {
                entity.IdCorte = _oCorteN.InsertarCorteEnEmpresa(entity);
            }
            else
            {
                // Edicion simultanea: solo se guarda si el producto sigue como estaba al abrir la pantalla.
                entity.VersionEsperada = esAltaNueva ? null : Entidades.VersionEdicion.DesdeTexto(vm.VersionEdicion);
                try
                {
                    _oCorteN.addOrEditCorte(entity);
                }
                catch (Contratos.ConflictoEdicionException ex)
                {
                    // Se vuelve a mostrar el formulario con lo que cargo el usuario; la version vieja viaja otra vez.
                    ModelState.AddModelError("", ex.Message);
                    LoadCombos(vm);
                    return View("AddOrEdit", vm);
                }
            }

            int idProductoGuardado = entity.IdCorte;
            if (idProductoGuardado <= 0 && vm.Codigo > 0)
            {
                int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
                var productoGuardado = idEmpresaSesion > 0
                    ? _oCorteN.findCorteByCodigoEmpresa(vm.Codigo, idEmpresaSesion, false)
                    : _oCorteN.findCorteByCodigo(vm.Codigo, false);

                if (productoGuardado != null)
                {
                    idProductoGuardado = productoGuardado.IdCorte;
                }
            }

            if (esAltaNueva && idProductoGuardado > 0)
            {
                _oCortePuntoStockSucursalN.CrearParaTodasLasSucursales(idEmpresaSesionActual, idProductoGuardado, vm.PuntoStock);
            }
            else if (!esAltaNueva && idProductoGuardado > 0 && !enCierreStockAntesDeEditar && entity.EnCierreStock)
            {
                _oCortePuntoStockSucursalN.CrearParaTodasLasSucursales(idEmpresaSesionActual, idProductoGuardado, entity.PuntoStock);
            }

            if (!esAltaNueva)
                QuitarExcepcionesSobrantes(idEmpresaSesionActual, idProductoGuardado, entity);

            // Modo embed (iframe dentro de Compras/Editar): no se redirige a Index; la pagina le avisa
            // al padre con postMessage para que agregue la linea con el producto recien creado.
            if (vm.Embed)
            {
                return View("EmbedGuardado", new WebCore.Models.ProductoEmbedGuardadoVm
                {
                    IdCorte = idProductoGuardado,
                    Codigo = vm.Codigo,
                    Nombre = vm.CorteDesc
                });
            }

            string flujoBase = string.Equals(vm.FlujoBaseContinuo, "edicion", StringComparison.OrdinalIgnoreCase)
                ? "edicion"
                : "alta";

            if (vm.IdCorte <= 0 && vm.CargaContinua)
            {
                TempData["FlashSuccessContinuo"] = $"Se cargó exitosamente el producto \"{vm.CorteDesc}\".";
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Productos";
                TempData["AlertMsg"] = TempData["FlashSuccessContinuo"];
                return RedirectToAction("AddOrEdit", new
                {
                    cargaContinua = true,
                    productoGuardado = true,
                    ultimoProductoContinuoId = idProductoGuardado,
                    flujoBaseContinuo = "alta"
                });
            }

            if (vm.IdCorte > 0 && vm.CargaContinua)
            {
                TempData["FlashSuccessContinuo"] = $"Se guardó el producto \"{vm.CorteDesc}\".";
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Productos";
                TempData["AlertMsg"] = TempData["FlashSuccessContinuo"];

                if (flujoBase == "alta")
                {
                    return RedirectToAction("AddOrEdit", new
                    {
                        cargaContinua = true,
                        productoGuardado = true,
                        ultimoProductoContinuoId = idProductoGuardado,
                        flujoBaseContinuo = "alta"
                    });
                }

                int idRetorno = vm.RetomarProductoId.GetValueOrDefault() > 0
                    ? vm.RetomarProductoId.Value
                    : vm.SiguienteIdEdicion.GetValueOrDefault();

                if (idRetorno > 0)
                {
                    return RedirectToAction("AddOrEdit", new
                    {
                        id = idRetorno,
                        cargaContinua = true,
                        productoGuardado = true,
                        ultimoProductoContinuoId = idProductoGuardado,
                        flujoBaseContinuo = "edicion"
                    });
                }

                TempData["FlashSuccess"] = $"El producto \"{vm.CorteDesc}\" guardó correctamente.";
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Productos";
                TempData["AlertMsg"] = TempData["FlashSuccess"];
                return RedirectToAction("Index");
            }

            TempData["FlashSuccess"] = $"El producto \"{vm.CorteDesc}\" guardó correctamente.";
            TempData["AlertType"] = "success";
            TempData["AlertTitle"] = "Productos";
            TempData["AlertMsg"] = TempData["FlashSuccess"];
            return RedirectToAction("Index");
        }

        // La usa tambien Elaborados/EditarFormula para crear el elaborado sin salir (2026-12-21, formula-producto-nuevo.js).
        // Alta rapida de producto desde el POS (ver docs/DECISIONS.md, feature "codigo de barra
        // inexistente en el POS", 2026-09-12): cuando el cajero escanea/tipea un codigo que no
        // existe, el POS ofrece cargarlo sin salir de la pantalla. A diferencia de Guardar()
        // (pensada para el formulario completo, con RedirectToAction/View), esta accion devuelve
        // JSON y solo cubre el subconjunto minimo de campos del alta express -- reusa los mismos
        // metodos privados de validacion/persistencia que Guardar() (MapToEntity,
        // ObtenerAlicuotaPorcentajeDesdeDT, catalogo global), no los duplica.
        //
        // Viaja como form-urlencoded (no JSON) a proposito: WebCore no tiene
        // AntiforgeryOptions.HeaderName configurado en Program.cs, asi que [ValidateAntiForgeryToken]
        // sobre un body JSON rechazaria siempre con 400. Ademas NormalizarFloatsDesdeRequest lee
        // directo de Request.Form, que tambien exige form-urlencoded.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarRapidoPOS(CorteUpsertVM vm)
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
            {
                return Json(new { ok = false, error = "No tenés permisos para realizar la acción seleccionada." });
            }

            NormalizarFloatsDesdeRequest(vm);

            // Defaults forzados server-side, sin confiar en el cliente: el alta rapida no expone
            // estos campos en su formulario. Habilitado/EnCierreStock arrancan en false en
            // CorteUpsertVM -- el alta completa los fuerza a true via JS en AddOrEdit.cshtml (linea
            // 1756-1760, spoofeable); aca se fijan directo en el controller.
            vm.IdCorte = 0;
            vm.ModoCorte = "Ninguno";
            vm.Habilitado = true;
            vm.EnCierreStock = true;
            vm.PuntoStock = 0;
            vm.Independiente = true;
            vm.Tipo = "Sin asignar";

            if (vm.Codigo > 0)
            {
                int idEmpresaSesionDuplicado = _empresa != null ? _empresa.IdEmpresa : 0;
                var existente = idEmpresaSesionDuplicado > 0
                    ? _oCorteN.findCorteByCodigoEmpresa(vm.Codigo, idEmpresaSesionDuplicado, false)
                    : _oCorteN.findCorteByCodigo(vm.Codigo, false);

                if (existente != null)
                {
                    return Json(new { ok = false, error = $"El código ya existe para el producto: {existente.CorteDesc}" });
                }
            }

            if (!ModelState.IsValid)
            {
                string mensajeError = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return Json(new { ok = false, error = string.IsNullOrWhiteSpace(mensajeError) ? "Datos inválidos." : mensajeError });
            }

            int idEmpresaSesionActual = _empresa != null ? _empresa.IdEmpresa : 0;
            bool altaDesdeCatalogoGlobal = false;

            if (idEmpresaSesionActual > 0 && vm.Codigo > 0)
            {
                altaDesdeCatalogoGlobal = ObtenerGestorCatalogoGlobal().findCorteGlobalByCodigo(vm.Codigo, false) != null;
            }

            try
            {
                vm.AlicuotaIva = ObtenerAlicuotaPorcentajeDesdeDT(vm.IdAlicuotaIva);

                var entity = new Entidades.Corte();
                MapToEntity(vm, entity);
                entity.IdEmpresa = idEmpresaSesionActual;
                entity.IdCorte = 0;

                if (altaDesdeCatalogoGlobal)
                {
                    entity.IdCorte = _oCorteN.InsertarCorteEnEmpresa(entity);
                }
                else
                {
                    _oCorteN.addOrEditCorte(entity);
                }

                int idProductoGuardado = entity.IdCorte;
                if (idProductoGuardado <= 0 && vm.Codigo > 0)
                {
                    var productoGuardado = idEmpresaSesionActual > 0
                        ? _oCorteN.findCorteByCodigoEmpresa(vm.Codigo, idEmpresaSesionActual, false)
                        : _oCorteN.findCorteByCodigo(vm.Codigo, false);

                    if (productoGuardado != null)
                    {
                        idProductoGuardado = productoGuardado.IdCorte;
                    }
                }

                if (idProductoGuardado > 0)
                {
                    _oCortePuntoStockSucursalN.CrearParaTodasLasSucursales(idEmpresaSesionActual, idProductoGuardado, vm.PuntoStock);
                }

                return Json(new
                {
                    ok = true,
                    corte = new
                    {
                        id = idProductoGuardado,
                        nombre = entity.CorteDesc,
                        precioKg = entity.PrecioKg,
                        precioOriginal = entity.PrecioKg,
                        codigo = entity.Codigo.ToString(),
                        pesable = entity.Pesable
                    }
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("GuardarRapidoPOS - no se pudo guardar el producto (codigo {0}): {1}", vm.Codigo, ex);
                return Json(new { ok = false, error = "No se pudo guardar el producto." });
            }
        }

        // Combo de "Tipo de IVA" para el formulario de alta rapida del POS. Reusa el mismo metodo
        // de negocio que ya usan LoadCombos() y ObtenerAlicuotaPorcentajeDesdeDT() -- no hay una
        // lista fija de valores, la carga cada empresa vía la tabla alicuotasiva.
        [HttpGet]
        public JsonResult ObtenerAlicuotasIva()
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
            {
                return Json(new { ok = false, alicuotas = new object[0] });
            }

            DataTable dt = _oCorteN.obtenerAlicuotasIva(false);
            var lista = new List<object>();

            if (dt != null)
            {
                foreach (DataRow r in dt.Rows)
                {
                    lista.Add(new { value = ToInt(r["idIva"]), text = ToStr(r["iva"]) });
                }
            }

            return Json(new { ok = true, alicuotas = lista });
        }

        // Menor codigo libre (>= 1) de la empresa, para el boton "+ Nuevo" de Elaborados/EditarFormula (2026-12-21). Es solo
        // una sugerencia: el codigo repetido lo rechaza GuardarRapidoPOS al guardar.
        [HttpGet]
        public JsonResult ObtenerCodigoLibre()
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
            {
                return Json(new { ok = false });
            }

            var codigosUsados = new HashSet<long>(ObtenerProductosEmpresaSesionActual().Select(p => p.Codigo));
            return Json(new { ok = true, codigo = SugerirCodigoLibre(codigosUsados, 1) });
        }

        private void ValidarModoCorte(CorteUpsertVM vm)
        {
            vm.ModoCorte = (vm.ModoCorte ?? "Ninguno").Trim();

            if (vm.ModoCorte != "Ninguno" && vm.ModoCorte != "CorteMaestro" && vm.ModoCorte != "Presentacion")
            {
                ModelState.AddModelError(nameof(vm.ModoCorte), "Modo inválido.");
                return;
            }

            if (vm.ModoCorte == "Ninguno")
                return;

            if (!vm.IdCorteMaestro.HasValue || vm.IdCorteMaestro.Value <= 0)
                ModelState.AddModelError("", "Seleccioná un corte maestro.");

            if (vm.ModoCorte == "CorteMaestro")
            {
                if (vm.Porcentaje <= 0) ModelState.AddModelError("", "El porcentaje debe ser mayor a 0.");
                if (vm.PorcentajeHueso < 0) ModelState.AddModelError("", "El desperdicio no puede ser negativo.");
                // Desde 100 el dato se lee como presentacion (Entidades.Corte.EsPresentacion).
                if (vm.PorcentajeHueso >= 100) ModelState.AddModelError("", "El desperdicio tiene que ser menor a 100.");
            }

            if (vm.ModoCorte == "Presentacion")
            {
                if (vm.Porcentaje <= 0) ModelState.AddModelError("", "La presentación (unidades) debe ser un número mayor o igual a 1.");
            }
        }

        private void NormalizarFloatsDesdeRequest(CorteUpsertVM vm)
        {
            TrySetFloatFromRequest("PrecioKg", v => vm.PrecioKg = v, "Precio Kg");
            TrySetFloatFromRequest("Promedio", v => vm.Promedio = v, "Promedio");
            TrySetFloatFromRequest("Porcentaje", v => vm.Porcentaje = v, "Porcentaje");
            TrySetFloatFromRequest("PorcentajeHueso", v => vm.PorcentajeHueso = v, "Desperdicio");
        }

        private void TrySetFloatFromRequest(string key, Action<float> setter, string label)
        {
            var raw = (Request.Form[key].ToString() ?? string.Empty).Trim();

            if (string.IsNullOrWhiteSpace(raw))
            {
                ModelState.Remove(key);
                return;
            }

            var normalized = raw.Replace(",", ".");

            float valor;
            bool ok = float.TryParse(
                normalized,
                NumberStyles.Float | NumberStyles.AllowThousands,
                CultureInfo.InvariantCulture,
                out valor);

            if (!ok)
            {
                ModelState.AddModelError(key, $"{label} tiene un formato numérico inválido.");
                return;
            }

            setter(valor);
            ModelState.Remove(key);
        }

        private CorteUpsertVM BuildVM(Entidades.Corte e)
        {
            var vm = new CorteUpsertVM();

            vm.IdCorte = e.IdCorte;
            vm.VersionEdicion = Entidades.VersionEdicion.Texto(e.Actualizado);
            vm.Codigo = e.Codigo;
            vm.CorteDesc = e.CorteDesc;
            vm.PrecioKg = e.PrecioKg;
            vm.Tipo = e.Tipo;

            vm.Pesable = e.Pesable;
            vm.Promedio = e.Promedio;

            vm.IdAlicuotaIva = e.IdAlicuotaIva;
            vm.AlicuotaIva = e.AlicuotaIva;

            vm.PuntoStock = e.PuntoStock;
            vm.EnCierreStock = e.EnCierreStock;
            vm.Habilitado = e.Habilitado;
            vm.IngresoRapidoEmbutido = e.IngresoRapidoEmbutido;

            vm.Nivel = e.Nivel;

            vm.MarcaNombre = e.MarcaNombre;
            vm.IdMarca = (e.Marca != null) ? (int?)GetIdPersonaReflection(e.Marca) : null;

            vm.Independiente = (e.Independiente == 1);

            if (e.CorteMaestro != null && e.CorteMaestro.IdCorte > 0)
            {
                vm.IdCorteMaestro = e.CorteMaestro.IdCorte;
                vm.CorteMaestroNombre = e.CorteMaestro.CorteDesc;

                vm.Porcentaje = e.Porcentaje;
                vm.PorcentajeHueso = e.PorcentajeHueso;

                if (e.Presentacion)
                {
                    vm.ModoCorte = "Presentacion";
                    vm.PresentacionUnidades = e.getCantPresentacion(e.PorcentajeHueso);
                }
                else
                {
                    vm.ModoCorte = "CorteMaestro";
                }
            }
            else
            {
                vm.ModoCorte = "Ninguno";
                vm.IdCorteMaestro = null;
                vm.CorteMaestroNombre = "";
                vm.Porcentaje = 0;
                vm.PorcentajeHueso = 0;
                vm.PresentacionUnidades = null;
            }

            if (vm.IdCorte == 0)
                vm.Independiente = true;

            return vm;
        }

        private void MapToEntity(CorteUpsertVM vm, Entidades.Corte e)
        {
            e.Codigo = vm.Codigo;
            e.CorteDesc = vm.CorteDesc;
            e.PrecioKg = vm.PrecioKg;
            e.Tipo = vm.Tipo;

            e.Pesable = vm.Pesable;
            e.Promedio = vm.Promedio;

            e.IdAlicuotaIva = vm.IdAlicuotaIva;
            e.AlicuotaIva = vm.AlicuotaIva;

            e.PuntoStock = vm.PuntoStock;
            e.EnCierreStock = vm.EnCierreStock;
            e.Habilitado = vm.Habilitado;
            e.IngresoRapidoEmbutido = vm.IngresoRapidoEmbutido;

            e.Independiente = vm.Independiente ? 1 : 0;

            if (vm.IdMarca.HasValue && vm.IdMarca.Value > 0)
            {
                var p = new Entidades.Persona();
                SetIdPersonaReflection(p, vm.IdMarca.Value);
                e.Marca = p;
            }
            else
            {
                e.Marca = null;
            }

            vm.ModoCorte = (vm.ModoCorte ?? "Ninguno").Trim();

            if (vm.ModoCorte == "Ninguno")
            {
                e.CorteMaestro = null;
                e.Presentacion = false;
                e.Porcentaje = 0;
                e.PorcentajeHueso = 0;
            }
            else
            {
                if (!vm.IdCorteMaestro.HasValue || vm.IdCorteMaestro.Value <= 0)
                    throw new Exception("Falta seleccionar corte maestro.");

                var cm = new Entidades.Corte();
                cm.IdCorte = vm.IdCorteMaestro.Value;
                e.CorteMaestro = cm;

                if (vm.ModoCorte == "CorteMaestro")
                {
                    e.Presentacion = false;
                    e.Porcentaje = vm.Porcentaje;
                    e.PorcentajeHueso = vm.PorcentajeHueso;
                }
                else
                {
                    e.Presentacion = true;
                    e.Porcentaje = vm.PresentacionUnidades ?? 0;
                    e.PorcentajeHueso = 0;
                }
            }

            Entidades.LugarDelStock.Aplicar(e);

            if (vm.IdCorte == 0 && e.Creado == default(DateTime))
                e.Creado = DateTime.Now;

            e.Actualizado = DateTime.Now;
            // Usuario de la modificacion: se muestra en el detalle del Index (corte.actualizadopor).
            e.ActualizadoPorId = _sesion.UsuarioActual != null && _sesion.UsuarioActual.Id > 0 ? _sesion.UsuarioActual.Id : (int?)null;
        }

        private int GetIdPersonaReflection(object persona)
        {
            if (persona == null) return 0;
            var t = persona.GetType();

            var p1 = t.GetProperty("IdPersona", BindingFlags.Public | BindingFlags.Instance);
            if (p1 != null) return Convert.ToInt32(p1.GetValue(persona, null) ?? 0);

            var p2 = t.GetProperty("idPersona", BindingFlags.Public | BindingFlags.Instance);
            if (p2 != null) return Convert.ToInt32(p2.GetValue(persona, null) ?? 0);

            var f1 = t.GetField("IdPersona", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f1 != null) return Convert.ToInt32(f1.GetValue(persona) ?? 0);

            var f2 = t.GetField("idPersona", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f2 != null) return Convert.ToInt32(f2.GetValue(persona) ?? 0);

            return 0;
        }

        private void SetIdPersonaReflection(object persona, int id)
        {
            if (persona == null) return;
            var t = persona.GetType();

            var p1 = t.GetProperty("IdPersona", BindingFlags.Public | BindingFlags.Instance);
            if (p1 != null && p1.CanWrite) { p1.SetValue(persona, id, null); return; }

            var p2 = t.GetProperty("idPersona", BindingFlags.Public | BindingFlags.Instance);
            if (p2 != null && p2.CanWrite) { p2.SetValue(persona, id, null); return; }

            var f1 = t.GetField("IdPersona", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f1 != null) { f1.SetValue(persona, id); return; }

            var f2 = t.GetField("idPersona", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f2 != null) { f2.SetValue(persona, id); return; }
        }

        private static Entidades.Corte ClonarProductoGlobal(Entidades.Corte global, long codigoDestino, float precioDestino)
        {
            var nuevo = new Entidades.Corte
            {
                IdCorte = 0,
                Codigo = codigoDestino,
                CorteDesc = global.CorteDesc,
                Tipo = global.Tipo,
                Pesable = global.Pesable,
                Promedio = global.Promedio,
                IdAlicuotaIva = global.IdAlicuotaIva,
                AlicuotaIva = global.AlicuotaIva,
                PuntoStock = global.PuntoStock,
                EnCierreStock = global.EnCierreStock,
                Habilitado = global.Habilitado,
                IngresoRapidoEmbutido = global.IngresoRapidoEmbutido,
                Independiente = global.Independiente,
                Porcentaje = global.Porcentaje,
                PorcentajeHueso = global.PorcentajeHueso,
                DesvioEstandar = global.DesvioEstandar,
                PrecioKg = precioDestino,
                PrecioKgReferencia = precioDestino,
                Presentacion = global.Presentacion,
                Nivel = global != null ? global.Nivel : 0
            };

            if (global.CorteMaestro != null && global.CorteMaestro.IdCorte > 0)
            {
                nuevo.CorteMaestro = new Entidades.Corte
                {
                    IdCorte = global.CorteMaestro.IdCorte,
                    CorteDesc = global.CorteMaestro.CorteDesc
                };
            }

            Entidades.LugarDelStock.Aplicar(nuevo);
            return nuevo;
        }

        [HttpGet]
        public JsonResult FindCorteByCodigo(long? codigo, int? idExcluir = null)
        {
            if (!codigo.HasValue || codigo.Value <= 0)
            {
                return Json(new { existe = false });
            }

            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
            var corte = idEmpresaSesion > 0
                ? _oCorteN.findCorteByCodigoEmpresa(codigo.Value, idEmpresaSesion, false)
                : _oCorteN.findCorteByCodigo(codigo.Value, false);

            if (corte == null)
            {
                return Json(new { existe = false });
            }

            int idExc = idExcluir.GetValueOrDefault();
            if (idExc > 0 && corte.IdCorte == idExc)
            {
                return Json(new
                {
                    existe = false,
                    mismoRegistro = true,
                    id = corte.IdCorte,
                    nombre = corte.CorteDesc
                });
            }

            return Json(new
            {
                existe = true,
                id = corte.IdCorte,
                nombre = corte.CorteDesc,
                descripcion = corte.CorteDesc,
                precio = corte.PrecioKg
            });
        }

        private static bool EsCodigoEanValido(string codigoBarra)
        {
            var limpio = Regex.Replace(codigoBarra ?? "", @"[^\d]", "");
            if (limpio.Length == 8) return EsCodigoEan8Valido(limpio);
            if (limpio.Length == 13) return EsCodigoEan13Valido(limpio);
            return false;
        }

        private static bool EsCodigoEan13Valido(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo) || !Regex.IsMatch(codigo, @"^\d{13}$"))
                return false;

            int suma = 0;
            for (int i = 0; i < 12; i++)
            {
                int digito = codigo[i] - '0';
                suma += (i % 2 == 0) ? digito : digito * 3;
            }

            int control = (10 - (suma % 10)) % 10;
            return control == (codigo[12] - '0');
        }

        private static bool EsCodigoEan8Valido(string codigo)
        {
            if (string.IsNullOrWhiteSpace(codigo) || !Regex.IsMatch(codigo, @"^\d{8}$"))
                return false;

            int suma = 0;
            for (int i = 0; i < 7; i++)
            {
                int digito = codigo[i] - '0';
                suma += (i % 2 == 0) ? digito * 3 : digito;
            }

            int control = (10 - (suma % 10)) % 10;
            return control == (codigo[7] - '0');
        }

        private static long NormalizarCodigoBarra(string codigoBarra)
        {
            var limpio = Regex.Replace(codigoBarra ?? "", @"[^\d]", "");
            long codigo;
            return long.TryParse(limpio, out codigo) ? codigo : 0L;
        }

        [HttpGet]
        public JsonResult BuscarProductoGlobalParaAlta(string codigoBarra)
        {
            if (!EsCodigoEanValido(codigoBarra))
                return Json(new { ok = false, mensaje = "Solo se autocompleta con EAN-8 o EAN-13 válidos." });

            long codigo = NormalizarCodigoBarra(codigoBarra);
            if (codigo <= 0)
                return Json(new { ok = false, mensaje = "Ingrese un código de barra válido." });

            var global = ObtenerGestorCatalogoGlobal().findCorteGlobalByCodigo(codigo, true);
            if (global == null)
                return Json(new { ok = false, mensaje = "No existe un producto global para ese código." });

            string modoCorte = "Ninguno";
            if (global.Presentacion)
                modoCorte = "Presentacion";
            else if (global.CorteMaestro != null && global.CorteMaestro.IdCorte > 0)
                modoCorte = "CorteMaestro";

            return Json(new
            {
                ok = true,
                producto = new
                {
                    idCorte = 0,
                    idEmpresa = (int?)null,
                    codigo = global.Codigo,
                    descripcion = global.CorteDesc,
                    precioKg = global.PrecioKg,
                    tipo = global.Tipo,
                    idAlicuotaIva = global.IdAlicuotaIva,
                    idMarca = global.Marca != null ? global.Marca.IdPersona : 0,
                    marcaNombre = global.MarcaNombre ?? (global.Marca != null ? global.Marca.RazonSocial : ""),
                    pesable = global.Pesable,
                    habilitado = global.Habilitado,
                    ingresoRapidoEmbutido = global.IngresoRapidoEmbutido,
                    enCierreStock = global.EnCierreStock,
                    puntoStock = global.PuntoStock,
                    promedio = global.Promedio,
                    modoCorte = modoCorte,
                    idCorteMaestro = global.CorteMaestro != null ? global.CorteMaestro.IdCorte : 0,
                    corteMaestroNombre = global.CorteMaestro != null ? global.CorteMaestro.CorteDesc : "",
                    porcentaje = global.Porcentaje,
                    porcentajeHueso = global.PorcentajeHueso,
                    independiente = global.Independiente == 1,
                    presentacionUnidades = global.Presentacion ? global.getCantPresentacion(global.PorcentajeHueso) : (float?)null
                }
            });
        }

        [HttpGet]
        public JsonResult ListarProductos(string q = "")
        {
            try
            {
                int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
                var productos = idEmpresaSesion > 0
                    ? (_oCorteN.ObtenerCortesPorEmpresa(idEmpresaSesion, false) ?? new List<Entidades.Corte>())
                    : (_oCorteN.findAllCortes(false, 0) ?? new List<Entidades.Corte>());

                productos = productos.Where(p => p != null && p.codigo >= 0).ToList();

                if (!string.IsNullOrWhiteSpace(q))
                {
                    q = q.Trim();
                    // El codigo es bigint: un EAN-13 con 0 inicial esta guardado sin ese 0, asi que
                    // tambien se busca por el texto sin ceros a la izquierda (aditivo).
                    string qSinCeros = Contratos.CodigoProducto.SinCerosIzquierda(q);
                    productos = productos
                        .Where(p =>
                            (!string.IsNullOrEmpty(p.corte) && p.corte.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) ||
                            p.codigo.ToString().IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                            p.codigo.ToString().IndexOf(qSinCeros, StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList();
                }

                var resultado = productos
                    .Select(p => new
                    {
                        id = p.IdCorte,
                        codigo = p.codigo.ToString(),
                        nombre = p.corte,
                        precio = p.precioKg
                    })
                    .Take(200)
                    .ToList();

                return Json(resultado);
            }
            catch (Exception)
            {
                return Json(new List<object>());
            }
        }

        [HttpGet]
        public JsonResult BuscarMarca(string q = "")
        {
            q = (q ?? "").Trim();
            var dt = _oPersonaN.buscarPersona(q, true);

            var list = new List<object>();

            foreach (DataRow row in dt.Rows)
            {
                list.Add(new
                {
                    id = Convert.ToInt32(row["idPersona"]),
                    nombre = Convert.ToString(row["Marca"])
                });
            }

            return Json(list);
        }

        private async Task<string> RenderPartialViewToStringAsync(string viewName, object model)
        {
            ViewData.Model = model;

            using (var sw = new StringWriter())
            {
                ViewEngineResult viewResult = _viewEngine.FindView(ControllerContext, viewName, isMainPage: false);
                if (viewResult.View == null)
                    throw new InvalidOperationException("No se encontró la vista parcial '" + viewName + "'.");

                var viewContext = new ViewContext(
                    ControllerContext,
                    viewResult.View,
                    ViewData,
                    new TempDataDictionary(HttpContext, _tempDataProvider),
                    sw,
                    new HtmlHelperOptions());

                await viewResult.View.RenderAsync(viewContext);
                return sw.ToString();
            }
        }

        public IActionResult Tipos(string buscar = "")
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) --
            // revierte la exclusion deliberada de una ronda anterior (pedido explicito del
            // usuario). Port literal de Web/Controllers/ProductosController.cs:1618-1622.
            if (!_oUsuarioN.tienePermiso(_sesion.UsuarioActual, Entidades.Permisos.Producto.VerTiposProducto, DateTime.Today, -1))
            {
                TempData["FlashError"] = "No tenés permisos para ver tipos de producto.";
                return RedirectToAction("Index");
            }

            ViewBag.BuscarTipoProducto = (buscar ?? "").Trim();
            ViewBag.PuedeEditarTiposProducto = _oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto);

            DataTable dt = _oCorteN.obtenerTiposProductoGrillaEmpresa((buscar ?? "").Trim()) ?? new DataTable();
            return View(dt);
        }

        [HttpGet]
        public async Task<IActionResult> TipoProductoModal(string tipo = "")
        {
            try
            {
                // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
                // Web/Controllers/ProductosController.cs:1698-1699.
                if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                    return Content("<div class='alert alert-danger mb-0'>No tenés permisos para administrar tipos de producto.</div>", "text/html");

                bool esEdicion = !string.IsNullOrWhiteSpace(tipo);
                var model = new TipoProductoEditVm
                {
                    TipoOriginal = "",
                    Tipo = "",
                    Orden = 100,
                    Reservado = false
                };

                if (esEdicion)
                {
                    var row = BuscarTipoProductoRow(tipo);
                    if (row == null)
                        return Content("<div class='alert alert-danger mb-0'>No se encontró el tipo de producto seleccionado.</div>", "text/html");

                    model.TipoOriginal = Convert.ToString(row["tipo"]);
                    model.Tipo = Convert.ToString(row["tipo"]);
                    model.Orden = row["orden"] != DBNull.Value ? Convert.ToInt32(row["orden"]) : 100;
                    model.Reservado = row.Table.Columns.Contains("Reservado")
                        && row["Reservado"] != DBNull.Value
                        && Convert.ToBoolean(row["Reservado"]);
                }

                string html = await RenderPartialViewToStringAsync("_AddOrEditTipoProducto", model);
                return Content(html, "text/html");
            }
            catch (Exception ex)
            {
                string detalle = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return Content("<div class='alert alert-danger mb-0'>No se pudo abrir el formulario: " + System.Net.WebUtility.HtmlEncode(detalle) + "</div>", "text/html");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GuardarTipoProducto(TipoProductoEditVm model)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:1737-1738.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return Json(new { success = false, message = "No tenés permisos para administrar tipos de producto." });

            string tipo = (model != null ? model.Tipo : null) ?? "";
            string tipoOriginal = (model != null ? model.TipoOriginal : null) ?? "";
            tipo = tipo.Trim();
            tipoOriginal = tipoOriginal.Trim();
            bool esInsert = string.IsNullOrWhiteSpace(tipoOriginal);

            if (string.IsNullOrWhiteSpace(tipo))
                return Json(new { success = false, message = "El campo Tipo no puede ser vacío." });

            if (model == null || model.Orden <= 0)
                return Json(new { success = false, message = "El campo Orden debe ser un número entero mayor a cero." });

            if (!esInsert)
            {
                var row = BuscarTipoProductoRow(tipoOriginal);
                if (row == null)
                    return Json(new { success = false, message = "No se encontró el tipo de producto seleccionado." });

                bool reservado = row.Table.Columns.Contains("Reservado")
                    && row["Reservado"] != DBNull.Value
                    && Convert.ToBoolean(row["Reservado"]);

                if (reservado)
                    return Json(new { success = false, message = "El tipo seleccionado es reservado por el sistema y no puede ser modificado." });
            }

            string mensaje = _oCorteN.addOrEditTipoProducto(tipo, model.Orden.ToString(CultureInfo.InvariantCulture), esInsert, tipoOriginal);
            if (!string.IsNullOrWhiteSpace(mensaje))
                return Json(new { success = false, message = mensaje });

            return Json(new
            {
                success = true,
                message = esInsert ? "El tipo de producto se registró correctamente." : "El tipo de producto se actualizó correctamente."
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult EliminarTipoProducto(string tipo)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:1789-1790.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return Json(new { success = false, message = "No tenés permisos para eliminar tipos de producto." });

            tipo = (tipo ?? "").Trim();
            if (string.IsNullOrWhiteSpace(tipo))
                return Json(new { success = false, message = "No se encontró el tipo de producto seleccionado." });

            var row = BuscarTipoProductoRow(tipo);
            if (row == null)
                return Json(new { success = false, message = "No se encontró el tipo de producto seleccionado." });

            bool reservado = row.Table.Columns.Contains("Reservado")
                && row["Reservado"] != DBNull.Value
                && Convert.ToBoolean(row["Reservado"]);

            if (reservado)
                return Json(new { success = false, message = "El tipo seleccionado es reservado por el sistema y no puede eliminarse." });

            // Con productos no se elimina: se avisa (enUso) para que la pantalla abra la lista de reasignacion
            // (ReasignarTipoModal). El chequeo del repositorio de abajo queda como red de seguridad.
            int enUso = ObtenerProductosDeEmpresa().Count(x => MismoNombre(x.Tipo, tipo));
            if (enUso > 0)
                return Json(new { success = false, enUso = true, cantidad = enUso, message = "El tipo tiene " + enUso + " producto(s)." });

            string mensaje = _oCorteN.eliminarTipoProducto(tipo);
            if (!string.IsNullOrWhiteSpace(mensaje))
                return Json(new { success = false, message = mensaje });

            return Json(new { success = true, message = "El tipo de producto se eliminó correctamente." });
        }

        // ===== Reasignacion en lote de tipo / marca (2026-10-22, ver docs/DECISIONS.md) =====

        // Todos los productos de la empresa (mismo listado que usa Index). El tipo/marca "en uso" se decide sobre esto.
        private List<Entidades.Corte> ObtenerProductosDeEmpresa()
        {
            return (_oCorteN.ObtenerCortesListado(_empresa != null ? _empresa.IdEmpresa : 0, 0) ?? new List<Entidades.Corte>())
                .Where(x => x != null)
                .ToList();
        }

        private static bool MismoNombre(string a, string b)
        {
            return string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        }

        // Cambios que manda la pantalla como JSON (sin el tope de 1024 elementos del model binder de colecciones).
        // Un JSON ilegible se trata como lista vacia: no se cambia nada.
        private static List<ReasignacionCambioVm> LeerCambiosReasignacion(string cambiosJson)
        {
            if (string.IsNullOrWhiteSpace(cambiosJson))
                return new List<ReasignacionCambioVm>();

            try
            {
                var opciones = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                return System.Text.Json.JsonSerializer.Deserialize<List<ReasignacionCambioVm>>(cambiosJson, opciones)
                    ?? new List<ReasignacionCambioVm>();
            }
            catch (System.Text.Json.JsonException ex)
            {
                System.Diagnostics.Trace.TraceError("Reasignacion de productos - JSON de cambios invalido: {0}", ex);
                return new List<ReasignacionCambioVm>();
            }
        }

        // Tipos a los que se puede pasar un producto: los de la empresa y los reservados, menos el que se elimina.
        private List<string> ObtenerTiposDestino(string tipoOrigen)
        {
            DataTable dt = _oCorteN.obtenerTiposProductoGrillaEmpresa("") ?? new DataTable();
            return dt.AsEnumerable()
                .Select(row => (Convert.ToString(row["tipo"]) ?? "").Trim())
                .Where(t => t.Length > 0 && !MismoNombre(t, tipoOrigen))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        [HttpGet]
        public async Task<IActionResult> ReasignarTipoModal(string tipo = "")
        {
            try
            {
                if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                    return Content("<div class='alert alert-danger mb-0'>No tenés permisos para administrar tipos de producto.</div>", "text/html");

                var row = BuscarTipoProductoRow(tipo);
                if (row == null)
                    return Content("<div class='alert alert-danger mb-0'>No se encontró el tipo de producto seleccionado.</div>", "text/html");

                string origen = (Convert.ToString(row["tipo"]) ?? "").Trim();

                var model = new ReasignarProductosVm
                {
                    Campo = "Tipo",
                    OrigenTexto = origen,
                    OrigenValor = origen,
                    UrlGuardar = Url.Action("GuardarReasignacionTipo", "Productos") ?? "",
                    Items = ObtenerProductosDeEmpresa()
                        .Where(x => MismoNombre(x.Tipo, origen))
                        .OrderBy(x => x.Codigo)
                        .Select(x => new ReasignarProductoItemVm { IdCorte = x.IdCorte, Codigo = x.Codigo, Producto = x.CorteDesc ?? "", Actual = x.Tipo ?? "" })
                        .ToList(),
                    Opciones = ObtenerTiposDestino(origen)
                        .Select(t => new SelectListItem { Value = t, Text = t })
                        .ToList()
                };

                string html = await RenderPartialViewToStringAsync("_ReasignarProductosModal", model);
                return Content(html, "text/html");
            }
            catch (Exception ex)
            {
                string detalle = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return Content("<div class='alert alert-danger mb-0'>No se pudo abrir la lista de productos: " + System.Net.WebUtility.HtmlEncode(detalle) + "</div>", "text/html");
            }
        }

        // Guarda la reasignacion de tipo de los productos de la lista. Una fila se rechaza (y se cuenta) si el destino no existe,
        // es el mismo tipo, o si el producto ya no tiene el tipo de origen (lo cambio otra sesion mientras el modal estaba abierto).
        // Si despues de guardar no queda ningun producto con el tipo y no es reservado, se elimina en el mismo paso.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GuardarReasignacionTipo(string origen, string cambiosJson)
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return Json(new { success = false, message = "No tenés permisos para administrar tipos de producto." });

            var filaOrigen = BuscarTipoProductoRow(origen);
            if (filaOrigen == null)
                return Json(new { success = false, message = "No se encontró el tipo de producto seleccionado." });

            string tipoOrigen = (Convert.ToString(filaOrigen["tipo"]) ?? "").Trim();
            bool reservado = filaOrigen.Table.Columns.Contains("Reservado")
                && filaOrigen["Reservado"] != DBNull.Value
                && Convert.ToBoolean(filaOrigen["Reservado"]);

            var destinosValidos = ObtenerTiposDestino(tipoOrigen);
            var productos = ObtenerProductosDeEmpresa();
            var productosPorId = productos.GroupBy(x => x.IdCorte).ToDictionary(g => g.Key, g => g.First());

            var aplicar = new List<KeyValuePair<int, string>>();
            int rechazados = 0;

            foreach (var cambio in LeerCambiosReasignacion(cambiosJson).GroupBy(c => c.IdCorte).Select(g => g.Last()))
            {
                string nuevo = (cambio.Nuevo ?? "").Trim();
                if (nuevo.Length == 0) continue; // sin seleccion: no se toca

                string destino = destinosValidos.FirstOrDefault(t => MismoNombre(t, nuevo));
                if (destino == null
                    || !productosPorId.TryGetValue(cambio.IdCorte, out var producto)
                    || !MismoNombre(producto.Tipo, tipoOrigen))
                {
                    rechazados++;
                    continue;
                }

                aplicar.Add(new KeyValuePair<int, string>(cambio.IdCorte, destino));
            }

            if (aplicar.Count > 0)
                _oCorteN.reasignarTipoCortes(aplicar, _sesion.UsuarioActual != null && _sesion.UsuarioActual.Id > 0 ? _sesion.UsuarioActual.Id : (int?)null);

            int quedan = productos.Count(x => MismoNombre(x.Tipo, tipoOrigen)) - aplicar.Count;
            bool eliminado = false;
            string avisoEliminar = "";

            if (quedan <= 0 && !reservado)
            {
                string mensajeEliminar = _oCorteN.eliminarTipoProducto(tipoOrigen);
                if (string.IsNullOrWhiteSpace(mensajeEliminar))
                    eliminado = true;
                else
                    avisoEliminar = " No se pudo eliminar el tipo: " + mensajeEliminar;
            }

            string mensaje = aplicar.Count + " producto(s) pasaron a otro tipo.";
            if (rechazados > 0) mensaje += " " + rechazados + " no se cambiaron (cambió el producto o el destino no es válido).";
            if (eliminado) mensaje += " El tipo \"" + tipoOrigen + "\" se eliminó.";
            else if (quedan > 0) mensaje += " Quedan " + quedan + " producto(s) con el tipo \"" + tipoOrigen + "\"; el tipo no se eliminó.";
            mensaje += avisoEliminar;

            return Json(new { success = true, actualizados = aplicar.Count, rechazados, quedan = Math.Max(quedan, 0), eliminado, message = mensaje });
        }

        private DataRow BuscarTipoProductoRow(string tipo)
        {
            tipo = (tipo ?? "").Trim();
            if (string.IsNullOrWhiteSpace(tipo))
                return null;

            DataTable dt = _oCorteN.obtenerTiposProductoGrillaEmpresa("") ?? new DataTable();
            return dt.AsEnumerable().FirstOrDefault(row =>
                string.Equals(Convert.ToString(row["tipo"]) ?? "", tipo, StringComparison.OrdinalIgnoreCase));
        }

        public IActionResult Marcas(string buscar = "")
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) --
            // revierte la exclusion deliberada de una ronda anterior (pedido explicito del
            // usuario). Port literal de Web/Controllers/ProductosController.cs:1816-1824. De
            // paso se reemplaza el stub "UsuarioAdmin = true" por el valor real -- con el stub,
            // GuardarMarca dejaba modificar el nombre de cualquier marca existente a un usuario
            // no-administrador (el chequeo "solo administradores" nunca se disparaba).
            if (!_oUsuarioN.tienePermiso(_sesion.UsuarioActual, Entidades.Permisos.Producto.VerCortes, DateTime.Today, -1))
            {
                TempData["FlashError"] = "No tenés permisos para ver marcas.";
                return RedirectToAction("Index");
            }

            ViewBag.BuscarMarcaAdmin = (buscar ?? "").Trim();
            ViewBag.PuedeCrearMarca = _oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte);
            ViewBag.UsuarioAdmin = _sesion.UsuarioActual.Admin;

            DataTable dt = _oPersonaN.buscarPersona((buscar ?? "").Trim(), true) ?? new DataTable();
            return View(dt);
        }

        [HttpGet]
        public async Task<IActionResult> MarcaModal(int idPersona = 0)
        {
            try
            {
                // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
                // Web/Controllers/ProductosController.cs:1835-1836.
                if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                    return Content("<div class='alert alert-danger mb-0'>No tenés permisos para administrar marcas.</div>", "text/html");

                bool esAdministrador = _sesion.UsuarioActual.Admin;

                var model = new MarcaEditVm
                {
                    IdPersona = 0,
                    RazonSocial = "",
                    OtrosDatos = "",
                    IdPropietario = null,
                    PropietarioNombre = "",
                    EsAdministrador = esAdministrador,
                    SoloLecturaNombre = false
                };

                if (idPersona > 0)
                {
                    var marca = _oPersonaN.findById(idPersona);
                    if (marca == null || marca.IdPersona <= 0 || !marca.Marca)
                        return Content("<div class='alert alert-danger mb-0'>No se encontró la marca seleccionada.</div>", "text/html");

                    model.IdPersona = marca.IdPersona;
                    model.RazonSocial = marca.RazonSocial ?? "";
                    model.OtrosDatos = marca.OtrosDatos ?? "";
                    model.IdPropietario = marca.Propietario != null && marca.Propietario.IdPersona > 0
                        ? (int?)marca.Propietario.IdPersona
                        : (marca.IdPropietario.HasValue && marca.IdPropietario.Value > 0 ? marca.IdPropietario : null);
                    model.PropietarioNombre = marca.Propietario != null ? (marca.Propietario.RazonSocial ?? "") : "";
                    model.SoloLecturaNombre = !esAdministrador;
                }

                string html = await RenderPartialViewToStringAsync("_AddOrEditMarca", model);
                return Content(html, "text/html");
            }
            catch (Exception ex)
            {
                string detalle = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return Content("<div class='alert alert-danger mb-0'>No se pudo abrir el formulario: " + System.Net.WebUtility.HtmlEncode(detalle) + "</div>", "text/html");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GuardarMarca(MarcaEditVm model)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:1882-1883.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { success = false, message = "No tenés permisos para administrar marcas." });

            bool esAdministrador = _sesion.UsuarioActual.Admin;
            bool esInsert = model == null || model.IdPersona <= 0;

            if (model == null)
                return Json(new { success = false, message = "No se pudo procesar la marca." });

            model.RazonSocial = (model.RazonSocial ?? "").Trim();
            model.OtrosDatos = (model.OtrosDatos ?? "").Trim();

            if (string.IsNullOrWhiteSpace(model.RazonSocial))
                return Json(new { success = false, message = "El campo Nombre Marca no puede estar vacío." });

            Entidades.Persona marca = esInsert ? new Entidades.Persona() : _oPersonaN.findById(model.IdPersona);
            if (!esInsert && (marca == null || marca.IdPersona <= 0 || !marca.Marca))
                return Json(new { success = false, message = "No se encontró la marca seleccionada." });

            if (!esInsert && !esAdministrador)
            {
                string nombreActual = (marca.RazonSocial ?? "").Trim();
                if (!string.Equals(nombreActual, model.RazonSocial, StringComparison.OrdinalIgnoreCase))
                {
                    return Json(new
                    {
                        success = false,
                        message = "Solo los administradores pueden modificar el nombre de una marca existente."
                    });
                }
            }

            string advertencia = ConstruirAdvertenciaMarcasParecidas(model.RazonSocial, model.IdPersona);
            if (!string.IsNullOrWhiteSpace(advertencia) && !model.ConfirmarMarcasParecidas)
            {
                return Json(new
                {
                    success = false,
                    requiresConfirm = true,
                    message = advertencia
                });
            }

            marca.RazonSocial = model.RazonSocial;
            marca.Identificacion = model.RazonSocial;
            marca.Marca = true;
            marca.OtrosDatos = model.OtrosDatos;
            marca.Propietario = null;
            marca.IdPropietario = null;

            if (model.IdPropietario.HasValue && model.IdPropietario.Value > 0)
            {
                var propietario = _oPersonaN.findById(model.IdPropietario.Value);
                if (propietario == null || propietario.IdPersona <= 0)
                    return Json(new { success = false, message = "No se encontró la persona seleccionada como propietaria." });

                marca.Propietario = propietario;
                marca.IdPropietario = propietario.IdPersona;
            }

            _oPersonaN.addOrEditPersona(marca);

            return Json(new
            {
                success = true,
                message = esInsert ? "La marca se guardó correctamente." : "La marca se actualizó correctamente."
            });
        }

        // ===== Eliminar marca y reasignar sus productos (2026-10-22, ver docs/DECISIONS.md) =====
        // Mismo permiso que crear/modificar marcas (Producto.NuevoCorte).

        private static bool EsDeMarca(Entidades.Corte producto, int idMarca)
        {
            return producto.Marca != null && producto.Marca.IdPersona == idMarca;
        }

        // Marcas a las que se puede pasar un producto, menos la que se elimina.
        private List<SelectListItem> ObtenerMarcasDestino(int idMarcaOrigen)
        {
            return ObtenerListaMarcas()
                .Where(m => m.Value != idMarcaOrigen.ToString(CultureInfo.InvariantCulture))
                .ToList();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult EliminarMarca(int idPersona)
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { success = false, message = "No tenés permisos para administrar marcas." });

            var marca = idPersona > 0 ? _oPersonaN.findById(idPersona) : null;
            if (marca == null || marca.IdPersona <= 0 || !marca.Marca)
                return Json(new { success = false, message = "No se encontró la marca seleccionada." });

            // Con productos no se elimina: la pantalla abre la lista de reasignacion (ReasignarMarcaModal).
            int enUso = ObtenerProductosDeEmpresa().Count(x => EsDeMarca(x, marca.IdPersona));
            if (enUso > 0)
                return Json(new { success = false, enUso = true, cantidad = enUso, message = "La marca tiene " + enUso + " producto(s)." });

            string errorEliminar = EliminarMarcaSinProductos(marca);
            if (!string.IsNullOrEmpty(errorEliminar))
                return Json(new { success = false, message = errorEliminar });

            return Json(new { success = true, message = "La marca se eliminó correctamente." });
        }

        // Borra la marca (es una fila de personas con marca = true). Si la base la rechaza (referencias que no
        // son productos) se loguea con contexto y se devuelve un mensaje claro en vez de un error 500.
        private string EliminarMarcaSinProductos(Entidades.Persona marca)
        {
            try
            {
                _oPersonaN.eliminarPersona(marca);
                return "";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("EliminarMarca - idPersona {0}: {1}", marca.IdPersona, ex);
                return "No se pudo eliminar la marca: todavía tiene otros datos asociados.";
            }
        }

        [HttpGet]
        public async Task<IActionResult> ReasignarMarcaModal(int idMarca = 0)
        {
            try
            {
                if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                    return Content("<div class='alert alert-danger mb-0'>No tenés permisos para administrar marcas.</div>", "text/html");

                var marca = idMarca > 0 ? _oPersonaN.findById(idMarca) : null;
                if (marca == null || marca.IdPersona <= 0 || !marca.Marca)
                    return Content("<div class='alert alert-danger mb-0'>No se encontró la marca seleccionada.</div>", "text/html");

                var model = new ReasignarProductosVm
                {
                    Campo = "Marca",
                    OrigenTexto = marca.RazonSocial ?? "",
                    OrigenValor = marca.IdPersona.ToString(CultureInfo.InvariantCulture),
                    PermiteSinValor = true,
                    UrlGuardar = Url.Action("GuardarReasignacionMarca", "Productos") ?? "",
                    Items = ObtenerProductosDeEmpresa()
                        .Where(x => EsDeMarca(x, marca.IdPersona))
                        .OrderBy(x => x.Codigo)
                        .Select(x => new ReasignarProductoItemVm { IdCorte = x.IdCorte, Codigo = x.Codigo, Producto = x.CorteDesc ?? "", Actual = marca.RazonSocial ?? "" })
                        .ToList(),
                    Opciones = ObtenerMarcasDestino(marca.IdPersona)
                };

                string html = await RenderPartialViewToStringAsync("_ReasignarProductosModal", model);
                return Content(html, "text/html");
            }
            catch (Exception ex)
            {
                string detalle = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                return Content("<div class='alert alert-danger mb-0'>No se pudo abrir la lista de productos: " + System.Net.WebUtility.HtmlEncode(detalle) + "</div>", "text/html");
            }
        }

        // Igual que GuardarReasignacionTipo: "Nuevo" es el id de la marca destino, "0" = sin marca, vacio = sin cambio.
        // Se rechaza la fila si la marca destino no existe o el producto ya no es de la marca de origen.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GuardarReasignacionMarca(string origen, string cambiosJson)
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { success = false, message = "No tenés permisos para administrar marcas." });

            int idOrigen;
            if (!int.TryParse((origen ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out idOrigen) || idOrigen <= 0)
                return Json(new { success = false, message = "No se encontró la marca seleccionada." });

            var marcaOrigen = _oPersonaN.findById(idOrigen);
            if (marcaOrigen == null || marcaOrigen.IdPersona <= 0 || !marcaOrigen.Marca)
                return Json(new { success = false, message = "No se encontró la marca seleccionada." });

            var destinosValidos = new HashSet<int>(ObtenerMarcasDestino(idOrigen)
                .Select(m => { int id; return int.TryParse(m.Value, out id) ? id : 0; })
                .Where(id => id > 0));
            var productos = ObtenerProductosDeEmpresa();
            var productosPorId = productos.GroupBy(x => x.IdCorte).ToDictionary(g => g.Key, g => g.First());

            var aplicar = new List<KeyValuePair<int, int?>>();
            int rechazados = 0;

            foreach (var cambio in LeerCambiosReasignacion(cambiosJson).GroupBy(c => c.IdCorte).Select(g => g.Last()))
            {
                string nuevo = (cambio.Nuevo ?? "").Trim();
                if (nuevo.Length == 0) continue; // sin seleccion: no se toca

                int idNuevo;
                bool destinoOk = int.TryParse(nuevo, NumberStyles.Integer, CultureInfo.InvariantCulture, out idNuevo)
                    && (idNuevo == 0 || destinosValidos.Contains(idNuevo));

                if (!destinoOk
                    || !productosPorId.TryGetValue(cambio.IdCorte, out var producto)
                    || !EsDeMarca(producto, idOrigen))
                {
                    rechazados++;
                    continue;
                }

                aplicar.Add(new KeyValuePair<int, int?>(cambio.IdCorte, idNuevo > 0 ? (int?)idNuevo : null));
            }

            if (aplicar.Count > 0)
                _oCorteN.reasignarMarcaCortes(aplicar, _sesion.UsuarioActual != null && _sesion.UsuarioActual.Id > 0 ? _sesion.UsuarioActual.Id : (int?)null);

            int quedan = productos.Count(x => EsDeMarca(x, idOrigen)) - aplicar.Count;
            bool eliminada = false;
            string avisoEliminar = "";

            if (quedan <= 0)
            {
                string errorEliminar = EliminarMarcaSinProductos(marcaOrigen);
                if (string.IsNullOrEmpty(errorEliminar))
                    eliminada = true;
                else
                    avisoEliminar = " " + errorEliminar;
            }

            string nombre = marcaOrigen.RazonSocial ?? "";
            string mensaje = aplicar.Count + " producto(s) pasaron a otra marca.";
            if (rechazados > 0) mensaje += " " + rechazados + " no se cambiaron (cambió el producto o el destino no es válido).";
            if (eliminada) mensaje += " La marca \"" + nombre + "\" se eliminó.";
            else if (quedan > 0) mensaje += " Quedan " + quedan + " producto(s) con la marca \"" + nombre + "\"; la marca no se eliminó.";
            mensaje += avisoEliminar;

            return Json(new { success = true, actualizados = aplicar.Count, rechazados, quedan = Math.Max(quedan, 0), eliminada, message = mensaje });
        }

        private string ConstruirAdvertenciaMarcasParecidas(string razonSocial, int idMarcaActual)
        {
            string texto = (razonSocial ?? "").Trim();
            if (string.IsNullOrWhiteSpace(texto))
                return "";

            var articulos = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "el", "la", "los", "las", "un", "una", "unos", "unas",
                "de", "del", "en", "y", "por", "para", "con"
            };

            DataTable acumulado = null;
            string[] palabras = Regex.Split(texto, "\\s+");

            foreach (string palabraOriginal in palabras)
            {
                string palabra = (palabraOriginal ?? "").Trim();
                if (string.IsNullOrWhiteSpace(palabra) || articulos.Contains(palabra))
                    continue;

                DataTable dtTemp = _oPersonaN.existenMarcasParecidas(palabra, idMarcaActual);
                if (dtTemp == null || dtTemp.Rows.Count == 0)
                    continue;

                if (acumulado == null)
                    acumulado = dtTemp.Clone();

                foreach (DataRow row in dtTemp.Rows)
                {
                    string marca = Convert.ToString(row["Marca"]) ?? "";
                    string propietario = row.Table.Columns.Contains("Propietario") ? (Convert.ToString(row["Propietario"]) ?? "") : "";

                    bool existe = acumulado.AsEnumerable().Any(r =>
                        string.Equals(Convert.ToString(r["Marca"]) ?? "", marca, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(Convert.ToString(r["Propietario"]) ?? "", propietario, StringComparison.OrdinalIgnoreCase));

                    if (!existe)
                        acumulado.ImportRow(row);
                }
            }

            if (acumulado == null || acumulado.Rows.Count == 0)
                return "";

            var sb = new StringBuilder();
            sb.AppendLine("Ya existen marcas parecidas:");
            sb.AppendLine();

            foreach (DataRow row in acumulado.Rows)
            {
                string marca = Convert.ToString(row["Marca"]) ?? "";
                string propietario = row.Table.Columns.Contains("Propietario") ? (Convert.ToString(row["Propietario"]) ?? "") : "";
                sb.Append("• ").Append(marca);
                if (!string.IsNullOrWhiteSpace(propietario))
                    sb.Append(" | Propietario: ").Append(propietario);
                sb.AppendLine();
            }

            sb.AppendLine();
            sb.Append("¿Desea guardar la marca igualmente?");
            return sb.ToString();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id)
        {
            if (id <= 0)
            {
                TempData["FlashError"] = "No se pudo eliminar: producto inválido.";
                return RedirectToAction("Index");
            }

            var entity = _oCorteN.findCorteById(id, true);
            if (entity == null)
            {
                TempData["FlashError"] = "No se pudo eliminar: el producto no existe o ya fue eliminado.";
                return RedirectToAction("Index");
            }

            var nombre = entity.CorteDesc ?? entity.corte ?? "(sin nombre)";

            try
            {
                _oCorteN.eliminarCorte(entity);
            }
            catch (SqlException ex) when (ex.Number == 547)
            {
                TempData["FlashError"] = "No se puede eliminar el producto porque está asociado a otros registros del sistema, por ejemplo ventas, movimientos u otras relaciones.";
                return RedirectToAction("Index");
            }
            catch (Exception)
            {
                TempData["FlashError"] = "No se pudo eliminar el producto por un error inesperado.";
                return RedirectToAction("Index");
            }

            TempData["FlashSuccess"] = $"El producto \"{nombre}\" se eliminó correctamente.";
            return RedirectToAction("Index");
        }

        // Guardar punto de stock por sucursal (en lote, todas las sucursales de un producto
        // juntas -- nunca sucursal por sucursal, ver modal "Ver stock por sucursales"). Consumido
        // por _StockPorSucursalesProductoModal.cshtml, que a su vez es servido por
        // StockController.StockPorSucursalesProducto (Modulo 4) -- quedo deliberadamente sin
        // portar hasta ahora porque dependia de ese GET, ya portado (ver docs/DECISIONS.md).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarPuntosStockSucursal(int idCorte, List<PuntoStockSucursalItemVm> valores)
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
            // literal de Web/Controllers/ProductosController.cs:1517-1520 (gap real, nunca
            // documentado como exclusion deliberada -- a diferencia de Marcas/Tipos).
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { error = "No tenés permisos para editar el punto de stock." });

            if (idCorte <= 0)
                return Json(new { error = "Producto inválido." });

            if (valores == null || valores.Count == 0)
                return Json(new { error = "No hay valores para guardar." });

            if (valores.Any(v => v.PuntoStock < 0))
                return Json(new { error = "El punto de stock debe ser un número entero mayor o igual a 0." });

            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;

            try
            {
                var lista = valores
                    .Select(v => (idSucursal: v.IdSucursal, puntoStock: v.PuntoStock))
                    .ToList();

                _oCortePuntoStockSucursalN.GuardarPuntosStockLote(idEmpresaSesion, idCorte, lista);
            }
            catch (Exception)
            {
                return Json(new { error = "No se pudieron guardar los puntos de stock. Intentá de nuevo." });
            }

            return Json(new { ok = true });
        }

        // Donde se lleva el stock en una sucursal puntual (independiente = en este producto) y si aparece en su cierre, sin tocar lo
        // general del producto. Elegir lo mismo que el producto saca la excepcion. La usa "Por sucursal" de AddOrEdit.cshtml. Ver
        // docs/DECISIONS.md (2026-09-17 y 2026-12-25 (d)).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarExcepcionSucursal(int idCorte, int idSucursal, bool independiente, bool enCierreStock)
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { error = "No tenés permisos para editar la jerarquía por sucursal." });

            if (idCorte <= 0 || idSucursal <= 0)
                return Json(new { error = "Datos inválidos." });

            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;

            var producto = _oCorteN.findCorteById(idCorte, true);
            if (producto == null || producto.IdCorte <= 0 || producto.IdEmpresa != idEmpresaSesion)
                return Json(new { error = "Producto inválido." });
            if (producto.CorteMaestro == null || producto.CorteMaestro.IdCorte <= 0 || producto.Presentacion)
                return Json(new { error = "Este producto lleva el stock igual en todas las sucursales. Recargá la pantalla." });

            enCierreStock = Entidades.LugarDelStock.EnCierre(independiente, enCierreStock);

            try
            {
                if (Entidades.LugarDelStock.IgualQueElProducto(producto, independiente, enCierreStock))
                    _oCorteJerarquiaSucursalN.QuitarExcepcion(idEmpresaSesion, idCorte, idSucursal);
                else
                    _oCorteJerarquiaSucursalN.GuardarExcepcion(idEmpresaSesion, idCorte, idSucursal, independiente, enCierreStock);
            }
            catch (Exception)
            {
                return Json(new { error = "No se pudo guardar. Intentá de nuevo." });
            }

            return Json(new { ok = true });
        }

        // Al guardar el producto se sacan las excepciones por sucursal que ya no corresponden: todas si no tiene maestro o es una
        // presentacion (la ficha no las muestra y seguirian cambiando el stock de esa sucursal), y las que quedaron iguales al producto
        // (una excepcion corta la relacion con el maestro aunque los valores coincidan). Ver docs/DECISIONS.md (2026-12-25 (c) y (d)).
        private void QuitarExcepcionesSobrantes(int idEmpresa, int idCorte, Entidades.Corte producto)
        {
            bool llevaExcepciones = producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0 && !producto.Presentacion;
            foreach (var excepcion in _oCorteJerarquiaSucursalN.ListarExcepcionesPorCorte(idEmpresa, idCorte))
                if (!llevaExcepciones || Entidades.LugarDelStock.IgualQueElProducto(producto, excepcion.Value.independiente, excepcion.Value.enCierreStock))
                    _oCorteJerarquiaSucursalN.QuitarExcepcion(idEmpresa, idCorte, excepcion.Key);
        }


        // Port de Web/Controllers/ProductosController.cs GenerarEtiquetasPdf (2026-09-04) -- el
        // bloqueante de licencia de iTextSharp ya no aplica (esta migracion adopto QuestPDF, ver
        // docs/10-migracion-aspnet-core/README.md); el layout/logica de seleccion de codigo de
        // barras se porto tal cual a WebCore/Services/GenerarDocsCore.cs (GenerarPdfEtiquetas).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GenerarEtiquetasPdf(string ids, string tamano)
        {
            // Permiso "Etiquetas Productos" (formEtiquetas, 2026-11-10): antes este POST no chequeaba nada. Es de una sola clave
            // (consulta = edicion), asi que alcanza el "ver". Admin pasa siempre.
            if (!_oUsuarioN.tienePermiso(_sesion.UsuarioActual, Entidades.Permisos.Etiqueta.Etiquetas, DateTime.Today, -1))
            {
                TempData["FlashError"] = "No tenés permisos para generar etiquetas.";
                return RedirectToAction("Index");
            }

            var idsList = (ids ?? "")
                .Split(',')
                .Select(s => { int id; return int.TryParse(s, out id) ? id : 0; })
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (idsList.Count == 0)
                return NotFound();

            var productos = idsList
                .Select(id => _oCorteN.findCorteById(id, false))
                .Where(c => c != null && c.IdCorte > 0)
                .ToList();

            if (productos.Count == 0)
                return NotFound();

            byte[] bytes = WebCore.Services.GenerarDocsCore.GenerarPdfEtiquetas(productos, tamano);
            return File(bytes, "application/pdf", "Etiquetas.pdf");
        }

        [HttpGet]
        public IActionResult findCorteById(int id)
        {
            var corte = _oCorteN.findCorteById(id, true);

            if (corte == null)
                return NotFound();

            return Json(new
            {
                id = corte.IdCorte,
                descripcion = corte.CorteDesc,
                precio = corte.PrecioKg
            });
        }

        [HttpPost]
        public IActionResult EditPrecioCorte(int IdCorte, string PrecioKg)
        {
            // Port de Web/Controllers/ProductosController.cs:1474-1478.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.ModificarPrecios))
            {
                ViewBag.Seccion = "Productos - Modificar Precios";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            if (string.IsNullOrWhiteSpace(PrecioKg))
                return Json(new { error = "Precio vacío" });

            string normalizado = PrecioKg
                .Replace(".", "")
                .Replace(",", ".");

            float precioDecimal;
            if (!float.TryParse(
                    normalizado,
                    NumberStyles.Any,
                    CultureInfo.InvariantCulture,
                    out precioDecimal))
            {
                return Json(new { error = "Formato de precio inválido" });
            }

            Entidades.Corte model = new Entidades.Corte();
            model.idCorte = IdCorte;
            model.precioKg = precioDecimal;
            // El repositorio asienta fecha (actualizado) y este usuario como ultima modificacion del producto.
            model.ActualizadoPorId = _sesion.UsuarioActual != null && _sesion.UsuarioActual.Id > 0 ? _sesion.UsuarioActual.Id : (int?)null;
            _oCorteN.editPrecioCorte(model);

            return Json(new
            {
                id = IdCorte,
                precio = precioDecimal,
                precioFormateado = "$ " + precioDecimal.ToString("N2", new CultureInfo("es-AR"))
            });
        }

        // ===== Ajuste de precio por forma de pago (modal de Productos) =====
        //
        // Antes se editaba como factor (1,10) en la pantalla Parametros; ahora se edita aca como
        // porcentaje con signo (+10 / -5), igual para todos los productos, siempre sobre el precio
        // de lista. Se sigue guardando en los parametros porcAj* (factor) para que el POS no cambie
        // -- ver Negocio.AjusteFormaPago y docs/DECISIONS.md (2026-09-25). Ambas acciones exigen
        // ModificarPrecios: el modal solo se abre con ese permiso.
        [HttpGet]
        public IActionResult AjustesFormaPago()
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.ModificarPrecios))
                return StatusCode(403);

            // Lectura fresca: el constructor ya hizo Reload(), pero el modal puede abrirse tras
            // un cambio hecho desde otra sesion.
            _param.Reload();

            var formas = Negocio.AjusteFormaPago.Formas.Select(forma =>
            {
                decimal factor = _param.GetDecimal(forma.Parametro, 1m);
                decimal porcentaje = Negocio.AjusteFormaPago.FactorAPorcentaje(factor);
                return new
                {
                    clave = forma.Clave,
                    activo = porcentaje != 0m,
                    porcentaje = porcentaje
                };
            }).ToList();

            return Json(new { ok = true, formas });
        }

        // Viaja como form-urlencoded (no JSON): mismo motivo que GuardarRapidoPOS -- sin
        // AntiforgeryOptions.HeaderName, [ValidateAntiForgeryToken] rechaza siempre un body JSON.
        // Campos por forma: "<Clave>_activo" ("true"/"false") y "<Clave>_porcentaje" (texto).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarAjustesFormaPago()
        {
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.ModificarPrecios))
                return StatusCode(403, new { ok = false, error = "No tenés permisos para modificar los precios." });

            var valoresAGuardar = new Dictionary<string, string>();

            foreach (var forma in Negocio.AjusteFormaPago.Formas)
            {
                string activoRaw = Request.Form[forma.Clave + "_activo"].ToString();
                bool activo = string.Equals(activoRaw, "true", StringComparison.OrdinalIgnoreCase);

                // Apagado = sin recargo ni descuento (factor 1), sin importar el % que quedo tipeado.
                if (!activo)
                {
                    valoresAGuardar[forma.Parametro] = Negocio.AjusteFormaPago.FactorATexto(1m);
                    continue;
                }

                decimal porcentaje;
                if (!Negocio.AjusteFormaPago.TryParsePorcentaje(Request.Form[forma.Clave + "_porcentaje"].ToString(), out porcentaje))
                {
                    // Un valor invalido rechaza todo el guardado: no se dejan formas a medio actualizar.
                    return Json(new
                    {
                        ok = false,
                        error = "El porcentaje de " + forma.Clave + " es inválido. Debe ser un número mayor a -100 y hasta "
                                + Negocio.AjusteFormaPago.PorcentajeMaximo.ToString("0", CultureInfo.InvariantCulture)
                                + ", con hasta 2 decimales."
                    });
                }

                valoresAGuardar[forma.Parametro] = Negocio.AjusteFormaPago.FactorATexto(Negocio.AjusteFormaPago.PorcentajeAFactor(porcentaje));
            }

            try
            {
                _param.GuardarValores(valoresAGuardar); // transaccional + Reload()
            }
            catch (InvalidOperationException ex)
            {
                // Falta alguna fila en el catalogo de parametros de esta base: error controlado,
                // sin tocar nada (GuardarValores resuelve todos los ids antes de escribir).
                System.Diagnostics.Trace.TraceError("GuardarAjustesFormaPago - parametro faltante en el catalogo: {0}", ex.Message);
                return Json(new { ok = false, error = "No se pudo guardar: falta configurar los parámetros de ajuste en esta base de datos." });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("GuardarAjustesFormaPago - error al guardar: {0}", ex);
                return Json(new { ok = false, error = "No se pudo guardar el ajuste por forma de pago." });
            }

            return Json(new { ok = true });
        }

        [HttpGet]
        public async Task<IActionResult> VerGlobales()
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
            // literal de Web/Controllers/ProductosController.cs:143-144 (gap real, nunca
            // documentado como exclusion deliberada).
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return StatusCode(403);

            var model = ConstruirCatalogoGlobalVm("", "", 1, true);
            string html = await RenderPartialViewToStringAsync("_CatalogoGlobalModal", model);
            return Content(html, "text/html");
        }

        [HttpGet]
        public async Task<IActionResult> BuscarGlobales(string q = "", string tipo = "", int pagina = 1)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:153-154.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { ok = false, mensaje = "No tenés permisos para importar productos." });

            var model = ConstruirCatalogoGlobalVm(q, tipo, pagina, false);
            string html = await RenderPartialViewToStringAsync("_CatalogoGlobalRows", model.Productos);

            return Json(new
            {
                ok = true,
                html,
                cantidad = model.Productos.Count,
                pagina = model.Pagina,
                hayMas = model.HayMas
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult ImportarSeleccionados(ImportarProductosGlobalesRequest request)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:173-174.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.NuevoCorte))
                return Json(new { ok = false, mensaje = "No tenés permisos para importar productos." });

            // Ya hay sesion real (el TODO original decia "sin sesion real, se pasa null" --
            // desactualizado desde 2026-09-06, ver docs/DECISIONS.md "Login/Sesion real").
            int? idUsuario = _sesion.UsuarioActual.Id;

            _oCorteN.AsegurarTablaImportacionCatalogoGlobal();

            var seleccionados = (request?.Productos ?? new List<ProductoGlobalSeleccionVm>())
                .Where(x => x != null && x.IdProductoGlobal > 0)
                .GroupBy(x => x.IdProductoGlobal)
                .Select(x => x.First())
                .ToList();

            if (!seleccionados.Any())
                return Json(new { ok = false, mensaje = "Seleccione al menos un producto del catálogo global." });

            var catalogoGlobal = ObtenerGestorCatalogoGlobal();
            var productosGlobales = catalogoGlobal.ObtenerCatalogoGlobalPorIds(seleccionados.Select(x => x.IdProductoGlobal));

            if (productosGlobales.Count != seleccionados.Count)
                return Json(new { ok = false, mensaje = "No se pudieron resolver todos los productos seleccionados del catálogo global." });

            var importacionesExistentes = _oCorteN.ObtenerImportacionesCatalogoGlobal()
                .ToDictionary(x => x.IdProductoGlobal, x => x);

            var productosEmpresaActual = ObtenerProductosEmpresaSesionActual();
            var productosEmpresaPorId = productosEmpresaActual.ToDictionary(x => x.IdCorte, x => x);
            var codigosEmpresa = new HashSet<long>(productosEmpresaActual.Select(x => x.Codigo));

            foreach (var producto in productosGlobales)
            {
                Entidades.CatalogoGlobalImportacionProducto importacion;
                if (importacionesExistentes.TryGetValue(producto.IdCorte, out importacion))
                {
                    if (productosEmpresaPorId.ContainsKey(importacion.IdProductoEmpresa))
                    {
                        return Json(new
                        {
                            ok = false,
                            mensaje = "El producto \"" + producto.CorteDesc + "\" ya fue importado previamente en esta empresa."
                        });
                    }
                }
            }

            var seleccionPorId = seleccionados.ToDictionary(x => x.IdProductoGlobal, x => x);
            var importacionesMaestros = _oCorteN.ObtenerImportacionesCatalogoGlobal();

            var importacionesMaestrosPorGlobal = importacionesMaestros
                .GroupBy(x => x.IdProductoGlobal)
                .ToDictionary(x => x.Key, x => x.First());

            foreach (var producto in productosGlobales)
            {
                if (producto.CorteMaestro == null || producto.CorteMaestro.IdCorte <= 0)
                    continue;

                if (seleccionPorId.ContainsKey(producto.CorteMaestro.IdCorte))
                    continue;

                Entidades.CatalogoGlobalImportacionProducto importacionMaestro;
                if (importacionesMaestrosPorGlobal.TryGetValue(producto.CorteMaestro.IdCorte, out importacionMaestro)
                    && productosEmpresaPorId.ContainsKey(importacionMaestro.IdProductoEmpresa))
                {
                    continue;
                }

                return Json(new
                {
                    ok = false,
                    mensaje = "Para importar " + producto.CorteDesc + " también debe importar " + producto.CorteMaestro.CorteDesc + "."
                });
            }

            var conflictos = new List<string>();
            var codigosSeleccionados = new HashSet<long>();

            foreach (var item in seleccionados)
            {
                if (item.CodigoDestino <= 0)
                {
                    var productoCodigo = productosGlobales.FirstOrDefault(x => x.IdCorte == item.IdProductoGlobal);
                    conflictos.Add("El código de destino para \"" + (productoCodigo != null ? productoCodigo.CorteDesc : ("producto global ID " + item.IdProductoGlobal)) + "\" debe ser mayor a 0.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.Precio))
                {
                    var productoPrecio = productosGlobales.FirstOrDefault(x => x.IdCorte == item.IdProductoGlobal);
                    conflictos.Add("Debe ingresar el precio para \"" + (productoPrecio != null ? productoPrecio.CorteDesc : ("producto global ID " + item.IdProductoGlobal)) + "\".");
                    continue;
                }

                float precioDestino;
                if (!TryParseFloatFlexible(item.Precio, out precioDestino) || precioDestino < 0)
                {
                    var productoPrecio = productosGlobales.FirstOrDefault(x => x.IdCorte == item.IdProductoGlobal);
                    conflictos.Add("El precio ingresado para \"" + (productoPrecio != null ? productoPrecio.CorteDesc : ("producto global ID " + item.IdProductoGlobal)) + "\" es inválido.");
                    continue;
                }

                if (!codigosSeleccionados.Add(item.CodigoDestino))
                {
                    conflictos.Add("El código " + item.CodigoDestino + " está repetido dentro de la importación.");
                    continue;
                }

                if (codigosEmpresa.Contains(item.CodigoDestino))
                {
                    var sugerido = SugerirCodigoLibre(new HashSet<long>(codigosEmpresa.Concat(codigosSeleccionados)), item.CodigoDestino);
                    var producto = productosGlobales.FirstOrDefault(x => x.IdCorte == item.IdProductoGlobal);
                    conflictos.Add("El código " + item.CodigoDestino + " ya existe para la empresa actual en \"" + (producto != null ? producto.CorteDesc : "producto") + "\". Sugerido: " + sugerido + ".");
                }
            }

            if (conflictos.Any())
                return Json(new { ok = false, mensaje = string.Join("<br/>", conflictos) });

            var productosGlobalesPorId = productosGlobales.ToDictionary(x => x.IdCorte, x => x);
            var idsEmpresaPorGlobal = new Dictionary<int, int>();

            foreach (var importacion in importacionesMaestros)
            {
                if (productosEmpresaPorId.ContainsKey(importacion.IdProductoEmpresa))
                    idsEmpresaPorGlobal[importacion.IdProductoGlobal] = importacion.IdProductoEmpresa;
            }

            foreach (var producto in OrdenarProductosParaImportacion(productosGlobales))
            {
                var seleccion = seleccionPorId[producto.IdCorte];
                float precioDestino;
                if (!TryParseFloatFlexible(seleccion.Precio, out precioDestino) || precioDestino < 0)
                {
                    return Json(new
                    {
                        ok = false,
                        mensaje = "El precio ingresado para \"" + producto.CorteDesc + "\" es inválido."
                    });
                }

                var nuevoProducto = ClonarProductoGlobal(producto, seleccion.CodigoDestino, precioDestino);
                nuevoProducto.CorteMaestro = null;

                if (producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0)
                {
                    int idMaestroEmpresa;
                    if (!idsEmpresaPorGlobal.TryGetValue(producto.CorteMaestro.IdCorte, out idMaestroEmpresa) || idMaestroEmpresa <= 0)
                    {
                        return Json(new
                        {
                            ok = false,
                            mensaje = "No se pudo resolver el corte maestro para \"" + producto.CorteDesc + "\"."
                        });
                    }

                    nuevoProducto.CorteMaestro = new Entidades.Corte { IdCorte = idMaestroEmpresa };
                }

                int idInsertado = _oCorteN.InsertarCorteEnEmpresa(nuevoProducto);
                if (idInsertado <= 0)
                {
                    return Json(new
                    {
                        ok = false,
                        mensaje = "No se pudo guardar \"" + producto.CorteDesc + "\" en la empresa actual."
                    });
                }

                var insertado = ObtenerProductoEmpresaSesionPorCodigo(seleccion.CodigoDestino);
                if (insertado == null || insertado.IdCorte <= 0)
                {
                    return Json(new
                    {
                        ok = false,
                        mensaje = "Se importó \"" + producto.CorteDesc + "\" pero no se pudo recuperar el identificador generado."
                    });
                }

                idsEmpresaPorGlobal[producto.IdCorte] = insertado.IdCorte;
                _oCorteN.GuardarImportacionCatalogoGlobal(producto.IdCorte, insertado.IdCorte, idUsuario);
                codigosEmpresa.Add(seleccion.CodigoDestino);
            }

            return Json(new
            {
                ok = true,
                mensaje = "Se importaron " + seleccionados.Count + " productos correctamente."
            });
        }

        private CatalogoGlobalProductosVm ConstruirCatalogoGlobalVm(string busqueda, string tipo, int pagina, bool incluirTipos)
        {
            _oCorteN.AsegurarTablaImportacionCatalogoGlobal();

            var catalogoGlobal = ObtenerGestorCatalogoGlobal();
            pagina = pagina < 1 ? 1 : pagina;
            var productosGlobales = catalogoGlobal.ObtenerCatalogoGlobalPagina(busqueda, tipo, pagina, CatalogoGlobalTamanoPagina, 1) ?? new List<Entidades.CatalogoGlobalProducto>();
            bool hayMas = productosGlobales.Count > CatalogoGlobalTamanoPagina;
            if (hayMas)
                productosGlobales.RemoveAt(productosGlobales.Count - 1);
            var productosEmpresaActual = ObtenerProductosEmpresaSesionActual();
            var codigosEmpresa = new HashSet<long>(productosEmpresaActual.Select(x => x.Codigo));
            var productosEmpresaPorId = productosEmpresaActual.ToDictionary(x => x.IdCorte, x => x);
            var importaciones = _oCorteN.ObtenerImportacionesCatalogoGlobal()
                .ToDictionary(x => x.IdProductoGlobal, x => x);

            var model = new CatalogoGlobalProductosVm
            {
                Busqueda = busqueda ?? "",
                Tipo = tipo ?? "",
                Pagina = pagina,
                HayMas = hayMas
            };

            if (incluirTipos)
                model.Tipos = catalogoGlobal.ObtenerTiposCatalogoGlobal() ?? new List<string>();

            foreach (var producto in productosGlobales)
            {
                Entidades.CatalogoGlobalImportacionProducto importacion;
                Entidades.Corte productoEmpresaImportado = null;
                bool yaImportado = false;

                if (importaciones.TryGetValue(producto.IdCorte, out importacion))
                {
                    productosEmpresaPorId.TryGetValue(importacion.IdProductoEmpresa, out productoEmpresaImportado);
                    yaImportado = productoEmpresaImportado != null;
                }

                bool codigoDuplicado = codigosEmpresa.Contains(producto.Codigo);
                long codigoSugerido = codigoDuplicado
                    ? SugerirCodigoLibre(new HashSet<long>(codigosEmpresa), producto.Codigo)
                    : producto.Codigo;

                string mensajeEstado = "";
                if (yaImportado)
                {
                    mensajeEstado = "Ya importado";
                }
                else if (codigoDuplicado)
                {
                    mensajeEstado = "Código ocupado. Sugerido: " + codigoSugerido;
                }
                else
                {
                    mensajeEstado = "Listo para importar";
                }

                model.Productos.Add(new ProductoGlobalImportItemVm
                {
                    IdProductoGlobal = producto.IdCorte,
                    CodigoOriginal = producto.Codigo,
                    CodigoDestino = producto.Codigo,
                    Descripcion = producto.CorteDesc,
                    Tipo = producto.Tipo ?? "",
                    IdProductoGlobalMaestro = producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0
                        ? (int?)producto.CorteMaestro.IdCorte
                        : null,
                    ProductoGlobalMaestroNombre = producto.CorteMaestro != null ? producto.CorteMaestro.CorteDesc : "",
                    EsPresentacion = producto.Presentacion,
                    Porcentaje = producto.Porcentaje,
                    YaImportado = yaImportado,
                    IdProductoEmpresaImportado = productoEmpresaImportado != null ? (int?)productoEmpresaImportado.IdCorte : null,
                    CodigoEmpresaImportado = productoEmpresaImportado != null ? (long?)productoEmpresaImportado.Codigo : null,
                    CodigoDuplicadoEnEmpresa = codigoDuplicado,
                    CodigoSugerido = codigoSugerido,
                    MensajeEstado = mensajeEstado
                });
            }

            return model;
        }

        private static long SugerirCodigoLibre(HashSet<long> codigosUsados, long codigoBase)
        {
            long sugerido = codigoBase > 0 ? codigoBase : 1;
            while (codigosUsados.Contains(sugerido))
            {
                sugerido++;
            }

            return sugerido;
        }

        private List<Entidades.Corte> ObtenerProductosEmpresaSesionActual()
        {
            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
            if (idEmpresaSesion <= 0)
                return new List<Entidades.Corte>();

            return _oCorteN.ObtenerCortesPorEmpresa(idEmpresaSesion, false) ?? new List<Entidades.Corte>();
        }

        private Entidades.Corte ObtenerProductoEmpresaSesionPorCodigo(long codigo)
        {
            int idEmpresaSesion = _empresa != null ? _empresa.IdEmpresa : 0;
            if (idEmpresaSesion <= 0)
                return null;

            return _oCorteN.findCorteByCodigoEmpresa(codigo, idEmpresaSesion, false);
        }

        private static List<Entidades.CatalogoGlobalProducto> OrdenarProductosParaImportacion(IEnumerable<Entidades.CatalogoGlobalProducto> productos)
        {
            var lista = (productos ?? new List<Entidades.CatalogoGlobalProducto>()).ToList();
            var dict = lista.ToDictionary(x => x.IdCorte, x => x);
            var resultado = new List<Entidades.CatalogoGlobalProducto>();
            var visitados = new HashSet<int>();

            Action<Entidades.CatalogoGlobalProducto> visitar = null;
            visitar = producto =>
            {
                if (producto == null || !visitados.Add(producto.IdCorte))
                    return;

                if (producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0)
                {
                    Entidades.CatalogoGlobalProducto maestro;
                    if (dict.TryGetValue(producto.CorteMaestro.IdCorte, out maestro))
                        visitar(maestro);
                }

                resultado.Add(producto);
            };

            foreach (var producto in lista.OrderBy(x => x.Codigo))
            {
                visitar(producto);
            }

            return resultado;
        }

        private static Entidades.Corte ClonarProductoGlobal(Entidades.CatalogoGlobalProducto global, long codigoDestino, float precioDestino)
        {
            var nuevo = new Entidades.Corte
            {
                IdCorte = 0,
                Codigo = codigoDestino,
                CorteDesc = global.CorteDesc,
                Tipo = global.Tipo,
                Pesable = global.Pesable,
                Promedio = global.Promedio,
                IdAlicuotaIva = global.IdAlicuotaIva,
                AlicuotaIva = global.AlicuotaIva,
                PuntoStock = global.PuntoStock,
                EnCierreStock = global.EnCierreStock,
                Habilitado = global.Habilitado,
                IngresoRapidoEmbutido = global.IngresoRapidoEmbutido,
                Independiente = global.Independiente,
                Porcentaje = global.Porcentaje,
                PorcentajeHueso = global.PorcentajeHueso,
                DesvioEstandar = global.DesvioEstandar,
                PrecioKg = precioDestino,
                PrecioKgReferencia = precioDestino,
                Presentacion = global.Presentacion,
                Nivel = global != null ? global.Nivel : 0
            };

            if (global.CorteMaestro != null && global.CorteMaestro.IdCorte > 0)
            {
                nuevo.CorteMaestro = new Entidades.Corte
                {
                    IdCorte = global.CorteMaestro.IdCorte,
                    CorteDesc = global.CorteMaestro.CorteDesc
                };
            }

            Entidades.LugarDelStock.Aplicar(nuevo);
            return nuevo;
        }

        private static bool TryParseFloatFlexible(string texto, out float valor)
        {
            valor = 0f;
            if (string.IsNullOrWhiteSpace(texto))
                return false;

            string normalizado = texto.Trim().Replace(".", "").Replace(",", ".");
            return float.TryParse(normalizado, NumberStyles.Any, CultureInfo.InvariantCulture, out valor);
        }

        [HttpGet]
        public async Task<IActionResult> VerGlobalesTiposProducto()
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
            // literal de Web/Controllers/ProductosController.cs:1632-1633.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return StatusCode(403);

            var model = ConstruirCatalogoGlobalTiposProductoVm("");
            string html = await RenderPartialViewToStringAsync("_CatalogoGlobalTiposProductoModal", model);
            return Content(html, "text/html");
        }

        [HttpGet]
        public async Task<IActionResult> BuscarGlobalesTiposProducto(string q = "")
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:1641-1642.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return Json(new { ok = false, mensaje = "No tenés permisos para importar tipos de producto." });

            var model = ConstruirCatalogoGlobalTiposProductoVm(q);
            string html = await RenderPartialViewToStringAsync("_CatalogoGlobalTiposProductoRows", model.Tipos);

            return Json(new
            {
                ok = true,
                html,
                cantidad = model.Tipos.Count
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult ImportarTiposProductoSeleccionados(ImportarTiposProductoGlobalesRequest request)
        {
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/ProductosController.cs:1664-1665.
            if (!_oUsuarioN.tienePermisoEdicion(_sesion.UsuarioActual, Entidades.Permisos.Producto.AddOrEditTipoProducto))
                return Json(new { ok = false, mensaje = "No tenés permisos para importar tipos de producto." });

            // Ya hay sesion real (TODO original desactualizado, mismo criterio que
            // ImportarSeleccionados -- ver docs/DECISIONS.md "Login/Sesion real").
            int? idUsuario = _sesion.UsuarioActual.Id;

            var seleccionados = (request?.Tipos ?? new List<TipoProductoGlobalSeleccionVm>())
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Tipo))
                .Select(x => x.Tipo.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!seleccionados.Any())
                return Json(new { ok = false, mensaje = "Seleccione al menos un tipo de producto del catálogo global." });

            var model = ConstruirCatalogoGlobalTiposProductoVm("");
            var disponibles = model.Tipos
                .Where(x => !x.YaExisteEnEmpresa)
                .ToDictionary(x => x.Tipo, x => x, StringComparer.OrdinalIgnoreCase);

            var tiposAImportar = seleccionados
                .Where(x => disponibles.ContainsKey(x))
                .ToList();

            if (!tiposAImportar.Any())
                return Json(new { ok = false, mensaje = "Los tipos seleccionados ya existen en el sistema o no están disponibles para importar." });

            string mensaje = _oCorteN.importarTiposProductoGlobales(tiposAImportar, idUsuario);
            if (!string.IsNullOrWhiteSpace(mensaje))
                return Json(new { ok = false, mensaje = mensaje });

            return Json(new
            {
                ok = true,
                mensaje = "Se agregaron correctamente los tipos de producto seleccionados."
            });
        }

        private CatalogoGlobalTiposProductoVm ConstruirCatalogoGlobalTiposProductoVm(string busqueda)
        {
            var tiposGlobales = _oCorteN.obtenerTiposProductoCatalogoGlobal(busqueda ?? "") ?? new DataTable();
            var tiposEmpresaActual = _oCorteN.obtenerTiposProductoGrillaEmpresa("") ?? new DataTable();
            var nombresEmpresa = new HashSet<string>(
                tiposEmpresaActual.AsEnumerable()
                    .Select(x => (Convert.ToString(x["tipo"]) ?? "").Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x)),
                StringComparer.OrdinalIgnoreCase);

            var model = new CatalogoGlobalTiposProductoVm
            {
                Busqueda = busqueda ?? ""
            };

            foreach (DataRow row in tiposGlobales.Rows)
            {
                string tipo = (Convert.ToString(row["tipo"]) ?? "").Trim();
                bool yaExiste = nombresEmpresa.Contains(tipo);

                model.Tipos.Add(new TipoProductoGlobalImportItemVm
                {
                    Tipo = tipo,
                    Orden = row["orden"] != DBNull.Value ? Convert.ToInt32(row["orden"]) : 0,
                    YaExisteEnEmpresa = yaExiste,
                    MensajeEstado = yaExiste ? "Ya existe en el sistema" : "Disponible"
                });
            }

            return model;
        }
    }
}
