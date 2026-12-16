// Mercado Pago Point, etapa 3 (2026-12-15): procesa en segundo plano los avisos de Mercado Pago guardados por el
// webhook y hace una consulta de respaldo de los cobros abiertos (por si un aviso no llega). Todo pasa por
// MpCobroPosService.ProcesarAsync, el mismo camino que usa el POS, asi un cobro se resuelve igual venga de donde venga.
// Detalle: docs/03-modulos/mercadopago-point.md "Avisos de Mercado Pago".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace WebCore.Services.MercadoPago
{
    // Lo que hace falta del cuerpo del aviso: id de la orden y su external_reference (cs-{empresa}-{cobro}).
    public sealed class MpAvisoOrden
    {
        public string? OrderId { get; set; }
        public string? ExternalReference { get; set; }

        // null si el cuerpo no es un aviso de orden entendible.
        public static MpAvisoOrden? Leer(string? cuerpo, string? dataIdQuery)
        {
            if (string.IsNullOrWhiteSpace(cuerpo)) return null;
            try
            {
                using var doc = JsonDocument.Parse(cuerpo);
                var raiz = doc.RootElement;
                if (raiz.ValueKind != JsonValueKind.Object) return null;
                string? orderId = null, referencia = null;
                if (raiz.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object)
                {
                    if (data.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String) orderId = id.GetString();
                    if (data.TryGetProperty("external_reference", out var r) && r.ValueKind == JsonValueKind.String) referencia = r.GetString();
                }
                orderId ??= dataIdQuery;
                return string.IsNullOrEmpty(orderId) ? null : new MpAvisoOrden { OrderId = orderId, ExternalReference = referencia };
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public sealed class MpEventosService : BackgroundService
    {
        private static readonly TimeSpan IntervaloAvisos = TimeSpan.FromSeconds(2);
        // Respaldo: cobros abiertos que nadie consulto en los ultimos 20 s (sin PC esperando y sin aviso).
        private static readonly TimeSpan IntervaloRespaldo = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan SinConsultarDesde = TimeSpan.FromSeconds(20);
        private const int MaxAvisosPorPasada = 50;
        private const int MaxIntentos = 5;
        private const int MaxCobrosPorEmpresa = 20;
        // Un cobro aprobado cuya venta fallo se reintenta cada 10 min (no cada 30 s: el motivo suele necesitar al admin).
        private static readonly TimeSpan ReintentoVentaFallida = TimeSpan.FromMinutes(10);

        private readonly MpCobroServicios _servicios;
        private readonly ILogger<MpEventosService> _log;
        private DateTime _ultimoRespaldoUtc = DateTime.MinValue;

        public MpEventosService(MpCobroServicios servicios, ILogger<MpEventosService> log)
        {
            _servicios = servicios;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Sin Postgres no hay tablas de Mercado Pago: el servicio no hace nada.
            if (Infrastructure.NegocioFactory.CrearMpWebhookEventoRepository() == null) return;
            try
            {
                using var timer = new PeriodicTimer(IntervaloAvisos);
                while (await timer.WaitForNextTickAsync(stoppingToken))
                {
                    try
                    {
                        await ProcesarAvisosAsync(stoppingToken);
                        if (DateTime.UtcNow - _ultimoRespaldoUtc >= IntervaloRespaldo)
                        {
                            _ultimoRespaldoUtc = DateTime.UtcNow;
                            await RespaldoAsync(stoppingToken);
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Un fallo (base caida, etc.) no frena el servicio: se reintenta en la proxima vuelta.
                        _log.LogError(ex, "Mercado Pago: fallo una pasada del procesador de avisos.");
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Apagado normal del sitio.
            }
        }

        // Avisos pendientes, en orden. Cada uno: se resuelve el cobro y se procesa (idempotente). Un aviso que falla se
        // reintenta hasta MaxIntentos veces; uno que no es de CarniSys se marca procesado sin hacer nada.
        public async Task ProcesarAvisosAsync(CancellationToken ct)
        {
            var repo = Infrastructure.NegocioFactory.CrearMpWebhookEventoRepository();
            if (repo == null) return;

            foreach (var evento in repo.ListarPendientes(MaxAvisosPorPasada, MaxIntentos))
            {
                try
                {
                    string? nota = await ProcesarAvisoAsync(evento, ct);
                    if (nota != null) _log.LogInformation("Mercado Pago: aviso {IdEvento} ignorado: {Motivo}", evento.Id, nota);
                    repo.MarcarProcesado(evento.Id);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogError(ex, "Mercado Pago: no se pudo procesar el aviso {IdEvento}.", evento.Id);
                    string error = ex.GetBaseException().Message;
                    repo.MarcarError(evento.Id, error.Length > 300 ? error.Substring(0, 300) : error);
                }
            }
        }

        // Devuelve null si se proceso, o el motivo por el que se ignora.
        private async Task<string?> ProcesarAvisoAsync(Entidades.MpWebhookEvento evento, CancellationToken ct)
        {
            var aviso = MpAvisoOrden.Leer(evento.Cuerpo, evento.DataId);
            if (aviso == null) return "no es un aviso de orden";
            var referencia = MpCobroPosService.LeerReferencia(aviso.ExternalReference);
            if (referencia == null) return "orden que no es de CarniSys";

            var servicio = _servicios.Crear(referencia.Value.IdEmpresa);
            if (servicio == null) return "Mercado Pago no esta configurado";
            var cobro = Infrastructure.NegocioFactory.CrearMpCobroRepository(new MpEmpresaFija(referencia.Value.IdEmpresa))
                ?.Obtener(referencia.Value.IdCobro);
            if (cobro == null) return "cobro inexistente";
            // La orden del aviso tiene que ser la del cobro (no se confia en la referencia sola).
            if (!string.Equals(cobro.MpOrderId, aviso.OrderId, StringComparison.Ordinal))
                return "la orden no coincide con la del cobro";
            if (cobro.Modo == Entidades.MpCobro.ModoPrueba) return "prueba de $1 (la maneja la pantalla de Points)";

            await servicio.ProcesarAsync(cobro.Id, "webhook", null, ct);
            return null;
        }

        // Consulta de respaldo: por cada empresa con cuentas conectadas, cobros abiertos (o aprobados sin venta) que
        // nadie consulto hace rato. Cubre avisos perdidos y la PC cerrada a mitad de un cobro.
        public async Task RespaldoAsync(CancellationToken ct)
        {
            var job = Infrastructure.NegocioFactory.CrearMpCuentaJobRepository();
            if (job == null) return;
            var empresas = job.ListarConectadas().Select(c => c.IdEmpresa).Distinct().ToList();

            foreach (int idEmpresa in empresas)
            {
                var servicio = _servicios.Crear(idEmpresa);
                var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(new MpEmpresaFija(idEmpresa));
                if (servicio == null || cobros == null) continue;

                List<Entidades.MpCobro> pendientes = cobros.ListarParaConsultar(DateTime.UtcNow - SinConsultarDesde, MaxCobrosPorEmpresa);
                foreach (var c in pendientes)
                {
                    if (!string.IsNullOrEmpty(c.ErrorVenta) && c.UltimaConsultaMpUtc.HasValue
                        && DateTime.UtcNow - c.UltimaConsultaMpUtc.Value < ReintentoVentaFallida)
                        continue;
                    try
                    {
                        await servicio.ProcesarAsync(c.Id, "consulta", null, ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _log.LogError(ex, "Mercado Pago: fallo la consulta de respaldo del cobro {IdCobro} (empresa {IdEmpresa}).", c.Id, idEmpresa);
                    }
                }
            }
        }
    }
}
