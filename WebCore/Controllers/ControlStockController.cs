// Control de stock provisorio (registro «Control Stock» de Stock/Editar): compara lo cargado en pantalla con el stock teórico
// desde el último cierre y genera el ajuste con las diferencias elegidas. El control se guarda como cualquier movimiento, en
// StockController.Guardar. Solo Postgres; reglas en Negocio.ControlStock.
// Permisos: ver la comparación pide uno propio (Stock.VerDiferenciaControl), para que quien pesa no acomode la carga; generar el ajuste es solo de
// administradores, igual que cualquier Ajuste Stock. Ver docs/DECISIONS.md (2026-12-24 (c)).
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Helpers;
using WebCore.Infrastructure;

namespace WebCore.Controllers
{
    public class ControlStockController : Controller
    {
        // Tope de cordura del pedido: un conteo completo no llega a esto.
        private const int MaximoLineas = 5000;
        private const string FormatoFecha = "dd/MM/yyyy HH:mm";

        public class PedidoVerificacion
        {
            // Control ya guardado (0 = todavía no): sirve para no contar su propio ajuste.
            public int IdControl { get; set; }
            public int IdSucursal { get; set; }
            public DateTime Hasta { get; set; }
            public List<Entidades.ControlStockLineaVm> Lineas { get; set; } = new();
        }

        public class PedidoAjuste
        {
            public int IdControl { get; set; }
            public string Observaciones { get; set; } = "";
            public List<Entidades.ControlStockAjusteItemVm> Items { get; set; } = new();
        }

        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly ILogger<ControlStockController> _log;

        public ControlStockController(WebCore.Services.IUsuarioSesionService sesion, ILogger<ControlStockController> log)
        {
            _sesion = sesion;
            _log = log;
        }

        // Si el usuario tiene permiso propio para ver la comparación (en la carga y en el listado).
        public static bool Disponible(Negocio.Usuario usuarioN, Entidades.Usuario? usuario) =>
            NegocioFactory.UsarPostgres && usuarioN.tienePermiso(usuario, Entidades.Permisos.Stock.VerDiferenciaControl, DateTime.Today, -1);

