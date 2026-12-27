using System;
using System.Collections.Generic;
using System.Data;

namespace Contratos
{
    // Espeja Datos.CierreCaja completo: CierreCaja/EgresosCaja/TiposEgresoCaja (Etapa 8) mas
    // cambiarSucursalCaja/obtenerPreviewCambioSucursalCaja (Etapa 10, operacion cross-cutting
    // que toca Ventas/Compras/CortePorCompra/MediaRes/Pagos/MovCtaCte/Expendios/
    // TemporalLineaVenta ademas de CierreCaja). Ver docs/DECISIONS.md.
    public interface ICierreCajaRepository
    {
        DataTable findCierreCaja(Entidades.CierreCaja oCierreParam, Entidades.CierreCaja.tipoBusqueda tipoBusquedaParam, string texto, DateTime? fechaDesde);
        void addOrEditCierreCaja(Entidades.CierreCaja oCierreCajaE);
        // Guarda un cierre desde el modal del encargado (2026-12-26): los datos de addOrEditCierreCaja, la observacion y, si
        // viene, el registro de lo corregido, todo junto o nada. Solo cajas existentes (Id > 0). SQL Server no tiene
        // observacion ni registro (SoportaObservacionCierre y SoportaAuditoriaCierre en false): guarda solo el cierre.
        bool SoportaObservacionCierre { get; }
        void guardarCierreDelEncargado(Entidades.CierreCaja cierre, Entidades.AuditoriaCierreCaja correccion);
        DataTable findCierreCajaMultiples(List<Entidades.CierreCaja> listaCierreCaja);

        // Conteo de cierre del cajero (pre-cierre, 2026-10-06). Solo Postgres lo soporta; SQL Server devuelve
        // false y la UI oculta la funcion. GuardarConteoCajero devuelve false si la caja ya no esta abierta.
        bool SoportaConteoCajero { get; }
        bool GuardarConteoCajero(int idCierre, float importe, string conteoBilletes);

        // Detalle del contador de billetes de la APERTURA (2026-10-17). Solo Postgres; en SQL Server SoportaConteoApertura es
        // false y la apertura sigue sin guardar el detalle. GuardarConteoApertura devuelve false si la caja ya no esta abierta.
        bool SoportaConteoApertura { get; }
        bool GuardarConteoApertura(int idCierre, string conteoBilletes);

        // Auditoria de cierres y reapertura de la ultima caja (2026-10-06, ver docs/DECISIONS.md). Solo Postgres:
        // SoportaAuditoriaCierre es false en SQL Server y entonces ni se avisa ni se registra nada.
        bool SoportaAuditoriaCierre { get; }
        // Cierre YA CERRADO (usuariocierre <> '0') del dueno/sucursal cuyo rango contiene la fecha, o tabla vacia.
        // La relacion registro->caja es por rango (no hay FK): dueno + sucursal + fecha entre apertura y cierre.
        DataTable findCierreCerradoQueContiene(int idDueno, int idSucursal, DateTime fecha);
        void registrarAuditoriaCierre(Entidades.AuditoriaCierreCaja auditoria);
        // Otra caja (abierta o cerrada) del mismo dueno/sucursal que ocupa algo del tramo (desde, hasta), o tabla vacia; la mas
        // nueva primero. La usa el cambio de apertura de un cierre ya hecho (2026-12-26). Los dos motores.
        DataTable findCierreSuperpuesto(int idCierre, int idDueno, int idSucursal, DateTime desde, DateTime hasta);
        // Egreso de caja (tipo compra) de una compra por egresoscaja.idcompra, o egreso vacio (Id 0) si no tiene: solo las
        // compras hechas desde el POS generan egreso y por lo tanto mueven una caja.
        Entidades.EgresoCaja findEgresoCajaPorCompra(int idCompra);
        // Registros de auditoria de un cierre (mas reciente primero), con el nombre del usuario.
        DataTable obtenerAuditoriaCierre(int idCierre);
        PreviewReapertura obtenerPreviewReapertura(int idCierre);
        ResultadoReapertura reabrirCierreCaja(int idCierre, int idUsuarioEjecutor, string usuarioEjecutor, string motivo);

        DataTable obtenerTiposEgresoCaja(string buscarText, int idTipoEgreso);
        // Devuelve el id del tipo (el nuevo si era un alta).
        int addOrEditTipoEgreso(int id, string tipoEgresoCaja, bool esGasto);
        void eliminarTipoEgreso(int id);

