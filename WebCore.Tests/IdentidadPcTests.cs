// Tests de la identidad propia de la PC (WebCore.Helpers.IdentidadPc + PrintAgent/IdentidadEquipo.cs). Ver docs/DECISIONS.md
// (2026-12-16, "Identidad propia de la PC en el agente de impresion"). Firman con el codigo real del agente, con una clave
// CNG de prueba que se borra al terminar (solo Windows, como el agente).
using System.Runtime.Versioning;
using System.Security.Cryptography;
using CarniSys.PrintAgent;
using Microsoft.AspNetCore.DataProtection;
using WebCore.Helpers;

namespace WebCore.Tests
{
    [SupportedOSPlatform("windows")]
    public sealed class IdentidadPcTests : IDisposable
    {
        private const string Origen = "https://sm.carnisys.com";
        private const string SerieNavegador = "web:abc123";
        private static readonly string[] Permitidos = { Origen };

        private readonly string _nombreClave = "CarniSys.Tests.IdentidadPc." + Guid.NewGuid().ToString("N");
        private readonly IDataProtectionProvider _proveedor = new EphemeralDataProtectionProvider();

        public void Dispose()
        {
            if (CngKey.Exists(_nombreClave))
            {
                using var clave = CngKey.Open(_nombreClave);
                clave.Delete();
            }
        }

        // Lo que haria el navegador: pedirle al agente la firma del desafio de la pagina.
        private FirmaPc FirmarComoAgente(string desafio, string origen = Origen)
        {
            var firma = IdentidadEquipo.FirmarDesafio(_nombreClave, origen, desafio);
            return new FirmaPc
            {
                Clave = IdentidadEquipo.Base64Url(firma.ClavePublica),
                Firma = IdentidadEquipo.Base64Url(firma.Valor),
                Desafio = desafio,
                Origen = origen
            };
        }

        private string? Verificar(FirmaPc firma, string serieNavegador = SerieNavegador, DesafiosUsados? usados = null)
        {
            return IdentidadPc.Verificar(_proveedor, firma, serieNavegador, Permitidos, usados ?? new DesafiosUsados());
        }

        [Fact]
        public void FirmaDelAgente_LaAceptaElServidor_ConSeriePc()
        {
            var firma = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador));

            string? serie = Verificar(firma);

            Assert.Equal(IdentidadPc.PrefijoSerie + firma.Clave, serie);
            Assert.True(IdentidadPc.EsSeriePc(serie));
            Assert.True(serie!.Length <= 100, "Tiene que entrar en el campo del login (LimitarSerie) y en NVARCHAR(200).");
        }

        [Fact]
        public void LaMismaPc_DaSiempreLaMismaSerie()
        {
            string? primera = Verificar(FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador)));
            string? segunda = Verificar(FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador)));

            Assert.NotNull(primera);
            Assert.Equal(primera, segunda);
        }

        [Fact]
        public void Desafio_NoSePuedeUsarDosVeces()
        {
            var usados = new DesafiosUsados();
            var firma = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador));

            Assert.NotNull(Verificar(firma, usados: usados));
            Assert.Null(Verificar(firma, usados: usados));
        }

        [Fact]
        public void Desafio_DeOtroNavegador_NoSirve()
        {
            var firma = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador));

            Assert.Null(Verificar(firma, serieNavegador: "web:otro"));
        }

        [Fact]
        public void Desafio_InventadoOdeOtroServidor_NoSirve()
        {
            Assert.Null(Verificar(FirmarComoAgente("desafioInventado")));

            string deOtroServidor = IdentidadPc.CrearDesafio(new EphemeralDataProtectionProvider(), SerieNavegador);
            Assert.Null(Verificar(FirmarComoAgente(deOtroServidor)));
        }

        [Fact]
        public void FirmaPedidaDesdeOtroSitio_NoSirve()
        {
            // Una pagina ajena le pide la firma al agente: el agente pone SU origen en lo firmado.
            var firma = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador), "https://sitio-ajeno.com");
            Assert.Null(Verificar(firma));

            // Y cambiar el origen informado rompe la firma.
            var alterada = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador), "https://sitio-ajeno.com");
            alterada.Origen = Origen;
            Assert.Null(Verificar(alterada));
        }

        [Fact]
        public void ClaveDeOtraPc_ConFirmaAjena_NoSirve()
        {
            // Alguien copia la clave publica de una PC autorizada (no es secreta) y firma con la suya.
            var otra = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var parametros = otra.ExportParameters(false);
            string claveAjena = IdentidadEquipo.Base64Url(parametros.Q.X!.Concat(parametros.Q.Y!).ToArray());

            var firma = FirmarComoAgente(IdentidadPc.CrearDesafio(_proveedor, SerieNavegador));
            firma.Clave = claveAjena;

            Assert.Null(Verificar(firma));
        }

        [Fact]
        public void FirmaVaciaOBasura_NoSirve()
        {
            Assert.Null(Verificar(new FirmaPc()));
            Assert.Null(Verificar(new FirmaPc { Clave = "xx", Firma = "yy", Desafio = "zz", Origen = Origen }));
            Assert.False(IdentidadPc.FirmaValida(new string('A', 86), Origen, "d", new string('A', 86)));
        }

        [Fact]
        public void TiposDeSerie()
        {
            Assert.True(IdentidadPc.EsSeriePc("pc:abc"));
            Assert.True(IdentidadPc.EsSerieNavegador("web:abc"));
            Assert.True(IdentidadPc.EsCodigoProcesador("BFEBFBFF000906EA"));
            Assert.False(IdentidadPc.EsCodigoProcesador("web:abc"));
            Assert.False(IdentidadPc.EsCodigoProcesador("pc:abc"));
            Assert.Equal("ABCDEFGH", IdentidadPc.CodigoCorto("pc:ABCDEFGHIJK"));
        }

        [Theory]
        [InlineData("https://sm.carnisys.com", true)]
        [InlineData("http://127.0.0.1:5272", true)]
        [InlineData("https://sm.carnisys.com/", false)]
        [InlineData("file://", false)]
        [InlineData("null", false)]
        [InlineData("", false)]
        public void Agente_SoloFirmaOrigenesDeNavegador(string origen, bool valido)
        {
            Assert.Equal(valido, IdentidadEquipo.OrigenValido(origen));
        }
    }
}
