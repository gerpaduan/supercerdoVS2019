using System.Collections.Generic;
using System.Data;

namespace Contratos
{
    // Lectura por lotes para los listados (Lineas de Compras, Stock y Movimientos; marcas de balanza de Ventas): trae en una consulta lo que antes se pedia
    // registro por registro (2026-12-21, ver docs/DECISIONS.md). Interfaces propias, no parte de ICompraRepository /
    // ICorteRepository, a proposito: esas las comparte SQL Server, que lee con SP por registro. Solo las implementa Postgres;
    // Negocio pregunta si el repositorio las tiene y, si no, lee por registro.
    public interface ICompraLotesRepository
    {
        // Mismas columnas que ICompraRepository.findById, una fila por compra encontrada.
        DataTable findByIds(int[] idsCompra);

        // Mismas columnas y orden (por codigo) que obtenerCortesPorCompra, mas idcompra.
        DataTable obtenerCortesPorCompras(int[] idsCompra);

        // Mismas columnas que obtenerMediasPorCompra, mas idcompra.
        DataTable obtenerMediasPorCompras(int[] idsCompra);
    }

    public interface IVentaLotesRepository
    {
        // Completa LineasVenta y CantItems de ventas ya leidas sin lineas, igual que getAllVentas(cargarLineas: true).
        void cargarLineas(List<Entidades.Venta> ventas);
    }

    public interface IMovimientoLotesRepository
    {
        // Movimientos con sus lineas SIN acumular (igual que cargarMovimiento(id, false)). Los ids que no existen no vuelven.
        List<Entidades.Movimiento> cargarMovimientos(int[] idsMovimiento);
    }
}
