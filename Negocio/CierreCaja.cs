using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Data;
using Utilidades;

namespace Negocio
{
    public partial class CierreCaja
    {
        Negocio.Venta oVentaN;

        // oCierreD: TODO Datos.CierreCaja migrado a la interfaz -- puede ser SQL Server o
        // Postgres. Desde la Etapa 10 (cambiarSucursalCaja/obtenerPreviewCambioSucursalCaja)
        // ya no queda ningun metodo fuera de ICierreCajaRepository, asi que esta clase volvio
        // a tener un solo campo de datos (antes de la Etapa 10 existia ademas
        // oCierreDSqlServer, exclusivo para esos 2 metodos). Ver docs/DECISIONS.md.
        private readonly Contratos.ICierreCajaRepository oCierreD;
        private readonly IEmpresaContext _empresa;private readonly IParametrosContext _param;

        // Repo de Sucursal usado SOLO para hidratar CierreCaja.Sucursal en convertDatatableToList.
        // Optativo, default null -- si no se inyecta, cae a Datos.Sucursal (SQL Server), mismo
        // patron que Negocio.Usuario.ObtenerSucursalRepo(). Gap real encontrado probando POS
        // contra Postgres (2026-08-21): sin esto, la sucursal del cierre de caja siempre se
        // resolvia contra SQL Server aunque oCierreD fuera Postgres. Ver docs/DECISIONS.md.
        private readonly Contratos.ISucursalRepository _sucursalRepo;

        // Constructor existente: SIN CAMBIOS de comportamiento.
        public CierreCaja(IEmpresaContext empresa, IParametrosContext param = null)
        {
            _empresa = empresa;_param = param;
            oCierreD = new Datos.CierreCaja(empresa, param);
            oVentaN = new Negocio.Venta(empresa, param);
        }

        // Constructor nuevo, aditivo: inyecta cualquier implementacion de ICierreCajaRepository
        // (ej. DatosPostgres.CierreCajaPg). ventaN y sucursalRepositorio son opcionales (default
        // null -> SQL Server, mismo comportamiento de siempre) -- mismo gap que el ya cerrado en
        // NegocioFactory.CrearCompra/CrearVenta (colaborador interno sin cablear al motor
        // inyectado). obtenerTotalVentas es el unico metodo de Negocio.Venta que este oVentaN
        // usa, asi que NegocioFactory arma un Venta minimo (solo su propio repo, sin
        // ctaCteN/cierreCajaN/personaN) en vez de llamar CrearVenta -- evita el ciclo
        // CrearVenta->CrearCierreCaja->CrearVenta ya documentado en Negocio/Venta.cs.
        public CierreCaja(Contratos.ICierreCajaRepository repositorio, IEmpresaContext empresa, IParametrosContext param = null, Negocio.Venta ventaN = null, Contratos.ISucursalRepository sucursalRepositorio = null, Negocio.Usuario usuarioN = null)
        {
            _empresa = empresa; _param = param;
            oCierreD = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
            oVentaN = ventaN ?? new Negocio.Venta(empresa, param);
            _sucursalRepo = sucursalRepositorio;
            _usuarioN = usuarioN;
        }

        // Usuario para enriquecer CreadoPor/ActualizadoPor en getEgresoCajaById. Optativo: sin inyectar cae a
        // SQL Server (Datos.Usuario), y con Postgres eso rompia "Modificar egreso" (timeout contra SQL Server).
        private readonly Negocio.Usuario _usuarioN;

        private Contratos.ISucursalRepository ObtenerSucursalRepo()
        {
            return _sucursalRepo ?? new Datos.Sucursal(_empresa);
        }

        public Entidades.CierreCaja findByIdOrLast(Entidades.CierreCaja oCierre, Entidades.CierreCaja.tipoBusqueda tipoBusqueda, string texto)
        {
            DataTable dtCierreCaja = findCierreCaja(oCierre, tipoBusqueda, texto, null);
            List<Entidades.CierreCaja> listCierreCaja = convertDatatableToList(dtCierreCaja);
            Entidades.CierreCaja cierreCaja = listCierreCaja.Count > 0 ? listCierreCaja[0] : null;
            return cierreCaja;
        }

