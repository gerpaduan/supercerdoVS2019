namespace WebCore.Models
{
    // Fila de "Por sucursal" de Productos/AddOrEdit.cshtml: lo que se guarda mas el nombre, que pone siempre el servidor.
    public class StockSucursalVm : Entidades.StockSucursal
    {
        public string SucursalNombre { get; set; } = "";
    }
}
