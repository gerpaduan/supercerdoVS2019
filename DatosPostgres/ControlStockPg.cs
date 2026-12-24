// Datos del control de stock provisorio (Contratos.IControlStockRepository): qué comparar, el resultado que queda guardado en
// el control y el alta del ajuste que sale de él. El mapa madre/hija usa el
// mismo SQL de preparación que la existencia (CortePg.SqlPrepMapaCorte): si cambia la jerarquía, cambia en un solo lugar.
using System;
using System.Collections.Generic;
using System.Linq;

namespace DatosPostgres
{
    public class ControlStockPg : Contratos.IControlStockRepository
    {
        private static readonly string TipoControl = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.ControlStock);
        private static readonly string TipoAjuste = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.AjusteStock);

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public ControlStockPg(string connectionString, int idEmpresa)
        {
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public DateTime? ObtenerUltimoCierreAntesDe(int idSucursal, DateTime hasta)
        {
            // El join con sucursal deja afuera un id de otra empresa. Las fechas se comparan al minuto, como CierreStockWeb.
            const string sql = @"
                SELECT c.fechacompra
                FROM compras c
                INNER JOIN sucursal s ON s.idsucursal = c.idsucursal AND s.idempresa = @idEmpresa
                WHERE c.tipocompra = 'Cierre Stock' AND COALESCE(c.estado,'') = ''
                  AND c.idsucursal = @idSucursal
                  AND c.fechacompra < date_trunc('minute', @hasta::timestamp)
                ORDER BY c.fechacompra DESC
                LIMIT 1;";

            object fecha = DbPg.Scalar(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("idSucursal", idSucursal);
                p.AddWithValue("hasta", hasta);
            });
            return fecha == null || fecha == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(fecha);
        }

        public List<Entidades.MapaCorteStockVm> ObtenerMapaCorteStock(int idSucursal, ICollection<int> idsCorte)
        {
            const string sqlPrepSucursales = @"
                CREATE TEMP TABLE sucursales ON COMMIT DROP AS (
                    SELECT s.idsucursal, s.sucursal, '1900-01-01'::timestamp AS fechaultimocierre
                    FROM sucursal s
                    WHERE s.idsucursal = @idSucursal AND s.idempresa = @idEmpresa
                )";

            var sentenciasPreparacion = new[]
            {
                sqlPrepSucursales,
                "ANALYZE sucursales",
                CortePg.SqlPrepCorteEfectivoPorSucursal,
                "ANALYZE corteefectivoporsucursal",
                CortePg.SqlPrepMapaCorte
            };

            const string sql = @"
                SELECT idcorteorigen, idcortestock, factor
                FROM mapacorte
                WHERE idcorteorigen = ANY(@idsCorte);";

            return DbPg.ReaderConPreparacion(_connectionString, _idEmpresa, sentenciasPreparacion, sql,
                dr => new Entidades.MapaCorteStockVm
                {
                    IdCorteOrigen = Convert.ToInt32(dr["idcorteorigen"]),
                    IdCorteStock = Convert.ToInt32(dr["idcortestock"]),
                    Factor = Convert.ToDecimal(dr["factor"])
                },
                p =>
                {
                    p.AddWithValue("idSucursal", idSucursal);
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    // 0 = sin filtro de corte de stock (parámetro que espera SqlPrepMapaCorte).
                    p.AddWithValue("idCorte", 0);
                    p.AddWithValue("idsCorte", idsCorte.ToArray());
                });
        }

        public Dictionary<int, decimal> ObtenerKilosAjustados(int idControl)
        {
            // Solo si el ajuste entra en la cuenta del control (misma sucursal y fecha no posterior): un administrador puede
            // haberle cambiado esos datos al ajuste después.
            const string sql = @"
                SELECT l.idcorte, SUM(l.cantkg)::numeric(18,3) AS kilos
                FROM compras a
                INNER JOIN compras c ON c.idcompra = a.idpesajeajustado AND c.tipocompra = @tipoControl
                INNER JOIN corteporcompra l ON l.idcompra = a.idcompra
                WHERE a.tipocompra = @tipoAjuste AND a.idpesajeajustado = @idControl
                  AND a.idsucursal = c.idsucursal AND a.fechacompra <= c.fechacompra
                GROUP BY l.idcorte;";

            return DbPg.Reader(_connectionString, _idEmpresa, sql,
                dr => new { IdCorte = Convert.ToInt32(dr["idcorte"]), Kilos = Convert.ToDecimal(dr["kilos"]) },
                p =>
                {
                    p.AddWithValue("tipoControl", TipoControl);
                    p.AddWithValue("tipoAjuste", TipoAjuste);
                    p.AddWithValue("idControl", idControl);
                }).ToDictionary(x => x.IdCorte, x => x.Kilos);
        }

        public void GuardarResumen(int idControl, DateTime? cierre, decimal? falta, decimal? sobra)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE compras SET controlcierre = @cierre, controlfalta = @falta, controlsobra = @sobra
                WHERE idcompra = @idControl AND tipocompra = @tipoControl;", p =>
            {
                p.AddWithValue("cierre", (object)cierre ?? DBNull.Value);
                p.AddWithValue("falta", (object)falta ?? DBNull.Value);
                p.AddWithValue("sobra", (object)sobra ?? DBNull.Value);
                p.AddWithValue("idControl", idControl);
                p.AddWithValue("tipoControl", TipoControl);
            });
        }

        public List<Entidades.ControlStockResumenVm> ObtenerResumenes(ICollection<int> ids)
        {
            const string sql = @"
                SELECT c.idcompra, c.controlcierre, c.controlfalta, c.controlsobra,
                       (SELECT MAX(a.idcompra) FROM compras a WHERE a.idpesajeajustado = c.idcompra AND a.tipocompra = @tipoAjuste) AS idajuste
                FROM compras c
                WHERE c.idcompra = ANY(@ids) AND c.tipocompra = @tipoControl;";

            return DbPg.Reader(_connectionString, _idEmpresa, sql,
                dr => new Entidades.ControlStockResumenVm
                {
                    IdControl = Convert.ToInt32(dr["idcompra"]),
                    Cierre = dr["controlcierre"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["controlcierre"]),
                    Falta = dr["controlfalta"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["controlfalta"]),
                    Sobra = dr["controlsobra"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["controlsobra"]),
                    IdAjuste = dr["idajuste"] == DBNull.Value ? (int?)null : Convert.ToInt32(dr["idajuste"])
                },
                p =>
                {
                    p.AddWithValue("tipoControl", TipoControl);
                    p.AddWithValue("tipoAjuste", TipoAjuste);
                    p.AddWithValue("ids", ids.ToArray());
                });
        }

        public int CrearAjuste(int idControl, Entidades.Compra ajuste, List<Entidades.CortePorCompra> lineas)
        {
            using (var unidad = UnitOfWorkPg.Iniciar(_connectionString, _idEmpresa))
            {
                // Se toma la fila del control: si dos administradores confirman a la vez, el segundo espera y encuentra el ajuste.
                object control = DbPg.Scalar(_connectionString, _idEmpresa,
                    "SELECT idcompra FROM compras WHERE idcompra = @idControl AND tipocompra = @tipoControl FOR UPDATE;",
                    p =>
                    {
                        p.AddWithValue("idControl", idControl);
                        p.AddWithValue("tipoControl", TipoControl);
                    }, unidad);
                if (control == null || control == DBNull.Value) return 0;

                object existente = DbPg.Scalar(_connectionString, _idEmpresa,
                    "SELECT idcompra FROM compras WHERE idpesajeajustado = @idControl AND tipocompra = @tipoAjuste LIMIT 1;",
                    p =>
                    {
                        p.AddWithValue("idControl", idControl);
                        p.AddWithValue("tipoAjuste", TipoAjuste);
                    }, unidad);
                if (existente != null && existente != DBNull.Value) return 0;

                var compras = new CompraPg(_connectionString, _idEmpresa);
                ajuste.IdCompra = compras.addOrEditCompra(ajuste, unidad);
                foreach (var linea in lineas) compras.agregarCortePorCompra(linea, unidad);

                unidad.Completar();
                return ajuste.IdCompra;
            }
        }
    }
}
