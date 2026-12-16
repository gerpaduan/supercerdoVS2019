// Mercado Pago Point, etapa 3 (2026-12-15): conciliacion diaria de los cobros con Point de un titular contra los pagos
// aprobados en su cuenta de Mercado Pago. MpConciliador es la regla pura (con tests); MpConciliacionService la corre
// una vez por dia en segundo plano. Las diferencias quedan en mp_conciliacion_items para el admin (pantalla "Cobros
// Mercado Pago"). Detalle y reglas: docs/03-modulos/mercadopago-point.md "Conciliacion".
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpConciliacionMarca
    {
        public int IdCobro { get; set; }
        // "ok", "probable", "sin_coincidencia" o "diferencia" (mp_cobros.conciliacion).
        public string Resultado { get; set; } = "";
        public string? PaymentId { get; set; }
    }

    public sealed class MpConciliacionResultado
    {
        public List<Entidades.MpConciliacionItem> Items { get; } = new List<Entidades.MpConciliacionItem>();
        public List<MpConciliacionMarca> Marcas { get; } = new List<MpConciliacionMarca>();
    }

    public static class MpConciliador
    {
        public const string ResultadoOk = "ok";
        public const string ResultadoProbable = "probable";
        public const string ResultadoSinCoincidencia = "sin_coincidencia";
        public const string ResultadoDiferencia = "diferencia";
        // Un cobro tipeado a mano se cruza con un pago del mismo monto aprobado hasta 15 min antes o despues (plan).
        public static readonly TimeSpan VentanaManual = TimeSpan.FromMinutes(15);
        public const string OperacionPos = "pos_payment";

        // fecha: dia conciliado (local). desdeUtc/hastaUtc: ese dia en UTC (los pagos "sin cobro" se buscan solo ahi;
        // la lista de pagos puede traer 15 min de mas a cada lado para los cobros manuales del borde del dia).
        // cobros: integrados aprobados (o para revisar) y manuales del titular en el dia. ventaExiste: null = no se sabe.
        public static MpConciliacionResultado Conciliar(int idEmpresa, int idTitular, DateTime fecha, DateTime desdeUtc, DateTime hastaUtc,
                                                        IReadOnlyList<MpPago> pagos, IReadOnlyList<Entidades.MpCobro> cobros,
                                                        Func<int, bool?> ventaExiste)
        {
            var r = new MpConciliacionResultado();
            var usados = new HashSet<string>(StringComparer.Ordinal);

            Entidades.MpConciliacionItem Item(string tipo, Entidades.MpCobro? c, MpPago? p, string detalle) => new Entidades.MpConciliacionItem
            {
                IdEmpresa = idEmpresa,
                IdTitular = idTitular,
                Fecha = fecha.Date,
                Tipo = tipo,
                IdCobro = c?.Id,
                IdVenta = c?.IdVenta,
                PaymentIdMp = p?.Id,
                MontoMp = p?.Monto,
                MontoCarniSys = c?.Monto,
                Detalle = detalle
            };

            void Marcar(Entidades.MpCobro c, string resultado, MpPago? p)
            {
                r.Marcas.Add(new MpConciliacionMarca { IdCobro = c.Id, Resultado = resultado, PaymentId = p?.Id });
                if (p != null) usados.Add(p.Id);
            }

            void RevisarVenta(Entidades.MpCobro c)
            {
                if (c.IdVenta.HasValue && ventaExiste(c.IdVenta.Value) == false)
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoVentaAnulada, c, null, "La venta #" + c.IdVenta + " del cobro ya no existe (se eliminó) pero el pago sigue en Mercado Pago."));
            }

            // 1) Cobros integrados: se cruzan por external_reference (cs-{empresa}-{cobro}).
            foreach (var c in cobros.Where(x => x.Modo == Entidades.MpCobro.ModoIntegrado).OrderBy(x => x.Id))
            {
                if (c.Estado != Entidades.MpCobro.EstadoAprobada && c.Estado != Entidades.MpCobro.EstadoRevisar) continue;
                if (!c.IdVenta.HasValue)
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoAprobadoSinVenta, c, null,
                        "Cobro aprobado con el Point sin venta registrada" + (string.IsNullOrEmpty(c.ErrorVenta) ? "." : ": " + c.ErrorVenta)));
                if (c.CajaCerrada)
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoCajaCerrada, c, null, "La venta se registró con la caja del vendedor ya cerrada."));
                RevisarVenta(c);

                var pago = pagos.FirstOrDefault(p => !usados.Contains(p.Id) && string.Equals(p.ExternalReference, c.ExternalReference, StringComparison.Ordinal));
                if (pago == null)
                {
                    Marcar(c, ResultadoSinCoincidencia, null);
                    continue;
                }
                if (pago.Monto != c.Monto)
                {
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoMontoDistinto, c, pago, "Mercado Pago aprobó un monto distinto del cobrado."));
                    Marcar(c, ResultadoDiferencia, pago);
                }
                else
                {
                    Marcar(c, ResultadoOk, pago);
                }
            }

            // 2) Cobros manuales: con numero de operacion, cruce exacto; sin el, mismo monto y +-15 min (el mas cercano).
            var manuales = cobros.Where(x => x.Modo == Entidades.MpCobro.ModoManual)
                .OrderBy(x => string.IsNullOrEmpty(x.NroOperacionManual) ? 1 : 0).ThenBy(x => x.CreadoUtc).ToList();
            foreach (var c in manuales)
            {
                RevisarVenta(c);
                var libres = pagos.Where(p => !usados.Contains(p.Id)).ToList();

                if (!string.IsNullOrEmpty(c.NroOperacionManual))
                {
                    string nro = c.NroOperacionManual.Trim();
                    var exacto = libres.FirstOrDefault(p => string.Equals(p.CodigoAutorizacion, nro, StringComparison.OrdinalIgnoreCase)
                                                            || string.Equals(p.Id, nro, StringComparison.Ordinal));
                    if (exacto != null)
                    {
                        if (exacto.Monto != c.Monto)
                        {
                            r.Items.Add(Item(Entidades.MpConciliacionItem.TipoMontoDistinto, c, exacto, "El pago con ese número de operación tiene otro monto."));
                            Marcar(c, ResultadoDiferencia, exacto);
                        }
                        else
                        {
                            Marcar(c, ResultadoOk, exacto);
                        }
                        continue;
                    }
                }

                var candidato = libres
                    .Where(p => p.Monto == c.Monto && p.AprobadoUtc.HasValue && (p.AprobadoUtc.Value - c.CreadoUtc).Duration() <= VentanaManual)
                    .OrderBy(p => (p.AprobadoUtc!.Value - c.CreadoUtc).Duration())
                    .FirstOrDefault();
                if (candidato != null)
                {
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoManualProbable, c, candidato,
                        "Cobro ingresado a mano: coincide en monto y horario con un pago de Mercado Pago (verificalo)."));
                    Marcar(c, ResultadoProbable, candidato);
                }
                else
                {
                    r.Items.Add(Item(Entidades.MpConciliacionItem.TipoManualSinCoincidencia, c, null,
                        "Cobro ingresado a mano sin un pago de Mercado Pago del mismo monto cerca de ese horario."));
                    Marcar(c, ResultadoSinCoincidencia, null);
                }
            }

            // 3) Pagos de terminal (o de CarniSys) del dia que no corresponden a ningun cobro.
            foreach (var p in pagos.Where(p => !usados.Contains(p.Id)
                                               && p.AprobadoUtc.HasValue && p.AprobadoUtc.Value >= desdeUtc && p.AprobadoUtc.Value < hastaUtc
                                               && (p.TipoOperacion == OperacionPos || (p.ExternalReference ?? "").StartsWith("cs-", StringComparison.Ordinal))))
            {
                r.Items.Add(Item(Entidades.MpConciliacionItem.TipoPagoSinCobro, null, p,
                    "Pago aprobado en el Point sin cobro ni venta en CarniSys."));
            }

            return r;
        }
    }

    // Corre la conciliacion de todos los titulares conectados, una vez por dia, sobre el dia anterior.
    public sealed class MpConciliacionService : BackgroundService
    {
        private static readonly TimeSpan DemoraInicial = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan Intervalo = TimeSpan.FromHours(1);
        // Desde esta hora local se concilia el dia anterior (Mercado Pago ya tiene todos los pagos aprobados).
        private const int HoraDesde = 5;

        private readonly MpCobroServicios _servicios;
        private readonly ILogger<MpConciliacionService> _log;
        private DateTime? _ultimoDiaConciliado;

        public MpConciliacionService(MpCobroServicios servicios, ILogger<MpConciliacionService> log)
        {
            _servicios = servicios;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (Infrastructure.NegocioFactory.CrearMpCuentaJobRepository() == null) return;
            try
            {
                await Task.Delay(DemoraInicial, stoppingToken);
                using var timer = new PeriodicTimer(Intervalo);
                do
                {
                    DateTime ahora = DateTime.Now;
                    DateTime ayer = ahora.Date.AddDays(-1);
                    if (ahora.Hour >= HoraDesde && _ultimoDiaConciliado != ayer)
                    {
                        await PasadaAsync(ayer, stoppingToken);
                        _ultimoDiaConciliado = ayer;
                    }
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Apagado normal del sitio.
            }
        }

        public async Task PasadaAsync(DateTime fecha, CancellationToken ct)
        {
            var job = Infrastructure.NegocioFactory.CrearMpCuentaJobRepository();
            if (job == null) return;
            foreach (var cuenta in job.ListarConectadas())
            {
                try
                {
                    string? error = await _servicios.ConciliarAsync(cuenta.IdEmpresa, cuenta.IdTitular, fecha, ct);
                    if (error != null)
                        _log.LogWarning("Mercado Pago: no se concilio el titular {IdTitular} (empresa {IdEmpresa}) del {Fecha:yyyy-MM-dd}: {Motivo}",
                            cuenta.IdTitular, cuenta.IdEmpresa, fecha, error);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.LogError(ex, "Mercado Pago: fallo la conciliacion del titular {IdTitular} (empresa {IdEmpresa}).", cuenta.IdTitular, cuenta.IdEmpresa);
                }
            }
        }
    }
}
