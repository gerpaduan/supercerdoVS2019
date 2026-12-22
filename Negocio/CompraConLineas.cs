using System.Collections.Generic;
using System.Data;

namespace Negocio
{
    // Una compra (u operacion de stock) con todas sus lineas, tal como la devuelve Compra.cargarComprasConLineas para los
    // listados "Lineas". Las medias quedan como filas: cada pantalla lee solo las columnas que muestra.
    public sealed class CompraConLineas
    {
        public Entidades.Compra Compra { get; set; }
        public List<Entidades.CortePorCompra> Cortes { get; } = new List<Entidades.CortePorCompra>();
        public List<DataRow> Medias { get; } = new List<DataRow>();
    }
}
