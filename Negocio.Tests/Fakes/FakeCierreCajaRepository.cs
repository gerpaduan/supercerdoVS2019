using System;
using System.Collections.Generic;
using System.Data;
using Entidades;

namespace NegocioTests.Fakes
{
    // Fake minimo de ICierreCajaRepository -- solo addOrEditEgresoCaja tiene cuerpo real (lo
    // unico que egresoCajaPagoTarjeta llama para formas de pago distintas de Efectivo). El
    // resto tira NotImplementedException.
    public sealed class FakeCierreCajaRepository : Contratos.ICierreCajaRepository
    {
        public bool AddOrEditEgresoCajaFueLlamado { get; private set; }
        public EgresoCaja UltimoEgresoCajaRecibido { get; private set; }
        // TODAS las llamadas a addOrEditEgresoCaja, en orden (UltimoEgresoCajaRecibido solo guarda la ultima): una edicion
        // de pago escribe la reversa y el egreso nuevo en la misma operacion.
        public List<EgresoCaja> EgresosRecibidos { get; } = new List<EgresoCaja>();

        // Unidad de trabajo recibida en cada lectura o escritura de egresos, en orden: los tests verifican que sea la del pago.
        public List<Contratos.IUnitOfWork> UnidadesDeTrabajoRecibidas { get; } = new List<Contratos.IUnitOfWork>();
        // Si se configura, addOrEditEgresoCaja falla con esta excepcion.
        public Exception ExcepcionAlGuardarEgreso { get; set; }

        public EgresoCaja addOrEditEgresoCaja(EgresoCaja oEgresoCaja, Contratos.IUnitOfWork unitOfWork = null)
        {
            UnidadesDeTrabajoRecibidas.Add(unitOfWork);
            if (ExcepcionAlGuardarEgreso != null) throw ExcepcionAlGuardarEgreso;
            AddOrEditEgresoCajaFueLlamado = true;
            UltimoEgresoCajaRecibido = oEgresoCaja;
            EgresosRecibidos.Add(oEgresoCaja);
            return oEgresoCaja;
        }

        // Busqueda de cajas (2026-10-20, tests de CajaAbiertaDelVendedor): devuelve CajasEncontradas (vacia si no se
        // configuro) y anota cada busqueda para verificar con que sucursal y usuario se consulto.
        public DataTable CajasEncontradas { get; set; }
        public List<(CierreCaja Parametro, CierreCaja.tipoBusqueda Tipo)> BusquedasCaja { get; } = new List<(CierreCaja, CierreCaja.tipoBusqueda)>();
        public DataTable findCierreCaja(CierreCaja oCierreParam, CierreCaja.tipoBusqueda tipoBusquedaParam, string texto, DateTime? fechaDesde)
        {
            BusquedasCaja.Add((oCierreParam, tipoBusquedaParam));
            return CajasEncontradas ?? new DataTable();
        }
        public void addOrEditCierreCaja(CierreCaja oCierreCajaE) => throw new NotImplementedException();
        public bool SoportaObservacionCierre => true;
        public void guardarCierreDelEncargado(CierreCaja cierre, AuditoriaCierreCaja correccion) => throw new NotImplementedException();
        public DataTable findCierreCajaMultiples(List<CierreCaja> listaCierreCaja) => throw new NotImplementedException();
        public bool SoportaConteoCajero => true;
        public bool GuardarConteoCajero(int idCierre, float importe, string conteoBilletes) => throw new NotImplementedException();
        public bool SoportaConteoApertura => true;
        public bool GuardarConteoApertura(int idCierre, string conteoBilletes) => throw new NotImplementedException();

