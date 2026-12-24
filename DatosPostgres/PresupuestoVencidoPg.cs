using System;
using System.Collections.Generic;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Avisos de presupuestos por vencer o vencidos, su extension y su descarte por usuario. Ver Contratos.IPresupuestoVencidoRepository y docs/DECISIONS.md
    // (2026-12-23 y 2026-12-24 (d)). El refid del aviso es idexpendio * 100.000.000 + yyyymmdd de la caducidad: si se extiende y vuelve a
    // vencer, la fecha es otra y se crea un aviso nuevo.
    public class PresupuestoVencidoPg : Contratos.IPresupuestoVencidoRepository
    {
        // Mismo valor que Negocio.SectorPuntoExpendio.Presupuesto (DatosPostgres no referencia Negocio).
        private const string SectorPresupuesto = "PRESUPUESTO";

        // Ultimo dia de validez; los presupuestos viejos no lo tienen guardado y usan vigencia + dias por defecto.
        private const string Caduca = "COALESCE(e.fechacaducidad, e.fechaexpendio::date + @diasDefecto)";
        private const string RefId = "(e.idexpendio::bigint * 100000000 + to_char(" + Caduca + ", 'YYYYMMDD')::bigint)";

        // Presupuesto que todavia se puede modificar (misma condicion que VentaPg.actualizarExpendio).
        private const string Modificable = "upper(btrim(e.sector)) = @sector AND COALESCE(e.idventa, 0) = 0";

        // Queda al menos un producto no reemplazado por otro presupuesto del mismo cliente, mas reciente y ya vigente: si no
        // queda ninguno, extenderlo no serviria (Negocio.PresupuestosCliente.Evaluar usa siempre el mas reciente).
        private const string ConProductosPropios = @"EXISTS (
            SELECT 1 FROM lineaexpendio le
            WHERE le.idexpendio = e.idexpendio
              AND NOT EXISTS (
                SELECT 1 FROM expendios o
                JOIN lineaexpendio lo ON lo.idexpendio = o.idexpendio AND lo.idcorte = le.idcorte
                WHERE upper(btrim(o.sector)) = @sector
                  AND o.fechaexpendio < @hoy + 1
                  AND (o.fechaexpendio, o.idexpendio) > (e.fechaexpendio, e.idexpendio)
                  AND (o.idpersona = e.idpersona
                       OR ((o.idpersona IS NULL OR e.idpersona IS NULL)
                           AND btrim(COALESCE(e.identificacionexpendio, '')) <> ''
                           AND upper(unaccent(btrim(o.identificacionexpendio))) = upper(unaccent(btrim(e.identificacionexpendio)))))))";

        // El usuario descarto el presupuesto del aviso "n" (por presupuesto y no por aviso: vale aunque se extienda).
        private const string DescartadoPorUsuario = @"EXISTS (
            SELECT 1 FROM presupuestoavisodescartado d
            WHERE d.idempresa = n.idempresa AND d.idusuario = @idUsuario AND d.idexpendio = n.refid / 100000000)";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public PresupuestoVencidoPg(string connectionString, int idEmpresa)
        {
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        private void ParametrosComunes(Npgsql.NpgsqlParameterCollection p)
        {
            p.AddWithValue("idEmpresa", _idEmpresa);
            p.AddWithValue("tipo", Entidades.Notificacion.TipoPresupuestoVencido);
        }

        private static void ParametroSucursal(Npgsql.NpgsqlParameterCollection p, int? idSucursal) =>
            p.AddWithValue("idSucursal", NpgsqlDbType.Integer, idSucursal.HasValue ? (object)idSucursal.Value : DBNull.Value);

        public void SincronizarAvisos(DateTime hoy, int diasHaciaAtras, int diasDeAnticipacion, int diasValidezPorDefecto)
        {
            // 1) Cerrar los que ya no corresponden (sin persona en atendidapor: los cierra el sistema).
            // 2) Renovar una vez por dia los que siguen: la campana lee los mas recientes y no tienen que quedar tapados.
            // 3) Crear los que faltan. El indice unico (idempresa, tipo, refid) evita duplicados entre pestañas.
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE notificaciones n SET atendidaen = now()
                WHERE n.idempresa = @idEmpresa AND n.tipo = @tipo AND n.atendidaen IS NULL
                  AND NOT EXISTS (SELECT 1 FROM expendios e
                                  WHERE e.idempresa = @idEmpresa AND e.idexpendio = n.refid / 100000000
                                    AND " + RefId + " = n.refid AND " + Modificable + " AND " + ConProductosPropios + @");

                UPDATE notificaciones SET actualizado = now()
                WHERE idempresa = @idEmpresa AND tipo = @tipo AND atendidaen IS NULL AND COALESCE(actualizado, creado) < @hoy;

                INSERT INTO notificaciones (idempresa, idsucursal, tipo, severidad, titulo, mensaje, refid, creado, actualizado)
                SELECT e.idempresa, e.idsucursal, @tipo, 'ADVERTENCIA',
                       'Vence el presupuesto de ' || COALESCE(NULLIF(btrim(e.identificacionexpendio), ''), 'un cliente sin nombre'),
                       'Presupuesto N° ' || e.idexpendio || ', válido hasta el ' || to_char(" + Caduca + @", 'DD/MM/YYYY') || '. ¿Lo querés extender?',
                       " + RefId + @", now(), now()
                FROM expendios e
                WHERE e.idempresa = @idEmpresa AND " + Modificable + @"
                  AND " + Caduca + @" BETWEEN @hoy - @diasAtras AND @hoy + @diasAntes
                  AND " + ConProductosPropios + @"
                ON CONFLICT (idempresa, tipo, refid) DO UPDATE SET atendidaen = NULL, actualizado = now()
                -- Reabre solo lo que cerro el sistema (paso 1) y vuelve a corresponder; lo que decidio una persona no.
                WHERE notificaciones.atendidaen IS NOT NULL AND notificaciones.atendidapor IS NULL;",
                p =>
                {
                    ParametrosComunes(p);
                    p.AddWithValue("sector", SectorPresupuesto);
                    p.AddWithValue("hoy", NpgsqlDbType.Date, hoy.Date);
                    p.AddWithValue("diasAtras", diasHaciaAtras);
                    p.AddWithValue("diasAntes", diasDeAnticipacion);
                    p.AddWithValue("diasDefecto", diasValidezPorDefecto);
                });
        }

        public List<Entidades.Notificacion> ListarPendientes(int? idSucursal, int idUsuario, int maximo)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT n.id, n.severidad, n.titulo, n.mensaje, n.refid, n.creado, n.actualizado
                FROM notificaciones n
                WHERE n.idempresa = @idEmpresa AND n.tipo = @tipo AND n.atendidaen IS NULL
                  AND (@idSucursal IS NULL OR n.idsucursal = @idSucursal)
                  AND NOT " + DescartadoPorUsuario + @"
                ORDER BY COALESCE(n.actualizado, n.creado) DESC, n.id DESC LIMIT @maximo;",
                dr => new Entidades.Notificacion
                {
                    Id = dr.GetInt32(0),
                    Tipo = Entidades.Notificacion.TipoPresupuestoVencido,
                    Severidad = dr.GetString(1),
                    Titulo = dr.GetString(2),
                    Mensaje = dr.GetString(3),
                    RefId = dr.GetInt64(4),
                    Creado = dr.GetDateTime(5),
                    Actualizado = dr.IsDBNull(6) ? (DateTime?)null : dr.GetDateTime(6)
                },
                p =>
                {
                    ParametrosComunes(p);
                    ParametroSucursal(p, idSucursal);
                    p.AddWithValue("idUsuario", idUsuario);
                    p.AddWithValue("maximo", maximo);
                });
        }

        public HashSet<int> IdsDescartados(int idUsuario)
        {
            return new HashSet<int>(DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT n.id FROM notificaciones n
                WHERE n.idempresa = @idEmpresa AND n.tipo = @tipo AND n.atendidaen IS NULL AND " + DescartadoPorUsuario + ";",
                dr => dr.GetInt32(0),
                p =>
                {
                    ParametrosComunes(p);
                    p.AddWithValue("idUsuario", idUsuario);
                }));
        }

        public Entidades.PresupuestoVencido Obtener(int idNotificacion, int? idSucursal, int diasValidezPorDefecto)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT n.id, e.idexpendio, COALESCE(e.identificacionexpendio, ''), e.fechaexpendio, " + Caduca + @",
                       COALESCE(e.importe, 0), (SELECT COUNT(*) FROM lineaexpendio le WHERE le.idexpendio = e.idexpendio)::int,
                       COALESCE(s.sucursal, '')
                FROM notificaciones n
                JOIN expendios e ON e.idempresa = n.idempresa AND e.idexpendio = n.refid / 100000000 AND " + RefId + @" = n.refid
                LEFT JOIN sucursal s ON s.idsucursal = e.idsucursal
                WHERE n.idempresa = @idEmpresa AND n.tipo = @tipo AND n.id = @id AND n.atendidaen IS NULL
                  AND " + Modificable + @"
                  AND (@idSucursal IS NULL OR e.idsucursal = @idSucursal);",
                dr => new Entidades.PresupuestoVencido
                {
                    IdNotificacion = dr.GetInt32(0),
                    IdExpendio = dr.GetInt32(1),
                    Cliente = dr.GetString(2),
                    Vigencia = dr.GetDateTime(3),
                    CaducaEl = dr.GetDateTime(4),
                    Importe = dr.GetDouble(5),
                    CantidadProductos = dr.GetInt32(6),
                    Sucursal = dr.GetString(7)
                },
                p =>
                {
                    ParametrosComunes(p);
                    ParametroSucursal(p, idSucursal);
                    p.AddWithValue("sector", SectorPresupuesto);
                    p.AddWithValue("id", idNotificacion);
                    p.AddWithValue("diasDefecto", diasValidezPorDefecto);
                });
            return filas.Count > 0 ? filas[0] : null;
        }

        public bool Extender(int idNotificacion, int? idSucursal, DateTime nuevaCaducidad, int idUsuario, int diasValidezPorDefecto)
        {
            // Una sola sentencia: primero se cierra el aviso (el UPDATE bloquea la fila, asi dos personas a la vez no
            // extienden dos veces) y solo si se cerro se cambia la fecha. El aviso guarda quien extendio y hasta cuando.
            int filas = DbPg.NonQuery(_connectionString, _idEmpresa, @"
                WITH aviso AS (
                    UPDATE notificaciones n
                    SET atendidapor = @idUsuario, atendidaen = now(),
                        mensaje = n.mensaje || ' Extendido hasta el ' || to_char(@nueva, 'DD/MM/YYYY') || '.'
                    FROM expendios e
                    WHERE n.idempresa = @idEmpresa AND n.tipo = @tipo AND n.id = @id AND n.atendidaen IS NULL
                      AND e.idempresa = n.idempresa AND e.idexpendio = n.refid / 100000000 AND " + RefId + @" = n.refid
                      AND " + Modificable + @"
                      AND (@idSucursal IS NULL OR e.idsucursal = @idSucursal)
                    RETURNING e.idexpendio
                )
                UPDATE expendios x SET fechacaducidad = @nueva FROM aviso WHERE x.idexpendio = aviso.idexpendio;",
                p =>
                {
                    ParametrosComunes(p);
                    ParametroSucursal(p, idSucursal);
                    p.AddWithValue("sector", SectorPresupuesto);
                    p.AddWithValue("id", idNotificacion);
                    p.AddWithValue("idUsuario", idUsuario);
                    p.AddWithValue("nueva", NpgsqlDbType.Date, nuevaCaducidad.Date);
                    p.AddWithValue("diasDefecto", diasValidezPorDefecto);
                });
            return filas > 0;
        }

        public bool Descartar(int idNotificacion, int? idSucursal, int idUsuario)
        {
            return DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO presupuestoavisodescartado (idempresa, idusuario, idexpendio)
                SELECT idempresa, @idUsuario, (refid / 100000000)::int FROM notificaciones
                WHERE idempresa = @idEmpresa AND tipo = @tipo AND id = @id AND atendidaen IS NULL
                  AND (@idSucursal IS NULL OR idsucursal = @idSucursal)
                -- Repetirlo (doble clic, otra pestaña) tambien es un descarte correcto.
                ON CONFLICT (idempresa, idusuario, idexpendio) DO UPDATE SET creado = now();",
                p =>
                {
                    ParametrosComunes(p);
                    ParametroSucursal(p, idSucursal);
                    p.AddWithValue("id", idNotificacion);
                    p.AddWithValue("idUsuario", idUsuario);
                }) > 0;
        }
    }
}
