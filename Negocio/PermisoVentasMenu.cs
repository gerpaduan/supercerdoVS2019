// Permiso "Ventas" del menu (fila formVentas, 2026-12-22, ver docs/DECISIONS.md "Permisos: Cuentas corrientes, Ventas y
// puntos de expendio"). Logica pura, sin base ni sesion. "Ver" = historial; "Ver y modificar" = ademas modificar cualquier
// venta entrando desde el menu Ventas. No habilita nada dentro del POS: ahi siguen mandando los permisos "POS - ...".
// Solo rige con Postgres (lo decide el llamador).
using System;
using System.Linq;

namespace Negocio
{
    public static class PermisoVentasMenu
    {
        // Exige las dos partes: hay filas con "editar" suelto (sin "ver") que alcanzan para registrar puntos de expendio
        // (tienePermiso con NuevaVenta) y que nunca dejaron modificar ventas.
        public static bool PuedeModificar(Entidades.Usuario quien)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            var fila = quien.Permisos?.FirstOrDefault(p => p != null && p.Formulario != null
                && string.Equals(p.Formulario.FormConsulta ?? "", Entidades.Permisos.Venta.VerVentas, StringComparison.OrdinalIgnoreCase));
            return fila != null && fila.DiasPermitidosVer >= 0 && fila.DiasPermitidosEditar >= 0;
        }
    }
}
