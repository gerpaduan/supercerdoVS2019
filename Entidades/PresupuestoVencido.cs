using System;

namespace Entidades
{
    // Presupuesto cuya validez termino (o termina en los proximos dias) y tiene un aviso pendiente en la campana. Solo lectura, para el
    // detalle donde se decide si se extiende. Ver Contratos.IPresupuestoVencidoRepository.
    public class PresupuestoVencido
    {
        public int IdNotificacion { get; set; }
        public int IdExpendio { get; set; }
        public string Cliente { get; set; }
        public DateTime Vigencia { get; set; }
        // Ultimo dia (inclusive) en que sus precios valen.
        public DateTime CaducaEl { get; set; }
        public double Importe { get; set; }
        public int CantidadProductos { get; set; }
        public string Sucursal { get; set; }
    }
}
