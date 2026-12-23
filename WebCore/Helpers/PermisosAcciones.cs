// Reglas de permiso de acciones que hasta el 2026-12-21 no controlaban nada (docs/DECISIONS.md, "Acciones sin control de
// permiso"): facturar y emitir notas de credito, cheques, cuenta corriente de una persona, empleados, formulas y ajuste
// de un pesaje. Solo deciden si ESE usuario puede; quien esta operando (cuenta compartida de produccion, autorizacion
// provisoria del POS) lo resuelve cada controller. Usa el mismo Negocio.Usuario.tienePermiso que el resto del sistema.
using System;

namespace WebCore.Helpers
{
    public static class PermisosAcciones
    {
        public const string MensajeFacturar = "No tenés permiso para emitir facturas ni notas de crédito. Lo puede hacer cualquier usuario que pueda vender.";
        public const string MensajeCheques = "No tenés permiso para ver los cheques.";
        public const string MensajeCtaCte = "No tenés permiso para ver la cuenta corriente.";
        public const string MensajeEliminarFormula = "No tenés permiso para eliminar fórmulas.";
        public const string MensajeDetalleVenta = "No tenés permiso para ver esta venta. Podés ver las tuyas; para ver las de otros hace falta el permiso Ventas.";
        public const string MensajeAjustePesaje = "No tenés permiso para generar el ajuste de stock.";

        // Con Postgres (2026-12-22) cuentas corrientes, pagos y cheques dependen de Negocio.PermisoCuentasCorrientes: el permiso
        // del menu vale fuera del POS y el del POS solo adentro. "reglaNueva" existe para poder probar las dos reglas; sin
        // indicarla decide el motor.
        private static bool ReglaNueva(bool? reglaNueva) => reglaNueva ?? WebCore.Infrastructure.NegocioFactory.UsarPostgres;

        // Entrar al POS: tener activo al menos un permiso "POS - ..." (docs/DECISIONS.md, 2026-11-02). Admin siempre.
        public static bool TieneAlgunPermisoPos(Negocio.Usuario usuarioN, Entidades.Usuario usuario, bool? reglaNueva = null)
        {
            if (usuario == null) return false;
            if (usuario.Admin) return true;

            return Consulta(usuarioN, usuario, Entidades.Permisos.Finanza.VerCtaCtePersona)
                || PuedeCargarPagosPos(usuarioN, usuario, reglaNueva)
                || Consulta(usuarioN, usuario, Entidades.Permisos.Venta.Bonificar)
                || Consulta(usuarioN, usuario, Entidades.Permisos.Venta.VerVentasVendedor)
                || Edicion(usuarioN, usuario, Entidades.Permisos.Venta.UltimaVenta)
                || Consulta(usuarioN, usuario, Entidades.Permisos.Venta.VerGetAllLineaVenta);
        }

        // Cargar y modificar pagos/cobros desde el POS: la parte "modificar" de "POS - Ctas.Ctes Persona". Antes tambien
        // contaba la fila "Pagos" del menu, que comparte la clave de edicion.
        public static bool PuedeCargarPagosPos(Negocio.Usuario usuarioN, Entidades.Usuario usuario, bool? reglaNueva = null) =>
            ReglaNueva(reglaNueva)
                ? Negocio.PermisoCuentasCorrientes.PosPuedeModificar(usuario)
                : Edicion(usuarioN, usuario, Entidades.Permisos.Finanza.AddOrEditPago);

        // Facturar y emitir notas de credito: quien puede vender. Vender no exige el permiso "Ventas" (ese es el historial):
        // un cajero vende con cualquiera de los "POS - ...", por eso alcanza con uno de los dos.
        public static bool PuedeFacturar(Negocio.Usuario usuarioN, Entidades.Usuario usuario) =>
            TieneAlgunPermisoPos(usuarioN, usuario) || Edicion(usuarioN, usuario, Entidades.Permisos.Venta.NuevaVenta);

        // Datos de cheques: permiso de Cheques (ver o editar) o el de cargar pagos, que necesita elegirlos. Con Postgres, el
        // de Cuentas corrientes o el de cargar pagos desde el POS.
        public static bool PuedeVerCheques(Negocio.Usuario usuarioN, Entidades.Usuario usuario, bool? reglaNueva = null) =>
            ReglaNueva(reglaNueva)
            ? Negocio.PermisoCuentasCorrientes.PuedeVer(usuario) || Negocio.PermisoCuentasCorrientes.PosPuedeModificar(usuario)
            : Consulta(usuarioN, usuario, Entidades.Permisos.Finanza.VerCheques)
            || Edicion(usuarioN, usuario, Entidades.Permisos.Finanza.VerCheques)
            || Edicion(usuarioN, usuario, Entidades.Permisos.Finanza.AddOrEditPago);

