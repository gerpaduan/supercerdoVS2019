using Negocio;
using Xunit;

namespace WebCore.Tests
{
    // Medicion de visitas: de donde vino, que no es una persona y la IP (docs/DECISIONS.md "Visitas y publicidad").
    public class VisitaWebTests
    {
        [Theory]
        [InlineData("instagram", "", "instagram")]
        [InlineData(" QR ", "https://www.google.com/", "qr")]
        [InlineData("factura", "", "factura")]
        [InlineData("cualquiera", "", "directo")]
        [InlineData(null, null, "directo")]
        [InlineData("", "https://www.google.com.ar/", "google")]
        [InlineData("", "https://www.google.com/search?q=carnisys", "google")]
        [InlineData("", "android-app://com.google.android.googlequicksearchbox/", "google")]
        [InlineData("", "https://l.instagram.com/?u=x", "instagram")]
        [InlineData("", "https://m.facebook.com/", "facebook")]
        [InlineData("", "https://www.unblog.com.ar/nota?mail=a@b.com", "unblog.com.ar")]
        [InlineData("", "https://google.com.falso.net/", "google.com.falso.net")]
        [InlineData("", "https://www.carnisys.com/Login", "directo")]
        [InlineData("", "javascript:alert(1)", "directo")]
        [InlineData("", "http://localhost/", "directo")]
        [InlineData("<script>", "no es una direccion", "directo")]
        public void Origen_de_la_visita(string? marca, string? sitioAnterior, string esperado) =>
            Assert.Equal(esperado, VisitaWeb.Origen(marca, sitioAnterior, "carnisys.com"));

        [Fact]
        public void Un_sitio_de_nombre_larguisimo_cuenta_como_directo() =>
            Assert.Equal("directo", VisitaWeb.Origen("", "https://" + string.Join(".", Enumerable.Repeat("abcdefghij", 12)) + ".com/", "carnisys.com"));

        [Theory]
        [InlineData(null, true)]
        [InlineData("", true)]
        [InlineData("WhatsApp/2.23.20.0", true)]
        [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", true)]
        [InlineData("facebookexternalhit/1.1", true)]
        [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36", false)]
        [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 Instagram 350.0", false)]
        public void Robots_y_vistas_previas_no_cuentan(string? navegador, bool robot) => Assert.Equal(robot, VisitaWeb.EsRobot(navegador));

        [Theory]
        [InlineData("190.2.3.4", "190.2.3.4")]
        [InlineData("::ffff:190.2.3.4", "190.2.3.4")]
        [InlineData("fe80::1%eth0", "fe80::1")]
        [InlineData("2800:810::1", "2800:810::1")]
        [InlineData("unknown", null)]
        [InlineData(null, null)]
        public void Ip_normalizada(string? ip, string? esperada) => Assert.Equal(esperada, VisitaWeb.NormalizarIp(ip));

        [Fact]
        public void Cada_link_para_publicar_cuenta_en_su_lugar() =>
            Assert.All(VisitaWeb.Publicidad, p => Assert.Equal(p.Key, VisitaWeb.Origen(p.Key, null, "carnisys.com")));
    }
}
