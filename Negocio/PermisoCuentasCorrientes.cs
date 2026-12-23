// Permisos de cuentas corrientes, pagos y cheques (2026-12-22, ver docs/DECISIONS.md "Permisos: Cuentas corrientes,
// Ventas y puntos de expendio"). Logica pura, sin base ni sesion. Hay dos permisos y ninguno vale por el otro:
//   - "Cuentas corrientes" (menu, fila formCtasCtes): lo unico que cuenta FUERA del POS.
//   - "POS - Ctas.Ctes Persona" (fila formCtaCtePersona): lo unico que cuenta DENTRO del POS.
// Se busca por la clave de CONSULTA de la fila y no con tienePermiso: "Pagos" y el permiso del POS comparten la clave de
// edicion formAddOrEditPago, y las filas "Pagos"/"Cheques" quedaron con "editar = 0" en usuarios a los que nadie se lo dio.
// Solo rige con Postgres (lo decide el llamador); con SQL Server siguen las reglas anteriores.
using System;
using System.Linq;

namespace Negocio
{
    public static class PermisoCuentasCorrientes
    {
        public const string MensajeSinPermiso = "No tenés permiso para cargar ni modificar pagos y cobros desde el menú (Cuentas corrientes: Ver y modificar).";

        // ===== Menu: "Cuentas corrientes" =====

        public static bool PuedeVer(Entidades.Usuario quien) =>
            quien != null && (quien.Admin || (Fila(quien, Entidades.Permisos.Finanza.VerCtasCtes)?.DiasPermitidosVer ?? -1) >= 0);

        // Tiene "Ver y modificar" (sin mirar fechas): exige las dos partes; un "editar" suelto no habilita nada.
        public static bool PuedeModificar(Entidades.Usuario quien)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            var fila = Fila(quien, Entidades.Permisos.Finanza.VerCtasCtes);
            return fila != null && fila.DiasPermitidosVer >= 0 && fila.DiasPermitidosEditar >= 0;
        }

        // Cargar, modificar o eliminar un pago/cobro o un cheque de esa fecha. idCreador = quien lo cargo (en un alta, el
        // propio usuario): con "solo los suyos" no alcanza a lo de otros.
        public static bool PuedeModificar(Entidades.Usuario quien, DateTime fecha, int idCreador, DateTime ahora)
        {
            if (!PuedeModificar(quien)) return false;
            if (quien.Admin) return true;
            var fila = Fila(quien, Entidades.Permisos.Finanza.VerCtasCtes);
            return fecha.Date >= ahora.Date.AddDays(-fila.DiasPermitidosEditar)
                && (!fila.SoloRegistrosPropios || quien.Id == idCreador);
        }

        // Fecha mas vieja que puede ver desde el menu. null = sin limite (admin). Sin permiso: hoy (el acceso ya se nego antes).
        public static DateTime? FechaMinimaVer(Entidades.Usuario quien, DateTime ahora)
        {
            if (quien != null && quien.Admin) return null;
            int dias = Fila(quien, Entidades.Permisos.Finanza.VerCtasCtes)?.DiasPermitidosVer ?? 0;
            return ahora.Date.AddDays(-Math.Max(0, dias));
        }

        // Motivo para mostrar cuando el menu no lo deja modificar.
        public static string MotivoNoPuede(Entidades.Usuario quien, DateTime ahora)
        {
            if (!PuedeModificar(quien)) return MensajeSinPermiso;
            var fila = Fila(quien, Entidades.Permisos.Finanza.VerCtasCtes);
            if (fila == null) return MensajeSinPermiso;
            return "Tu permiso Cuentas corrientes te deja cargar y modificar "
                + (fila.SoloRegistrosPropios ? "solo lo que cargaste vos, " : "")
                + "con fecha desde el " + ahora.Date.AddDays(-fila.DiasPermitidosEditar).ToString("dd/MM/yyyy") + ".";
        }

        // ===== POS: "POS - Ctas.Ctes Persona" =====

        public static bool PosPuedeModificar(Entidades.Usuario quien) =>
            quien != null && (quien.Admin || (Fila(quien, Entidades.Permisos.Finanza.VerCtaCtePersona)?.DiasPermitidosEditar ?? -1) >= 0);

        // Limite por dias para modificar desde el POS (ademas rige la apertura de la caja). null = sin limite por dias.
        public static DateTime? PosFechaMinimaModificar(Entidades.Usuario quien, DateTime ahora)
        {
            if (quien == null || quien.Admin) return null;
            int dias = Fila(quien, Entidades.Permisos.Finanza.VerCtaCtePersona)?.DiasPermitidosEditar ?? -1;
            return dias < 0 ? (DateTime?)null : ahora.Date.AddDays(-dias);
        }

        private static Entidades.PermisosUsuarios Fila(Entidades.Usuario quien, string formConsulta)
        {
            return quien?.Permisos?.FirstOrDefault(p => p != null && p.Formulario != null
                && string.Equals(p.Formulario.FormConsulta ?? "", formConsulta, StringComparison.OrdinalIgnoreCase));
        }
    }
}
