// Datos del control de stock provisorio: lo pesado en un registro «Control Stock» contra el stock teórico desde el último
// cierre, y el ajuste que sale de esas diferencias. Los arma Negocio.ControlStock y los muestra ControlStockController.
// Ver docs/DECISIONS.md (2026-12-24 (c)).
using System;
using System.Collections.Generic;

namespace Entidades
{
    // Un producto pesado (los repetidos se suman).
    public class ControlStockLineaVm
    {
        public int IdCorte { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public decimal Cantidad { get; set; }
    }

    // En qué producto se lleva el stock de un corte y con qué factor (jerarquía madre/hija de la sucursal).
    public class MapaCorteStockVm
    {
        public int IdCorteOrigen { get; set; }
        public int IdCorteStock { get; set; }
        public decimal Factor { get; set; }
    }

    // Stock teórico de un producto en el período (una fila de CierreStockWeb).
    public class StockTeoricoVm
    {
        public int IdCorte { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public decimal Teorico { get; set; }
    }

    // Comparación de un producto que lleva stock.
    public class ControlStockFilaVm
    {
        public int IdCorte { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public decimal Teorico { get; set; }
        public decimal Pesado { get; set; }
        // Pesado menos teórico: negativo = faltó mercadería, positivo = sobró. Es el ajuste que deja el stock en lo pesado.
        public decimal Diferencia { get; set; }
        // Productos pesados que forman esta fila (más de uno, u otro distinto, cuando un corte se convierte a su madre).
        public List<int> Origenes { get; set; } = new List<int>();
    }

    public class ControlStockResultadoVm
    {
        // null = la sucursal no tiene un cierre de stock anterior a la fecha: no hay contra qué comparar.
        public DateTime? FechaCierre { get; set; }
        public DateTime Hasta { get; set; }
        public List<ControlStockFilaVm> Filas { get; set; } = new List<ControlStockFilaVm>();
        // Productos pesados que no llevan stock en esta sucursal.
        public List<int> SinComparar { get; set; } = new List<int>();
    }

    // Un producto que el administrador decidió ajustar.
    public class ControlStockAjusteItemVm
    {
        public int IdCorte { get; set; }
        // La cantidad calculada que vio en pantalla: si ya no es la misma, el ajuste se rechaza y se vuelve a mostrar.
        public decimal Calculado { get; set; }
        public decimal Cantidad { get; set; }
    }

    // Resultado guardado de un control, para el listado.
    public class ControlStockResumenVm
    {
        public int IdControl { get; set; }
        public DateTime? Cierre { get; set; }
        public decimal? Falta { get; set; }
        public decimal? Sobra { get; set; }
        public int? IdAjuste { get; set; }
    }
}
