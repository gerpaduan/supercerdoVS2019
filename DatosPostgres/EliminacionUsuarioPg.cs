using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Npgsql;

namespace DatosPostgres
{
    // Revisa y elimina un usuario (docs/DECISIONS.md, 2026-12-30 "Eliminar usuario").
    // Ninguna tabla tiene clave foranea hacia usuarios: la base dejaria borrar a un vendedor con ventas. Por eso las columnas que
    // guardan un usuario se buscan en el catalogo por su nombre en vez de escribirlas en una lista: una tabla nueva con
    // "creadopor" o "idusuario" queda controlada sin que nadie se acuerde de agregarla. Lo que NO cuenta va en la lista de abajo.
    public class EliminacionUsuarioPg : Contratos.IEliminacionUsuarioRepository
    {
        private const int SegundosMaximosRevision = 60;

        // Datos propios del usuario: no impiden eliminarlo y se borran con el.
        private static readonly string[] TablasPropias =
        {
            "permisosusuarios", "usuariopasskeys", "usuariopasswordresettokens", "usuariosectoresexpendio"
        };

        // "tabla" o "tabla.columna" que no cuentan como registro del usuario.
        private static readonly HashSet<string> NoCuentan = new HashSet<string>(TablasPropias, StringComparer.Ordinal)
        {
            "dispositivosseguros_solicitudes.idusuario", // su pedido de autorizar un dispositivo: propio, se borra con el
            "loginubicacionlog",                         // auditoria de accesos: se conserva (y la aplicacion no puede borrarla)
            "presupuestoavisodescartado",                // avisos que cerro en su campana; sin permiso de borrado, queda sin efecto
            "posinstalacion.ultimovendedor",             // dato tecnico de la PC, no algo que haya cargado
            // Los borradores se miran aparte: solo importan los que siguen sin guardar.
            "ventaborrador", "ventaborradorevento", "borradorgenerico", "borradorgenericoevento"
        };

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public EliminacionUsuarioPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            if (idEmpresa <= 0) throw new ArgumentOutOfRangeException(nameof(idEmpresa));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public Entidades.RevisionEliminarUsuario Revisar(int idUsuario)
        {
            using (var cn = ConexionPg.AbrirConTenant(_connectionString, _idEmpresa, out var tx))
            using (tx)
                return Revisar(cn, tx, idUsuario);
        }

        public bool Eliminar(int idUsuario, Entidades.LoginUbicacionLog constancia)
        {
            if (constancia == null) throw new ArgumentNullException(nameof(constancia));

            // Si algo falla o se sale antes del Commit, el Dispose de la transaccion deshace todo.
            using (var cn = ConexionPg.AbrirConTenant(_connectionString, _idEmpresa, out var tx))
            using (tx)
            {
                // Traba la fila: dos administradores no pueden eliminar (o modificar) al mismo usuario a la vez.
                using (var cmd = Comando(cn, tx, "SELECT id FROM usuarios WHERE id = @id AND idempresa = @idEmpresa FOR UPDATE;", idUsuario))
                {
                    cmd.Parameters.AddWithValue("idEmpresa", _idEmpresa);
                    if (cmd.ExecuteScalar() == null) return false;
                }

                // Lo que se vio en pantalla puede haber cambiado: se revisa de nuevo justo antes de borrar.
                var revision = Revisar(cn, tx, idUsuario);
                if (revision.EsSuperAdmin || revision.Registros.Count > 0 || revision.Pendientes.Count > 0) return false;

                foreach (string tabla in TablasPropias)
                    Ejecutar(cn, tx, "DELETE FROM " + tabla + " WHERE idusuario = @id;", idUsuario);
                Ejecutar(cn, tx, "DELETE FROM dispositivosseguros_solicitudes WHERE idusuario = @id;", idUsuario);

                if (Ejecutar(cn, tx, "DELETE FROM usuarios WHERE id = @id;", idUsuario) != 1)
                    throw new InvalidOperationException("No se pudo eliminar el usuario " + idUsuario + ".");

                GuardarConstancia(cn, tx, constancia);
                tx.Commit();
                return true;
            }
        }

