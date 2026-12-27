using System;
using System.Collections.Generic;
using System.Globalization;

namespace Negocio
{
    // Reglas puras de egresos de caja (sin base de datos): que se puede eliminar, quien cambia una atencion, que fecha vale y
    // como se escribe el historial. Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
    public static class EgresoCajaReglas
    {
        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");
        private const int LargoMaximoDescripcion = 60;
        // Observacion (Detalle) que se edita al marcar o quitar el atendido. El modal usa el mismo tope.
        public const int LargoMaximoObservacion = 500;

        // Tipos que carga el propio sistema: no se editan en "Tipos Egresos", asi que tampoco pueden pedir atencion.
        public static bool TipoReservado(int idTipo)
        {
            return idTipo <= 0
                || idTipo == Entidades.EgresoCaja.idCompraEgresoCaja
                || idTipo == Entidades.EgresoCaja.idCtaCte
                || idTipo == Entidades.EgresoCaja.idPagoTarjeta
                || idTipo == Entidades.EgresoCaja.idPagoCobroEgresoCaja;
        }

        // null si es un egreso "puro" (se puede eliminar); si no, el motivo para mostrar. El tipo "Compra" cargado a mano, sin
        // compra vinculada, es puro: lo que manda es el vinculo, igual que para modificarlo. El egreso tiene que venir con
        // Tabla / IdTabla (getEgresosCajaByIds).
        public static string MotivoNoEliminable(Entidades.EgresoCaja egreso)
        {
            if (egreso == null || egreso.Id <= 0) return "El egreso de caja no existe.";

            string tabla = (egreso.Tabla ?? "").Trim();

            if ((egreso.IdCompra ?? 0) > 0 || Es(tabla, Entidades.EgresoCaja.tablas.Compras))
                return "Este egreso corresponde a una compra: se anula eliminando la compra.";

            if (egreso.esEgresoCtaCte(egreso.IdTipoEgresoCaja) || Es(tabla, Entidades.EgresoCaja.tablas.Pagos)
                || Es(tabla, Entidades.EgresoCaja.tablas.MovCtaCte))
                return "Este egreso es de cuenta corriente: se corrige desde su pago o movimiento.";

            if (egreso.IdTipoEgresoCaja == Entidades.EgresoCaja.idPagoTarjeta || Es(tabla, Entidades.EgresoCaja.tablas.Ventas))
                return "Este egreso es un pago electrónico de una venta: se corrige desde Ventas.";

            if (tabla.Length > 0 || (egreso.IdTabla ?? 0) > 0)
                return "Este egreso está vinculado a otro registro.";

            return null;
        }

