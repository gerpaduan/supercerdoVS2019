// Port de Web/Controllers/MovimientosController.cs (932 lineas, 10 acciones) -- traslados de
// stock entre sucursales. Portado completo: Index/Lineas (listados), Nuevo/Editar/Guardar
// (alta/edicion), Detalle (AJAX), BuscarProducto/BuscarProductoPorCodigo (autocompletado),
// ImprimirPdf (QuestPDF, ver GenerarDocsCore.GenerarPdfMovimiento), ImprimirTicket (2026-09-10,
// ver docs/DECISIONS.md "Batch 7") -- HTML plano con window.print(), NO depende del agente local.
// ImprimirTicketPayload portado 2026-09-23 (ver docs/DECISIONS.md): payload JSON para imprimir
// directo por el agente local (print-agent.js); ImprimirTicket queda como fallback por navegador.
// NO portado: DescargarAgenteImpresion (vive en HomeController).
// "Enviar a WhatsApp" tambien portado, sin cambios.
//
// Usuario/empresa reales via IUsuarioSesionService (login real, ver docs/DECISIONS.md
// 2026-09-06). Permisos reales y gate de "usuario de sala de produccion" portados 2026-09-09
// (Batch B, ver docs/DECISIONS.md "Batch B: permisos reales + operador de produccion"):
// Permisos.Movimiento.NuevoMovimiento/VerMovimientos via _oUsuarioN.tienePermiso (equivalente
// exacto de PermisosHelper.TienePermiso del clasico, que por debajo llama al mismo metodo),
// SeleccionUsuario para la cuenta compartida de produccion (port de
// Web/Controllers/SeleccionUsuarioController.cs, WebCore/Helpers/PermisosHelper.cs). NO
// portado (deliberado, UX-only, no afecta el control de acceso en si -- Negocio.Usuario.
// tienePermiso ya aplica el limite de fecha internamente): ConstruirMensajePermisoFecha/
// AjustarFechaSiNoTienePermiso (arman un mensaje mas detallado con la fecha minima permitida y
// recortan el filtro de fecha en silencio) -- se usa un mensaje generico en su lugar.
using System.Data;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Helpers;
using WebCore.Models;
using WebCore.Services;

namespace WebCore.Controllers
{
    public class MovimientosController : Controller
    {
        private const long CuitColumnasInternas = 20306210786;

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;
        private readonly Negocio.Corte _oCorteN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Usuario _oUsuarioN;
        // Consulta de movimientos eliminados: si se abre uno por URL se explica quien lo elimino (ver EliminacionRegistroWeb).
        private readonly Negocio.AuditoriaEliminaciones _auditoriaEliminacionN;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public MovimientosController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oCorteN = WebCore.Infrastructure.NegocioFactory.CrearCorte(_empresa, _param);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _auditoriaEliminacionN = WebCore.Infrastructure.NegocioFactory.CrearAuditoriaEliminaciones(_empresa);
        }

        public IActionResult Index(int idSucursalOrigen = 0, int idSucursalDestino = 0, DateTime? fechaDesde = null, DateTime? fechaHasta = null, bool verDetalles = false, bool recientes = false, [FromQuery] TramoPedido? pedido = null)
        {
            var user = _usuarioActual;
            DateTime fechaLimiteSinPermiso = DateTime.Today.AddDays(-_param.GetInt(Entidades.ParamKeys.DiasLimitFechaDesde, 0));
            DateTime desde = fechaDesde ?? fechaLimiteSinPermiso;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            string sucOrigen = ObtenerNombreSucursalFiltro(sucursales, idSucursalOrigen);
            string sucDestino = ObtenerNombreSucursalFiltro(sucursales, idSucursalDestino);

            // "Últimos cargados": por orden de carga y sin mirar las fechas (Services/UltimosCargados.cs).
            var repoRecientes = WebCore.Infrastructure.NegocioFactory.CrearRegistrosRecientes(_empresa);
            UltimosCargados? ultimos = recientes && repoRecientes != null
                ? UltimosCargados.Leer(repoRecientes, Contratos.TipoRegistroReciente.Movimiento, 0, user.Id)
                : null;
            ViewBag.TieneRecientes = repoRecientes != null;
            ViewBag.UltimosCargados = ultimos;

            DataTable dt = ultimos != null
                ? ultimos.Ordenar(repoRecientes!.obtenerMovimientos(ultimos.Ids, sucOrigen, sucDestino), "Id Movimiento")
                // Con el rango al revés no se consulta (RangoFechas.cs).
                : RangoFechas.Invertido(desde, hasta) ? new DataTable()
                : _oCorteN.obtenerMovimientos(sucOrigen, sucDestino, desde, hasta, "") ?? new DataTable();

            // De a 100 (ver Helpers/ListadoPorTramos.cs).
            var (movimientosTramo, tramo) = ListadoPorTramos.Cortar(dt, fila => ToInt(fila, "Id Movimiento", "idMovimiento", "movimiento"), pedido ?? new TramoPedido());
            ViewBag.Tramo = tramo;

            // ConstruirResumenes ordena por fecha: en "Últimos cargados" se vuelve al orden de carga (si no, el de la fecha mal
            // escrita queda al final).
            var resumenes = ConstruirResumenes(movimientosTramo);
            if (ultimos != null) resumenes = ultimos.Ordenar(resumenes, x => x.IdMovimiento);

            var model = new MovimientoIndexVm
            {
                IdSucursalOrigen = idSucursalOrigen,
                IdSucursalDestino = idSucursalDestino,
                FechaDesde = desde,
                FechaHasta = hasta,
                VerDetalles = verDetalles,
                MostrarColumnasInternas = ObtenerEmpresaCuit(user) == CuitColumnasInternas,
                Movimientos = resumenes
            };
            if (pedido?.Tramo == true)
                return PartialView("~/Views/Movimientos/_MovimientosTabla.cshtml", model);

            ViewBag.Title = "Movimientos";
            ViewBag.PuedeVerEliminados = WebCore.Helpers.EliminacionRegistroWeb.PuedeVerEliminados(user, _oUsuarioN, Entidades.AuditoriaEliminacion.ModuloMovimiento);
            ViewBag.Sucursales = ConstruirSucursalesConTodas(sucursales);

            return View(model);
        }

