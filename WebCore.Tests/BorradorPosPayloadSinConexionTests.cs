// Lectura del carrito que sube el POS sin conexion cuando la venta queda sin terminar (BorradorPosPayload.LeerSinConexion):
// todo es dato del navegador, asi que un valor ausente o raro nunca puede romper el listado ni el detalle del admin.
using System;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    public class BorradorPosPayloadSinConexionTests
    {
        [Fact]
        public void LeeHorasDeLaPcYBitacora()
        {
            var datos = BorradorPosPayload.LeerSinConexion(
                "{\"origen\":\"sinconexion\",\"lineas\":[],\"inicioPc\":\"2026-12-25T14:32:10\",\"ultimaSenalPc\":\"2026-12-25T14:40:00\"," +
                "\"eventosPc\":[{\"t\":\"2026-12-25T14:32:10\",\"tipo\":\"agregado\",\"detalle\":\"Asado 1.5\"},null,{\"tipo\":\"cierre\"}]}");

            Assert.NotNull(datos);
            Assert.Equal(new DateTime(2026, 12, 25, 14, 32, 10), datos!.InicioPc);
            Assert.Equal(new DateTime(2026, 12, 25, 14, 40, 0), datos.UltimaSenalPc);
            Assert.Equal(2, datos.Eventos.Count);
            Assert.Equal("Asado 1.5", datos.Eventos[0].Detalle);
            Assert.Null(datos.Eventos[1].Hora);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("esto no es json")]
        [InlineData("[]")]
        [InlineData("{\"lineas\":[]}")]
        [InlineData("{\"origen\":\"otro\"}")]
        [InlineData("{\"observaciones\":\"sinconexion\"}")]
        public void SiNoEsDelPosSinConexionDevuelveNull(string? payload)
        {
            Assert.Null(BorradorPosPayload.LeerSinConexion(payload));
        }

        // Las lineas quitadas no suman al total, pero se cuentan aparte: con todo quitado el aviso al admin dice cuanto era.
        [Fact]
        public void ResumenCuentaAparteLoQuitado()
        {
            using var doc = System.Text.Json.JsonDocument.Parse("{\"lineas\":[null," +
                "{\"cant\":\"1.500\",\"precio\":\"$ 1000.00\",\"subtotal\":\"$ 1500.00\",\"anulado\":true}," +
                "{\"cant\":\"2.000\",\"precio\":\"$ 500.25\",\"subtotal\":\"$ 1000.50\",\"anulado\":true}]}");

            Assert.True(BorradorPosPayload.TryResumir(doc.RootElement, out var resumen));
            Assert.Equal(0, resumen.LineasActivas);
            Assert.Equal(0m, resumen.Total);
            Assert.Equal(2, resumen.LineasQuitadas);
            Assert.Equal(2500.50m, resumen.TotalQuitado);
        }

        [Fact]
        public void HorasInvalidasQuedanEnNull()
        {
            var datos = BorradorPosPayload.LeerSinConexion("{\"origen\":\"sinconexion\",\"inicioPc\":\"ayer\",\"ultimaSenalPc\":5,\"eventosPc\":\"x\"}");

            Assert.NotNull(datos);
            Assert.Null(datos!.InicioPc);
            Assert.Null(datos.UltimaSenalPc);
            Assert.Empty(datos.Eventos);
        }
    }
}
