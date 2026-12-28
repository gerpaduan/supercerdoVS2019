// Resumen de cuenta corriente y recibo de pago por WhatsApp (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de
// descarga"): que PDF se envia y quien puede. Lo comun con ventas y expendios esta en Helpers/EnvioWhatsApp.cs.
using System;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Controllers
{
    public partial class FinanzasController
    {
        private EnvioWhatsApp WhatsApp => new EnvioWhatsApp(this, _empresa);

        // ===== Cuenta corriente: id = persona. Mismas reglas que PDF, Excel y Mail (ValidarSalidaCtaCte) =====
        [HttpGet]
        public IActionResult DatosWhatsAppCtaCte(int id, string fechaDesde, bool mostrarAnulados = false, int idTitular = 0, bool desdePos = false, string posInstanceId = "")
        {
            DateTime fecha = ParsearFechaCuentaCorriente(fechaDesde);
            var rechazo = RechazoWhatsAppCtaCte(id, desdePos, posInstanceId, ref fecha, out var persona);
            return rechazo ?? WhatsApp.Datos(PedidoWhatsAppCtaCte(persona, fecha, mostrarAnulados, idTitular));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CrearLinkWhatsAppCtaCte(int id, string fechaDesde, string sello, string telefono, bool guardarTelefono = false, bool mostrarAnulados = false, int idTitular = 0, bool desdePos = false, string posInstanceId = "")
        {
            DateTime fecha = ParsearFechaCuentaCorriente(fechaDesde);
            var rechazo = RechazoWhatsAppCtaCte(id, desdePos, posInstanceId, ref fecha, out var persona);
            return rechazo ?? WhatsApp.Crear(PedidoWhatsAppCtaCte(persona, fecha, mostrarAnulados, idTitular), sello, telefono, guardarTelefono,
                QuienEnviaWhatsApp(desdePos, posInstanceId));
        }

        [HttpGet]
        public IActionResult LinksWhatsAppCtaCte(int id, bool desdePos = false, string posInstanceId = "")
        {
            DateTime fecha = DateTime.Today;
            return RechazoWhatsAppCtaCte(id, desdePos, posInstanceId, ref fecha, out _) ?? WhatsApp.Listar(Entidades.ComprobanteLink.OrigenCtaCte, id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AnularLinkWhatsAppCtaCte(int id, int idLink, bool desdePos = false, string posInstanceId = "")
        {
            DateTime fecha = DateTime.Today;
            return RechazoWhatsAppCtaCte(id, desdePos, posInstanceId, ref fecha, out _)
                ?? WhatsApp.Anular(Entidades.ComprobanteLink.OrigenCtaCte, id, idLink, QuienEnviaWhatsApp(desdePos, posInstanceId));
        }

        // null si puede; fecha queda acotada a los dias que su permiso deja ver.
        private IActionResult RechazoWhatsAppCtaCte(int idPersona, bool desdePos, string posInstanceId, ref DateTime fecha, out Entidades.Persona persona)
        {
            persona = null;
            if (!WhatsApp.Disponible) return WhatsApp.NoDisponible();
            string sinPermiso = ValidarSalidaCtaCte(desdePos, posInstanceId, ref fecha);
            if (sinPermiso != null) return WhatsApp.Error(sinPermiso);
            persona = _oPersonaN.findById(idPersona);
            return persona == null || persona.IdPersona <= 0 ? WhatsApp.Error("Persona no encontrada.") : null;
        }

        private EnvioWhatsAppPedido PedidoWhatsAppCtaCte(Entidades.Persona persona, DateTime fecha, bool mostrarAnulados, int idTitular)
        {
            // Igual que el mail: el PDF sale a un tercero y NUNCA lleva el control fiscal.
            byte[] pdf = GenerarPdfCuentaCorrienteBytes(persona.IdPersona, fecha, mostrarAnulados, idTitular, false, out string archivo, out decimal saldo);
            string comercio = NombreEmpresaWhatsApp(_usuarioActual.Empresa ?? _oSucursalN.findEmpresaById(_empresa.IdEmpresa));
            string desde = "desde el " + fecha.ToString("dd/MM/yyyy");
            // El saldo de un solo titular no es el de la cuenta, y el de una cuenta reservada no se dice.
            bool decirSaldo = idTitular <= 0 && !_ctaCteReservada.SaldoOculto(persona.IdPersona);

            return new EnvioWhatsAppPedido
            {
                Link = new Entidades.ComprobanteLink
                {
                    Origen = Entidades.ComprobanteLink.OrigenCtaCte,
                    IdOrigen = persona.IdPersona,
                    Documento = Entidades.ComprobanteLink.DocumentoResumen,
                    Comercio = comercio,
                    // Sin nombre, fecha ni total: la pagina no dice de quien es la cuenta ni cuanto debe (el link se puede reenviar).
                    Comprobante = "Resumen de cuenta corriente " + desde,
                    NombreArchivo = "Cuenta_corriente.pdf"
                },
                Filtros = ":" + fecha.ToString("yyyyMMdd") + ":" + idTitular + ":" + mostrarAnulados,
                Persona = EnvioWhatsApp.Ficha(_oPersonaN, persona.IdPersona),
                NombreSinFicha = (persona.razonSocial ?? "").Trim(),
                Frase = "te enviamos el resumen de tu cuenta corriente en " + comercio + ", " + desde + "." +
                        (decirSaldo ? "\n\n" + Negocio.ComprobanteLink.TextoSaldo(saldo, DateTime.Today) : ""),
                GenerarPdf = () => pdf
            };
        }

        // ===== Recibo de un pago o cobro: id = pago. Mismas reglas que su PDF, ticket y email =====
        [HttpGet]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaPagos, "id")]
        public IActionResult DatosWhatsAppPago(int id) =>
            RechazoWhatsAppPago(id, out var recibo) ?? WhatsApp.Datos(PedidoWhatsAppPago(recibo));

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaPagos, "id")]
        public IActionResult CrearLinkWhatsAppPago(int id, string sello, string telefono, bool guardarTelefono = false, bool desdePos = false, string posInstanceId = "") =>
            RechazoWhatsAppPago(id, out var recibo)
            ?? WhatsApp.Crear(PedidoWhatsAppPago(recibo), sello, telefono, guardarTelefono, QuienEnviaWhatsApp(desdePos, posInstanceId));

        [HttpGet]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaPagos, "id")]
        public IActionResult LinksWhatsAppPago(int id) =>
            RechazoWhatsAppPago(id, out _, soloVer: true) ?? WhatsApp.Listar(Entidades.ComprobanteLink.OrigenPago, id);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [ProtegerRegistroReservado(Entidades.RestriccionCtaCteReservada.TablaPagos, "id")]
        public IActionResult AnularLinkWhatsAppPago(int id, int idLink, bool desdePos = false, string posInstanceId = "") =>
            RechazoWhatsAppPago(id, out _, soloVer: true)
            ?? WhatsApp.Anular(Entidades.ComprobanteLink.OrigenPago, id, idLink, QuienEnviaWhatsApp(desdePos, posInstanceId));

        private IActionResult RechazoWhatsAppPago(int id, out ReciboPagoVm recibo, bool soloVer = false)
        {
            recibo = null;
            if (!WhatsApp.Disponible) return WhatsApp.NoDisponible();
            recibo = ConstruirReciboPagoVm(id);
            if (recibo?.Pago == null || recibo.Pago.Id <= 0) return WhatsApp.Error("Pago no encontrado.");
            // El PDF no dice que se elimino: no se le manda a nadie. (Los links ya enviados se pueden ver y anular igual: soloVer.)
            return recibo.Pago.Eliminado && !soloVer ? WhatsApp.Error("Este pago está eliminado: no se puede enviar.") : null;
        }

        private EnvioWhatsAppPedido PedidoWhatsAppPago(ReciboPagoVm recibo)
        {
            var pago = recibo.Pago;
            string numero = string.IsNullOrWhiteSpace(pago.NroRecibo) ? "N° " + pago.Id : pago.NroRecibo.Trim();
            string comercio = NombreEmpresaWhatsApp(recibo.Empresa);
            decimal importe = EnvioWhatsApp.AImporte(pago.Importe);

            return new EnvioWhatsAppPedido
            {
                Link = new Entidades.ComprobanteLink
                {
                    Origen = Entidades.ComprobanteLink.OrigenPago,
                    IdOrigen = pago.Id,
                    Documento = Entidades.ComprobanteLink.DocumentoRecibo,
                    Comercio = comercio,
                    Comprobante = "Recibo de pago " + numero,
                    FechaComprobante = pago.Fecha,
                    Total = importe,
                    NombreArchivo = "Recibo_" + numero.Replace("N° ", "").Replace("/", "-") + ".pdf"
                },
                Persona = EnvioWhatsApp.Ficha(_oPersonaN, pago.Persona?.IdPersona),
                NombreSinFicha = (pago.Persona?.razonSocial ?? "").Trim(),
                Resumen = EnvioWhatsApp.Pesos(importe),
                // El saldo no se dice en el mensaje; el recibo en PDF si lo trae, como el del mail.
                Frase = "te enviamos el recibo de pago " + numero + " de " + comercio + " por " + EnvioWhatsApp.Pesos(importe) + ", del " + pago.Fecha.ToString("dd/MM/yyyy") + ".",
                GenerarPdf = () => WebCore.Services.GenerarDocsCore.GenerarPdfPago(recibo)
            };
        }

        // Quien queda registrado: el operador del POS o el identificado en Finanzas si la cuenta es compartida.
        private Entidades.Usuario QuienEnviaWhatsApp(bool desdePos, string posInstanceId) =>
            desdePos ? ResolverOperadorPOS(posInstanceId, _usuarioActual) : UsuarioConsultaCtaCte();

        private static string NombreEmpresaWhatsApp(Entidades.Empresa empresa)
        {
            string nombre = empresa == null ? "" : (!string.IsNullOrWhiteSpace(empresa.NombreFantasia) ? empresa.NombreFantasia : empresa.RazonSocialAfip);
            return string.IsNullOrWhiteSpace(nombre) ? "CarniSys" : nombre.Trim();
        }
    }
}
