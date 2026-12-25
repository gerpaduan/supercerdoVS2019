using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Data;
using System.Data.SqlClient;
using Utilidades;

namespace Negocio
{
    public class Corte
    {
        // oCorteD: bloque CRUD/referencia (Corte, Formulas, AlicuotaIva, TiposProducto,
        // CatalogoGlobalImportacionProductos, Etapa 6) mas Embutido (Etapa 11a), Movimiento
        // (Etapa 11b) y Stock/Reportes (Etapa 11c) migrados a la interfaz -- puede ser SQL
        // Server o Postgres. oCorteDSqlServer: obtenerEmbutidos, reiniciarStockReal/
        // reiniciarStockTeorico, CierreStock, TotalKgsCortePorCompra y StockIngresoEgreso
        // (excluidos, ver ICorteRepository.cs) -- siempre SQL Server, en las dos
        // constructores. Ver docs/DECISIONS.md.
        private readonly Contratos.ICorteRepository oCorteD;
        private readonly Datos.Corte oCorteDSqlServer;
        private readonly Contratos.ICortePuntoStockSucursalRepository oCortePuntoStockSucursalD;

        IEmpresaContext _empresa;private readonly IParametrosContext _param;

        // Constructor existente: SIN CAMBIOS de comportamiento. Los call-sites actuales siguen
        // igual (misma instancia de Datos.Corte detras de las dos referencias).
        public Corte(IEmpresaContext empresa, IParametrosContext param = null)
        {
            _empresa = empresa;_param = param;
            var datosCorte = new Datos.Corte(empresa, param);
            oCorteD = datosCorte;
            oCorteDSqlServer = datosCorte;
            oCortePuntoStockSucursalD = new Datos.CortePuntoStockSucursal(empresa, param);
        }

        // Constructor nuevo, aditivo: inyecta cualquier implementacion de ICorteRepository
        // (ej. DatosPostgres.CortePg) para el bloque migrado. Solo lo usa el controller de
        // comparacion. El resto de la clase sigue yendo por SQL Server (oCorteDSqlServer).
        // puntoStockRepositorio es opcional (default null -> SQL Server, mismo comportamiento
        // de siempre) -- antes de esto, los reportes de stock (FindPorSucursal) SIEMPRE leian
        // de SQL Server aunque el resto de Corte corriera contra Postgres (gap encontrado y
        // cerrado al migrar CortePuntoStockSucursal.cs, ver docs/DECISIONS.md). Los 4 call-sites
        // existentes de este constructor no pasan el 4to parametro -- sin cambio de comportamiento
        // para ellos.
        public Corte(Contratos.ICorteRepository repositorio, IEmpresaContext empresa, IParametrosContext param = null, Contratos.ICortePuntoStockSucursalRepository puntoStockRepositorio = null)
        {
            _empresa = empresa; _param = param;
            oCorteD = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
            oCorteDSqlServer = new Datos.Corte(empresa, param);
            oCortePuntoStockSucursalD = puntoStockRepositorio ?? new Datos.CortePuntoStockSucursal(empresa, param);
        }

        //Mantuve el metodo con este nombre getCorteById para no modificar toda la capa presentacion
        public Entidades.Corte getCorteById(int id, bool cargarMaestro)
        {
            return findCorteById(id, cargarMaestro);
        }
        public Entidades.Corte findCorteById(int idCorte, bool buscarMaestro)
        {
            return oCorteD.findCorteById(idCorte, buscarMaestro);
        }
        public Entidades.Corte findCorteByCodigo(Int64 codigo, bool buscarMaestro)
        {
            return oCorteD.findCorteByCodigo(codigo, buscarMaestro);
        }

        public List<Entidades.Corte> ObtenerCortesPorEmpresa(int idEmpresa, bool buscarMaestro)
        {
            return oCorteD.ObtenerCortesPorEmpresa(idEmpresa, buscarMaestro);
        }

        public Entidades.Corte findCorteByCodigoEmpresa(long codigo, int idEmpresa, bool buscarMaestro)
        {
            return oCorteD.findCorteByCodigoEmpresa(codigo, idEmpresa, buscarMaestro);
        }

        public List<Entidades.Corte> ObtenerCortesListado(int idEmpresa, int idSucursal)
        {
            List<Entidades.Corte> listaCortes = idEmpresa > 0
                ? oCorteD.ObtenerCortesPorEmpresaListado(idEmpresa)
                : oCorteD.findAllCortesListado();

            if (idSucursal > 0)
            {
                DateTime fechaUltimoCierreStock = oCorteD.fechaUltimoCierreStock_Sucursal(idSucursal);
                DataTable dtCortesStock = CierreStock(1, "", idSucursal, fechaUltimoCierreStock, DateTime.Now, null, "", 0, 0);
                var dictStocks = dtCortesStock.AsEnumerable()
                    .ToDictionary(
                        row => row.Field<int>("idCorte"),
                        row => row["DIF"] == DBNull.Value ? null : row["DIF"].ToString()
                    );

                var dictStockUn = dtCortesStock.AsEnumerable()
                    .ToDictionary(
                        row => row.Field<int>("idCorte"),
                        row => row["Stock.Un"] == DBNull.Value ? null : row["Stock.Un"].ToString()
                    );

                foreach (var corte in listaCortes)
                {
                    if (dictStocks.TryGetValue(corte.idCorte, out var stock))
                    {
                        if (double.TryParse(stock, out double stockNum))
                        {
                            corte.Stock_EnString = corte.Pesable ? stockNum.ToString("N3") : stockNum.ToString("N0");
                            if (dictStockUn.TryGetValue(corte.idCorte, out string stockUn))
                                corte.StockUnidades = stockUn.Contains("u") ? " (" + stockUn + ")" : "";
                        }
                    }
                    else
                    {
                        corte.Stock_EnString = "-";
                        corte.StockUnidades = "";
                    }
                }
            }

            return listaCortes;
        }

        public void AsegurarTablaImportacionCatalogoGlobal()
        {
            oCorteD.AsegurarTablaImportacionCatalogoGlobal();
        }

        public List<Entidades.CatalogoGlobalImportacionProducto> ObtenerImportacionesCatalogoGlobal(IEnumerable<int> idsProductosGlobales = null)
        {
            return oCorteD.ObtenerImportacionesCatalogoGlobal(idsProductosGlobales);
        }

        public void GuardarImportacionCatalogoGlobal(int idProductoGlobal, int idProductoEmpresa, int? idUsuarioAlta)
        {
            oCorteD.GuardarImportacionCatalogoGlobal(idProductoGlobal, idProductoEmpresa, idUsuarioAlta);
        }

        /// <summary>
        /// Listado Productos desde WEB
        /// </summary>
        /// <param name="buscarMaestro"></param>
        /// <param name="idSucursal"></param>
        /// <returns></returns>
        public List<Entidades.Corte> findAllCortes(bool buscarMaestro, int idSucursal)
        {
            List<Entidades.Corte> listaCortes = oCorteD.findAllCortes(buscarMaestro);
            if (idSucursal > 0)
            {
                DateTime fechaUltimoCierreStock = oCorteD.fechaUltimoCierreStock_Sucursal(idSucursal);
                DataTable dtCortesStock = CierreStock(1, "", idSucursal, fechaUltimoCierreStock, DateTime.Now, null, "", 0, 0);
                // Crear diccionario: id -> stock
                var dictStocks = dtCortesStock.AsEnumerable()
                    .ToDictionary(
                        row => row.Field<int>("idCorte"),
                        row => row["DIF"] == DBNull.Value ? null : row["DIF"].ToString()
                    );

                // id -> Stock.Un
                var dictStockUn = dtCortesStock.AsEnumerable()
                    .ToDictionary(
                        row => row.Field<int>("idCorte"),
                        row => row["Stock.Un"] == DBNull.Value ? null : row["Stock.Un"].ToString()
                    );

                // Actualizar los cortes
                foreach (var corte in listaCortes)
                {
                    if (dictStocks.TryGetValue(corte.idCorte, out var stock))
                    {
                        if (double.TryParse(stock, out double stockNum))
                        {
                            corte.Stock_EnString = corte.Pesable
                                ? stockNum.ToString("N3")  // 3 decimales
                                : stockNum.ToString("N0"); // entero

                            if (dictStockUn.TryGetValue(corte.idCorte, out string stockUn))
                            {
                                corte.StockUnidades = stockUn.Contains("u") ? " (" + stockUn + ")" : "";
                            }
                        }
                    }
                    else
                    {
                        corte.Stock_EnString = "-"; // si no está en el DataTable
                        corte.StockUnidades = "";
                    }
                }
            }
            return listaCortes;
        }

