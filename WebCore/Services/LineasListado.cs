using System.Globalization;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Services
{
    // Pantallas "Lineas" de Ventas, Compras, Stock y Movimientos de a 100 (2026-12-21, ver docs/DECISIONS.md): sobre los registros ya
    // filtrados calcula los totales, ordena y corta. En "Ver solo lineas" cada fila viaja como una tarjeta con UNA linea, asi el
    // navegador (wwwroot/Scripts/app/lineas-agrupadas.js) usa las mismas tarjetas en las dos vistas.
    public sealed class LineasVista
    {
        // "lineas" = una fila por linea; cualquier otro valor = agrupado por registro.
        public string? Vista { get; set; }
        // Columna de "Ver solo lineas": fecha, creado, campo:<etiqueta de cabecera> o una de Textos / Numeros. Desconocida = fecha.
        public string? Orden { get; set; }
        // "asc" o "desc".
        public string? Dir { get; set; }

        public bool SoloLineas => string.Equals(Vista, "lineas", StringComparison.OrdinalIgnoreCase);
    }

    // Totales de TODO el listado filtrado, no solo del tramo mostrado.
    public sealed class TotalesLineas
    {
        public int Registros { get; set; }
        public int Lineas { get; set; }
        public decimal Kg { get; set; }
        public decimal Importe { get; set; }
        public decimal Unidades { get; set; }
    }

    // Que sabe cada pantalla de sus registros (G) y lineas (L).
    public sealed class LineasListado<G, L>
    {
        // Lugar reservado para el numero de linea dentro de la clave registro + linea.
        private const long LineasPorRegistro = 100000;

        public required Func<G, int> Id { get; init; }
        public required Func<G, DateTime> Fecha { get; init; }
        public Func<G, DateTime?> Creado { get; init; } = _ => null;
        public required Func<G, List<CabeceraDetalleCampoVm>> Campos { get; init; }
        public required Func<G, List<L>> Lineas { get; init; }
        // Copia del registro con esa unica linea.
        public required Func<G, L, G> ConUnaLinea { get; init; }
        public required Func<L, decimal> Kg { get; init; }
        public Func<L, decimal> Importe { get; init; } = _ => 0m;
        public Func<L, decimal> Unidades { get; init; } = _ => 0m;
        public required Dictionary<string, Func<L, string>> Textos { get; init; }
        public required Dictionary<string, Func<L, decimal>> Numeros { get; init; }

        public (List<G> Registros, TramoListadoVm Tramo) Preparar(List<G> registros, LineasVista? vista, TramoPedido? pedido)
        {
            vista ??= new LineasVista();
            pedido ??= new TramoPedido();
            var totales = Totalizar(registros);

            if (!vista.SoloLineas)
            {
                var (tarjetas, tramoTarjetas) = ListadoPorTramos.Cortar(registros, g => Id(g), pedido);
                tramoTarjetas.Unidad = "registros";
                tramoTarjetas.Totales = totales;
                return (tarjetas, tramoTarjetas);
            }

            var filas = registros.SelectMany(g => Lineas(g).Select((linea, i) => new Fila(g, linea, Id(g) * LineasPorRegistro + i)));
            var (pagina, tramo) = ListadoPorTramos.Cortar(Ordenar(filas, vista), f => f.Clave, pedido);
            tramo.Unidad = "líneas";
            tramo.Totales = totales;
            return (pagina.Select(f => ConUnaLinea(f.Registro, f.Linea)).ToList(), tramo);
        }

        private TotalesLineas Totalizar(List<G> registros)
        {
            var lineas = registros.SelectMany(Lineas).ToList();
            return new TotalesLineas
            {
                Registros = registros.Count,
                Lineas = lineas.Count,
                Kg = lineas.Sum(Kg),
                Importe = lineas.Sum(Importe),
                Unidades = lineas.Sum(Unidades)
            };
        }

        // Los empates conservan el orden del listado en los dos sentidos (OrderBy es estable) y lo que no tiene dato va siempre al final.
        private List<Fila> Ordenar(IEnumerable<Fila> filas, LineasVista vista)
        {
            bool ascendente = string.Equals(vista.Dir, "asc", StringComparison.OrdinalIgnoreCase);
            string columna = vista.Orden ?? "";

            if (Numeros.TryGetValue(columna, out var numero))
                return (ascendente ? filas.OrderBy(f => numero(f.Linea)) : filas.OrderByDescending(f => numero(f.Linea))).ToList();

            Func<Fila, string> valor;
            IComparer<string> comparador = LineasListados.ComparadorTexto;
            if (Textos.TryGetValue(columna, out var texto))
                valor = f => texto(f.Linea);
            else if (columna.StartsWith("campo:", StringComparison.Ordinal))
            {
                string etiqueta = columna.Substring("campo:".Length);
                valor = f => Campos(f.Registro).FirstOrDefault(c => c.Etiqueta == etiqueta)?.Valor ?? "";
            }
            else
            {
                // Fechas al segundo, como texto que se compara letra por letra.
                comparador = StringComparer.Ordinal;
                Func<G, DateTime?> fecha = columna == "creado" ? Creado : g => Fecha(g);
                valor = f => fecha(f.Registro) is DateTime d && d != DateTime.MinValue ? d.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : "";
            }

            var conValor = filas.Select(f => (Fila: f, Valor: (valor(f) ?? "").Trim())).OrderBy(x => x.Valor == "" || x.Valor == "-");
            return (ascendente ? conValor.ThenBy(x => x.Valor, comparador) : conValor.ThenByDescending(x => x.Valor, comparador))
                .Select(x => x.Fila).ToList();
        }

        private sealed record Fila(G Registro, L Linea, long Clave);
    }

    public static class LineasListados
    {
        // Mismo criterio que tenia el navegador (Intl.Collator 'es', numeric, base): sin mayusculas ni acentos y "2" antes que "10".
        public static readonly IComparer<string> ComparadorTexto = Comparer<string>.Create((a, b) =>
            CultureInfo.GetCultureInfo("es").CompareInfo.Compare(a, b, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.NumericOrdering));

        public static readonly LineasListado<VentaLineasGrupoVm, VentaLineaDetalleVm> Ventas = new()
        {
            Id = g => g.IdVenta, Fecha = g => g.FechaVenta, Creado = g => g.Creado, Campos = g => g.Campos, Lineas = g => g.Lineas,
            ConUnaLinea = (g, l) => g.ConUnaLinea(l), Kg = l => l.CantidadKg, Importe = l => l.Total,
            Textos = new() { ["codigo"] = l => l.Codigo, ["producto"] = l => l.Producto, ["descuento"] = l => l.DescuentoTexto,
                ["peso"] = l => l.PesoTexto, ["tara"] = l => l.TaraTexto },
            Numeros = new() { ["kg"] = l => l.CantidadKg, ["precio"] = l => l.Precio, ["total"] = l => l.Total }
        };

        public static readonly LineasListado<CompraLineasGrupoVm, CompraLineaDetalleVm> Compras = new()
        {
            Id = g => g.IdCompra, Fecha = g => g.FechaCompra, Creado = g => g.Creado, Campos = g => g.Campos, Lineas = g => g.Lineas,
            ConUnaLinea = (g, l) => g.ConUnaLinea(l), Kg = l => l.CantidadKg, Importe = l => l.Total,
            Textos = new() { ["codigo"] = l => l.Codigo, ["producto"] = l => l.Producto },
            Numeros = new() { ["kg"] = l => l.CantidadKg, ["precio"] = l => l.Precio, ["total"] = l => l.Total }
        };

        public static readonly LineasListado<StockLineasGrupoVm, StockLineaDetalleVm> Stock = new()
        {
            Id = g => g.IdCompra, Fecha = g => g.Fecha, Campos = g => g.Campos, Lineas = g => g.Lineas,
            ConUnaLinea = (g, l) => g.ConUnaLinea(l), Kg = l => l.CantidadKg,
            Textos = new() { ["codigo"] = l => l.Codigo, ["producto"] = l => l.Producto, ["signo"] = l => l.Signo, ["observacion"] = l => l.Observacion },
            Numeros = new() { ["kg"] = l => l.CantidadKg }
        };

        public static readonly LineasListado<MovimientoLineasGrupoVm, MovimientoLineaDetalleItemVm> Movimientos = new()
        {
            Id = g => g.IdMovimiento, Fecha = g => g.Fecha, Campos = g => g.Campos, Lineas = g => g.Lineas,
            ConUnaLinea = (g, l) => g.ConUnaLinea(l), Kg = l => l.CantidadKg, Unidades = l => l.CantidadUnidad,
            Textos = new() { ["codigo"] = l => l.Codigo, ["producto"] = l => l.Producto, ["balanza"] = l => l.Balanza ? "Sí" : "No", ["observacion"] = l => l.Observacion },
            Numeros = new() { ["kg"] = l => l.CantidadKg, ["unidades"] = l => l.CantidadUnidad }
        };
    }
}
