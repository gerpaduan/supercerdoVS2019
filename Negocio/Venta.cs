using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Data;
using System.Data.SqlClient;
using System.Net.Sockets;
using System.Transactions;
using Utilidades;
using Entidades;

namespace Negocio
{
    public partial class Venta
    {
        // Datos.Venta (47/47 metodos) esta completo en Contratos.IVentaRepository desde la
        // Etapa 12c -- oVentaD puede ser SQL Server o Postgres segun el constructor usado. Ya
        // no hace falta un segundo campo SQL-Server-siempre (colapsado, mismo criterio que
        // CierreCaja en la Etapa 10). Ver docs/DECISIONS.md.
        private readonly Contratos.IVentaRepository oVentaD;
        private readonly IEmpresaContext _empresa;
        private readonly IParametrosContext _param;

        // 3 dependencias internas usadas en crearMovCtaCteVenta/egresoCajaPagoTarjeta/
        // addOrEditFactuElec. Opcionales, default null -- si no se pasan, cada metodo que las
        // usa construye la suya al vuelo (mismo comportamiento de siempre, ver los 3 usos mas
        // abajo). Sin esto, una venta en modo Postgres escribia Ventas/LineaVenta en Postgres
        // pero el movimiento de cuenta corriente, el egreso de caja por tarjeta y la resolucion
        // de persona para factura electronica seguian pegando a SQL Server -- mismo gap
        // encontrado y cerrado en Compra (testeo profundo, 2026-08-20, ver docs/DECISIONS.md).
        //
        // IMPORTANTE: NO default-construir estos 3 campos aca en el constructor (ni siquiera
        // el SQL-Server-only) -- Negocio.CierreCaja ya construye su propio Negocio.Venta en SU
        // constructor, asi que un new Negocio.CierreCaja(...) eager aca crea un ciclo
        // Venta->CierreCaja->Venta->... infinito (StackOverflowException real, encontrado en
        // este mismo testeo). Quedan null salvo que NegocioFactory.CrearVenta los pase.
        private readonly Negocio.CuentaCorriente _ctaCteN;
        private readonly Negocio.CierreCaja _cierreCajaN;
        private readonly Negocio.Persona _personaN;

        // Constructor existente: SIN CAMBIOS de comportamiento.
        public Venta(IEmpresaContext empresa, IParametrosContext param = null)
        {
            _empresa = empresa;
            _param = param;
            oVentaD = new Datos.Venta(empresa, param);
        }

        // Constructor nuevo, aditivo: inyecta cualquier implementacion de IVentaRepository
        // (ej. DatosPostgres.VentaPg), mas opcionalmente las 3 dependencias internas ya
        // cableadas a Postgres. NegocioFactory.CrearVenta las pasa cuando corresponde.
        public Venta(
            Contratos.IVentaRepository repositorio,
            IEmpresaContext empresa,
            IParametrosContext param = null,
            Negocio.CuentaCorriente ctaCteN = null,
            Negocio.CierreCaja cierreCajaN = null,
            Negocio.Persona personaN = null)
        {
            _empresa = empresa;
            _param = param;
            oVentaD = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
            _ctaCteN = ctaCteN;
            _cierreCajaN = cierreCajaN;
            _personaN = personaN;
        }


        public Entidades.Venta getVentaById(int idVenta)
        {
            Entidades.Venta oVentaE = oVentaD.getVentaById(idVenta);
            return oVentaE;
        }
        public List<Entidades.Venta> getAllVentas(
                                            DateTime fechaDesde,
                                            DateTime fechaHasta,
                                            string texto,
                                            int? idVendedor,
                                            int? idCliente,
                                            int? idSucursal,
                                            bool soloAnulados,
                                            bool cargarLineas)
        {
            return oVentaD.getAllVentas(fechaDesde, fechaHasta, texto, idVendedor, idCliente, idSucursal, soloAnulados, cargarLineas);
        }

        // Trae las lineas de esas ventas (leidas con cargarLineas: false). Devuelve false si el motor no lo permite (SQL Server):
        // ahi las lineas se piden con getAllVentas(cargarLineas: true), como siempre.
        public bool cargarLineas(List<Entidades.Venta> ventas)
        {
            var lotes = oVentaD as Contratos.IVentaLotesRepository;
            if (lotes == null) return false;
            if (ventas.Count > 0) lotes.cargarLineas(ventas);
            return true;
        }

        // Si cargarLineas(ventas) esta disponible en este motor.
        public bool PuedeCargarLineasPorVentas => oVentaD is Contratos.IVentaLotesRepository;

