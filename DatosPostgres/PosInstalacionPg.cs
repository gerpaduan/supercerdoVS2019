using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Implementacion Postgres de Contratos.IPosInstalacionRepository: posinstalacion y poscorte (migracion
    // 20261226-Create_posinstalacion.sql). RLS por empresa: DbPg setea el tenant. Las horas de contacto son now() de la base.
    public class PosInstalacionPg : Contratos.IPosInstalacionRepository
    {
        private const string FormatoHoraPc = "yyyy-MM-ddTHH:mm:ss";

        private const string ConsultaInstalaciones =
            "SELECT p.id, p.installid, p.idsucursal, s.sucursal AS nombresucursal, p.iddispositivoseguro, d.descripcion AS nombredispositivo, " +
            "COALESCE(d.numeroserie LIKE 'pc:%', false) AS dispositivoespc, p.huellacookie, p.navegador, p.usadaenpos, p.ultimovendedor, " +
            "u.nombre AS nombreultimovendedor, p.primercontacto, p.ultimocontacto, p.estadoaviso, " +
            "EXISTS (SELECT 1 FROM posinstalacion r WHERE r.idempresa = p.idempresa AND r.idreemplazada = p.id) AS yareemplazada " +
            "FROM posinstalacion p " +
            "LEFT JOIN sucursal s ON s.idsucursal = p.idsucursal " +
            "LEFT JOIN dispositivosseguros d ON d.id = p.iddispositivoseguro " +
            "LEFT JOIN usuarios u ON u.id = p.ultimovendedor " +
            "WHERE p.idempresa = @idEmpresa ";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public PosInstalacionPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public bool TablaDisponible()
        {
            // to_regclass devuelve NULL si la tabla no existe (sin error); el privilegio se mira solo si existe.
            object resultado = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT CASE WHEN to_regclass('public.posinstalacion') IS NULL OR to_regclass('public.poscorte') IS NULL THEN false " +
                "ELSE has_table_privilege('public.posinstalacion', 'INSERT') AND has_table_privilege('public.poscorte', 'INSERT') END");
            return resultado is bool disponible && disponible;
        }

        public DateTime Ahora()
        {
            return Convert.ToDateTime(DbPg.Scalar(_connectionString, _idEmpresa, "SELECT now()::timestamp"));
        }

        public int RegistrarContacto(Entidades.PosInstalacion instalacion, out bool esNueva)
        {
            if (instalacion == null) throw new ArgumentNullException(nameof(instalacion));

            // xmax = 0: la fila la inserto esta sentencia (si se actualizo una existente, no). Dos pestanas a la vez no
            // crean dos filas: la segunda actualiza la de la primera.
            var fila = DbPg.Reader(_connectionString, _idEmpresa, @"
                INSERT INTO posinstalacion (idempresa, installid, idsucursal, iddispositivoseguro, huellacookie, navegador, usadaenpos, ultimovendedor)
                VALUES (@idEmpresa, @installId, @idSucursal, @idDispositivo, @huella, @navegador, @usadaEnPos, @vendedor)
                ON CONFLICT (idempresa, installid) DO UPDATE SET
                    ultimocontacto      = now(),
                    idsucursal          = EXCLUDED.idsucursal,
                    iddispositivoseguro = COALESCE(EXCLUDED.iddispositivoseguro, posinstalacion.iddispositivoseguro),
                    huellacookie        = COALESCE(EXCLUDED.huellacookie, posinstalacion.huellacookie),
                    navegador           = EXCLUDED.navegador,
                    usadaenpos          = posinstalacion.usadaenpos OR EXCLUDED.usadaenpos,
                    ultimovendedor      = COALESCE(EXCLUDED.ultimovendedor, posinstalacion.ultimovendedor)
                RETURNING id, (xmax = 0) AS nueva;",
                dr => new KeyValuePair<int, bool>(Convert.ToInt32(dr["id"]), Convert.ToBoolean(dr["nueva"])),
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.Add("installId", NpgsqlDbType.Uuid).Value = instalacion.InstallId;
                    p.AddWithValue("idSucursal", instalacion.IdSucursal);
                    p.Add("idDispositivo", NpgsqlDbType.Integer).Value = (object)instalacion.IdDispositivoSeguro ?? DBNull.Value;
                    p.Add("huella", NpgsqlDbType.Text).Value = string.IsNullOrEmpty(instalacion.HuellaCookie) ? (object)DBNull.Value : instalacion.HuellaCookie;
                    p.AddWithValue("navegador", instalacion.Navegador ?? "");
                    p.AddWithValue("usadaEnPos", instalacion.UsadaEnPos);
                    p.Add("vendedor", NpgsqlDbType.Integer).Value = (object)instalacion.UltimoVendedor ?? DBNull.Value;
                })[0];
            esNueva = fila.Value;
            return fila.Key;
        }

        public int DeshacerReemplazo(int idInstalacion)
        {
            // Las dos cosas en una sentencia: el aviso no puede quedar pendiente con la decision ya deshecha.
            object deshechas = DbPg.Scalar(_connectionString, _idEmpresa, @"
                WITH deshecha AS (
                    UPDATE posinstalacion SET estadoaviso = 'NINGUNO', idreemplazada = NULL
                    WHERE idempresa = @idEmpresa AND idreemplazada = @id AND NOT porcookie
                    RETURNING id),
                cerrado AS (
                    UPDATE notificaciones n SET atendidaen = now(), actualizado = now(),
                           mensaje = n.mensaje || ' La otra PC o navegador volvió a aparecer: el aviso se cerró solo.'
                    FROM deshecha d
                    WHERE n.idempresa = @idEmpresa AND n.refid = d.id AND n.atendidaen IS NULL AND n.tipo IN (@tipoSegura, @tipoPosible)
                    RETURNING n.id)
                SELECT COUNT(*) FROM deshecha;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", idInstalacion);
                    p.AddWithValue("tipoSegura", Entidades.Notificacion.TipoPosDatosPerdidos);
                    p.AddWithValue("tipoPosible", Entidades.Notificacion.TipoPosDatosPerdidosPosible);
                });
            return Convert.ToInt32(deshechas);
        }

        public void GuardarCortes(int idInstalacion, IReadOnlyCollection<Entidades.PosCorte> cortes)
        {
            if (cortes == null || cortes.Count == 0) return;
            // Una fila por elemento de los arreglos. Sin repetidos: ON CONFLICT no puede tocar dos veces la misma fila.
            var lista = cortes.GroupBy(c => c.IdCorte).Select(g => g.Last()).ToList();
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO poscorte (idempresa, idcorte, idinstalacion, idsucursal, idvendedor, desde, hasta, causa)
                SELECT @idEmpresa, c.idcorte, @idInstalacion, c.idsucursal, NULLIF(c.idvendedor, 0), c.desde, c.hasta, NULLIF(c.causa, '')
                FROM unnest(@ids, @sucursales, @vendedores, @desde, @hasta, @causas) AS c(idcorte, idsucursal, idvendedor, desde, hasta, causa)
                ON CONFLICT (idempresa, idcorte) DO UPDATE SET hasta = GREATEST(poscorte.hasta, EXCLUDED.hasta)
                    WHERE poscorte.idinstalacion = EXCLUDED.idinstalacion;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idInstalacion", idInstalacion);
                    p.Add("ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid).Value = lista.Select(c => c.IdCorte).ToArray();
                    p.Add("sucursales", NpgsqlDbType.Array | NpgsqlDbType.Integer).Value = lista.Select(c => c.IdSucursal).ToArray();
                    p.Add("vendedores", NpgsqlDbType.Array | NpgsqlDbType.Integer).Value = lista.Select(c => c.IdVendedor ?? 0).ToArray();
                    p.Add("desde", NpgsqlDbType.Array | NpgsqlDbType.Timestamp).Value = lista.Select(c => c.Desde).ToArray();
                    p.Add("hasta", NpgsqlDbType.Array | NpgsqlDbType.Timestamp).Value = lista.Select(c => c.Hasta).ToArray();
                    p.Add("causas", NpgsqlDbType.Array | NpgsqlDbType.Text).Value = lista.Select(c => c.Causa ?? "").ToArray();
                });
        }

        public int BorrarViejos(int dias)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa, @"
                DELETE FROM poscorte WHERE idempresa = @idEmpresa AND recibido < now() - (@dias * interval '1 day');
                DELETE FROM posinstalacion WHERE idempresa = @idEmpresa AND ultimocontacto < now() - (@dias * interval '1 day');",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("dias", dias);
                });
        }

        public List<Entidades.PosInstalacion> ListarPendientes()
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                ConsultaInstalaciones + "AND p.estadoaviso = 'PENDIENTE' ORDER BY p.primercontacto, p.id;",
                Mapear, p => p.AddWithValue("idEmpresa", _idEmpresa));
        }

        public List<Entidades.PosInstalacion> ListarConContactoDesde(DateTime desde)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                ConsultaInstalaciones + "AND p.ultimocontacto >= @desde ORDER BY p.ultimocontacto DESC, p.id DESC;",
                Mapear,
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.Add("desde", NpgsqlDbType.Timestamp).Value = desde;
                });
        }

        public void GuardarDecision(int idInstalacion, string estadoAviso, int? idReemplazada, bool porCookie)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE posinstalacion SET estadoaviso = @estado, idreemplazada = @idReemplazada, porcookie = @porCookie
                WHERE idempresa = @idEmpresa AND id = @id AND estadoaviso = 'PENDIENTE';",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", idInstalacion);
                    p.AddWithValue("estado", estadoAviso);
                    p.Add("idReemplazada", NpgsqlDbType.Integer).Value = (object)idReemplazada ?? DBNull.Value;
                    p.AddWithValue("porCookie", porCookie);
                });
        }

        public List<Entidades.PosCorte> ListarCortes(int idVendedor, int idSucursal, DateTime desde, DateTime hasta)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT idcorte, idinstalacion, idsucursal, idvendedor, desde, hasta, causa FROM poscorte
                WHERE idempresa = @idEmpresa AND idsucursal = @idSucursal AND (idvendedor = @idVendedor OR idvendedor IS NULL)
                  AND hasta >= @desde AND desde <= @hasta
                ORDER BY desde, id;",
                dr => new Entidades.PosCorte
                {
                    IdCorte = (Guid)dr["idcorte"],
                    IdInstalacion = Convert.ToInt32(dr["idinstalacion"]),
                    IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                    IdVendedor = EnteroNulo(dr, "idvendedor"),
                    Desde = Convert.ToDateTime(dr["desde"]),
                    Hasta = Convert.ToDateTime(dr["hasta"]),
                    Causa = Texto(dr, "causa")
                },
                p => ParametrosRango(p, idVendedor, idSucursal, desde, hasta));
        }

        public List<Entidades.PosPerdida> ListarPerdidas(int idVendedor, int idSucursal, DateTime desde, DateTime hasta)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT a.ultimocontacto, n.primercontacto
                FROM posinstalacion n JOIN posinstalacion a ON a.idempresa = n.idempresa AND a.id = n.idreemplazada
                WHERE n.idempresa = @idEmpresa AND n.estadoaviso = 'SEGURA'
                  AND a.idsucursal = @idSucursal AND (a.ultimovendedor = @idVendedor OR a.ultimovendedor IS NULL)
                  AND n.primercontacto >= @desde AND a.ultimocontacto <= @hasta
                ORDER BY a.ultimocontacto;",
                dr => new Entidades.PosPerdida
                {
                    UltimoContacto = Convert.ToDateTime(dr["ultimocontacto"]),
                    Volvio = Convert.ToDateTime(dr["primercontacto"])
                },
                p => ParametrosRango(p, idVendedor, idSucursal, desde, hasta));
        }

        public List<DateTime> ListarInicioVentasSinTerminar(int idVendedor, int idSucursal, DateTime desde)
        {
            // inicioPc es texto del navegador: se lee como texto y se descarta lo que no sea una hora.
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT payload->>'inicioPc' AS iniciopc FROM ventaborrador
                WHERE idempresa = @idEmpresa AND idoperador = @idVendedor AND idsucursal = @idSucursal
                  AND estado <> 'FINALIZADA' AND ultimolatido >= @desde AND payload->>'origen' = 'sinconexion';",
                dr => Texto(dr, "iniciopc"),
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idVendedor", idVendedor);
                    p.AddWithValue("idSucursal", idSucursal);
                    p.Add("desde", NpgsqlDbType.Timestamp).Value = desde;
                })
                .Select(t => DateTime.TryParseExact(t, FormatoHoraPc, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime inicio) ? inicio : (DateTime?)null)
                .Where(f => f.HasValue).Select(f => f.Value).ToList();
        }

        private void ParametrosRango(NpgsqlParameterCollection p, int idVendedor, int idSucursal, DateTime desde, DateTime hasta)
        {
            p.AddWithValue("idEmpresa", _idEmpresa);
            p.AddWithValue("idVendedor", idVendedor);
            p.AddWithValue("idSucursal", idSucursal);
            p.Add("desde", NpgsqlDbType.Timestamp).Value = desde;
            p.Add("hasta", NpgsqlDbType.Timestamp).Value = hasta;
        }

        private static int? EnteroNulo(NpgsqlDataReader dr, string columna)
        {
            object valor = dr[columna];
            return valor == DBNull.Value ? (int?)null : Convert.ToInt32(valor);
        }

        private static string Texto(NpgsqlDataReader dr, string columna)
        {
            object valor = dr[columna];
            return valor == DBNull.Value ? null : Convert.ToString(valor);
        }

        private static Entidades.PosInstalacion Mapear(NpgsqlDataReader dr)
        {
            return new Entidades.PosInstalacion
            {
                Id = Convert.ToInt32(dr["id"]),
                InstallId = (Guid)dr["installid"],
                IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                NombreSucursal = Texto(dr, "nombresucursal"),
                IdDispositivoSeguro = EnteroNulo(dr, "iddispositivoseguro"),
                NombreDispositivo = Texto(dr, "nombredispositivo"),
                DispositivoEsPc = Convert.ToBoolean(dr["dispositivoespc"]),
                HuellaCookie = Texto(dr, "huellacookie"),
                Navegador = Texto(dr, "navegador"),
                UsadaEnPos = Convert.ToBoolean(dr["usadaenpos"]),
                UltimoVendedor = EnteroNulo(dr, "ultimovendedor"),
                NombreUltimoVendedor = Texto(dr, "nombreultimovendedor"),
                PrimerContacto = Convert.ToDateTime(dr["primercontacto"]),
                UltimoContacto = Convert.ToDateTime(dr["ultimocontacto"]),
                EstadoAviso = Texto(dr, "estadoaviso"),
                YaReemplazada = Convert.ToBoolean(dr["yareemplazada"])
            };
        }
    }
}