        private static bool Es(string tabla, Entidades.EgresoCaja.tablas esperada)
        {
            return string.Equals(tabla, esperada.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        // Solo quien marco, o un administrador, cambia la fecha o quita el atendido.
        public static bool PuedeCambiarAtencion(Entidades.Usuario usuario, Entidades.AtencionEgresoCaja atencion)
        {
            if (usuario == null || atencion == null) return false;
            return usuario.Admin || atencion.IdUsuario == usuario.Id;
        }

        // Fecha de atencion elegida a mano: ni anterior al egreso ni futura. A nivel de minuto (el selector no manda segundos).
        public static string ValidarFechaAtencion(DateTime fechaEgreso, DateTime fechaAtencion, DateTime ahora)
        {
            if (AlMinuto(fechaAtencion) < AlMinuto(fechaEgreso))
                return "La fecha de atención no puede ser anterior al egreso (" + Fecha(fechaEgreso) + ").";
            if (AlMinuto(fechaAtencion) > AlMinuto(ahora))
                return "La fecha de atención no puede ser futura.";
            return null;
        }

        // Saltos de linea unificados y sin espacios alrededor; "" si no se escribio nada.
        public static string LimpiarObservacion(string observacion)
        {
            return Normalizar(observacion);
        }

        // Cambio de la observacion pedido desde la ventana de atencion. "vista" es la que la persona tenia cargada al abrirla y
        // "actual" la que hay ahora en la base. Devuelve el motivo si no se puede guardar, o null; cambia = false si no la toco.
        public static string ValidarObservacion(string actual, string vista, string nueva, out bool cambia)
        {
            cambia = !MismoTexto(vista, nueva);
            if (!cambia) return null;
            if (!MismoTexto(actual, vista))
                return "La observación de este egreso cambió mientras tenías la ventana abierta. Cerrala y volvé a abrirla.";

            // Un detalle que ya era mas largo se puede corregir, pero no alargar.
            int maximo = Math.Max(LargoMaximoObservacion, Normalizar(actual).Length);
            return Normalizar(nueva).Length > maximo
                ? "La observación no puede superar los " + maximo + " caracteres."
                : null;
        }

        // Para el historial: los textos van completos, porque al reemplazar la observacion el anterior no queda en otro lado.
        public static string DescribirObservacion(string anterior, string nueva)
        {
            string antes = Normalizar(anterior).Replace("\n", " ");
            string despues = Normalizar(nueva).Replace("\n", " ");
            if (antes.Length == 0) return "observación: «" + despues + "»";
            if (despues.Length == 0) return "observación borrada: «" + antes + "»";
            return "observación: «" + antes + "» → «" + despues + "»";
        }

        public static bool ModificadoDespuesDeAtendido(Entidades.AtencionEgresoCaja atencion)
        {
            return atencion != null && atencion.Atendido
                && Math.Abs(atencion.MontoActual - atencion.MontoAtendido) >= CambioCajaCerrada.ToleranciaImporte;
        }

        // Que cambio entre dos versiones de un egreso, o null si no cambio nada. El conteo de billetes solo se compara cuando
        // la version anterior lo trae (el procedimiento de lectura de SQL Server no lo devuelve).
        public static string DescribirCambios(Entidades.EgresoCaja anterior, Entidades.EgresoCaja nuevo, string tipoAnterior, string tipoNuevo)
        {
            if (anterior == null || nuevo == null) return null;
            var cambios = new List<string>();

            if (Math.Abs((double)anterior.Monto - nuevo.Monto) >= CambioCajaCerrada.ToleranciaImporte)
                cambios.Add(Dinero(anterior.Monto) + " → " + Dinero(nuevo.Monto));
            if (anterior.IdTipoEgresoCaja != nuevo.IdTipoEgresoCaja)
                cambios.Add("tipo: " + tipoAnterior + " → " + tipoNuevo);
            if (CambioCajaCerrada.CambioFecha(anterior.Fecha, nuevo.Fecha))
                cambios.Add("fecha: " + Fecha(anterior.Fecha) + " → " + Fecha(nuevo.Fecha));

            int sucursalAnterior = anterior.Sucursal != null ? anterior.Sucursal.idSucursal : 0;
            int sucursalNueva = nuevo.Sucursal != null ? nuevo.Sucursal.idSucursal : 0;
            if (sucursalAnterior != sucursalNueva)
                cambios.Add("sucursal modificada");

            if (!MismoTexto(anterior.Descripcion, nuevo.Descripcion))
                cambios.Add("descripción: «" + Corto(anterior.Descripcion) + "» → «" + Corto(nuevo.Descripcion) + "»");
            if (!MismoTexto(anterior.Detalle, nuevo.Detalle))
                cambios.Add("detalle modificado");
            if (!string.IsNullOrWhiteSpace(anterior.ConteoBilletes) && !MismoTexto(anterior.ConteoBilletes, nuevo.ConteoBilletes))
                cambios.Add("conteo de billetes modificado");

            return cambios.Count == 0 ? null : string.Join(" · ", cambios);
        }

        // Linea legible del historial, sin la fecha (cada pantalla la muestra a su manera).
        public static string Texto(Entidades.HistorialEgresoCaja linea)
        {
            if (linea == null) return "";
            string usuario = string.IsNullOrWhiteSpace(linea.Usuario) ? "Un usuario" : linea.Usuario;
            string tipo = linea.TipoEgreso ?? "";
            string detalle = linea.Detalle ?? "";

            if (linea.Accion == Entidades.HistorialEgresoCaja.AccionModificacion
                || linea.Accion == Entidades.HistorialEgresoCaja.AccionAutomatica)
            {
                string verbo = linea.Accion == Entidades.HistorialEgresoCaja.AccionAutomatica
                    ? "modificó un egreso (automático, al corregir una compra o un pago)"
                    : "modificó un egreso";
                return usuario + " " + verbo + " · " + tipo + ": " + detalle;
            }

            string accion = linea.Accion == Entidades.HistorialEgresoCaja.AccionAtendido ? "marcó atendido"
                : linea.Accion == Entidades.HistorialEgresoCaja.AccionFechaAtencion ? "cambió la fecha de atención"
                : linea.Accion == Entidades.HistorialEgresoCaja.AccionQuitaAtendido ? "quitó el atendido"
                : linea.Accion == Entidades.HistorialEgresoCaja.AccionEliminacion ? "eliminó un egreso"
                : "cambió un egreso";

            string texto = usuario + " " + accion + " · " + tipo;
            if (linea.Monto.HasValue) texto += " " + Dinero(linea.Monto.Value);
            if (detalle.Length > 0) texto += " (" + detalle + ")";
            return texto;
        }

        public static string Fecha(DateTime fecha)
        {
            return fecha.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
        }

        // "$ 8.500" o "$ 8.500,50": sin decimales cuando no los hay.
        public static string Dinero(double importe)
        {
            double redondeado = Math.Round(importe, 2);
            bool entero = Math.Abs(redondeado - Math.Truncate(redondeado)) < CambioCajaCerrada.ToleranciaImporte;
            return "$ " + redondeado.ToString(entero ? "N0" : "N2", CulturaAr);
        }

        private static DateTime AlMinuto(DateTime fecha)
        {
            return new DateTime(fecha.Year, fecha.Month, fecha.Day, fecha.Hour, fecha.Minute, 0);
        }

        private static bool MismoTexto(string a, string b)
        {
            return string.Equals(Normalizar(a), Normalizar(b), StringComparison.Ordinal);
        }

        // Un textarea manda \r\n aunque en la base haya \n: eso no es un cambio.
        private static string Normalizar(string texto)
        {
            return (texto ?? "").Replace("\r\n", "\n").Trim();
        }

        private static string Corto(string texto)
        {
            string limpio = Normalizar(texto).Replace("\n", " ");
            return limpio.Length <= LargoMaximoDescripcion ? limpio : limpio.Substring(0, LargoMaximoDescripcion) + "…";
        }
    }
}
