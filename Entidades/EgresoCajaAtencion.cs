using System;

namespace Entidades
{
    // Atencion de un egreso de caja: si lo requiere (segun su tipo y cuando se cargo) y quien lo atendio. Tablas
    // egresoscajaatencion / tiposegresocajaatencion. Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
    public class AtencionEgresoCaja
    {
        public int IdEgresoCaja { get; set; }
        // El tipo del egreso pide atencion y el egreso se cargo despues de marcar el tipo.
        public bool Requiere { get; set; }
        // null = todavia no se atendio.
        public DateTime? FechaAtencion { get; set; }
        public int IdUsuario { get; set; }
        public string Usuario { get; set; }
        // Momento real en que se anoto (FechaAtencion se puede cambiar).
        public DateTime? Marcado { get; set; }
        public double MontoAtendido { get; set; }
        // Monto que tiene hoy el egreso (para avisar si cambio despues de atendido).
        public double MontoActual { get; set; }

        public bool Atendido { get { return FechaAtencion.HasValue; } }
    }

    // Una linea del historial de un egreso de caja (append-only, sobrevive a la eliminacion del egreso).
    public class HistorialEgresoCaja
    {
        public const string AccionModificacion = "MODIFICACION";
        // Cambio que hizo el sistema al corregir una compra o un pago.
        public const string AccionAutomatica = "AUTOMATICA";
        public const string AccionAtendido = "ATENDIDO";
        public const string AccionFechaAtencion = "FECHA_ATENCION";
        public const string AccionQuitaAtendido = "QUITA_ATENDIDO";
        public const string AccionEliminacion = "ELIMINACION";

        public int Id { get; set; }
        public int IdEgresoCaja { get; set; }
        public string Accion { get; set; }
        public int IdUsuario { get; set; }
        public string Usuario { get; set; }
        public DateTime Fecha { get; set; }
        // Foto del tipo y el monto en ese momento: la linea se entiende aunque el egreso cambie o se elimine.
        public string TipoEgreso { get; set; }
        public double? Monto { get; set; }
        public string Detalle { get; set; }
    }

    // Cuantos egresos esperan atencion y entre que fechas (para el aviso "Sin atender: N en total").
    public class ResumenEgresosSinAtender
    {
        public int Cantidad { get; set; }
        public DateTime? FechaMinima { get; set; }
        public DateTime? FechaMaxima { get; set; }
    }
}
