using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using Utilidades;

namespace Datos
{
    // Atencion, historial y eliminacion de egresos de caja en SQL Server (2026-12-08, script
    // Datos/DB-Procedures/20261208-Create_EgresosCaja_Atencion.sql). Sin sintaxis posterior a SQL Server 2008. El espejo
    // Postgres es DatosPostgres/CierreCajaPg.Egresos.cs. Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
    public partial class CierreCaja
    {
        // SQL Server no usa unidad de trabajo explicita: quien orquesta abre un TransactionScope.
        public Contratos.IUnitOfWork IniciarUnitOfWork() => null;

        public List<int> obtenerTiposEgresoConAtencion()
        {
            return Db.Reader(_empresa,
                "SELECT idTipoEgresoCaja FROM dbo.TiposEgresoCajaAtencion WHERE idEmpresa = @idEmpresa",
                CommandType.Text,
                dr => Convert.ToInt32(dr["idTipoEgresoCaja"]),
                p => p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa);
        }

        public void guardarAtencionTipoEgreso(int idTipoEgresoCaja, bool requiere, int idUsuario)
        {
            // La guarda de OBJECT_ID es para el programa de escritorio contra una base sin el script: ahi no hay marcas.
            string sql = requiere
                ? @"IF NOT EXISTS (SELECT 1 FROM dbo.TiposEgresoCajaAtencion WHERE idEmpresa = @idEmpresa AND idTipoEgresoCaja = @idTipo)
                        INSERT INTO dbo.TiposEgresoCajaAtencion (idEmpresa, idTipoEgresoCaja, requiereDesde, idUsuario)
                        VALUES (@idEmpresa, @idTipo, SYSDATETIME(), @idUsuario)"
                : @"IF OBJECT_ID('dbo.TiposEgresoCajaAtencion', 'U') IS NOT NULL
                        DELETE FROM dbo.TiposEgresoCajaAtencion WHERE idEmpresa = @idEmpresa AND idTipoEgresoCaja = @idTipo";

            Db.NonQuery(_empresa, sql, CommandType.Text, p =>
            {
                p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                p.Add("@idTipo", SqlDbType.Int).Value = idTipoEgresoCaja;
                p.Add("@idUsuario", SqlDbType.Int).Value = idUsuario;
            });
        }

        public List<Entidades.AtencionEgresoCaja> obtenerAtencionEgresos(List<int> idsEgreso)
        {
            var resultado = new List<Entidades.AtencionEgresoCaja>();
            var ids = (idsEgreso ?? new List<int>()).Where(x => x > 0).Distinct().ToList();

            // SQL Server admite hasta 2100 parametros por comando: se consulta de a tandas.
            for (int inicio = 0; inicio < ids.Count; inicio += 2000)
            {
                var tanda = ids.Skip(inicio).Take(2000).ToList();
                var nombres = tanda.Select((x, i) => "@id" + i).ToList();

                string sql = @"
                    SELECT ec.id, CASE WHEN t.idTipoEgresoCaja IS NULL THEN 0 ELSE 1 END AS requiere, a.fechaAtencion, a.idUsuario,
                           u.nombre AS usuario, a.marcado, a.montoAtendido, ec.monto
                    FROM dbo.EgresosCaja ec
                    LEFT JOIN dbo.TiposEgresoCajaAtencion t ON t.idEmpresa = @idEmpresa AND t.idTipoEgresoCaja = ec.idTipoEgresoCaja
                          AND ec.creado >= t.requiereDesde
                    LEFT JOIN dbo.EgresosCajaAtencion a ON a.idEmpresa = @idEmpresa AND a.idEgresoCaja = ec.id
                    LEFT JOIN dbo.Usuarios u ON u.id = a.idUsuario
                    WHERE ec.id IN (" + string.Join(",", nombres) + @") AND (t.idTipoEgresoCaja IS NOT NULL OR a.idEgresoCaja IS NOT NULL)";

                resultado.AddRange(Db.Reader(_empresa, sql, CommandType.Text, dr => new Entidades.AtencionEgresoCaja
                {
                    IdEgresoCaja = Convert.ToInt32(dr["id"]),
                    Requiere = Convert.ToInt32(dr["requiere"]) == 1,
                    FechaAtencion = dr["fechaAtencion"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["fechaAtencion"]),
                    IdUsuario = dr["idUsuario"] == DBNull.Value ? 0 : Convert.ToInt32(dr["idUsuario"]),
                    Usuario = dr["usuario"] == DBNull.Value ? "" : Convert.ToString(dr["usuario"]),
                    Marcado = dr["marcado"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["marcado"]),
                    MontoAtendido = dr["montoAtendido"] == DBNull.Value ? 0 : Convert.ToDouble(dr["montoAtendido"]),
                    MontoActual = dr["monto"] == DBNull.Value ? 0 : Convert.ToDouble(dr["monto"])
                }, p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    for (int i = 0; i < tanda.Count; i++)
                        p.Add(nombres[i], SqlDbType.Int).Value = tanda[i];
                }));
            }