        // Cuenta corriente de una persona fuera del POS: la misma regla que la pantalla CtaCtePersona. Con Postgres solo
        // cuenta "Cuentas corrientes": el permiso del POS no abre la cuenta desde el menu ni desde Personas.
        public static bool PuedeVerCtaCtePersona(Negocio.Usuario usuarioN, Entidades.Usuario usuario, bool? reglaNueva = null) =>
            ReglaNueva(reglaNueva)
            ? Negocio.PermisoCuentasCorrientes.PuedeVer(usuario)
            : Consulta(usuarioN, usuario, Entidades.Permisos.Finanza.VerCtaCtePersona)
            || Consulta(usuarioN, usuario, Entidades.Permisos.Finanza.VerCtasCtes);

        // Detalle de UNA venta por su numero (2026-12-23, solo Postgres; con SQL Server sigue sin control). Alcanza con uno de
        // los permisos de las pantallas que muestran esa venta, para no cortar ninguna:
        //   - la hizo el (Mis ventas, Mis actividades);
        //   - "Ventas" del menu: todas;
        //   - permisos de caja (cerrar caja / cierres): Cajas abiertas muestra las ventas de cada cajero;
        //   - venta en cuenta corriente: quien ve cuentas corrientes, en el menu o en el POS, dentro de sus dias.
        // fechaEnCtaCte: fecha del movimiento de cuenta corriente de esa venta, o null si no tiene. Se consulta solo si hace
        // falta. No sirve la forma de pago: hay miles de ventas "Efectivo" que figuran en una cuenta corriente.
        public static bool PuedeVerVenta(Negocio.Usuario usuarioN, Entidades.Usuario usuario, Entidades.Venta venta,
            Func<DateTime?> fechaEnCtaCte, bool? reglaNueva = null)
        {
            if (!ReglaNueva(reglaNueva)) return true;
            if (usuario == null || venta == null) return false;
            if (usuario.Admin || (venta.Vendedor != null && venta.Vendedor.Id > 0 && venta.Vendedor.Id == usuario.Id)) return true;

            if (Consulta(usuarioN, usuario, Entidades.Permisos.Venta.VerVentas)
                || Consulta(usuarioN, usuario, Entidades.Permisos.Caja.CerrarCaja)
                || Consulta(usuarioN, usuario, Entidades.Permisos.Caja.CierresDeCaja))
                return true;

            bool ctaCteMenu = Negocio.PermisoCuentasCorrientes.PuedeVer(usuario);
            bool ctaCtePos = Consulta(usuarioN, usuario, Entidades.Permisos.Finanza.VerCtaCtePersona);
            DateTime? fecha = ctaCteMenu || ctaCtePos ? fechaEnCtaCte?.Invoke() : null;
            if (!fecha.HasValue) return false;

            return (ctaCteMenu && fecha.Value >= Negocio.PermisoCuentasCorrientes.FechaMinimaVer(usuario, DateTime.Now))
                || (ctaCtePos && fecha.Value >= (PermisosHelper.ObtenerFechaMinimaPermitida(usuario, Entidades.Permisos.Finanza.VerCtaCtePersona) ?? DateTime.MinValue));
        }

        // Empleados: ver, o editar (quien los carga tambien tiene que verlos).
        public static bool PuedeVerEmpleados(Negocio.Usuario usuarioN, Entidades.Usuario usuario) =>
            Consulta(usuarioN, usuario, Entidades.Permisos.Empleado.VerEmpleados)
            || Edicion(usuarioN, usuario, Entidades.Permisos.Empleado.NuevoEmpleado);

        // Liquidaciones de sueldos: ver, o editar (quien las genera tambien tiene que verlas).
        public static bool PuedeVerLiquidaciones(Negocio.Usuario usuarioN, Entidades.Usuario usuario) =>
            Consulta(usuarioN, usuario, Entidades.Permisos.Empleado.VerLiquidaciones)
            || Edicion(usuarioN, usuario, Entidades.Permisos.Empleado.NuevaLiquidacion);

        // Eliminar una formula: el mismo permiso con el que se cargan.
        public static bool PuedeEliminarFormula(Negocio.Usuario usuarioN, Entidades.Usuario usuario) =>
            Edicion(usuarioN, usuario, Entidades.Permisos.Elaborado.IngresoFormula);

        // Ajuste de stock que nace de un pesaje: quien puede cargar stock.
        public static bool PuedeGenerarAjustePesaje(Negocio.Usuario usuarioN, Entidades.Usuario usuario) =>
            Edicion(usuarioN, usuario, Entidades.Permisos.Stock.AddOrEditStock);

        // -1 = parte "Puede ver" del permiso.
        private static bool Consulta(Negocio.Usuario usuarioN, Entidades.Usuario usuario, string permiso) =>
            usuarioN.tienePermiso(usuario, permiso, DateTime.Today, -1);

        // Fecha de hoy y creador = el propio usuario: parte "Puede editar", como en un alta.
        private static bool Edicion(Negocio.Usuario usuarioN, Entidades.Usuario usuario, string permiso) =>
            usuario != null && usuarioN.tienePermiso(usuario, permiso, DateTime.Now, usuario.Id);
    }
}
