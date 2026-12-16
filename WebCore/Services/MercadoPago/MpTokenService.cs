// Renovacion de los tokens de Mercado Pago (2026-12-15, reglas del usuario en docs/DECISIONS.md "Mercado Pago Point por
// titular"):
//  - Antes de usar el token, si le quedan menos de DiasMargenRenovacion: renovar con la fila bloqueada y guardar el
//    refresh nuevo en la MISMA transaccion, antes de soltar el bloqueo (el refresh rota en cada renovacion).
//  - invalid_grant -> cuenta "vencida" + mail a los administradores. Otros errores -> reintentar al dia siguiente, SIN
//    marcar vencida (si el token todavia sirve, la cuenta sigue "conectada").
//  - Nunca se loguean tokens.
// La logica no depende de la base ni de HTTP (interfaces): se prueba en WebCore.Tests/MpTokenServiceTests.cs.
namespace WebCore.Services.MercadoPago
{
    public enum MpRenovacion { Renovada, NoHaciaFalta, Vencida, Reintentar }

    public sealed class MpTokenService
    {
        // El access token dura 180 dias: se renueva cuando le quedan menos de 30 (holgura para caidas de Mercado Pago).
        public const int DiasMargenRenovacion = 30;
        // Error transitorio: el job vuelve a intentar al dia siguiente.
        public static readonly TimeSpan EsperaReintento = TimeSpan.FromDays(1);

        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly MpTokenCipher _cipher;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger _log;
        private readonly Func<DateTime> _ahoraUtc;

        public MpTokenService(IMercadoPagoOAuthClient oauth, MpTokenCipher cipher, IMpAvisoAdmins aviso, ILogger log, Func<DateTime>? ahoraUtc = null)
        {
            _oauth = oauth;
            _cipher = cipher;
            _aviso = aviso;
            _log = log;
            _ahoraUtc = ahoraUtc ?? (() => DateTime.UtcNow);
        }

        // true si el token ya entro en la ventana de renovacion (o no se sabe cuando vence).
        public static bool NecesitaRenovar(Entidades.MpCuenta cuenta, DateTime ahoraUtc) =>
            !cuenta.TokenExpiraUtc.HasValue || cuenta.TokenExpiraUtc.Value < ahoraUtc.AddDays(DiasMargenRenovacion);

        // Access token en claro listo para llamar a la API, renovandolo antes si hace falta. Lanza
        // MpCuentaNoDisponibleException (mensaje para el usuario) si la cuenta no esta conectada, esta vencida o el
        // token ya no sirve y no se pudo renovar.
        public async Task<string> ObtenerAccessTokenAsync(Contratos.IMpCuentaRepository repo, int idTitular, CancellationToken ct)
        {
            DateTime ahora = _ahoraUtc();
            var cuenta = repo.Obtener(idTitular);
            ValidarUsable(cuenta);

            if (!NecesitaRenovar(cuenta!, ahora)) return DescifrarAccess(cuenta!);

            using (var bloqueo = repo.Bloquear(idTitular))
            {
                if (bloqueo == null) throw new MpCuentaNoDisponibleException("La cuenta de Mercado Pago de este titular no está conectada.");
                // Otro pedido pudo renovarla mientras esperabamos el bloqueo: se vuelve a mirar ya bloqueada.
                ValidarUsable(bloqueo.Cuenta);
                if (!NecesitaRenovar(bloqueo.Cuenta, ahora)) return DescifrarAccess(bloqueo.Cuenta);

                var resultado = await RenovarBloqueadaAsync(bloqueo, ct);
                if (resultado == MpRenovacion.Renovada) return DescifrarAccess(repo.Obtener(idTitular)!);
            }

            // No se pudo renovar: si el token actual todavia no vencio, se sigue usando (Mercado Pago caido un rato no
            // corta los cobros). Si vencio o la cuenta quedo vencida, no hay token.
            var actual = repo.Obtener(idTitular);
            ValidarUsable(actual);
            if (actual!.TokenExpiraUtc.HasValue && actual.TokenExpiraUtc.Value > ahora) return DescifrarAccess(actual);
            throw new MpCuentaNoDisponibleException("No se pudo renovar la conexión con Mercado Pago. Probá de nuevo en unos minutos.");
        }