            return resultado;
        }

        public Entidades.ResumenEgresosSinAtender obtenerResumenSinAtender(int idSucursal, DateTime? desde)
        {
            const string sql = @"
                SELECT COUNT(*) AS cantidad, MIN(ec.fechaHora) AS minima, MAX(ec.fechaHora) AS maxima
                FROM dbo.EgresosCaja ec
                INNER JOIN dbo.TiposEgresoCajaAtencion t ON t.idEmpresa = @idEmpresa AND t.idTipoEgresoCaja = ec.idTipoEgresoCaja
                      AND ec.creado >= t.requiereDesde
                WHERE ec.fechaHora >= @desde AND (@idSucursal = 0 OR ec.idSucursal = @idSucursal)
                  AND NOT EXISTS (SELECT 1 FROM dbo.EgresosCajaAtencion a WHERE a.idEmpresa = @idEmpresa AND a.idEgresoCaja = ec.id)";

            return Db.Reader(_empresa, sql, CommandType.Text, dr => new Entidades.ResumenEgresosSinAtender
            {
                Cantidad = Convert.ToInt32(dr["cantidad"]),
                FechaMinima = dr["minima"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["minima"]),
                FechaMaxima = dr["maxima"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["maxima"])
            }, p =>
            {
                p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                p.Add("@desde", SqlDbType.DateTime).Value = desde ?? new DateTime(1900, 1, 1);
                p.Add("@idSucursal", SqlDbType.Int).Value = idSucursal;
            }).FirstOrDefault() ?? new Entidades.ResumenEgresosSinAtender();
        }

        public bool insertarAtencionEgreso(int idEgreso, DateTime fechaAtencion, int idUsuario, Contratos.IUnitOfWork unitOfWork)
        {
            const string sql = @"
                INSERT INTO dbo.EgresosCajaAtencion (idEmpresa, idEgresoCaja, fechaAtencion, idUsuario, marcado, montoAtendido)
                SELECT @idEmpresa, ec.id, @fecha, @idUsuario, GETDATE(), ISNULL(ec.monto, 0)
                FROM dbo.EgresosCaja ec
                WHERE ec.id = @id AND NOT EXISTS (SELECT 1 FROM dbo.EgresosCajaAtencion a WITH (UPDLOCK, HOLDLOCK)
                                                  WHERE a.idEmpresa = @idEmpresa AND a.idEgresoCaja = @id)";

            return Db.NonQuery(_empresa, sql, CommandType.Text, p =>
            {
                p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                p.Add("@id", SqlDbType.Int).Value = idEgreso;
                p.Add("@fecha", SqlDbType.DateTime).Value = fechaAtencion;
                p.Add("@idUsuario", SqlDbType.Int).Value = idUsuario;
            }) == 1;
        }