        public List<Entidades.Venta> getVentasBalancePeriodo(
                                            DateTime fechaDesde,
                                            DateTime fechaHasta,
                                            int? idSucursal)
        {
            return oVentaD.getVentasBalancePeriodo(fechaDesde, fechaHasta, idSucursal);
        }

        public decimal getTotalKgsPesablesBalancePeriodo(
                                            DateTime fechaDesde,
                                            DateTime fechaHasta,
                                            int? idSucursal,
                                            bool incluirVentasCuentaCorriente)
        {
            return oVentaD.getTotalKgsPesablesBalancePeriodo(fechaDesde, fechaHasta, idSucursal, incluirVentasCuentaCorriente);
        }

        public int agregarVenta(Entidades.Venta oVentaE, bool esNotaCredito = false)
        {
            // Remitos asociados: se leen los expendios ANTES de abrir la transaccion (ver el comentario
            // de AgregarLeyendaRemitosAsociados).
            AgregarLeyendaRemitosAsociados(oVentaE);

            // oVentaD.IniciarUnitOfWork() devuelve null para SQL Server (sigue usando
            // TransactionScope, sin cambios) y una DatosPostgres.UnitOfWorkPg real para Postgres
            // -- TransactionScope no es compatible con el patron de conexion-por-metodo de
            // Npgsql (testeo profundo de escritura real, 2026-08-20, ver docs/DECISIONS.md).
            var unitOfWork = oVentaD.IniciarUnitOfWork();
            if (unitOfWork == null)
            {
                using (TransactionScope scope = new TransactionScope())
                {
                    try
                    {
                        EjecutarAgregarVenta(oVentaE, esNotaCredito, null);
                        // si todo salió bien, confirmamos
                        scope.Complete();
                        return oVentaE.IdVenta;
                    }
                    catch (Exception ex)
                    {
                        // si algo falla NO llamamos a scope.Complete()
                        // y automáticamente se hace rollback
                        throw new Exception("Error en registrar la venta: \n" + ex.Message, ex);
                    }
                }
            }
            else
            {
                using (unitOfWork)
                {
                    try
                    {
                        EjecutarAgregarVenta(oVentaE, esNotaCredito, unitOfWork);
                        unitOfWork.Completar();
                        return oVentaE.IdVenta;
                    }
                    catch (Exception ex)
                    {
                        // sin Completar(): Dispose() hace rollback automatico
                        throw new Exception("Error en registrar la venta: \n" + ex.Message, ex);
                    }
                }
            }
        }

        // Clave unica de las operaciones del POS (POS sin conexion, 2026-11-26). Inyectada por propiedad (mismo criterio
        // que CuentaCorriente.CierreCajaFactory) para no tocar los constructores: solo la usa agregarVentaConClave, y
        // NegocioFactory.CrearVenta la carga segun el motor. Null = la funcionalidad no esta cableada.
        public Contratos.IPosClaveUnicaRepository PosClaveUnicaRepo { get; set; }

        // Resultado de agregarVentaConClave: el id de la venta y si ya existia (reintento de una venta ya grabada).
        public sealed class ResultadoVentaConClave
        {
            public int IdVenta { get; set; }
            public bool YaRegistrada { get; set; }
        }

        // Graba la venta Y su clave unica (posclaveunica) en la MISMA transaccion: si el clientId ya existia, el INSERT
        // de la clave choca con el indice unico, se deshace la venta entera y se devuelve la que ya estaba grabada.
        // Asi un reintento (respuesta perdida, cola offline que se vuelve a subir, servidor reiniciado) nunca duplica.
        // clave.IdRegistro se completa aca con el id de la venta.
        // Duplica a proposito el esqueleto transaccional de agregarVenta en vez de refactorizarlo: agregarVenta queda
        // byte a byte igual (es el camino de todas las ventas de hoy) y esto solo corre con PosOffline prendido.
        public ResultadoVentaConClave agregarVentaConClave(Entidades.Venta oVentaE, Entidades.PosClaveUnica clave)
        {
            if (oVentaE == null) throw new ArgumentNullException(nameof(oVentaE));
            if (clave == null) throw new ArgumentNullException(nameof(clave));
            if (PosClaveUnicaRepo == null) throw new InvalidOperationException("PosClaveUnicaRepo no esta configurado.");

            // Camino rapido: el reintento mas comun (la venta ya entro hace rato) no abre transaccion.
            var existente = PosClaveUnicaRepo.ObtenerPorClientId(clave.ClientId);
            if (existente != null)
                return ResultadoDeExistente(existente, clave.ClientId);

            AgregarLeyendaRemitosAsociados(oVentaE);
            clave.Tipo = Entidades.PosClaveUnica.TipoVenta;

            try
            {
                var unitOfWork = oVentaD.IniciarUnitOfWork();
                if (unitOfWork == null)
                {
                    using (TransactionScope scope = new TransactionScope())
                    {
                        EjecutarAgregarVenta(oVentaE, false, null);
                        clave.IdRegistro = oVentaE.IdVenta;
                        PosClaveUnicaRepo.Insertar(clave, null);
                        scope.Complete();
                    }
                }
                else
                {
                    using (unitOfWork)
                    {
                        EjecutarAgregarVenta(oVentaE, false, unitOfWork);
                        clave.IdRegistro = oVentaE.IdVenta;
                        PosClaveUnicaRepo.Insertar(clave, unitOfWork);
                        unitOfWork.Completar();
                    }
                }
            }
            catch (Contratos.ClaveDuplicadaException)
            {
                // Dos envios simultaneos de la misma venta: el otro gano. Esta transaccion ya se deshizo (sin Complete /
                // Completar); se devuelve la venta que grabo el otro.
                var ganadora = PosClaveUnicaRepo.ObtenerPorClientId(clave.ClientId);
                if (ganadora == null)
                    throw new Exception("Error en registrar la venta: la clave " + clave.ClientId + " figura duplicada pero no se encontro.");
                return ResultadoDeExistente(ganadora, clave.ClientId);
            }
            catch (Exception ex)
            {
                throw new Exception("Error en registrar la venta: \n" + ex.Message, ex);
            }

            return new ResultadoVentaConClave { IdVenta = oVentaE.IdVenta, YaRegistrada = false };
        }

