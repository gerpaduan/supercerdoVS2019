// Port de Web/Controllers/CajasController.cs (ver docs/DECISIONS.md, migracion ASP.NET Core,
// Modulo 7 -- Caja y tesoreria). Incluye la pantalla "Cajas Abiertas" (listado + historial +
// egresos de caja + cierre de caja + cambio de sucursal) y la pantalla administrativa separada
// "Egresos de Caja" (EgresosCaja/TiposEgresoCaja/GuardarTipoEgresoCaja/EliminarTipoEgresoCaja/
// CalcularComisionesElectronicas/GuardarComisionesElectronicas/TiposEgresoCajaOpciones) -- este
// comentario decia "NO portados en este slice" para el segundo grupo, pero las acciones ya
// estaban escritas mas abajo sin permisos reales; el gate de permisos de Egresos de Caja se
// completo en la tercera ronda de pedidos (2026-09-10, ver docs/DECISIONS.md).
//
// Usuario/empresa reales via IUsuarioSesionService (login real, ver docs/DECISIONS.md
// 2026-09-06) -- ya no hay stub hardcodeado.
//
// Step-up de Cierre de Caja (AutorizarAccionCierre/RevocarAutorizacionCierre, con
// CierreCajaStepUpRateLimiter + PermisosHelper.RegistrarElevacionCierre/ObtenerUsuarioAutorizadoCierre)
// portado en la tercera ronda de pedidos (2026-09-10, ver docs/DECISIONS.md) -- mecanismo para que
// un usuario SIN el permiso directo de cerrar caja pueda autorizar temporalmente (5 min) tipeando
// la clave de otro usuario que si lo tiene. De paso se cerraron 3 gates de servidor que hasta
// entonces aceptaban la peticion de CUALQUIER usuario logueado sin validar nada:
// CerrarCaja/ActividadesCaja/PuedeCambiarSucursalCaja (esta ultima protege tambien
// PreviewCambioSucursalCaja/CambiarSucursalCaja, que ya la llamaban). Desviacion deliberada de
// MECANISMO respecto al clasico: la elevacion se guarda en ISession (no en MemoryCache -- ver
// comentario completo en PermisosHelper.cs), porque WebCore/CajasController.cs no tiene la
// restriccion [SessionState(ReadOnly)] que forzaba esa eleccion en clasico.
//
// El boton "Ventas" de cada fila abre Ventas/MisVentas (Modulo 8, POS, no portado) -- queda
// wireado igual que el original pero da 404 al clickear, gap ya aceptado en este mismo patron
// para toda dependencia de POS (ver Compras.desdePos).
//
// AbrirCaja: todas las validaciones del original portadas 1:1 (importe>0, formato de fecha exacto
// dd/MM/yyyy HH:mm, caja ya abierta por sucursal) -- confirmado 2026-09-06 comparando linea por
// linea contra Web/Controllers/CajasController.cs:866-932. ResolverOperadorPOS (cuenta compartida
// de produccion) portado el mismo dia -- antes faltaba, la caja quedaba siempre a nombre de la
// cuenta compartida en vez del operador real resuelto por VentasController/PuntosExpendioController
// (mismo posInstanceId, misma clave de Session).
using Entidades;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Models;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class CajasController : Controller
    {
        private sealed class GuardarEgresoCajaResultado
        {
            public bool Ok { get; set; }
            public int Id { get; set; }
            public string Mensaje { get; set; } = "";
            // No nulo = hay que confirmar antes de guardar: el egreso cae en una caja YA CERRADA (CajaCerradaRespuesta) o la fecha
            // esta a un mes o mas de hoy (FechaSospechosaRespuesta).
            public object Confirmacion { get; set; }
        }

        public sealed class CambioSucursalCajaPostVm
        {
            public int IdCierre { get; set; }
            public int IdSucursalNueva { get; set; }
        }

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;
        private readonly Negocio.CierreCaja _oCierreN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Usuario _oUsuarioN;
        private readonly Negocio.Venta _oVentaN;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public CajasController(WebCore.Services.IUsuarioSesionService sesion)
        {
            _sesion = sesion;
            _empresa = sesion.Empresa;
            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oCierreN = WebCore.Infrastructure.NegocioFactory.CrearCierreCaja(_empresa, _param);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _oVentaN = WebCore.Infrastructure.NegocioFactory.CrearVenta(_empresa, _param);
        }

        // Resuelve el operador real de la cuenta compartida de produccion para AbrirCaja
        // (2026-09-06, ver docs/DECISIONS.md) -- port literal de Web/Controllers/BaseController.cs:
        // 314-320 y Web/Controllers/CajasController.cs:878. Mismo patron que VentasController/
        // PuntosExpendioController (duplicado, sin base controller comun en WebCore); lee la MISMA
        // clave de Session que esos 2 controllers escriben (OperadorPOS_<posInstanceId>), ya que
        // comparten el mismo posInstanceId dentro de la misma pestaña de POS.
        private Entidades.Usuario ResolverOperadorPOS(string posInstanceId, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;

            var json = HttpContext.Session.GetString("OperadorPOS_" + (posInstanceId ?? ""));
            if (string.IsNullOrEmpty(json)) return usuarioSesion;

            var operador = System.Text.Json.JsonSerializer.Deserialize<Entidades.Usuario>(json);
            return operador ?? usuarioSesion;
        }

        // ===== Step-up de Cierre de Caja (tercera ronda de pedidos, 2026-09-10, ver
        // docs/DECISIONS.md) -- port de Web/Controllers/CajasController.cs:805-864. =====

        // Mismo criterio que VentasController.ObtenerSessionIdEstable/ComprasController (duplicado
        // por controller, sin base controller comun en WebCore): ASP.NET Core Session no manda el
        // Set-Cookie hasta el primer write, asi que sin esto el rate-limit por sesion nunca acumula.
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }

        // Wrapper fino sobre PermisosHelper.ObtenerUsuarioAutorizadoCierre -- el chequeo de
        // permiso directo (Permisos.Caja.CerrarCaja) se resuelve aca con _oUsuarioN (el helper
        // compartido no tiene acceso a Negocio.Usuario), igual que ya hace CajasAbiertas() con
        // tienePermisoCerrarCaja.
        private Entidades.Usuario ObtenerUsuarioAutorizadoCierre()
        {
            var user = _usuarioActual;
            bool tienePermisoDirecto = user != null && _oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1);
            return WebCore.Helpers.PermisosHelper.ObtenerUsuarioAutorizadoCierre(HttpContext.Session, user, tienePermisoDirecto);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AutorizarAccionCierre(int idUsuario, string clave)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.CierreCajaStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            const string mensajeGenerico = "Usuario o contraseña incorrectos.";
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave))
            {
                return Json(WebCore.Helpers.CierreCajaStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
            {
                return Json(WebCore.Helpers.CierreCajaStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (validado == null || !validado.Activo)
            {
                return Json(WebCore.Helpers.CierreCajaStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            // Credenciales correctas pero sin Caja.CerrarCaja: se dice por que (el usuario de la pantalla ya
            // probo ser esa persona con su clave, asi que no se filtra nada nuevo). Sigue contando como intento
            // fallido para que la pantalla no sirva para probar claves de usuarios sin permiso sin limite.
            if (!_oUsuarioN.tienePermiso(validado, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1))
            {
                string nombre = string.IsNullOrWhiteSpace(validado.Nombre) ? "Ese usuario" : validado.Nombre;
                return Json(WebCore.Helpers.CierreCajaStepUpRateLimiter.RegisterFailure(sessionId)
                    .ComoRespuestaJson(nombre + " no tiene permiso para cerrar caja. Elegí a un usuario que lo tenga."));
            }

            WebCore.Helpers.CierreCajaStepUpRateLimiter.Reset(sessionId);
            WebCore.Helpers.PermisosHelper.RegistrarElevacionCierre(HttpContext.Session, validado, WebCore.Helpers.PermisosHelper.DuracionElevacionCierre);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        // SIN [ValidateAntiForgeryToken] a proposito -- se llama via navigator.sendBeacon() al
        // navegar afuera de Cierre de Caja (beforeunload), que no puede adjuntar el token. Mismo
        // criterio que el clasico (Web/Controllers/CajasController.cs:859-864).
        [HttpPost]
        public IActionResult RevocarAutorizacionCierre()
        {
            WebCore.Helpers.PermisosHelper.RevocarElevacionCierre(HttpContext.Session);
            return Json(new { ok = true });
        }

        [HttpGet]
        public IActionResult CajasAbiertas(int? idSucursal, string buscar = "", DateTime? fechaDesde = null, bool ajax = false)
        {
            var user = _usuarioActual;
            // Port de Web/Controllers/CajasController.cs:57-60 -- la pantalla en si es
            // accesible para cualquier usuario logueado (nunca se bloqueo con AccesoDenegado);
            // el historial de cierres y "PuedeModificarCierres" se gatean aparte con permisos
            // reales. PermisosPantallasWeb.Cajas.CerrarCaja/CajasAbiertasConsulta son alias de
            // Permisos.Caja.CerrarCaja/CierresDeCaja (Web/Helpers/PermisosPantallasWeb.cs:7-11).
            bool tienePermisoCerrarCaja = _oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1);

            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            int? idSucursalSeleccionada = ResolverSucursalSeleccionada(sucursales, idSucursal);
            DateTime desde = fechaDesde ?? DateTime.Today.AddDays(-7);

            ViewBag.Sucursales = sucursales;
            ViewBag.HayVariasSucursales = sucursales.Count > 1;
            ViewBag.IdSucursal = idSucursalSeleccionada;
            ViewBag.Buscar = buscar ?? "";
            ViewBag.FechaDesde = desde;
            // Port de Web/Controllers/CajasController.cs:81.
            ViewBag.PuedeModificarCierres = user != null && _oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1);
            ViewBag.TienePermisoCerrarCaja = tienePermisoCerrarCaja;
            ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();
            ViewBag.HistorialCierres = tienePermisoCerrarCaja
                ? ObtenerHistorialCierresCaja(idSucursalSeleccionada, buscar ?? "", desde, sucursales)
                : new DataTable();

            var dt = ObtenerCajasAbiertas(idSucursalSeleccionada, buscar ?? "");

            if (ajax)
                return PartialView("~/Views/Cajas/_TablaCajasAbiertas.cshtml", dt);

            ViewBag.Title = "Cajas Abiertas";
            return View("~/Views/Cajas/CajasAbiertas.cshtml", dt);
        }

        [HttpGet]
        public IActionResult HistorialCierresCaja(int? idSucursal, string buscar = "", DateTime? fechaDesde = null)
        {
            // Port de Web/Controllers/CajasController.cs:658-665 -- el historial NUNCA se
            // desbloquea con la autorizacion temporal (step-up), solo con el permiso de cerrar
            // caja en forma directa.
            if (!_oUsuarioN.tienePermiso(_usuarioActual, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1))
                return StatusCode(403, "No tiene permisos para ver cierres de caja.");

            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            int? idSucursalSeleccionada = ResolverSucursalSeleccionada(sucursales, idSucursal);
            DateTime desde = fechaDesde ?? DateTime.Today.AddDays(-7);

            ViewBag.PuedeModificarCierres = _oUsuarioN.tienePermiso(_usuarioActual, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1);
            var dt = ObtenerHistorialCierresCaja(idSucursalSeleccionada, buscar ?? "", desde, sucursales);
            return PartialView("~/Views/Cajas/_TablaCierresDeCaja.cshtml", dt);
        }

        [HttpGet]
        // fechaApertura (solo al modificar un cierre): apertura que el encargado esta probando; ventas y egresos vuelven calculados
        // desde ahi, sin guardar nada.
        public IActionResult ObtenerDatosCierre(int id, bool modoModificacion = false, string fechaApertura = null)
        {
            var usuarioAutorizado = _usuarioActual;

            Entidades.CierreCaja oCierreE = new CierreCaja();
            oCierreE.Id = id;
            var caja = oCierreE = _oCierreN.findByIdOrLast(oCierreE, Entidades.CierreCaja.tipoBusqueda.FindById, "");

            if (caja == null || caja.Id == 0)
                return NotFound("No se encontró la caja seleccionada.");

            if (modoModificacion && fechaApertura != null)
            {
                if (!_oUsuarioN.tienePermiso(_usuarioActual, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1))
                    return StatusCode(403, "No tiene permisos para modificar un cierre de caja histórico.");

                string errorApertura = AplicarAperturaModificada(caja, fechaApertura);
                if (errorApertura != null)
                    return BadRequest(errorApertura);
            }

            DateTime fechaHastaVentas = modoModificacion && caja.FechaHoraCierre.HasValue
                ? caja.FechaHoraCierre.Value
                : DateTime.Now;

            caja.EgresosCaja = _oCierreN.getMontoEgresosCajaVendedor(oCierreE);

            return Json(new
            {
                id = caja.Id,
                suc = caja.Sucursal.SucursalNombre,
                vendedor = caja.UsuarioInicio.Nombre,
                cajaInicial = caja.CajaInicio,
                fechaApertura = caja.FechaHoraInicio.Value.ToString("dd/MM/yyyy HH:mm"),
                // La misma apertura en el formato del campo editable (Modificar cierre).
                fechaAperturaEditable = caja.FechaHoraInicio.Value.ToString(WebCore.Helpers.AperturaCajaParser.Formato, System.Globalization.CultureInfo.InvariantCulture),
                // Caja ya cerrada: su fecha real. Caja abierta: "ahora", el mismo corte hasta el que se suman
                // las ventas (fechaHastaVentas), para que lo que se ve en pantalla sea coherente. Solo informativa:
                // CerrarCaja no la recibe, la fecha real se asigna al guardar.
                fechaCierre = (caja.FechaHoraCierre ?? fechaHastaVentas).ToString("dd/MM/yyyy HH:mm"),
                usuario = (caja.UsuarioCierre != null && caja.UsuarioCierre.Id > 0)
                    ? caja.UsuarioCierre.Nombre
                    : usuarioAutorizado.Nombre,
                ventas = _oCierreN.obtenerTotalVentas(oCierreE.UsuarioInicio.Id, oCierreE.Sucursal.idSucursal,
                        oCierreE.FechaHoraInicio, fechaHastaVentas).ToString(),
                egresosCaja = caja.EgresosCaja,
                cajaCierre = caja.CajaCierre,
                diferencia = caja.Diferencia,
                importeRetirado = caja.ImporteRetirado,
                cajaInicioSiguiente = caja.CajaInicioSiguiente,
                modoModificacion = modoModificacion,
                // Observacion del cierre (2026-12-26): soportaObservacion=false en SQL Server (no se muestra el interruptor). El texto
                // solo se entrega a quien puede cerrar cajas: esta accion la puede llamar cualquier usuario con sesion.
                soportaObservacion = _oCierreN.SoportaObservacionCierre,
                observacion = ObtenerUsuarioAutorizadoCierre() != null ? caja.Observacion : null,
                // Conteo de cierre del cajero (pre-cierre): soportaConteoCajero=false en SQL Server (no se muestra nada).
                soportaConteoCajero = _oCierreN.SoportaConteoCajero,
                cajaCierreCajero = caja.CajaCierreCajero,
                conteoBilletesCajero = caja.ConteoBilletesCajero,
                fechaConteoCajero = caja.FechaConteoCajero?.ToString("dd/MM/yyyy HH:mm"),
                // Clave exacta (ticks) para detectar un cambio del conteo aunque se guarde dos veces en el mismo minuto.
                fechaConteoCajeroKey = caja.FechaConteoCajero?.Ticks.ToString(),
                // Avisos del cierre (cambios posteriores al cierre y reaperturas, 2026-10-06): vacio en SQL Server.
                soportaAuditoriaCierre = _oCierreN.SoportaAuditoriaCierre,
                cambiosPosteriores = ObtenerCambiosPosterioresCierre(caja.Id),
                // Advertencia "El cajero modifico N egresos de caja de esta caja" (2026-11-10): vacio en SQL Server.
                egresosModificadosCajero = ObtenerEgresosModificadosCajero(caja),
                // POS sin conexion (2026-11-26): ventas de esta caja que se hicieron sin conexion (y sus marcas), y el
                // vendedor, para que el modal mire si en ESTA PC quedan ventas suyas sin subir.
                idVendedor = caja.UsuarioInicio.Id,
                posOfflineHabilitado = WebCore.Helpers.PosOfflineDisponibilidad.Disponible(_empresa),
                ventasSinConexion = ObtenerVentasSinConexion(caja, fechaHastaVentas),
                // Tiempo sin conexion del POS durante la caja y, si la PC perdio sus datos, el rato sin informacion (2026-12-26).
                tiempoSinConexion = ObtenerTiempoSinConexion(caja, fechaHastaVentas)
            });
        }

        // Lee la apertura que mando el navegador y la aplica a la caja en memoria. Devuelve el error para el encargado, o null.
        private string AplicarAperturaModificada(Entidades.CierreCaja caja, string fechaApertura)
        {
            if (!WebCore.Helpers.AperturaCajaParser.TryParse(fechaApertura, out DateTime nuevaApertura))
                return "Apertura tiene que tener una fecha y una hora válidas.";

            return _oCierreN.AplicarNuevaApertura(caja, nuevaApertura);
        }

        // Renglones "El POS estuvo sin conexión de A a B..." ya redactados (Negocio.PosInstalacion). Vacio en SQL Server o sin
        // las tablas. Si falla se registra y se devuelve vacio: es informativo, no debe impedir cerrar la caja.
        private List<string> ObtenerTiempoSinConexion(Entidades.CierreCaja caja, DateTime fechaHasta)
        {
            if (caja?.FechaHoraInicio == null || caja.UsuarioInicio == null || !WebCore.Helpers.PosOfflineDisponibilidad.InstalacionesDisponibles(_empresa))
                return new List<string>();
            try
            {
                var ventas = WebCore.Infrastructure.NegocioFactory.CrearPosClaveUnicaRepository(_empresa)
                    .ListarVentasOfflineEnRango(caja.UsuarioInicio.Id, caja.Sucursal.idSucursal, caja.FechaHoraInicio.Value, fechaHasta);
                return WebCore.Infrastructure.NegocioFactory.CrearPosInstalacion(_empresa).ResumenCierre(caja.UsuarioInicio.Id, caja.Sucursal.idSucursal,
                    caja.FechaHoraInicio.Value, fechaHasta, ventas.Select(v => v.FechaLocal).ToList());
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ObtenerTiempoSinConexion caja " + caja.Id + ": " + ex);
                return new List<string>();
            }
        }

        // Ventas subidas desde el POS sin conexion que caen en la caja (vendedor + sucursal + fecha). Solo con la funcion
        // disponible (la tabla puede no existir). Si falla se registra y se devuelve vacio: es un aviso, no debe impedir
        // cerrar la caja.
        private List<object> ObtenerVentasSinConexion(Entidades.CierreCaja caja, DateTime fechaHasta)
        {
            var lista = new List<object>();
            if (!WebCore.Helpers.PosOfflineDisponibilidad.Disponible(_empresa) || caja?.FechaHoraInicio == null || caja.UsuarioInicio == null)
                return lista;
            try
            {
                var ventas = WebCore.Infrastructure.NegocioFactory.CrearPosClaveUnicaRepository(_empresa)
                    .ListarVentasOfflineEnRango(caja.UsuarioInicio.Id, caja.Sucursal.idSucursal, caja.FechaHoraInicio.Value, fechaHasta);
                foreach (var v in ventas)
                {
                    lista.Add(new
                    {
                        idVenta = v.IdRegistro,
                        fecha = v.FechaLocal.ToString("dd/MM/yyyy HH:mm"),
                        recibido = v.Recibido.ToString("dd/MM/yyyy HH:mm"),
                        llegoTarde = v.LlegoTarde,
                        pendienteFacturar = v.PendienteFacturar,
                        difPrecio = v.DifPrecio,
                        detalle = v.Detalle ?? ""
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("ObtenerVentasSinConexion caja " + caja.Id + ": " + ex.Message);
            }
            return lista;
        }

        public IActionResult CerrarCaja(
                int Id,
                string CajaCierre,
                string Diferencia,
                string ImporteRetirado,
                string CajaInicioSiguiente,
                bool modoModificacion = false,
                bool confirmarVentaEnCurso = false,
                // Solo al modificar un cierre (2026-12-26). null = no se mandaron: quedan como estaban.
                string CajaInicial = null,
                string FechaApertura = null,
                // Comentario del encargado; vacio = sin observacion.
                string Observacion = null
            )
        {
            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
            // literal de Web/Controllers/CajasController.cs:751-765. Antes: "var usuarioAutorizado
            // = _usuarioActual;" sin ningun chequeo -- cualquier usuario logueado podia cerrar
            // cualquier caja llamando esta accion directo, gate de servidor real ausente.
            var usuarioAutorizado = ObtenerUsuarioAutorizadoCierre();
            if (usuarioAutorizado == null)
                return Json(new { ok = false, error = "No tiene permisos para cerrar caja. Volvé a autorizar e intentá de nuevo." });

            if (modoModificacion && !_oUsuarioN.tienePermiso(_usuarioActual, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1))
                return Json(new { ok = false, error = "No tiene permisos para modificar un cierre de caja histórico." });

            // Los dos importes que carga el encargado tienen que ser numeros: ParseFloat devuelve 0 ante vacio o
            // basura y el cierre se guardaba con $0 sin avisar. Se valida antes del aviso de ventas en curso para
            // no pedir esa confirmacion y despues rechazar.
            if (!WebCore.Helpers.ImporteCierreParser.TryParse(CajaCierre, out float cajaCierre))
                return Json(new { ok = false, error = "Caja Cierre tiene que ser un número (por ejemplo 1500 o 1500,50)." });

            if (!WebCore.Helpers.ImporteCierreParser.TryParse(ImporteRetirado, out float importeRetirado))
                return Json(new { ok = false, error = "Importe Retirado tiene que ser un número (si no se retiró nada, poné 0)." });

            // El navegador cuenta el salto de renglon como un caracter: se normaliza antes de medir.
            string observacion = (Observacion ?? "").Replace("\r\n", "\n").Trim();
            if (observacion.Length > Entidades.CierreCaja.ObservacionLargoMaximo)
                return Json(new { ok = false, error = "La observación puede tener hasta " + Entidades.CierreCaja.ObservacionLargoMaximo + " caracteres." });

            float? cajaInicialNueva = null;
            if (modoModificacion && CajaInicial != null)
            {
                if (!WebCore.Helpers.ImporteCierreParser.TryParse(CajaInicial, out float cajaInicial))
                    return Json(new { ok = false, error = "Caja Inicial tiene que ser un número (si abrió sin efectivo, poné 0)." });
                cajaInicialNueva = cajaInicial;
            }

            Entidades.CierreCaja model = _oCierreN.findByIdOrLast(
                new CierreCaja { Id = Id },
                Entidades.CierreCaja.tipoBusqueda.FindById,
                ""
            );

            if (model == null || model.Id == 0)
                return Json(new { ok = false, error = "No se encontró la caja seleccionada." });

            if (modoModificacion && !model.FechaHoraCierre.HasValue)
                return Json(new { ok = false, error = "La caja seleccionada todavía no tiene cierre para modificar." });

            // Valores guardados, para registrar que se corrigio.
            float? cajaInicioAnterior = model.CajaInicio;
            DateTime? aperturaAnterior = model.FechaHoraInicio;

            // Antes de sumar ventas y egresos: los dos salen del rango [apertura, cierre].
            if (modoModificacion && FechaApertura != null)
            {
                string errorApertura = AplicarAperturaModificada(model, FechaApertura);
                if (errorApertura != null)
                    return Json(new { ok = false, error = errorApertura });
            }
            if (cajaInicialNueva.HasValue)
                model.CajaInicio = cajaInicialNueva;

            // Ventas en curso (borrador en servidor, ver docs/DECISIONS.md "Ventas en curso"): si el cajero
            // dueno de esta caja tiene ventas sin finalizar, se avisa y hace falta confirmar. Al confirmar
            // queda registrado (evento + notificacion al admin) y las ventas quedan recuperables. No aplica
            // al modificar un cierre historico (la caja ya estaba cerrada).
            var ventasEnCursoAlCerrar = new List<Entidades.VentaBorrador>();
            if (!modoModificacion && WebCore.Helpers.PosBorradorSettings.Habilitado)
            {
                try
                {
                    ventasEnCursoAlCerrar = WebCore.Infrastructure.NegocioFactory.CrearVentaBorrador(_empresa)
                        .ListarEnCursoDelOperador(model.UsuarioInicio.Id, model.Sucursal.idSucursal)
                        .Where(b => b.CantLineas > 0)
                        .ToList();
                }
                catch (Exception exBorrador)
                {
                    // No bloquear el cierre de caja por una falla del resguardo: se sigue sin el aviso.
                    System.Diagnostics.Trace.TraceWarning("No se pudieron consultar las ventas en curso al cerrar la caja: " + exBorrador.Message);
                }

                if (ventasEnCursoAlCerrar.Count > 0 && !confirmarVentaEnCurso)
                {
                    var culturaAr = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
                    int minutosSinLatido = WebCore.Helpers.PosBorradorSettings.MinutosSinLatidoInterrumpida;
                    return Json(new
                    {
                        ok = false,
                        requiereConfirmacion = true,
                        ventasEnCurso = ventasEnCursoAlCerrar.Select(b => new
                        {
                            operador = b.NombreOperador,
                            total = b.Total.ToString("N2", culturaAr),
                            cantLineas = b.CantLineas,
                            inicio = b.Creado.ToString("dd/MM/yyyy HH:mm:ss", culturaAr),
                            // Para que el encargado decida si espera o cierra (2026-11-11, ver docs/DECISIONS.md
                            // "Vigilancia de caja del POS"): ultima senal del carrito y si sigue vivo ahora.
                            ultimaActividad = b.UltimoLatido.ToString("dd/MM/yyyy HH:mm:ss", culturaAr),
                            sinActividad = TextoTiempoSinActividad(b.SegundosSinLatido),
                            enUso = Negocio.VentaBorrador.EstaEnUso(b, minutosSinLatido)
                        })
                    });
                }
            }

            model.CajaCierre = cajaCierre;
            model.Diferencia = ParseFloat(Diferencia);
            model.ImporteRetirado = importeRetirado;
            model.CajaInicioSiguiente = ParseFloat(CajaInicioSiguiente);
            model.UsuarioCierre = usuarioAutorizado;
            model.FechaHoraCierre = modoModificacion
                ? model.FechaHoraCierre
                : (model.FechaHoraCierre != null ? model.FechaHoraCierre : DateTime.Now);
            model.Ventas = _oCierreN.obtenerTotalVentas(model.UsuarioInicio.Id, model.Sucursal.idSucursal,
                    model.FechaHoraInicio, modoModificacion ? model.FechaHoraCierre : DateTime.Now);
            model.EgresosCaja = _oCierreN.getMontoEgresosCajaVendedor(model);
            // Al modificar, la diferencia sale de los totales recien calculados y no de lo que mostraba la pantalla: la apertura o
            // la caja inicial pudieron cambiar. Misma cuenta que recalcularCierre() en CajasAbiertas.cshtml.
            if (modoModificacion)
                model.Diferencia = (float)Math.Round(((double)(model.EgresosCaja ?? 0f) + cajaCierre) - ((double)(model.CajaInicio ?? 0f) + (model.Ventas ?? 0f)), 2);

            model.Observacion = observacion.Length > 0 ? observacion : null;

            var correccion = modoModificacion
                ? Negocio.CierreCaja.ArmarCorreccion(model, cajaInicioAnterior, aperturaAnterior, usuarioAutorizado)
                : null;
            var result = _oCierreN.GuardarCierreDelEncargado(model, correccion);

            if (!result.Ok)
                return Json(new { ok = false, error = result.Mensaje });

            if (ventasEnCursoAlCerrar.Count > 0)
            {
                try
                {
                    WebCore.Infrastructure.NegocioFactory.CrearVentaBorrador(_empresa)
                        .RegistrarCierreCajaConVentas(model.UsuarioInicio.Id, model.Sucursal.idSucursal, usuarioAutorizado.Id, usuarioAutorizado.Nombre);
                }
                catch (Exception exRegistro)
                {
                    // La caja ya se cerro bien: si falla el registro solo se pierde el aviso, no se revierte el cierre.
                    System.Diagnostics.Trace.TraceWarning("No se pudo registrar el cierre de caja con ventas en curso: " + exRegistro.Message);
                }
            }

            return Json(new
            {
                ok = true,
                mensaje = modoModificacion ? "El cierre de caja se actualizó correctamente." : result.Mensaje
            });
        }

        // "hace 40 s" / "hace 3 min" / "hace 2 h" / "hace 1 d": mismo formato que "Ver ventas sin guardar" del POS
        // (VentasController.TextoSinLatido), para el aviso de ventas en curso al cerrar caja.
        private static string TextoTiempoSinActividad(int segundos)
        {
            if (segundos < 60) return "hace " + Math.Max(segundos, 0) + " s";
            if (segundos < 3600) return "hace " + (segundos / 60) + " min";
            if (segundos < 86400) return "hace " + (segundos / 3600) + " h";
            return "hace " + (segundos / 86400) + " d";
        }

        [HttpGet]
        public IActionResult PreviewCambioSucursalCaja(int idCierre, int idSucursalNueva)
        {
            var sucursales = _oSucursalN.findAll();
            if (!PuedeCambiarSucursalCaja(sucursales))
                return Json(new { ok = false, mensaje = "No tiene permisos para cambiar la sucursal de una caja." });

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return Json(new { ok = false, mensaje = "No se encontro la caja seleccionada." });
            if (!CajaSigueAbierta(cierre))
                return Json(new { ok = false, mensaje = "La caja seleccionada ya no se encuentra abierta." });

            var preview = _oCierreN.obtenerPreviewCambioSucursalCaja(cierre, idSucursalNueva);
            return Json(new
            {
                ok = true,
                puedeEjecutar = preview.PuedeEjecutar,
                mensaje = preview.Mensaje,
                tieneCajaAbiertaEnDestino = preview.TieneCajaAbiertaEnDestino,
                hayMovimientosEnDestino = preview.HayMovimientosEnDestino,
                advertenciaMovimientosEnDestino = preview.AdvertenciaMovimientosEnDestino,
                idCierreCaja = preview.IdCierreCaja,
                sucursalActual = preview.SucursalActual,
                sucursalNueva = preview.SucursalNueva,
                usuarioCaja = preview.UsuarioCaja,
                fechaDesde = preview.FechaDesde.ToString("dd/MM/yyyy HH:mm"),
                fechaHasta = preview.FechaHasta.ToString("dd/MM/yyyy HH:mm"),
                tablas = preview.Tablas.Select(t => new { tabla = t.Tabla, cantidad = t.Cantidad }).ToList()
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CambiarSucursalCaja(CambioSucursalCajaPostVm model)
        {
            var user = _usuarioActual;
            var sucursales = _oSucursalN.findAll();
            if (!PuedeCambiarSucursalCaja(sucursales))
                return Json(new { ok = false, mensaje = "No tiene permisos para cambiar la sucursal de una caja." });

            if (model == null || model.IdCierre <= 0 || model.IdSucursalNueva <= 0)
                return Json(new { ok = false, mensaje = "Datos invalidos para cambiar la sucursal." });

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = model.IdCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return Json(new { ok = false, mensaje = "No se encontro la caja seleccionada." });
            if (!CajaSigueAbierta(cierre))
                return Json(new { ok = false, mensaje = "La caja seleccionada ya no se encuentra abierta." });

            var resultado = _oCierreN.cambiarSucursalCaja(cierre, model.IdSucursalNueva, user.Id, user.Nombre);
            return Json(new
            {
                ok = resultado.Ok,
                mensaje = resultado.Mensaje,
                tablas = resultado.Tablas.Select(t => new { tabla = t.Tabla, cantidad = t.Cantidad }).ToList()
            });
        }

        [HttpGet]
        public IActionResult ActividadesCaja(int idCierre, string filtroActividad = "todos")
        {
            var user = _usuarioActual;

            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/CajasController.cs:166-168. Antes sin ningun chequeo.
            if (ObtenerUsuarioAutorizadoCierre() == null)
                return StatusCode(403, "No tiene permisos para ver actividades de caja.");

            if (idCierre <= 0)
                return BadRequest("Caja inválida.");

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return NotFound("No se encontró la caja seleccionada.");

            DataTable dt = _oCierreN.getEgresosCajaVendedor(cierre);
            dt = FiltrarActividadesCaja(dt, filtroActividad);

            string nombreVendedor = cierre.UsuarioInicio != null ? cierre.UsuarioInicio.Nombre : "cajero";
            string nombreSucursal = cierre.Sucursal != null ? cierre.Sucursal.SucursalNombre : "";

            ViewBag.DesdePOS = false;
            ViewBag.SoloEgresos = false;
            ViewBag.FiltroActividad = filtroActividad ?? "todos";
            ViewBag.CierreCaja = cierre;
            ViewBag.TiposEgresoCaja = _oCierreN.obtenerTiposEgresoCaja("", 0);
            ViewBag.TotalVisible = CalcularTotalGastosCaja(dt);
            // Port literal de Web/Controllers/CajasController.cs:189,192 (antes stub "= true" /
            // sin el chequeo de permiso -- mismo batch de Egresos de Caja, 2026-09-10).
            ViewBag.MostrarResumenMisActividades = user != null && user.Admin; // tarjeta de total solo para administradores (2026-10-28, ver docs/DECISIONS.md)
            ViewBag.ModoActividades = true;
            // Actividades de Cajas abiertas / Cerrar caja (layout comun, letra mas grande que la del POS): se usa el mismo
            // formato compacto de "Mis actividades" del POS para que la tabla entre sin dejar columnas fuera de la vista.
            ViewBag.ActividadesCompacta = true;
            ViewBag.PermitirNuevo = CajaSigueAbierta(cierre) &&
                user != null &&
                _oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditEgresoCaja, DateTime.Today, user.Id);
            ViewBag.IdCierreActividad = idCierre;
            ViewBag.SucursalActividad = nombreSucursal;
            ViewBag.TituloActividades = "Actividades";
            // Antes: un solo string concatenado "ger | San Martin" (ViewBag.SubtituloActividades)
            // -- pedido explicito del usuario (2026-09-07, ver docs/DECISIONS.md): se ve feo.
            // Se pasan por separado para que la vista los pueda mostrar cada uno con su propio
            // estilo (icono + nombre, badge de sucursal) en vez de texto plano con un pipe.
            ViewBag.VendedorActividad = nombreVendedor;
            CargarPermisosEdicionEgresos(dt, false, cierre);

            return PartialView("~/Views/Cajas/_MisEgresosCaja.cshtml", dt);
        }

        // Bug real reportado 2026-09-11 (ver docs/DECISIONS.md): F6 en POS ("Mis actividades")
        // llamaba a ActividadesCaja, que exige Permisos.Caja.CerrarCaja (el permiso de CERRAR
        // caja, no de ver la propia actividad) -- un vendedor sin ese permiso no podia ver ni sus
        // propios movimientos. El clasico (Web/Controllers/CajasController.cs:130-162) resuelve
        // esto con una accion separada, MisEgresosCaja, sin ese gate -- se porta acá como
        // MisActividadesCaja, sin tocar ActividadesCaja (que sigue siendo la pantalla admin de
        // Cajas Abiertas, correctamente gateada). A diferencia del clasico (que resuelve la caja
        // del vendedor de sesion internamente y por eso nunca puede ver la caja de otro), aca se
        // recibe idCierre ya resuelto server-side por VentasController.POS (correcto tambien para
        // cuentas de produccion, que ObtenerCajaAbiertaUsuario(_usuarioActual) no resolveria bien
        // -- ver Batch 4/docs/DECISIONS.md) -- por eso se valida que la caja consultada sea
        // realmente la propia antes de mostrarla, en vez de confiar ciegamente en el idCierre que
        // manda el cliente.
        [HttpGet]
        public IActionResult MisActividadesCaja(int idCierre, string filtroActividad = "todos")
        {
            var user = _usuarioActual;
            if (idCierre <= 0)
                return BadRequest("Caja inválida.");

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return NotFound("No se encontró la caja seleccionada.");

            // Solo la propia actividad: sin esto, cualquier usuario logueado podria ver la caja de
            // otro cambiando el idCierre a mano. Las cuentas de produccion (usuario compartido) no
            // se pueden validar por Id sin el posInstanceId -- quedan confiadas al mismo criterio
            // que el resto del flujo de POS para ese tipo de cuenta.
            bool esPropiaCaja = cierre.UsuarioInicio != null && cierre.UsuarioInicio.Id == user.Id;
            if (!esPropiaCaja && !user.EsUsuarioProduccion)
                return StatusCode(403, "No tiene permisos para ver esta actividad de caja.");

            DataTable dt = _oCierreN.getEgresosCajaVendedor(cierre);
            dt = FiltrarActividadesCaja(dt, filtroActividad);

            string nombreVendedor = cierre.UsuarioInicio != null ? cierre.UsuarioInicio.Nombre : "cajero";
            string nombreSucursal = cierre.Sucursal != null ? cierre.Sucursal.SucursalNombre : "";

            ViewBag.DesdePOS = false;
            ViewBag.SoloEgresos = false;
            ViewBag.FiltroActividad = filtroActividad ?? "todos";
            ViewBag.CierreCaja = cierre;
            ViewBag.TiposEgresoCaja = _oCierreN.obtenerTiposEgresoCaja("", 0);
            ViewBag.TotalVisible = CalcularTotalGastosCaja(dt);
            ViewBag.MostrarResumenMisActividades = user != null && user.Admin; // tarjeta de total solo para administradores (2026-10-28, ver docs/DECISIONS.md)
            ViewBag.ModoActividades = true;
            ViewBag.PermitirNuevo = CajaSigueAbierta(cierre) &&
                user != null &&
                _oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditEgresoCaja, DateTime.Today, user.Id);
            ViewBag.IdCierreActividad = idCierre;
            ViewBag.SucursalActividad = nombreSucursal;
            ViewBag.TituloActividades = "Actividades";
            ViewBag.VendedorActividad = nombreVendedor;
            // Boton "Mi cierre" (conteo de cierre del cajero): solo en la propia caja, abierta, y si el motor lo soporta.
            ViewBag.PermitirMiCierre = _oCierreN.SoportaConteoCajero && CajaSigueAbierta(cierre);
            ViewBag.UrlMiCierre = Url.Action("MiCierreCaja", "Cajas", new { idCierre });
            // Si ya cargo su conteo el boton dice "Actualizar mi cierre" (modo actualizar).
            ViewBag.MiCierreYaCargado = cierre.CajaCierreCajero.HasValue;
            // desdePos=true (2026-11-10, ver docs/DECISIONS.md "Egresos propios desde Mis actividades"): esta accion solo la
            // abre el POS (F6). Con false caia en la regla de la pantalla admin (solo Admin modifica) y un cajero no admin
            // -- o el operador de la cuenta de produccion -- no veia Modificar en sus propios egresos. El clasico
            // (Web/Controllers/CajasController.cs:159) pasaba el desdePos real; el port lo habia dejado fijo en false.
            CargarPermisosEdicionEgresos(dt, true, cierre);
            // Compras de la propia caja abierta: el boton Modificar abre la compra en el modal del POS (desde ahi tambien se elimina).
            AgregarComprasModificablesPos(dt, cierre);

            return PartialView("~/Views/Cajas/_MisEgresosCaja.cshtml", dt);
        }

        // ===== Conteo de cierre del cajero (pre-cierre, 2026-10-06, ver docs/DECISIONS.md) =====
        // El cajero cuenta su caja (con el contador de billetes) y deja su importe registrado en la propia fila
        // de cierrecaja. NO es un egreso (no entra en EgresosCaja ni en la diferencia): el encargado lo ve en el
        // modal "Cerrar caja" y el cierre oficial (CajaCierre) lo sigue confirmando el encargado.

        // Mismo criterio que MisActividadesCaja: solo la propia caja (las cuentas de produccion, usuario compartido,
        // no se pueden validar por Id y quedan confiadas al mismo criterio que el resto del flujo de POS).
        private bool EsCajaPropiaDelUsuario(CierreCaja cierre)
        {
            var user = _usuarioActual;
            if (user == null || cierre == null || cierre.UsuarioInicio == null) return false;
            return cierre.UsuarioInicio.Id == user.Id || user.EsUsuarioProduccion;
        }

        [HttpGet]
        public IActionResult MiCierreCaja(int idCierre)
        {
            if (idCierre <= 0)
                return BadRequest("Caja inválida.");

            if (!_oCierreN.SoportaConteoCajero)
                return BadRequest("El conteo de cierre del cajero no está disponible en esta base de datos.");

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return NotFound("No se encontró la caja seleccionada.");

            if (!EsCajaPropiaDelUsuario(cierre))
                return StatusCode(403, "No tiene permisos para cargar el cierre de esta caja.");

            if (!CajaSigueAbierta(cierre))
                return BadRequest("La caja seleccionada ya no se encuentra abierta.");

            return PartialView("~/Views/Cajas/_MiCierreCaja.cshtml", cierre);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarConteoCierreCajero(int idCierre, string importe, string conteoBilletes = "")
        {
            if (idCierre <= 0)
                return Json(new { ok = false, mensaje = "Caja inválida." });

            if (!_oCierreN.SoportaConteoCajero)
                return Json(new { ok = false, mensaje = "El conteo de cierre del cajero no está disponible en esta base de datos." });

            if (string.IsNullOrWhiteSpace(importe))
                return Json(new { ok = false, mensaje = "Ingresá el importe que contaste." });

            // Mismo criterio que CerrarCaja/Egreso (ParseFloat): el input manda "1234.50" (lo escribe la calculadora o
            // el cajero) y la coma se toma como decimal. NO usar ParseDecimalFlexible: con es-AR leería "1234.50" como 123450.
            if (!decimal.TryParse(importe.Trim().Replace(",", "."), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal importeDecimal)
                || importeDecimal < 0 || importeDecimal > 100000000000m)
                return Json(new { ok = false, mensaje = "El importe ingresado no es válido." });

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0)
                return Json(new { ok = false, mensaje = "No se encontró la caja seleccionada." });

            if (!EsCajaPropiaDelUsuario(cierre))
                return StatusCode(403, "No tiene permisos para cargar el cierre de esta caja.");

            if (!CajaSigueAbierta(cierre))
                return Json(new { ok = false, mensaje = "La caja ya fue cerrada: no se puede modificar el conteo." });

            // Si ya habia un conteo cargado, esto es una actualizacion (cambia el titulo del aviso al guardar).
            bool esActualizacion = cierre.CajaCierreCajero.HasValue;

            try
            {
                // El UPDATE vuelve a exigir caja abierta (carrera con el cierre del encargado): false = ya se cerro.
                if (!_oCierreN.GuardarConteoCajero(idCierre, (float)importeDecimal, conteoBilletes ?? ""))
                    return Json(new { ok = false, mensaje = "La caja ya fue cerrada: no se puede modificar el conteo." });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo guardar el conteo de cierre del cajero (caja " + idCierre + "): " + ex.Message);
                return Json(new { ok = false, mensaje = "No se pudo guardar el conteo. Intentá nuevamente." });
            }

            // URLs para el modal post-guardado (cerrar / ticket / PDF / mail), ver post-comprobante.js.
            return Json(new
            {
                ok = true,
                esActualizacion,
                mensaje = esActualizacion ? "Se actualizó correctamente el conteo de tu cierre de caja." : "Se guardó correctamente el conteo de tu cierre de caja.",
                importe = importeDecimal,
                fecha = DateTime.Now.ToString("dd/MM/yyyy HH:mm"),
                ticketUrl = Url.Action("ImprimirTicketConteoCierre", "Cajas", new { idCierre }),
                ticketPayloadUrl = Url.Action("ImprimirTicketConteoCierrePayload", "Cajas", new { idCierre }),
                pdfUrl = Url.Action("ImprimirPdfConteoCierre", "Cajas", new { idCierre }),
                emailDatosUrl = Url.Action("ObtenerDatosEmailConteoCierre", "Cajas", new { idCierre }),
                emailEnviarUrl = Url.Action("EnviarConteoCierreEmail", "Cajas")
            });
        }

        // Registros de auditoria de un cierre (alta/modificacion/eliminacion de ventas, compras, pagos y egresos que cayeron
        // en la caja ya cerrada, y reaperturas) para el aviso del modal "Cerrar caja". Lista vacia si no hay soporte
        // (SQL Server) o si falla la lectura: el aviso es informativo y no debe romper el modal.
        private List<object> ObtenerCambiosPosterioresCierre(int idCierre)
        {
            var lista = new List<object>();
            if (!_oCierreN.SoportaAuditoriaCierre || idCierre <= 0) return lista;

            // Solo quien puede cerrar cajas (permiso directo o step-up) ve el detalle de los cambios: ObtenerDatosCierre
            // en si no exige permiso, pero el detalle de la auditoria no se le entrega a cualquier usuario logueado.
            if (ObtenerUsuarioAutorizadoCierre() == null) return lista;

            try
            {
                DataTable dt = _oCierreN.obtenerAuditoriaCierre(idCierre);
                string Texto(DataRow r, string col) => r[col] == DBNull.Value ? "" : Convert.ToString(r[col]);
                double? Numero(DataRow r, string col) => r[col] == DBNull.Value ? (double?)null : Convert.ToDouble(r[col]);

                foreach (DataRow r in dt.Rows)
                {
                    lista.Add(new
                    {
                        tipo = Texto(r, "tipo"),
                        origen = Texto(r, "origen"),
                        idOrigen = r["idorigen"] == DBNull.Value ? (int?)null : Convert.ToInt32(r["idorigen"]),
                        accion = Texto(r, "accion"),
                        fecha = Convert.ToDateTime(r["fecha"]).ToString("dd/MM/yyyy HH:mm"),
                        usuario = Texto(r, "usuario"),
                        importeAnterior = Numero(r, "importeanterior"),
                        importeNuevo = Numero(r, "importenuevo"),
                        formaPagoAnterior = Texto(r, "formapagoanterior"),
                        formaPagoNueva = Texto(r, "formapagonueva"),
                        detalle = Texto(r, "detalle")
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("No se pudieron leer los avisos del cierre " + idCierre + ": " + ex.Message);
            }

            return lista;
        }

        // Advertencia del modal "Cerrar Caja" (2026-11-10, ver docs/DECISIONS.md "Advertencia de egresos modificados por el
        // cajero al cerrar caja"): cada modificacion que el propio cajero hizo sobre sus egresos de esta caja, con el antes ->
        // despues. Sin umbral de tiempo: cualquier modificacion del cajero cuenta. Las de otro usuario no. Lista vacia si no
        // hay soporte (SQL Server), si quien mira no puede cerrar cajas o si falla la lectura: el aviso no debe romper el modal.
        private List<object> ObtenerEgresosModificadosCajero(CierreCaja caja)
        {
            var lista = new List<object>();
            if (!_oCierreN.SoportaAuditoriaEgresos || caja == null || caja.Id <= 0) return lista;

            // Mismo criterio que ObtenerCambiosPosterioresCierre: el detalle solo lo ve quien puede cerrar cajas.
            if (ObtenerUsuarioAutorizadoCierre() == null) return lista;

            try
            {
                DataTable dt = _oCierreN.obtenerModificacionesEgresosDelCajero(caja);
                string Texto(DataRow r, string col) => r[col] == DBNull.Value ? "" : (Convert.ToString(r[col]) ?? "");
                double? Numero(DataRow r, string col) => r[col] == DBNull.Value ? (double?)null : Convert.ToDouble(r[col]);
                int? Entero(DataRow r, string col) => r[col] == DBNull.Value ? (int?)null : Convert.ToInt32(r[col]);
                DateTime? FechaHora(DataRow r, string col) => r[col] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(r[col]);

                foreach (DataRow r in dt.Rows)
                {
                    var modificacion = new WebCore.Helpers.ModificacionEgresoCaja
                    {
                        MontoAnterior = Numero(r, "montoanterior"),
                        MontoNuevo = Numero(r, "montonuevo"),
                        IdTipoAnterior = Entero(r, "idtipoanterior"),
                        IdTipoNuevo = Entero(r, "idtiponuevo"),
                        TipoAnterior = Texto(r, "tipoanterior"),
                        TipoNuevo = Texto(r, "tiponuevo"),
                        FechaAnterior = FechaHora(r, "fechahoraanterior"),
                        FechaNueva = FechaHora(r, "fechahoranueva"),
                        IdSucursalAnterior = Entero(r, "idsucursalanterior"),
                        IdSucursalNueva = Entero(r, "idsucursalnueva"),
                        SucursalAnterior = Texto(r, "sucursalanterior"),
                        SucursalNueva = Texto(r, "sucursalnueva"),
                        DescripcionAnterior = Texto(r, "descripcionanterior"),
                        DescripcionNueva = Texto(r, "descripcionnueva")
                    };

                    var cambios = WebCore.Helpers.EgresoModificadoCajero.DescribirCambios(modificacion);
                    lista.Add(new
                    {
                        idEgreso = Convert.ToInt32(r["idegresocaja"]),
                        tipo = modificacion.TipoNuevo,
                        descripcion = modificacion.DescripcionNueva,
                        creado = WebCore.Helpers.EgresoModificadoCajero.FechaCorta(FechaHora(r, "creadoegreso")),
                        modificado = WebCore.Helpers.EgresoModificadoCajero.FechaCorta(FechaHora(r, "fecha")),
                        usuario = Texto(r, "usuario"),
                        cambios = cambios.Count > 0 ? cambios : new List<string> { WebCore.Helpers.EgresoModificadoCajero.SinCambiosRegistrados }
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("No se pudieron leer las modificaciones de egresos de la caja " + caja.Id + ": " + ex.Message);
            }

            return lista;
        }

        // ===== Reabrir la ultima caja cerrada de un usuario (2026-10-06, ver docs/DECISIONS.md) =====
        // Solo desde el historial, solo la ULTIMA caja del usuario en esa sucursal, con permiso Caja.CierresDeCaja (el
        // mismo que "Modificar" un cierre) y motivo obligatorio. El repositorio vuelve a validar todo en el UPDATE.

        [HttpGet]
        public IActionResult PreviewReaperturaCaja(int idCierre)
        {
            if (!_oUsuarioN.tienePermiso(_usuarioActual, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1))
                return StatusCode(403, "No tiene permisos para reabrir cajas.");

            if (!_oCierreN.SoportaAuditoriaCierre)
                return Json(new { ok = false, mensaje = "La reapertura de cajas no está disponible en esta base de datos." });

            try
            {
                var p = _oCierreN.obtenerPreviewReapertura(idCierre);
                var culturaAr = new CultureInfo("es-AR");
                string Fecha(DateTime? d) => d.HasValue ? d.Value.ToString("dd/MM/yyyy HH:mm", culturaAr) : "";
                string Monto(double? v) => v.HasValue ? "$ " + v.Value.ToString("N2", culturaAr) : "(vacío)";

                string haceCuanto = "";
                if (p.FechaCierre.HasValue)
                {
                    TimeSpan t = DateTime.Now - p.FechaCierre.Value;
                    haceCuanto = t.TotalDays >= 1 ? Math.Floor(t.TotalDays) + " día(s)" : t.TotalHours >= 1 ? Math.Floor(t.TotalHours) + " hora(s)" : Math.Max(0, Math.Floor(t.TotalMinutes)) + " minuto(s)";
                }

                return Json(new
                {
                    ok = true,
                    puedeReabrir = p.PuedeReabrir,
                    mensaje = p.Mensaje,
                    idCierre = p.IdCierreCaja,
                    usuario = p.UsuarioCaja,
                    sucursal = p.SucursalNombre,
                    apertura = Fecha(p.FechaApertura),
                    cierre = Fecha(p.FechaCierre),
                    cerradaPor = p.CerradaPor,
                    haceCuanto,
                    cajaCierre = Monto(p.CajaCierre),
                    importeRetirado = Monto(p.ImporteRetirado),
                    cajaInicioSiguiente = Monto(p.CajaInicioSiguiente),
                    ventasDelHueco = p.VentasDelHueco,
                    importeVentasDelHueco = Monto(p.ImporteVentasDelHueco),
                    egresosDelHueco = p.EgresosDelHueco,
                    importeEgresosDelHueco = Monto(p.ImporteEgresosDelHueco),
                    pagosDelHueco = p.PagosDelHueco,
                    cajaAbiertaEnOtraSucursal = p.TieneCajaAbiertaEnOtraSucursal
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo calcular la reapertura de la caja " + idCierre + ": " + ex.Message);
                return Json(new { ok = false, mensaje = "No se pudo calcular la reapertura. Intentá nuevamente." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ReabrirCaja(int idCierre, string motivo)
        {
            var user = _usuarioActual;
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CierresDeCaja, DateTime.Today, -1))
                return StatusCode(403, "No tiene permisos para reabrir cajas.");

            if (!_oCierreN.SoportaAuditoriaCierre)
                return Json(new { ok = false, mensaje = "La reapertura de cajas no está disponible en esta base de datos." });

            if (idCierre <= 0)
                return Json(new { ok = false, mensaje = "Caja inválida." });

            motivo = (motivo ?? "").Trim();
            if (motivo.Length == 0)
                return Json(new { ok = false, mensaje = "Ingresá el motivo de la reapertura." });
            if (motivo.Length > 500)
                return Json(new { ok = false, mensaje = "El motivo es demasiado largo (máximo 500 caracteres)." });

            try
            {
                var resultado = _oCierreN.reabrirCierreCaja(idCierre, user.Id, user.Nombre ?? user.User ?? "", motivo);
                return Json(new { ok = resultado.Ok, mensaje = resultado.Mensaje });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo reabrir la caja " + idCierre + ": " + ex.Message);
                return Json(new { ok = false, mensaje = "No se pudo reabrir la caja. Intentá nuevamente." });
            }
        }

        // Estado liviano del conteo del cajero para que el modal "Cerrar caja" del encargado se entere, mientras esta
        // abierto, de que el cajero cargo o corrigio su cierre (sondeo periodico, ver CajasAbiertas.cshtml). Solo lee
        // la fila de la caja: no recalcula ventas ni egresos (eso lo hace ObtenerDatosCierre).
        [HttpGet]
        public IActionResult EstadoConteoCierreCajero(int id)
        {
            if (ObtenerUsuarioAutorizadoCierre() == null)
                return StatusCode(403, "No tiene permisos para cerrar caja.");

            var cierre = id > 0
                ? _oCierreN.findByIdOrLast(new CierreCaja { Id = id }, CierreCaja.tipoBusqueda.FindById, "")
                : null;
            if (cierre == null || cierre.Id == 0)
                return NotFound("No se encontró la caja seleccionada.");

            return Json(new
            {
                ok = true,
                soportaConteoCajero = _oCierreN.SoportaConteoCajero,
                cerrada = !CajaSigueAbierta(cierre),
                cajaCierreCajero = cierre.CajaCierreCajero,
                fechaConteoCajero = cierre.FechaConteoCajero?.ToString("dd/MM/yyyy HH:mm"),
                fechaConteoCajeroKey = cierre.FechaConteoCajero?.Ticks.ToString()
            });
        }

        // ===== Comprobante del conteo de cierre del cajero: ticket 58/80, PDF y mail (mismo modal que egresos/pagos). =====

        // Arma los datos del comprobante o devuelve null si no hay conteo cargado / el usuario no puede verlo.
        // Puede verlo el cajero dueno de la caja (recien guardado desde el POS) o quien tiene permiso de cerrar caja.
        private ReciboConteoCierreVm ConstruirReciboConteoCierreVm(int idCierre)
        {
            var user = _usuarioActual;
            if (user == null || idCierre <= 0) return null;

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0 || !cierre.CajaCierreCajero.HasValue) return null;

            bool puede = EsCajaPropiaDelUsuario(cierre)
                || _oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1);
            if (!puede) return null;

            var sucursal = cierre.Sucursal;
            var empresa = user.Empresa;
            if (empresa == null && sucursal != null && sucursal.IdEmpresa > 0)
                empresa = _oSucursalN.findEmpresaById(sucursal.IdEmpresa);

            return new ReciboConteoCierreVm
            {
                Cierre = cierre,
                Empresa = empresa,
                SucursalNombre = sucursal != null ? (sucursal.SucursalNombre ?? "") : "",
                CajeroNombre = cierre.UsuarioInicio != null ? (cierre.UsuarioInicio.Nombre ?? "") : ""
            };
        }

        private static string NombreEmpresaConteo(ReciboConteoCierreVm vm)
        {
            string nombre = vm.Empresa != null
                ? (!string.IsNullOrWhiteSpace(vm.Empresa.NombreFantasia) ? vm.Empresa.NombreFantasia : vm.Empresa.RazonSocialAfip)
                : "";
            return string.IsNullOrWhiteSpace(nombre) ? "CarniSys" : nombre;
        }

        // HTML del ticket: fallback por navegador (iframe oculto de ticket-print.js). Mismo texto que el payload.
        [HttpGet]
        public IActionResult ImprimirTicketConteoCierre(int idCierre, int mm = 80)
        {
            var vm = ConstruirReciboConteoCierreVm(idCierre);
            if (vm == null) return NotFound();

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            ViewBag.TicketMm = ticketMm;
            ViewBag.TicketTitulo = "Conteo de cierre de caja " + vm.Cierre.Id;
            // Sin formato ESC/POS: este HTML lo imprime el navegador y mostraria los caracteres de control.
            ViewBag.TicketLineas = string.Join("\n", WebCore.Services.ComprobanteTickets.ConstruirLineasConteoCierre(vm, ticketMm, false));
            return View("~/Views/Shared/_TicketTexto.cshtml");
        }

        // Payload JSON para el agente de impresion ESC/POS local.
        [HttpGet]
        public IActionResult ImprimirTicketConteoCierrePayload(int idCierre, int mm = 80)
        {
            var vm = ConstruirReciboConteoCierreVm(idCierre);
            if (vm == null) return Json(new { ok = false, mensaje = "No se encontró el conteo de cierre." });

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            return Json(new
            {
                ok = true,
                ticketMm,
                ticketLines = WebCore.Services.ComprobanteTickets.ConstruirLineasConteoCierre(vm, ticketMm, true)
            });
        }

        [HttpGet]
        public IActionResult ImprimirPdfConteoCierre(int idCierre)
        {
            var vm = ConstruirReciboConteoCierreVm(idCierre);
            if (vm == null) return NotFound();

            byte[] bytes = WebCore.Services.GenerarDocsCore.GenerarPdfConteoCierre(vm);
            return File(bytes, "application/pdf", "Conteo_cierre_caja_" + vm.Cierre.Id + ".pdf");
        }

        // Datos para precargar el modal de mail. No hay persona/email asociados: el destino arranca vacio y se tipea.
        [HttpGet]
        public IActionResult ObtenerDatosEmailConteoCierre(int idCierre)
        {
            try
            {
                var vm = ConstruirReciboConteoCierreVm(idCierre);
                if (vm == null) return Json(new { ok = false, msg = "Conteo de cierre no encontrado." });

                string empresa = NombreEmpresaConteo(vm);
                var culturaAr = new CultureInfo("es-AR");
                string cuerpo =
                    "Hola,\n\n" +
                    "Te enviamos adjunto el comprobante del conteo de cierre de la caja N° " + vm.Cierre.Id + ".\n\n" +
                    "Cajero: " + vm.CajeroNombre + "\n" +
                    "Efectivo contado: $" + Convert.ToDecimal(vm.Cierre.CajaCierreCajero ?? 0f).ToString("N2", culturaAr) + "\n\n" +
                    "Saludos,\n" + empresa;

                return Json(new
                {
                    ok = true,
                    email = "",
                    asunto = "Conteo de cierre de caja N° " + vm.Cierre.Id + " - " + empresa,
                    mensaje = cuerpo,
                    empresa,
                    replyTo = vm.Empresa != null ? (vm.Empresa.Email ?? "") : ""
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        [HttpPost]
        public IActionResult EnviarConteoCierreEmail(int idCierre, string emailDestino, string asunto, string mensaje)
        {
            try
            {
                var vm = ConstruirReciboConteoCierreVm(idCierre);
                if (vm == null) return Json(new { ok = false, msg = "Conteo de cierre no encontrado." });

                emailDestino = (emailDestino ?? "").Trim();
                asunto = (asunto ?? "").Trim();
                mensaje = (mensaje ?? "").Trim();

                if (string.IsNullOrWhiteSpace(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email destino." });
                if (!SmtpMailHelper.IsValidEmail(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email válido." });
                if (string.IsNullOrWhiteSpace(asunto))
                    return Json(new { ok = false, msg = "Ingrese un asunto." });

                byte[] pdfBytes = WebCore.Services.GenerarDocsCore.GenerarPdfConteoCierre(vm);
                string empresa = NombreEmpresaConteo(vm);
                string replyToEmail = vm.Empresa != null ? (vm.Empresa.Email ?? "").Trim() : "";

                SmtpMailHelper.SendMail(
                    toEmail: emailDestino,
                    toName: "",
                    subject: asunto,
                    bodyHtml: WebCore.Services.MailCuerpoHtml.DesdeTexto(mensaje),
                    attachmentFileName: "Conteo_cierre_caja_" + vm.Cierre.Id + ".pdf",
                    attachmentBytes: pdfBytes,
                    attachmentContentType: "application/pdf",
                    fromNameOverride: SmtpMailHelper.BuildTenantFromName(empresa),
                    replyToEmail: SmtpMailHelper.IsValidEmail(replyToEmail) ? replyToEmail : null,
                    replyToName: empresa
                );

                return Json(new { ok = true, msg = "El comprobante se envió correctamente." });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo enviar el email. " + ex.Message });
            }
        }

        // ===== Ticket de apertura de caja (2026-10-17): ticket 58/80 mm en el mismo modal que egresos/pagos (post-comprobante.js).
        // Sin PDF ni mail: AbrirCaja solo devuelve las dos URLs del ticket y el modal oculta el resto de los botones. =====

        // Arma los datos del ticket o devuelve null si la caja no existe / el usuario no puede verla. Puede verla quien abrio
        // la caja (recien abierta desde el POS) o quien tiene permiso de cerrar caja. No exige que la caja siga abierta.
        private ReciboAperturaCajaVm ConstruirReciboAperturaVm(int idCierre)
        {
            var user = _usuarioActual;
            if (user == null || idCierre <= 0) return null;

            var cierre = _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "");
            if (cierre == null || cierre.Id == 0) return null;

            bool puede = EsCajaPropiaDelUsuario(cierre)
                || _oUsuarioN.tienePermiso(user, Entidades.Permisos.Caja.CerrarCaja, DateTime.Today, -1);
            if (!puede) return null;

            var sucursal = cierre.Sucursal;
            var empresa = user.Empresa;
            if (empresa == null && sucursal != null && sucursal.IdEmpresa > 0)
                empresa = _oSucursalN.findEmpresaById(sucursal.IdEmpresa);

            return new ReciboAperturaCajaVm
            {
                Cierre = cierre,
                Empresa = empresa,
                SucursalNombre = sucursal != null ? (sucursal.SucursalNombre ?? "") : "",
                UsuarioNombre = cierre.UsuarioInicio != null ? (cierre.UsuarioInicio.Nombre ?? "") : ""
            };
        }

        // HTML del ticket: fallback por navegador (iframe oculto de ticket-print.js). Mismo texto que el payload.
        [HttpGet]
        public IActionResult ImprimirTicketApertura(int idCierre, int mm = 80)
        {
            var vm = ConstruirReciboAperturaVm(idCierre);
            if (vm == null) return NotFound();

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            ViewBag.TicketMm = ticketMm;
            ViewBag.TicketTitulo = "Apertura de caja " + vm.Cierre.Id;
            // Sin formato ESC/POS: este HTML lo imprime el navegador y mostraria los caracteres de control.
            ViewBag.TicketLineas = string.Join("\n", WebCore.Services.ComprobanteTickets.ConstruirLineasAperturaCaja(vm, ticketMm, false));
            return View("~/Views/Shared/_TicketTexto.cshtml");
        }

        // Payload JSON para el agente de impresion ESC/POS local.
        [HttpGet]
        public IActionResult ImprimirTicketAperturaPayload(int idCierre, int mm = 80)
        {
            var vm = ConstruirReciboAperturaVm(idCierre);
            if (vm == null) return Json(new { ok = false, mensaje = "No se encontró la apertura de caja." });

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            return Json(new
            {
                ok = true,
                ticketMm,
                ticketLines = WebCore.Services.ComprobanteTickets.ConstruirLineasAperturaCaja(vm, ticketMm, true)
            });
        }

        [HttpGet]
        public IActionResult NuevoEgresoCaja(int id = 0, bool desdePos = false, int idCierre = 0)
        {
            var user = _usuarioActual;

            // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
            // literal de Web/Controllers/CajasController.cs:210-215. Igual que clasico, el gate se
            // saltea cuando desdePos=true: el egreso se registra desde el propio POS del vendedor,
            // ya protegido por el acceso al POS en si (misma decision que clasico, no una omision).
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditEgresoCaja, DateTime.Today, user.Id) && !desdePos)
                return StatusCode(403, "No tiene permisos para registrar egresos de caja.");

            CierreCaja? cierreContexto = idCierre > 0
                ? _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "")
                : null;

            if (idCierre > 0)
            {
                if (cierreContexto == null || cierreContexto.Id == 0)
                    return NotFound("No se encontró la caja seleccionada.");

                if (!CajaSigueAbierta(cierreContexto))
                    return BadRequest("La caja seleccionada ya no se encuentra abierta.");
            }

            EgresoCaja egreso;
            int idSucursal = cierreContexto != null && cierreContexto.Sucursal != null
                ? cierreContexto.Sucursal.idSucursal
                : user.IdSucursal;

            if (id > 0)
            {
                egreso = _oCierreN.getEgresoCajaById(id);
                if (egreso == null || egreso.Id == 0)
                    return NotFound("Egreso de caja no encontrado.");

                var validacion = EgresosCajaPolicy.EvaluarModificacion(ResolverVendedorEgresoPos(user, desdePos, cierreContexto), egreso, desdePos, _empresa, _oCierreN.validarCajaAbiertaVendedor);
                if (!validacion.PuedeModificar)
                    return BadRequest(validacion.MensajeBloqueo);

                if (cierreContexto != null && !FechaDentroDeCaja(egreso.Fecha, cierreContexto))
                    return BadRequest("El egreso seleccionado no corresponde al rango horario de la caja abierta.");

                idSucursal = egreso.Sucursal != null && egreso.Sucursal.idSucursal > 0 ? egreso.Sucursal.idSucursal : idSucursal;
            }
            else
            {
                egreso = new EgresoCaja
                {
                    Fecha = DateTime.Now,
                    Sucursal = _oSucursalN.findById(idSucursal),
                    CreadoPor = cierreContexto != null && cierreContexto.UsuarioInicio != null ? cierreContexto.UsuarioInicio.Id : user.Id,
                    CreadoPorUser = cierreContexto != null ? cierreContexto.UsuarioInicio : user
                };
            }

            CargarViewBagsFormularioEgreso(desdePos, idSucursal, cierreContexto);
            ViewBag.EsEdicion = id > 0;
            ViewBag.IdCierreActividad = idCierre;

            if (egreso.Sucursal == null || egreso.Sucursal.idSucursal == 0)
                egreso.Sucursal = _oSucursalN.findById(idSucursal);

            return PartialView("~/Views/Cajas/_AddOrEditEgresoCaja.cshtml", egreso);
        }

        [HttpPost]
        public IActionResult GuardarEgresoCaja(int id, DateTime fecha, int idTipoEgresoCaja, string descripcion, string monto, string detalle, int idSucursal, bool desdePos = false, int idCierre = 0, string conteoBilletes = "", bool confirmarCajaCerrada = false, DateTime? fechaConfirmada = null)
        {
            try
            {
                var resultado = GuardarEgresoCajaCore(id, fecha, idTipoEgresoCaja, descripcion, monto, detalle, idSucursal, desdePos, idCierre, conteoBilletes, confirmarCajaCerrada, fechaConfirmada);

                // Caja YA CERRADA o fecha dudosa: no se guardo nada, el cliente pide confirmar y reenvia.
                if (resultado.Confirmacion != null)
                    return Json(resultado.Confirmacion);

                if (!resultado.Ok)
                    return Json(new { ok = false, id = resultado.Id, mensaje = resultado.Mensaje });

                // URLs para el modal post-guardado (cerrar / ticket / PDF / mail), ver post-comprobante.js.
                return Json(new
                {
                    ok = true,
                    id = resultado.Id,
                    mensaje = resultado.Mensaje,
                    ticketUrl = Url.Action("ImprimirTicketEgreso", "Cajas", new { id = resultado.Id }),
                    ticketPayloadUrl = Url.Action("ImprimirTicketEgresoPayload", "Cajas", new { id = resultado.Id }),
                    pdfUrl = Url.Action("ImprimirPdfEgreso", "Cajas", new { id = resultado.Id }),
                    emailDatosUrl = Url.Action("ObtenerDatosEmailEgreso", "Cajas", new { id = resultado.Id }),
                    emailEnviarUrl = Url.Action("EnviarEgresoEmail", "Cajas")
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = "Error al guardar egreso de caja. " + ex.Message });
            }
        }

        // Tope de caracteres del detalle del contador de billetes que se guarda con la apertura (el detalle completo del
        // contador ronda los 600; el resto es margen).
        private const int MaxCaracteresConteoApertura = 2000;

        // Deja el detalle del contador listo para guardar e imprimir: sin caracteres de control (el texto termina en el
        // payload ESC/POS de la termica, donde un ESC colado seria un comando de impresora), con saltos de linea "\n" y
        // acotado en largo. Devuelve "" si no hay detalle. El detalle viene del navegador: se trata como input externo.
        private static string NormalizarConteoApertura(string conteoBilletes)
        {
            if (string.IsNullOrWhiteSpace(conteoBilletes)) return "";

            var sb = new System.Text.StringBuilder(Math.Min(conteoBilletes.Length, MaxCaracteresConteoApertura));
            foreach (char c in conteoBilletes.Replace("\r\n", "\n").Replace('\r', '\n'))
            {
                if (sb.Length >= MaxCaracteresConteoApertura) break;
                if (c == '\n' || !char.IsControl(c)) sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        // conteoBilletes (opcional): detalle del contador de billetes con el que se cargo el monto inicial. Se guarda aparte
        // (solo Postgres) y sale en el ticket de apertura. Sin el, o con SQL Server, la apertura funciona igual.
        [HttpPost]
        public IActionResult AbrirCaja(string cajaInicio, string fechaHora, string posInstanceId = null, string conteoBilletes = null)
        {
            try
            {
                var user = _usuarioActual;
                var operador = ResolverOperadorPOS(posInstanceId, user);

                float cajaInicio_ = ParseFloat(cajaInicio);
                if (cajaInicio_ <= 0)
                    return Json(new { ok = false, mensaje = "Importe inválido" });

                if (!DateTime.TryParseExact(
                        fechaHora,
                        "dd/MM/yyyy HH:mm",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None,
                        out DateTime fechaApertura))
                {
                    return Json(new { ok = false, mensaje = "Fecha inválida" });
                }

                var nuevoCierre = new Entidades.CierreCaja
                {
                    Sucursal = _oSucursalN.findById(user.IdSucursal),
                    UsuarioInicio = operador,
                    FechaHoraInicio = fechaApertura,
                    CajaInicio = cajaInicio_
                };

                Entidades.CierreCaja cierre = _oCierreN.findByIdOrLast(
                    nuevoCierre,
                    Entidades.CierreCaja.tipoBusqueda.FindLast,
                    ""
                );

                // Antes: "cierre.UsuarioCierre == null" -- nunca era true (Negocio.convertDatatableToList siempre arma
                // UsuarioCierre, con Id 0 si la caja sigue abierta), asi que este bloqueo no funcionaba y un POST
                // desactualizado podia abrir una segunda caja. Corregido junto con la reapertura (2026-10-06): con una
                // caja reabierta, un modal "Abrir caja" viejo del cajero no puede crear otra.
                if (cierre != null && CajaSigueAbierta(cierre))
                    return Json(new { ok = false, mensaje = "Ya existe una caja abierta" });

                _oCierreN.addOrEditCierreCaja(nuevoCierre);

                // Id de la caja recien abierta: Postgres lo deja en la entidad (RETURNING id); SQL Server no, asi que se busca
                // la ultima caja de este operador en la sucursal (la que se acaba de insertar).
                int idCierreNuevo = nuevoCierre.Id;
                if (idCierreNuevo <= 0)
                {
                    var cajaNueva = _oCierreN.findByIdOrLast(nuevoCierre, Entidades.CierreCaja.tipoBusqueda.FindLast, "");
                    idCierreNuevo = cajaNueva != null ? cajaNueva.Id : 0;
                }

                // Sin id no hay forma de pedir el ticket: la caja ya esta abierta, se responde ok sin comprobante.
                if (idCierreNuevo <= 0)
                    return Json(new { ok = true });

                // Detalle del contador de billetes: la caja ya esta abierta, asi que si esto falla (p. ej. la migracion
                // 20261017 todavia no corrio) se registra y se sigue: solo se pierde el detalle en el ticket.
                string conteo = NormalizarConteoApertura(conteoBilletes);
                if (conteo.Length > 0 && _oCierreN.SoportaConteoApertura)
                {
                    try
                    {
                        _oCierreN.GuardarConteoApertura(idCierreNuevo, conteo);
                    }
                    catch (Exception exConteo)
                    {
                        System.Diagnostics.Trace.TraceError("No se pudo guardar el detalle del contador de la apertura (caja " + idCierreNuevo + "): " + exConteo.Message);
                    }
                }

                // URLs del modal post-apertura (post-comprobante.js): solo ticket termico, sin PDF ni mail.
                return Json(new
                {
                    ok = true,
                    id = idCierreNuevo,
                    // Resumen que muestra el modal "Caja abierta" (post-comprobante.js, opcion resumen).
                    operador = operador?.Nombre ?? "",
                    sucursal = nuevoCierre.Sucursal?.SucursalNombre ?? "",
                    fecha = fechaApertura.ToString("dd/MM/yyyy HH:mm"),
                    cajaInicial = cajaInicio_,
                    ticketUrl = Url.Action("ImprimirTicketApertura", "Cajas", new { idCierre = idCierreNuevo }),
                    ticketPayloadUrl = Url.Action("ImprimirTicketAperturaPayload", "Cajas", new { idCierre = idCierreNuevo })
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = ex.Message });
            }
        }

        // ---- Pantalla administrativa "Egresos de Caja" (EgresosCaja/TiposEgresoCaja) ----
        // Gate de permisos real (Entidades.Permisos.EgresoCaja.*) agregado en la tercera ronda de
        // pedidos (2026-09-10, ver docs/DECISIONS.md) -- antes estas acciones no chequeaban nada.

        // ===== Operador de produccion para ver Egresos de Caja (docs/DECISIONS.md, 2026-11-03) =====
        // Mismo patron que Compras/Ventas/Finanzas (AutorizarModulo*), duplicado por controller a proposito: no hay
        // base controller comun en WebCore. El operador vive en Session como "OperadorModulo_EgresosCaja" y caduca
        // apenas se renderiza otra vista (PermisosHelper.LimpiarOperadorModuloSiSalioDeLaPantalla, desde los layouts):
        // Cajas tiene muchas vistas, por eso la regla es por pantalla y no por controller.
        private Entidades.Usuario ObtenerOperadorEgresosCaja()
        {
            return WebCore.Helpers.PermisosHelper.ObtenerOperadorModulo(HttpContext.Session, WebCore.Helpers.PermisosHelper.ModuloOperadorEgresosCaja);
        }

        [HttpGet]
        public IActionResult AutorizarModuloEgresosCaja(string returnUrl)
        {
            var dt = _oUsuarioN.obtenerUsuarios(true);
            var usuarios = new List<object>();
            if (dt != null && dt.Columns.Contains("id") && dt.Columns.Contains("nombre"))
            {
                usuarios = dt.AsEnumerable()
                    .Select(row => new { id = ValorInt(row, "id"), nombre = ValorString(row, "nombre") })
                    .Where(u => u.id > 0 && !string.IsNullOrWhiteSpace(u.nombre))
                    .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                    .Cast<object>()
                    .ToList();
            }

            // Solo rutas locales: el destino viene de la URL y no puede mandar a otro sitio.
            ViewBag.UsuariosActivosEmpresa = usuarios;
            ViewBag.ReturnUrlModuloEgresosCaja = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action("EgresosCaja", "Cajas");
            ViewBag.Title = "Autorizar operador";
            ViewBag.Seccion = "Egresos de Caja";
            return View("~/Views/Cajas/AutorizarModuloEgresosCaja.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperadorModuloEgresosCaja(int idUsuario, string clave)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            // Mensaje unico para usuario inexistente o clave mala: no dar pistas.
            const string mensajeGenerico = "Usuario o contraseña incorrectos.";
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave))
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            var validado = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (validado == null || !validado.Activo)
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);

            // La clave era correcta, pero este operador tiene que poder ver egresos de caja: si no, no se registra y
            // el modal se lo dice (no es un intento fallido de clave).
            if (!_oUsuarioN.tienePermiso(validado, Entidades.Permisos.EgresoCaja.VerEgresosCaja, DateTime.Today, -1))
                return Json(new { ok = false, msg = "Ese usuario no tiene permiso para ver egresos de caja." });

            WebCore.Helpers.PermisosHelper.RegistrarOperadorModulo(HttpContext.Session, WebCore.Helpers.PermisosHelper.ModuloOperadorEgresosCaja, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
        }

        [HttpGet]
        public IActionResult EgresosCaja(int? idSucursal, int idUsuario = -1, int idTipoEgresoCaja = 0, string descripcion = "", DateTime? fechaDesde = null, DateTime? fechaHasta = null, string filtroGasto = "todos", bool ajax = false, string filtroAtencion = "todos", bool todasLasFechas = false, bool recientes = false)
        {
            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = WebCore.Helpers.EgresosCajaListado.CompletarHasta(fechaHasta ?? DateTime.Today.AddDays(1).AddSeconds(-1));
            filtroAtencion = WebCore.Helpers.EgresosCajaListado.NormalizarFiltroAtencion(filtroAtencion);

            int sucursalSeleccionada = idSucursal ?? 0;

            // Cuenta de produccion (usuario compartido): exige un operador autenticado con contraseña antes de mostrar
            // los egresos, y el permiso (con su ventana de dias) se evalua contra ese operador. El operador es solo de
            // consulta: la pantalla no le ofrece cargar ni modificar nada (pedido del usuario, 2026-11-03).
            // Un pedido AJAX no puede mostrar la pantalla de autorizacion: se corta con 403.
            Entidades.Usuario usuarioConsulta = _usuarioActual;
            bool soloLectura = false;
            if (_usuarioActual.EsUsuarioProduccion)
            {
                var operadorEgresos = ObtenerOperadorEgresosCaja();
                if (operadorEgresos == null)
                {
                    if (ajax)
                        return StatusCode(403, "Tu autorización venció. Recargá la página e ingresá de nuevo con tu usuario.");

                    return RedirectToAction("AutorizarModuloEgresosCaja", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
                }

                usuarioConsulta = operadorEgresos;
                soloLectura = true;
            }

            // Chip "Sin atender: N en total": muestra todos los pendientes que la persona puede ver, de cualquier fecha, con los
            // demas filtros (menos la sucursal) en blanco para que no escondan ninguno.
            if (todasLasFechas)
            {
                filtroAtencion = WebCore.Helpers.EgresosCajaListado.AtencionSinAtender;
                idUsuario = -1;
                idTipoEgresoCaja = 0;
                descripcion = "";
                filtroGasto = "todos";
                var pendientes = _oCierreN.obtenerResumenSinAtender(sucursalSeleccionada,
                    WebCore.Helpers.EgresosCajaListado.PrimeraFechaVisible(usuarioConsulta, DateTime.Today));
                if (pendientes.FechaMinima.HasValue && pendientes.FechaMaxima.HasValue)
                {
                    desde = pendientes.FechaMinima.Value.Date;
                    hasta = pendientes.FechaMaxima.Value.Date.AddDays(1).AddSeconds(-1);
                }
            }

            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/CajasController.cs:104-112.
            // "Últimos cargados" no usa las fechas: alcanza con poder ver los de hoy, y abajo se dejan los que el permiso alcanza más los
            // que cargó la propia persona (Services/UltimosCargados.cs).
            var repoRecientes = WebCore.Infrastructure.NegocioFactory.CrearRegistrosRecientes(_empresa);
            recientes = recientes && repoRecientes != null && !todasLasFechas;
            ViewBag.TieneRecientes = repoRecientes != null;
            bool PuedeVerFecha(DateTime fecha) => _oUsuarioN.tienePermiso(usuarioConsulta, Entidades.Permisos.EgresoCaja.VerEgresosCaja, fecha, -1);
            if (!PuedeVerFecha(recientes ? DateTime.Today : desde))
            {
                if (ajax)
                    return StatusCode(403, "No tiene permisos para ver egresos de caja.");

                CargarViewBagsEgresos(sucursalSeleccionada, idUsuario, idTipoEgresoCaja, descripcion, desde, hasta, filtroGasto, false);
                ViewBag.FiltroAtencion = filtroAtencion;
                ViewBag.SinPermiso = true;
                ViewBag.MensajePermiso = "No tiene permisos para ver egresos de caja.";
                ViewBag.Title = "Egresos de Caja";
                return View("~/Views/Cajas/EgresosCaja.cshtml", new DataTable());
            }

            CargarViewBagsEgresos(sucursalSeleccionada, idUsuario, idTipoEgresoCaja, descripcion, desde, hasta, filtroGasto, false);
            ViewBag.SoloLectura = soloLectura;
            ViewBag.OperadorEgresosNombre = soloLectura ? usuarioConsulta.Nombre : "";

            // Pago Electronico genera una fila por cada venta no efectiva (~50 por dia, mas de 80.000 en total):
            // solo se consulta con un rango acotado. Si lo pasa no se consulta ni se recorta en silencio (un listado
            // cortado daria un control equivocado): se avisa para que el usuario achique las fechas.
            bool filtraPagoElectronico = idTipoEgresoCaja == Entidades.EgresoCaja.idPagoTarjeta;
            int diasDelRango = (hasta.Date - desde.Date).Days + 1;
            DataTable dt;
            if (recientes)
            {
                var ultimos = WebCore.Services.UltimosCargados.Leer(repoRecientes!, Contratos.TipoRegistroReciente.Egreso, sucursalSeleccionada, usuarioConsulta.Id, PuedeVerFecha);
                ViewBag.UltimosCargados = ultimos;
                if (filtraPagoElectronico)
                    ViewBag.AvisoRangoEgresos = "Últimos cargados no incluye los Pago Electronico (los genera cada venta). Para verlos, pasá a Por fecha.";
                dt = ultimos.Ordenar(ExcluirTiposReservadosEgresosCaja(repoRecientes!.obtenerEgresos(ultimos.Ids, idUsuario, idTipoEgresoCaja, "")), "id");
            }
            else if (RangoFechas.Invertido(desde, hasta))
            {
                ViewBag.AvisoRangoEgresos = RangoFechas.Mensaje;
                dt = new DataTable();
            }
            else if (filtraPagoElectronico && diasDelRango > MaxDiasPagosElectronicos)
            {
                ViewBag.AvisoRangoEgresos = "Para ver Pago Electronico el rango no puede superar " + MaxDiasPagosElectronicos +
                    " dias (elegiste " + diasDelRango + "). Achicá las fechas y buscá de nuevo.";
                dt = new DataTable();
            }
            else
            {
                dt = _oCierreN.obtenerEgresosCaja(sucursalSeleccionada, idUsuario, idTipoEgresoCaja, "", desde, hasta);
                dt = ExcluirTiposReservadosEgresosCaja(dt, filtraPagoElectronico);
            }
            dt = WebCore.Helpers.EgresosCajaListado.FiltrarPorTexto(dt, descripcion, idTipoEgresoCaja <= 0);
            dt = PrepararAtencionEgresos(dt, filtroAtencion, usuarioConsulta, sucursalSeleccionada);

            // Operador de produccion = solo lectura: ninguna fila ofrece Modificar (no se calcula que es modificable).
            // Marcar atendido si puede: no cambia el egreso y queda registrado a su nombre.
            if (soloLectura)
            {
                ViewBag.IdsEgresosModificables = new HashSet<int>();
                ViewBag.PagosModificables = new Dictionary<int, int>();
                ViewBag.ComprasModificables = new Dictionary<int, int>();
            }
            else
            {
                CargarPermisosEdicionEgresos(dt, false);
            }

            if (ajax)
                return PartialView("~/Views/Cajas/_EgresosCajaTabla.cshtml", dt);

            if (PuedeEliminarEgresos())
            {
                ViewBag.EliminarEgresoVm = WebCore.Helpers.EliminacionRegistroWeb.CrearVm(
                    Entidades.AuditoriaEliminacion.ModuloEgreso, 0, "el egreso de caja",
                    Url.Action("PrevisualizarEliminacionEgreso", "Cajas"), Url.Action("EliminarEgreso", "Cajas"), Url.Action("EgresosCaja", "Cajas"),
                    _usuarioActual, _oUsuarioN);
            }

            ViewBag.Title = "Egresos de Caja";
            return View("~/Views/Cajas/EgresosCaja.cshtml", dt);
        }

        [HttpGet]
        public IActionResult TiposEgresoCaja(string buscar = "")
        {
            var user = _usuarioActual;

            // Permisos reales (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/CajasController.cs:367-378.
            if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.VerTiposEgresos, DateTime.Today, -1))
                return StatusCode(403, "No tiene permisos para ver tipos de egreso.");

            ViewBag.BuscarTipoEgreso = buscar ?? "";
            ViewBag.TiposConAtencion = new HashSet<int>(_oCierreN.obtenerTiposEgresoConAtencion());
            ViewBag.PuedeEditarTipos = _oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditTipoEgreso, DateTime.Today, user.Id);
            ViewBag.UsuarioAdmin = user.Admin;

            DataTable dt = _oCierreN.obtenerTiposEgresoCaja(buscar ?? "", 0);
            return PartialView("~/Views/Cajas/_TiposEgresoCajaModal.cshtml", dt);
        }

        [HttpGet]
        public IActionResult AddOrEditTipoEgresoCaja(int id = 0)
        {
            var userTipo = _usuarioActual;

            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/CajasController.cs:384-387.
            if (!_oUsuarioN.tienePermiso(userTipo, Entidades.Permisos.EgresoCaja.AddOrEditTipoEgreso, DateTime.Today, userTipo.Id))
                return StatusCode(403, "No tiene permisos para administrar tipos de egreso.");

            var model = new TipoEgresoCajaEditVm();
            if (id > 0)
            {
                DataTable dt = _oCierreN.obtenerTiposEgresoCaja("", id);
                if (dt == null || dt.Rows.Count == 0)
                    return NotFound("No se encontró el tipo de egreso seleccionado.");

                DataRow row = dt.Rows[0];
                bool reservado = row.Table.Columns.Contains("Reservado") && row["Reservado"] != DBNull.Value && Convert.ToBoolean(row["Reservado"]);
                if (reservado)
                    return BadRequest("El tipo de egreso seleccionado es reservado por el sistema y no puede modificarse.");

                model.Id = id;
                model.TipoEgresoCaja = Convert.ToString(row["tipoEgresoCaja"]) ?? "";
                model.EsGasto = row.Table.Columns.Contains("Es_Gasto") && row["Es_Gasto"] != DBNull.Value && Convert.ToBoolean(row["Es_Gasto"]);
                model.Reservado = reservado;
                model.RequiereAtencion = _oCierreN.obtenerTiposEgresoConAtencion().Contains(id);
            }

            return PartialView("~/Views/Cajas/_AddOrEditTipoEgresoCaja.cshtml", model);
        }

        [HttpGet]
        public IActionResult TiposEgresoCajaOpciones()
        {
            DataTable dt = _oCierreN.obtenerTiposEgresoCaja("", 0);
            var items = dt.AsEnumerable()
                .Where(r => Convert.ToInt32(r["id"]) > 0)
                .Select(r => new
                {
                    id = Convert.ToInt32(r["id"]),
                    nombre = Convert.ToString(r["tipoEgresoCaja"])
                })
                .ToList();

            return Json(new { ok = true, items = items });
        }

        [HttpGet]
        public IActionResult CalcularComisionesElectronicas(DateTime? fechaDesde = null, DateTime? fechaHasta = null, int idSucursal = 0, bool desdePos = false, int idCierre = 0)
        {
            var user = _usuarioActual;

            CierreCaja? cierreContexto = idCierre > 0
                ? _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "")
                : null;

            if (idCierre > 0)
            {
                if (cierreContexto == null || cierreContexto.Id == 0)
                    return NotFound("No se encontró la caja seleccionada.");

                if (!CajaSigueAbierta(cierreContexto))
                    return BadRequest("La caja seleccionada ya no se encuentra abierta.");
            }

            DateTime desde = (fechaDesde ?? DateTime.Today).Date;
            DateTime hasta = (fechaHasta ?? DateTime.Today).Date;
            if (desde > hasta)
                return BadRequest("La fecha desde no puede ser mayor que la fecha hasta.");

            // Cuenta de produccion en POS: la caja y la sucursal son las del operador (ver ResolverVendedorEgresoPos).
            var vendedor = ResolverVendedorEgresoPos(user, desdePos, cierreContexto);
            bool cajaDeOperador = !ReferenceEquals(vendedor, user) && cierreContexto != null && cierreContexto.Sucursal != null;

            bool sucursalFija = desdePos || (cierreContexto != null && cierreContexto.Sucursal != null);
            int sucursalSeleccionada = desdePos && !cajaDeOperador
                ? user.IdSucursal
                : (cierreContexto != null && cierreContexto.Sucursal != null
                    ? cierreContexto.Sucursal.idSucursal
                    : idSucursal);

            var sucursal = sucursalSeleccionada > 0 ? _oSucursalN.findById(sucursalSeleccionada) : null;
            if (sucursalSeleccionada > 0 && sucursal == null)
                return BadRequest("Sucursal inválida.");

            if (desdePos && !_oCierreN.validarCajaAbiertaVendedor(DateTime.Now, sucursal, vendedor))
                return BadRequest("Debe tener una caja abierta en la sucursal activa para registrar egresos desde POS.");

            var model = CrearModelComisionesElectronicas(desde, hasta, DateTime.Now, sucursalSeleccionada, desdePos, idCierre);
            ViewBag.TiposEgresoCaja = _oCierreN.obtenerTiposEgresoCaja("", 0);
            ViewBag.Sucursales = _oSucursalN.findAll();
            ViewBag.MostrarSelectorSucursal = !sucursalFija;
            return PartialView("~/Views/Cajas/_CalcularComisionesElectronicas.cshtml", model);
        }

        [HttpGet]
        public IActionResult ObtenerResumenComisionesElectronicas(DateTime fechaDesde, DateTime fechaHasta, int idSucursal)
        {
            try
            {
                if (fechaDesde.Date > fechaHasta.Date)
                    return Json(new { ok = false, mensaje = "La fecha desde no puede ser mayor que la fecha hasta." });

                int? sucursalConsulta = idSucursal > 0 ? (int?)idSucursal : null;
                if (sucursalConsulta.HasValue && _oSucursalN.findById(sucursalConsulta.Value) == null)
                    return Json(new { ok = false, mensaje = "Sucursal inválida." });

                var formas = ObtenerFormasPagoElectronicas(fechaDesde.Date, fechaHasta.Date, sucursalConsulta, null);
                return Json(new
                {
                    ok = true,
                    items = formas.Select(f => new
                    {
                        codigo = f.Codigo,
                        nombre = f.Nombre,
                        totalCobrado = f.TotalCobrado
                    }).ToList(),
                    total = formas.Sum(f => f.TotalCobrado)
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = "No se pudieron calcular las comisiones. " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GuardarTipoEgresoCaja(TipoEgresoCajaEditVm model)
        {
            try
            {
                var user = _usuarioActual;

                // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
                // Web/Controllers/CajasController.cs:535-538.
                if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditTipoEgreso, DateTime.Today, user.Id))
                    return Json(new { ok = false, mensaje = "No tiene permisos para administrar tipos de egreso." });

                string nombre = model != null ? (model.TipoEgresoCaja ?? "").Trim() : "";
                if (string.IsNullOrWhiteSpace(nombre))
                    return Json(new { ok = false, mensaje = "El campo Tipo no puede ser vacío." });

                int id = model != null ? model.Id : 0;
                if (id > 0)
                {
                    DataTable dt = _oCierreN.obtenerTiposEgresoCaja("", id);
                    if (dt == null || dt.Rows.Count == 0)
                        return Json(new { ok = false, mensaje = "No se encontró el tipo de egreso seleccionado." });

                    bool reservado = dt.Rows[0].Table.Columns.Contains("Reservado") &&
                                     dt.Rows[0]["Reservado"] != DBNull.Value &&
                                     Convert.ToBoolean(dt.Rows[0]["Reservado"]);
                    if (reservado)
                        return Json(new { ok = false, mensaje = "El tipo de egreso seleccionado es reservado por el sistema y no puede modificarse." });
                }

                int idTipo = _oCierreN.addOrEditTipoEgreso(id > 0 ? id : -1, nombre, model != null && model.EsGasto);
                _oCierreN.establecerAtencionTipoEgreso(idTipo, model != null && model.RequiereAtencion, user.Id);
                return Json(new { ok = true, mensaje = "El Tipo Egreso se registró correctamente." });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EliminarTipoEgresoCaja(int id)
        {
            try
            {
                var user = _usuarioActual;

                // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
                // Web/Controllers/CajasController.cs:575-581 (el gate de permiso va ANTES del
                // chequeo de Admin, mismo orden que clasico).
                if (!_oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditTipoEgreso, DateTime.Today, user.Id))
                    return Json(new { ok = false, mensaje = "No tiene permisos para administrar tipos de egreso." });

                if (!user.Admin)
                    return Json(new { ok = false, mensaje = "Debe tener permiso de Administrador para eliminar un Tipo Egreso." });

                DataTable dt = _oCierreN.obtenerTiposEgresoCaja("", id);
                if (dt == null || dt.Rows.Count == 0)
                    return Json(new { ok = false, mensaje = "No se encontró el tipo de egreso seleccionado." });

                bool reservado = dt.Rows[0].Table.Columns.Contains("Reservado") &&
                                 dt.Rows[0]["Reservado"] != DBNull.Value &&
                                 Convert.ToBoolean(dt.Rows[0]["Reservado"]);
                if (reservado)
                    return Json(new { ok = false, mensaje = "El Tipo Egreso seleccionado es reservado por el sistema y no puede eliminarse." });

                _oCierreN.eliminarTipoEgreso(id);
                return Json(new { ok = true, mensaje = "El Tipo Egreso se eliminó correctamente." });
            }
            catch (Exception ex)
            {
                string msg = ex.Message != null && ex.Message.IndexOf("FK", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "No se puede eliminar porque existen egresos de caja con el Tipo Egreso seleccionado."
                    : ex.Message;
                return Json(new { ok = false, mensaje = msg });
            }
        }

        [HttpPost]
        public IActionResult GuardarComisionesElectronicas(DateTime fechaDesde, DateTime fechaHasta, DateTime fechaEgreso, int idTipoEgresoCaja, int idSucursal, string porcentajeDebito, string porcentajeCredito, string porcentajeQr, string porcentajeTransferencia, bool desdePos = false, int idCierre = 0)
        {
            try
            {
                var user = _usuarioActual;

                DateTime desde = fechaDesde.Date;
                DateTime hasta = fechaHasta.Date;
                if (desde > hasta)
                    return Json(new { ok = false, mensaje = "La fecha desde no puede ser mayor que la fecha hasta." });

                var porcentajes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
                {
                    { "Debito", ParseDecimalFlexible(porcentajeDebito) },
                    { "Credito", ParseDecimalFlexible(porcentajeCredito) },
                    { "Qr", ParseDecimalFlexible(porcentajeQr) },
                    { "Transferencia", ParseDecimalFlexible(porcentajeTransferencia) }
                };

                int? sucursalFiltro = idSucursal > 0 ? (int?)idSucursal : null;
                if (sucursalFiltro.HasValue && _oSucursalN.findById(sucursalFiltro.Value) == null)
                    return Json(new { ok = false, mensaje = "Sucursal inválida." });

                var formas = ObtenerFormasPagoElectronicas(desde, hasta, sucursalFiltro, porcentajes);
                decimal totalComisiones = formas.Sum(f => f.ImporteComision);
                if (totalComisiones <= 0)
                    return Json(new { ok = false, mensaje = "Debe existir al menos una comisión mayor a cero para guardar el egreso." });

                string sucursalDescripcion = ObtenerDescripcionSucursal(idSucursal);
                string descripcion = string.Format(
                    "Periodo {0} - {1} | Sucursal: {2}",
                    desde.ToString("dd/MM/yyyy"),
                    hasta.ToString("dd/MM/yyyy"),
                    sucursalDescripcion);

                StringBuilder detalleBuilder = new StringBuilder();
                detalleBuilder.AppendFormat(
                    "Cálculo automático de comisiones por pagos electrónicos entre {0} y {1} | Sucursal: {2}.",
                    desde.ToString("dd/MM/yyyy"),
                    hasta.ToString("dd/MM/yyyy"),
                    sucursalDescripcion);

                foreach (var forma in formas)
                {
                    detalleBuilder.AppendLine();
                    detalleBuilder.AppendFormat(
                        "{0}: total cobrado ${1} - comisión {2}% = ${3}",
                        forma.Nombre,
                        FormatearImporte(forma.TotalCobrado),
                        FormatearPorcentaje(forma.Porcentaje),
                        FormatearImporte(forma.ImporteComision));
                }

                int idSucursalGuardar = idSucursal > 0 ? idSucursal : user.IdSucursal;
                var resultado = GuardarEgresoCajaCore(
                    0,
                    fechaEgreso,
                    idTipoEgresoCaja,
                    descripcion,
                    totalComisiones.ToString(CultureInfo.InvariantCulture),
                    detalleBuilder.ToString(),
                    idSucursalGuardar,
                    desdePos,
                    idCierre,
                    // Esta pantalla no tiene el paso de confirmacion: si la fecha elegida cae en una caja ya cerrada
                    // el egreso se guarda igual (como siempre) pero queda el aviso en el cierre (auditoria).
                    confirmarCajaCerrada: true,
                    // Idem: no pregunta por la fecha.
                    fechaConfirmada: fechaEgreso);

                return Json(new { ok = resultado.Ok, id = resultado.Id, mensaje = resultado.Mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, mensaje = "Error al guardar comisiones electrónicas. " + ex.Message });
            }
        }

        private float ParseFloat(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return 0;

            value = value.Replace(",", ".");

            float result;
            if (float.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out result))
                return result;

            return 0;
        }

        private void CargarViewBagsFormularioEgreso(bool desdePos, int idSucursal, CierreCaja? cierreContexto = null)
        {
            var user = _usuarioActual;

            ViewBag.DesdePOS = desdePos;
            ViewBag.UsuarioActual = cierreContexto != null && cierreContexto.UsuarioInicio != null
                ? cierreContexto.UsuarioInicio
                : user;
            ViewBag.UsuarioOperando = user;
            ViewBag.UsuarioAdmin = user.Admin;
            ViewBag.Sucursales = _oSucursalN.findAll();
            ViewBag.TiposEgresoCaja = _oCierreN.obtenerTiposEgresoCaja("", 0);
            ViewBag.IdSucursal = idSucursal;
            ViewBag.IdCierreActividad = cierreContexto != null ? cierreContexto.Id : 0;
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

        private int? ResolverSucursalSeleccionada(List<Entidades.Sucursal> sucursales, int? idSucursal)
        {
            if (idSucursal.HasValue)
                return idSucursal.Value > 0 ? idSucursal : (int?)null;

            if (sucursales != null && sucursales.Count == 1)
                return sucursales[0].IdSucursal;

            return null;
        }

        private DataTable ObtenerCajasAbiertas(int? idSucursal, string buscar)
        {
            CierreCaja filtro = new CierreCaja();

            if (idSucursal.HasValue)
            {
                var sucursalActual = _oSucursalN.findById(idSucursal.Value);
                if (sucursalActual == null)
                    return new DataTable();

                filtro.Sucursal = sucursalActual;
            }

            return _oCierreN.findCierreCaja(filtro, CierreCaja.tipoBusqueda.FindOpen, buscar, null);
        }

        private DataTable ObtenerHistorialCierresCaja(int? idSucursal, string buscar, DateTime fechaDesde, List<Entidades.Sucursal> sucursales)
        {
            if (idSucursal.HasValue)
            {
                var sucursal = _oSucursalN.findById(idSucursal.Value);
                return sucursal == null ? new DataTable() : ObtenerHistorialCierresCajaSucursal(sucursal, buscar, fechaDesde);
            }

            var listaSucursales = sucursales ?? new List<Entidades.Sucursal>();
            DataTable? acumulado = null;

            foreach (var sucursal in listaSucursales)
            {
                if (sucursal == null || sucursal.IdSucursal <= 0)
                    continue;

                var dtSucursal = ObtenerHistorialCierresCajaSucursal(sucursal, buscar, fechaDesde);
                if (dtSucursal == null)
                    continue;

                if (acumulado == null)
                    acumulado = dtSucursal.Clone();

                foreach (DataRow row in dtSucursal.Rows)
                    acumulado.ImportRow(row);
            }

            if (acumulado == null)
                return new DataTable();

            var vista = acumulado.DefaultView;
            vista.Sort = "id DESC";
            return vista.ToTable();
        }

        private DataTable ObtenerHistorialCierresCajaSucursal(Entidades.Sucursal sucursal, string buscar, DateTime fechaDesde)
        {
            if (sucursal == null)
                return new DataTable();

            var filtro = new CierreCaja
            {
                Sucursal = sucursal
            };

            return _oCierreN.findCierreCaja(filtro, CierreCaja.tipoBusqueda.FindAll, buscar ?? "", fechaDesde);
        }

        private CierreCaja? ObtenerCajaAbiertaUsuario(Entidades.Usuario user)
        {
            if (user == null || user.IdSucursal == 0)
                return null;

            if (user.Sucursal == null)
                user.Sucursal = _oSucursalN.findById(user.IdSucursal);

            var cierre = new CierreCaja
            {
                Sucursal = user.Sucursal,
                UsuarioInicio = user
            };

            cierre = _oCierreN.findByIdOrLast(cierre, CierreCaja.tipoBusqueda.FindLast, "");

            bool abierta = cierre != null && cierre.UsuarioCierre != null && cierre.UsuarioCierre.Id == 0;
            return abierta ? cierre : null;
        }

        private DataTable FiltrarActividadesCaja(DataTable dt, string filtroActividad)
        {
            if (dt == null)
                return dt;

            string filtro = string.IsNullOrWhiteSpace(filtroActividad) ? "todos" : filtroActividad;
            if (string.Equals(filtro, "todos", StringComparison.OrdinalIgnoreCase))
                return dt;

            DataTable filtrado = dt.Clone();
            foreach (DataRow row in dt.Rows)
            {
                bool incluir = false;

                if (string.Equals(filtro, "gastos", StringComparison.OrdinalIgnoreCase))
                    incluir = EsGastoCaja(row) || (EsPagoCobro(row) && TieneMovimientoCaja(row));
                else if (string.Equals(filtro, "pagoElectronico", StringComparison.OrdinalIgnoreCase))
                    incluir = EsPagoElectronico(row);
                else if (string.Equals(filtro, "ctaCte", StringComparison.OrdinalIgnoreCase))
                    incluir = EsCtaCte(row) || EsPagoCobro(row);

                if (incluir)
                    filtrado.ImportRow(row);
            }

            return filtrado;
        }

        private bool EsPagoElectronico(DataRow row)
        {
            string tipo = ValorString(row, "TipoEgresoCaja");
            return string.Equals(tipo, "Pago Electronico", StringComparison.OrdinalIgnoreCase);
        }

        private bool EsCtaCte(DataRow row)
        {
            string tipo = ValorString(row, "TipoEgresoCaja");
            return string.Equals(tipo, "Cta Cte", StringComparison.OrdinalIgnoreCase);
        }

        private bool EsPagoCobro(DataRow row)
        {
            string tipo = ValorString(row, "TipoEgresoCaja");
            if (string.IsNullOrWhiteSpace(tipo))
                return false;

            string tipoNormalizado = tipo.Replace(" ", "");
            return tipoNormalizado.IndexOf("Pago", StringComparison.OrdinalIgnoreCase) >= 0 &&
                   tipoNormalizado.IndexOf("Cobro", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool EsGastoCaja(DataRow row)
        {
            if (row == null || row.Table == null)
                return false;

            if (EsPagoCobro(row))
                return false;

            return !EsPagoElectronico(row) && !EsCtaCte(row);
        }

        private bool TieneMovimientoCaja(DataRow row)
        {
            return row != null
                && row.Table.Columns.Contains("Monto")
                && WebCore.Helpers.NumeroDesdeBase.TryADecimal(row["Monto"], out decimal monto)
                && monto != 0;
        }

        private decimal CalcularTotalGastosCaja(DataTable dt)
        {
            if (dt == null || !dt.Columns.Contains("Monto"))
                return 0;

            decimal total = 0;
            foreach (DataRow row in dt.Rows)
            {
                if (!EsGastoCaja(row) && !(EsPagoCobro(row) && TieneMovimientoCaja(row)))
                    continue;

                if (WebCore.Helpers.NumeroDesdeBase.TryADecimal(row["Monto"], out decimal monto))
                {
                    total += monto;
                }
            }

            return total;
        }

        // Permiso real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md) -- port
        // literal de Web/Controllers/CajasController.cs:1284-1295. Antes: solo chequeaba
        // "cantidadSucursales > 1" -- CUALQUIER usuario logueado podia cambiar la sucursal de
        // cualquier caja, sin ningun chequeo de permiso.
        private bool PuedeCambiarSucursalCaja(List<Entidades.Sucursal> sucursales = null)
        {
            var user = _usuarioActual;
            if (user == null) return false;

            bool tienePermiso = user.Admin || ObtenerUsuarioAutorizadoCierre() != null;
            int cantidadSucursales = sucursales != null ? sucursales.Count : _oSucursalN.findAll().Count;
            return tienePermiso && cantidadSucursales > 1;
        }

        private void CargarPermisosEdicionEgresos(DataTable dt, bool desdePos, CierreCaja? cierreContexto = null)
        {
            var user = _usuarioActual;
            var idsModificables = new HashSet<int>();
            var pagosModificables = new Dictionary<int, int>();
            var comprasModificables = new Dictionary<int, int>();

            if (dt == null || !dt.Columns.Contains("id"))
            {
                ViewBag.IdsEgresosModificables = idsModificables;
                ViewBag.PagosModificables = pagosModificables;
                ViewBag.ComprasModificables = comprasModificables;
                return;
            }

            var ids = new List<int>();
            foreach (DataRow row in dt.Rows)
            {
                int id = ValorInt(row, "id");
                if (id > 0)
                    ids.Add(id);
            }

            var egresosPorId = _oCierreN.getEgresosCajaByIds(ids)
                .Where(x => x != null && x.Id > 0)
                .GroupBy(x => x.Id)
                .ToDictionary(g => g.Key, g => g.First());

            // Cuenta de produccion en POS: la sucursal activa y la caja son las del operador (ver ResolverVendedorEgresoPos).
            var vendedorPos = ResolverVendedorEgresoPos(user, desdePos, cierreContexto);
            int idSucursalPos = vendedorPos != null ? vendedorPos.IdSucursal : 0;

            bool puedeEditarEnPos = desdePos && PuedeEditarEnPos(cierreContexto ?? ObtenerCajaAbiertaUsuario(user), idSucursalPos);

            foreach (DataRow row in dt.Rows)
            {
                int id = ValorInt(row, "id");
                if (id <= 0)
                    continue;

                Entidades.EgresoCaja egreso;
                if (!egresosPorId.TryGetValue(id, out egreso))
                    continue;

                bool esPagoCobro = egreso != null &&
                                   egreso.Id > 0 &&
                                   string.Equals(egreso.Tabla, Entidades.EgresoCaja.tablas.Pagos.ToString(), StringComparison.OrdinalIgnoreCase) &&
                                   egreso.IdTabla.HasValue &&
                                   egreso.IdTabla.Value > 0;

                if (esPagoCobro)
                    pagosModificables[id] = egreso.IdTabla.Value;

                if (desdePos)
                {
                    if (!puedeEditarEnPos)
                        continue;

                    if (EgresosCajaPolicy.EsCompra(egreso))
                    {
                        int idCompraRelacionado = IdCompraModificablePos(egreso, cierreContexto, idSucursalPos);
                        if (idCompraRelacionado > 0)
                            comprasModificables[id] = idCompraRelacionado;

                        continue;
                    }

                    if (EgresosCajaPolicy.EsPagoElectronico(egreso) ||
                        EgresosCajaPolicy.EsCuentaCorriente(egreso))
                    {
                        continue;
                    }

                    // Solo los egresos que cargo el propio vendedor (el operador, con la cuenta de produccion): mismo
                    // criterio que EgresosCajaPolicy, para que el boton y el servidor digan lo mismo.
                    if ((cierreContexto == null || FechaDentroDeCaja(egreso.Fecha, cierreContexto)) &&
                        egreso.Sucursal != null &&
                        egreso.Sucursal.idSucursal == idSucursalPos &&
                        vendedorPos != null &&
                        egreso.CreadoPor == vendedorPos.Id)
                    {
                        idsModificables.Add(id);
                    }

                    continue;
                }

                var validacion = EgresosCajaPolicy.EvaluarModificacion(user, egreso, false, _empresa, _oCierreN.validarCajaAbiertaVendedor);
                if (validacion.PuedeModificar && (cierreContexto == null || FechaDentroDeCaja(egreso.Fecha, cierreContexto)))
                    idsModificables.Add(id);
            }

            ViewBag.IdsEgresosModificables = idsModificables;
            ViewBag.PagosModificables = pagosModificables;
            ViewBag.ComprasModificables = comprasModificables;
        }

        // La caja es la abierta del operador y de su sucursal activa: solo entonces se editan sus movimientos desde el POS.
        private bool PuedeEditarEnPos(CierreCaja? cierrePos, int idSucursalPos)
        {
            return cierrePos != null &&
                   cierrePos.Id > 0 &&
                   cierrePos.Sucursal != null &&
                   cierrePos.Sucursal.idSucursal > 0 &&
                   CajaSigueAbierta(cierrePos) &&
                   idSucursalPos > 0 &&
                   idSucursalPos == cierrePos.Sucursal.idSucursal;
        }

        // Id de la compra detras de un egreso de caja de tipo compra, o 0 si no se puede modificar desde el POS: tiene que estar
        // dentro de la caja consultada y en la sucursal del operador.
        private int IdCompraModificablePos(Entidades.EgresoCaja egreso, CierreCaja? cierreContexto, int idSucursalPos)
        {
            if (egreso == null || !EgresosCajaPolicy.EsCompra(egreso))
                return 0;

            int idCompraRelacionado = egreso.IdCompra.HasValue && egreso.IdCompra.Value > 0
                ? egreso.IdCompra.Value
                : (egreso.IdTabla.HasValue ? egreso.IdTabla.Value : 0);

            if (idCompraRelacionado > 0 &&
                (cierreContexto == null || FechaDentroDeCaja(egreso.Fecha, cierreContexto)) &&
                egreso.Sucursal != null &&
                egreso.Sucursal.idSucursal == idSucursalPos)
            {
                return idCompraRelacionado;
            }

            return 0;
        }

        // "Mis actividades" (F6): completa ViewBag.ComprasModificables con las compras de la propia caja abierta (2026-10-28, ver
        // docs/DECISIONS.md "Compras propias de la caja desde el POS"). Antes esa lista solo se armaba con desdePos=true, que
        // MisActividadesCaja nunca usa, y el boton Modificar de las compras no aparecia. La vista oculta el boton en las compras ya
        // eliminadas y en su egreso ELIMINADO; ComprasController revalida todo (creador, sucursal y caja) al abrir, guardar o eliminar.
        private void AgregarComprasModificablesPos(DataTable dt, CierreCaja cierre)
        {
            var comprasModificables = ViewBag.ComprasModificables as Dictionary<int, int> ?? new Dictionary<int, int>();
            ViewBag.ComprasModificables = comprasModificables;

            if (dt == null || !dt.Columns.Contains("id"))
                return;

            var vendedorPos = ResolverVendedorEgresoPos(_usuarioActual, true, cierre);
            int idSucursalPos = vendedorPos != null ? vendedorPos.IdSucursal : 0;
            if (!PuedeEditarEnPos(cierre, idSucursalPos))
                return;

            var ids = new List<int>();
            foreach (DataRow row in dt.Rows)
            {
                int id = ValorInt(row, "id");
                if (id > 0)
                    ids.Add(id);
            }

            var egresosPorId = _oCierreN.getEgresosCajaByIds(ids)
                .Where(x => x != null && x.Id > 0)
                .GroupBy(x => x.Id)
                .ToDictionary(g => g.Key, g => g.First());

            foreach (var par in egresosPorId)
            {
                int idCompra = IdCompraModificablePos(par.Value, cierre, idSucursalPos);
                if (idCompra > 0)
                    comprasModificables[par.Key] = idCompra;
            }
        }

        private bool CajaSigueAbierta(CierreCaja cierre)
        {
            return cierre != null &&
                   cierre.Id > 0 &&
                   (cierre.UsuarioCierre == null || cierre.UsuarioCierre.Id == 0);
        }

        // ===== Comprobante del egreso de caja (2026-10-05, ver docs/DECISIONS.md): ticket 58/80, PDF y mail. =====
        // Se ofrece al guardar el egreso (modal post-comprobante.js). El layout del ticket replica el del WinForms.

        // Arma los datos del comprobante o devuelve null si el egreso no existe / el usuario no puede verlo.
        // Puede verlo quien tiene permiso de ver o de cargar egresos, o quien lo cargo (recien guardado desde el POS).
        private ReciboEgresoVm ConstruirReciboEgresoVm(int id)
        {
            var user = _usuarioActual;
            var egreso = id > 0 ? _oCierreN.getEgresoCajaById(id) : null;
            if (egreso == null || egreso.Id <= 0) return null;

            bool puede = egreso.CreadoPor == user.Id
                || _oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.VerEgresosCaja, DateTime.Today, -1)
                || _oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditEgresoCaja, DateTime.Today, user.Id);
            if (!puede) return null;

            var sucursal = egreso.Sucursal != null && egreso.Sucursal.idSucursal > 0
                ? _oSucursalN.findById(egreso.Sucursal.idSucursal)
                : null;

            var empresa = user.Empresa;
            if (empresa == null && sucursal != null && sucursal.IdEmpresa > 0)
                empresa = _oSucursalN.findEmpresaById(sucursal.IdEmpresa);

            return new ReciboEgresoVm
            {
                Egreso = egreso,
                Empresa = empresa,
                SucursalNombre = sucursal != null ? sucursal.SucursalNombre : "",
                VendedorNombre = NombreUsuario(egreso.CreadoPor),
                ActualizadoPorNombre = egreso.Actualizado.HasValue ? NombreUsuario(egreso.ActualizadoPor) : ""
            };
        }

        private string NombreUsuario(int idUsuario)
        {
            if (idUsuario <= 0) return "";
            if (_usuarioActual != null && _usuarioActual.Id == idUsuario) return _usuarioActual.Nombre ?? "";

            var usuario = _oUsuarioN.getUsuarioById(idUsuario);
            return usuario != null ? (usuario.Nombre ?? "") : "";
        }

        private static string NombreEmpresaEgreso(ReciboEgresoVm vm)
        {
            string nombre = vm.Empresa != null
                ? (!string.IsNullOrWhiteSpace(vm.Empresa.NombreFantasia) ? vm.Empresa.NombreFantasia : vm.Empresa.RazonSocialAfip)
                : "";
            return string.IsNullOrWhiteSpace(nombre) ? "CarniSys" : nombre;
        }

        // HTML del ticket: fallback por navegador (iframe oculto de ticket-print.js). Mismo texto que el payload.
        [HttpGet]
        public IActionResult ImprimirTicketEgreso(int id, int mm = 80)
        {
            var vm = ConstruirReciboEgresoVm(id);
            if (vm == null) return NotFound();

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            ViewBag.TicketMm = ticketMm;
            ViewBag.TicketTitulo = "Egreso de caja " + vm.Egreso.Id;
            // Sin formato ESC/POS: este HTML lo imprime el navegador y mostraria los caracteres de control.
            ViewBag.TicketLineas = string.Join("\n", WebCore.Services.ComprobanteTickets.ConstruirLineasEgreso(vm, ticketMm, false));
            return View("~/Views/Shared/_TicketTexto.cshtml");
        }

        // Payload JSON para el agente de impresion ESC/POS local.
        [HttpGet]
        public IActionResult ImprimirTicketEgresoPayload(int id, int mm = 80)
        {
            var vm = ConstruirReciboEgresoVm(id);
            if (vm == null) return Json(new { ok = false, mensaje = "No se encontró el egreso de caja." });

            int ticketMm = WebCore.Services.ComprobanteTickets.NormalizarMm(mm);
            return Json(new
            {
                ok = true,
                ticketMm,
                ticketLines = WebCore.Services.ComprobanteTickets.ConstruirLineasEgreso(vm, ticketMm, true)
            });
        }

        [HttpGet]
        public IActionResult ImprimirPdfEgreso(int id)
        {
            var vm = ConstruirReciboEgresoVm(id);
            if (vm == null) return NotFound();

            byte[] bytes = WebCore.Services.GenerarDocsCore.GenerarPdfEgreso(vm);
            return File(bytes, "application/pdf", "Egreso_caja_" + vm.Egreso.Id + ".pdf");
        }

        // Datos para precargar el modal de mail. El egreso no tiene persona/email: el destino arranca vacio y se tipea.
        [HttpGet]
        public IActionResult ObtenerDatosEmailEgreso(int id)
        {
            try
            {
                var vm = ConstruirReciboEgresoVm(id);
                if (vm == null) return Json(new { ok = false, msg = "Egreso de caja no encontrado." });

                string empresa = NombreEmpresaEgreso(vm);
                var culturaAr = new CultureInfo("es-AR");
                string cuerpo =
                    "Hola,\n\n" +
                    "Te enviamos adjunto el comprobante del egreso de caja N° " + vm.Egreso.Id + ".\n\n" +
                    "Fecha: " + vm.Egreso.Fecha.ToString("dd/MM/yyyy HH:mm", culturaAr) + "\n" +
                    "Tipo: " + (vm.Egreso.TipoEgresoCaja ?? "") + "\n" +
                    "Monto: $" + Convert.ToDecimal(vm.Egreso.Monto).ToString("N2", culturaAr) + "\n\n" +
                    "Saludos,\n" + empresa;

                return Json(new
                {
                    ok = true,
                    email = "",
                    asunto = "Egreso de caja N° " + vm.Egreso.Id + " - " + empresa,
                    mensaje = cuerpo,
                    empresa,
                    replyTo = vm.Empresa != null ? (vm.Empresa.Email ?? "") : ""
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        [HttpPost]
        public IActionResult EnviarEgresoEmail(int idEgreso, string emailDestino, string asunto, string mensaje)
        {
            try
            {
                var vm = ConstruirReciboEgresoVm(idEgreso);
                if (vm == null) return Json(new { ok = false, msg = "Egreso de caja no encontrado." });

                emailDestino = (emailDestino ?? "").Trim();
                asunto = (asunto ?? "").Trim();
                mensaje = (mensaje ?? "").Trim();

                if (string.IsNullOrWhiteSpace(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email destino." });
                if (!SmtpMailHelper.IsValidEmail(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email válido." });
                if (string.IsNullOrWhiteSpace(asunto))
                    return Json(new { ok = false, msg = "Ingrese un asunto." });

                byte[] pdfBytes = WebCore.Services.GenerarDocsCore.GenerarPdfEgreso(vm);
                string empresa = NombreEmpresaEgreso(vm);
                string replyToEmail = vm.Empresa != null ? (vm.Empresa.Email ?? "").Trim() : "";

                SmtpMailHelper.SendMail(
                    toEmail: emailDestino,
                    toName: "",
                    subject: asunto,
                    bodyHtml: WebCore.Services.MailCuerpoHtml.DesdeTexto(mensaje),
                    attachmentFileName: "Egreso_caja_" + vm.Egreso.Id + ".pdf",
                    attachmentBytes: pdfBytes,
                    attachmentContentType: "application/pdf",
                    fromNameOverride: SmtpMailHelper.BuildTenantFromName(empresa),
                    replyToEmail: SmtpMailHelper.IsValidEmail(replyToEmail) ? replyToEmail : null,
                    replyToName: empresa
                );

                return Json(new { ok = true, msg = "El comprobante se envió correctamente." });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo enviar el email. " + ex.Message });
            }
        }

        // En el POS con la cuenta compartida de produccion, la caja abierta es del operador autorizado (dueño de
        // cierreContexto), no de la cuenta de sesion: validar contra la sesion daba "debe corresponder a una caja abierta
        // del vendedor" aunque la caja estuviera abierta. Para cualquier otro usuario devuelve el mismo objeto (sin cambios).
        // El idCierre llega del cliente, pero solo se confia para cuentas de produccion (mismo criterio que MisActividadesCaja).
        private Entidades.Usuario ResolverVendedorEgresoPos(Entidades.Usuario user, bool desdePos, CierreCaja? cierreContexto)
        {
            if (!desdePos || user == null || !user.EsUsuarioProduccion)
                return user;

            var duenoCaja = cierreContexto?.UsuarioInicio;
            if (duenoCaja == null || duenoCaja.Id <= 0 || duenoCaja.Id == user.Id)
                return user;

            // getUsuarioById trae la entidad completa (IdSucursal, Admin); UsuarioInicio del cierre viene parcial.
            return _oUsuarioN.getUsuarioById(duenoCaja.Id) ?? user;
        }

        private bool FechaDentroDeCaja(DateTime fecha, CierreCaja cierre)
        {
            if (cierre == null || cierre.FechaHoraInicio == null)
                return false;

            DateTime inicio = cierre.FechaHoraInicio.Value;
            DateTime fin = cierre.FechaHoraCierre ?? DateTime.Now;
            return fecha >= inicio && fecha <= fin;
        }

        private GuardarEgresoCajaResultado GuardarEgresoCajaCore(int id, DateTime fecha, int idTipoEgresoCaja, string descripcion, string monto, string detalle, int idSucursal, bool desdePos, int idCierre, string conteoBilletes = "", bool confirmarCajaCerrada = false, DateTime? fechaConfirmada = null)
        {
            var user = _usuarioActual;

            if (idTipoEgresoCaja <= 0)
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "Seleccione un tipo de egreso." };

            if (string.IsNullOrWhiteSpace(descripcion))
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "Ingrese una descripción." };

            float importe = ParseFloat(monto);
            if (importe <= 0)
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "Ingrese un monto válido." };

            CierreCaja? cierreContexto = idCierre > 0
                ? _oCierreN.findByIdOrLast(new CierreCaja { Id = idCierre }, CierreCaja.tipoBusqueda.FindById, "")
                : null;

            if (idCierre > 0)
            {
                if (cierreContexto == null || cierreContexto.Id == 0)
                    return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "No se encontró la caja seleccionada." };

                if (!CajaSigueAbierta(cierreContexto))
                    return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "La caja seleccionada ya no se encuentra abierta." };
            }

            // Cuenta compartida de produccion: la caja es del operador, no de la sesion (ver ResolverVendedorEgresoPos).
            var vendedor = ResolverVendedorEgresoPos(user, desdePos, cierreContexto);

            if (desdePos)
                idSucursal = !ReferenceEquals(vendedor, user) && cierreContexto != null && cierreContexto.Sucursal != null
                    ? cierreContexto.Sucursal.idSucursal
                    : user.IdSucursal;
            else if (cierreContexto != null && cierreContexto.Sucursal != null)
                idSucursal = cierreContexto.Sucursal.idSucursal;

            EgresoCaja egresoAnterior = id > 0 ? _oCierreN.getEgresoCajaById(id) : null;
            if (id > 0 && (egresoAnterior == null || egresoAnterior.Id == 0))
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "No se encontró el egreso de caja a modificar." };

            // Fecha a un mes o mas de hoy: se pregunta antes de seguir (ver docs/DECISIONS.md, 2026-12-22). Desde el POS o dentro de
            // una caja no hace falta: mas abajo se exige que la fecha caiga en la caja abierta.
            object? avisoFecha = desdePos || cierreContexto != null
                ? null
                : WebCore.Helpers.FechaSospechosaRespuesta.SiHaceFalta(fecha, egresoAnterior?.Fecha, fechaConfirmada, DateTime.Today);
            if (avisoFecha != null)
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "Revisá la fecha del egreso.", Confirmacion = avisoFecha };

            var sucursal = _oSucursalN.findById(idSucursal);
            if (sucursal == null)
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "Sucursal inválida." };

            if (desdePos)
            {
                bool cajaAbierta = _oCierreN.validarCajaAbiertaVendedor(fecha, sucursal, vendedor);
                if (!cajaAbierta)
                    return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "La fecha y hora del egreso debe corresponder a una caja abierta del vendedor." };
            }
            else if (cierreContexto != null && !FechaDentroDeCaja(fecha, cierreContexto))
            {
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "La fecha y hora del egreso debe corresponder a la caja abierta seleccionada." };
            }
            // Permiso real (tercera ronda, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/CajasController.cs:1496-1499: solo aplica a un egreso NUEVO
            // (id==0) y fuera de POS -- modificar uno existente ya lo cubre EgresosCajaPolicy
            // mas abajo, y desde POS el gate se saltea igual que en NuevoEgresoCaja.
            else if (id == 0 && !_oUsuarioN.tienePermiso(user, Entidades.Permisos.EgresoCaja.AddOrEditEgresoCaja, fecha, user.Id))
            {
                return new GuardarEgresoCajaResultado { Ok = false, Mensaje = "No tiene permisos para registrar egresos de caja." };
            }

            if (egresoAnterior != null)
            {
                var validacion = EgresosCajaPolicy.EvaluarModificacion(vendedor, egresoAnterior, desdePos, _empresa, _oCierreN.validarCajaAbiertaVendedor);
                if (!validacion.PuedeModificar)
                    return new GuardarEgresoCajaResultado { Ok = false, Mensaje = validacion.MensajeBloqueo };
            }

            var egreso = new EgresoCaja
            {
                Id = id,
                Fecha = fecha,
                IdTipoEgresoCaja = idTipoEgresoCaja,
                Descripcion = descripcion ?? "",
                Detalle = detalle ?? "",
                // '' (no null) para que, al editar, el SP de SQL Server pise el conteo anterior cuando se limpia.
                ConteoBilletes = conteoBilletes ?? "",
                Monto = importe,
                Sucursal = sucursal,
                IdCompra = egresoAnterior != null ? egresoAnterior.IdCompra : null,
                Tabla = egresoAnterior != null ? egresoAnterior.Tabla : null,
                IdTabla = egresoAnterior != null ? egresoAnterior.IdTabla : null,
                CreadoPor = egresoAnterior != null
                    ? egresoAnterior.CreadoPor
                    : (cierreContexto != null && cierreContexto.UsuarioInicio != null ? cierreContexto.UsuarioInicio.Id : user.Id),
                ActualizadoPor = id > 0 ? user.Id : 0
            };

            // ---- Cajas YA CERRADAS afectadas (2026-10-06, ver docs/DECISIONS.md "Cambios en cajas cerradas y reapertura") ----
            // Un egreso pertenece a la caja de (creadopor, sucursal, fecha). Se evalua la caja de la fecha NUEVA y, si se
            // edita uno existente, tambien la de su fecha/dueno/sucursal ORIGINALES (puede moverlo de caja). Alta o
            // cambio de monto/tipo/fecha/sucursal en una caja cerrada pide confirmacion; el resto solo se registra.
            var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
            var consultasCajaEgreso = new List<Negocio.CajaCerradaConsulta>
            {
                new Negocio.CajaCerradaConsulta(egreso.CreadoPor, sucursal.idSucursal, fecha)
            };
            int sucursalEgresoOriginal = 0;
            if (egresoAnterior != null)
            {
                sucursalEgresoOriginal = egresoAnterior.Sucursal != null ? egresoAnterior.Sucursal.idSucursal : 0;
                consultasCajaEgreso.Add(new Negocio.CajaCerradaConsulta(egresoAnterior.CreadoPor, sucursalEgresoOriginal, egresoAnterior.Fecha));
            }
            var cajasCerradasEgreso = cajaCerradaN.Evaluar(consultasCajaEgreso.ToArray());

            if (cajasCerradasEgreso.Count > 0 && !confirmarCajaCerrada)
            {
                bool esAlta = egresoAnterior == null;
                bool afecta = esAlta || Negocio.CambioCajaCerrada.HuboCambioQueAfectaCierre(
                    egresoAnterior.Monto, importe, egresoAnterior.IdTipoEgresoCaja.ToString(), idTipoEgresoCaja.ToString(),
                    egresoAnterior.Fecha, fecha, sucursalEgresoOriginal, sucursal.idSucursal);

                if (afecta)
                {
                    var cambioEgreso = new List<string>();
                    if (esAlta)
                    {
                        cambioEgreso.Add("Egreso nuevo de $ " + importe.ToString("N2", new CultureInfo("es-AR")) + " fechado el " + fecha.ToString("dd/MM/yyyy HH:mm"));
                    }
                    else
                    {
                        if (Math.Abs(egresoAnterior.Monto - importe) >= Negocio.CambioCajaCerrada.ToleranciaImporte)
                            cambioEgreso.Add(WebCore.Helpers.CajaCerradaRespuesta.LineaImporte("Monto del egreso", egresoAnterior.Monto, importe));
                        if (egresoAnterior.IdTipoEgresoCaja != idTipoEgresoCaja)
                            cambioEgreso.Add("Tipo de egreso modificado");
                        if (Negocio.CambioCajaCerrada.CambioFecha(egresoAnterior.Fecha, fecha))
                            cambioEgreso.Add(WebCore.Helpers.CajaCerradaRespuesta.LineaFecha("Fecha del egreso", egresoAnterior.Fecha, fecha));
                        if (sucursalEgresoOriginal != sucursal.idSucursal)
                            cambioEgreso.Add("Sucursal del egreso: " + sucursalEgresoOriginal + " → " + sucursal.idSucursal);
                    }

                    return new GuardarEgresoCajaResultado
                    {
                        Ok = false,
                        Mensaje = "El egreso cae en una caja ya cerrada.",
                        Confirmacion = WebCore.Helpers.CajaCerradaRespuesta.Confirmacion(cajasCerradasEgreso, cambioEgreso, esAlta ? "cargar" : "modificar")
                    };
                }
            }

            // Modificar un egreso existente deja el antes/despues en auditoriaegresoscaja, en la misma transaccion (2026-11-10,
            // ver docs/DECISIONS.md "Advertencia de egresos modificados por el cajero al cerrar caja"): el modal Cerrar Caja lo
            // usa para avisarle al encargado. El autor es "vendedor": con la cuenta compartida de produccion es el operador
            // (ResolverVendedorEgresoPos), no la cuenta de sesion, asi "lo modifico el cajero" se evalua bien.
            egreso = egresoAnterior != null
                ? _oCierreN.modificarEgresoCajaConHistorial(egresoAnterior, egreso, vendedor.Id, vendedor.Nombre)
                : _oCierreN.addOrEditEgresoCaja(egreso);

            // Aviso en el cierre de cada caja afectada (tambien si no pidio confirmacion), fuera de la transaccion del egreso.
            cajaCerradaN.Registrar(
                Entidades.AuditoriaCierreCaja.OrigenEgreso, egreso.Id,
                egresoAnterior == null ? Entidades.AuditoriaCierreCaja.AccionAlta : Entidades.AuditoriaCierreCaja.AccionModificacion,
                cajasCerradasEgreso, user.Id, user.Nombre,
                egresoAnterior != null ? (double?)egresoAnterior.Monto : null, importe, null, null,
                "Egreso de caja: " + (descripcion ?? ""));

            return new GuardarEgresoCajaResultado
            {
                Ok = true,
                Id = egreso.Id,
                Mensaje = id > 0 ? "El egreso de caja se modificó correctamente." : "El egreso de caja se guardó correctamente."
            };
        }

        private void CargarViewBagsEgresos(int idSucursal, int idUsuario, int idTipoEgresoCaja, string descripcion, DateTime fechaDesde, DateTime fechaHasta, string filtroGasto, bool desdePos)
        {
            var user = _usuarioActual;
            ViewBag.Sucursales = _oSucursalN.findAll();
            ViewBag.Usuarios = ObtenerUsuariosFiltroEgresos();
            ViewBag.TiposEgresoCaja = _oCierreN.obtenerTiposEgresoCaja("", 0);
            ViewBag.IdSucursal = idSucursal;
            ViewBag.IdUsuario = idUsuario;
            ViewBag.IdTipoEgresoCaja = idTipoEgresoCaja;
            ViewBag.Descripcion = descripcion ?? "";
            ViewBag.FechaDesde = fechaDesde;
            ViewBag.FechaHasta = fechaHasta;
            ViewBag.FiltroGasto = filtroGasto;
            ViewBag.DesdePOS = desdePos;
            ViewBag.UsuarioAdmin = user.Admin;
            ViewBag.PuedeVerTiposEgreso = true;
            ViewBag.PuedeEditarTiposEgreso = true;
        }

        private DataTable ObtenerUsuariosFiltroEgresos()
        {
            var dtUsuarios = _oUsuarioN.obtenerUsuarios(true);

            if (dtUsuarios != null && dtUsuarios.Columns.Contains("id") && dtUsuarios.Columns.Contains("nombre"))
            {
                DataRow drTodos = dtUsuarios.NewRow();
                drTodos["id"] = -1;
                drTodos["nombre"] = "Todos";
                dtUsuarios.Rows.Add(drTodos);
                dtUsuarios.DefaultView.Sort = "id";
            }

            return dtUsuarios;
        }

        // Tipos reservados que el sistema inserta solo (reflejo de una venta con forma de pago no
        // efectivo o de un movimiento de cuenta corriente) -- no son egresos de caja reales, nunca
        // se muestran en este listado. Excepcion: "Pago Electronico" se muestra si el usuario lo elige
        // en el filtro Tipo (control de cobros electronicos, con rango acotado por MaxDiasPagosElectronicos).
        private static readonly string[] TiposExcluidosDeEgresosCaja = { "Cta Cte", "Pago Electronico" };

        // Maximo de dias del rango Desde-Hasta cuando el filtro Tipo es Pago Electronico (~50 filas por dia).
        private const int MaxDiasPagosElectronicos = 31;

        private DataTable ExcluirTiposReservadosEgresosCaja(DataTable dt, bool incluirPagoElectronico = false)
        {
            if (dt == null || !dt.Columns.Contains("TipoEgresoCaja"))
                return dt;

            DataTable resultado = dt.Clone();
            foreach (DataRow row in dt.Rows)
            {
                string tipo = Convert.ToString(row["TipoEgresoCaja"]);
                bool esReservadoExcluido = TiposExcluidosDeEgresosCaja.Any(t => string.Equals(t, tipo, StringComparison.OrdinalIgnoreCase))
                    && !(incluirPagoElectronico && string.Equals(tipo, "Pago Electronico", StringComparison.OrdinalIgnoreCase));
                if (!esReservadoExcluido)
                    resultado.ImportRow(row);
            }

            return resultado;
        }

        private CalcularComisionesElectronicasVm CrearModelComisionesElectronicas(DateTime fechaDesde, DateTime fechaHasta, DateTime fechaEgreso, int idSucursal, bool desdePos, int idCierre)
        {
            var sucursal = idSucursal > 0 ? _oSucursalN.findById(idSucursal) : null;
            var porcentajesDefault = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                { "Debito", Convert.ToDecimal(_param.GetFloat(ParamKeys.ComisionDebito, 0f)) },
                { "Credito", Convert.ToDecimal(_param.GetFloat(ParamKeys.ComisionCredito, 0f)) },
                { "Qr", 0m },
                { "Transferencia", 0m }
            };

            var formas = ObtenerFormasPagoElectronicas(fechaDesde, fechaHasta, idSucursal, porcentajesDefault);
            return new CalcularComisionesElectronicasVm
            {
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                FechaEgreso = fechaEgreso,
                IdSucursal = idSucursal,
                SucursalNombre = sucursal != null ? sucursal.SucursalNombre : "Todas",
                IdTipoEgresoCaja = 0,
                DesdePos = desdePos,
                IdCierre = idCierre,
                FormasPago = formas,
                TotalEgreso = formas.Sum(f => f.ImporteComision)
            };
        }

        private List<ComisionElectronicaFormaVm> ObtenerFormasPagoElectronicas(DateTime fechaDesde, DateTime fechaHasta, int? idSucursal, IDictionary<string, decimal> porcentajes)
        {
            var items = new List<ComisionElectronicaFormaVm>
            {
                new ComisionElectronicaFormaVm { Codigo = "Debito", Nombre = "Débito", Porcentaje = ObtenerPorcentaje(porcentajes, "Debito") },
                new ComisionElectronicaFormaVm { Codigo = "Credito", Nombre = "Crédito", Porcentaje = ObtenerPorcentaje(porcentajes, "Credito") },
                new ComisionElectronicaFormaVm { Codigo = "Qr", Nombre = "QR", Porcentaje = ObtenerPorcentaje(porcentajes, "Qr") },
                new ComisionElectronicaFormaVm { Codigo = "Transferencia", Nombre = "Transferencia", Porcentaje = ObtenerPorcentaje(porcentajes, "Transferencia") }
            };

            var ventas = _oVentaN.getAllVentas(fechaDesde.Date, fechaHasta.Date, "", -1, -1, idSucursal, false, false) ?? new List<Entidades.Venta>();
            foreach (var venta in ventas)
            {
                if (venta == null || string.Equals(venta.Estado ?? "", "ANULADO", StringComparison.OrdinalIgnoreCase))
                    continue;

                var item = items.FirstOrDefault(i => string.Equals(i.Codigo, venta.FormaPago ?? "", StringComparison.OrdinalIgnoreCase));
                if (item == null)
                    continue;

                decimal totalVenta = Convert.ToDecimal(venta.TotalImporte);
                decimal pagoMixtoEfectivo = Convert.ToDecimal(venta.PagoMixtoEfectivo);
                decimal totalElectronico = pagoMixtoEfectivo > 0m ? totalVenta - pagoMixtoEfectivo : totalVenta;
                if (totalElectronico <= 0m)
                    continue;

                item.TotalCobrado += totalElectronico;
            }

            foreach (var item in items)
            {
                item.ImporteComision = decimal.Round(item.TotalCobrado * item.Porcentaje / 100m, 2, MidpointRounding.AwayFromZero);
            }

            return items;
        }

        private decimal ObtenerPorcentaje(IDictionary<string, decimal> porcentajes, string codigo)
        {
            if (porcentajes == null || string.IsNullOrWhiteSpace(codigo))
                return 0m;

            decimal valor;
            return porcentajes.TryGetValue(codigo, out valor) ? valor : 0m;
        }

        private string FormatearImporte(decimal valor)
        {
            return valor.ToString("N2", new CultureInfo("es-AR"));
        }

        private string FormatearPorcentaje(decimal valor)
        {
            return valor.ToString("0.##", new CultureInfo("es-AR"));
        }

        private string ObtenerDescripcionSucursal(int idSucursal)
        {
            if (idSucursal <= 0)
                return "Todas";

            var sucursal = _oSucursalN.findById(idSucursal);
            return sucursal != null && !string.IsNullOrWhiteSpace(sucursal.SucursalNombre)
                ? sucursal.SucursalNombre
                : "Todas";
        }

        private decimal ParseDecimalFlexible(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return 0m;

            string limpio = value.Trim()
                .Replace("$", "")
                .Replace(" ", "");

            decimal numero;
            if (decimal.TryParse(limpio, NumberStyles.Any, new CultureInfo("es-AR"), out numero))
                return numero;

            if (decimal.TryParse(limpio, NumberStyles.Any, CultureInfo.InvariantCulture, out numero))
                return numero;

            int ultimaComa = limpio.LastIndexOf(',');
            int ultimoPunto = limpio.LastIndexOf('.');
            if (ultimaComa >= 0 && ultimoPunto >= 0)
            {
                char separadorDecimal = ultimaComa > ultimoPunto ? ',' : '.';
                limpio = separadorDecimal == ','
                    ? limpio.Replace(".", "").Replace(',', '.')
                    : limpio.Replace(",", "");
            }
            else
            {
                limpio = limpio.Replace(',', '.');
            }

            return decimal.TryParse(limpio, NumberStyles.Any, CultureInfo.InvariantCulture, out numero)
                ? numero
                : 0m;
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
    }

    // Port de Web/Helpers/EgresosCajaPolicy.cs. La unica diferencia real respecto al original: la
    // rama "no desde POS" llamaba a PermisosHelper.TienePermiso(usuario, empresa,
    // EgresosCaja.AltaEdicion, fecha, creadoPor) (chequeo de permiso vs Session) -- se reemplaza
    // por el mismo bypass de Admin ya usado en toda esta migracion (usuario.Admin), ya que
    // PermisosHelper.TienePermiso hace exactamente eso mismo internamente para un usuario Admin.
    // El resto de las reglas de negocio reales (que registro es una compra/pago electronico/
    // cuenta corriente, que sucursal/caja abierta aplica desde POS) se portan tal cual.
    public sealed class EgresoCajaPermisoResultado
    {
        public bool PuedeModificar { get; set; }
        public string MensajeBloqueo { get; set; } = "";
    }

    public static class EgresosCajaPolicy
    {
        public static EgresoCajaPermisoResultado EvaluarModificacion(
            Entidades.Usuario usuario,
            EgresoCaja egreso,
            bool desdePos,
            IEmpresaContext empresa,
            Func<DateTime, Sucursal, Entidades.Usuario, bool> validarCajaAbierta)
        {
            if (usuario == null)
                return Bloqueado("Sesion invalida.");

            if (egreso == null || egreso.Id == 0)
                return Bloqueado("No se encontro el egreso de caja.");

            if (EsCompra(egreso))
                return Bloqueado("Este registro corresponde a una compra y debe modificarse desde Compras.");

            if (EsPagoElectronico(egreso))
                return Bloqueado("Los pagos electronicos se modifican desde Ventas.");

            if (EsCuentaCorriente(egreso))
                return Bloqueado("Los movimientos de cuenta corriente se modifican desde su modulo original.");

            if (!desdePos)
            {
                return usuario.Admin
                    ? Permitido()
                    : Bloqueado("No tiene permisos para modificar este egreso de caja.");
            }

            if (egreso.Sucursal == null || egreso.Sucursal.idSucursal <= 0)
                return Bloqueado("No se pudo determinar la sucursal del egreso.");

            if (usuario.IdSucursal <= 0 || usuario.IdSucursal != egreso.Sucursal.idSucursal)
                return Bloqueado("Solo puede modificar egresos de la sucursal activa en la sesion.");

            // Desde el POS cada vendedor modifica solo lo que cargo el (2026-11-10, ver docs/DECISIONS.md "Egresos propios
            // desde Mis actividades"). Sin esto, cambiando el id a mano se podia editar el egreso de otro vendedor de la
            // misma sucursal cuya hora cayera dentro de la caja abierta propia. "usuario" ya es el operador con la cuenta
            // de produccion (ResolverVendedorEgresoPos).
            if (egreso.CreadoPor != usuario.Id)
                return Bloqueado("Solo podés modificar egresos de caja que cargaste vos.");

            if (validarCajaAbierta == null || !validarCajaAbierta(egreso.Fecha, egreso.Sucursal, usuario))
                return Bloqueado("La fecha y hora del egreso debe corresponder a una caja abierta del vendedor.");

            return Permitido();
        }

        public static bool EsPagoElectronico(EgresoCaja egreso)
        {
            if (egreso == null)
                return false;

            return egreso.IdTipoEgresoCaja == EgresoCaja.idPagoTarjeta ||
                   string.Equals(egreso.Tabla, EgresoCaja.tablas.Ventas.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool EsCuentaCorriente(EgresoCaja egreso)
        {
            if (egreso == null)
                return false;

            return egreso.esEgresoCtaCte(egreso.IdTipoEgresoCaja) ||
                   string.Equals(egreso.Tabla, EgresoCaja.tablas.Pagos.ToString(), StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(egreso.Tabla, EgresoCaja.tablas.MovCtaCte.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        public static bool EsCompra(EgresoCaja egreso)
        {
            if (egreso == null)
                return false;

            return (egreso.IdCompra.HasValue && egreso.IdCompra.Value > 0) ||
                   string.Equals(egreso.Tabla, EgresoCaja.tablas.Compras.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        private static EgresoCajaPermisoResultado Permitido()
        {
            return new EgresoCajaPermisoResultado
            {
                PuedeModificar = true,
                MensajeBloqueo = string.Empty
            };
        }

        private static EgresoCajaPermisoResultado Bloqueado(string mensaje)
        {
            return new EgresoCajaPermisoResultado
            {
                PuedeModificar = false,
                MensajeBloqueo = mensaje ?? "No se puede modificar este egreso."
            };
        }
    }
}
