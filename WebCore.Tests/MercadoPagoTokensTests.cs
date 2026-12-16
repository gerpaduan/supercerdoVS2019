using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using WebCore.Controllers;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Mercado Pago Point por titular, etapa 1 (2026-12-15): cifrado de tokens, clasificacion de errores del OAuth, PKCE,
    // reglas de la vuelta del OAuth y renovacion con rotacion del refresh token. Reglas del usuario en docs/DECISIONS.md
    // "Mercado Pago Point por titular".
    public class MpTokenCipherTests
    {
        private static byte[] Clave(byte relleno) => Enumerable.Repeat(relleno, 32).ToArray();

        [Fact]
        public void CifrarYDescifrar_DevuelveElOriginal()
        {
            var cipher = new MpTokenCipher(Clave(7));
            string cifrado = cipher.Cifrar("APP_USR-1234-token", "mp_cuentas:5:access");
            Assert.StartsWith("v1.", cifrado);
            Assert.DoesNotContain("APP_USR", cifrado);
            Assert.Equal("APP_USR-1234-token", cipher.Descifrar(cifrado, "mp_cuentas:5:access"));
        }

        [Fact]
        public void MismoTextoDosVeces_DaCifradosDistintos()
        {
            var cipher = new MpTokenCipher(Clave(7));
            Assert.NotEqual(cipher.Cifrar("x", "c"), cipher.Cifrar("x", "c"));
        }

        [Fact]
        public void OtraClave_NoDescifra()
        {
            string cifrado = new MpTokenCipher(Clave(7)).Cifrar("secreto", "c");
            Assert.Throws<MpTokenIlegibleException>(() => new MpTokenCipher(Clave(8)).Descifrar(cifrado, "c"));
        }

        [Fact]
        public void OtroContexto_NoDescifra_NoSePuedeMoverElTokenDeTitularOCampo()
        {
            var cipher = new MpTokenCipher(Clave(7));
            string cifrado = cipher.Cifrar("secreto", MpTokenCipher.ContextoAccess(5));
            Assert.Throws<MpTokenIlegibleException>(() => cipher.Descifrar(cifrado, MpTokenCipher.ContextoAccess(6)));
            Assert.Throws<MpTokenIlegibleException>(() => cipher.Descifrar(cifrado, MpTokenCipher.ContextoRefresh(5)));
        }

        [Fact]
        public void Alterado_NoDescifra()
        {
            var cipher = new MpTokenCipher(Clave(7));
            byte[] paquete = Convert.FromBase64String(cipher.Cifrar("secreto", "c").Substring(3));
            paquete[14] ^= 0x01;
            Assert.Throws<MpTokenIlegibleException>(() => cipher.Descifrar("v1." + Convert.ToBase64String(paquete), "c"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("texto-plano")]
        [InlineData("v1.@@no-base64@@")]
        [InlineData("v1.AAAA")]
        public void FormatoInvalido_NoDescifra(string? valor)
        {
            Assert.Throws<MpTokenIlegibleException>(() => new MpTokenCipher(Clave(7)).Descifrar(valor!, "c"));
        }

        [Fact]
        public void ClaveDeLargoInvalido_SeRechaza()
        {
            Assert.Throws<ArgumentException>(() => new MpTokenCipher(new byte[16]));
        }
    }

    public class MercadoPagoOAuthReglasTests
    {
        [Theory]
        [InlineData(HttpStatusCode.BadRequest, "invalid_grant", MpOAuthFallo.Rechazado)]
        [InlineData(HttpStatusCode.BadRequest, "INVALID_GRANT", MpOAuthFallo.Rechazado)]
        [InlineData(HttpStatusCode.BadRequest, "invalid_client", MpOAuthFallo.Configuracion)]
        [InlineData(HttpStatusCode.Unauthorized, "unauthorized_client", MpOAuthFallo.Configuracion)]
        [InlineData(HttpStatusCode.TooManyRequests, "local_rate_limited", MpOAuthFallo.Transitorio)]
        [InlineData(HttpStatusCode.InternalServerError, null, MpOAuthFallo.Transitorio)]
        [InlineData(HttpStatusCode.BadGateway, null, MpOAuthFallo.Transitorio)]
        [InlineData(HttpStatusCode.BadRequest, "invalid_request", MpOAuthFallo.Transitorio)]
        public void ClasificarError_SoloInvalidGrantInvalidaLaCuenta(HttpStatusCode status, string? codigo, MpOAuthFallo esperado)
        {
            Assert.Equal(esperado, MercadoPagoOAuthClient.ClasificarError(status, codigo));
        }

        [Theory]
        [InlineData("{\"error\":\"invalid_grant\",\"message\":\"x\"}", "invalid_grant")]
        [InlineData("<html>502 Bad Gateway</html>", null)]
        [InlineData("", null)]
        [InlineData("{\"error\":{\"code\":1}}", null)]
        [InlineData("[1,2]", null)]
        public void LeerCodigoError(string cuerpo, string? esperado)
        {
            Assert.Equal(esperado, MercadoPagoOAuthClient.LeerCodigoError(cuerpo));
        }

        [Fact]
        public void Pkce_S256_CoincideConElEjemploDelRfc7636()
        {
            // RFC 7636, apendice B.
            Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM",
                MercadoPagoOAuthClient.CodeChallengeS256("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
        }

        [Fact]
        public void Pkce_VerifierYState_Base64UrlDe43Caracteres_YDistintos()
        {
            string v1 = MercadoPagoOAuthClient.NuevoCodeVerifier(), v2 = MercadoPagoOAuthClient.NuevoCodeVerifier();
            Assert.Equal(43, v1.Length);
            Assert.Matches("^[A-Za-z0-9_-]+$", v1);
            Assert.NotEqual(v1, v2);
            Assert.NotEqual(MercadoPagoOAuthClient.NuevoState(), MercadoPagoOAuthClient.NuevoState());
        }

        [Theory]
        [InlineData("{\"nickname\":\"CARNES_SL\",\"first_name\":\"Juan\",\"last_name\":\"Perez\"}", "CARNES_SL (Juan Perez)")]
        [InlineData("{\"nickname\":\"CARNES_SL\"}", "CARNES_SL")]
        [InlineData("{\"first_name\":\"Juan\"}", "Juan")]
        [InlineData("{\"id\":123}", null)]
        public void ArmarNombreCuenta(string json, string? esperado)
        {
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(esperado, MercadoPagoOAuthClient.ArmarNombreCuenta(doc.RootElement));
        }

        private static readonly DateTime Ahora = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

        private static Entidades.MpCuenta Pendiente(DateTime? vence) => new Entidades.MpCuenta
        {
            IdTitular = 3, OAuthVerifierCifrado = "v1.xxx", OAuthVenceUtc = vence
        };

        [Fact]
        public void Vuelta_StateInexistenteOYaUsado_SeRechaza()
        {
            // ConsumirState devuelve null si el state no existe, ya se uso (se borra al consumirlo) o es de otra empresa.
            Assert.NotNull(MercadoPagoController.ValidarVuelta(null, "code", null, Ahora));
        }

        [Fact]
        public void Vuelta_Vencida_SeRechaza()
        {
            Assert.Contains("10 minutos", MercadoPagoController.ValidarVuelta(Pendiente(Ahora.AddSeconds(-1)), "code", null, Ahora));
            Assert.NotNull(MercadoPagoController.ValidarVuelta(Pendiente(null), "code", null, Ahora));
        }

        [Fact]
        public void Vuelta_ConErrorDeMercadoPagoOSinCodigo_SeRechaza()
        {
            Assert.NotNull(MercadoPagoController.ValidarVuelta(Pendiente(Ahora.AddMinutes(5)), null, "access_denied", Ahora));
            Assert.NotNull(MercadoPagoController.ValidarVuelta(Pendiente(Ahora.AddMinutes(5)), "", null, Ahora));
        }

        [Fact]
        public void Vuelta_Valida_SePuedeCanjear()
        {
            Assert.Null(MercadoPagoController.ValidarVuelta(Pendiente(Ahora.AddMinutes(9)), "code", null, Ahora));
        }

        [Fact]
        public void PermiteRenovar_SoloConOfflineAccess()
        {
            Assert.True(new Entidades.MpCuenta { Scope = "offline_access read write" }.PermiteRenovar);
            Assert.True(new Entidades.MpCuenta { Scope = "read,offline_access" }.PermiteRenovar);
            Assert.False(new Entidades.MpCuenta { Scope = "read write" }.PermiteRenovar);
            Assert.False(new Entidades.MpCuenta { Scope = "no_offline_access" }.PermiteRenovar);
            Assert.False(new Entidades.MpCuenta { Scope = null }.PermiteRenovar);
        }
    }

    public class MpTokenServiceTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        private readonly MpTokenCipher _cipher = new MpTokenCipher(Enumerable.Repeat((byte)3, 32).ToArray());

        private Entidades.MpCuenta Cuenta(DateTime? expira, string estado = Entidades.MpCuenta.EstadoConectada) => new Entidades.MpCuenta
        {
            IdTitular = 9, IdEmpresa = 1, Estado = estado, TokenExpiraUtc = expira,
            AccessTokenCifrado = _cipher.Cifrar("ACCESS-VIEJO", MpTokenCipher.ContextoAccess(9)),
            RefreshTokenCifrado = _cipher.Cifrar("REFRESH-VIEJO", MpTokenCipher.ContextoRefresh(9)),
            Scope = "offline_access"
        };

        private MpTokenService Servicio(FakeOAuth oauth, FakeAviso aviso) =>
            new MpTokenService(oauth, _cipher, aviso, NullLogger.Instance, () => Ahora);

        [Fact]
        public async Task Renovacion_GuardaElRefreshNuevoYConfirma_EnLaMismaTransaccion()
        {
            var oauth = new FakeOAuth(new MpOAuthResultado
            {
                Fallo = MpOAuthFallo.Ninguno, AccessToken = "ACCESS-NUEVO", RefreshToken = "REFRESH-NUEVO",
                ExpiresInSegundos = 15552000, Scope = "offline_access read", UserId = "777"
            });
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(10)));

            var r = await Servicio(oauth, new FakeAviso()).RenovarBloqueadaAsync(bloqueo, CancellationToken.None);

            Assert.Equal(MpRenovacion.Renovada, r);
            Assert.Equal("REFRESH-VIEJO", oauth.RefreshRecibido);
            Assert.NotNull(bloqueo.Guardado);
            // Lo guardado esta cifrado y es el token NUEVO (el viejo ya no sirve: rota).
            Assert.Equal("REFRESH-NUEVO", _cipher.Descifrar(bloqueo.Guardado!.RefreshTokenCifrado, MpTokenCipher.ContextoRefresh(9)));
            Assert.Equal("ACCESS-NUEVO", _cipher.Descifrar(bloqueo.Guardado.AccessTokenCifrado, MpTokenCipher.ContextoAccess(9)));
            Assert.Equal(Ahora.AddDays(180), bloqueo.Guardado.ExpiraUtc);
            Assert.True(bloqueo.GuardadoAntesDeConfirmar);
            Assert.True(bloqueo.Confirmado);
        }

        [Fact]
        public async Task InvalidGrant_MarcaVencida_YAvisaAlAdmin()
        {
            var aviso = new FakeAviso();
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(10)));

            var r = await Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Rechazado, 400, "invalid_grant")), aviso)
                .RenovarBloqueadaAsync(bloqueo, CancellationToken.None);

            Assert.Equal(MpRenovacion.Vencida, r);
            Assert.Equal(Entidades.MpCuenta.EstadoVencida, bloqueo.EstadoError);
            Assert.Null(bloqueo.Reintento);
            Assert.Null(bloqueo.Guardado);
            Assert.True(bloqueo.Confirmado);
            Assert.Equal((1, 9), aviso.Avisos.Single());
        }

        [Fact]
        public async Task CaidaDeMercadoPago_ConTokenVigente_SigueConectada_ReintentaMañana_SinAviso()
        {
            var aviso = new FakeAviso();
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(10)));

            var r = await Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 503, null)), aviso)
                .RenovarBloqueadaAsync(bloqueo, CancellationToken.None);

            Assert.Equal(MpRenovacion.Reintentar, r);
            Assert.Equal(Entidades.MpCuenta.EstadoConectada, bloqueo.EstadoError);
            Assert.Equal(Ahora.AddDays(1), bloqueo.Reintento);
            Assert.Empty(aviso.Avisos);
            Assert.True(bloqueo.Confirmado);
        }

        [Fact]
        public async Task CaidaDeMercadoPago_ConTokenYaVencido_QuedaEnError_NoVencida()
        {
            var aviso = new FakeAviso();
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(-1)));

            await Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, null, "sin_respuesta")), aviso)
                .RenovarBloqueadaAsync(bloqueo, CancellationToken.None);

            Assert.Equal(Entidades.MpCuenta.EstadoError, bloqueo.EstadoError);
            Assert.Empty(aviso.Avisos);
        }

        [Fact]
        public async Task ClaveCambiada_NoSeLlamaAMercadoPago_YLaCuentaQuedaVencida()
        {
            var cuenta = Cuenta(Ahora.AddDays(10));
            cuenta.RefreshTokenCifrado = new MpTokenCipher(Enumerable.Repeat((byte)99, 32).ToArray()).Cifrar("R", MpTokenCipher.ContextoRefresh(9));
            var oauth = new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 500, null));
            var aviso = new FakeAviso();
            var bloqueo = new FakeBloqueo(cuenta);

            var r = await Servicio(oauth, aviso).RenovarBloqueadaAsync(bloqueo, CancellationToken.None);

            Assert.Equal(MpRenovacion.Vencida, r);
            Assert.Null(oauth.RefreshRecibido);
            Assert.Single(aviso.Avisos);
        }

        [Fact]
        public async Task FalloDelMail_NoRompeLaRenovacion()
        {
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(10)));
            var r = await Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Rechazado, 400, "invalid_grant")), new FakeAviso { Falla = true })
                .RenovarBloqueadaAsync(bloqueo, CancellationToken.None);
            Assert.Equal(MpRenovacion.Vencida, r);
            Assert.True(bloqueo.Confirmado);
        }

        [Theory]
        [InlineData(Entidades.MpCuenta.EstadoVencida)]
        [InlineData(Entidades.MpCuenta.EstadoSinConectar)]
        public async Task CuentaVencidaOSinConectar_NoSeRenueva(string estado)
        {
            var oauth = new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 500, null));
            var bloqueo = new FakeBloqueo(Cuenta(Ahora.AddDays(1), estado));
            Assert.Equal(MpRenovacion.NoHaciaFalta, await Servicio(oauth, new FakeAviso()).RenovarBloqueadaAsync(bloqueo, CancellationToken.None));
            Assert.Null(oauth.RefreshRecibido);
        }

        [Fact]
        public void NecesitaRenovar_CuandoQuedanMenosDe30Dias()
        {
            Assert.False(MpTokenService.NecesitaRenovar(Cuenta(Ahora.AddDays(31)), Ahora));
            Assert.True(MpTokenService.NecesitaRenovar(Cuenta(Ahora.AddDays(29)), Ahora));
            Assert.True(MpTokenService.NecesitaRenovar(Cuenta(null), Ahora));
        }

        [Fact]
        public async Task ObtenerAccessToken_ConTokenLejosDeVencer_NoBloqueaNiRenueva()
        {
            var repo = new FakeRepo(Cuenta(Ahora.AddDays(100)));
            var oauth = new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 500, null));
            string token = await Servicio(oauth, new FakeAviso()).ObtenerAccessTokenAsync(repo, 9, CancellationToken.None);
            Assert.Equal("ACCESS-VIEJO", token);
            Assert.Equal(0, repo.Bloqueos);
            Assert.Null(oauth.RefreshRecibido);
        }

        [Fact]
        public async Task ObtenerAccessToken_CercaDeVencerYMercadoPagoCaido_UsaElTokenVigente()
        {
            var repo = new FakeRepo(Cuenta(Ahora.AddDays(5)));
            string token = await Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 500, null)), new FakeAviso())
                .ObtenerAccessTokenAsync(repo, 9, CancellationToken.None);
            Assert.Equal("ACCESS-VIEJO", token);
            Assert.Equal(1, repo.Bloqueos);
        }

        [Fact]
        public async Task ObtenerAccessToken_CuentaVencida_Lanza()
        {
            var repo = new FakeRepo(Cuenta(Ahora.AddDays(100), Entidades.MpCuenta.EstadoVencida));
            await Assert.ThrowsAsync<MpCuentaNoDisponibleException>(() =>
                Servicio(new FakeOAuth(MpOAuthResultado.Error(MpOAuthFallo.Transitorio, 500, null)), new FakeAviso())
                    .ObtenerAccessTokenAsync(repo, 9, CancellationToken.None));
        }

        // ------------------------------------------------------------------ dobles de prueba

        private sealed class FakeOAuth : IMercadoPagoOAuthClient
        {
            private readonly MpOAuthResultado _respuesta;
            public string? RefreshRecibido { get; private set; }
            public FakeOAuth(MpOAuthResultado respuesta) { _respuesta = respuesta; }
            public string UrlAutorizacion(string state, string codeChallenge) => "";
            public Task<MpOAuthResultado> CanjearCodigoAsync(string code, string codeVerifier, CancellationToken ct) => Task.FromResult(_respuesta);
            public Task<MpOAuthResultado> RenovarAsync(string refreshToken, CancellationToken ct)
            {
                RefreshRecibido = refreshToken;
                return Task.FromResult(_respuesta);
            }
            public Task<string?> ObtenerNombreCuentaAsync(string accessToken, CancellationToken ct) => Task.FromResult<string?>(null);
        }

        private sealed class FakeAviso : IMpAvisoAdmins
        {
            public bool Falla { get; set; }
            public List<(int, int)> Avisos { get; } = new();
            public void AvisarCuentaVencida(int idEmpresa, int idTitular, string motivo)
            {
                Avisos.Add((idEmpresa, idTitular));
                if (Falla) throw new InvalidOperationException("SMTP caido");
            }
            public void AvisarCobroARevisar(int idEmpresa, int idCobro, string motivo) { }
        }

        private sealed class FakeBloqueo : Contratos.IMpCuentaBloqueo
        {
            public FakeBloqueo(Entidades.MpCuenta cuenta) { Cuenta = cuenta; }
            public Entidades.MpCuenta Cuenta { get; }
            public Entidades.MpTokensCifrados? Guardado { get; private set; }
            public bool GuardadoAntesDeConfirmar { get; private set; }
            public string? EstadoError { get; private set; }
            public DateTime? Reintento { get; private set; }
            public bool Confirmado { get; private set; }
            public Action<Entidades.MpTokensCifrados>? AlGuardar { get; set; }

            public void GuardarRenovacion(Entidades.MpTokensCifrados tokens)
            {
                Guardado = tokens;
                GuardadoAntesDeConfirmar = !Confirmado;
                AlGuardar?.Invoke(tokens);
            }
            public void RegistrarError(string estado, string mensaje, DateTime? proximoReintentoUtc)
            {
                EstadoError = estado;
                Reintento = proximoReintentoUtc;
                Cuenta.Estado = estado;
            }
            public void Confirmar() => Confirmado = true;
            public void Dispose() { }
        }

        // Repo en memoria: Bloquear devuelve la misma cuenta; lo que se guarda se refleja en Obtener.
        private sealed class FakeRepo : Contratos.IMpCuentaRepository
        {
            private readonly Entidades.MpCuenta _cuenta;
            public int Bloqueos { get; private set; }
            public FakeRepo(Entidades.MpCuenta cuenta) { _cuenta = cuenta; }
            public Entidades.MpCuenta Obtener(int idTitular) => _cuenta;
            public List<Entidades.MpCuenta> Listar() => new() { _cuenta };
            public void GuardarInicioConexion(int idTitular, string state, string verifierCifrado, DateTime venceUtc) => throw new NotSupportedException();
            public Entidades.MpCuenta ConsumirState(string state) => throw new NotSupportedException();
            public void GuardarConexion(int idTitular, Entidades.MpTokensCifrados tokens, int idUsuario) => throw new NotSupportedException();
            public void GuardarNombreCuenta(int idTitular, string nombre) => throw new NotSupportedException();
            public void GuardarPasoAsistente(int idTitular, int paso) => throw new NotSupportedException();
            public void Desconectar(int idTitular) => throw new NotSupportedException();
            public Contratos.IMpCuentaBloqueo Bloquear(int idTitular)
            {
                Bloqueos++;
                return new FakeBloqueo(_cuenta)
                {
                    AlGuardar = t =>
                    {
                        _cuenta.AccessTokenCifrado = t.AccessTokenCifrado;
                        _cuenta.RefreshTokenCifrado = t.RefreshTokenCifrado;
                        _cuenta.TokenExpiraUtc = t.ExpiraUtc;
                    }
                };
            }
        }
    }
}
