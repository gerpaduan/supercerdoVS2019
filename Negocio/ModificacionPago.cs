// Quien puede modificar o eliminar un pago/cobro ya guardado (2026-12-12, ver docs/DECISIONS.md "Modificar y
// eliminar pagos y cobros: el cajero, solo los del dia"). Logica pura (sin base ni sesion) para poder testearla.
using System;
using System.Linq;

namespace Negocio
{
    public static class ModificacionPago
    {
        public const string MotivoNoPuede = "Solo podés modificar o eliminar los pagos y cobros que cargaste vos, con fecha de hoy y posterior a la apertura de tu caja actual.";

        // true si puede modificar/eliminar. Tres caminos:
        //  1. Administrador: cualquiera.
        //  2. Permiso "Pagos" del menu con 1 o mas "dias editar" (encargado): cualquiera dentro de esos dias
        //     (respeta "solo registros propios"). Con 0 dias NO alcanza: es como quedan los cajeros por defecto.
        //  3. El resto (cajero): solo lo suyo de la caja abierta (ver PagoEnCajaAbierta) y con fecha de hoy
        //     posterior a la apertura.
        // fechaNueva: la que quedaria al guardar (al eliminar se pasa la misma que la actual).
        // permisoCuentasCorrientes (2026-12-22, solo Postgres): el camino 2 pasa a ser "Cuentas corrientes: Ver y modificar"
        // con sus dias (0 = solo hoy) en vez de la fila "Pagos". Ver PermisoCuentasCorrientes.
        public static bool Puede(
            Entidades.Usuario quien, int idCreadorPago, bool esDeSuCajaAbierta, DateTime? inicioCaja,
            DateTime fechaActual, DateTime fechaNueva, DateTime ahora, bool permisoCuentasCorrientes = false)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            bool gestiona = permisoCuentasCorrientes
                ? PermisoCuentasCorrientes.PuedeModificar(quien, fechaActual, idCreadorPago, ahora)
                    && PermisoCuentasCorrientes.PuedeModificar(quien, fechaNueva, idCreadorPago, ahora)
                : GestionaPagos(quien, idCreadorPago, fechaActual, fechaNueva, ahora);
            if (gestiona) return true;

            return esDeSuCajaAbierta
                && EsDeHoyEnCaja(fechaActual, inicioCaja, ahora)
                && EsDeHoyEnCaja(fechaNueva, inicioCaja, ahora);
        }

        // Fecha de hoy y no anterior a la apertura de la caja (sin caja abierta, nada).
        private static bool EsDeHoyEnCaja(DateTime fecha, DateTime? inicioCaja, DateTime ahora)
        {
            return inicioCaja.HasValue && fecha.Date == ahora.Date && fecha >= inicioCaja.Value;
        }

        // Permiso del menu Pagos (formPagos) con dias editar >= 1. No usa tienePermiso: "Pagos" y "POS - Ctas.Ctes
        // Persona" comparten la clave de edicion, y el permiso del POS no debe habilitar modificar lo ajeno.
        private static bool GestionaPagos(Entidades.Usuario quien, int idCreadorPago, DateTime fechaActual, DateTime fechaNueva, DateTime ahora)
        {
            if (quien.Permisos == null) return false;

            return quien.Permisos.Any(p => p != null && p.Formulario != null
                && string.Equals(p.Formulario.FormConsulta, Entidades.Permisos.Finanza.VerPagos, StringComparison.OrdinalIgnoreCase)
                && p.DiasPermitidosEditar >= 1
                && (!p.SoloRegistrosPropios || quien.Id == idCreadorPago)
                && fechaActual.Date >= ahora.Date.AddDays(-p.DiasPermitidosEditar)
                && fechaNueva.Date >= ahora.Date.AddDays(-p.DiasPermitidosEditar));
        }
    }
}