        private static Entidades.RevisionEliminarUsuario Revisar(NpgsqlConnection cn, NpgsqlTransaction tx, int idUsuario)
        {
            var revision = new Entidades.RevisionEliminarUsuario();

            using (var cmd = Comando(cn, tx, "SELECT COALESCE(superadmin, false) FROM usuarios WHERE id = @id;", idUsuario))
                revision.EsSuperAdmin = Convert.ToBoolean(cmd.ExecuteScalar() ?? false);

            using (var cmd = Comando(cn, tx, ArmarConteo(ColumnasDeUsuario(cn, tx)), idUsuario))
            using (var dr = cmd.ExecuteReader())
            {
                while (dr.Read())
                    revision.Registros.Add(new Entidades.RegistrosDeUsuario { Descripcion = dr.GetString(0), Cantidad = dr.GetInt64(1) });
            }

            // Sin guardar: tanto si lo opera el como si se abrio con su sesion.
            using (var cmd = Comando(cn, tx, @"
                SELECT '' AS modulo, COUNT(*)::int, MAX(COALESCE(actualizado, ultimolatido, creado, now())) FROM ventaborrador
                WHERE estado = @activa AND (idoperador = @id OR idusuariosesion = @id) HAVING COUNT(*) > 0
                UNION ALL
                SELECT modulo, COUNT(*)::int, MAX(COALESCE(actualizado, ultimolatido, creado, now())) FROM borradorgenerico
                WHERE estado = @activa AND (idoperador = @id OR idusuariosesion = @id) GROUP BY modulo;", idUsuario))
            {
                cmd.Parameters.AddWithValue("activa", Entidades.VentaBorrador.EstadoActiva);
                using (var dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                        revision.Pendientes.Add(new Entidades.BorradoresDeUsuario
                        {
                            Modulo = dr.GetString(0),
                            Cantidad = dr.GetInt32(1),
                            Ultimo = dr.GetDateTime(2)
                        });
                }
            }

            using (var cmd = Comando(cn, tx, "SELECT COUNT(*)::int FROM loginubicacionlog WHERE idusuario = @id;", idUsuario))
                revision.CantAccesos = Convert.ToInt32(cmd.ExecuteScalar());

            return revision;
        }

        // Columnas numericas que por su nombre guardan un usuario, agrupadas por tabla (nombres ya entrecomillados por la base).
        private static Dictionary<string, List<string>> ColumnasDeUsuario(NpgsqlConnection cn, NpgsqlTransaction tx)
        {
            var columnas = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            using (var cmd = new NpgsqlCommand(@"
                SELECT c.relname::text, a.attname::text, quote_ident(a.attname)
                FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace AND n.nspname = 'public'
                JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
                WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition
                  AND a.attname ~ '(usuario|operador|vendedor|autorizador|por$)'
                  AND a.atttypid IN ('int2'::regtype, 'int4'::regtype, 'int8'::regtype)
                ORDER BY 1, 2;", cn, tx))
            using (var dr = cmd.ExecuteReader())
            {
                while (dr.Read())
                {
                    string tabla = dr.GetString(0), columna = dr.GetString(1);
                    if (NoCuentan.Contains(tabla) || NoCuentan.Contains(tabla + "." + columna)) continue;
                    if (!columnas.TryGetValue(tabla, out var lista)) columnas[tabla] = lista = new List<string>();
                    lista.Add(dr.GetString(2));
                }
            }
            return columnas;
        }

        // Una sola consulta con una rama por tabla; devuelve solo las que tienen algo.
        private static string ArmarConteo(Dictionary<string, List<string>> columnas)
        {
            var ramas = columnas.Select(par =>
                "SELECT '" + par.Key.Replace("'", "''") + "' AS tabla, COUNT(*) AS cantidad FROM \"" + par.Key.Replace("\"", "\"\"") + "\" WHERE "
                + string.Join(" OR ", par.Value.Select(c => c + " = @id"))).ToList();

            // cierrecaja guarda el numero de usuario en columnas de texto.
            ramas.Add("SELECT 'cierrecaja', COUNT(*) FROM cierrecaja WHERE btrim(usuarioinicio) = @id::text OR btrim(usuariocierre) = @id::text");

            // Lo que hizo sobre el borrador de otro (recuperarlo, descartarlo) es auditoria y cuenta.
            foreach (string borrador in new[] { "ventaborrador", "borradorgenerico" })
                ramas.Add("SELECT '" + borrador + "evento', COUNT(*) FROM " + borrador + "evento e JOIN " + borrador + " b ON b.id = e.idborrador "
                    + "WHERE e.idusuario = @id AND b.idoperador <> @id");

            return new StringBuilder("SELECT tabla, cantidad FROM (")
                .Append(string.Join(" UNION ALL ", ramas))
                .Append(") t WHERE cantidad > 0 ORDER BY cantidad DESC, tabla;").ToString();
        }

        // Quien elimino a quien. Va a nombre del administrador: el usuario eliminado ya no existe.
        private static void GuardarConstancia(NpgsqlConnection cn, NpgsqlTransaction tx, Entidades.LoginUbicacionLog log)
        {
            using (var cmd = new NpgsqlCommand(@"
                INSERT INTO loginubicacionlog (idusuario, idsucursal, fechahora, permitido, motivo, ip)
                VALUES (@idUsuario, @idSucursal, @fechaHora, @permitido, @motivo, @ip);", cn, tx))
            {
                cmd.Parameters.AddWithValue("idUsuario", log.IdUsuario);
                cmd.Parameters.AddWithValue("idSucursal", log.IdSucursal);
                cmd.Parameters.AddWithValue("fechaHora", log.FechaHora);
                cmd.Parameters.AddWithValue("permitido", log.Permitido);
                cmd.Parameters.AddWithValue("motivo", log.Motivo ?? "");
                cmd.Parameters.AddWithValue("ip", log.Ip ?? "");
                cmd.ExecuteNonQuery();
            }
        }

        private static NpgsqlCommand Comando(NpgsqlConnection cn, NpgsqlTransaction tx, string sql, int idUsuario)
        {
            var cmd = new NpgsqlCommand(sql, cn, tx) { CommandTimeout = SegundosMaximosRevision };
            cmd.Parameters.AddWithValue("id", idUsuario);
            return cmd;
        }

        private static int Ejecutar(NpgsqlConnection cn, NpgsqlTransaction tx, string sql, int idUsuario)
        {
            using (var cmd = Comando(cn, tx, sql, idUsuario))
                return cmd.ExecuteNonQuery();
        }
    }
}
