using System.Text.Json;
using Negocio;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Regla (Negocio/FechaSospechosa.cs) y respuesta del aviso (Helpers/FechaSospechosaRespuesta.cs) de fechas mal escritas.
    public class FechaSospechosaTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 21);

        [Theory]
        [InlineData("2025-12-21", true)]   // año equivocado
        [InlineData("2026-11-21", true)]   // mes equivocado: un mes EXACTO tiene que avisar
        [InlineData("2026-11-21T23:59", true)] // la hora no cuenta
        [InlineData("2026-11-22", false)]
        [InlineData("2026-12-21T23:59", false)]
        [InlineData("2027-01-20", false)]
        [InlineData("2027-01-21", true)]
        [InlineData("2027-12-21", true)]
        public void Es_UnMesOMas_ParaLosDosLados(string fecha, bool esperado)
        {
            Assert.Equal(esperado, FechaSospechosa.Es(DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture), Hoy.AddHours(10)));
        }

        [Fact]
        public void Es_FinDeMes_UsaElUltimoDiaDelMesAnterior()
        {
            var hoy = new DateTime(2026, 3, 31);
            Assert.True(FechaSospechosa.Es(new DateTime(2026, 2, 28), hoy));
            Assert.False(FechaSospechosa.Es(new DateTime(2026, 3, 1), hoy));
        }

        [Fact]
        public void Aviso_DiceLasDosFechasYPideConfirmar()
        {
            using var json = JsonDocument.Parse(JsonSerializer.Serialize(
                FechaSospechosaRespuesta.SiHaceFalta(new DateTime(2025, 12, 21, 9, 0, 0), null, null, Hoy)));

            Assert.False(json.RootElement.GetProperty("ok").GetBoolean());
            Assert.True(json.RootElement.GetProperty("requiereConfirmacion").GetBoolean());
            Assert.Equal("fechaSospechosa", json.RootElement.GetProperty("tipoConfirmacion").GetString());
            Assert.Equal("2025-12-21", json.RootElement.GetProperty("fecha").GetString());
            Assert.Equal("Pusiste 21/12/2025 y hoy es 21/12/2026. ¿Es correcto?", json.RootElement.GetProperty("mensaje").GetString());
        }

        [Fact]
        public void Aviso_ConfirmarUnaFechaNoSirveParaOtra()
        {
            var fecha = new DateTime(2025, 12, 21, 9, 0, 0);
            Assert.Null(FechaSospechosaRespuesta.SiHaceFalta(fecha, null, fecha.Date, Hoy));
            Assert.NotNull(FechaSospechosaRespuesta.SiHaceFalta(fecha.AddYears(-1), null, fecha.Date, Hoy));
        }

        [Fact]
        public void Aviso_AlEditar_SoloSiCambioElDia()
        {
            var vieja = new DateTime(2025, 6, 1, 9, 0, 0);
            Assert.Null(FechaSospechosaRespuesta.SiHaceFalta(vieja.AddHours(3), vieja, null, Hoy));
            Assert.NotNull(FechaSospechosaRespuesta.SiHaceFalta(vieja.AddDays(1), vieja, null, Hoy));
            Assert.Null(FechaSospechosaRespuesta.SiHaceFalta(Hoy, vieja, null, Hoy)); // corregirla a hoy no molesta
        }
    }
}
