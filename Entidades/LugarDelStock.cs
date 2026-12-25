namespace Entidades
{
    // Donde se lleva el stock de un producto: en el mismo producto (independiente = 1) o en su producto maestro. Es la unica copia de la
    // regla para la ficha, la planilla, el catalogo global y las excepciones por sucursal. Ver docs/DECISIONS.md (2026-12-25 (d)).
    public static class LugarDelStock
    {
        // Sin maestro es siempre propio; una presentacion nunca (cada una descuenta unidades del maestro). En el resto elige el usuario.
        public static bool EsPropio(bool tieneMaestro, bool esPresentacion, bool independiente) =>
            !tieneMaestro || (!esPresentacion && independiente);

        // El cierre de stock solo muestra lo que lleva stock propio: "En cierre stock" no puede quedar prendido si se cuenta en el maestro.
        public static bool EnCierre(bool stockPropio, bool enCierreStock) => stockPropio && enCierreStock;

        // Una sucursal con lo mismo que el producto no necesita excepcion.
        public static bool IgualQueElProducto(Corte producto, bool independiente, bool enCierreStock)
        {
            bool propioProducto = producto.Independiente != 0;
            return independiente == propioProducto
                && EnCierre(independiente, enCierreStock) == EnCierre(propioProducto, producto.EnCierreStock);
        }

        // Deja Independiente y EnCierreStock de acuerdo a la regla. Se llama antes de guardar.
        public static void Aplicar(Corte producto)
        {
            bool propio = EsPropio(producto.CorteMaestro != null && producto.CorteMaestro.IdCorte > 0, producto.Presentacion, producto.Independiente != 0);
            producto.Independiente = propio ? 1 : 0;
            producto.EnCierreStock = EnCierre(propio, producto.EnCierreStock);
        }
    }
}