        // La clave existente tiene que ser de una venta: un clientId de una apertura de caja reusado para una venta es un
        // error del cliente, no un reintento.
        private static ResultadoVentaConClave ResultadoDeExistente(Entidades.PosClaveUnica existente, Guid clientId)
        {
            if (!string.Equals(existente.Tipo, Entidades.PosClaveUnica.TipoVenta, StringComparison.Ordinal))
                throw new InvalidOperationException("La clave " + clientId + " ya se uso para otra operacion (" + existente.Tipo + ").");
            return new ResultadoVentaConClave { IdVenta = existente.IdRegistro, YaRegistrada = true };
        }

        // Cuerpo real de agregarVenta, compartido entre el camino SQL Server (TransactionScope,
        // unitOfWork=null) y el camino Postgres (unitOfWork real, propagado a cada sub-llamada).
        private void EjecutarAgregarVenta(Entidades.Venta oVentaE, bool esNotaCredito, Contratos.IUnitOfWork unitOfWork)
        {
            //Se carga la comision segun el tipo de tarjeta (Este valor se obtiene desde tabla parametros)
            switch (oVentaE.FormaPago.ToString())
            {
                case "Efectivo":
                    oVentaE.ComisionTarjeta = 0;
                    break;
                case "Debito":
                    oVentaE.ComisionTarjeta = _param.GetFloat(ParamKeys.ComisionDebito, 0f);
                    break;
                case "Credito":
                    oVentaE.ComisionTarjeta = _param.GetFloat(ParamKeys.ComisionCredito, 0f);
                    break;
                default:
                    oVentaE.ComisionTarjeta = 0;
                    break;
            }
            // La leyenda de remitos asociados ya la agrego agregarVenta, antes de abrir la transaccion.
            oVentaE.IdVenta = oVentaD.agregarVenta(oVentaE, unitOfWork);

            ///llama al metodo para asinar el idVenta a la tabla Expendios
            ///
            if (oVentaE.ListaExpendios != null)
            {
                foreach (int item in oVentaE.ListaExpendios)
                    oVentaD.asignarVentaEnExpendio(oVentaE.IdVenta, item, unitOfWork);
            }

            for (int i = 0; i < oVentaE.LineasVenta.Count; i++)
            {
                var linea = oVentaE.LineasVenta[i];
                linea.Venta = oVentaE;

                if (esNotaCredito)
                {
                    linea.CantKg *= -1;
                    linea.KgsTotalCalculado *= -1;
                }
                else
                {
                    // setear por cada línea cantKg <- KgsTotalCalculado
                    linea.CantKg = linea.KgsTotalCalculado;

                    // si está anulada la línea se asigna el IdLineaVenta del corte anulado
                    linea.IndexAnulado = Entidades.LineaVenta.esAnulado(linea.Estado)
                        ? oVentaE.LineasVenta[linea.IndexAnulado].IdLineaVenta
                        : Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado);
                }

                oVentaE.LineasVenta[i] = agregarLineaVenta(linea, unitOfWork);
            }

            egresoCajaPagoTarjeta(oVentaE, unitOfWork);//(oVentaE.IdVenta, oVentaE.Vendedor, oVentaE.PagoMixtoEfectivo);

            crearMovCtaCteVenta(oVentaE, unitOfWork);
        }

