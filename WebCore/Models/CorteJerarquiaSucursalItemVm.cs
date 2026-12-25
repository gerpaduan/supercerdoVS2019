namespace WebCore.Models
{
    // Fila de "Por sucursal" de Productos/AddOrEdit.cshtml, una por cada sucursal de la empresa: donde se lleva el stock ahi
    // (IndependienteEfectivo = en este producto) y si aparece en su cierre. Sin excepcion son los valores del producto.
    public class CorteJerarquiaSucursalItemVm
    {
        public int IdSucursal { get; set; }
        public string SucursalNombre { get; set; } = "";

        public bool IndependienteEfectivo { get; set; }
        public bool EnCierreStockEfectivo { get; set; }
    }
}
