namespace Entidades
{
    // Lo que la ficha de un producto pide para una sucursal: donde se lleva el stock ahi, si aparece en su cierre y su punto de stock.
    // Lo guarda Negocio.StockPorSucursal.
    public class StockSucursal
    {
        public int IdSucursal { get; set; }
        public bool Independiente { get; set; }
        public bool EnCierreStock { get; set; }
        public int PuntoStock { get; set; }

        // El punto que tenia al abrir la ficha: si no cambio no se escribe, asi no pisa uno cargado mientras tanto desde otra pantalla.
        public int? PuntoStockAlAbrir { get; set; }
    }
}
