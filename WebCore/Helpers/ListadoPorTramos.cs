using System.Data;

namespace WebCore.Helpers
{
    // Listados de a 100 registros (2026-12-21, ver docs/DECISIONS.md "Listados de a 100"). El servidor filtra y totaliza el
    // periodo completo y manda solo un tramo de filas; al bajar, wwwroot/Scripts/app/listado-por-tramos.js pide el siguiente
    // a la misma URL con estos parametros. Lo usan Index de Ventas, Compras, Stock y Movimientos, y sus
    // pantallas de Lineas (Services/LineasListado.cs).
    public sealed class TramoPedido
    {
        // true = pedido del script: se devuelve solo el parcial con las filas, sin la pagina.
        public bool Tramo { get; set; }
        // Id de la ultima fila que ya tiene el navegador (0 = desde el principio).
        public long DespuesDe { get; set; }
        // Filas ya cargadas: respaldo por si la fila DespuesDe ya no esta en el listado (la eliminaron mientras tanto).
        public int Omitir { get; set; }
        // Filas pedidas (0 = un tramo). Solo pide mas de un tramo la vuelta desde un detalle, para quedar en la misma fila.
        public int Cantidad { get; set; }

        // Direccion de la pagina sin los parametros del tramo, para los enlaces de vuelta que se arman en el servidor: con ellos
        // "Volver" abriria solo un pedazo de la lista.
        public static string UrlDePagina(HttpRequest request)
        {
            var filtros = request.Query.Where(p => !ParametrosDelTramo.Contains(p.Key, StringComparer.OrdinalIgnoreCase));
            return request.PathBase + request.Path + QueryString.Create(filtros);
        }

        private static readonly string[] ParametrosDelTramo = { "tramo", "despuesDe", "omitir", "cantidad", "orden", "dir" };
    }

    // Pie del listado (Views/Shared/_ListadoTramo.cshtml): cuanto se muestra, cuanto hay y desde donde seguir.
    public sealed class TramoListadoVm
    {
        public int Mostradas { get; set; }
        public int Total { get; set; }
        public long UltimoId { get; set; }
        // Total en pesos del listado completo; null si la pantalla no lo recalcula al filtrar.
        public decimal? Importe { get; set; }
        // Que se cuenta en el pie ("registros", "líneas"); vacio = solo el numero.
        public string Unidad { get; set; } = "";
        // Totales de las pantallas de Lineas; null en las demas.
        public Services.TotalesLineas? Totales { get; set; }
        public bool HayMas => Mostradas < Total;
    }

    public static class ListadoPorTramos
    {
        public const int FilasPorTramo = 100;
        public const int MaximoPorPedido = 1000;

        // Corta el tramo pedido. Sigue a partir del ID de la ultima fila y no de una posicion: si entro un registro nuevo arriba
        // mientras el usuario bajaba, no se repite ni se saltea ninguno.
        public static (List<T> Filas, TramoListadoVm Tramo) Cortar<T>(IReadOnlyList<T> todas, Func<T, long> idDe, TramoPedido pedido)
        {
            int inicio = 0;
            if (pedido.DespuesDe > 0)
            {
                inicio = Math.Clamp(pedido.Omitir, 0, todas.Count);
                for (int i = todas.Count - 1; i >= 0; i--)
                {
                    if (idDe(todas[i]) != pedido.DespuesDe) continue;
                    inicio = i + 1;
                    break;
                }
            }

            int cantidad = pedido.Cantidad <= 0 ? FilasPorTramo : Math.Min(pedido.Cantidad, MaximoPorPedido);
            var filas = todas.Skip(inicio).Take(cantidad).ToList();
            return (filas, new TramoListadoVm
            {
                Mostradas = inicio + filas.Count,
                Total = todas.Count,
                UltimoId = filas.Count > 0 ? idDe(filas[filas.Count - 1]) : pedido.DespuesDe
            });
        }

        // Igual que Cortar, para los listados que usan un DataTable (misma estructura de columnas, solo las filas del tramo).
        public static (DataTable Filas, TramoListadoVm Tramo) Cortar(DataTable tabla, Func<DataRow, long> idDe, TramoPedido pedido)
        {
            var (filas, tramo) = Cortar(tabla.Rows.Cast<DataRow>().ToList(), idDe, pedido);
            DataTable resultado = tabla.Clone();
            foreach (DataRow fila in filas) resultado.ImportRow(fila);
            return (resultado, tramo);
        }
    }
}
