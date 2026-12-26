using System;
using FormaPago = Entidades.Venta.formaPagoEnum;

namespace WebCore.Helpers
{
    // Reparte cada venta del Balance Economico en cuenta corriente o contado, y el contado en efectivo o pago
    // electronico. Una venta en cuenta corriente no suma en ninguno de los otros dos: hasta 2024-09 se guardaban con
    // forma de pago "Efectivo" y contaban dos veces. Ver docs/DECISIONS.md (2026-12-26 (c)).
    public static class ClasificacionVentaBalance
    {
        // En cuenta corriente: por la marca de la venta o por su forma de pago.
        public static bool EsCuentaCorriente(Entidades.Venta venta)
        {
            return venta != null && (venta.EnCtaCte || EsForma(venta, FormaPago.CtaCte));
        }

        // Importe pagado en efectivo: la venta entera, o solo la parte en efectivo de un pago mixto.
        public static decimal Efectivo(Entidades.Venta venta)
        {
            if (venta == null || EsCuentaCorriente(venta))
                return 0m;

            // Forma "Efectivo" con importe mixto cargado: igual se pago todo en efectivo.
            if (EsForma(venta, FormaPago.Efectivo))
                return Convert.ToDecimal(venta.TotalImporte);

            return ParteEnEfectivo(venta);
        }

        // Importe pagado con debito, credito, QR o transferencia, sin la parte en efectivo de un pago mixto.
        public static decimal PagoElectronico(Entidades.Venta venta)
        {
            if (venta == null || EsCuentaCorriente(venta))
                return 0m;

            return FormaElectronica(venta) != null ? Convert.ToDecimal(venta.TotalImporte) - ParteEnEfectivo(venta) : 0m;
        }

        // Forma de pago electronica con su nombre para mostrar, o null si no es electronica.
        public static string? FormaElectronica(Entidades.Venta venta)
        {
            if (venta == null || EsCuentaCorriente(venta)) return null;
            if (EsForma(venta, FormaPago.Debito)) return "Débito";
            if (EsForma(venta, FormaPago.Credito)) return "Crédito";
            if (EsForma(venta, FormaPago.Qr)) return "QR";
            if (EsForma(venta, FormaPago.Transferencia)) return "Transferencia";
            return null;
        }

        // Venta al contado sin una forma de pago reconocida: queda en contado pero fuera de su desglose.
        public static bool SinFormaDePago(Entidades.Venta venta)
        {
            return venta != null && !EsCuentaCorriente(venta) && !EsForma(venta, FormaPago.Efectivo) && FormaElectronica(venta) == null;
        }

        private static decimal ParteEnEfectivo(Entidades.Venta venta)
        {
            return venta.PagoMixtoEfectivo > 0 ? Convert.ToDecimal(venta.PagoMixtoEfectivo) : 0m;
        }

        // Sin distinguir mayusculas: hay ventas guardadas como "QR" y como "Qr".
        private static bool EsForma(Entidades.Venta venta, FormaPago forma)
        {
            return string.Equals((venta.FormaPago ?? "").Trim(), forma.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
