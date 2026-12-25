using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Edicion de productos en planilla. Ver Contratos.IProductosPlanillaRepository y docs/DECISIONS.md (2026-12-24 (h)).
    public class ProductosPlanillaPg : Contratos.IProductosPlanillaRepository
    {
        private const string SqlListar = @"
            SELECT c.*, m.razonsocial AS marcanombre, cm.corte AS maestronombre, u.nombre AS usuarionombre
            FROM corte c
            LEFT JOIN personas m ON m.idpersona = c.idmarca
            LEFT JOIN corte cm ON cm.idcorte = c.idcortemaestro
            LEFT JOIN usuarios u ON u.id = c.actualizadopor
            WHERE c.idempresa = @idEmpresa
            ORDER BY c.codigo, c.idcorte;";

        // Null = dato no tocado: queda el que esta. No se tocan despiece, presentacion ni nivel.
        private const string SqlActualizar = @"
            UPDATE corte SET
                codigo = COALESCE(@codigo, codigo), corte = COALESCE(@nombre, corte), preciokg = COALESCE(@precio, preciokg),
                tipo = COALESCE(@tipo, tipo),
                idmarca = CASE WHEN @idMarca IS NULL THEN idmarca ELSE NULLIF(@idMarca, 0) END,
                idalicuotaiva = COALESCE(@idIva, idalicuotaiva), alicuotaiva = COALESCE(@iva, alicuotaiva),
                pesable = COALESCE(@pesable, pesable), habilitado = COALESCE(@habilitado, habilitado),
                promedio = COALESCE(@promedio, promedio), puntostock = COALESCE(@punto, puntostock),
                encierrestock = COALESCE(@cierre, encierrestock), independiente = COALESCE(@independiente, independiente),
                ingresorapidoembutido = COALESCE(@rapido, ingresorapidoembutido),
                actualizado = now(), actualizadopor = @idUsuario
            WHERE idcorte = @idCorte AND idempresa = @idEmpresa;";

        // Mismo historial que CortePg.addOrEditCorte (creado NULL, actualizado = ahora).
        private const string SqlHistorial = @"
            INSERT INTO actualizacioncorte
                (idcorte, codigo, corte, preciokg, ingresorapidoembutido, encierrestock, tipo, independiente, idcortemaestro,
                 porcentaje, porcentajehueso, desvioestandar, promedio, creado, actualizado, idempresa)
            SELECT idcorte, codigo, corte, preciokg, ingresorapidoembutido, encierrestock, tipo, independiente, idcortemaestro,
                 porcentaje, porcentajehueso, desvioestandar, promedio, NULL, now(), idempresa
            FROM corte WHERE idcorte = ANY(@ids) AND idempresa = @idEmpresa;";

        // Producto que pasa a entrar en el cierre de stock: se le crea el punto de stock en las sucursales que no lo tengan, igual que
        // al guardarlo desde su ficha (CortePuntoStockSucursalPg.CrearParaTodasLasSucursales), pero en la misma transaccion.
        private const string SqlPuntosStock = @"
            INSERT INTO cortepuntostocksucursal (idempresa, idcorte, idsucursal, puntostock)
            SELECT c.idempresa, c.idcorte, s.idsucursal, COALESCE(c.puntostock, 0)
            FROM corte c JOIN sucursal s ON s.idempresa = c.idempresa
            WHERE c.idcorte = ANY(@ids) AND c.idempresa = @idEmpresa
              AND NOT EXISTS (SELECT 1 FROM cortepuntostocksucursal e
                              WHERE e.idempresa = c.idempresa AND e.idcorte = c.idcorte AND e.idsucursal = s.idsucursal);";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public ProductosPlanillaPg(string connectionString, int idEmpresa)
        {
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public List<ProductoPlanilla> Listar() =>
            DbPg.Reader(_connectionString, _idEmpresa, SqlListar, Mapear, p => p.AddWithValue("idEmpresa", _idEmpresa));

        public List<ErrorPlanilla> Guardar(IList<CambioProductoPlanilla> cambios, Func<List<ProductoPlanilla>, List<ErrorPlanilla>> validar, int? idUsuario)
        {
            if (cambios == null) throw new ArgumentNullException(nameof(cambios));
            if (validar == null) throw new ArgumentNullException(nameof(validar));

            using (var con = ConexionPg.AbrirConTenant(_connectionString, _idEmpresa, out var tx))
            {
                try
                {
                    int[] ids = cambios.Select(c => c.IdCorte).ToArray();

                    // Dos planillas de la misma empresa guardan de a una (si no, cada una podria repetir un codigo que la otra todavia
                    // no confirmo) y nadie modifica estos productos hasta terminar.
                    Ejecutar(con, tx, "SELECT pg_advisory_xact_lock(hashtext('productos_planilla'), @idEmpresa);", null);
                    Ejecutar(con, tx, "SELECT 1 FROM corte WHERE idcorte = ANY(@ids) AND idempresa = @idEmpresa ORDER BY idcorte FOR NO KEY UPDATE;",
                        p => p.AddWithValue("ids", ids));

                    var productos = Leer(con, tx);
                    var errores = Conflictos(productos, cambios);
                    if (errores.Count == 0) errores = validar(productos);
                    if (errores.Count > 0)
                    {
                        tx?.Rollback();
                        return errores;
                    }

                    foreach (var cambio in cambios)
                        Ejecutar(con, tx, SqlActualizar, p => ParametrosCambio(p, cambio, idUsuario));

                    Ejecutar(con, tx, SqlHistorial, p => p.AddWithValue("ids", ids));

                    var enCierreAntes = new HashSet<int>(productos.Where(x => x.EnCierreStock).Select(x => x.IdCorte));
                    int[] entranAlCierre = cambios.Where(c => c.EnCierreStock == true && !enCierreAntes.Contains(c.IdCorte)).Select(c => c.IdCorte).ToArray();
                    if (entranAlCierre.Length > 0)
                        Ejecutar(con, tx, SqlPuntosStock, p => p.AddWithValue("ids", entranAlCierre));

                    tx?.Commit();
                    return errores;
                }
                catch
                {
                    tx?.Rollback();
                    throw;
                }
            }
        }

        // Productos que otra persona modifico o elimino desde que se abrio la planilla.
        private static List<ErrorPlanilla> Conflictos(List<ProductoPlanilla> productos, IList<CambioProductoPlanilla> cambios)
        {
            var porId = productos.ToDictionary(p => p.IdCorte);
            var errores = new List<ErrorPlanilla>();
            foreach (var cambio in cambios)
            {
                string mensaje;
                if (!porId.TryGetValue(cambio.IdCorte, out var actual))
                    mensaje = "Otra persona eliminó un producto que estabas modificando.";
                else if (cambio.Version != null && cambio.Version.Actualizado == actual.Actualizado)
                    continue;
                else
                {
                    string quien = string.IsNullOrWhiteSpace(actual.ActualizadoPor) ? "otra persona lo modificó" : "lo modificó " + actual.ActualizadoPor.Trim();
                    string cuando = actual.Actualizado.HasValue
                        ? " el " + actual.Actualizado.Value.ToString("dd/MM/yyyy 'a las' HH:mm", System.Globalization.CultureInfo.InvariantCulture) : "";
                    mensaje = actual.Nombre + ": " + quien + cuando + ", mientras tenías abierta la planilla.";
                }
                errores.Add(new ErrorPlanilla { IdCorte = cambio.IdCorte, Campo = "codigo", Mensaje = mensaje, Conflicto = true });
            }
            return errores;
        }

        private List<ProductoPlanilla> Leer(NpgsqlConnection con, NpgsqlTransaction tx)
        {
            var lista = new List<ProductoPlanilla>();
            using (var cmd = new NpgsqlCommand(SqlListar, con, tx))
            {
                cmd.Parameters.AddWithValue("idEmpresa", _idEmpresa);
                using (var dr = cmd.ExecuteReader())
                    while (dr.Read()) lista.Add(Mapear(dr));
            }
            return lista;
        }

        private void Ejecutar(NpgsqlConnection con, NpgsqlTransaction tx, string sql, Action<NpgsqlParameterCollection> parametros)
        {
            using (var cmd = new NpgsqlCommand(sql, con, tx))
            {
                cmd.Parameters.AddWithValue("idEmpresa", _idEmpresa);
                parametros?.Invoke(cmd.Parameters);
                cmd.ExecuteNonQuery();
            }
        }

        // Con el tipo explicito: Postgres no lo puede deducir de un NULL.
        private static void ParametrosCambio(NpgsqlParameterCollection p, CambioProductoPlanilla cambio, int? idUsuario)
        {
            void Poner(string nombre, NpgsqlDbType tipo, object valor) => p.Add(new NpgsqlParameter(nombre, tipo) { Value = valor ?? DBNull.Value });

            Poner("idCorte", NpgsqlDbType.Integer, cambio.IdCorte);
            Poner("codigo", NpgsqlDbType.Bigint, cambio.Codigo);
            Poner("nombre", NpgsqlDbType.Text, cambio.Nombre);
            Poner("precio", NpgsqlDbType.Double, (double?)cambio.Precio);
            Poner("tipo", NpgsqlDbType.Text, cambio.Tipo);
            Poner("idMarca", NpgsqlDbType.Integer, cambio.IdMarca);
            Poner("idIva", NpgsqlDbType.Integer, cambio.IdAlicuotaIva);
            Poner("iva", NpgsqlDbType.Double, (double?)cambio.AlicuotaIva);
            Poner("pesable", NpgsqlDbType.Boolean, cambio.Pesable);
            Poner("habilitado", NpgsqlDbType.Boolean, cambio.Habilitado);
            Poner("promedio", NpgsqlDbType.Double, (double?)cambio.Promedio);
            Poner("punto", NpgsqlDbType.Integer, cambio.PuntoStock);
            Poner("cierre", NpgsqlDbType.Boolean, cambio.EnCierreStock);
            Poner("independiente", NpgsqlDbType.Integer, cambio.Independiente.HasValue ? (object)(cambio.Independiente.Value ? 1 : 0) : null);
            Poner("rapido", NpgsqlDbType.Boolean, cambio.IngresoRapido);
            Poner("idUsuario", NpgsqlDbType.Integer, idUsuario);
        }

        private static ProductoPlanilla Mapear(NpgsqlDataReader dr)
        {
            T Dato<T>(string columna, T siFalta) => dr[columna] == DBNull.Value ? siFalta : (T)Convert.ChangeType(dr[columna], typeof(T));

            return new ProductoPlanilla
            {
                IdCorte = Dato("idcorte", 0),
                Codigo = Dato("codigo", 0L),
                Nombre = Dato("corte", ""),
                Precio = Dato("preciokg", 0m),
                Tipo = Dato("tipo", ""),
                IdMarca = Dato("idmarca", 0),
                Marca = Dato("marcanombre", ""),
                IdAlicuotaIva = Dato("idalicuotaiva", 0),
                AlicuotaIva = Dato("alicuotaiva", 0m),
                Pesable = Dato("pesable", false),
                Habilitado = Dato("habilitado", false),
                Promedio = Dato("promedio", 0m),
                PuntoStock = Dato("puntostock", 0),
                EnCierreStock = Dato("encierrestock", true), // NULL = entra, igual que CortePg.MapCorte
                Independiente = Dato("independiente", 0) == 1,
                IngresoRapido = Dato("ingresorapidoembutido", false),
                IdCorteMaestro = Dato("idcortemaestro", 0),
                Maestro = Dato("maestronombre", ""),
                Porcentaje = Dato("porcentaje", 0m),
                PorcentajeHueso = Dato("porcentajehueso", 0m),
                Actualizado = dr["actualizado"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["actualizado"]),
                ActualizadoPor = Dato("usuarionombre", "")
            };
        }
    }
}
