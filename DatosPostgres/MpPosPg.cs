// Mercado Pago Point, etapa 3 (2026-12-15): repositorios del cobro desde el POS. Configuracion por sucursal y por PC
// autorizada, avisos (webhook) crudos y diferencias de la conciliacion diaria. Detalle: docs/03-modulos/mercadopago-point.md.
using System;
using System.Collections.Generic;
using Npgsql;

namespace DatosPostgres
{
    // Opcion "Permitir Points de otros titulares" de la sucursal, Point predeterminado de cada PC autorizada y ultimo
    // Point usado por PC y titular. RLS por empresa en las tres tablas.
    public class MpPosConfigPg : Contratos.IMpPosConfigRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public MpPosConfigPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public bool PermiteOtrosTitulares(int idSucursal)
        {
            object r = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT permitirpointsotrostitulares FROM sucursal WHERE idsucursal = @id;",
                p => p.AddWithValue("id", idSucursal));
            return r != null && r != DBNull.Value && Convert.ToBoolean(r);
        }

        public void GuardarPermiteOtrosTitulares(int idSucursal, bool permite)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE sucursal SET permitirpointsotrostitulares = @p WHERE idsucursal = @id;",
                p => { p.AddWithValue("p", permite); p.AddWithValue("id", idSucursal); });
        }

        private static Entidades.MpDispositivoConfig Mapear(System.Data.IDataRecord dr)
        {
            return new Entidades.MpDispositivoConfig
            {
                IdDispositivo = Convert.ToInt32(dr["id"]),
                Descripcion = MpPointPg.Texto(dr, "descripcion"),
                IdSucursal = MpPointPg.Entero(dr, "idsucursal"),
                IdPointPredeterminado = MpPointPg.Entero(dr, "idpointpredeterminado")
            };
        }

        public Entidades.MpDispositivoConfig ObtenerDispositivo(int idDispositivo)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT id, descripcion, idsucursal, idpointpredeterminado FROM dispositivosseguros WHERE id = @id;",
                Mapear, p => p.AddWithValue("id", idDispositivo));
            return filas.Count > 0 ? filas[0] : null;
        }

        public List<Entidades.MpDispositivoConfig> ListarDispositivos()
        {
            // Solo las PCs no bloqueadas: una bloqueada no es "segura" y no deberia cobrar.
            return DbPg.Reader(_connectionString, _idEmpresa,
                @"SELECT id, descripcion, idsucursal, idpointpredeterminado FROM dispositivosseguros
                   WHERE NOT COALESCE(bloqueado, false) ORDER BY descripcion, id;",
                Mapear);
        }

        public void GuardarDispositivo(int idDispositivo, int? idSucursal, int? idPointPredeterminado)
        {
            int filas = DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE dispositivosseguros SET idsucursal = @suc, idpointpredeterminado = @point WHERE id = @id;",
                p =>
                {
                    p.AddWithValue("id", idDispositivo);
                    p.Add(new NpgsqlParameter("suc", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idSucursal) });
                    p.Add(new NpgsqlParameter("point", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idPointPredeterminado) });
                });
            if (filas == 0) throw new InvalidOperationException("La PC autorizada no existe o no es de la empresa.");
        }

        public int? UltimoPoint(int idDispositivo, int idTitular)
        {
            object r = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT idpoint FROM mp_ultimo_point_dispositivo WHERE iddispositivo = @d AND idtitular = @t;",
                p => { p.AddWithValue("d", idDispositivo); p.AddWithValue("t", idTitular); });
            return r == null || r == DBNull.Value ? (int?)null : Convert.ToInt32(r);
        }

        public void GuardarUltimoPoint(int idDispositivo, int idTitular, int idPoint)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO mp_ultimo_point_dispositivo (idempresa, iddispositivo, idtitular, idpoint, fechautc)
                VALUES (@e, @d, @t, @p, now())
                ON CONFLICT (iddispositivo, idtitular) DO UPDATE SET idpoint = EXCLUDED.idpoint, fechautc = now();",
                p =>
                {
                    p.AddWithValue("e", _idEmpresa);
                    p.AddWithValue("d", idDispositivo);
                    p.AddWithValue("t", idTitular);
                    p.AddWithValue("p", idPoint);
                });
        }
    }

    // Avisos crudos de Mercado Pago. Tabla SIN RLS (el aviso llega anonimo y la empresa se resuelve al procesarlo);
    // no guarda datos personales. Se usa tenant 0 solo porque DbPg siempre fija uno.
    public class MpWebhookEventoPg : Contratos.IMpWebhookEventoRepository
    {
        private const int SinEmpresa = 0;
        private readonly string _connectionString;

        public MpWebhookEventoPg(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
        }

        public bool Registrar(Entidades.MpWebhookEvento evento)
        {
            if (evento == null) throw new ArgumentNullException(nameof(evento));
            // ON CONFLICT: Mercado Pago reintenta con el mismo x-request-id; el repetido no se guarda ni se procesa.
            object id = DbPg.Scalar(_connectionString, SinEmpresa, @"
                INSERT INTO mp_webhook_eventos (xrequestid, dataid, tipo, accion, cuerpo, firmavalida)
                VALUES (@req, @data, @tipo, @accion, @cuerpo, @firma)
                ON CONFLICT (xrequestid) DO NOTHING
                RETURNING id;",
                p =>
                {
                    p.AddWithValue("req", evento.XRequestId);
                    p.Add(new NpgsqlParameter("data", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(evento.DataId) });
                    p.Add(new NpgsqlParameter("tipo", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(evento.Tipo) });
                    p.Add(new NpgsqlParameter("accion", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(evento.Accion) });
                    p.Add(new NpgsqlParameter("cuerpo", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(evento.Cuerpo) });
                    p.AddWithValue("firma", evento.FirmaValida);
                });
            return id != null && id != DBNull.Value;
        }

        public List<Entidades.MpWebhookEvento> ListarPendientes(int maximo, int maxIntentos)
        {
            return DbPg.Reader(_connectionString, SinEmpresa, @"
                SELECT id, recibidoutc, xrequestid, dataid, tipo, accion, cuerpo, firmavalida, intentos, error
                  FROM mp_webhook_eventos
                 WHERE procesadoutc IS NULL AND firmavalida AND intentos < @max
                 ORDER BY id LIMIT @lim;",
                dr => new Entidades.MpWebhookEvento
                {
                    Id = Convert.ToInt64(dr["id"]),
                    RecibidoUtc = MpPointPg.Fecha(dr, "recibidoutc") ?? DateTime.MinValue,
                    XRequestId = Convert.ToString(dr["xrequestid"]),
                    DataId = MpPointPg.Texto(dr, "dataid"),
                    Tipo = MpPointPg.Texto(dr, "tipo"),
                    Accion = MpPointPg.Texto(dr, "accion"),
                    Cuerpo = MpPointPg.Texto(dr, "cuerpo"),
                    FirmaValida = Convert.ToBoolean(dr["firmavalida"]),
                    Intentos = Convert.ToInt32(dr["intentos"]),
                    Error = MpPointPg.Texto(dr, "error")
                },
                p => { p.AddWithValue("max", maxIntentos); p.AddWithValue("lim", maximo); });
        }

        public void MarcarProcesado(long id)
        {
            DbPg.NonQuery(_connectionString, SinEmpresa,
                "UPDATE mp_webhook_eventos SET procesadoutc = now(), intentos = intentos + 1, error = NULL WHERE id = @id;",
                p => p.AddWithValue("id", id));
        }

        public void MarcarError(long id, string error)
        {
            DbPg.NonQuery(_connectionString, SinEmpresa,
                "UPDATE mp_webhook_eventos SET intentos = intentos + 1, error = left(@error, 500) WHERE id = @id;",
                p => { p.AddWithValue("id", id); p.AddWithValue("error", error ?? ""); });
        }
    }

    // Diferencias de la conciliacion diaria, por titular y dia.
    public class MpConciliacionPg : Contratos.IMpConciliacionRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public MpConciliacionPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public void Reemplazar(int idTitular, DateTime fecha, List<Entidades.MpConciliacionItem> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            // Borrar e insertar en la misma transaccion: nunca queda un dia a medias. Las ya revisadas se conservan
            // y no se repiten (mismo tipo + cobro + pago).
            using (var cn = ConexionPg.AbrirConTenant(_connectionString, _idEmpresa, out var tx))
            {
                try
                {
                    using (var del = new NpgsqlCommand(
                        "DELETE FROM mp_conciliacion_items WHERE idtitular = @t AND fecha = @f AND revisadoutc IS NULL;", cn, tx))
                    {
                        del.Parameters.AddWithValue("t", idTitular);
                        del.Parameters.AddWithValue("f", fecha.Date);
                        del.ExecuteNonQuery();
                    }

                    foreach (var it in items)
                    {
                        using (var ins = new NpgsqlCommand(@"
                            INSERT INTO mp_conciliacion_items (idempresa, idtitular, fecha, tipo, idcobro, idventa, paymentidmp,
                                                               montomp, montocarnisys, detalle)
                            SELECT @e, @t, @f, @tipo, @cobro, @venta, @pago, @montoMp, @montoCs, @detalle
                             WHERE NOT EXISTS (SELECT 1 FROM mp_conciliacion_items x
                                                WHERE x.idtitular = @t AND x.fecha = @f AND x.tipo = @tipo
                                                  AND x.revisadoutc IS NOT NULL
                                                  AND x.idcobro IS NOT DISTINCT FROM @cobro
                                                  AND x.paymentidmp IS NOT DISTINCT FROM @pago);", cn, tx))
                        {
                            ins.Parameters.AddWithValue("e", _idEmpresa);
                            ins.Parameters.AddWithValue("t", idTitular);
                            ins.Parameters.AddWithValue("f", fecha.Date);
                            ins.Parameters.AddWithValue("tipo", it.Tipo);
                            ins.Parameters.Add(new NpgsqlParameter("cobro", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(it.IdCobro) });
                            ins.Parameters.Add(new NpgsqlParameter("venta", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(it.IdVenta) });
                            ins.Parameters.Add(new NpgsqlParameter("pago", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(it.PaymentIdMp) });
                            ins.Parameters.Add(new NpgsqlParameter("montoMp", NpgsqlTypes.NpgsqlDbType.Numeric) { Value = MpPointPg.Nulo(it.MontoMp) });
                            ins.Parameters.Add(new NpgsqlParameter("montoCs", NpgsqlTypes.NpgsqlDbType.Numeric) { Value = MpPointPg.Nulo(it.MontoCarniSys) });
                            ins.Parameters.Add(new NpgsqlParameter("detalle", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(it.Detalle) });
                            ins.ExecuteNonQuery();
                        }
                    }
                    tx?.Commit();
                }
                catch
                {
                    tx?.Rollback();
                    throw;
                }
            }
        }

        public List<Entidades.MpConciliacionItem> Listar(DateTime desde, DateTime hasta, bool incluirRevisados)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT id, idempresa, idtitular, fecha, tipo, idcobro, idventa, paymentidmp, montomp, montocarnisys, detalle,
                       revisadoutc, idusuariorevisado
                  FROM mp_conciliacion_items
                 WHERE fecha >= @d AND fecha <= @h AND (@todos OR revisadoutc IS NULL)
                 ORDER BY fecha DESC, idtitular, tipo, id;",
                dr => new Entidades.MpConciliacionItem
                {
                    Id = Convert.ToInt64(dr["id"]),
                    IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                    IdTitular = Convert.ToInt32(dr["idtitular"]),
                    Fecha = Convert.ToDateTime(dr["fecha"]),
                    Tipo = Convert.ToString(dr["tipo"]),
                    IdCobro = MpPointPg.Entero(dr, "idcobro"),
                    IdVenta = MpPointPg.Entero(dr, "idventa"),
                    PaymentIdMp = MpPointPg.Texto(dr, "paymentidmp"),
                    MontoMp = dr["montomp"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["montomp"]),
                    MontoCarniSys = dr["montocarnisys"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["montocarnisys"]),
                    Detalle = MpPointPg.Texto(dr, "detalle"),
                    RevisadoUtc = MpPointPg.Fecha(dr, "revisadoutc"),
                    IdUsuarioRevisado = MpPointPg.Entero(dr, "idusuariorevisado")
                },
                p => { p.AddWithValue("d", desde.Date); p.AddWithValue("h", hasta.Date); p.AddWithValue("todos", incluirRevisados); });
        }

        public void MarcarRevisado(long id, int idUsuario)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE mp_conciliacion_items SET revisadoutc = now(), idusuariorevisado = @u WHERE id = @id AND revisadoutc IS NULL;",
                p => { p.AddWithValue("id", id); p.AddWithValue("u", idUsuario); });
        }
    }
}
