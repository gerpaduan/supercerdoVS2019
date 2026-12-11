using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Text;
using Entidades;
using Utilidades;

namespace Datos
{
    public class Venta : Contratos.IVentaRepository
    {
        private readonly IEmpresaContext _empresa;private readonly IParametrosContext _param;

        public Venta(IEmpresaContext empresa, IParametrosContext param = null)
        {
            _empresa = empresa ?? throw new ArgumentNullException(nameof(empresa)); _param = param;
        }

        // SQL Server no necesita una unidad de trabajo compartida -- TransactionScope enlista
        // las conexiones ADO.NET sin problemas. Ver Contratos/IUnitOfWork.cs.
        public Contratos.IUnitOfWork IniciarUnitOfWork() => null;

        #region Helpers

        private static bool ColumnaExiste(SqlDataReader dr, string columna)
        {
            try { return dr.GetOrdinal(columna) >= 0; }
            catch { return false; }
        }

        private static string GetString(SqlDataReader dr, string columna)
        {
            return ColumnaExiste(dr, columna) && dr[columna] != DBNull.Value
                ? Convert.ToString(dr[columna])
                : "";
        }

        private static int GetInt(SqlDataReader dr, string columna)
        {
            return ColumnaExiste(dr, columna) && dr[columna] != DBNull.Value
                ? Convert.ToInt32(dr[columna])
                : 0;
        }

        private static float GetFloat(SqlDataReader dr, string columna)
        {
            return ColumnaExiste(dr, columna) && dr[columna] != DBNull.Value
                ? Convert.ToSingle(dr[columna])
                : 0f;
        }

        private static bool GetBool(SqlDataReader dr, string columna)
        {
            return ColumnaExiste(dr, columna) && dr[columna] != DBNull.Value && Convert.ToBoolean(dr[columna]);
        }

        private void CargarRelacionesVenta(SqlDataReader drVenta, Entidades.Venta oVentaE)
        {
            bool tieneJoinVendedor = ColumnaExiste(drVenta, "vendedorNombre");
            bool tieneJoinSucursal = ColumnaExiste(drVenta, "sucursalNombre");
            bool tieneJoinPersona = ColumnaExiste(drVenta, "personaRazonSocial");

            if (tieneJoinVendedor)
            {
                // Para listados alcanza con una versión liviana del vendedor.
                oVentaE.Vendedor = new Entidades.Usuario
                {
                    Id = oVentaE.IdVendedor,
                    Nombre = GetString(drVenta, "vendedorNombre"),
                    User = GetString(drVenta, "vendedorUsuario"),
                    Email = GetString(drVenta, "vendedorEmail"),
                    IdSucursal = oVentaE.IdSucursal,
                    IdEmpresa = GetInt(drVenta, "vendedorIdEmpresa")
                };
            }
            else
            {
                var oUsuarioD = new Usuario(_empresa);
                oVentaE.Vendedor = oUsuarioD.getUsuarioById(oVentaE.IdVendedor);
            }

            if (tieneJoinSucursal)
            {
                // Mantiene la misma entidad que esperan Web y WinForms, pero sin consultas extra.
                oVentaE.Sucursal = new Entidades.Sucursal
                {
                    IdSucursal = oVentaE.IdSucursal,
                    SucursalNombre = GetString(drVenta, "sucursalNombre"),
                    IdEmpresa = GetInt(drVenta, "sucursalIdEmpresa"),
                    CodPuntoVentaAfip = GetInt(drVenta, "sucursalCodPuntoVentaAfip"),
                    Direccion = GetString(drVenta, "sucursalDireccion"),
                    Localidad = GetString(drVenta, "sucursalLocalidad"),
                    Provincia = GetString(drVenta, "sucursalProvincia"),
                    Pais = GetString(drVenta, "sucursalPais")
                };
            }
            else
            {
                var oSucursalD = new Sucursal(_empresa);
                oVentaE.Sucursal = oSucursalD.findById(oVentaE.IdSucursal);
            }

            if (tieneJoinPersona)
            {
                oVentaE.Persona = new Entidades.Persona
                {
                    idPersona = oVentaE.IdPersona,
                    razonSocial = GetString(drVenta, "personaRazonSocial"),
                    Identificacion = GetString(drVenta, "personaIdentificacion"),
                    IdIva = GetInt(drVenta, "personaIdIva"),
                    Iva = GetString(drVenta, "personaIva"),
                    Cuit = GetString(drVenta, "personaCuit"),
                    Telefono = GetString(drVenta, "personaTelefono"),
                    Domicilio = GetString(drVenta, "personaDomicilio"),
                    Ciudad = GetString(drVenta, "personaCiudad"),
                    CtaCte = GetBool(drVenta, "personaCtaCte"),
                    Bonificacion = GetFloat(drVenta, "personaBonificacion"),
                    ConsumidorFinal = oVentaE.IdPersona > 0 && _param != null && _param.GetInt(ParamKeys.IdConsumidorFinal, 0) == oVentaE.IdPersona
                };
            }
            else
            {
                var oPersonaD = new Datos.Persona(_empresa, _param);
                oVentaE.Persona = oPersonaD.findById(oVentaE.IdPersona);
            }
        }

        private Entidades.Venta MapVenta(SqlDataReader drVenta, bool cargarLineas = true)
        {
            string columnaCreado = ColumnaExiste(drVenta, "creado") ? "creado" : "ventaCreado";
            string columnaActualizado = ColumnaExiste(drVenta, "actualizado") ? "actualizado" : "ventaActualizado";

            var oVentaE = new Entidades.Venta
            {
                IdVenta = Convert.ToInt32(drVenta["idVenta"]),
                FechaVenta = Convert.ToDateTime(drVenta["fechaVenta"]),
                Turno = Convert.ToString(drVenta["turno"]),
                DiaFestivo = Convert.ToString(drVenta["diaFestivo"]),
                Observaciones = Convert.ToString(drVenta["observaciones"]),
                NroRemito = Convert.ToString(drVenta["nroRemito"]),
                Estado = Convert.ToString(drVenta["estado"]),
                EnCtaCte = drVenta["enCtaCte"] != DBNull.Value && Convert.ToBoolean(drVenta["enCtaCte"]),
                Cuit = ColumnaExiste(drVenta, "cuit") && drVenta["cuit"] != DBNull.Value ? Convert.ToString(drVenta["cuit"]) : "",
                Email = ColumnaExiste(drVenta, "email") && drVenta["email"] != DBNull.Value ? Convert.ToString(drVenta["email"]) : "",
                FormaPago = Convert.ToString(drVenta["formaPago"]),
                TipoComprobante = drVenta["tipoComprobante"] == DBNull.Value ? 'X' : Convert.ToChar(drVenta["tipoComprobante"]),
                Creado = !string.IsNullOrEmpty(columnaCreado) && drVenta[columnaCreado] != DBNull.Value ? Convert.ToDateTime(drVenta[columnaCreado]) : DateTime.MinValue,
                Actualizado = !string.IsNullOrEmpty(columnaActualizado) && drVenta[columnaActualizado] != DBNull.Value ? (DateTime?)Convert.ToDateTime(drVenta[columnaActualizado]) : null,
                PagoMixtoEfectivo = drVenta["pagoMixtoEfectivo"] == DBNull.Value ? 0f : Convert.ToSingle(drVenta["pagoMixtoEfectivo"]),
                IdVendedor = drVenta["idVendedor"] == DBNull.Value ? 0 : Convert.ToInt32(drVenta["idVendedor"]),
                IdSucursal = drVenta["idSucursal"] == DBNull.Value ? 0 : Convert.ToInt32(drVenta["idSucursal"]),
                IdPersona = drVenta["idPersona"] == DBNull.Value ? 0 : Convert.ToInt32(drVenta["idPersona"])
            };

            CargarRelacionesVenta(drVenta, oVentaE);

            if (cargarLineas)
            {
                oVentaE.LineasVenta = obtenerLineasVenta(oVentaE.IdVenta);
                oVentaE.CantItems = oVentaE.getCantItems(oVentaE).ToString();
            }
            else if (ColumnaExiste(drVenta, "cantItemsCalculado"))
            {
                oVentaE.CantItems = GetInt(drVenta, "cantItemsCalculado").ToString();
            }

            oVentaE.TotalImporte = ColumnaExiste(drVenta, "totalImporteCalculado")
                ? GetFloat(drVenta, "totalImporteCalculado")
                : getTotalVenta(oVentaE.IdVenta);
            oVentaE.TotalImporteOriginal = oVentaE.TotalImporte;

            return oVentaE;
        }

        private Entidades.Venta MapVentaBalance(SqlDataReader drVenta)
        {
            return new Entidades.Venta
            {
                IdVenta = Convert.ToInt32(drVenta["idVenta"]),
                Estado = Convert.ToString(drVenta["estado"]),
                EnCtaCte = drVenta["enCtaCte"] != DBNull.Value && Convert.ToBoolean(drVenta["enCtaCte"]),
                FormaPago = Convert.ToString(drVenta["formaPago"]),
                PagoMixtoEfectivo = drVenta["pagoMixtoEfectivo"] == DBNull.Value ? 0f : Convert.ToSingle(drVenta["pagoMixtoEfectivo"]),
                TotalKgs = drVenta["totalKg"] == DBNull.Value ? 0f : Convert.ToSingle(drVenta["totalKg"]),
                TotalImporte = drVenta["totalImporteCalculado"] == DBNull.Value ? 0f : Convert.ToSingle(drVenta["totalImporteCalculado"]),
                TotalImporteOriginal = drVenta["totalImporteCalculado"] == DBNull.Value ? 0f : Convert.ToSingle(drVenta["totalImporteCalculado"])
            };
        }

        #endregion

        #region Ventas

        public Entidades.Venta getVentaById(int idVenta)
        {
            const string sql = "SELECT * FROM Ventas WHERE idVenta = @idVenta;";

            var list = Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr => MapVenta(dr, true),
                p => p.Add("@idVenta", SqlDbType.Int).Value = idVenta
            );

            return list.Count > 0 ? list[0] : null;
        }

        /// <summary>
        /// Lista ventas con filtros. Si soloAnulados = true => filtra solo estado = 'ANULADO'.
        /// Si soloAnulados = false => NO filtra por estado (incluye todas).
        /// </summary>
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
            const string sql = @"
                SELECT
                    v.*,
                    ISNULL(lv.totalImporteCalculado, 0) AS totalImporteCalculado,
                    ISNULL(lv.cantItemsCalculado, 0) AS cantItemsCalculado,
                    u.nombre AS vendedorNombre,
                    u.usuario AS vendedorUsuario,
                    u.email AS vendedorEmail,
                    u.idEmpresa AS vendedorIdEmpresa,
                    s.sucursal AS sucursalNombre,
                    s.idEmpresa AS sucursalIdEmpresa,
                    s.codPuntoVentaAfip AS sucursalCodPuntoVentaAfip,
                    s.direccion AS sucursalDireccion,
                    s.localidad AS sucursalLocalidad,
                    s.provincia AS sucursalProvincia,
                    s.pais AS sucursalPais,
                    p.razonSocial AS personaRazonSocial,
                    p.identificacion AS personaIdentificacion,
                    p.idIva AS personaIdIva,
                    i.iva AS personaIva,
                    p.cuit AS personaCuit,
                    p.telefono AS personaTelefono,
                    p.domicilio AS personaDomicilio,
                    p.ciudad AS personaCiudad,
                    p.ctaCte AS personaCtaCte,
                    p.bonificacion AS personaBonificacion
                FROM Ventas v
                LEFT JOIN Usuarios u ON u.id = v.idVendedor
                LEFT JOIN Sucursal s ON s.idSucursal = v.idSucursal
                LEFT JOIN Personas p ON p.idPersona = v.idPersona
                LEFT JOIN Iva i ON i.id = p.idIva
                LEFT JOIN (
                    SELECT
                        idVenta,
                        SUM(cantKg * precioKg) AS totalImporteCalculado,
                        COUNT(*) AS cantItemsCalculado
                    FROM dbo.LineaVenta
                    GROUP BY idVenta
                ) lv ON lv.idVenta = v.idVenta
                WHERE v.fechaVenta >= @fechaDesde
                  AND v.fechaVenta <  @fechaHastaMas1
                  AND (@idVendedor = -1 OR v.idVendedor = @idVendedor)
                  AND (@idCliente  = -1 OR v.idPersona  = @idCliente)
                  AND (@idSucursal = -1 OR v.idSucursal = @idSucursal)
                  AND (@soloAnulados = 0 OR estado = 'ANULADO')
                  AND (
                        @texto = '' OR
                        v.nroRemito LIKE '%' + @texto + '%' OR
                        v.observaciones LIKE '%' + @texto + '%' OR
                        p.razonSocial LIKE '%' + @texto + '%' OR
                        p.identificacion LIKE '%' + @texto + '%'
                      )
                ORDER BY v.fechaVenta DESC;";

