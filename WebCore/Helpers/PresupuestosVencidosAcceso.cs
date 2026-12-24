// Quien ve en la campana los presupuestos vencidos y puede extenderlos. Lo usan el layout (mostrar la campana) y
// NotificacionesController (que lo exige en cada accion). La regla esta en Negocio.PresupuestosVencidos.PuedeDecidir.
using WebCore.Infrastructure;
using WebCore.Services;

namespace WebCore.Helpers
{
    public static class PresupuestosVencidosAcceso
    {
        // Mismo criterio que PuntosExpendioController.SectoresDe: "Ventas" (modificar) o "Puntos de expendio" con el sector.
        // Solo consulta la base si el usuario tiene el permiso Puntos de expendio y no el de Ventas.
        public static bool Puede(IUsuarioSesionService sesion)
        {
            if (!PosBorradorSettings.CampanaAdminHabilitada) return false; // sin tabla notificaciones (SQL Server) o apagada
            var usuario = sesion.UsuarioActual;
            if (usuario == null) return false;
            if (usuario.Admin) return true;
            if (usuario.EsUsuarioProduccion) return false;

            bool porVentas = NegocioFactory.CrearUsuario(sesion.Empresa)
                .tienePermiso(usuario, Entidades.Permisos.Venta.NuevaVenta, DateTime.Today, usuario.Id);
            bool tiene = !porVentas && Negocio.PermisoPuntosExpendio.Tiene(usuario);
            var elegidos = tiene ? NegocioFactory.CrearPermisoSectoresExpendioRepository(sesion.Empresa).obtenerSectoresDeUsuario(usuario.Id) : null;
            return Negocio.PresupuestosVencidos.PuedeDecidir(usuario, Negocio.PermisoPuntosExpendio.Sectores(porVentas, tiene, elegidos));
        }
    }
}
