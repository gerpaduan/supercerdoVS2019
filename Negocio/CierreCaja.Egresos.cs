using System;
using System.Collections.Generic;
using System.Linq;
using System.Data;
using System.Transactions;

namespace Negocio
{
    // Resultado de marcar / desmarcar la atencion o eliminar un egreso: si no salio, Mensaje explica por que.
    public class ResultadoEgreso
    {
        public bool Ok { get; set; }
        public string Mensaje { get; set; }

        internal static ResultadoEgreso Bien(string mensaje) { return new ResultadoEgreso { Ok = true, Mensaje = mensaje }; }
        internal static ResultadoEgreso Mal(string mensaje) { return new ResultadoEgreso { Ok = false, Mensaje = mensaje }; }
    }

    // Atencion, historial y eliminacion de egresos de caja (2026-12-08). Las reglas puras estan en EgresoCajaReglas.
    // Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
    public partial class CierreCaja
    {
        // ===== Lecturas =====
        public List<int> obtenerTiposEgresoConAtencion()
        {
            return oCierreD.obtenerTiposEgresoConAtencion();
        }

        // Por id de egreso. Los egresos que no requieren atencion ni fueron atendidos no estan.
        public Dictionary<int, Entidades.AtencionEgresoCaja> obtenerAtencionEgresos(IEnumerable<int> idsEgreso)
        {
            var ids = (idsEgreso ?? Enumerable.Empty<int>()).Where(x => x > 0).Distinct().ToList();
            if (ids.Count == 0) return new Dictionary<int, Entidades.AtencionEgresoCaja>();
            return oCierreD.obtenerAtencionEgresos(ids).ToDictionary(a => a.IdEgresoCaja);
        }

        public Entidades.ResumenEgresosSinAtender obtenerResumenSinAtender(int idSucursal, DateTime? desde)
        {
            return oCierreD.obtenerResumenSinAtender(idSucursal, desde);
        }

        public List<Entidades.HistorialEgresoCaja> obtenerHistorialEgreso(int idEgreso)
        {
            return oCierreD.obtenerHistorialEgreso(idEgreso);
        }

        public List<Entidades.HistorialEgresoCaja> obtenerHistorialEgresos(DateTime desde, DateTime hasta)
        {
            return oCierreD.obtenerHistorialEgresos(desde, hasta);
        }

        // ===== Tipos =====
        public void establecerAtencionTipoEgreso(int idTipo, bool requiere, int idUsuario)
        {
            if (EgresoCajaReglas.TipoReservado(idTipo))
            {
                if (requiere) throw new InvalidOperationException("Los tipos reservados del sistema no pueden requerir atención.");
                return;
            }
            oCierreD.guardarAtencionTipoEgreso(idTipo, requiere, idUsuario);
        }

        // ===== Atencion =====
        // fechaElegida null = "ahora" (el boton rapido). persona es quien marca (el operador, con la cuenta de produccion).
        // observacion es el Detalle del egreso como lo dejo la persona y observacionVista como lo tenia al abrir la ventana: si son
        // distintas se reemplaza y queda en el historial, en la misma transaccion que la marca. Lo mismo en quitarEgresoAtendido.
        public ResultadoEgreso marcarEgresoAtendido(int idEgreso, DateTime? fechaElegida, Entidades.Usuario persona, DateTime ahora,
            string observacion = null, string observacionVista = null)
        {
            if (persona == null || persona.Id <= 0) return ResultadoEgreso.Mal("Sesión inválida.");

            Entidades.EgresoCaja egreso = oCierreD.getEgresoCajaById(idEgreso);
            if (egreso == null || egreso.Id <= 0) return ResultadoEgreso.Mal("El egreso de caja no existe.");

            Entidades.AtencionEgresoCaja atencion = AtencionDe(idEgreso);
            if (atencion == null) return ResultadoEgreso.Mal("Este egreso no requiere atención.");
            if (atencion.Atendido) return ResultadoEgreso.Mal("Ya estaba marcado atendido por " + atencion.Usuario + ".");

            if (fechaElegida.HasValue)
            {
                string error = EgresoCajaReglas.ValidarFechaAtencion(egreso.Fecha, fechaElegida.Value, ahora);
                if (error != null) return ResultadoEgreso.Mal(error);
            }
            DateTime fecha = fechaElegida ?? ahora;

            string errorObservacion = EgresoCajaReglas.ValidarObservacion(egreso.Detalle, observacionVista, observacion, out bool cambiaObservacion);
            if (errorObservacion != null) return ResultadoEgreso.Mal(errorObservacion);

            var linea = LineaDeEgreso(egreso, persona.Id, Entidades.HistorialEgresoCaja.AccionAtendido,
                "atendido " + EgresoCajaReglas.Fecha(fecha)
                + (cambiaObservacion ? " · " + EgresoCajaReglas.DescribirObservacion(egreso.Detalle, observacion) : ""));

            bool marco = EnTransaccion(null, uow =>
            {
                if (!oCierreD.insertarAtencionEgreso(idEgreso, fecha, persona.Id, uow)) return false;
                if (cambiaObservacion) GuardarObservacion(egreso, observacion, uow);
                oCierreD.registrarHistorialEgreso(linea, uow);
                return true;
            });

            return marco ? ResultadoEgreso.Bien("Marcado como atendido.") : ResultadoEgreso.Mal("Otra persona ya lo marcó atendido.");
        }