        // Corrige la alicuota de una linea ya insertada (agregarLineaVenta la hardcodea desde el Corte usado).
        public void actualizarAlicuotaLineaVenta(int idLineaVenta, int idAlicuotaIva, float alicuotaIva)
        {
            oVentaD.actualizarAlicuotaLineaVenta(idLineaVenta, idAlicuotaIva, alicuotaIva);
        }

        // Borrado minimo de lineas, sin los efectos colaterales de modificarVenta(eliminarLineas:true).
        public void eliminarLineasVenta(int idVenta)
        {
            oVentaD.eliminarLineasVenta(idVenta);
        }

        public void modificarVenta(Entidades.Venta oVentaE, int SucAnterior, bool eliminarLineas, List<Entidades.LineaVenta> lineaNuevosAnulados)
        {
            // Igual que agregarVenta: los expendios se leen antes de abrir la transaccion.
            AgregarLeyendaRemitosAsociados(oVentaE);

            // Mismo mecanismo que agregarVenta: TransactionScope para SQL Server (sin cambios),
            // IUnitOfWork explicito para Postgres (ver docs/DECISIONS.md, 2026-08-20).
            var unitOfWork = oVentaD.IniciarUnitOfWork();
            if (unitOfWork == null)
            {
                using (TransactionScope scope = new TransactionScope())
                {
                    try
                    {
                        EjecutarModificarVenta(oVentaE, SucAnterior, eliminarLineas, lineaNuevosAnulados, null);
                        scope.Complete();
                    }
                    catch (Exception ex)
                    {
                        throw new Exception("Error en registrar la venta: \n" + ex.Message, ex);
                    }
                }
            }
            else
            {
                using (unitOfWork)
                {
                    try
                    {
                        EjecutarModificarVenta(oVentaE, SucAnterior, eliminarLineas, lineaNuevosAnulados, unitOfWork);
                        unitOfWork.Completar();
                    }
                    catch (Exception ex)
                    {
                        throw new Exception("Error en registrar la venta: \n" + ex.Message, ex);
                    }
                }
            }
        }

        private void EjecutarModificarVenta(Entidades.Venta oVentaE, int SucAnterior, bool eliminarLineas, List<Entidades.LineaVenta> lineaNuevosAnulados, Contratos.IUnitOfWork unitOfWork)
        {
            //Se carga la comision segun el tipo de tarjeta (Este valor se obtiene desde tabla parametros)
            switch (oVentaE.FormaPago.ToString())
            {
                case "Efectivo":
                    oVentaE.ComisionTarjeta = 0;
                    break;
                case "Debito":
                    oVentaE.ComisionTarjeta = _param.GetFloat(ParamKeys.ComisionDebito, 0f);
                    break;
                case "Credito":
                    oVentaE.ComisionTarjeta = _param.GetFloat(ParamKeys.ComisionCredito, 0f);
                    break;
                default:
                    oVentaE.ComisionTarjeta = 0;
                    break;
            }
            oVentaD.modificarVenta(oVentaE, SucAnterior, eliminarLineas, unitOfWork);

            if (lineaNuevosAnulados != null)
            {
                foreach (Entidades.LineaVenta lineaNuevoAnulado in lineaNuevosAnulados)
                {
                    agregarLineaVenta(lineaNuevoAnulado, unitOfWork);
                }
            }
            ///Si se llema a eliminar lineas - Desde FormUltimaVenta no se eliminan pero sí en formModificarVenta
            if (eliminarLineas)
            {
                for (int i = 0; i < oVentaE.LineasVenta.Count; i++)
                {
                    var linea = oVentaE.LineasVenta[i];
                    linea.Venta = oVentaE;
                    linea.CantKg = linea.KgsTotalCalculado;
                    linea.IndexAnulado = Entidades.LineaVenta.esAnulado(linea.Estado)
                        ? oVentaE.LineasVenta[linea.IndexAnulado].IdLineaVenta
                        : Entidades.LineaVenta.getIdEstado(Entidades.LineaVenta.estados.NoAnulado);

                    oVentaE.LineasVenta[i] = agregarLineaVenta(linea, unitOfWork);
                }
            }

            egresoCajaPagoTarjeta(oVentaE, unitOfWork);//(oVentaE.IdVenta, oVentaE.Vendedor, oVentaE.PagoMixtoEfectivo);

            crearMovCtaCteVenta(oVentaE, unitOfWork);
        }
        public void crearMovCtaCteVenta(Entidades.Venta oVentaE, Contratos.IUnitOfWork unitOfWork = null)
        {
            //oVentaE = oVentaD.getVentaById(oVentaE.IdVenta);
            var ctaCteN = _ctaCteN ?? new Negocio.CuentaCorriente(_empresa);
            ctaCteN.crearMovCtaCte(oVentaE.Persona, oVentaE.FechaVenta, Entidades.MovCtaCte.tablas.Ventas, oVentaE.IdVenta, oVentaE.NroRemito,
                //"", Entidades.MovCtaCte.tipoMov.Debito, oVentaE.LineasVenta.Count == 0 ? 0 : Entidades.Venta. oVentaD.getTotalVenta(oVentaE.IdVenta), oVentaE.Sucursal,
                "", Entidades.MovCtaCte.tipoMov.Debito, oVentaE.LineasVenta.Count == 0 ? 0 : oVentaE.getImporteVenta(oVentaE), oVentaE.Sucursal,
                oVentaE.Creado, oVentaE.Vendedor, oVentaE.Actualizado, null, oVentaE.EnCtaCte, null, null, null, unitOfWork);
        }

