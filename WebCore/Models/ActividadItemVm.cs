using System;

namespace WebCore.Models
{
    // Un evento del modulo "Actividades" (solo admin, 2026-09-07, pedido explicito del usuario --
    // ver docs/DECISIONS.md). Representa cualquiera de las 6 fuentes heterogeneas (cambio de
    // precio, venta anulada, venta con bonificacion manual, egreso de caja, movimiento, compra,
    // formula) ya normalizadas a un formato comun para poder mezclarlas y ordenarlas por fecha.
    public class ActividadItemVm
    {
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; } = "";
        public string Descripcion { get; set; } = "";

        // Si el evento esta asociado a una venta puntual, permite el link "ver resumen" que abre
        // Ventas/DetalleVenta?id=X&modal=true dentro de un modal (2026-09-07, pedido explicito).
        public int? IdVenta { get; set; }

        // Batch 9 de la quinta ronda (2026-09-10, ver docs/DECISIONS.md): "creación" o
        // "modificación", segun cual de las 2 columnas gano el COALESCE que arma Fecha -- solo se
        // completa para las fuentes que tienen una fecha de negocio separada (ventas anuladas/
        // bonificadas, movimientos, compras). Vacio para Precio/Formula/Egreso de caja (sin ese
        // concepto separado, ver ActividadesFeedService.ResolverFechaMostrada).
        public string OrigenFecha { get; set; } = "";

        // true si Fecha (creacion/modificacion) difiere de la fecha de negocio real del registro
        // por mas de 1 dia -- señal de que el registro pudo haber sido cargado/editado fuera de
        // tiempo. Mismo alcance que OrigenFecha (solo las 4 fuentes con fecha de negocio propia).
        public bool EsAnomalia { get; set; }

        // Fecha de negocio real del registro (ej. fechaventa/fechamovimiento/fechacompra), la que
        // se compara contra Fecha para calcular EsAnomalia -- agregado 2026-09-16 (pedido explicito
        // del usuario) para poder MOSTRAR ambas fechas en el popover de advertencia y que quede
        // claro el caso concreto (ej. "esta venta es del 15/08 pero se cargo/edito el 16/09").
        // Mismo alcance que OrigenFecha/EsAnomalia (null para Precio/Formula/Egreso).
        public DateTime? FechaNegocio { get; set; }

        // Ventas en curso / advertencias del POS (ver docs/DECISIONS.md "Ventas en curso"): true para los items
        // que son una ADVERTENCIA (producto pesado sin agregar, venta interrumpida...). Se muestran con estilo
        // de advertencia y con la hora exacta con segundos.
        public bool EsAdvertencia { get; set; }

        // URL del detalle (modal) de la venta en curso o de las advertencias del cajero; vacio si no hay.
        public string DetalleUrl { get; set; } = "";

        // Estado de revision del admin ("Sin revisar" / "Justificada" / "Sospechosa"); vacio si no aplica.
        public string Revision { get; set; } = "";

        // Taras de balanza del POS (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"): para el filtro
        // "Solo taras de balanza" de Actividades.
        public bool EsTaraBalanza { get; set; }
    }

    public class ActividadesIndexVm
    {
        public string FechaDesde { get; set; } = "";
        public string FechaHasta { get; set; } = "";
        public int Pagina { get; set; } = 1;
        public int TotalPaginas { get; set; }
        public int TotalItems { get; set; }
        public bool SoloAnomalias { get; set; }
        public bool SoloTarasBalanza { get; set; }
        public System.Collections.Generic.List<ActividadItemVm> Items { get; set; } = new();
    }
}
