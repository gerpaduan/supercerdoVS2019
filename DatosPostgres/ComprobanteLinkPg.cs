using System;
using System.Collections.Generic;
using System.Linq;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Implementacion Postgres de los links de descarga de comprobantes (migracion 20261229-Create_comprobantelink.sql).
    // RLS por empresa: DbPg setea el tenant. Vencimiento y estado se calculan siempre con el reloj de la base, en hora argentina: la de la VPS trabaja en UTC.
    public class ComprobanteLinkPg : Contratos.IComprobanteLinkRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public ComprobanteLinkPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public bool TablaDisponible()
        {
            // to_regclass devuelve NULL si la tabla no existe (sin error); el privilegio se mira solo si existe.
            object resultado = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT CASE WHEN to_regclass('public.comprobantelink') IS NULL THEN false " +
                "ELSE has_table_privilege('public.comprobantelink', 'INSERT') END");
            return resultado is bool disponible && disponible;
        }

        public DateTime? Guardar(Entidades.ComprobanteLink link, int diasVigencia)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));

            // De paso se vacian los PDF de los links vencidos de la empresa: ya no se pueden descargar.
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE comprobantelink SET pdf = NULL WHERE idempresa = @idEmpresa AND pdf IS NOT NULL AND vence <= (now() AT TIME ZONE 'America/Argentina/Buenos_Aires');",
                p => p.AddWithValue("idEmpresa", _idEmpresa));

            object vence = DbPg.Scalar(_connectionString, _idEmpresa, @"
                INSERT INTO comprobantelink (idempresa, origen, idorigen, codigohash, documento, comercio, comprobante, fechacomprobante, total,
                                             nombrearchivo, pdf, telefono, idusuario, nombreusuario, vence)
                VALUES (@idEmpresa, @origen, @idOrigen, @hash, @documento, @comercio, @comprobante, @fecha, @total,
                        @archivo, @pdf, @telefono, @idUsuario, @usuario, (now() AT TIME ZONE 'America/Argentina/Buenos_Aires') + make_interval(days => @dias))
                ON CONFLICT (codigohash) DO UPDATE SET telefono = EXCLUDED.telefono
                    WHERE comprobantelink.anulado IS NULL AND comprobantelink.origen = EXCLUDED.origen
                          AND comprobantelink.idorigen = EXCLUDED.idorigen
                RETURNING vence;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("origen", link.Origen);
                    p.AddWithValue("idOrigen", link.IdOrigen);
                    p.AddWithValue("hash", link.CodigoHash);
                    p.AddWithValue("documento", link.Documento);
                    p.AddWithValue("comercio", link.Comercio);
                    p.AddWithValue("comprobante", link.Comprobante);
                    p.Add("fecha", NpgsqlDbType.Timestamp).Value = link.FechaComprobante.HasValue
                        ? (object)DateTime.SpecifyKind(link.FechaComprobante.Value, DateTimeKind.Unspecified)
                        : DBNull.Value;
                    p.Add("total", NpgsqlDbType.Numeric).Value = (object)link.Total ?? DBNull.Value;
                    p.AddWithValue("archivo", link.NombreArchivo);
                    p.AddWithValue("pdf", link.Pdf);
                    p.AddWithValue("telefono", link.Telefono);
                    p.AddWithValue("idUsuario", link.IdUsuario);
                    p.AddWithValue("usuario", link.NombreUsuario ?? "");
                    p.AddWithValue("dias", diasVigencia);
                });

            return vence == null || vence == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(vence);
        }

        public List<Entidades.ComprobanteLink> Listar(string origen, int idOrigen)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT id, documento, comprobante, telefono, nombreusuario, creado, vence, descargas, ultimadescarga,
                       CASE WHEN anulado IS NOT NULL THEN 'Anulado' WHEN vence <= (now() AT TIME ZONE 'America/Argentina/Buenos_Aires') THEN 'Vencido' ELSE 'Vigente' END AS estado
                  FROM comprobantelink
                 WHERE idempresa = @idEmpresa AND origen = @origen AND idorigen = @idOrigen
                 ORDER BY id DESC;",
                dr => new Entidades.ComprobanteLink
                {
                    Id = Convert.ToInt32(dr["id"]),
                    Documento = Convert.ToString(dr["documento"]),
                    Comprobante = Convert.ToString(dr["comprobante"]),
                    Telefono = Convert.ToString(dr["telefono"]),
                    NombreUsuario = Convert.ToString(dr["nombreusuario"]),
                    Creado = Convert.ToDateTime(dr["creado"]),
                    Vence = Convert.ToDateTime(dr["vence"]),
                    Descargas = Convert.ToInt32(dr["descargas"]),
                    UltimaDescarga = dr["ultimadescarga"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["ultimadescarga"]),
                    Estado = Convert.ToString(dr["estado"])
                },
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("origen", origen);
                    p.AddWithValue("idOrigen", idOrigen);
                });
        }

        public bool Anular(int id, string origen, int idOrigen, int idUsuario)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE comprobantelink SET anulado = (now() AT TIME ZONE 'America/Argentina/Buenos_Aires'), idusuarioanula = @idUsuario, pdf = NULL
                 WHERE idempresa = @idEmpresa AND id = @id AND origen = @origen AND idorigen = @idOrigen AND anulado IS NULL;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("id", id);
                    p.AddWithValue("origen", origen);
                    p.AddWithValue("idOrigen", idOrigen);
                    p.AddWithValue("idUsuario", idUsuario);
                }) > 0;
        }

        public bool GuardarTelefonoPersona(int idPersona, string telefono)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE personas SET telefono = @telefono WHERE idpersona = @idPersona AND idempresa = @idEmpresa;",
                p =>
                {
                    p.AddWithValue("telefono", telefono ?? "");
                    p.AddWithValue("idPersona", idPersona);
                    p.AddWithValue("idEmpresa", _idEmpresa);
                }) > 0;
        }
    }

    // Pagina publica: no hay sesion ni empresa. Lee solo por las funciones comprobantelink_ver y comprobantelink_descargar, que
    // devuelven un unico link vigente a quien trae su codigo.
    public class ComprobanteLinkPublicoPg : Contratos.IComprobanteLinkPublicoRepository
    {
        private const int SinEmpresa = 0;
        private readonly string _connectionString;

        public ComprobanteLinkPublicoPg(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
        }

        public Entidades.ComprobanteLink Ver(string codigoHash)
        {
            return DbPg.Reader(_connectionString, SinEmpresa,
                "SELECT comercio, comprobante, fechacomprobante, total, vence FROM comprobantelink_ver(@hash);",
                dr => new Entidades.ComprobanteLink
                {
                    Comercio = Convert.ToString(dr["comercio"]),
                    Comprobante = Convert.ToString(dr["comprobante"]),
                    FechaComprobante = dr["fechacomprobante"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["fechacomprobante"]),
                    Total = dr["total"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["total"]),
                    Vence = Convert.ToDateTime(dr["vence"])
                },
                p => p.AddWithValue("hash", codigoHash)).FirstOrDefault();
        }

        public Entidades.ComprobanteLink Descargar(string codigoHash)
        {
            return DbPg.Reader(_connectionString, SinEmpresa,
                "SELECT nombrearchivo, pdf FROM comprobantelink_descargar(@hash);",
                dr => new Entidades.ComprobanteLink
                {
                    NombreArchivo = Convert.ToString(dr["nombrearchivo"]),
                    Pdf = (byte[])dr["pdf"]
                },
                p => p.AddWithValue("hash", codigoHash)).FirstOrDefault();
        }
    }
}