        // Caja abierta del vendedor de un POS (2026-10-20, ver docs/DECISIONS.md "Caja del vendedor con la cuenta de
        // produccion"). Se busca a nombre del VENDEDOR y en la sucursal de la SESION (idSucursalSesion): la misma con la
        // que se abre la caja (CajasController.AbrirCaja) y se registra la venta (VentasController.FinalizarVenta). Con la
        // cuenta compartida de produccion el vendedor es el operador autorizado, cuya sucursal propia puede ser otra o no
        // existir: buscar con esa la caja no aparecia nunca, o tiraba NullReferenceException. Para un usuario normal el
        // vendedor es el mismo usuario de la sesion, asi que el resultado no cambia.
        // Devuelve null si no hay vendedor, si la sesion no tiene sucursal o si su ultima caja en esa sucursal ya cerro.
        public Entidades.CierreCaja CajaAbiertaDelVendedor(int idSucursalSesion, Entidades.Usuario vendedor)
        {
            if (vendedor == null || vendedor.Id <= 0 || idSucursalSesion <= 0)
                return null;

            // FindLast solo usa el id de la sucursal y el del usuario: no hace falta cargar la sucursal completa.
            var busqueda = new Entidades.CierreCaja
            {
                Sucursal = new Entidades.Sucursal { IdSucursal = idSucursalSesion },
                UsuarioInicio = vendedor
            };

            Entidades.CierreCaja cierre = findByIdOrLast(busqueda, Entidades.CierreCaja.tipoBusqueda.FindLast, "");
            bool abierta = cierre != null && (cierre.UsuarioCierre == null || cierre.UsuarioCierre.Id == 0);
            return abierta ? cierre : null;
        }

        private List<Entidades.CierreCaja> convertDatatableToList(DataTable dtCierreCaja)
        {
            List<Entidades.CierreCaja> listCierreCaja = new List<Entidades.CierreCaja>();
            Entidades.CierreCaja oCierreE = null;
            if (dtCierreCaja.Rows.Count > 0)
            {
                Entidades.Sucursal oSucursalE = ObtenerSucursalRepo().findById(Convert.ToInt32(dtCierreCaja.Rows[0]["idSucursal"]));

                foreach (DataRow drCierreCaja in dtCierreCaja.Rows)
                {
                    oCierreE = new Entidades.CierreCaja();
                    oCierreE.Id = Convert.ToInt32(drCierreCaja["id"]);
                    oCierreE.Sucursal = oSucursalE;
                    oCierreE.UsuarioInicio = new Entidades.Usuario
                    {
                        Id = Convert.ToInt32(drCierreCaja["usuarioInicio"]),
                        Nombre = ObtenerValorString(drCierreCaja, "vendedor", ObtenerValorString(drCierreCaja, "Iniciada_Por")),
                        User = ObtenerValorString(drCierreCaja, "vendedorUsuario")
                    };
                    oCierreE.UsuarioCierre = new Entidades.Usuario
                    {
                        Id = ObtenerValorInt(drCierreCaja, "usuarioCierre"),
                        Nombre = ObtenerValorString(drCierreCaja, "Cerrada_Por")
                    };
                    oCierreE.FechaHoraInicio = Convert.ToDateTime(drCierreCaja["fechaHoraInicio"]);
                    oCierreE.FechaHoraCierre = string.IsNullOrEmpty(drCierreCaja["fechaHoraCierre"].ToString()) ? (DateTime?)null : Convert.ToDateTime(drCierreCaja["fechaHoraCierre"].ToString());
                    oCierreE.CajaInicio = string.IsNullOrEmpty(drCierreCaja["cajaInicio"].ToString()) ? (float?)null : float.Parse(drCierreCaja["cajaInicio"].ToString());
                    oCierreE.Ventas = string.IsNullOrEmpty(drCierreCaja["ventas"].ToString()) ? (float?)null : float.Parse(drCierreCaja["ventas"].ToString());
                    oCierreE.EgresosCaja = string.IsNullOrEmpty(drCierreCaja["gastos"].ToString()) ? (float?)null : float.Parse(drCierreCaja["gastos"].ToString());
                    oCierreE.CajaCierre = string.IsNullOrEmpty(drCierreCaja["cajaCierre"].ToString()) ? (float?)null : float.Parse(drCierreCaja["cajaCierre"].ToString());
                    oCierreE.Diferencia = string.IsNullOrEmpty(drCierreCaja["diferencia"].ToString()) ? (float?)null : float.Parse(drCierreCaja["diferencia"].ToString());
                    oCierreE.CajaInicioSiguiente = string.IsNullOrEmpty(drCierreCaja["cajaInicioSiguiente"].ToString()) ? (float?)null : float.Parse(drCierreCaja["cajaInicioSiguiente"].ToString());
                    oCierreE.ImporteRetirado = string.IsNullOrEmpty(drCierreCaja["importeRetirado"].ToString()) ? (float?)null : float.Parse(drCierreCaja["importeRetirado"].ToString());

                    // Conteo de cierre del cajero: solo existe en Postgres (con SQL Server la columna no viene -> queda en null).
                    string conteoCajero = ObtenerValorString(drCierreCaja, "cajaCierreCajero");
                    oCierreE.CajaCierreCajero = string.IsNullOrEmpty(conteoCajero) ? (float?)null : float.Parse(conteoCajero);
                    string conteoDetalle = ObtenerValorString(drCierreCaja, "conteoBilletesCajero");
                    oCierreE.ConteoBilletesCajero = string.IsNullOrEmpty(conteoDetalle) ? null : conteoDetalle;
                    string conteoFecha = ObtenerValorString(drCierreCaja, "fechaConteoCajero");
                    oCierreE.FechaConteoCajero = string.IsNullOrEmpty(conteoFecha) ? (DateTime?)null : Convert.ToDateTime(conteoFecha);

                    // Detalle del contador de billetes de la apertura: solo Postgres; sin la columna (SQL Server o migracion
                    // 20261017 sin correr) queda en null.
                    string conteoApertura = ObtenerValorString(drCierreCaja, "conteoBilletesApertura");
                    oCierreE.ConteoBilletesApertura = string.IsNullOrEmpty(conteoApertura) ? null : conteoApertura;

                    // Observacion del encargado: solo Postgres.
                    string observacion = ObtenerValorString(drCierreCaja, "observacionCierre");
                    oCierreE.Observacion = string.IsNullOrEmpty(observacion) ? null : observacion;

                    listCierreCaja.Add(oCierreE);
                }
            }
            return listCierreCaja;
        }

