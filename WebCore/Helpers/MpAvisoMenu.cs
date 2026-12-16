// Aviso en el menu (Configuracion > Cobros con tarjeta) cuando alguna cuenta de Mercado Pago de la empresa quedo
// "vencida" (2026-12-15, plan de Mercado Pago Point). El menu se dibuja en cada pagina: se cachea por empresa unos
// minutos para no consultar la base en cada pedido. Un cambio desde la pantalla de Mercado Pago invalida el cache.
using System.Collections.Concurrent;

namespace WebCore.Helpers
{
    public static class MpAvisoMenu
    {
        private static readonly TimeSpan Duracion = TimeSpan.FromMinutes(5);
        private static readonly ConcurrentDictionary<int, (bool Hay, DateTime Hasta)> Cache = new();

        // true si la empresa tiene alguna cuenta vencida. Ante un error de base devuelve false (el aviso es cosmetico;
        // la pantalla de Mercado Pago y el mail siguen informando) y lo registra.
        public static bool HayCuentaVencida(Utilidades.IEmpresaContext empresa, ILogger log)
        {
            DateTime ahora = DateTime.UtcNow;
            if (Cache.TryGetValue(empresa.IdEmpresa, out var guardado) && guardado.Hasta > ahora) return guardado.Hay;

            bool hay = false;
            try
            {
                var repo = Infrastructure.NegocioFactory.CrearMpCuentaRepository(empresa);
                hay = repo != null && repo.Listar().Any(c => c.Estado == Entidades.MpCuenta.EstadoVencida);
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "Mercado Pago: no se pudo consultar el aviso de cuentas vencidas (empresa {IdEmpresa}).", empresa.IdEmpresa);
            }
            Cache[empresa.IdEmpresa] = (hay, ahora.Add(Duracion));
            return hay;
        }

        public static void Invalidar(int idEmpresa) => Cache.TryRemove(idEmpresa, out _);
    }
}
