using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Balance Economico: cada venta cuenta una sola vez, en efectivo, pago electronico o cuenta corriente (2026-12-26).
    public class ClasificacionVentaBalanceTests
    {
        [Theory]
        // forma, enCtaCte, parte en efectivo, es cta cte, efectivo, electronico (la venta es siempre de 1000)
        [InlineData("Efectivo", false, 0, false, 1000, 0)]
        [InlineData("Debito", false, 0, false, 0, 1000)]
        [InlineData("Credito", false, 0, false, 0, 1000)]
        [InlineData("Qr", false, 0, false, 0, 1000)]
        [InlineData("QR", false, 0, false, 0, 1000)]
        [InlineData("Transferencia", false, 0, false, 0, 1000)]
        [InlineData("Debito", false, 300, false, 300, 700)]      // pago mixto
        [InlineData("Efectivo", false, 300, false, 1000, 0)]     // "mixto" todo en efectivo
        [InlineData("CtaCte", true, 0, true, 0, 0)]
        [InlineData("CtaCte", false, 0, true, 0, 0)]             // sin la marca, vale la forma de pago
        [InlineData("Efectivo", true, 0, true, 0, 0)]            // asi se guardaban hasta 2024-09
        [InlineData("Debito", true, 0, true, 0, 0)]
        [InlineData(null, false, 0, false, 0, 0)]                // sin forma de pago (2020): no se adivina
        public void CadaVentaCuentaEnUnSoloLugar(string forma, bool enCtaCte, int mixto,
            bool esCtaCte, int efectivo, int electronico)
        {
            var venta = new Entidades.Venta
            {
                FormaPago = forma,
                EnCtaCte = enCtaCte,
                PagoMixtoEfectivo = mixto,
                TotalImporte = 1000
            };

            Assert.Equal(esCtaCte, ClasificacionVentaBalance.EsCuentaCorriente(venta));
            Assert.Equal((decimal)efectivo, ClasificacionVentaBalance.Efectivo(venta));
            Assert.Equal((decimal)electronico, ClasificacionVentaBalance.PagoElectronico(venta));

            // Control de la pantalla: lo que no cae en ninguna linea se informa como sin forma de pago.
            Assert.Equal(!esCtaCte && efectivo + electronico == 0, ClasificacionVentaBalance.SinFormaDePago(venta));
        }
    }
}