        private static int ObtenerValorInt(DataRow row, string columna, int valorDefault = 0)
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return valorDefault;

            return Convert.ToInt32(row[columna]);
        }

        private static string ObtenerValorString(DataRow row, string columna, string valorDefault = "")
        {
            if (row == null || row.Table == null || !row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value)
                return valorDefault;

            return Convert.ToString(row[columna]);
        }

        public DataTable findCierreCaja(Entidades.CierreCaja oCierre, Entidades.CierreCaja.tipoBusqueda tipoBusqueda, string texto, DateTime? fechaDesde)
        {
            return oCierreD.findCierreCaja(oCierre, tipoBusqueda, texto, fechaDesde);
        }

        public void addOrEditCierreCaja(Entidades.CierreCaja oCierreE)
        {
            oCierreD.addOrEditCierreCaja(oCierreE);
        }
        // Conteo de cierre del cajero (pre-cierre, 2026-10-06): false en SQL Server (la UI oculta la funcion).
        public bool SoportaConteoCajero => oCierreD.SoportaConteoCajero;

        // Guarda lo que conto el cajero. Devuelve false si la caja ya no esta abierta. No toca el cierre oficial.
        public bool GuardarConteoCajero(int idCierre, float importe, string conteoBilletes)
        {
            return oCierreD.GuardarConteoCajero(idCierre, importe, conteoBilletes);
        }

        // Detalle del contador de billetes de la apertura (2026-10-17): false en SQL Server (el ticket sale sin ese detalle).
        public bool SoportaConteoApertura => oCierreD.SoportaConteoApertura;

        // Guarda el detalle del contador de la apertura. Devuelve false si la caja ya no esta abierta. No toca cajaInicio.
        public bool GuardarConteoApertura(int idCierre, string conteoBilletes)
        {
            return oCierreD.GuardarConteoApertura(idCierre, conteoBilletes);
        }

        // ===== Auditoria de cierres y reapertura (2026-10-06, ver docs/DECISIONS.md) -- solo Postgres =====

        // false en SQL Server: los llamadores ni consultan ni registran (comportamiento de siempre).
        public bool SoportaAuditoriaCierre => oCierreD.SoportaAuditoriaCierre;