        // Auditoria de cierres / reapertura (2026-10-06). El fake deja configurar el cierre "cerrado que contiene la
        // fecha" (CierreCerradoQueContiene) y anota las auditorias registradas, para testear CajaCerradaService.
        public bool SoportaAuditoriaCierre { get; set; } = true;
        public DataTable CierreCerradoQueContiene { get; set; }
        public System.Collections.Generic.List<AuditoriaCierreCaja> AuditoriasRegistradas { get; } = new System.Collections.Generic.List<AuditoriaCierreCaja>();
        public DataTable findCierreCerradoQueContiene(int idDueno, int idSucursal, DateTime fecha) => CierreCerradoQueContiene ?? new DataTable();
        // Caja que se superpone (null = ninguna) y los tramos consultados, para testear AplicarNuevaApertura.
        public DataTable CierreSuperpuesto { get; set; }
        public List<(int IdCierre, int IdDueno, int IdSucursal, DateTime Desde, DateTime Hasta)> TramosConsultados { get; } = new List<(int, int, int, DateTime, DateTime)>();
        public DataTable findCierreSuperpuesto(int idCierre, int idDueno, int idSucursal, DateTime desde, DateTime hasta)
        {
            TramosConsultados.Add((idCierre, idDueno, idSucursal, desde, hasta));
            return CierreSuperpuesto ?? new DataTable();
        }
        public void registrarAuditoriaCierre(AuditoriaCierreCaja auditoria) => AuditoriasRegistradas.Add(auditoria);
        public DataTable obtenerAuditoriaCierre(int idCierre) => throw new NotImplementedException();
        public bool SoportaAuditoriaEgresos { get; set; } = false;
        public EgresoCaja modificarEgresoCajaConHistorial(EgresoCaja anterior, EgresoCaja nuevo, int idUsuarioAutor, string usuarioAutor, Contratos.IUnitOfWork unitOfWork = null) => addOrEditEgresoCaja(nuevo);
        public DataTable obtenerModificacionesEgresosDelDueno(int idDueno, int idSucursal, DateTime desde, DateTime hasta) => new DataTable();
        // Egreso de caja de una compra (null = no tiene: devuelve uno vacio, Id 0, como la implementacion real).
        public EgresoCaja EgresoDeCompra { get; set; }
        public EgresoCaja findEgresoCajaPorCompra(int idCompra) => EgresoDeCompra ?? new EgresoCaja();
        public Contratos.PreviewReapertura obtenerPreviewReapertura(int idCierre) => throw new NotImplementedException();
        public Contratos.ResultadoReapertura reabrirCierreCaja(int idCierre, int idUsuarioEjecutor, string usuarioEjecutor, string motivo) => throw new NotImplementedException();
        // Nombres de tipos para el historial: id -> nombre (los que no estan se llaman "Tipo N").
        public Dictionary<int, string> NombresDeTipo { get; } = new Dictionary<int, string>();
        public DataTable obtenerTiposEgresoCaja(string buscarText, int idTipoEgreso)
        {
            var tabla = new DataTable();
            tabla.Columns.Add("id", typeof(int));
            tabla.Columns.Add("tipoEgresoCaja", typeof(string));
            tabla.Rows.Add(idTipoEgreso, NombresDeTipo.TryGetValue(idTipoEgreso, out var nombre) ? nombre : "Tipo " + idTipoEgreso);
            return tabla;
        }
        public int addOrEditTipoEgreso(int id, string tipoEgresoCaja, bool esGasto) => throw new NotImplementedException();
        public void eliminarTipoEgreso(int id) => throw new NotImplementedException();
        public DataTable obtenerEgresosCaja(int idSucursal, int idUsuario, int idTipoEgresoCaja, string texto, DateTime fechaDesde, DateTime fechaHasta) => throw new NotImplementedException();
        public DataTable obtenerEgresosCajaGastosBalance(int idSucursal, DateTime fechaDesde, DateTime fechaHasta) => throw new NotImplementedException();
        public DataTable obtenerGastosAgrupadosBalance(DateTime fechaDesde, DateTime fechaHasta, int? idSucursal) => throw new NotImplementedException();
        // Egresos "en la base" por id (para atencion, historial y eliminacion). El que no esta vuelve vacio, como el real.
        public Dictionary<int, EgresoCaja> Egresos { get; } = new Dictionary<int, EgresoCaja>();
        public EgresoCaja getEgresoCajaById(int idEgresoCaja, Contratos.IUnitOfWork unitOfWork = null)
        {
            UnidadesDeTrabajoRecibidas.Add(unitOfWork);
            return Egresos.TryGetValue(idEgresoCaja, out var e) ? e : new EgresoCaja();
        }
        public List<EgresoCaja> getEgresosCajaByIds(List<int> ids)
        {
            var lista = new List<EgresoCaja>();
            foreach (var id in ids)
                if (Egresos.TryGetValue(id, out var e)) lista.Add(e);
            return lista;
        }
        // Egreso "existente" que devuelve findEgresoCajaByTablaYId (null = no hay: devuelve uno vacio, Id 0,
        // igual que CierreCajaPg). Lo usan los tests de eliminar / cambiar persona de un pago.
        public EgresoCaja EgresoCajaExistente { get; set; }
        public EgresoCaja findEgresoCajaByTablaYId(string tabla, int tablaID, Contratos.IUnitOfWork unitOfWork = null)
        {
            UnidadesDeTrabajoRecibidas.Add(unitOfWork);
            return EgresoCajaExistente ?? new EgresoCaja();
        }
        public float getMontoEgresosCajaVendedor(CierreCaja oCierre) => throw new NotImplementedException();
        public DataTable getEgresosCajaVendedor(CierreCaja oCierre) => throw new NotImplementedException();
        // Atencion, historial y eliminacion (2026-12-08): en memoria.
        public Contratos.IUnitOfWork IniciarUnitOfWork() => null;
        public List<int> TiposConAtencion { get; } = new List<int>();
        public Dictionary<int, AtencionEgresoCaja> Atenciones { get; } = new Dictionary<int, AtencionEgresoCaja>();
        public List<HistorialEgresoCaja> Historial { get; } = new List<HistorialEgresoCaja>();
        public List<AuditoriaEliminacion> Eliminaciones { get; } = new List<AuditoriaEliminacion>();
        public List<int> obtenerTiposEgresoConAtencion() => TiposConAtencion;
        public void guardarAtencionTipoEgreso(int idTipoEgresoCaja, bool requiere, int idUsuario)
        {
            TiposConAtencion.Remove(idTipoEgresoCaja);
            if (requiere) TiposConAtencion.Add(idTipoEgresoCaja);
        }
        public List<AtencionEgresoCaja> obtenerAtencionEgresos(List<int> idsEgreso)
        {
            var lista = new List<AtencionEgresoCaja>();
            foreach (var id in idsEgreso)
                if (Atenciones.TryGetValue(id, out var a)) lista.Add(a);
            return lista;
        }
        public ResumenEgresosSinAtender obtenerResumenSinAtender(int idSucursal, DateTime? desde) => new ResumenEgresosSinAtender();
        public bool insertarAtencionEgreso(int idEgreso, DateTime fechaAtencion, int idUsuario, Contratos.IUnitOfWork unitOfWork)
        {
            if (!Atenciones.TryGetValue(idEgreso, out var a) || a.Atendido) return false;
            a.FechaAtencion = fechaAtencion;
            a.IdUsuario = idUsuario;
            return true;
        }
        public bool agregarObservacionEgreso(int idEgreso, string observacion, Contratos.IUnitOfWork unitOfWork)
        {
            if (!Egresos.TryGetValue(idEgreso, out var e)) return false;
            e.Detalle = string.IsNullOrWhiteSpace(e.Detalle) ? observacion : e.Detalle + "\n" + observacion;
            return true;
        }
        public bool cambiarFechaAtencionEgreso(int idEgreso, DateTime fechaAtencion, Contratos.IUnitOfWork unitOfWork)
        {
            if (!Atenciones.TryGetValue(idEgreso, out var a) || !a.Atendido) return false;
            a.FechaAtencion = fechaAtencion;
            return true;
        }
        public bool quitarAtencionEgreso(int idEgreso, Contratos.IUnitOfWork unitOfWork)
        {
            if (!Atenciones.TryGetValue(idEgreso, out var a) || !a.Atendido) return false;
            a.FechaAtencion = null;
            return true;
        }
        public void registrarHistorialEgreso(HistorialEgresoCaja linea, Contratos.IUnitOfWork unitOfWork) => Historial.Add(linea);
        public List<HistorialEgresoCaja> obtenerHistorialEgreso(int idEgreso) => Historial.FindAll(h => h.IdEgresoCaja == idEgreso);
        public List<HistorialEgresoCaja> obtenerHistorialEgresos(DateTime desde, DateTime hasta) => Historial;
        public int eliminarEgresoCaja(int idEgreso, AuditoriaEliminacion auditoria, Contratos.IUnitOfWork unitOfWork)
        {
            if (!Egresos.Remove(idEgreso)) return 0;
            Eliminaciones.Add(auditoria);
            return Eliminaciones.Count;
        }

        public Contratos.CambioSucursalCajaPreview obtenerPreviewCambioSucursalCaja(CierreCaja cierreCaja, int idSucursalNueva) => throw new NotImplementedException();
        public Contratos.CambioSucursalCajaResultado cambiarSucursalCaja(CierreCaja cierreCaja, int idSucursalNueva, int idUsuarioEjecutor, string usuarioEjecutor) => throw new NotImplementedException();
    }
}
