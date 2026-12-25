using System;
using Entidades;
using Xunit;

namespace WebCore.Tests
{
    // «Hasta» de Ventas > Facturas: antes sumaba un dia entero a lo elegido (docs/DECISIONS.md, 2026-12-25 (f)).
    public class LimiteHastaFacturasTests
    {
        [Theory]
        // Respeta la hora elegida, con ese minuto completo.
        [InlineData("2026-12-04T00:00", "2026-12-04T10:00", "2026-12-04T10:01")]
        [InlineData("2026-12-04T00:00", "2026-12-04T10:59", "2026-12-04T11:00")]
        // El dia completo no trae el siguiente, venga con segundos o sin ellos.
        [InlineData("2026-12-04T00:00", "2026-12-04T23:59", "2026-12-05T00:00")]
        [InlineData("2026-12-04T00:00", "2026-12-04T23:59:59", "2026-12-05T00:00")]
        // Medianoche: no incluye el dia que empieza (es lo que arma la pantalla al abrir: hoy 00:00 a mañana 00:00).
        [InlineData("2026-12-04T00:00", "2026-12-05T00:00", "2026-12-05T00:00")]
        // Misma medianoche en los dos campos: ese dia entero.
        [InlineData("2026-12-04T00:00", "2026-12-04T00:00", "2026-12-05T00:00")]
        // Fin de año.
        [InlineData("2026-12-31T00:00", "2026-12-31T23:59", "2027-01-01T00:00")]
        public void Limite(string desde, string hasta, string esperado)
        {
            Assert.Equal(DateTime.Parse(esperado), LimiteHastaFacturas.Exclusivo(DateTime.Parse(desde), DateTime.Parse(hasta)));
        }
    }
}