        public float getTotalVenta(int idVenta)
        {
            return oVentaD.getTotalVenta(idVenta);
        }

        public float getTotalKgsVenta(int idVenta)
        {
            return oVentaD.getTotalKgsVenta(idVenta);
        }

        public DataTable obtenerVentas(int idSucursal, int idCliente, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto, bool soloAnulados)
        {
            return oVentaD.obtenerVentas(idSucursal, idCliente, idVendedor, fechaDesde, fechaHasta, texto, soloAnulados);
        }


        public DataTable getVentasVendedorCierreCaja(Entidades.CierreCaja oCierreE, bool soloAnulados)
        {
            return oVentaD.getVentasVendedorCierreCaja(oCierreE, soloAnulados);
        }

        public float obtenerTotalVentas(int idVendedor, int idSucursal, DateTime? fechaDesde, DateTime? fechaHasta)
        {
            return oVentaD.obtenerTotalVentas(idVendedor, idSucursal, fechaDesde, fechaHasta);
        } 

        public Entidades.LineaVenta agregarLineaVenta(Entidades.LineaVenta oLineaE, Contratos.IUnitOfWork unitOfWork = null)
        {
            oLineaE.AjustePrecio = oLineaE.PrecioKg - oLineaE.Corte.precioKgReferencia;
            return oVentaD.agregarLineaVenta(oLineaE, unitOfWork);
        }

        public  List<Entidades.LineaVenta> obtenerLineasVenta(int idVenta)
        {
            return oVentaD.obtenerLineasVenta(idVenta);
        }

        public DataTable obtenerUltimosPreciosPorCliente(int idPersona, int topVentas = 10)
        {
            return oVentaD.obtenerUltimosPreciosPorCliente(idPersona, topVentas);
        }

        public void agregarStockVenta(Entidades.Venta oVentaE)
        {
            oVentaD.agregarStockVenta(oVentaE);
        }

        public Entidades.Venta getUltimaVentaVendedor(Entidades.CierreCaja oCierreE)
        {
            return oVentaD.getUltimaVentaVendedor(oCierreE);
        }

        public void agregarTemporalLineaVenta(Entidades.TemporalLineaVenta oTemporalLV)
        {
            oVentaD.agregarTemporalLineaVenta(oTemporalLV);
        }

        public DataTable obtenerTemporalLineaVenta(int idSucursal, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto, bool conVentas)
        {
            return oVentaD.obtenerTemporalLineaVenta(idSucursal, idVendedor, fechaDesde, fechaHasta, texto, conVentas);
        }

        public DataTable getAllLineasVenta(int idSucursal, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto)
        {
            return oVentaD.getAllLineasVenta(idSucursal, idVendedor, fechaDesde, fechaHasta, texto);
        }

        public DataTable ultimasVentasCliente(int idSucursal, int idPersona)
        {
            return oVentaD.ultimasVentasCliente(idSucursal, idPersona);
        }

