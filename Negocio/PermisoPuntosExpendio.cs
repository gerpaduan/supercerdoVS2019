// Permiso "Puntos de expendio" (fila formPuntosExpendio, 2026-12-22, ver docs/DECISIONS.md "Permisos: Cuentas corrientes,
// Ventas y puntos de expendio"). Logica pura, sin base ni sesion. Deja operar el punto de expendio y ver Expendios generados
// SOLO de los sectores elegidos; no da acceso al historial de ventas ni al POS. Quien ya podia por "Ventas" (clave
// formNuevaVenta) sigue con todos los sectores. Solo rige con Postgres (lo decide el llamador).
using System;
using System.Collections.Generic;
using System.Linq;

namespace Negocio
{
    public static class PermisoPuntosExpendio
    {
        public static bool Tiene(Entidades.Usuario quien)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            return quien.Permisos != null && quien.Permisos.Any(p => p != null && p.Formulario != null
                && string.Equals(p.Formulario.FormConsulta ?? "", Entidades.Permisos.Venta.PuntosExpendio, StringComparison.OrdinalIgnoreCase)
                && p.DiasPermitidosVer >= 0);
        }

        // Casilla "Puede cambiar precios" (2026-12-23): es la parte "editar" de la misma fila. Vale SOLO en el punto de
        // expendio; no da acceso al POS (ahi rige "POS - Bonificar precios").
        public static bool PuedeCambiarPrecios(Entidades.Usuario quien)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            return quien.Permisos != null && quien.Permisos.Any(p => p != null && p.Formulario != null
                && string.Equals(p.Formulario.FormConsulta ?? "", Entidades.Permisos.Venta.PuntosExpendio, StringComparison.OrdinalIgnoreCase)
                && p.DiasPermitidosVer >= 0 && p.DiasPermitidosEditar >= 0);
        }

        // Sectores que puede usar. null = todos; vacio = ninguno (no puede entrar). porVentas = lo habilita "Ventas"
        // (modificar); elegidos = lo guardado para el usuario (null = todos), solo cuenta si tiene el permiso.
        public static HashSet<string> Sectores(bool porVentas, bool tienePermiso, IEnumerable<string> elegidos)
        {
            if (porVentas) return null;
            if (!tienePermiso) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return elegidos == null
                ? null
                : new HashSet<string>(elegidos.Select(s => (s ?? "").Trim()).Where(s => s != ""), StringComparer.OrdinalIgnoreCase);
        }

        public static bool Incluye(HashSet<string> sectores, string sector) =>
            sectores == null || sectores.Contains((sector ?? "").Trim());
    }
}