        public IActionResult Lineas(int idSucursalOrigen = 0, int idSucursalDestino = 0, DateTime? fechaDesde = null, DateTime? fechaHasta = null, string producto = "", string estado = "", [FromQuery] LineasVista? modo = null, [FromQuery] TramoPedido? pedido = null)
        {
            DateTime fechaLimiteSinPermiso = DateTime.Today.AddDays(-_param.GetInt(Entidades.ParamKeys.DiasLimitFechaDesde, 0));
            DateTime desde = fechaDesde ?? fechaLimiteSinPermiso;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            string sucOrigen = ObtenerNombreSucursalFiltro(sucursales, idSucursalOrigen);
            string sucDestino = ObtenerNombreSucursalFiltro(sucursales, idSucursalDestino);
            // Con el rango al revés no se consulta (RangoFechas.cs).
            DataTable dt = RangoFechas.Invertido(desde, RangoFechas.FinDelDiaSiNoTieneHora(hasta))
                ? new DataTable()
                : _oCorteN.obtenerMovimientos(sucOrigen, sucDestino, desde.Date, hasta.Date, "") ?? new DataTable();

            var model = new MovimientoLineasIndexPageVm
            {
                IdSucursalOrigen = idSucursalOrigen,
                IdSucursalDestino = idSucursalDestino,
                Producto = producto ?? "",
                FechaDesde = desde,
                FechaHasta = hasta
            };

            // Todos los movimientos del listado con sus lineas de una vez (antes, varias consultas por cada movimiento).
            var movimientos = _oCorteN.cargarMovimientos(dt.AsEnumerable()
                .Select(fila => ToInt(fila, "Id Movimiento", "idMovimiento", "movimiento")));

            foreach (DataRow row in dt.Rows)
            {
                int idMovimiento = ToInt(row, "Id Movimiento", "idMovimiento", "movimiento");
                if (idMovimiento <= 0 || model.Movimientos.Any(x => x.IdMovimiento == idMovimiento))
                    continue;

                Entidades.Movimiento? movimiento;
                if (!movimientos.TryGetValue(idMovimiento, out movimiento))
                    continue;
                if (!string.IsNullOrWhiteSpace(estado) && ToString(row, "Estado", "estado").IndexOf(estado.Trim(), StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                var lineas = (movimiento.ListaCortesPorMov ?? new List<Entidades.CortePorMovimiento>())
                    .Select(linea => new MovimientoLineaDetalleItemVm
                    {
                        Codigo = linea.Corte != null ? linea.Corte.Codigo.ToString() : "-",
                        Producto = linea.Corte != null ? linea.Corte.CorteDesc : "-",
                        CantidadKgTexto = linea.CantKg.ToString("N3"),
                        CantidadUnidadTexto = linea.CantUnidad.ToString("N0"),
                        Balanza = linea.PesoBalanza,
                        Observacion = ConstruirObservacionLineaMovimiento(linea),
                        CantidadKg = Convert.ToDecimal(linea.CantKg),
                        CantidadUnidad = Convert.ToDecimal(linea.CantUnidad)
                    })
                    .ToList();
                // El total de la tarjeta es el del movimiento entero, aunque el filtro de producto muestre solo algunas lineas.
                decimal totalKgMovimiento = lineas.Sum(x => x.CantidadKg);
                lineas = lineas.Where(x => CoincideProductoMovimiento(x.Codigo, x.Producto, producto)).ToList();

                if (lineas.Count == 0)
                    continue;

                var grupo = new MovimientoLineasGrupoVm
                {
                    IdMovimiento = movimiento.IdMovimiento,
                    CollapseId = "movLineas_" + movimiento.IdMovimiento,
                    Titulo = "MOVIMIENTO ID: " + movimiento.IdMovimiento,
                    Subtitulo = movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm"),
                    ResumenCompacto = movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm"),
                    ResumenSecundario = (movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "-") + " -> " + (movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "-"),
                    EditUrl = Url.Action("Editar", "Movimientos", new { id = movimiento.IdMovimiento }),
                    Fecha = movimiento.FechaMovimiento,
                    TotalKg = totalKgMovimiento,
                    TotalUnidades = lineas.Sum(x => x.CantidadUnidad)
                };

                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Fecha", Valor = movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm") });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sucursal origen", Valor = movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sucursal destino", Valor = movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Estado", Valor = ToString(row, "Estado", "estado") });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Usuario", Valor = movimiento.CreadoPor != null ? movimiento.CreadoPor.Nombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Observaciones", Valor = string.IsNullOrWhiteSpace(movimiento.Observaciones) ? "-" : movimiento.Observaciones });

                grupo.Lineas.AddRange(lineas);
                model.Movimientos.Add(grupo);
            }

            ViewBag.Title = "Lineas de movimiento";
            ViewBag.Sucursales = ConstruirSucursalesConTodas(sucursales);

            var (registrosTramo, tramo) = LineasListados.Movimientos.Preparar(model.Movimientos, modo, pedido);
            model.Movimientos = registrosTramo;
            ViewBag.Tramo = tramo;
            if (pedido?.Tramo == true)
            {
                ViewBag.VistaTarjetas = "~/Views/Movimientos/_LineasTarjetas.cshtml";
                return PartialView("~/Views/Shared/_LineasTramo.cshtml", model);
            }