        // Renueva la cuenta YA BLOQUEADA y confirma la transaccion (suelta el bloqueo). Usado por el pedido de un token
        // y por el job diario. Si la cuenta queda vencida avisa por mail a los administradores de su empresa.
        public async Task<MpRenovacion> RenovarBloqueadaAsync(Contratos.IMpCuentaBloqueo bloqueo, CancellationToken ct)
        {
            var cuenta = bloqueo.Cuenta;
            DateTime ahora = _ahoraUtc();
            if (!cuenta.TieneTokens || cuenta.Estado == Entidades.MpCuenta.EstadoVencida || cuenta.Estado == Entidades.MpCuenta.EstadoSinConectar)
                return MpRenovacion.NoHaciaFalta;

            string refresh;
            try
            {
                refresh = _cipher.Descifrar(cuenta.RefreshTokenCifrado, MpTokenCipher.ContextoRefresh(cuenta.IdTitular));
            }
            catch (MpTokenIlegibleException)
            {
                // Clave de cifrado perdida o cambiada: el token guardado no sirve mas; igual que invalid_grant.
                _log.LogError("Mercado Pago: el refresh token del titular {IdTitular} (empresa {IdEmpresa}) no se puede descifrar; la cuenta pasa a vencida.",
                    cuenta.IdTitular, cuenta.IdEmpresa);
                return MarcarVencida(bloqueo, "No se pudo leer la autorización guardada (cambió la clave del servidor). Hay que volver a conectar la cuenta.");
            }

            var respuesta = await _oauth.RenovarAsync(refresh, ct);
            switch (respuesta.Fallo)
            {
                case MpOAuthFallo.Ninguno:
                    bloqueo.GuardarRenovacion(Cifrar(cuenta.IdTitular, respuesta, ahora));
                    bloqueo.Confirmar();
                    _log.LogInformation("Mercado Pago: token renovado para el titular {IdTitular} (empresa {IdEmpresa}).", cuenta.IdTitular, cuenta.IdEmpresa);
                    return MpRenovacion.Renovada;

                case MpOAuthFallo.Rechazado:
                    return MarcarVencida(bloqueo, "Mercado Pago rechazó la autorización (vencida o quitada desde la cuenta). Hay que volver a conectarla.");

                default:
                    // Transitorio o configuracion del servidor: no es culpa de la cuenta, NO se marca vencida. Si el token
                    // todavia no vencio la cuenta sigue "conectada"; si ya vencio queda en "error" hasta el reintento.
                    bool tokenVigente = cuenta.TokenExpiraUtc.HasValue && cuenta.TokenExpiraUtc.Value > ahora;
                    string estado = tokenVigente ? Entidades.MpCuenta.EstadoConectada : Entidades.MpCuenta.EstadoError;
                    string mensaje = respuesta.Fallo == MpOAuthFallo.Configuracion
                        ? "Las credenciales de la aplicación de Mercado Pago del servidor son inválidas (" + respuesta.CodigoError + "). Avisá a soporte."
                        : "Mercado Pago no respondió al renovar la conexión (" + (respuesta.CodigoError ?? ("HTTP " + respuesta.StatusHttp)) + "). Se reintenta automáticamente.";
                    bloqueo.RegistrarError(estado, mensaje, ahora.Add(EsperaReintento));
                    bloqueo.Confirmar();
                    return MpRenovacion.Reintentar;
            }
        }

        private MpRenovacion MarcarVencida(Contratos.IMpCuentaBloqueo bloqueo, string mensaje)
        {
            var cuenta = bloqueo.Cuenta;
            bloqueo.RegistrarError(Entidades.MpCuenta.EstadoVencida, mensaje, null);
            bloqueo.Confirmar();
            try
            {
                _aviso.AvisarCuentaVencida(cuenta.IdEmpresa, cuenta.IdTitular, mensaje);
            }
            catch (Exception ex)
            {
                // El estado ya quedo guardado (la pantalla lo muestra); el mail es un aviso extra: se loguea y se sigue.
                _log.LogError(ex, "Mercado Pago: no se pudo avisar por mail la cuenta vencida del titular {IdTitular} (empresa {IdEmpresa}).",
                    cuenta.IdTitular, cuenta.IdEmpresa);
            }
            return MpRenovacion.Vencida;
        }

        // Cifra lo que devolvio el OAuth para guardarlo. Usado tambien por el callback de la conexion.
        public Entidades.MpTokensCifrados Cifrar(int idTitular, MpOAuthResultado r, DateTime ahoraUtc)
        {
            // expires_in viene en segundos (15552000 = 180 dias). Si no viniera, se asume lo documentado.
            long segundos = r.ExpiresInSegundos > 0 ? r.ExpiresInSegundos : 15552000;
            return new Entidades.MpTokensCifrados
            {
                AccessTokenCifrado = _cipher.Cifrar(r.AccessToken, MpTokenCipher.ContextoAccess(idTitular)),
                RefreshTokenCifrado = _cipher.Cifrar(r.RefreshToken, MpTokenCipher.ContextoRefresh(idTitular)),
                ExpiraUtc = ahoraUtc.AddSeconds(segundos),
                Scope = r.Scope,
                MpUserId = r.UserId,
                LiveMode = r.LiveMode
            };
        }

        private string DescifrarAccess(Entidades.MpCuenta cuenta)
        {
            try
            {
                return _cipher.Descifrar(cuenta.AccessTokenCifrado, MpTokenCipher.ContextoAccess(cuenta.IdTitular));
            }
            catch (MpTokenIlegibleException)
            {
                _log.LogError("Mercado Pago: el access token del titular {IdTitular} (empresa {IdEmpresa}) no se puede descifrar.", cuenta.IdTitular, cuenta.IdEmpresa);
                throw new MpCuentaNoDisponibleException("No se pudo leer la autorización guardada de Mercado Pago. Hay que volver a conectar la cuenta.");
            }
        }

        private static void ValidarUsable(Entidades.MpCuenta? cuenta)
        {
            if (cuenta == null || !cuenta.TieneTokens || cuenta.Estado == Entidades.MpCuenta.EstadoSinConectar)
                throw new MpCuentaNoDisponibleException("La cuenta de Mercado Pago de este titular no está conectada.");
            if (cuenta.Estado == Entidades.MpCuenta.EstadoVencida)
                throw new MpCuentaNoDisponibleException("La conexión con Mercado Pago de este titular venció. Un administrador tiene que volver a conectarla.");
        }
    }

    // Mensaje apto para mostrar al usuario (sin datos tecnicos ni tokens).
    public sealed class MpCuentaNoDisponibleException : Exception
    {
        public MpCuentaNoDisponibleException(string mensaje) : base(mensaje) { }
    }
}