        // Caja YA CERRADA del dueno/sucursal que contiene la fecha, o null. Es la relacion por rango (no hay FK):
        // dueno + sucursal + fecha entre apertura y cierre. Con SQL Server siempre null.
        public Entidades.CierreCaja BuscarCajaCerradaQueContiene(int idDueno, int idSucursal, DateTime fecha)
        {
            if (!oCierreD.SoportaAuditoriaCierre || idDueno <= 0 || idSucursal <= 0) return null;

            DataTable dt = oCierreD.findCierreCerradoQueContiene(idDueno, idSucursal, fecha);
            List<Entidades.CierreCaja> lista = convertDatatableToList(dt);
            return lista.Count > 0 ? lista[0] : null;
        }

        public void registrarAuditoriaCierre(Entidades.AuditoriaCierreCaja auditoria)
        {
            oCierreD.registrarAuditoriaCierre(auditoria);
        }

        public DataTable obtenerAuditoriaCierre(int idCierre)
        {
            return oCierreD.obtenerAuditoriaCierre(idCierre);
        }

        // Egreso de caja de una compra (solo las de POS lo tienen) o EgresoCaja con Id 0. Con SQL Server siempre vacio.
        public Entidades.EgresoCaja findEgresoCajaPorCompra(int idCompra)
        {
            if (!oCierreD.SoportaAuditoriaCierre) return new Entidades.EgresoCaja();
            return oCierreD.findEgresoCajaPorCompra(idCompra);
        }

        // Cambia en memoria la apertura de una caja YA CERRADA (Modificar cierre, 2026-12-26). Devuelve null si quedo aplicada o el
        // motivo por el que no se puede (la caja no se toca). No guarda ni recalcula: ventas y egresos salen del rango
        // [apertura, cierre], asi que el llamador los tiene que volver a pedir.
        // La pantalla trabaja en minutos: si el minuto es el mismo no hay cambio y se conservan los segundos originales.
        public string AplicarNuevaApertura(Entidades.CierreCaja caja, DateTime nuevaApertura)
        {
            if (caja == null) throw new ArgumentNullException(nameof(caja));
            if (!caja.FechaHoraInicio.HasValue || !caja.FechaHoraCierre.HasValue)
                return "La caja seleccionada todavía no tiene cierre para modificar.";

            DateTime actual = caja.FechaHoraInicio.Value;
            DateTime actualAlMinuto = new DateTime(actual.Year, actual.Month, actual.Day, actual.Hour, actual.Minute, 0);
            if (nuevaApertura == actual || nuevaApertura == actualAlMinuto) return null;

            if (nuevaApertura >= caja.FechaHoraCierre.Value)
                return "La apertura tiene que ser anterior al cierre (" + caja.FechaHoraCierre.Value.ToString("dd/MM/yyyy HH:mm") + ").";

            // Solo se controla el tramo que se agrega: con dos cajas del mismo cajero superpuestas, una venta contaria en las dos.
            // Atrasar la apertura no agrega nada.
            if (nuevaApertura < actual)
            {
                DataTable otra = oCierreD.findCierreSuperpuesto(caja.Id, caja.UsuarioInicio.Id, caja.Sucursal.idSucursal, nuevaApertura, actual);
                if (otra.Rows.Count > 0)
                {
                    string cierreOtra = ObtenerValorString(otra.Rows[0], "fechaHoraCierre");
                    return "Con esa apertura la caja se superpone con la caja #" + otra.Rows[0]["id"] + " del mismo cajero, " +
                        (string.IsNullOrEmpty(cierreOtra)
                            ? "que sigue abierta."
                            : "que cerró el " + Convert.ToDateTime(cierreOtra).ToString("dd/MM/yyyy HH:mm:ss") + ". Poné una hora posterior.");
                }
            }

            caja.FechaHoraInicio = nuevaApertura;
            return null;
        }

        // Observacion del cierre (2026-12-26): false en SQL Server (la pantalla no muestra el interruptor).
        public bool SoportaObservacionCierre => oCierreD.SoportaObservacionCierre;

