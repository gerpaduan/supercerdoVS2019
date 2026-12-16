using System;
using System.Collections.Generic;
using Npgsql;

namespace DatosPostgres
{
    // Cuentas de Mercado Pago por titular (mp_cuentas). Mercado Pago Point por titular, 2026-12-15 -- detalle en
    // docs/03-modulos/mercadopago-point.md.
    //
    // Dos implementaciones sobre la misma tabla:
    //  - MpCuentaPg: la de todos los dias, con RLS por la empresa de la sesion.
    //  - MpCuentaJobPg: la del job diario de renovacion, que recorre TODAS las empresas asumiendo el rol restringido
    //    carnisys_mp_tokens_job (migracion 20261215d: solo SELECT/UPDATE en mp_cuentas).
    // Aca solo viajan tokens CIFRADOS: el cifrado/descifrado vive en WebCore (MpTokenCipher) y nunca se loguean.
    public class MpCuentaPg : Contratos.IMpCuentaRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public MpCuentaPg(string connectionString, int idEmpresa)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        internal const string Columnas = @"
            idtitular, idempresa, estado, mpuserid, nombrecuenta, accesstokencifrado, refreshtokencifrado, tokenexpirautc,
            scope, livemode, ultimarenovacionutc, ultimoerror, ultimoerrorutc, proximoreintentoutc, oauthstate,
            oauthverifiercifrado, oauthvenceutc, idusuarioconexion, conectadautc, asistentepaso, creadoutc, actualizadoutc";

        internal static Entidades.MpCuenta Mapear(System.Data.IDataRecord dr)
        {
            return new Entidades.MpCuenta
            {
                IdTitular = Convert.ToInt32(dr["idtitular"]),
                IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                Estado = Convert.ToString(dr["estado"]),
                MpUserId = Texto(dr, "mpuserid"),
                NombreCuenta = Texto(dr, "nombrecuenta"),
                AccessTokenCifrado = Texto(dr, "accesstokencifrado"),
                RefreshTokenCifrado = Texto(dr, "refreshtokencifrado"),
                TokenExpiraUtc = Fecha(dr, "tokenexpirautc"),
                Scope = Texto(dr, "scope"),
                LiveMode = dr["livemode"] == DBNull.Value ? (bool?)null : Convert.ToBoolean(dr["livemode"]),
                UltimaRenovacionUtc = Fecha(dr, "ultimarenovacionutc"),
                UltimoError = Texto(dr, "ultimoerror"),
                UltimoErrorUtc = Fecha(dr, "ultimoerrorutc"),
                ProximoReintentoUtc = Fecha(dr, "proximoreintentoutc"),
                OAuthState = Texto(dr, "oauthstate"),
                OAuthVerifierCifrado = Texto(dr, "oauthverifiercifrado"),
                OAuthVenceUtc = Fecha(dr, "oauthvenceutc"),
                IdUsuarioConexion = dr["idusuarioconexion"] == DBNull.Value ? (int?)null : Convert.ToInt32(dr["idusuarioconexion"]),
                ConectadaUtc = Fecha(dr, "conectadautc"),
                AsistentePaso = Convert.ToInt32(dr["asistentepaso"]),
                CreadoUtc = Fecha(dr, "creadoutc") ?? DateTime.MinValue,
                ActualizadoUtc = Fecha(dr, "actualizadoutc") ?? DateTime.MinValue
            };
        }

        private static string Texto(System.Data.IDataRecord dr, string col) =>
            dr[col] == DBNull.Value ? null : Convert.ToString(dr[col]);

        // timestamptz: Npgsql 8 lo devuelve como DateTime Kind=Utc.
        private static DateTime? Fecha(System.Data.IDataRecord dr, string col) =>
            dr[col] == DBNull.Value ? (DateTime?)null : DateTime.SpecifyKind(Convert.ToDateTime(dr[col]), DateTimeKind.Utc);

