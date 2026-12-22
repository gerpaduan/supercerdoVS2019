using System;
using System.Collections.Generic;
using System.Data;
using Contratos;
using Npgsql;

namespace DatosPostgres
{
    // "Últimos cargados" de Stock, Movimientos, Elaborados, Pagos, Egresos y Ventas (ver Contratos/IRegistrosRecientesRepository.cs
    // y docs/DECISIONS.md, 2026-12-22). Los listados usan la MISMA consulta que la pantalla por fecha: solo se cambia la condición
    // de fecha por la de los números elegidos, así no hay una segunda versión de cada una para mantener.
    public class RegistrosRecientesPg : IRegistrosRecientesRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;
        private readonly VentaPg _ventas;

        public RegistrosRecientesPg(string connectionString, int idEmpresa, VentaPg ventas)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
            _ventas = ventas ?? throw new ArgumentNullException(nameof(ventas));
        }

        public DataTable elegirUltimosCargados(TipoRegistroReciente tipo, int idSucursal, int idCreador, int cantidad)
        {
            // Los nombres de tabla y columna salen de esta lista fija, nunca de afuera.
            string origen, id, fecha, creador = "t.creadopor", condicion = "true", sucursal = "t.idsucursal";
            switch (tipo)
            {
                case TipoRegistroReciente.Stock:
                    origen = "compras"; id = "t.idcompra"; fecha = "t.fechacompra";
                    // compras guarda también las compras de verdad, que tienen su propia pantalla.
                    condicion = "t.tipocompra NOT IN ('Cortes', 'Media Res')";
                    break;
                case TipoRegistroReciente.Movimiento:
                    origen = "movimiento"; id = "t.idmovimiento"; fecha = "t.fechamovimiento"; sucursal = "0";
                    break;
                case TipoRegistroReciente.Elaborado:
                    origen = "embutidos"; id = "t.idembutido"; fecha = "t.fechaembutido";
                    break;
                case TipoRegistroReciente.Pago:
                    origen = "pagos"; id = "t.id"; fecha = "t.fecha";
                    break;
                case TipoRegistroReciente.Egreso:
                    origen = "egresoscaja"; id = "t.id"; fecha = "t.fechahora";
                    condicion = "t.idtipoegresocaja NOT IN (" + Entidades.EgresoCaja.idCtaCte + ", " + Entidades.EgresoCaja.idPagoTarjeta + ")";
                    break;
                case TipoRegistroReciente.Venta:
                    // ventas no tiene creadopor: quien la cargó es el vendedor.
                    origen = "ventas"; id = "t.idventa"; fecha = "t.fechaventa"; creador = "t.idvendedor";
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(tipo));
            }

            string sql = @"
                SELECT elegidos.*, u.nombre AS creador
                FROM (
                    SELECT " + id + " AS id, " + fecha + " AS fecha, t.creado, " + creador + @" AS idcreador
                    FROM " + origen + @" t
                    WHERE " + condicion + @"
                      AND (@idSucursal <= 0 OR " + sucursal + @" = @idSucursal)
                      AND (@idCreador <= 0 OR " + creador + @" = @idCreador)
                    ORDER BY t.creado DESC NULLS LAST, " + id + @" DESC
                    LIMIT @cantidad
                ) AS elegidos
                LEFT JOIN usuarios u ON u.id = elegidos.idcreador
                ORDER BY elegidos.creado DESC NULLS LAST, elegidos.id DESC;";

            return DbPg.DataTable(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idSucursal", tipo == TipoRegistroReciente.Movimiento ? 0 : idSucursal);
                p.AddWithValue("idCreador", idCreador);
                p.AddWithValue("cantidad", cantidad);
            });
        }

        public DataTable obtenerStock(int[] ids, string tipoCompra)
        {
            return Listar(CompraPg.SqlCompras, "c.fechacompra BETWEEN @fechaDesde AND @fechaHasta + interval '1 day'", "c.idcompra", ids, p =>
            {
                p.AddWithValue("texto", "");
                p.AddWithValue("tipoCompra", tipoCompra ?? "");
                p.AddWithValue("idSucursal", 0);
            });
        }

        public DataTable obtenerMovimientos(int[] ids, string sucOrigen, string sucDestino)
        {
            return Listar(CortePg.SqlMovimientos, "m.fechamovimiento BETWEEN @fechaDesde AND @fechaHasta + interval '1 day'", "m.idmovimiento", ids, p =>
            {
                p.AddWithValue("texto", "");
                p.AddWithValue("sucOrigen", sucOrigen ?? "");
                p.AddWithValue("sucDestino", sucDestino ?? "");
            });
        }

        public DataTable obtenerElaborados(int[] ids, string texto)
        {
            return Listar(CortePg.SqlElaborados, "e.fechaembutido BETWEEN @fechaDesde AND @fechaHasta", "e.idembutido", ids, p =>
            {
                p.AddWithValue("idSucursal", -1);
                p.AddWithValue("texto", texto ?? "");
            });
        }

        public DataTable obtenerPagos(int[] ids, string texto)
        {
            return Listar(CuentaCorrientePg.SqlPagos, "p.fecha >= @fechaDesde AND p.fecha < @fechaHasta", "p.id", ids,
                p => p.AddWithValue("texto", "%" + (texto ?? "").Trim() + "%"));
        }

        public DataTable obtenerEgresos(int[] ids, int idUsuario, int idTipoEgresoCaja, string texto)
        {
            bool porTipo = idTipoEgresoCaja > 0;
            return Listar(porTipo ? CierreCajaPg.SqlEgresosPorTipo : CierreCajaPg.SqlEgresos,
                "ec.fechahora BETWEEN @fechaDesde AND @fechaHasta", "ec.id", ids, p =>
                {
                    p.AddWithValue("idSucursal", 0);
                    p.AddWithValue("idVendedor", idUsuario);
                    p.AddWithValue("textoLike", "%" + (texto ?? "") + "%");
                    if (porTipo) p.AddWithValue("idTipoEgresoCaja", idTipoEgresoCaja);
                });
        }

        public List<Entidades.Venta> obtenerVentas(int[] ids) =>
            _ventas.obtenerVentasPorIds(PorIds(VentaPg.SqlVentas, "v.fechaventa >= @fechaDesde AND v.fechaventa < @fechaHastaMas1", "v.idventa"), ids);

        private DataTable Listar(string sql, string filtroFecha, string columnaId, int[] ids, Action<NpgsqlParameterCollection> setParams)
        {
            return DbPg.DataTable(_connectionString, _idEmpresa, PorIds(sql, filtroFecha, columnaId), p =>
            {
                setParams(p);
                p.AddWithValue("ids", ids);
            });
        }

        // Si alguien cambia la condición de fecha de un listado y no acá, falla con el motivo en vez de traer cualquier cosa.
        internal static string PorIds(string sql, string filtroFecha, string columnaId)
        {
            string resultado = sql.Replace(filtroFecha, columnaId + " = ANY(@ids)");
            if (resultado == sql || resultado.Contains("@fecha"))
                throw new InvalidOperationException("La consulta del listado cambió su filtro de fecha: actualizar RegistrosRecientesPg (" + columnaId + ").");
            return resultado;
        }
    }
}