        // Registro de lo que se corrigio al modificar un cierre, o null si la caja inicial y la apertura quedaron igual.
        // "caja" ya tiene los valores nuevos. El autor es quien autorizo la modificacion.
        public static Entidades.AuditoriaCierreCaja ArmarCorreccion(Entidades.CierreCaja caja, float? cajaInicioAnterior, DateTime? aperturaAnterior, Entidades.Usuario autor)
        {
            if (caja == null) throw new ArgumentNullException(nameof(caja));
            if (autor == null) throw new ArgumentNullException(nameof(autor));

            var cultura = System.Globalization.CultureInfo.GetCultureInfo("es-AR");
            string Monto(float? valor) => "$ " + (valor ?? 0f).ToString("N2", cultura);
            string Fecha(DateTime? valor) => valor.HasValue ? valor.Value.ToString("dd/MM/yyyy HH:mm:ss", cultura) : "(sin fecha)";

            // Tolerancia de medio centavo: el importe viaja con 2 decimales y vuelve a float.
            bool cambioCajaInicial = Math.Abs((double)(caja.CajaInicio ?? 0f) - (cajaInicioAnterior ?? 0f)) >= 0.005;
            bool cambioApertura = caja.FechaHoraInicio != aperturaAnterior;
            if (!cambioCajaInicial && !cambioApertura) return null;

            var cambios = new List<string>();
            if (cambioCajaInicial) cambios.Add("caja inicial " + Monto(cajaInicioAnterior) + " → " + Monto(caja.CajaInicio));
            if (cambioApertura) cambios.Add("apertura " + Fecha(aperturaAnterior) + " → " + Fecha(caja.FechaHoraInicio));

            return new Entidades.AuditoriaCierreCaja
            {
                IdCierreCaja = caja.Id,
                Tipo = Entidades.AuditoriaCierreCaja.TipoCorreccion,
                IdUsuario = autor.Id,
                Usuario = autor.Nombre,
                ImporteAnterior = cambioCajaInicial ? (double?)(cajaInicioAnterior ?? 0f) : null,
                ImporteNuevo = cambioCajaInicial ? (double?)(caja.CajaInicio ?? 0f) : null,
                Detalle = string.Join("; ", cambios)
            };
        }

        // Guarda lo que confirmo el encargado en el modal (cerrar o modificar). correccion: ver ArmarCorreccion, null si no hay.
        public Entidades.CierreCaja.ResultadoOperacion GuardarCierreDelEncargado(Entidades.CierreCaja caja, Entidades.AuditoriaCierreCaja correccion)
        {
            try
            {
                oCierreD.guardarCierreDelEncargado(caja, correccion);
                return new Entidades.CierreCaja.ResultadoOperacion { Ok = true, Mensaje = "Cierre de caja registrado correctamente." };
            }
            catch (Exception ex)
            {
                return new Entidades.CierreCaja.ResultadoOperacion { Ok = false, Mensaje = ex.Message };
            }
        }

        public Contratos.PreviewReapertura obtenerPreviewReapertura(int idCierre)
        {
            return oCierreD.obtenerPreviewReapertura(idCierre);
        }

        public Contratos.ResultadoReapertura reabrirCierreCaja(int idCierre, int idUsuarioEjecutor, string usuarioEjecutor, string motivo)
        {
            return oCierreD.reabrirCierreCaja(idCierre, idUsuarioEjecutor, usuarioEjecutor, motivo);
        }

        public Entidades.CierreCaja.ResultadoOperacion addOrEditCierreCaja_Result(Entidades.CierreCaja oCierreE)
        {

            var result = new Entidades.CierreCaja.ResultadoOperacion();
            try
            {
                addOrEditCierreCaja(oCierreE);

                result.Ok = true;
                result.Mensaje = "Cierre de caja registrado correctamente.";
            }
            catch (Exception ex)
            {
                result.Ok = false;
                result.Mensaje = ex.Message; // o un mensaje personalizado
            }

            return result;
        }

        public DataTable findCierreCajaMultiples(List<Entidades.CierreCaja> listaCierreCaja)
        {
            return oCierreD.findCierreCajaMultiples(listaCierreCaja);
        }

        public float obtenerTotalVentas(int idVendedor, int idSucursal, DateTime? fechaInicioCaja, DateTime? fechaCierreCaja)
        {
            return oVentaN.obtenerTotalVentas(idVendedor, idSucursal, fechaInicioCaja, fechaCierreCaja);
        }

        #region TipoEgresoCaja
        public DataTable obtenerTiposEgresoCaja(string buscarText, int idTipoEgreso)
        {
            return oCierreD.obtenerTiposEgresoCaja(buscarText, idTipoEgreso);
        }
        public int addOrEditTipoEgreso(int id, string tipoEgresoCaja, bool esGasto)
        {
            return oCierreD.addOrEditTipoEgreso(id, tipoEgresoCaja, esGasto);
        }
        public void eliminarTipoEgreso(int id)
        {
            oCierreD.eliminarTipoEgreso(id);
        }

