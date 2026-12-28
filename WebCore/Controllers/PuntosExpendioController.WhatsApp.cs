// Expendio por WhatsApp (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga"): que PDF se envia y quien
// puede. Lo comun con ventas, cuenta corriente y pagos esta en Helpers/EnvioWhatsApp.cs.
using System;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;

namespace WebCore.Controllers
{
    public partial class PuntosExpendioController
    {
        private EnvioWhatsApp WhatsApp => new EnvioWhatsApp(this, _empresa);

        // Datos de la ventana "Enviar por WhatsApp". No guarda nada. documento vacio: el PDF completo.
        [HttpGet]
        public IActionResult DatosWhatsAppExpendio(int id, string documento = "", string posInstanceId = "")
        {
            var rechazo = RechazoWhatsAppExpendio(id, posInstanceId, out var expendio, out _);
            return rechazo ?? WhatsApp.Datos(PedidoWhatsApp(expendio, documento));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CrearLinkWhatsAppExpendio(int id, string documento, string sello, string telefono, bool guardarTelefono = false, string posInstanceId = "")
        {
            var rechazo = RechazoWhatsAppExpendio(id, posInstanceId, out var expendio, out var quien);
            return rechazo ?? WhatsApp.Crear(PedidoWhatsApp(expendio, documento), sello, telefono, guardarTelefono, quien);
        }

        [HttpGet]
        public IActionResult LinksWhatsAppExpendio(int id, string posInstanceId = "") =>
            RechazoWhatsAppExpendio(id, posInstanceId, out _, out _) ?? WhatsApp.Listar(Entidades.ComprobanteLink.OrigenExpendio, id);

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AnularLinkWhatsAppExpendio(int id, int idLink, string posInstanceId = "") =>
            RechazoWhatsAppExpendio(id, posInstanceId, out _, out var quien)
            ?? WhatsApp.Anular(Entidades.ComprobanteLink.OrigenExpendio, id, idLink, quien);

        // null si puede. Misma regla que las pantallas: solo expendios de los sectores que la persona tiene permitidos. Con
        // posInstanceId decide el operador del punto de expendio; sin el, el de Expendios generados.
        private IActionResult RechazoWhatsAppExpendio(int id, string posInstanceId, out Entidades.Venta expendio, out Entidades.Usuario quien)
        {
            expendio = null;
            quien = string.IsNullOrWhiteSpace(posInstanceId) ? OperadorExpendios() : ResolverOperadorPOS(posInstanceId, _usuarioActual);
            if (!WhatsApp.Disponible) return WhatsApp.NoDisponible();
            if (quien == null) return WhatsApp.Error("Autorizate con tu usuario para enviar expendios.");

            expendio = _oVentaN.getExpedioById(id);
            if (expendio == null || expendio.IdExpendio <= 0) return WhatsApp.Error("Punto de expendio no encontrado.");
            return Negocio.PermisoPuntosExpendio.Incluye(SectoresDe(quien), expendio.Sector) ? null : WhatsApp.Error(MensajeSinPermisoExpendio);
        }

        private EnvioWhatsAppPedido PedidoWhatsApp(Entidades.Venta expendio, string documento)
        {
            bool esPresupuesto = Negocio.SectorPuntoExpendio.EsPresupuesto(expendio.Sector);
            // La lista de precios es solo del presupuesto, y no dice el total: tampoco lo dicen el mensaje ni la pagina.
            bool soloPrecios = esPresupuesto && documento == Entidades.ComprobanteLink.DocumentoPrecios;
            string comercio = ObtenerNombreEmpresaExpendio(expendio);
            string numero = (esPresupuesto ? "Presupuesto N° " : "Expendio N° ") + expendio.IdExpendio;
            decimal total = EnvioWhatsApp.AImporte(expendio.TotalImporte);

            return new EnvioWhatsAppPedido
            {
                Link = new Entidades.ComprobanteLink
                {
                    Origen = Entidades.ComprobanteLink.OrigenExpendio,
                    IdOrigen = expendio.IdExpendio,
                    Documento = soloPrecios ? Entidades.ComprobanteLink.DocumentoPrecios : Entidades.ComprobanteLink.DocumentoDetalle,
                    Comercio = comercio,
                    Comprobante = numero,
                    FechaComprobante = expendio.FechaVenta,
                    Total = soloPrecios ? (decimal?)null : total,
                    NombreArchivo = (esPresupuesto ? "Presupuesto_" : "Expendio_") + expendio.IdExpendio + ".pdf"
                },
                Persona = EnvioWhatsApp.Ficha(_oPersonaN, expendio.IdPersonaExpendio),
                NombreSinFicha = (expendio.IdentificacionExpendio ?? "").Trim(),
                Resumen = soloPrecios ? "" : EnvioWhatsApp.Pesos(total),
                Opciones = esPresupuesto
                    ? new[]
                    {
                        (Entidades.ComprobanteLink.DocumentoDetalle, "Completo (cantidades y totales)"),
                        (Entidades.ComprobanteLink.DocumentoPrecios, "Lista de precios (sin cantidades)")
                    }
                    : Array.Empty<(string, string)>(),
                Frase = esPresupuesto
                    ? "te enviamos el presupuesto N° " + expendio.IdExpendio + " de " + comercio + ", con los precios a partir del " + expendio.FechaVenta.ToString("dd/MM/yyyy") + "."
                    : "te enviamos el detalle de tu pedido (" + numero + ") de " + comercio + " por " + EnvioWhatsApp.Pesos(total) + ".",
                GenerarPdf = () => GenerarPdfExpendio(expendio, soloPrecios)
            };
        }
    }
}
