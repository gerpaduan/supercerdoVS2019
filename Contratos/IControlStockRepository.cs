// Contrato de datos del control de stock provisorio. Solo lo implementa DatosPostgres.ControlStockPg (solo Postgres).
using System;
using System.Collections.Generic;

namespace Contratos
{
    public interface IControlStockRepository
    {
        // Último Cierre Stock vigente (no anulado) de la sucursal, anterior al minuto de `hasta`. null = no hay.
        DateTime? ObtenerUltimoCierreAntesDe(int idSucursal, DateTime hasta);

        // Mapa corte pesado -> corte que lleva el stock, el mismo que usa el Cierre Stock, para los cortes pedidos.
        List<Entidades.MapaCorteStockVm> ObtenerMapaCorteStock(int idSucursal, ICollection<int> idsCorte);

        // Kilos por producto del ajuste ya generado por el control (vacío si no tiene).
        Dictionary<int, decimal> ObtenerKilosAjustados(int idControl);

        // Guarda en el control su resultado (kg que faltaron y sobraron, en positivo). null = sin cierre contra el que comparar.
        void GuardarResumen(int idControl, DateTime? cierre, decimal? falta, decimal? sobra);

        // De los ids pedidos, solo los que son un control, con su resultado y su ajuste.
        List<Entidades.ControlStockResumenVm> ObtenerResumenes(ICollection<int> ids);

        // Crea el ajuste y sus líneas en una transacción. Devuelve 0, sin escribir nada, si el control ya no existe o si otro
        // usuario ya le generó un ajuste.
        int CrearAjuste(int idControl, Entidades.Compra ajuste, List<Entidades.CortePorCompra> lineas);
    }
}
