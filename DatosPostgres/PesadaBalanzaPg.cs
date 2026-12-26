using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Implementacion Postgres de Contratos.IPesadaBalanzaRepository: pesadabalanza y pesadaventa (migracion
    // 20261227-Create_pesadabalanza.sql). RLS por empresa: DbPg setea el tenant.
    public class PesadaBalanzaPg : Contratos.IPesadaBalanzaRepository
    {
        // De una venta anulada o borrada, todas sus lineas cuentan como anuladas.
        private const string ConsultaVentas =
            "SELECT pv.codigopesada, pv.idventa, pv.codigo, COALESCE(c.corte, '') AS producto, pv.kg, " +
            "(pv.anulada OR v.idventa IS NULL OR COALESCE(v.estado, '') = 'ANULADO') AS anulada, (v.idventa IS NOT NULL) AS ventaexiste " +
            "FROM pesadaventa pv " +
            "LEFT JOIN ventas v ON v.idventa = pv.idventa " +
            "LEFT JOIN LATERAL (SELECT x.corte FROM corte x WHERE x.idempresa = pv.idempresa AND x.codigo = pv.codigo LIMIT 1) c ON true " +
            "WHERE pv.idempresa = @idEmpresa ";

        private const string CondicionFiltro =
            "p.idempresa = @idEmpresa AND p.desde >= @desde AND p.desde < @hasta " +
            "AND (@idSucursal = 0 OR p.idsucursal = @idSucursal) AND (@idOperador = 0 OR p.idoperador = @idOperador) " +
            "AND (@equipo = '' OR p.equipo = @equipo) ";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public PesadaBalanzaPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public bool TablaDisponible()
        {
            // to_regclass devuelve NULL si la tabla no existe (sin error); el privilegio se mira solo si existe.
            object resultado = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT CASE WHEN to_regclass('public.pesadabalanza') IS NULL OR to_regclass('public.pesadaventa') IS NULL THEN false " +
                "ELSE has_table_privilege('public.pesadabalanza', 'INSERT') AND has_table_privilege('public.pesadaventa', 'INSERT') END");
            return resultado is bool disponible && disponible;
        }

        public DateTime Ahora()
        {
            return Convert.ToDateTime(DbPg.Scalar(_connectionString, _idEmpresa, "SELECT now()::timestamp"));
        }

        public int Guardar(IReadOnlyCollection<Entidades.PesadaBalanza> pesadas, int idSucursalSesion)
        {
            if (pesadas == null || pesadas.Count == 0) return 0;
            var lista = pesadas.GroupBy(p => p.Codigo).Select(g => g.First()).ToList();
            // Productos y tramos tienen distinto largo en cada pesada: viajan como texto "{1,2}" y Postgres los convierte.
            return DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO pesadabalanza (idempresa, codigo, instalacion, equipo, marca, numero, conpantalla, idsucursal, idoperador, pantalla,
                                           productos, desde, hasta, peso, tramos)
                SELECT @idEmpresa, p.codigo, p.instalacion, p.equipo, p.marca, p.numero, p.conpantalla,
                       COALESCE((SELECT s.idsucursal FROM sucursal s WHERE s.idsucursal = p.idsucursal AND s.idempresa = @idEmpresa), @idSucursalSesion),
                       (SELECT u.id FROM usuarios u WHERE u.id = p.idoperador AND u.idempresa = @idEmpresa),
                       NULLIF(p.pantalla, ''), p.productos::bigint[], p.desde, p.hasta, p.peso, p.tramos::numeric(10,3)[]
                FROM unnest(@codigos, @instalaciones, @equipos, @marcas, @numeros, @conPantalla, @sucursales, @operadores, @pantallas,
                            @productos, @desde, @hasta, @pesos, @tramos)
                     AS p(codigo, instalacion, equipo, marca, numero, conpantalla, idsucursal, idoperador, pantalla, productos, desde, hasta, peso, tramos)
                ON CONFLICT (idempresa, codigo) DO NOTHING;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idSucursalSesion", idSucursalSesion);
                    p.Add("codigos", NpgsqlDbType.Array | NpgsqlDbType.Uuid).Value = lista.Select(x => x.Codigo).ToArray();
                    p.Add("instalaciones", NpgsqlDbType.Array | NpgsqlDbType.Uuid).Value = lista.Select(x => x.Instalacion).ToArray();
                    p.Add("equipos", NpgsqlDbType.Array | NpgsqlDbType.Text).Value = lista.Select(x => x.Equipo ?? "").ToArray();
                    p.Add("marcas", NpgsqlDbType.Array | NpgsqlDbType.Text).Value = lista.Select(x => x.Marca ?? "").ToArray();
                    p.Add("numeros", NpgsqlDbType.Array | NpgsqlDbType.Bigint).Value = lista.Select(x => x.Numero).ToArray();
                    p.Add("conPantalla", NpgsqlDbType.Array | NpgsqlDbType.Boolean).Value = lista.Select(x => x.ConPantalla).ToArray();
                    p.Add("sucursales", NpgsqlDbType.Array | NpgsqlDbType.Integer).Value = lista.Select(x => x.IdSucursal).ToArray();
                    p.Add("operadores", NpgsqlDbType.Array | NpgsqlDbType.Integer).Value = lista.Select(x => x.IdOperador ?? 0).ToArray();
                    p.Add("pantallas", NpgsqlDbType.Array | NpgsqlDbType.Text).Value = lista.Select(x => x.Pantalla ?? "").ToArray();
                    p.Add("productos", NpgsqlDbType.Array | NpgsqlDbType.Text).Value =
                        lista.Select(x => ArregloPg(x.Productos.Select(c => c.Codigo.ToString(System.Globalization.CultureInfo.InvariantCulture)))).ToArray();
                    p.Add("desde", NpgsqlDbType.Array | NpgsqlDbType.Timestamp).Value = lista.Select(x => x.Desde).ToArray();
                    p.Add("hasta", NpgsqlDbType.Array | NpgsqlDbType.Timestamp).Value = lista.Select(x => x.Hasta).ToArray();
                    p.Add("pesos", NpgsqlDbType.Array | NpgsqlDbType.Numeric).Value = lista.Select(x => x.Peso).ToArray();
                    p.Add("tramos", NpgsqlDbType.Array | NpgsqlDbType.Text).Value =
                        lista.Select(x => ArregloPg(x.Tramos.Select(t => t.ToString(System.Globalization.CultureInfo.InvariantCulture)))).ToArray();
                });
        }

        // Solo numeros: no hace falta escapar nada.
        private static string ArregloPg(IEnumerable<string> numeros)
        {
            return "{" + string.Join(",", numeros) + "}";
        }

        public void GuardarVentas(int idVenta, IReadOnlyCollection<Entidades.PesadaVenta> enlaces)
        {
            if (enlaces == null || enlaces.Count == 0) return;
            var lista = enlaces.ToList();
            // Las dos sentencias van en la misma transaccion (DbPg).
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                DELETE FROM pesadaventa WHERE idempresa = @idEmpresa AND idventa = @idVenta AND codigopesada = ANY(@pesadas);
                INSERT INTO pesadaventa (idempresa, codigopesada, idventa, codigo, kg, anulada)
                SELECT @idEmpresa, e.codigopesada, @idVenta, e.codigo, e.kg, e.anulada
                FROM unnest(@pesadas, @codigos, @kilos, @anuladas) AS e(codigopesada, codigo, kg, anulada);",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idVenta", idVenta);
                    p.Add("pesadas", NpgsqlDbType.Array | NpgsqlDbType.Uuid).Value = lista.Select(x => x.CodigoPesada).ToArray();
                    p.Add("codigos", NpgsqlDbType.Array | NpgsqlDbType.Bigint).Value = lista.Select(x => x.Codigo).ToArray();
                    p.Add("kilos", NpgsqlDbType.Array | NpgsqlDbType.Numeric).Value = lista.Select(x => x.Kg).ToArray();
                    p.Add("anuladas", NpgsqlDbType.Array | NpgsqlDbType.Boolean).Value = lista.Select(x => x.Anulada).ToArray();
                });
        }

        public List<Entidades.PesadaVenta> ListarDeVenta(int idVenta)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, ConsultaVentas + "AND pv.idventa = @idVenta ORDER BY pv.id;", MapearVenta,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idVenta", idVenta);
                });
        }

        public List<Entidades.PesadaBalanza> Listar(Entidades.PesadasFiltro filtro)
        {
            if (filtro == null) throw new ArgumentNullException(nameof(filtro));
            Action<NpgsqlParameterCollection> parametros = p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.Add("desde", NpgsqlDbType.Timestamp).Value = filtro.Desde;
                p.Add("hasta", NpgsqlDbType.Timestamp).Value = filtro.Hasta;
                p.AddWithValue("idSucursal", filtro.IdSucursal);
                p.AddWithValue("idOperador", filtro.IdOperador);
                p.AddWithValue("equipo", filtro.Equipo ?? "");
            };

            // anterior: el numero que le sigue hacia atras en la misma serie, aunque quede fuera del filtro. La caja y los nombres de
            // producto se completan aparte: buscarlos por cada fila tardaba 9 s con 7 dias de pesadas y mas de 50 s con 60.
            var pesadas = DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT p.codigo, p.instalacion, p.equipo, p.marca, p.numero, p.conpantalla, p.idsucursal, COALESCE(s.sucursal, '') AS sucursal,
                       p.idoperador, COALESCE(u.nombre, '') AS operador, p.pantalla, p.productos, p.desde, p.hasta, p.peso, p.tramos,
                       (SELECT MAX(a.numero) FROM pesadabalanza a WHERE a.idempresa = p.idempresa AND a.instalacion = p.instalacion
                          AND a.conpantalla = p.conpantalla AND a.numero < p.numero) AS anterior,
                       (NOT EXISTS (SELECT 1 FROM pesadabalanza a WHERE a.idempresa = p.idempresa AND a.instalacion = p.instalacion
                                      AND (a.desde, a.id) < (p.desde, p.id))
                        AND EXISTS (SELECT 1 FROM pesadabalanza a WHERE a.idempresa = p.idempresa AND a.equipo = p.equipo
                                      AND a.instalacion <> p.instalacion AND a.desde < p.desde)) AS reiniciado
                FROM pesadabalanza p
                LEFT JOIN sucursal s ON s.idsucursal = p.idsucursal
                LEFT JOIN usuarios u ON u.id = p.idoperador
                WHERE " + CondicionFiltro + "ORDER BY p.desde, p.id;", MapearPesada, parametros);
            if (pesadas.Count == 0) return pesadas;

            var ventas = DbPg.Reader(_connectionString, _idEmpresa, ConsultaVentas +
                "AND pv.codigopesada IN (SELECT p.codigo FROM pesadabalanza p WHERE " + CondicionFiltro + ") ORDER BY pv.id;",
                MapearVenta, parametros).ToLookup(v => v.CodigoPesada);
            foreach (var pesada in pesadas) pesada.Ventas.AddRange(ventas[pesada.Codigo]);
            CompletarNombres(pesadas);
            CompletarCajas(pesadas);
            return pesadas;
        }

        private void CompletarNombres(List<Entidades.PesadaBalanza> pesadas)
        {
            if (pesadas.All(p => p.Productos.Count == 0)) return;
            var nombres = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT DISTINCT ON (codigo) codigo, COALESCE(corte, '') AS corte FROM corte WHERE idempresa = @idEmpresa AND codigo IS NOT NULL ORDER BY codigo, idcorte;",
                dr => new KeyValuePair<long, string>(Convert.ToInt64(dr["codigo"]), Convert.ToString(dr["corte"])),
                p => p.AddWithValue("idEmpresa", _idEmpresa)).ToDictionary(x => x.Key, x => x.Value);
            foreach (var producto in pesadas.SelectMany(p => p.Productos))
            {
                producto.Nombre = nombres.TryGetValue(producto.Codigo, out string nombre) ? nombre : "";
            }
        }

        // La caja del operador en esa sucursal que contiene la hora (abierta o cerrada; si hay mas de una, la ultima): mismo criterio
        // por rango que el resto del sistema.
        private void CompletarCajas(List<Entidades.PesadaBalanza> pesadas)
        {
            var conOperador = pesadas.Where(p => p.IdOperador.HasValue).ToList();
            if (conOperador.Count == 0) return;
            var cajas = DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT id, usuarioinicio, idsucursal, fechahorainicio, fechahoracierre FROM cierrecaja
                WHERE idempresa = @idEmpresa AND fechahorainicio <= @hasta AND (fechahoracierre IS NULL OR fechahoracierre >= @desde)
                ORDER BY id DESC;",
                dr => new
                {
                    Id = Convert.ToInt32(dr["id"]),
                    Clave = Convert.ToString(dr["usuarioinicio"]) + "|" + Convert.ToString(dr["idsucursal"]),
                    Inicio = Convert.ToDateTime(dr["fechahorainicio"]),
                    Cierre = dr["fechahoracierre"] == DBNull.Value ? DateTime.MaxValue : Convert.ToDateTime(dr["fechahoracierre"])
                },
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.Add("desde", NpgsqlDbType.Timestamp).Value = conOperador.Min(x => x.Desde);
                    p.Add("hasta", NpgsqlDbType.Timestamp).Value = conOperador.Max(x => x.Hasta);
                }).ToLookup(c => c.Clave);
            foreach (var pesada in conOperador)
            {
                pesada.IdCierreCaja = cajas[pesada.IdOperador + "|" + pesada.IdSucursal]
                    .FirstOrDefault(c => c.Inicio <= pesada.Hasta && c.Cierre >= pesada.Desde)?.Id;
            }
        }

        public DateTime? PrimeraPesada(int idSucursal)
        {
            object fecha = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT MIN(desde) FROM pesadabalanza WHERE idempresa = @idEmpresa AND (@idSucursal = 0 OR idsucursal = @idSucursal)",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idSucursal", idSucursal);
                });
            return fecha == null || fecha == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(fecha);
        }

        public List<KeyValuePair<string, string>> ListarEquipos()
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT equipo, string_agg(DISTINCT marca, ', ') AS marcas FROM pesadabalanza WHERE idempresa = @idEmpresa GROUP BY equipo ORDER BY equipo;",
                dr => new KeyValuePair<string, string>(Convert.ToString(dr["equipo"]), Convert.ToString(dr["marcas"])),
                p => p.AddWithValue("idEmpresa", _idEmpresa));
        }

        public int BorrarViejas(int dias)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa, @"
                DELETE FROM pesadaventa WHERE idempresa = @idEmpresa AND creado < now() - (@dias * interval '1 day');
                DELETE FROM pesadabalanza WHERE idempresa = @idEmpresa AND desde < now() - (@dias * interval '1 day');",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("dias", dias);
                });
        }

        private static Entidades.PesadaBalanza MapearPesada(NpgsqlDataReader dr)
        {
            var codigos = (long[])dr["productos"];
            long numero = Convert.ToInt64(dr["numero"]);
            return new Entidades.PesadaBalanza
            {
                Codigo = (Guid)dr["codigo"],
                Instalacion = (Guid)dr["instalacion"],
                Equipo = Convert.ToString(dr["equipo"]),
                Marca = Convert.ToString(dr["marca"]),
                Numero = numero,
                ConPantalla = Convert.ToBoolean(dr["conpantalla"]),
                IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                Sucursal = Convert.ToString(dr["sucursal"]),
                IdOperador = dr["idoperador"] == DBNull.Value ? (int?)null : Convert.ToInt32(dr["idoperador"]),
                Operador = Convert.ToString(dr["operador"]),
                Pantalla = dr["pantalla"] == DBNull.Value ? null : Convert.ToString(dr["pantalla"]),
                Productos = codigos.Select(c => new Entidades.ProductoPesada { Codigo = c }).ToList(),
                Desde = Convert.ToDateTime(dr["desde"]),
                Hasta = Convert.ToDateTime(dr["hasta"]),
                Peso = Convert.ToDecimal(dr["peso"]),
                Tramos = ((decimal[])dr["tramos"]).ToList(),
                FaltanAntes = dr["anterior"] == DBNull.Value ? 0 : numero - Convert.ToInt64(dr["anterior"]) - 1,
                HistorialReiniciado = Convert.ToBoolean(dr["reiniciado"])
            };
        }

        private static Entidades.PesadaVenta MapearVenta(NpgsqlDataReader dr)
        {
            return new Entidades.PesadaVenta
            {
                CodigoPesada = (Guid)dr["codigopesada"],
                IdVenta = Convert.ToInt32(dr["idventa"]),
                Codigo = Convert.ToInt64(dr["codigo"]),
                Producto = Convert.ToString(dr["producto"]),
                Kg = Convert.ToDecimal(dr["kg"]),
                Anulada = Convert.ToBoolean(dr["anulada"]),
                VentaExiste = Convert.ToBoolean(dr["ventaexiste"])
            };
        }
    }
}
