using System.Text.Json;
using System.Text.RegularExpressions;
using Entidades;
using WebCore.Services.MercadoPago;
using Xunit;

namespace WebCore.Tests
{
    // Ayuda y soporte de Cobros con tarjeta (Mercado Pago Point, etapa 5, 2026-12-18): textos del JSON embebido, diagnostico de
    // lista blanca (regla del usuario: nunca tokens), numero de caso, validacion del mensaje y limite de pedidos.
    // Ver Services/MercadoPago/MpAyudaTextos.cs y MpSoporte.cs.
    public class MercadoPagoAyudaSoporteTests
    {
        // ---------------------------------------------------------------- textos

        private static readonly MpAyudaTextos Textos = new();

        [Fact]
        public void Textos_CargaElRecursoEmbebido()
        {
            Assert.NotEmpty(Textos.Preguntas);
            Assert.NotEmpty(Textos.Claves);
        }

        [Fact]
        public void Textos_CadaPasoDelAsistenteTieneAyuda()
        {
            for (int paso = MpAsistente.PrimerPaso; paso <= MpAsistente.UltimoPaso; paso++)
            {
                var c = Textos.Contexto(MpAyudaTextos.ClaveAsistente(paso));
                Assert.True(c != null, "Falta la ayuda del paso " + paso);
                Assert.False(string.IsNullOrWhiteSpace(c!.QueVamosAHacer), "Paso " + paso + " sin 'que vamos a hacer'");
                Assert.NotEmpty(c.Ayuda);
            }
        }

        [Theory]
        [InlineData("cobros-tarjeta")]
        [InlineData("points")]
        [InlineData("cobros")]
        public void Textos_TienenAyudaLasPantallas(string clave) => Assert.NotNull(Textos.Contexto(clave));

        [Fact]
        public void Textos_TodasLasPreguntasReferenciadasExisten()
        {
            var ids = Textos.Preguntas.Select(p => p.Id).ToHashSet();
            foreach (var clave in Textos.Claves)
            {
                var c = Textos.Contexto(clave)!;
                foreach (var id in c.Preguntas)
                    Assert.True(ids.Contains(id), "El contexto '" + clave + "' nombra la pregunta '" + id + "' que no existe");
                Assert.Equal(c.Preguntas.Count, Textos.PreguntasDe(clave).Count);
            }
        }

        [Fact]
        public void Textos_PreguntasConIdUnicoYRespuesta()
        {
            Assert.Equal(Textos.Preguntas.Count, Textos.Preguntas.Select(p => p.Id).Distinct().Count());
            foreach (var p in Textos.Preguntas)
            {
                Assert.False(string.IsNullOrWhiteSpace(p.Pregunta), "Pregunta vacia: " + p.Id);
                Assert.False(string.IsNullOrWhiteSpace(p.Categoria), "Sin categoria: " + p.Id);
                Assert.NotEmpty(p.Respuesta);
            }
        }

        [Fact]
        public void Textos_SinHtmlNiPlaceholdersDesconocidos()
        {
            var textos = Textos.Claves.Select(Textos.Contexto).SelectMany(c => new[] { c!.Titulo, c.QueVamosAHacer }.Concat(c.Ayuda))
                .Concat(Textos.Preguntas.SelectMany(p => new[] { p.Pregunta }.Concat(p.Respuesta)));
            foreach (var t in textos)
            {
                Assert.DoesNotContain('<', t);
                // Unico marcador permitido: {titular}.
                Assert.DoesNotMatch(@"\{(?!titular\})", t);
            }
        }

        [Fact]
        public void Textos_LasImagenesNombradasExisten()
        {
            string wwwroot = BuscarWwwroot();
            foreach (var clave in Textos.Claves)
            {
                string imagen = Textos.Contexto(clave)!.Imagen;
                if (string.IsNullOrEmpty(imagen)) continue;
                Assert.DoesNotContain("..", imagen);
                string ruta = Path.Combine(wwwroot, "ayuda", "media", imagen.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(ruta), "Falta la imagen '" + imagen + "' del contexto '" + clave + "'");
            }
        }

