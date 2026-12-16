// Mercado Pago Point, etapa 3 (2026-12-15): recibe los avisos (webhooks) de Mercado Pago en POST /MercadoPago/Webhook.
// Anonimo (lo llama Mercado Pago, sin sesion ni antiforgery). Solo valida la firma, guarda el aviso crudo y responde
// enseguida; el procesamiento lo hace MpEventosService en segundo plano, que NO confia en el cuerpo: consulta la orden
// a Mercado Pago con el token del titular. Detalle: docs/03-modulos/mercadopago-point.md "Avisos de Mercado Pago".
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    public class MercadoPagoWebhookController : Controller
    {
        // Los avisos de Mercado Pago son chicos; mas que esto no es un aviso real.
        private const int MaxCuerpoBytes = 64 * 1024;
        // De un aviso con firma invalida se guarda solo el principio (auditoria, sin llenar la base).
        private const int MaxCuerpoInvalido = 2048;

        private readonly ILogger<MercadoPagoWebhookController> _log;

        public MercadoPagoWebhookController(ILogger<MercadoPagoWebhookController> log)
        {
            _log = log;
        }

        [HttpPost("MercadoPago/Webhook")]
        public async Task<IActionResult> Webhook()
        {
            var repo = Infrastructure.NegocioFactory.CrearMpWebhookEventoRepository();
            if (repo == null) return StatusCode(503);

            // Cuerpo crudo con tope de tamano.
            string cuerpo;
            using (var lector = new StreamReader(Request.Body, Encoding.UTF8))
            {
                var buffer = new char[MaxCuerpoBytes + 1];
                int leidos = await lector.ReadBlockAsync(buffer, 0, buffer.Length);
                if (leidos > MaxCuerpoBytes) return StatusCode(413);
                cuerpo = new string(buffer, 0, leidos);
            }

            string? dataId = Request.Query["data.id"];
            string? xRequestId = Request.Headers["x-request-id"];
            string? xSignature = Request.Headers["x-signature"];
            string? secreto = Helpers.MercadoPagoSettings.WebhookSecret;
            if (string.IsNullOrEmpty(secreto))
                _log.LogError("Mercado Pago: llego un aviso pero falta la variable {Variable}: no se puede validar.", Helpers.MercadoPagoSettings.VarWebhookSecret);

            bool valida = MpWebhookFirma.Validar(xSignature, xRequestId, dataId, secreto, DateTime.UtcNow);
            var (tipo, accion) = LeerTipo(cuerpo);

            var evento = new Entidades.MpWebhookEvento
            {
                // Un aviso invalido no ocupa el x-request-id (no puede "tapar" al aviso real con el mismo id).
                XRequestId = valida && !string.IsNullOrWhiteSpace(xRequestId)
                    ? xRequestId.Trim()
                    : "invalido:" + Guid.NewGuid().ToString("N"),
                DataId = Recortar(dataId, 100),
                Tipo = Recortar(tipo ?? Request.Query["type"], 50),
                Accion = Recortar(accion, 100),
                Cuerpo = valida ? cuerpo : Recortar(cuerpo, MaxCuerpoInvalido),
                FirmaValida = valida
            };

            bool nuevo = repo.Registrar(evento);
            if (!valida)
            {
                _log.LogWarning("Mercado Pago: aviso con firma invalida (data.id {DataId}).", evento.DataId);
                return Unauthorized();
            }
            if (!nuevo)
                _log.LogInformation("Mercado Pago: aviso repetido (x-request-id ya recibido), se ignora.");
            return Ok();
        }

        // "type" y "action" del cuerpo, si es JSON. Un cuerpo raro no impide guardar el aviso.
        private (string? Tipo, string? Accion) LeerTipo(string cuerpo)
        {
            try
            {
                using var doc = JsonDocument.Parse(cuerpo);
                var raiz = doc.RootElement;
                if (raiz.ValueKind != JsonValueKind.Object) return (null, null);
                string? tipo = raiz.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                string? accion = raiz.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
                return (tipo, accion);
            }
            catch (JsonException)
            {
                _log.LogInformation("Mercado Pago: aviso con cuerpo que no es JSON.");
                return (null, null);
            }
        }

        private static string? Recortar(string? texto, int max) =>
            texto == null ? null : texto.Length <= max ? texto : texto.Substring(0, max);
    }
}
