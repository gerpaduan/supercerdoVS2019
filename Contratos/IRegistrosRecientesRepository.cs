using System.Collections.Generic;
using System.Data;

namespace Contratos
{
    // Listados que tienen "Últimos cargados" además de Compras (que usa ICompraRecientesRepository).
    public enum TipoRegistroReciente
    {
        Stock,
        Movimiento,
        Elaborado,
        Pago,
        Egreso,
        Venta
    }

    // Registros por orden de CARGA (2026-12-22, ver docs/DECISIONS.md). Va en dos pasos: elegir cuáles son los últimos cargados y
    // pedir esos números con las mismas columnas del listado de siempre. Solo la implementa Postgres (SQL Server queda obsoleto).
    public interface IRegistrosRecientesRepository
    {
        // Columnas: id, fecha (la del registro), creado (cuándo se cargó), idcreador, creador. De la carga más nueva a la más vieja.
        // idSucursal = 0: todas; en Movimientos no se usa (tiene dos). idCreador = 0: los de todos.
        // Stock no trae compras; Egresos no trae los que genera cada venta (Cta Cte y Pago Electronico).
        DataTable elegirUltimosCargados(TipoRegistroReciente tipo, int idSucursal, int idCreador, int cantidad);

        // Mismas columnas y mismos filtros que cada listado por fecha, pero de los registros pedidos.
        DataTable obtenerStock(int[] ids, string tipoCompra);
        DataTable obtenerMovimientos(int[] ids, string sucOrigen, string sucDestino);
        DataTable obtenerElaborados(int[] ids, string texto);
        DataTable obtenerPagos(int[] ids, string texto);
        DataTable obtenerEgresos(int[] ids, int idUsuario, int idTipoEgresoCaja, string texto);
        List<Entidades.Venta> obtenerVentas(int[] ids);
    }
}