        public int getIdEgresoCajaPorCompra()
        {
            //DataTable tiposEgresos = obtenerTiposEgresoCaja();
            int idTipoEgreso = Entidades.EgresoCaja.idCompraEgresoCaja;
            //foreach (DataRow row in tiposEgresos.Rows)
            //{
            //    if (!string.IsNullOrEmpty(row["esCompra"].ToString()) && !row["esCompra"].ToString().Equals("0"))
            //        idTipoEgreso = Convert.ToInt32(row["id"].ToString());
            //}
            return idTipoEgreso;
        }

        public DataTable obtenerEgresosCaja(int idSucursal, int idUsuario, int idTipoEgresoCaja, string texto, DateTime fechaDesde, DateTime fechaHasta)
        {
            return oCierreD.obtenerEgresosCaja(idSucursal, idUsuario, idTipoEgresoCaja, texto, fechaDesde, fechaHasta);
        }

        public DataTable obtenerEgresosCajaGastosBalance(int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {
            return oCierreD.obtenerEgresosCajaGastosBalance(idSucursal, fechaDesde, fechaHasta);
        }

        public DataTable obtenerGastosAgrupadosBalance(DateTime fechaDesde, DateTime fechaHasta, int? idSucursal)
        {
            return oCierreD.obtenerGastosAgrupadosBalance(fechaDesde, fechaHasta, idSucursal);
        }

        // Alta o actualizacion hecha por el SISTEMA (compras, pagos, ventas). Si actualiza un egreso existente, el cambio queda
        // en el historial como automatico (2026-12-08). La modificacion a mano va por modificarEgresoCajaConHistorial.
        public Entidades.EgresoCaja addOrEditEgresoCaja(Entidades.EgresoCaja oEgresoCaja, Contratos.IUnitOfWork unitOfWork = null)
        {
            if (oEgresoCaja == null || oEgresoCaja.Id <= 0)
                return oCierreD.addOrEditEgresoCaja(oEgresoCaja, unitOfWork);

            // Se lee ANTES de guardar: quien llama suele haber mutado el mismo objeto que habia leido. Dentro de la unidad
            // de trabajo recibida: el egreso puede ser de esta misma operacion y no estar confirmado todavia.
            Entidades.EgresoCaja anterior = oCierreD.getEgresoCajaById(oEgresoCaja.Id, unitOfWork);
            int idAutor = oEgresoCaja.ActualizadoPor > 0 ? oEgresoCaja.ActualizadoPor : oEgresoCaja.CreadoPor;
            Entidades.HistorialEgresoCaja linea = LineaDeCambio(anterior, oEgresoCaja, idAutor, Entidades.HistorialEgresoCaja.AccionAutomatica);

            return EnTransaccion(unitOfWork, uow =>
            {
                Entidades.EgresoCaja guardado = oCierreD.addOrEditEgresoCaja(oEgresoCaja, uow);
                if (linea != null) oCierreD.registrarHistorialEgreso(linea, uow);
                return guardado;
            });
        }

        // ===== Historial de modificaciones de egresos (2026-11-10, ver docs/DECISIONS.md "Advertencia de egresos modificados
        // por el cajero al cerrar caja") -- solo Postgres; en SQL Server se guarda como siempre y no hay historial. =====
        public bool SoportaAuditoriaEgresos => oCierreD.SoportaAuditoriaEgresos;

        // Modificacion de un egreso existente: guarda el egreso y su antes/despues en una sola transaccion. idUsuarioAutor es
        // quien modifico de verdad (el operador con la cuenta compartida de produccion).
        public Entidades.EgresoCaja modificarEgresoCajaConHistorial(Entidades.EgresoCaja anterior, Entidades.EgresoCaja nuevo, int idUsuarioAutor, string usuarioAutor)
        {
            Entidades.HistorialEgresoCaja linea = LineaDeCambio(anterior, nuevo, idUsuarioAutor, Entidades.HistorialEgresoCaja.AccionModificacion);

            return EnTransaccion(null, uow =>
            {
                Entidades.EgresoCaja guardado = oCierreD.modificarEgresoCajaConHistorial(anterior, nuevo, idUsuarioAutor, usuarioAutor, uow);
                if (linea != null) oCierreD.registrarHistorialEgreso(linea, uow);
                return guardado;
            });
        }

        // Modificaciones que el dueno de la caja hizo sobre sus egresos dentro del rango de la caja (abierta: hasta ahora).
        public DataTable obtenerModificacionesEgresosDelCajero(Entidades.CierreCaja caja)
        {
            if (!oCierreD.SoportaAuditoriaEgresos || caja == null || caja.Id <= 0 || caja.FechaHoraInicio == null ||
                caja.UsuarioInicio == null || caja.UsuarioInicio.Id <= 0 || caja.Sucursal == null || caja.Sucursal.idSucursal <= 0)
                return new DataTable();

            return oCierreD.obtenerModificacionesEgresosDelDueno(caja.UsuarioInicio.Id, caja.Sucursal.idSucursal,
                caja.FechaHoraInicio.Value, caja.FechaHoraCierre ?? DateTime.Now);
        }

        public Entidades.EgresoCaja getEgresoCajaById(int idEgresoCaja)
        {
            Entidades.EgresoCaja oEgresoCaja = oCierreD.getEgresoCajaById(idEgresoCaja);

            if (oEgresoCaja != null)
            {
                Negocio.Usuario oUserN = _usuarioN ?? new Usuario(_empresa);

                oEgresoCaja.CreadoPorUser = oUserN.getUserById(oEgresoCaja.CreadoPor);
                oEgresoCaja.ActualizadoPorUser = oUserN.getUserById(oEgresoCaja.ActualizadoPor);
            }

            return oEgresoCaja;
        }

        public List<Entidades.EgresoCaja> getEgresosCajaByIds(List<int> ids)
        {
            return oCierreD.getEgresosCajaByIds(ids);
        }

        public Entidades.EgresoCaja findEgresoCajaByTablaYId(string tabla, int tablaID, Contratos.IUnitOfWork unitOfWork = null)
        {
            return oCierreD.findEgresoCajaByTablaYId(tabla, tablaID, unitOfWork);
        }

        public float getMontoEgresosCajaVendedor(Entidades.CierreCaja oCierreE)
        {
            return  oCierreD.getMontoEgresosCajaVendedor(oCierreE);
        }

        public DataTable getEgresosCajaVendedor(Entidades.CierreCaja oCierreE)
        {
            return oCierreD.getEgresosCajaVendedor(oCierreE);
        }

        public Contratos.CambioSucursalCajaPreview obtenerPreviewCambioSucursalCaja(Entidades.CierreCaja cierreCaja, int idSucursalNueva)
        {
            return oCierreD.obtenerPreviewCambioSucursalCaja(cierreCaja, idSucursalNueva);
        }

        public Contratos.CambioSucursalCajaResultado cambiarSucursalCaja(Entidades.CierreCaja cierreCaja, int idSucursalNueva, int idUsuarioEjecutor, string usuarioEjecutor)
        {
            return oCierreD.cambiarSucursalCaja(cierreCaja, idSucursalNueva, idUsuarioEjecutor, usuarioEjecutor);
        }

        public bool validarCajaAbiertaVendedor(DateTime fechaHoraRegistro, Entidades.Sucursal oSucursalE, Entidades.Usuario oUsuario)
        {
            bool resp = true;
            Entidades.CierreCaja oCierreE = new Entidades.CierreCaja();
            oCierreE.Sucursal = oSucursalE;
            oCierreE.UsuarioInicio = oUsuario;
            // Antes creaba una Negocio.CierreCaja nueva (siempre SQL Server) en vez de usar
            // this -- bug real encontrado en el testeo profundo de escritura (2026-08-20, ver
            // docs/DECISIONS.md): en modo Postgres, validarCajaAbiertaVendedor terminaba
            // consultando la caja abierta contra el motor equivocado.
            oCierreE = findByIdOrLast(oCierreE, Entidades.CierreCaja.tipoBusqueda.FindLast, "");
            if (oCierreE == null || !oCierreE.UsuarioCierre.Id.Equals(0) || oCierreE.FechaHoraInicio > fechaHoraRegistro || fechaHoraRegistro > DateTime.Now)
            {
                resp = false;
                //MessageBox.Show("La fecha y hora del egreso de caja (" + Utilidades.Util_Form.fechaFormato24Horas(txtFechaEgresoCaja.Value) + ") debe ser mayor a la fecha de apertura de caja (" +
                //Utilidades.Util_Form.fechaFormato24Horas(oCierreE.FechaHoraInicio) + ")",
                //    "Mensaje de Error", MessageBoxButtons.OK, MessageBoxIcon.Stop);

            }

            return resp;
        }
        #endregion
    }
}