        public ResultadoEgreso cambiarFechaAtencionEgreso(int idEgreso, DateTime fecha, Entidades.Usuario persona, DateTime ahora)
        {
            Entidades.EgresoCaja egreso = oCierreD.getEgresoCajaById(idEgreso);
            if (egreso == null || egreso.Id <= 0) return ResultadoEgreso.Mal("El egreso de caja no existe.");

            Entidades.AtencionEgresoCaja atencion = AtencionDe(idEgreso);
            if (atencion == null || !atencion.Atendido) return ResultadoEgreso.Mal("Este egreso no está marcado como atendido.");
            if (!EgresoCajaReglas.PuedeCambiarAtencion(persona, atencion))
                return ResultadoEgreso.Mal("Solo " + atencion.Usuario + " o un administrador pueden cambiarlo.");

            string error = EgresoCajaReglas.ValidarFechaAtencion(egreso.Fecha, fecha, ahora);
            if (error != null) return ResultadoEgreso.Mal(error);
            if (!CambioCajaCerrada.CambioFecha(atencion.FechaAtencion, fecha)) return ResultadoEgreso.Bien("La fecha no cambió.");

            var linea = LineaDeEgreso(egreso, persona.Id, Entidades.HistorialEgresoCaja.AccionFechaAtencion,
                "atendido " + EgresoCajaReglas.Fecha(atencion.FechaAtencion.Value) + " → " + EgresoCajaReglas.Fecha(fecha));

            bool cambio = EnTransaccion(null, uow =>
            {
                if (!oCierreD.cambiarFechaAtencionEgreso(idEgreso, fecha, uow)) return false;
                oCierreD.registrarHistorialEgreso(linea, uow);
                return true;
            });

            return cambio ? ResultadoEgreso.Bien("Fecha de atención cambiada.") : ResultadoEgreso.Mal("Ya no está marcado como atendido.");
        }

        public ResultadoEgreso quitarEgresoAtendido(int idEgreso, Entidades.Usuario persona, string observacion = null, string observacionVista = null)
        {
            Entidades.EgresoCaja egreso = oCierreD.getEgresoCajaById(idEgreso);
            if (egreso == null || egreso.Id <= 0) return ResultadoEgreso.Mal("El egreso de caja no existe.");

            Entidades.AtencionEgresoCaja atencion = AtencionDe(idEgreso);
            if (atencion == null || !atencion.Atendido) return ResultadoEgreso.Mal("Este egreso no está marcado como atendido.");
            if (!EgresoCajaReglas.PuedeCambiarAtencion(persona, atencion))
                return ResultadoEgreso.Mal("Solo " + atencion.Usuario + " o un administrador pueden quitarlo.");

            string errorObservacion = EgresoCajaReglas.ValidarObservacion(egreso.Detalle, observacionVista, observacion, out bool cambiaObservacion);
            if (errorObservacion != null) return ResultadoEgreso.Mal(errorObservacion);

            var linea = LineaDeEgreso(egreso, persona.Id, Entidades.HistorialEgresoCaja.AccionQuitaAtendido,
                "estaba atendido " + EgresoCajaReglas.Fecha(atencion.FechaAtencion.Value) + " por " + atencion.Usuario
                + (cambiaObservacion ? " · " + EgresoCajaReglas.DescribirObservacion(egreso.Detalle, observacion) : ""));

            bool quito = EnTransaccion(null, uow =>
            {
                if (!oCierreD.quitarAtencionEgreso(idEgreso, uow)) return false;
                if (cambiaObservacion) GuardarObservacion(egreso, observacion, uow);
                oCierreD.registrarHistorialEgreso(linea, uow);
                return true;
            });

            return quito ? ResultadoEgreso.Bien("Desmarcado como atendido.") : ResultadoEgreso.Mal("Ya no estaba marcado como atendido.");
        }