            return View(model);
        }

        // "Propio de la caja" (2026-11-19, docs/DECISIONS.md "Cargas desde el POS: modificar lo cargado"): abierto desde el POS (llega
        // posInstanceId), un registro que cargo este operador desde que abrio su caja se puede ver y modificar aunque no tenga el
        // permiso. Se valida de nuevo en el servidor (CargasPosPropias); un posInstanceId inventado no habilita registros ajenos.
        private bool PropiaDeLaCajaDesdePos(string posInstanceId, string origen, int id, int idUsuarioCreador)
        {
            if (string.IsNullOrEmpty(posInstanceId) || id <= 0) return false;

            var sesion = _usuarioActual;
            var operador = ResolverUsuarioCreador(idUsuarioCreador, sesion);
            return WebCore.Helpers.CargasPosPropias.EsPropiaDeLaCaja(_empresa, _param, sesion, operador, origen, id);
        }

        // Alta autorizada desde el POS (2026-11-18, docs/DECISIONS.md "Cargas desde el POS"): el cajero no tiene el permiso de
        // Movimientos y otro usuario que SI lo tiene lo autorizo para esta pestana del POS (VentasController.AbrirCargaPOS).
        private bool AltaAutorizadaDesdePos(string posInstanceId) =>
            !string.IsNullOrEmpty(posInstanceId)
            && WebCore.Helpers.AutorizacionProvisoriaPosHelper.Autorizante(HttpContext.Session, _oUsuarioN, posInstanceId,
                Negocio.AutorizacionesProvisoriasPos.AccionCargaMovimiento, 0) != null;

        public IActionResult Nuevo(int idUsuarioCreador = 0, string posInstanceId = "")
        {
            return Editar(0, idUsuarioCreador, false, 0, posInstanceId);
        }

        // A la pantalla que abrio el registro o, si no vino, al listado de Movimientos.
        private IActionResult VolverAlOrigenOListado()
        {
            string urlVolver = ViewBag.UrlVolver as string ?? "";
            return urlVolver != "" ? LocalRedirect(urlVolver) : RedirectToAction("Index");
        }

        public IActionResult Editar(int id = 0, int idUsuarioCreador = 0, bool conClave = false, int desdeEliminado = 0, string posInstanceId = "", string returnUrl = "")
        {
            var user = _usuarioActual;
            // Pantalla desde la que se abrio: a ella vuelven el boton Volver, el guardado y la eliminacion ("" = listado de Movimientos).
            ViewBag.UrlVolver = WebCore.Helpers.VolverAlOrigen.Normalizar(returnUrl);

            // Port de Web/Controllers/MovimientosController.cs:174-181 -- usuario de la cuenta
            // compartida de produccion sin identificar todavia (idUsuarioCreador<=0) redirige a
            // la pantalla comun de seleccion (sin contraseña, ver SeleccionUsuarioController).
            var redirectSeleccion = WebCore.Helpers.PermisosHelper.RequiereSeleccionUsuario(
                this, user, idUsuarioCreador, Request.PathBase + Request.Path + Request.QueryString);
            if (redirectSeleccion != null) return redirectSeleccion;

            MovimientoEditVm model;
            bool puedeModificar;

            if (id > 0)
            {
                model = CrearModeloEdicion(id, user);
                if (model == null)
                    return WebCore.Helpers.EliminacionRegistroWeb.ResolverRegistroEliminado(this, user, _oUsuarioN, _auditoriaEliminacionN,
                        Entidades.AuditoriaEliminacion.ModuloMovimiento, id, "Movimientos") ?? NotFound();

                // Port de Web/Controllers/MovimientosController.cs:192-199.
                puedeModificar = _oUsuarioN.tienePermiso(user, Entidades.Permisos.Movimiento.NuevoMovimiento, model.FechaMovimiento, user.Id);
                bool puedeVer = puedeModificar || _oUsuarioN.tienePermiso(user, Entidades.Permisos.Movimiento.VerMovimientos, model.FechaMovimiento, -1 /* Utilidades.ValoresParametrosMetodos.IdCreadorNulo() -- esa clase vive en Utilidades.csproj (WinForms), no en Utilidades.Core que es lo unico que WebCore referencia, se usa el literal directo (mismo criterio ya usado en PuntosExpendioController.cs) */);

                // Abierto desde el POS: un movimiento propio de la caja se ve y se modifica sin el permiso (2026-11-19).
                if (!puedeModificar && PropiaDeLaCajaDesdePos(posInstanceId, "movimiento", id, idUsuarioCreador))
                {
                    puedeModificar = true;
                    puedeVer = true;
                }

                // Registro anterior a hoy desde la cuenta de produccion: si ella sola no alcanza, se pide la clave de la
                // persona elegida y su permiso por fecha se SUMA al de la cuenta (docs/DECISIONS.md, 2026-10-15).
                var elevado = WebCore.Helpers.ElevacionRegistroHelper.ObtenerElevado(HttpContext.Session, WebCore.Helpers.ElevacionRegistroHelper.ModuloMovimientos, user, idUsuarioCreador, model.FechaMovimiento);
                if (WebCore.Helpers.ElevacionRegistroHelper.NecesitaClave(user, idUsuarioCreador, model.FechaMovimiento, puedeModificar, puedeVer, conClave, elevado))
                    return WebCore.Helpers.ElevacionRegistroHelper.RedirigirAClave(this, WebCore.Helpers.ElevacionRegistroHelper.ModuloMovimientos, idUsuarioCreador);

                if (elevado != null)
                {
                    puedeModificar = puedeModificar || _oUsuarioN.tienePermiso(elevado, Entidades.Permisos.Movimiento.NuevoMovimiento, model.FechaMovimiento, elevado.Id);
                    puedeVer = puedeVer || puedeModificar || _oUsuarioN.tienePermiso(elevado, Entidades.Permisos.Movimiento.VerMovimientos, model.FechaMovimiento, -1);
                }

                if (!puedeVer)
                {
                    TempData["AlertType"] = "warning";
                    TempData["AlertTitle"] = "Permisos";
                    TempData["AlertMsg"] = elevado != null
                        ? WebCore.Helpers.ElevacionRegistroHelper.MensajeSinPermisoFecha(elevado, Entidades.Permisos.Movimiento.NuevoMovimiento, false)
                        : "No tenés permisos para consultar movimientos.";
                    return VolverAlOrigenOListado();
                }

                model.SoloLecturaInicial = true;
                model.PuedeHabilitarEdicion = puedeModificar;

                // Sin permiso para modificar: el boton "Modificar" abre el modal de clave / autorizacion.
                if (!puedeModificar)
                {
                    var autorizacion = EvaluarPermiso(Negocio.AutorizacionesRegistro.AccionModificacion, id, model.FechaMovimiento,
                        ResolverUsuarioCreador(idUsuarioCreador, user), "");
                    if (autorizacion.Permitido) puedeModificar = true;
                    else if (autorizacion.PuedeAutorizarse) ViewBag.AutorizacionEdicion = autorizacion.Rechazo;
                    model.PuedeHabilitarEdicion = puedeModificar || autorizacion.PuedeAutorizarse;
                }
                ViewBag.LeyendaAutorizacion = WebCore.Helpers.PermisoRegistroHelper.Leyenda(
                    _empresa, Negocio.AutorizacionesRegistro.ModuloMovimientos, id);
            }
            else
            {
                // Port de Web/Controllers/MovimientosController.cs:206-212.
                if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Movimiento.NuevoMovimiento, DateTime.Today, user.Id)
                    && !AltaAutorizadaDesdePos(posInstanceId))
                {
                    TempData["AlertType"] = "warning";
                    TempData["AlertTitle"] = "Permisos";
                    TempData["AlertMsg"] = "No tenés permisos para crear o modificar movimientos.";
                    return RedirectToAction("Index");
                }

                model = CrearModeloNuevo(user);
                // Recuperar un movimiento eliminado: alta precargada con sus datos.
                if (desdeEliminado > 0)
                {
                    string errorRecuperar = PrecargarDesdeEliminado(model, user, desdeEliminado);
                    if (errorRecuperar != "")
                    {
                        TempData["AlertType"] = "warning";
                        TempData["AlertTitle"] = "Recuperar movimiento";
                        TempData["AlertMsg"] = errorRecuperar;
                        return RedirectToAction("Index");
                    }
                }
                model.SoloLecturaInicial = false;
                model.PuedeHabilitarEdicion = true;
            }

            // Quien esta operando ahora (2026-11-13): con la cuenta de produccion, el operador real elegido antes de entrar y no "User Produccion"
            // (mismo criterio que Stock y Elaborados, docs/DECISIONS.md 2026-08-28). Lo muestra el campo Usuario y la barra de la ventana independiente
            // (_QuienOpera.cshtml). Con un usuario comun no cambia nada.
            if (user.EsUsuarioProduccion)
                model.UsuarioNombre = ResolverUsuarioCreador(idUsuarioCreador, user)?.Nombre ?? model.UsuarioNombre;

            ViewBag.Title = model.EsEdicion ? "Modificar Movimiento" : "Nuevo Movimiento";
            ViewBag.Sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            ViewBag.EsUsuarioProduccion = user.EsUsuarioProduccion;
            ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();
            ViewBag.IdUsuarioCreadorPreseleccionado = idUsuarioCreador;
            // Pestana del POS desde la que se abrio (la vista la devuelve en un hidden al guardar); vacio fuera del POS.
            ViewBag.PosInstanceId = posInstanceId ?? "";
            if (id > 0)
            {
                var botonEliminar = CrearBotonEliminar(id, model.FechaMovimiento, user);
                if (botonEliminar != null) botonEliminar.UrlVolver = ViewBag.UrlVolver;
                ViewBag.EliminarRegistro = botonEliminar;
            }

            // Bug real (2026-09-08, ver docs/DECISIONS.md): "return View(model)" sin nombre
            // explicito resuelve la vista segun la RUTA ENTRANTE, no segun el metodo C# que
            // efectivamente corrio -- al entrar por /Movimientos/Nuevo (que llama a Editar(0,...)
            // por invocacion directa de metodo, no RedirectToAction), ASP.NET Core buscaba
            // "Views/Movimientos/Nuevo.cshtml" (no existe) y tiraba InvalidOperationException.
            // Clasico usa ruta explicita ("~/Views/Movimientos/Editar.cshtml") por el mismo motivo.
            return View("Editar", model);
        }

        // ===== Eliminar un movimiento (2026-10-22, ver docs/DECISIONS.md "Eliminar compras, stock y movimientos") =====
        // El movimiento se BORRA (el stock de origen y destino se recalcula solo); queda la foto completa en la auditoria
        // (Registros eliminados). Siempre revalida usuario y contraseña; el permiso se evalua con la persona que puso la clave.
        // Con la replica entre bases activa (Movimientos:ReplicaEntreBases) NO se puede eliminar: la copia en la otra base no se borra sola.

        // Precarga el alta (model, ya creado por CrearModeloNuevo) con la cabecera y las lineas de un movimiento eliminado que quedaron
        // en la auditoria. "" si salio bien o el motivo por el que no se puede. Las lineas cuyo producto ya no existe se omiten y se
        // avisa. Se guarda como movimiento NUEVO.
        private string PrecargarDesdeEliminado(MovimientoEditVm model, Entidades.Usuario user, int idAuditoria)
        {
            var auditoria = WebCore.Helpers.EliminacionRegistroWeb.CargarParaRecuperar(_auditoriaEliminacionN, _oUsuarioN, user, idAuditoria,
                Entidades.AuditoriaEliminacion.ModuloMovimiento, out string error);
            if (auditoria == null) return error;

            if (auditoria.IdSucursal.HasValue) model.IdSucursalOrigen = auditoria.IdSucursal.Value;
            if (auditoria.IdSucursalDestino.HasValue) model.IdSucursalDestino = auditoria.IdSucursalDestino.Value;
            if (auditoria.FechaRegistro.HasValue) model.FechaMovimiento = auditoria.FechaRegistro.Value;
            model.Observaciones = auditoria.Observaciones ?? "";

            var avisos = new List<string>();
            var lineas = new List<Entidades.CortePorMovimiento>();
            foreach (var linea in auditoria.Lineas)
            {
                var corte = linea.IdCorte.HasValue ? _oCorteN.findCorteById(linea.IdCorte.Value, false) : null;
                if (corte == null || corte.IdCorte <= 0)
                {
                    avisos.Add("Se omitió la línea de «" + linea.Producto + "» porque el producto ya no existe.");
                    continue;
                }

                lineas.Add(new Entidades.CortePorMovimiento
                {
                    Corte = corte,
                    CantUnidad = linea.CantUnidad ?? 0,
                    CantKg = (float)(linea.CantKg ?? 0),
                    PesoBalanza = WebCore.Helpers.EliminacionRegistroWeb.DetalleTiene(linea.Detalle, "Balanza"),
                    PermitirIngreso = true
                });
            }

            model.Lineas = lineas.Select(MapLinea).ToList();
            ViewBag.RecuperandoEliminado = WebCore.Helpers.EliminacionRegistroWeb.TextoRecuperando(auditoria, "el movimiento", avisos);
            return "";
        }

        // Modelo del boton Eliminar de Movimientos/Editar, o null si no corresponde mostrarlo (movimiento nuevo o sin permiso).
        // Deshabilitado (con el motivo) si hay replica entre bases. La cuenta de produccion siempre lo ve.
        private WebCore.Models.EliminarRegistroVm? CrearBotonEliminar(int idMovimiento, DateTime fechaMovimiento, Entidades.Usuario user)
        {
            if (idMovimiento <= 0) return null;

            if (!user.EsUsuarioProduccion && !user.Admin)
            {
                var movimiento = _oCorteN.cargarMovimiento(idMovimiento, false);
                int idCreador = movimiento != null && movimiento.CreadoPor != null ? movimiento.CreadoPor.Id : -1;
                if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Movimiento.NuevoMovimiento, fechaMovimiento, idCreador))
                    return null;
            }

            return WebCore.Helpers.EliminacionRegistroWeb.CrearVm(
                Entidades.AuditoriaEliminacion.ModuloMovimiento, idMovimiento, "el movimiento",
                Url.Action("PrevisualizarEliminar", "Movimientos"), Url.Action("Eliminar", "Movimientos"), Url.Action("Index", "Movimientos"),
                user, _oUsuarioN,
                WebCore.Helpers.EliminacionRegistroSettings.ReplicaMovimientosEntreBases ? WebCore.Helpers.EliminacionRegistroSettings.MensajeReplicaMovimientos : null);
        }

        [HttpGet]
        public IActionResult PrevisualizarEliminar(int id)
        {
            if (WebCore.Helpers.EliminacionRegistroSettings.ReplicaMovimientosEntreBases)
                return Json(new { ok = false, mensaje = WebCore.Helpers.EliminacionRegistroSettings.MensajeReplicaMovimientos });

            var vista = id > 0 ? _oCorteN.obtenerVistaPreviaEliminacionMovimiento(id) : null;
            if (vista == null)
                return Json(new { ok = false, mensaje = "El movimiento no existe o ya fue eliminado." });

            return Json(WebCore.Helpers.EliminacionRegistroWeb.VistaPreviaJson(vista));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id, string motivo, int idUsuarioAutoriza, string clave)
        {
            try
            {
                // 0) Replica entre bases: se corta antes de pedir nada (no depende de quien sea).
                if (WebCore.Helpers.EliminacionRegistroSettings.ReplicaMovimientosEntreBases)
                    return Json(new { ok = false, mensaje = WebCore.Helpers.EliminacionRegistroSettings.MensajeReplicaMovimientos });

                // 1) Usuario y contraseña, siempre (limite de intentos por sesion).
                var auth = WebCore.Helpers.ReautenticacionEliminacion.Validar(HttpContext.Session, _usuarioActual, idUsuarioAutoriza, clave, _oUsuarioN);
                if (!auth.Ok) return Json(WebCore.Helpers.EliminacionRegistroWeb.RevalidacionFallidaJson(auth));
                var persona = auth.Usuario;

                var vista = id > 0 ? _oCorteN.obtenerVistaPreviaEliminacionMovimiento(id) : null;
                if (vista == null)
                    return Json(new { ok = false, mensaje = "El movimiento no existe o ya fue eliminado." });

                // 2) Permiso de quien puso la clave: el mismo que para modificar movimientos (con su limite de fecha).
                if (!persona.Admin && !_oUsuarioN.tienePermiso(persona, Entidades.Permisos.Movimiento.NuevoMovimiento, vista.FechaRegistro, vista.IdUsuarioCreador))
                    return Json(new { ok = false, mensaje = persona.Nombre + " no tiene permiso para eliminar este movimiento (o su fecha queda fuera de lo que su permiso permite)." });

                // 3) Eliminacion (borrado + auditoria, en una transaccion) y aviso al admin.
                var resultado = _oCorteN.eliminarMovimientoConMotivo(id, motivo, persona, _usuarioActual, WebCore.Helpers.ClientIp.Obtener(HttpContext));
                if (!resultado.Ok)
                    return Json(new { ok = false, mensaje = resultado.Mensaje });

                WebCore.Infrastructure.NegocioFactory.CrearCuentaCorriente(_empresa, _param).notificarRegistroEliminado(
                    resultado.Auditoria, persona.Nombre,
                    "el movimiento #" + id + " de " + vista.SucursalNombre + " a " + vista.SucursalDestinoNombre);

                return Json(new
                {
                    ok = true,
                    mensaje = "El movimiento se eliminó.",
                    advertencia = resultado.Advertencia ?? "",
                    redirectUrl = Url.Action("Index", "Movimientos")
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("Error al eliminar el movimiento " + id + ": " + ex);
                return Json(new { ok = false, mensaje = "Error al eliminar el movimiento. " + ex.Message });
            }
        }

        [HttpGet]
        public JsonResult BuscarProducto(string q = "")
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
                        (!string.IsNullOrWhiteSpace(p.corte) && p.corte.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (!string.IsNullOrWhiteSpace(p.CorteDesc) && p.CorteDesc.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        p.codigo.ToString().IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0)
                        .ToList();
                }

                var resultado = productos.Take(200).Select(p => new
                {
                    id = p.IdCorte,
                    codigo = p.codigo.ToString(),
                    nombre = !string.IsNullOrWhiteSpace(p.corte) ? p.corte : p.CorteDesc,
                    precio = p.precioKg
                }).ToList();

                return Json(resultado);
            }
            catch
            {
                return Json(new List<object>());
            }
        }

        [HttpGet]
        public JsonResult BuscarProductoPorCodigo(long? codigo)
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
                tipo = corte.Tipo ?? "",
                promedio = corte.Promedio,
                pesable = corte.Pesable
            });
        }

        [HttpGet]
        public PartialViewResult Detalle(int id)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, false);
            var lineas = _oCorteN.cargarCortesPorMovimiento(id, false) ?? new List<Entidades.CortePorMovimiento>();

            var model = new MovimientoDetalleVm
            {
                IdMovimiento = id,
                Origen = movimiento != null && movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre ?? "" : "",
                Destino = movimiento != null && movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre ?? "" : "",
                Observaciones = movimiento != null ? movimiento.Observaciones ?? "" : "",
                Creado = movimiento != null ? movimiento.Creado : null,
                CreadoPor = movimiento != null && movimiento.CreadoPor != null ? movimiento.CreadoPor.Nombre ?? "" : "",
                Actualizado = movimiento != null ? movimiento.Actualizado : null,
                ActualizadoPor = movimiento != null && movimiento.ActualizadoPor != null ? movimiento.ActualizadoPor.Nombre ?? "" : "",
                Lineas = lineas.Select(MapLinea).ToList()
            };

            return PartialView("_MovimientoDetalle", model);
        }

        // Permiso por fecha de un movimiento (PermisoRegistroHelper): la cuenta, la clave de la persona elegida u otro
        // usuario que autoriza. Si no alcanza, el resultado trae el JSON de rechazo que abre el modal.
        private WebCore.Helpers.ResultadoPermisoRegistro EvaluarPermiso(string accion, int idRegistro, DateTime fecha,
            Entidades.Usuario operador, string mensajeRechazo)
        {
            var user = _usuarioActual;
            var pedido = WebCore.Helpers.PedidoPermisoRegistro.Crear(Negocio.AutorizacionesRegistro.ModuloMovimientos, accion,
                idRegistro, fecha, Entidades.Permisos.Movimiento.NuevoMovimiento, null, user, operador);
            return WebCore.Helpers.PermisoRegistroHelper.Evaluar(HttpContext.Session, _oUsuarioN, pedido, user, mensajeRechazo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        // Un doble clic o un reintento con los mismos datos no graba dos veces (ver Helpers/GuardadoUnico.cs).
        [WebCore.Helpers.EvitarGuardadoDoble]
        public JsonResult Guardar(MovimientoEditVm model, int idUsuarioCreador = 0, string posInstanceId = "")
        {
            try
            {
                var user = _usuarioActual;

                // Port de Web/Controllers/MovimientosController.cs:341-347: el chequeo de
                // permiso usa SIEMPRE el usuario de sesion real (asi funciona SoloRegistrosPropios
                // sin cambios); el creador que efectivamente queda grabado se resuelve DESPUES,
                // con el id elegido en la pantalla de SeleccionUsuario (cuenta de produccion).
                // Movimiento NUEVO sin fecha tipeada a mano (2026-11-11): la fecha es la llegada estimada = hora de guardado + tiempo de
                // envio. Se calcula ANTES del chequeo de permiso para validar la fecha real que va a quedar. En edicion no se recalcula.
                DateTime ahora = DateTime.Now;
                if (model != null && model.IdMovimiento <= 0 && !model.FechaManual)
                    model.FechaMovimiento = WebCore.Helpers.MovimientoTiempos.CalcularLlegada(ahora, model.TiempoEnvioMinutos);

                // Fecha a un mes o más de hoy: se pregunta antes de seguir (ver docs/DECISIONS.md, 2026-12-22). En un movimiento nuevo
                // solo si la fecha se escribió a mano: la calculada no se puede equivocar.
                if (model != null && (model.IdMovimiento > 0 || model.FechaManual))
                {
                    DateTime? fechaAnterior = model.IdMovimiento > 0 && Negocio.FechaSospechosa.Es(model.FechaMovimiento, DateTime.Today)
                        ? _oCorteN.cargarMovimiento(model.IdMovimiento, false)?.FechaMovimiento
                        : null;
                    object? avisoFecha = WebCore.Helpers.FechaSospechosaRespuesta.SiHaceFalta(model.FechaMovimiento, fechaAnterior, model.FechaConfirmada, DateTime.Today);
                    if (avisoFecha != null)
                        return Json(avisoFecha);
                }

                DateTime fechaPermisoGuardar = model?.FechaMovimiento ?? DateTime.Today;
                // Alta desde el POS autorizada por otro usuario (2026-11-18): vale solo para un movimiento nuevo.
                bool altaAutorizadaPos = model != null && model.IdMovimiento <= 0 && AltaAutorizadaDesdePos(posInstanceId);
                // Y un movimiento ya cargado que es propio de la caja (se modifica desde el POS sin el permiso, 2026-11-19).
                bool puedeGuardarMov = altaAutorizadaPos
                    || _oUsuarioN.tienePermiso(user, Entidades.Permisos.Movimiento.NuevoMovimiento, fechaPermisoGuardar, user.Id)
                    || (model != null && model.IdMovimiento > 0 && PropiaDeLaCajaDesdePos(posInstanceId, "movimiento", model.IdMovimiento, idUsuarioCreador));
                WebCore.Helpers.ResultadoPermisoRegistro permisoMov = null;
                if (!puedeGuardarMov)
                {
                    // Clave de la persona elegida o autorizacion de otro usuario, pedidas en la misma pantalla. Sin creador
                    // (null): se mantiene el criterio de siempre, cada quien se evalua como creador.
                    int idMovimientoPedido = model != null ? model.IdMovimiento : 0;
                    permisoMov = EvaluarPermiso(
                        idMovimientoPedido > 0 ? Negocio.AutorizacionesRegistro.AccionModificacion : Negocio.AutorizacionesRegistro.AccionAlta,
                        idMovimientoPedido, fechaPermisoGuardar, ResolverUsuarioCreador(idUsuarioCreador, user), "No tiene permisos para guardar movimientos.");
                    if (!permisoMov.Permitido)
                        return Json(permisoMov.Rechazo);
                }

                user = ResolverUsuarioCreador(idUsuarioCreador, user);

                NormalizarDecimalesPosteados(model);

                string error = ValidarModelo(model);
                if (!string.IsNullOrWhiteSpace(error))
                    return Json(new { ok = false, mensaje = error });

                var entidad = model.IdMovimiento > 0 ? _oCorteN.cargarMovimiento(model.IdMovimiento, false) : new Entidades.Movimiento();
                if (entidad == null)
                    entidad = new Entidades.Movimiento();

                entidad.FechaMovimiento = model.FechaMovimiento;
                entidad.SucursalOrigen = new Entidades.Sucursal { IdSucursal = model.IdSucursalOrigen };
                entidad.SucursalDestino = new Entidades.Sucursal { IdSucursal = model.IdSucursalDestino };
                entidad.Observaciones = model.Observaciones ?? "";

                if (model.IdMovimiento > 0)
                {
                    entidad.IdMovimiento = model.IdMovimiento;
                    entidad.ActualizadoPor = user;
                    if (entidad.CreadoPor == null)
                        entidad.CreadoPor = user;
                }
                else
                {
                    entidad.CreadoPor = user;
                }

                int idMovimiento = _oCorteN.addOrEditMovimiento(entidad);
                entidad.IdMovimiento = idMovimiento;

                foreach (var linea in model.Lineas ?? new List<MovimientoLineaVm>())
                {
                    var item = new Entidades.CortePorMovimiento
                    {
                        Movimientos = entidad,
                        Corte = new Entidades.Corte { IdCorte = linea.IdCorte },
                        CantUnidad = linea.CantUnidad,
                        CantKg = linea.CantKg,
                        PesoBalanza = linea.PesoBalanza,
                        TaraKg = linea.PesoBalanza ? WebCore.Helpers.TaraLinea.AKg(linea.TaraGramos) : null,
                        PermitirIngreso = linea.PermitirIngreso,
                        // Hora de carga de la linea: la de la pantalla (corregida si el reloj de la PC estaba adelantado); en edicion
                        // las lineas que ya existian conservan la suya.
                        Creado = WebCore.Helpers.MovimientoTiempos.ResolverCreadoLinea(linea.CreadoTexto, linea.IdCorteMovimiento, ahora)
                    };

                    _oCorteN.agregarCortePorMovimiento(item);
                }

                // La clave y la autorizacion valen para un solo guardado.
                WebCore.Helpers.PermisoRegistroHelper.Confirmar(HttpContext.Session, _empresa,
                    Negocio.AutorizacionesRegistro.ModuloMovimientos, permisoMov, idMovimiento);

                return Json(new
                {
                    ok = true,
                    movimientoId = idMovimiento,
                    // Fecha que quedo guardada (llegada estimada en un movimiento nuevo): la pantalla reemplaza su vista previa por esta.
                    fechaMovimiento = entidad.FechaMovimiento.ToString("yyyy-MM-dd'T'HH:mm"),
                    mensaje = model.IdMovimiento > 0 ? "El movimiento se guardó correctamente." : "El movimiento se registró correctamente.",
                    redirectUrl = Url.Action("Index", "Movimientos"),
                    pdfUrl = Url.Action("ImprimirPdf", "Movimientos", new { id = idMovimiento }),
                    imprimirUrl = Url.Action("ImprimirTicket", "Movimientos", new { id = idMovimiento }),
                    imprimirPayloadUrl = Url.Action("ImprimirTicketPayload", "Movimientos", new { id = idMovimiento }),
                    whatsappTexto = ConstruirMensajeWhatsapp(idMovimiento)
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = ex.Message });
            }
        }

        [HttpGet]
        public IActionResult ImprimirPdf(int id)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, true);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return NotFound();

            var lineas = _oCorteN.cargarCortesPorMovimiento(id, true) ?? new List<Entidades.CortePorMovimiento>();
            byte[] bytes = WebCore.Services.GenerarDocsCore.GenerarPdfMovimiento(movimiento, lineas);
            return File(bytes, "application/pdf", "Movimiento_" + id + ".pdf");
        }

        // Port de Web/Controllers/MovimientosController.cs:415-425 (cuarta ronda de pedidos,
        // 2026-09-10, ver docs/DECISIONS.md "Batch 7: boton Imprimir en Movimientos + ticket
        // termico"). Genera HTML plano con onload="window.print()" -- es el fallback cuando el
        // agente local no esta disponible (el cliente lo carga en un iframe oculto, no en una
        // pestaña); el camino con agente es ImprimirTicketPayload.
        [HttpGet]
        public IActionResult ImprimirTicket(int id, int mm = 80)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, true);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return NotFound();

            movimiento.ListaCortesPorMov = _oCorteN.cargarCortesPorMovimiento(id, true) ?? new List<Entidades.CortePorMovimiento>();
            ViewBag.TicketMm = mm == 58 ? 58 : 80;
            return View("_TicketMovimiento", movimiento);
        }

        // GET /Movimientos/ImprimirTicketPayload?id=X&mm=58|80 -- payload JSON para el agente local
        // de impresion (ESC/POS). Port de Web/Controllers/MovimientosController.cs:428-442, agregado
        // a pedido explicito del usuario (ver docs/DECISIONS.md, 2026-09-23).
        [HttpGet]
        public IActionResult ImprimirTicketPayload(int id, int mm = 80)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, true);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return Json(new { ok = false, mensaje = "No se encontró el movimiento." });

            movimiento.ListaCortesPorMov = _oCorteN.cargarCortesPorMovimiento(id, true) ?? new List<Entidades.CortePorMovimiento>();
            int ticketMm = mm == 58 ? 58 : 80;
            return Json(new
            {
                ok = true,
                ticketMm = ticketMm,
                ticketLines = ConstruirLineasTicketMovimiento(movimiento, ticketMm)
            });
        }

        // Lineas de texto plano del ticket de movimiento para ESC/POS. Port de
        // Web/Controllers/MovimientosController.cs:738-813; debe mantenerse alineado con
        // Views/Movimientos/_TicketMovimiento.cshtml (misma informacion, sin codigo compartido,
        // igual que en el clasico).
        private List<string> ConstruirLineasTicketMovimiento(Entidades.Movimiento movimiento, int ticketMm)
        {
            var lineas = movimiento.ListaCortesPorMov ?? new List<Entidades.CortePorMovimiento>();
            int cantMaxChar = ticketMm == 58 ? 32 : 43;
            int totalUnidades = 0;
            decimal totalKilos = 0m;
            int anchoProducto = cantMaxChar == 32 ? 15 : 22;
            int anchoCant = cantMaxChar == 32 ? 5 : 6;
            int anchoKgs = cantMaxChar == 32 ? 7 : 8;

            Func<string, int, string> truncar = (texto, maximo) =>
            {
                texto = texto ?? "";
                return texto.Length > maximo ? texto.Substring(0, maximo) : texto;
            };

            Func<string, int, string> centrar = (texto, ancho) =>
            {
                texto = truncar(texto, ancho);
                int espaciosIzquierda = (ancho - texto.Length) / 2;
                if (espaciosIzquierda < 0) espaciosIzquierda = 0;
                return new string(' ', espaciosIzquierda) + texto;
            };

            Func<string, int, bool, string> ajustarColumna = (texto, ancho, derecha) =>
            {
                texto = truncar(texto, ancho);
                return derecha ? texto.PadLeft(ancho) : texto.PadRight(ancho);
            };

            var resultado = new List<string>();

            // Encabezado
            // Movimiento, Origen y Destino en negrita (pedido del usuario 2026-09-30).
            resultado.Add(EscPosFormato.Negrita(centrar("Movimiento", cantMaxChar)));
            resultado.Add(truncar("ID: " + movimiento.IdMovimiento, cantMaxChar));
            resultado.Add(EscPosFormato.Negrita(truncar("Origen: " + (movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "-"), cantMaxChar)));
            resultado.Add(EscPosFormato.Negrita(truncar("Destino: " + (movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "-"), cantMaxChar)));
            resultado.Add(truncar("Fecha: " + movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm"), cantMaxChar));
            resultado.Add(" ");
            resultado.Add(ajustarColumna("Producto", anchoProducto, false) + " " + ajustarColumna("Cant.", anchoCant, true) + "    " + ajustarColumna("Kgs.", anchoKgs, true));
            resultado.Add(new string('-', cantMaxChar));

            // Detalle: una linea por producto y otra con su codigo
            foreach (var item in lineas)
            {
                if (item == null)
                    continue;

                string nombreProducto = item.Corte != null ? item.Corte.CorteDesc : "";
                string codigoProducto = item.Corte != null ? item.Corte.Codigo.ToString() : "";
                string cantidadTexto = item.CantUnidad.ToString();
                string kilosTexto = Convert.ToDecimal(item.CantKg).ToString("N3");

                totalUnidades += item.CantUnidad;
                totalKilos += Convert.ToDecimal(item.CantKg);

                resultado.Add(ajustarColumna(nombreProducto, anchoProducto, false) + " " + ajustarColumna(cantidadTexto, anchoCant, true) + "    " + ajustarColumna(kilosTexto, anchoKgs, true));
                // Codigo en fuente B (mas chica): la termica es monocromo, no admite gris.
                resultado.Add(EscPosFormato.FuenteB(ajustarColumna("Cod:" + codigoProducto, anchoProducto, false)));
            }

            // Totales y observaciones
            resultado.Add(new string('-', cantMaxChar));
            resultado.Add(ajustarColumna("Total", anchoProducto, false) + " " + ajustarColumna(totalUnidades.ToString(), anchoCant, true) + "    " + ajustarColumna(totalKilos.ToString("N3"), anchoKgs, true));

            if (!string.IsNullOrWhiteSpace(movimiento.Observaciones))
            {
                resultado.Add("");
                resultado.Add("Observaciones:");
                string observacion = movimiento.Observaciones;
                for (int i = 0; i < observacion.Length; i += cantMaxChar)
                    resultado.Add(observacion.Substring(i, Math.Min(cantMaxChar, observacion.Length - i)));
            }

            // Firma de control: 3 lineas en blanco (NBSP, como el resto de los tickets) y una linea para
            // que la persona que controlo el movimiento escriba su nombre.
            const string blanco = "\u00A0";
            resultado.Add(blanco);
            resultado.Add(blanco);
            resultado.Add(blanco);
            const string rotuloControlado = "Controlado por: ";
            resultado.Add(rotuloControlado + new string('_', Math.Max(4, cantMaxChar - rotuloControlado.Length)));

            return resultado;
        }

        // Sin equivalente en clasico: el boton "Imprimir" nuevo de la columna Acciones del listado
        // (Index.cshtml) necesita pdfUrl/imprimirUrl/whatsappTexto de una fila puntual, pero Index
        // arma la tabla desde un DataTable liviano (obtenerMovimientos), sin cargar entidades por
        // fila -- calcularlos para las N filas visibles dispararia un N+1 real de
        // cargarMovimiento/cargarCortesPorMovimiento. Se resuelven recien al click, para 1 solo id.
        [HttpGet]
        public JsonResult ImprimirInfo(int id)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, false);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return Json(new { ok = false });

            return Json(new
            {
                ok = true,
                pdfUrl = Url.Action("ImprimirPdf", "Movimientos", new { id }),
                imprimirUrl = Url.Action("ImprimirTicket", "Movimientos", new { id }),
                imprimirPayloadUrl = Url.Action("ImprimirTicketPayload", "Movimientos", new { id }),
                whatsappTexto = ConstruirMensajeWhatsapp(id)
            });
        }

        private MovimientoEditVm CrearModeloNuevo(Entidades.Usuario user)
        {
            int idSucursalActual = user != null ? user.IdSucursal : 0;
            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            var model = new MovimientoEditVm
            {
                IdMovimiento = 0,
                EsEdicion = false,
                EmpresaCuit = ObtenerEmpresaCuit(user),
                MostrarColumnasInternas = ObtenerEmpresaCuit(user) == CuitColumnasInternas,
                FechaMovimiento = DateTime.Now,
                TiempoEnvioMinutos = WebCore.Helpers.MovimientoTiempos.LimitarMinutos(_param.GetInt(Entidades.ParamKeys.MinutosEnvioMovimiento, 0)),
                UsuarioNombre = user != null ? user.Nombre : "",
                IdSucursalOrigen = idSucursalActual
            };

            if (sucursales.Count == 2 && idSucursalActual > 0)
            {
                var destino = sucursales.FirstOrDefault(s => s.IdSucursal != idSucursalActual);
                if (destino != null)
                    model.IdSucursalDestino = destino.IdSucursal;
            }

            return model;
        }

        private MovimientoEditVm CrearModeloEdicion(int id, Entidades.Usuario user)
        {
            var movimiento = _oCorteN.cargarMovimiento(id, false);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return null;

            var lineas = _oCorteN.cargarCortesPorMovimiento(id, false) ?? new List<Entidades.CortePorMovimiento>();

            // Inicio = hora de la primera linea cargada. Se compara contra el dia del guardado: si fue otro dia, se muestra con fecha.
            DateTime? inicio = WebCore.Helpers.MovimientoTiempos.CalcularInicio(lineas.Select(l => l.Creado));
            string inicioTexto = inicio.HasValue
                ? WebCore.Helpers.HoraLineaDetalle.Formatear(FormatearFechaHora(inicio.Value), movimiento.Creado).Texto
                : "";

            return new MovimientoEditVm
            {
                IdMovimiento = movimiento.IdMovimiento,
                EsEdicion = true,
                InicioCarga = inicioTexto,
                FechaReferenciaCarga = movimiento.Creado.HasValue ? movimiento.Creado.Value.ToString("yyyy-MM-dd") : "",
                EmpresaCuit = ObtenerEmpresaCuit(user),
                MostrarColumnasInternas = ObtenerEmpresaCuit(user) == CuitColumnasInternas,
                IdSucursalOrigen = movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.IdSucursal : 0,
                IdSucursalDestino = movimiento.SucursalDestino != null ? movimiento.SucursalDestino.IdSucursal : 0,
                FechaMovimiento = movimiento.FechaMovimiento,
                Observaciones = movimiento.Observaciones ?? "",
                UsuarioNombre = user != null ? user.Nombre : "",
                Creado = movimiento.Creado.HasValue ? FormatearFechaHora(movimiento.Creado.Value) : "-",
                CreadoPor = movimiento.CreadoPor != null ? movimiento.CreadoPor.Nombre : "-",
                Actualizado = movimiento.Actualizado.HasValue ? FormatearFechaHora(movimiento.Actualizado.Value) : "-",
                ActualizadoPor = movimiento.ActualizadoPor != null ? movimiento.ActualizadoPor.Nombre : "-",
                IdMovimientoOrigen = movimiento.IdMovOrigen.HasValue && movimiento.IdMovOrigen.Value > 0 ? movimiento.IdMovOrigen.Value.ToString() : movimiento.IdMovimiento.ToString(),
                IdMovimientoDestino = movimiento.IdMovOrigen.HasValue && movimiento.IdMovOrigen.Value > 0 ? movimiento.IdMovimiento.ToString() : "-",
                Lineas = lineas.Select(MapLinea).ToList()
            };
        }

        private List<MovimientoResumenVm> ConstruirResumenes(DataTable dt)
        {
            var lista = new List<MovimientoResumenVm>();
            if (dt == null)
                return lista;

            var filas = dt.Rows.Cast<DataRow>().ToList();
            var idsConTotalesFaltantes = filas
                .Select(row => new
                {
                    IdMovimiento = ToInt(row, "Id Movimiento", "idMovimiento", "movimiento"),
                    TotalUnidad = ObtenerDecimalFila(row, "totalUnidad", "cantUnidad", "Cant Prod.", "cantProd", "kgCorte"),
                    TotalKilos = ObtenerDecimalFila(row, "totalKilos", "cantKg", "cantKgs", "kg", "kgCorte")
                })
                .Where(x => x.IdMovimiento > 0 && (x.TotalUnidad == 0m || x.TotalKilos == 0m))
                .Select(x => x.IdMovimiento)
                .Distinct()
                .ToList();

            var totalesPorMovimiento = _oCorteN.ObtenerTotalesPorMovimiento(idsConTotalesFaltantes);

            foreach (DataRow row in filas)
            {
                int idMovimiento = ToInt(row, "Id Movimiento", "idMovimiento", "movimiento");
                decimal totalUnidad = ObtenerDecimalFila(row, "totalUnidad", "cantUnidad", "Cant Prod.", "cantProd", "kgCorte");
                decimal totalKilos = ObtenerDecimalFila(row, "totalKilos", "cantKg", "cantKgs", "kg", "kgCorte");

                if (idMovimiento > 0 && (totalUnidad == 0m || totalKilos == 0m) && totalesPorMovimiento.ContainsKey(idMovimiento))
                {
                    var totales = totalesPorMovimiento[idMovimiento];
                    if (totalUnidad == 0m)
                        totalUnidad = totales.Item1;
                    if (totalKilos == 0m)
                        totalKilos = totales.Item2;
                }

                string observaciones = ToString(row, "observaciones", "Observaciones", "obs");

                lista.Add(new MovimientoResumenVm
                {
                    IdMovimiento = idMovimiento,
                    FechaMovimiento = ToDateTime(row, "Fecha Movimiento", "fechaMovimiento"),
                    Origen = ToString(row, "Origen", "sucursalOrigen", "origen"),
                    Destino = ToString(row, "Destino", "sucursalDestino", "destino"),
                    DeOrigen = ToString(row, "Id Origen", "idMovOrigen", "deOrigen"),
                    Estado = ToString(row, "Estado", "estado"),
                    TotalUnidad = totalUnidad,
                    TotalKilos = totalKilos,
                    Observaciones = observaciones,
                    TieneObservaciones = !string.IsNullOrWhiteSpace(observaciones),
                    // obtenerMovimientos (CortePg) devuelve creado / "creado por" / actualizado / "actualizado por".
                    Creado = ToDateTimeTexto(row, "creado", "Creado"),
                    CreadoPor = ToString(row, "creado por", "Creado Por", "creadoPor"),
                    Actualizado = ToDateTimeTexto(row, "actualizado", "Actualizado"),
                    ActualizadoPor = ToString(row, "actualizado por", "Actualizado Por", "actualizadoPor")
                });
            }

            return lista.OrderByDescending(x => x.FechaMovimiento).ToList();
        }

        private List<Entidades.Sucursal> ConstruirSucursalesConTodas(List<Entidades.Sucursal> sucursales)
        {
            var lista = new List<Entidades.Sucursal>
            {
                new Entidades.Sucursal { IdSucursal = 0, SucursalNombre = "Todas" }
            };

            if (sucursales != null)
                lista.AddRange(sucursales);

            return lista;
        }

        private string ObtenerNombreSucursalFiltro(List<Entidades.Sucursal> sucursales, int idSucursal)
        {
            if (idSucursal <= 0 || sucursales == null)
                return "";

            var sucursal = sucursales.FirstOrDefault(s => s.IdSucursal == idSucursal);
            return sucursal != null ? sucursal.SucursalNombre : "";
        }

        private long ObtenerEmpresaCuit(Entidades.Usuario user)
        {
            return user != null && user.Empresa != null ? user.Empresa.Cuit : 0;
        }

        private string ValidarModelo(MovimientoEditVm model)
        {
            if (model.IdSucursalOrigen <= 0 || model.IdSucursalDestino <= 0)
                return "Debe seleccionar la sucursal origen y destino.";

            if (model.IdSucursalOrigen == model.IdSucursalDestino)
                return "La sucursal origen y destino deben ser diferentes.";

            if (model.Lineas == null || model.Lineas.Count == 0)
                return "Debe agregar al menos un producto al movimiento.";

            for (int i = 0; i < model.Lineas.Count; i++)
            {
                var linea = model.Lineas[i];
                if (linea.IdCorte <= 0)
                    return "La línea " + (i + 1) + " no tiene producto válido.";

                if (linea.CantUnidad < 0)
                    return "La línea " + (i + 1) + " debe tener una cantidad mayor o igual a cero.";

                if (linea.CantKg <= 0)
                    return "La línea " + (i + 1) + " debe tener kilos mayores a cero.";
            }

            return "";
        }

        private static bool CoincideProductoMovimiento(string codigo, string descripcion, string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro))
                return true;

            string texto = filtro.Trim();
            return (codigo ?? "").IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0
                || (descripcion ?? "").IndexOf(texto, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Observacion de una linea en Lineas: "Permite ingreso" si el operador forzo la linea. El peso por balanza ya no va aca: tiene su
        // propia columna "Balanza" (2026-11-11).
        private static string ConstruirObservacionLineaMovimiento(Entidades.CortePorMovimiento linea)
        {
            return linea != null && linea.PermitirIngreso ? "Permite ingreso" : "-";
        }

        private MovimientoLineaVm MapLinea(Entidades.CortePorMovimiento linea)
        {
            return new MovimientoLineaVm
            {
                IdCorteMovimiento = linea.IdCorteMovimiento,
                IdCorte = linea.Corte != null ? linea.Corte.IdCorte : 0,
                Codigo = linea.Corte != null ? linea.Corte.Codigo : 0,
                Producto = linea.Corte != null ? linea.Corte.CorteDesc : "",
                TipoProducto = linea.Corte != null ? linea.Corte.Tipo : "",
                Pesable = linea.Corte != null && linea.Corte.Pesable,
                PromedioProducto = linea.Corte != null ? linea.Corte.Promedio : 0,
                CantUnidad = linea.CantUnidad,
                CantKg = linea.CantKg,
                PesoBalanza = linea.PesoBalanza,
                TaraGramos = WebCore.Helpers.TaraLinea.AGramos(linea.TaraKg),
                PermitirIngreso = linea.PermitirIngreso,
                CreadoTexto = linea.Creado.HasValue ? FormatearFechaHora(linea.Creado.Value) : ""
            };
        }

        private void NormalizarDecimalesPosteados(MovimientoEditVm model)
        {
            if (model == null || model.Lineas == null || Request == null || Request.Form == null)
                return;

            for (int i = 0; i < model.Lineas.Count; i++)
            {
                var linea = model.Lineas[i];
                if (linea == null)
                    continue;

                float valorFloat;
                string keyCantKg = "Lineas[" + i + "].CantKg";
                if (TryParseFloatFlexible(Request.Form[keyCantKg], out valorFloat))
                {
                    linea.CantKg = valorFloat;
                    ModelState.Remove(keyCantKg);
                }

                string keyPromedio = "Lineas[" + i + "].PromedioProducto";
                if (TryParseFloatFlexible(Request.Form[keyPromedio], out valorFloat))
                {
                    linea.PromedioProducto = valorFloat;
                    ModelState.Remove(keyPromedio);
                }
            }
        }

        private static bool TryParseFloatFlexible(string raw, out float value)
        {
            value = 0f;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            raw = raw.Trim();

            if (float.TryParse(raw, NumberStyles.Any, CultureInfo.CurrentCulture, out value))
                return true;

            if (float.TryParse(raw.Replace(".", ","), NumberStyles.Any, CultureInfo.GetCultureInfo("es-AR"), out value))
                return true;

            if (float.TryParse(raw.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out value))
                return true;

            return false;
        }

        private string ConstruirMensajeWhatsapp(int idMovimiento)
        {
            var movimiento = _oCorteN.cargarMovimiento(idMovimiento, true);
            if (movimiento == null || movimiento.IdMovimiento <= 0)
                return "Se registró un movimiento.";

            var lineas = _oCorteN.cargarCortesPorMovimiento(idMovimiento, true) ?? new List<Entidades.CortePorMovimiento>();
            int totalUnidades = lineas.Sum(x => x.CantUnidad);
            float totalKilos = lineas.Sum(x => x.CantKg);

            return string.Format(
                CultureInfo.InvariantCulture,
                "Movimiento {0}%0AOrigen: {1}%0ADestino: {2}%0AFecha: {3}%0ATotal unidades: {4}%0ATotal kilos: {5:F3}",
                movimiento.IdMovimiento,
                movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "-",
                movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "-",
                movimiento.FechaMovimiento.ToString("dd/MM/yyyy HH:mm"),
                totalUnidades,
                totalKilos);
        }

        // Trivial, mismo criterio que StockController -- deja la puerta abierta a un login real
        // futuro sin volver a tocar este archivo (con el stub, EsUsuarioProduccion=false siempre
        // devuelve usuarioSesion sin cambios).
        private Entidades.Usuario ResolverUsuarioCreador(int idUsuarioCreador, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion || idUsuarioCreador <= 0)
                return usuarioSesion;

            var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            var candidato = oUsuarioN.getUsuarioById(idUsuarioCreador);
            if (candidato == null || !candidato.Activo || candidato.IdEmpresa != usuarioSesion.IdEmpresa)
                return usuarioSesion;

            return candidato;
        }

        private List<object> ObtenerUsuariosActivosEmpresaParaCombo()
        {
            var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            var dt = oUsuarioN.obtenerUsuarios(true);
            if (dt == null || !dt.Columns.Contains("id") || !dt.Columns.Contains("nombre"))
                return new List<object>();

            return dt.AsEnumerable()
                .Select(row => new { id = ValorInt(row, "id"), nombre = ValorString(row, "nombre") })
                .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }

        private static int ValorInt(DataRow row, string columna)
        {
            return row.Table.Columns.Contains(columna) && int.TryParse(Convert.ToString(row[columna]), out int value) ? value : 0;
        }

        private static string ValorString(DataRow row, string columna)
        {
            return row.Table.Columns.Contains(columna) ? Convert.ToString(row[columna]) ?? "" : "";
        }

        private int ToInt(DataRow row, params string[] names)
        {
            foreach (string name in names)
            {
                if (row.Table.Columns.Contains(name))
                {
                    int value;
                    if (int.TryParse(Convert.ToString(row[name]), out value))
                        return value;
                }
            }

            return 0;
        }

        private DateTime ToDateTime(DataRow row, params string[] names)
        {
            foreach (string name in names)
            {
                if (row.Table.Columns.Contains(name))
                {
                    DateTime value;
                    if (DateTime.TryParse(Convert.ToString(row[name]), out value))
                        return value;
                }
            }

            return DateTime.MinValue;
        }

        // Fecha y hora con segundos (formato de la columna Creado de los listados); "" si no hay dato o no parsea.
        private string ToDateTimeTexto(DataRow row, params string[] names)
        {
            DateTime valor = ToDateTime(row, names);
            return valor == DateTime.MinValue ? "" : valor.ToString("dd/MM/yyyy HH:mm:ss");
        }

        private string ToString(DataRow row, params string[] names)
        {
            foreach (string name in names)
            {
                if (row.Table.Columns.Contains(name))
                    return Convert.ToString(row[name]) ?? "";
            }

            return "";
        }

        private decimal ObtenerDecimalFila(DataRow row, params string[] names)
        {
            foreach (string name in names)
            {
                if (!row.Table.Columns.Contains(name))
                    continue;

                decimal value;
                string raw = Convert.ToString(row[name]) ?? "";
                if (decimal.TryParse(raw, NumberStyles.Any, CultureInfo.CurrentCulture, out value))
                    return value;

                if (decimal.TryParse(raw.Replace(".", ","), NumberStyles.Any, CultureInfo.GetCultureInfo("es-AR"), out value))
                    return value;

                if (decimal.TryParse(raw.Replace(",", "."), NumberStyles.Any, CultureInfo.InvariantCulture, out value))
                    return value;
            }

            return 0m;
        }

        private string FormatearFechaHora(DateTime fecha)
        {
            return fecha.ToString("dd/MM/yyyy HH:mm");
        }
    }
}