        public void editPrecioCorte(Entidades.Corte oCorteE)
        {
            oCorteD.editPrecioCorte(oCorteE);
        }

        public void addOrEditCorte(Entidades.Corte oCorteE)
        {
            ///CARGA EXHAUSTIVA
            ///
            //oCorteE.codigo = 12500500;
            //for (int i = 0; i < 1000; i++)
            //{
            //    oCorteE.codigo++;
            //    oCorteE.corte = oCorteE.corte + i.ToString() + " Prov Marca 01";
            //    //oCorteE.tipo = ;
            //    oCorteE.Marca.idPersona = 316;

            //    oCorteD.addOrEditCorte(oCorteE);
            //}
            ///FIN CARGA EXHAUSITIVA
            ///

            PasarUnidadesAPorcentajes(oCorteE);

            oCorteD.addOrEditCorte(oCorteE);
        }

        // Una presentacion llega con las unidades en porcentaje; se guarda como 100 y 100 x (unidades - 1).
        private static void PasarUnidadesAPorcentajes(Entidades.Corte oCorteE)
        {
            if (!oCorteE.Presentacion)
                return;

            float[] valoresPresentacion = oCorteE.SetearValoresPresentacion(oCorteE.porcentaje);
            oCorteE.porcentaje = valoresPresentacion[0];
            oCorteE.porcentajeHueso = valoresPresentacion[1];
        }

        public int InsertarCorteEnEmpresa(Entidades.Corte oCorteE)
        {
            // Sin esto, una presentacion cargada desde el catalogo global quedaba con las unidades como porcentaje y descontaba mal.
            PasarUnidadesAPorcentajes(oCorteE);

            return oCorteD.InsertarCorteEnEmpresa(oCorteE);
        }

        public DataTable lista_precios()
        {
            DataTable dtCortes = buscarCorte("");

            string[] columnasPermitidas = { "codigo", "corte", "precioKg", "efectivo", "debito", "credito", "Qr", "Transf" };

            // Crear una lista temporal para almacenar las columnas a eliminar
            List<DataColumn> columnasAEliminar = new List<DataColumn>();

            // Recorrer todas las columnas en el DataTable
            foreach (DataColumn columna in dtCortes.Columns)
            {
                // Si el nombre de la columna no está en el array de columnas permitidas, agregarla a la lista de eliminación
                if (!Array.Exists(columnasPermitidas, columnaPermitida => columnaPermitida == columna.ColumnName))
                {
                    columnasAEliminar.Add(columna);
                }
            }

            // Eliminar todas las columnas que no están en la lista de columnas permitidas
            foreach (DataColumn columna in columnasAEliminar)
            {
                dtCortes.Columns.Remove(columna);
            }
            return dtCortes;
        }
        public DataTable buscarCorte(string txtBusqueda)
        {
            DataTable dtCortes = oCorteD.buscarCorte(txtBusqueda);
            
            //Datos.OtrasClases oOtrasClasesD = new Datos.OtrasClases(_empresa);
            //DataTable dtParametros = oOtrasClasesD.obtenerParametros();
            float porcAjEfectivo, porcAjDebito, porcAjCredito, porcAjCtaCte, porcAjQr, porcAjTranf;
            porcAjEfectivo=porcAjDebito=porcAjCredito=porcAjCtaCte=porcAjQr=porcAjTranf=0;

            porcAjEfectivo = _param.GetFloat(Entidades.ParamKeys.PorcAjEfectivo, 0f);
            porcAjDebito = _param.GetFloat(Entidades.ParamKeys.PorcAjDebito, 0f);
            porcAjCredito = _param.GetFloat(Entidades.ParamKeys.PorcAjCredito, 0f);
            porcAjCtaCte = 1;//no se obtiene el valor desde parametros
            porcAjQr = _param.GetFloat(Entidades.ParamKeys.PorcAjQr, 0f);
            porcAjTranf = _param.GetFloat(Entidades.ParamKeys.PorcAjTranf, 0f);

            //for (int fila = 0; fila < dtParametros.Rows.Count; fila++)
            //{
            //    switch (dtParametros.Rows[fila]["nombre"].ToString())
            //    {
            //        case "porcAjEfectivo":
            //            porcAjEfectivo = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //        case "porcAjDebito":
            //            porcAjDebito = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //        case "porcAjCredito":
            //            porcAjCredito = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //        case "porcAjCtaCte":
            //            porcAjCtaCte = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //        case "porcAjQr":
            //            porcAjQr = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //        case "porcAjTranf":
            //            porcAjTranf = float.Parse(dtParametros.Rows[fila]["valor"].ToString());
            //            break;
            //    }                            
            //}

            for (int fila = 0; fila < dtCortes.Rows.Count; fila++)
            {
                dtCortes.Rows[fila]["efectivo"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjEfectivo).ToString("F2");
                dtCortes.Rows[fila]["debito"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjDebito).ToString("F2");
                dtCortes.Rows[fila]["credito"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjCredito).ToString("F2");
                //dtCortes.Rows[fila]["ctacte"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjCtaCte).ToString("F2");
                dtCortes.Rows[fila]["qr"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjQr).ToString("F2");
                dtCortes.Rows[fila]["transf"] = (float.Parse(dtCortes.Rows[fila]["precioKg"].ToString()) * porcAjTranf).ToString("F2");
            }

            return dtCortes;

        }
        public DataTable buscarCorteSinMaestro(string txtBusqueda)
        {
            return oCorteD.buscarCorteSinMaestro(txtBusqueda);
        }

        public DataTable buscarCodigoCorte(long codigo)
        {
            
            return oCorteD.buscarCodigoCorte(codigo);
        }

        public void eliminarCorte(Entidades.Corte oCorteE)
        {
            
            oCorteD.eliminarCorte(oCorteE);
        }

        public DataTable obtenerCortes()
        {
            DataTable dtCorte = new DataTable();
            
            dtCorte=oCorteD.obtenerCortes();
           
            return dtCorte;
        }
        public DataTable cargarDtCortes()
        {
            
            return oCorteD.cargarDtCortes();
        }

        public DataTable obtenerInfoCorte(int idCorte)
        {
            DataTable dtCorte = new DataTable();

            dtCorte = oCorteD.obtenerInfoCorte(idCorte);

            return dtCorte;
        }


        public DataTable obtenerCorteProveedor(int idCorte)
        {
            return oCorteD.obtenerCorteProveedor(idCorte);
        }
        public DataTable obtenerCortesPorProveedor(int idProveedor)
        {
            return oCorteD.obtenerCortesPorProveedor(idProveedor);
        }
        // Ver Contratos.ICorteRepository.obtenerProductosCompradosPorProveedor.
        public DataTable obtenerProductosCompradosPorProveedor()
        {
            return oCorteD.obtenerProductosCompradosPorProveedor();
        }
        public DataTable obtenerTiposProducto(bool mostrarTodos)
        {
            DataTable dtAlicuotasIva = new DataTable();
            
            dtAlicuotasIva = oCorteD.obtenerTiposProducto(mostrarTodos);
            return dtAlicuotasIva;
        }
        public DataTable obtenerAlicuotasIva(bool mostrarTodos)
        {
            DataTable dtAlicuotasIva = new DataTable();
            
            dtAlicuotasIva = oCorteD.obtenerAlicuotasIva(mostrarTodos);

            return dtAlicuotasIva;
        }