        // Lo mismo, pero en la pantalla de un control: también vale si otro usuario con permiso lo habilitó con su clave para este
        // control (idControl 0 = uno nuevo). Si no alcanza, Rechazo trae lo que necesita el botón «Ver diferencia»
        // (autorizacion-registro.js). Reutiliza la autorización de registros: misma validación, límite de intentos y auditoría.
        public static ResultadoPermisoRegistro EvaluarVista(ISession session, Negocio.Usuario usuarioN, Entidades.Usuario usuario, int idControl)
        {
            var pedido = PedidoPermisoRegistro.Crear(Negocio.AutorizacionesRegistro.ModuloStock, Negocio.AutorizacionesRegistro.AccionVerDiferencia,
                idControl, DateTime.Today, Entidades.Permisos.Stock.VerDiferenciaControl, idCreador: -1, sesion: usuario, operador: null, operadorConClave: true);
            // Ver no deja nada a nombre de nadie: con la cuenta de producción no hace falta elegir antes a la persona.
            pedido.SesionEsProduccion = false;
            return PermisoRegistroHelper.Evaluar(session, usuarioN, pedido, usuario, "No tenés permiso para ver la diferencia del control de stock.");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Verificar([FromBody] PedidoVerificacion? pedido)
        {
            var empresa = _sesion.Empresa;
            var param = LeerParametros(empresa);
            var usuarioN = NegocioFactory.CrearUsuario(empresa, param);
            if (!NegocioFactory.UsarPostgres || _sesion.UsuarioActual == null)
                return Rechazo("El control de stock no está disponible.");

            var vista = EvaluarVista(HttpContext.Session, usuarioN, _sesion.UsuarioActual, Math.Max(0, pedido?.IdControl ?? 0));
            if (!vista.Permitido)
                return Json(new { ok = false, mensaje = vista.Mensaje, autorizacion = vista.Rechazo });
            // Mientras se sigue cargando, la vista habilitada por otro usuario no vence.
            if (vista.Autorizante != null)
                PermisoRegistroHelper.RegistrarAutorizacion(HttpContext.Session, vista.Pedido, vista.Autorizante.Id, vista.IdAuditoria);

            if (pedido?.Lineas == null || pedido.Lineas.Count == 0)
                return Rechazo("Cargá al menos un producto para comparar.");
            if (pedido.Lineas.Count > MaximoLineas || pedido.Lineas.Any(l => l == null || l.IdCorte <= 0))
                return Rechazo("Hay productos inválidos en la carga.");
            if (pedido.Hasta == DateTime.MinValue)
                return Rechazo("Completá la fecha del control.");

            var sucursales = NegocioFactory.CrearSucursal(empresa, param).findAll() ?? new List<Entidades.Sucursal>();
            if (!sucursales.Any(s => s.IdSucursal == pedido.IdSucursal))
                return Rechazo("Seleccioná una sucursal válida.");

            try
            {
                var control = NegocioFactory.CrearControlStock(empresa, param);
                var cierre = control.UltimoCierre(pedido.IdSucursal, pedido.Hasta);
                if (cierre == null)
                    return Rechazo("La sucursal no tiene un cierre de stock anterior a la fecha del control: no hay contra qué comparar.");

                return Json(ARespuesta(control.Verificar(pedido.IdSucursal, cierre.Value, pedido.Hasta, pedido.Lineas, pedido.IdControl), vista.Autorizante?.Nombre));
            }
            catch (Negocio.ControlStockException ex)
            {
                return Rechazo(ex.Message);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Control de stock: no se pudo comparar (sucursal {IdSucursal}, hasta {Hasta}).", pedido.IdSucursal, pedido.Hasta);
                return Rechazo("No se pudo comparar con el stock. Probá de nuevo; si sigue fallando, avisá a soporte.");
            }
        }

        // Diferencias de un control guardado, para la ventana «Generar ajuste».
        [HttpGet]
        public IActionResult Diferencias(int idControl) => ConControl(idControl, (control, lineas, controlN, _) =>
            Json(ARespuesta(controlN.VerificarGuardado(control, lineas))));

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult GenerarAjuste([FromBody] PedidoAjuste? pedido)
        {
            if (pedido?.Items == null || pedido.Items.Count > MaximoLineas || pedido.Items.Any(i => i == null))
                return Rechazo("No se recibieron los productos a ajustar.");

            return ConControl(pedido.IdControl, (control, lineas, controlN, param) =>
            {
                var proveedor = NegocioFactory.CrearPersona(_sesion.Empresa, param).findById(param.GetInt(Entidades.ParamKeys.IdIndefinido, 0));
                if (proveedor == null || proveedor.IdPersona <= 0)
                    return Rechazo("Falta configurar la persona «Indefinido» en los parámetros: el ajuste la necesita como proveedor.");

                int idAjuste = controlN.GenerarAjuste(control, lineas, pedido.Items, pedido.Observaciones, proveedor, _sesion.UsuarioActual);
                TempData["AlertType"] = "success";
                TempData["AlertTitle"] = "Stock";
                TempData["AlertMsg"] = "Se generó el ajuste #" + idAjuste + " del control #" + control.IdCompra + ".";
                return Json(new { ok = true, idAjuste, url = Url.Action("Editar", "Stock", new { id = idAjuste }) });
            });
        }

        // Lo común de las dos acciones del ajuste: administrador, control existente, y errores con un mensaje entendible.
        private IActionResult ConControl(int idControl,
            Func<Entidades.Compra, List<Entidades.CortePorCompra>, Negocio.ControlStock, IParametrosContext, IActionResult> accion)
        {
            if (!NegocioFactory.UsarPostgres || _sesion.UsuarioActual?.Admin != true)
                return Rechazo("Solo un administrador puede generar el ajuste.");

            try
            {
                var param = LeerParametros(_sesion.Empresa);
                var compraN = NegocioFactory.CrearCompra(_sesion.Empresa, param);
                var control = idControl > 0 ? compraN.findById_convertToCompra(idControl) : null;
                if (control == null || control.IdCompra <= 0 || !Negocio.EliminacionRegistro.EsControl(control.TipoCompra))
                    return Rechazo("No se encontró el control de stock.");

                return accion(control, compraN.convertCortesPorCompraToList(idControl), NegocioFactory.CrearControlStock(_sesion.Empresa, param), param);
            }
            catch (Negocio.ControlStockException ex)
            {
                return Rechazo(ex.Message);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Control de stock {IdControl}: no se pudo preparar o generar el ajuste.", idControl);
                return Rechazo("No se pudo completar el ajuste. Fijate en el listado de Stock si quedó generado antes de volver a intentar.");
            }
        }

        private static IParametrosContext LeerParametros(IEmpresaContext empresa)
        {
            var param = NegocioFactory.CrearParametros(empresa);
            param.Reload();
            return param;
        }

        private static object ARespuesta(Entidades.ControlStockResultadoVm r, string? autorizadoPor = null) => new
        {
            ok = true,
            autorizadoPor,
            cierre = r.FechaCierre?.ToString(FormatoFecha),
            hasta = r.Hasta.ToString(FormatoFecha),
            sinComparar = r.SinComparar,
            filas = r.Filas.Select(f => new
            {
                idCorte = f.IdCorte,
                codigo = f.Codigo,
                producto = f.Producto,
                teorico = f.Teorico,
                pesado = f.Pesado,
                diferencia = f.Diferencia,
                origenes = f.Origenes
            })
        };

        private JsonResult Rechazo(string mensaje) => Json(new { ok = false, mensaje });
    }
}