        // ===== Eliminacion (solo administradores, solo egresos puros) =====
        // persona puso la clave; sesion es la cuenta con la que esta abierta la pantalla.
        public ResultadoEgreso eliminarEgreso(int idEgreso, Entidades.Usuario persona, Entidades.Usuario sesion, string motivo, string ip)
        {
            if (persona == null || !persona.Admin) return ResultadoEgreso.Mal("Solo un administrador puede eliminar egresos de caja.");
            if (sesion == null) return ResultadoEgreso.Mal("Sesión inválida.");

            string motivoLimpio = (motivo ?? "").Trim();
            if (motivoLimpio.Length < Entidades.AuditoriaEliminacion.LargoMinimoMotivo
                || motivoLimpio.Length > Entidades.AuditoriaEliminacion.LargoMaximoMotivo)
                return ResultadoEgreso.Mal("El motivo debe tener entre " + Entidades.AuditoriaEliminacion.LargoMinimoMotivo
                    + " y " + Entidades.AuditoriaEliminacion.LargoMaximoMotivo + " caracteres.");

            Entidades.EgresoCaja egreso = obtenerEgresoConVinculo(idEgreso);
            if (egreso == null) return ResultadoEgreso.Mal("El egreso de caja no existe o ya fue eliminado.");

            string bloqueo = EgresoCajaReglas.MotivoNoEliminable(egreso);
            if (bloqueo != null) return ResultadoEgreso.Mal(bloqueo);

            Entidades.AtencionEgresoCaja atencion = AtencionDe(idEgreso);
            string efectos = atencion != null && atencion.Atendido
                ? "Estaba atendido por " + atencion.Usuario + " (" + EgresoCajaReglas.Fecha(atencion.FechaAtencion.Value) + ")."
                : null;

            string descripcion = (egreso.Descripcion ?? "").Trim();
            string detalle = (egreso.Detalle ?? "").Trim();
            var auditoria = new Entidades.AuditoriaEliminacion
            {
                Modulo = Entidades.AuditoriaEliminacion.ModuloEgreso,
                IdRegistro = egreso.Id,
                TipoRegistro = NombreTipoEgreso(egreso.IdTipoEgresoCaja),
                FechaRegistro = egreso.Fecha,
                IdSucursal = egreso.Sucursal != null ? egreso.Sucursal.idSucursal : (int?)null,
                Importe = Math.Round((double)egreso.Monto, 2),
                Observaciones = detalle.Length > 0 ? descripcion + " | " + detalle : descripcion,
                IdUsuarioCreador = egreso.CreadoPor,
                Creado = egreso.Creado,
                IdUsuarioElimino = persona.Id,
                IdUsuarioSesion = sesion.Id,
                Motivo = motivoLimpio,
                Ip = ip,
                Efectos = efectos
            };

            var linea = LineaDeEgreso(egreso, persona.Id, Entidades.HistorialEgresoCaja.AccionEliminacion,
                (descripcion.Length > 0 ? descripcion + " · " : "") + "motivo: " + motivoLimpio);

            bool elimino = EnTransaccion(null, uow =>
            {
                if (oCierreD.eliminarEgresoCaja(egreso.Id, auditoria, uow) <= 0) return false;
                oCierreD.registrarHistorialEgreso(linea, uow);
                return true;
            });

            return elimino ? ResultadoEgreso.Bien("El egreso de caja se eliminó.")
                : ResultadoEgreso.Mal("No se eliminó: el egreso cambió o ya había sido eliminado.");
        }