        [Fact]
        public void Textos_ClaveDesconocida_NoTiraYDevuelveVacio()
        {
            Assert.Null(Textos.Contexto("no-existe"));
            Assert.Empty(Textos.PreguntasDe("no-existe"));
        }

        [Fact]
        public void Textos_JsonRoto_TiraExcepcion() =>
            Assert.ThrowsAny<JsonException>(() => new MpAyudaTextos("{ esto no es json"));

        [Fact]
        public void Rellenar_ReemplazaElTitular()
        {
            Assert.Equal("Cuenta de Pepe SA.", MpAyudaTextos.Rellenar("Cuenta de {titular}.", "  Pepe SA "));
            Assert.Equal("Cuenta de el titular.", MpAyudaTextos.Rellenar("Cuenta de {titular}.", null));
        }

        // ---------------------------------------------------------------- numero de caso

        [Fact]
        public void NuevoCaso_TieneFormatoYFecha()
        {
            string caso = MpSoporte.NuevoCaso(new DateTime(2026, 12, 18));
            Assert.Matches(@"^MP-20261218-[ABCDEFGHJKMNPQRSTUVWXYZ23456789]{5}$", caso);
        }

        [Fact]
        public void NuevoCaso_VariaEntrePedidos() =>
            Assert.True(Enumerable.Range(0, 50).Select(_ => MpSoporte.NuevoCaso(DateTime.Today)).Distinct().Count() > 40);

        // ---------------------------------------------------------------- mensaje

        [Fact]
        public void ValidarMensaje_MuyCorto_Rechaza() =>
            Assert.NotNull(MpSoporte.ValidarMensaje("no anda").Error);

        [Fact]
        public void ValidarMensaje_MuyLargo_Rechaza() =>
            Assert.NotNull(MpSoporte.ValidarMensaje(new string('a', MpSoporte.MaximoMensaje + 1)).Error);

        [Fact]
        public void ValidarMensaje_Vacio_Rechaza()
        {
            Assert.NotNull(MpSoporte.ValidarMensaje(null).Error);
            Assert.NotNull(MpSoporte.ValidarMensaje("   \n  ").Error);
        }

        [Fact]
        public void ValidarMensaje_LimpiaControlesYNormalizaSaltos()
        {
            var (texto, error) = MpSoporte.ValidarMensaje("  El Point no\r\nmuestra el monto\u0000\u0007 hoy\rya probé  ");
            Assert.Null(error);
            Assert.Equal("El Point no\nmuestra el monto hoy\nya probé", texto);
        }

        [Fact]
        public void PantallaValida_SoloClavesConocidas()
        {
            Assert.Equal("points", MpSoporte.PantallaValida(" points ", Textos.Claves));
            Assert.Equal("otra", MpSoporte.PantallaValida("<script>", Textos.Claves));
            Assert.Equal("otra", MpSoporte.PantallaValida(null, Textos.Claves));
        }

        // ---------------------------------------------------------------- diagnostico (lista blanca)

        private static MpCuenta CuentaConSecretos() => new()
        {
            IdTitular = 7,
            IdEmpresa = 3,
            Estado = MpCuenta.EstadoConectada,
            MpUserId = "USERID-999111",
            NombreCuenta = "Cuenta Reservada Pepe",
            AccessTokenCifrado = "ACCESS-TOKEN-SECRETO-123",
            RefreshTokenCifrado = "REFRESH-TOKEN-SECRETO-456",
            Scope = "offline_access read write",
            LiveMode = true,
            TokenExpiraUtc = new DateTime(2027, 3, 1, 12, 0, 0, DateTimeKind.Utc),
            UltimoError = "invalid_grant con CODIGO-DE-ERROR-789",
            UltimoErrorUtc = new DateTime(2026, 12, 10, 9, 30, 0, DateTimeKind.Utc),
            OAuthState = "STATE-SECRETO",
            OAuthVerifierCifrado = "VERIFIER-SECRETO",
            AsistentePaso = 4
        };

        private static MpPoint Point(int id, int idTitular, bool vinculado, bool activo, bool pdv, string? prueba) => new()
        {
            Id = id,
            IdTitular = idTitular,
            TerminalIdMp = vinculado ? "TERMINAL-SECRETA-" + id : null,
            Activo = activo,
            ModoOperacion = pdv ? MpPoint.ModoPdv : "STANDALONE",
            UltimaPruebaResultado = prueba
        };

