// Contrato de lectura para el análisis "¿Con qué código se vendió el faltante?". Solo lo implementa DatosPostgres.CortePg
// (la funcionalidad es solo Postgres, igual que "Qué pedir"). Sin escritura: son consultas de solo lectura.
using System;
using System.Collections.Generic;

namespace Contratos
{
    public interface IAnalisisFaltanteRepository
    {
        // Todos los productos de la empresa (habilitados o no: un producto deshabilitado puede haberse vendido en el período)
        // con código, precio, promedio por pieza, unidad, tipo y madre.
        List<Entidades.ProductoAnalisisVm> ObtenerProductosAnalisis();

        // Líneas de venta de la sucursal entre desde y hasta (ambos inclusive), sin ventas anuladas ni líneas de anulación ni
        // líneas anuladas, con el vendedor y el producto que lleva el stock (mismo mapa madre/hija que el Cierre Stock).
        List<Entidades.LineaVentaAnalisisVm> ObtenerLineasVentaAnalisis(int idSucursal, DateTime desde, DateTime hasta);
    }
}
