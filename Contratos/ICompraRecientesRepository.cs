using System.Data;

namespace Contratos
{
    // Compras por orden de CARGA ("Últimos cargados", 2026-12-21, ver docs/DECISIONS.md). Interfaz propia, no parte de
    // ICompraRepository, porque esa la comparte SQL Server (queda obsoleto). Solo la implementa Postgres; Negocio pregunta si está.
    public interface ICompraRecientesRepository
    {
        // Compras (Cortes y Media Res; no los registros de stock) de la más nueva a la más vieja según cuándo se cargaron.
        // Mismas columnas que ICompraRepository.obtenerCompras, más idcreador. idCreador = 0: las de todos. No filtra por fecha.
        DataTable obtenerUltimasCargadas(int idSucursal, string tipoCompra, string texto, int idCreador, int cantidad);
    }
}