        DataTable obtenerEgresosCaja(int idSucursal, int idUsuario, int idTipoEgresoCaja, string texto, DateTime fechaDesde, DateTime fechaHasta);
        DataTable obtenerEgresosCajaGastosBalance(int idSucursal, DateTime fechaDesde, DateTime fechaHasta);
        DataTable obtenerGastosAgrupadosBalance(DateTime fechaDesde, DateTime fechaHasta, int? idSucursal);
        // Historial de modificaciones de egresos (2026-11-10, ver docs/DECISIONS.md "Advertencia de egresos modificados por
        // el cajero al cerrar caja"). Solo Postgres: en SQL Server SoportaAuditoriaEgresos es false,
        // modificarEgresoCajaConHistorial solo guarda el egreso (como siempre) y no hay modificaciones que consultar.
        bool SoportaAuditoriaEgresos { get; }
        // Guarda la modificacion de un egreso EXISTENTE (nuevo.Id > 0) y el registro antes/despues en una sola transaccion
        // (la propia, o la de unitOfWork si viene).
        Entidades.EgresoCaja modificarEgresoCajaConHistorial(Entidades.EgresoCaja anterior, Entidades.EgresoCaja nuevo, int idUsuarioAutor, string usuarioAutor, Contratos.IUnitOfWork unitOfWork = null);
        // Modificaciones que hizo el propio dueno (idusuario = creadoporegreso = idDueno) de egresos de esa sucursal cuya fecha
        // antes O despues del cambio cae en [desde, hasta]; la mas vieja primero. Columnas: ver CierreCajaPg.
        DataTable obtenerModificacionesEgresosDelDueno(int idDueno, int idSucursal, DateTime desde, DateTime hasta);
        // unitOfWork opcional: ver Contratos/IUnitOfWork.cs.
        Entidades.EgresoCaja addOrEditEgresoCaja(Entidades.EgresoCaja oEgresoCaja, Contratos.IUnitOfWork unitOfWork = null);
        // unitOfWork en las dos lecturas: dentro de una operacion ya abierta tienen que ver lo que esa operacion escribio y
        // todavia no confirmo (egreso de caja de un pago, 2026-12-21). SQL Server lo ignora: lo resuelve el TransactionScope.
        Entidades.EgresoCaja getEgresoCajaById(int idEgresoCaja, Contratos.IUnitOfWork unitOfWork = null);
        List<Entidades.EgresoCaja> getEgresosCajaByIds(List<int> ids);
        Entidades.EgresoCaja findEgresoCajaByTablaYId(string tabla, int tablaID, Contratos.IUnitOfWork unitOfWork = null);
        float getMontoEgresosCajaVendedor(Entidades.CierreCaja oCierre);
        DataTable getEgresosCajaVendedor(Entidades.CierreCaja oCierre);

        // ===== Atencion, historial y eliminacion de egresos (2026-12-08, ver docs/DECISIONS.md) -- los dos motores. =====
        // Mismo criterio que ICompraRepository: Postgres devuelve una unidad de trabajo; SQL Server null (TransactionScope).
        IUnitOfWork IniciarUnitOfWork();
        // Ids de los tipos que hoy requieren atencion.
        List<int> obtenerTiposEgresoConAtencion();
        // requiere = true agrega la marca (si no estaba; conserva la fecha original); false la quita.
        void guardarAtencionTipoEgreso(int idTipoEgresoCaja, bool requiere, int idUsuario);
        // Una entrada por cada egreso que requiere atencion o ya fue atendido (los demas no vienen).
        List<Entidades.AtencionEgresoCaja> obtenerAtencionEgresos(List<int> idsEgreso);
        // Pendientes de todas las fechas (desde = null) o a partir de "desde"; idSucursal 0 = todas.
        Entidades.ResumenEgresosSinAtender obtenerResumenSinAtender(int idSucursal, DateTime? desde);
        // false si ya estaba atendido. El monto atendido lo toma del propio egreso.
        bool insertarAtencionEgreso(int idEgreso, DateTime fechaAtencion, int idUsuario, IUnitOfWork unitOfWork);
        // Reemplaza el Detalle del egreso solo si sigue siendo "anterior" (no pisa un cambio simultaneo). false si cambio o no existe.
        bool cambiarObservacionEgreso(int idEgreso, string anterior, string nueva, IUnitOfWork unitOfWork);
        // false si no estaba atendido.
        bool cambiarFechaAtencionEgreso(int idEgreso, DateTime fechaAtencion, IUnitOfWork unitOfWork);
        bool quitarAtencionEgreso(int idEgreso, IUnitOfWork unitOfWork);
        void registrarHistorialEgreso(Entidades.HistorialEgresoCaja linea, IUnitOfWork unitOfWork);
        // Mas vieja primero.
        List<Entidades.HistorialEgresoCaja> obtenerHistorialEgreso(int idEgreso);
        List<Entidades.HistorialEgresoCaja> obtenerHistorialEgresos(DateTime desde, DateTime hasta);
        // Borra un egreso PURO (sin compra ni vinculo, tipo no reservado de cta cte / pago electronico / pago-cobro), su marca de
        // atencion y guarda la foto en auditoriaeliminaciones. Devuelve el id de la auditoria, o 0 si no borro nada.
        int eliminarEgresoCaja(int idEgreso, Entidades.AuditoriaEliminacion auditoria, IUnitOfWork unitOfWork);

        CambioSucursalCajaPreview obtenerPreviewCambioSucursalCaja(Entidades.CierreCaja cierreCaja, int idSucursalNueva);
        CambioSucursalCajaResultado cambiarSucursalCaja(Entidades.CierreCaja cierreCaja, int idSucursalNueva, int idUsuarioEjecutor, string usuarioEjecutor);
    }
}
