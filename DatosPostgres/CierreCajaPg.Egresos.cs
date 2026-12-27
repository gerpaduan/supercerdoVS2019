using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Npgsql;

namespace DatosPostgres
{
    // Atencion, historial y eliminacion de egresos de caja en Postgres (2026-12-08, migracion 20261208). El espejo SQL Server
    // es Datos/CierreCaja.Egresos.cs. Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
    public partial class CierreCajaPg
    {
        private const int MaximoLineasHistorial = 2000;

        public Contratos.IUnitOfWork IniciarUnitOfWork() => UnitOfWorkPg.Iniciar(_connectionString, _idEmpresa);

        public List<int> obtenerTiposEgresoConAtencion()
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT idtipoegresocaja FROM tiposegresocajaatencion;",
                dr => Convert.ToInt32(dr["idtipoegresocaja"]));
        }

        public void guardarAtencionTipoEgreso(int idTipoEgresoCaja, bool requiere, int idUsuario)
        {
            // requieredesde queda con now(), el mismo reloj que egresoscaja.creado. Volver a guardar un tipo ya marcado no
            // la mueve.
            string sql = requiere
                ? @"INSERT INTO tiposegresocajaatencion (idempresa, idtipoegresocaja, requieredesde, idusuario)
                    VALUES (@idEmpresa, @idTipo, now(), @idUsuario)
                    ON CONFLICT (idempresa, idtipoegresocaja) DO NOTHING;"
                : "DELETE FROM tiposegresocajaatencion WHERE idempresa = @idEmpresa AND idtipoegresocaja = @idTipo;";

            DbPg.NonQuery(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("idTipo", idTipoEgresoCaja);
                if (requiere) p.AddWithValue("idUsuario", idUsuario);
            });
        }

        public List<AtencionEgresoCaja> obtenerAtencionEgresos(List<int> idsEgreso)
        {
            if (idsEgreso == null || idsEgreso.Count == 0) return new List<AtencionEgresoCaja>();

            const string sql = @"
                SELECT ec.id, (t.idtipoegresocaja IS NOT NULL) AS requiere, a.fechaatencion, a.idusuario, u.nombre AS usuario,
                       a.marcado, a.montoatendido, ec.monto
                FROM egresoscaja ec
                LEFT JOIN tiposegresocajaatencion t ON t.idempresa = ec.idempresa AND t.idtipoegresocaja = ec.idtipoegresocaja
                      AND ec.creado >= t.requieredesde
                LEFT JOIN egresoscajaatencion a ON a.idempresa = ec.idempresa AND a.idegresocaja = ec.id
                LEFT JOIN usuarios u ON u.id = a.idusuario
                WHERE ec.id = ANY(@ids) AND (t.idtipoegresocaja IS NOT NULL OR a.idegresocaja IS NOT NULL);";

            return DbPg.Reader(_connectionString, _idEmpresa, sql, dr => new AtencionEgresoCaja
            {
                IdEgresoCaja = Convert.ToInt32(dr["id"]),
                Requiere = Convert.ToBoolean(dr["requiere"]),
                FechaAtencion = dr["fechaatencion"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["fechaatencion"]),
                IdUsuario = dr["idusuario"] == DBNull.Value ? 0 : Convert.ToInt32(dr["idusuario"]),
                Usuario = GetString(dr, "usuario"),
                Marcado = dr["marcado"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["marcado"]),
                MontoAtendido = dr["montoatendido"] == DBNull.Value ? 0 : Convert.ToDouble(dr["montoatendido"]),
                MontoActual = dr["monto"] == DBNull.Value ? 0 : Convert.ToDouble(dr["monto"])
            }, p => p.AddWithValue("ids", idsEgreso.ToArray()));
        }

        public ResumenEgresosSinAtender obtenerResumenSinAtender(int idSucursal, DateTime? desde)
        {
            const string sql = @"
                SELECT COUNT(*) AS cantidad, MIN(ec.fechahora) AS minima, MAX(ec.fechahora) AS maxima
                FROM egresoscaja ec
                INNER JOIN tiposegresocajaatencion t ON t.idempresa = ec.idempresa AND t.idtipoegresocaja = ec.idtipoegresocaja
                      AND ec.creado >= t.requieredesde
                WHERE ec.fechahora >= @desde AND (@idSucursal = 0 OR ec.idsucursal = @idSucursal)
                  AND NOT EXISTS (SELECT 1 FROM egresoscajaatencion a WHERE a.idempresa = ec.idempresa AND a.idegresocaja = ec.id);";

            return DbPg.Reader(_connectionString, _idEmpresa, sql, dr => new ResumenEgresosSinAtender
            {
                Cantidad = Convert.ToInt32(dr["cantidad"]),
                FechaMinima = dr["minima"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["minima"]),
                FechaMaxima = dr["maxima"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["maxima"])
            }, p =>
            {
                p.AddWithValue("desde", desde ?? new DateTime(1900, 1, 1));
                p.AddWithValue("idSucursal", idSucursal);
            }).FirstOrDefault() ?? new ResumenEgresosSinAtender();
        }

        public bool insertarAtencionEgreso(int idEgreso, DateTime fechaAtencion, int idUsuario, Contratos.IUnitOfWork unitOfWork)
        {
            const string sql = @"
                INSERT INTO egresoscajaatencion (idempresa, idegresocaja, fechaatencion, idusuario, marcado, montoatendido)
                SELECT @idEmpresa, ec.id, @fecha, @idUsuario, now(), COALESCE(ec.monto, 0) FROM egresoscaja ec WHERE ec.id = @id
                ON CONFLICT (idempresa, idegresocaja) DO NOTHING;";

            return DbPg.NonQuery(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("id", idEgreso);
                p.AddWithValue("fecha", fechaAtencion);
                p.AddWithValue("idUsuario", idUsuario);
            }, unitOfWork) == 1;
        }

        public bool cambiarObservacionEgreso(int idEgreso, string anterior, string nueva, Contratos.IUnitOfWork unitOfWork)
        {
            // La condicion sobre el detalle anterior evita pisar un cambio hecho por otra persona entre la lectura y este guardado.
            const string sql = @"
                UPDATE egresoscaja SET detalle = @nueva
                WHERE id = @id AND idempresa = @idEmpresa AND COALESCE(detalle, '') = @anterior;";

            return DbPg.NonQuery(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("id", idEgreso);
                p.AddWithValue("anterior", anterior ?? "");
                p.AddWithValue("nueva", nueva ?? "");
            }, unitOfWork) == 1;
        }

        public bool cambiarFechaAtencionEgreso(int idEgreso, DateTime fechaAtencion, Contratos.IUnitOfWork unitOfWork)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE egresoscajaatencion SET fechaatencion = @fecha WHERE idempresa = @idEmpresa AND idegresocaja = @id;", p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", idEgreso);
                    p.AddWithValue("fecha", fechaAtencion);
                }, unitOfWork) == 1;
        }

        public bool quitarAtencionEgreso(int idEgreso, Contratos.IUnitOfWork unitOfWork)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa,
                "DELETE FROM egresoscajaatencion WHERE idempresa = @idEmpresa AND idegresocaja = @id;", p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", idEgreso);
                }, unitOfWork) == 1;
        }

        public void registrarHistorialEgreso(HistorialEgresoCaja linea, Contratos.IUnitOfWork unitOfWork)
        {
            if (linea == null) throw new ArgumentNullException(nameof(linea));

            const string sql = @"
                INSERT INTO egresoscajahistorial (idempresa, idegresocaja, accion, idusuario, fecha, tipoegreso, monto, detalle)
                VALUES (@idEmpresa, @idEgreso, @accion, @idUsuario, now(), @tipo, @monto, @detalle);";

            DbPg.NonQuery(_connectionString, _idEmpresa, sql, p =>
            {
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("idEgreso", linea.IdEgresoCaja);
                p.AddWithValue("accion", linea.Accion);
                p.AddWithValue("idUsuario", linea.IdUsuario);
                p.AddWithValue("tipo", (object)linea.TipoEgreso ?? DBNull.Value);
                p.AddWithValue("monto", (object)linea.Monto ?? DBNull.Value);
                p.AddWithValue("detalle", (object)linea.Detalle ?? DBNull.Value);
            }, unitOfWork);
        }

        public List<HistorialEgresoCaja> obtenerHistorialEgreso(int idEgreso)
        {
            return LeerHistorial("WHERE h.idegresocaja = @id ORDER BY h.fecha, h.id", p => p.AddWithValue("id", idEgreso));
        }

        public List<HistorialEgresoCaja> obtenerHistorialEgresos(DateTime desde, DateTime hasta)
        {
            return LeerHistorial("WHERE h.fecha BETWEEN @desde AND @hasta ORDER BY h.fecha DESC, h.id DESC LIMIT " + MaximoLineasHistorial, p =>
            {
                p.AddWithValue("desde", desde);
                p.AddWithValue("hasta", hasta);
            });
        }

        private List<HistorialEgresoCaja> LeerHistorial(string filtro, Action<NpgsqlParameterCollection> setParams)
        {
            string sql = @"
                SELECT h.id, h.idegresocaja, h.accion, h.idusuario, u.nombre AS usuario, h.fecha, h.tipoegreso, h.monto, h.detalle
                FROM egresoscajahistorial h
                LEFT JOIN usuarios u ON u.id = h.idusuario
                " + filtro + ";";

            return DbPg.Reader(_connectionString, _idEmpresa, sql, dr => new HistorialEgresoCaja
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEgresoCaja = Convert.ToInt32(dr["idegresocaja"]),
                Accion = GetString(dr, "accion"),
                IdUsuario = Convert.ToInt32(dr["idusuario"]),
                Usuario = GetString(dr, "usuario"),
                Fecha = Convert.ToDateTime(dr["fecha"]),
                TipoEgreso = GetString(dr, "tipoegreso"),
                Monto = dr["monto"] == DBNull.Value ? (double?)null : Convert.ToDouble(dr["monto"]),
                Detalle = GetString(dr, "detalle")
            }, setParams);
        }

        public int eliminarEgresoCaja(int idEgreso, AuditoriaEliminacion auditoria, Contratos.IUnitOfWork unitOfWork)
        {
            if (auditoria == null) throw new ArgumentNullException(nameof(auditoria));

            // La condicion repite EgresoCajaReglas.MotivoNoEliminable: si el egreso se vinculo entre la lectura y este borrado,
            // no se borra.
            const string sqlBorrar = @"
                DELETE FROM egresoscaja
                WHERE id = @id AND idempresa = @idEmpresa AND COALESCE(idcompra, 0) = 0 AND COALESCE(tabla, '') = '' AND COALESCE(idtabla, 0) = 0
                  AND idtipoegresocaja NOT IN (@ctaCte, @pagoElectronico, @pagoCobro);";

            int borrados = DbPg.NonQuery(_connectionString, _idEmpresa, sqlBorrar, p =>
            {
                p.AddWithValue("id", idEgreso);
                p.AddWithValue("idEmpresa", _idEmpresa);
                p.AddWithValue("ctaCte", EgresoCaja.idCtaCte);
                p.AddWithValue("pagoElectronico", EgresoCaja.idPagoTarjeta);
                p.AddWithValue("pagoCobro", EgresoCaja.idPagoCobroEgresoCaja);
            }, unitOfWork);
            if (borrados != 1) return 0;

            quitarAtencionEgreso(idEgreso, unitOfWork);
            return AuditoriaEliminacionPg.Insertar(_connectionString, _idEmpresa, auditoria, unitOfWork);
        }
    }
}