        // El egreso con Tabla / IdTabla (getEgresoCajaById no los trae), o null si no existe.
        public Entidades.EgresoCaja obtenerEgresoConVinculo(int idEgreso)
        {
            if (idEgreso <= 0) return null;
            return oCierreD.getEgresosCajaByIds(new List<int> { idEgreso }).FirstOrDefault();
        }

        // ===== Piezas internas =====
        // Si el detalle cambio (o el egreso se elimino) despues de leerlo, se corta y la transaccion no deja nada a medias.
        private void GuardarObservacion(Entidades.EgresoCaja egreso, string observacion, Contratos.IUnitOfWork uow)
        {
            if (!oCierreD.cambiarObservacionEgreso(egreso.Id, egreso.Detalle, EgresoCajaReglas.LimpiarObservacion(observacion), uow))
                throw new InvalidOperationException("No se pudo guardar la observación del egreso " + egreso.Id + ".");
        }

        private Entidades.AtencionEgresoCaja AtencionDe(int idEgreso)
        {
            return oCierreD.obtenerAtencionEgresos(new List<int> { idEgreso }).FirstOrDefault();
        }

        public string NombreTipoEgreso(int idTipo)
        {
            if (idTipo <= 0) return "";
            DataTable tipos = oCierreD.obtenerTiposEgresoCaja("", idTipo);
            return tipos != null && tipos.Rows.Count > 0 ? Convert.ToString(tipos.Rows[0]["tipoEgresoCaja"]) : "";
        }

        private Entidades.HistorialEgresoCaja LineaDeEgreso(Entidades.EgresoCaja egreso, int idUsuario, string accion, string detalle)
        {
            return new Entidades.HistorialEgresoCaja
            {
                IdEgresoCaja = egreso.Id,
                Accion = accion,
                IdUsuario = idUsuario,
                TipoEgreso = NombreTipoEgreso(egreso.IdTipoEgresoCaja),
                Monto = Math.Round((double)egreso.Monto, 2),
                Detalle = detalle
            };
        }

        // Linea de historial de una modificacion, o null si no cambio nada (o el egreso anterior no existe).
        private Entidades.HistorialEgresoCaja LineaDeCambio(Entidades.EgresoCaja anterior, Entidades.EgresoCaja nuevo, int idUsuario, string accion)
        {
            if (anterior == null || anterior.Id <= 0 || nuevo == null) return null;

            bool cambiaTipo = anterior.IdTipoEgresoCaja != nuevo.IdTipoEgresoCaja;
            string cambios = EgresoCajaReglas.DescribirCambios(anterior, nuevo,
                cambiaTipo ? NombreTipoEgreso(anterior.IdTipoEgresoCaja) : "",
                cambiaTipo ? NombreTipoEgreso(nuevo.IdTipoEgresoCaja) : "");

            return cambios == null ? null : LineaDeEgreso(nuevo, idUsuario, accion, cambios);
        }

        // Postgres: unidad de trabajo propia (o la de quien llama). SQL Server: IniciarUnitOfWork devuelve null y se usa una
        // transaccion ambiente; si quien llama ya abrio una (compras), se trabaja dentro de esa.
        private T EnTransaccion<T>(Contratos.IUnitOfWork externa, Func<Contratos.IUnitOfWork, T> accion)
        {
            if (externa != null) return accion(externa);

            Contratos.IUnitOfWork propia = oCierreD.IniciarUnitOfWork();
            if (propia != null)
            {
                using (propia)
                {
                    T resultado = accion(propia);
                    propia.Completar();
                    return resultado;
                }
            }

            if (Transaction.Current != null) return accion(null);

            var opciones = new TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.ReadCommitted };
            using (var scope = new TransactionScope(TransactionScopeOption.Required, opciones))
            {
                T resultado = accion(null);
                scope.Complete();
                return resultado;
            }
        }
    }
}