        public Entidades.AlicuotaIva findAlicuotaIvaById(int idIva)
        {
            return oCorteD.findAlicuotaIvaById(idIva);
        }

        public Entidades.Embutido findEmbutidoById(int idEmbutido)
        {
            return oCorteD.findEmbutidoById(idEmbutido);
        }

        // obtenerEmbutidos queda deliberadamente en oCorteDSqlServer, sin migrar: el SP real
        // hace INNER JOIN contra StockCorteSucursal (0 filas reales) y por eso siempre devuelve
        // 0 filas hoy en SQL Server, ademas de no tener ningun caller real (verificado por
        // grep). No se agrego a ICorteRepository -- ver Contratos/ICorteRepository.cs y
        // docs/DECISIONS.md, Etapa 11a.
        public DataTable obtenerEmbutidos(string txtBusqueda)
        {
            DataTable dtCorte = new DataTable();

            dtCorte = oCorteDSqlServer.obtenerEmbutidos(txtBusqueda);

            return dtCorte;
        }

        public DataTable getListaElegirEmbutido()
        {
            DataTable dtCorte = new DataTable();

            dtCorte = oCorteD.getListaElegirEmbutido();

            return dtCorte;
        }

        public DataTable buscarEmbutido(int idSucursal, string texto, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteD.buscarEmbutido(idSucursal, texto, fechaDesde, fechaHasta);
        }