        private static MpCobro Cobro(int idTitular, string estado) => new() { IdTitular = idTitular, Estado = estado };

        private static MpSoporteDiagnostico Diagnostico(MpCuenta? cuenta, IEnumerable<MpPoint>? points = null, IEnumerable<MpCobro>? cobros = null,
                                                        int? idTitular = 7, IEnumerable<string>? faltantes = null) =>
            MpSoporte.ArmarDiagnostico("compilación 2026-12-18", 3, 11, "points", idTitular, cuenta,
                points ?? Array.Empty<MpPoint>(), cobros ?? Array.Empty<MpCobro>(), 2, true, faltantes ?? Array.Empty<string>());

        [Fact]
        public void Diagnostico_NoLlevaTokensNiDatosDeLaCuenta()
        {
            var d = Diagnostico(CuentaConSecretos(),
                new[] { Point(1, 7, true, true, true, MpPointsService.PruebaCobrada) },
                new[] { Cobro(7, "aprobada") });
            var (asunto, cuerpo) = MpSoporte.ArmarMail("MP-20261218-ABCDE", d, "El Point no muestra el monto", "Ana Admin", "ana@ejemplo.com");

            string todo = asunto + "\n" + cuerpo;
            foreach (var prohibido in new[]
            {
                "ACCESS-TOKEN-SECRETO", "REFRESH-TOKEN-SECRETO", "STATE-SECRETO", "VERIFIER-SECRETO", "CODIGO-DE-ERROR",
                "invalid_grant", "TERMINAL-SECRETA", "USERID-999111", "Cuenta Reservada", "offline_access"
            })
                Assert.DoesNotContain(prohibido, todo);
        }

        [Fact]
        public void Diagnostico_CadaPropiedadTieneSuLinea_ListaBlancaConsciente()
        {
            // Si alguien agrega una propiedad, este test obliga a revisar que sea segura y a darle una linea.
            Assert.Equal(typeof(MpSoporteDiagnostico).GetProperties().Length, Diagnostico(CuentaConSecretos()).Lineas().Count);
        }

        [Fact]
        public void Diagnostico_NingunaPropiedadSeLlamaComoUnSecreto()
        {
            foreach (var p in typeof(MpSoporteDiagnostico).GetProperties())
                Assert.DoesNotMatch("(?i)token|secret|clave|password|verifier|state|code|terminal", p.Name);
        }

        [Fact]
        public void Diagnostico_CuentaSinTokens_ApareceSinConectar() =>
            Assert.Equal(MpCuenta.EstadoSinConectar, Diagnostico(new MpCuenta { Estado = MpCuenta.EstadoConectada }).EstadoCuenta);

        [Fact]
        public void Diagnostico_SinCuenta_ApareceSinConectar() =>
            Assert.Equal(MpCuenta.EstadoSinConectar, Diagnostico(null).EstadoCuenta);

        [Fact]
        public void Diagnostico_CuentaVencida_SeInforma()
        {
            var cuenta = CuentaConSecretos();
            cuenta.Estado = MpCuenta.EstadoVencida;
            Assert.Equal(MpCuenta.EstadoVencida, Diagnostico(cuenta).EstadoCuenta);
        }

        [Fact]
        public void Diagnostico_CuentaPoints()
        {
            var points = new[]
            {
                Point(1, 7, vinculado: true, activo: true, pdv: true, prueba: MpPointsService.PruebaCobrada),   // listo y probado
                Point(2, 7, vinculado: true, activo: false, pdv: true, prueba: null),                             // vinculado, no listo
                Point(3, 7, vinculado: false, activo: true, pdv: false, prueba: null)                             // sin vincular
            };
            var d = Diagnostico(CuentaConSecretos(), points);
            Assert.Equal(3, d.PointsCargados);
            Assert.Equal(2, d.PointsVinculados);
            Assert.Equal(1, d.PointsListos);
            Assert.Equal(1, d.PointsProbados);
        }

