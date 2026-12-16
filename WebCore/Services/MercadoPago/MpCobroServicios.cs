// Mercado Pago Point, etapa 3 (2026-12-15): arma el servicio de cobro (MpCobroPosService) para una empresa. Lo usan el
// POS (empresa de la sesion), el aviso de Mercado Pago y los trabajos en segundo plano (empresa del cobro). Singleton:
// los repositorios se crean en cada llamada, con el tenant de la empresa pedida.
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpCobroServicios
    {
        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly IMercadoPagoPointApi _api;
        private readonly IMpAvisoAdmins _aviso;
        private readonly IMpVentaCreador _ventas;
        private readonly ILogger<MpCobroServicios> _log;

        public MpCobroServicios(IMercadoPagoOAuthClient oauth, IMercadoPagoPointApi api, IMpAvisoAdmins aviso,
                                IMpVentaCreador ventas, ILogger<MpCobroServicios> log)
        {
            _oauth = oauth;
            _api = api;
            _aviso = aviso;
            _ventas = ventas;
            _log = log;
        }

        // null si el servidor no usa Postgres o no tiene la clave de cifrado de Mercado Pago (no hay cobro con Point).
        public MpCobroPosService? Crear(int idEmpresa)
        {
            var empresa = new MpEmpresaFija(idEmpresa);
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(empresa);
            var points = Infrastructure.NegocioFactory.CrearMpPointRepository(empresa);
            var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(empresa);
            var cipher = MpTokenCipher.DesdeEntorno();
            if (cuentas == null || points == null || cobros == null || cipher == null) return null;

            var tokens = new MpTokenService(_oauth, cipher, _aviso, _log);
            return new MpCobroPosService(idEmpresa, points, cobros, _api,
                (idTitular, ct) => tokens.ObtenerAccessTokenAsync(cuentas, idTitular, ct), _ventas, _aviso, _log);
        }

        // Concilia un dia (local) de un titular: pagos aprobados en Mercado Pago contra los cobros de CarniSys. Guarda las
        // diferencias (reemplaza las no revisadas de ese dia) y marca cada cobro. Devuelve null si se hizo, o el motivo.
        public async Task<string?> ConciliarAsync(int idEmpresa, int idTitular, DateTime fecha, CancellationToken ct)
        {
            var empresa = new MpEmpresaFija(idEmpresa);
            var cuentas = Infrastructure.NegocioFactory.CrearMpCuentaRepository(empresa);
            var cobros = Infrastructure.NegocioFactory.CrearMpCobroRepository(empresa);
            var conciliacion = Infrastructure.NegocioFactory.CrearMpConciliacionRepository(empresa);
            var cipher = MpTokenCipher.DesdeEntorno();
            if (cuentas == null || cobros == null || conciliacion == null || cipher == null) return "Mercado Pago no está configurado.";

            string token;
            try
            {
                token = await new MpTokenService(_oauth, cipher, _aviso, _log).ObtenerAccessTokenAsync(cuentas, idTitular, ct);
            }
            catch (MpCuentaNoDisponibleException ex)
            {
                return ex.Message;
            }

            // Dia local -> UTC (el servidor corre en hora de Argentina, como el resto de CarniSys).
            DateTime desdeLocal = DateTime.SpecifyKind(fecha.Date, DateTimeKind.Local);
            DateTime desdeUtc = desdeLocal.ToUniversalTime();
            DateTime hastaUtc = desdeLocal.AddDays(1).ToUniversalTime();
            var r = await _api.BuscarPagosAprobadosAsync(token,
                new DateTimeOffset(desdeUtc - MpConciliador.VentanaManual), new DateTimeOffset(hastaUtc + MpConciliador.VentanaManual), ct);
            if (!r.Ok || r.Valor == null) return "Mercado Pago no devolvió los pagos (" + (r.StatusHttp?.ToString() ?? "sin respuesta") + ").";

            var lista = cobros.ListarParaConciliar(idTitular, desdeUtc, hastaUtc);
            var ventaN = Infrastructure.NegocioFactory.CrearVenta(empresa, Infrastructure.NegocioFactory.CrearParametros(empresa));
            var resultado = MpConciliador.Conciliar(idEmpresa, idTitular, fecha.Date, desdeUtc, hastaUtc, r.Valor, lista, idVenta =>
            {
                try
                {
                    return ventaN.getVentaById(idVenta) != null;
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "Mercado Pago: conciliacion sin poder leer la venta {IdVenta}.", idVenta);
                    return null;
                }
            });

            conciliacion.Reemplazar(idTitular, fecha.Date, resultado.Items);
            foreach (var m in resultado.Marcas)
            {
                if (!cobros.MarcarConciliado(m.IdCobro, m.Resultado, m.PaymentId))
                    _log.LogWarning("Mercado Pago: el pago {PaymentId} ya concilia otro cobro (cobro {IdCobro}).", m.PaymentId, m.IdCobro);
            }
            _log.LogInformation("Mercado Pago: conciliado el titular {IdTitular} (empresa {IdEmpresa}) del {Fecha:yyyy-MM-dd}: {Pagos} pagos, {Cobros} cobros, {Items} diferencias.",
                idTitular, idEmpresa, fecha, r.Valor.Count, lista.Count, resultado.Items.Count);
            return null;
        }
    }
}
