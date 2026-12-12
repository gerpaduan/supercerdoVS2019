using System;
using System.Data;

namespace DatosPostgres
{
    // Auditoria de autorizaciones de otro usuario al guardar un registro (tabla auditoriaautorizacionesregistro, ver la
    // migracion 20261212-Create_auditoriaautorizacionesregistro.sql y docs/DECISIONS.md). Solo INSERT y la confirmacion.
    public class AutorizacionRegistroPg : Contratos.IAutorizacionRegistroRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public AutorizacionRegistroPg(string connectionString, int idEmpresa)
        {
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public int Registrar(string modulo, string accion, int idRegistro, DateTime fechaRegistro, string permiso,
            int idOperador, int idAutorizador, int idUsuarioSesion)
        {
            object id = DbPg.Scalar(_connectionString, _idEmpresa, @"
                INSERT INTO auditoriaautorizacionesregistro
                    (idempresa, modulo, accion, idregistro, fecharegistro, permiso, idoperador, idautorizador, idusuariosesion, fechaautorizacion)
                VALUES (@idEmpresa, @modulo, @accion, @idRegistro, @fechaRegistro, @permiso, @idOperador, @idAutorizador, @idUsuarioSesion, now())
                RETURNING id;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("modulo", modulo);
                    p.AddWithValue("accion", accion);
                    p.AddWithValue("idRegistro", idRegistro);
                    p.AddWithValue("fechaRegistro", fechaRegistro.Date);
                    p.AddWithValue("permiso", permiso ?? "");
                    p.AddWithValue("idOperador", idOperador);
                    p.AddWithValue("idAutorizador", idAutorizador);
                    p.AddWithValue("idUsuarioSesion", idUsuarioSesion);
                });

            return Convert.ToInt32(id);
        }

        public void Confirmar(int idAuditoria, int idRegistro)
        {
            if (idAuditoria <= 0) return;

            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE auditoriaautorizacionesregistro
                   SET fechaguardado = now(), idregistro = CASE WHEN @idRegistro > 0 THEN @idRegistro ELSE idregistro END
                 WHERE id = @id AND fechaguardado IS NULL;",
                p =>
                {
                    p.AddWithValue("id", idAuditoria);
                    p.AddWithValue("idRegistro", idRegistro);
                });
        }

        public DataTable ObtenerPorRegistro(string modulo, int idRegistro)
        {
            const string sql = @"
                SELECT a.accion, a.fechaguardado, uo.nombre AS operador, ua.nombre AS autorizador
                FROM auditoriaautorizacionesregistro a
                LEFT JOIN usuarios uo ON uo.id = a.idoperador
                LEFT JOIN usuarios ua ON ua.id = a.idautorizador
                WHERE a.modulo = @modulo AND a.idregistro = @idRegistro AND a.fechaguardado IS NOT NULL
                ORDER BY a.fechaguardado DESC, a.id DESC;";

            return DbPg.DataTable(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("modulo", modulo ?? "");
                p.AddWithValue("idRegistro", idRegistro);
            });
        }

        public DataTable ObtenerAutorizaciones(DateTime desde, DateTime hasta)
        {
            const string sql = @"
                SELECT a.id, a.fechaautorizacion AS fecha, a.modulo, a.accion, a.idregistro, a.fecharegistro, a.fechaguardado,
                       uo.nombre AS operador, ua.nombre AS autorizador, us.nombre AS cuenta
                FROM auditoriaautorizacionesregistro a
                LEFT JOIN usuarios uo ON uo.id = a.idoperador
                LEFT JOIN usuarios ua ON ua.id = a.idautorizador
                LEFT JOIN usuarios us ON us.id = a.idusuariosesion
                WHERE a.fechaautorizacion BETWEEN @desde AND @hasta
                ORDER BY a.fechaautorizacion DESC;";

            return DbPg.DataTable(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("desde", desde);
                p.AddWithValue("hasta", hasta);
            });
        }
    }
}
