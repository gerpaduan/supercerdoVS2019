using System;
using System.Collections.Generic;

namespace Entidades
{
    // Edicion de productos en planilla (Productos > Mas > Edicion en planilla, solo Postgres): muchos productos en una sola hoja.
    // Reglas en Negocio/ProductosPlanilla.cs, guardado en Contratos.IProductosPlanillaRepository. Ver docs/DECISIONS.md (2026-12-24 (h)).
    public class ProductoPlanilla
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Nombre { get; set; }
        public decimal Precio { get; set; }
        public string Tipo { get; set; }
        // 0 = sin marca / sin alicuota.
        public int IdMarca { get; set; }
        public string Marca { get; set; }
        public int IdAlicuotaIva { get; set; }
        public decimal AlicuotaIva { get; set; }
        public bool Pesable { get; set; }
        public bool Habilitado { get; set; }
        public decimal Promedio { get; set; }
        public int PuntoStock { get; set; }
        public bool EnCierreStock { get; set; }
        public bool Independiente { get; set; }
        public bool IngresoRapido { get; set; }

        // Despiece y presentaciones: la planilla solo los muestra.
        public int IdCorteMaestro { get; set; } // 0 = no sale de otro producto
        public string Maestro { get; set; }
        public decimal Porcentaje { get; set; }
        public decimal PorcentajeHueso { get; set; }
        // Mismo criterio que Corte.EsPresentacion.
        public bool EsPresentacion => IdCorteMaestro > 0 && PorcentajeHueso >= 100m;

        // Control de edicion simultanea (ver VersionEdicion) y a quien nombrar si cambio.
        public DateTime? Actualizado { get; set; }
        public string ActualizadoPor { get; set; }
    }

    // Lo que el usuario cambio de un producto. Null = ese dato no se toco y no se escribe: asi un precio guardado con mas decimales
    // de los que se muestran no se redondea por editar otra columna.
    public class CambioProductoPlanilla
    {
        public int IdCorte { get; set; }
        public VersionEdicion Version { get; set; }
        public long? Codigo { get; set; }
        public string Nombre { get; set; }
        public decimal? Precio { get; set; }
        public string Tipo { get; set; }
        // 0 = dejarlo sin marca.
        public int? IdMarca { get; set; }
        public int? IdAlicuotaIva { get; set; }
        // Porcentaje de IdAlicuotaIva: lo completa Negocio.ProductosPlanilla.Validar, no la pantalla.
        public decimal? AlicuotaIva { get; set; }
        public bool? Pesable { get; set; }
        public bool? Habilitado { get; set; }
        public decimal? Promedio { get; set; }
        public int? PuntoStock { get; set; }
        public bool? EnCierreStock { get; set; }
        public bool? Independiente { get; set; }
        public bool? IngresoRapido { get; set; }
    }

    // Un motivo por el que no se guardo. Campo = columna de la planilla a marcar.
    public class ErrorPlanilla
    {
        public int IdCorte { get; set; }
        public string Campo { get; set; }
        public string Mensaje { get; set; }
        // true = otra persona modifico el producto mientras la planilla estaba abierta.
        public bool Conflicto { get; set; }
    }

    // Valores que se pueden elegir en los combos.
    public class OpcionesPlanilla
    {
        public List<string> Tipos { get; set; } = new List<string>();
        public HashSet<int> Marcas { get; set; } = new HashSet<int>();
        // idiva -> porcentaje.
        public Dictionary<int, decimal> Alicuotas { get; set; } = new Dictionary<int, decimal>();
    }
}
