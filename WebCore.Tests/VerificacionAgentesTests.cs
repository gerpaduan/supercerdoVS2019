// Tests de las reglas con que los agentes locales aceptan bajar e instalar un .exe (actualizarse o instalar al otro agente):
// AgentesComun/VerificacionAgentes.cs, el mismo archivo que compilan los dos agentes. Ver docs/DECISIONS.md (2026-12-19,
// "Un agente instala al otro"). Firman con una clave RSA de prueba generada en cada test (la real no esta en el repo).
using System.Runtime.Versioning;
using System.Security.Cryptography;
using CarniSys.Agentes.Comun;

namespace WebCore.Tests
{
    [SupportedOSPlatform("windows")]
    public sealed class VerificacionAgentesTests
    {
        private static readonly string[] Permitidos = { "https://carnisys.com", "https://www.carnisys.com" };

        // Arma un .exe falso, su manifiesto (sha256, tamano) y la firma con la clave privada; devuelve tambien la publica.
        private static (byte[] Datos, ManifiestoAgente Manifiesto, string Publica) Firmado(byte[]? datos = null)
        {
            datos ??= System.Text.Encoding.UTF8.GetBytes("MZ agente de prueba " + Guid.NewGuid());
            using var rsa = RSA.Create(2048);
            byte[] firma = rsa.SignData(datos, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var manifiesto = new ManifiestoAgente
            {
                Version = "2.3.0",
                Sha256 = Convert.ToHexString(SHA256.HashData(datos)).ToLowerInvariant(),
                Firma = Convert.ToBase64String(firma),
                Tamano = datos.Length
            };
            return (datos, manifiesto, rsa.ToXmlString(false));
        }

        [Fact]
        public void Verificar_AceptaArchivoFirmadoConLaClave()
        {
            var (datos, manifiesto, publica) = Firmado();

            Assert.True(VerificacionAgentes.Verificar(datos, manifiesto, publica, out string error), error);
        }

        [Fact]
        public void Verificar_RechazaFirmaDeOtraClave()
        {
            var (datos, manifiesto, _) = Firmado();
            var (_, _, otraPublica) = Firmado();

            Assert.False(VerificacionAgentes.Verificar(datos, manifiesto, otraPublica, out string error));
            Assert.Contains("firma", error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Verificar_RechazaArchivoCambiadoAunqueElManifiestoCoincida()
        {
            // Un servidor comprometido cambia el .exe y recalcula el hash del manifiesto: la firma ya no cierra.
            var (datos, manifiesto, publica) = Firmado();
            byte[] cambiado = (byte[])datos.Clone();
            cambiado[^1] ^= 0xFF;
            manifiesto.Sha256 = Convert.ToHexString(SHA256.HashData(cambiado)).ToLowerInvariant();

            Assert.False(VerificacionAgentes.Verificar(cambiado, manifiesto, publica, out string error));
            Assert.Contains("firma", error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Verificar_RechazaHashOTamanoDistinto()
        {
            var (datos, manifiesto, publica) = Firmado();

            manifiesto.Tamano = datos.Length + 1;
            Assert.False(VerificacionAgentes.Verificar(datos, manifiesto, publica, out _));

            manifiesto.Tamano = datos.Length;
            manifiesto.Sha256 = new string('0', 64);
            Assert.False(VerificacionAgentes.Verificar(datos, manifiesto, publica, out string error));
            Assert.Contains("hash", error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Verificar_RechazaManifiestoSinFirma()
        {
            // El agente de impresion se publicaba sin firma hasta 2.2.0: un agente no debe instalarlo.
            var (datos, manifiesto, publica) = Firmado();
            manifiesto.Firma = null;

            Assert.False(VerificacionAgentes.Verificar(datos, manifiesto, publica, out string error));
            Assert.Contains("firma", error, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Verificar_FirmaMalFormadaEsErrorControlado()
        {
            var (datos, manifiesto, publica) = Firmado();
            manifiesto.Firma = "esto no es base64 %%%";

            Assert.False(VerificacionAgentes.Verificar(datos, manifiesto, publica, out string error));
            Assert.False(string.IsNullOrEmpty(error));
        }

        [Theory]
        [InlineData("https://carnisys.com", "https://carnisys.com")]
        [InlineData("https://CarniSys.com/Home/Utilidades", "https://carnisys.com")]
        [InlineData(null, "https://carnisys.com")] // sin Origin (no viene de un navegador): el primero de la lista
        public void ResolverOrigen_AceptaOrigenPermitido(string? pedido, string esperado)
        {
            Assert.True(VerificacionAgentes.ResolverOrigen(pedido, Permitidos, out string origen, out string motivo), motivo);
            Assert.Equal(esperado, origen);
        }

        [Theory]
        [InlineData("https://evil.example")]
        [InlineData("https://carnisys.com.evil.example")]
        [InlineData("http://carnisys.com")] // mismo host por http: no esta en la lista
        [InlineData("null")]
        public void ResolverOrigen_RechazaOrigenNoPermitido(string pedido)
        {
            Assert.False(VerificacionAgentes.ResolverOrigen(pedido, Permitidos, out string origen, out _));
            Assert.Null(origen);
        }

        [Fact]
        public void ResolverOrigen_HttpSoloEnLaPropiaPc()
        {
            // Una lista con un http de red local no habilita bajar sin cifrar; uno de la propia PC (pruebas) si.
            string[] permitidos = { "http://192.168.0.151", "http://127.0.0.1:5299" };

            Assert.False(VerificacionAgentes.ResolverOrigen("http://192.168.0.151", permitidos, out _, out string motivo));
            Assert.Contains("HTTPS", motivo);
            Assert.True(VerificacionAgentes.ResolverOrigen("http://127.0.0.1:5299", permitidos, out string origen, out _));
            Assert.Equal("http://127.0.0.1:5299", origen);
        }

        [Fact]
        public void ResolverOrigen_SinListaRechaza()
        {
            Assert.False(VerificacionAgentes.ResolverOrigen("https://carnisys.com", null, out _, out _));
            Assert.False(VerificacionAgentes.ResolverOrigen("https://carnisys.com", Array.Empty<string>(), out _, out _));
        }

        [Theory]
        [InlineData("2.3.0", "2.2.0", true)]
        [InlineData("2.3.0", null, true)]      // no instalado: vale cualquier version publicada
        [InlineData("2.3.0", "2.3.0.0", false)] // la misma, escrita distinto
        [InlineData("2.2.0", "2.3.0", false)]   // un agente viejo firmado no vuelve atras una PC
        [InlineData(null, null, false)]
        public void EsMasNueva(string? bajada, string? instalada, bool esperado)
        {
            Assert.Equal(esperado, VerificacionAgentes.EsMasNueva(
                VerificacionAgentes.ParsearVersion(bajada), VerificacionAgentes.ParsearVersion(instalada)));
        }
    }
}