        [Fact]
        public void Diagnostico_CobrosSoloDelTitularPedido()
        {
            var cobros = new[] { Cobro(7, "aprobada"), Cobro(7, "aprobada"), Cobro(7, "rechazada"), Cobro(8, "aprobada") };
            var d = Diagnostico(CuentaConSecretos(), cobros: cobros);
            Assert.Equal(2, d.CobrosPorEstado["aprobada"]);
            Assert.Equal(1, d.CobrosPorEstado["rechazada"]);
            Assert.Equal(2, d.CobrosPorEstado.Count);
        }

        [Fact]
        public void Diagnostico_SinTitular_CuentaLosCobrosDeTodos()
        {
            var cobros = new[] { Cobro(7, "aprobada"), Cobro(8, "aprobada") };
            Assert.Equal(2, Diagnostico(null, cobros: cobros, idTitular: null).CobrosPorEstado["aprobada"]);
        }

        [Fact]
        public void Diagnostico_VariablesFaltantes_SoloNombres()
        {
            var d = Diagnostico(null, faltantes: new[] { "MERCADOPAGO_CLIENT_ID", "MERCADOPAGO_TOKEN_KEY (32 bytes en base64)" });
            var linea = d.Lineas().First(l => l.Key.StartsWith("Variables")).Value;
            Assert.Contains("MERCADOPAGO_CLIENT_ID", linea);
        }

        // ---------------------------------------------------------------- mail

        [Fact]
        public void ArmarMail_LlevaCasoMensajeYDiagnostico()
        {
            var (asunto, cuerpo) = MpSoporte.ArmarMail("MP-20261218-K7Q2X", Diagnostico(CuentaConSecretos()), "El Point no muestra el monto", "Ana Admin", "ana@ejemplo.com");
            Assert.Contains("MP-20261218-K7Q2X", asunto);
            Assert.Contains("empresa 3", asunto);
            Assert.Contains("El Point no muestra el monto", cuerpo);
            Assert.Contains("Ana Admin", cuerpo);
            Assert.Contains("ana@ejemplo.com", cuerpo);
            Assert.Contains("Estado de la cuenta de Mercado Pago: conectada", cuerpo);
        }

        [Fact]
        public void ArmarMail_SinMailDelUsuario_Avisa()
        {
            var (_, cuerpo) = MpSoporte.ArmarMail("MP-20261218-K7Q2X", Diagnostico(null), "No anda nada", "", null);
            Assert.Contains("(sin mail cargado)", cuerpo);
            Assert.Contains("(sin nombre)", cuerpo);
        }

        // ---------------------------------------------------------------- limite

        [Fact]
        public void Limite_PermiteElMaximoYCorta()
        {
            var limite = new MpSoporteLimite();
            var t0 = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < MpSoporteLimite.MaximoPorVentana; i++)
                Assert.True(limite.TryRegistrar(1, t0.AddSeconds(i)));
            Assert.False(limite.TryRegistrar(1, t0.AddMinutes(1)));
        }

        [Fact]
        public void Limite_SeLiberaConLaVentanaYEsPorEmpresa()
        {
            var limite = new MpSoporteLimite();
            var t0 = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
            for (int i = 0; i < MpSoporteLimite.MaximoPorVentana; i++) limite.TryRegistrar(1, t0);

            Assert.True(limite.TryRegistrar(2, t0.AddSeconds(1)));                          // otra empresa no se ve afectada
            Assert.False(limite.TryRegistrar(1, t0 + MpSoporteLimite.Ventana - TimeSpan.FromSeconds(1)));
            Assert.True(limite.TryRegistrar(1, t0 + MpSoporteLimite.Ventana));              // pasada la ventana, vuelve a andar
        }

        // ---------------------------------------------------------------- auxiliares

        // Carpeta wwwroot de WebCore: se sube desde el directorio de la prueba hasta encontrar el repo.
        private static string BuscarWwwroot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidato = Path.Combine(dir.FullName, "WebCore", "wwwroot");
                if (Directory.Exists(candidato)) return candidato;
                dir = dir.Parent;
            }
            throw new DirectoryNotFoundException("No se encontro WebCore/wwwroot subiendo desde " + AppContext.BaseDirectory);
        }
    }
}
