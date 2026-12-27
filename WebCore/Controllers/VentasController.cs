// Port de Web/Controllers/VentasController.cs (3336 lineas en el original) para el Modulo 8
// (Ventas y POS) -- ver docs/DECISIONS.md. Header actualizado 2026-09-04: las entregas de este
// controller fueron incrementales (varios slices + el nucleo POS de PLAN-POS.md + la UI de POS
// de PLAN-POS-UI.md) y el comentario original quedo desactualizado varias veces -- este resumen
// refleja el estado real verificado, no lo que decia una nota vieja.
//
// PORTADO Y VERIFICADO CON DATOS REALES: Index/Facturas/Lineas/MisVentas/DetalleVenta/
// DetalleFactura (listados y detalle), POS (GET, venta siempre nueva, sin Session -- ver
// PLAN-POS-UI.md), FinalizarVenta/ModificarVenta/BuscarProducto (nucleo POS, PLAN-POS.md),
// BuscarExpendiosPOS/ObtenerExpendioPOS (expendios asociados, con filtros avanzados y carga
// cross-sucursal agregados a pedido del usuario, ver docs/DECISIONS.md), NuevaFacturaSinVenta/
// CrearVentaManualParaFactura/GenerarFactura/LimpiarLineasVentaManual (flujo AFIP "facturar sin
// venta", probado contra produccion real de AFIP), Imprimir/ObtenerDatosEmailComprobante/
// EnviarComprobanteEmail (PDF con QuestPDF + email real, ya portados de un slice anterior),
// ImprimirTicketHtml (ticket termico HTML 58/80mm, retomado 2026-09-06, ver docs/DECISIONS.md).
//
// SIN PORTAR (confirmado, no una lista vieja):
//  - AFIP: ProbarLoginAfip, CerrarVentaSinFacturar. GenerarNotaCredito SI se porto (2026-09-05,
//    ver docs/DECISIONS.md), sin la opcion "AnularVenta" del original (clona la venta entera como
//    anulada -- pieza separada, no necesaria para probar que la nota de credito real funciona).
//  - Operador de produccion (cuenta compartida, Session-heavy, pospuesto): AutorizarOperadorPOS,
//    CerrarOperadorPOS, AutorizarModuloVentas, AutorizarOperadorModuloVentas.
//  - AgregarProducto: confirmado codigo muerto en el original (PLAN-POS.md seccion 2), no se
//    porta nunca.
//  - Impresion con agente local ESC/POS: ImprimirTicketPayload SI se porto (2026-09-23, ver
//    docs/DECISIONS.md); siguen sin portar ImprimirIngresoBilletesPayload (la calculadora usa
//    HomeController) y DescargarAgenteImpresion (vive en HomeController).
//    ImprimirTicket (el nombre clasico) esta ocupado en este controller
//    por el modal de Factura Electronica (ver su propio comentario) -- el ticket termico HTML real
//    (58/80mm, mismo diseño de _TicketHTML.cshtml, retomado 2026-09-06) vive en ImprimirTicketHtml,
//    ruta nueva para no pisar esa URL.
//
// Consecuencia visible en las vistas: los botones que dependen de lo no portado (AFIP automatica
// desde post-venta, ticket ESC/POS, operador de produccion) se EXCLUYEN de las vistas en vez de
// dejarlos wireados a una accion inexistente -- mismo criterio que FinanzasController excluyo
// CtaCtePersona/AddOrEditPago en cascada.
//
// Usuario/empresa reales via IUsuarioSesionService (login real, ver docs/DECISIONS.md
// 2026-09-06) -- ya no hay stub hardcodeado. Bypass de permisos: los chequeos de
// PermisosHelper.TienePermiso*/VistaAccesoDenegado/ConfigurarAdvertenciaFechaEnVivo del original
// se omiten directamente -- TODO(claude): revisar en Batch 4/5. PuedeModificarUltimaVenta,
// PuedeCambiarFormaPago, TienePermisoAdministrativoSobreVenta (permisos reales de Venta + usuario
// produccion) son justamente el Batch 5 del plan de login/permisos reales, ver
// docs/10-migracion-aspnet-core/gaps.md -- todavia no portados, es el trabajo mas grande que
// queda de ese plan.
//
// PerformanceInstrumentation.LogServerEvent (llamado en el DetalleVenta original) no se porta:
// no existe en WebCore/Utilidades.Core (ver docs/DECISIONS.md, spike de Utilidades.Core), y
// ningun otro controller de WebCore lo usa.
//
// AGREGADO (mini-spike AFIP, ver docs/DECISIONS.md): NuevaFacturaSinVenta/CrearVentaManualParaFactura/
// GenerarFactura/LimpiarLineasVentaManual -- el flujo de "facturar sin venta" del original, elegido
// a proposito porque es la unica via de facturacion que NO depende de POS (no portado). Usa
// AFIP.GenerarFacturaService tal cual (mismo codigo fuente que Web clasico, ver AFIP.csproj
// multi-target net472;net10.0) contra PRODUCCION real de AFIP -- BuildFacturaDTO/MapDtoToFactura
// portados sin cambios de logica fiscal.
//
// AGREGADO 2026-09-05 (autorizado explicitamente por el usuario para probar con montos reales
// chicos, ver docs/DECISIONS.md): GenerarNotaCredito -- mismo AFIP.GenerarFacturaService, solo
// esNotaCredito=true. ProbarLoginAfip/CerrarVentaSinFacturar siguen sin portar, no los necesita
// ningun flujo actual.
using Entidades;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Utilidades;
using WebCore.Helpers;
using WebCore.Models;
using WebCore.Models.DTO;
using WebCore.Services;

namespace WebCore.Controllers
{
    public partial class VentasController : Controller
    {
        // Tamano de pagina de la carga progresiva de Facturas -- mismo criterio que
        // ProductosController.CatalogoGlobalTamanoPagina.
        private const int FacturasTamanoPagina = 50;

        private readonly IRazorViewEngine _viewEngine;
        private readonly ITempDataProvider _tempDataProvider;
        private readonly Microsoft.AspNetCore.Hosting.IWebHostEnvironment _env;
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;

        private readonly Negocio.Venta _oVentaN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.CierreCaja _oCierreN;
        private readonly Negocio.Persona _oPersonaN;
        private readonly Negocio.Corte _oCorteN;
        private readonly Negocio.Usuario _oUsuarioN;
        // Saldo de cuenta corriente del cliente para el POS y el ticket (2026-10-19).
        private readonly Negocio.CuentaCorriente _oCtaCteN;
        private readonly Negocio.BarcodeInterpreter _oBarcodeInterpreter;
        private readonly WebCore.Services.IAfipConfigProvider _afip;
        // Titulares fiscales (null en SQL Server: se factura con los datos de la empresa como siempre).
        private readonly Negocio.TitularFiscal _oTitularN;
        private readonly WebCore.Services.ICertificadoArcaEstado _certificadoEstado;
        private readonly WebCore.Services.ICtaCteReservadaService _ctaCteReservada;
        // Presupuestos del cliente para el historial de precios (null en SQL Server: sin presupuestos).
        private readonly Contratos.IPresupuestoClienteRepository _presupuestoClienteRepo;
        // Expendios por cliente real, para el filtro "Persona" del modal de expendios (null en SQL Server).
        private readonly Contratos.IExpendioClienteRepository _expendioClienteRepo;
        private readonly Microsoft.Extensions.Logging.ILogger<VentasController> _logger;
        // Selector multi-seleccion de Cliente / Vendedor (parseo de IDs y nombres resueltos para pintar los inputs).
        private readonly FiltroPickerService _filtroPicker;

        private Entidades.Usuario _usuarioActual => _sesion.UsuarioActual;

