using System;
using System.Collections.Generic;
using Npgsql;

namespace DatosPostgres
{
    // Points (mp_points), sucursales de Mercado Pago (mp_tiendas) y cobros (mp_cobros + mp_cobros_eventos).
    // Mercado Pago Point por titular, etapa 2 (2026-12-15) -- detalle en docs/03-modulos/mercadopago-point.md.
    // Todo con RLS por la empresa de la sesion (DbPg abre con app.id_empresa).
    public class MpPointPg : Contratos.IMpPointRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public MpPointPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        private const string ColumnasPoint = @"
            id, idempresa, idtitular, idsucursal, terminalidmp, alias, activo, modooperacion, storeidmp, posidmp,
            externalposidmp, origen, ultimapruebautc, ultimapruebaresultado, creadoutc, actualizadoutc";

        private static Entidades.MpPoint MapearPoint(System.Data.IDataRecord dr)
        {
            return new Entidades.MpPoint
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                IdTitular = Convert.ToInt32(dr["idtitular"]),
                IdSucursal = Entero(dr, "idsucursal"),
                TerminalIdMp = Texto(dr, "terminalidmp"),
                Alias = Convert.ToString(dr["alias"]),
                Activo = Convert.ToBoolean(dr["activo"]),
                ModoOperacion = Texto(dr, "modooperacion"),
                StoreIdMp = Texto(dr, "storeidmp"),
                PosIdMp = Texto(dr, "posidmp"),
                ExternalPosIdMp = Texto(dr, "externalposidmp"),
                Origen = Convert.ToString(dr["origen"]),
                UltimaPruebaUtc = Fecha(dr, "ultimapruebautc"),
                UltimaPruebaResultado = Texto(dr, "ultimapruebaresultado"),
                CreadoUtc = Fecha(dr, "creadoutc") ?? DateTime.MinValue,
                ActualizadoUtc = Fecha(dr, "actualizadoutc") ?? DateTime.MinValue
            };
        }

        internal static string Texto(System.Data.IDataRecord dr, string col) =>
            dr[col] == DBNull.Value ? null : Convert.ToString(dr[col]);

        internal static int? Entero(System.Data.IDataRecord dr, string col) =>
            dr[col] == DBNull.Value ? (int?)null : Convert.ToInt32(dr[col]);

        internal static DateTime? Fecha(System.Data.IDataRecord dr, string col) =>
            dr[col] == DBNull.Value ? (DateTime?)null : DateTime.SpecifyKind(Convert.ToDateTime(dr[col]), DateTimeKind.Utc);

        internal static object Nulo(object valor) => valor ?? DBNull.Value;

        public List<Entidades.MpPoint> ListarPorTitular(int idTitular)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasPoint + " FROM mp_points WHERE idtitular = @idTitular ORDER BY alias, id;",
                MapearPoint, p => p.AddWithValue("idTitular", idTitular));
        }

        public List<Entidades.MpPoint> Listar()
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasPoint + " FROM mp_points ORDER BY idtitular, alias, id;", MapearPoint);
        }

        public Entidades.MpPoint Obtener(int id)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasPoint + " FROM mp_points WHERE id = @id;",
                MapearPoint, p => p.AddWithValue("id", id));
            return filas.Count > 0 ? filas[0] : null;
        }

        public Entidades.MpPoint ObtenerPorTerminal(string terminalIdMp)
        {
            if (string.IsNullOrEmpty(terminalIdMp)) return null;
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasPoint + " FROM mp_points WHERE terminalidmp = @terminal;",
                MapearPoint, p => p.AddWithValue("terminal", terminalIdMp));
            return filas.Count > 0 ? filas[0] : null;
        }

        private void ParametrosPoint(NpgsqlParameterCollection p, Entidades.MpPoint point)
        {
            p.AddWithValue("idEmpresa", _idEmpresa);
            p.AddWithValue("idTitular", point.IdTitular);
            p.AddWithValue("idSucursal", Nulo(point.IdSucursal));
            p.AddWithValue("terminal", Nulo(point.TerminalIdMp));
            p.AddWithValue("alias", point.Alias ?? "");
            p.AddWithValue("activo", point.Activo);
            p.AddWithValue("modo", Nulo(point.ModoOperacion));
            p.AddWithValue("storeId", Nulo(point.StoreIdMp));
            p.AddWithValue("posId", Nulo(point.PosIdMp));
            p.AddWithValue("externalPosId", Nulo(point.ExternalPosIdMp));
            p.AddWithValue("origen", point.Origen ?? Entidades.MpPoint.OrigenApi);
            p.AddWithValue("pruebaUtc", MpCuentaPg.Utc(point.UltimaPruebaUtc));
            p.AddWithValue("pruebaResultado", Nulo(point.UltimaPruebaResultado));
        }

        public int Crear(Entidades.MpPoint point)
        {
            if (point == null) throw new ArgumentNullException(nameof(point));
            object id = DbPg.Scalar(_connectionString, _idEmpresa, @"
                INSERT INTO mp_points (idempresa, idtitular, idsucursal, terminalidmp, alias, activo, modooperacion,
                                       storeidmp, posidmp, externalposidmp, origen, ultimapruebautc, ultimapruebaresultado)
                VALUES (@idEmpresa, @idTitular, @idSucursal, @terminal, @alias, @activo, @modo,
                        @storeId, @posId, @externalPosId, @origen, @pruebaUtc, @pruebaResultado)
                RETURNING id;",
                p => ParametrosPoint(p, point));
            return Convert.ToInt32(id);
        }

        public void Actualizar(Entidades.MpPoint point)
        {
            if (point == null) throw new ArgumentNullException(nameof(point));
            int filas = DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE mp_points
                   SET idtitular = @idTitular, idsucursal = @idSucursal, terminalidmp = @terminal, alias = @alias,
                       activo = @activo, modooperacion = @modo, storeidmp = @storeId, posidmp = @posId,
                       externalposidmp = @externalPosId, origen = @origen, ultimapruebautc = @pruebaUtc,
                       ultimapruebaresultado = @pruebaResultado, actualizadoutc = now()
                 WHERE id = @id;",
                p => { ParametrosPoint(p, point); p.AddWithValue("id", point.Id); });
            if (filas != 1) throw new InvalidOperationException("El Point " + point.Id + " no existe en la empresa.");
        }

        public void Eliminar(int id)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, "DELETE FROM mp_points WHERE id = @id;",
                p => p.AddWithValue("id", id));
        }

        public bool TieneCobros(int idPoint)
        {
            object r = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT EXISTS (SELECT 1 FROM mp_cobros WHERE idpoint = @id);", p => p.AddWithValue("id", idPoint));
            return Convert.ToBoolean(r);
        }

        private const string ColumnasTienda = @"
            id, idempresa, idtitular, idsucursal, storeidmp, externalid, nombre, calle, numero, ciudad, provincia,
            latitud, longitud, referencia, idusuario, creadoutc";

        private static Entidades.MpTienda MapearTienda(System.Data.IDataRecord dr)
        {
            return new Entidades.MpTienda
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                IdTitular = Convert.ToInt32(dr["idtitular"]),
                IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                StoreIdMp = Convert.ToString(dr["storeidmp"]),
                ExternalId = Convert.ToString(dr["externalid"]),
                Nombre = Convert.ToString(dr["nombre"]),
                Calle = Convert.ToString(dr["calle"]),
                Numero = Convert.ToString(dr["numero"]),
                Ciudad = Convert.ToString(dr["ciudad"]),
                Provincia = Convert.ToString(dr["provincia"]),
                Latitud = Convert.ToDecimal(dr["latitud"]),
                Longitud = Convert.ToDecimal(dr["longitud"]),
                Referencia = Texto(dr, "referencia"),
                IdUsuario = Convert.ToInt32(dr["idusuario"]),
                CreadoUtc = Fecha(dr, "creadoutc") ?? DateTime.MinValue
            };
        }

        public List<Entidades.MpTienda> ListarTiendas(int idTitular)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasTienda + " FROM mp_tiendas WHERE idtitular = @idTitular ORDER BY idsucursal;",
                MapearTienda, p => p.AddWithValue("idTitular", idTitular));
        }

        public Entidades.MpTienda ObtenerTienda(int idTitular, int idSucursal)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + ColumnasTienda + " FROM mp_tiendas WHERE idtitular = @idTitular AND idsucursal = @idSucursal;",
                MapearTienda, p => { p.AddWithValue("idTitular", idTitular); p.AddWithValue("idSucursal", idSucursal); });
            return filas.Count > 0 ? filas[0] : null;
        }

        public int CrearTienda(Entidades.MpTienda tienda)
        {
            if (tienda == null) throw new ArgumentNullException(nameof(tienda));
            object id = DbPg.Scalar(_connectionString, _idEmpresa, @"
                INSERT INTO mp_tiendas (idempresa, idtitular, idsucursal, storeidmp, externalid, nombre, calle, numero,
                                        ciudad, provincia, latitud, longitud, referencia, idusuario)
                VALUES (@idEmpresa, @idTitular, @idSucursal, @storeId, @externalId, @nombre, @calle, @numero,
                        @ciudad, @provincia, @latitud, @longitud, @referencia, @idUsuario)
                RETURNING id;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idTitular", tienda.IdTitular);
                    p.AddWithValue("idSucursal", tienda.IdSucursal);
                    p.AddWithValue("storeId", tienda.StoreIdMp);
                    p.AddWithValue("externalId", tienda.ExternalId);
                    p.AddWithValue("nombre", tienda.Nombre);
                    p.AddWithValue("calle", tienda.Calle);
                    p.AddWithValue("numero", tienda.Numero);
                    p.AddWithValue("ciudad", tienda.Ciudad);
                    p.AddWithValue("provincia", tienda.Provincia);
                    p.AddWithValue("latitud", tienda.Latitud);
                    p.AddWithValue("longitud", tienda.Longitud);
                    p.AddWithValue("referencia", Nulo(tienda.Referencia));
                    p.AddWithValue("idUsuario", tienda.IdUsuario);
                });
            return Convert.ToInt32(id);
        }
    }

    // Cobros con Mercado Pago (mp_cobros) y su auditoria (mp_cobros_eventos), con RLS.
    public class MpCobroPg : Contratos.IMpCobroRepository
    {
        private const string IndicePointAbierto = "ux_mp_cobros_point_abierto";

        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public MpCobroPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        private const string Columnas = @"
            id, idempresa, idsucursal, idtitular, idpoint, iddispositivo, idusuario, modo, monto, formapago, estado,
            statusdetail, expirautc, idempotencykey, mporderid, externalreference, paymentidmp, montoaprobado,
            tarjetamarca, tarjetaultimos4, cuotas, snapshot::text AS snapshot, clientidventa, nrooperacionmanual, idventa,
            idtitularfactura, recogidoutc, ultimaconsultamputc, errorventa, paymentidconciliado, conciliacion,
            cajacerrada, creadoutc, actualizadoutc";

        private static Entidades.MpCobro Mapear(System.Data.IDataRecord dr)
        {
            return new Entidades.MpCobro
            {
                Id = Convert.ToInt32(dr["id"]),
                IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                IdSucursal = Convert.ToInt32(dr["idsucursal"]),
                IdTitular = Convert.ToInt32(dr["idtitular"]),
                IdPoint = MpPointPg.Entero(dr, "idpoint"),
                IdDispositivo = MpPointPg.Entero(dr, "iddispositivo"),
                IdUsuario = Convert.ToInt32(dr["idusuario"]),
                Modo = Convert.ToString(dr["modo"]),
                Monto = Convert.ToDecimal(dr["monto"]),
                FormaPago = Convert.ToString(dr["formapago"]),
                Estado = Convert.ToString(dr["estado"]),
                StatusDetail = MpPointPg.Texto(dr, "statusdetail"),
                ExpiraUtc = MpPointPg.Fecha(dr, "expirautc"),
                IdempotencyKey = (Guid)dr["idempotencykey"],
                MpOrderId = MpPointPg.Texto(dr, "mporderid"),
                ExternalReference = MpPointPg.Texto(dr, "externalreference"),
                PaymentIdMp = MpPointPg.Texto(dr, "paymentidmp"),
                MontoAprobado = dr["montoaprobado"] == DBNull.Value ? (decimal?)null : Convert.ToDecimal(dr["montoaprobado"]),
                TarjetaMarca = MpPointPg.Texto(dr, "tarjetamarca"),
                TarjetaUltimos4 = MpPointPg.Texto(dr, "tarjetaultimos4"),
                Cuotas = MpPointPg.Entero(dr, "cuotas"),
                Snapshot = Convert.ToString(dr["snapshot"]),
                ClientIdVenta = MpPointPg.Texto(dr, "clientidventa"),
                NroOperacionManual = MpPointPg.Texto(dr, "nrooperacionmanual"),
                IdVenta = MpPointPg.Entero(dr, "idventa"),
                IdTitularFactura = MpPointPg.Entero(dr, "idtitularfactura"),
                RecogidoUtc = MpPointPg.Fecha(dr, "recogidoutc"),
                UltimaConsultaMpUtc = MpPointPg.Fecha(dr, "ultimaconsultamputc"),
                ErrorVenta = MpPointPg.Texto(dr, "errorventa"),
                PaymentIdConciliado = MpPointPg.Texto(dr, "paymentidconciliado"),
                Conciliacion = MpPointPg.Texto(dr, "conciliacion"),
                CajaCerrada = dr["cajacerrada"] != DBNull.Value && Convert.ToBoolean(dr["cajacerrada"]),
                CreadoUtc = MpPointPg.Fecha(dr, "creadoutc") ?? DateTime.MinValue,
                ActualizadoUtc = MpPointPg.Fecha(dr, "actualizadoutc") ?? DateTime.MinValue
            };
        }

        public bool TryCrear(Entidades.MpCobro cobro, out int idCobro)
        {
            if (cobro == null) throw new ArgumentNullException(nameof(cobro));
            idCobro = 0;
            try
            {
                // El id se toma de la secuencia antes del INSERT para que external_reference (cs-{empresa}-{id}) quede
                // escrito en la misma sentencia: nunca hay un cobro sin referencia.
                object id = DbPg.Scalar(_connectionString, _idEmpresa, @"
                    WITH nuevo AS (SELECT nextval(pg_get_serial_sequence('mp_cobros', 'id'))::int AS id)
                    INSERT INTO mp_cobros (id, idempresa, idsucursal, idtitular, idpoint, iddispositivo, idusuario, modo,
                                           monto, formapago, estado, expirautc, idempotencykey, externalreference, snapshot,
                                           clientidventa, nrooperacionmanual, idventa)
                    SELECT nuevo.id, @idEmpresa, @idSucursal, @idTitular, @idPoint, @idDispositivo, @idUsuario, @modo,
                           @monto, @formaPago, @estado, @expira, @idempotency, 'cs-' || @idEmpresa || '-' || nuevo.id,
                           @snapshot::jsonb, @clientId, @nroOperacion, @idVenta
                      FROM nuevo
                    RETURNING id;",
                    p =>
                    {
                        p.AddWithValue("idEmpresa", _idEmpresa);
                        p.AddWithValue("idSucursal", cobro.IdSucursal);
                        p.AddWithValue("idTitular", cobro.IdTitular);
                        p.AddWithValue("idPoint", MpPointPg.Nulo(cobro.IdPoint));
                        p.AddWithValue("idDispositivo", MpPointPg.Nulo(cobro.IdDispositivo));
                        p.AddWithValue("idUsuario", cobro.IdUsuario);
                        p.AddWithValue("modo", cobro.Modo);
                        p.AddWithValue("monto", cobro.Monto);
                        p.AddWithValue("formaPago", cobro.FormaPago);
                        p.AddWithValue("estado", cobro.Estado ?? Entidades.MpCobro.EstadoCreada);
                        p.AddWithValue("expira", MpCuentaPg.Utc(cobro.ExpiraUtc));
                        p.AddWithValue("idempotency", cobro.IdempotencyKey);
                        p.AddWithValue("snapshot", string.IsNullOrEmpty(cobro.Snapshot) ? "{}" : cobro.Snapshot);
                        p.Add(new NpgsqlParameter("clientId", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(cobro.ClientIdVenta) });
                        p.Add(new NpgsqlParameter("nroOperacion", NpgsqlTypes.NpgsqlDbType.Varchar) { Value = MpPointPg.Nulo(cobro.NroOperacionManual) });
                        p.Add(new NpgsqlParameter("idVenta", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(cobro.IdVenta) });
                    });
                idCobro = Convert.ToInt32(id);
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation
                                               && ex.ConstraintName == IndicePointAbierto)
            {
                // Ya hay una orden abierta en ese Point: lo decide quien llama (avisar / ofrecer cancelarla).
                return false;
            }
        }

        public Entidades.MpCobro Obtener(int idCobro)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + " FROM mp_cobros WHERE id = @id;", Mapear, p => p.AddWithValue("id", idCobro));
            return filas.Count > 0 ? filas[0] : null;
        }

        public Entidades.MpCobro ObtenerAbiertoDePoint(int idPoint)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE idpoint = @id AND modo IN ('integrado', 'prueba') AND estado IN ('creada', 'en_point');",
                Mapear, p => p.AddWithValue("id", idPoint));
            return filas.Count > 0 ? filas[0] : null;
        }

        public void GuardarOrden(int idCobro, string mpOrderId)
        {
            if (string.IsNullOrEmpty(mpOrderId)) throw new ArgumentException("orden vacia", nameof(mpOrderId));
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE mp_cobros SET mporderid = @orden, actualizadoutc = now() WHERE id = @id;",
                p => { p.AddWithValue("orden", mpOrderId); p.AddWithValue("id", idCobro); });
        }

        public bool PasoPorEstado(int idCobro, string estado)
        {
            object r = DbPg.Scalar(_connectionString, _idEmpresa,
                "SELECT EXISTS (SELECT 1 FROM mp_cobros_eventos WHERE idcobro = @id AND estadonuevo = @estado);",
                p => { p.AddWithValue("id", idCobro); p.AddWithValue("estado", estado); });
            return Convert.ToBoolean(r);
        }

        public void Cambiar(int idCobro, Entidades.MpCobroCambio cambio)
        {
            CambiarInterno(idCobro, null, cambio);
        }

        public bool CambiarSiEstado(int idCobro, string[] desde, Entidades.MpCobroCambio cambio)
        {
            if (desde == null || desde.Length == 0) throw new ArgumentException("sin estados de origen", nameof(desde));
            return CambiarInterno(idCobro, desde, cambio) > 0;
        }

        // desde = null: cambia siempre. Con estados: solo si el cobro (bloqueado) esta en alguno; devuelve filas cambiadas.
        private int CambiarInterno(int idCobro, string[] desde, Entidades.MpCobroCambio cambio)
        {
            if (cambio == null) throw new ArgumentNullException(nameof(cambio));
            if (string.IsNullOrEmpty(cambio.EstadoNuevo)) throw new ArgumentException("estado vacio", nameof(cambio));

            // Una sola sentencia: bloquea la fila, actualiza y deja la auditoria con el estado anterior. Los datos del
            // pago (COALESCE) solo se completan, nunca se borran con un aviso posterior que no los trae.
            object filas = DbPg.Scalar(_connectionString, _idEmpresa, @"
                WITH vieja AS (SELECT id, estado FROM mp_cobros
                                WHERE id = @id AND (@desde::text[] IS NULL OR estado = ANY(@desde::text[])) FOR UPDATE),
                     upd AS (
                        UPDATE mp_cobros c
                           SET estado = @estado,
                               statusdetail = COALESCE(@detalleMp, c.statusdetail),
                               paymentidmp = COALESCE(@paymentId, c.paymentidmp),
                               montoaprobado = COALESCE(@montoAprobado, c.montoaprobado),
                               tarjetamarca = COALESCE(@marca, c.tarjetamarca),
                               tarjetaultimos4 = COALESCE(@ultimos4, c.tarjetaultimos4),
                               cuotas = COALESCE(@cuotas, c.cuotas),
                               ultimaconsultamputc = CASE WHEN @origen IN ('consulta', 'job') THEN now() ELSE c.ultimaconsultamputc END,
                               actualizadoutc = now()
                          FROM vieja
                         WHERE c.id = vieja.id
                        RETURNING c.id, c.idempresa)
                , ev AS (
                INSERT INTO mp_cobros_eventos (idempresa, idcobro, origen, idusuario, estadoanterior, estadonuevo, detalle)
                SELECT upd.idempresa, upd.id, @origen, @idUsuario, vieja.estado, @estado, @detalle
                  FROM upd JOIN vieja ON vieja.id = upd.id
                RETURNING 1)
                SELECT count(*)::int FROM ev;",
                p =>
                {
                    p.AddWithValue("id", idCobro);
                    p.Add(new NpgsqlParameter("desde", NpgsqlTypes.NpgsqlDbType.Array | NpgsqlTypes.NpgsqlDbType.Text) { Value = (object)desde ?? DBNull.Value });
                    p.AddWithValue("estado", cambio.EstadoNuevo);
                    p.Add(new NpgsqlParameter("detalleMp", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(cambio.StatusDetail) });
                    p.Add(new NpgsqlParameter("paymentId", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(cambio.PaymentIdMp) });
                    p.Add(new NpgsqlParameter("montoAprobado", NpgsqlTypes.NpgsqlDbType.Numeric) { Value = MpPointPg.Nulo(cambio.MontoAprobado) });
                    p.Add(new NpgsqlParameter("marca", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(cambio.TarjetaMarca) });
                    p.Add(new NpgsqlParameter("ultimos4", NpgsqlTypes.NpgsqlDbType.Varchar) { Value = MpPointPg.Nulo(cambio.TarjetaUltimos4) });
                    p.Add(new NpgsqlParameter("cuotas", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(cambio.Cuotas) });
                    p.Add(new NpgsqlParameter("origen", NpgsqlTypes.NpgsqlDbType.Varchar) { Value = cambio.Origen ?? "admin" });
                    p.Add(new NpgsqlParameter("idUsuario", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(cambio.IdUsuario) });
                    p.Add(new NpgsqlParameter("detalle", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(cambio.Detalle) });
                });
            return Convert.ToInt32(filas);
        }

        // ------------------------------------------------------------------ etapa 3: cobro desde el POS

        public Entidades.MpCobro ObtenerPorClientId(string clientIdVenta)
        {
            if (string.IsNullOrEmpty(clientIdVenta)) return null;
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE clientidventa = @c AND modo = 'integrado' ORDER BY id DESC LIMIT 1;",
                Mapear, p => p.AddWithValue("c", clientIdVenta));
            return filas.Count > 0 ? filas[0] : null;
        }

        public Entidades.MpCobro ObtenerPorVenta(int idVenta)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + " FROM mp_cobros WHERE idventa = @v ORDER BY id DESC LIMIT 1;",
                Mapear, p => p.AddWithValue("v", idVenta));
            return filas.Count > 0 ? filas[0] : null;
        }

        public bool AsignarVenta(int idCobro, int idVenta, string origen, int? idUsuario, bool cajaCerrada)
        {
            object filas = DbPg.Scalar(_connectionString, _idEmpresa, @"
                WITH upd AS (
                    UPDATE mp_cobros SET idventa = @venta, errorventa = NULL, cajacerrada = @cajacerrada, actualizadoutc = now()
                     WHERE id = @id AND idventa IS NULL
                    RETURNING id, idempresa, estado),
                ev AS (
                    INSERT INTO mp_cobros_eventos (idempresa, idcobro, origen, idusuario, estadoanterior, estadonuevo, detalle)
                    SELECT idempresa, id, @origen, @usuario, estado, estado,
                           'Venta #' || @venta || ' creada' || CASE WHEN @cajacerrada THEN ' (con la caja ya cerrada)' ELSE '' END
                      FROM upd
                    RETURNING 1)
                SELECT count(*)::int FROM ev;",
                p =>
                {
                    p.AddWithValue("id", idCobro);
                    p.AddWithValue("venta", idVenta);
                    p.AddWithValue("cajacerrada", cajaCerrada);
                    p.AddWithValue("origen", origen ?? "pos");
                    p.Add(new NpgsqlParameter("usuario", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idUsuario) });
                });
            return Convert.ToInt32(filas) > 0;
        }

        public void GuardarErrorVenta(int idCobro, string error, string origen)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                WITH upd AS (
                    UPDATE mp_cobros SET errorventa = @error, actualizadoutc = now() WHERE id = @id
                    RETURNING id, idempresa, estado)
                INSERT INTO mp_cobros_eventos (idempresa, idcobro, origen, estadoanterior, estadonuevo, detalle)
                SELECT idempresa, id, @origen, estado, estado, 'No se pudo crear la venta: ' || @error
                  FROM upd WHERE @error IS NOT NULL;",
                p =>
                {
                    p.AddWithValue("id", idCobro);
                    p.Add(new NpgsqlParameter("error", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(error) });
                    p.AddWithValue("origen", origen ?? "consulta");
                });
        }

        public void RegistrarConsulta(int idCobro)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE mp_cobros SET ultimaconsultamputc = now() WHERE id = @id;", p => p.AddWithValue("id", idCobro));
        }

        public void MarcarRecogido(int idCobro)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE mp_cobros SET recogidoutc = now(), actualizadoutc = now() WHERE id = @id AND recogidoutc IS NULL;",
                p => p.AddWithValue("id", idCobro));
        }

        public List<Entidades.MpCobro> ListarSinRecoger(int idSucursal, int? idDispositivo, int idUsuario)
        {
            // Con PC autorizada: los de esa PC. Sin PC autorizada: los del usuario en esa sucursal.
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE modo = 'integrado' AND estado = 'aprobada' AND idventa IS NOT NULL AND recogidoutc IS NULL
                    AND idsucursal = @suc
                    AND ((@disp::int IS NOT NULL AND iddispositivo = @disp::int)
                      OR (@disp::int IS NULL AND iddispositivo IS NULL AND idusuario = @usu))
                    AND creadoutc > now() - interval '2 days'
                  ORDER BY id;",
                Mapear, p =>
                {
                    p.AddWithValue("suc", idSucursal);
                    p.Add(new NpgsqlParameter("disp", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idDispositivo) });
                    p.AddWithValue("usu", idUsuario);
                });
        }

        public List<Entidades.MpCobro> ListarParaConsultar(DateTime antesDeUtc, int maximo)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE modo = 'integrado'
                    AND (estado IN ('creada', 'en_point', 'accion_requerida') OR (estado = 'aprobada' AND idventa IS NULL))
                    AND COALESCE(ultimaconsultamputc, creadoutc) < @antes
                    AND creadoutc > now() - interval '7 days'
                  ORDER BY id LIMIT @max;",
                Mapear, p => { p.AddWithValue("antes", MpCuentaPg.Utc(antesDeUtc)); p.AddWithValue("max", maximo); });
        }

        public void RegistrarTitularFactura(int idVenta, int idTitular, int? idUsuario)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                WITH upd AS (
                    UPDATE mp_cobros SET idtitularfactura = @tit, actualizadoutc = now()
                     WHERE idventa = @venta AND modo IN ('integrado', 'manual')
                    RETURNING id, idempresa, estado, idtitular)
                INSERT INTO mp_cobros_eventos (idempresa, idcobro, origen, idusuario, estadoanterior, estadonuevo, detalle)
                SELECT idempresa, id, 'pos', @usuario, estado, estado,
                       'Facturada con otro titular (#' || @tit || ') distinto del que cobro (#' || idtitular || ')'
                  FROM upd WHERE idtitular <> @tit;",
                p =>
                {
                    p.AddWithValue("venta", idVenta);
                    p.AddWithValue("tit", idTitular);
                    p.Add(new NpgsqlParameter("usuario", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idUsuario) });
                });
        }

        public List<Entidades.MpCobro> Listar(DateTime desdeUtc, DateTime hastaUtc, int? idSucursal, string estado)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE modo IN ('integrado', 'manual') AND creadoutc >= @desde AND creadoutc < @hasta
                    AND (@suc::int IS NULL OR idsucursal = @suc::int)
                    AND (@estado::text IS NULL OR estado = @estado::text
                         OR (@estado::text = 'sin_venta' AND estado = 'aprobada' AND idventa IS NULL))
                  ORDER BY id DESC LIMIT 1000;",
                Mapear, p =>
                {
                    p.AddWithValue("desde", MpCuentaPg.Utc(desdeUtc));
                    p.AddWithValue("hasta", MpCuentaPg.Utc(hastaUtc));
                    p.Add(new NpgsqlParameter("suc", NpgsqlTypes.NpgsqlDbType.Integer) { Value = MpPointPg.Nulo(idSucursal) });
                    p.Add(new NpgsqlParameter("estado", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(string.IsNullOrEmpty(estado) ? null : estado) });
                });
        }

        public List<Contratos.MpCobroEventoFila> ListarEventos(int idCobro)
        {
            return DbPg.Reader(_connectionString, _idEmpresa, @"
                SELECT fechautc, origen, idusuario, estadoanterior, estadonuevo, detalle
                  FROM mp_cobros_eventos WHERE idcobro = @id ORDER BY id;",
                dr => new Contratos.MpCobroEventoFila
                {
                    FechaUtc = MpPointPg.Fecha(dr, "fechautc") ?? DateTime.MinValue,
                    Origen = Convert.ToString(dr["origen"]),
                    IdUsuario = MpPointPg.Entero(dr, "idusuario"),
                    EstadoAnterior = MpPointPg.Texto(dr, "estadoanterior"),
                    EstadoNuevo = Convert.ToString(dr["estadonuevo"]),
                    Detalle = MpPointPg.Texto(dr, "detalle")
                },
                p => p.AddWithValue("id", idCobro));
        }

        public List<Entidades.MpCobro> ListarParaConciliar(int idTitular, DateTime desdeUtc, DateTime hastaUtc)
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + @" FROM mp_cobros
                  WHERE idtitular = @tit AND creadoutc >= @desde AND creadoutc < @hasta
                    AND ((modo = 'integrado' AND estado IN ('aprobada', 'revisar', 'devuelta')) OR modo = 'manual')
                  ORDER BY id;",
                Mapear, p =>
                {
                    p.AddWithValue("tit", idTitular);
                    p.AddWithValue("desde", MpCuentaPg.Utc(desdeUtc));
                    p.AddWithValue("hasta", MpCuentaPg.Utc(hastaUtc));
                });
        }

        public bool MarcarConciliado(int idCobro, string resultado, string paymentIdMp)
        {
            try
            {
                DbPg.NonQuery(_connectionString, _idEmpresa, @"
                    UPDATE mp_cobros SET conciliacion = @res, paymentidconciliado = @pago, conciliacionutc = now(),
                           actualizadoutc = now()
                     WHERE id = @id;",
                    p =>
                    {
                        p.AddWithValue("id", idCobro);
                        p.AddWithValue("res", resultado);
                        p.Add(new NpgsqlParameter("pago", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpPointPg.Nulo(paymentIdMp) });
                    });
                return true;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                // Ese pago ya concilia otro cobro: quien llama lo deja como diferencia.
                return false;
            }
        }
    }
}