            // Las cabeceras se leen siempre sin lineas: si se piden, se traen despues por lotes
            // (CargarLineasEnLote) y no con un SP por venta.
            var ventas = Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr => MapVenta(dr, false),
                p =>
                {
                    p.Add("@fechaDesde", SqlDbType.DateTime).Value = fechaDesde;
                    p.Add("@fechaHastaMas1", SqlDbType.DateTime).Value = fechaHasta.AddDays(1);
                    p.Add("@texto", SqlDbType.NVarChar, 200).Value = (texto ?? "").Trim();
                    p.Add("@idVendedor", SqlDbType.Int).Value = idVendedor ?? -1;
                    p.Add("@idCliente", SqlDbType.Int).Value = idCliente ?? -1;
                    p.Add("@idSucursal", SqlDbType.Int).Value = idSucursal ?? -1;
                    p.Add("@soloAnulados", SqlDbType.Bit).Value = soloAnulados;
                }
            );

            if (cargarLineas)
                CargarLineasEnLote(ventas);

            return ventas;
        }

        // Cuantas ventas entran en cada consulta de lineas de getAllVentas (un parametro por venta;
        // SQL Server admite hasta 2100 por comando).
        private const int VentasPorLoteDeLineas = 1000;

        // Completa LineasVenta y CantItems de una lista de ventas con una consulta cada
        // VentasPorLoteDeLineas ventas, en vez de un SP obtenerLineasVenta por venta mas un
        // findCorteById por linea -- ver docs/DECISIONS.md. Asume idVenta sin repetir en la lista.
        //
        // La consulta replica el SP obtenerLineasVenta (mismo INNER JOIN a Corte, mismo calculo de
        // "estado", orden por codigo): si cambia el SP, cambiarla tambien.
        //
        // Cada Corte distinto se busca una sola vez: las lineas del mismo producto comparten la
        // instancia, asi que quien consuma esta lista no debe modificar linea.Corte.
        private void CargarLineasEnLote(List<Entidades.Venta> ventas)
        {
            var oCorteD = new Datos.Corte(_empresa, _param);
            var cortes = new Dictionary<int, Entidades.Corte>();
            Func<int, Entidades.Corte> buscarCorte = idCorte =>
            {
                Entidades.Corte corte;
                if (!cortes.TryGetValue(idCorte, out corte))
                {
                    corte = oCorteD.findCorteById(idCorte, false);
                    cortes[idCorte] = corte;
                }
                return corte;
            };

            // Toda venta queda con su lista, aunque vacia (igual que obtenerLineasVenta).
            var lineasPorVenta = new Dictionary<int, List<Entidades.LineaVenta>>(ventas.Count);
            foreach (var venta in ventas)
                lineasPorVenta[venta.IdVenta] = new List<Entidades.LineaVenta>();

            for (int inicio = 0; inicio < ventas.Count; inicio += VentasPorLoteDeLineas)
            {
                int primero = inicio;
                int cantidad = Math.Min(VentasPorLoteDeLineas, ventas.Count - primero);

                var nombres = new string[cantidad];
                for (int i = 0; i < cantidad; i++)
                    nombres[i] = "@v" + i;

                // Solo se concatenan nombres de parametro, nunca valores.
                string sql = @"
                    SELECT lv.idLineaVenta, lv.idVenta, lv.idCorte, lv.cantKg, lv.kgsAjusteTarj,
                           lv.idAlicuotaIva, lv.alicuotaIva, lv.precioKg, lv.bonificacion, lv.pesoBalanza,
                           CASE WHEN lv.idAnulado = 0 THEN '' ELSE 'Anulado' END AS estado,
                           lv.idLineaVentaAnulado, lv.ajustePrecio, lv.taraKg
                    FROM dbo.LineaVenta lv
                    INNER JOIN dbo.Corte c ON lv.idCorte = c.idCorte
                    WHERE lv.idVenta IN (" + string.Join(",", nombres) + @")
                    ORDER BY c.codigo, lv.idLineaVenta;";

                var lineas = Db.Reader(
                    _empresa,
                    sql,
                    CommandType.Text,
                    dr => MapLineaVenta(dr, buscarCorte),
                    p =>
                    {
                        for (int i = 0; i < cantidad; i++)
                            p.Add(nombres[i], SqlDbType.Int).Value = ventas[primero + i].IdVenta;
                    }
                );

                foreach (var linea in lineas)
                    lineasPorVenta[linea.Venta.IdVenta].Add(linea);
            }

            foreach (var venta in ventas)
            {
                venta.LineasVenta = lineasPorVenta[venta.IdVenta];
                venta.CantItems = venta.getCantItems(venta).ToString();
            }
        }

        public List<Entidades.Venta> getVentasBalancePeriodo(
            DateTime fechaDesde,
            DateTime fechaHasta,
            int? idSucursal)
        {
            const string sql = @"
                SELECT
                    v.idVenta,
                    v.estado,
                    v.enCtaCte,
                    v.formaPago,
                    v.pagoMixtoEfectivo,
                    ISNULL(SUM(lv.cantKg), 0) AS totalKg,
                    ISNULL(SUM(lv.cantKg * lv.precioKg), 0) AS totalImporteCalculado
                FROM Ventas v
                LEFT JOIN dbo.LineaVenta lv ON lv.idVenta = v.idVenta
                WHERE v.fechaVenta >= @fechaDesde
                  AND v.fechaVenta < @fechaHastaMas1
                  AND (@idSucursal = -1 OR v.idSucursal = @idSucursal)
                  AND ISNULL(v.estado, '') <> 'ANULADO'
                GROUP BY
                    v.idVenta,
                    v.estado,
                    v.enCtaCte,
                    v.formaPago,
                    v.pagoMixtoEfectivo
                ORDER BY v.idVenta;";

            return Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                MapVentaBalance,
                p =>
                {
                    p.Add("@fechaDesde", SqlDbType.DateTime).Value = fechaDesde;
                    p.Add("@fechaHastaMas1", SqlDbType.DateTime).Value = fechaHasta.AddDays(1);
                    p.Add("@idSucursal", SqlDbType.Int).Value = idSucursal ?? -1;
                }
            );
        }

        public decimal getTotalKgsPesablesBalancePeriodo(
            DateTime fechaDesde,
            DateTime fechaHasta,
            int? idSucursal,
            bool incluirVentasCuentaCorriente)
        {
            const string sql = @"
                SELECT ISNULL(SUM(lv.cantKg), 0)
                FROM Ventas v
                INNER JOIN dbo.LineaVenta lv ON lv.idVenta = v.idVenta
                INNER JOIN dbo.Corte c ON c.idCorte = lv.idCorte
                WHERE v.fechaVenta >= @fechaDesde
                  AND v.fechaVenta < @fechaHastaMas1
                  AND (@idSucursal = -1 OR v.idSucursal = @idSucursal)
                  AND ISNULL(v.estado, '') <> 'ANULADO'
                  AND (@incluirVentasCuentaCorriente = 1 OR ISNULL(v.enCtaCte, 0) = 0)
                  AND ISNULL(c.pesable, 0) = 1;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.Add("@fechaDesde", SqlDbType.DateTime).Value = fechaDesde;
                    p.Add("@fechaHastaMas1", SqlDbType.DateTime).Value = fechaHasta.AddDays(1);
                    p.Add("@idSucursal", SqlDbType.Int).Value = idSucursal ?? -1;
                    p.Add("@incluirVentasCuentaCorriente", SqlDbType.Bit).Value = incluirVentasCuentaCorriente;
                }
            );

            return scalar == null || scalar == DBNull.Value
                ? 0m
                : Convert.ToDecimal(scalar);
        }

        public int agregarVenta(Entidades.Venta oVentaE, Contratos.IUnitOfWork unitOfWork = null)
        {
            object scalar = Db.Scalar(
                _empresa,
                "agregarVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVenta", oVentaE.IdVenta);
                    p.AddWithValue("@fechaVenta", oVentaE.FechaVenta);
                    p.AddWithValue("@idSucursal", oVentaE.Sucursal.idSucursal);
                    p.AddWithValue("@tipoVenta", oVentaE.TipoVenta);
                    p.AddWithValue("@idVendedor", oVentaE.Vendedor.Id);
                    p.AddWithValue("@turno", oVentaE.Turno ?? "");
                    p.AddWithValue("@diaFestivo", oVentaE.DiaFestivo ?? "");
                    p.AddWithValue("@observaciones", oVentaE.Observaciones ?? "");
                    p.AddWithValue("@idPersona", oVentaE.Persona.idPersona);
                    p.AddWithValue("@nroRemito", oVentaE.NroRemito ?? "");
                    p.AddWithValue("@enCtaCte", oVentaE.EnCtaCte);
                    p.AddWithValue("@formaPago", oVentaE.FormaPago ?? "");
                    p.AddWithValue("@cuit", oVentaE.Cuit ?? "");
                    p.AddWithValue("@email", oVentaE.Email ?? "");
                    p.AddWithValue("@tipoComprobante", oVentaE.TipoComprobante);
                    p.AddWithValue("@acumRedondeoKgs", oVentaE.AcumRedondeoKgs);
                    p.AddWithValue("@acumRedondeoImporte", oVentaE.AcumRedondeoImporte);
                    p.AddWithValue("@comisionTarjeta", oVentaE.ComisionTarjeta);
                    p.AddWithValue("@pagoMixtoEfectivo", oVentaE.PagoMixtoEfectivo);
                }
            );

            return (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
        }

        public void modificarVenta(Entidades.Venta oVentaE, int sucAnterior, bool eliminarLineas, Contratos.IUnitOfWork unitOfWork = null)
        {
            Db.NonQuery(
                _empresa,
                "modificarVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVenta", oVentaE.IdVenta);
                    p.AddWithValue("@fechaVenta", oVentaE.FechaVenta);
                    p.AddWithValue("@idSucursal", sucAnterior);
                    p.AddWithValue("@idSucNueva", oVentaE.Sucursal.idSucursal);
                    p.AddWithValue("@tipoVenta", oVentaE.TipoVenta);
                    p.AddWithValue("@idVendedor", oVentaE.Vendedor.Id);
                    p.AddWithValue("@turno", oVentaE.Turno ?? "");
                    p.AddWithValue("@diaFestivo", oVentaE.DiaFestivo ?? "");
                    p.AddWithValue("@observaciones", oVentaE.Observaciones ?? "");
                    p.AddWithValue("@idPersona", oVentaE.Persona.idPersona);
                    p.AddWithValue("@nroRemito", oVentaE.NroRemito ?? "");
                    p.AddWithValue("@estado", oVentaE.Estado ?? "");
                    p.AddWithValue("@eliminarLineas", eliminarLineas);
                    p.AddWithValue("@enCtaCte", oVentaE.EnCtaCte);
                    p.AddWithValue("@formaPago", oVentaE.FormaPago ?? "");
                    p.AddWithValue("@cuit", oVentaE.Cuit ?? "");
                    p.AddWithValue("@email", oVentaE.Email ?? "");
                    p.AddWithValue("@tipoComprobante", oVentaE.TipoComprobante);
                    p.AddWithValue("@acumRedondeoKgs", oVentaE.AcumRedondeoKgs);
                    p.AddWithValue("@acumRedondeoImporte", oVentaE.AcumRedondeoImporte);
                    p.AddWithValue("@comisionTarjeta", oVentaE.ComisionTarjeta);
                    p.AddWithValue("@pagoMixtoEfectivo", oVentaE.PagoMixtoEfectivo);
                }
            );
        }

        public DataTable obtenerVentas(int idSucursal, int idCliente, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto, bool soloAnulados)
        {
            return Db.DataTable(
                _empresa,
                "obtenerVentas",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@fechaDesde", fechaDesde);
                    p.AddWithValue("@fechaHasta", fechaHasta);
                    p.AddWithValue("@texto", texto ?? "");
                    p.AddWithValue("@idVendedor", idVendedor);
                    p.AddWithValue("@idCliente", idCliente);
                    p.AddWithValue("@idSucursal", idSucursal);
                    p.AddWithValue("@soloAnulados", soloAnulados);
                }
            );
        }

        public DataTable getVentasVendedorCierreCaja(Entidades.CierreCaja oCierreE, bool soloAnulados)
        {
            return Db.DataTable(
                _empresa,
                "ventasVendedorCierreCaja",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVendedor", oCierreE.UsuarioInicio.Id);
                    p.AddWithValue("@fechaDesde", oCierreE.FechaHoraInicio);
                    p.AddWithValue("@fechaHasta", oCierreE.FechaHoraCierre ?? DateTime.Now);
                    p.AddWithValue("@idSucursal", oCierreE.Sucursal.idSucursal);
                    p.AddWithValue("@soloAnulados", soloAnulados);
                }
            );
        }

        public float getTotalVenta(int idVenta)
        {
            const string sql = @"
                SELECT SUM(cantKg * precioKg)
                FROM dbo.LineaVenta
                WHERE idVenta = @idVenta;";

            object result = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.Add("@idVenta", SqlDbType.Int).Value = idVenta
            );

            return (result == null || result == DBNull.Value) ? 0f : Convert.ToSingle(result);
        }

        public float getTotalKgsVenta(int idVenta)
        {
            const string sql = @"
                SELECT SUM(cantKg)
                FROM dbo.LineaVenta
                WHERE idVenta = @idVenta;";

            object result = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.Add("@idVenta", SqlDbType.Int).Value = idVenta
            );

            return (result == null || result == DBNull.Value) ? 0f : Convert.ToSingle(result);
        }

        public float obtenerTotalVentas(int idVendedor, int idSucursal, DateTime? fechaDesde, DateTime? fechaHasta)
        {
            DataTable dt = Db.DataTable(
                _empresa,
                "obtenerTotalVentas",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVendedor", idVendedor);
                    p.AddWithValue("@idSucursal", idSucursal);
                    p.AddWithValue("@fechaDesde", (object)fechaDesde ?? DBNull.Value);
                    p.AddWithValue("@fechaHasta", (object)fechaHasta ?? DBNull.Value);
                }
            );

            if (dt.Rows.Count == 0) return 0f;
            return string.IsNullOrEmpty(dt.Rows[0]["totalS"]?.ToString()) ? 0f : Convert.ToSingle(dt.Rows[0]["totalS"]);
        }

        public Entidades.LineaVenta agregarLineaVenta(Entidades.LineaVenta oLineaE, Contratos.IUnitOfWork unitOfWork = null)
        {
            object scalar = Db.Scalar(
                _empresa,
                "agregarLineaVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVenta", oLineaE.Venta.IdVenta);
                    p.AddWithValue("@idCorte", oLineaE.Corte.idCorte);
                    p.AddWithValue("@pesoBalanza", oLineaE.PesoBalanza);
                    p.AddWithValue("@idAnulado", oLineaE.Estado);
                    p.AddWithValue("@cantKg", Math.Round(oLineaE.CantKg, 3));
                    p.AddWithValue("@idAlicuotaIva", oLineaE.Corte.IdAlicuotaIva);
                    p.AddWithValue("@alicuotaIva", oLineaE.Corte.AlicuotaIva);
                    p.AddWithValue("@kgsAjusteTarj", Math.Round(oLineaE.KgsAjusteTarj, 3));
                    p.AddWithValue("@porcKgsAjusteTarj", oLineaE.CantKg == 0 ? 0 : Math.Round(oLineaE.KgsAjusteTarj / oLineaE.CantKg, 3));
                    p.AddWithValue("@precioKg", Math.Round(oLineaE.PrecioKg, 2));
                    p.AddWithValue("@ajustePrecio", Math.Round(oLineaE.AjustePrecio, 2));
                    p.AddWithValue("@bonificacion", oLineaE.Bonificacion);
                    p.AddWithValue("@idLineaVentaAnulado", oLineaE.IndexAnulado);
                }
            );

            oLineaE.IdLineaVenta = (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
            guardarTaraLinea("LineaVenta", "idLineaVenta", oLineaE.IdLineaVenta, oLineaE.TaraKg);
            return oLineaE;
        }

        // Tara de balanza de la linea (2026-12-09, docs/DECISIONS.md "Taras de balanza"): los SP agregarLineaVenta /
        // agregarLineaExpendio no se tocan (los usa el escritorio), asi que la tara se completa despues por id. Sin tara no
        // hace nada. Requiere Datos/DB-Procedures/20261209-Alter_LineaVenta_LineaExpendio_add_TaraKg.sql.
        // tabla/columnaId son constantes de este archivo, nunca datos del usuario.
        private void guardarTaraLinea(string tabla, string columnaId, int idLinea, decimal? taraKg, SqlConnection con = null, SqlTransaction tx = null)
        {
            if (idLinea <= 0 || !taraKg.HasValue || taraKg.Value <= 0m) return;
            string sql = "UPDATE dbo." + tabla + " SET taraKg = @taraKg WHERE " + columnaId + " = @id;";
            if (con != null)
            {
                using (var cmd = new SqlCommand(sql, con, tx))
                {
                    cmd.Parameters.AddWithValue("@taraKg", Math.Round(taraKg.Value, 3));
                    cmd.Parameters.AddWithValue("@id", idLinea);
                    cmd.ExecuteNonQuery();
                }
                return;
            }
            Db.NonQuery(_empresa, sql, CommandType.Text, p =>
            {
                p.AddWithValue("@taraKg", Math.Round(taraKg.Value, 3));
                p.AddWithValue("@id", idLinea);
            });
        }

        // Lee taraKg si la consulta la trae (el SP obtenerLineasVenta no la devuelve).
        private static decimal? leerTaraKg(IDataRecord dr)
        {
            for (int i = 0; i < dr.FieldCount; i++)
            {
                if (!string.Equals(dr.GetName(i), "taraKg", StringComparison.OrdinalIgnoreCase)) continue;
                return dr.IsDBNull(i) ? (decimal?)null : Convert.ToDecimal(dr.GetValue(i));
            }
            return null;
        }

        // Corrige la alicuota de una linea recien insertada: agregarLineaVenta siempre la toma
        // del Corte usado (ver arriba), asi que para la factura manual sin venta (Corte placeholder)
        // hace falta pisarla con la alicuota que efectivamente eligio el usuario.
        public void actualizarAlicuotaLineaVenta(int idLineaVenta, int idAlicuotaIva, float alicuotaIva)
        {
            const string sql = @"
                UPDATE LineaVenta
                SET idAlicuotaIva = @idAlicuotaIva, alicuotaIva = @alicuotaIva
                WHERE idLineaVenta = @idLineaVenta;";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@idLineaVenta", idLineaVenta);
                    p.AddWithValue("@idAlicuotaIva", idAlicuotaIva);
                    p.AddWithValue("@alicuotaIva", alicuotaIva);
                }
            );
        }

        // Borrado minimo, sin efectos colaterales (no confundir con modificarVenta(eliminarLineas:true),
        // que ademas reversa egresos de caja y resetea la cuenta corriente). Se usa solo para limpiar
        // la linea temporal de una venta manual de factura sin venta asociada, despues de emitido el CAE.
        // Ver Contratos.IVentaRepository.eliminarVentaConAuditoria. Un solo batch dentro del TransactionScope de Negocio; sin
        // sintaxis posterior a SQL Server 2008. En SQL Server no hay facturas de prueba separadas: ignorarFacturasPrueba no aplica.
        public int eliminarVentaConAuditoria(int idVenta, Entidades.AuditoriaEliminacion auditoria, bool ignorarFacturasPrueba,
            Contratos.IUnitOfWork unitOfWork = null)
        {
            if (auditoria == null) throw new ArgumentNullException(nameof(auditoria));

            // Orden: bloquear repitiendo las condiciones, copiar a la auditoria, compensar la caja, liberar expendios y borrar
            // (las lineas primero: LineaVenta tiene FK a Ventas). PosClaveUnica no se toca (evita que el POS sin conexion la resuba).
            string sql = @"
                SET NOCOUNT ON;
                SET XACT_ABORT ON;
                IF NOT EXISTS (SELECT 1 FROM dbo.Ventas v WITH (UPDLOCK, HOLDLOCK)
                               WHERE v.idVenta = @idVentaEliminar AND ISNULL(v.enCtaCte, 0) = 0 AND ISNULL(v.formaPago, '') <> @formaCtaCte
                                 AND NOT EXISTS (SELECT 1 FROM dbo.FacturaElectronica f WHERE f.idVenta = v.idVenta AND ISNULL(f.CAE, '') <> ''))
                BEGIN
                    SELECT CAST(0 AS INT);
                    RETURN;
                END
                " + AuditoriaEliminacionSql.SqlInsertarCabecera + @"
                INSERT INTO dbo.AuditoriaEliminacionLineas (idEmpresa, idAuditoria, idCorte, codigo, producto, idSucursal, cantKg, cantUnidad, precioKg, detalle)
                SELECT @idEmpresa, @idAuditoria, lv.idCorte, c.codigo, c.corte, v.idSucursal, lv.cantKg, NULL, lv.precioKg,
                       CASE WHEN lv.pesoBalanza = 1 AND ISNULL(lv.idAnulado, 0) <> 0 THEN 'Balanza | Anulada'
                            WHEN lv.pesoBalanza = 1 THEN 'Balanza'
                            WHEN ISNULL(lv.idAnulado, 0) <> 0 THEN 'Anulada' ELSE NULL END
                FROM dbo.LineaVenta lv
                INNER JOIN dbo.Ventas v ON v.idVenta = lv.idVenta
                LEFT JOIN dbo.Corte c ON c.idCorte = lv.idCorte
                WHERE lv.idVenta = @idVentaEliminar
                ORDER BY lv.idLineaVenta;

                DECLARE @netoCaja FLOAT;
                SELECT @netoCaja = ISNULL(SUM(monto), 0) FROM dbo.EgresosCaja WHERE tabla = 'Ventas' AND idTabla = @idVentaEliminar;
                IF ABS(@netoCaja) >= 0.01
                    INSERT INTO dbo.EgresosCaja (fechaHora, idTipoEgresoCaja, descripcion, detalle, monto, idSucursal, creado, creadoPor,
                                                 actualizado, actualizadoPor, idCompra, esGasto, tabla, idTabla)
                    SELECT TOP 1 fechaHora, idTipoEgresoCaja, 'Anulado:' + descripcion, detalle, -@netoCaja, idSucursal, SYSDATETIME(), creadoPor,
                                 NULL, NULL, idCompra, esGasto, tabla, idTabla
                    FROM dbo.EgresosCaja
                    WHERE tabla = 'Ventas' AND idTabla = @idVentaEliminar
                    ORDER BY id DESC;

                UPDATE dbo.Expendios SET idVenta = NULL WHERE idVenta = @idVentaEliminar;
                DELETE FROM dbo.LineaVenta WHERE idVenta = @idVentaEliminar;
                DELETE FROM dbo.Ventas WHERE idVenta = @idVentaEliminar;
                SELECT @idAuditoria;";

            object id = Db.Scalar(_empresa, sql, CommandType.Text, p =>
            {
                p.Add("@idVentaEliminar", SqlDbType.Int).Value = idVenta;
                p.Add("@formaCtaCte", SqlDbType.NVarChar, 50).Value = Entidades.Venta.formaPagoEnum.CtaCte.ToString();
                AuditoriaEliminacionSql.AgregarParametros(p, _empresa.IdEmpresa, auditoria);
            });

            return id == null || id == DBNull.Value ? 0 : Convert.ToInt32(id);
        }

        public void eliminarLineasVenta(int idVenta)
        {
            const string sql = @"DELETE FROM LineaVenta WHERE idVenta = @idVenta;";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@idVenta", idVenta)
            );
        }

        public Entidades.Venta getUltimaVentaVendedor(Entidades.CierreCaja oCierreE)
        {
            const string sql = @"
                SELECT TOP 1 idVenta
                FROM Ventas
                WHERE idVendedor = @idVendedor AND idSucursal = @idSucursal
                ORDER BY idVenta DESC;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@idVendedor", oCierreE.UsuarioInicio.Id);
                    p.AddWithValue("@idSucursal", oCierreE.Sucursal.idSucursal);
                }
            );

            int idVenta = (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
            return idVenta > 0 ? getVentaById(idVenta) : null;
        }

        public List<Entidades.LineaVenta> obtenerLineasVenta(int idVenta)
        {
            var oCorteD = new Datos.Corte(_empresa, _param);

            var lineas = Db.Reader(
                _empresa,
                "obtenerLineasVenta",
                CommandType.StoredProcedure,
                dr => MapLineaVenta(dr, idCorte => oCorteD.findCorteById(idCorte, false)),
                p => p.AddWithValue("@idVenta", idVenta)
            );

            // Tara de balanza por linea (2026-12-09, docs/DECISIONS.md "Taras de balanza"): el SP obtenerLineasVenta no la
            // devuelve y no se toca (lo usa el escritorio), asi que se lee aparte y se une por idLineaVenta. Requiere
            // Datos/DB-Procedures/20261209-Alter_LineaVenta_LineaExpendio_add_TaraKg.sql (igual que la consulta por lotes).
            if (lineas.Count > 0)
            {
                var taras = Db.Reader(
                    _empresa,
                    "SELECT idLineaVenta, taraKg FROM dbo.LineaVenta WHERE idVenta = @idVenta AND taraKg IS NOT NULL;",
                    CommandType.Text,
                    dr => new KeyValuePair<int, decimal>(Convert.ToInt32(dr["idLineaVenta"]), Convert.ToDecimal(dr["taraKg"])),
                    p => p.AddWithValue("@idVenta", idVenta)
                );
                var taraPorLinea = new Dictionary<int, decimal>();
                foreach (var tara in taras) taraPorLinea[tara.Key] = tara.Value;
                foreach (var linea in lineas)
                {
                    if (taraPorLinea.TryGetValue(linea.IdLineaVenta, out decimal taraKg)) linea.TaraKg = taraKg;
                }
            }

            return lineas;
        }

        // Arma una LineaVenta desde una fila del SP obtenerLineasVenta o de la consulta de
        // CargarLineasEnLote (mismas columnas). buscarCorte resuelve el producto por idCorte.
        private static Entidades.LineaVenta MapLineaVenta(SqlDataReader dr, Func<int, Entidades.Corte> buscarCorte)
        {
            var oLinea = new Entidades.LineaVenta
            {
                IdLineaVenta = Convert.ToInt32(dr["idLineaVenta"]),
                Venta = new Entidades.Venta { IdVenta = Convert.ToInt32(dr["idVenta"]) },
                Corte = buscarCorte(Convert.ToInt32(dr["idCorte"])),
                CantKg = dr["cantKg"] == DBNull.Value ? 0 : Convert.ToSingle(dr["cantKg"]),
                IdAlicuotaIva = dr["idAlicuotaIva"] == DBNull.Value ? 0 : Convert.ToInt32(dr["idAlicuotaIva"]),
                AlicuotaIva = dr["alicuotaIva"] == DBNull.Value ? 0 : Convert.ToSingle(dr["alicuotaIva"]),
                PrecioKg = dr["precioKg"] == DBNull.Value ? 0 : Convert.ToSingle(dr["precioKg"]),
                KgsAjusteTarj = dr["kgsAjusteTarj"] == DBNull.Value ? 0 : Convert.ToSingle(dr["kgsAjusteTarj"]),
                Bonificacion = string.IsNullOrEmpty(dr["bonificacion"]?.ToString()) ? 0 : Convert.ToSingle(dr["bonificacion"]),
                IndexAnulado = dr["idLineaVentaAnulado"] == DBNull.Value ? -1 : Convert.ToInt32(dr["idLineaVentaAnulado"])
            };

            // Al editar una venta existente, WinForms reconstruye las líneas usando
            // KgsTotalCalculado como cantidad efectiva a regrabar.
            // Si no viene seteado desde BD, queda en 0 y la modificación pisa todos los kg.
            oLinea.KgsTotalCalculado = oLinea.CantKg;
            oLinea.PrecioKgOriginal = oLinea.PrecioKg;
            oLinea.PesoBalanza = (dr["pesoBalanza"] != DBNull.Value) && Convert.ToBoolean(dr["pesoBalanza"]);
            oLinea.Estado = string.IsNullOrEmpty(dr["estado"]?.ToString()) ? 0 : 1;

            // ajustePrecio viene en la consulta por lotes (Ventas > Lineas); el SP obtenerLineasVenta no lo garantiza.
            for (int i = 0; i < dr.FieldCount; i++)
            {
                if (!string.Equals(dr.GetName(i), "ajustePrecio", StringComparison.OrdinalIgnoreCase)) continue;
                if (!dr.IsDBNull(i)) oLinea.AjustePrecio = Convert.ToSingle(dr.GetValue(i));
                break;
            }
            oLinea.TaraKg = leerTaraKg(dr);

            return oLinea;
        }

        // Ultimo precio cobrado por producto, sobre las ultimas @topVentas ventas del cliente
        // (no un tope de productos distintos) -- para el historial de precios del POS.
        // Consulta liviana y propia: no reusa getAllVentas, que trae las ventas completas de un
        // rango de fechas y no las ultimas de un cliente.
        public DataTable obtenerUltimosPreciosPorCliente(int idPersona, int topVentas = 10)
        {
            const string sql = @"
                ;WITH UltimasVentas AS (
                    SELECT TOP (@topVentas) idVenta, fechaVenta
                    FROM dbo.Ventas
                    WHERE idPersona = @idPersona AND estado <> 'ANULADO'
                    ORDER BY fechaVenta DESC
                ),
                LineasCliente AS (
                    SELECT
                        lv.idCorte, lv.precioKg, lv.cantKg, uv.fechaVenta,
                        ROW_NUMBER() OVER (PARTITION BY lv.idCorte ORDER BY uv.fechaVenta DESC, lv.idLineaVenta DESC) AS rn
                    FROM dbo.LineaVenta lv
                    INNER JOIN UltimasVentas uv ON uv.idVenta = lv.idVenta
                    -- Solo lineas activas (2026-09-07, pedido explicito del usuario -- ver
                    -- docs/DECISIONS.md): idLineaVentaAnulado=0 excluye las lineas QUE anulan a
                    -- otra, pero no alcanza para dejar afuera lineas anuladas/negativas -- cantKg>0
                    -- es el mismo criterio que el resto del sistema (obtenerVentas/
                    -- getVentasVendedorCierreCaja) usa para distinguir una linea real de una
                    -- anulacion. Mismo fix que VentaPg.cs (Postgres), misma query duplicada.
                    WHERE lv.idLineaVentaAnulado = 0 AND lv.cantKg > 0
                )
                SELECT c.codigo, c.corte AS producto, lc.precioKg, lc.cantKg, lc.fechaVenta
                FROM LineasCliente lc
                INNER JOIN dbo.Corte c ON c.idCorte = lc.idCorte
                WHERE lc.rn = 1
                ORDER BY lc.fechaVenta DESC;";

            return Db.DataTable(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@idPersona", idPersona);
                    p.AddWithValue("@topVentas", topVentas <= 0 ? 10 : topVentas);
                }
            );
        }

        public void agregarStockVenta(Entidades.Venta oVentaE)
        {
            Db.NonQuery(
                _empresa,
                "agregarStockVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idVenta", oVentaE.IdVenta);
                    p.AddWithValue("@estado", oVentaE.Estado ?? "");
                }
            );
        }

        public void agregarTemporalLineaVenta(Entidades.TemporalLineaVenta oTemporalLV)
        {
            const string sql = @"
                INSERT INTO TemporalLineaVenta
                (idVendedor, fechaInicioPesada, idCorte, cantKg, precioKg, totalCorte, ventaEnCurso, idSucursal, creado)
                VALUES
                (@idVendedor, @fechaInicioPesada, @idCorte, @cantKg, @precioKg, @totalCorte, @ventaEnCurso, @idSucursal, @creado);";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.Add("@idVendedor", SqlDbType.Int).Value = oTemporalLV.Vendedor.Id;
                    p.Add("@fechaInicioPesada", SqlDbType.DateTime2).Value = oTemporalLV.FechaInicioPesada;
                    p.Add("@idCorte", SqlDbType.Int).Value = oTemporalLV.Corte.idCorte;
                    p.Add("@cantKg", SqlDbType.Decimal).Value = oTemporalLV.CantKg;
                    p.Add("@precioKg", SqlDbType.Decimal).Value = oTemporalLV.Corte.PrecioKg;
                    p.Add("@totalCorte", SqlDbType.Decimal).Value = oTemporalLV.TotalCorte;
                    p.Add("@ventaEnCurso", SqlDbType.TinyInt).Value = oTemporalLV.VentaEnCurso;
                    p.Add("@idSucursal", SqlDbType.Int).Value = oTemporalLV.Sucursal.idSucursal;
                    p.Add("@creado", SqlDbType.DateTime2).Value = DateTime.Now;
                }
            );
        }

        public DataTable obtenerTemporalLineaVenta(int idSucursal, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto, bool conVentas)
        {
            return Db.DataTable(
                _empresa,
                "obtenerTemporalLineaVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@fechaDesde", fechaDesde);
                    p.AddWithValue("@fechaHasta", fechaHasta);
                    p.AddWithValue("@texto", texto ?? "");
                    p.AddWithValue("@idVendedor", idVendedor);
                    p.AddWithValue("@idSucursal", idSucursal);
                    p.AddWithValue("@conVentas", conVentas);
                }
            );
        }

        public DataTable getAllLineasVenta(int idSucursal, int idVendedor, DateTime fechaDesde, DateTime fechaHasta, string texto)
        {
            return Db.DataTable(
                _empresa,
                "getAllLineasVenta",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@fechaDesde", fechaDesde);
                    p.AddWithValue("@fechaHasta", fechaHasta);
                    p.AddWithValue("@texto", texto ?? "");
                    p.AddWithValue("@idVendedor", idVendedor);
                    p.AddWithValue("@idSucursal", idSucursal);
                }
            );
        }

        public DataTable ultimasVentasCliente(int idSucursal, int idPersona)
        {
            return Db.DataTable(
                _empresa,
                "ultimasVentasCliente",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idPersona", idPersona);
                    p.AddWithValue("@idSucursal", idSucursal);
                }
            );
        }

        /// <summary>
        /// Si no se factura debe guardarse X (remito).
        /// </summary>
        public void actualizarLetraId_TipoCbte(int idVenta, char letraId_tipoCbte)
        {
            const string sql = "UPDATE Ventas SET tipoComprobante = @tipoComprobante WHERE idVenta = @idVenta;";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@tipoComprobante", letraId_tipoCbte);
                    p.AddWithValue("@idVenta", idVenta);
                }
            );
        }

        public void actualizarCliente(int idVenta, int idPersona)
        {
            const string sql = "UPDATE Ventas SET idPersona = @idPersona WHERE idVenta = @idVenta;";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@idPersona", idPersona);
                    p.AddWithValue("@idVenta", idVenta);
                }
            );
        }

        #endregion

        #region EXPENDIO

        public int agregarExpendio(Entidades.Venta oVentaE)
        {
            object scalar = Db.Scalar(
                _empresa,
                "agregarExpendio",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idExpendio", oVentaE.IdVenta);
                    p.AddWithValue("@fechaExpendio", oVentaE.FechaVenta);
                    p.AddWithValue("@idSucursal", oVentaE.Sucursal.idSucursal);
                    p.AddWithValue("@idVendedor", oVentaE.Vendedor.Id);
                    p.AddWithValue("@identificacionExpendio", oVentaE.IdentificacionExpendio ?? "");
                    p.AddWithValue("@sector", oVentaE.Sector ?? "");
                    p.AddWithValue("@cantItems", oVentaE.CantItems ?? "");
                    p.AddWithValue("@importe", oVentaE.TotalImporte);
                    p.AddWithValue("@serialCPU", oVentaE.SerialCPU ?? "");
                    p.AddWithValue("@observaciones", oVentaE.Observaciones ?? "");
                }
            );

            return (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
        }

        // Modifica un expendio ya guardado (cabecera + reemplazo de lineas) en una transaccion.
        // Mismo contrato que DatosPostgres.VentaPg.actualizarExpendio; SQL Server no tiene
        // nroRemito (solo Postgres). Las lineas se insertan con el SP agregarLineaExpendio original.
        public bool actualizarExpendio(Entidades.Venta oVentaE, IList<Entidades.LineaVenta> lineas)
        {
            using (SqlConnection con = Db.Open(_empresa))
            using (SqlTransaction tx = con.BeginTransaction())
            {
                try
                {
                    int filasActualizadas;
                    using (SqlCommand cmd = new SqlCommand(@"
                        UPDATE Expendios
                        SET fechaExpendio = @fechaExpendio, identificacionExpendio = @identificacionExpendio,
                            cantItems = @cantItems, importe = @importe, observaciones = @observaciones
                        WHERE idExpendio = @idExpendio AND idSucursal = @idSucursal AND (idVenta IS NULL OR idVenta = 0);", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@fechaExpendio", oVentaE.FechaVenta);
                        cmd.Parameters.AddWithValue("@identificacionExpendio", oVentaE.IdentificacionExpendio ?? "");
                        cmd.Parameters.AddWithValue("@cantItems", oVentaE.CantItems ?? "");
                        cmd.Parameters.AddWithValue("@importe", oVentaE.TotalImporte);
                        cmd.Parameters.AddWithValue("@observaciones", oVentaE.Observaciones ?? "");
                        cmd.Parameters.AddWithValue("@idExpendio", oVentaE.IdExpendio);
                        cmd.Parameters.AddWithValue("@idSucursal", oVentaE.Sucursal.idSucursal);
                        filasActualizadas = cmd.ExecuteNonQuery();
                    }

                    if (filasActualizadas == 0)
                    {
                        tx.Rollback();
                        return false;
                    }

                    using (SqlCommand cmd = new SqlCommand("DELETE FROM LineaExpendio WHERE idExpendio = @idExpendio;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@idExpendio", oVentaE.IdExpendio);
                        cmd.ExecuteNonQuery();
                    }

                    foreach (var linea in lineas ?? new List<Entidades.LineaVenta>())
                    {
                        using (SqlCommand cmd = new SqlCommand("agregarLineaExpendio", con, tx))
                        {
                            cmd.CommandType = CommandType.StoredProcedure;
                            cmd.Parameters.AddWithValue("@idExpendio", oVentaE.IdExpendio);
                            cmd.Parameters.AddWithValue("@idCorte", linea.Corte.idCorte);
                            cmd.Parameters.AddWithValue("@pesoBalanza", linea.PesoBalanza);
                            cmd.Parameters.AddWithValue("@cantKg", Math.Round(linea.CantKg, 3));
                            cmd.Parameters.AddWithValue("@precioKg", Math.Round(linea.PrecioKg, 2));
                            object idLinea = cmd.ExecuteScalar();
                            if (idLinea != null && idLinea != DBNull.Value)
                                guardarTaraLinea("LineaExpendio", "idLineaExpendio", Convert.ToInt32(idLinea), linea.TaraKg, con, tx);
                        }
                    }

                    tx.Commit();
                    return true;
                }
                catch
                {
                    tx.Rollback();
                    throw;
                }
            }
        }

        public Entidades.LineaVenta agregarLineaExprendio(Entidades.LineaVenta oLineaE)
        {
            object scalar = Db.Scalar(
                _empresa,
                "agregarLineaExpendio",
                CommandType.StoredProcedure,
                p =>
                {
                    p.AddWithValue("@idExpendio", oLineaE.Venta.IdVenta);
                    p.AddWithValue("@idCorte", oLineaE.Corte.idCorte);
                    p.AddWithValue("@pesoBalanza", oLineaE.PesoBalanza);
                    p.AddWithValue("@cantKg", Math.Round(oLineaE.CantKg, 3));
                    p.AddWithValue("@precioKg", Math.Round(oLineaE.PrecioKg, 2));
                }
            );

            oLineaE.IdLineaVenta = (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
            guardarTaraLinea("LineaExpendio", "idLineaExpendio", oLineaE.IdLineaVenta, oLineaE.TaraKg);
            return oLineaE;
        }

        public void asignarVentaEnExpendio(int idVenta, int idExpendio, Contratos.IUnitOfWork unitOfWork = null)
        {
            const string sql = "UPDATE Expendios SET idVenta = @idVenta WHERE idExpendio = @idExpendio;";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@idVenta", idVenta);
                    p.AddWithValue("@idExpendio", idExpendio);
                }
            );
        }

        public DataTable obtenerUltimosExpendios(int ultimosMinutos, int idSucursal)
        {
            DateTime fechaDesde = DateTime.Now.AddMinutes(-ultimosMinutos);

            const string sql = @"
                SELECT fechaExpendio,
                       e.idExpendio,
                       identificacionExpendio,
                       sector,
                       c.codigo,
                       c.corte,
                       le.cantKg,
                       le.precioKg,
                       (le.cantKg * le.precioKg) AS total,
                       idVenta,
                       u.nombre AS vendedor,
                       e.observaciones
                FROM dbo.Expendios e
                INNER JOIN dbo.LineaExpendio le ON e.idExpendio = le.idExpendio
                INNER JOIN dbo.Corte c ON le.idCorte = c.idCorte
                INNER JOIN dbo.Usuarios u ON e.idVendedor = u.id
                WHERE fechaExpendio > @fechaDesde AND e.idSucursal = @idSucursal
                ORDER BY fechaExpendio;";

            return Db.DataTable(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@fechaDesde", fechaDesde);
                    p.AddWithValue("@idSucursal", idSucursal);
                }
            );
        }

        // Agregado 2026-09-04 para los filtros avanzados del modal de expendios de POS en WebCore
        // (ver docs/10-migracion-aspnet-core/PLAN-POS-UI.md, batch 5). NO reemplaza a
        // obtenerUltimosExpendios (Web clasico sigue usando esa) -- metodo nuevo, aditivo, para no
        // tocar una firma que ya consume produccion. Diferencias reales: fechaHasta opcional,
        // idSucursal=0 trae TODAS las sucursales (idSucursal>0 filtra una puntual, sea o no la del
        // usuario logueado -- carga cross-sucursal autorizada explicitamente por el usuario, ver
        // docs/DECISIONS.md), y devuelve el nombre de sucursal por fila para la columna nueva.
        public DataTable obtenerExpendiosAvanzado(DateTime fechaDesde, DateTime? fechaHasta, int idSucursal)
        {
            const string sql = @"
                SELECT e.fechaExpendio,
                       e.idExpendio,
                       identificacionExpendio,
                       sector,
                       c.codigo,
                       c.corte,
                       le.cantKg,
                       le.precioKg,
                       (le.cantKg * le.precioKg) AS total,
                       idVenta,
                       u.nombre AS vendedor,
                       e.observaciones,
                       e.idSucursal,
                       s.sucursal AS sucursalNombre
                FROM dbo.Expendios e
                INNER JOIN dbo.LineaExpendio le ON e.idExpendio = le.idExpendio
                INNER JOIN dbo.Corte c ON le.idCorte = c.idCorte
                INNER JOIN dbo.Usuarios u ON e.idVendedor = u.id
                INNER JOIN dbo.Sucursal s ON e.idSucursal = s.idSucursal
                WHERE e.fechaExpendio >= @fechaDesde
                  AND (@fechaHasta IS NULL OR e.fechaExpendio <= @fechaHasta)
                  AND (@idSucursal = 0 OR e.idSucursal = @idSucursal)
                ORDER BY e.fechaExpendio;";

            return Db.DataTable(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@fechaDesde", fechaDesde);
                    p.AddWithValue("@fechaHasta", (object)fechaHasta ?? DBNull.Value);
                    p.AddWithValue("@idSucursal", idSucursal);
                }
            );
        }

        public DataTable obtenerExpendiosPorUsuario(int idSucursal, int idVendedor, int top = 100, DateTime? fechaDesde = null, DateTime? fechaHasta = null)
        {
            const string sql = @"
                SELECT TOP (@top)
                       e.fechaExpendio,
                       e.idExpendio,
                       e.identificacionExpendio,
                       e.sector,
                       e.cantItems,
                       e.importe,
                       e.idVenta,
                       u.nombre AS vendedor,
                       ISNULL(SUM(le.cantKg), 0) AS totalKg
                FROM dbo.Expendios e
                INNER JOIN dbo.Usuarios u ON e.idVendedor = u.id
                LEFT JOIN dbo.LineaExpendio le ON e.idExpendio = le.idExpendio
                WHERE e.idSucursal = @idSucursal
                  AND e.idVendedor = @idVendedor
                  AND (@fechaDesde IS NULL OR CONVERT(date, e.fechaExpendio) >= @fechaDesde)
                  AND (@fechaHasta IS NULL OR CONVERT(date, e.fechaExpendio) <= @fechaHasta)
                GROUP BY e.fechaExpendio,
                         e.idExpendio,
                         e.identificacionExpendio,
                         e.sector,
                         e.cantItems,
                         e.importe,
                         e.idVenta,
                         u.nombre
                ORDER BY e.fechaExpendio DESC, e.idExpendio DESC;";

            return Db.DataTable(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@top", top <= 0 ? 100 : top);
                    p.AddWithValue("@idSucursal", idSucursal);
                    p.AddWithValue("@idVendedor", idVendedor);
                    p.AddWithValue("@fechaDesde", fechaDesde.HasValue ? (object)fechaDesde.Value.Date : DBNull.Value);
                    p.AddWithValue("@fechaHasta", fechaHasta.HasValue ? (object)fechaHasta.Value.Date : DBNull.Value);
                }
            );
        }

        public DataTable obtenerExpendiosEmpresa(int top = 300, DateTime? fechaDesde = null, DateTime? fechaHasta = null)
        {
            const string sql = @"
                SELECT TOP (@top)
                       e.fechaExpendio,
                       e.idExpendio,
                       e.identificacionExpendio,
                       e.sector,
                       e.cantItems,
                       e.importe,
                       e.idVenta,
                       e.idSucursal,
                       e.idVendedor,
                       u.nombre AS vendedor,
                       s.sucursal AS sucursal,
                       ISNULL(SUM(le.cantKg), 0) AS totalKg
                FROM dbo.Expendios e
                INNER JOIN dbo.Usuarios u ON e.idVendedor = u.id
                LEFT JOIN dbo.Sucursal s ON e.idSucursal = s.idSucursal
                LEFT JOIN dbo.LineaExpendio le ON e.idExpendio = le.idExpendio
                WHERE e.idEmpresa = @idEmpresa
                  AND (@fechaDesde IS NULL OR e.fechaExpendio >= @fechaDesde)
                  AND (@fechaHasta IS NULL OR e.fechaExpendio <= @fechaHasta)
                GROUP BY e.fechaExpendio,
                         e.idExpendio,
                         e.identificacionExpendio,
                         e.sector,
                         e.cantItems,
                         e.importe,
                         e.idVenta,
                         e.idSucursal,
                         e.idVendedor,
                         u.nombre,
                         s.sucursal
                ORDER BY e.fechaExpendio DESC, e.idExpendio DESC;";

            return Db.DataTable(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@top", top <= 0 ? 300 : top);
                    p.AddWithValue("@idEmpresa", _empresa.IdEmpresa);
                    p.AddWithValue("@fechaDesde", fechaDesde.HasValue ? (object)fechaDesde.Value : DBNull.Value);
                    p.AddWithValue("@fechaHasta", fechaHasta.HasValue ? (object)fechaHasta.Value : DBNull.Value);
                }
            );
        }

        public DataTable obtenerSectores()
        {
            const string sql = "SELECT sector FROM Sectores;";
            return Db.DataTable(_empresa, sql, CommandType.Text);
        }

        public bool existeSector(string sector, string sectorActual = "")
        {
            const string sql = @"
                SELECT COUNT(1)
                FROM Sectores
                WHERE UPPER(LTRIM(RTRIM(sector))) = UPPER(LTRIM(RTRIM(@sector)))
                  AND (@sectorActual = '' OR UPPER(LTRIM(RTRIM(sector))) <> UPPER(LTRIM(RTRIM(@sectorActual))));";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p =>
                {
                    p.AddWithValue("@sector", sector ?? "");
                    p.AddWithValue("@sectorActual", sectorActual ?? "");
                }
            );

            return scalar != null && scalar != DBNull.Value && Convert.ToInt32(scalar) > 0;
        }

        public void agregarSector(string sector)
        {
            const string sql = "INSERT INTO Sectores (sector) VALUES (@sector);";

            Db.NonQuery(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@sector", sector ?? "")
            );
        }

        public void modificarSector(string sectorActual, string sectorNuevo)
        {
            using (SqlConnection con = Db.Open(_empresa))
            using (SqlTransaction tx = con.BeginTransaction())
            {
                try
                {
                    using (SqlCommand cmd = new SqlCommand("UPDATE Sectores SET sector = @sectorNuevo WHERE sector = @sectorActual;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@sectorNuevo", sectorNuevo ?? "");
                        cmd.Parameters.AddWithValue("@sectorActual", sectorActual ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    using (SqlCommand cmd = new SqlCommand("UPDATE Expendios SET sector = @sectorNuevo WHERE sector = @sectorActual;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@sectorNuevo", sectorNuevo ?? "");
                        cmd.Parameters.AddWithValue("@sectorActual", sectorActual ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    using (SqlCommand cmd = new SqlCommand("UPDATE Licencias SET sector = @sectorNuevo WHERE sector = @sectorActual;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@sectorNuevo", sectorNuevo ?? "");
                        cmd.Parameters.AddWithValue("@sectorActual", sectorActual ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    tx.Commit();
                }
                catch
                {
                    tx.Rollback();
                    throw;
                }
            }
        }

        public bool sectorEstaEnUso(string sector)
        {
            const string sql = "SELECT COUNT(1) FROM Expendios WHERE sector = @sector;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@sector", sector ?? "")
            );

            return scalar != null && scalar != DBNull.Value && Convert.ToInt32(scalar) > 0;
        }

        public void eliminarSector(string sector)
        {
            using (SqlConnection con = Db.Open(_empresa))
            using (SqlTransaction tx = con.BeginTransaction())
            {
                try
                {
                    using (SqlCommand cmd = new SqlCommand("DELETE FROM Sectores WHERE sector = @sector;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@sector", sector ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    using (SqlCommand cmd = new SqlCommand("UPDATE Licencias SET sector = '' WHERE sector = @sector;", con, tx))
                    {
                        cmd.CommandType = CommandType.Text;
                        cmd.Parameters.AddWithValue("@sector", sector ?? "");
                        cmd.ExecuteNonQuery();
                    }

                    tx.Commit();
                }
                catch
                {
                    tx.Rollback();
                    throw;
                }
            }
        }

        public string getUltimoSectorSelect(string serialCPU)
        {
            const string sql = "SELECT sector FROM Licencias WHERE nroLicencia = @nroLicencia;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@nroLicencia", serialCPU ?? "")
            );

            return (scalar == null || scalar == DBNull.Value) ? "" : scalar.ToString().Trim();
        }

        // Remitos (2026-09-26): el numero de remito del expendio solo existe en Postgres
        // (expendios.nroremito). En SQL Server no hay columna ni SP: sin numeracion automatica y
        // sin persistencia del numero (PENDIENTE documentado en docs/DECISIONS.md).
        public long ultimoCorrelativoRemito(int idSucursal, string prefijo)
        {
            return 0;
        }

        public bool existeNroRemito(int idSucursal, string nroRemito)
        {
            return false;
        }

        public Entidades.Venta getExpedioById(int idExpendio)
        {
            const string sql = "SELECT * FROM Expendios WHERE idExpendio = @idExpendio;";

            var list = Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr =>
                {
                    var oExpendioE = new Entidades.Venta
                    {
                        IdExpendio = Convert.ToInt32(dr["idExpendio"]),
                        IdVenta = int.TryParse(dr["idVenta"]?.ToString(), out int idv) ? idv : 0,
                        FechaVenta = Convert.ToDateTime(dr["fechaExpendio"]),
                        IdentificacionExpendio = Convert.ToString(dr["identificacionExpendio"]),
                        Sector = Convert.ToString(dr["sector"]),
                        CantItems = Convert.ToString(dr["cantItems"]),
                        TotalImporte = dr["importe"] == DBNull.Value ? 0f : Convert.ToSingle(dr["importe"]),
                        Observaciones = dr["observaciones"] == DBNull.Value ? "" : Convert.ToString(dr["observaciones"])
                    };

                    var oUsuarioD = new Usuario(_empresa);
                    oExpendioE.Vendedor = oUsuarioD.getUsuarioById(Convert.ToInt32(dr["idVendedor"]));

                    var oSucursalD = new Sucursal(_empresa);
                    oExpendioE.Sucursal = oSucursalD.findById(Convert.ToInt32(dr["idSucursal"]));

                    // Carga de líneas (usa conexiones propias, OK)
                    oExpendioE.LineasVenta = obtenerLineasExpendio(oExpendioE.IdExpendio);

                    return oExpendioE;
                },
                p => p.AddWithValue("@idExpendio", idExpendio)
            );

            return list.Count > 0 ? list[0] : null;
        }

        public List<Entidades.LineaVenta> obtenerLineasExpendio(int idExpendio)
        {
            var oCorteD = new Datos.Corte(_empresa, _param);

            const string sql = "SELECT * FROM LineaExpendio WHERE idExpendio = @idExpendio;";

            return Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr =>
                {
                    return new Entidades.LineaVenta
                    {
                        IdLineaVenta = Convert.ToInt32(dr["idLineaExpendio"]),
                        Corte = oCorteD.findCorteById(Convert.ToInt32(dr["idCorte"]), false),
                        CantKg = dr["cantKg"] == DBNull.Value ? 0 : Convert.ToSingle(dr["cantKg"]),
                        PrecioKg = dr["precioKg"] == DBNull.Value ? 0 : Convert.ToSingle(dr["precioKg"]),
                        PesoBalanza = dr["pesoBalanza"] != DBNull.Value && Convert.ToBoolean(dr["pesoBalanza"]),
                        TaraKg = leerTaraKg(dr)
                    };
                },
                p => p.AddWithValue("@idExpendio", idExpendio)
            );
        }

        #endregion

        #region FACTURA ELECTRONICA

        public int esVentaSinFacturar(int idVenta, bool esNotaCredito, bool ignorarPrueba = false)
        {
            string validarComprobantes = esNotaCredito
                ? $"(codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoA_Afip} OR codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoB_Afip} OR codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoC_Afip})"
                : $"(codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaA_Afip} OR codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaB_Afip} OR codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaC_Afip})";

            string sql = $@"
                SELECT TOP(1) id
                FROM FacturaElectronica
                WHERE idVenta = @idVenta
                  AND CAE IS NOT NULL
                  AND {validarComprobantes}
                ORDER BY id DESC;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@idVenta", idVenta)
            );

            return (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
        }

        public int existeFacturaElect(int idVenta, bool ignorarPrueba = false)
        {
            string sql = $@"
                SELECT TOP 1 id
                FROM FacturaElectronica
                WHERE CAE <> ''
                  AND idVenta = @idVenta
                  AND (
                        codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaA_Afip}
                     OR codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaB_Afip}
                     OR codTipoCbteAfip = {Entidades.FacturaElectronica.codFacturaC_Afip}
                  )
                ORDER BY id DESC;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@idVenta", idVenta)
            );

            return (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
        }

        public int existeNotaCreditoElect(int idVenta, bool ignorarPrueba = false)
        {
            string sql = $@"
                SELECT TOP 1 id
                FROM FacturaElectronica
                WHERE CAE <> ''
                  AND idVenta = @idVenta
                  AND (
                        codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoA_Afip}
                     OR codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoB_Afip}
                     OR codTipoCbteAfip = {Entidades.FacturaElectronica.codNotaCreditoC_Afip}
                  )
                ORDER BY id DESC;";

            object scalar = Db.Scalar(
                _empresa,
                sql,
                CommandType.Text,
                p => p.AddWithValue("@idVenta", idVenta)
            );

            return (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
        }

        public void addOrEditFactuElec(Entidades.FacturaElectronica oFacturaElectronicaE)
        {
            // Mantengo la idea de hacer todo con la MISMA conexión
            using (SqlConnection con = Db.Open(_empresa))
            {
                // Cabecera
                using (SqlCommand cmd = new SqlCommand("addOrEditFacturaElectronica", con))
                {
                    cmd.CommandType = CommandType.StoredProcedure;
                    cmd.CommandTimeout = Conexion.timeOut;

                    cmd.Parameters.AddWithValue("@id", oFacturaElectronicaE.Id);
                    cmd.Parameters.AddWithValue("@ptoVtaAfip", oFacturaElectronicaE.PtoVtaAfip);
                    cmd.Parameters.AddWithValue("@fechaEmisionAfip",
                        oFacturaElectronicaE.FechaEmisionAfip < DateTime.Today.AddYears(-100) ? (object)DBNull.Value : (object)oFacturaElectronicaE.FechaEmisionAfip);
                    cmd.Parameters.AddWithValue("@descTipoCbteAfip", oFacturaElectronicaE.DescTipoCbteAfip ?? "");
                    cmd.Parameters.AddWithValue("@codTipoCbteAfip", oFacturaElectronicaE.CodTipoCbteAfip);
                    cmd.Parameters.AddWithValue("@nroCbteAfip", oFacturaElectronicaE.NroCbteAfip ?? "");
                    cmd.Parameters.AddWithValue("@tipoDocAfip", oFacturaElectronicaE.TipoDocAfip ?? "");
                    cmd.Parameters.AddWithValue("@nroDocAfip", oFacturaElectronicaE.NroDocAfip ?? "");
                    cmd.Parameters.AddWithValue("@razonSocialAFIP", oFacturaElectronicaE.RazonSocialAFIP ?? "");
                    cmd.Parameters.AddWithValue("@condicionIvaAFIP", oFacturaElectronicaE.CondicionIvaAFIP ?? "");
                    cmd.Parameters.AddWithValue("@domicilioAFIP", oFacturaElectronicaE.DomicilioAFIP ?? "");
                    cmd.Parameters.AddWithValue("@condicionVenta", oFacturaElectronicaE.CondicionVenta ?? "");
                    cmd.Parameters.AddWithValue("@formaPago", oFacturaElectronicaE.FormaPago ?? "");
                    cmd.Parameters.AddWithValue("@CAE", oFacturaElectronicaE.CAE1 ?? "");
                    cmd.Parameters.AddWithValue("@fecVtoCAE", oFacturaElectronicaE.FecVtoCAE ?? "");
                    cmd.Parameters.AddWithValue("@importeNetoGravado", oFacturaElectronicaE.ImporteNetoGravado);
                    cmd.Parameters.AddWithValue("@iva", oFacturaElectronicaE.Iva);
                    cmd.Parameters.AddWithValue("@importeTotal", oFacturaElectronicaE.ImporteTotal);
                    cmd.Parameters.AddWithValue("@PorcentajeFacturacion", oFacturaElectronicaE.PorcentajeFacturacion);
                    cmd.Parameters.AddWithValue("@descItemUnitario", oFacturaElectronicaE.DescItemUnitario ?? "");
                    cmd.Parameters.AddWithValue("@observaciones", oFacturaElectronicaE.Observaciones ?? "");
                    cmd.Parameters.AddWithValue("@idVenta", oFacturaElectronicaE.IdVenta);
                    cmd.Parameters.AddWithValue("@error", oFacturaElectronicaE.Error);
                    cmd.Parameters.AddWithValue("@mensajeError", oFacturaElectronicaE.MensajeError ?? "");
                    cmd.Parameters.AddWithValue("@fechaError",
                        (oFacturaElectronicaE.FechaError == null || oFacturaElectronicaE.FechaError < DateTime.Today.AddYears(-100))
                            ? (object)DBNull.Value
                            : (object)oFacturaElectronicaE.FechaError);

                    object scalar = cmd.ExecuteScalar();
                    oFacturaElectronicaE.Id = (scalar == null || scalar == DBNull.Value) ? 0 : Convert.ToInt32(scalar);
                }

                // Alicuotas IVA
                if (oFacturaElectronicaE.ListaAlicuota != null && oFacturaElectronicaE.ListaAlicuota.Count > 0)
                {
                    const string sqlAlic = @"
                        INSERT INTO AlicuotaIvaPorFactura (idFacturaElectronica, idIva, baseImponible, importe)
                        VALUES (@idFacturaElectronica, @idIva, @baseImponible, @importe);";

                    using (SqlCommand cmdA = new SqlCommand(sqlAlic, con))
                    {
                        cmdA.CommandType = CommandType.Text;
                        cmdA.CommandTimeout = Conexion.timeOut;

                        foreach (Entidades.AlicuotaIva a in oFacturaElectronicaE.ListaAlicuota)
                        {
                            cmdA.Parameters.Clear();
                            cmdA.Parameters.Add("@idFacturaElectronica", SqlDbType.Int).Value = oFacturaElectronicaE.Id;
                            cmdA.Parameters.Add("@idIva", SqlDbType.Int).Value = a.IdIva;
                            cmdA.Parameters.Add("@baseImponible", SqlDbType.Float).Value = a.BaseImponible;
                            cmdA.Parameters.Add("@importe", SqlDbType.Float).Value = a.Importe;

                            cmdA.ExecuteNonQuery();
                        }
                    }
                }
            }
        }

        public Entidades.FacturaElectronica getFactuElecById(int idFactuElec)
        {
            const string sql = "SELECT * FROM FacturaElectronica WHERE id = @id;";

            var list = Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr =>
                {
                    return new Entidades.FacturaElectronica
                    {
                        Id = Convert.ToInt32(dr["id"]),
                        PtoVtaAfip = Convert.ToString(dr["ptoVtaAfip"]),
                        FechaEmisionAfip = dr["fechaEmisionAfip"] == DBNull.Value ? null : (DateTime?)dr["fechaEmisionAfip"],
                        DescTipoCbteAfip = Convert.ToString(dr["descTipoCbteAfip"]),
                        CodTipoCbteAfip = dr["codTipoCbteAfip"] == DBNull.Value ? 0 : Convert.ToInt32(dr["codTipoCbteAfip"]),
                        NroCbteAfip = Convert.ToString(dr["nroCbteAfip"]),
                        TipoDocAfip = Convert.ToString(dr["tipoDocAfip"]),
                        NroDocAfip = Convert.ToString(dr["NroDocAfip"]),
                        RazonSocialAFIP = Convert.ToString(dr["razonSocialAFIP"]),
                        CondicionIvaAFIP = Convert.ToString(dr["condicionIvaAFIP"]),
                        DomicilioAFIP = Convert.ToString(dr["domicilioAFIP"]),
                        CondicionVenta = Convert.ToString(dr["condicionVenta"]),
                        FormaPago = Convert.ToString(dr["formaPago"]),
                        CAE1 = Convert.ToString(dr["CAE"]),
                        FecVtoCAE = Convert.ToString(dr["fecVtoCAE"]),
                        ImporteNetoGravado = string.IsNullOrEmpty(dr["importeNetoGravado"]?.ToString()) ? 0 : Convert.ToSingle(dr["importeNetoGravado"]),
                        Iva = string.IsNullOrEmpty(dr["iva"]?.ToString()) ? 0 : Convert.ToSingle(dr["iva"]),
                        ImporteTotal = string.IsNullOrEmpty(dr["importeTotal"]?.ToString()) ? 0 : Convert.ToSingle(dr["importeTotal"]),
                        PorcentajeFacturacion = string.IsNullOrEmpty(dr["porcentajeFacturacion"]?.ToString()) ? 100 : Convert.ToSingle(dr["porcentajeFacturacion"]),
                        DescItemUnitario = Convert.ToString(dr["descItemUnitario"]),
                        Observaciones = ColumnaExiste(dr, "observaciones") ? Convert.ToString(dr["observaciones"]) : "",
                        IdVenta = dr["idVenta"] == DBNull.Value ? 0 : Convert.ToInt32(dr["idVenta"]),
                        Error = dr["error"] != DBNull.Value && Convert.ToBoolean(dr["error"]),
                        MensajeError = Convert.ToString(dr["mensajeError"]),
                        FechaError = dr["fechaError"] == DBNull.Value ? null : (DateTime?)dr["fechaError"]
                    };
                },
                p => p.AddWithValue("@id", idFactuElec)
            );

            if (list.Count == 0) return null;

            var fact = list[0];

            // Relacionados (sin reader abierto)
            fact.ListaAlicuota = getAlicuotaIvaFactura(fact.Id);
            fact.Venta = getVentaById(fact.IdVenta);

            return fact;
        }

        private Entidades.FacturaElectronica MapFacturaCompleta(SqlDataReader dr)
        {
            var factura = new Entidades.FacturaElectronica
            {
                Id = Convert.ToInt32(dr["id"]),
                PtoVtaAfip = Convert.ToString(dr["ptoVtaAfip"]),
                FechaEmisionAfip = dr["fechaEmisionAfip"] == DBNull.Value ? null : (DateTime?)dr["fechaEmisionAfip"],
                DescTipoCbteAfip = Convert.ToString(dr["descTipoCbteAfip"]),
                CodTipoCbteAfip = dr["codTipoCbteAfip"] == DBNull.Value ? 0 : Convert.ToInt32(dr["codTipoCbteAfip"]),
                NroCbteAfip = Convert.ToString(dr["nroCbteAfip"]),
                TipoDocAfip = Convert.ToString(dr["tipoDocAfip"]),
                NroDocAfip = Convert.ToString(dr["nroDocAfip"]),
                RazonSocialAFIP = Convert.ToString(dr["razonSocialAFIP"]),
                CondicionIvaAFIP = Convert.ToString(dr["condicionIvaAFIP"]),
                DomicilioAFIP = Convert.ToString(dr["domicilioAFIP"]),
                CondicionVenta = Convert.ToString(dr["condicionVenta"]),
                FormaPago = Convert.ToString(dr["formaPago"]),
                CAE1 = Convert.ToString(dr["CAE"]),
                FecVtoCAE = Convert.ToString(dr["fecVtoCAE"]),
                ImporteNetoGravado = string.IsNullOrEmpty(dr["importeNetoGravado"]?.ToString()) ? 0 : Convert.ToSingle(dr["importeNetoGravado"]),
                Iva = string.IsNullOrEmpty(dr["iva"]?.ToString()) ? 0 : Convert.ToSingle(dr["iva"]),
                ImporteTotal = string.IsNullOrEmpty(dr["importeTotal"]?.ToString()) ? 0 : Convert.ToSingle(dr["importeTotal"]),
                PorcentajeFacturacion = string.IsNullOrEmpty(dr["porcentajeFacturacion"]?.ToString()) ? 100 : Convert.ToSingle(dr["porcentajeFacturacion"]),
                DescItemUnitario = Convert.ToString(dr["descItemUnitario"]),
                Observaciones = ColumnaExiste(dr, "observaciones") ? Convert.ToString(dr["observaciones"]) : "",
                IdVenta = dr["idVenta"] == DBNull.Value ? 0 : Convert.ToInt32(dr["idVenta"]),
                Error = dr["error"] != DBNull.Value && Convert.ToBoolean(dr["error"]),
                MensajeError = Convert.ToString(dr["mensajeError"]),
                FechaError = dr["fechaError"] == DBNull.Value ? null : (DateTime?)dr["fechaError"]
            };

            var venta = MapVenta(dr, false);
            if (string.IsNullOrWhiteSpace(factura.FormaPago))
                factura.FormaPago = venta.FormaPago;

            factura.Venta = venta;
            return factura;
        }

        // Arma la clausula WHERE de filtros de Facturas (fecha/sucursal/cliente/vendedor/forma de
        // pago/tipo de comprobante) como texto SQL parametrizado -- compartida entre
        // BuscarFacturasPagina (trae filas) y ObtenerFacturasResumen (cuenta/suma el total del
        // filtro completo, sin paginar), para que las dos consultas filtren exactamente igual.
        // Los IN(...) de formasPago/codigosComprobante se arman con placeholders numerados
        // (@fp0, @fp1, ...) igual que Datos.CatalogoGlobalProducto.ObtenerCatalogoGlobalPaginaPorIds,
        // nunca concatenando los valores directo en el SQL.
        private static string ConstruirWhereFacturas(List<string> formasPago, List<int> codigosComprobante, Entidades.RestriccionCtaCteReservada restriccion = null, List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            // Filtro EXACTO por ID (selector multi-seleccion de Cliente / Vendedor), mismo patron de
            // placeholders numerados (@ic0.. / @iv0..) que formas de pago y comprobantes.
            string whereIdsCliente = ConstruirInIds("v.idPersona", "ic", idsCliente);
            string whereIdsVendedor = ConstruirInIds("v.idVendedor", "iv", idsVendedor);

            string whereFormaPago = "1 = 1";
            if (formasPago != null && formasPago.Count > 0)
            {
                var placeholders = new StringBuilder();
                for (int i = 0; i < formasPago.Count; i++)
                {
                    if (i > 0) placeholders.Append(", ");
                    placeholders.Append("@fp").Append(i);
                }
                whereFormaPago = "ISNULL(NULLIF(f.formaPago, ''), v.formaPago) IN (" + placeholders + ")";
            }

            string whereComprobante = "1 = 1";
            if (codigosComprobante != null && codigosComprobante.Count > 0)
            {
                var placeholders = new StringBuilder();
                for (int i = 0; i < codigosComprobante.Count; i++)
                {
                    if (i > 0) placeholders.Append(", ");
                    placeholders.Append("@cc").Append(i);
                }
                whereComprobante = "f.codTipoCbteAfip IN (" + placeholders + ")";
            }

            // Cuenta corriente reservada: un usuario restringido no ve las facturas de ventas de
            // personas reservadas, salvo las que cargo el mismo desde la apertura de su caja.
            string whereReservada = restriccion == null
                ? "1 = 1"
                : "(ISNULL(p.ctaCteReservada, 0) = 0 OR (ISNULL(v.idVendedor, 0) = @rIdUsuario AND CASE WHEN v.creado >= @rDesde THEN 1 ELSE 0 END = 1))";

            return $@"
                ISNULL(f.CAE, '') <> ''
                AND ({whereReservada})
                AND f.fechaEmisionAfip >= @fechaDesde
                AND f.fechaEmisionAfip < @fechaHastaMas1
                AND (@idSucursal = -1 OR v.idSucursal = @idSucursal)
                AND (@cliente = '' OR p.razonSocial LIKE @clienteBuscar OR p.identificacion LIKE @clienteBuscar OR f.razonSocialAFIP LIKE @clienteBuscar OR f.nroDocAfip LIKE @clienteBuscar)
                AND (@vendedor = '' OR u.nombre LIKE @vendedorBuscar)
                AND ({whereIdsCliente})
                AND ({whereIdsVendedor})
                AND ({whereFormaPago})
                AND ({whereComprobante})";
        }

        // "col IN (@pref0, @pref1, ...)" para una lista de IDs, o "1 = 1" si no hay (sin filtro).
        // Los IDs viajan como parametros numerados, nunca concatenados al SQL.
        private static string ConstruirInIds(string columna, string prefijo, List<int> ids)
        {
            if (ids == null || ids.Count == 0) return "1 = 1";

            var placeholders = new StringBuilder();
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) placeholders.Append(", ");
                placeholders.Append("@").Append(prefijo).Append(i);
            }

            return columna + " IN (" + placeholders + ")";
        }

        private static void AgregarParametrosFacturas(
            SqlParameterCollection p,
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor,
            List<string> formasPago, List<int> codigosComprobante,
            Entidades.RestriccionCtaCteReservada restriccion = null,
            List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            if (restriccion != null)
            {
                p.Add("@rIdUsuario", SqlDbType.Int).Value = restriccion.IdUsuario;
                p.Add("@rDesde", SqlDbType.DateTime).Value = restriccion.Desde;
            }

            string clienteLimpio = (cliente ?? "").Trim();
            string vendedorLimpio = (vendedor ?? "").Trim();

            p.Add("@fechaDesde", SqlDbType.DateTime).Value = fechaDesde;
            p.Add("@fechaHastaMas1", SqlDbType.DateTime).Value = fechaHasta.AddDays(1);
            p.Add("@idSucursal", SqlDbType.Int).Value = idSucursal;
            p.Add("@cliente", SqlDbType.NVarChar, 200).Value = clienteLimpio;
            p.Add("@clienteBuscar", SqlDbType.NVarChar, 210).Value = "%" + clienteLimpio + "%";
            p.Add("@vendedor", SqlDbType.NVarChar, 200).Value = vendedorLimpio;
            p.Add("@vendedorBuscar", SqlDbType.NVarChar, 210).Value = "%" + vendedorLimpio + "%";

            if (formasPago != null)
                for (int i = 0; i < formasPago.Count; i++)
                    p.Add("@fp" + i, SqlDbType.NVarChar, 50).Value = formasPago[i];

            if (codigosComprobante != null)
                for (int i = 0; i < codigosComprobante.Count; i++)
                    p.Add("@cc" + i, SqlDbType.Int).Value = codigosComprobante[i];

            if (idsCliente != null)
                for (int i = 0; i < idsCliente.Count; i++)
                    p.Add("@ic" + i, SqlDbType.Int).Value = idsCliente[i];

            if (idsVendedor != null)
                for (int i = 0; i < idsVendedor.Count; i++)
                    p.Add("@iv" + i, SqlDbType.Int).Value = idsVendedor[i];
        }

        // Trae una pagina de facturas ya filtradas por fecha/sucursal/cliente/vendedor/forma de
        // pago/tipo de comprobante, en vez de traer todo el rango de una (ver docs/DECISIONS.md,
        // entrada sobre paginacion de Facturas). Mismo patron de paginacion que
        // Datos.CatalogoGlobalProducto.ObtenerCatalogoGlobalPagina: CTE con ROW_NUMBER() OVER(...),
        // "cantidadExtra" filas de mas para que el caller detecte "hay mas pagina" sin un COUNT aparte.
        public List<Entidades.FacturaElectronica> BuscarFacturasPagina(
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor, List<string> formasPago, List<int> codigosComprobante,
            int pagina, int cantidad, int cantidadExtra, string entorno = null,
            Entidades.RestriccionCtaCteReservada restriccion = null,
            List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            // entorno (Produccion/Pruebas) se ignora en SQL Server: no existe la columna esprueba, todas
            // las facturas son de produccion (ver docs/DECISIONS.md, 2026-09-24).
            pagina = pagina < 1 ? 1 : pagina;
            cantidad = cantidad < 1 ? 1 : cantidad;
            cantidadExtra = cantidadExtra < 0 ? 0 : cantidadExtra;
            int desdeFila = (int)Math.Min(((long)(pagina - 1) * cantidad) + 1, int.MaxValue);
            int hastaFila = (int)Math.Min((long)desdeFila + cantidad + cantidadExtra - 1, int.MaxValue);

            string where = ConstruirWhereFacturas(formasPago, codigosComprobante, restriccion, idsCliente, idsVendedor);

            string sql = $@"
                ;WITH FacturasFiltradas AS
                (
                    SELECT
                        f.*,
                        -- v.idVenta y v.observaciones NO se listan aca: FacturaElectronica ya
                        -- tiene columnas con esos mismos nombres (f.* las trae), y un CTE, a
                        -- diferencia de un SELECT plano, no admite nombres de columna duplicados.
                        -- El comportamiento de lectura no cambia: el mapeo por nombre de columna
                        -- ya resolvia contra la primera coincidencia (f.*, que viene antes en la
                        -- lista), asi que sacar el duplicado no altera que dato termina leyendo
                        -- MapFacturaCompleta -- mismo valor que devolvia la query original.
                        v.fechaVenta,
                        v.turno,
                        v.diaFestivo,
                        v.nroRemito,
                        v.estado,
                        v.enCtaCte,
                        v.cuit,
                        v.email,
                        v.formaPago AS ventaFormaPago,
                        v.tipoComprobante,
                        v.creado AS ventaCreado,
                        v.actualizado AS ventaActualizado,
                        v.pagoMixtoEfectivo,
                        v.idVendedor,
                        v.idSucursal,
                        v.idPersona,
                        ISNULL(lv.totalImporteCalculado, 0) AS totalImporteCalculado,
                        ISNULL(lv.cantItemsCalculado, 0) AS cantItemsCalculado,
                        u.nombre AS vendedorNombre,
                        u.usuario AS vendedorUsuario,
                        u.email AS vendedorEmail,
                        u.idEmpresa AS vendedorIdEmpresa,
                        s.sucursal AS sucursalNombre,
                        s.idEmpresa AS sucursalIdEmpresa,
                        s.codPuntoVentaAfip AS sucursalCodPuntoVentaAfip,
                        s.direccion AS sucursalDireccion,
                        s.localidad AS sucursalLocalidad,
                        s.provincia AS sucursalProvincia,
                        s.pais AS sucursalPais,
                        p.razonSocial AS personaRazonSocial,
                        p.identificacion AS personaIdentificacion,
                        p.idIva AS personaIdIva,
                        i.iva AS personaIva,
                        p.cuit AS personaCuit,
                        p.telefono AS personaTelefono,
                        p.domicilio AS personaDomicilio,
                        p.ciudad AS personaCiudad,
                        p.ctaCte AS personaCtaCte,
                        p.bonificacion AS personaBonificacion,
                        ROW_NUMBER() OVER (ORDER BY f.fechaEmisionAfip DESC, f.id DESC) AS fila
                    FROM FacturaElectronica f
                    INNER JOIN Ventas v ON v.idVenta = f.idVenta
                    LEFT JOIN Usuarios u ON u.id = v.idVendedor
                    LEFT JOIN Sucursal s ON s.idSucursal = v.idSucursal
                    LEFT JOIN Personas p ON p.idPersona = v.idPersona
                    LEFT JOIN Iva i ON i.id = p.idIva
                    LEFT JOIN (
                        SELECT
                            idVenta,
                            SUM(cantKg * precioKg) AS totalImporteCalculado,
                            COUNT(*) AS cantItemsCalculado
                        FROM dbo.LineaVenta
                        GROUP BY idVenta
                    ) lv ON lv.idVenta = v.idVenta
                    WHERE {where}
                )
                SELECT *
                FROM FacturasFiltradas
                WHERE fila BETWEEN @desdeFila AND @hastaFila
                ORDER BY fila ASC;";

            return Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                MapFacturaCompleta,
                p =>
                {
                    AgregarParametrosFacturas(p, fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, codigosComprobante, restriccion, idsCliente, idsVendedor);
                    p.Add("@desdeFila", SqlDbType.Int).Value = desdeFila;
                    p.Add("@hastaFila", SqlDbType.Int).Value = hastaFila;
                }
            );
        }

        // SQL Server no distingue facturas de prueba (sin columna esprueba): nunca hay.
        public bool ExistenFacturasPrueba()
        {
            return false;
        }

        // Cantidad y total ($) del MISMO filtro completo (sin paginar) que BuscarFacturasPagina,
        // para el resumen "Cant./Total" del header -- se pide aparte en vez de sumar solo lo ya
        // cargado en el scroll, que seria el total de la pagina, no el del filtro completo.
        public (int Cantidad, decimal Total) ObtenerFacturasResumen(
            DateTime fechaDesde, DateTime fechaHasta, int idSucursal,
            string cliente, string vendedor, List<string> formasPago, List<int> codigosComprobante,
            string entorno = null, Entidades.RestriccionCtaCteReservada restriccion = null,
            List<int> idsCliente = null, List<int> idsVendedor = null)
        {
            string where = ConstruirWhereFacturas(formasPago, codigosComprobante, restriccion, idsCliente, idsVendedor);

            string sql = $@"
                SELECT
                    COUNT(*) AS Cantidad,
                    ISNULL(SUM(
                        CASE
                            WHEN f.codTipoCbteAfip IN ({Entidades.FacturaElectronica.codNotaCreditoA_Afip}, {Entidades.FacturaElectronica.codNotaCreditoB_Afip}, {Entidades.FacturaElectronica.codNotaCreditoC_Afip})
                            THEN -f.importeTotal
                            ELSE f.importeTotal
                        END
                    ), 0) AS Total
                FROM FacturaElectronica f
                INNER JOIN Ventas v ON v.idVenta = f.idVenta
                LEFT JOIN Usuarios u ON u.id = v.idVendedor
                LEFT JOIN Personas p ON p.idPersona = v.idPersona
                WHERE {where};";

            var filas = Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr => (Cantidad: Convert.ToInt32(dr["Cantidad"]), Total: Convert.ToDecimal(dr["Total"])),
                p => AgregarParametrosFacturas(p, fechaDesde, fechaHasta, idSucursal, cliente, vendedor, formasPago, codigosComprobante, restriccion, idsCliente, idsVendedor)
            );

            return filas.Count > 0 ? filas[0] : (Cantidad: 0, Total: 0m);
        }

        public List<Entidades.AlicuotaIva> getAlicuotaIvaFactura(int idFacturaElectronica)
        {
            const string sql = @"
                SELECT a.idIva, ai.iva, a.baseImponible, a.importe
                FROM dbo.AlicuotaIvaPorFactura a
                INNER JOIN dbo.AlicuotasIva ai ON a.idIva = ai.idIva
                WHERE a.idFacturaElectronica = @idFacturaElectronica;";

            return Db.Reader(
                _empresa,
                sql,
                CommandType.Text,
                dr => new Entidades.AlicuotaIva
                {
                    IdIva = Convert.ToInt32(dr["idIva"]),
                    Iva = dr["iva"] == DBNull.Value ? 0 : Convert.ToSingle(dr["iva"]),
                    BaseImponible = dr["baseImponible"] == DBNull.Value ? 0 : Convert.ToSingle(dr["baseImponible"]),
                    Importe = dr["importe"] == DBNull.Value ? 0 : Convert.ToSingle(dr["importe"])
                },
                p => p.AddWithValue("@idFacturaElectronica", idFacturaElectronica)
            );
        }

        #endregion
    }
}