        public VentasController(IRazorViewEngine viewEngine, ITempDataProvider tempDataProvider, Microsoft.AspNetCore.Hosting.IWebHostEnvironment env, WebCore.Services.IUsuarioSesionService sesion, WebCore.Services.IAfipConfigProvider afip, WebCore.Services.ICtaCteReservadaService ctaCteReservada, Microsoft.Extensions.Logging.ILogger<VentasController> logger, WebCore.Services.ICertificadoArcaEstado certificadoEstado)
        {
            _certificadoEstado = certificadoEstado;
            _viewEngine = viewEngine;
            _tempDataProvider = tempDataProvider;
            _env = env;
            _sesion = sesion;
            _afip = afip;
            _ctaCteReservada = ctaCteReservada;
            _logger = logger;
            _empresa = sesion.Empresa;
            _presupuestoClienteRepo = WebCore.Infrastructure.NegocioFactory.CrearPresupuestoClienteRepository(_empresa);
            _expendioClienteRepo = WebCore.Infrastructure.NegocioFactory.CrearExpendioClienteRepository(_empresa);
            _oTitularN = WebCore.Infrastructure.NegocioFactory.CrearTitularFiscal(_empresa);

            _param = WebCore.Infrastructure.NegocioFactory.CrearParametros(_empresa);
            _param.Reload();

            _oVentaN = WebCore.Infrastructure.NegocioFactory.CrearVenta(_empresa, _param);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_empresa, _param);
            _oCierreN = WebCore.Infrastructure.NegocioFactory.CrearCierreCaja(_empresa, _param);
            _oPersonaN = WebCore.Infrastructure.NegocioFactory.CrearPersona(_empresa, _param);
            _oCorteN = WebCore.Infrastructure.NegocioFactory.CrearCorte(_empresa, _param);
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_empresa, _param);
            _oCtaCteN = WebCore.Infrastructure.NegocioFactory.CrearCuentaCorriente(_empresa, _param);
            _oBarcodeInterpreter = WebCore.Infrastructure.NegocioFactory.CrearBarcodeInterpreter(_empresa, _param);
            _filtroPicker = new FiltroPickerService(_oPersonaN, _oUsuarioN);
        }

        // Normaliza el CSV de IDs del selector multi-seleccion (querystring = input externo: solo enteros > 0,
        // sin repetidos, con tope) y resuelve los nombres para pintar el input. IDs inexistentes se omiten
        // de la lista de nombres, pero el CSV conserva todos los validos: el filtro sigue siendo exacto.
        private (string Csv, List<FiltroPickerItem> Items) ResolverSeleccionFiltro(string idsCsv, bool esVendedor)
        {
            List<int> ids = FiltroPickerService.ParsearIds(idsCsv);
            if (ids.Count == 0)
                return ("", new List<FiltroPickerItem>());

            var items = esVendedor ? _filtroPicker.ResolverVendedores(ids) : _filtroPicker.ResolverPersonas(ids);
            return (string.Join(",", ids), items);
        }

        // ===== Permisos reales de Venta + "usuario de produccion" (Batch 5 del plan de login/
        // permisos reales, 2026-09-06, ver docs/DECISIONS.md) -- port literal de
        // Web/Controllers/VentasController.cs:2497-2686 y Web/Controllers/BaseController.cs:
        // 293-445, adaptado a IUsuarioSesionService/ISession en vez de Session["Usuario"]/
        // HttpSessionStateBase. =====

        // "La ultima venta del cierre del vendedor" resuelve por el CierreCaja mas reciente de ese
        // usuario que todavia no tiene UsuarioCierre asignado. La sucursal es la de la SESION, no la propia
        // del vendedor (2026-10-20, ver Negocio.CierreCaja.CajaAbiertaDelVendedor): con la cuenta de
        // produccion "user" es el operador, y la caja se abre y se vende con la sucursal de la cuenta compartida.
        private Entidades.CierreCaja ObtenerCierreCajaActual(Entidades.Usuario user)
        {
            if (user == null || _usuarioActual == null) return null;
            return _oCierreN.CajaAbiertaDelVendedor(_usuarioActual.IdSucursal, user);
        }

        // Pedido explicito del usuario (2026-09-07, ver docs/DECISIONS.md "Editar fecha de venta en
        // curso + saltear caja abierta"): un usuario con permiso real de "modificar venta"
        // (mismo permiso Entidades.Permisos.Venta.UltimaVenta que ya gatea PuedeModificarUltimaVenta
        // para ventas YA GUARDADAS) puede, ademas, operar el POS sin caja abierta y editar la fecha
        // de la venta EN CURSO (todavia sin finalizar) -- se advierte de inconsistencias, queda a su
        // criterio, no se bloquea. Para una venta en curso (sin Id todavia) el "creador" relevante es
        // el propio usuario -- mismo criterio que TienePermisoAdministrativoSobreVenta usa con
        // venta.Vendedor.Id para una venta ya guardada.
        private bool PuedeOperarSinCajaYEditarFecha(Entidades.Usuario user)
        {
            if (user == null) return false;
            if (user.Admin) return true;

            return _oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.UltimaVenta, DateTime.Now, user.Id);
        }

        // Item 5 (2026-09-11, ver docs/DECISIONS.md "fecha del POS: click-to-reveal + ventana de
        // dias"): reemplaza el gate binario que antes decidia si el chip de fecha del POS era
        // editable (antes: solo con PuedeOperarSinCajaYEditarFecha, Admin o Venta.UltimaVenta).
        // Ahora CUALQUIER usuario puede intentar editar la fecha de la venta en curso desde el
        // chip -- acotado por esta ventana de dias, mismo parametro ya usado para los filtros de
        // Stock (StockController.cs, Entidades.ParamKeys.DiasLimitFechaDesde). Desde el 2026-12-03
        // (ver docs/DECISIONS.md "Fecha al modificar una venta") rige SOLO para la venta nueva
        // (FinalizarVenta): al modificar una venta ya guardada el limite es el permiso
        // (PuedeEditarFechaVentaOAutorizada), sin esta ventana ni el piso de la caja.
        // Item 5b (2026-09-12, ver docs/DECISIONS.md): "pisoCaja" es la fecha de apertura de la
        // caja REAL del vendedor (si tiene una abierta) -- primera validacion, mas precisa que la
        // ventana de dias. La ventana de dias sigue aplicando ADEMAS (no se reemplaza): se toma
        // el piso mas restrictivo de los 2. Sin caja real (pisoCaja null -- solo Admin llega hasta
        // aca sin caja, ver PuedeOperarSinCajaYEditarFecha), solo rige la ventana de dias.
        private bool FechaVentaDentroDeVentanaPermitida(DateTime fecha, DateTime? pisoCaja = null)
        {
            DateTime minima = DateTime.Today.AddDays(-_param.GetInt(Entidades.ParamKeys.DiasLimitFechaDesde, 0));
            if (pisoCaja.HasValue && pisoCaja.Value > minima)
                minima = pisoCaja.Value;
            return fecha >= minima && fecha <= DateTime.Now;
        }

        private bool TienePermisoAdministrativoSobreVenta(Entidades.Venta venta, Entidades.Usuario user = null)
        {
            if (venta == null) return false;
            user = user ?? _usuarioActual;
            if (user == null) return false;

            // Solo el administrador salta la caja abierta (2026-11-02, ver docs/DECISIONS.md "POS: permisos por
            // funcion"): antes tambien lo hacia cualquiera con "POS - Ultimas Ventas" y dias suficientes, lo que
            // dejaba modificar ventas anteriores al inicio de su caja. Para el resto rige VentaPerteneceAlCierreActual
            // (desde el inicio de la caja) mas los dias editar del permiso, en PuedeModificarUltimaVenta.
            return user.Admin;
        }

        // Item 2b (2026-09-12, ver docs/DECISIONS.md): antes exigia que la venta fuera LITERALMENTE
        // la ultima del cierre (ultimaVenta.IdVenta == venta.IdVenta) -- el pedido es "ver todas
        // las ventas propias desde la apertura de caja, pero modificar solo las que caen dentro
        // de la ventana de dias" (Entidades.PermisosUsuarios.DiasPermitidosEditar, ya el unico
        // gate real via tienePermiso mas abajo). Se reemplaza "debe ser la ultima" por "debe
        // pertenecer a este cierre" (mismo vendedor+sucursal, y con fecha dentro de la ventana en
        // que el cierre estuvo abierto) -- la ventana de dias del permiso sigue siendo, como antes,
        // el unico filtro real de "puede modificar ESTA venta puntual".
        private bool VentaPerteneceAlCierreActual(Entidades.Venta venta, Entidades.CierreCaja cierre)
        {
            if (venta == null || cierre == null || cierre.UsuarioInicio == null) return false;
            if (venta.Vendedor == null || venta.Vendedor.Id != cierre.UsuarioInicio.Id) return false;
            if (venta.Sucursal == null || cierre.Sucursal == null || venta.Sucursal.idSucursal != cierre.Sucursal.idSucursal) return false;
            if (cierre.FechaHoraInicio.HasValue && venta.FechaVenta < cierre.FechaHoraInicio.Value) return false;

            return true;
        }

        private bool PuedeModificarUltimaVenta(Entidades.Venta venta, Entidades.Usuario user = null, Entidades.CierreCaja cierre = null)
        {
            if (venta == null) return false;
            user = user ?? _usuarioActual;
            if (user == null) return false;

            if (TienePermisoAdministrativoSobreVenta(venta, user)) return true;

            cierre = cierre ?? ObtenerCierreCajaActual(user);
            if (!VentaPerteneceAlCierreActual(venta, cierre)) return false;

            return _oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.UltimaVenta, venta.FechaVenta, cierre.UsuarioInicio.Id);
        }

        private string ObtenerMotivoNoPuedeModificarUltimaVenta(Entidades.Venta venta, Entidades.Usuario user = null, Entidades.CierreCaja cierre = null)
        {
            if (venta == null) return "Venta inválida.";
            user = user ?? _usuarioActual;
            if (user == null) return "Sesión expirada.";

            if (TienePermisoAdministrativoSobreVenta(venta, user)) return "";

            cierre = cierre ?? ObtenerCierreCajaActual(user);
            if (cierre == null || cierre.UsuarioInicio == null) return "No tenés una caja abierta.";

            if (!VentaPerteneceAlCierreActual(venta, cierre))
                return "Solo se pueden modificar ventas de tu cierre de caja actual.";

            return "No tenés permisos para modificar esta venta.";
        }

        private bool PuedeEditarFechaVenta(Entidades.Venta venta, DateTime? fechaSeleccionada = null, Entidades.Usuario user = null)
        {
            if (venta == null) return false;
            user = user ?? _usuarioActual;
            if (user == null) return false;

            // 2026-11-02: la fecha de una venta se cambia con los dias editar de "POS - Ultimas Ventas" (el mismo
            // permiso que habilita modificarla), no con Ventas/NuevaVenta. El piso de la apertura de caja lo pone
            // FechaVentaDentroDeVentanaPermitida en el llamador.
            int vendedorId = venta.Vendedor != null ? venta.Vendedor.Id : -1;
            return _oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.UltimaVenta, fechaSeleccionada ?? venta.FechaVenta, vendedorId);
        }

        // La sucursal que cuenta es la de la SESION (2026-10-20): con la cuenta de produccion "user" es el operador, y
        // su caja y sus ventas quedan en la sucursal de la cuenta compartida (ver ObtenerCierreCajaActual). Para un
        // usuario normal es la misma.
        private bool PuedeCambiarFormaPago(Entidades.Venta venta, Entidades.Usuario user = null, Entidades.CierreCaja cierre = null)
        {
            if (venta == null) return false;
            user = user ?? _usuarioActual;
            int idSucursalSesion = _usuarioActual.IdSucursal;
            if (user == null || idSucursalSesion == 0) return false;

            if (TienePermisoAdministrativoSobreVenta(venta, user)) return true;

            cierre = cierre ?? ObtenerCierreCajaActual(user);
            if (cierre == null || cierre.FechaHoraInicio == null || cierre.UsuarioInicio == null) return false;
            if (venta.Sucursal == null || venta.Sucursal.idSucursal != idSucursalSesion) return false;
            if (venta.Vendedor == null || venta.Vendedor.Id != cierre.UsuarioInicio.Id) return false;

            DateTime inicio = cierre.FechaHoraInicio.Value;
            DateTime fin = cierre.FechaHoraCierre ?? DateTime.Now;
            return venta.FechaVenta >= inicio && venta.FechaVenta <= fin;
        }


        // Respuesta de "registro reservado" para los chequeos manuales de este controller (los de
        // acciones con id de venta directo usan [ProtegerRegistroReservado]).
        private IActionResult DenegarRegistroReservado()
        {
            return WebCore.Helpers.ProtegerRegistroReservadoFilter.Denegar(ControllerContext);
        }

        // ===== Saldo de cuenta corriente del cliente (2026-10-19) =====
        // El POS lo muestra debajo del cliente elegido y el ticket de la venta lo imprime si el cajero
        // lo acepta (ver docs/DECISIONS.md "Saldo del cliente en el POS y en el ticket"). Convencion
        // de signo: saldo negativo = el cliente debe; positivo = a favor. El servidor SIEMPRE recalcula:
        // el JS solo pide "incluir saldo", nunca manda montos.

        // Umbral en pesos hasta el cual el saldo no se informa (parametro editable por el admin).
        private decimal SaldoMinimoInformar()
        {
            return _param.GetDecimal(ParamKeys.SaldoMinimoInformar, Negocio.CalculoSaldoCliente.SaldoMinimoInformarPorDefecto);
        }

        // Saldo de `idPersona` que corresponde informar, o null si no hay nada que mostrar: persona
        // invalida, Consumidor Final, cuenta reservada para este usuario (misma regla que Finanzas),
        // sin movimientos, o saldo que no supera SaldoMinimoInformar. Si la venta ya registrada fue a
        // cta cte (`ventaEnCtaCte`), su Debito ya esta en el saldo: se saca con
        // `importeMovimientoVenta` para devolver el saldo ANTERIOR a la venta (el que va al ticket).
        //
        // Cobro junto con la venta (2026-10-21): `totalCobros` es lo que el cliente pago en esa operacion (el saldo
        // actual ya lo incluye, se le resta para volver al saldo anterior). Con cobros (o `ignorarUmbral`) el saldo
        // se informa aunque no supere el minimo: el pago es parte del ticket y el saldo con el que queda la cuenta,
        // por chico que sea (incluso 0), es lo que cierra el comprobante.
        private decimal? ObtenerSaldoInformable(int idPersona, bool ventaEnCtaCte = false, decimal importeMovimientoVenta = 0m,
            decimal totalCobros = 0m, bool ignorarUmbral = false)
        {
            if (idPersona <= 0 || idPersona == _param.GetInt(ParamKeys.IdConsumidorFinal, 0))
                return null;

            if (_ctaCteReservada.SaldoOculto(idPersona))
                return null;

            decimal? saldoActual = _oCtaCteN.obtenerSaldoPersona(idPersona);
            if (!saldoActual.HasValue)
                return null;

            decimal saldo = Negocio.CalculoSaldoCliente.Redondear(
                Negocio.CalculoSaldoCliente.SaldoPrevioVentaConCobros(saldoActual.Value, ventaEnCtaCte, importeMovimientoVenta, totalCobros));

            bool informar = ignorarUmbral || totalCobros > 0m || Negocio.CalculoSaldoCliente.SaldoSuperaUmbral(saldo, SaldoMinimoInformar());
            return informar ? saldo : (decimal?)null;
        }

        // Saldo anterior a `venta` (con signo) si corresponde ofrecerlo en su ticket; null si no.
        // `totalCobros`: lo cobrado junto con la venta (ver ObtenerSaldoInformable).
        private decimal? ObtenerSaldoPrevioParaTicket(Entidades.Venta venta, decimal totalCobros = 0m)
        {
            if (venta == null)
                return null;

            // Mismo importe con el que Negocio.Venta.crearMovCtaCteVenta genero el Debito (NO
            // TotalImporte: pueden diferir por redondeo). Pasa por double para no perder los
            // centavos de un float grande (Convert.ToDecimal(float) deja solo 7 cifras).
            decimal importeMovimiento = venta.LineasVenta != null && venta.LineasVenta.Count > 0
                ? Convert.ToDecimal((double)venta.getImporteVenta(venta))
                : 0m;

            return ObtenerSaldoInformable(venta.IdPersona, venta.EnCtaCte, importeMovimiento, totalCobros);
        }

        // Cobros que el cliente pago junto con `venta` (ids separados por coma que manda el POS, maximo 2: efectivo y
        // otro medio). El servidor NO confia en la lista: solo cuenta los cobros validos de ESTA venta: de la misma
        // persona, no eliminados, a favor del cliente (no pagos a proveedores) y asentados en la cta cte DESPUES de la
        // venta. El importe sale del movimiento de cta cte. Ante cualquier error se loguea y se devuelve lo que se
        // pudo validar (el ticket sale sin esos cobros: no puede impedir imprimir).
        private List<TicketSaldoLineas.Cobro> ObtenerCobrosParaTicket(Entidades.Venta venta, string idsCobro)
        {
            var cobros = new List<TicketSaldoLineas.Cobro>();
            if (venta == null || string.IsNullOrWhiteSpace(idsCobro))
                return cobros;

            try
            {
                var movVenta = _oCtaCteN.getMovCtaCteDeRegistro(Entidades.MovCtaCte.tablas.Ventas, venta.IdVenta);
                if (movVenta == null || movVenta.Id <= 0)
                    return cobros;

                var ids = idsCobro.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => int.TryParse(s, out int n) ? n : 0)
                    .Where(n => n > 0)
                    .Distinct()
                    .Take(2);

                foreach (int idPago in ids)
                {
                    var pago = _oCtaCteN.getPagoById(idPago);
                    if (pago == null || pago.Eliminado || pago.AProveedor)
                        continue;

                    int idPersonaPago = pago.Persona != null ? pago.Persona.idPersona : pago.IdPersona;
                    if (idPersonaPago != venta.IdPersona)
                        continue;

                    var movPago = _oCtaCteN.getMovCtaCteDeRegistro(Entidades.MovCtaCte.tablas.Pagos, idPago);
                    if (movPago == null || movPago.Id <= movVenta.Id)
                        continue;

                    cobros.Add(new TicketSaldoLineas.Cobro(pago.FormaPago, Negocio.CalculoSaldoCliente.Redondear(Convert.ToDecimal((double)movPago.Importe))));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudieron validar los cobros {IdsCobro} para el ticket de la venta {IdVenta}", idsCobro, venta.IdVenta);
            }

            return cobros;
        }

        // Saldo previo para el ticket que se esta imprimiendo, o null si no se pidio (`incluirSaldo`
        // false y sin cobros) o no corresponde. Con `cobros` (cobro junto con la venta) el saldo se incluye
        // siempre: el cajero ya lo eligio al cobrar. Si falla la consulta se loguea y el ticket sale sin saldo:
        // el saldo es un agregado y no puede impedir imprimir el comprobante de la venta.
        private decimal? SaldoPrevioParaImprimir(Entidades.Venta venta, bool incluirSaldo, IReadOnlyList<TicketSaldoLineas.Cobro> cobros = null)
        {
            bool hayCobros = cobros != null && cobros.Count > 0;
            if (!incluirSaldo && !hayCobros)
                return null;

            try
            {
                return ObtenerSaldoPrevioParaTicket(venta, hayCobros ? cobros.Sum(c => c.Importe) : 0m);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo calcular el saldo para imprimir el ticket de la venta {IdVenta}; se imprime sin saldo", venta?.IdVenta);
                return null;
            }
        }

        // GET: Ventas/SaldoCliente?idPersona=X[&idVentaEditar=Y]
        // Saldo para el renglon "Saldo" debajo del cliente elegido en el POS y para el "Total c/saldo"
        // debajo del total del carrito. `mostrar` = false cuando no hay nada que informar (ver
        // ObtenerSaldoInformable: Consumidor Final, cuenta reservada, saldo chico...). Ante un error
        // responde mostrar=false: el saldo es informativo y no debe trabar la venta.
        //
        // `saldoParaTotal` es el saldo (con signo) que se suma al total del carrito. Es el mismo `saldo`,
        // salvo al MODIFICAR una venta (`idVentaEditar`) del mismo cliente: si esa venta fue a cta cte,
        // su Debito ya esta en el saldo y el carrito trae su importe, asi que se usa el saldo ANTERIOR a
        // esa venta (mismo calculo que el ticket) para no contarla dos veces. `mostrarTotal` = false si
        // ese saldo no supera el minimo a informar (el POS entonces no muestra "Total c/saldo").
        [HttpGet]
        public IActionResult SaldoCliente(int idPersona, int idVentaEditar = 0)
        {
            try
            {
                decimal? saldo = ObtenerSaldoInformable(idPersona);
                decimal? saldoParaTotal = saldo;

                if (idVentaEditar > 0)
                {
                    var ventaEditada = _oVentaN.getVentaById(idVentaEditar);
                    if (ventaEditada != null && ventaEditada.IdPersona == idPersona)
                        saldoParaTotal = ObtenerSaldoPrevioParaTicket(ventaEditada);
                }

                return Json(new
                {
                    ok = true,
                    mostrar = saldo.HasValue,
                    saldo = saldo ?? 0m,
                    mostrarTotal = saldoParaTotal.HasValue,
                    saldoParaTotal = saldoParaTotal ?? 0m
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo obtener el saldo de cuenta corriente de la persona {IdPersona}", idPersona);
                return Json(new { ok = false, mostrar = false, saldo = 0m, mostrarTotal = false, saldoParaTotal = 0m });
            }
        }

        // GET: Ventas/SaldoParaTicket?id=ventaId
        // El post-venta del POS lo consulta antes de imprimir el ticket para saber si corresponde
        // preguntar si se incluye el saldo. `saldoPrevio` es el saldo ANTERIOR a esta venta, con signo.
        // `enCtaCte` dice si la venta se suma al saldo en el ticket (solo si fue a cuenta corriente);
        // si no, el ticket muestra unicamente el saldo anterior (2026-10-19).
        // `saldoActual` (2026-10-19) es el saldo del cliente TAL COMO QUEDO: el real de ahora, que ya incluye
        // esta venta si fue a cta cte. Lo muestra el aviso de "Venta completada"; mismas reglas de
        // informable que `saldoPrevio` (Consumidor Final, cuenta reservada, minimo a informar), evaluadas
        // por separado sobre cada saldo (`tieneSaldoActual`).
        //
        // `idsCobro` (2026-10-21): cobros que el cliente pago junto con la venta (ver ObtenerCobrosParaTicket). Con
        // cobros validos `saldoPrevio` ya es el anterior a TODA la operacion, el saldo se informa aunque sea chico
        // (o 0: cuenta saldada) y se devuelve `totalCobros` para la nota del post-venta.
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult SaldoParaTicket(int id, string idsCobro = "")
        {
            try
            {
                var venta = _oVentaN.getVentaById(id);
                if (venta == null || !PuedeVerComprobante(venta))
                    return Json(new { ok = false, tieneSaldo = false, saldoPrevio = 0m, enCtaCte = false, tieneSaldoActual = false, saldoActual = 0m, totalCobros = 0m });

                var cobros = ObtenerCobrosParaTicket(venta, idsCobro);
                decimal totalCobros = cobros.Sum(c => c.Importe);

                decimal? saldoPrevio = ObtenerSaldoPrevioParaTicket(venta, totalCobros);
                decimal? saldoActual = ObtenerSaldoInformable(venta.IdPersona, ignorarUmbral: totalCobros > 0m);
                return Json(new
                {
                    ok = true,
                    tieneSaldo = saldoPrevio.HasValue,
                    saldoPrevio = saldoPrevio ?? 0m,
                    enCtaCte = venta.EnCtaCte,
                    tieneSaldoActual = saldoActual.HasValue,
                    saldoActual = saldoActual ?? 0m,
                    totalCobros
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo obtener el saldo para el ticket de la venta {IdVenta}", id);
                return Json(new { ok = false, tieneSaldo = false, saldoPrevio = 0m, enCtaCte = false, tieneSaldoActual = false, saldoActual = 0m, totalCobros = 0m });
            }
        }

        // GET: Ventas/HistorialPreciosCliente
        // Historial de "ultimo precio por producto" de un cliente, sobre sus ultimas N ventas --
        // para el boton/atajo F8 del POS (2026-09-06, retomado -- ver docs/DECISIONS.md). Port
        // literal de Web/Controllers/VentasController.cs:978-1023. obtenerUltimosPreciosPorCliente
        // ya existe en Negocio/Venta.cs (compartido), no hubo que tocar la capa de negocio.
        // 2026-10-04 (ver docs/DECISIONS.md): ademas de las compras, el historial muestra los
        // presupuestos del cliente en solapas. `modo` = "venta" (default, POS de Ventas: copiar
        // precio) o "expendio" (POS de Expendio: agregar con precio nuevo). Un cliente SIN
        // presupuestos en modo venta recibe exactamente el partial de siempre, sin solapas.
        [HttpGet]
        public PartialViewResult HistorialPreciosCliente(int idPersona, int topVentas = 10, string modo = null)
        {
            var user = _usuarioActual;
            if (user == null)
            {
                ViewBag.HistorialPreciosError = "La sesión expiró. Recargá la página para continuar.";
                return PartialView("~/Views/Ventas/_HistorialPreciosClientePOS.cshtml", (List<WebCore.Models.HistorialPrecioProductoVm>)null);
            }

            var persona = _oPersonaN.findById(idPersona);
            if (persona == null || persona.IdPersona <= 0)
            {
                ViewBag.HistorialPreciosError = "No se encontró el cliente.";
                return PartialView("~/Views/Ventas/_HistorialPreciosClientePOS.cshtml", (List<WebCore.Models.HistorialPrecioProductoVm>)null);
            }

            // Las compras salen de las ventas del cliente: si es de cuenta corriente reservada, un usuario sin permiso no
            // las ve (revelarian ventas que no cargo el). Los presupuestos si se muestran, de cualquier cliente y a
            // cualquiera que use el POS (2026-12-22, ver docs/DECISIONS.md). En SQL Server no hay presupuestos.
            bool comprasReservadas = _ctaCteReservada.SaldoOculto(persona.IdPersona);
            if (comprasReservadas)
                ViewBag.HistorialPreciosError = "No tenés permiso para ver las compras de este cliente.";
            if (comprasReservadas && _presupuestoClienteRepo == null)
            {
                return PartialView("~/Views/Ventas/_HistorialPreciosClientePOS.cshtml", (List<WebCore.Models.HistorialPrecioProductoVm>)null);
            }

            bool esExpendio = string.Equals(modo, WebCore.Models.HistorialPreciosClienteVm.ModoExpendio, StringComparison.OrdinalIgnoreCase);

            // En Expendio lo usan tambien operadores de produccion SIN permiso de Ventas: las
            // compras reales del cliente solo se les muestran a quien podria verlas en Ventas
            // (admin o permiso NuevaVenta). Sin permiso, solo la solapa Presupuestos.
            bool mostrarCompras = !comprasReservadas && (!esExpendio
                || user.Admin
                || _oUsuarioN.tienePermiso(user, Entidades.Permisos.Venta.NuevaVenta, DateTime.Now, user.Id));

            var model = new List<WebCore.Models.HistorialPrecioProductoVm>();
            if (mostrarCompras)
            {
                DataTable dt = _oVentaN.obtenerUltimosPreciosPorCliente(idPersona, topVentas);
                if (dt != null)
                {
                    foreach (DataRow row in dt.Rows)
                    {
                        model.Add(new WebCore.Models.HistorialPrecioProductoVm
                        {
                            Codigo = row["codigo"] == DBNull.Value ? "" : Convert.ToString(row["codigo"]),
                            Producto = row["producto"] == DBNull.Value ? "" : Convert.ToString(row["producto"]),
                            PrecioKg = row["precioKg"] == DBNull.Value ? 0f : Convert.ToSingle(row["precioKg"]),
                            FechaVenta = row["fechaVenta"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(row["fechaVenta"])
                        });
                    }
                }
            }

            DateTime ahora = DateTime.Now;
            List<Negocio.PresupuestoCliente> presupuestos = ObtenerPresupuestosEvaluados(idPersona, ahora);

            // Camino de siempre: POS de Ventas y cliente sin presupuestos -> mismo partial y modelo de antes.
            if (!esExpendio && presupuestos.Count == 0)
                return PartialView("~/Views/Ventas/_HistorialPreciosClientePOS.cshtml", model);

            var vm = new WebCore.Models.HistorialPreciosClienteVm
            {
                Modo = esExpendio ? WebCore.Models.HistorialPreciosClienteVm.ModoExpendio : WebCore.Models.HistorialPreciosClienteVm.ModoVenta,
                Compras = model,
                MostrarCompras = mostrarCompras,
                Presupuestos = presupuestos,
                AbrirEnPresupuestos = comprasReservadas || Negocio.PresupuestosCliente.AbrirEnPresupuestos(presupuestos, ahora)
            };

            return PartialView(esExpendio
                ? "~/Views/Ventas/_HistorialPreciosClienteExpendio.cshtml"
                : "~/Views/Ventas/_HistorialPreciosClienteConPresupuestos.cshtml", vm);
        }

        // Presupuestos del cliente ya evaluados (vigente / futuro / caducado / reemplazado) con la
        // hora del servidor. Si la consulta falla (p. ej. migracion de expendios.idpersona sin
        // aplicar) se loguea y se devuelve vacio: el historial sigue mostrando las compras en vez
        // de romperse -- el cliente solo no ve sus presupuestos hasta que se corrija.
        private List<Negocio.PresupuestoCliente> ObtenerPresupuestosEvaluados(int idPersona, DateTime ahora)
        {
            var vacio = new List<Negocio.PresupuestoCliente>();
            if (_presupuestoClienteRepo == null) return vacio;

            try
            {
                List<Negocio.PresupuestoCliente> lista = Negocio.PresupuestosCliente.Armar(_presupuestoClienteRepo.obtenerPresupuestosPorCliente(idPersona));
                Negocio.PresupuestosCliente.Evaluar(lista, ahora);
                return lista;
            }
            catch (Exception ex)
            {
                Microsoft.Extensions.Logging.LoggerExtensions.LogError(_logger, ex, "No se pudieron leer los presupuestos del cliente {IdPersona} para el historial de precios.", idPersona);
                return vacio;
            }
        }

        private string ObtenerMotivoNoPuedeCambiarFormaPago(Entidades.Venta venta, Entidades.Usuario user = null, Entidades.CierreCaja cierre = null)
        {
            if (venta == null) return "Venta inválida.";
            user = user ?? _usuarioActual;
            // Misma sucursal que PuedeCambiarFormaPago: la de la sesion.
            int idSucursalSesion = _usuarioActual.IdSucursal;
            if (user == null || idSucursalSesion == 0) return "Sesión expirada.";

            if (TienePermisoAdministrativoSobreVenta(venta, user)) return "";

            cierre = cierre ?? ObtenerCierreCajaActual(user);
            if (cierre == null || cierre.FechaHoraInicio == null || cierre.UsuarioInicio == null) return "No tenés una caja abierta.";
            if (venta.Sucursal == null || venta.Sucursal.idSucursal != idSucursalSesion) return "La venta pertenece a otra sucursal.";
            if (venta.Vendedor == null || venta.Vendedor.Id != cierre.UsuarioInicio.Id) return "La venta no pertenece a tu cierre de caja actual.";

            DateTime inicio = cierre.FechaHoraInicio.Value;
            DateTime fin = cierre.FechaHoraCierre ?? DateTime.Now;
            if (venta.FechaVenta < inicio || venta.FechaVenta > fin)
                return "La venta quedó fuera del rango de tu cierre de caja actual.";

            return "No tenés permisos para cambiar la forma de pago.";
        }

        // Resuelve quien queda como creador/operador real de una operacion cuando el usuario
        // logueado es la cuenta compartida de sala de produccion: si hay un operador ya
        // autorizado en Session para este posInstanceId/modulo, se usa ese; para cualquier
        // usuario normal (EsUsuarioProduccion=false) devuelve el usuario de sesion sin cambios --
        // cero impacto en el comportamiento fuera de la sala de produccion.
        private Entidades.Usuario ResolverOperadorPOS(string posInstanceId, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;
            return ObtenerOperadorPOS(posInstanceId) ?? usuarioSesion;
        }

        private Entidades.Usuario ResolverOperadorModulo(string modulo, Entidades.Usuario usuarioSesion)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;
            return ObtenerOperadorModulo(modulo) ?? usuarioSesion;
        }

        // Claves de Session (ASP.NET Core ISession solo guarda string/byte[] -- se serializa el
        // Entidades.Usuario resuelto a JSON, a diferencia del clasico que guardaba el objeto tal
        // cual en HttpSessionStateBase). Mismo criterio de nombres de clave que
        // Web/Helpers/PermisosHelper.cs (ClaveSessionOperadorPOS/ClaveSessionOperadorModulo).
        private static string ClaveSessionOperadorPOS(string posInstanceId) => "OperadorPOS_" + (posInstanceId ?? "");
        private static string ClaveSessionOperadorModulo(string modulo) => "OperadorModulo_" + (modulo ?? "");

        // Item 7 (2026-09-11, ver docs/DECISIONS.md "gate de caja abierta"): clave de Session para
        // el "acepto operar sin caja" explicito -- por operador (Id de usuario), NO por
        // posInstanceId. Bug real encontrado verificando este mismo batch: POS() genera un
        // posInstanceId nuevo (Guid.NewGuid()) en CADA GET sin ese parametro explicito en la URL
        // (ver linea ~2070) -- un simple location.reload() tras tildar el checkbox (mismo patron
        // que window.abrirCaja ya usa) cae en una instancia distinta, y la clave de Session nunca
        // volvia a matchear. La caja real tampoco esta scopeada por posInstanceId (es por operador
        // + sucursal) -- este bypass sigue el mismo criterio.
        private static string ClaveSessionBypassCaja(int idOperador) => "BypassCajaPOS_" + idOperador;

        // ASP.NET Core Session solo manda el Set-Cookie de sesion al browser la PRIMERA VEZ que
        // se escribe algo -- leer HttpContext.Session.Id antes de eso devuelve un id "fantasma"
        // que cambia en cada request (nunca persiste), lo que rompe por completo el rate-limit
        // por sesion (cada intento fallido cae en una key distinta, nunca acumula). Bug real
        // encontrado en la verificacion de este mismo batch: 4 intentos con clave incorrecta NO
        // bloqueaban el 5to. Fix: forzar un primer write (idempotente) antes de leer el Id.
        private string ObtenerSessionIdEstable()
        {
            if (string.IsNullOrEmpty(HttpContext.Session.GetString("_estable")))
                HttpContext.Session.SetString("_estable", "1");
            return HttpContext.Session.Id;
        }

        private void RegistrarOperadorPOS(string posInstanceId, Entidades.Usuario operador)
        {
            HttpContext.Session.SetString(ClaveSessionOperadorPOS(posInstanceId), System.Text.Json.JsonSerializer.Serialize(operador));
        }

        private Entidades.Usuario ObtenerOperadorPOS(string posInstanceId)
        {
            var json = HttpContext.Session.GetString(ClaveSessionOperadorPOS(posInstanceId));
            return string.IsNullOrEmpty(json) ? null : System.Text.Json.JsonSerializer.Deserialize<Entidades.Usuario>(json);
        }

        private void LimpiarOperadorPOS(string posInstanceId)
        {
            HttpContext.Session.Remove(ClaveSessionOperadorPOS(posInstanceId));
        }

        // "Duplicar POS" con la cuenta de produccion (2026-11-14): el duplicado nace con un posInstanceId nuevo y, sin esto,
        // volveria a pedir la identificacion del operario. Si el original (originalInstanceId, que pos-multi-instance.js manda en
        // la URL del duplicado) ya tiene operador autorizado en ESTA sesion, el duplicado lo hereda. No hereda autorizaciones
        // provisorias (siguen por pestana) y, si el duplicado ya tiene operador propio o el original no tiene, no hace nada.
        private void HeredarOperadorDelOriginalPOS(string modoPos, string posInstanceIdDuplicado, string originalInstanceId)
        {
            if (!string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase)) return;
            if (string.IsNullOrWhiteSpace(originalInstanceId)) return;
            string idOriginal = originalInstanceId.Trim();
            if (string.Equals(idOriginal, posInstanceIdDuplicado, StringComparison.Ordinal)) return;
            if (ObtenerOperadorPOS(posInstanceIdDuplicado) != null) return;

            var operadorOriginal = ObtenerOperadorPOS(idOriginal);
            if (operadorOriginal != null) RegistrarOperadorPOS(posInstanceIdDuplicado, operadorOriginal);
        }

        private bool TieneBypassCajaActivo(int idOperador)
        {
            return HttpContext.Session.GetString(ClaveSessionBypassCaja(idOperador)) == "1";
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

        // Tiene acceso al POS quien tiene activo AL MENOS UNO de los permisos "POS - ..." (Ctas.Ctes Persona,
        // Bonificacion, Ultimas Ventas, Ultimas 5 Ventas Cliente); con ninguno activo no (docs/DECISIONS.md,
        // 2026-11-02 "POS: permisos por funcion"). "Activo" = dias ver o dias editar >= 0 (tienePermiso, ver y
        // editar). Admin siempre. Cada permiso despues habilita solo su funcion.
        private bool TieneAlgunPermisoPOS(Entidades.Usuario operador)
        {
            return WebCore.Helpers.PermisosAcciones.TieneAlgunPermisoPos(_oUsuarioN, operador);
        }

        // Facturar, notas de credito y cerrar sin facturar (2026-12-21): quien puede vender. null = puede. Con la cuenta
        // compartida de produccion decide el operador de la pestana del POS (posInstanceId, lo manda factura-electronica.js)
        // o, fuera del POS, el identificado en Ventas; sin ninguno, los permisos de la cuenta compartida.
        private string MotivoSinPermisoFacturar(string posInstanceId)
        {
            var user = _usuarioActual;
            var operador = user != null && user.EsUsuarioProduccion
                ? ObtenerOperadorPOS(posInstanceId) ?? ObtenerOperadorModulo("Ventas") ?? user
                : user;
            return WebCore.Helpers.PermisosAcciones.PuedeFacturar(_oUsuarioN, operador)
                ? null
                : WebCore.Helpers.PermisosAcciones.MensajeFacturar;
        }

        // ===== Autorizacion provisoria de otro usuario (2026-11-03, ver docs/DECISIONS.md "POS: autorizacion provisoria
        // de otro usuario") =====
        // Cuando el operador NO tiene un permiso, otro usuario que si lo tiene puede autorizarle esa accion con su usuario
        // y clave (AutorizarAccionPOS) hasta que se cierre la ventana de la accion. Solo se mira DESPUES de que el chequeo
        // del propio operador fallo: con el permiso, nada de esto interviene.

        private Contratos.IAutorizacionPosRepository CrearAutorizacionPosRepo() =>
            WebCore.Infrastructure.NegocioFactory.CrearAutorizacionPosRepository(_empresa);

        // Quien autorizo esa accion en esa pestana (vigente y con el permiso al dia), o null.
        private Entidades.Usuario AutorizanteVigente(string posInstanceId, string accion, int idRegistro = 0) =>
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Autorizante(HttpContext.Session, _oUsuarioN, posInstanceId, accion, idRegistro);

        // Rechazo que ademas le dice al cliente que puede pedir la autorizacion de otro usuario (campos extra del JSON:
        // el resto de la respuesta es el de siempre).
        private object RechazoConAutorizacion(string msg, string accion, int idRegistro = 0) =>
            new { ok = false, msg, requiereAutorizacion = true, accion, idRegistro };

        // "POS - Bonificacion": bonificar precios en la venta (a mano o por porcentaje a todo el carrito).
        private bool PuedeBonificarPOS(Entidades.Usuario operador)
        {
            return operador != null && _oUsuarioN.tienePermiso(operador, Entidades.Permisos.Venta.Bonificar, DateTime.Today, -1);
        }

        // Con el permiso del operador o con la autorizacion de otro usuario para esa pestana.
        private bool PuedeBonificarPOS(Entidades.Usuario operador, string posInstanceId) =>
            PuedeBonificarPOS(operador) || AutorizanteVigente(posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionBonificar) != null;

        // Modificar una venta con la autorizacion de otro usuario: la venta tiene que seguir siendo de la caja abierta del
        // operador, desde su inicio, y los dias editar son los de quien autoriza. Un administrador no tiene limites.
        private bool VentaAutorizadaParaModificar(Entidades.Venta venta, Entidades.Usuario autorizante, Entidades.Usuario operador, Entidades.CierreCaja cierreOperador)
        {
            if (venta == null || autorizante == null) return false;
            if (autorizante.Admin) return true;

            return VentaPerteneceAlCierreActual(venta, cierreOperador)
                && _oUsuarioN.tienePermiso(autorizante, Entidades.Permisos.Venta.UltimaVenta, venta.FechaVenta, autorizante.Id);
        }

        // PuedeModificarUltimaVenta, o la autorizacion vigente de otro usuario para ESTA venta.
        private bool PuedeModificarVentaOAutorizada(Entidades.Venta venta, Entidades.Usuario operador, Entidades.CierreCaja cierre, string posInstanceId)
        {
            if (PuedeModificarUltimaVenta(venta, operador, cierre)) return true;
            if (venta == null) return false;

            var autorizante = AutorizanteVigente(posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta);
            return VentaAutorizadaParaModificar(venta, autorizante, operador, cierre ?? ObtenerCierreCajaActual(operador));
        }

        // Cambiar la fecha de una venta: PuedeEditarFechaVenta del operador, o la autorizacion de otro usuario (sus dias
        // editar). El piso de la apertura de caja lo pone FechaVentaDentroDeVentanaPermitida en el llamador.
        private bool PuedeEditarFechaVentaOAutorizada(Entidades.Venta venta, DateTime fecha, Entidades.Usuario operador, string posInstanceId)
        {
            if (PuedeEditarFechaVenta(venta, fecha, operador)) return true;
            if (venta == null) return false;

            var autorizante = AutorizanteVigente(posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta);
            return autorizante != null && (autorizante.Admin
                || _oUsuarioN.tienePermiso(autorizante, Entidades.Permisos.Venta.UltimaVenta, fecha, autorizante.Id));
        }

        // Fecha mas antigua a la que el POS en modo edicion deja llevar la venta (2026-12-03, ver docs/DECISIONS.md "Fecha al
        // modificar una venta"). Espeja PuedeEditarFechaVentaOAutorizada para validar en el navegador lo mismo que despues
        // valida ModificarVenta: null = sin limite hacia atras (admin, o autorizado por un admin); si no, hoy menos los dias
        // editar de "POS - Ultimas Ventas" del operador o, si el operador no lo tiene, del usuario que lo autorizo. Si
        // ninguno alcanza, la fecha original de la venta (no la puede llevar mas atras). Solo UX: el control real es el del
        // servidor.
        private DateTime? FechaMinimaEdicionVenta(Entidades.Venta venta, Entidades.Usuario operador, string posInstanceId)
        {
            if (operador != null && operador.Admin) return null;

            int vendedorId = venta.Vendedor != null ? venta.Vendedor.Id : -1;
            DateTime? minima = Negocio.FechaVentaModificada.FechaMinimaPorPermiso(
                operador, Entidades.Permisos.Venta.UltimaVenta, vendedorId, DateTime.Today);
            if (minima.HasValue) return minima;

            var autorizante = AutorizanteVigente(posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta);
            if (autorizante != null)
            {
                if (autorizante.Admin) return null;
                minima = Negocio.FechaVentaModificada.FechaMinimaPorPermiso(
                    autorizante, Entidades.Permisos.Venta.UltimaVenta, autorizante.Id, DateTime.Today);
                if (minima.HasValue) return minima;
            }

            // Al minuto: el campo del POS no maneja segundos y, con los segundos de la base, la fecha original misma
            // quedaria por debajo del piso.
            var original = venta.FechaVenta;
            return new DateTime(original.Year, original.Month, original.Day, original.Hour, original.Minute, 0);
        }

        // Aviso en la caja ABIERTA del vendedor de la venta cuando el cambio de fecha la saca de esa caja (fecha nueva anterior
        // a la apertura) o la mete (2026-12-03, ver docs/DECISIONS.md "Fecha al modificar una venta"): la venta pertenece a la
        // caja por rango de fechas, asi que el total de ventas de la caja cambia y el encargado tiene que saberlo. Lo hace
        // cualquiera (admin incluido). Las cajas YA CERRADAS tienen su aviso aparte (CajaCerradaServicio). Solo Postgres (en
        // SQL Server SoportaAuditoriaCierre = false y no queda registro). Se llama despues de guardar, fuera de la transaccion
        // de la venta: si falla solo se loguea, la venta ya quedo guardada.
        private void RegistrarCambioFechaEnCajaAbierta(Entidades.Venta venta, int idDueno, int idSucursal, DateTime fechaOriginal,
            Entidades.Usuario operador, double importeAnterior, double importeNuevo)
        {
            if (!_oCierreN.SoportaAuditoriaCierre || idDueno <= 0 || idSucursal <= 0) return;

            try
            {
                var cajaAbierta = _oCierreN.CajaAbiertaDelVendedor(idSucursal, new Entidades.Usuario { Id = idDueno });
                if (cajaAbierta == null || !cajaAbierta.FechaHoraInicio.HasValue) return;
                if (!Negocio.FechaVentaModificada.CambiaDeCajaAbierta(cajaAbierta.FechaHoraInicio, fechaOriginal, venta.FechaVenta)) return;

                _oCierreN.registrarAuditoriaCierre(new Entidades.AuditoriaCierreCaja
                {
                    IdCierreCaja = cajaAbierta.Id,
                    Tipo = Entidades.AuditoriaCierreCaja.TipoCambioFecha,
                    Origen = Entidades.AuditoriaCierreCaja.OrigenVenta,
                    IdOrigen = venta.IdVenta,
                    Accion = Entidades.AuditoriaCierreCaja.AccionModificacion,
                    IdUsuario = operador?.Id ?? 0,
                    Usuario = operador?.Nombre,
                    ImporteAnterior = importeAnterior,
                    ImporteNuevo = importeNuevo,
                    Detalle = Negocio.FechaVentaModificada.DetalleCambioFecha(fechaOriginal, venta.FechaVenta, cajaAbierta.FechaHoraInicio.Value)
                });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo registrar el cambio de fecha de la venta " + venta.IdVenta +
                    " en la caja abierta del vendedor " + idDueno + ": " + ex.Message);
            }
        }

        // Autoriza una accion del POS con el usuario y la clave de OTRO usuario que tenga el permiso. La accion vale hasta
        // que se cierre la ventana que la usa (RevocarAccionPOS / guardado / cierre del POS) y deja constancia en la
        // auditoria. Mismo limitador por sesion que el resto de los pasos de autorizacion del POS.
        [HttpPost]
        [ValidateAntiForgeryToken]
        // enExpendio lo manda el punto de expendio: acepta a quien solo puede cambiar precios ahi. No es confiable ni hace
        // falta: cada pantalla vuelve a mirar el permiso del autorizante con su propia regla al usar la autorizacion.
        public JsonResult AutorizarAccionPOS(int idUsuario, string clave, string posInstanceId, string accion, int idRegistro = 0, bool enExpendio = false)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            const string mensajeGenerico = "Usuario o contraseña incorrectos.";

            if (!Negocio.AutorizacionesProvisoriasPos.EsAccionValida(accion) || string.IsNullOrWhiteSpace(posInstanceId)
                || idUsuario <= 0 || string.IsNullOrWhiteSpace(clave))
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));
            }

            // El operador de la pestana es a quien se autoriza: con la cuenta de produccion tiene que seguir autorizado.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
                return Json(new { ok = false, msg = "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario." });
            var operador = ResolverOperadorPOS(posInstanceId, _usuarioActual);

            var candidato = _oUsuarioN.getUsuarioById(idUsuario);
            if (candidato == null || !candidato.Activo)
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            var autorizante = _oUsuarioN.ValidarUsuarioWeb(candidato.User, clave);
            if (autorizante == null || !autorizante.Activo)
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(mensajeGenerico));

            // Clave correcta: se dice por que no sirve (quien esta en la pantalla ya probo ser esa persona con su clave).
            // Sigue contando como intento fallido.
            string nombre = string.IsNullOrWhiteSpace(autorizante.Nombre) ? "Ese usuario" : autorizante.Nombre;
            if (autorizante.Id == operador.Id)
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson("Tiene que autorizar otro usuario, no el mismo operador."));

            if (!WebCore.Helpers.AutorizacionProvisoriaPosHelper.TienePermiso(_oUsuarioN, autorizante, accion, enExpendio))
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(nombre + " tampoco tiene permiso para esta acción. Elegí a un usuario que lo tenga."));

            if (accion == Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta && idRegistro > 0)
            {
                var venta = _oVentaN.getVentaById(idRegistro);
                if (venta == null)
                    return Json(new { ok = false, msg = "La venta no existe." });

                if (!VentaAutorizadaParaModificar(venta, autorizante, operador, ObtenerCierreCajaActual(operador)))
                    return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson(
                        nombre + " no puede autorizar esta venta: tiene que ser de la caja abierta del operador y estar dentro de los días que permite su permiso."));
            }

            try
            {
                WebCore.Helpers.AutorizacionProvisoriaPosHelper.Registrar(
                    HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, accion, idRegistro,
                    operador.Id, autorizante.Id, _usuarioActual.Id);
            }
            catch (Exception ex)
            {
                // Falla cerrado: sin constancia en la auditoria no se autoriza.
                _logger.LogError(ex, "No se pudo registrar la autorizacion POS {Accion} de {Autorizante} para {Operador}", accion, autorizante.Id, operador.Id);
                return Json(new { ok = false, msg = "No se pudo registrar la autorización. Intentá de nuevo o avisá al administrador." });
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            return Json(new { ok = true, nombre = autorizante.Nombre });
        }

        // Fin de una autorizacion: el cliente lo llama al cerrar la ventana de la accion (puede ser con sendBeacon, por eso
        // sin antiforgery: solo quita, nunca habilita). idRegistro < 0 = cualquier registro de esa accion.
        [HttpPost]
        public JsonResult RevocarAccionPOS(string posInstanceId, string accion, int idRegistro = -1)
        {
            if (!Negocio.AutorizacionesProvisoriasPos.EsAccionValida(accion))
                return Json(new { ok = false });

            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(
                HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, accion,
                idRegistro >= 0 ? idRegistro : (int?)null, "cerrado");
            return Json(new { ok = true });
        }

        // ===== Cargas desde el POS (2026-11-18, ver docs/DECISIONS.md "Cargas desde el POS") =====
        // El cajero abre desde la barra del POS una carga de Stock (ingreso, egreso, pesaje, ajuste), Movimientos o Elaborados
        // (nuevo, ingreso rapido) dentro de un modal con un iframe. Este endpoint valida el permiso y devuelve la URL de la
        // pantalla: si el operador no lo tiene, 403 con los encabezados que le permiten pedir la autorizacion de otro usuario
        // (pos-autorizacion.js). El chequeo es el mismo que hace la pantalla destino (usuario de sesion); aca solo se adelanta
        // para no abrir un iframe que termine en un redirect. El cliente manda solo la clave del catalogo, nunca una URL.
        //
        // Con id > 0 abre un registro YA cargado (el ojo de la lista "Cargado desde que abriste la caja", 2026-11-19): la pantalla real
        // del registro, en solo lectura y con su boton Modificar. Se permite si el registro es propio de la caja del operador
        // (CargasPosPropias); si no, 403. "tipo" es el de la lista (ingreso, egreso, pesaje, ajuste, cierre, movimiento, elaborado,
        // rapido, desarme); el cliente nunca manda una URL.
        [HttpGet]
        public IActionResult AbrirCargaPOS(string tipo, string posInstanceId, int id = 0)
        {
            if (id > 0) return AbrirRegistroCargaPOS(tipo, posInstanceId, id);

            var carga = WebCore.Helpers.CargasPosCatalogo.Buscar(tipo);
            if (carga == null || string.IsNullOrWhiteSpace(posInstanceId))
                return BadRequest("Tipo de carga inválido.");

            var user = _usuarioActual;
            if (user == null) return Unauthorized();

            // Cuenta de produccion sin operador en Session (vencio): la pantalla destino pediria elegir quien opera dentro del iframe.
            if (user.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
                return StatusCode(403, "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.");

            var operador = ResolverOperadorPOS(posInstanceId, user);

            bool puede = carga.SoloAdmin ? user.Admin : _oUsuarioN.tienePermiso(user, carga.Permiso, DateTime.Now, user.Id);
            if (!puede && AutorizanteVigente(posInstanceId, carga.Accion) == null)
            {
                // El cuerpo es el aviso; el encabezado le dice al POS que se puede pedir la autorizacion de otro usuario.
                Response.Headers["X-Pos-Autorizacion"] = carga.Accion;
                Response.Headers["X-Pos-Autorizacion-Id"] = "0";
                return StatusCode(403, carga.SoloAdmin
                    ? "El " + carga.Titulo.ToLowerInvariant() + " es solo para administradores."
                    : "No tenés permiso para " + carga.Titulo.ToLowerInvariant() + ".");
            }

            // idUsuarioCreador evita la pantalla "Quien opera" con la cuenta de produccion; con un usuario comun es el mismo.
            string url = Url.Action(carga.Action, carga.Controller,
                new { tipoCompra = carga.TipoCompra, idUsuarioCreador = operador.Id, posInstanceId }) ?? "";
            return Json(new { ok = true, tipo = carga.Tipo, titulo = carga.Titulo, accion = carga.Accion, url });
        }

        private IActionResult AbrirRegistroCargaPOS(string tipo, string posInstanceId, int id)
        {
            string tipoLimpio = (tipo ?? "").Trim();
            string origen = WebCore.Helpers.CargasPosPropias.OrigenDe(tipoLimpio);
            if (origen == null || string.IsNullOrWhiteSpace(posInstanceId))
                return BadRequest("Tipo de carga inválido.");

            var user = _usuarioActual;
            if (user == null) return Unauthorized();

            if (user.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
                return StatusCode(403, "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.");

            var operador = ResolverOperadorPOS(posInstanceId, user);

            // El ajuste de stock es solo de administradores (StockController): la regla "propio de la caja" no lo habilita.
            if (tipoLimpio == "ajuste" && !user.Admin)
                return StatusCode(403, "El ajuste de stock es solo para administradores.");

            // Regla "propio de la caja": lo cargo este operador desde que abrio su caja (o desde hoy con "operar sin caja").
            var cierre = ObtenerCierreCajaActual(operador);
            DateTime desde = WebCore.Helpers.CargasPosPropias.CalcularDesde(cierre?.FechaHoraInicio, DateTime.Now, out _);
            var repo = WebCore.Infrastructure.NegocioFactory.CrearCargasPosRepository(_empresa);
            if (repo == null || !repo.EsCargaPropia(origen, id, operador.Id, desde))
                return StatusCode(403, "Ese registro no es de tu caja.");

            string url = tipoLimpio switch
            {
                "movimiento" => Url.Action("Editar", "Movimientos", new { id, idUsuarioCreador = operador.Id, posInstanceId }),
                "elaborado" => Url.Action("Carga", "Elaborados", new { id, idUsuarioCreador = operador.Id, posInstanceId }),
                "rapido" or "desarme" => Url.Action("EditarIngresoRapido", "Elaborados",
                    new { id, esDesarme = tipoLimpio == "desarme", idUsuarioCreador = operador.Id, posInstanceId }),
                _ => Url.Action("Editar", "Stock", new { id, idUsuarioCreador = operador.Id, posInstanceId })
            } ?? "";

            return Json(new
            {
                ok = true,
                tipo = tipoLimpio,
                titulo = WebCore.Helpers.CargasPosPropias.TituloDe(tipoLimpio) + " #" + id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                accion = "",
                url
            });
        }

        // Lo que el operador cargo desde que abrio su caja en Stock, Movimientos y Elaborados (2026-11-18): el menu "Cargas" del POS lo
        // muestra para que no cargue dos veces lo mismo. Las cargas se identifican por creadopor + creado (hora de ALTA, no la fecha
        // del registro que se puede tipear). Con "operar sin caja" no hay apertura: se muestra lo de hoy. Con SQL Server no hay lista.
        // El detalle de cada fila (ojo) abre los parciales de solo lectura que ya usan los listados.
        [HttpGet]
        public IActionResult CargasDesdeAperturaPOS(string posInstanceId)
        {
            if (string.IsNullOrWhiteSpace(posInstanceId)) return BadRequest("Falta la pestaña del POS.");

            var user = _usuarioActual;
            if (user == null) return Unauthorized();

            if (user.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
                return StatusCode(403, "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.");

            var operador = ResolverOperadorPOS(posInstanceId, user);
            var cierre = ObtenerCierreCajaActual(operador);

            // Margen y "operar sin caja" en un solo lugar (CargasPosPropias), el mismo que usa la regla "propio de la caja".
            DateTime desde = WebCore.Helpers.CargasPosPropias.CalcularDesde(cierre?.FechaHoraInicio, DateTime.Now, out bool conCaja);
            string titulo = conCaja ? "Cargado desde que abriste la caja" : "Cargado hoy";
            string desdeTexto = conCaja
                ? cierre!.FechaHoraInicio!.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                : "";

            var repo = WebCore.Infrastructure.NegocioFactory.CrearCargasPosRepository(_empresa);
            var items = new List<object>();
            if (repo != null)
            {
                var conFecha = new List<(DateTime Creado, object Item)>();
                var tabla = repo.ListarCargasDesde(operador.Id, desde, 30);
                var es = new System.Globalization.CultureInfo("es-AR");
                string Kg(object valor) => Convert.ToDecimal(valor, System.Globalization.CultureInfo.InvariantCulture).ToString("N3", es) + " kg";
                string Cant(object valor, string singular, string plural)
                {
                    long n = Convert.ToInt64(valor, System.Globalization.CultureInfo.InvariantCulture);
                    return n + " " + (n == 1 ? singular : plural);
                }

                foreach (System.Data.DataRow fila in tabla.Rows)
                {
                    string origen = Convert.ToString(fila["origen"]) ?? "";
                    string subtipo = Convert.ToString(fila["subtipo"]) ?? "";
                    int id = Convert.ToInt32(fila["id"]);
                    DateTime creado = Convert.ToDateTime(fila["creado"]);
                    string detalle = Convert.ToString(fila["detalle"]) ?? "";

                    string tipo;
                    string tituloItem;
                    string resumen;
                    if (origen == "stock")
                    {
                        (tipo, tituloItem) = subtipo switch
                        {
                            "Ingreso Stock" => ("ingreso", "Ingreso de stock"),
                            "Egreso Stock" => ("egreso", "Egreso de stock"),
                            "Pesaje Cortes" => ("pesaje", "Pesaje de cortes"),
                            "Ajuste Stock" => ("ajuste", "Ajuste de stock"),
                            _ => ("cierre", "Cierre de stock")
                        };
                        resumen = Cant(fila["lineas"], "producto", "productos") + " · " + Kg(fila["kg"]);
                    }
                    else if (origen == "movimiento")
                    {
                        tipo = "movimiento";
                        tituloItem = "Movimiento";
                        resumen = (detalle != "" ? "A " + detalle + " · " : "") + Cant(fila["lineas"], "producto", "productos") + " · " + Kg(fila["kg"]);
                    }
                    else
                    {
                        (tipo, tituloItem) = subtipo switch
                        {
                            "rapido" => ("rapido", "Ingreso rápido de elaborado"),
                            "desarme" => ("desarme", "Desarme de elaborado"),
                            _ => ("elaborado", "Nuevo elaborado")
                        };
                        resumen = (detalle != "" ? detalle + " · " : "") + Cant(fila["lineas"], "ingrediente", "ingredientes") + " · " + Kg(fila["kg"]);
                    }

                    // Hoy solo la hora; una carga de otro dia (con "operar sin caja" no pasa, con una caja abierta de varios dias si) lleva la fecha.
                    string hora = creado.Date == DateTime.Today
                        ? creado.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
                        : creado.ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture);

                    // kg (numero, suma de |kg| de las lineas) lo usa pos-trabajos.js para avisar de un posible duplicado SOLO si la carga nueva
                    // tiene la misma cantidad (2026-11-19); "resumen" es el mismo dato como texto.
                    decimal kg = Convert.ToDecimal(fila["kg"], System.Globalization.CultureInfo.InvariantCulture);
                    conFecha.Add((creado, new { tipo, titulo = tituloItem, id, creado, hora, resumen, kg }));
                }

                items = conFecha.OrderByDescending(x => x.Creado).Select(x => x.Item).ToList();
            }

            return Json(new { ok = true, titulo, desde = desdeTexto, items });
        }

        private static string ClaveBonificacion(long codigo, float bonificacion) =>
            codigo.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|"
            + Math.Round(bonificacion, 2).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

        // El servidor tambien exige "POS - Bonificacion" (no alcanza con ocultar el boton): una llamada directa a
        // FinalizarVenta/ModificarVenta con bonificaciones o recargos de linea se rechaza sin el permiso. Al modificar una
        // venta ya guardada se aceptan las bonificaciones que la venta ya tenia (codigo + porcentaje), para que quien no
        // puede bonificar pueda igual corregir otra cosa de una venta bonificada. null = permitido, si no el mensaje.
        // Tambien se acepta sin permiso el precio de un presupuesto vigente del cliente de la venta (pedido del usuario,
        // 2026-12-23): solo ese precio, para ese producto. A consumidor final no se le aplican presupuestos.
        private string ValidarBonificacionesDelRequest(FinalizarVentaRequest request, Entidades.Usuario operador, IEnumerable<Entidades.LineaVenta> lineasOriginales = null)
        {
            if (request?.LineasVenta == null || PuedeBonificarPOS(operador, request.PosInstanceId)) return null;

            var yaExistentes = new HashSet<string>(
                (lineasOriginales ?? Enumerable.Empty<Entidades.LineaVenta>())
                    .Where(l => l.Corte != null)
                    .Select(l => ClaveBonificacion(l.Corte.codigo, l.Bonificacion)));

            List<Negocio.PresupuestoCliente> presupuestos = null;
            foreach (var linea in request.LineasVenta)
            {
                if (Math.Abs(linea.Bonificacion) < 0.005f) continue;
                if (yaExistentes.Contains(ClaveBonificacion(linea.Codigo, linea.Bonificacion))) continue;

                presupuestos ??= PresupuestosParaVenta(request.IdPersona);
                // Mismo producto que resuelve ConstruirLineasVentaDesdeRequest: por codigo, no por el id del navegador.
                var corte = presupuestos.Count == 0 ? null
                    : _oCorteN.findCorteByCodigoEmpresa(linea.Codigo, _usuarioActual.IdEmpresa, false);
                if (corte == null || !Negocio.PresupuestosCliente.PreciosAplicables(presupuestos, corte.IdCorte)
                        .Any(p => WebCore.Helpers.PrecioExpendio.Iguales(linea.PrecioKg, p)))
                    return "No tiene permiso para bonificar (POS - Bonificación).";
            }

            return null;
        }

        private List<Negocio.PresupuestoCliente> PresupuestosParaVenta(int idPersona) =>
            idPersona <= 0 || idPersona == _oPersonaN.getConsumidorFinal()?.IdPersona
                ? new List<Negocio.PresupuestoCliente>()
                : ObtenerPresupuestosEvaluados(idPersona, DateTime.Now);

        private const string MensajeSinPermisosPOS = " no tiene permisos de POS. Elegí a un usuario que los tenga.";

        // Valida usuario+clave de un empleado real (nunca la cuenta compartida) y, si tiene
        // algun permiso POS (TieneAlgunPermisoPOS), lo deja registrado como operador de este posInstanceId. Rate-limit
        // por sesion (no por usuario/IP): los intentos son totales para esta pestaña de POS, sin
        // importar a que usuario del combo se le probo la contraseña.
        private JsonResult ValidarOperadorPOS(int idUsuario, string clave, string posInstanceId, bool exigirPermisoOperador = true)
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            const string mensajeGenerico = "Usuario o contraseña incorrectos.";

            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(clave) || string.IsNullOrWhiteSpace(posInstanceId))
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

            // Clave correcta pero sin el permiso: se dice por que (quien esta en la pantalla ya probo ser esa
            // persona con su clave, asi que no se filtra nada nuevo). Sigue contando como intento fallido, mismo
            // criterio que CajasController.AutorizarAccionCierre (ver docs/DECISIONS.md, 2026-11-02).
            if (exigirPermisoOperador && !TieneAlgunPermisoPOS(validado))
            {
                string nombre = string.IsNullOrWhiteSpace(validado.Nombre) ? "Ese usuario" : validado.Nombre;
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId)
                    .ComoRespuestaJson(nombre + MensajeSinPermisosPOS));
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            // Un operador nuevo en la pestana (entrar o "Cambiar operario") no hereda lo que otro usuario le autorizo al
            // anterior: terminan las autorizaciones provisorias de esa pestana (2026-11-03).
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, null, null, "cerrado");
            RegistrarOperadorPOS(posInstanceId, validado);
            return Json(new { ok = true, nombre = validado.Nombre });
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

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperadorPOS(int idUsuario, string clave, string posInstanceId)
        {
            return ValidarOperadorPOS(idUsuario, clave, posInstanceId);
        }

        [HttpPost]
        public JsonResult CerrarOperadorPOS(string posInstanceId)
        {
            LimpiarOperadorPOS(posInstanceId);
            // Al cerrar el POS terminan tambien las autorizaciones provisorias de esa pestana (2026-11-03).
            WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(HttpContext.Session, CrearAutorizacionPosRepo(), posInstanceId, null, null, "cerrado");
            return Json(new { ok = true });
        }

        // Bloqueo por inactividad del POS (2026-10-15, ver docs/DECISIONS.md "Bloqueo por inactividad"):
        // desbloquea con la clave del VENDEDOR ACTIVO de esta pestana -- el operador autorizado si la
        // cuenta de la cookie es de produccion, o el usuario logueado en cualquier otro caso. El vendedor
        // se resuelve aca, en el servidor (nunca viene del cliente), y la clave tiene que ser SUYA: la
        // de otro usuario, aunque sea valida, no desbloquea. Comparte el rate-limit por sesion del
        // step-up de operador (3 intentos / 5 min). validarCaja=true (Ventas): ademas informa si el
        // vendedor sigue con caja abierta, para que el cliente recargue y rija el gate de caja normal si
        // alguien se la cerro mientras estaba bloqueado.
        //
        // Operador vencido (2026-10-21): la Session del servidor puede perder al operador mientras el POS esta
        // bloqueado (vence a los 20 min sin pedidos, o se reinicio el servidor). El cliente devuelve entonces el
        // token firmado que recibio al cargar (TokenOperadorPos): el servidor reconoce de quien es la pestana, exige
        // la clave de ESE usuario (la de otro no sirve) y lo vuelve a registrar, sin pasar de nuevo por el login.
        // Sin token valido se sigue pidiendo elegir operador (requiereOperador).
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult DesbloquearPOS(string clave, string posInstanceId, bool validarCaja = true, string tokenOperador = "")
        {
            string sessionId = ObtenerSessionIdEstable();
            if (WebCore.Helpers.PosOperadorStepUpRateLimiter.IsBlocked(sessionId, out var retryAfter))
                return Json(new { ok = false, bloqueado = true, segundosRestantes = (int)Math.Ceiling(retryAfter.TotalSeconds) });

            // Cuenta de produccion sin operador en Session (vencio): ResolverOperadorPOS caeria a la cuenta
            // compartida, cuya clave no identifica a ningun vendedor. Se intenta recuperarlo del token firmado;
            // si no hay token valido, se pide volver a elegir operador.
            bool operadorVencido = _usuarioActual.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null;
            Entidades.Usuario vendedor;
            if (operadorVencido)
            {
                var proteccion = HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>();
                int idRecuperado = WebCore.Helpers.TokenOperadorPos.Leer(proteccion, tokenOperador, posInstanceId);
                vendedor = idRecuperado > 0 ? _oUsuarioN.getUsuarioById(idRecuperado) : null;
                if (vendedor == null || !vendedor.Activo)
                    return Json(new { ok = false, requiereOperador = true });
            }
            else
            {
                vendedor = ResolverOperadorPOS(posInstanceId, _usuarioActual);
            }

            if (string.IsNullOrWhiteSpace(clave))
                return Json(new { ok = false, msg = "Ingresá tu contraseña." });

            var validado = _oUsuarioN.ValidarUsuarioWeb(vendedor.User, clave);
            // Al recuperar al operador se exige ademas el mismo permiso que pidio el login original (ValidarOperadorPOS).
            bool permisoOperador = !operadorVencido || (validado != null && TieneAlgunPermisoPOS(validado));
            if (validado == null || !validado.Activo || validado.Id != vendedor.Id || !permisoOperador)
            {
                return Json(WebCore.Helpers.PosOperadorStepUpRateLimiter.RegisterFailure(sessionId).ComoRespuestaJson("Contraseña incorrecta."));
            }

            WebCore.Helpers.PosOperadorStepUpRateLimiter.Reset(sessionId);
            if (operadorVencido)
                RegistrarOperadorPOS(posInstanceId, validado);

            bool cajaAbierta = true;
            if (validarCaja)
            {
                // Misma busqueda que POS() (sucursal de la sesion, ver ObtenerCierreCajaActual): con la sucursal propia
                // del operador, uno sin sucursal tiraba NullReferenceException al desbloquear.
                bool cajaReal = ObtenerCierreCajaActual(vendedor) != null;
                // Mismo criterio que POS(): sin caja real solo sigue quien confirmo operar sin caja (bypass).
                bool bypassActivo = PuedeOperarSinCajaYEditarFecha(vendedor) && TieneBypassCajaActivo(vendedor.Id);
                cajaAbierta = cajaReal || bypassActivo;
            }

            return Json(new { ok = true, cajaAbierta });
        }

        // Vigilancia de caja del POS (2026-11-11, ver docs/DECISIONS.md "Vigilancia de caja del POS"): el POS
        // (pos-caja-vigilante.js) pregunta cada tanto si la caja del vendedor sigue abierta, para cortar la venta si se la
        // cerraron desde otra terminal. Solo lectura. Mismo criterio de "hay caja" que POS() y DesbloquearPOS: caja real
        // en la sucursal de la sesion, o el "operar sin caja" confirmado. indeterminado = no se puede juzgar (cuenta de
        // produccion cuyo operador vencio en la Session): el cliente no corta nada y FinalizarVenta ya lo cubre con
        // requiereOperador.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult EstadoCajaPOS(string posInstanceId)
        {
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
                return Json(new { ok = true, indeterminado = true });

            var vendedor = ResolverOperadorPOS(posInstanceId, _usuarioActual);
            bool cajaReal = ObtenerCierreCajaActual(vendedor) != null;
            bool bypassActivo = PuedeOperarSinCajaYEditarFecha(vendedor) && TieneBypassCajaActivo(vendedor.Id);

            return Json(new { ok = true, cajaAbierta = cajaReal || bypassActivo });
        }

        // Item 7 (2026-09-11, ver docs/DECISIONS.md "gate de caja abierta"): antes, tener el
        // permiso PuedeOperarSinCajaYEditarFecha saltaba en silencio el modal de apertura de caja
        // -- el usuario entraba directo a POS con solo un banner de advertencia, sin ninguna
        // accion explicita de por medio. Ahora _AbrirCajaModal.cshtml SIEMPRE se muestra sin caja
        // real; con el permiso, agrega un checkbox que debe tildarse para llamar a esta accion. El
        // permiso se revalida server-side (nunca se confia en que el cliente solo mande el OK) --
        // sin el permiso real, esta accion no hace nada.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult ContinuarSinCajaAbierta(string posInstanceId)
        {
            var operador = ResolverOperadorPOS(posInstanceId, _usuarioActual);
            if (!PuedeOperarSinCajaYEditarFecha(operador))
                return Json(new { ok = false, msg = "No tiene permisos para operar sin caja abierta." });

            HttpContext.Session.SetString(ClaveSessionBypassCaja(operador.Id), "1");
            return Json(new { ok = true });
        }

        [HttpGet]
        public IActionResult AutorizarModuloVentas(string returnUrl)
        {
            if (_usuarioActual == null)
                return RedirectToAction("Index", "Login");

            ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();
            ViewBag.ReturnUrlModuloVentas = string.IsNullOrWhiteSpace(returnUrl) ? Url.Action("Index", "Home") : returnUrl;
            ViewBag.Title = "Autorizar operador";
            ViewBag.Seccion = "Ventas";
            return View("~/Views/Ventas/AutorizarModulo.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AutorizarOperadorModuloVentas(int idUsuario, string clave)
        {
            return ValidarOperadorModulo(idUsuario, clave, "Ventas");
        }

        // Port de Web/Controllers/BaseController.cs:272-285 -- combo de usuarios activos de la
        // empresa para el modal de seleccion de operador (POS y modulo).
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

        private async System.Threading.Tasks.Task<string> RenderPartialViewToStringAsync(string viewName, object model)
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

        // Listado de a 100 (ver Helpers/ListadoPorTramos.cs): filtros, Cant. y Total miran todo el periodo; filtro y pedido llegan
        // en los pedidos que hace la pantalla al filtrar o al bajar.
        public IActionResult Index(DateTime? fechaDesde, DateTime? fechaHasta, VentasListadoFiltro filtro, TramoPedido pedido, int idSucursal = -1, bool recientes = false)
        {
            // Usuario de produccion: exige operador autorizado antes de entrar (Batch 5, ver
            // docs/DECISIONS.md "Login de operador para el modulo Ventas"). Port literal de
            // Web/Controllers/VentasController.cs:63-68.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });

            // Bug real reportado 2026-09-12 (ver docs/DECISIONS.md): esta accion no validaba
            // ningun permiso -- cualquier usuario autenticado podia ver el historial completo de
            // ventas aunque tuviera "Puede ver" desactivado para el formulario Ventas
            // (Permisos.Venta.VerVentas). Mismo criterio ya usado en Elaborados/Finanzas/
            // Actividades/Empresa/AuditoriaLogin (binario, contra DateTime.Today) -- y para este
            // mismo permiso, en el gate del checkbox de bypass de caja de POS() mas abajo en este
            // controller. Port de Web/Controllers/VentasController.cs:70-81, sin la variante de
            // "ventana de dias" (AjustarFechaSiNoTienePermiso/ConfigurarAdvertenciaFechaEnVivo) --
            // ese sistema completo no esta portado a WebCore (TODO(claude) ya marcado en
            // ComprasController.cs); si hace falta narrowing por fecha en vez de deny total, es un
            // batch aparte a confirmar.
            var operadorVentas = ResolverOperadorModulo("Ventas", _usuarioActual);
            if (!_oUsuarioN.tienePermiso(operadorVentas, Entidades.Permisos.Venta.VerVentas, DateTime.Today, -1))
            {
                ViewBag.Seccion = "Ventas";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            if (desde == hasta && desde.Hour == 0)
                hasta = hasta.AddDays(1);

            var sucursales = _oSucursalN.findAll();

            ViewBag.Sucursales = sucursales;
            ViewBag.IdSucursalSeleccionada = idSucursal;

            // Filtro "Balanza" (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"): "con lineas a mano" necesita las lineas,
            // que solo se cargan si el rango llega a ventas con el dato confiable (fecha de corte). Mismo costo que Ventas > Lineas.
            DateTime? inicioMarcaBalanza = WebCore.Helpers.BalanzaTaraSettings.FechaInicioMarcaBalanza;
            bool usarLineasBalanza = inicioMarcaBalanza.HasValue && (recientes || hasta >= inicioMarcaBalanza.Value);
            // En Postgres las lineas se piden despues, solo de las ventas que hacen falta; en SQL Server van con el listado.
            bool lineasConElListado = usarLineasBalanza && !_oVentaN.PuedeCargarLineasPorVentas;

            // "Últimos cargados": por orden de carga y sin mirar las fechas; lo que el permiso alcanza a ver más lo que cargó el propio
            // operador (Services/UltimosCargados.cs).
            var repoRecientes = WebCore.Infrastructure.NegocioFactory.CrearRegistrosRecientes(_empresa);
            UltimosCargados? ultimos = recientes && repoRecientes != null
                ? UltimosCargados.Leer(repoRecientes, Contratos.TipoRegistroReciente.Venta, idSucursal, operadorVentas.Id,
                    fecha => _oUsuarioN.tienePermiso(operadorVentas, Entidades.Permisos.Venta.VerVentas, fecha, -1))
                : null;
            ViewBag.TieneRecientes = repoRecientes != null;
            ViewBag.UltimosCargados = ultimos;

            List<Entidades.Venta> ventas = ultimos != null
                ? repoRecientes!.obtenerVentas(ultimos.Ids)
                // Con el rango al revés no se consulta (RangoFechas.cs).
                : RangoFechas.Invertido(desde, hasta) ? new List<Entidades.Venta>()
                : _oVentaN.getAllVentas(desde, hasta, "", -1, -1, idSucursal, false, lineasConElListado) ?? new List<Entidades.Venta>();
            var ventasOcultas = _ctaCteReservada.IdsOcultos(Entidades.RestriccionCtaCteReservada.TablaVentas);
            ventas = ventas
                .Where(v => v != null && (ultimos != null || (v.FechaVenta >= desde && v.FechaVenta <= hasta)))
                .Where(v => !ventasOcultas.Contains(v.IdVenta))
                // Desempate por id: el orden tiene que ser el mismo en cada tramo.
                .OrderByDescending(v => v.FechaVenta).ThenByDescending(v => v.IdVenta)
                .ToList();
            if (ultimos != null) ventas = ultimos.Ordenar(ventas, v => v.IdVenta);
            ventas = filtro.Aplicar(ventas);

            // Marcas de balanza: solo de las ventas que se muestran, salvo que se filtre por ellas (hay que mirarlas todas).
            Dictionary<int, LineasVentaMarcaVenta> MarcasBalanza(List<Entidades.Venta> deVentas)
            {
                if (usarLineasBalanza && !lineasConElListado) _oVentaN.cargarLineas(deVentas);
                return ObtenerMarcasBalanzaVentas(deVentas);
            }
            Dictionary<int, LineasVentaMarcaVenta>? marcas = null;
            if (filtro.FiltraBalanza)
            {
                marcas = MarcasBalanza(ventas);
                ventas = ventas.Where(v => filtro.CoincideBalanza(marcas.GetValueOrDefault(v.IdVenta))).ToList();
            }

            var (ventasTramo, tramo) = ListadoPorTramos.Cortar(ventas, v => v.IdVenta, pedido);
            tramo.Importe = ventas.Sum(v => (decimal)v.TotalImporte);
            ViewBag.Tramo = tramo;
            ViewBag.MarcasBalanzaVentas = marcas ?? MarcasBalanza(ventasTramo);
            ViewBag.ModoModalVentas = false;

            ViewBag.MostrarFiltroBalanza = inicioMarcaBalanza.HasValue || WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado;
            // Eliminar ventas cargadas por error o de prueba (2026-12-10): "Seleccionar" y "Ver eliminados" solo para el admin.
            ViewBag.PuedeEliminarVentas = PuedeEliminarVentas();
            if (pedido.Tramo)
                return PartialView("~/Views/Ventas/_VentasTramo.cshtml", ventasTramo);
            return View(ventasTramo);
        }

        public IActionResult Facturas(
            DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = -1,
            string cliente = "", string vendedor = "", string formasPago = "", string tiposComprobante = "", string entorno = "",
            string idsCliente = "", string idsVendedor = "")
        {
            // Mismo gate que Index() (ver docs/DECISIONS.md, 2026-09-12) -- el listado de facturas
            // usa el mismo permiso Permisos.Venta.VerVentas en el clasico (Web/Controllers/
            // VentasController.cs:136), faltaba portar aca.
            var operadorFacturas = ResolverOperadorModulo("Ventas", _usuarioActual);
            if (!_oUsuarioN.tienePermiso(operadorFacturas, Entidades.Permisos.Venta.VerVentas, DateTime.Today, -1))
            {
                ViewBag.Seccion = "Ventas";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            if (desde == hasta && desde.Hour == 0)
                hasta = hasta.AddDays(1);

            var sucursales = _oSucursalN.findAll();
            ViewBag.Sucursales = sucursales;
            ViewBag.IdSucursalSeleccionada = idSucursal;

            var formasPagoSeleccionadas = SepararValoresCsv(formasPago);
            var codigosComprobante = TipoComprobanteFacturas.ObtenerCodigos(SepararValoresCsv(tiposComprobante));

            // Seleccion exacta del selector multi-seleccion: con IDs el texto escrito no se usa (el input queda de solo lectura).
            var seleccionCliente = ResolverSeleccionFiltro(idsCliente, esVendedor: false);
            var seleccionVendedor = ResolverSeleccionFiltro(idsVendedor, esVendedor: true);

            var model = new FacturasIndexVm
            {
                FechaDesde = desde,
                FechaHasta = hasta,
                IdSucursal = idSucursal,
                Cliente = seleccionCliente.Csv.Length > 0 ? "" : cliente ?? "",
                Vendedor = seleccionVendedor.Csv.Length > 0 ? "" : vendedor ?? "",
                IdsCliente = seleccionCliente.Csv,
                IdsVendedor = seleccionVendedor.Csv,
                ClientesSeleccionados = seleccionCliente.Items,
                VendedoresSeleccionados = seleccionVendedor.Items,
                FormasPagoCsv = formasPago ?? "",
                TiposComprobanteCsv = tiposComprobante ?? "",
                MostrarFiltroEntorno = _oVentaN.ExistenFacturasPrueba()
            };

            // Sin facturas de prueba no hay filtro (no filtra nada); con ellas el default es Produccion.
            model.Entorno = model.MostrarFiltroEntorno ? NormalizarEntornoFiltro(entorno) : "TODAS";
            // Con el rango al revés no se consulta (RangoFechas.cs).
            if (!RangoFechas.Invertido(desde, hasta))
                CargarPaginaFacturas(model, formasPagoSeleccionadas, codigosComprobante, pagina: 1, incluirResumen: true);

            return View("~/Views/Ventas/Facturas.cshtml", model);
        }

        // Endpoint AJAX de la carga progresiva (scroll infinito de 50 en 50). Mismo patron que
        // ProductosController: JSON con HTML pre-renderizado (RenderPartialViewToStringAsync) +
        // "hayMas" calculado con peek-ahead (se pide FacturasTamanoPagina+1 filas).
        [HttpGet]
        public async System.Threading.Tasks.Task<IActionResult> BuscarFacturas(
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor, string formasPago, string tiposComprobante, string entorno = "",
            int pagina = 1, string idsCliente = "", string idsVendedor = "")
        {
            // Mismo gate que Index()/Facturas() -- port de Web/Controllers/VentasController.cs:186.
            var operadorBuscarFacturas = ResolverOperadorModulo("Ventas", _usuarioActual);
            if (!_oUsuarioN.tienePermiso(operadorBuscarFacturas, Entidades.Permisos.Venta.VerVentas, DateTime.Today, -1))
                return Json(new { ok = false, mensaje = "No tenés permisos para ver ventas." });
            if (RangoFechas.Invertido(fechaDesde, fechaHasta))
                return Json(new { ok = false, mensaje = RangoFechas.Mensaje });

            var formasPagoSeleccionadas = SepararValoresCsv(formasPago);
            var codigosComprobante = TipoComprobanteFacturas.ObtenerCodigos(SepararValoresCsv(tiposComprobante));

            var model = new FacturasIndexVm
            {
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                IdSucursal = idSucursal,
                Cliente = cliente ?? "",
                Vendedor = vendedor ?? "",
                // Solo los IDs validados: esta accion es AJAX, no hace falta resolver nombres.
                IdsCliente = string.Join(",", FiltroPickerService.ParsearIds(idsCliente)),
                IdsVendedor = string.Join(",", FiltroPickerService.ParsearIds(idsVendedor))
            };

            // El JS manda el valor del select (o vacio si el filtro no se muestra = no filtrar).
            model.Entorno = string.IsNullOrWhiteSpace(entorno) ? "TODAS" : NormalizarEntornoFiltro(entorno);
            CargarPaginaFacturas(model, formasPagoSeleccionadas, codigosComprobante, pagina, incluirResumen: pagina == 1);

            string html = await RenderPartialViewToStringAsync("_FacturasRows", model.Facturas);

            return Json(new
            {
                ok = true,
                html,
                pagina,
                hayMas = model.HayMas,
                cantidad = pagina == 1 ? (int?)model.Cantidad : null,
                totalFacturado = pagina == 1 ? (decimal?)model.TotalFacturado : null
            });
        }

        // Valor del select de entorno -> "PROD" (default), "PRUEBA" o "TODAS". Cualquier otro texto = PROD.
        private static string NormalizarEntornoFiltro(string entorno)
        {
            string valor = (entorno ?? "").Trim().ToUpperInvariant();
            if (valor == "PRUEBA" || valor == "TODAS") return valor;
            return "PROD";
        }

        // "TODAS" = sin filtro (null) para el repositorio; "PROD"/"PRUEBA" filtran por la columna esprueba.
        private static string EntornoParaRepositorio(string entornoNormalizado)
        {
            if (entornoNormalizado == "PROD") return Entidades.FacturaElectronica.FiltroEntornoProduccion;
            if (entornoNormalizado == "PRUEBA") return Entidades.FacturaElectronica.FiltroEntornoPrueba;
            return null;
        }

        private void CargarPaginaFacturas(
            FacturasIndexVm model, List<string> formasPagoSeleccionadas, List<int> codigosComprobante,
            int pagina, bool incluirResumen)
        {
            // Filtro exacto por ID (selector multi-seleccion): model.IdsCliente/IdsVendedor ya vienen validados.
            var idsCliente = FiltroPickerService.ParsearIds(model.IdsCliente);
            var idsVendedor = FiltroPickerService.ParsearIds(model.IdsVendedor);

            var facturas = _oVentaN.BuscarFacturasPagina(
                model.FechaDesde, model.FechaHasta, model.IdSucursal,
                model.Cliente, model.Vendedor, formasPagoSeleccionadas, codigosComprobante,
                pagina, FacturasTamanoPagina, cantidadExtra: 1, entorno: EntornoParaRepositorio(model.Entorno),
                restriccion: _ctaCteReservada.ObtenerRestriccion(),
                idsCliente: idsCliente, idsVendedor: idsVendedor) ?? new List<Entidades.FacturaElectronica>();

            model.HayMas = facturas.Count > FacturasTamanoPagina;
            if (model.HayMas)
                facturas.RemoveAt(facturas.Count - 1);

            model.Facturas = new List<FacturaListadoItemVm>();
            foreach (var factura in facturas.Where(x => x != null && x.Venta != null))
            {
                model.Facturas.Add(new FacturaListadoItemVm
                {
                    Factura = factura,
                    Venta = factura.Venta,
                    FacturaAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? ObtenerFacturaAsociadaVenta(factura.IdVenta, !factura.EsPrueba) : null,
                    NotaCreditoAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? null : ObtenerNotaCreditoAsociadaVenta(factura.IdVenta, !factura.EsPrueba)
                });
            }

            if (incluirResumen)
            {
                var resumen = _oVentaN.ObtenerFacturasResumen(
                    model.FechaDesde, model.FechaHasta, model.IdSucursal,
                    model.Cliente, model.Vendedor, formasPagoSeleccionadas, codigosComprobante, EntornoParaRepositorio(model.Entorno),
                    restriccion: _ctaCteReservada.ObtenerRestriccion(),
                    idsCliente: idsCliente, idsVendedor: idsVendedor);
                model.Cantidad = resumen.Cantidad;
                model.TotalFacturado = resumen.Total;
            }
        }

        // De a 100 (Services/LineasListado.cs): filtros, orden y totales miran todo el periodo, con el mismo armado que PDF y Excel.
        public IActionResult Lineas(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = -1, string cliente = "", string vendedor = "", string formasPago = "", string producto = "", string idsCliente = "", string idsVendedor = "", string descuento = "", string anulaciones = "", string peso = "", string tara = "", string cantidadMin = "", string cantidadMax = "", [FromQuery] LineasVista? modo = null, [FromQuery] TramoPedido? pedido = null)
        {
            // Usuario de produccion: mismo gate que Index (Batch 5, ver docs/DECISIONS.md).
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            if (!PuedeVerVentas()) return AccesoDenegadoVentas();

            var sucursales = _oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            var model = ConstruirModeloLineas(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, producto, idsCliente, idsVendedor, descuento, anulaciones, peso, tara, cantidadMin, cantidadMax);

            ViewBag.Title = "Lineas de venta";
            ViewBag.Sucursales = sucursales;

            var (registrosTramo, tramo) = LineasListados.Ventas.Preparar(model.Ventas, modo, pedido);
            model.Ventas = registrosTramo;
            ViewBag.Tramo = tramo;
            if (pedido?.Tramo == true)
            {
                ViewBag.VistaTarjetas = "~/Views/Ventas/_LineasTarjetas.cshtml";
                return PartialView("~/Views/Shared/_LineasTramo.cshtml", model);
            }

            return View("~/Views/Ventas/Lineas.cshtml", model);
        }

        // Exporta a PDF el mismo detalle que muestra Lineas (un corte por venta). Recibe los mismos filtros
        // que Lineas -- la pantalla agrega por querystring los filtros "en vivo" (producto, cliente, vendedor,
        // formasPago) que no viajan en su formulario -- y reutiliza ConstruirModeloLineas, asi el archivo no
        // puede divergir de lo que se ve (ventas reservadas ocultas incluidas). Ver docs/DECISIONS.md
        // 2026-10-13 "Exportar Lineas de venta a PDF y Excel".
        [HttpGet]
        public IActionResult LineasPdf(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = -1, string cliente = "", string vendedor = "", string formasPago = "", string producto = "", string idsCliente = "", string idsVendedor = "", string descuento = "", string anulaciones = "", string peso = "", string tara = "", string cantidadMin = "", string cantidadMax = "")
        {
            // Mismos gates que Lineas: usuario de produccion y permiso de ver ventas.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            if (!PuedeVerVentas()) return AccesoDenegadoVentas();
            if (RangoFechas.Invertido(fechaDesde ?? DateTime.Today, fechaHasta ?? DateTime.Today)) return BadRequest(RangoFechas.Mensaje);

            var model = ConstruirModeloLineas(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, producto, idsCliente, idsVendedor, descuento, anulaciones, peso, tara, cantidadMin, cantidadMax);
            byte[] pdfBytes = GenerarDocsCore.GenerarPdfLineasVenta(model, ObtenerNombreSucursalLineas(idSucursal));

            return File(pdfBytes, "application/pdf", ConstruirNombreArchivoLineas("pdf"));
        }

        // Idem LineasPdf pero a .xlsx real (ClosedXML, GenerarExcelCore).
        [HttpGet]
        public IActionResult LineasExcel(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = -1, string cliente = "", string vendedor = "", string formasPago = "", string producto = "", string idsCliente = "", string idsVendedor = "", string descuento = "", string anulaciones = "", string peso = "", string tara = "", string cantidadMin = "", string cantidadMax = "")
        {
            // Mismos gates que Lineas: usuario de produccion y permiso de ver ventas.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            if (!PuedeVerVentas()) return AccesoDenegadoVentas();
            if (RangoFechas.Invertido(fechaDesde ?? DateTime.Today, fechaHasta ?? DateTime.Today)) return BadRequest(RangoFechas.Mensaje);

            var model = ConstruirModeloLineas(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, producto, idsCliente, idsVendedor, descuento, anulaciones, peso, tara, cantidadMin, cantidadMax);
            byte[] excelBytes = GenerarExcelCore.GenerarExcelLineasVenta(model, ObtenerNombreSucursalLineas(idSucursal));

            return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ConstruirNombreArchivoLineas("xlsx"));
        }

        // Excel "compacto para imprimir": sin colores, letra 8, ordenado por fecha y hora, un renglon por venta
        // y las lineas en dos bloques lado a lado (ExcelLineasVentaCompacto.Generar). Mismos filtros
        // que Lineas; "datos" es un CSV con los datos opcionales que eligio el usuario en la ventana previa
        // (vendedor, sucursal, cliente, formaPago, ventaId, comprobante). Ver docs/DECISIONS.md 2026-10-13
        // "Excel compacto de Lineas de venta".
        [HttpGet]
        public IActionResult LineasExcelCompacto(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal = -1, string cliente = "", string vendedor = "", string formasPago = "", string producto = "", string idsCliente = "", string idsVendedor = "", string datos = "", string descuento = "", string anulaciones = "", string peso = "", string tara = "", string cantidadMin = "", string cantidadMax = "")
        {
            // Mismos gates que Lineas: usuario de produccion y permiso de ver ventas.
            if (_usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            if (!PuedeVerVentas()) return AccesoDenegadoVentas();
            if (RangoFechas.Invertido(fechaDesde ?? DateTime.Today, fechaHasta ?? DateTime.Today)) return BadRequest(RangoFechas.Mensaje);

            var model = ConstruirModeloLineas(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, producto, idsCliente, idsVendedor, descuento, anulaciones, peso, tara, cantidadMin, cantidadMax);
            var opciones = OpcionesExcelLineasCompacto.DesdeCsv(datos);
            byte[] excelBytes = ExcelLineasVentaCompacto.Generar(model, ObtenerNombreSucursalLineas(idSucursal), opciones);

            return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ConstruirNombreArchivoLineas("xlsx", "_compacto"));
        }

        // Permiso de ver el historial de ventas (Venta.VerVentas), el mismo que pide Index. Lo usan Lineas, sus
        // exportaciones y ContarBusqueda. Con la cuenta de produccion se mira el operador elegido.
        private bool PuedeVerVentas() =>
            _oUsuarioN.tienePermiso(ResolverOperadorModulo("Ventas", _usuarioActual), Entidades.Permisos.Venta.VerVentas, DateTime.Today, -1);

        private IActionResult AccesoDenegadoVentas()
        {
            ViewBag.Seccion = "Ventas";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }

        // Nombre de la sucursal filtrada para el encabezado de los archivos exportados ("Todas" si no hay filtro).
        private string ObtenerNombreSucursalLineas(int idSucursal)
        {
            if (idSucursal == -1)
                return "Todas";

            var sucursal = (_oSucursalN.findAll() ?? new List<Entidades.Sucursal>()).FirstOrDefault(x => x.IdSucursal == idSucursal);
            return sucursal != null ? sucursal.SucursalNombre : "-";
        }

        // Nombre del archivo exportado: Lineas_de_venta_yyyyMMdd_HHmm[sufijo].<extension> (sin datos personales).
        private static string ConstruirNombreArchivoLineas(string extension, string sufijo = "")
        {
            return "Lineas_de_venta_" + DateTime.Now.ToString("yyyyMMdd_HHmm", CultureInfo.InvariantCulture) + sufijo + "." + extension;
        }

        // Marca de cada venta para el filtro "Balanza" de Ventas: tara ("confirmada" / "posible" / "") y si tiene lineas
        // pesables cargadas a mano. Solo entran las ventas con alguna marca.
        private Dictionary<int, LineasVentaMarcaVenta> ObtenerMarcasBalanzaVentas(List<Entidades.Venta> ventas)
        {
            var resultado = new Dictionary<int, LineasVentaMarcaVenta>();
            var taras = ObtenerTarasPorVenta(ventas.Select(v => v.IdVenta).ToList());
            foreach (var venta in ventas)
            {
                taras.TryGetValue(venta.IdVenta, out var tarasVenta);
                var lineas = venta.LineasVenta ?? new List<Entidades.LineaVenta>();
                if (lineas.Count == 0 && tarasVenta == null) continue;

                var marcas = LineasVentaClasificacion.Clasificar(lineas,
                    WebCore.Helpers.BalanzaTaraSettings.MarcaBalanzaConfiable(venta.FechaVenta), tarasVenta);
                // Sin lineas cargadas (rango anterior a la fecha de corte) igual vale la tara registrada.
                string tara = marcas.ConTaraConfirmada || (tarasVenta?.Any(t => t.Estado == Entidades.TaraBalanzaLinea.EstadoConfirmada) ?? false)
                    ? LineasVentaClasificacion.TaraConfirmada
                    : (marcas.Lineas.Values.Any(m => m.Tara == LineasVentaClasificacion.TaraLinea)
                        ? LineasVentaClasificacion.TaraLinea
                        : (marcas.ConTara || tarasVenta != null ? LineasVentaClasificacion.TaraPosible : ""));
                if (tara == "" && !marcas.ConLineasAMano) continue;
                resultado[venta.IdVenta] = new LineasVentaMarcaVenta { Tara = tara, ConLineasAMano = marcas.ConLineasAMano };
            }
            return resultado;
        }

        // Lineas registradas con tara de balanza, agrupadas por venta (Ventas > Lineas y Ventas). Solo con el registro de
        // taras prendido (Postgres). Una falla de la consulta no rompe el listado: se loguea y se sigue sin la marca.
        private Dictionary<int, List<Entidades.TaraBalanzaLinea>> ObtenerTarasPorVenta(IReadOnlyCollection<int> idsVenta)
        {
            var resultado = new Dictionary<int, List<Entidades.TaraBalanzaLinea>>();
            if (!WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado || idsVenta.Count == 0) return resultado;
            try
            {
                foreach (var linea in WebCore.Infrastructure.NegocioFactory.CrearTaraBalanza(_empresa).ListarLineasConVenta(idsVenta))
                {
                    if (!linea.IdVenta.HasValue) continue;
                    if (!resultado.TryGetValue(linea.IdVenta.Value, out var lista)) resultado[linea.IdVenta.Value] = lista = new List<Entidades.TaraBalanzaLinea>();
                    lista.Add(linea);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudieron leer las taras de balanza de {Cantidad} ventas", idsVenta.Count);
            }
            return resultado;
        }

        // Arma el modelo de Lineas de venta (tarjetas por venta con sus lineas). Lo comparten la pantalla (Lineas)
        // y sus exports (LineasPdf / LineasExcel): arma todo el rango (la pantalla lo corta despues), oculta las ventas reservadas
        // (_ctaCteReservada) y aplica los filtros de cliente / vendedor / forma de pago / producto.
        // No toca ViewBag ni el gate de usuario: eso queda en cada accion.
        private VentaLineasIndexVm ConstruirModeloLineas(DateTime? fechaDesde, DateTime? fechaHasta, int idSucursal, string cliente, string vendedor, string formasPago, string producto, string idsCliente = "", string idsVendedor = "", string descuento = "", string anulaciones = "", string peso = "", string tara = "", string cantidadMin = "", string cantidadMax = "")
        {
            // Filtros por linea.
            string filtroDescuento = LineasVentaClasificacion.NormalizarFiltroDescuento(descuento);
            string filtroAnulaciones = LineasVentaClasificacion.NormalizarFiltroAnulaciones(anulaciones);
            string filtroPeso = LineasVentaClasificacion.NormalizarFiltroPeso(peso);
            string filtroTara = LineasVentaClasificacion.NormalizarFiltroTara(tara);
            decimal? cantidadMinima = LineasVentaClasificacion.NormalizarCantidad(cantidadMin);
            decimal? cantidadMaxima = LineasVentaClasificacion.NormalizarCantidad(cantidadMax);
            DateTime desde = fechaDesde ?? DateTime.Today;
            DateTime hasta = fechaHasta ?? DateTime.Today;

            var formasPagoSeleccionadas = SepararValoresCsv(formasPago);

            // Con el rango al revés no se consulta ni se cambian las fechas (RangoFechas.cs).
            List<Entidades.Venta> ventas = RangoFechas.Invertido(desde, hasta)
                ? new List<Entidades.Venta>()
                : _oVentaN.getAllVentas(desde, hasta, "", -1, -1, idSucursal, false, true) ?? new List<Entidades.Venta>();
            var ventasOcultasLineas = _ctaCteReservada.IdsOcultos(Entidades.RestriccionCtaCteReservada.TablaVentas);
            ventas = ventas.Where(v => v != null && v.FechaVenta >= desde && v.FechaVenta <= hasta && !ventasOcultasLineas.Contains(v.IdVenta)).ToList();

            // Selector multi-seleccion: con IDs el filtro es EXACTO por ID de persona / vendedor y el texto
            // escrito se ignora (en pantalla el input queda de solo lectura). Sin IDs, coincidencia de palabras como siempre.
            var seleccionCliente = ResolverSeleccionFiltro(idsCliente, esVendedor: false);
            var seleccionVendedor = ResolverSeleccionFiltro(idsVendedor, esVendedor: true);
            var idsClienteSet = new HashSet<int>(FiltroPickerService.ParsearIds(seleccionCliente.Csv));
            var idsVendedorSet = new HashSet<int>(FiltroPickerService.ParsearIds(seleccionVendedor.Csv));

            ventas = ventas
                .Where(v => idsClienteSet.Count > 0
                    ? (v != null && idsClienteSet.Contains(v.IdPersona))
                    : (CoincideTexto(v != null && v.Persona != null ? v.Persona.RazonSocial : "", cliente)
                        || CoincideTexto(v != null && v.Persona != null ? v.Persona.Identificacion : "", cliente)
                        || string.IsNullOrWhiteSpace(cliente)))
                .Where(v => idsVendedorSet.Count > 0
                    ? (v != null && idsVendedorSet.Contains(v.IdVendedor))
                    : (CoincideTexto(v != null && v.Vendedor != null ? v.Vendedor.Nombre : "", vendedor) || string.IsNullOrWhiteSpace(vendedor)))
                .Where(v => formasPagoSeleccionadas.Count == 0
                    || formasPagoSeleccionadas.Contains((v != null ? (v.FormaPago ?? "") : "").Trim(), StringComparer.OrdinalIgnoreCase))
                .ToList();

            var model = new VentaLineasIndexVm
            {
                FechaDesde = desde,
                FechaHasta = hasta,
                IdSucursal = idSucursal,
                Cliente = idsClienteSet.Count > 0 ? "" : cliente ?? "",
                Vendedor = idsVendedorSet.Count > 0 ? "" : vendedor ?? "",
                IdsCliente = seleccionCliente.Csv,
                IdsVendedor = seleccionVendedor.Csv,
                ClientesSeleccionados = seleccionCliente.Items,
                VendedoresSeleccionados = seleccionVendedor.Items,
                Producto = producto ?? "",
                FormasPagoCsv = formasPago ?? "",
                FormasPagoSeleccionadas = formasPagoSeleccionadas,
                FiltroDescuento = filtroDescuento,
                FiltroAnulaciones = filtroAnulaciones,
                FiltroPeso = filtroPeso,
                FiltroTara = filtroTara,
                CantidadMinima = cantidadMinima,
                CantidadMaxima = cantidadMaxima,
                MostrarFiltroPeso = WebCore.Helpers.BalanzaTaraSettings.FechaInicioMarcaBalanza.HasValue,
                // Con la tara guardada en la linea (2026-12-09) el filtro sirve en los dos motores desde la fecha de marca.
                MostrarFiltroTara = WebCore.Helpers.BalanzaTaraSettings.RegistroHabilitado
                    || WebCore.Helpers.BalanzaTaraSettings.FechaInicioMarcaBalanza.HasValue
            };

            string urlDePagina = TramoPedido.UrlDePagina(Request);

            // Taras de balanza registradas por el POS para estas ventas (solo Postgres; ver docs/DECISIONS.md "Taras de balanza").
            var tarasPorVenta = ObtenerTarasPorVenta(ventas.Select(v => v.IdVenta).ToList());

            // Desempate por id: el orden tiene que ser el mismo en cada tramo.
            foreach (var venta in ventas.OrderByDescending(x => x.FechaVenta).ThenByDescending(x => x.IdVenta))
            {
                // Se clasifica la venta ENTERA (la anulacion se reconoce por la pareja) y recien despues se filtra.
                var todas = venta.LineasVenta ?? new List<Entidades.LineaVenta>();
                tarasPorVenta.TryGetValue(venta.IdVenta, out var tarasVenta);
                var marcas = LineasVentaClasificacion.Clasificar(todas,
                    WebCore.Helpers.BalanzaTaraSettings.MarcaBalanzaConfiable(venta.FechaVenta), tarasVenta,
                    WebCore.Helpers.BalanzaTaraSettings.SinTaraConfiable(venta.FechaVenta));
                var lineas = todas
                    .Where(x => CoincideProductoVenta(x, producto))
                    .Where(x => LineasVentaClasificacion.Coincide(marcas.Lineas[x], marcas.ConAnulacion, filtroDescuento, filtroAnulaciones,
                        filtroPeso, filtroTara))
                    .Where(x => LineasVentaClasificacion.CoincideCantidad(Convert.ToDecimal(x.CantKg), cantidadMinima, cantidadMaxima))
                    .ToList();

                if (lineas.Count == 0)
                    continue;

                var grupo = new VentaLineasGrupoVm
                {
                    IdVenta = venta.IdVenta,
                    FechaVenta = venta.FechaVenta,
                    Creado = venta.Creado,
                    IdCliente = venta.IdPersona,
                    IdVendedor = venta.IdVendedor,
                    CollapseId = "ventaLineas_" + venta.IdVenta,
                    Titulo = "VENTA ID: " + venta.IdVenta,
                    Subtitulo = venta.FechaVenta.ToString("dd/MM/yyyy HH:mm"),
                    ResumenCompacto = venta.FechaVenta.ToString("dd/MM/yyyy HH:mm"),
                    ResumenSecundario = "Venta ID: " + venta.IdVenta,
                    TotalTexto = venta.TotalImporte.ToString("C"),
                    TotalImporte = Convert.ToDecimal(venta.TotalImporte),
                    TotalKg = lineas.Sum(x => Convert.ToDecimal(x.CantKg)),
                    ConAnulacion = marcas.ConAnulacion,
                    Cancelada = marcas.Cancelada,
                    // returnUrl agregado (quinta ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md
                    // "Batch 4: boton Volver siempre visible + recuerda el filtro de origen") --
                    // antes faltaba, asi que "Volver" no aparecia al entrar a DetalleVenta desde
                    // esta pantalla. Mismo patron que _TablaVentas.cshtml (URL actual completa,
                    // con su querystring de filtros), sin los parametros del tramo.
                    EditUrl = Url.Action("DetalleVenta", "Ventas", new { id = venta.IdVenta, returnUrl = urlDePagina })
                };

                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Fecha", Valor = venta.FechaVenta.ToString("dd/MM/yyyy HH:mm") });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Nro/comprobante", Valor = string.IsNullOrWhiteSpace(venta.NroRemito) ? "-" : venta.NroRemito });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Sucursal", Valor = venta.Sucursal != null ? venta.Sucursal.SucursalNombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Cliente", Valor = venta.Persona != null ? venta.Persona.RazonSocial : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Vendedor", Valor = venta.Vendedor != null ? venta.Vendedor.Nombre : "-" });
                grupo.Campos.Add(new CabeceraDetalleCampoVm { Etiqueta = "Forma de pago", Valor = string.IsNullOrWhiteSpace(venta.FormaPago) ? "-" : venta.FormaPago });

                foreach (var linea in lineas)
                {
                    // En "Solo lo anulado" lo anulado se informa en positivo (afecta al renglon de anulacion sin original).
                    float cantidad = filtroAnulaciones == LineasVentaClasificacion.SoloAnulado ? Math.Abs(linea.CantKg) : linea.CantKg;
                    float totalLinea = cantidad * linea.PrecioKg;
                    var marcasLinea = marcas.Lineas[linea];
                    grupo.Lineas.Add(new VentaLineaDetalleVm
                    {
                        TipoDescuento = marcasLinea.TipoDescuento,
                        DescuentoTexto = marcasLinea.DescuentoTexto,
                        TipoAnulacion = marcasLinea.TipoAnulacion,
                        SoloAnulado = marcasLinea.SoloAnulado,
                        Peso = marcasLinea.Peso,
                        Tara = marcasLinea.Tara,
                        TaraKg = marcasLinea.TaraKg,
                        SinTara = marcasLinea.SinTara,
                        Codigo = linea.Corte != null ? linea.Corte.Codigo.ToString() : "-",
                        Producto = linea.Corte != null ? linea.Corte.CorteDesc : "-",
                        CantidadKgTexto = cantidad.ToString("N3"),
                        PrecioTexto = linea.PrecioKg.ToString("N2"),
                        TotalTexto = totalLinea.ToString("N2"),
                        CantidadKg = Convert.ToDecimal(cantidad),
                        Precio = Convert.ToDecimal(linea.PrecioKg),
                        Total = Convert.ToDecimal(totalLinea)
                    });
                }

                model.Ventas.Add(grupo);
            }

            return model;
        }

        // desdePos=true (F6 > Mis ventas del POS): las ventas de la caja abierta ACTUAL del vendedor de esta pestaña,
        // resuelta aca con posInstanceId (ver ObtenerCierreMisVentas). idCierre>0 sin desdePos: la caja que eligio el
        // encargado en Cajas Abiertas.
        public IActionResult MisVentas(bool desdePos = false, int idCierre = 0, string posInstanceId = "")
        {
            var user = _usuarioActual;

            // Cuenta de produccion sin operador en Session (vencio): ResolverOperadorPOS caeria a la cuenta compartida,
            // que nunca tiene caja, y el aviso de "no hay caja" confunde. Mismo mensaje que FinalizarVenta.
            if (desdePos && user.EsUsuarioProduccion && ObtenerOperadorPOS(posInstanceId) == null)
            {
                ViewBag.Mensaje = "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.";
                ViewBag.DesdePOS = desdePos;
                ViewBag.IdCierreActividad = idCierre;
                return PartialView("~/Views/Ventas/_MisVentas.cshtml", new List<Entidades.Venta>());
            }

            // "POS - Ultimas Ventas" (ver): sin ese permiso no se listan las ventas propias desde el POS (2026-11-02).
            // Con la autorizacion vigente de otro usuario (hasta cerrar esta ventana) tambien se listan (2026-11-03).
            if (desdePos && !_oUsuarioN.tienePermiso(ResolverOperadorPOS(posInstanceId, user), Entidades.Permisos.Venta.VerVentasVendedor, DateTime.Today, -1)
                && AutorizanteVigente(posInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionMisVentas) == null)
            {
                ViewBag.Mensaje = "No tenés permiso para ver tus últimas ventas (POS - Últimas Ventas).";
                // El mensaje trae el boton "Autorizar con otro usuario" (pos-autorizacion.js).
                ViewBag.AutorizacionAccion = Negocio.AutorizacionesProvisoriasPos.AccionMisVentas;
                ViewBag.PosInstanceIdMisVentas = posInstanceId ?? "";
                ViewBag.DesdePOS = desdePos;
                ViewBag.IdCierreActividad = idCierre;
                return PartialView("~/Views/Ventas/_MisVentas.cshtml", new List<Entidades.Venta>());
            }

            var cierre = ObtenerCierreMisVentas(desdePos, idCierre, posInstanceId);
            if (cierre == null)
            {
                ViewBag.Mensaje = "No hay una caja abierta para consultar ventas.";
                ViewBag.DesdePOS = desdePos;
                ViewBag.IdCierreActividad = idCierre;
                return PartialView("~/Views/Ventas/_MisVentas.cshtml", new List<Entidades.Venta>());
            }

            var ventas = ConvertirVentasResumen(_oVentaN.getVentasVendedorCierreCaja(cierre, false));

            ViewBag.DesdePOS = desdePos;
            // Pestaña de POS de la que vino: el panel desplegable de cada tarjeta calcula las acciones con ese operador.
            ViewBag.PosInstanceIdMisVentas = posInstanceId ?? "";
            ViewBag.IdCierreActividad = cierre.Id;
            ViewBag.CierreCaja = cierre;
            ViewBag.TotalVisible = ventas.Sum(v => v.TotalImporte);
            ViewBag.MostrarTotalMisVentas = true;
            ViewBag.TituloVentas = "Mis ventas";
            ViewBag.SubtituloVentas = cierre.UsuarioInicio != null && cierre.Sucursal != null
                ? cierre.UsuarioInicio.Nombre + " | " + cierre.Sucursal.sucursal
                : "";

            return PartialView("~/Views/Ventas/_MisVentas.cshtml", ventas);
        }

        // GET: Ventas/DetalleVenta/5
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        // posInstanceId (2026-10-20): pestaña de POS desde la que se abrio el detalle (F6 > Mis ventas). Con la cuenta de
        // produccion identifica al operador autorizado ahi, que es quien modifica / cambia la forma de pago.
        public IActionResult DetalleVenta(int id, bool modal = false, bool desdePos = false, int idCierre = 0, string returnUrl = "", string posInstanceId = "")
        {
            // Usuario de produccion: exige operador autorizado SOLO en la pantalla completa -- no
            // en modo "modal" (embebido dentro de POS, que ya tiene su propio operador de POS
            // autenticado). Port literal de Web/Controllers/VentasController.cs:402-409.
            if (!modal && _usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return RedirectToAction("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });

            Entidades.Venta venta = _oVentaN.getVentaById(id);
            if (venta == null)
            {
                // Un link guardado a una venta que se elimino: se explica quien, cuando y por que en vez de un 404 mudo.
                IActionResult eliminada = modal || desdePos ? null : WebCore.Helpers.EliminacionRegistroWeb.ResolverRegistroEliminado(
                    this, _usuarioActual, _oUsuarioN, WebCore.Infrastructure.NegocioFactory.CrearAuditoriaEliminaciones(_empresa),
                    Entidades.AuditoriaEliminacion.ModuloVenta, id, "Ventas");
                return eliminada ?? NotFound();
            }

            // Escribir la direccion con el numero de una venta ajena no alcanza para verla (2026-12-23).
            if (!PuedeVerDetalleVenta(venta, desdePos, posInstanceId))
                return DenegarDetalleVenta(modal);

            ViewBag.ModoModal = modal;
            ViewBag.DesdePOS = desdePos;
            ViewBag.PuedeEliminarVentas = !modal && !desdePos && PuedeEliminarVentas();
            ViewBag.IdCierreActividad = idCierre;
            // Boton "Volver" siempre visible (quinta ronda de pedidos, 2026-09-10, ver
            // docs/DECISIONS.md "Batch 4: boton Volver siempre visible + recuerda el filtro de
            // origen"). _DetalleVentaCard.cshtml solo renderiza el boton si hay un returnUrl no
            // vacio (o modo modal) -- si el origen no mando returnUrl (ver Ventas/Lineas.cshtml,
            // arreglado en este mismo batch, o cualquier otro origen futuro que no lo mande), en
            // vez de dejar el boton sin existir se cae al listado general (mejor que nada).
            string returnUrlResuelto = DecodeReturnUrlIfNeeded(returnUrl);
            if (!modal && string.IsNullOrWhiteSpace(returnUrlResuelto))
                returnUrlResuelto = Url.Action("Index", "Ventas");
            ViewBag.ReturnUrlDetalle = returnUrlResuelto;
            ViewBag.TieneFacturaVenta = _oVentaN.existeFactuElectParaVenta(venta.IdVenta) > 0;
            ViewBag.IdNotaCreditoVenta = _oVentaN.existeNotaCreditoParaVenta(venta.IdVenta);
            ViewBag.TieneNotaCreditoVenta = (int)ViewBag.IdNotaCreditoVenta > 0;
            // Permisos reales (Batch 5, 2026-09-06, ver docs/DECISIONS.md) -- port literal de
            // Web/Controllers/VentasController.cs:454-457.
            // Desde el POS (2026-10-20, ver docs/DECISIONS.md "Modificar ventas desde el POS con la cuenta de produccion")
            // se evaluan con el VENDEDOR de esa pestaña: con la cuenta de produccion, el operador autorizado y su caja
            // abierta (antes se evaluaban con la cuenta compartida, que nunca tiene caja, y solo quedaba "Imprimir").
            // Mismas reglas que para un usuario normal; ModificarVenta las vuelve a validar al guardar.
            CargarPermisosAccionesVenta(venta, desdePos, posInstanceId);

            if (modal)
                return PartialView(venta);

            return View(venta);
        }

        // Quien mira la venta: el operador de la pestaña del POS si desdePos, si no el identificado en Ventas; un usuario
        // normal es siempre el de sesion. La regla (y por que incluye cajas y cuentas corrientes) esta en PermisosAcciones.
        private bool PuedeVerDetalleVenta(Entidades.Venta venta, bool desdePos, string posInstanceId) =>
            PuedeVerVenta(desdePos ? ResolverOperadorPOS(posInstanceId, _usuarioActual) : ResolverOperadorModulo("Ventas", _usuarioActual), venta);

        // Ticket, PDF, email y factura de una venta: la misma regla. Estos pedidos no dicen de que pestaña vienen, asi que con
        // la cuenta de produccion alcanza con que pueda verla cualquiera de las personas identificadas en la sesion.
        private bool PuedeVerComprobante(Entidades.Venta venta) =>
            PuedeVerVenta(_usuarioActual, venta) || _ctaCteReservada.PersonasIdentificadas.Any(p => PuedeVerVenta(p, venta));

        // Rechazo de los comprobantes que responden JSON ("msg" o "mensaje" segun quien lo lee).
        private IActionResult DenegarComprobanteJson() =>
            Json(new { ok = false, msg = WebCore.Helpers.PermisosAcciones.MensajeDetalleVenta, mensaje = WebCore.Helpers.PermisosAcciones.MensajeDetalleVenta });

        private bool PuedeVerVenta(Entidades.Usuario quien, Entidades.Venta venta)
        {
            return WebCore.Helpers.PermisosAcciones.PuedeVerVenta(_oUsuarioN, quien, venta, () =>
            {
                var movimiento = _oCtaCteN.getMovCtaCteDeRegistro(Entidades.MovCtaCte.tablas.Ventas, venta.IdVenta);
                return movimiento != null && movimiento.Id > 0 ? movimiento.Fecha : (DateTime?)null;
            });
        }

        // En un modal devuelve el aviso como contenido (200): quien lo carga muestra lo que llega y, con un error, solo diria
        // "No se pudo cargar". En la pantalla completa, Acceso Denegado; con la cuenta de produccion ofrece otro usuario.
        private IActionResult DenegarDetalleVenta(bool modal)
        {
            string motivo = WebCore.Helpers.PermisosAcciones.MensajeDetalleVenta;
            if (modal)
                return Content("<div class=\"alert alert-warning m-3\">" + motivo + "</div>", "text/html; charset=utf-8");

            ViewBag.Seccion = "Detalle de venta";
            ViewBag.MensajePermiso = motivo;
            if (_usuarioActual.EsUsuarioProduccion)
                ViewBag.UrlOtroUsuario = Url.Action("AutorizarModuloVentas", new { returnUrl = Request.PathBase + Request.Path + Request.QueryString });
            Response.StatusCode = 403;
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }

        // true si se entro desde el menu Ventas y quien opera tiene "Ventas: Ver y modificar" (solo Postgres, ver
        // Negocio.PermisoVentasMenu). quien = el identificado en Ventas con la cuenta de produccion, o el propio usuario.
        private bool PuedeModificarDesdeVentas(bool desdeVentas, out Entidades.Usuario quien)
        {
            quien = null;
            if (!desdeVentas || !WebCore.Infrastructure.NegocioFactory.UsarPostgres || _usuarioActual == null) return false;
            quien = _usuarioActual.EsUsuarioProduccion ? ObtenerOperadorModulo("Ventas") : _usuarioActual;
            return Negocio.PermisoVentasMenu.PuedeModificar(quien);
        }

        // Calcula en ViewBag los permisos de "Modificar venta" / "Cambiar forma de pago" de una venta, con el vendedor
        // que corresponda (el operador de la pestaña POS si desdePos, si no el usuario actual). Lo usan DetalleVenta y
        // DetalleVentaResumen para que el panel del listado y el detalle completo apliquen exactamente las mismas reglas.
        private void CargarPermisosAccionesVenta(Entidades.Venta venta, bool desdePos, string posInstanceId)
        {
            // Desde el menu, "Ventas: Ver y modificar" alcanza para cualquier venta (2026-12-22); los links llevan
            // desdeVentas para que el POS en edicion y ModificarVenta apliquen ese permiso y no los del POS.
            bool porPermisoVentas = !desdePos && PuedeModificarDesdeVentas(true, out _);
            ViewBag.DesdeVentas = porPermisoVentas;
            var vendedor = desdePos ? ResolverOperadorPOS(posInstanceId, _usuarioActual) : _usuarioActual;
            var cierreVendedor = ObtenerCierreCajaActual(vendedor);
            ViewBag.PuedeModificarVenta = desdePos
                ? PuedeModificarVentaOAutorizada(venta, vendedor, cierreVendedor, posInstanceId)
                : porPermisoVentas || PuedeModificarUltimaVenta(venta, vendedor, cierreVendedor);
            ViewBag.MotivoNoPuedeModificarVenta = (bool)ViewBag.PuedeModificarVenta ? "" : ObtenerMotivoNoPuedeModificarUltimaVenta(venta, vendedor, cierreVendedor);
            // Operador del POS SIN el permiso de modificar ventas: se le ofrece pedir la autorizacion de otro usuario
            // (boton "requiere autorizacion"). Con el permiso, todo queda como antes (2026-11-03).
            ViewBag.PuedeSolicitarAutorizacionModificar = desdePos && !(bool)ViewBag.PuedeModificarVenta
                && !WebCore.Helpers.AutorizacionProvisoriaPosHelper.TienePermiso(
                    _oUsuarioN, vendedor, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta);
            ViewBag.PuedeCambiarFormaPago = porPermisoVentas || PuedeCambiarFormaPago(venta, vendedor, cierreVendedor);
            ViewBag.MotivoNoPuedeCambiarFormaPago = (bool)ViewBag.PuedeCambiarFormaPago ? "" : ObtenerMotivoNoPuedeCambiarFormaPago(venta, vendedor, cierreVendedor);
            // Los links de modificar llevan la misma pestaña, para que el POS en edicion reconozca al mismo operador.
            ViewBag.PosInstanceIdDetalle = desdePos ? (posInstanceId ?? "") : "";
        }

        // GET: Ventas/DetalleVentaResumen/5 -- panel de solo lectura que se despliega dentro de la tarjeta de los
        // listados (Ventas, Mis ventas) sin salir de la pantalla (docs/DECISIONS.md, 2026-10-28). Mismos guardas que
        // DetalleVenta (registro reservado, operador de produccion fuera del modo modal y PuedeVerDetalleVenta). Es un pedido AJAX: los
        // fallos devuelven un codigo HTTP con mensaje corto (nunca un redirect), que el panel muestra tal cual.
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult DetalleVentaResumen(int id, bool modal = false, bool desdePos = false, string posInstanceId = "", string returnUrl = "")
        {
            if (!modal && _usuarioActual.EsUsuarioProduccion && ObtenerOperadorModulo("Ventas") == null)
                return StatusCode(401, "La autorización del vendedor venció. Recargá la página e ingresá de nuevo.");

            Entidades.Venta venta = _oVentaN.getVentaById(id);
            if (venta == null)
                return NotFound("No se encontró la venta.");
            if (!PuedeVerDetalleVenta(venta, desdePos, posInstanceId))
                return StatusCode(403, WebCore.Helpers.PermisosAcciones.MensajeDetalleVenta);

            ViewBag.ModoModal = modal;
            ViewBag.DesdePOS = desdePos;
            // Eliminar solo desde Ventas (no desde Mis ventas ni el POS).
            ViewBag.PuedeEliminarVentas = !modal && !desdePos && PuedeEliminarVentas();
            // returnUrl solo se usa para el link "Abrir detalle": se descarta si no es una ruta local (no open redirect).
            ViewBag.ReturnUrlDetalle = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action("Index", "Ventas");
            ViewBag.TieneFacturaVenta = _oVentaN.existeFactuElectParaVenta(venta.IdVenta) > 0;
            ViewBag.IdNotaCreditoVenta = _oVentaN.existeNotaCreditoParaVenta(venta.IdVenta);
            ViewBag.TieneNotaCreditoVenta = (int)ViewBag.IdNotaCreditoVenta > 0;
            CargarPermisosAccionesVenta(venta, desdePos, posInstanceId);

            return PartialView("_DetalleVentaResumen", venta);
        }

        // GET: Ventas/DetalleFacturaResumen/5 -- panel de solo lectura de la tarjeta del listado de Facturas.
        // Mismos guardas que DetalleFactura (registro reservado de la venta asociada).
        public IActionResult DetalleFacturaResumen(int id, string returnUrl = "")
        {
            var factura = _oVentaN.getFactuElecById(id);
            if (factura == null || factura.Id <= 0)
                return NotFound("No se encontró la factura.");

            var venta = factura.Venta ?? _oVentaN.getVentaById(factura.IdVenta);
            if (venta == null)
                return NotFound("No se encontró la venta asociada.");

            if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, venta.IdVenta))
                return DenegarRegistroReservado();
            if (!PuedeVerComprobante(venta))
                return StatusCode(403, WebCore.Helpers.PermisosAcciones.MensajeDetalleVenta);

            var model = new FacturaDetalleVm
            {
                Factura = factura,
                Venta = venta,
                ReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : Url.Action("Facturas", "Ventas"),
                FacturaAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? ObtenerFacturaAsociadaVenta(venta.IdVenta, !factura.EsPrueba) : null,
                NotaCreditoAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? null : ObtenerNotaCreditoAsociadaVenta(venta.IdVenta, !factura.EsPrueba)
            };

            return PartialView("_DetalleFacturaResumen", model);
        }

        public IActionResult DetalleFactura(int id, string returnUrl = "")
        {
            var factura = _oVentaN.getFactuElecById(id);
            if (factura == null || factura.Id <= 0)
                return NotFound();

            var venta = factura.Venta ?? _oVentaN.getVentaById(factura.IdVenta);
            if (venta == null)
                return NotFound();

            if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, venta.IdVenta))
                return DenegarRegistroReservado();
            if (!PuedeVerComprobante(venta))
                return DenegarDetalleVenta(false);

            var model = new FacturaDetalleVm
            {
                Factura = factura,
                Venta = venta,
                ReturnUrl = DecodeReturnUrlIfNeeded(returnUrl),
                FacturaAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? ObtenerFacturaAsociadaVenta(venta.IdVenta, !factura.EsPrueba) : null,
                NotaCreditoAsociada = EsNotaCreditoAfip(factura.CodTipoCbteAfip) ? null : ObtenerNotaCreditoAsociadaVenta(venta.IdVenta, !factura.EsPrueba)
            };

            return View("~/Views/Ventas/DetalleFactura.cshtml", model);
        }

        // GET /Ventas/NuevaFacturaSinVenta -- arma el DTO "en blanco" para el formulario de
        // facturacion manual (sin venta de productos real detras, ver docs/DECISIONS.md). Modal de
        // Factura Electronica (2026-09-06, retomado -- ver docs/DECISIONS.md): ahora SI devuelve la
        // vista rica (_FacturaElectronica.cshtml, port literal de Web/Views/Ventas/
        // _FacturaElectronica.cshtml) en vez de JSON -- gap ya cerrado, WebCore.VentasFacturaModal
        // la consume igual que el clasico (GET + inyeccion AJAX en #contenedorFacturaElectronica).
        [HttpGet]
        public IActionResult NuevaFacturaSinVenta(int idTitular = 0, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                return NuevaFacturaSinVentaInterno(idTitular);
            }
            catch (Exception ex)
            {
                // Titulares fiscales: un titular no disponible o un error al resolverlo vuelve como JSON que el JS ya muestra.
                _logger.LogWarning(ex, "No se pudo abrir el formulario de factura sin venta.");
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        private IActionResult NuevaFacturaSinVentaInterno(int idTitular)
        {
            var user = _usuarioActual;
            var sucursal = _oSucursalN.findById(user.IdSucursal);
            if (sucursal == null)
                return Json(new { ok = false, msg = "Sucursal inválida" });

            var ventaVacia = new Entidades.Venta
            {
                IdVenta = 0,
                Sucursal = sucursal,
                Persona = new Entidades.Persona(),
                LineasVenta = new List<Entidades.LineaVenta>(),
                FormaPago = Entidades.Venta.formaPagoEnum.Efectivo.ToString(),
                Observaciones = "",
                FechaVenta = DateTime.Now
            };

            var dto = BuildFacturaDTO(ventaVacia, new Entidades.FacturaElectronica(), idTitular > 0 ? idTitular : (int?)null);
            PrepararOpcionesTitulares(ventaVacia, dto);
            dto.IdVenta = 0;
            dto.NroDocAfip = "";
            dto.RazonSocialAFIP = "";
            dto.CondicionIvaAFIP = "Consumidor Final";
            dto.DomicilioAFIP = "";
            dto.AgruparItemUnitario = true;

            var alicuotasDt = _oCorteN.obtenerAlicuotasIva(false);
            ViewBag.AlicuotasIva = alicuotasDt.AsEnumerable()
                .Select(r => new WebCore.Models.AlicuotaIvaVm { IdIva = Convert.ToInt32(r["idIva"]), Iva = Convert.ToDouble(r["iva"]) })
                .ToList();

            ViewBag.SucursalNombreFactura = !string.IsNullOrWhiteSpace(sucursal.SucursalNombre) ? sucursal.SucursalNombre : sucursal.sucursal;
            ViewBag.EsSinVenta = true;

            ViewBag.EntornoAfipHomologacion = EmpresaEnHomologacionAfip(); // banner "MODO PRUEBA" del modal
            return PartialView("~/Views/Ventas/_FacturaElectronica.cshtml", dto);
        }

        // POST /Ventas/CrearVentaManualParaFactura -- crea una venta real minima (Efectivo, sin
        // cta.cte, 1 linea con el total ingresado a mano) para poder facturarla con el circuito
        // normal de GenerarFactura sin tocarlo. La linea se borra despues, una vez que la factura
        // ya tiene CAE (ver LimpiarLineasVentaManual).
        [HttpPost]
        public IActionResult CrearVentaManualParaFactura(int idPersona, decimal montoTotal, int idAlicuotaIva, float alicuotaIva, int idTitular = 0, int cbteTipo = 0, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                if (idPersona <= 0)
                    return Json(new { ok = false, msg = "Seleccioná un cliente." });

                if (montoTotal <= 0)
                    return Json(new { ok = false, msg = "El monto total debe ser mayor a cero." });

                var user = _usuarioActual;
                var persona = _oPersonaN.findById(idPersona);
                if (persona == null)
                    return Json(new { ok = false, msg = "Cliente inválido" });

                var sucursal = _oSucursalN.findById(user.IdSucursal);
                if (sucursal == null)
                    return Json(new { ok = false, msg = "Sucursal inválida" });

                // Titulares fiscales: se valida el titular, su certificado y la letra ANTES de crear la venta manual, asi un
                // rechazo no deja una venta huerfana en Efectivo.
                if (sucursal.Empresa != null)
                {
                    var emisorRes = _oTitularN != null
                        ? _oTitularN.ResolverEmisor(sucursal.Empresa, sucursal, idTitular > 0 ? idTitular : (int?)null)
                        : Entidades.ResultadoEmisor.Correcto(Entidades.EmisorFiscal.Legado(sucursal.Empresa, sucursal));
                    if (!emisorRes.Ok)
                        return Json(new { ok = false, codigo = emisorRes.Codigo, msg = emisorRes.Mensaje });
                    if (!emisorRes.Emisor.EsPredeterminado && !emisorRes.Emisor.TieneCertificado)
                        return Json(new { ok = false, codigo = "SIN_CERTIFICADO", msg = "El titular " + emisorRes.Emisor.RazonSocial + " no tiene certificado de ARCA cargado." });

                    int tipoEsperado = new Entidades.FacturaElectronica().getCodTipoCbteAFIP(emisorRes.Emisor.EsRRII, persona.RequiereFacturaA(), false);
                    if (cbteTipo > 0 && cbteTipo != tipoEsperado)
                        return Json(new { ok = false, codigo = "LETRA_CAMBIO", tipoEsperado, msg = "La letra del comprobante cambió según el titular y el cliente: revisá el tipo y volvé a intentar." });
                }

                var productoPlaceholder = _oCorteN.ObtenerCortesPorEmpresa(user.IdEmpresa, false).FirstOrDefault();
                if (productoPlaceholder == null)
                    return Json(new { ok = false, msg = "No hay ningún producto cargado para esta empresa." });

                var venta = new Entidades.Venta
                {
                    IdVenta = 0,
                    Persona = persona,
                    Sucursal = sucursal,
                    TipoVenta = "Caja",
                    FechaVenta = DateTime.Now,
                    Turno = "",
                    DiaFestivo = "",
                    Observaciones = "Factura manual sin venta asociada",
                    NroRemito = "",
                    FormaPago = Entidades.Venta.formaPagoEnum.Efectivo.ToString(),
                    EnCtaCte = false,
                    TipoComprobante = Convert.ToChar(Entidades.Venta.tipoComprobanteEnum.X.ToString()),
                    Vendedor = user,
                    LineasVenta = new List<Entidades.LineaVenta>
                    {
                        new Entidades.LineaVenta
                        {
                            Corte = productoPlaceholder,
                            KgsTotalCalculado = 1,
                            CantKg = 1,
                            PrecioKg = (float)montoTotal,
                            Bonificacion = 0,
                            Estado = Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado),
                            IndexAnulado = Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado),
                            PesoBalanza = false,
                            IdExpendio = 0
                        }
                    }
                };

                int idVenta = _oVentaN.agregarVenta(venta);

                _oVentaN.actualizarAlicuotaLineaVenta(venta.LineasVenta[0].IdLineaVenta, idAlicuotaIva, alicuotaIva);

                return Json(new { ok = true, idVenta });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error creando la venta manual: " + ex.Message });
            }
        }

        // POST /Ventas/GenerarFactura -- llama a AFIP.GenerarFacturaService (produccion real, ver
        // docs/DECISIONS.md) y persiste el resultado. Logica identica a Web clasico: MapDtoToFactura
        // + AFIP.GenerarFacturaService.GenerarFactura, sin cambios.
        // El original postea esto como form-urlencoded (Web/Scripts/app/factura-electronica.js,
        // $form.serialize()), no JSON -- FacturaElectronicaDto se bindea por defecto desde los
        // campos del form (mismo binder implicito que MVC5), sin [FromBody].
        [HttpPost]
        public IActionResult GenerarFactura(FacturaElectronicaDto dto, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                if (dto == null)
                    return Json(new { ok = false, msg = "No se recibieron datos de la factura." });

                // Cuenta corriente reservada: no se factura (ni edita una factura de) una venta que el
                // usuario restringido no puede ver.
                if (dto.IdVenta > 0 && _ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, dto.IdVenta))
                    return Json(new { ok = false, msg = WebCore.Helpers.ProtegerRegistroReservadoFilter.MensajeDenegado });

                var factura = MapDtoToFactura(dto);

                // Editar una factura ya emitida (F.C. Electronica, boton "Factura" del post-venta,
                // 2026-09-06 -- ver docs/DECISIONS.md). Port literal de Web/Controllers/
                // VentasController.cs:1967-2012, gap real detectado al portar la vista rica: sin
                // esta rama, reenviar el form con dto.IdFactura>0 caia en el chequeo de idempotencia
                // de abajo y devolvia {ok:true, already:true} SIN GUARDAR los cambios de FormaPago/
                // Observaciones/DescItemUnitario que la UI si deja editar cuando ya-emitida=1 -- los
                // campos fiscales ya reportados a AFIP se restauran desde facturaExistente sin
                // importar lo que mande el cliente (defensa en profundidad, la UI ya los deja
                // readonly/disabled pero el servidor no confia en eso).
                if (dto.IdFactura > 0)
                {
                    if (factura.Venta == null)
                        return Json(new { ok = false, msg = "Venta no encontrada" });

                    var facturaExistente = _oVentaN.getFactuElecById(dto.IdFactura);
                    if (facturaExistente == null)
                        return Json(new { ok = false, msg = "Factura no encontrada" });

                    factura.EsPrueba = facturaExistente.EsPrueba; // el entorno de emision no se edita
                    factura.PtoVtaAfip = facturaExistente.PtoVtaAfip;
                    factura.CodTipoCbteAfip = facturaExistente.CodTipoCbteAfip;
                    factura.DescTipoCbteAfip = facturaExistente.DescTipoCbteAfip;
                    factura.NroCbteAfip = facturaExistente.NroCbteAfip;
                    factura.FechaEmisionAfip = facturaExistente.FechaEmisionAfip;
                    factura.TipoDocAfip = facturaExistente.TipoDocAfip;
                    factura.NroDocAfip = facturaExistente.NroDocAfip;
                    factura.RazonSocialAFIP = facturaExistente.RazonSocialAFIP;
                    factura.CondicionIvaAFIP = facturaExistente.CondicionIvaAFIP;
                    factura.DomicilioAFIP = facturaExistente.DomicilioAFIP;
                    factura.CondicionVenta = facturaExistente.CondicionVenta;
                    factura.PorcentajeFacturacion = facturaExistente.PorcentajeFacturacion;
                    factura.ImporteNetoGravado = facturaExistente.ImporteNetoGravado;
                    factura.Iva = facturaExistente.Iva;
                    factura.ImporteTotal = facturaExistente.ImporteTotal;
                    factura.CAE1 = facturaExistente.CAE1;
                    factura.FecVtoCAE = facturaExistente.FecVtoCAE;

                    _oVentaN.addOrEditFactuElec(factura);

                    return Json(new
                    {
                        ok = true,
                        updated = true,
                        facturaId = dto.IdFactura,
                        ventaId = dto.IdVenta,
                        msg = "Factura actualizada correctamente"
                    });
                }

                if (factura.Venta == null)
                    return Json(new { ok = false, msg = "Venta no encontrada" });

                int idFactExistente = _oVentaN.esVentaSinFacturar(factura.Venta.IdVenta, false, IgnorarFacturasPrueba);
                if (idFactExistente > 0)
                {
                    var fExist = _oVentaN.getFactuElecById(idFactExistente);
                    return Json(new
                    {
                        ok = true,
                        already = true,
                        facturaId = idFactExistente,
                        nro = fExist?.NroCbteAfip,
                        cae = fExist?.CAE1,
                        mensaje = "Ya existe una factura asociada a esta venta"
                    });
                }

                string errorEntorno = ValidarEntornoAfipSoportado();
                if (errorEntorno != null)
                    return Json(new { ok = false, msg = errorEntorno });

                // Titulares fiscales: emisor con el que se factura (el pedido en el modal, el de la sucursal o el principal).
                var emisorRes = ResolverEmisorParaVenta(factura.Venta, dto.IdTitular > 0 ? dto.IdTitular : (int?)null);
                if (!emisorRes.Ok)
                    return Json(new { ok = false, codigo = emisorRes.Codigo, msg = emisorRes.Mensaje });
                var emisor = emisorRes.Emisor;

                // La letra se FUERZA segun el emisor y el cliente (titular no RI -> C; RI + cliente RI o monotributista -> A;
                // RI + otra condicion -> B): si el modal mando otra (modal desactualizado) se avisa y se reabre.
                int tipoEsperado = factura.getCodTipoCbteAFIP(emisor.EsRRII, factura.Venta.Persona.RequiereFacturaA(), false);
                if (factura.CodTipoCbteAfip != tipoEsperado)
                    return Json(new
                    {
                        ok = false,
                        codigo = "LETRA_CAMBIO",
                        tipoEsperado,
                        msg = "La letra del comprobante cambió según el titular y el cliente: volvé a abrir la factura."
                    });

                if (!emisor.EsPredeterminado && !emisor.TieneCertificado)
                    return Json(new { ok = false, codigo = "SIN_CERTIFICADO", msg = "El titular " + emisor.RazonSocial + " no tiene certificado de ARCA cargado." });

                var afipSvc = new AFIP.GenerarFacturaService(factura.Venta, _env.ContentRootPath,
                    _afip.Crear(emisor, AFIP.AfipEntorno.EsHomologacion(factura.Venta.Sucursal?.Empresa?.Entorno_HOMO_PROD)), emisor);
                var afipRes = afipSvc.GenerarFactura(factura, false);

                if (!afipRes.Ok)
                {
                    try
                    {
                        var factErr = new Entidades.FacturaElectronica
                        {
                            IdVenta = factura.Venta.IdVenta,
                            EsPrueba = afipSvc.EsHomologacion,
                            Error = true,
                            MensajeError = afipRes.Mensaje,
                            FechaError = DateTime.Now
                        };
                        emisor.CopiarA(factErr);
                        _oVentaN.addOrEditFactuElec(factErr);
                    }
                    catch
                    {
                        // no bloquear la respuesta por fallo al guardar el error
                    }

                    return Json(new { ok = false, msg = "AFIP: " + afipRes.Mensaje });
                }

                try
                {
                    _oVentaN.addOrEditFactuElec(afipRes.Factura);
                }
                catch (Exception saveEx)
                {
                    return Json(new { ok = false, msg = "Error guardando factura en BD: " + saveEx.Message });
                }

                int idGuardado = _oVentaN.esVentaSinFacturar(factura.Venta.IdVenta, false, IgnorarFacturasPrueba);
                var facturaGuardada = idGuardado > 0 ? _oVentaN.getFactuElecById(idGuardado) : factura;
                // Venta cobrada con Mercado Pago Point: queda con que titular se facturo (auditado si no es el que cobro).
                RegistrarTitularFacturaPoint(factura.Venta.IdVenta, emisor.IdTitular);

                return Json(new
                {
                    ok = true,
                    facturaId = idGuardado,
                    nro = facturaGuardada?.NroCbteAfip,
                    cae = facturaGuardada?.CAE1,
                    mensaje = afipRes.Mensaje ?? "Factura generada correctamente"
                });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error generando factura", error = ex.Message });
            }
        }

        // POST /Ventas/GenerarNotaCredito -- port 2026-09-05 (ver docs/DECISIONS.md), autorizado
        // explicitamente por el usuario para probar con montos reales chicos. Mismo mecanismo que
        // GenerarFactura (AFIP.GenerarFacturaService.GenerarNotaCredito, ya existente y probado en
        // produccion real por el mini-spike de facturacion) -- solo cambia esNotaCredito=true y que
        // se manda la factura ASOCIADA (origen) ademas de la nota nueva.
        // Recorte deliberado respecto al original: NO se porto la opcion "AnularVenta" (clona la
        // venta entera como venta anulada, Web/Controllers/VentasController.cs:3285
        // ClonarVentaParaNotaCredito) -- es una pieza separada y mas grande (afecta reportes/stock),
        // fuera del alcance de "probar que la nota de credito real contra AFIP funciona". Si se
        // necesita mas adelante, portar aparte.
        // Verificado contra AFIP produccion real el mismo dia: Nota de Credito B real nro
        // 00000004, CAE 86361677370904, revirtiendo la Factura B 00056387 (CAE 86361666170878)
        // emitida en la misma sesion -- ver docs/DECISIONS.md.
        [HttpPost]
        public IActionResult GenerarNotaCredito(int idFactura, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                if (idFactura <= 0)
                    return Json(new { ok = false, msg = "Factura origen inválida" });

                var facturaOrigen = _oVentaN.getFactuElecById(idFactura);
                if (facturaOrigen == null || facturaOrigen.Id <= 0)
                    return Json(new { ok = false, msg = "No se encontró la factura origen" });

                if (EsNotaCreditoAfip(facturaOrigen.CodTipoCbteAfip))
                    return Json(new { ok = false, msg = "La nota de crédito debe generarse desde una factura emitida" });

                if (string.IsNullOrWhiteSpace(facturaOrigen.CAE1))
                    return Json(new { ok = false, msg = "La factura origen no tiene CAE válido" });

                var venta = facturaOrigen.Venta ?? _oVentaN.getVentaById(facturaOrigen.IdVenta);
                if (venta == null)
                    return Json(new { ok = false, msg = "No se encontró la venta asociada" });

                if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, venta.IdVenta))
                    return Json(new { ok = false, msg = WebCore.Helpers.ProtegerRegistroReservadoFilter.MensajeDenegado });

                int idNotaExistente = _oVentaN.esVentaSinFacturar(venta.IdVenta, true, IgnorarFacturasPrueba);
                if (idNotaExistente > 0)
                {
                    var ncExistente = _oVentaN.getFactuElecById(idNotaExistente);
                    return Json(new
                    {
                        ok = true,
                        already = true,
                        facturaId = idNotaExistente,
                        nro = ncExistente?.NroCbteAfip,
                        cae = ncExistente?.CAE1,
                        mensaje = "Ya existe una nota de crédito asociada a esta venta",
                        detalleUrl = Url.Action("DetalleFactura", "Ventas", new { id = idNotaExistente })
                    });
                }

                facturaOrigen.Venta = venta;
                var notaCredito = CrearNotaCreditoDesdeFactura(facturaOrigen, venta);

                string errorEntorno = ValidarEntornoAfipSoportado();
                if (errorEntorno != null)
                    return Json(new { ok = false, msg = errorEntorno });

                // Una factura de prueba solo se puede anular con nota de credito de prueba (y una real,
                // con una real): AFIP rechazaria el comprobante asociado del otro entorno.
                if (facturaOrigen.EsPrueba != EmpresaEnHomologacionAfip())
                    return Json(new
                    {
                        ok = false,
                        msg = facturaOrigen.EsPrueba
                            ? "La factura es de PRUEBA (homologación): la empresa está en producción, no se puede emitir la nota de crédito."
                            : "La factura es de producción: la empresa está en modo prueba (homologación), no se puede emitir la nota de crédito."
                    });

                // Titulares fiscales: la NC sale SIEMPRE por el titular (CUIT, punto de venta, certificado) que emitio la
                // factura original, aunque la sucursal ya este asignada a otro o el titular este deshabilitado.
                var empresaNc = venta.Sucursal != null ? venta.Sucursal.Empresa : null;
                var emisor = _oTitularN != null
                    ? _oTitularN.EmisorDeFactura(facturaOrigen, empresaNc, venta.Sucursal)
                    : Entidades.EmisorFiscal.DesdeFactura(facturaOrigen, empresaNc, venta.Sucursal);
                // Titular compartido (2026-10-12): si el super-admin le cancelo la titularidad a esta empresa, no puede usar ese
                // certificado ni siquiera para anular una factura vieja; se destraba cuando el super-admin repone la titularidad.
                if (emisor.Revocado)
                    return Json(new { ok = false, codigo = "TITULAR_REVOCADO", msg = "La titularidad de " + emisor.RazonSocial + " fue cancelada por el administrador del sistema: no se puede emitir la nota de crédito con ese titular. Consultá con el administrador del sistema." });

                if (!emisor.EsPredeterminado && !emisor.TieneCertificado)
                    return Json(new { ok = false, codigo = "SIN_CERTIFICADO", msg = "El titular " + emisor.RazonSocial + " que emitió la factura ya no tiene certificado de ARCA cargado: no se puede emitir la nota de crédito." });

                var afipSvc = new AFIP.GenerarFacturaService(venta, _env.ContentRootPath,
                    _afip.Crear(emisor, AFIP.AfipEntorno.EsHomologacion(venta.Sucursal?.Empresa?.Entorno_HOMO_PROD)), emisor);
                var afipRes = afipSvc.GenerarNotaCredito(notaCredito, facturaOrigen);

                if (!afipRes.Ok)
                    return Json(new { ok = false, msg = "AFIP: " + afipRes.Mensaje });

                _oVentaN.addOrEditFactuElec(afipRes.Factura);

                int idNotaGenerada = _oVentaN.esVentaSinFacturar(venta.IdVenta, true, IgnorarFacturasPrueba);

                return Json(new
                {
                    ok = true,
                    facturaId = idNotaGenerada,
                    nro = afipRes.Factura?.NroCbteAfip,
                    cae = afipRes.Factura?.CAE1,
                    mensaje = "Nota de crédito generada correctamente",
                    detalleUrl = idNotaGenerada > 0 ? Url.Action("DetalleFactura", "Ventas", new { id = idNotaGenerada }) : null
                });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error generando nota de crédito", error = ex.Message });
            }
        }

        private static int MapearTipoNotaCreditoDesdeFactura(int codTipoCbteAfip)
        {
            if (codTipoCbteAfip == FacturaElectronica.codFacturaA_Afip) return FacturaElectronica.codNotaCreditoA_Afip;
            if (codTipoCbteAfip == FacturaElectronica.codFacturaB_Afip) return FacturaElectronica.codNotaCreditoB_Afip;
            if (codTipoCbteAfip == FacturaElectronica.codFacturaC_Afip) return FacturaElectronica.codNotaCreditoC_Afip;
            throw new InvalidOperationException("Tipo de factura no soportado para generar nota de crédito");
        }

        private static Entidades.FacturaElectronica CrearNotaCreditoDesdeFactura(Entidades.FacturaElectronica facturaOrigen, Entidades.Venta venta)
        {
            return new Entidades.FacturaElectronica
            {
                Venta = venta,
                IdVenta = venta.IdVenta,
                CodTipoCbteAfip = MapearTipoNotaCreditoDesdeFactura(facturaOrigen.CodTipoCbteAfip),
                FechaEmisionAfip = DateTime.Now,
                TipoDocAfip = facturaOrigen.TipoDocAfip,
                NroDocAfip = facturaOrigen.NroDocAfip,
                RazonSocialAFIP = facturaOrigen.RazonSocialAFIP,
                CondicionIvaAFIP = facturaOrigen.CondicionIvaAFIP,
                DomicilioAFIP = facturaOrigen.DomicilioAFIP,
                CondicionVenta = facturaOrigen.CondicionVenta,
                FormaPago = facturaOrigen.FormaPago,
                PorcentajeFacturacion = Convert.ToSingle(facturaOrigen.PorcentajeFacturacion),
                DescItemUnitario = facturaOrigen.DescItemUnitario ?? "",
                Observaciones = ""
            };
        }

        // POST /Ventas/LimpiarLineasVentaManual -- borra la linea temporal de una venta manual,
        // una vez que la factura ya fue emitida (tiene CAE).
        [HttpPost]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVenta")]
        public IActionResult LimpiarLineasVentaManual(int idVenta, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                if (idVenta <= 0)
                    return Json(new { ok = false, msg = "Venta inválida" });

                var venta = _oVentaN.getVentaById(idVenta);
                if (venta == null)
                    return Json(new { ok = false, msg = "Venta no encontrada" });

                if (venta.EnCtaCte || venta.FormaPago != Entidades.Venta.formaPagoEnum.Efectivo.ToString())
                    return Json(new { ok = false, msg = "Esta venta no corresponde a una factura manual." });

                _oVentaN.eliminarLineasVenta(idVenta);

                return Json(new { ok = true });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error limpiando la venta manual: " + ex.Message });
            }
        }

        // POST /Ventas/CerrarVentaSinFacturar -- boton "Cerrar venta sin facturar" del modal de
        // Factura Electronica (2026-09-06, retomado -- ver docs/DECISIONS.md). Port literal de
        // Web/Controllers/VentasController.cs:2261-2310: no borra nada, solo deja un registro de
        // FacturaElectronica marcado Error=true (mismo mecanismo que un fallo real de AFIP) para
        // que esVentaSinFacturar deje de considerar la venta pendiente de facturar.
        [HttpPost]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVenta")]
        public IActionResult CerrarVentaSinFacturar(int idVenta, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            try
            {
                if (idVenta <= 0)
                    return Json(new { ok = false, msg = "Venta inválida" });

                var venta = _oVentaN.getVentaById(idVenta);
                if (venta == null)
                    return Json(new { ok = false, msg = "Venta no encontrada" });

                int idFacturaExistente = _oVentaN.esVentaSinFacturar(idVenta, false, IgnorarFacturasPrueba);
                if (idFacturaExistente > 0)
                    return Json(new { ok = false, msg = "La venta ya tiene una factura electrónica registrada." });

                var factErr = new Entidades.FacturaElectronica
                {
                    IdVenta = idVenta,
                    Venta = venta,
                    Error = true,
                    MensajeError = "se forzo el cierre de la ventana sin facturar.",
                    FechaError = DateTime.Now
                };

                _oVentaN.addOrEditFactuElec(factErr);

                return Json(new { ok = true, ventaId = idVenta, forcedClose = true });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error cerrando la venta sin facturar", error = ex.Message });
            }
        }

        // GET /Ventas/PreviewFacturaDto?idVenta=X -- helper de verificacion para probar el flujo de
        // facturacion manual de punta a punta sin portar la vista rica _FacturaElectronica.cshtml
        // (828 lineas, fuera de alcance de este slice, ver docs/DECISIONS.md). Devuelve el mismo
        // BuildFacturaDTO que arma la UI real, ya computado contra la Persona real de la venta --
        // asi el caller (curl/Postman) puede tomar estos valores tal cual y postearlos a
        // GenerarFactura, en vez de adivinar CodTipoCbteAfip/TipoDocAfip/etc a mano.
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVenta")]
        public IActionResult PreviewFacturaDto(int idVenta, string posInstanceId = "")
        {
            string sinPermiso = MotivoSinPermisoFacturar(posInstanceId);
            if (sinPermiso != null) return Json(new { ok = false, msg = sinPermiso });

            var venta = _oVentaN.getVentaById(idVenta);
            if (venta == null)
                return Json(new { ok = false, msg = "Venta no encontrada" });

            var dto = BuildFacturaDTO(venta, new Entidades.FacturaElectronica());
            return Json(new { ok = true, dto });
        }

        // GET /Ventas/ImprimirTicket?id=X&mm=0 -- modal de Factura Electronica (2026-09-06,
        // retomado -- ver docs/DECISIONS.md). Port SOLO de la rama mm==0 de Web/Controllers/
        // VentasController.cs:1399-1422 ("ver factura ya emitida" / formulario para generarla),
        // que es html puro sin relacion con el resto del nombre "ImprimirTicket" -- se mantiene el
        // mismo nombre/ruta que el clasico porque VentasFacturaModal.abrir (modal-postventa.js,
        // window.AppUrls.ventasImprimir) llama a esta URL literal con mm=0 para ambos casos (venta
        // ya facturada o pendiente de facturar). mm!=0 (ticket ESC/POS via agente local) sigue
        // fuera de alcance -- devuelve el mismo JSON de error que ya usa este controller para lo no
        // portado, que el JS del modal ya sabe reconocer (VentasFacturaModal.abrir hace
        // dataType:'html' + un regex-sniff de {"ok":false...}).
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult ImprimirTicket(int id, int mm = 0, int idTitular = 0)
        {
            try
            {
                var venta = _oVentaN.getVentaById(id);
                if (venta == null)
                    return Json(new { ok = false, msg = "Venta no encontrada" });
                if (!PuedeVerComprobante(venta)) return DenegarComprobanteJson();

                if (mm != 0)
                    return Json(new { ok = false, msg = "Impresión de ticket ESC/POS no disponible en este sistema." });

                var factuElec = ObtenerFacturaAsociadaVenta(venta.IdVenta) ?? new Entidades.FacturaElectronica();
                var notaCreditoAsociada = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
                ViewBag.NotaCreditoAsociadaId = notaCreditoAsociada != null ? notaCreditoAsociada.Id : 0;

                // idTitular (titulares fiscales): titular elegido para ESTA factura; 0 = el de la sucursal. Una factura ya
                // emitida ignora el pedido y muestra el titular que la emitio.
                var dto = BuildFacturaDTO(venta, factuElec, idTitular > 0 ? idTitular : (int?)null);
                PrepararOpcionesTitulares(venta, dto);
                ViewBag.SucursalNombreFactura = venta.Sucursal != null
                    ? (!string.IsNullOrWhiteSpace(venta.Sucursal.SucursalNombre) ? venta.Sucursal.SucursalNombre : venta.Sucursal.sucursal)
                    : "";

                ViewBag.EntornoAfipHomologacion = EmpresaEnHomologacionAfip(); // banner "MODO PRUEBA" del modal
                return PartialView("~/Views/Ventas/_FacturaElectronica.cshtml", dto);
            }
            catch (Exception ex)
            {
                // El JS del modal reconoce {"ok":false,...} y lo muestra; antes una excepcion era un 500 generico.
                _logger.LogWarning(ex, "No se pudo abrir la factura electrónica de la venta {IdVenta}.", id);
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        // ===== Titulares fiscales (2026-10-09, ver docs/DECISIONS.md "Titulares fiscales por empresa y por sucursal") =====

        // Titular con el que se factura una venta nueva: el pedido (elegido en el modal, vale solo para esa factura), el de
        // la sucursal de la venta, o el principal. Con SQL Server (sin titulares) devuelve los datos de la empresa de siempre.
        private Entidades.ResultadoEmisor ResolverEmisorParaVenta(Entidades.Venta venta, int? idTitular)
        {
            var empresa = venta.Sucursal.Empresa;
            if (_oTitularN == null)
                return Entidades.ResultadoEmisor.Correcto(Entidades.EmisorFiscal.Legado(empresa, venta.Sucursal));

            return _oTitularN.ResolverEmisor(empresa, venta.Sucursal, idTitular);
        }

        // Emisor para mostrar o imprimir: una factura ya emitida usa SIEMPRE el titular guardado en el comprobante; una
        // nueva, el que corresponde a la sucursal (o el pedido). Si el titular asignado a la sucursal no se puede usar
        // (por ejemplo quedo sin punto de venta) se muestra el principal para que el vendedor pueda elegir otro en el modal.
        private Entidades.EmisorFiscal ResolverEmisorDto(Entidades.Venta venta, Entidades.FacturaElectronica factuElec, int? idTitular)
        {
            var empresa = venta.Sucursal != null ? venta.Sucursal.Empresa : null;
            if (factuElec != null && factuElec.Id > 0)
                return Entidades.EmisorFiscal.DesdeFactura(factuElec, empresa, venta.Sucursal);

            var resultado = ResolverEmisorParaVenta(venta, idTitular);
            if (resultado.Ok) return resultado.Emisor;

            if (idTitular.HasValue && idTitular.Value > 0)
                throw new InvalidOperationException(resultado.Mensaje);

            _logger.LogWarning("El titular de facturación de la sucursal {IdSucursal} no se pudo usar ({Codigo}): se muestra el titular principal.",
                venta.Sucursal.IdSucursal, resultado.Codigo);
            var principal = _oTitularN.ObtenerPrincipal(empresa.IdEmpresa);
            var alternativo = _oTitularN.ResolverEmisor(empresa, venta.Sucursal, principal == null ? (int?)null : principal.IdTitular);
            if (!alternativo.Ok) throw new InvalidOperationException(alternativo.Mensaje);
            return alternativo.Emisor;
        }

        // Datos para el selector "Facturar a nombre de" y la sugerencia del modal de factura (solo facturas nuevas con 2 o
        // mas titulares habilitados): el JSON viaja embebido en el modal (id feTitularesData) y el JS actualiza el bloque del
        // emisor, el punto de venta y la letra sin recargar el modal. Cada titular lleva su estado: sin punto de venta en esta
        // sucursal, sin certificado, vencido. Se arma solo al abrir el modal (leer el .pfx de cada titular cuesta).
        private void PrepararOpcionesTitulares(Entidades.Venta venta, FacturaElectronicaDto dto)
        {
            ViewBag.MostrarSelectorTitular = false;
            ViewBag.TitularesJson = "";
            if (_oTitularN == null || dto.IdFactura > 0 || venta.Sucursal == null || venta.Sucursal.Empresa == null) return;

            var empresa = venta.Sucursal.Empresa;
            var opciones = _oTitularN.OpcionesParaSucursal(empresa, venta.Sucursal);
            if (opciones.Count < 2) return;

            bool homologacion = AFIP.AfipEntorno.EsHomologacion(empresa.Entorno_HOMO_PROD);
            var titulares = _oTitularN.Listar(empresa.IdEmpresa, true).ToDictionary(t => t.IdTitular);
            foreach (var o in opciones.Where(x => x.TieneCertificado && titulares.ContainsKey(x.IdTitular)))
            {
                var info = _certificadoEstado.LeerTitular(empresa, titulares[o.IdTitular], homologacion);
                o.VenceCertificado = info.Vence;
                if (info.Estado == AFIP.EstadoCertificado.Vencido)
                {
                    o.Disponible = false;
                    o.Motivo = "Certificado de ARCA vencido el " + (info.Vence.HasValue ? info.Vence.Value.ToString("dd/MM/yyyy") : "");
                }
                else if (info.Estado == AFIP.EstadoCertificado.Ilegible || info.Estado == AFIP.EstadoCertificado.SinCertificado)
                {
                    o.Disponible = false;
                    o.Motivo = "No se puede leer el certificado de ARCA de este titular.";
                }
            }

            ViewBag.MostrarSelectorTitular = true;
            ViewBag.TitularesJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                actual = dto.IdTitular,
                // Condiciones de IVA del cliente que reciben Factura A de un titular RI (una sola fuente: Persona.RequiereFacturaA).
                reglaA = new[] { Entidades.Persona.codIvaRRII_Afip, Entidades.Persona.codIvaMonotributo_Afip },
                tipos = new { A = Entidades.FacturaElectronica.codFacturaA_Afip, B = Entidades.FacturaElectronica.codFacturaB_Afip, C = Entidades.FacturaElectronica.codFacturaC_Afip },
                titulares = opciones.Select(o => new
                {
                    id = o.IdTitular,
                    nombre = o.Nombre,
                    cuit = o.Cuit.ToString(),
                    esRRII = o.EsRRII,
                    principal = o.EsPredeterminado,
                    pto = o.PuntoVenta,
                    disponible = o.Disponible,
                    motivo = o.Motivo,
                    vence = o.VenceCertificado.HasValue ? o.VenceCertificado.Value.ToString("dd/MM/yyyy") : null
                })
            });
        }

        // GET /Ventas/SugerenciaTitular?idVenta=X -- antes de abrir el modal de factura: si el cliente es Responsable
        // Inscripto, el titular de la sucursal NO lo es (solo puede emitir C) y la empresa tiene un titular RI disponible, se
        // sugiere facturar con ese titular (solo para esa factura). Es una sugerencia: cualquier falla o falta de datos
        // responde "sin sugerencia" y el modal se abre igual.
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVenta")]
        public IActionResult SugerenciaTitular(int idVenta)
        {
            try
            {
                if (_oTitularN == null) return Json(new { ok = true, sugerir = false });

                var venta = _oVentaN.getVentaById(idVenta);
                if (venta == null || venta.Persona == null || venta.Sucursal == null || venta.Sucursal.Empresa == null)
                    return Json(new { ok = true, sugerir = false });

                var facturaExistente = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                if (facturaExistente != null && facturaExistente.Id > 0)
                    return Json(new { ok = true, sugerir = false });

                var emisor = ResolverEmisorDto(venta, new Entidades.FacturaElectronica(), null);
                var candidatos = _oTitularN.TitularesRIParaCliente(venta.Sucursal.Empresa, venta.Sucursal, emisor, venta.Persona.IdIva);
                if (candidatos.Count == 0) return Json(new { ok = true, sugerir = false });

                return Json(new
                {
                    ok = true,
                    sugerir = true,
                    cliente = venta.Persona.razonSocial,
                    actual = new { id = emisor.IdTitular ?? 0, nombre = emisor.RazonSocial },
                    opciones = candidatos.Select(c => new { id = c.IdTitular, nombre = c.Nombre, cuit = c.Cuit.ToString() })
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo evaluar la sugerencia de titular para la venta {IdVenta}.", idVenta);
                return Json(new { ok = true, sugerir = false });
            }
        }

        private FacturaElectronicaDto BuildFacturaDTO(Entidades.Venta venta, Entidades.FacturaElectronica factuElec, int? idTitular = null)
        {
            var dto = new FacturaElectronicaDto();
            bool facturaYaGenerada = factuElec != null && factuElec.Id > 0;
            var emisor = ResolverEmisorDto(venta, factuElec, idTitular);

            dto.IdVenta = venta.IdVenta;
            dto.IdFactura = factuElec.Id;
            dto.EsPrueba = factuElec.EsPrueba;
            dto.IdTitular = emisor.IdTitular ?? 0;
            dto.EmisorEsRRII = emisor.EsRRII;
            dto.ClienteIdIva = venta.Persona != null ? venta.Persona.IdIva : 0;

            // El tipo se FUERZA segun el emisor y el cliente: titular no RI -> C; RI + cliente RI o monotributista -> A;
            // RI + otra condicion -> B. Una factura ya emitida conserva el suyo.
            dto.CodTipoCbteAfip = factuElec.CodTipoCbteAfip == 0 ?
                factuElec.getCodTipoCbteAFIP(emisor.EsRRII, venta.Persona.RequiereFacturaA(), false) :
                factuElec.CodTipoCbteAfip;
            dto.DescTipoCbteAfip = factuElec.DescTipoCbteAfip;
            dto.LetraCbte = factuElec.getLetraId_TipoCbte(dto.CodTipoCbteAfip).ToString();
            dto.NroCbteAfip = factuElec.NroCbteAfip;
            dto.FechaEmisionAfip = factuElec.Id > 0
                ? factuElec.FechaEmisionAfip
                : venta.FechaVenta;

            // Datos del emisor: los del titular con el que se factura (o los guardados en la factura ya emitida).
            dto.PtoVtaAfip = emisor.PuntoVenta.ToString();
            dto.EmisorRazonSocial = emisor.RazonSocial;
            dto.EmisorCUIT = emisor.Cuit.ToString();
            dto.EmisorCondicionIVA = emisor.CondicionIVA;
            dto.EmisorDomicilio = emisor.DomicilioModal;
            dto.EmisorDomicilioTicket = emisor.Domicilio;
            dto.EmisorIngresosBrutos = emisor.Iibb.ToString();
            dto.EmisorInicioActividad = (emisor.InicioActividad ?? DateTime.MinValue).ToString("dd/MM/yyyy");

            dto.TipoDocAfip = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.TipoDocAfip)
                ? factuElec.TipoDocAfip
                : (venta.Persona.IdIva == Entidades.FacturaElectronica.codCF_IvaAfip ?
                    Entidades.FacturaElectronica.codTipoDoc_SinIdentif : Entidades.FacturaElectronica.codTipoDoc_CUIT).ToString();
            dto.NroDocAfip = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.NroDocAfip)
                ? factuElec.NroDocAfip
                : venta.Persona.Cuit?.Replace("-", "");
            dto.RazonSocialAFIP = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.RazonSocialAFIP)
                ? factuElec.RazonSocialAFIP
                : venta.Persona.razonSocial;
            dto.CondicionIvaAFIP = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.CondicionIvaAFIP)
                ? factuElec.CondicionIvaAFIP
                : venta.Persona.Iva;
            dto.DomicilioAFIP = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.DomicilioAFIP)
                ? factuElec.DomicilioAFIP
                : $"{venta.Persona.Domicilio} - {venta.Persona.Ciudad}";
            dto.Whatsapp = venta.Persona.Telefono;

            dto.CondicionVenta = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.CondicionVenta)
                ? factuElec.CondicionVenta
                : dto.CondicionVenta;
            dto.FormaPago = facturaYaGenerada && !string.IsNullOrWhiteSpace(factuElec.FormaPago)
                ? factuElec.FormaPago
                : venta.FormaPago + (venta.PagoMixtoEfectivo > 0 ? " | Efectivo" : "");
            dto.PorcentajeFacturacion = facturaYaGenerada
                ? Convert.ToDecimal(factuElec.PorcentajeFacturacion)
                : 100m;
            dto.DescItemUnitario = facturaYaGenerada ? (factuElec.DescItemUnitario ?? "") : "";
            dto.AgruparItemUnitario = !string.IsNullOrWhiteSpace(dto.DescItemUnitario);
            dto.Observaciones = facturaYaGenerada
                ? (factuElec.Observaciones ?? "")
                : (venta.Observaciones ?? "");

            foreach (var l in venta.LineasVenta)
            {
                dto.Detalle.Add(new LineaVentaDto
                {
                    IdLineaVenta = l.IdLineaVenta,
                    IdCorte = l.Corte.idCorte,
                    Codigo = l.Corte.codigo,
                    Descripcion = l.Corte.corte,
                    CantKg = l.CantKg,
                    PrecioKg = l.PrecioKg,
                    Importe = (float)Math.Round((l.CantKg * l.PrecioKg), 2),
                    IdAlicuotaIva = l.IdAlicuotaIva,
                    AlicuotaIva = l.AlicuotaIva,
                    Bonificacion = l.Bonificacion,
                    Estado = l.Estado,
                    Balanza = l.PesoBalanza,
                    TaraKg = l.TaraKg,
                    IndexAnulado = l.IndexAnulado,
                });
            }

            dto.ImporteTotal = facturaYaGenerada
                ? Convert.ToDecimal(factuElec.ImporteTotal)
                : (decimal)venta.LineasVenta.Sum(l => l.ImporteConIva());
            dto.ImporteNetoGravado = facturaYaGenerada
                ? Convert.ToDecimal(factuElec.ImporteNetoGravado)
                : (decimal)venta.LineasVenta.Sum(l => l.ImporteNeto());
            dto.Iva = facturaYaGenerada
                ? Convert.ToDecimal(factuElec.Iva)
                : (decimal)venta.LineasVenta.Sum(l => l.ImporteIva());

            dto.CAE = factuElec.CAE1;
            dto.FecVtoCAE = factuElec.FecVtoCAE;

            return dto;
        }

        private FacturaElectronica MapDtoToFactura(FacturaElectronicaDto dto)
        {
            return new FacturaElectronica
            {
                Id = dto.IdFactura,
                IdVenta = dto.IdVenta,
                Venta = _oVentaN.getVentaById(dto.IdVenta),
                PtoVtaAfip = dto.PtoVtaAfip,
                CodTipoCbteAfip = dto.CodTipoCbteAfip,
                DescTipoCbteAfip = dto.DescTipoCbteAfip,
                NroCbteAfip = dto.NroCbteAfip,
                FechaEmisionAfip = dto.FechaEmisionAfip,

                TipoDocAfip = dto.TipoDocAfip,
                NroDocAfip = dto.NroDocAfip,
                RazonSocialAFIP = dto.RazonSocialAFIP,
                CondicionIvaAFIP = dto.CondicionIvaAFIP,
                DomicilioAFIP = dto.DomicilioAFIP,

                CondicionVenta = dto.CondicionVenta,
                FormaPago = dto.FormaPago,
                DescItemUnitario = dto.AgruparItemUnitario ? (dto.DescItemUnitario ?? "") : "",
                Observaciones = dto.Observaciones ?? "",

                PorcentajeFacturacion = (float)dto.PorcentajeFacturacion,
                ImporteNetoGravado = (float)dto.ImporteNetoGravado,
                Iva = (float)dto.Iva,
                ImporteTotal = (float)dto.ImporteTotal,

                CAE1 = dto.CAE,
                FecVtoCAE = dto.FecVtoCAE,

                Creado = DateTime.Now,
                Error = false
            };
        }

        // Caja de "Mis ventas". Desde el POS (2026-10-20, ver docs/DECISIONS.md "Mis ventas desde el POS con la cuenta
        // de produccion") se ignora el idCierre que manda la pagina: es el que resolvio POS() al cargarla y puede haber
        // quedado viejo (caja cerrada o abierta despues), y con idCierre=0 se caia a la caja del usuario de la cookie,
        // que con la cuenta compartida de produccion nunca existe (las cajas son del operador). Se busca la caja abierta
        // del vendedor de esta pestaña con el mismo criterio que POS(). Sin desdePos (Cajas Abiertas) se usa idCierre,
        // y solo si esa caja sigue abierta (sin cambios).
        private Entidades.CierreCaja ObtenerCierreMisVentas(bool desdePos, int idCierre, string posInstanceId)
        {
            if (desdePos)
                return ObtenerCierreCajaActual(ResolverOperadorPOS(posInstanceId, _usuarioActual));

            if (idCierre <= 0)
                return null;

            var cierrePorId = _oCierreN.findByIdOrLast(
                new Entidades.CierreCaja { Id = idCierre },
                Entidades.CierreCaja.tipoBusqueda.FindById,
                ""
            );

            bool abierta = cierrePorId != null && (cierrePorId.UsuarioCierre == null || cierrePorId.UsuarioCierre.Id == 0);
            return abierta ? cierrePorId : null;
        }

        private static string DecodeReturnUrlIfNeeded(string returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl))
                return returnUrl;

            if (returnUrl.StartsWith("/") || returnUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return returnUrl;

            try
            {
                string decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(returnUrl));
                return string.IsNullOrWhiteSpace(decoded) ? returnUrl : decoded;
            }
            catch
            {
                return returnUrl;
            }
        }

        private List<Entidades.Venta> ConvertirVentasResumen(DataTable dt)
        {
            var ventas = new List<Entidades.Venta>();
            if (dt == null)
                return ventas;

            foreach (DataRow row in dt.Rows)
            {
                var venta = new Entidades.Venta
                {
                    IdVenta = ObtenerValor(row, "idVenta", 0),
                    FechaVenta = ObtenerValor(row, "fechaVenta", DateTime.MinValue),
                    FormaPago = ObtenerValor(row, "formaPago", ""),
                    // Sin esto la tarjeta de Mis ventas decia solo "Transferencia" en una venta mixta (2026-11-14).
                    PagoMixtoEfectivo = ObtenerValor(row, "pagoMixtoEfectivo", 0f),
                    TipoComprobante = ObtenerTipoComprobante(row),
                    Observaciones = ObtenerValor(row, "observaciones", ""),
                    TotalImporte = ObtenerValor(row, "totalS", 0f),
                    Persona = new Entidades.Persona
                    {
                        razonSocial = ObtenerValor(row, "razonSocial", ""),
                        Identificacion = ""
                    },
                    Vendedor = new Entidades.Usuario
                    {
                        Nombre = ObtenerValor(row, "nombre", "")
                    }
                };

                ventas.Add(venta);
            }

            return ventas;
        }

        private T ObtenerValor<T>(DataRow row, string columnName, T valorDefault)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columnName) || row[columnName] == DBNull.Value)
                return valorDefault;

            return (T)Convert.ChangeType(row[columnName], typeof(T));
        }

        private char ObtenerTipoComprobante(DataRow row)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains("tipoComprobante") || row["tipoComprobante"] == DBNull.Value)
                return 'X';

            var texto = Convert.ToString(row["tipoComprobante"]);
            return string.IsNullOrWhiteSpace(texto) ? 'X' : texto[0];
        }

        private static List<string> SepararValoresCsv(string csv)
        {
            return (csv ?? "")
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool CoincideTexto(string valor, string filtro)
        {
            if (string.IsNullOrWhiteSpace(filtro))
                return true;

            return (valor ?? "").IndexOf(filtro.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool CoincideProductoVenta(Entidades.LineaVenta linea, string producto)
        {
            if (string.IsNullOrWhiteSpace(producto))
                return true;

            string filtro = producto.Trim();
            string codigo = linea != null && linea.Corte != null ? linea.Corte.Codigo.ToString() : "";
            string descripcion = linea != null && linea.Corte != null ? linea.Corte.CorteDesc : "";

            return codigo.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0
                || descripcion.IndexOf(filtro, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool EsNotaCreditoAfip(int codTipoCbteAfip)
        {
            return codTipoCbteAfip == FacturaElectronica.codNotaCreditoA_Afip
                || codTipoCbteAfip == FacturaElectronica.codNotaCreditoB_Afip
                || codTipoCbteAfip == FacturaElectronica.codNotaCreditoC_Afip;
        }

        // Modo produccion: las facturas de PRUEBA (homologacion) no cuentan, asi una venta con factura de prueba
        // se puede facturar de verdad. Modo prueba: se ven todas. Los listados/detalles de una factura puntual
        // pasan ignorarPrueba = !factura.EsPrueba para mostrar los comprobantes de su mismo entorno.
        private bool IgnorarFacturasPrueba => !EmpresaEnHomologacionAfip();

        private Entidades.FacturaElectronica ObtenerFacturaAsociadaVenta(int idVenta, bool? ignorarPrueba = null)
        {
            int idFactura = _oVentaN.existeFactuElectParaVenta(idVenta, ignorarPrueba ?? IgnorarFacturasPrueba);
            return idFactura > 0 ? _oVentaN.getFactuElecById(idFactura) : null;
        }

        private Entidades.FacturaElectronica ObtenerNotaCreditoAsociadaVenta(int idVenta, bool? ignorarPrueba = null)
        {
            int idNotaCredito = _oVentaN.existeNotaCreditoParaVenta(idVenta, ignorarPrueba ?? IgnorarFacturasPrueba);
            return idNotaCredito > 0 ? _oVentaN.getFactuElecById(idNotaCredito) : null;
        }

        // GET /Ventas/ImprimirTicketHtml?id=X&mm=58|80 -- ticket termico HTML, retomado 2026-09-06
        // (pedido explicito del usuario -- ver docs/DECISIONS.md). Port fiel de la rama mm!=0 de
        // Web/Controllers/VentasController.cs:ImprimirTicket (clasico) -- mismo diseño de
        // _TicketHTML.cshtml (WebCore/Views/Ventas/_TicketHTML.cshtml, portado sin cambios de
        // logica). El navegador hace de "agente" (dialogo nativo de impresion via window.print()
        // en la vista), igual que el resto de comprobantes de este controller. Es el fallback
        // cuando no hay agente local (el cliente la carga en un iframe oculto, ver
        // ticket-print.js); con agente se usa ImprimirTicketPayload. Ruta separada de ImprimirTicket (que ya esta ocupada en este
        // controller por el modal de Factura Electronica, ver su propio comentario) para no
        // pisar esa URL que ya consume factura-electronica.js.
        //
        // TODO(claude): Negocio/NegocioAgregado1-3 configurables via AppSettings (el clasico los
        // lee de ConfigurationManager.AppSettings antes de caer al fallback de Empresa) no estan
        // wireados todavia en WebCore/App.config -- se usa siempre el fallback de datos de Empresa
        // (mismo comportamiento que tendria el clasico si esas claves no estuvieran seteadas).
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult ImprimirTicketHtml(int id, int mm = 80, bool incluirSaldo = false, string idsCobro = "")
        {
            var venta = _oVentaN.getVentaById(id);
            if (venta == null)
                return NotFound();
            if (!PuedeVerComprobante(venta)) return DenegarDetalleVenta(false);

            int medida = mm == 58 ? 58 : 80;
            ViewBag.Medida = medida;

            // Saldo del cliente (2026-10-19): solo si el cajero acepto sumarlo. Se recalcula aca (no se
            // confia en el cliente) y es null si no hay nada que informar (reservada, saldo chico, etc.).
            // Cobros pagados junto con la venta (2026-10-21, idsCobro): el servidor valida cuales cuentan; con
            // cobros el saldo se incluye siempre y el ticket suma "Su pago" y el saldo actual.
            var cobrosTicket = ObtenerCobrosParaTicket(venta, idsCobro);
            decimal? saldoPrevioTicketHtml = SaldoPrevioParaImprimir(venta, incluirSaldo, cobrosTicket);
            ViewBag.SaldoPrevioTicket = saldoPrevioTicketHtml;
            ViewBag.CobrosTicket = saldoPrevioTicketHtml.HasValue ? cobrosTicket : new List<TicketSaldoLineas.Cobro>();

            var facturaTicket = ObtenerFacturaAsociadaVenta(venta.IdVenta);
            ViewBag.FacturaTicket = (facturaTicket != null && facturaTicket.Id > 0)
                ? BuildFacturaDTO(venta, facturaTicket)
                : null;

            var empresaTicket = ObtenerEmpresaVenta(venta);
            ViewBag.EmpresaSesion = empresaTicket;

            // QR oficial de AFIP (RG 4892/2020) para el ticket -- solo si la venta esta facturada.
            // GenerateQRCode devuelve null si falta algun dato obligatorio.
            if (facturaTicket != null && facturaTicket.Id > 0)
            {
                var qrBytes = WebCore.Services.GenerarDocsCore.GenerateQRCode(facturaTicket, venta);
                ViewBag.QrTicketBase64 = qrBytes != null ? Convert.ToBase64String(qrBytes) : null;
            }

            ViewBag.Negocio = ObtenerNombreEmpresaVenta(venta);
            ViewBag.NegocioAgregado1 = empresaTicket != null ? empresaTicket.Slogan1 ?? "" : "";
            ViewBag.NegocioAgregado2 = empresaTicket != null ? empresaTicket.Slogan2 ?? "" : "";
            ViewBag.NegocioAgregado3 = empresaTicket != null ? empresaTicket.Slogan3 ?? "" : "";
            // La vista decide con su propio esFacturada: el parametro no afecta al ticket facturado.
            ViewBag.OcultarEncabezadoNoFiscal = OcultarEncabezadoTicketNoFiscal();

            return View("~/Views/Ventas/_TicketHTML.cshtml", venta);
        }

        // GET /Ventas/ImprimirTicketPayload?id=X&mm=58|80 -- payload JSON para el agente local de
        // impresion (PrintAgent, ESC/POS). Port de Web/Controllers/VentasController.cs:1472-1511,
        // agregado a pedido explicito del usuario (ver docs/DECISIONS.md, 2026-09-23): imprimir
        // directo si el agente esta instalado, sin dialogo ni pestaña. Devuelve las mismas lineas
        // que el ticket HTML (ConstruirLineasTicketVenta) mas el QR de AFIP como string (el agente
        // lo dibuja con ESC/POS nativo, el server no genera imagen).
        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult ImprimirTicketPayload(int id, int mm = 80, bool incluirSaldo = false, string idsCobro = "")
        {
            try
            {
                var venta = _oVentaN.getVentaById(id);
                if (venta == null)
                    return Json(new { ok = false, mensaje = "Venta no encontrada." });
                if (!PuedeVerComprobante(venta)) return DenegarComprobanteJson();

                int ticketMm = mm == 58 ? 58 : 80;
                // Saldo del cliente (2026-10-19) y cobros junto con la venta (2026-10-21): ver ImprimirTicketHtml.
                var cobrosTicket = ObtenerCobrosParaTicket(venta, idsCobro);
                decimal? saldoPrevioTicket = SaldoPrevioParaImprimir(venta, incluirSaldo, cobrosTicket);
                var facturaTicket = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                var notaCreditoTicket = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
                bool tieneFactura = facturaTicket != null && facturaTicket.Id > 0;
                var facturaDto = tieneFactura ? BuildFacturaDTO(venta, facturaTicket) : null;

                // Vacio si la venta no esta facturada o GenerarQrUrl no pudo armar la URL (falta
                // algun dato obligatorio) -- el agente simplemente no imprime QR en ese caso.
                string qrValue = tieneFactura
                    ? (WebCore.Services.GenerarDocsCore.GenerarQrUrl(facturaTicket, venta) ?? "")
                    : "";

                return Json(new
                {
                    ok = true,
                    ticketMm = ticketMm,
                    ticketLines = ConstruirLineasTicketVenta(venta, ticketMm, facturaDto, ObtenerEmpresaVenta(venta), saldoPrevioTicket, cobrosTicket),
                    qrValue = qrValue,
                    tieneFactura = tieneFactura,
                    tieneNotaCredito = notaCreditoTicket != null && notaCreditoTicket.Id > 0,
                    facturaAgrupaItems = tieneFactura && !string.IsNullOrWhiteSpace(facturaTicket.DescItemUnitario)
                });
            }
            catch (Exception ex)
            {
                // Se responde con ok=false en vez de 500: el cliente cae al ticket por navegador.
                return Json(new { ok = false, mensaje = ex.Message });
            }
        }

        // Lineas de texto plano del ticket termico para ESC/POS (ancho fijo 32 chars a 58mm, 43 a
        // 80mm). Port de Web/Controllers/VentasController.cs:2926-3129. Debe mantenerse alineado
        // con Views/Ventas/_TicketHTML.cshtml (misma informacion, distinta salida: aca lista de
        // strings, alla HTML) -- igual que en el clasico, no comparten codigo. Diferencia con el
        // clasico: Negocio/Slogans salen de Empresa (mismo criterio y mismo TODO que
        // ImprimirTicketHtml, no de AppSettings), y se agrega el bloque de datos a completar para
        // transferencias que ya tiene la vista HTML.
        // `saldoPrevio` (2026-10-19): saldo del cliente ANTES de esta venta, con signo; solo viene si el
        // cajero acepto sumarlo al ticket (ver ObtenerSaldoPrevioParaTicket). null = sin bloque de saldo.
        // Nombre y slogans (2026-10-19): el ticket X los omite si OcultarEncabezadoTicketNoFiscal().
        private List<string> ConstruirLineasTicketVenta(Entidades.Venta venta, int ticketMm, FacturaElectronicaDto factura, Entidades.Empresa empresa, decimal? saldoPrevio = null,
            IReadOnlyList<TicketSaldoLineas.Cobro> cobros = null)
        {
            int cantMaxChar = ticketMm == 58 ? 32 : 43;
            bool esFacturada = factura != null && factura.IdFactura > 0 && !string.IsNullOrWhiteSpace(factura.CAE);
            bool esFacturaA = esFacturada && factura.CodTipoCbteAfip == Entidades.FacturaElectronica.codFacturaA_Afip;
            bool agruparItemUnitario = esFacturada && !string.IsNullOrWhiteSpace(factura.DescItemUnitario);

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

            Func<string, string, int, string> alinearExtremos = (izquierda, derecha, ancho) =>
            {
                izquierda = truncar(izquierda, 18);
                derecha = truncar(derecha, 18);
                int espacios = ancho - (izquierda.Length + derecha.Length);
                if (espacios < 1) espacios = 1;
                return izquierda + new string(' ', espacios) + derecha;
            };

            Func<string, decimal, int, string> formatearTotal = (etiqueta, importe, ancho) =>
            {
                string derecha = importe.ToString("N2");
                int espacios = ancho - (etiqueta.Length + derecha.Length);
                if (espacios < 1) espacios = 1;
                return etiqueta + new string(' ', espacios) + derecha;
            };

            Func<int, string> obtenerTituloComprobante = cod =>
            {
                switch (cod)
                {
                    case 1: return "Factura A";
                    case 6: return "Factura B";
                    case 11: return "Factura C";
                    default: return "Factura";
                }
            };

            var lineas = new List<string>();
            string negocio = ObtenerNombreEmpresaVenta(venta);
            string negocioAgregado1 = empresa != null ? empresa.Slogan1 ?? "" : "";
            string negocioAgregado2 = empresa != null ? empresa.Slogan2 ?? "" : "";
            string negocioAgregado3 = empresa != null ? empresa.Slogan3 ?? "" : "";
            string formaPagoImprimir = venta.PagoMixtoEfectivo > 0
                ? (venta.FormaPago ?? "") + "|Efvo"
                : (venta.FormaPago ?? "");

            // Encabezado: titulo del comprobante y datos del negocio. El titulo va en doble tamaño y el
            // nombre del negocio en doble tamaño + fuente B, igual que el WinForms (Ticket_X.cs,
            // formFacturaElectronica.cs); en doble tamaño entran menos caracteres por linea, por eso
            // se centra con el ancho reducido (EscPosFormato.AnchoDoble*).
            lineas.Add(EscPosFormato.DobleTamano(centrar(esFacturada ? obtenerTituloComprobante(factura.CodTipoCbteAfip) : "X", EscPosFormato.AnchoDobleTamano(cantMaxChar))));
            lineas.Add(centrar(esFacturada ? ("COD." + factura.CodTipoCbteAfip.ToString("00")) : "-No valido como Factura-", cantMaxChar));
            lineas.Add("");
            // Nombre y slogans de la empresa: en el ticket no fiscal (X) se omiten si la empresa lo pide
            // (parametro ocultarEncabezadoTicketNoFiscal); en el facturado salen siempre.
            bool mostrarDatosEmpresa = esFacturada || !OcultarEncabezadoTicketNoFiscal();
            if (mostrarDatosEmpresa)
            {
                if (!string.IsNullOrWhiteSpace(negocio)) lineas.Add(EscPosFormato.DobleTamanoFuenteB(centrar(negocio, EscPosFormato.AnchoDobleTamanoFuenteB(cantMaxChar))));
                if (!string.IsNullOrWhiteSpace(negocioAgregado1)) lineas.Add(centrar(negocioAgregado1, cantMaxChar));
                if (!string.IsNullOrWhiteSpace(negocioAgregado2)) lineas.Add(centrar(negocioAgregado2, cantMaxChar));
                if (!string.IsNullOrWhiteSpace(negocioAgregado3) && negocioAgregado3 != "-") lineas.Add(centrar(negocioAgregado3, cantMaxChar));
            }

            // Datos fiscales de la empresa (solo comprobantes con CAE); se omiten los vacios
            // Titulares fiscales: datos del emisor del COMPROBANTE (titular que facturo), que ya vienen en el DTO.
            if (esFacturada)
            {
                var lineasEmpresa = new List<string>
                {
                    "CUIT: " + factura.EmisorCUIT,
                    "IIBB: " + factura.EmisorIngresosBrutos,
                    factura.EmisorRazonSocial,
                    factura.EmisorDomicilioTicket,
                    "Inicio Activ.: " + factura.EmisorInicioActividad,
                    factura.EmisorCondicionIVA
                };
                foreach (var l in lineasEmpresa.Where(x => !string.IsNullOrWhiteSpace(x)))
                    lineas.Add(truncar(l, cantMaxChar));
            }

            // Datos del comprobante y del cliente
            if (!esFacturada)
            {
                if (venta.EnCtaCte && venta.FormaPago == "Efectivo")
                    lineas.Add(centrar("A Cta. Cte.", cantMaxChar));

                lineas.Add(truncar("A " + (venta.Persona != null ? venta.Persona.razonSocial : ""), cantMaxChar));
                lineas.Add(truncar("Forma Pago: " + formaPagoImprimir, cantMaxChar));
                lineas.Add(truncar("Nro. T. " + venta.IdVenta, cantMaxChar));
                lineas.Add(alinearExtremos("Fecha: " + venta.FechaVenta.ToString("dd/MM/yyyy"), "Hora: " + venta.FechaVenta.ToString("HH:mm"), cantMaxChar));
                lineas.Add(new string('-', cantMaxChar));
            }
            else
            {
                lineas.Add(new string('-', cantMaxChar));
                lineas.Add(truncar("Nro. " + (factura.PtoVtaAfip ?? "") + "-" + (factura.NroCbteAfip ?? ""), cantMaxChar));
                lineas.Add(truncar("Fecha: " + (factura.FechaEmisionAfip.HasValue ? factura.FechaEmisionAfip.Value.ToString("dd/MM/yyyy") : venta.FechaVenta.ToString("dd/MM/yyyy")), cantMaxChar));
                lineas.Add(truncar("Pago: " + (factura.FormaPago ?? formaPagoImprimir), cantMaxChar));
                lineas.Add(new string('-', cantMaxChar));
                lineas.Add(truncar(factura.RazonSocialAFIP ?? (venta.Persona != null ? venta.Persona.razonSocial : ""), cantMaxChar));
                if (!string.IsNullOrWhiteSpace(factura.NroDocAfip)) lineas.Add(truncar("CUIT: " + factura.NroDocAfip, cantMaxChar));
                if (!string.IsNullOrWhiteSpace(factura.CondicionIvaAFIP)) lineas.Add(truncar(factura.CondicionIvaAFIP, cantMaxChar));
                if (!string.IsNullOrWhiteSpace(factura.DomicilioAFIP)) lineas.Add(truncar(factura.DomicilioAFIP, cantMaxChar));
                lineas.Add(new string('-', cantMaxChar));
            }

            // Items (2026-09-30, pedido del usuario): una linea con la descripcion (ancho completo) y debajo
            // "cantidad x precio ... importe" con el total alineado a la derecha.
            if (agruparItemUnitario)
            {
                decimal totalAgrupado = esFacturaA ? factura.ImporteNetoGravado : factura.ImporteTotal;
                lineas.Add(truncar(factura.DescItemUnitario, cantMaxChar));
                lineas.Add(formatearTotal("1,000 x " + totalAgrupado.ToString("N2"), totalAgrupado, cantMaxChar));
            }
            else
            {
                foreach (var item in venta.LineasVenta ?? new List<Entidades.LineaVenta>())
                {
                    if (item == null) continue;

                    decimal cantidad = Convert.ToDecimal(item.CantKg);
                    decimal precio = Convert.ToDecimal(item.PrecioKg);
                    string producto = ((item.Corte != null ? item.Corte.corte : "") ?? "").Trim();

                    if (esFacturaA)
                    {
                        // Factura A: se detalla a precio neto (sin IVA)
                        decimal divisorIva = 1m + (Convert.ToDecimal(item.AlicuotaIva) / 100m);
                        decimal precioNeto = divisorIva != 0 ? (precio / divisorIva) : precio;
                        lineas.Add(truncar(producto, cantMaxChar));
                        lineas.Add(formatearTotal(cantidad.ToString("F3") + " x " + precioNeto.ToString("N2"), cantidad * precioNeto, cantMaxChar));
                    }
                    else
                    {
                        lineas.Add(truncar(producto, cantMaxChar));
                        lineas.Add(formatearTotal(cantidad.ToString("F3") + " x " + precio.ToString("N2"), cantidad * precio, cantMaxChar));
                    }
                }
            }

            // Totales
            lineas.Add("-------".PadLeft(cantMaxChar));
            if (!esFacturaA)
            {
                lineas.Add(EscPosFormato.Negrita(formatearTotal(esFacturada ? "TOTAL" : "Total", esFacturada ? factura.ImporteTotal : Convert.ToDecimal(venta.TotalImporte), cantMaxChar)));
            }
            else
            {
                lineas.Add(formatearTotal("Neto s/iva", factura.ImporteNetoGravado, cantMaxChar));

                var alicuotas = (venta.LineasVenta ?? new List<Entidades.LineaVenta>())
                    .GroupBy(x => x.AlicuotaIva)
                    .Select(g => new
                    {
                        Alicuota = g.Key,
                        Importe = g.Sum(x => Convert.ToDecimal(x.ImporteIva()))
                    })
                    .Where(x => x.Importe != 0m)
                    .OrderBy(x => x.Alicuota)
                    .ToList();

                foreach (var item in alicuotas)
                    lineas.Add(formatearTotal("IVA " + Convert.ToDecimal(item.Alicuota).ToString("N2") + "%", item.Importe, cantMaxChar));

                lineas.Add(EscPosFormato.Negrita(formatearTotal("TOTAL", factura.ImporteTotal, cantMaxChar)));
            }

            if (!esFacturada && venta.Abona > 0)
            {
                lineas.Add(formatearTotal("Pago", Convert.ToDecimal(venta.Abona), cantMaxChar));
                lineas.Add(formatearTotal("Vuelto", Convert.ToDecimal(venta.Cambio), cantMaxChar));
            }

            // Saldo de cuenta corriente del cliente (2026-10-19): debajo de Total/Pago/Vuelto y antes
            // del pie fiscal. Mismo bloque que _TicketHTML.cshtml (TicketSaldoLineas es la fuente unica).
            if (saldoPrevio.HasValue)
            {
                decimal totalVentaTicket = esFacturada ? factura.ImporteTotal : Convert.ToDecimal(venta.TotalImporte);
                // La venta se suma al saldo solo si es a cta cte; si no, solo el saldo anterior.
                foreach (var lineaSaldo in TicketSaldoLineas.Construir(totalVentaTicket, saldoPrevio.Value, cantMaxChar, venta.EnCtaCte, cobros))
                    lineas.Add(lineaSaldo.EsTotal ? EscPosFormato.Negrita(lineaSaldo.Texto) : lineaSaldo.Texto);
            }

            // Pie fiscal (solo comprobantes con CAE)
            if (esFacturada)
            {
                lineas.Add("");
                // Texto legal y datos del CAE en fuente B (mas chica), pedido del usuario 2026-09-30.
                lineas.Add(EscPosFormato.FuenteB(truncar("Regimen de Transparencia Fiscal", cantMaxChar)));
                lineas.Add(EscPosFormato.FuenteB(truncar("Al Consumidor (Ley 27.743)", cantMaxChar)));
                lineas.Add(EscPosFormato.FuenteB(truncar("IVA Contenido: " + factura.Iva.ToString("N2"), cantMaxChar)));
                lineas.Add(EscPosFormato.FuenteB(truncar("CAE: " + (factura.CAE ?? ""), cantMaxChar)));
                lineas.Add(EscPosFormato.FuenteB(truncar("Vto: " + (factura.FecVtoCAE ?? ""), cantMaxChar)));
                lineas.Add("");

                // Datos a completar a mano en pagos por transferencia (igual que _TicketHTML.cshtml)
                if ((factura.FormaPago ?? "").Equals(Entidades.Pago.formasPago.Transferencia.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    lineas.Add("Nombre:");
                    lineas.Add("DNI:");
                    lineas.Add("Telefono:");
                    lineas.Add("");
                    lineas.Add("");
                    lineas.Add("");
                }
            }

            string observacionComprobante = esFacturada
                ? (factura.Observaciones ?? "")
                : (venta.Observaciones ?? "");

            if (!string.IsNullOrWhiteSpace(observacionComprobante))
            {
                lineas.Add("");
                lineas.Add("Comentario:");
                for (int i = 0; i < observacionComprobante.Length; i += cantMaxChar)
                    lineas.Add(observacionComprobante.Substring(i, Math.Min(cantMaxChar, observacionComprobante.Length - i)));
            }

            lineas.Add("");
            lineas.Add("Gracias por su visita");
            return lineas;
        }

        // ===== PDF (QuestPDF, ver docs/DECISIONS.md) y email real =====

        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult Imprimir(int id, string documento = "")
        {
            Entidades.Venta venta = _oVentaN.getVentaById(id);
            if (venta == null)
                return NotFound();
            if (!PuedeVerComprobante(venta)) return DenegarDetalleVenta(false);

            string documentoSolicitado = (documento ?? "").Trim().ToLowerInvariant();
            byte[] pdfBytes;
            string nombreArchivo;

            switch (documentoSolicitado)
            {
                case "detalle":
                    pdfBytes = GenerarPdfDetalleVentaBytes(venta);
                    nombreArchivo = "Detalle_" + id + ".pdf";
                    break;
                case "nc":
                    var notaCredito = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
                    pdfBytes = GenerarPdfNotaCreditoBytes(venta);
                    nombreArchivo = ConstruirNombreArchivoComprobante(venta, notaCredito, "NotaCredito_" + id + ".pdf");
                    break;
                case "factura":
                default:
                    var factura = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                    pdfBytes = GenerarPdfVentaBytes(venta);
                    nombreArchivo = ConstruirNombreArchivoComprobante(venta, factura, "Factura_" + id + ".pdf");
                    break;
            }

            return File(pdfBytes, "application/pdf", nombreArchivo);
        }

        [HttpGet]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult ObtenerDatosEmailComprobante(int id)
        {
            try
            {
                var venta = _oVentaN.getVentaById(id);
                if (venta == null || venta.IdVenta <= 0)
                    return Json(new { ok = false, msg = "Venta no encontrada." });
                if (!PuedeVerComprobante(venta)) return DenegarComprobanteJson();

                var empresaVenta = ObtenerEmpresaVenta(venta);
                var factuElec = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                var notaCredito = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
                string nombreEmpresa = ObtenerNombreEmpresaVenta(venta);
                string emailDestino = venta.Persona != null ? (venta.Persona.Email ?? "").Trim() : "";
                bool adjuntarDetalleDisponible = factuElec != null
                    && factuElec.Id > 0
                    && (Math.Abs(factuElec.PorcentajeFacturacion - 100f) > 0.0001f
                        || !string.IsNullOrWhiteSpace(factuElec.DescItemUnitario));
                string asunto = "Comprobante de " + nombreEmpresa;
                string cuerpo =
                    "Estimado/a cliente:\n\n" +
                    "Adjuntamos la factura correspondiente.\n\n" +
                    "Este correo fue generado automáticamente. Ante cualquier consulta, podés responderlo directamente.\n\n" +
                    "Atentamente,\n" +
                    nombreEmpresa;

                return Json(new
                {
                    ok = true,
                    email = emailDestino,
                    asunto,
                    mensaje = cuerpo,
                    adjuntarDetalleDisponible,
                    tieneFactura = factuElec != null && factuElec.Id > 0,
                    tieneNotaCredito = notaCredito != null && notaCredito.Id > 0,
                    facturaAgrupaItems = factuElec != null && !string.IsNullOrWhiteSpace(factuElec.DescItemUnitario),
                    empresa = nombreEmpresa,
                    replyTo = empresaVenta != null ? (empresaVenta.Email ?? "") : ""
                });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        [HttpPost]
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVenta")]
        public IActionResult EnviarComprobanteEmail(int idVenta, string emailDestino, string asunto, string mensaje, bool adjuntarDetalle = false, string documento = "")
        {
            try
            {
                var venta = _oVentaN.getVentaById(idVenta);
                if (venta == null || venta.IdVenta <= 0)
                    return Json(new { ok = false, msg = "Venta no encontrada." });
                if (!PuedeVerComprobante(venta)) return DenegarComprobanteJson();

                emailDestino = (emailDestino ?? "").Trim();
                asunto = (asunto ?? "").Trim();
                mensaje = (mensaje ?? "").Trim();

                if (string.IsNullOrWhiteSpace(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email destino." });

                if (!SmtpMailHelper.IsValidEmail(emailDestino))
                    return Json(new { ok = false, msg = "Ingrese un email válido." });

                if (string.IsNullOrWhiteSpace(asunto))
                    return Json(new { ok = false, msg = "Ingrese un asunto." });

                var empresaVenta = ObtenerEmpresaVenta(venta);
                string nombreEmpresa = ObtenerNombreEmpresaVenta(venta);
                var factura = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                var notaCredito = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
                byte[] pdfBytes = null;
                byte[] pdfDetalleBytes = null;
                byte[] pdfNotaCreditoBytes = null;
                string bodyHtml = ConvertirTextoAHtml(mensaje);
                string nombreAdjunto = ConstruirNombreArchivoComprobante(venta, factura, "Factura_" + venta.IdVenta + ".pdf");
                string nombreAdjuntoDetalle = "Detalle_" + venta.IdVenta + ".pdf";
                string nombreAdjuntoNotaCredito = ConstruirNombreArchivoComprobante(venta, notaCredito, "NotaCredito_" + venta.IdVenta + ".pdf");
                string fromName = SmtpMailHelper.BuildTenantFromName(nombreEmpresa);
                string replyToEmail = empresaVenta != null ? (empresaVenta.Email ?? "").Trim() : "";
                string documentoSolicitado = (documento ?? "").Trim().ToLowerInvariant();

                if (string.IsNullOrWhiteSpace(documentoSolicitado))
                    documentoSolicitado = adjuntarDetalle ? "todos" : "factura";

                bool incluirDetalle = documentoSolicitado == "todos" || documentoSolicitado == "detalle";
                bool incluirFactura = documentoSolicitado == "todos" || documentoSolicitado == "factura";
                bool incluirNc = documentoSolicitado == "todos" || documentoSolicitado == "nc";

                if (incluirDetalle)
                    pdfDetalleBytes = GenerarPdfDetalleVentaBytes(venta);

                if (incluirFactura && factura != null && factura.Id > 0)
                    pdfBytes = GenerarPdfComprobanteBytes(venta, factura, false);

                if (incluirNc && notaCredito != null && notaCredito.Id > 0)
                    pdfNotaCreditoBytes = GenerarPdfComprobanteBytes(venta, notaCredito, true);

                if (!incluirFactura && !incluirNc && !incluirDetalle)
                    return Json(new { ok = false, msg = "Seleccione al menos un comprobante para enviar." });

                if (incluirFactura && pdfBytes == null)
                    return Json(new { ok = false, msg = "La venta no tiene factura asociada." });

                if (incluirNc && pdfNotaCreditoBytes == null)
                    return Json(new { ok = false, msg = "La venta no tiene nota de crédito asociada." });

                if (adjuntarDetalle && documentoSolicitado == "factura")
                {
                    bool puedeAdjuntarDetalle = factura != null
                        && factura.Id > 0
                        && (Math.Abs(factura.PorcentajeFacturacion - 100f) > 0.0001f
                            || !string.IsNullOrWhiteSpace(factura.DescItemUnitario));

                    if (puedeAdjuntarDetalle)
                        pdfDetalleBytes = GenerarPdfDetalleVentaBytes(venta);
                }

                SmtpMailHelper.SendMail(
                    toEmail: emailDestino,
                    toName: venta.Persona != null ? venta.Persona.RazonSocial : "",
                    subject: asunto,
                    bodyHtml: bodyHtml,
                    attachmentFileName: nombreAdjunto,
                    attachmentBytes: pdfBytes,
                    attachmentContentType: "application/pdf",
                    attachmentFileName2: pdfDetalleBytes != null ? nombreAdjuntoDetalle : null,
                    attachmentBytes2: pdfDetalleBytes,
                    attachmentContentType2: "application/pdf",
                    attachmentFileName3: pdfNotaCreditoBytes != null ? nombreAdjuntoNotaCredito : null,
                    attachmentBytes3: pdfNotaCreditoBytes,
                    attachmentContentType3: "application/pdf",
                    fromNameOverride: fromName,
                    replyToEmail: SmtpMailHelper.IsValidEmail(replyToEmail) ? replyToEmail : null,
                    replyToName: nombreEmpresa
                );

                return Json(new { ok = true, msg = "El comprobante se envió correctamente." });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudo enviar el email. " + ex.Message });
            }
        }

        private static string ConstruirNombreArchivoComprobante(
            Entidades.Venta venta,
            Entidades.FacturaElectronica comprobante,
            string nombreFallback)
        {
            if (comprobante == null || comprobante.Id <= 0)
                return nombreFallback;

            string letraFactura = string.Empty;
            if (comprobante.CodTipoCbteAfip > 0)
            {
                char letraPorCodigo = comprobante.getLetraId_TipoCbte(comprobante.CodTipoCbteAfip);
                letraFactura = letraPorCodigo == '\0' ? string.Empty : letraPorCodigo.ToString().ToUpper();
            }

            if (string.IsNullOrWhiteSpace(letraFactura) && !string.IsNullOrWhiteSpace(comprobante.DescTipoCbteAfip))
            {
                string descTipoCbteAfip = comprobante.DescTipoCbteAfip.Trim();
                letraFactura = descTipoCbteAfip.Substring(descTipoCbteAfip.Length - 1).ToUpper();
            }
            string nombreClienteArchivo = (comprobante.RazonSocialAFIP ?? venta?.Persona?.razonSocial ?? string.Empty).Trim();

            foreach (char invalidChar in Path.GetInvalidFileNameChars())
            {
                letraFactura = letraFactura.Replace(invalidChar.ToString(), string.Empty);
                nombreClienteArchivo = nombreClienteArchivo.Replace(invalidChar.ToString(), string.Empty);
            }

            if (string.IsNullOrWhiteSpace(nombreClienteArchivo))
                nombreClienteArchivo = "CLIENTE";

            nombreClienteArchivo = nombreClienteArchivo.Length > 15
                ? nombreClienteArchivo.Substring(0, 15).Trim()
                : nombreClienteArchivo;

            string fechaArchivo = (comprobante.FechaEmisionAfip ?? venta?.FechaVenta ?? DateTime.Now).ToString("yyyyMMdd");

            return fechaArchivo + "_Factura" +
                letraFactura + "_" +
                (comprobante.PtoVtaAfip ?? string.Empty) + "-" +
                (comprobante.NroCbteAfip ?? string.Empty) + "_" +
                nombreClienteArchivo + ".pdf";
        }

        private byte[] GenerarPdfVentaBytes(Entidades.Venta venta)
        {
            if (venta == null || venta.IdVenta <= 0)
                throw new InvalidOperationException("Venta no encontrada.");

            Entidades.FacturaElectronica factuElec = ObtenerFacturaAsociadaVenta(venta.IdVenta);
            if (factuElec == null || factuElec.Id <= 0)
                return GenerarPdfDetalleVentaBytes(venta);

            return GenerarPdfComprobanteBytes(venta, factuElec, false);
        }

        private byte[] GenerarPdfNotaCreditoBytes(Entidades.Venta venta)
        {
            if (venta == null || venta.IdVenta <= 0)
                throw new InvalidOperationException("Venta no encontrada.");

            var notaCredito = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
            if (notaCredito == null || notaCredito.Id <= 0)
                throw new InvalidOperationException("La venta no tiene nota de crédito asociada.");

            return GenerarPdfComprobanteBytes(venta, notaCredito, true);
        }

        private byte[] GenerarPdfComprobanteBytes(Entidades.Venta venta, Entidades.FacturaElectronica comprobante, bool esNotaCredito)
        {
            if (venta == null || venta.IdVenta <= 0)
                throw new InvalidOperationException("Venta no encontrada.");

            if (comprobante == null || comprobante.Id <= 0)
                throw new InvalidOperationException("Comprobante no encontrado.");

            if (esNotaCredito)
            {
                var facturaAsociada = ObtenerFacturaAsociadaVenta(venta.IdVenta);
                if (facturaAsociada != null && facturaAsociada.Id > 0)
                {
                    string numeroComprobanteAsociado =
                        string.Format(
                            "{0}-{1}",
                            facturaAsociada.PtoVtaAfip ?? "",
                            facturaAsociada.NroCbteAfip ?? ""
                        ).Trim().Trim('-');

                    string nombreComprobanteAsociado = (facturaAsociada.DescTipoCbteAfip ?? "").Trim();

                    if (!string.IsNullOrWhiteSpace(numeroComprobanteAsociado) &&
                        !string.IsNullOrWhiteSpace(nombreComprobanteAsociado))
                    {
                        comprobante.ComprobanteAsociadoInfo =
                            numeroComprobanteAsociado + " " + nombreComprobanteAsociado;
                    }
                    else if (!string.IsNullOrWhiteSpace(numeroComprobanteAsociado))
                    {
                        comprobante.ComprobanteAsociadoInfo = numeroComprobanteAsociado;
                    }
                    else
                    {
                        comprobante.ComprobanteAsociadoInfo = nombreComprobanteAsociado;
                    }
                }
                else
                {
                    comprobante.ComprobanteAsociadoInfo = "";
                }
            }
            else
            {
                comprobante.ComprobanteAsociadoInfo = "";
            }

            char letraComprobante = comprobante.getLetraId_TipoCbte(comprobante.CodTipoCbteAfip);
            return WebCore.Services.GenerarDocsCore.GenerarFacturaPDF(CrearVentaDocumento(venta, letraComprobante), comprobante);
        }

        private byte[] GenerarPdfDetalleVentaBytes(Entidades.Venta venta)
        {
            if (venta == null || venta.IdVenta <= 0)
                throw new InvalidOperationException("Venta no encontrada.");

            var ventaDetalle = CrearVentaDetalleTipoX(venta);
            return WebCore.Services.GenerarDocsCore.GenerarFacturaPDF(ventaDetalle, null);
        }

        private Entidades.Venta CrearVentaDetalleTipoX(Entidades.Venta venta)
        {
            return CrearVentaDocumento(venta, 'X');
        }

        private Entidades.Venta CrearVentaDocumento(Entidades.Venta venta, char tipoComprobante)
        {
            return new Entidades.Venta
            {
                IdVenta = venta.IdVenta,
                FechaVenta = venta.FechaVenta,
                Observaciones = venta.Observaciones,
                Sucursal = venta.Sucursal,
                Persona = venta.Persona,
                NroRemito = venta.NroRemito,
                FormaPago = venta.FormaPago,
                TipoComprobante = tipoComprobante,
                Vendedor = venta.Vendedor,
                LineasVenta = venta.LineasVenta,
                TotalImporte = venta.LineasVenta != null ? venta.LineasVenta.Sum(l => l != null ? l.ImporteConIva() : 0f) : 0f,
                TotalImporteOriginal = venta.TotalImporteOriginal
            };
        }

        private Entidades.Empresa ObtenerEmpresaVenta(Entidades.Venta venta)
        {
            return (venta != null && venta.Sucursal != null ? venta.Sucursal.Empresa : null)
                ?? _usuarioActual.Empresa;
        }

        private string ObtenerNombreEmpresaVenta(Entidades.Venta venta)
        {
            var empresaVenta = ObtenerEmpresaVenta(venta);
            string nombre = empresaVenta != null
                ? (!string.IsNullOrWhiteSpace(empresaVenta.NombreFantasia) ? empresaVenta.NombreFantasia : empresaVenta.RazonSocialAfip)
                : "";
            return !string.IsNullOrWhiteSpace(nombre)
                ? nombre.Trim()
                : "CarniSys";
        }

        // Parametro por empresa (2026-10-19, ver docs/DECISIONS.md "Parametro para ocultar los datos de la
        // empresa en el ticket de venta no fiscal"): true = el ticket termico X no imprime el nombre ni los
        // slogans. Sin valor = false (se imprimen, como siempre). Solo lo aplican los dos armados del ticket
        // de venta (ConstruirLineasTicketVenta y _TicketHTML.cshtml) y nunca al ticket facturado.
        private bool OcultarEncabezadoTicketNoFiscal()
        {
            return _param.GetBool01(ParamKeys.OcultarEncabezadoTicketNoFiscal, false);
        }

        private string ConvertirTextoAHtml(string texto)
        {
            string safe = System.Net.WebUtility.HtmlEncode(texto ?? "");
            safe = safe.Replace("\r\n", "\n").Replace("\r", "\n");
            string cuerpoHtml = "<p>" + safe.Replace("\n\n", "</p><p>").Replace("\n", "<br />") + "</p>";
            string pieHtml =
                "<div style=\"margin-top:24px; padding-top:12px; border-top:1px solid #ddd; font-size:11px; color:#777; line-height:1.4;\">" +
                "<p>CarniSys es un software de gestión comercial para pequeños y medianos comercios, diseñado para administrar ventas, stock y facturación, con integración a balanzas para agilizar la atención en productos pesables.</p>" +
                "</div>";

            return cuerpoHtml + pieHtml;
        }

        // ===== UI de POS (ver docs/10-migracion-aspnet-core/PLAN-POS-UI.md) =====
        //
        // Batch 1+2 (esqueleto + carrito completo, fusionados: pos-cart.js/pos-product.js ya
        // apuntaban a BuscarProducto -- portado -- y no ganaban nada quedando "a medias" en un
        // batch separado). Venta SIEMPRE nueva -- sin Session["VentaActiva"], sin idVentaEditar/
        // soloFormaPago (edicion de venta, pospuesta), sin login de operador de produccion
        // (EsUsuarioProduccion, cuenta compartida, pospuesto). El chequeo de caja abierta reusa
        // _oCierreN igual que el original (ultimo cierre sin UsuarioCierre).
        //
        // Batch 3 (agregado 2026-09-04): FormasPagoConfig/RequierePreseleccionFormaPago portados
        // desde ObtenerConfiguracionFormaPagoPOS/RequierePreseleccionFormaPagoPOS (mismos
        // parametros porcAjEfectivo/Debito/Credito/Qr/Tranf que ya usa el resto del sistema) --
        // CORRECCION sobre un hardcodeo inicial en "false" que rompia "Pago Mixto" en el
        // navegador (el checkbox del modal de forma de pago solo se habilita cuando
        // RequierePreseleccionFormaPago es real, no un valor fijo -- ver docs/DECISIONS.md).
        // Fuera de este batch: balanza (4), expendios asociados (5), post-venta real (6).
        [HttpGet]
        // modoPos/posInstanceId: soporte de "Duplicar POS" (batch 7, ver docs/10-migracion-
        // aspnet-core/PLAN-POS-UI.md). Sin el login de operador de producción (no portado, ver
        // header del archivo) -- solo la deteccion de conflicto entre pestañas via localStorage
        // (Scripts/app/pos-multi-instance.js, portado sin cambios).
        //
        // idVentaEditar: edicion de venta existente (batch 7, iteracion 5). SIN el chequeo de
        // permisos real del original (PuedeModificarUltimaVenta/PuedeCambiarFormaPago/caja del
        // cierre actual, Web/Controllers/VentasController.cs:2521-2643) -- WebCore corre con
        // usuario unico Admin=true, sin sesion, mismo bypass que el resto de los controllers ya
        // migrados. TODO(claude): portar esas reglas reales (y "usuario produccion") cuando se
        // diseñe login/sesion real -- pedido explicito del usuario 2026-09-04, anotado tambien en
        // docs/DECISIONS.md. Alcance de esta iteracion: solo edicion completa, sin soloFormaPago
        // (queda para una iteracion siguiente, ver PLAN-POS-UI.md).
        //
        // soloFormaPago (batch 7, iteracion 6): modo "Cambiar Forma de Pago", reusa toda la
        // mecanica de edicion de venta ya portada (misma carga de lineasEdicionPos, mismo
        // ModificarVenta) -- solo cambia el texto del banner y bloquea la UI de productos en la
        // vista (ver aplicarModoSoloFormaPago en POS.cshtml).
        [WebCore.Helpers.ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "idVentaEditar")]
        public IActionResult POS(string modoPos = "original", string posInstanceId = "", int idVentaEditar = 0, bool soloFormaPago = false, string returnUrl = "", string originalInstanceId = "", bool desdeVentas = false)
        {
            // Bug real reportado 2026-09-11 (ver docs/DECISIONS.md): al modificar una venta desde
            // POS, al guardar se redirigia al layout de DetalleVenta en vez de volver a POS --
            // forma-pago.js:699-720 ya sabia leer window.POSModo.returnUrl al terminar de guardar,
            // pero esta accion nunca lo recibia ni se lo pasaba a la vista. Mismo patron
            // DecodeReturnUrlIfNeeded que el resto del controller (FinanzasController, DetalleVenta
            // de aca mismo).
            ViewBag.ReturnUrlPOS = DecodeReturnUrlIfNeeded(returnUrl);
            var user = _usuarioActual;
            string posInstanceIdNormalizado = string.IsNullOrWhiteSpace(posInstanceId)
                ? Guid.NewGuid().ToString("N")
                : posInstanceId.Trim();

            // Bug real reportado 2026-09-09 (ver docs/DECISIONS.md): al elegir una forma de pago
            // que no sea Efectivo/CtaCte, clasico abre el modal de Factura Electronica DIRECTO al
            // finalizar (Web/Views/Ventas/POS.cshtml:1670-1715, VentasFacturaModal.
            // requiereFacturaAutomatica) -- en WebCore, forma-pago.js YA llama a ese mismo metodo
            // (forma-pago.js:728-730), pero window.VentasFacturaModal (definido mas abajo en esta
            // vista) nunca definio requiereFacturaAutomatica/empresaPuedeFacturar, asi que la
            // condicion siempre daba false y caia siempre al modal basico. Se setea aca (una sola
            // vez, sirve para todas las ramas de return de esta accion) para que la vista arme
            // window.POSFacturaElectronicaConfig igual que el clasico.
            ViewBag.EmpresaTieneCertificadoAfip = EmpresaTieneCertificadoFacturaElectronica(user);

            // Formas de pago que abren la factura sola al cobrar (parametro por empresa, 2026-11-10; sin valor
            // rige lo de siempre: todo lo electronico, no el efectivo). Lo lee POS.cshtml en POSFacturaElectronicaConfig.
            ViewBag.FormasPagoFacturaAutomatica = WebCore.Helpers.FormasPagoFacturaAutomatica.Parse(
                _param.GetString(ParamKeys.FormasPagoFacturaAutomatica, ""));

            // Alta rapida de producto desde el POS: GuardarRapidoPOS exige Producto.NuevoCorte sobre
            // el usuario de sesion. Se calcula aca (mismo permiso, mismo usuario) para avisarle al
            // cajero al apretar "Si, dar de alta" y no recien al guardar, despues de cargar el
            // formulario. El server igual revalida al guardar.
            ViewBag.PuedeAltaRapidaProducto = _oUsuarioN.tienePermisoEdicion(user, Entidades.Permisos.Producto.NuevoCorte);

            // Usuario de produccion (Batch 5, 2026-09-06, ver docs/DECISIONS.md): el operador real
            // se resuelve por posInstanceId, no por modulo (cada pestaña de POS es independiente).
            // Port literal de Web/Controllers/VentasController.cs:789-808.
            // Venta abierta desde el menu Ventas con "Ventas: Ver y modificar" (2026-12-22): no hace falta permiso de POS.
            // Con la cuenta de produccion modifica quien se identifico en Ventas (no se vuelve a pedir la clave).
            bool editaDesdeVentas = PuedeModificarDesdeVentas(desdeVentas && idVentaEditar > 0, out var quienDesdeVentas);
            ViewBag.DesdeVentas = editaDesdeVentas;
            if (user.EsUsuarioProduccion)
            {
                if (editaDesdeVentas) RegistrarOperadorPOS(posInstanceIdNormalizado, quienDesdeVentas);
                else HeredarOperadorDelOriginalPOS(modoPos, posInstanceIdNormalizado, originalInstanceId);
            }
            var operador = ResolverOperadorPOS(posInstanceIdNormalizado, user);
            // Un operador que quedo en esta pestaña solo para modificar desde Ventas no sirve para vender: se pide otro.
            bool requiereOperadorPOS = user.EsUsuarioProduccion
                && (ObtenerOperadorPOS(posInstanceIdNormalizado) == null || (!editaDesdeVentas && !TieneAlgunPermisoPOS(operador)));
            // Sin ningun permiso "POS - ..." activo no hay acceso al POS (2026-11-02). Con la cuenta de produccion el
            // permiso se exige al elegir operador (ValidarOperadorPOS); aca cubre al usuario que entra con la suya.
            if (!user.EsUsuarioProduccion && !editaDesdeVentas && !TieneAlgunPermisoPOS(user))
            {
                ViewBag.Seccion = "Punto de Venta";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            ViewBag.EsUsuarioProduccion = user.EsUsuarioProduccion;
            ViewBag.RequiereOperadorPOS = requiereOperadorPOS;
            ViewBag.OperadorPOSNombre = (user.EsUsuarioProduccion && !requiereOperadorPOS) ? operador.Nombre : null;
            // Bonificar solo con el permiso "POS - Bonificacion" del vendedor activo (el operador autorizado con la
            // cuenta de produccion). Antes el POS dejaba bonificar a cualquiera (2026-11-02).
            ViewBag.PuedeBonificarPOS = !requiereOperadorPOS && PuedeBonificarPOS(operador, posInstanceIdNormalizado);
            // La lista de usuarios tambien sirve al selector de "autorizar con otro usuario" (2026-11-03), que existe para
            // cualquier usuario del POS, no solo para la cuenta de produccion.
            ViewBag.UsuariosActivosEmpresa = ObtenerUsuariosActivosEmpresaParaCombo();

            // Bloqueo por inactividad del POS (2026-10-15, ver docs/DECISIONS.md "Bloqueo por inactividad"):
            // minutos del vendedor activo (0 = no bloquea; sin operador resuelto tampoco, ver el helper).
            ViewBag.MinutosBloqueoPOS = requiereOperadorPOS ? 0 : WebCore.Helpers.BloqueoPosHelper.MinutosPara(User, operador);
            ViewBag.VendedorBloqueoPOS = operador?.Nombre ?? "";
            // Token del operador de esta pestana: lo devuelve el desbloqueo si la Session lo perdio (ver DesbloquearPOS).
            ViewBag.TokenOperadorBloqueoPOS = (user.EsUsuarioProduccion && !requiereOperadorPOS)
                ? WebCore.Helpers.TokenOperadorPos.Crear(HttpContext.RequestServices.GetRequiredService<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(), posInstanceIdNormalizado, operador.Id)
                : "";

            if (requiereOperadorPOS)
            {
                // Sin operador resuelto todavia: no se toca caja/venta hasta que el modal de
                // seleccion de usuario (ver PosOperadorConfig en POS.cshtml) resuelva uno real.
                ViewBag.PosModoInstancia = string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase) ? "duplicado" : "original";
                ViewBag.PosInstanceId = posInstanceIdNormalizado;
                return View((Entidades.Venta)null);
            }

            if (idVentaEditar > 0)
            {
                var ventaEditar = _oVentaN.getVentaById(idVentaEditar);
                if (ventaEditar == null)
                {
                    TempData["AlertType"] = "danger";
                    TempData["AlertTitle"] = "Punto de Venta";
                    TempData["AlertMsg"] = "No se encontró la venta a editar.";
                    return RedirectToAction("POS");
                }

                // Bug real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md): la caja
                // se abre a nombre del OPERADOR real (CajasController.AbrirCaja), asi que buscarla
                // con "user" (la cuenta compartida de produccion) nunca matcheaba -- ObtenerCierreCajaActual
                // debe recibir el mismo operador que ya se resuelve mas arriba.
                var cierreEditar = ObtenerCierreCajaActual(operador);
                bool puedeEditarVenta = !soloFormaPago && (editaDesdeVentas || PuedeModificarVentaOAutorizada(ventaEditar, operador, cierreEditar, posInstanceIdNormalizado));
                bool puedeCambiarPago = soloFormaPago && (editaDesdeVentas || PuedeCambiarFormaPago(ventaEditar, operador, cierreEditar));
                if (!puedeEditarVenta && !puedeCambiarPago)
                {
                    TempData["AlertType"] = "warning";
                    TempData["AlertTitle"] = soloFormaPago ? "Venta fuera de caja" : "Sin permisos";
                    TempData["AlertMsg"] = soloFormaPago
                        ? ObtenerMotivoNoPuedeCambiarFormaPago(ventaEditar, operador, cierreEditar)
                        : ObtenerMotivoNoPuedeModificarUltimaVenta(ventaEditar, operador, cierreEditar);
                    return RedirectToAction("POS");
                }

                ViewBag.CajaAbierta = true;
                // Item 5b (2026-09-12, ver docs/DECISIONS.md): primera validacion de la fecha del
                // POS -- con caja real abierta, la fecha no puede ser anterior a cuando se abrio.
                // null si no hay cierre real (ej. admin editando via TienePermisoAdministrativoSobreVenta
                // sin caja propia abierta) -- en ese caso no hay piso de caja, solo la ventana de dias.
                ViewBag.CajaAperturaFecha = cierreEditar?.FechaHoraInicio?.ToString("yyyy-MM-ddTHH:mm:ss");
                ViewBag.DiasLimitFechaVentaPOS = _param.GetInt(Entidades.ParamKeys.DiasLimitFechaDesde, 0);
                // En modo edicion la fecha la acota el permiso, no la ventana de dias ni la caja (2026-12-03, ver
                // FechaMinimaEdicionVenta): vacio = sin limite hacia atras (admin).
                ViewBag.FechaMinimaEdicionVentaPOS = soloFormaPago || editaDesdeVentas
                    ? ""
                    : FechaMinimaEdicionVenta(ventaEditar, operador, posInstanceIdNormalizado)?.ToString("yyyy-MM-ddTHH:mm:ss") ?? "";
                ViewBag.SucursalNombre = user.Sucursal?.SucursalNombre ?? "";
                ViewBag.IdSucursalPOS = user.IdSucursal;
                ViewBag.IdUsuarioPOS = user.Id;
                ViewBag.PosModoInstancia = string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase) ? "duplicado" : "original";
                ViewBag.PosInstanceId = posInstanceIdNormalizado;

                var formasPagoConfigEditar = ObtenerConfiguracionFormaPagoPOS();
                ViewBag.FormasPagoConfig = formasPagoConfigEditar;
                ViewBag.RequierePreseleccionFormaPago = RequierePreseleccionFormaPagoPOS(formasPagoConfigEditar);
                ViewBag.Sucursales = _oSucursalN.findAll();
                ViewBag.IdConsumidorFinal = _oPersonaN.getConsumidorFinal().idPersona;

                ViewBag.EsEdicionVenta = true;
                ViewBag.IdVentaEditar = idVentaEditar;
                ViewBag.PesadasPorLinea = WebCore.Services.PesadasVentaService.DeLineas(_empresa, idVentaEditar,
                    ventaEditar.LineasVenta ?? new List<Entidades.LineaVenta>());
                ViewBag.SoloFormaPago = soloFormaPago;
                ViewBag.IdCierreActividadPOS = cierreEditar?.Id ?? 0;

                // Aviso fijo si la venta pertenece a una caja YA CERRADA (2026-10-06, ver docs/DECISIONS.md "Cambios en
                // cajas cerradas y reapertura"): por vendedor + sucursal + fecha de la venta. Informativo; la confirmacion
                // al guardar la pide ModificarVenta. Si falla la consulta no se bloquea la edicion (solo se pierde el aviso).
                try
                {
                    var cajaCerradaDeLaVenta = new Negocio.CajaCerradaServicio(_oCierreN).Evaluar(
                        new Negocio.CajaCerradaConsulta(
                            ventaEditar.Vendedor != null ? ventaEditar.Vendedor.Id : 0,
                            ventaEditar.Sucursal != null ? ventaEditar.Sucursal.idSucursal : 0,
                            ventaEditar.FechaVenta)).FirstOrDefault();
                    if (cajaCerradaDeLaVenta != null)
                    {
                        ViewBag.VentaDeCajaCerrada = true;
                        ViewBag.CajaCerradaId = cajaCerradaDeLaVenta.Id;
                        ViewBag.CajaCerradaFecha = cajaCerradaDeLaVenta.FechaHoraCierre?.ToString("dd/MM/yyyy HH:mm") ?? "";
                    }
                }
                catch (Exception exCaja)
                {
                    System.Diagnostics.Trace.TraceWarning("No se pudo evaluar si la venta " + idVentaEditar + " pertenece a una caja cerrada: " + exCaja.Message);
                }

                return View(ventaEditar);
            }

            string modoPosNormalizado = string.Equals(modoPos, "duplicado", StringComparison.OrdinalIgnoreCase)
                ? "duplicado"
                : "original";

            // Bug real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md): "con el user
            // produccion, este mensaje aparece siempre aunque tenga la caja abierta". Causa: la
            // caja se abre a nombre del OPERADOR real (CajasController.AbrirCaja), pero esta
            // busqueda usaba "user" (la cuenta compartida) -- nunca encontraba la caja real. Para
            // un usuario NO-produccion, ResolverOperadorPOS ya devuelve la misma persona sin
            // cambios, asi que este fix no altera nada para el caso normal.
            // Sucursal de la busqueda (2026-10-20, ver ObtenerCierreCajaActual): la de la sesion, no la propia del
            // operador -- con la del operador, uno de otra sucursal nunca encontraba la caja que acababa de abrir
            // (AbrirCaja la crea con la sucursal de la sesion) y uno sin sucursal tiraba NullReferenceException.
            var cierre = ObtenerCierreCajaActual(operador);
            bool cajaAbierta = cierre != null;

            // Con caja real abierta se descarta el "operar sin caja" que haya quedado en la Session de una visita anterior:
            // si no, cuando despues le cierren la caja, FinalizarVenta lo tomaria como confirmacion vigente y dejaria
            // registrar ventas contra la caja cerrada (2026-11-11, ver docs/DECISIONS.md "Vigilancia de caja del POS").
            if (cajaAbierta)
                HttpContext.Session.Remove(ClaveSessionBypassCaja(operador.Id));

            // Item 5 (2026-09-07, ver docs/DECISIONS.md): usuario con permiso de "modificar venta"
            // puede operar el POS aunque no tenga caja abierta, y editar la fecha de la venta en
            // curso -- ver PuedeOperarSinCajaYEditarFecha. Chequeado contra el operador real, no
            // contra la cuenta compartida (mismo fix de arriba).
            bool puedeOperarSinCaja = PuedeOperarSinCajaYEditarFecha(operador);

            // Item 7 (2026-09-11, ver docs/DECISIONS.md "gate de caja abierta"): antes, el mero
            // PERMISO (puedeOperarSinCaja) ya saltaba el modal de apertura de caja en silencio --
            // ahora hace falta ADEMAS una confirmacion explicita, one-time, persistida en Session
            // por posInstanceId (ContinuarSinCajaAbierta, ver _AbrirCajaModal.cshtml) para no
            // re-preguntar en cada reload de la misma pestaña de POS.
            bool bypassCajaActivo = puedeOperarSinCaja && TieneBypassCajaActivo(operador.Id);

            ViewBag.CajaAbierta = cajaAbierta || bypassCajaActivo;
            ViewBag.AdvertenciaCajaCerrada = !cajaAbierta && bypassCajaActivo;
            // Item 5b (2026-09-12, ver docs/DECISIONS.md): primera validacion de la fecha del POS
            // -- con caja real abierta, la fecha no puede ser anterior a cuando se abrio. Sin
            // caja real (bypassCajaActivo), queda null -- no hay piso de caja, solo Admin llega
            // hasta aca sin caja (ver PuedeOperarSinCajaYEditarFecha), acotado solo por la
            // ventana de dias existente.
            ViewBag.CajaAperturaFecha = cajaAbierta && cierre != null ? cierre.FechaHoraInicio?.ToString("yyyy-MM-ddTHH:mm:ss") : null;
            // Item 7 (2026-09-12, ver docs/DECISIONS.md): ademas del permiso de bypass en si
            // (puedeOperarSinCaja), el checkbox solo se muestra a quien tambien puede ver el
            // index de ventas (Permisos.Venta.VerVentas) -- condicion aditiva, no reemplaza la
            // anterior: sin ninguna de las 2, sigue sin verse la opcion.
            ViewBag.PuedeOperarSinCajaBypass = puedeOperarSinCaja
                && _oUsuarioN.tienePermiso(operador, Entidades.Permisos.Venta.VerVentas, DateTime.Today, -1);
            // Item 5 (2026-09-11, ver docs/DECISIONS.md): la ventana de dias se manda siempre --
            // el chip de fecha ahora es universal (click-to-reveal), ya no depende de un permiso.
            ViewBag.DiasLimitFechaVentaPOS = _param.GetInt(Entidades.ParamKeys.DiasLimitFechaDesde, 0);
            ViewBag.SucursalNombre = user.Sucursal?.SucursalNombre ?? "";
            // Operador que figura en el modal "Apertura de Caja": la caja se abre a su nombre (CajasController.AbrirCaja
            // usa ResolverOperadorPOS), no al de la cuenta compartida de produccion.
            ViewBag.OperadorAperturaNombre = operador?.Nombre ?? user.Nombre ?? "";
            ViewBag.IdSucursalPOS = user.IdSucursal;
            ViewBag.IdUsuarioPOS = user.Id;
            ViewBag.PosModoInstancia = modoPosNormalizado;
            ViewBag.PosInstanceId = posInstanceIdNormalizado;
            // F6/F7 (Mis actividades/Nuevo egreso, 2026-09-06 retomado -- ver docs/DECISIONS.md):
            // CajasController.ActividadesCaja/NuevoEgresoCaja necesitan el id de cierre explicito.
            ViewBag.IdCierreActividadPOS = cajaAbierta && cierre != null ? cierre.Id : 0;

            var formasPagoConfig = ObtenerConfiguracionFormaPagoPOS();
            ViewBag.FormasPagoConfig = formasPagoConfig;
            ViewBag.RequierePreseleccionFormaPago = RequierePreseleccionFormaPagoPOS(formasPagoConfig);

            // Para el filtro de sucursal del modal de expendios (batch 5, ver PLAN-POS-UI.md).
            ViewBag.Sucursales = _oSucursalN.findAll();

            if (!cajaAbierta && !puedeOperarSinCaja)
                return View((Entidades.Venta)null);

            var consumidorFinal = _oPersonaN.getConsumidorFinal();
            ViewBag.IdConsumidorFinal = consumidorFinal.idPersona;

            var venta = new Entidades.Venta
            {
                LineasVenta = new List<Entidades.LineaVenta>(),
                Persona = consumidorFinal,
                IdPersona = consumidorFinal.idPersona,
                Vendedor = operador,
                FechaVenta = DateTime.Now
            };

            // Mercado Pago Point (etapa 3): Points habilitados de la sucursal, embebidos en la vista. "" = sin Points:
            // el POS funciona exactamente como siempre (sin modal Point ni llamadas nuevas).
            ViewBag.PointsPosJson = PointsPosJson(user.IdSucursal);

            return View(venta);
        }

        // Mismo criterio que Web/Views/Ventas/POS.cshtml:1670 (empresaTieneCertificadoFacturaElectronica)
        // y PersonasController.ObtenerEmpresaAfipActual: getUsuarioById (DatosPostgres/UsuarioPg.cs:219)
        // ya carga user.Empresa via findEmpresaById, asi que el fallback por Sucursal casi nunca
        // deberia ejecutarse -- se deja igual por si algun camino de resolucion de usuario no la trae.
        // Empresa del usuario con su entorno AFIP (Entorno_HOMO_PROD). Mismo criterio de carga que
        // EmpresaTieneCertificadoFacturaElectronica.
        private Entidades.Empresa ObtenerEmpresaAfipActual()
        {
            var empresa = _usuarioActual?.Empresa;
            if (empresa == null)
            {
                int idEmpresa = _usuarioActual?.IdEmpresa ?? 0;
                if (idEmpresa > 0)
                    empresa = _oSucursalN.findEmpresaById(idEmpresa);
            }
            return empresa;
        }

        // true si la empresa emite en homologacion de AFIP (modo prueba, comprobantes sin validez fiscal).
        private bool EmpresaEnHomologacionAfip()
        {
            return AFIP.AfipEntorno.EsHomologacion(ObtenerEmpresaAfipActual()?.Entorno_HOMO_PROD);
        }

        // El modo prueba marca las facturas con la columna esprueba, que solo existe en Postgres: en SQL
        // Server se bloquea para que una factura de homologacion no quede guardada como real.
        // Devuelve el mensaje de error, o null si se puede emitir.
        private string ValidarEntornoAfipSoportado()
        {
            if (EmpresaEnHomologacionAfip() && !WebCore.Infrastructure.NegocioFactory.UsarPostgres)
                return "El modo prueba (homologación de AFIP) requiere Postgres: en este ambiente no se puede emitir.";
            return null;
        }

        private bool EmpresaTieneCertificadoFacturaElectronica(Entidades.Usuario user)
        {
            var empresaAfip = user?.Empresa;
            if (empresaAfip == null || string.IsNullOrWhiteSpace(empresaAfip.NombreCertificado_pfx))
            {
                int idEmpresa = user?.IdEmpresa ?? 0;
                if (idEmpresa > 0)
                    empresaAfip = _oSucursalN.findEmpresaById(idEmpresa);
            }

            return !string.IsNullOrWhiteSpace(empresaAfip?.NombreCertificado_pfx);
        }

        // Port de VentasController.ObtenerConfiguracionFormaPagoPOS/RequierePreseleccionFormaPagoPOS
        // (batch 3) -- sin cambios de logica. Si el negocio tiene un ajuste de precio distinto
        // segun la forma de pago (ej. recargo en credito), el cajero debe preseleccionar la forma
        // de pago ANTES de cargar productos (para que el precio ya salga ajustado); "Pago Mixto"
        // en el modal de Finalizar solo se habilita cuando hay una preseleccion real.
        private Dictionary<string, decimal> ObtenerConfiguracionFormaPagoPOS()
        {
            return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
            {
                { Entidades.Venta.formaPagoEnum.Efectivo.ToString(), _param.GetDecimal(Entidades.ParamKeys.PorcAjEfectivo, 1m) },
                { Entidades.Venta.formaPagoEnum.Debito.ToString(), _param.GetDecimal(Entidades.ParamKeys.PorcAjDebito, 1m) },
                { Entidades.Venta.formaPagoEnum.Credito.ToString(), _param.GetDecimal(Entidades.ParamKeys.PorcAjCredito, 1m) },
                { Entidades.Venta.formaPagoEnum.CtaCte.ToString(), 1m },
                { Entidades.Venta.formaPagoEnum.Qr.ToString(), _param.GetDecimal(Entidades.ParamKeys.PorcAjQr, 1m) },
                { Entidades.Venta.formaPagoEnum.Transferencia.ToString(), _param.GetDecimal(Entidades.ParamKeys.PorcAjTranf, 1m) }
            };
        }

        private bool RequierePreseleccionFormaPagoPOS(Dictionary<string, decimal> config)
        {
            if (config == null || config.Count == 0)
                return false;

            decimal referencia = config.Values.FirstOrDefault();
            return config.Values.Any(x => x != 1m) || config.Values.Any(x => x != referencia);
        }

        // ===== Preparacion de la venta del POS (extraida de FinalizarVenta el 2026-12-15 sin cambios de comportamiento,
        // para que el cobro con Mercado Pago Point valide y arme la venta exactamente igual antes de mandar el monto) =====

        private sealed class VentaPosPreparada
        {
            public Entidades.Usuario User { get; set; }
            public Entidades.Usuario Operador { get; set; }
            public Entidades.Venta Venta { get; set; }
            public Entidades.CierreCaja CierreParaFecha { get; set; }
            public bool ConClaveUnica { get; set; }
            public bool ConCobroSaldo { get; set; }
            public List<Negocio.CobroJuntoVenta.ParteCobro> PartesCobro { get; set; }
        }

        // Valida el pedido del POS y arma la venta sin guardarla. Devuelve null y "prep" listo, o la respuesta para el
        // POS si no se puede seguir (rechazo, caja cerrada, o la venta de ese carrito ya estaba registrada).
        private IActionResult PrepararVentaPos(FinalizarVentaRequest request, out VentaPosPreparada prep)
        {
            prep = null;
            var user = _usuarioActual;
            var operador = ResolverOperadorPOS(request?.PosInstanceId, user);

            // Bloqueo por inactividad (2026-10-15): la Session del operador POS puede vencer antes que la
            // cookie y ResolverOperadorPOS cae entonces a la cuenta compartida de produccion -- la venta
            // quedaria a nombre de "produccion" en vez del vendedor real. Se rechaza: el cliente conserva
            // el carrito y, al recargar el POS, pide elegir operador de nuevo.
            if (user.EsUsuarioProduccion && operador != null && operador.Id == user.Id)
                return Json(new { ok = false, requiereOperador = true, msg = "La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario: la venta en curso no se pierde." });

            if (request == null || request.LineasVenta == null || !request.LineasVenta.Any())
                return Json(new { ok = false, msg = "No hay productos en la venta" });

            // Idempotencia (ventas en curso): si este carrito ya se convirtio en una venta real
            // (ej. el POST anterior llego pero la respuesta se perdio), se devuelve esa venta en vez
            // de registrar otra igual.
            if (request.ClientId.HasValue && WebCore.Helpers.PosBorradorSettings.Habilitado)
            {
                int? ventaYaRegistrada = CrearVentaBorradorN().ObtenerIdVentaSiYaFinalizada(request.ClientId.Value);
                if (ventaYaRegistrada.HasValue)
                    return Json(new { ok = true, ventaId = ventaYaRegistrada.Value, yaRegistrada = true });
            }

            // POS sin conexion (2026-11-26): la venta online tambien deja su clave unica (posclaveunica), asi una venta
            // cuya respuesta se perdio y despues sale por la cola offline no se duplica. Sin la tabla, camino de siempre.
            bool conClaveUnica = request.ClientId.HasValue && request.CobroSaldo == null
                && WebCore.Helpers.PosOfflineDisponibilidad.Disponible(_empresa);
            if (conClaveUnica)
            {
                var claveExistente = WebCore.Infrastructure.NegocioFactory.CrearPosClaveUnicaRepository(_empresa)
                    .ObtenerPorClientId(request.ClientId!.Value);
                if (claveExistente != null && claveExistente.Tipo == Entidades.PosClaveUnica.TipoVenta)
                    return Json(new { ok = true, ventaId = claveExistente.IdRegistro, yaRegistrada = true });
            }

            // Permisos POS del vendedor (2026-11-02): sin ningun "POS - ..." activo no se vende, y bonificar exige
            // "POS - Bonificacion". El cliente ya lo oculta, pero una llamada directa llegaria igual hasta aca.
            if (!TieneAlgunPermisoPOS(operador))
                return Json(new { ok = false, msg = "No tiene permisos de POS." });

            string errorBonificacion = ValidarBonificacionesDelRequest(request, operador);
            if (errorBonificacion != null)
                return Json(RechazoConAutorizacion(errorBonificacion, Negocio.AutorizacionesProvisoriasPos.AccionBonificar));

            if (user.IdSucursal == 0)
                return Json(new { ok = false, msg = "Seleccione una sucursal antes de finalizar la venta." });

            if (request.IdSucursalPOS != user.IdSucursal)
            {
                var sucursalPos = _oSucursalN.findById(request.IdSucursalPOS);
                string nombreSucursalPos = sucursalPos != null && !string.IsNullOrWhiteSpace(sucursalPos.SucursalNombre)
                    ? sucursalPos.SucursalNombre
                    : "original del POS";

                return Json(new
                {
                    ok = false,
                    msg = "La venta fue iniciada en la sucursal " + nombreSucursalPos +
                          ". Vuelva a la pantalla principal, cambie a esa sucursal y luego finalice la venta."
                });
            }

            var persona = _oPersonaN.findById(request.IdPersona);
            if (persona == null)
                return Json(new { ok = false, msg = "El Cliente no existe." });

            var sucursal = _oSucursalN.findById(user.IdSucursal);
            if (sucursal == null)
                return Json(new { ok = false, msg = "Sucursal inválida." });

            // Momento de CREACION del registro (2026-10-06, ver docs/DECISIONS.md): la validacion de que hay una
            // caja valida al finalizar la venta se hace SIEMPRE contra este instante, nunca contra
            // request.FechaVenta / venta.FechaVenta (la fecha de la venta se puede editar en el POS, la de
            // creacion no). Se toma una sola vez para que validacion y fecha por defecto coincidan.
            DateTime fechaCreacion = DateTime.Now;

            // Item 5b (2026-09-12, ver docs/DECISIONS.md): piso adicional por caja real
            // abierta -- se resuelve aca (antes de validar la fecha) para poder pasarselo a
            // FechaVentaDentroDeVentanaPermitida como primera validacion.
            var cierreParaFecha = ObtenerCierreCajaActual(operador);

            // Item 5 (2026-09-11, ver docs/DECISIONS.md): reemplaza el gate binario anterior
            // (PuedeOperarSinCajaYEditarFecha) -- ahora se respeta la fecha editada en el POS
            // (request.FechaVenta) para CUALQUIER usuario, siempre que caiga dentro de la
            // ventana permitida (FechaVentaDentroDeVentanaPermitida: piso de caja real +
            // ventana de dias). Fuera de rango, o sin fecha enviada, se fuerza DateTime.Now --
            // mismo fallback de siempre, ahora no bypasseable via llamada directa a la API
            // con una fecha arbitraria.
            DateTime fechaVentaFinal = request.FechaVenta.HasValue
                && FechaVentaDentroDeVentanaPermitida(request.FechaVenta.Value, cierreParaFecha?.FechaHoraInicio)
                ? request.FechaVenta.Value
                : fechaCreacion;

            // Bypass de caja cerrada (item 5 original, 2026-09-07 -- ver docs/DECISIONS.md): el permiso
            // (PuedeOperarSinCajaYEditarFecha) NO alcanza. Hace falta ademas la confirmacion explicita de "operar
            // sin caja" que se tilda en el modal de apertura (TieneBypassCajaActivo), igual que en POS() y
            // DesbloquearPOS. Antes solo se miraba el permiso: un admin o un usuario con "modificar venta" al que le
            // cerraban la caja desde otra terminal seguia registrando ventas contra una caja cerrada
            // (2026-11-11, ver docs/DECISIONS.md "Vigilancia de caja del POS").
            bool puedeOperarSinCajaEnCurso = PuedeOperarSinCajaYEditarFecha(operador) && TieneBypassCajaActivo(operador.Id);

            // Cobro junto con la venta (2026-10-21): la venta va SIEMPRE a cuenta corriente (lo que el cliente
            // paga se registra aparte como cobro, con la forma de pago elegida) y sin pago mixto en la venta.
            bool conCobroSaldo = request.CobroSaldo != null;
            string formaPagoVenta = conCobroSaldo ? Entidades.Venta.formaPagoEnum.CtaCte.ToString() : request.FormaPago;

            var venta = new Entidades.Venta
            {
                Persona = persona,
                Sucursal = sucursal,
                Vendedor = operador,
                FechaVenta = fechaVentaFinal,
                TipoComprobante = Convert.ToChar(Entidades.Venta.tipoComprobanteEnum.X.ToString()),
                Observaciones = request.Observaciones ?? "",
                FormaPago = formaPagoVenta,
                EnCtaCte = formaPagoVenta == Entidades.Venta.formaPagoEnum.CtaCte.ToString(),
                PagoMixtoEfectivo = !conCobroSaldo && request.EsPagoMixto ? request.Efectivo : 0
            };

            if (venta.EnCtaCte && (!venta.FormaPago.Equals(Entidades.Venta.formaPagoEnum.CtaCte.ToString())
                || persona.idPersona.Equals(_param.GetInt(ParamKeys.IdConsumidorFinal, 0))))
            {
                return Json(new
                {
                    ok = false,
                    msg = "Las ventas en Cuenta Corriente (CTA.CTE.) no pueden ser a Consumidor Final" +
                          "\n\nPor favor, revisa los datos ingresados y vuelva a intentarlo."
                });
            }

            // Bug real encontrado leyendo el clasico (Web/Controllers/VentasController.cs:596):
            // ahi ya usaba "operador", no "user" -- WebCore se habia desviado (tercera ronda
            // de pedidos, 2026-09-10, ver docs/DECISIONS.md).
            // Siempre con la fecha de CREACION (fechaCreacion), NO con venta.FechaVenta: una venta con fecha
            // editada no puede "colarse" en una caja que ya no esta abierta ahora.
            bool cajaAbierta = _oCierreN.validarCajaAbiertaVendedor(fechaCreacion, venta.Sucursal, operador);
            if (!cajaAbierta && !puedeOperarSinCajaEnCurso)
                // cajaCerrada: el POS corta la venta, la resguarda y pide abrir caja de nuevo (pos-caja-vigilante.js).
                return Json(new { ok = false, cajaCerrada = true, msg = "La caja ha sido cerrada." });

            List<Entidades.LineaVenta> lineasVenta = ConstruirLineasVentaDesdeRequest(request);
            CompletarAnulacionesVenta(lineasVenta);

            venta.LineasVenta = lineasVenta;
            venta.ListaExpendios = (request.ListaExpendios ?? new List<int>())
                .Where(x => x > 0)
                .Distinct()
                .ToList();

            // Cobro junto con la venta: se valida TODO antes de guardar nada (importe, forma, mixto, caja abierta),
            // asi un cobro mal armado no deja una venta a cta cte sin su cobro.
            List<Negocio.CobroJuntoVenta.ParteCobro> partesCobro = null;
            if (conCobroSaldo)
            {
                var errorCobro = ValidarCobroJuntoVenta(request.CobroSaldo, venta, cierreParaFecha, out partesCobro);
                if (errorCobro != null)
                    return Json(new { ok = false, msg = errorCobro });
            }

            prep = new VentaPosPreparada
            {
                User = user,
                Operador = operador,
                Venta = venta,
                CierreParaFecha = cierreParaFecha,
                ConClaveUnica = conClaveUnica,
                ConCobroSaldo = conCobroSaldo,
                PartesCobro = partesCobro
            };
            return null;
        }

        // ===== Nucleo POS transaccional (ver docs/10-migracion-aspnet-core/PLAN-POS.md) =====
        //
        // FinalizarVenta/ModificarVenta portados SIN Session["VentaActiva"] -- decision de diseño
        // confirmada en el plan: el original ya reconstruye LineasVenta siempre desde el request
        // del cliente (nunca desde Session), asi que el diseño sin estado de servidor no cambia
        // comportamiento observable. AgregarProducto NO se porta -- confirmado codigo muerto (
        // ningun .js del original le pega, ver PLAN-POS.md seccion 2).
        //
        // Vendedor real (Batch 5, 2026-09-06, ver docs/DECISIONS.md): resuelto via
        // ResolverOperadorPOS -- para un usuario de produccion es el operador ya autorizado con
        // password real para este posInstanceId; para cualquier usuario normal es el mismo `user`
        // de siempre, cero cambio de comportamiento.
        // [FromBody]: el cliente original (pos-cart.js) manda `data: JSON.stringify(payload)` --
        // en MVC5 el JsonValueProviderFactory bindea eso automaticamente sin atributo; en ASP.NET
        // Core hace falta declararlo explicito para un Controller comun (no [ApiController]).
        [HttpPost]
        public IActionResult FinalizarVenta([FromBody] FinalizarVentaRequest request)
        {
            try
            {
                // Validacion y armado de la venta (compartido con el cobro con Point, 2026-12-15): un retorno temprano es
                // un rechazo o la venta ya registrada de un reintento.
                var corte = PrepararVentaPos(request, out var prep);
                if (corte != null) return corte;
                var user = prep.User;
                var operador = prep.Operador;
                var venta = prep.Venta;
                bool conClaveUnica = prep.ConClaveUnica;
                bool conCobroSaldo = prep.ConCobroSaldo;
                var partesCobro = prep.PartesCobro;
                var cierreParaFecha = prep.CierreParaFecha;

                int idVenta;
                if (conClaveUnica)
                {
                    // Misma venta, grabada junto con su clave en una sola transaccion (ver agregarVentaConClave).
                    var resultadoClave = _oVentaN.agregarVentaConClave(venta, new Entidades.PosClaveUnica
                    {
                        ClientId = request.ClientId!.Value,
                        Origen = Entidades.PosClaveUnica.OrigenOnline,
                        IdSucursal = user.IdSucursal,
                        IdUsuario = operador.Id,
                        IdUsuarioSync = user.Id,
                        FechaLocal = venta.FechaVenta
                    });
                    if (resultadoClave.YaRegistrada)
                        return Json(new { ok = true, ventaId = resultadoClave.IdVenta, yaRegistrada = true });
                    idVenta = resultadoClave.IdVenta;
                }
                else
                {
                    idVenta = _oVentaN.agregarVenta(venta);
                }

                // Que pesada de la balanza termino en cada linea (mejor esfuerzo: nunca frena la venta).
                WebCore.Services.PesadasVentaService.Registrar(_empresa, idVenta, request.LineasVenta);

                // Ventas en curso: la venta ya quedo guardada, se marca el borrador como FINALIZADA. Mejor
                // esfuerzo: si esto falla NO se le avisa al cajero (la venta esta bien); solo queda el
                // borrador ACTIVA, que luego aparece como "interrumpida" y el admin lo ve.
                if (request.ClientId.HasValue && WebCore.Helpers.PosBorradorSettings.Habilitado)
                {
                    try
                    {
                        CrearVentaBorradorN().MarcarFinalizada(request.ClientId.Value, idVenta);
                    }
                    catch (Exception exBorrador)
                    {
                        System.Diagnostics.Trace.TraceWarning("No se pudo marcar la venta en curso como finalizada (venta #" + idVenta + "): " + exBorrador.Message);
                    }
                }

                // Terminada la venta (finalizada o cancelada, las dos pasan por aca) termina la autorizacion provisoria de
                // otro usuario para bonificar: la proxima venta vuelve a pedirla (2026-11-03).
                WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(
                    HttpContext.Session, CrearAutorizacionPosRepo(), request.PosInstanceId,
                    Negocio.AutorizacionesProvisoriasPos.AccionBonificar, null, "guardado");

                // Cobro con el Point tipeado a mano (etapa 3 de Mercado Pago Point): se registra para la conciliacion.
                if (request.PointManual != null && !conCobroSaldo)
                    RegistrarCobroPointManual(request, venta, idVenta, user);

                if (conCobroSaldo)
                {
                    var registrados = RegistrarCobrosJuntoVenta(request.CobroSaldo!, partesCobro!, venta, idVenta, cierreParaFecha!, out string cobroError);
                    // Nombres explicitos (minuscula): el POS los lee tal cual, sin depender de la politica de nombres del JSON.
                    var cobros = registrados.Select(c => new { id = c.Id, formaPago = c.FormaPago, importe = c.Importe }).ToList();
                    return Json(new { ok = true, ventaId = idVenta, cobros, cobroError });
                }

                return Json(new { ok = true, ventaId = idVenta });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error al finalizar la venta", error = ex.Message });
            }
        }

        // ===== Cobro junto con la venta (2026-10-21, ver docs/DECISIONS.md "Cobrar el saldo del cliente al
        // finalizar la venta") =====

        // Resultado de un cobro registrado, tal como lo devuelve FinalizarVenta al POS.
        private sealed class CobroRegistrado
        {
            public int Id { get; set; }
            public string FormaPago { get; set; }
            public decimal Importe { get; set; }
        }

        // Valida el cobro ANTES de guardar la venta y devuelve el mensaje de error (null = todo bien) y las partes a
        // cobrar. `venta` ya trae sus lineas armadas. Con "Paga todo" el importe es la deuda que quedaria tras esta
        // venta (saldo actual - importe de la venta); en pago simple se recalcula despues de guardar con el saldo
        // real (ver RegistrarCobrosJuntoVenta), aca solo sirve para validar que hay deuda.
        private string ValidarCobroJuntoVenta(CobroSaldoDto cobro, Entidades.Venta venta, Entidades.CierreCaja cajaAbierta,
            out List<Negocio.CobroJuntoVenta.ParteCobro> partes)
        {
            partes = null;
            int idPersona = venta.Persona.idPersona;

            // El cobro se asienta en la caja del operador (egreso de caja): sin caja abierta REAL no se puede, aunque
            // el usuario tenga el bypass de "vender sin caja" (ese permiso es para la venta, no para mover plata).
            if (cajaAbierta == null || cajaAbierta.UsuarioInicio == null)
                return "Para registrar el cobro necesitás una caja abierta.";

            if (_ctaCteReservada.SaldoOculto(idPersona) && cobro.PagaTodo)
                return "No se puede cobrar todo el saldo de este cliente: su cuenta corriente es reservada.";

            decimal importe = cobro.Importe;
            if (cobro.PagaTodo)
            {
                decimal saldoActual = _oCtaCteN.obtenerSaldoPersona(idPersona) ?? 0m;
                decimal importeVenta = venta.LineasVenta != null && venta.LineasVenta.Count > 0
                    ? Convert.ToDecimal((double)venta.getImporteVenta(venta))
                    : 0m;
                importe = Negocio.CobroJuntoVenta.ImportePagaTodo(saldoActual - importeVenta);
                if (importe <= 0m)
                    return "El cliente no tiene deuda para cobrar con esta venta.";
            }

            var resultado = Negocio.CobroJuntoVenta.Partes(importe, cobro.FormaPago, cobro.EsMixto, cobro.Efectivo);
            if (!resultado.Ok)
                return resultado.Error;

            partes = resultado.Partes;
            return null;
        }

        // Registra los cobros (1, o 2 en pago mixto) DESPUES de guardar la venta, uno por forma de pago, igual que un
        // cobro de F2 > Cuenta corriente (numero de recibo automatico, egreso de caja del operador). Con "Paga todo" y
        // un solo cobro el importe se recalcula con el saldo real (ya con la venta asentada); en mixto se usan las
        // partes ya validadas. Si algo falla NO se deshace la venta (ya esta guardada y a cta cte): se loguea y se
        // devuelve `cobroError` para que el POS avise y el cajero cobre desde F2. Devuelve lo registrado hasta ahi.
        private List<CobroRegistrado> RegistrarCobrosJuntoVenta(CobroSaldoDto cobro, List<Negocio.CobroJuntoVenta.ParteCobro> partes,
            Entidades.Venta venta, int idVenta, Entidades.CierreCaja cajaAbierta, out string cobroError)
        {
            cobroError = null;
            var registrados = new List<CobroRegistrado>();

            try
            {
                int idPersona = venta.Persona.idPersona;

                // "Paga todo" simple: el importe sale del saldo real, que ya incluye el Debito de la venta.
                if (cobro.PagaTodo && !cobro.EsMixto)
                {
                    decimal saldoReal = _oCtaCteN.obtenerSaldoPersona(idPersona) ?? 0m;
                    decimal deuda = Negocio.CobroJuntoVenta.ImportePagaTodo(saldoReal);
                    if (deuda <= 0m)
                    {
                        cobroError = "El cliente ya no tiene deuda: no se registró el cobro.";
                        return registrados;
                    }
                    partes = new List<Negocio.CobroJuntoVenta.ParteCobro> { new Negocio.CobroJuntoVenta.ParteCobro(partes[0].FormaPago, deuda) };
                }

                DateTime fechaCobro = DateTime.Now;
                foreach (var parte in partes)
                {
                    var pago = new Entidades.Pago
                    {
                        Persona = venta.Persona,
                        Sucursal = venta.Sucursal,
                        Fecha = fechaCobro,
                        AProveedor = false,
                        FormaPago = parte.FormaPago,
                        Importe = (float)parte.Importe,
                        Efectivo = 0,
                        Banco = "",
                        NroCheque = "",
                        TitularCheque = "",
                        ConteoBilletes = Negocio.CobroJuntoVenta.ConteoAGuardar(cobro.ConteoBilletes, parte.FormaPago, cobro.EsMixto, cobro.PagaTodo),
                        Cheques = new List<Entidades.Cheque>(),
                        Observaciones = "Cobro junto con la venta #" + idVenta,
                        NroRecibo = _oCtaCteN.getNroReciboAutomatico(venta.Sucursal.idSucursal),
                        // El operador de la caja, no la cuenta compartida de produccion (2026-12-12): asi lo reconoce como propio.
                        CreadoPor = cajaAbierta.UsuarioInicio
                    };
                    pago.FormaPago_ = (Entidades.Pago.formasPago)Enum.Parse(typeof(Entidades.Pago.formasPago), pago.FormaPago);

                    var (valido, mensaje) = _oCtaCteN.ValidarPago(pago);
                    if (!valido)
                    {
                        cobroError = string.IsNullOrWhiteSpace(mensaje) ? "No se pudo validar el cobro." : mensaje;
                        return registrados;
                    }

                    var guardado = _oCtaCteN.addOrEditPago(pago, cajaAbierta, null);
                    registrados.Add(new CobroRegistrado { Id = guardado.Id, FormaPago = parte.FormaPago, Importe = parte.Importe });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "La venta {IdVenta} se registro en cuenta corriente pero fallo el cobro que se cargaba junto con ella", idVenta);
                cobroError = "No se pudo registrar el cobro: " + ex.GetBaseException().Message;
            }

            return registrados;
        }

        [HttpPost]
        // Permisos reales portados 2026-09-06 (Batch 5, ver docs/DECISIONS.md) -- port literal de
        // Web/Controllers/VentasController.cs:636-733 (antes solo escritura, sin ningun chequeo,
        // bajo el usuario stub Admin=true que siempre resolvia "permitido").
        public IActionResult ModificarVenta([FromBody] FinalizarVentaRequest request)
        {
            try
            {
                var user = _usuarioActual;
                bool soloFormaPago = request != null && request.SoloFormaPago;

                if (request == null || request.IdVenta <= 0)
                    return Json(new { ok = false, msg = "Venta inválida" });

                var venta = _oVentaN.getVentaById(request.IdVenta);
                if (venta == null)
                    return Json(new { ok = false, msg = "La venta no existe." });

                // Estado ORIGINAL de la venta, capturado antes de que ModificarVenta lo pise (cambia sucursal, fecha, forma
                // de pago y reemplaza las lineas): se usa para saber a que caja pertenecia y que cambio realmente.
                // Cambios en cajas cerradas (2026-10-06, ver docs/DECISIONS.md "Cambios en cajas cerradas y reapertura").
                int duenoVentaOriginal = venta.Vendedor != null ? venta.Vendedor.Id : 0;
                int sucursalVentaOriginal = venta.Sucursal != null ? venta.Sucursal.idSucursal : 0;
                DateTime fechaVentaOriginal = venta.FechaVenta;
                string formaPagoOriginal = venta.FormaPago;
                double importeVentaOriginal = venta.LineasVenta != null && venta.LineasVenta.Count > 0
                    ? venta.getImporteVenta(venta)
                    : venta.TotalImporte;

                // Abierta desde el menu Ventas: manda "Ventas: Ver y modificar" de quien opera y no los permisos del POS.
                bool desdeVentas = PuedeModificarDesdeVentas(request.DesdeVentas, out var quienDesdeVentas);
                var operador = desdeVentas ? quienDesdeVentas : ResolverOperadorPOS(request.PosInstanceId, user);

                // Cuenta corriente reservada: no se modifica una venta que el operador no puede ver.
                if (_ctaCteReservada.RegistroOculto(Entidades.RestriccionCtaCteReservada.TablaVentas, venta.IdVenta, operador))
                    return Json(new { ok = false, msg = WebCore.Helpers.ProtegerRegistroReservadoFilter.MensajeDenegado });

                // Mismo fix que POS() (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md):
                // la caja se abre a nombre del operador real, hay que buscarla con ese mismo operador.
                var cierreActual = ObtenerCierreCajaActual(operador);
                // Un administrador que autorizo a este operador a modificar ESTA venta la deja sin los limites de caja y de
                // dias, como si la modificara el administrador (2026-11-03). Cambiar la forma de pago no pide permiso.
                bool autorizadaPorAdmin = !soloFormaPago
                    && AutorizanteVigente(request.PosInstanceId, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta)?.Admin == true;
                // Desde el menu Ventas tampoco rigen: el permiso alcanza a cualquier venta, tambien de cajas ya cerradas (se
                // pide la confirmacion de siempre y queda el aviso en el cierre).
                bool tienePermisoAdministrativoVenta = TienePermisoAdministrativoSobreVenta(venta, operador) || autorizadaPorAdmin || desdeVentas;

                if (soloFormaPago)
                {
                    if (!desdeVentas && !PuedeCambiarFormaPago(venta, operador, cierreActual))
                        return Json(new { ok = false, msg = ObtenerMotivoNoPuedeCambiarFormaPago(venta, operador, cierreActual) });
                }
                else
                {
                    if (!desdeVentas && !PuedeModificarVentaOAutorizada(venta, operador, cierreActual, request.PosInstanceId))
                    {
                        // Solo si es el PERMISO lo que le falta al operador se ofrece la autorizacion de otro usuario;
                        // si lo tiene y la venta no es de su caja, el rechazo es el de siempre.
                        bool puedeAutorizar = !WebCore.Helpers.AutorizacionProvisoriaPosHelper.TienePermiso(
                            _oUsuarioN, operador, Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta);
                        return Json(puedeAutorizar
                            ? RechazoConAutorizacion("No tiene permisos para modificar esta venta.", Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta)
                            : new { ok = false, msg = "No tiene permisos para modificar esta venta." });
                    }
                }

                if (request.LineasVenta == null || !request.LineasVenta.Any())
                    return Json(new { ok = false, msg = "No hay productos en la venta" });

                // Bonificar exige "POS - Bonificacion"; las bonificaciones que la venta ya tenia se aceptan (2026-11-02).
                string errorBonificacionMod = soloFormaPago ? null : ValidarBonificacionesDelRequest(request, operador, venta.LineasVenta);
                if (errorBonificacionMod != null)
                    return Json(RechazoConAutorizacion(errorBonificacionMod, Negocio.AutorizacionesProvisoriasPos.AccionBonificar));

                if (user.IdSucursal == 0 && !tienePermisoAdministrativoVenta)
                    return Json(new { ok = false, msg = "Seleccione una sucursal antes de guardar la venta." });

                if (!tienePermisoAdministrativoVenta &&
                    (request.IdSucursalPOS != user.IdSucursal || venta.Sucursal == null || venta.Sucursal.idSucursal != user.IdSucursal))
                    return Json(new { ok = false, msg = "La venta pertenece a otra sucursal. Cambie a la sucursal correcta antes de modificarla." });

                var persona = _oPersonaN.findById(request.IdPersona);
                if (persona == null)
                    return Json(new { ok = false, msg = "El Cliente no existe." });

                venta.Persona = persona;

                int idSucursalDestino = venta.Sucursal != null && venta.Sucursal.idSucursal > 0
                    ? venta.Sucursal.idSucursal
                    : user.IdSucursal;

                venta.Sucursal = _oSucursalN.findById(idSucursalDestino);
                if (venta.Sucursal == null)
                    return Json(new { ok = false, msg = "Sucursal inválida." });

                if (!tienePermisoAdministrativoVenta && (cierreActual == null || cierreActual.UsuarioInicio == null))
                    return Json(new { ok = false, msg = "La caja ha sido cerrada." });

                bool cajaAbierta = tienePermisoAdministrativoVenta ||
                    _oCierreN.validarCajaAbiertaVendedor(venta.FechaVenta, venta.Sucursal, cierreActual.UsuarioInicio);

                if (!cajaAbierta)
                    return Json(new { ok = false, msg = "La caja ha sido cerrada." });

                venta.Observaciones = request.Observaciones ?? venta.Observaciones ?? "";
                venta.FormaPago = request.FormaPago;
                venta.EnCtaCte = request.FormaPago == Entidades.Venta.formaPagoEnum.CtaCte.ToString();
                venta.PagoMixtoEfectivo = request.EsPagoMixto ? request.Efectivo : 0;

                // Cambio de fecha (2026-12-03, ver docs/DECISIONS.md "Fecha al modificar una venta"): el limite es solo el
                // permiso. Admin (o autorizado por un admin): cualquier fecha hasta ahora. Usuario con "POS - Ultimas
                // Ventas": hasta los dias editar de su permiso (PuedeEditarFechaVentaOAutorizada -> tienePermiso con la
                // fecha NUEVA), aunque quede antes de la apertura de su caja; ese caso deja un aviso en la caja (mas abajo).
                // Ya no rigen el parametro diasLimitFechaDesde ni el piso de la caja abierta (FechaVentaDentroDeVentanaPermitida
                // sigue solo para la venta nueva, en FinalizarVenta). Se compara a nivel de minuto (CambioFecha): el POS
                // manda la fecha sin fracciones de segundo y la base las guarda, asi que guardar sin tocarla no es un cambio.
                bool cambioFechaVenta = !soloFormaPago && request.FechaVenta.HasValue
                    && Negocio.CambioCajaCerrada.CambioFecha(venta.FechaVenta, request.FechaVenta.Value);
                if (cambioFechaVenta)
                {
                    if (request.FechaVenta.Value > DateTime.Now)
                        return Json(new { ok = false, msg = "La fecha de la venta no puede ser posterior a la fecha y hora actual." });

                    if (!desdeVentas && !PuedeEditarFechaVentaOAutorizada(venta, request.FechaVenta.Value, operador, request.PosInstanceId))
                        return Json(RechazoConAutorizacion("No tiene permisos para modificar la venta con la fecha seleccionada.",
                            Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta));

                    venta.FechaVenta = request.FechaVenta.Value;
                }

                if (venta.EnCtaCte && (!venta.FormaPago.Equals(Entidades.Venta.formaPagoEnum.CtaCte.ToString())
                    || persona.idPersona.Equals(_param.GetInt(ParamKeys.IdConsumidorFinal, 0))))
                {
                    return Json(new
                    {
                        ok = false,
                        msg = "Las ventas en Cuenta Corriente (CTA.CTE.) no pueden ser a Consumidor Final" +
                              "\n\nPor favor, revisa los datos ingresados y vuelva a intentarlo."
                    });
                }

                venta.LineasVenta = ConstruirLineasVentaDesdeRequest(request);
                venta.ListaExpendios = (request.ListaExpendios ?? new List<int>())
                    .Where(x => x > 0)
                    .Distinct()
                    .ToList();
                CompletarAnulacionesVenta(venta.LineasVenta);

                // ---- Cajas YA CERRADAS afectadas (2026-10-06, ver docs/DECISIONS.md) ----
                // La venta pertenecia a una caja por (vendedor, sucursal, fecha): se evalua la caja de la fecha/sucursal
                // ORIGINAL y, si cambiaron, tambien la de destino. Si alguna esta cerrada y el cambio altera monto,
                // forma de pago, fecha o sucursal, se pide confirmacion (el servidor decide, no el cliente).
                double importeVentaNuevo = venta.getImporteVenta(venta);
                var cajaCerradaN = new Negocio.CajaCerradaServicio(_oCierreN);
                var consultasCaja = new List<Negocio.CajaCerradaConsulta>
                {
                    new Negocio.CajaCerradaConsulta(duenoVentaOriginal, sucursalVentaOriginal, fechaVentaOriginal)
                };
                if (Negocio.CambioCajaCerrada.CambioFecha(fechaVentaOriginal, venta.FechaVenta) || venta.Sucursal.idSucursal != sucursalVentaOriginal)
                    consultasCaja.Add(new Negocio.CajaCerradaConsulta(duenoVentaOriginal, venta.Sucursal.idSucursal, venta.FechaVenta));
                var cajasCerradasVenta = cajaCerradaN.Evaluar(consultasCaja.ToArray());

                if (cajasCerradasVenta.Count > 0 && !request.ConfirmarCajaCerrada
                    && Negocio.CambioCajaCerrada.HuboCambioQueAfectaCierre(
                        importeVentaOriginal, importeVentaNuevo, formaPagoOriginal, venta.FormaPago,
                        fechaVentaOriginal, venta.FechaVenta, sucursalVentaOriginal, venta.Sucursal.idSucursal))
                {
                    var cambioVenta = new List<string>();
                    if (Math.Abs(importeVentaOriginal - importeVentaNuevo) >= Negocio.CambioCajaCerrada.ToleranciaImporte)
                        cambioVenta.Add(WebCore.Helpers.CajaCerradaRespuesta.LineaImporte("Monto de la venta", importeVentaOriginal, importeVentaNuevo));
                    if (!string.Equals((formaPagoOriginal ?? "").Trim(), (venta.FormaPago ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                        cambioVenta.Add(WebCore.Helpers.CajaCerradaRespuesta.LineaTexto("Forma de pago", formaPagoOriginal, venta.FormaPago));
                    if (Negocio.CambioCajaCerrada.CambioFecha(fechaVentaOriginal, venta.FechaVenta))
                        cambioVenta.Add(WebCore.Helpers.CajaCerradaRespuesta.LineaFecha("Fecha de la venta", fechaVentaOriginal, venta.FechaVenta));
                    if (venta.Sucursal.idSucursal != sucursalVentaOriginal)
                        cambioVenta.Add("Sucursal de la venta: " + sucursalVentaOriginal + " → " + venta.Sucursal.idSucursal);

                    return Json(WebCore.Helpers.CajaCerradaRespuesta.Confirmacion(cajasCerradasVenta, cambioVenta, "modificar"));
                }

                _oVentaN.modificarVenta(venta, venta.Sucursal.idSucursal, !soloFormaPago, null);
                if (!soloFormaPago)
                    WebCore.Services.PesadasVentaService.Registrar(_empresa, venta.IdVenta, request.LineasVenta);

                // Aviso en el cierre de cada caja afectada (cualquier modificacion, aunque no haya pedido confirmacion:
                // p. ej. solo observaciones). Fuera de la transaccion de la venta: si falla solo se loguea.
                cajaCerradaN.Registrar(
                    Entidades.AuditoriaCierreCaja.OrigenVenta, venta.IdVenta, Entidades.AuditoriaCierreCaja.AccionModificacion,
                    cajasCerradasVenta, operador.Id, operador.Nombre,
                    importeVentaOriginal, importeVentaNuevo, formaPagoOriginal, venta.FormaPago,
                    soloFormaPago ? "Cambio de forma de pago desde el detalle de la venta."
                        : desdeVentas ? "Venta modificada desde el menú Ventas." : "Venta modificada desde el POS.");

                // Si el cambio de fecha saco la venta de la caja abierta de su vendedor (o la metio), aviso en esa caja.
                if (cambioFechaVenta)
                    RegistrarCambioFechaEnCajaAbierta(venta, duenoVentaOriginal, sucursalVentaOriginal, fechaVentaOriginal,
                        operador, importeVentaOriginal, importeVentaNuevo);

                // Guardada la venta, termina la autorizacion provisoria de otro usuario para modificarla (2026-11-03).
                if (!soloFormaPago)
                    WebCore.Helpers.AutorizacionProvisoriaPosHelper.Revocar(
                        HttpContext.Session, CrearAutorizacionPosRepo(), request.PosInstanceId,
                        Negocio.AutorizacionesProvisoriasPos.AccionModificarVenta, venta.IdVenta, "guardado");

                return Json(new { ok = true, ventaId = venta.IdVenta });
            }
            catch (Exception ex)
            {
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "Error al modificar la venta", error = ex.Message });
            }
        }

        // Port de VentasController.BuscarProducto (2026-09-04): usa Negocio.BarcodeInterpreter,
        // la clase compartida (Ventas y Expendio) que centraliza los 2 mecanismos --codigo
        // generico (sufijo "G<n>"/precio manual) y codigos de barra internos de balanza
        // (EAN-13 prefijo 20-29, formato configurable por empresa)-- que hasta ahora vivian
        // duplicados en los 2 controllers. Portada por la sesion en paralelo que la desarrollo
        // (ver docs/DECISIONS.md), incorporada aca reemplazando la version simplificada del
        // 2026-09-03 (que usaba la logica vieja de PuntosExpendioController.BuscarProductoPOS,
        // sin el motor de codigos internos, porque en ese momento BarcodeInterpreter todavia no
        // compilaba). Misma logica que el original, sin cambios.
        [HttpGet]
        public IActionResult BuscarProducto(string codigo, bool ingresoCantidadX = false)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(codigo))
                    return Json(new { error = "Código vacío" });

                codigo = codigo.Replace(",", ".");

                int idEmpresaSesion = _usuarioActual.IdEmpresa;

                var generico = _oBarcodeInterpreter.InterpretarCodigoGenerico(
                    codigo, ingresoCantidadX, _param.GetLong(ParamKeys.CodProdGenerico, 0L));

                if (generico.FormatoInvalido)
                    return Json(new { error = "Formato de código inválido" });

                Entidades.Corte corte;
                decimal? cantidadSugerida = null;

                if (generico.EsGenerico)
                {
                    corte = idEmpresaSesion > 0
                        ? _oCorteN.findCorteByCodigoEmpresa(generico.CodigoProducto, idEmpresaSesion, false)
                        : _oCorteN.findCorteByCodigo(generico.CodigoProducto, false);

                    if (corte == null || (idEmpresaSesion > 0 && corte.IdEmpresa != idEmpresaSesion))
                        return Json(new { success = false, message = "No existe  el código genérico" });

                    corte.PrecioKg = generico.PrecioManual.Value;
                }
                else
                {
                    var interno = _oBarcodeInterpreter.Interpretar(codigo, idEmpresaSesion);

                    if (interno.EsCodigoInterno)
                    {
                        if (interno.Caso == Entidades.CasoInterpretacionBarcode.EstructuraInvalida)
                            return Json(new { success = false, message = interno.MensajeDiagnostico });

                        if (interno.Caso == Entidades.CasoInterpretacionBarcode.ProductoNoEncontrado)
                            return Json(new { success = false, message = "Código inexistente" });

                        corte = interno.Producto;
                        if (interno.TipoValor == Entidades.TipoValorCodigoBarras.Precio)
                            corte.PrecioKg = (float)interno.Valor.Value;
                        else
                            cantidadSugerida = interno.Valor;
                    }
                    else
                    {
                        long codigoProducto = Convert.ToInt64(codigo);
                        corte = idEmpresaSesion > 0
                            ? _oCorteN.findCorteByCodigoEmpresa(codigoProducto, idEmpresaSesion, false)
                            : _oCorteN.findCorteByCodigo(codigoProducto, false);

                        if (corte == null || (idEmpresaSesion > 0 && corte.IdEmpresa != idEmpresaSesion))
                            return Json(new { success = false, message = "Código inexistente" });
                    }
                }

                return Json(new
                {
                    id = corte.IdCorte,
                    nombre = corte.CorteDesc,
                    precioKg = Math.Round((double)corte.PrecioKg, 2),
                    precioOriginal = Math.Round((double)corte.PrecioKg, 2),
                    codigo = corte.codigo,
                    pesable = corte.Pesable,
                    cantidadSugerida
                });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // Port de VentasController.BuscarExpendiosPOS/ObtenerExpendioPOS (2026-09-04, PLAN-POS.md
        // batch 5): expendios asociados al POS (ventas cargadas primero desde PuntosExpendio y
        // luego buscadas/asignadas a una venta de caja). Session["Usuario"] -> _usuarioActual
        // (stateless, ver diseno confirmado en PLAN-POS.md seccion 3) y JsonRequestBehavior.
        // AllowGet (no aplica en ASP.NET Core).
        //
        // AGREGADO 2026-09-04 (PLAN-POS-UI.md, refinamiento del batch 5, pedido explicito del
        // usuario -- ver docs/DECISIONS.md): filtros avanzados fechaHasta + sucursal. idSucursal
        // sigue la misma convencion que Ventas/Index ("-1" = todas las sucursales, no 0); por
        // defecto (sin filtro explicito) sigue siendo la sucursal del usuario actual, igual que
        // el comportamiento original. Cambio de query: obtenerUltimosExpendios (ultimosMinutos)
        // -> obtenerExpendiosAvanzado (fechaDesde/fechaHasta reales), metodo nuevo y aditivo en
        // Datos/DatosPostgres -- no se toco el original, que sigue usando la version del original.
        // 2026-10-04 (ver docs/DECISIONS.md): idPersona > 0 filtra en SQL por esa persona; 0 = sin filtro y
        // el camino es exactamente el de siempre. 2026-10-29: "de esa persona" = expendios guardados con su
        // id (expendios.idpersona) O cuya Identificacion cliente es igual a la identificacion de la persona
        // (los expendios con texto libre tienen idpersona NULL).
        [HttpGet]
        public IActionResult BuscarExpendiosPOS(DateTime? fechaDesde = null, DateTime? fechaHasta = null, int idSucursal = 0, string estado = "Pendientes", string texto = "", string idsActuales = "", int idPersona = 0)
        {
            try
            {
                var user = _usuarioActual;
                if (user == null || user.IdSucursal == 0)
                    return Json(new { ok = false, msg = "Sesión inválida o sucursal no seleccionada." });

                DateTime fechaDesdeReal = fechaDesde ?? DateTime.Today;
                if (RangoFechas.Invertido(fechaDesdeReal, fechaHasta))
                    return Json(new { ok = false, msg = RangoFechas.Mensaje });
                int idSucursalConsulta = idSucursal == -1 ? 0 : (idSucursal > 0 ? idSucursal : user.IdSucursal);

                DataTable dt;
                if (idPersona > 0)
                {
                    // Sin implementacion (SQL Server) se avisa en vez de ignorar el filtro en silencio.
                    if (_expendioClienteRepo == null)
                        return Json(new { ok = false, msg = "El filtro por persona no está disponible en esta base de datos." });

                    dt = _expendioClienteRepo.obtenerExpendiosPorPersona(idPersona, fechaDesdeReal, fechaHasta, idSucursalConsulta);
                }
                else
                {
                    dt = _oVentaN.obtenerExpendiosAvanzado(fechaDesdeReal, fechaHasta, idSucursalConsulta);
                }
                List<int> idsEnVentaActual = ParseIdsExpendio(idsActuales);
                string estadoNormalizado = (estado ?? "Pendientes").Trim().ToUpperInvariant();
                string textoNormalizado = (texto ?? "").Trim();
                int nroExpendio;
                bool buscarPorNumero = int.TryParse(textoNormalizado, out nroExpendio);

                var filas = dt.AsEnumerable()
                    .Where(row =>
                    {
                        int idExpendio = ToInt(row["idExpendio"]);
                        int idVenta = ToInt(row["idVenta"]);
                        bool estaAsignadoDb = idVenta > 0 && idVenta != idExpendio;
                        bool estaEnVentaActual = idsEnVentaActual.Contains(idExpendio);

                        switch (estadoNormalizado)
                        {
                            case "ASIGNADOS":
                                if (!estaAsignadoDb && !estaEnVentaActual) return false;
                                break;
                            case "TODOS":
                                break;
                            default:
                                if (estaAsignadoDb || estaEnVentaActual) return false;
                                break;
                        }

                        if (string.IsNullOrWhiteSpace(textoNormalizado))
                            return true;

                        string identificacion = ToStr(row["identificacionExpendio"]);
                        if (buscarPorNumero && idExpendio == nroExpendio)
                            return true;

                        // Tambien busca por numero de remito (sector REMITOS). La columna solo existe en Postgres.
                        string nroRemitoFila = row.Table.Columns.Contains("nroremito") ? ToStr(row["nroremito"]) : "";
                        return identificacion.IndexOf(textoNormalizado, StringComparison.OrdinalIgnoreCase) >= 0
                            || nroRemitoFila.IndexOf(textoNormalizado, StringComparison.OrdinalIgnoreCase) >= 0;
                    })
                    .OrderBy(row => ToDate(row["fechaExpendio"]))
                    .ThenBy(row => ToInt(row["idExpendio"]))
                    .Select(row =>
                    {
                        int idExpendio = ToInt(row["idExpendio"]);
                        int idVenta = ToInt(row["idVenta"]);
                        DateTime fechaExpendio = ToDate(row["fechaExpendio"]);

                        return new
                        {
                            fechaExpendio = fechaExpendio.ToString("yyyy-MM-ddTHH:mm:ss"),
                            hora = fechaExpendio.ToString("HH:mm"),
                            idExpendio = idExpendio,
                            identificacionExpendio = ToStr(row["identificacionExpendio"]),
                            sector = ToStr(row["sector"]),
                            nroRemito = row.Table.Columns.Contains("nroremito") ? ToStr(row["nroremito"]) : "",
                            codigo = ToInt(row["codigo"]),
                            producto = ToStr(row["corte"]),
                            cantKg = ToDecimal(row["cantKg"]),
                            precioKg = ToDecimal(row["precioKg"]),
                            total = ToDecimal(row["total"]),
                            vendedor = ToStr(row["vendedor"]),
                            idVenta = idVenta,
                            asignado = idVenta > 0 && idVenta != idExpendio,
                            cargadoEnVentaActual = idsEnVentaActual.Contains(idExpendio),
                            observaciones = ToStr(row["observaciones"]),
                            idSucursal = ToInt(row["idSucursal"]),
                            sucursal = ToStr(row["sucursalNombre"])
                        };
                    })
                    .ToList();

                return Json(new
                {
                    ok = true,
                    items = filas,
                    vacio = filas.Count == 0,
                    debug = new
                    {
                        idSucursal = idSucursalConsulta,
                        totalSql = dt.Rows.Count,
                        totalFiltrado = filas.Count,
                        estado = estadoNormalizado,
                        texto = textoNormalizado
                    }
                });
            }
            catch (Exception ex)
            {
                return Json(new
                {
                    ok = false,
                    msg = "Error al consultar expendios: " + ex.Message
                });
            }
        }

        // CAMBIO DELIBERADO 2026-09-04 (pedido explicito del usuario, ver docs/DECISIONS.md): el
        // original bloqueaba cargar un expendio de otra sucursal ("El expendio pertenece a otra
        // sucursal"). Se saca ese bloqueo -- la venta queda en la sucursal del cajero actual
        // (VentasController.FinalizarVenta ya usa Sucursal = _oSucursalN.findById(user.IdSucursal),
        // no la del expendio), pero ahora puede incluir lineas de expendios de cualquier sucursal.
        [HttpGet]
        public IActionResult ObtenerExpendioPOS(int idExpendio)
        {
            var user = _usuarioActual;
            if (user == null || user.IdSucursal == 0)
                return Json(new { ok = false, msg = "Sesión inválida o sucursal no seleccionada." });

            if (idExpendio <= 0)
                return Json(new { ok = false, msg = "Expendio inválido." });

            var expendio = _oVentaN.getExpedioById(idExpendio);
            if (expendio == null || expendio.IdExpendio <= 0)
                return Json(new { ok = false, msg = "El expendio no existe." });

            return Json(new
            {
                ok = true,
                expendio = new
                {
                    idExpendio = expendio.IdExpendio,
                    fechaExpendio = expendio.FechaVenta.ToString("yyyy-MM-ddTHH:mm:ss"),
                    identificacionExpendio = expendio.IdentificacionExpendio ?? "",
                    sector = expendio.Sector ?? "",
                    nroRemito = expendio.NroRemito ?? "",
                    vendedor = expendio.Vendedor != null ? expendio.Vendedor.Nombre : "",
                    idVenta = expendio.IdVenta,
                    asignado = expendio.IdVenta > 0 && expendio.IdVenta != expendio.IdExpendio,
                    observaciones = expendio.Observaciones ?? "",
                    idSucursal = expendio.Sucursal != null ? expendio.Sucursal.idSucursal : 0,
                    sucursal = expendio.Sucursal != null ? expendio.Sucursal.SucursalNombre : ""
                },
                // precioListaActual/cambioPrecio (2026-09-06, pedido explicito del usuario, ver
                // docs/DECISIONS.md): l.Corte viene de un JOIN en vivo contra la tabla corte (ver
                // VentaPg.GetLineasExpendio), asi que l.Corte.PrecioKg es el precio de lista DE
                // HOY, distinto de l.PrecioKg (el precio guardado en la linea al momento de crear
                // el expendio, en Puntos de Expendio -- ver docs/DECISIONS.md "no toma forma de
                // pago"). Tolerancia de 1 centavo para no marcar diferencias de redondeo float
                // como "cambio de precio" real.
                lineas = (expendio.LineasVenta ?? new List<Entidades.LineaVenta>()).Select(l =>
                {
                    float precioListaActual = l.Corte != null ? l.Corte.PrecioKg : l.PrecioKg;
                    bool cambioPrecio = l.Corte != null && Math.Abs(l.PrecioKg - precioListaActual) > 0.005f;

                    return new
                    {
                        idExpendio = expendio.IdExpendio,
                        codigo = l.Corte != null ? l.Corte.codigo : 0,
                        producto = l.Corte != null ? l.Corte.corte : "",
                        cantKg = l.CantKg,
                        precioKg = l.PrecioKg,
                        precioListaActual = precioListaActual,
                        cambioPrecio = cambioPrecio,
                        bonificacion = l.Bonificacion,
                        balanza = l.PesoBalanza,
                        // La tara del expendio pasa a la venta (pos-cart.js la manda de vuelta al finalizar).
                        taraKg = l.TaraKg
                    };
                }).ToList()
            });
        }

        private List<int> ParseIdsExpendio(string idsActuales)
        {
            return (idsActuales ?? "")
                .Split(new[] { ',', ';', '|' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x =>
                {
                    int id;
                    return int.TryParse(x.Trim(), out id) ? id : 0;
                })
                .Where(x => x > 0)
                .Distinct()
                .ToList();
        }

        private int ToInt(object value)
        {
            if (value == null || value == DBNull.Value) return 0;
            int result;
            return int.TryParse(value.ToString(), out result) ? result : 0;
        }

        // Numeros de la base sin pasar por texto (ver NumeroDesdeBase: con es-AR se corrian las comas).
        private decimal ToDecimal(object value) => WebCore.Helpers.NumeroDesdeBase.ADecimal(value);

        private DateTime ToDate(object value)
        {
            if (value == null || value == DBNull.Value) return DateTime.MinValue;
            DateTime result;
            return DateTime.TryParse(value.ToString(), out result) ? result : DateTime.MinValue;
        }

        private string ToStr(object value)
        {
            return value == null || value == DBNull.Value ? "" : value.ToString();
        }

        // Tara que informa el POS para una linea: entre 0 y 1000 kg (tope de Negocio.TaraBalanza), 3 decimales; fuera de eso null.
        // Delegan en Helpers.PosVentaLineas (extraido 2026-12-15 para crear la venta del Point sin la PC; mismo codigo).
        internal static decimal? TaraKgValida(decimal? taraKg) => WebCore.Helpers.PosVentaLineas.TaraKgValida(taraKg);

        private List<Entidades.LineaVenta> ConstruirLineasVentaDesdeRequest(FinalizarVentaRequest request)
        {
            return WebCore.Helpers.PosVentaLineas.Construir(request.LineasVenta,
                codigo => _oCorteN.findCorteByCodigoEmpresa(codigo, _usuarioActual.IdEmpresa, false));
        }

        private void CompletarAnulacionesVenta(List<Entidades.LineaVenta> lineasVenta)
        {
            WebCore.Helpers.PosVentaLineas.CompletarAnulaciones(lineasVenta);
        }
    }
}
