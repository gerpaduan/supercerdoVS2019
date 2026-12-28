using Microsoft.AspNetCore.DataProtection;
using Negocio;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Comprobante por WhatsApp: telefono, codigo del link y sello (docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga").
    public class ComprobanteLinkTests
    {
        [Theory]
        [InlineData("341 555-0134")]
        [InlineData("0341 15 555-0134")]
        [InlineData("341 15 5550134")]
        [InlineData("+54 9 341 555 0134")]
        [InlineData("54 341 555 0134")]
        [InlineData("00543415550134")]
        [InlineData("5493415550134")]
        [InlineData("+54 9 0341 15 555-0134")]
        public void Telefono_de_Rosario_escrito_de_cualquier_forma(string escrito) =>
            Assert.Equal("5493415550134", TelefonoWhatsApp.Normalizar(escrito));

        [Theory]
        [InlineData("011 15 4444-5555", "5491144445555")]
        [InlineData("(11) 4444-5555", "5491144445555")]
        [InlineData("03462 15 412345", "5493462412345")]
        [InlineData("3462412345", "5493462412345")]
        [InlineData("2954 15 412345", "5492954412345")]
        public void Telefono_con_areas_de_2_y_4_digitos(string escrito, string esperado) =>
            Assert.Equal(esperado, TelefonoWhatsApp.Normalizar(escrito));

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("555-0134")]
        [InlineData("15 555-0134")]
        [InlineData("no tiene")]
        [InlineData("341555013")]
        [InlineData("34155501345")]
        [InlineData("+1 305 555 01345")]
        [InlineData("3415550134 / 3415550135")]
        public void Telefono_incompleto_o_que_no_se_entiende_se_rechaza(string escrito) =>
            Assert.Equal("", TelefonoWhatsApp.Normalizar(escrito));

        [Fact]
        public void Codigo_es_valido_y_no_se_repite()
        {
            var codigos = Enumerable.Range(0, 200).Select(_ => ComprobanteLink.CrearCodigo()).ToList();
            Assert.All(codigos, c => Assert.True(ComprobanteLink.CodigoValido(c), c));
            Assert.Equal(codigos.Count, codigos.Distinct().Count());
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA/")]
        [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'")]
        [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
        public void Codigo_mal_formado_se_rechaza(string codigo) => Assert.False(ComprobanteLink.CodigoValido(codigo));

        [Fact]
        public void Hash_es_sha256_en_hexadecimal() =>
            Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", ComprobanteLink.Hash("abc"));

        [Fact]
        public void Sello_solo_vale_para_su_empresa_registro_y_documento()
        {
            var proveedor = new EphemeralDataProtectionProvider();
            string codigo = ComprobanteLink.CrearCodigo();
            string sello = SelloComprobanteLink.Crear(proveedor, 9, "venta", 100, "factura", codigo);

            Assert.Equal(codigo, SelloComprobanteLink.Leer(proveedor, sello, 9, "venta", 100, "factura"));
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, sello, 1, "venta", 100, "factura"));
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, sello, 9, "venta", 101, "factura"));
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, sello, 9, "venta", 100, "detalle"));
            // El mismo numero en otro tipo de registro (expendio 100, pago 100) es otra cosa.
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, sello, 9, "expendio", 100, "factura"));
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, sello + "x", 9, "venta", 100, "factura"));
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, "", 9, "venta", 100, "factura"));
            // Un codigo mandado a mano, sin sello, no sirve.
            Assert.Equal("", SelloComprobanteLink.Leer(proveedor, codigo, 9, "venta", 100, "factura"));
        }

        // Saldo de MovCtaCte: negativo = el cliente nos debe. El mensaje lo dice desde el lado del cliente.
        [Theory]
        [InlineData(-48200, "Saldo pendiente al 27/12/2026: $ 48.200,00.")]
        [InlineData(1500.5, "Saldo a tu favor al 27/12/2026: $ 1.500,50.")]
        [InlineData(0, "Saldo al 27/12/2026: $ 0,00.")]
        [InlineData(-0.004, "Saldo al 27/12/2026: $ 0,00.")]
        public void Renglon_del_saldo(double saldo, string esperado) =>
            Assert.Equal(esperado, ComprobanteLink.TextoSaldo((decimal)saldo, new DateTime(2026, 12, 27)));

        [Theory]
        [InlineData("localhost", true)]
        [InlineData("servidorsm", true)]
        [InlineData("192.168.0.151", true)]
        [InlineData("10.0.0.4", true)]
        [InlineData("172.20.1.1", true)]
        [InlineData("127.0.0.1", true)]
        [InlineData("carnisys.com", false)]
        [InlineData("200.107.107.39", false)]
        [InlineData("172.32.1.1", false)]
        public void Direccion_que_el_cliente_no_puede_abrir(string host, bool local) =>
            Assert.Equal(local, ComprobanteLinkSettings.EsDireccionLocal(host));
    }
}