        // Npgsql 8 exige Kind=Utc para escribir timestamptz. Todo el modulo trabaja en UTC (DateTime.UtcNow); un valor
        // Local se convierte y uno Unspecified se toma como UTC.
        internal static object Utc(DateTime? valor)
        {
            if (!valor.HasValue) return DBNull.Value;
            DateTime v = valor.Value;
            if (v.Kind == DateTimeKind.Local) return v.ToUniversalTime();
            return DateTime.SpecifyKind(v, DateTimeKind.Utc);
        }

        internal static object Nulo(string valor) => (object)valor ?? DBNull.Value;

        public Entidades.MpCuenta Obtener(int idTitular)
        {
            var filas = DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + " FROM mp_cuentas WHERE idtitular = @idTitular;",
                Mapear, p => p.AddWithValue("idTitular", idTitular));
            return filas.Count > 0 ? filas[0] : null;
        }

        public List<Entidades.MpCuenta> Listar()
        {
            return DbPg.Reader(_connectionString, _idEmpresa,
                "SELECT " + Columnas + " FROM mp_cuentas ORDER BY idtitular;", Mapear);
        }

        public void GuardarInicioConexion(int idTitular, string state, string verifierCifrado, DateTime venceUtc)
        {
            if (string.IsNullOrEmpty(state)) throw new ArgumentException("state vacio", nameof(state));
            if (string.IsNullOrEmpty(verifierCifrado)) throw new ArgumentException("verifier vacio", nameof(verifierCifrado));

            // Upsert: la primera vez crea la fila sin conectar; despues solo pisa el flujo en curso (un state anterior
            // sin usar queda invalidado, que es lo correcto si el admin vuelve a tocar "Conectar").
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO mp_cuentas (idtitular, idempresa, oauthstate, oauthverifiercifrado, oauthvenceutc)
                VALUES (@idTitular, @idEmpresa, @state, @verifier, @vence)
                ON CONFLICT (idtitular) DO UPDATE
                   SET oauthstate = EXCLUDED.oauthstate,
                       oauthverifiercifrado = EXCLUDED.oauthverifiercifrado,
                       oauthvenceutc = EXCLUDED.oauthvenceutc,
                       actualizadoutc = now();",
                p =>
                {
                    p.AddWithValue("idTitular", idTitular);
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("state", state);
                    p.AddWithValue("verifier", verifierCifrado);
                    p.AddWithValue("vence", Utc(venceUtc));
                });
        }

        public Entidades.MpCuenta ConsumirState(string state)
        {
            if (string.IsNullOrEmpty(state)) return null;

            // Un solo UPDATE ... RETURNING: dos callbacks simultaneos con el mismo state no pueden consumirlo los dos
            // (el segundo espera el bloqueo de fila y despues ya no encuentra el state). RETURNING devuelve los valores
            // NUEVOS, por eso el verifier y el vencimiento se leen del CTE con la fila vieja.
            var filas = DbPg.Reader(_connectionString, _idEmpresa, @"
                WITH vieja AS (
                    SELECT idtitular, oauthverifiercifrado, oauthvenceutc
                    FROM mp_cuentas WHERE oauthstate = @state FOR UPDATE
                )
                UPDATE mp_cuentas c
                   SET oauthstate = NULL, oauthverifiercifrado = NULL, oauthvenceutc = NULL, actualizadoutc = now()
                  FROM vieja
                 WHERE c.idtitular = vieja.idtitular
                RETURNING c.idtitular, c.idempresa, c.estado, vieja.oauthverifiercifrado, vieja.oauthvenceutc;",
                dr => new Entidades.MpCuenta
                {
                    IdTitular = Convert.ToInt32(dr["idtitular"]),
                    IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                    Estado = Convert.ToString(dr["estado"]),
                    OAuthState = state,
                    OAuthVerifierCifrado = Texto(dr, "oauthverifiercifrado"),
                    OAuthVenceUtc = Fecha(dr, "oauthvenceutc")
                },
                p => p.AddWithValue("state", state));
            return filas.Count > 0 ? filas[0] : null;
        }

        public void GuardarConexion(int idTitular, Entidades.MpTokensCifrados tokens, int idUsuario)
        {
            if (tokens == null) throw new ArgumentNullException(nameof(tokens));
            int filas = DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE mp_cuentas
                   SET estado = 'conectada', mpuserid = @mpUserId, accesstokencifrado = @access, refreshtokencifrado = @refresh,
                       tokenexpirautc = @expira, scope = @scope, livemode = @liveMode, ultimarenovacionutc = now(),
                       ultimoerror = NULL, ultimoerrorutc = NULL, proximoreintentoutc = NULL,
                       idusuarioconexion = @idUsuario, conectadautc = now(), actualizadoutc = now()
                 WHERE idtitular = @idTitular;",
                p =>
                {
                    p.AddWithValue("idTitular", idTitular);
                    p.AddWithValue("mpUserId", Nulo(tokens.MpUserId));
                    p.AddWithValue("access", tokens.AccessTokenCifrado);
                    p.AddWithValue("refresh", tokens.RefreshTokenCifrado);
                    p.AddWithValue("expira", Utc(tokens.ExpiraUtc));
                    p.AddWithValue("scope", Nulo(tokens.Scope));
                    p.AddWithValue("liveMode", (object)tokens.LiveMode ?? DBNull.Value);
                    p.AddWithValue("idUsuario", idUsuario);
                });
            if (filas != 1) throw new InvalidOperationException("No se encontro la cuenta de Mercado Pago del titular " + idTitular + ".");
        }

        public void GuardarNombreCuenta(int idTitular, string nombre)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa,
                "UPDATE mp_cuentas SET nombrecuenta = @nombre, actualizadoutc = now() WHERE idtitular = @idTitular;",
                p =>
                {
                    p.AddWithValue("idTitular", idTitular);
                    p.AddWithValue("nombre", Nulo(nombre));
                });
        }

        public void GuardarPasoAsistente(int idTitular, int paso)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO mp_cuentas (idtitular, idempresa, asistentepaso)
                VALUES (@idTitular, @idEmpresa, @paso)
                ON CONFLICT (idtitular) DO UPDATE
                   SET asistentepaso = GREATEST(mp_cuentas.asistentepaso, EXCLUDED.asistentepaso),
                       actualizadoutc = now();",
                p =>
                {
                    p.AddWithValue("idTitular", idTitular);
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("paso", paso);
                });
        }

        public void Desconectar(int idTitular)
        {
            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                UPDATE mp_cuentas
                   SET estado = 'sin_conectar', accesstokencifrado = NULL, refreshtokencifrado = NULL, tokenexpirautc = NULL,
                       scope = NULL, ultimoerror = NULL, ultimoerrorutc = NULL, proximoreintentoutc = NULL,
                       oauthstate = NULL, oauthverifiercifrado = NULL, oauthvenceutc = NULL, actualizadoutc = now()
                 WHERE idtitular = @idTitular;",
                p => p.AddWithValue("idTitular", idTitular));
        }

        public Contratos.IMpCuentaBloqueo Bloquear(int idTitular)
        {
            var cn = ConexionPg.AbrirConTenant(_connectionString, _idEmpresa, out var tx);
            return MpCuentaBloqueoPg.Abrir(cn, tx, idTitular);
        }
    }

    // Repositorio del job diario: cruza empresas con el rol restringido carnisys_mp_tokens_job (sin BYPASSRLS; ve todas
    // las filas de mp_cuentas solo por su policy propia y no tiene permisos en ninguna otra tabla).
    public class MpCuentaJobPg : Contratos.IMpCuentaJobRepository
    {
        private readonly string _connectionString;

        public MpCuentaJobPg(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
        }

        // SET LOCAL ROLE: el rol vive y muere con la transaccion; una conexion reciclada por el pool no lo arrastra.
        private NpgsqlConnection AbrirComoJob(out NpgsqlTransaction tx)
        {
            var cn = new NpgsqlConnection(_connectionString);
            cn.Open();
            tx = cn.BeginTransaction();
            using (var cmd = new NpgsqlCommand("SET LOCAL ROLE carnisys_mp_tokens_job;", cn, tx))
                cmd.ExecuteNonQuery();
            return cn;
        }

        public List<Entidades.MpCuenta> ListarParaRenovar(DateTime limiteUtc, DateTime ahoraUtc)
        {
            var resultado = new List<Entidades.MpCuenta>();
            using (var cn = AbrirComoJob(out var tx))
            {
                // 'error' entra tambien: es un fallo transitorio que se reintenta. 'vencida' no: necesita reconectar.
                using (var cmd = new NpgsqlCommand("SELECT " + MpCuentaPg.Columnas + @"
                    FROM mp_cuentas
                    WHERE estado IN ('conectada', 'error')
                      AND refreshtokencifrado IS NOT NULL
                      AND (tokenexpirautc IS NULL OR tokenexpirautc < @limite)
                      AND (proximoreintentoutc IS NULL OR proximoreintentoutc <= @ahora)
                    ORDER BY tokenexpirautc NULLS FIRST;", cn, tx))
                {
                    cmd.Parameters.AddWithValue("limite", MpCuentaPg.Utc(limiteUtc));
                    cmd.Parameters.AddWithValue("ahora", MpCuentaPg.Utc(ahoraUtc));
                    using (var dr = cmd.ExecuteReader())
                        while (dr.Read()) resultado.Add(MpCuentaPg.Mapear(dr));
                }
                tx.Commit();
            }
            return resultado;
        }

        public List<Entidades.MpCuenta> ListarConectadas()
        {
            var resultado = new List<Entidades.MpCuenta>();
            using (var cn = AbrirComoJob(out var tx))
            {
                using (var cmd = new NpgsqlCommand(@"
                    SELECT idempresa, idtitular, mpuserid, estado FROM mp_cuentas
                     WHERE estado IN ('conectada', 'error') ORDER BY idempresa, idtitular;", cn, tx))
                using (var dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                        resultado.Add(new Entidades.MpCuenta
                        {
                            IdEmpresa = Convert.ToInt32(dr["idempresa"]),
                            IdTitular = Convert.ToInt32(dr["idtitular"]),
                            MpUserId = dr["mpuserid"] == DBNull.Value ? null : Convert.ToString(dr["mpuserid"]),
                            Estado = Convert.ToString(dr["estado"])
                        });
                }
                tx.Commit();
            }
            return resultado;
        }

        public Contratos.IMpCuentaBloqueo Bloquear(int idTitular)
        {
            var cn = AbrirComoJob(out var tx);
            return MpCuentaBloqueoPg.Abrir(cn, tx, idTitular);
        }
    }

    // Fila de mp_cuentas bloqueada (SELECT ... FOR UPDATE) dentro de la transaccion de la conexion que recibe. El refresh
    // token de Mercado Pago rota en cada renovacion: el nuevo se guarda en ESTA transaccion y recien Confirmar() suelta
    // el bloqueo, asi otra renovacion simultanea espera y despues lee el token ya nuevo.
    internal sealed class MpCuentaBloqueoPg : Contratos.IMpCuentaBloqueo
    {
        private readonly NpgsqlConnection _cn;
        private readonly NpgsqlTransaction _tx;
        private bool _confirmado;

        public Entidades.MpCuenta Cuenta { get; }

        private MpCuentaBloqueoPg(NpgsqlConnection cn, NpgsqlTransaction tx, Entidades.MpCuenta cuenta)
        {
            _cn = cn;
            _tx = tx;
            Cuenta = cuenta;
        }

        // Devuelve null (y cierra la conexion) si la cuenta no existe o no es visible para esta conexion.
        internal static MpCuentaBloqueoPg Abrir(NpgsqlConnection cn, NpgsqlTransaction tx, int idTitular)
        {
            try
            {
                // Sin transaccion propia (TransactionScope ambiente) el FOR UPDATE no tendria un final controlado aca.
                if (tx == null) throw new InvalidOperationException("La renovacion del token de Mercado Pago no puede correr dentro de un TransactionScope.");

                Entidades.MpCuenta cuenta = null;
                using (var cmd = new NpgsqlCommand("SELECT " + MpCuentaPg.Columnas + " FROM mp_cuentas WHERE idtitular = @idTitular FOR UPDATE;", cn, tx))
                {
                    cmd.Parameters.AddWithValue("idTitular", idTitular);
                    using (var dr = cmd.ExecuteReader())
                        if (dr.Read()) cuenta = MpCuentaPg.Mapear(dr);
                }
                if (cuenta == null)
                {
                    tx.Rollback();
                    cn.Dispose();
                    return null;
                }
                return new MpCuentaBloqueoPg(cn, tx, cuenta);
            }
            catch
            {
                // Se propaga; solo se libera la conexion para no dejarla abierta con el bloqueo tomado.
                cn.Dispose();
                throw;
            }
        }

        public void GuardarRenovacion(Entidades.MpTokensCifrados tokens)
        {
            if (tokens == null) throw new ArgumentNullException(nameof(tokens));
            using (var cmd = new NpgsqlCommand(@"
                UPDATE mp_cuentas
                   SET estado = 'conectada', accesstokencifrado = @access, refreshtokencifrado = @refresh, tokenexpirautc = @expira,
                       scope = COALESCE(@scope, scope), livemode = COALESCE(@liveMode, livemode),
                       mpuserid = COALESCE(@mpUserId, mpuserid), ultimarenovacionutc = now(),
                       ultimoerror = NULL, ultimoerrorutc = NULL, proximoreintentoutc = NULL, actualizadoutc = now()
                 WHERE idtitular = @idTitular;", _cn, _tx))
            {
                cmd.Parameters.AddWithValue("idTitular", Cuenta.IdTitular);
                cmd.Parameters.AddWithValue("access", tokens.AccessTokenCifrado);
                cmd.Parameters.AddWithValue("refresh", tokens.RefreshTokenCifrado);
                cmd.Parameters.AddWithValue("expira", MpCuentaPg.Utc(tokens.ExpiraUtc));
                cmd.Parameters.Add(new NpgsqlParameter("scope", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpCuentaPg.Nulo(tokens.Scope) });
                cmd.Parameters.Add(new NpgsqlParameter("liveMode", NpgsqlTypes.NpgsqlDbType.Boolean) { Value = (object)tokens.LiveMode ?? DBNull.Value });
                cmd.Parameters.Add(new NpgsqlParameter("mpUserId", NpgsqlTypes.NpgsqlDbType.Text) { Value = MpCuentaPg.Nulo(tokens.MpUserId) });
                cmd.ExecuteNonQuery();
            }
        }

        public void RegistrarError(string estado, string mensaje, DateTime? proximoReintentoUtc)
        {
            if (estado != Entidades.MpCuenta.EstadoConectada && estado != Entidades.MpCuenta.EstadoError && estado != Entidades.MpCuenta.EstadoVencida)
                throw new ArgumentException("Estado de error invalido: " + estado, nameof(estado));

            using (var cmd = new NpgsqlCommand(@"
                UPDATE mp_cuentas
                   SET estado = @estado, ultimoerror = @mensaje, ultimoerrorutc = now(), proximoreintentoutc = @reintento,
                       actualizadoutc = now()
                 WHERE idtitular = @idTitular;", _cn, _tx))
            {
                cmd.Parameters.AddWithValue("idTitular", Cuenta.IdTitular);
                cmd.Parameters.AddWithValue("estado", estado);
                cmd.Parameters.AddWithValue("mensaje", MpCuentaPg.Nulo(mensaje));
                cmd.Parameters.Add(new NpgsqlParameter("reintento", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = MpCuentaPg.Utc(proximoReintentoUtc) });
                cmd.ExecuteNonQuery();
            }
        }

        public void Confirmar()
        {
            _tx.Commit();
            _confirmado = true;
        }

        public void Dispose()
        {
            try
            {
                if (!_confirmado) _tx.Rollback();
            }
            finally
            {
                _cn.Dispose();
            }
        }
    }
}
