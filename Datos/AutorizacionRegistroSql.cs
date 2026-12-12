using System;
using System.Data;
using System.Data.SqlClient;
using Utilidades;

namespace Datos
{
    // Auditoria de autorizaciones de otro usuario al guardar un registro, en SQL Server (tabla
    // AuditoriaAutorizacionesRegistro, ver Datos/DB-Procedures/20261212-Create_AuditoriaAutorizacionesRegistro.sql).
    // Espejo de DatosPostgres.AutorizacionRegistroPg. Sin sintaxis posterior a SQL Server 2008. Ver docs/DECISIONS.md.
    public class AutorizacionRegistroSql : Contratos.IAutorizacionRegistroRepository
    {
        private readonly IEmpresaContext _empresa;

        public AutorizacionRegistroSql(IEmpresaContext empresa)
        {
            _empresa = empresa ?? throw new ArgumentNullException(nameof(empresa));
        }

        public int Registrar(string modulo, string accion, int idRegistro, DateTime fechaRegistro, string permiso,
            int idOperador, int idAutorizador, int idUsuarioSesion)
        {
            object id = Db.Scalar(_empresa, @"
                INSERT INTO dbo.AuditoriaAutorizacionesRegistro
                    (idEmpresa, modulo, accion, idRegistro, fechaRegistro, permiso, idOperador, idAutorizador, idUsuarioSesion, fechaAutorizacion)
                VALUES (@idEmpresa, @modulo, @accion, @idRegistro, @fechaRegistro, @permiso, @idOperador, @idAutorizador, @idUsuarioSesion, GETDATE());
                SELECT CAST(SCOPE_IDENTITY() AS INT);",
                CommandType.Text,
                p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    p.Add("@modulo", SqlDbType.VarChar, 12).Value = modulo;
                    p.Add("@accion", SqlDbType.VarChar, 15).Value = accion;
                    p.Add("@idRegistro", SqlDbType.Int).Value = idRegistro;
                    p.Add("@fechaRegistro", SqlDbType.DateTime).Value = fechaRegistro.Date;
                    p.Add("@permiso", SqlDbType.VarChar, 60).Value = permiso ?? "";
                    p.Add("@idOperador", SqlDbType.Int).Value = idOperador;
                    p.Add("@idAutorizador", SqlDbType.Int).Value = idAutorizador;
                    p.Add("@idUsuarioSesion", SqlDbType.Int).Value = idUsuarioSesion;
                });

            return Convert.ToInt32(id);
        }

        public void Confirmar(int idAuditoria, int idRegistro)
        {
            if (idAuditoria <= 0) return;

            Db.NonQuery(_empresa, @"
                UPDATE dbo.AuditoriaAutorizacionesRegistro
                   SET fechaGuardado = GETDATE(), idRegistro = CASE WHEN @idRegistro > 0 THEN @idRegistro ELSE idRegistro END
                 WHERE id = @id AND idEmpresa = @idEmpresa AND fechaGuardado IS NULL;",
                CommandType.Text,
                p =>
                {
                    p.Add("@id", SqlDbType.Int).Value = idAuditoria;
                    p.Add("@idRegistro", SqlDbType.Int).Value = idRegistro;
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                });
        }

        public DataTable ObtenerPorRegistro(string modulo, int idRegistro)
        {
            return Db.DataTable(_empresa, @"
                SELECT a.accion, a.fechaGuardado AS fechaguardado, uo.nombre AS operador, ua.nombre AS autorizador
                FROM dbo.AuditoriaAutorizacionesRegistro a
                LEFT JOIN dbo.Usuarios uo ON uo.id = a.idOperador
                LEFT JOIN dbo.Usuarios ua ON ua.id = a.idAutorizador
                WHERE a.idEmpresa = @idEmpresa AND a.modulo = @modulo AND a.idRegistro = @idRegistro AND a.fechaGuardado IS NOT NULL
                ORDER BY a.fechaGuardado DESC, a.id DESC;",
                CommandType.Text,
                p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    p.Add("@modulo", SqlDbType.VarChar, 12).Value = modulo ?? "";
                    p.Add("@idRegistro", SqlDbType.Int).Value = idRegistro;
                });
        }

        public DataTable ObtenerAutorizaciones(DateTime desde, DateTime hasta)
        {
            return Db.DataTable(_empresa, @"
                SELECT a.id, a.fechaAutorizacion AS fecha, a.modulo, a.accion, a.idRegistro AS idregistro,
                       a.fechaRegistro AS fecharegistro, a.fechaGuardado AS fechaguardado,
                       uo.nombre AS operador, ua.nombre AS autorizador, us.nombre AS cuenta
                FROM dbo.AuditoriaAutorizacionesRegistro a
                LEFT JOIN dbo.Usuarios uo ON uo.id = a.idOperador
                LEFT JOIN dbo.Usuarios ua ON ua.id = a.idAutorizador
                LEFT JOIN dbo.Usuarios us ON us.id = a.idUsuarioSesion
                WHERE a.idEmpresa = @idEmpresa AND a.fechaAutorizacion BETWEEN @desde AND @hasta
                ORDER BY a.fechaAutorizacion DESC;",
                CommandType.Text,
                p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    p.Add("@desde", SqlDbType.DateTime).Value = desde;
                    p.Add("@hasta", SqlDbType.DateTime).Value = hasta;
                });
        }
    }
}