        public bool cambiarObservacionEgreso(int idEgreso, string anterior, string nueva, Contratos.IUnitOfWork unitOfWork)
        {
            // La condicion sobre el detalle anterior evita pisar un cambio hecho por otra persona entre la lectura y este guardado.
            const string sql = @"
                UPDATE dbo.EgresosCaja SET detalle = @nueva
                WHERE id = @id AND ISNULL(detalle, '') = @anterior";

            return Db.NonQuery(_empresa, sql, CommandType.Text, p =>
            {
                p.Add("@id", SqlDbType.Int).Value = idEgreso;
                p.Add("@anterior", SqlDbType.NVarChar, -1).Value = anterior ?? "";
                p.Add("@nueva", SqlDbType.NVarChar, -1).Value = nueva ?? "";
            }) == 1;
        }

        public bool cambiarFechaAtencionEgreso(int idEgreso, DateTime fechaAtencion, Contratos.IUnitOfWork unitOfWork)
        {
            return Db.NonQuery(_empresa,
                "UPDATE dbo.EgresosCajaAtencion SET fechaAtencion = @fecha WHERE idEmpresa = @idEmpresa AND idEgresoCaja = @id",
                CommandType.Text, p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    p.Add("@id", SqlDbType.Int).Value = idEgreso;
                    p.Add("@fecha", SqlDbType.DateTime).Value = fechaAtencion;
                }) == 1;
        }

        public bool quitarAtencionEgreso(int idEgreso, Contratos.IUnitOfWork unitOfWork)
        {
            return Db.NonQuery(_empresa,
                "DELETE FROM dbo.EgresosCajaAtencion WHERE idEmpresa = @idEmpresa AND idEgresoCaja = @id",
                CommandType.Text, p =>
                {
                    p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                    p.Add("@id", SqlDbType.Int).Value = idEgreso;
                }) == 1;
        }

        public void registrarHistorialEgreso(Entidades.HistorialEgresoCaja linea, Contratos.IUnitOfWork unitOfWork)
        {
            if (linea == null) throw new ArgumentNullException(nameof(linea));

            // La guarda de OBJECT_ID es para el programa de escritorio (comparte esta capa) contra una base sin el script:
            // ahi se sigue pudiendo editar el egreso, sin historial. WebCore se publica siempre despues del script.
            const string sql = @"
                IF OBJECT_ID('dbo.EgresosCajaHistorial', 'U') IS NOT NULL
                    INSERT INTO dbo.EgresosCajaHistorial (idEmpresa, idEgresoCaja, accion, idUsuario, fecha, tipoEgreso, monto, detalle)
                    VALUES (@idEmpresa, @idEgreso, @accion, @idUsuario, GETDATE(), @tipo, @monto, @detalle)";

            Db.NonQuery(_empresa, sql, CommandType.Text, p =>
            {
                p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                p.Add("@idEgreso", SqlDbType.Int).Value = linea.IdEgresoCaja;
                p.Add("@accion", SqlDbType.VarChar, 20).Value = linea.Accion;
                p.Add("@idUsuario", SqlDbType.Int).Value = linea.IdUsuario;
                p.Add("@tipo", SqlDbType.NVarChar, 100).Value = (object)linea.TipoEgreso ?? DBNull.Value;
                p.Add("@monto", SqlDbType.Float).Value = (object)linea.Monto ?? DBNull.Value;
                p.Add("@detalle", SqlDbType.NVarChar, -1).Value = (object)linea.Detalle ?? DBNull.Value;
            });
        }

        public List<Entidades.HistorialEgresoCaja> obtenerHistorialEgreso(int idEgreso)
        {
            return LeerHistorial("", "h.idEgresoCaja = @id", "h.fecha, h.id",
                p => p.Add("@id", SqlDbType.Int).Value = idEgreso);
        }

        public List<Entidades.HistorialEgresoCaja> obtenerHistorialEgresos(DateTime desde, DateTime hasta)
        {
            return LeerHistorial("TOP 2000 ", "h.fecha BETWEEN @desde AND @hasta", "h.fecha DESC, h.id DESC", p =>
            {
                p.Add("@desde", SqlDbType.DateTime).Value = desde;
                p.Add("@hasta", SqlDbType.DateTime).Value = hasta;
            });
        }

        private List<Entidades.HistorialEgresoCaja> LeerHistorial(string top, string filtro, string orden, Action<SqlParameterCollection> setParams)
        {
            string sql = "SELECT " + top + @"h.id, h.idEgresoCaja, h.accion, h.idUsuario, u.nombre AS usuario, h.fecha, h.tipoEgreso, h.monto, h.detalle
                FROM dbo.EgresosCajaHistorial h
                LEFT JOIN dbo.Usuarios u ON u.id = h.idUsuario
                WHERE h.idEmpresa = @idEmpresa AND " + filtro + " ORDER BY " + orden;

            return Db.Reader(_empresa, sql, CommandType.Text, dr => new Entidades.HistorialEgresoCaja
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEgresoCaja = Convert.ToInt32(dr["idEgresoCaja"]),
                Accion = Convert.ToString(dr["accion"]),
                IdUsuario = Convert.ToInt32(dr["idUsuario"]),
                Usuario = dr["usuario"] == DBNull.Value ? "" : Convert.ToString(dr["usuario"]),
                Fecha = Convert.ToDateTime(dr["fecha"]),
                TipoEgreso = dr["tipoEgreso"] == DBNull.Value ? "" : Convert.ToString(dr["tipoEgreso"]),
                Monto = dr["monto"] == DBNull.Value ? (double?)null : Convert.ToDouble(dr["monto"]),
                Detalle = dr["detalle"] == DBNull.Value ? "" : Convert.ToString(dr["detalle"])
            }, p =>
            {
                p.Add("@idEmpresa", SqlDbType.Int).Value = _empresa.IdEmpresa;
                setParams(p);
            });
        }

        public int eliminarEgresoCaja(int idEgreso, Entidades.AuditoriaEliminacion auditoria, Contratos.IUnitOfWork unitOfWork)
        {
            if (auditoria == null) throw new ArgumentNullException(nameof(auditoria));

            // Un solo batch. La condicion repite EgresoCajaReglas.MotivoNoEliminable: si el egreso se vinculo entre la lectura
            // y este borrado, no se borra.
            string sql = @"
                SET NOCOUNT ON;
                DELETE FROM dbo.EgresosCaja
                WHERE id = @id AND ISNULL(idCompra, 0) = 0 AND ISNULL(tabla, '') = '' AND ISNULL(idTabla, 0) = 0
                  AND idTipoEgresoCaja NOT IN (@ctaCte, @pagoElectronico, @pagoCobro);
                IF @@ROWCOUNT <> 1
                    SELECT 0;
                ELSE
                BEGIN
                    DELETE FROM dbo.EgresosCajaAtencion WHERE idEmpresa = @idEmpresa AND idEgresoCaja = @id;
                    " + AuditoriaEliminacionSql.SqlInsertarCabecera + @"
                    SELECT @idAuditoria;
                END";

            object id = Db.Scalar(_empresa, sql, CommandType.Text, p =>
            {
                AuditoriaEliminacionSql.AgregarParametros(p, _empresa.IdEmpresa, auditoria);
                p.Add("@id", SqlDbType.Int).Value = idEgreso;
                p.Add("@ctaCte", SqlDbType.Int).Value = Entidades.EgresoCaja.idCtaCte;
                p.Add("@pagoElectronico", SqlDbType.Int).Value = Entidades.EgresoCaja.idPagoTarjeta;
                p.Add("@pagoCobro", SqlDbType.Int).Value = Entidades.EgresoCaja.idPagoCobroEgresoCaja;
            });

            return id == null || id == DBNull.Value ? 0 : Convert.ToInt32(id);
        }
    }
}