        public void egresoCajaPagoTarjeta(Entidades.Venta oVentaConEgresoCaja, Contratos.IUnitOfWork unitOfWork = null)//(int idVenta, Entidades.Usuario oUsuario, float pagoMixtoEfectivo)
        {
            //Entidades.Venta oVentaConEgresoCaja = getVentaById(idVenta);

            bool esEfectivo = oVentaConEgresoCaja.FormaPago.Equals(Entidades.Venta.formaPagoEnum.Efectivo.ToString());                   
            //se genera el egreso de caja si no es Efectivo
            if (!esEfectivo)
            {
                float totalS = 0, totalKgs = 0;// getTotalVenta(oVentaConEgresoCaja.IdVenta);
                foreach (Entidades.LineaVenta linea in oVentaConEgresoCaja.LineasVenta)
                {
                    totalKgs += linea.CantKg;
                    totalS += (linea.CantKg * linea.PrecioKg); 
                }

                Entidades.EgresoCaja oEgresoCajaE = new Entidades.EgresoCaja();

                oEgresoCajaE.Fecha = oVentaConEgresoCaja.FechaVenta;
                string formaPagoDetalle = "";
                if ((oVentaConEgresoCaja.FormaPago.Equals(Entidades.Venta.formaPagoEnum.CtaCte.ToString())))
                {
                    oEgresoCajaE.IdTipoEgresoCaja = Entidades.EgresoCaja.idCtaCte;
                    oEgresoCajaE.Descripcion = "Venta a " + oVentaConEgresoCaja.Persona.razonSocial + " - ID:" + oVentaConEgresoCaja.IdVenta.ToString();
                }
                else
                {
                    formaPagoDetalle = oVentaConEgresoCaja.PagoMixtoEfectivo > 0 ? 
                        "Mixta - T$"+ totalS.ToString("N2") + " -> " + oVentaConEgresoCaja.FormaPago.ToString()+" $"+(totalS - oVentaConEgresoCaja.PagoMixtoEfectivo).ToString("N2")+" | "+"Efvo $"+oVentaConEgresoCaja.PagoMixtoEfectivo.ToString("N2") : 
                        oVentaConEgresoCaja.FormaPago.ToString();
                    oEgresoCajaE.IdTipoEgresoCaja = Entidades.EgresoCaja.idPagoTarjeta;
                    oEgresoCajaE.Descripcion = "Venta " + formaPagoDetalle + " - ID:" + oVentaConEgresoCaja.IdVenta.ToString();
                }

                oEgresoCajaE.Monto = totalS - oVentaConEgresoCaja.PagoMixtoEfectivo;// oVentaN.getTotalVenta(oVentaConEgresoCaja.IdVenta);
                oEgresoCajaE.Detalle = " | Kgs: " + totalKgs.ToString("N3") +
                    " | Precio: " + (totalS / totalKgs).ToString("N3") +
                    " | TOT: " + totalS.ToString("N3") + "\n\n" + oVentaConEgresoCaja.Observaciones;
                oEgresoCajaE.Sucursal = oVentaConEgresoCaja.Sucursal;
                oEgresoCajaE.IdCompra = 0;
                oEgresoCajaE.Tabla = Entidades.EgresoCaja.tablas.Ventas.ToString();
                oEgresoCajaE.IdTabla = oVentaConEgresoCaja.IdVenta;
                oEgresoCajaE.CreadoPor = oVentaConEgresoCaja.Vendedor.Id;
                oEgresoCajaE.ActualizadoPor = oEgresoCajaE.Id > 0 ? (oVentaConEgresoCaja.Vendedor != null ? oVentaConEgresoCaja.Vendedor.Id : -1) : -1;

                var cierreCajaN = _cierreCajaN ?? new Negocio.CierreCaja(_empresa);
                oEgresoCajaE = cierreCajaN.addOrEditEgresoCaja(oEgresoCajaE, unitOfWork);
            }
        }

        public void actualizarCliente(int idVenta, int idPersona)
        {
            oVentaD.actualizarCliente(idVenta, idPersona);
        }

        #region CARGA EXHAUSTIVA
        public void cargaExhaustiva(Entidades.Venta oVentaE, List<Entidades.LineaVenta> listaLineaVenta)
        {

            DateTime dateTime = DateTime.Now.AddDays(-1000);
            for (int i = 0; i < 365; i++)
            {
                dateTime = dateTime.AddDays(i);
                for (int j = 0; j < 300; j++)
                {
                    if (dateTime.Year > 2025 && dateTime.Month > 2)
                    {
                        string d = "2";
                        dateTime = dateTime.AddYears(2025 - dateTime.Year);
                        dateTime = dateTime.AddMonths(3 - dateTime.Month);
                        //return;
                    }
                    oVentaE.FechaVenta = dateTime;
                    oVentaE.Sucursal.idSucursal = 2;
                    oVentaE.IdVenta = agregarVenta(oVentaE);

                    Random random = new Random();
                    int min = 6594; // Límite inferior
                    int max = 6829; // Límite superior

                    int idCorte_Random = random.Next(min, max + 1); // Incluye el límite superior

                    for (int index = 0; index < listaLineaVenta.Count; index++)
                    {
                        Entidades.LineaVenta linea = listaLineaVenta[index];
                        //setear por cada linea cantKg <- KgsTotalCalculado
                        linea.CantKg = linea.KgsTotalCalculado;
                        linea.Venta.IdVenta = oVentaE.IdVenta;
                        linea.Corte.idCorte = random.Next(min, max + 1);
                        try
                        {
                            agregarLineaVenta(linea);
                        }
                        catch (Exception)
                        {
                            int d = linea.Corte.idCorte;
                        }
                    }
                }

            }
        }
        #endregion


