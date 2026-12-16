// Job diario que renueva los tokens de Mercado Pago de TODAS las empresas antes de que venzan (2026-12-15, regla del
// usuario: el job usa un rol restringido a leer/actualizar solo mp_cuentas -> DatosPostgres.MpCuentaJobPg). Es el
// primer BackgroundService de WebCore: un solo contenedor en la VPS, asi que no hace falta coordinar instancias; igual
// cada cuenta se renueva con la fila bloqueada (FOR UPDATE), asi que un pedido del POS que renueve a la vez no se pisa.
// Si Mercado Pago no esta configurado en el servidor (variables de entorno) o el motor no es Postgres, no hace nada.
namespace WebCore.Services.MercadoPago
{
    public sealed class MpTokenRenewalService : BackgroundService
    {
        // Primera pasada unos minutos despues de arrancar (no compite con el arranque del sitio) y despues una por dia.
        private static readonly TimeSpan DemoraInicial = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan Intervalo = TimeSpan.FromDays(1);

        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger<MpTokenRenewalService> _log;

        public MpTokenRenewalService(IMercadoPagoOAuthClient oauth, IMpAvisoAdmins aviso, ILogger<MpTokenRenewalService> log)
        {
            _oauth = oauth;
            _aviso = aviso;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await Task.Delay(DemoraInicial, stoppingToken);
                using var timer = new PeriodicTimer(Intervalo);
                do
                {
                    await PasadaAsync(stoppingToken);
                }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Apagado normal del sitio.
            }
        }

        // Una pasada: renueva las cuentas cuyo token entra en la ventana de renovacion. Un error en una cuenta no corta
        // las demas.
        public async Task PasadaAsync(CancellationToken ct)
        {
            var repo = Infrastructure.NegocioFactory.CrearMpCuentaJobRepository();
            var cipher = MpTokenCipher.DesdeEntorno();
            if (repo == null || cipher == null || !Helpers.MercadoPagoSettings.OAuthConfigurado) return;

            var servicio = new MpTokenService(_oauth, cipher, _aviso, _log);
            DateTime ahora = DateTime.UtcNow;
            List<Entidades.MpCuenta> cuentas;
            try
            {
                cuentas = repo.ListarParaRenovar(ahora.AddDays(MpTokenService.DiasMargenRenovacion), ahora);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Mercado Pago: el job de renovacion no pudo listar las cuentas; se reintenta en la proxima pasada.");
                return;
            }

            int renovadas = 0, vencidas = 0, reintentos = 0;
            foreach (var pendiente in cuentas)
            {
                if (ct.IsCancellationRequested) break;
                try
                {
                    using var bloqueo = repo.Bloquear(pendiente.IdTitular);
                    // Ya bloqueada, puede haber cambiado (la renovo un pedido o la desconectaron): se vuelve a mirar.
                    if (bloqueo == null || !MpTokenService.NecesitaRenovar(bloqueo.Cuenta, ahora)) continue;
                    switch (await servicio.RenovarBloqueadaAsync(bloqueo, ct))
                    {
                        case MpRenovacion.Renovada: renovadas++; break;
                        case MpRenovacion.Vencida: vencidas++; break;
                        case MpRenovacion.Reintentar: reintentos++; break;
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
                {
                    _log.LogError(ex, "Mercado Pago: fallo la renovacion del titular {IdTitular} (empresa {IdEmpresa}); se reintenta en la proxima pasada.",
                        pendiente.IdTitular, pendiente.IdEmpresa);
                }
            }

            if (cuentas.Count > 0)
                _log.LogInformation("Mercado Pago: renovacion diaria: {Total} cuentas, {Renovadas} renovadas, {Vencidas} vencidas, {Reintentos} a reintentar.",
                    cuentas.Count, renovadas, vencidas, reintentos);
        }
    }
}
