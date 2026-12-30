// Port PARCIAL de Web/Controllers/ComprasController.cs (ver docs/DECISIONS.md, migracion ASP.NET
// Core, Modulo 5 -- Compras y abastecimiento). El original tiene 1022 lineas y 10 acciones.
// Mismo criterio de escala que Modulos 3/4: se porta en slices. Portado hasta ahora: Index()/
// Detalle() (listado + detalle expandible), Lineas() (listado por producto), BuscarCorte/
// BuscarCortePorCodigo (autocompletado propio de Compras, no comparte los de Stock), y ahora
// Editar()/NuevaCompra()/ModificarCompra()/Guardar() (alta y edicion de compras).
// AutorizarModuloCompras/AutorizarOperadorModuloCompras portados 2026-09-06 (Batch 5, ver
// docs/DECISIONS.md).
//
// Usuario/empresa reales via IUsuarioSesionService (login real, ver docs/DECISIONS.md
// 2026-09-06) -- ya no hay stub hardcodeado. Id real del usuario logueado es obligatorio (no
// cosmetico): un bug real encontrado en Stock (ver docs/DECISIONS.md 2026-09-01) mostro que un
// stub sin Id graba CreadoPor=0 en vez del usuario real al escribir datos.
//
// El sistema de "permiso con limite de fecha" (BaseController.AjustarFechaSiNoTienePermiso/
// ConfigurarAdvertenciaFechaEnVivo/VistaAccesoDenegado) se omite por completo -- TODO(claude):
// revisar en Batch 4/5 de permisos reales.
//
// El gate de "usuario de sala de produccion" (Index/Editar redirigen a AutorizarModuloCompras
// cuando el usuario logueado tiene EsUsuarioProduccion==true y no hay operador de modulo
// autorizado todavia) ya esta portado, ver Web/Controllers/ComprasController.cs:52/197 y
// docs/DECISIONS.md "Login de operador para el modulo Compras".
//
// PermiteMediaRes(user) en el original compara Session["Usuario"].Empresa.Cuit contra un CUIT
// fijo (20306210786) que habilita el tipo "Media Res". Se verifico contra la base local
// (sqlcmd -d CarniSys, tabla Empresas, idEmpresa=1) que la empresa del stub SI tiene ese CUIT --
// se hardcodea a true (y ObtenerEmpresaCuit() al mismo CUIT real) en vez de reproducir el chequeo
// via Session (mismo patron ya usado en Stock/ExistenciaPorSucursales.cshtml para el intervalo de
// autoactualizacion).
//
// El flujo "desdePos" (Editar/Guardar embebidos como modal dentro del modulo POS, con caja
// registradora real -- oCierreN.validarCajaAbiertaVendedor/findEgresoCajaByTablaYId/etc.) se porta
// TAL CUAL en el codigo (mismas ramas, mismas llamadas a Negocio.CierreCaja) porque es la misma
// logica compartida. Actualizado 2026-09-10 (cuarta ronda de pedidos, ver docs/DECISIONS.md
// "Batch 3: modal Nueva Compra embebido en POS"): el comentario original decia que esta rama
// "no se puede ejercitar... nada en WebCore navega con origen=pos" -- eso quedo desactualizado
// cuando Ventas/POS.cshtml (window.POSCompras.abrirNueva, atajo F5) se porto y empezo a navegar
// asi. Bug real encontrado por el supuesto obsoleto: Compras/Editar.cshtml no nuleaba su Layout
// para este caso, asi que la pagina completa (con _Layout.cshtml, nav/sidebar/scripts propios)
// quedaba anidada dentro del modal chico de POS -- ya corregido.
//
// SubmissionToken + MemoryCache (proteccion anti-doble-submit real, ver comentario original de
// ClaveLockGuardarCompra en el controller) se porta sin cambios -- es una mitigacion de un bug
// real ya encontrado en produccion, no logica de permisos a omitir.
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Runtime.Caching;
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Helpers;
using WebCore.Models;
using WebCore.Services;

namespace WebCore.Controllers
{
    public partial class ComprasController : Controller
    {
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;
        private readonly Negocio.Compra _oCompraN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Corte _oCorteN;
        private readonly Negocio.Persona _oPersonaN;
        private readonly Negocio.CierreCaja _oCierreN;
        private readonly Negocio.Usuario _oUsuarioN;
        private readonly WebCore.Services.ICtaCteReservadaService _ctaCteReservada;
        // Consulta de compras eliminadas: si se abre una por URL se explica quien la elimino (ver EliminacionRegistroWeb).
        private readonly Negocio.AuditoriaEliminaciones _auditoriaEliminacionN;
        // Selector multi-seleccion de Proveedor (parseo de IDs y nombres resueltos para pintar el input).
        private readonly WebCore.Services.FiltroPickerService _filtroPicker;

        private const long CuitHabilitaMediaRes = 20306210786;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public ComprasController(WebCore.Services.IUsuarioSesionService sesion, WebCore.Services.ICtaCteReservadaService ctaCteReservada)
        {
            _sesion = sesion;
            _ctaCteReservada = ctaCteReservada;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oCompraN = WebCore.Infrastructure.NegocioFactory.CrearCompra(_empresa, _param);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oCorteN = WebCore.Infrastructure.NegocioFactory.CrearCorte(_empresa, _param);
            _oPersonaN = WebCore.Infrastructure.NegocioFactory.CrearPersona(_empresa, _param);
            _oCierreN = WebCore.Infrastructure.NegocioFactory.CrearCierreCaja(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _filtroPicker = new WebCore.Services.FiltroPickerService(_oPersonaN, _oUsuarioN);
            _auditoriaEliminacionN = WebCore.Infrastructure.NegocioFactory.CrearAuditoriaEliminaciones(_empresa);
        }

        // Normaliza el CSV de IDs de proveedor del selector multi-seleccion (querystring = input externo:
        // solo enteros > 0, sin repetidos, con tope) y resuelve los nombres para pintar el input.
        private (List<int> Ids, List<WebCore.Services.FiltroPickerItem> Items) ResolverProveedoresFiltro(string idsCsv)
        {
            List<int> ids = WebCore.Services.FiltroPickerService.ParsearIds(idsCsv);
            var items = ids.Count == 0 ? new List<WebCore.Services.FiltroPickerItem>() : _filtroPicker.ResolverPersonas(ids);
            return (ids, items);
        }

        // Filtro por proveedor del listado de compras, aplicado sobre el DataTable que devuelve obtenerCompras
        // (que no tiene parametro de proveedor; filtra sobre el resultado, asi no se toca el SP
        // de SQL Server ni ICompraRepository). Con IDs: coincidencia EXACTA por idProveedor. Sin IDs y con
        // texto: la razon social contiene el texto (comportamiento de siempre). Modifica y devuelve el mismo DataTable.
        // TODO(claude): confirmar que el SP obtenerCompras de SQL Server (legacy) devuelve idProveedor y razonSocial;
        // WebCore usa Postgres (CompraPg.obtenerCompras los devuelve). Si falta la columna, el filtro no se aplica.
        private static DataTable FiltrarPorProveedor(DataTable dt, List<int> idsProveedor, string textoProveedor)
        {
            if (dt == null) return dt;

            bool porIds = idsProveedor != null && idsProveedor.Count > 0;
            string texto = (textoProveedor ?? "").Trim();
            if (!porIds && texto.Length == 0) return dt;

            string columna = porIds ? "idProveedor" : "razonSocial";
            if (!dt.Columns.Contains(columna)) return dt;

            var ids = porIds ? new HashSet<int>(idsProveedor) : null;
            for (int i = dt.Rows.Count - 1; i >= 0; i--)
            {
                object valor = dt.Rows[i][columna];
                bool coincide;
                if (valor == DBNull.Value)
                    coincide = false;
                else if (porIds)
                    coincide = ids.Contains(Convert.ToInt32(valor));
                else
                    coincide = Convert.ToString(valor).IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0;

                if (!coincide)
                    dt.Rows.RemoveAt(i);
            }
            return dt;
        }

        // ===== "Usuario de produccion" para el modulo Compras (Batch 5, 2026-09-06, ver
        // docs/DECISIONS.md) -- mismo patron que VentasController, sin centralizar (ningun base
        // controller comun entre ambos en WebCore). =====
        private Entidades.Usuario ResolverOperadorModulo(string modulo, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;
            return ObtenerOperadorModulo(modulo) ?? usuarioSesion;
        }

        private static string ClaveSessionOperadorModulo(string modulo) => "OperadorModulo_" + (modulo ?? "");

        // Excepcion de permiso desde el POS (2026-10-28, ver docs/DECISIONS.md "Compras propias de la caja desde el POS"): el operador
        // puede modificar y eliminar SIN el permiso "Modificar compra" las compras que el mismo registro y que caen en su caja abierta,
        // de su sucursal. La regla pura esta en CompraPropiaCajaPos; aca se resuelven sus datos. Solo se consulta la caja (base de datos)
        // cuando lo demas ya coincide, y solo cuando falla el permiso normal.
        // En cuentas de produccion la caja puede figurar a nombre de la cuenta o del operador: alcanza con que sea de cualquiera de los dos.
        private bool PuedeOperarCompraPropiaEnPos(bool desdePos, int idCompra, int idCreador, int idSucursalCompra, DateTime fechaCompra,
            Entidades.Usuario operador, Entidades.Usuario sesion)
        {
            if (!desdePos || operador == null || sesion == null || idCompra <= 0) return false;
            if (!WebCore.Helpers.CompraPropiaCajaPos.PuedeOperarSinPermiso(true, idCompra, idCreador, operador.Id, idSucursalCompra, sesion.IdSucursal, true))
                return false;

            var sucursal = _oSucursalN.findById(idSucursalCompra);
            if (sucursal == null || sucursal.IdSucursal <= 0) return false;
            return _oCierreN.validarCajaAbiertaVendedor(fechaCompra, sucursal, operador)
                || (sesion.Id != operador.Id && _oCierreN.validarCajaAbiertaVendedor(fechaCompra, sucursal, sesion));
        }

        private void RegistrarOperadorModulo(string modulo, Entidades.Usuario operador)
        {
            HttpContext.Session.SetString(ClaveSessionOperadorModulo(modulo), System.Text.Json.JsonSerializer.Serialize(operador));
        }

        private Entidades.Usuario ObtenerOperadorModulo(string modulo)
        {
            var json = HttpContext.Session.GetString(ClaveSessionOperadorModulo(modulo));
            return string.IsNullOrEmpty(json) ? null : System.Text.Json.JsonSerializer.Deserialize<Entidades.Usuario>(json);
        }

        // Ver comentario identico en VentasController.ObtenerSessionIdEstable -- ASP.NET Core
        // Session no manda el Set-Cookie hasta el primer write, asi que sin esto el rate-limit
        // por sesion nunca acumula (bug real encontrado y corregido en la verificacion de Batch 5).
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }

        private JsonResult ValidarOperadorModulo(int idUsuario, string clave, string modulo)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            const string mensajeGenerico = "Usuario o contraseña incorrectos.";
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave) || string.IsNullOrWhiteSpace(modulo))
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (validado == null || !validado.Activo)
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            RegistrarOperadorModulo(modulo, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        [HttpGet]
        public IActionResult AutorizarModuloCompras(string returnUrl)
        {
            ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();
            ViewBag.ReturnUrlModuloCompras = WebCore.Helpers.VolverAlOrigen.Normalizar(returnUrl) is { Length: > 0 } destino ? destino : Url.Action("Index", "Home");
            ViewBag.Title = "Autorizar operador";
            ViewBag.Seccion = "Compras";
            return View("~/Views/Compras/AutorizarModulo.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperadorModuloCompras(int idUsuario, string clave)
        {
            return ValidarOperadorModulo(idUsuario, clave, "Compras");
        }

        private List<object> ObtenerUsuariosActivosEmpresaParaCombo()
        {
            var dt = _oUsuarioN.obtenerUsuarios(true);
            if (dt == null || !dt.Columns.Contains("id") || !dt.Columns.Contains("nombre"))
                return new List<object>();

            return dt.AsEnumerable()
                .Select(row => new { id = ValorInt(row, "id"), nombre = ValorString(row, "nombre") })
                .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }

        private int ValorInt(DataRow row, string columna)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return 0;

            int valor;
            return int.TryParse(Convert.ToString(row[columna]), out valor) ? valor : 0;
        }

        private string ValorString(DataRow row, string columna)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return "";

            return Convert.ToString(row[columna]) ?? "";
        }

        // Filas de "Últimos cargados": lo que el permiso deja ver más lo que cargó el propio operador (ver Services/RegistrosRecientes.cs).
        private DataTable ObtenerRecientes(int idSucursal, string tipoCompra, string texto, Entidades.Usuario operador)
        {
            DataTable Leer(int idCreador) => _oCompraN.obtenerUltimasCargadas(idSucursal, tipoCompra, texto, idCreador, WebCore.Services.RegistrosRecientes.Maximo);
            return WebCore.Services.RegistrosRecientes.Visibles(Leer(0), () => Leer(operador.Id),
                fecha => _oUsuarioN.tienePermiso(operador, Entidades.Permisos.Compra.VerCompras, fecha, -1), operador.Id);
        }

        // Ver una compra puntual: el permiso alcanza su fecha, o la cargó el propio operador (que hoy puede ver compras). Sin lo segundo,
        // quien cargó una compra con la fecha equivocada la vería en "Últimos cargados" pero no podría abrirla. No habilita a modificarla.
        private bool PuedeVerCompra(Entidades.Usuario operador, Entidades.Compra compra)
        {
            return _oUsuarioN.tienePermiso(operador, Entidades.Permisos.Compra.VerCompras, compra.FechaCompra, -1)
                || (_oCompraN.TieneUltimasCargadas && operador != null && compra.CreadoPor != null && compra.CreadoPor.Id == operador.Id
                    && _oUsuarioN.tienePermiso(operador, Entidades.Permisos.Compra.VerCompras, DateTime.Today, -1));
        }

        public IActionResult Index(int idSucursal = -1, string tipoCompra = "Todos", string texto = "", DateTime? fechaDesde = null, DateTime? fechaHasta = null, string proveedor = "", string idsProveedor = "", string estadoFactura = "", int idTitular = 0, bool recientes = false, [FromQuery] TramoPedido? pedido = null)
        {
            // Usuario de produccion: exige operador autorizado antes de entrar (Batch 5, ver
            // docs/DECISIONS.md "Login de operador para el modulo Compras"). Port literal de
            // Web/Controllers/ComprasController.cs:48-53.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Compras") == null)
                return RedirectToAction("AutorizarModuloCompras", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });

            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            // Port de Web/Controllers/ComprasController.cs:55-61 -- el permiso se chequea contra
            // el OPERADOR resuelto (para produccion, la persona real ya identificada; para un
            // usuario normal, ResolverOperadorModulo devuelve el mismo user sin cambios).
            var operadorIndex = ResolverOperadorModulo("Compras", _usuarioActual);
            // "Últimos cargados" (2026-12-21, ver docs/DECISIONS.md): ordena por fecha de carga y no usa Desde/Hasta.
            recientes = recientes && _oCompraN.TieneUltimasCargadas;
            if (!_oUsuarioN.tienePermiso(operadorIndex, Entidades.Permisos.Compra.VerCompras, recientes ? DateTime.Today : desde, -1))
            {
                ViewBag.Seccion = "Compras";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            bool permiteMediaRes = PermiteMediaRes();
            string tipoFiltrado = string.IsNullOrWhiteSpace(tipoCompra) ? "Todos" : tipoCompra.Trim();
            if (!permiteMediaRes &&
                string.Equals(tipoFiltrado, Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.MediaRes), StringComparison.OrdinalIgnoreCase))
            {
                tipoFiltrado = "Todos";
            }

            // Filtro de Proveedor (selector multi-seleccion): con IDs es exacto y el texto escrito se ignora.
            var seleccionProveedor = ResolverProveedoresFiltro(idsProveedor);
            string proveedorTexto = seleccionProveedor.Ids.Count > 0 ? "" : (proveedor ?? "").Trim();

            DataTable dt = recientes
                ? ObtenerRecientes(idSucursal, tipoFiltrado, texto ?? "", operadorIndex)
                // Con el rango al revés no se consulta (RangoFechas.cs): obtenerCompras le suma un día al hasta y traía registros.
                : RangoFechas.Invertido(desde, hasta) ? new DataTable()
                : _oCompraN.obtenerCompras(idSucursal, tipoFiltrado, texto ?? "", desde, hasta, null) ?? new DataTable();
            dt = FiltrarPorProveedor(dt, seleccionProveedor.Ids, proveedorTexto);
            // Estado de factura y titular propio de cada compra, y filtros "Factura" y "Titular" (2026-11-09, solo Postgres).
            dt = AgregarInfoFactura(dt, estadoFactura, idTitular);
            // De a 100 (ver Helpers/ListadoPorTramos.cs); los totales de mas abajo son de todo el periodo (dt).
            var (comprasTramo, tramo) = ListadoPorTramos.Cortar(dt, fila => Convert.ToInt32(fila["idCompra"]), pedido ?? new TramoPedido());
            var model = new CompraIndexVm
            {
                Compras = comprasTramo
            };
            ViewBag.Tramo = tramo;
            ViewBag.Recientes = recientes;
            ViewBag.TieneRecientes = _oCompraN.TieneUltimasCargadas;

            ViewBag.Title = "Compras";
            ViewBag.PuedeVerEliminados = WebCore.Helpers.EliminacionRegistroWeb.PuedeVerEliminados(_usuarioActual, _oUsuarioN, Entidades.AuditoriaEliminacion.ModuloCompra);
            ViewBag.Seccion = "Compras";
            ViewBag.Sucursales = _oSucursalN.findAll();
            ViewBag.IdSucursal = idSucursal;
            ViewBag.TipoCompra = tipoFiltrado;
            ViewBag.Texto = texto ?? "";
            ViewBag.Proveedor = proveedorTexto;
            ViewBag.IdsProveedor = string.Join(",", seleccionProveedor.Ids);
            ViewBag.ProveedoresSeleccionados = seleccionProveedor.Items;
            ViewBag.FechaDesde = desde;
            ViewBag.FechaHasta = hasta;
            ViewBag.PermiteMediaRes = permiteMediaRes;
            ViewBag.ComprobantesDisponibles = ComprobantesDisponibles;
            ViewBag.EstadoFactura = estadoFactura ?? "";
            ViewBag.IdTitularFiltro = idTitular;
            ViewBag.MostrarTitulares = ComprobantesDisponibles && MostrarTitulares();
            ViewBag.TitularesOpciones = ComprobantesDisponibles ? ListarTitularesCompra() : new List<WebCore.Models.TitularCompraOpcionVm>();
            ViewBag.MostrarTipoCompraEnListado = MostrarTipoCompraEnListado();
            ViewBag.TotalCantMedias = CalcularTotalCantMedias(dt);
            ViewBag.TotalKg = CalcularTotalKg(dt);
            ViewBag.TotalS = CalcularTotalImporte(dt);

            if (pedido?.Tramo == true)
                return PartialView("~/Views/Compras/_ComprasTabla.cshtml", model);
            return View("~/Views/Compras/Index.cshtml", model);
        }

        public IActionResult Lineas(int idSucursal = -1, string tipoCompra = "Todos", string texto = "", string producto = "", DateTime? fechaDesde = null, DateTime? fechaHasta = null, string proveedor = "", string idsProveedor = "", [FromQuery] LineasVista? modo = null, [FromQuery] TramoPedido? pedido = null)
        {
            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            // Cuenta de produccion: mismo operador que el listado (2026-12-22); antes miraba la cuenta y rechazaba igual.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Compras") == null)
            {
                if (pedido?.Tramo == true) return StatusCode(403, "Autorizate con tu usuario para ver las compras.");
                return RedirectToAction("AutorizarModuloCompras", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            }

            // Port de Web/Controllers/ComprasController.cs:104-109.
            if (!_oUsuarioN.tienePermiso(ResolverOperadorModulo("Compras", _usuarioActual), Entidades.Permisos.Compra.VerCompras, desde, -1))
            {
                ViewBag.Seccion = "Compras";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            bool permiteMediaRes = PermiteMediaRes();
            string tipoFiltrado = string.IsNullOrWhiteSpace(tipoCompra) ? "Todos" : tipoCompra.Trim();
            if (!permiteMediaRes &&
                string.Equals(tipoFiltrado, Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.MediaRes), StringComparison.OrdinalIgnoreCase))
            {
                tipoFiltrado = "Todos";
            }

            // Filtro de Proveedor (selector multi-seleccion): con IDs es exacto y el texto escrito se ignora.
            // Se aplica ANTES del bucle de abajo, que carga cada compra completa (findById_convertToCompra).
            var seleccionProveedor = ResolverProveedoresFiltro(idsProveedor);
            string proveedorTexto = seleccionProveedor.Ids.Count > 0 ? "" : (proveedor ?? "").Trim();

            // Con el rango al revés no se consulta (RangoFechas.cs).
            DataTable dt = RangoFechas.Invertido(desde, RangoFechas.FinDelDiaSiNoTieneHora(hasta))
                ? new DataTable()
                : _oCompraN.obtenerCompras(idSucursal, tipoFiltrado, texto ?? "", desde.Date, hasta.Date, null) ?? new DataTable();
            // Al entrar sin proveedor, el campo Proveedor arranca con la "Descripcion" del Indice y filtra por ella; en los pedidos
            // de la pantalla (tramo) ese campo siempre viaja, asi que vale lo que traiga, aunque este vacio.
            string proveedorDelCampo = proveedorTexto == "" && pedido?.Tramo != true ? texto ?? "" : proveedorTexto;
            dt = FiltrarPorProveedor(dt, seleccionProveedor.Ids, proveedorDelCampo);
            var model = new CompraLineasIndexVm
            {
                IdSucursal = idSucursal,
                TipoCompra = tipoFiltrado,
                Texto = texto ?? "",
                Proveedor = proveedorTexto,
                IdsProveedor = string.Join(",", seleccionProveedor.Ids),
                ProveedoresSeleccionados = seleccionProveedor.Items,
                Producto = producto ?? "",
                FechaDesde = desde,
                FechaHasta = hasta,
                PermiteMediaRes = permiteMediaRes
            };

            // Titular propio de cada compra (solo con 2 o mas titulares; 2026-11-09).
            bool mostrarTitulares = ComprobantesDisponibles && MostrarTitulares();
            var nombresTitular = mostrarTitulares ? ListarTitularesCompra().ToDictionary(t => t.IdTitular, t => t.Nombre) : new Dictionary<int, string>();
            int idTitularPrincipalLineas = mostrarTitulares ? IdTitularPrincipal() : 0;

            // Todas las compras del listado con sus lineas de una vez (antes, varias consultas por cada compra).
            var comprasConLineas = _oCompraN.cargarComprasConLineas(dt.AsEnumerable()
                .Where(fila => fila["idCompra"] != DBNull.Value).Select(fila => Convert.ToInt32(fila["idCompra"])));

            foreach (DataRow row in dt.Rows)
            {
                int idCompra = row["idCompra"] == DBNull.Value ? 0 : Convert.ToInt32(row["idCompra"]);
                if (idCompra <= 0 || model.Compras.Any(x => x.IdCompra == idCompra))
                    continue;

                Negocio.CompraConLineas? compraConLineas;
                if (!comprasConLineas.TryGetValue(idCompra, out compraConLineas))
                    continue;

                Entidades.Compra compra = compraConLineas.Compra;
                var lineas = ConstruirLineasCompra(compraConLineas);
                if (!string.IsNullOrWhiteSpace(producto))
                    lineas = lineas.Where(x => CoincideProducto(x.Codigo, x.Producto, producto)).ToList();

                if (lineas.Count == 0)
                    continue;

                float total = row.Table.Columns.Contains("totalS") && row["totalS"] != DBNull.Value
                    ? Convert.ToSingle(row["totalS"])
                    : compra.getImporteCompra(compra, compra.LineasMediasReses, compra.LineasCortes);

                var grupo = new CompraLineasGrupoVm
                {
                    IdCompra = compra.IdCompra,
                    FechaCompra = compra.FechaCompra,
                    Creado = compra.Creado,
                    IdProveedor = compra.Proveedor != null ? compra.Proveedor.IdPersona : 0,
                    CollapseId = "compraLineas_" + compra.IdCompra,
                    Titulo = "COMPRA ID: " + compra.IdCompra,
                    Subtitulo = compra.FechaCompra.ToString("dd/MM/yyyy HH:mm"),
                    ResumenCompacto = compra.FechaCompra.ToString("dd/MM/yyyy HH:mm"),
                    ResumenSecundario = compra.Proveedor != null ? compra.Proveedor.RazonSocial : "-",
                    TotalTexto = total.ToString("N2"),
                    TotalImporte = Convert.ToDecimal(total),
                    TotalKg = lineas.Sum(x => x.CantidadKg),
                    EditUrl = Url.Action("Editar", "Compras", new { id = compra.IdCompra, origen = "layout" }) ?? ""
                };

                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Fecha", Valor = compra.FechaCompra.ToString("dd/MM/yyyy HH:mm") });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Proveedor", Valor = compra.Proveedor != null ? compra.Proveedor.RazonSocial : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sucursal", Valor = compra.Sucursal != null ? compra.Sucursal.SucursalNombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Tipo de compra", Valor = string.IsNullOrWhiteSpace(compra.TipoCompra) ? "-" : compra.TipoCompra });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Nro/comprobante", Valor = string.IsNullOrWhiteSpace(compra.NroRemito) ? "-" : compra.NroRemito });
                if (mostrarTitulares && Negocio.ValidacionComprobanteCompra.TipoCompraAdmiteComprobantes(compra.TipoCompra))
                {
                    int idTitularCompra = compra.IdTitular ?? idTitularPrincipalLineas;
                    string nombreTitular;
                    grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Titular", Valor = nombresTitular.TryGetValue(idTitularCompra, out nombreTitular) ? nombreTitular : "-" });
                }

                grupo.Lineas.AddRange(lineas);
                model.Compras.Add(grupo);
            }

            ViewBag.Title = "Lineas de compra";
            ViewBag.Seccion = "Compras";
            ViewBag.Sucursales = _oSucursalN.findAll();

            var (registrosTramo, tramo) = LineasListados.Compras.Preparar(model.Compras, modo, pedido);
            model.Compras = registrosTramo;
            ViewBag.Tramo = tramo;
            if (pedido?.Tramo == true)
            {
                ViewBag.VistaTarjetas = "~/Views/Compras/_LineasTarjetas.cshtml";
                return PartialView("~/Views/Shared/_LineasTramo.cshtml", model);
            }

            return View("~/Views/Compras/Lineas.cshtml", model);
        }

        // Detalle de una compra (cabecera + lineas) para el expandible de Compras/Index. Se carga
        // por AJAX solo cuando el usuario abre la fila (mismo patron que StockController.Detalle).
        public IActionResult Detalle(int idCompra)
        {
            Entidades.Compra compra = _oCompraN.findById_convertToCompra(idCompra);
            if (compra == null || compra.IdCompra <= 0)
            {
                ViewBag.ComprasDetalleError = "No se encontraron los detalles de la compra.";
                return PartialView("~/Views/Compras/_ComprasDetalle.cshtml", null);
            }

            // Port de Web/Controllers/ComprasController.cs:803-812 -- chequeo contra el operador
            // resuelto, no contra el usuario de sesion directamente: sin esto, expandir una fila
            // fallaria para el operador de produccion aunque Index ya lo haya dejado entrar.
            var operadorDetalle = ResolverOperadorModulo("Compras", _usuarioActual);
            if (!PuedeVerCompra(operadorDetalle, compra))
            {
                ViewBag.ComprasDetalleError = "No tiene permisos para consultar esta compra.";
                return PartialView("~/Views/Compras/_ComprasDetalle.cshtml", null);
            }

            // compra.LineasCortes/LineasMediasReses (las del entity que arma findById_convertToCompra)
            // NO quedan pobladas de forma confiable -- se recalcula desde las mismas 2 fuentes que
            // usa el resto del controller (ver comentario identico en el original).
            var cortes = _oCompraN.convertCortesPorCompraToList(compra.IdCompra) ?? new List<Entidades.CortePorCompra>();
            var lineas = cortes
                .Select(corte => new StockLineaDetalleVm
                {
                    Codigo = corte.Corte != null ? corte.Corte.Codigo.ToString() : "-",
                    Producto = corte.Corte != null ? corte.Corte.CorteDesc : "-",
                    CantidadKgTexto = corte.CantKgs.ToString("N3"),
                    Balanza = corte.Balanza,
                    CreadoTexto = FormatearFechaHora(corte.Creado),
                    CantidadKg = Convert.ToDecimal(corte.CantKgs)
                })
                .ToList();

            float cantidadKg = cortes.Sum(c => c.CantKgs);
            float totalImporte = cortes.Sum(c => c.CantKgs * c.precioKgs);

            if (EsTipoMediaRes(compra.TipoCompra))
            {
                var medias = _oCompraN.obtenerMediasPorCompra(compra.IdCompra);
                foreach (DataRow mediaRow in medias.Rows)
                {
                    float kg = mediaRow["kgMedia"] != DBNull.Value ? Convert.ToSingle(mediaRow["kgMedia"]) : 0f;
                    float precio = mediaRow["precioMedia"] != DBNull.Value ? Convert.ToSingle(mediaRow["precioMedia"]) : 0f;
                    cantidadKg += kg;
                    totalImporte += kg * precio;
                }
            }

            var detalle = new CompraIndexDetalleVm
            {
                IdCompra = compra.IdCompra,
                FechaCompra = compra.FechaCompra,
                NumeroDocumento = compra.NroRemito ?? "",
                Proveedor = compra.Proveedor != null ? compra.Proveedor.RazonSocial : "",
                TipoCompra = compra.TipoCompra ?? "",
                Cantidad = cantidadKg,
                CantidadMedias = compra.CantMedias ?? 0,
                Total = totalImporte,
                Sucursal = compra.Sucursal != null ? compra.Sucursal.SucursalNombre : "",
                Observaciones = compra.Observaciones ?? "",
                Estado = compra.Estado ?? "",
                EnCtaCte = compra.EnCtaCte,
                UsuarioCreacion = compra.CreadoPor != null ? compra.CreadoPor.Nombre : "",
                FechaCreacion = compra.Creado,
                UsuarioActualizacion = compra.ActualizadoPor != null ? compra.ActualizadoPor.Nombre : "",
                FechaActualizacion = compra.Actualizado,
                Lineas = lineas
            };

            return PartialView("~/Views/Compras/_ComprasDetalle.cshtml", detalle);
        }

        [HttpGet]
        public IActionResult BuscarCorte(string q = "")
        {
            try
            {
                int idEmpresaSesion = _usuarioActual.IdEmpresa > 0 ? _usuarioActual.IdEmpresa : _empresa.IdEmpresa;
                var productos = idEmpresaSesion > 0
                    ? (_oCorteN.ObtenerCortesPorEmpresa(idEmpresaSesion, false) ?? new List<Entidades.Corte>())
                    : (_oCorteN.findAllCortes(false, 0) ?? new List<Entidades.Corte>());
                if (!string.IsNullOrWhiteSpace(q))
                {
                    string filtro = q.Trim();
                    productos = productos.Where(p =>
                        (!string.IsNullOrWhiteSpace(p.CorteDesc) && p.CorteDesc.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        p.Codigo.ToString().IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                }

                var resultado = productos.Take(200).Select(p => new
                {
                    id = p.IdCorte,
                    codigo = p.Codigo,
                    nombre = p.CorteDesc,
                    precio = p.PrecioKg
                }).ToList();

                return Json(resultado);
            }
            catch
            {
                return Json(new List<object>());
            }
        }

        [HttpGet]
        public IActionResult BuscarCortePorCodigo(long? codigo)
        {
            if (!codigo.HasValue || codigo.Value <= 0)
                return Json(new { ok = false, mensaje = "Código inválido." });

            int idEmpresaSesion = _usuarioActual.IdEmpresa > 0 ? _usuarioActual.IdEmpresa : _empresa.IdEmpresa;
            var corte = idEmpresaSesion > 0
                ? _oCorteN.findCorteByCodigoEmpresa(codigo.Value, idEmpresaSesion, false)
                : _oCorteN.findCorteByCodigo(codigo.Value, false);
            if (corte == null || corte.IdCorte <= 0)
                return Json(new { ok = false, mensaje = "No se encontró el producto." });

            return Json(new
            {
                ok = true,
                id = corte.IdCorte,
                codigo = corte.Codigo,
                nombre = corte.CorteDesc,
                precio = corte.PrecioKg
            });
        }

        // A la pantalla que abrio la compra o, si no vino, al listado de Compras.
        private IActionResult VolverAlOrigenOListado()
        {
            string urlVolver = ViewBag.UrlVolver as string ?? "";
            return urlVolver != "" ? LocalRedirect(urlVolver) : RedirectToAction("Index");
        }

        public IActionResult Editar(int id = 0, string origen = "layout", int desdeEliminado = 0, string returnUrl = "")
        {
            // Pantalla desde la que se abrio la compra (Helpers/VolverAlOrigen.cs): Volver, Cancelar, Guardar y Eliminar regresan ahi.
            ViewBag.UrlVolver = WebCore.Helpers.VolverAlOrigen.Normalizar(returnUrl);

            Entidades.Usuario user = _usuarioActual;
            string origenNormalizado = NormalizarOrigen(origen);
            bool desdePos = EsOrigenPos(origenNormalizado);
            bool enModal = EsOrigenModal(origenNormalizado);

            // Usuario de produccion: exige operador autorizado solo en la pantalla completa, no
            // en el modo embebido en POS (desdePos) -- Batch 5, port literal de
            // Web/Controllers/ComprasController.cs:193-198.
            if (!desdePos && user.EsUsuarioProduccion && ObtenerOperadorModulo("Compras") == null)
            {
                // En modal un redirect a la pantalla de autorizacion se renderizaria adentro del modal.
                if (enModal)
                    return StatusCode(403, "Para operar compras hay que autorizar el modulo Compras desde el menu.");

                return RedirectToAction("AutorizarModuloCompras", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            }

            // Port de Web/Controllers/ComprasController.cs:200-206.
            var operador = ResolverOperadorModulo("Compras", user);
            string permiso = id > 0 ? Entidades.Permisos.Compra.ModificarCompra : Entidades.Permisos.Compra.NuevaCompra;
            int idCreador = operador.Id;

            Entidades.Compra compra = null;
            if (id > 0)
            {
                compra = _oCompraN.findById_convertToCompra(id);
                if (compra == null || compra.IdCompra == 0)
                    return WebCore.Helpers.EliminacionRegistroWeb.ResolverRegistroEliminado(this, user, _oUsuarioN, _auditoriaEliminacionN,
                        Entidades.AuditoriaEliminacion.ModuloCompra, id, "Compras") ?? NotFound();

                idCreador = compra.CreadoPor != null ? compra.CreadoPor.Id : operador.Id;
            }

            // Port de Web/Controllers/ComprasController.cs:218-229.
            DateTime fechaPermiso = compra != null ? compra.FechaCompra : DateTime.Today;
            // Compra propia de la caja abierta, desde el POS: se puede abrir sin el permiso (ver PuedeOperarCompraPropiaEnPos).
            bool ofreceAutorizacion = false;
            if (!_oUsuarioN.tienePermiso(operador, permiso, fechaPermiso, idCreador)
                && !(compra != null && PuedeOperarCompraPropiaEnPos(desdePos, compra.IdCompra, idCreador,
                        compra.Sucursal != null ? compra.Sucursal.IdSucursal : 0, compra.FechaCompra, operador, user)))
            {
                // Compra guardada que puede ver pero no modificar (pantalla completa): se abre en solo lectura y el boton
                // "Modificar" pide la autorizacion de otro usuario.
                if (compra != null && !desdePos && !enModal
                    && PuedeVerCompra(operador, compra))
                {
                    var autorizacion = EvaluarPermiso(Negocio.AutorizacionesRegistro.AccionModificacion, compra.IdCompra,
                        fechaPermiso, permiso, idCreador, operador, "");
                    if (autorizacion.PuedeAutorizarse) ViewBag.AutorizacionEdicion = autorizacion.Rechazo;
                    ofreceAutorizacion = autorizacion.Permitido || autorizacion.PuedeAutorizarse;
                }
            }
            else
            {
                ofreceAutorizacion = true;
            }

            if (!ofreceAutorizacion)
            {
                if (desdePos || enModal)
                    return StatusCode(403, "No tiene permisos para operar compras.");

                TempData["AlertType"] = "warning";
                TempData["AlertTitle"] = "Permisos";
                TempData["AlertMsg"] = "No tiene permisos para operar compras.";
                return VolverAlOrigenOListado();
            }

            var model = compra != null
                ? CrearViewModelEdicion(compra, user, origenNormalizado)
                : CrearViewModelNuevo(user, origenNormalizado);

            // Recuperar una compra eliminada: alta precargada con sus datos (solo pantalla completa, nunca dentro de un modal).
            if (compra == null && desdeEliminado > 0 && !desdePos && !enModal)
            {
                string errorRecuperar = PrecargarDesdeEliminada(model, user, desdeEliminado);
                if (errorRecuperar != "")
                {
                    TempData["AlertType"] = "warning";
                    TempData["AlertTitle"] = "Recuperar compra";
                    TempData["AlertMsg"] = errorRecuperar;
                    return VolverAlOrigenOListado();
                }
            }

            model.SubmissionToken = Guid.NewGuid().ToString("N");
            model.EnModal = enModal;
            CargarViewBags(model, user);

            // Titular propio y factura del proveedor (2026-11-09, solo Postgres): selectores y alta de factura en Editar.cshtml.
            ViewBag.ComprobantesDisponibles = ComprobantesDisponibles && !desdePos && !enModal;
            if (ComprobantesDisponibles)
            {
                ViewBag.MostrarTitulares = MostrarTitulares();
                ViewBag.TitularesOpciones = ListarTitularesCompra();
                ViewBag.IdTitularPrincipal = IdTitularPrincipal();
                ViewBag.AlicuotaDefault = WebCore.Helpers.ComprasComprobantesSettings.AlicuotaIvaDefault;
                ViewBag.Alicuotas = WebCore.Helpers.ComprasComprobantesSettings.Alicuotas;
                ViewBag.TiposComprobante = Entidades.TiposComprobanteCompra.Todos;
                if (compra != null) ViewBag.DetalleComprobantes = ComprobanteN.ObtenerDetalle(compra.IdCompra);
            }

            if (compra != null)
                ViewBag.LeyendaAutorizacion = WebCore.Helpers.PermisoRegistroHelper.Leyenda(
                    _empresa, Negocio.AutorizacionesRegistro.ModuloCompras, compra.IdCompra);

            // Boton Eliminar: pantalla completa y modal del POS (compras propias de la caja); no dentro del modal de la cta cte.
            if (!enModal)
            {
                var botonEliminar = CrearBotonEliminar(compra, user, operador, desdePos);
                if (botonEliminar != null) botonEliminar.UrlVolver = ViewBag.UrlVolver;
                ViewBag.EliminarRegistro = botonEliminar;
            }

            if (desdePos || enModal)
                return PartialView("~/Views/Compras/Editar.cshtml", model);

            return View("~/Views/Compras/Editar.cshtml", model);
        }

        // Permiso por fecha de una compra (PermisoRegistroHelper). El operador ya se identifico con su clave (login propio o
        // autorizacion del modulo Compras), asi que solo puede hacer falta que autorice otro usuario.
        private WebCore.Helpers.ResultadoPermisoRegistro EvaluarPermiso(string accion, int idRegistro, DateTime fecha, string permiso,
            int? idCreador, Entidades.Usuario operador, string mensajeRechazo)
        {
            var pedido = WebCore.Helpers.PedidoPermisoRegistro.Crear(Negocio.AutorizacionesRegistro.ModuloCompras, accion,
                idRegistro, fecha, permiso, idCreador, _usuarioActual, operador, operador, operadorConClave: true);
            return WebCore.Helpers.PermisoRegistroHelper.Evaluar(HttpContext.Session, _oUsuarioN, pedido, operador, mensajeRechazo);
        }

        public IActionResult NuevaCompra(string origen = "layout")
        {
            return RedirectToAction("Editar", new { id = 0, origen });
        }

        public IActionResult ModificarCompra(int id, string origen = "layout", string returnUrl = "")
        {
            return RedirectToAction("Editar", new { id, origen, returnUrl });
        }

        // ===== Eliminar una compra (2026-10-22, ver docs/DECISIONS.md "Eliminar compras, stock y movimientos") =====
        // El registro se BORRA; queda la foto completa en la auditoria (Registros eliminados). Cta cte del proveedor: asiento
        // contrario. Siempre revalida usuario y contraseña, y el permiso se evalua con la persona que puso la clave.

        // Precarga el alta (model, ya creado por CrearViewModelNuevo) con la cabecera y las lineas de una compra eliminada que quedaron
        // en la auditoria. Devuelve "" si salio bien o el motivo por el que no se puede. Las lineas cuyo producto ya no existe se
        // omiten y se avisa en el cartel. Se guarda como compra NUEVA (ver EliminacionRegistroWeb.CargarParaRecuperar).
        private string PrecargarDesdeEliminada(CompraEditVm model, Entidades.Usuario user, int idAuditoria)
        {
            var auditoria = WebCore.Helpers.EliminacionRegistroWeb.CargarParaRecuperar(_auditoriaEliminacionN, _oUsuarioN, user, idAuditoria,
                Entidades.AuditoriaEliminacion.ModuloCompra, out string error);
            if (auditoria == null) return error;

            var proveedor = auditoria.IdPersona.HasValue ? _oPersonaN.findById(auditoria.IdPersona.Value) : null;
            model.TipoCompra = auditoria.TipoRegistro ?? model.TipoCompra;
            model.TiposCompraDisponibles = ObtenerTiposCompraDisponibles(model.PermiteMediaRes, false, model.TipoCompra);
            if (auditoria.IdSucursal.HasValue)
            {
                model.IdSucursal = auditoria.IdSucursal.Value;
                model.SucursalNombre = auditoria.SucursalNombre ?? model.SucursalNombre;
            }
            if (auditoria.FechaRegistro.HasValue) model.FechaCompra = auditoria.FechaRegistro.Value;
            if (proveedor != null && proveedor.IdPersona > 0)
            {
                model.IdProveedor = proveedor.IdPersona;
                model.ProveedorNombre = proveedor.RazonSocial;
                model.ProveedorCuit = proveedor.Cuit;
            }
            model.EnCtaCte = auditoria.EnCtaCte == true;
            model.NroRemito = auditoria.NroRemito ?? "";
            model.Observaciones = auditoria.Observaciones ?? "";
            model.CantMedias = auditoria.CantMedias;
            model.KgsMedias = auditoria.KgsMedias.HasValue ? (float?)auditoria.KgsMedias.Value : null;

            var avisos = new List<string>();
            model.Lineas.Clear();
            int index = 0;
            foreach (var linea in auditoria.Lineas)
            {
                if (EsTipoMediaRes(model.TipoCompra))
                {
                    index++;
                    float kg = (float)(linea.CantKg ?? 0);
                    float precio = (float)(linea.PrecioKg ?? 0);
                    model.Lineas.Add(new CompraLineaVm
                    {
                        Index = index,
                        TipoLinea = "MediaRes",
                        NroTropa = WebCore.Helpers.EliminacionRegistroWeb.TropaDe(linea.Detalle),
                        KgMedia = kg,
                        PrecioMedia = precio,
                        TotalLinea = kg * precio
                    });
                    continue;
                }

                var corte = linea.IdCorte.HasValue ? _oCorteN.findCorteById(linea.IdCorte.Value, false) : null;
                if (corte == null || corte.IdCorte <= 0)
                {
                    avisos.Add("Se omitió la línea de «" + linea.Producto + "» porque el producto ya no existe.");
                    continue;
                }

                index++;
                float cantKgs = (float)(linea.CantKg ?? 0);
                float precioKg = (float)(linea.PrecioKg ?? 0);
                model.Lineas.Add(new CompraLineaVm
                {
                    Index = index,
                    TipoLinea = "Corte",
                    IdCorte = corte.IdCorte,
                    Codigo = corte.Codigo,
                    CorteNombre = corte.CorteDesc,
                    CantKgs = cantKgs,
                    PrecioKg = precioKg,
                    ActualizarPrecioVenta = false,
                    Balanza = WebCore.Helpers.EliminacionRegistroWeb.DetalleTiene(linea.Detalle, "Balanza"),
                    TotalLinea = cantKgs * precioKg
                });
            }

            // Clave propia: no se mezcla con el borrador de una compra nueva comun.
            model.DraftKey = BuildDraftKey(user, model.IdSucursal, "recuperada" + auditoria.Id, 0);
            RecalcularTotales(model);
            ViewBag.RecuperandoEliminado = WebCore.Helpers.EliminacionRegistroWeb.TextoRecuperando(auditoria, "la compra", avisos);
            return "";
        }

        // Modelo del boton Eliminar de Compras/Editar, o null si no corresponde mostrarlo (compra nueva o sin permiso).
        // Una sesion normal lo ve solo si puede modificar esa compra; la cuenta de produccion siempre (la persona se valida al confirmar).
        // Desde el POS (desdePos) tambien lo ve quien opera una compra propia de su caja abierta (sin el permiso, ver PuedeOperarCompraPropiaEnPos);
        // el VM viaja con origen "pos" y, al terminar, el JS recarga Mis actividades en vez de navegar al listado.
        private WebCore.Models.EliminarRegistroVm? CrearBotonEliminar(Entidades.Compra? compra, Entidades.Usuario user, Entidades.Usuario operador, bool desdePos)
        {
            if (compra == null || compra.IdCompra <= 0) return null;

            int idCreador = compra.CreadoPor != null ? compra.CreadoPor.Id : -1;
            if (!user.EsUsuarioProduccion && !user.Admin
                && !_oUsuarioN.tienePermiso(user, Entidades.Permisos.Compra.ModificarCompra, compra.FechaCompra, idCreador)
                && !PuedeOperarCompraPropiaEnPos(desdePos, compra.IdCompra, idCreador,
                        compra.Sucursal != null ? compra.Sucursal.IdSucursal : 0, compra.FechaCompra, operador, user))
                return null;

            var vm = WebCore.Helpers.EliminacionRegistroWeb.CrearVm(
                Entidades.AuditoriaEliminacion.ModuloCompra, compra.IdCompra, "la compra",
                Url.Action("PrevisualizarEliminar", "Compras"), Url.Action("Eliminar", "Compras"), Url.Action("Index", "Compras"),
                user, _oUsuarioN);
            if (desdePos)
            {
                vm.Origen = "pos";
                vm.AlEliminar = "pos-mis-actividades";
            }
            return vm;
        }

        [HttpGet]
        public IActionResult PrevisualizarEliminar(int id)
        {
            var vista = id > 0 ? _oCompraN.obtenerVistaPreviaEliminacion(id) : null;
            if (vista == null)
                return Json(new { ok = false, mensaje = "La compra no existe o ya fue eliminada." });
            if (vista.Modulo != Entidades.AuditoriaEliminacion.ModuloCompra)
                return Json(new { ok = false, mensaje = "Este registro no es una compra: se elimina desde Stock." });

            return Json(WebCore.Helpers.EliminacionRegistroWeb.VistaPreviaJson(vista));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id, string motivo, int idUsuarioAutoriza, string clave, bool confirmarCajaCerrada = false, string origen = "")
        {
            try
            {
                // 1) Usuario y contraseña, siempre (limite de intentos por sesion).
                var auth = WebCore.Helpers.ReautenticacionEliminacion.Validar(HttpContext.Session, _usuarioActual, idUsuarioAutoriza, clave, _oUsuarioN);
                if (!auth.Ok) return Json(WebCore.Helpers.EliminacionRegistroWeb.RevalidacionFallidaJson(auth));
                var persona = auth.Usuario;

                var vista = id > 0 ? _oCompraN.obtenerVistaPreviaEliminacion(id) : null;
                if (vista == null)
                    return Json(new { ok = false, mensaje = "La compra no existe o ya fue eliminada." });
                if (vista.Modulo != Entidades.AuditoriaEliminacion.ModuloCompra)
                    return Json(new { ok = false, mensaje = "Este registro no es una compra: se elimina desde Stock." });

                // 2) Permiso de quien puso la clave (el mismo que para modificar la compra, con su limite de fecha). Desde el POS
                // (origen=pos) tambien vale una compra propia de su caja abierta, sin el permiso (ver PuedeOperarCompraPropiaEnPos).
                bool eliminaDesdePos = EsOrigenPos(NormalizarOrigen(origen));
                if (!persona.Admin && !_oUsuarioN.tienePermiso(persona, Entidades.Permisos.Compra.ModificarCompra, vista.FechaRegistro, vista.IdUsuarioCreador)
                    && !PuedeOperarCompraPropiaEnPos(eliminaDesdePos, vista.IdRegistro, vista.IdUsuarioCreador, vista.IdSucursal, vista.FechaRegistro, persona, _usuarioActual))
                    return Json(new { ok = false, mensaje = persona.Nombre + " no tiene permiso para eliminar esta compra (o su fecha queda fuera de lo que su permiso permite)." });

                // 3) Caja ya cerrada: el egreso opuesto cae en la caja actual y la original queda sin ese reverso -> se avisa y se confirma.
                var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
                var cajasCerradas = new List<Entidades.CierreCaja>();
                if (vista.Egreso != null && vista.Egreso.Id > 0 && vista.Egreso.Monto != 0)
                {
                    int idSucursalEgreso = vista.Egreso.Sucursal != null ? vista.Egreso.Sucursal.idSucursal : vista.IdSucursal;
                    cajasCerradas = cajaCerradaN.Evaluar(new Negocio.CajaCerradaConsulta(vista.Egreso.CreadoPor, idSucursalEgreso, vista.Egreso.Fecha));
                    if (cajasCerradas.Count > 0 && !confirmarCajaCerrada)
                    {
                        return Json(WebCore.Helpers.CajaCerradaRespuesta.Confirmacion(
                            cajasCerradas,
                            new List<string> { WebCore.Helpers.CajaCerradaRespuesta.LineaImporte("Se elimina la compra #" + vista.IdRegistro, vista.Egreso.Monto, 0) },
                            "eliminar",
                            "El egreso opuesto se registra con la fecha de hoy, en la caja actual de quien elimina: la caja cerrada queda sin ese reverso."));
                    }
                }

                // 4) Eliminacion (borrado + auditoria + cta cte + caja, en una transaccion).
                var resultado = _oCompraN.eliminarCompra(id, Entidades.AuditoriaEliminacion.ModuloCompra, motivo, persona, _usuarioActual, WebCore.Helpers.ClientIp.Obtener(HttpContext));
                if (!resultado.Ok)
                    return Json(new { ok = false, mensaje = resultado.Mensaje });

                cajaCerradaN.Registrar(
                    Entidades.AuditoriaCierreCaja.OrigenCompra, id, Entidades.AuditoriaCierreCaja.AccionEliminacion,
                    cajasCerradas, persona.Id, persona.Nombre,
                    vista.Egreso != null ? (double?)vista.Egreso.Monto : null, null, null, null,
                    "Se eliminó la compra. Motivo: " + resultado.Auditoria.Motivo);

                return Json(new
                {
                    ok = true,
                    mensaje = "La compra se eliminó.",
                    advertencia = resultado.Advertencia ?? "",
                    redirectUrl = Url.Action("Index", "Compras")
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Error al eliminar la compra " + id + ": " + ex);
                return Json(new { ok = false, mensaje = "Error al eliminar la compra. " + ex.Message });
            }
        }

        // Guarda contra doble-submit real: se vio en produccion (datos reales del usuario, no
        // solo el guard de boton) que la MISMA compra en cuenta corriente se registraba dos veces
        // con ~15s de diferencia. SubmissionToken (CompraEditVm) se genera una sola vez por carga
        // de pagina (GET Editar) y viaja en el form. Cualquier reintento de ESTE mismo formulario
        // comparte el mismo token y queda bloqueado. MemoryCache.Add es atomico (a diferencia de
        // Get+Set): no hay ventana de carrera entre chequear y marcar el lock en si. Ver
        // docs/DECISIONS.md.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Guardar(CompraEditVm model, string returnUrl = "")
        {
            // TODO(claude): el original usa Session.SessionID como parte de la clave de lock
            // SOLO cuando no llega SubmissionToken (nunca pasa en el flujo real, Editar siempre lo
            // genera) -- WebCore no tiene middleware de sesion configurado todavia, se usa un
            // valor fijo para esa rama de respaldo en vez de arriesgar una excepcion accediendo a
            // HttpContext.Session sin configurar.
            string claveLock = ClaveLockGuardarCompra("stub", model != null ? model.SubmissionToken : null);
            if (!MemoryCache.Default.Add(claveLock, true, DateTimeOffset.UtcNow.AddMinutes(30)))
            {
                return Json(new { ok = false, mensaje = "Esta compra ya se guardó (o se está guardando). Si necesitás registrar otra, volvé a abrir el formulario." });
            }

            IActionResult Fallo(string mensaje)
            {
                MemoryCache.Default.Remove(claveLock);
                return Json(new { ok = false, mensaje = mensaje });
            }

            try
            {
                Entidades.Usuario user = _usuarioActual;
                // Bug real encontrado de paso (2026-09-09, ver docs/DECISIONS.md "Batch B"):
                // "operador" quedaba igual a "user" sin resolver -- para un usuario de produccion,
                // CreadoPor/ActualizadoPor (mas abajo) quedaban atribuidos a la cuenta compartida
                // en vez del operador real. Port de Web/Controllers/ComprasController.cs:401.
                Entidades.Usuario operador = ResolverOperadorModulo("Compras", user);

                string origenNormalizado = NormalizarOrigen(model != null ? model.Origen : null);
                bool desdePos = EsOrigenPos(origenNormalizado);
                bool enModal = EsOrigenModal(origenNormalizado);

                if (model == null)
                    return Fallo("No se recibieron datos de la compra.");

                if (desdePos)
                {
                    model.IdSucursal = user.IdSucursal;
                }

                // Kgs.Medias viaja como "1267.00" (punto decimal): el binder de es-AR lo leia como 126700
                // (punto = miles). Se relee con la regla fija punto/coma = decimal.
                if (WebCore.Helpers.NumeroDecimalPunto.TryParse(Request.Form["KgsMedias"], out float kgsMediasPosteado))
                {
                    model.KgsMedias = kgsMediasPosteado;
                    ModelState.Remove("KgsMedias");
                }

                string errorValidacion = ValidarModelo(model, user, desdePos);
                if (!string.IsNullOrWhiteSpace(errorValidacion))
                    return Fallo(errorValidacion);

                Entidades.Compra compraActual = null;
                if (model.IdCompra > 0)
                {
                    compraActual = _oCompraN.findById_convertToCompra(model.IdCompra);
                    if (compraActual == null || compraActual.IdCompra == 0)
                        return Fallo("No se encontró la compra a modificar.");
                }

                // Fecha a un mes o más de hoy: se pregunta antes de seguir (2026-12-21, ver docs/DECISIONS.md). Va antes del permiso: con el
                // año mal escrito, lo primero es corregirlo y no pedir la autorización de otro usuario.
                object avisoFecha = WebCore.Helpers.FechaSospechosaRespuesta.SiHaceFalta(
                    model.FechaCompra, compraActual != null ? (DateTime?)compraActual.FechaCompra : null, model.FechaConfirmada, DateTime.Today);
                if (avisoFecha != null)
                {
                    // Igual que Fallo(): se libera el lock para poder reenviar el mismo formulario.
                    MemoryCache.Default.Remove(claveLock);
                    return Json(avisoFecha);
                }

                // Egreso de caja ORIGINAL de la compra (solo las de POS lo tienen), leido antes de modificar nada: es lo
                // que une la compra con una caja. Cambios en cajas cerradas (2026-10-06, ver docs/DECISIONS.md).
                Entidades.EgresoCaja egresoOriginalCompra = compraActual != null ? _oCierreN.findEgresoCajaPorCompra(model.IdCompra) : null;

                // Port de Web/Controllers/ComprasController.cs:426-430.
                string permisoGuardar = model.IdCompra > 0 ? Entidades.Permisos.Compra.ModificarCompra : Entidades.Permisos.Compra.NuevaCompra;
                DateTime fechaPermisoGuardar = model.FechaCompra;
                int idCreadorGuardar = compraActual != null && compraActual.CreadoPor != null ? compraActual.CreadoPor.Id : operador.Id;
                // Compra propia de la caja abierta, desde el POS: se puede guardar sin el permiso (se evalua sobre la compra original;
                // la fecha nueva la valida validarCajaAbiertaVendedor mas abajo).
                WebCore.Helpers.ResultadoPermisoRegistro permisoCompra = null;
                if (!_oUsuarioN.tienePermiso(operador, permisoGuardar, fechaPermisoGuardar, idCreadorGuardar)
                    && !(compraActual != null && PuedeOperarCompraPropiaEnPos(desdePos, compraActual.IdCompra, idCreadorGuardar,
                            compraActual.Sucursal != null ? compraActual.Sucursal.IdSucursal : 0, compraActual.FechaCompra, operador, user)))
                {
                    // Autorizacion de otro usuario pedida en la misma pantalla (el operador ya entro con su clave).
                    permisoCompra = EvaluarPermiso(
                        model.IdCompra > 0 ? Negocio.AutorizacionesRegistro.AccionModificacion : Negocio.AutorizacionesRegistro.AccionAlta,
                        model.IdCompra, fechaPermisoGuardar, permisoGuardar,
                        model.IdCompra > 0 ? (int?)idCreadorGuardar : null, operador, "No tiene permisos para guardar esta compra.");
                    if (!permisoCompra.Permitido)
                    {
                        // Igual que Fallo(): se libera el lock para poder reintentar con el mismo formulario.
                        MemoryCache.Default.Remove(claveLock);
                        return Json(permisoCompra.Rechazo);
                    }
                }

                Entidades.Persona proveedor = _oPersonaN.findById(model.IdProveedor);
                if (proveedor == null || proveedor.IdPersona <= 0)
                    return Fallo("Seleccione un proveedor válido.");

                Entidades.Sucursal sucursal = _oSucursalN.findById(model.IdSucursal);
                if (sucursal == null || sucursal.IdSucursal <= 0)
                    return Fallo("Seleccione una sucursal válida.");

                var compra = compraActual ?? new Entidades.Compra();
                compra.IdCompra = model.IdCompra;
                compra.NroRemito = (model.NroRemito ?? string.Empty).Trim();
                compra.FechaCompra = model.FechaCompra;
                compra.Proveedor = proveedor;
                compra.TipoCompra = model.TipoCompra;
                compra.CantMedias = model.CantMedias;
                compra.KgsMedias = model.KgsMedias;
                compra.Observaciones = (model.Observaciones ?? string.Empty).Trim();
                compra.Sucursal = sucursal;
                compra.EnCtaCte = model.EnCtaCte;
                // Titular propio (2026-11-09, solo Postgres). En un alta se toma el elegido y se valida; en una edicion NO se toca
                // desde aca: se cambia desde el modal Comprobantes, que ademas avisa si la compra ya tiene comprobantes.
                if (ComprobantesDisponibles && model.IdCompra == 0)
                {
                    int? idTitularElegido = model.IdTitular.HasValue && model.IdTitular.Value > 0 ? model.IdTitular : null;
                    string errorTitular = ComprobanteN.ErrorSiTitularNoDisponible(idTitularElegido);
                    if (errorTitular != null) return Fallo(errorTitular);
                    compra.IdTitular = idTitularElegido;
                }
                compra.Estado = compraActual != null ? compraActual.Estado ?? "" : "";
                // Atribucion al operador real, no a la cuenta de produccion -- mismo criterio que
                // Vendedor/UsuarioInicio en POS (ver docs/DECISIONS.md).
                compra.CreadoPor = compraActual != null ? compraActual.CreadoPor : operador;
                compra.ActualizadoPor = compraActual != null ? operador : null;
                // Edicion simultanea: solo se guarda si la compra sigue como estaba al abrir la pantalla.
                compra.VersionEsperada = compraActual != null ? Entidades.VersionEdicion.DesdeTexto(model.VersionEdicion) : null;

                var lineasMediaRes = new List<Entidades.MediaRes>();
                var lineasCortes = new List<Entidades.CortePorCompra>();

                int index = 0;
                foreach (var linea in model.Lineas ?? new List<CompraLineaVm>())
                {
                    index++;

                    if (EsTipoMediaRes(model.TipoCompra))
                    {
                        lineasMediaRes.Add(new Entidades.MediaRes
                        {
                            compra = compra,
                            nroTropa = (linea.NroTropa ?? string.Empty).Trim(),
                            kgMedia = linea.KgMedia,
                            precioMedia = linea.PrecioMedia,
                            sucursal = sucursal
                        });
                    }
                    else
                    {
                        var corte = _oCorteN.findCorteById(linea.IdCorte ?? 0, false);
                        int idEmpresaSesionLinea = _usuarioActual.IdEmpresa > 0 ? _usuarioActual.IdEmpresa : _empresa.IdEmpresa;
                        if (corte == null || corte.IdCorte <= 0 || (idEmpresaSesionLinea > 0 && corte.IdEmpresa != idEmpresaSesionLinea))
                            return Fallo("No se encontró el producto de la línea " + index + ".");

                        lineasCortes.Add(new Entidades.CortePorCompra
                        {
                            compra = compra,
                            corte = corte,
                            cantKgs = linea.CantKgs,
                            precioKg = linea.PrecioKg,
                            PrecioVenta = linea.PrecioVenta,
                            ActualizarPrecioVenta = linea.ActualizarPrecioVenta,
                            Margen = linea.Margen,
                            Desc_recargo = linea.DescRecargo,
                            Iva_compra = linea.IvaCompra,
                            Balanza = linea.Balanza,
                            sucursal = sucursal,
                            Creado = DateTime.Now,
                            CreadoPor = user
                        });
                    }
                }

                Entidades.EgresoCaja egresoCaja = null;
                if (desdePos)
                {
                    if (!_oCierreN.validarCajaAbiertaVendedor(compra.FechaCompra, sucursal, user))
                        return Fallo("La fecha y hora de la compra debe corresponder a una caja abierta del vendedor.");

                    if (model.IdCompra > 0)
                    {
                        egresoCaja = _oCierreN.findEgresoCajaByTablaYId(Entidades.EgresoCaja.tablas.Compras.ToString(), model.IdCompra);
                        if (egresoCaja == null || egresoCaja.Id == 0)
                        {
                            var anterior = _oCierreN.obtenerEgresosCaja(sucursal.IdSucursal, user.Id, Entidades.EgresoCaja.idCompraEgresoCaja, model.IdCompra.ToString(), compra.FechaCompra.Date, compra.FechaCompra.Date.AddDays(1));
                            if (anterior != null && anterior.Rows.Count > 0)
                            {
                                int idEgreso = Convert.ToInt32(anterior.Rows[0]["id"]);
                                egresoCaja = _oCierreN.getEgresoCajaById(idEgreso);
                            }
                        }
                    }
                }

                // ---- Cajas YA CERRADAS afectadas (2026-10-06, ver docs/DECISIONS.md "Cambios en cajas cerradas y reapertura") ----
                // Una compra mueve una caja solo por su egreso (compras de POS). Si el egreso original esta en una caja
                // cerrada se pide confirmar antes de guardar. Desde POS ese egreso se actualiza (cambia la caja cerrada);
                // fuera del POS NO se toca y compra y egreso pueden quedar distintos. Un alta desde POS valida caja abierta
                // arriba, asi que no cae en una cerrada.
                var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
                var consultasCajaCompra = new List<Negocio.CajaCerradaConsulta>();
                if (egresoOriginalCompra != null && egresoOriginalCompra.Id > 0)
                {
                    consultasCajaCompra.Add(new Negocio.CajaCerradaConsulta(
                        egresoOriginalCompra.CreadoPor,
                        egresoOriginalCompra.Sucursal != null ? egresoOriginalCompra.Sucursal.idSucursal : sucursal.IdSucursal,
                        egresoOriginalCompra.Fecha));
                    if (desdePos)
                        consultasCajaCompra.Add(new Negocio.CajaCerradaConsulta(
                            compra.CreadoPor != null ? compra.CreadoPor.Id : operador.Id, sucursal.IdSucursal, compra.FechaCompra));
                }
                var cajasCerradasCompra = cajaCerradaN.Evaluar(consultasCajaCompra.ToArray());

                if (cajasCerradasCompra.Count > 0 && !model.ConfirmarCajaCerrada)
                {
                    // Igual que Fallo(): libera el lock anti doble-submit, si no el reenvio con el mismo SubmissionToken queda bloqueado.
                    MemoryCache.Default.Remove(claveLock);
                    return Json(WebCore.Helpers.CajaCerradaRespuesta.Confirmacion(
                        cajasCerradasCompra,
                        new List<string>
                        {
                            "Se modifica la compra #" + model.IdCompra + " (proveedor, fecha, líneas o forma de pago pueden cambiar).",
                            "Egreso de caja de la compra en la caja cerrada: $ " + egresoOriginalCompra.Monto.ToString("N2", new System.Globalization.CultureInfo("es-AR"))
                        },
                        "modificar",
                        desdePos
                            ? "Desde el POS el egreso de caja de la compra se actualiza con los datos nuevos."
                            : "Desde esta pantalla el egreso de caja de la compra NO se modifica: el monto de la compra y el del egreso pueden quedar distintos."));
                }

                int idCompra = _oCompraN.AddOrEditCompra(
                    compra,
                    compra.TipoCompra,
                    lineasMediaRes,
                    lineasCortes,
                    desdePos,
                    egresoCaja);

                // La autorizacion vale para un solo guardado.
                WebCore.Helpers.PermisoRegistroHelper.Confirmar(HttpContext.Session, _empresa,
                    Negocio.AutorizacionesRegistro.ModuloCompras, permisoCompra, idCompra);

                // Aviso en el cierre de cada caja afectada, fuera de la transaccion de la compra (si falla solo se loguea).
                cajaCerradaN.Registrar(
                    Entidades.AuditoriaCierreCaja.OrigenCompra, idCompra, Entidades.AuditoriaCierreCaja.AccionModificacion,
                    cajasCerradasCompra, operador.Id, operador.Nombre,
                    egresoOriginalCompra != null ? (double?)egresoOriginalCompra.Monto : null, null, null, null,
                    desdePos ? "Compra modificada desde el POS (el egreso de caja se actualizó)." : "Compra modificada fuera del POS (el egreso de caja no se tocó).");

                // Factura que llego con la mercadería (2026-11-09): se carga justo despues de guardar la compra. Si falla, la compra ya
                // quedo guardada (pendiente de factura) y se avisa para cargarla desde Comprobantes.
                string avisoFactura = "";
                if (model.IdCompra == 0 && idCompra > 0 && ComprobantesDisponibles && model.ConFacturaProveedor && model.FacturaProveedor != null)
                {
                    model.FacturaProveedor.IdCompra = idCompra;
                    model.FacturaProveedor.IdComprobante = 0;
                    Entidades.ComprobanteCompra comprobanteInicial;
                    string errorFactura = ArmarComprobante(model.FacturaProveedor, out comprobanteInicial);
                    if (errorFactura == null)
                    {
                        int idComprobanteInicial;
                        errorFactura = ComprobanteN.Guardar(comprobanteInicial, operador.Id, out idComprobanteInicial);
                    }
                    if (errorFactura != null)
                        avisoFactura = " La factura no se pudo cargar (" + errorFactura + ") y la compra quedó pendiente de factura: cargala desde Comprobantes.";
                }

                // El aviso lo muestra Compras/Index: si se vuelve a otra pantalla quedaria guardado y apareceria mas tarde, fuera de lugar
                // (el cartel de compras.js ya confirma el guardado).
                string urlListado = Url.Action("Index", "Compras") ?? "";
                string urlVolver = WebCore.Helpers.VolverAlOrigen.Normalizar(returnUrl);
                bool vuelveAlListado = urlVolver == "" || urlVolver == urlListado || urlVolver.StartsWith(urlListado + "?", StringComparison.OrdinalIgnoreCase);
                if (!desdePos && !enModal && vuelveAlListado)
                    TempData["ComprasSuccessMessage"] = model.IdCompra > 0
                        ? "La compra se guardó correctamente."
                        : "La compra se registró correctamente." + avisoFactura;

                return Json(new
                {
                    ok = true,
                    idCompra = idCompra,
                    mensaje = model.IdCompra > 0 ? "La compra se guardó correctamente." : "La compra se registró correctamente." + avisoFactura,
                    closeModal = desdePos || enModal,
                    redirectUrl = !desdePos && !enModal
                        ? (urlVolver != "" ? urlVolver : urlListado)
                        : ""
                });
            }
            catch (Contratos.ConflictoEdicionException ex)
            {
                // Otro la modifico en el medio: el aviso va solo, no es un error del guardado.
                return Fallo(ex.Message);
            }
            catch (Exception ex)
            {
                return Fallo("Error al guardar la compra. " + ex.Message);
            }
        }

        private CompraEditVm CrearViewModelNuevo(Entidades.Usuario user, string origen)
        {
            bool desdePos = EsOrigenPos(origen);
            bool permiteMediaRes = PermiteMediaRes();
            int idSucursal = user.IdSucursal > 0 ? user.IdSucursal : 0;
            Entidades.Sucursal sucursal = idSucursal > 0 ? _oSucursalN.findById(idSucursal) : null;

            var model = new CompraEditVm
            {
                IdCompra = 0,
                Origen = origen,
                DesdePos = desdePos,
                EsEdicion = false,
                EmpresaCuit = ObtenerEmpresaCuit(),
                PermiteMediaRes = permiteMediaRes,
                EmpresaPropia = EsEmpresaPropia(),
                SucursalEditable = !desdePos,
                PuedeEditar = true,
                TipoCompra = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.Cortes),
                IdSucursal = idSucursal,
                SucursalNombre = sucursal != null ? sucursal.SucursalNombre : "",
                FechaCompra = DateTime.Now,
                EnCtaCte = false,
                DraftKey = BuildDraftKey(user, idSucursal, origen, 0)
            };

            model.TiposCompraDisponibles = ObtenerTiposCompraDisponibles(permiteMediaRes, desdePos);
            return model;
        }

        private CompraEditVm CrearViewModelEdicion(Entidades.Compra compra, Entidades.Usuario user, string origen)
        {
            bool desdePos = EsOrigenPos(origen);
            bool permiteMediaRes = PermiteMediaRes();
            var model = new CompraEditVm
            {
                IdCompra = compra.IdCompra,
                VersionEdicion = Entidades.VersionEdicion.Texto(compra.Actualizado),
                Origen = origen,
                DesdePos = desdePos,
                EsEdicion = true,
                EmpresaCuit = ObtenerEmpresaCuit(),
                PermiteMediaRes = permiteMediaRes,
                EmpresaPropia = EsEmpresaPropia(),
                SucursalEditable = !desdePos,
                PuedeEditar = true,
                TipoCompra = compra.TipoCompra,
                IdSucursal = compra.Sucursal != null ? compra.Sucursal.IdSucursal : user.IdSucursal,
                SucursalNombre = compra.Sucursal != null ? compra.Sucursal.SucursalNombre : "",
                FechaCompra = compra.FechaCompra,
                IdProveedor = compra.Proveedor != null ? compra.Proveedor.IdPersona : 0,
                ProveedorNombre = compra.Proveedor != null ? compra.Proveedor.RazonSocial : "",
                ProveedorCuit = compra.Proveedor != null ? compra.Proveedor.Cuit : "",
                EnCtaCte = compra.EnCtaCte,
                NroRemito = compra.NroRemito ?? "",
                Observaciones = compra.Observaciones ?? "",
                CantMedias = compra.CantMedias,
                KgsMedias = compra.KgsMedias,
                Creado = FormatearFechaHora(compra.Creado),
                CreadoPor = compra.CreadoPor != null ? compra.CreadoPor.Nombre : "-",
                Actualizado = FormatearFechaHora(compra.Actualizado),
                ActualizadoPor = compra.ActualizadoPor != null ? compra.ActualizadoPor.Nombre : "-",
                DraftKey = BuildDraftKey(user, compra.Sucursal != null ? compra.Sucursal.IdSucursal : user.IdSucursal, origen, compra.IdCompra)
            };

            model.TiposCompraDisponibles = ObtenerTiposCompraDisponibles(permiteMediaRes, desdePos, compra.TipoCompra);

            if (EsTipoMediaRes(compra.TipoCompra))
            {
                var medias = _oCompraN.obtenerMediasPorCompra(compra.IdCompra);
                int index = 0;
                // Orden de carga (id de la linea): la consulta no fija ninguno. Ver docs/DECISIONS.md (2026-12-30).
                foreach (DataRow row in medias.Rows.Cast<DataRow>().OrderBy(m => Convert.ToInt64(m["idMedia"])))
                {
                    index++;
                    float kg = row["kgMedia"] != DBNull.Value ? Convert.ToSingle(row["kgMedia"]) : 0f;
                    float precio = row["precioMedia"] != DBNull.Value ? Convert.ToSingle(row["precioMedia"]) : 0f;
                    model.Lineas.Add(new CompraLineaVm
                    {
                        Index = index,
                        TipoLinea = "MediaRes",
                        NroTropa = row["nroTropa"] != DBNull.Value ? row["nroTropa"].ToString() : "",
                        KgMedia = kg,
                        PrecioMedia = precio,
                        TotalLinea = kg * precio
                    });
                }
            }
            else
            {
                var cortes = _oCompraN.convertCortesPorCompraToList(compra.IdCompra);
                int index = 0;
                // Orden de carga (id de la linea): la consulta las trae por codigo de producto. Ver docs/DECISIONS.md (2026-12-30).
                foreach (var corte in cortes.OrderBy(c => c.IdCortePorCompra))
                {
                    index++;
                    model.Lineas.Add(new CompraLineaVm
                    {
                        Index = index,
                        TipoLinea = "Corte",
                        IdCorte = corte.Corte != null ? (int?)corte.Corte.IdCorte : null,
                        Codigo = corte.Corte != null ? (long?)corte.Corte.Codigo : null,
                        CorteNombre = corte.Corte != null ? corte.Corte.CorteDesc : "",
                        CantKgs = corte.CantKgs,
                        PrecioKg = corte.precioKg,
                        PrecioVenta = corte.PrecioVenta,
                        ActualizarPrecioVenta = false,
                        Margen = corte.Margen,
                        DescRecargo = corte.Desc_recargo,
                        IvaCompra = corte.Iva_compra,
                        Balanza = corte.Balanza,
                        TotalLinea = corte.CantKgs * corte.precioKg
                    });
                }
            }

            RecalcularTotales(model);
            return model;
        }

        private void CargarViewBags(CompraEditVm model, Entidades.Usuario user)
        {
            ViewBag.Title = model.EsEdicion ? "Modificar Compra" : "Nueva Compra";
            ViewBag.Seccion = "Compras";
            ViewBag.Sucursales = _oSucursalN.findAll();
            ViewBag.EsPos = model.DesdePos;
            ViewBag.UrlGuardar = Url.Action("Guardar", "Compras");
            ViewBag.UrlBuscarPersonaModal = Url.Action("Buscar", "Personas");
            ViewBag.UrlPersonaListar = Url.Action("Listar", "Personas");
            ViewBag.UrlBuscarCorte = Url.Action("BuscarCorte", "Compras");
            ViewBag.UrlBuscarCortePorCodigo = Url.Action("BuscarCortePorCodigo", "Compras");
            ViewBag.UrlModalProducto = Url.Action("Buscar", "Productos");
            ViewBag.IdSucursalSesion = user != null ? user.IdSucursal : 0;
        }

        private static string ClaveLockGuardarCompra(string sessionId, string submissionToken)
        {
            return !string.IsNullOrWhiteSpace(submissionToken)
                ? "ComprasGuardarLock:token:" + submissionToken.Trim()
                : "ComprasGuardarLock:session:" + (sessionId ?? "");
        }

        private string ValidarModelo(CompraEditVm model, Entidades.Usuario user, bool desdePos)
        {
            if (model == null)
                return "No se recibieron datos.";

            string tipoCortes = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.Cortes);

            if (string.IsNullOrWhiteSpace(model.TipoCompra))
                return "Seleccione un tipo de compra.";

            // El selector "Tipo Compra" solo se muestra si EmpresaPropia=true (ver Editar.cshtml,
            // mostrarSelectorTipo) -- si no es propia, el <select> ni siquiera existe en el DOM y el
            // TipoCompra viaja fijo en "Cortes" via hidden. Validar contra EsEmpresaPropia() (no
            // PermiteMediaRes()/EsCarniceria) para que esto rechace un POST manipulado a mano que
            // mande MediaRes desde una empresa a la que nunca se le mostró esa opción.
            if (!EsEmpresaPropia() && !string.Equals(model.TipoCompra, tipoCortes, StringComparison.OrdinalIgnoreCase))
                return "El tipo de compra seleccionado no está habilitado para la empresa actual.";

            if (model.IdSucursal <= 0)
                return "Seleccione una sucursal.";

            if (model.FechaCompra == DateTime.MinValue)
                return "Ingrese una fecha válida.";

            if (model.IdProveedor <= 0)
                return "Seleccione un proveedor.";

            if (model.Lineas == null || model.Lineas.Count == 0)
                return "Debe ingresar al menos una línea.";

            if (EsTipoMediaRes(model.TipoCompra))
            {
                if (!model.CantMedias.HasValue || model.CantMedias.Value <= 0)
                    return "Ingrese la cantidad de medias.";

                int index = 0;
                foreach (var linea in model.Lineas)
                {
                    index++;
                    if (linea.KgMedia <= 0)
                        return "La línea " + index + " debe tener kilos mayores a cero.";

                    if (linea.PrecioMedia <= 0)
                        return "La línea " + index + " debe tener un precio mayor a cero.";
                }
            }
            else
            {
                int index = 0;
                foreach (var linea in model.Lineas)
                {
                    index++;
                    string detalleLinea = !string.IsNullOrWhiteSpace(linea.CorteNombre)
                        ? " (" + linea.CorteNombre.Trim() + ")"
                        : "";

                    if (!linea.IdCorte.HasValue || linea.IdCorte.Value <= 0)
                        return "La línea " + index + detalleLinea + " no tiene un producto válido.";

                    if (linea.CantKgs <= 0)
                        return "La línea " + index + detalleLinea + " debe tener una cantidad mayor a cero.";

                    if (linea.PrecioKg <= 0)
                        return "La línea " + index + detalleLinea + " debe tener un precio de compra mayor a cero.";

                    if (linea.Margen < 0)
                        return "La línea " + index + detalleLinea + " tiene un margen negativo.";
                }
            }

            return "";
        }

        private static void RecalcularTotales(CompraEditVm model)
        {
            model.CantItems = model.Lineas != null ? model.Lineas.Count : 0;
            model.TotalKg = 0f;
            model.TotalImporte = 0f;

            foreach (var linea in model.Lineas ?? new List<CompraLineaVm>())
            {
                if (linea.EsMediaRes)
                {
                    model.TotalKg += linea.KgMedia;
                    model.TotalImporte += linea.KgMedia * linea.PrecioMedia;
                }
                else
                {
                    model.TotalKg += linea.CantKgs;
                    model.TotalImporte += linea.CantKgs * linea.PrecioKg;
                }
            }

            if (EsTipoMediaRes(model.TipoCompra))
                model.KgsMedias = model.TotalKg;
        }

        private static string BuildDraftKey(Entidades.Usuario user, int idSucursal, string origen, int idCompra)
        {
            int idUsuario = user != null ? user.Id : 0;
            return "compra_draft_" + idUsuario + "_" + idSucursal + "_" + origen + "_" + idCompra;
        }

        private static long ObtenerEmpresaCuit()
        {
            return CuitHabilitaMediaRes;
        }

        // Resuelve la Entidades.Empresa real de la sesion actual -- mismo patron ya usado en
        // FinanzasController/VentasController/PersonasController (_oSucursalN.findEmpresaById),
        // no hace falta una dependencia nueva en el constructor.
        private Entidades.Empresa ObtenerEmpresaActual()
        {
            return _oSucursalN.findEmpresaById(_empresa.IdEmpresa);
        }

        // ¿La empresa logueada es carnicera dueña de CarniSys? (Entidades.Empresa.EmpresaPropia,
        // clasificacion administrativa, ver docs/DECISIONS.md item 2026-09-11). Gobierna si se
        // muestra el selector "Tipo Compra" -- si no es propia, queda oculto y fijo en "Producto".
        private bool EsEmpresaPropia()
        {
            var empresa = ObtenerEmpresaActual();
            return empresa != null && empresa.EmpresaPropia;
        }

        // Pedido 2026-09-15: a diferencia de PermiteMediaRes() (EsCarniceria||EmpresaPropia, con
        // override), la columna/filtro "Tipo Compra" del listado de Compras (Index) exige las DOS
        // condiciones juntas -- solo tiene sentido mostrar en el listado el tipo de cada compra
        // (Cortes vs Media) para la empresa que realmente puede generar ambos tipos.
        private bool MostrarTipoCompraEnListado()
        {
            var empresa = ObtenerEmpresaActual();
            return empresa != null && empresa.EmpresaPropia && empresa.EsCarniceria;
        }

        private List<string> ObtenerTiposCompraDisponibles(bool permiteMediaRes, bool desdePos, string tipoActual = "")
        {
            var tipos = new List<string>();
            if (permiteMediaRes)
                tipos.Add(Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.MediaRes));

            tipos.Add(Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.Cortes));

            if (!string.IsNullOrWhiteSpace(tipoActual) && !tipos.Contains(tipoActual))
                tipos.Add(tipoActual);

            return tipos;
        }

        private static bool EsTipoMediaRes(string tipoCompra)
        {
            return string.Equals(tipoCompra, Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.MediaRes), StringComparison.OrdinalIgnoreCase);
        }

        // "modal": la misma pantalla embebida en un modal fuera del POS (ej. Cta. Cte. de un proveedor).
        // A diferencia de "pos", NO exige caja abierta ni crea/edita EgresoCaja: guarda como "layout".
        private static string NormalizarOrigen(string origen)
        {
            if (string.Equals(origen, "pos", StringComparison.OrdinalIgnoreCase)) return "pos";
            if (string.Equals(origen, "modal", StringComparison.OrdinalIgnoreCase)) return "modal";
            return "layout";
        }

        private static bool EsOrigenModal(string origen)
        {
            return string.Equals(origen, "modal", StringComparison.OrdinalIgnoreCase);
        }

        private static bool EsOrigenPos(string origen)
        {
            return string.Equals(origen, "pos", StringComparison.OrdinalIgnoreCase);
        }

        // Pedido 2026-09-15 (ver docs/DECISIONS.md "Compras: Tipo Compra y Media Res por rubro real
        // de empresa"): reemplaza el hardcode de CUIT (20306210786) por Entidades.Empresa.EsCarniceria
        // real. EmpresaPropia=true actua como override -- habilita Media Res aunque EsCarniceria sea
        // false (edge case confirmado con el usuario: la empresa propia siempre tiene acceso a Media
        // Res, sin depender de que el rubro este bien cargado).
        private bool PermiteMediaRes()
        {
            var empresa = ObtenerEmpresaActual();
            return empresa != null && (empresa.EsCarniceria || empresa.EmpresaPropia);
        }

        private static int CalcularTotalCantMedias(DataTable dt)
        {
            int total = 0;
            if (dt == null)
                return total;

            foreach (DataRow row in dt.Rows)
            {
                total += row["cantMedias"] == DBNull.Value ? 0 : Convert.ToInt32(row["cantMedias"]);
            }

            return total;
        }

        private static float CalcularTotalKg(DataTable dt)
        {
            float total = 0f;
            if (dt == null)
                return total;

            foreach (DataRow row in dt.Rows)
            {
                total += row["cantKg"] == DBNull.Value ? 0f : Convert.ToSingle(row["cantKg"]);
            }

            return total;
        }

        private static float CalcularTotalImporte(DataTable dt)
        {
            float total = 0f;
            if (dt == null)
                return total;

            foreach (DataRow row in dt.Rows)
            {
                total += row["totalS"] == DBNull.Value ? 0f : Convert.ToSingle(row["totalS"]);
            }

            return total;
        }

        private static string FormatearFechaHora(DateTime? fecha)
        {
            return fecha.HasValue ? fecha.Value.ToString("dd/MM/yyyy HH:mm") : "-";
        }

        private static List<CompraLineaDetalleVm> ConstruirLineasCompra(Negocio.CompraConLineas compra)
        {
            var lineas = new List<CompraLineaDetalleVm>();
            foreach (var corte in compra.Cortes)
            {
                float totalLinea = corte.CantKgs * corte.precioKgs;
                lineas.Add(new CompraLineaDetalleVm
                {
                    Codigo = corte.Corte != null ? corte.Corte.Codigo.ToString() : "-",
                    Producto = corte.Corte != null ? corte.Corte.CorteDesc : "-",
                    CantidadKgTexto = corte.CantKgs.ToString("N3"),
                    PrecioTexto = corte.precioKgs.ToString("N2"),
                    TotalTexto = totalLinea.ToString("N2"),
                    CantidadKg = Convert.ToDecimal(corte.CantKgs),
                    Precio = Convert.ToDecimal(corte.precioKgs),
                    Total = Convert.ToDecimal(totalLinea)
                });
            }

            if (lineas.Count > 0)
                return lineas;

            foreach (DataRow row in compra.Medias)
            {
                float kg = row.Table.Columns.Contains("kgMedia") && row["kgMedia"] != DBNull.Value ? Convert.ToSingle(row["kgMedia"]) : 0f;
                float precio = row.Table.Columns.Contains("precioMedia") && row["precioMedia"] != DBNull.Value ? Convert.ToSingle(row["precioMedia"]) : 0f;
                string nroTropa = row.Table.Columns.Contains("nroTropa") && row["nroTropa"] != DBNull.Value ? Convert.ToString(row["nroTropa"]) : "";

                lineas.Add(new CompraLineaDetalleVm
                {
                    Codigo = string.IsNullOrWhiteSpace(nroTropa) ? "-" : nroTropa,
                    Producto = "Media Res",
                    CantidadKgTexto = kg.ToString("N3"),
                    PrecioTexto = precio.ToString("N2"),
                    TotalTexto = (kg * precio).ToString("N2"),
                    CantidadKg = Convert.ToDecimal(kg),
                    Precio = Convert.ToDecimal(precio),
                    Total = Convert.ToDecimal(kg * precio)
                });
            }

            return lineas;
        }

        private static bool CoincideProducto(string codigo, string descripcion, string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro))
                return true;

            string texto = filtro.Trim();
            return (codigo ?? "").IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0
                || (descripcion ?? "").IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