        #region EXPENDIO
        public int agregarExpendio(Entidades.Venta oVentaE)
        {
           return oVentaD.agregarExpendio(oVentaE);
        }
        public Entidades.LineaVenta agregarLineaExprendio(Entidades.LineaVenta oLineaE)
        {
            return oVentaD.agregarLineaExprendio(oLineaE);
        }
        public bool actualizarExpendio(Entidades.Venta oVentaE, IList<Entidades.LineaVenta> lineas)
        {
            return oVentaD.actualizarExpendio(oVentaE, lineas);
        }
        public DataTable obtenerUltimosExpendios(int ultimosMinutos, int idSucursal)
        {
            return oVentaD.obtenerUltimosExpendios(ultimosMinutos, idSucursal);
        }
        public DataTable obtenerExpendiosAvanzado(DateTime fechaDesde, DateTime? fechaHasta, int idSucursal)
        {
            return oVentaD.obtenerExpendiosAvanzado(fechaDesde, fechaHasta, idSucursal);
        }
        public DataTable obtenerExpendiosPorUsuario(int idSucursal, int idVendedor, int top = 100, DateTime? fechaDesde = null, DateTime? fechaHasta = null)
        {
            return oVentaD.obtenerExpendiosPorUsuario(idSucursal, idVendedor, top, fechaDesde, fechaHasta);
        }
        public DataTable obtenerExpendiosEmpresa(int top = 300, DateTime? fechaDesde = null, DateTime? fechaHasta = null)
        {
            return oVentaD.obtenerExpendiosEmpresa(top, fechaDesde, fechaHasta);
        }
        public DataTable obtenerSectores()
        {
            return oVentaD.obtenerSectores();
        }

        public bool existeSector(string sector, string sectorActual = "")
        {
            return oVentaD.existeSector(sector, sectorActual);
        }

        public void agregarSector(string sector)
        {
            oVentaD.agregarSector(sector);
        }

        public void modificarSector(string sectorActual, string sectorNuevo)
        {
            oVentaD.modificarSector(sectorActual, sectorNuevo);
        }

        public bool sectorEstaEnUso(string sector)
        {
            return oVentaD.sectorEstaEnUso(sector);
        }

        public void eliminarSector(string sector)
        {
            oVentaD.eliminarSector(sector);
        }

        public DataTable obtenerSectoresConTodos()
        {
            DataTable dtSectores = obtenerSectores();
            DataRow drSector = dtSectores.NewRow();
            drSector["Sector"] = "TODOS";
            dtSectores.Rows.Add(drSector);

            // Mover 'TODOS' al principio
            DataRow filaTodos = dtSectores.Rows[dtSectores.Rows.Count - 1];
            DataRow filaNueva = dtSectores.NewRow();
            filaNueva.ItemArray = filaTodos.ItemArray;

            dtSectores.Rows.Remove(filaTodos);
            dtSectores.Rows.InsertAt(filaNueva, 0);

            return dtSectores;
        }

        public string getUltimoSectorSelect(string serialCPU)
        {
            return oVentaD.getUltimoSectorSelect(serialCPU);
        }

        public Entidades.Venta getExpedioById(int idExpendio)
        {
            return oVentaD.getExpedioById((int)idExpendio);
        }

        // ===== Remitos (2026-09-26) =====

        // Numero de remito sugerido para la sucursal: el siguiente al ultimo del formato
        // PPPP-NNNNNNNN. El usuario lo puede editar; la unicidad la garantiza la base.
        public string proximoNroRemito(int idSucursal)
        {
            long ultimo = oVentaD.ultimoCorrelativoRemito(idSucursal, NroRemito.Prefijo(idSucursal));
            return NroRemito.Siguiente(idSucursal, ultimo);
        }

        public bool existeNroRemito(int idSucursal, string nroRemito)
        {
            return oVentaD.existeNroRemito(idSucursal, NroRemito.Normalizar(nroRemito));
        }