        public DataTable obtenerUltimosElaboradosDashboard(int cantidad, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {
            return oCorteD.obtenerUltimosElaboradosDashboard(cantidad, idSucursal, fechaDesde, fechaHasta);
        }

        public DataTable obtenerLineasEmb(int idSucursal, string texto, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteD.obtenerLineasEmb(idSucursal, texto, fechaDesde, fechaHasta);
        }

        public HashSet<int> ObtenerIdsEmbutidosIngresoRapido(IEnumerable<int> idsEmbutidos)
        {
            return oCorteD.ObtenerIdsEmbutidosIngresoRapido(idsEmbutidos);
        }

         public int agregarEmbutido(Entidades.Embutido oEmbutido)
         {

             return oCorteD.agregarEmbutido(oEmbutido);
         }

         public void anularEmbutido(Entidades.Embutido oEmbutidoE)
         {
             oCorteD.anularEmbutido(oEmbutidoE);
         }

         public DataTable obtenerCortesPorEmbutidos(Entidades.Embutido oEmbutidoE)
         {
             return oCorteD.obtenerCortesPorEmbutidos(oEmbutidoE);
         }

         public void agregarCortePorEmbutido(Entidades.CortePorEmbutido oCortePorEmbutido)
         {

             oCorteD.agregarCortePorEmbutido(oCortePorEmbutido);
         }

        #region Formulas
        public DataTable buscarFormula(string texto)
        {
            return oCorteD.buscarFormula(texto);
        }
        /// <summary>
        /// Busca formula segun el ID por parámetro
        /// </summary>
        /// <param name="idFormula"></param>
        /// <param name="idEmbutido"></param>
        /// <returns></returns>
        public Entidades.Formula findFormulaByID(int idFormula, int idEmbutido)
        {
            return oCorteD.findFormulaByID(idFormula, idEmbutido);
        }
        public bool existeFormula(int idEmbutido)
        { 
            return (oCorteD.existeFormula(idEmbutido) > 0);
        }
        public int addOrEditFormula(Entidades.Formula oFormula, List<Entidades.CortePorFormula> listaCortesPorFormula)
        {
            return oCorteD.addOrEditFormula(oFormula, listaCortesPorFormula);
        }
        public void eliminarFormula(int idFormula)
        {
            oCorteD.eliminarFormula(idFormula);
        }

        public DataTable getFormulaEmbutido(int idEmbutido)
        {
            return oCorteD.getFormulaEmbutido(idEmbutido);
        }

        // Formula secreta: idCorte = producto elaborado. Ver Entidades.Formula.Secreta.
        public bool esFormulaSecreta(int idCorte)
        {
            return idCorte > 0 && oCorteD.esFormulaSecreta(idCorte);
        }

        public Dictionary<int, int> ObtenerCortesDeEmbutidosConFormulaSecreta(IEnumerable<int> idsEmbutidos)
        {
            return oCorteD.ObtenerCortesDeEmbutidosConFormulaSecreta(idsEmbutidos);
        }

        public void registrarAuditoriaFormula(Entidades.AuditoriaFormula auditoria)
        {
            oCorteD.registrarAuditoriaFormula(auditoria);
        }

        // Usado solo para calcular el valor por defecto del interruptor manual Unidad/Porcentaje
        // en EditarFormula.cshtml al inicializar la pantalla (Web/Models/ElaboradosVm.cs,
        // ElaboradoFormulaEditVm.EscalaUnidad). Los calculos de conversion en si (metodos de abajo)
        // ya NO miran Pesable -- reciben la escala explicita, elegida por el usuario.
        public bool FormulaUsaUnidades(Entidades.Corte elaborado)
        {
            return elaborado != null && !elaborado.Pesable;
        }

        public float ConvertirFormulaParaVisualizacion(bool escalaUnidad, float valorGuardado)
        {
            return escalaUnidad ? (valorGuardado / 100f) : valorGuardado;
        }

        public float ConvertirFormulaParaPersistencia(bool escalaUnidad, float valorVisual)
        {
            return escalaUnidad ? (valorVisual * 100f) : valorVisual;
        }

        // Usado por "precio libre" en Ventas/POS (ya existente en produccion, no tocar) --
        // resuelve el producto configurado en el parametro codProdGenerico por-empresa. Sin
        // relacion con el Ajuste de Formula (ver ObtenerProductoAjusteFormula mas abajo): son
        // 2 mecanismos independientes, cada uno con su propio producto -- no compartir uno para
        // el otro (docs/DECISIONS.md 2026-08-22: codProdGenerico ya esta en uso para otra cosa
        // en produccion, repurpose-arlo para el ajuste de formula hubiera sido una regresion real).
        public Entidades.Corte ObtenerProductoGenerico()
        {
            long codigoGenerico = _param != null ? _param.GetLong(Entidades.ParamKeys.CodProdGenerico, 0L) : 0L;
            return codigoGenerico > 0 ? findCorteByCodigo(codigoGenerico, false) : null;
        }

        // Producto "Ajuste de Formula": codigo fijo -1, igual en todas las empresas, auto-creado
        // al dar de alta la empresa (Web/Helpers/SystemAdministrationRepository.cs). Se resuelve
        // por codigo directo, sin pasar por ningun parametro -- a diferencia de
        // ObtenerProductoGenerico (arriba), que es un mecanismo distinto para otra cosa.
        public Entidades.Corte ObtenerProductoAjusteFormula()
        {
            return findCorteByCodigo(-1, false);
        }

        // Arma la fila de "Ajuste de Formula" (codigo -1, ObtenerProductoAjusteFormula) segun el
        // modo que corresponda -- ver docs/DECISIONS.md (2026-08-22) para el detalle de los 2 modos:
        //
        //  - Modo A ("ajustar a la unidad"): activo si el elaborado es de Ingreso Rapido o si
        //    formula.AjustarUnidad esta tildado. El ajuste se calcula para que la formula sume
        //    exactamente 100% (1 unidad) -- caso de uso: un combo de 2 productos al 100% cada
        //    uno, el ajuste resta el excedente.
        //  - Modo B (tildado por ingrediente): si el Modo A no esta activo pero alguna linea tiene
        //    NoSumaPeso=true, el ajuste es la resta de esas lineas puntuales -- caso de uso: una
        //    formula de chorizo (no unitaria) donde solo la tripa (sin peso especifico) se resta,
        //    el resto de los ingredientes (sal, pimienta, etc.) sigue sumando al peso normalmente.
        //  - Si ninguno de los dos modos aplica (Interruptor 1 "apagado" en EditarFormula.cshtml,
        //    inferido por la ausencia de lineas NoSumaPeso y AjustarUnidad en false), no se agrega
        //    ninguna fila de ajuste -- la formula queda como el usuario la cargo, sin tocar nada.
        public List<Entidades.CortePorFormula> NormalizarFormulaElaborado(Entidades.Corte elaborado, Entidades.Formula formula, List<Entidades.CortePorFormula> lineas, bool escalaUnidad)
        {
            if (elaborado == null) throw new ArgumentNullException(nameof(elaborado));
            if (lineas == null) lineas = new List<Entidades.CortePorFormula>();

            var resultado = new List<Entidades.CortePorFormula>();
            var productoGenerico = ObtenerProductoAjusteFormula();

            foreach (var item in lineas)
            {
                if (item == null || item.CorteEnFormula == null || item.CorteEnFormula.IdCorte <= 0)
                    continue;

                bool esAjuste = productoGenerico != null && item.CorteEnFormula.IdCorte == productoGenerico.IdCorte;
                if (esAjuste)
                    continue;

                resultado.Add(new Entidades.CortePorFormula
                {
                    Formula = item.Formula,
                    CorteEnFormula = item.CorteEnFormula,
                    AgregarAuto = item.AgregarAuto,
                    NoSumaPeso = item.NoSumaPeso,
                    Porcentaje = ConvertirFormulaParaPersistencia(escalaUnidad, item.Porcentaje)
                });
            }

            bool modoUnidad = elaborado.IngresoRapidoEmbutido || (formula != null && formula.AjustarUnidad);
            var lineasNoSumanPeso = resultado.Where(x => x.NoSumaPeso).ToList();

            if (modoUnidad || lineasNoSumanPeso.Count > 0)
            {
                if (productoGenerico == null || productoGenerico.IdCorte <= 0)
                    throw new InvalidOperationException("No existe el código de Ajuste de Fórmula configurado para esta empresa.");

                float ajuste = modoUnidad
                    ? 100f - resultado.Sum(x => x.Porcentaje)
                    : -lineasNoSumanPeso.Sum(x => x.Porcentaje);

                resultado.Insert(0, new Entidades.CortePorFormula
                {
                    Formula = lineas.FirstOrDefault(x => x != null)?.Formula,
                    CorteEnFormula = productoGenerico,
                    AgregarAuto = true,
                    Porcentaje = ajuste
                });
            }

            return resultado;
        }
            #endregion

            #region Movimiento

            public int addOrEditMovimiento(Entidades.Movimiento oMovimientoE)
         {
             return oCorteD.addOrEditMovimiento(oMovimientoE);
         }

         public void agregarCortePorMovimiento(Entidades.CortePorMovimiento cortePorMovimiento)
         {
             oCorteD.agregarCortePorMovimiento(cortePorMovimiento);
         }

         // modificarMovimiento/quitarCortesPorMovimiento: sin wrapper vivo (comentado antes de
         // la Etapa 11b tambien) -- Datos.Corte/CortePg ya los implementan (interfaz completa),
         // pero no hay caller real hoy. Ver docs/DECISIONS.md, Etapa 11b.
         //public void modificarMovimiento(Entidades.Movimiento oMovimientoE)
         //{
         //    oCorteD.modificarMovimiento(oMovimientoE);
         //}

         public void eliminarMovimiento(int idMovimiento, Entidades.Usuario oUsuario)
         {
             oCorteD.eliminarMovimiento(idMovimiento, oUsuario);
         }

         // Eliminacion con motivo (2026-10-22, ver docs/DECISIONS.md "Eliminar compras, stock y movimientos"). No chequea
         // permisos, clave ni la replica entre bases: eso es del controller.
         public VistaPreviaEliminacion obtenerVistaPreviaEliminacionMovimiento(int idMovimiento)
         {
             Entidades.Movimiento movimiento = oCorteD.cargarMovimiento(idMovimiento, false);
             if (movimiento == null || movimiento.IdMovimiento == 0) return null;

             List<Entidades.CortePorMovimiento> lineas = oCorteD.cargarCortesPorMovimiento(idMovimiento, false) ?? new List<Entidades.CortePorMovimiento>();
             var vista = new VistaPreviaEliminacion
             {
                 Modulo = Entidades.AuditoriaEliminacion.ModuloMovimiento,
                 IdRegistro = movimiento.IdMovimiento,
                 TipoRegistro = "Movimiento",
                 FechaRegistro = movimiento.FechaMovimiento,
                 IdSucursal = movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.IdSucursal : 0,
                 SucursalNombre = movimiento.SucursalOrigen != null ? movimiento.SucursalOrigen.SucursalNombre : "",
                 IdSucursalDestino = movimiento.SucursalDestino != null ? movimiento.SucursalDestino.IdSucursal : 0,
                 SucursalDestinoNombre = movimiento.SucursalDestino != null ? movimiento.SucursalDestino.SucursalNombre : "",
                 IdUsuarioCreador = movimiento.CreadoPor != null ? movimiento.CreadoPor.Id : 0,
                 CantLineas = lineas.Count,
                 Lineas = convertirLineasMovimientoParaAuditoria(lineas, movimiento)
             };
             foreach (Entidades.AuditoriaEliminacionLinea linea in vista.Lineas) vista.TotalKg += linea.CantKg ?? 0;
             vista.Avisos.Add("El stock de " + vista.SucursalNombre + " y el de " + vista.SucursalDestinoNombre + " se recalculan sin este movimiento.");
             return vista;
         }

         private static List<Entidades.AuditoriaEliminacionLinea> convertirLineasMovimientoParaAuditoria(List<Entidades.CortePorMovimiento> lineas, Entidades.Movimiento movimiento)
         {
             var resultado = new List<Entidades.AuditoriaEliminacionLinea>();
             foreach (Entidades.CortePorMovimiento linea in lineas)
             {
                 resultado.Add(new Entidades.AuditoriaEliminacionLinea
                 {
                     IdCorte = linea.Corte != null ? (int?)linea.Corte.idCorte : null,
                     Codigo = linea.Corte != null ? (long?)linea.Corte.codigo : null,
                     Producto = linea.Corte != null ? linea.Corte.corte : null,
                     CantKg = linea.CantKg,
                     CantUnidad = linea.CantUnidad,
                     Detalle = linea.PesoBalanza ? "Balanza" : null
                 });
             }
             return resultado;
         }

         public ResultadoEliminacion eliminarMovimientoConMotivo(int idMovimiento, string motivo, Entidades.Usuario usuarioElimino, Entidades.Usuario usuarioSesion, string ip)
         {
             if (usuarioElimino == null || usuarioElimino.Id <= 0)
                 return ResultadoEliminacion.Fallo("No se pudo identificar al usuario que elimina el movimiento.");

             string errorMotivo = EliminacionRegistro.ValidarMotivo(motivo, out string motivoNormalizado);
             if (errorMotivo != null) return ResultadoEliminacion.Fallo(errorMotivo);

             Entidades.Movimiento movimiento = oCorteD.cargarMovimiento(idMovimiento, false);
             if (movimiento == null || movimiento.IdMovimiento == 0)
                 return ResultadoEliminacion.Fallo("El movimiento no existe o ya fue eliminado.");

             List<Entidades.CortePorMovimiento> lineas = oCorteD.cargarCortesPorMovimiento(idMovimiento, false) ?? new List<Entidades.CortePorMovimiento>();
             double totalKg = 0;
             foreach (Entidades.CortePorMovimiento linea in lineas) totalKg += linea.CantKg;

             var auditoria = new Entidades.AuditoriaEliminacion
             {
                 Modulo = Entidades.AuditoriaEliminacion.ModuloMovimiento,
                 IdRegistro = movimiento.IdMovimiento,
                 TipoRegistro = "Movimiento",
                 FechaRegistro = movimiento.FechaMovimiento,
                 IdSucursal = movimiento.SucursalOrigen != null ? (int?)movimiento.SucursalOrigen.IdSucursal : null,
                 IdSucursalDestino = movimiento.SucursalDestino != null ? (int?)movimiento.SucursalDestino.IdSucursal : null,
                 TotalKg = totalKg,
                 CantLineas = lineas.Count,
                 Observaciones = movimiento.Observaciones,
                 IdUsuarioCreador = movimiento.CreadoPor != null ? (int?)movimiento.CreadoPor.Id : null,
                 Creado = movimiento.Creado,
                 IdUsuarioElimino = usuarioElimino.Id,
                 IdUsuarioSesion = (usuarioSesion ?? usuarioElimino).Id,
                 Motivo = motivoNormalizado,
                 Ip = ip,
                 Efectos = movimiento.IdMovOrigen.HasValue && movimiento.IdMovOrigen.Value > 0
                     ? "Era una copia replicada del movimiento #" + movimiento.IdMovOrigen.Value + " de la otra base."
                     : null
             };

             int idAuditoria;
             try
             {
                 idAuditoria = oCorteD.eliminarMovimientoConAuditoria(idMovimiento, auditoria);
             }
             catch (Exception ex)
             {
                 throw new Exception("Error al eliminar el movimiento: \n" + ex.Message, ex);
             }

             if (idAuditoria == 0) return ResultadoEliminacion.Fallo("El movimiento ya fue eliminado por otro usuario.");

             auditoria.Id = idAuditoria;
             return new ResultadoEliminacion { Ok = true, IdAuditoria = idAuditoria, Auditoria = auditoria };
         }

         public DataTable obtenerMovimientos(string sucOrigen, string sucDestino, DateTime fechaDesde, DateTime fechaHasta, string texto)
         {

             return oCorteD.obtenerMovimientos(sucOrigen,sucDestino, fechaDesde,fechaHasta,texto);
         }

         public DataTable obtenerUltimosMovimientosDashboard(int cantidad)
         {
             return oCorteD.obtenerUltimosMovimientosDashboard(cantidad);
         }

         public DataTable obtenerLineasMov(string sucOrigen, string sucDestino, DateTime fechaDesde, DateTime fechaHasta, string texto)
         {

             return oCorteD.obtenerLineasMov(sucOrigen, sucDestino, fechaDesde, fechaHasta, texto);
         }

         public Entidades.Movimiento cargarMovimiento(int idMovimiento, bool acumulado)
         {

             return oCorteD.cargarMovimiento(idMovimiento, acumulado);
         }

         // Movimientos con sus lineas sin acumular, por id (los que no existen no estan). Para listados: en Postgres son pocas
         // consultas en total; en SQL Server se leen de a uno, como siempre (ver Contratos/ILecturaPorLotes.cs).
         public Dictionary<int, Entidades.Movimiento> cargarMovimientos(IEnumerable<int> idsMovimiento)
         {
             int[] ids = (idsMovimiento ?? Enumerable.Empty<int>()).Where(id => id > 0).Distinct().ToArray();
             if (ids.Length == 0) return new Dictionary<int, Entidades.Movimiento>();

             var lotes = oCorteD as Contratos.IMovimientoLotesRepository;
             var movimientos = lotes != null
                 ? lotes.cargarMovimientos(ids)
                 : ids.Select(id => oCorteD.cargarMovimiento(id, false)).Where(m => m != null && m.IdMovimiento > 0);
             return movimientos.ToDictionary(m => m.IdMovimiento);
         }

         //public void quitarCortesPorMovimiento(Entidades.Movimiento oMovimientoE)
         //{
         //
         //    oCorteD.quitarCortesPorMovimiento(oMovimientoE);
         //}

         public List<Entidades.CortePorMovimiento> cargarCortesPorMovimiento(int idMovimiento, bool acumulado)
         {

             return oCorteD.cargarCortesPorMovimiento(idMovimiento, acumulado);
         }

         public Dictionary<int, Tuple<decimal, decimal>> ObtenerTotalesPorMovimiento(IEnumerable<int> idsMovimiento)
         {
             return oCorteD.ObtenerTotalesPorMovimiento(idsMovimiento);
         }

         public void reiniciarStockReal(int idSucursal)
         {
             oCorteDSqlServer.reiniciarStockReal(idSucursal);
         }

         public void reiniciarStockTeorico(int idSucursal)
        {
            
            oCorteDSqlServer.reiniciarStockTeorico(idSucursal);
        }

         public DataTable reporteTeoricoReal(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
         {

             return oCorteD.reporteTeoricoReal(texto, idSucursal, fechaDesde, fechaHasta);

         }


         public DataTable CierreStock(int nroCierre, string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta, string conexionSucursal, string tipo, int idProveedor, int idMarca)
         {
             
             DataTable dtGrillaReporte = oCorteDSqlServer.CierreStock(nroCierre, texto, idSucursal, fechaDesde, fechaHasta, conexionSucursal, tipo, idProveedor, idMarca);

            // El SP a_CierreStock devuelve Pto.Stock leyendo Corte.puntoStock (valor global,
            // no por sucursal). Se sobrescribe aca con el valor real de la tabla intermedia
            // Producto x Sucursal, sin tocar el SP (ver docs/DECISIONS.md: su script versionado
            // esta desactualizado respecto a la firma real y no se puede editar con confianza).
            if (idSucursal > 0)
            {
                var puntosStockSucursal = oCortePuntoStockSucursalD.FindPorSucursal(idSucursal);
                foreach (DataRow fila in dtGrillaReporte.Rows)
                {
                    int idCorteFila = fila.Field<int>("idCorte");
                    fila["Pto.Stock"] = puntosStockSucursal.TryGetValue(idCorteFila, out int puntoStockSucursal)
                        ? (object)puntoStockSucursal
                        : 0;
                }
            }

            foreach (DataRow fila in dtGrillaReporte.Rows)
            {
                decimal TotINGR = 0, TotEGR = 0;
                if (fila["Stock.Ini"].ToString() == null || fila["Stock.Ini"].ToString() == "")
                {
                    fila["Stock.Ini"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Stock.Ini"]);
                }

                if (fila["Compras"].ToString() == null || fila["Compras"].ToString() == "")
                {
                    fila["Compras"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Compras"]);
                }

                if (fila["Ingr.Elab"].ToString() == null || fila["Ingr.Elab"].ToString() == "")
                {
                    fila["Ingr.Elab"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Ingr.Elab"]);
                }

                if (fila["Ingr.Stock"].ToString() == null || fila["Ingr.Stock"].ToString() == "")
                {
                    fila["Ingr.Stock"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Ingr.Stock"]);
                }

                if (fila["Ingr. Mov"].ToString() == null || fila["Ingr. Mov"].ToString() == "")
                {
                    fila["Ingr. Mov"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Ingr. Mov"]);
                }

                if (fila["Ajus.Stock"].ToString() == null || fila["Ajus.Stock"].ToString() == "")
                {
                    fila["Ajus.Stock"] = 0;
                }
                else
                {
                    TotINGR += Convert.ToDecimal(fila["Ajus.Stock"]);
                }

                if (fila["Egr.Stock"].ToString() == null || fila["Egr.Stock"].ToString() == "")
                {
                    fila["Egr.Stock"] = 0;
                }
                else
                {
                    TotEGR += Convert.ToDecimal(fila["Egr.Stock"]);
                }

                if (fila["Egr.Mov"].ToString() == null || fila["Egr.Mov"].ToString() == "")
                {
                    fila["Egr.Mov"] = 0;
                }
                else
                {
                    TotEGR += Convert.ToDecimal(fila["Egr.Mov"]);
                }

                if (fila["Egr.Elab"].ToString() == null || fila["Egr.Elab"].ToString() == "")
                {
                    fila["Egr.Elab"] = 0;
                }
                else
                {
                    TotEGR += Convert.ToDecimal(fila["Egr.Elab"]);
                }

                if (fila["Ventas"].ToString() == null || fila["Ventas"].ToString() == "")
                {
                    fila["Ventas"] = 0;
                }
                else
                {
                    TotEGR += Convert.ToDecimal(fila["Ventas"]);
                }

                if (fila["Stock.Cierre"].ToString() == null || fila["Stock.Cierre"].ToString() == "")
                {
                    fila["Stock.Cierre"] = 0;
                }

                fila["Tot.INGR"] = TotINGR;
                fila["Tot.EGR"] = TotEGR;
                fila["DIF"] = TotINGR - TotEGR;

                fila["Faltante"] = Convert.ToDecimal(fila["DIF"]) - Convert.ToDecimal(fila["Stock.Cierre"]);

                float stockKg = float.Parse(fila["Faltante"].ToString());
                //string stockUn = Math.Round(Convert.ToDecimal(stockKg / float.Parse(fila["promedio"].ToString()))).ToString() + " u";
                string stock = Convert.ToDecimal(fila["promedio"]) == 0 ? stockKg.ToString("F2") :
                    Math.Round(Convert.ToDecimal(stockKg / float.Parse(fila["promedio"].ToString()))).ToString() + " u";//stockUn;// stockUn.ToString("F1") + " u";
                fila["Stock.Un"] = stock;

                //Si Punto Stock mayor a cero significa que se necesita saber el faltante del producto
                //si Stock es menor a cero o Pto Stock es mayor 
                fila["Falta"] = Convert.ToDecimal(fila["Pto.Stock"]) > 0 && ((Convert.ToDecimal(fila["DIF"]) < 0) || (Convert.ToDecimal(fila["Pto.Stock"]) > (Convert.ToDecimal(fila["DIF"])))) ? "X" : "";

            }
            return dtGrillaReporte;
        }

        // Reemplazo de CierreStock exclusivo para Web (ver Datos/Corte.cs:CierreStockWeb y
        // docs/DECISIONS.md). A diferencia del viejo, Tot.INGR/Tot.EGR/DIF/Faltante/Stock.Un ya
        // vienen calculados desde el SP -- solo hace falta sobrescribir Pto.Stock con el valor
        // real por sucursal (mismo motivo que CierreStock) y recalcular Falta, que depende de
        // Pto.Stock. idSucursal=0 trae varias sucursales en una sola llamada, por eso el override
        // se agrupa por la columna idSucursal del resultado en vez de un solo idSucursal fijo.
        public DataTable CierreStockWeb(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta, string tipo, int idProveedor, int idMarca)
        {
            DataTable dtGrillaReporte = oCorteD.CierreStockWeb(texto, _empresa.IdEmpresa, idSucursal, fechaDesde, fechaHasta, tipo, idProveedor, idMarca);

            var idsSucursalesEnResultado = dtGrillaReporte.Rows
                .Cast<DataRow>()
                .Select(r => r.Field<int>("idSucursal"))
                .Distinct()
                .ToList();

            var puntosStockPorSucursal = new Dictionary<(int idCorte, int idSucursal), int>();
            foreach (var idSuc in idsSucursalesEnResultado)
            {
                foreach (var par in oCortePuntoStockSucursalD.FindPorSucursal(idSuc))
                    puntosStockPorSucursal[(par.Key, idSuc)] = par.Value;
            }

            foreach (DataRow fila in dtGrillaReporte.Rows)
            {
                int idCorteFila = fila.Field<int>("idCorte");
                int idSucursalFila = fila.Field<int>("idSucursal");
                int puntoStockReal = puntosStockPorSucursal.TryGetValue((idCorteFila, idSucursalFila), out int p) ? p : 0;

                fila["Pto.Stock"] = (decimal)puntoStockReal;

                decimal dif = Convert.ToDecimal(fila["DIF"]);
                fila["Falta"] = puntoStockReal > 0 && (dif < 0 || puntoStockReal > dif) ? "X" : "";
            }

            return dtGrillaReporte;
        }

         public DataTable acum_Ventas(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta, string tipo , int idProveedor, int idMarca)
         {

             return oCorteD.acum_Ventas(texto, idSucursal, fechaDesde, fechaHasta, tipo, idProveedor, idMarca);
         }

        // StockIngresoEgreso NO se migra (Etapa 11c): el SP referencia dbo.ActualizacionStock/
        // ActualizacionStockPorCorte, que no existen en la base -- tira "Invalid object name"
        // siempre que se ejecuta. Sin caller Web (solo formReporteStock.cs en WinForms). Ver
        // docs/DECISIONS.md.
         public DataTable StockIngresoEgreso(string texto,int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
         {

             return oCorteDSqlServer.StockIngresoEgreso(texto, idSucursal, fechaDesde, fechaHasta);
         }

         public DataTable TotalPorCortesVendidos(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta, string tipo, int idProveedor, int idMarca)
         {

             return oCorteD.TotalPorCortesVendidos(texto, idSucursal, fechaDesde, fechaHasta, tipo, idProveedor, idMarca);
         }

         public DataTable ObtenerSerieVentasPorCorte(int idCorte, int idSucursal, DateTime fechaDesde, DateTime fechaHasta, string tipo, int idMarca, string agrupacionTemporal)
         {
             return oCorteD.ObtenerSerieVentasPorCorte(idCorte, idSucursal, fechaDesde, fechaHasta, tipo, idMarca, agrupacionTemporal);
         }

        public DataTable imprimirTeoricoReal(DataTable dtTeoricoReal, string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteD.imprimirTeoricoReal(dtTeoricoReal, texto, idSucursal, fechaDesde, fechaHasta);
        }

        // TotalKgsCortePorCompra NO se migra (Etapa 11c): llama directo a a_CierreStock, excluido.
        public DataTable TotalKgsCortePorCompra(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteDSqlServer.TotalKgsCortePorCompra(texto, idSucursal, fechaDesde, fechaHasta);
        }

        public DataTable TotalMovimientosPorCorte(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteD.TotalMovimientosPorCorte(texto, idSucursal, fechaDesde, fechaHasta);
        }

        public DataTable Balance(string texto, int idSucursal, DateTime fechaDesde, DateTime fechaHasta)
        {

            return oCorteD.Balance(texto, idSucursal, fechaDesde, fechaHasta);
        }

        // Ultimo cierre de stock por cada sucursal recibida (reusa
        // Datos.Corte.fechaUltimoCierreStock_Sucursal, ya usado internamente para el flujo viejo
        // de CierreStock). Sucursales sin ningun cierre registrado se omiten -- no hay limite que
        // aplicarles. Usado por Existencia por Sucursales para mostrar desde cuando se calcula el
        // stock y no dejar pedir una FechaHasta anterior al ultimo cierre (ver docs/DECISIONS.md:
        // el calculo de a_ExistenciaStockPorSucursales usa el ultimo cierre como punto de partida
        // sin importar que FechaHasta se pida, asi que pedir algo anterior da un resultado invalido).
        public List<Entidades.SucursalUltimoCierreVm> ObtenerUltimosCierresPorSucursal(IEnumerable<Entidades.Sucursal> sucursales)
        {
            var resultado = new List<Entidades.SucursalUltimoCierreVm>();

            foreach (var sucursal in (sucursales ?? Enumerable.Empty<Entidades.Sucursal>()).Where(s => s != null && s.IdSucursal > 0))
            {
                DateTime fecha = oCorteD.fechaUltimoCierreStock_Sucursal(sucursal.IdSucursal);
                if (fecha > DateTime.MinValue)
                {
                    resultado.Add(new Entidades.SucursalUltimoCierreVm
                    {
                        IdSucursal = sucursal.IdSucursal,
                        Sucursal = sucursal.SucursalNombre,
                        FechaUltimoCierre = fecha
                    });
                }
            }

            return resultado;
        }

        // Existencia "plana" (una fila por producto y sucursal, sin agrupar) con el punto de stock REAL por sucursal.
        // Es la primera mitad de ObtenerMatrizExistenciaPorSucursales, extraida (2026-10-13, sin cambiar el comportamiento)
        // para que "Que pedir" (Negocio.ReposicionStock) use exactamente el mismo calculo de stock y de punto de stock
        // que Existencia por sucursales. filtro.IdsSucursales vacia = todas.
        public List<Entidades.ExistenciaStockPorSucursalPlanoVm> ObtenerExistenciaPlano(Entidades.ExistenciaStockPorSucursalFiltroVm filtro)
        {
            if (filtro == null)
                filtro = new Entidades.ExistenciaStockPorSucursalFiltroVm();

            // Seleccion multiple de sucursales (IdsSucursales, vacia = todas): el DAL solo acepta
            // una sucursal o todas (0). Con 1 id se consulta solo esa (igual que antes); con 2 o
            // mas se hace UNA consulta de "todas" y se filtra en memoria, porque el SP tarda
            // ~1 s con todas y N consultas por sucursal saldrian peor (ver docs/DECISIONS.md).
            var idsElegidos = (filtro.IdsSucursales ?? new List<int>()).Where(x => x > 0).Distinct().ToList();
            int idSucursalConsulta = idsElegidos.Count == 1 ? idsElegidos[0] : (idsElegidos.Count == 0 ? filtro.IdSucursal : 0);

            // Seleccion multiple de Tipos / Marcas / Proveedores (Tipos, IdsMarcas, IdsProveedores; vacia = sin filtro, y manda
            // sobre el escalar equivalente). Mismo criterio que las sucursales: una sola consulta y filtro en memoria.
            //  - Tipo y Marca con UN valor se le piden al motor como siempre (SP / SQL, en los dos motores);
            //    con 2 o mas no se filtra en el motor y se intersecta aca el resultado (ExistenciaFiltros).
            //  - Proveedores SIEMPRE en memoria, con los productos comprados a cada proveedor elegido
            //    (obtenerCortesPorProveedor: compras no anuladas); al motor va IdProveedor=0. Decision: docs/DECISIONS.md 2026-10-19.
            var tiposElegidos = (filtro.Tipos ?? new List<string>())
                .Select(x => (x ?? "").Trim()).Where(x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var marcasElegidas = (filtro.IdsMarcas ?? new List<int>()).Where(x => x > 0).Distinct().ToList();
            var proveedoresElegidos = (filtro.IdsProveedores ?? new List<int>()).Where(x => x > 0).Distinct().ToList();

            string tipoMotor = tiposElegidos.Count == 1 ? tiposElegidos[0] : (tiposElegidos.Count > 1 ? "" : (filtro.Tipo ?? ""));
            int marcaMotor = marcasElegidas.Count == 1 ? marcasElegidas[0] : (marcasElegidas.Count > 1 ? 0 : filtro.IdMarca);
            int proveedorMotor = proveedoresElegidos.Count > 0 ? 0 : filtro.IdProveedor;

            var plano = oCorteD.ObtenerExistenciaPorSucursalesPlano(
                filtro.Texto ?? "",
                idSucursalConsulta,
                filtro.FechaHasta,
                tipoMotor,
                proveedorMotor,
                marcaMotor,
                filtro.IdCorte,
                filtro.SoloConStock) ?? new List<Entidades.ExistenciaStockPorSucursalPlanoVm>();

            if (idsElegidos.Count > 1)
                plano = plano.Where(x => idsElegidos.Contains(x.IdSucursal)).ToList();

            if (tiposElegidos.Count > 1 || marcasElegidas.Count > 1 || proveedoresElegidos.Count > 0)
            {
                // Tipo y Marca salen del listado de productos (ya trae Tipo y Marca); solo se lee si hace falta.
                List<Entidades.Corte> cortes = (tiposElegidos.Count > 1 || marcasElegidas.Count > 1)
                    ? oCorteD.findAllCortesListado()
                    : null;

                HashSet<int> permitidosTipo = tiposElegidos.Count > 1 ? ExistenciaFiltros.CortesPorTipos(cortes, tiposElegidos) : null;
                HashSet<int> permitidosMarca = marcasElegidas.Count > 1 ? ExistenciaFiltros.CortesPorMarcas(cortes, marcasElegidas) : null;
                HashSet<int> permitidosProveedor = null;
                if (proveedoresElegidos.Count > 0)
                {
                    permitidosProveedor = ExistenciaFiltros.CortesPorProveedores(
                        LeerComprasPorProveedor(oCorteD.obtenerProductosCompradosPorProveedor()), proveedoresElegidos);
                }

                plano = ExistenciaFiltros.Aplicar(plano, permitidosTipo, permitidosMarca, permitidosProveedor);
            }

            // El SP devuelve PuntoStock desde el campo legacy Corte.puntoStock (global, no por
            // sucursal). Se sobrescribe aca con el valor real de la tabla intermedia Producto x
            // Sucursal, para las filas ya devueltas por el SP (chico: solo los productos de esta
            // empresa que ya pasaron los filtros), sin tocar la logica SQL del SP en si.
            var idsSucursalesEnResultado = plano.Select(x => x.IdSucursal).Distinct().ToList();
            var puntosStockPorSucursal = new Dictionary<(int idCorte, int idSucursal), int>();
            foreach (var idSucursal in idsSucursalesEnResultado)
            {
                foreach (var par in oCortePuntoStockSucursalD.FindPorSucursal(idSucursal))
                {
                    puntosStockPorSucursal[(par.Key, idSucursal)] = par.Value;
                }
            }

            foreach (var fila in plano)
            {
                fila.PuntoStock = puntosStockPorSucursal.TryGetValue((fila.IdCorte, fila.IdSucursal), out int puntoStockReal)
                    ? puntoStockReal
                    : 0;
            }

            return plano;
        }

        // Lee la tabla de obtenerProductosCompradosPorProveedor (idProveedor, razonSocial, idCorte; por posicion, los nombres de columna
        // varian entre motores) como pares (proveedor, producto). Filas con ids vacios se ignoran.
        private static List<ExistenciaFiltros.CompraProveedorProducto> LeerComprasPorProveedor(DataTable tabla)
        {
            var pares = new List<ExistenciaFiltros.CompraProveedorProducto>();
            if (tabla == null || tabla.Columns.Count < 3) return pares;

            foreach (DataRow fila in tabla.Rows)
            {
                if (fila[0] == DBNull.Value || fila[2] == DBNull.Value) continue;
                pares.Add(new ExistenciaFiltros.CompraProveedorProducto
                {
                    IdProveedor = Convert.ToInt32(fila[0]),
                    Proveedor = fila[1] == DBNull.Value ? "" : Convert.ToString(fila[1]),
                    IdCorte = Convert.ToInt32(fila[2])
                });
            }
            return pares;
        }

        // Proveedores a los que se les compro algo (compras reales, tipo Cortes, no anuladas), para la lista del filtro de proveedores
        // de Existencia por sucursales: solo los que el filtro puede encontrar. Ordenados por nombre, sin repetir.
        public List<Entidades.Persona> ObtenerProveedoresConProductosComprados()
        {
            return ExistenciaFiltros.ProveedoresDistintos(LeerComprasPorProveedor(oCorteD.obtenerProductosCompradosPorProveedor()))
                .Select(p => new Entidades.Persona { IdPersona = p.Key, RazonSocial = p.Value })
                .ToList();
        }

        public Entidades.ExistenciaPorSucursalesVm ObtenerMatrizExistenciaPorSucursales(Entidades.ExistenciaStockPorSucursalFiltroVm filtro)
        {
            if (filtro == null)
                filtro = new Entidades.ExistenciaStockPorSucursalFiltroVm();

            var resultado = new Entidades.ExistenciaPorSucursalesVm();
            resultado.Filtro = filtro;
            resultado.ConsultaRealizada = true;

            var plano = ObtenerExistenciaPlano(filtro);

            resultado.Columnas = plano
                .GroupBy(x => new { x.IdSucursal, Nombre = x.Sucursal ?? "" })
                .Select(g => new Entidades.SucursalColumnaStockVm
                {
                    IdSucursal = g.Key.IdSucursal,
                    Sucursal = g.Key.Nombre
                })
                .OrderBy(x => x.Sucursal)
                .ToList();

            var gruposProductos = plano
                .GroupBy(x => new { x.IdCorte, x.Codigo, Nombre = x.Corte ?? "" })
                .OrderBy(g => g.Key.Codigo)
                .ThenBy(g => g.Key.Nombre);

            foreach (var grupo in gruposProductos)
            {
                var producto = new Entidades.ProductoStockPorSucursalVm
                {
                    IdCorte = grupo.Key.IdCorte,
                    Codigo = grupo.Key.Codigo,
                    Corte = grupo.Key.Nombre
                };

                producto.Detalles = grupo
                    .OrderBy(x => x.Sucursal)
                    .Select(x => new Entidades.DetalleStockSucursalVm
                    {
                        IdSucursal = x.IdSucursal,
                        Sucursal = x.Sucursal ?? "",
                        FechaUltimoCierre = x.FechaUltimoCierre,
                        StockInicial = x.StockInicial,
                        Compras = x.Compras,
                        IngresoElaborado = x.IngresoElaborado,
                        IngresoStock = x.IngresoStock,
                        IngresoMovimiento = x.IngresoMovimiento,
                        AjusteStock = x.AjusteStock,
                        TotalIngresos = x.TotalIngresos,
                        EgresoStock = x.EgresoStock,
                        EgresoMovimiento = x.EgresoMovimiento,
                        EgresoElaborado = x.EgresoElaborado,
                        Ventas = x.Ventas,
                        TotalEgresos = x.TotalEgresos,
                        StockActual = x.StockActual,
                        Promedio = x.Promedio,
                        PuntoStock = x.PuntoStock,
                        Pesable = x.Pesable,
                        EstadoStock = NormalizarEstadoStock(x.EstadoStock)
                    })
                    .ToList();

                // el producto es el mismo para todas las sucursales del grupo:
                // "pesable" y "promedio" son propiedades del corte, no de la sucursal.
                var primeraFila = grupo.FirstOrDefault();
                bool productoPesable = primeraFila != null && primeraFila.Pesable;
                float productoPromedio = primeraFila != null ? primeraFila.Promedio : 0f;

                foreach (var columna in resultado.Columnas)
                {
                    var filaSucursal = grupo.FirstOrDefault(x => x.IdSucursal == columna.IdSucursal);
                    producto.Celdas.Add(new Entidades.StockSucursalCeldaVm
                    {
                        IdSucursal = columna.IdSucursal,
                        Sucursal = columna.Sucursal,
                        StockActual = filaSucursal != null ? filaSucursal.StockActual : 0f,
                        Promedio = filaSucursal != null ? filaSucursal.Promedio : productoPromedio,
                        PuntoStock = filaSucursal != null ? filaSucursal.PuntoStock : 0f,
                        Pesable = filaSucursal != null ? filaSucursal.Pesable : productoPesable,
                        EstadoStock = filaSucursal != null
                            ? NormalizarEstadoStock(filaSucursal.EstadoStock)
                            : "SIN STOCK"
                    });

                    if (filaSucursal == null)
                    {
                        producto.Detalles.Add(new Entidades.DetalleStockSucursalVm
                        {
                            IdSucursal = columna.IdSucursal,
                            Sucursal = columna.Sucursal,
                            StockActual = 0f,
                            Promedio = productoPromedio,
                            PuntoStock = 0f,
                            Pesable = productoPesable,
                            EstadoStock = "SIN STOCK"
                        });
                    }
                }

                producto.Detalles = producto.Detalles
                    .OrderBy(x => x.Sucursal)
                    .ToList();

                resultado.Productos.Add(producto);
            }

            if (resultado.Productos.Count == 0)
                resultado.Mensaje = "No se encontraron datos para los filtros seleccionados.";

            return resultado;
        }
        #endregion

        #region Tipos Producto/Corte
        public DataTable obtenerTiposProductoGrilla(string buscarText)
        {
            
            return oCorteD.obtenerTiposProductoGrilla(buscarText);
        }

        public DataTable obtenerTiposProductoGrillaEmpresa(string buscarText)
        {
            return oCorteD.obtenerTiposProductoGrillaEmpresa(buscarText);
        }

        public DataTable obtenerTiposProductoCatalogoGlobal(string buscarText)
        {
            return oCorteD.obtenerTiposProductoCatalogoGlobal(buscarText);
        }

        public string importarTiposProductoGlobales(IEnumerable<string> tiposProducto, int? idUsuarioAlta)
        {
            return oCorteD.importarTiposProductoGlobales(tiposProducto, idUsuarioAlta);
        }

        public string addOrEditTipoProducto(string tiposProducto, string orden, bool esInsert, string tipoToUpdate)
        {
            
            return oCorteD.addOrEditTipoProducto(tiposProducto,orden, esInsert, tipoToUpdate);
        }

        public string eliminarTipoProducto(string tiposProducto)
        {
            
            return oCorteD.eliminarTipoProducto(tiposProducto);
        }

        public void reasignarTipoCortes(IEnumerable<KeyValuePair<int, string>> idCorteNuevoTipo, int? idUsuario)
        {
            oCorteD.reasignarTipoCortes(idCorteNuevoTipo, idUsuario);
        }

        public void reasignarMarcaCortes(IEnumerable<KeyValuePair<int, int?>> idCorteNuevaMarca, int? idUsuario)
        {
            oCorteD.reasignarMarcaCortes(idCorteNuevaMarca, idUsuario);
        }


        /// <summary>
        /// Sugiere el menor codigo libre segun el tipo de producto
        /// </summary>
        /// <param name="tipo"></param>
        /// <returns></returns>
        public long sugerirCodigo(string tipo)
        {
            
            return oCorteD.sugerirCodigo(tipo);
        }
        #endregion

        public int obtenerNivelCorte(int idCorteMaestro)
        {
            
            return oCorteD.obtenerNivelCorte(idCorteMaestro);
        }

        private static string NormalizarEstadoStock(string estadoStock)
        {
            string estado = (estadoStock ?? "").Trim().ToUpperInvariant();
            return string.IsNullOrWhiteSpace(estado) ? "SIN STOCK" : estado;
        }
    }
}
