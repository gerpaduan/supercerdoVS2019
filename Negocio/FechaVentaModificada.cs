using System;
using System.Globalization;

namespace Negocio
{
    // Cambio de fecha de una venta YA GUARDADA desde el POS (2026-12-03, ver docs/DECISIONS.md "Fecha al modificar una
    // venta"). Reglas puras, sin base: hasta que fecha hacia atras deja ir el permiso del usuario, y si el cambio saca o mete
    // la venta en la caja abierta de su vendedor (en ese caso se deja un aviso en esa caja). Las usa VentasController (POS en
    // modo edicion y ModificarVenta).
    public static class FechaVentaModificada
    {
        // Fecha minima (a las 00:00) a la que el permiso cuya clave de edicion es nombreFormEdicion deja llevar un registro del
        // creador idCreador: hoy menos los "dias editar" del permiso. Misma comparacion que Usuario.tienePermiso con
        // idCreador >= 0 (clave de edicion, extra 1 o extra 2, sin distinguir mayusculas; "solo propios" exige que el
        // registro sea del usuario), asi que el POS valida en el navegador lo mismo que despues valida el servidor.
        // Devuelve null si el permiso no alcanza: no lo tiene, sus dias editar son negativos (no puede editar) o es "solo
        // propios" y el registro es de otro. El administrador no pasa por aca: no tiene limite y lo resuelve el llamador.
        // Con varios permisos del mismo formulario gana el de mas dias.
        public static DateTime? FechaMinimaPorPermiso(Entidades.Usuario usuario, string nombreFormEdicion, int idCreador, DateTime hoy)
        {
            if (usuario?.Permisos == null || string.IsNullOrEmpty(nombreFormEdicion)) return null;

            int? maxDias = null;
            foreach (var permiso in usuario.Permisos)
            {
                var formulario = permiso?.Formulario;
                if (formulario == null) continue;

                bool esElFormulario = MismaClave(formulario.FormEdicion, nombreFormEdicion)
                    || MismaClave(formulario.FormEdicionExtra1, nombreFormEdicion)
                    || MismaClave(formulario.FormEdicionExtra2, nombreFormEdicion);
                if (!esElFormulario) continue;

                // "Solo propios": el permiso vale solo para registros que creo el mismo usuario.
                if (permiso.SoloRegistrosPropios && usuario.Id != idCreador) continue;

                // Dias negativos (-1 es el valor por defecto) = no puede editar hacia atras ni hoy.
                if (permiso.DiasPermitidosEditar < 0) continue;

                if (!maxDias.HasValue || permiso.DiasPermitidosEditar > maxDias.Value)
                    maxDias = permiso.DiasPermitidosEditar;
            }

            return maxDias.HasValue ? hoy.Date.AddDays(-maxDias.Value) : (DateTime?)null;
        }

        // true si el cambio de fecha deja la venta del otro lado de la apertura de la caja abierta de su vendedor: estaba en
        // la caja y sale (fecha nueva anterior a la apertura) o estaba antes y entra. Una venta pertenece a la caja cuyo rango
        // de fechas la contiene (no hay vinculo guardado venta -> caja), asi que en los dos casos cambia el total de ventas
        // de esa caja. Sin caja abierta (apertura null) no hay nada que avisar aca: las cajas cerradas tienen su propio aviso
        // (CajaCerradaServicio).
        public static bool CambiaDeCajaAbierta(DateTime? aperturaCajaAbierta, DateTime fechaOriginal, DateTime fechaNueva)
        {
            if (!aperturaCajaAbierta.HasValue) return false;
            return (fechaOriginal >= aperturaCajaAbierta.Value) != (fechaNueva >= aperturaCajaAbierta.Value);
        }

        // Texto del aviso que queda en la caja abierta (auditoriacierrecaja.detalle). Fechas con cultura invariante: el
        // separador "/" de ToString depende de la cultura del servidor.
        public static string DetalleCambioFecha(DateTime fechaOriginal, DateTime fechaNueva, DateTime aperturaCajaAbierta)
        {
            const string formato = "dd/MM/yyyy HH:mm";
            bool sale = fechaOriginal >= aperturaCajaAbierta;
            return "fecha " + fechaOriginal.ToString(formato, CultureInfo.InvariantCulture)
                + " → " + fechaNueva.ToString(formato, CultureInfo.InvariantCulture)
                + (sale ? ", sale de esta caja" : ", entra en esta caja")
                + " (abierta el " + aperturaCajaAbierta.ToString(formato, CultureInfo.InvariantCulture) + ")";
        }

        private static bool MismaClave(string clave, string buscada)
        {
            return clave != null && string.Equals(clave.Trim(), buscada.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