        // Si la venta trae expendios del sector REMITOS con numero, agrega a sus observaciones la
        // leyenda "REMITOS ASOCIADOS: a / b". Se hace aca (servidor) y no en el navegador para que
        // quede siempre, con cualquier cliente, y sin el tope de largo del comentario del POS.
        // Sin expendios asociados no hace nada ni consulta la base.
        // Se llama SIEMPRE fuera de la transaccion de la venta (2026-10-29, ver docs/DECISIONS.md): en SQL Server
        // getExpedioById abre conexiones anidadas (vendedor, sucursal, lineas, cortes) con su lector todavia
        // abierto; dentro del TransactionScope eso promueve la transaccion a distribuida y .NET la rechaza
        // ("Error al finalizar la venta" al facturar expendios desde el POS).
        private void AgregarLeyendaRemitosAsociados(Entidades.Venta oVentaE)
        {
            if (oVentaE == null || oVentaE.ListaExpendios == null || oVentaE.ListaExpendios.Count == 0)
                return;

            var nros = new List<string>();
            foreach (int idExpendio in oVentaE.ListaExpendios)
            {
                var expendio = oVentaD.getExpedioById(idExpendio);
                if (expendio != null && SectorPuntoExpendio.EsRemitos(expendio.Sector))
                    nros.Add(expendio.NroRemito);
            }

            oVentaE.Observaciones = NroRemito.AplicarAObservaciones(oVentaE.Observaciones, nros);
        }
        #endregion


        #region FACTURA ELECTRONICA

        /// <summary>
        /// Retorna cero si está pendiente de facturacion (CAE es vacio)
        /// </summary>
        /// <param name="idVenta"></param>
        /// <returns></returns>
            public int esVentaSinFacturar(int idVenta, bool esNotaCredito, bool ignorarPrueba = false)
        {
            return oVentaD.esVentaSinFacturar(idVenta, esNotaCredito, ignorarPrueba);
        }

        /// <summary>
        /// Retorna ID factura electronica para el idVenta. Cero si no existe.
        /// </summary>
        /// <param name="idVenta"></param>
        /// <returns></returns>
        public int existeFactuElectParaVenta(int idVenta, bool ignorarPrueba = false)
        {
            int idFactuElec = oVentaD.existeFacturaElect(idVenta, ignorarPrueba);
            return idFactuElec;
        }

        public int existeNotaCreditoParaVenta(int idVenta, bool ignorarPrueba = false)
        {
            return oVentaD.existeNotaCreditoElect(idVenta, ignorarPrueba);
        }

        public void addOrEditFactuElec(Entidades.FacturaElectronica oFacturaElectronicaE)
        {
            oVentaD.addOrEditFactuElec(oFacturaElectronicaE);

            char letraId_TipoCbte = oFacturaElectronicaE.getLetraId_TipoCbte(oFacturaElectronicaE.CodTipoCbteAfip);

            //actualizar el tipo cbte de la tabla Ventas
            if (!(oFacturaElectronicaE.Venta != null &&
                oFacturaElectronicaE.Venta.TipoComprobante.Equals(letraId_TipoCbte)))
            {
                oVentaD.actualizarLetraId_TipoCbte(oFacturaElectronicaE.IdVenta, letraId_TipoCbte);
            }
            
            ///si el cuit se lo ingresa al facturar y no en la venta 
            ///se actualiza el cliente en caso de existir en BD
            if (oFacturaElectronicaE.TipoDocAfip == FacturaElectronica.codTipoDoc_CUIT.ToString())
            {
                oFacturaElectronicaE.Venta = oVentaD.getVentaById(oFacturaElectronicaE.IdVenta);
                if (oFacturaElectronicaE.Venta != null &&
                    oFacturaElectronicaE.NroDocAfip != oFacturaElectronicaE.Venta.Persona.Cuit)
                {
                    var personaN = _personaN ?? new Negocio.Persona(_empresa, _param);
                    int idPersona = personaN.existeCuit(oFacturaElectronicaE.NroDocAfip.ToString());
                    if (idPersona > 0)
                        oVentaD.actualizarCliente(oFacturaElectronicaE.Venta.IdVenta, idPersona);
                }
            }
        }

        public Entidades.FacturaElectronica getFactuElecById(int idFactuElec)
        {
            return oVentaD.getFactuElecById(idFactuElec);
        }

        public List<Entidades.FacturaElectronica> BuscarFacturasPagina(
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor, List<string> formasPago, List<int> codigosComprobante,
            int pagina, int cantidad, int cantidadExtra, string entorno = null,
            Entidades.RestriccionCtaCteReservada restriccion = null,
            List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            return oVentaD.BuscarFacturasPagina(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, codigosComprobante, pagina, cantidad, cantidadExtra, entorno, restriccion, idsCliente, idsVendedor);
        }

        public (int Cantidad, decimal Total) ObtenerFacturasResumen(
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor, List<string> formasPago, List<int> codigosComprobante,
            string entorno = null, Entidades.RestriccionCtaCteReservada restriccion = null,
            List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            return oVentaD.ObtenerFacturasResumen(fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, codigosComprobante, entorno, restriccion, idsCliente, idsVendedor);
        }

        public bool ExistenFacturasPrueba()
        {
            return oVentaD.ExistenFacturasPrueba();
        }

        #endregion

    }
}
