// Comprobante de una venta por WhatsApp (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga"): que
// documento se envia y quien puede. Lo comun con expendios, cuenta corriente y pagos esta en Helpers/EnvioWhatsApp.cs.
using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class VentasController
    {
        private EnvioWhatsApp WhatsApp => new EnvioWhatsApp(this, _empresa);

        // Datos de la ventana "Enviar por WhatsApp". No guarda nada. documento vacio: factura si la hay, si no el detalle.
        [HttpGet]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult DatosWhatsAppComprobante(int id, string documento = "")
        {
            var rechazo = RechazoWhatsAppVenta(id, out var venta);
            if (rechazo != null) return rechazo;
            var pedido = PedidoWhatsApp(venta, documento);
            return pedido == null ? WhatsApp.Error("La venta no tiene ese comprobante.") : WhatsApp.Datos(pedido);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult CrearLinkWhatsApp(int id, string documento, string sello, string telefono, bool guardarTelefono = false, string posInstanceId = "")
        {
            var rechazo = RechazoWhatsAppVenta(id, out var venta);
            if (rechazo != null) return rechazo;
            var pedido = PedidoWhatsApp(venta, documento);
            return pedido == null
                ? WhatsApp.Error("La venta no tiene ese comprobante.")
                : WhatsApp.Crear(pedido, sello, telefono, guardarTelefono, QuienEnviaWhatsApp(posInstanceId));
        }

        [HttpGet]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult LinksWhatsApp(int id) =>
            RechazoWhatsAppVenta(id, out _) ?? WhatsApp.Listar(Entidades.ComprobanteLink.OrigenVenta, id);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaVentas, "id")]
        public IActionResult AnularLinkWhatsApp(int id, int idLink, string posInstanceId = "") =>
            RechazoWhatsAppVenta(id, out _)
            ?? WhatsApp.Anular(Entidades.ComprobanteLink.OrigenVenta, id, idLink, QuienEnviaWhatsApp(posInstanceId));

        // null si la persona puede ver el comprobante de esa venta.
        private IActionResult RechazoWhatsAppVenta(int id, out Entidades.Venta venta)
        {
            venta = null;
            if (!WhatsApp.Disponible) return WhatsApp.NoDisponible();
            venta = _oVentaN.getVentaById(id);
            if (venta == null || venta.IdVenta <= 0) return WhatsApp.Error("Venta no encontrada.");
            return PuedeVerComprobante(venta) ? null : DenegarComprobanteJson();
        }

        private Entidades.Usuario QuienEnviaWhatsApp(string posInstanceId) =>
            string.IsNullOrWhiteSpace(posInstanceId)
                ? ResolverOperadorModulo("Ventas", _usuarioActual)
                : ResolverOperadorPOS(posInstanceId, _usuarioActual);

        // null si la venta no tiene ese documento.
        private EnvioWhatsAppPedido PedidoWhatsApp(Entidades.Venta venta, string documento)
        {
            var factura = ObtenerFacturaAsociadaVenta(venta.IdVenta);
            var notaCredito = ObtenerNotaCreditoAsociadaVenta(venta.IdVenta);
            bool tieneFactura = factura != null && factura.Id > 0;
            bool tieneNotaCredito = notaCredito != null && notaCredito.Id > 0;

            // Mismas opciones que "Imprimir PDF": se elige solo si hay nota de credito o la factura agrupa los productos.
            var opciones = new List<(string, string)>();
            if (tieneFactura && (tieneNotaCredito || !string.IsNullOrWhiteSpace(factura.DescItemUnitario)))
            {
                opciones.Add((Entidades.ComprobanteLink.DocumentoFactura, "Factura"));
                if (tieneNotaCredito) opciones.Add((Entidades.ComprobanteLink.DocumentoNotaCredito, "Nota de crédito"));
                opciones.Add((Entidades.ComprobanteLink.DocumentoDetalle, "Detalle de la venta"));
            }

            if (string.IsNullOrWhiteSpace(documento))
                documento = tieneFactura ? Entidades.ComprobanteLink.DocumentoFactura : Entidades.ComprobanteLink.DocumentoDetalle;
            var link = ComprobanteElegido(venta, documento, factura, notaCredito);
            if (link == null) return null;
            link.Origen = Entidades.ComprobanteLink.OrigenVenta;
            link.IdOrigen = venta.IdVenta;
            link.Documento = documento;
            link.Comercio = ObtenerNombreEmpresaVenta(venta);

            bool esDetalle = documento == Entidades.ComprobanteLink.DocumentoDetalle;
            string total = EnvioWhatsApp.Pesos(link.Total.Value);
            return new EnvioWhatsAppPedido
            {
                Link = link,
                Persona = EnvioWhatsApp.Ficha(_oPersonaN, venta.Persona?.IdPersona),
                NombreSinFicha = "Consumidor final",
                Resumen = total,
                Opciones = opciones,
                AvisarSinFactura = esDetalle && opciones.Count == 0,
                Frase = "te enviamos " + (esDetalle ? "tu comprobante de compra" : "tu " + link.Comprobante) + " de " + link.Comercio + " por " + total + ".",
                GenerarPdf = () => GenerarPdfLink(venta, documento)
            };
        }

        // Comprobante a enviar con lo que muestra la pagina publica; null si la venta no lo tiene o el documento no existe.
        private Entidades.ComprobanteLink ComprobanteElegido(Entidades.Venta venta, string documento, Entidades.FacturaElectronica factura, Entidades.FacturaElectronica notaCredito)
        {
            if (documento == Entidades.ComprobanteLink.DocumentoDetalle)
            {
                return new Entidades.ComprobanteLink
                {
                    Comprobante = "Comprobante N° " + venta.IdVenta,
                    FechaComprobante = venta.FechaVenta,
                    Total = EnvioWhatsApp.AImporte(venta.TotalImporte),
                    NombreArchivo = "Comprobante_" + venta.IdVenta + ".pdf"
                };
            }

            bool esNotaCredito = documento == Entidades.ComprobanteLink.DocumentoNotaCredito;
            if (!esNotaCredito && documento != Entidades.ComprobanteLink.DocumentoFactura) return null;

            var comprobante = esNotaCredito ? notaCredito : factura;
            if (comprobante == null || comprobante.Id <= 0) return null;

            string numero = (comprobante.PtoVtaAfip ?? "").Trim().PadLeft(4, '0') + "-" + (comprobante.NroCbteAfip ?? "").Trim().PadLeft(8, '0');
            return new Entidades.ComprobanteLink
            {
                Comprobante = (esNotaCredito ? "Nota de crédito " : "Factura ") + comprobante.getLetraId_TipoCbte(comprobante.CodTipoCbteAfip) + " " + numero,
                FechaComprobante = comprobante.FechaEmisionAfip ?? venta.FechaVenta,
                Total = EnvioWhatsApp.AImporte(comprobante.ImporteTotal),
                NombreArchivo = ConstruirNombreArchivoComprobante(venta, comprobante, "Factura_" + venta.IdVenta + ".pdf")
            };
        }

        private byte[] GenerarPdfLink(Entidades.Venta venta, string documento)
        {
            switch (documento)
            {
                case Entidades.ComprobanteLink.DocumentoDetalle: return GenerarPdfDetalleVentaBytes(venta);
                case Entidades.ComprobanteLink.DocumentoNotaCredito: return GenerarPdfNotaCreditoBytes(venta);
                default: return GenerarPdfVentaBytes(venta);
            }
        }
    }
}
