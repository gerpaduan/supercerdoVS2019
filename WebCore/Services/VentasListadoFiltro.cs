namespace WebCore.Services
{
    // Filtros de Ventas/Index que antes ocultaban filas en el navegador (2026-12-21): con el listado de a 100 tienen que mirar
    // todas las ventas del periodo, no solo las cargadas. Mismas reglas que tenia aplicarFiltros() en
    // _VentasFacturasFiltrosScripts.cshtml.
    public sealed class VentasListadoFiltro
    {
        public string? Cliente { get; set; }
        public string? Vendedor { get; set; }
        // CSV. Con IDs el filtro es exacto y el texto no se mira.
        public string? IdsCliente { get; set; }
        public string? IdsVendedor { get; set; }
        public string? FormasPago { get; set; }
        public string? TiposComprobante { get; set; }
        // "tara" (con cualquier tara), "confirmada" (con advertencia de tara) o "mano" (con lineas a mano).
        public string? Balanza { get; set; }

        public bool FiltraBalanza => !string.IsNullOrEmpty(Balanza);

        public List<Entidades.Venta> Aplicar(IEnumerable<Entidades.Venta> ventas)
        {
            var idsCliente = FiltroPickerService.ParsearIds(IdsCliente ?? "").ToHashSet();
            var idsVendedor = FiltroPickerService.ParsearIds(IdsVendedor ?? "").ToHashSet();
            var formasPago = Separar(FormasPago);
            var tipos = Separar(TiposComprobante);

            return ventas.Where(v =>
                (idsCliente.Count > 0
                    ? idsCliente.Contains(v.IdPersona)
                    : Contiene(v.Persona?.razonSocial, Cliente) || Contiene(v.Persona?.Identificacion, Cliente))
                && (idsVendedor.Count > 0 ? idsVendedor.Contains(v.IdVendedor) : Contiene(v.Vendedor?.Nombre, Vendedor))
                && (formasPago.Count == 0 || formasPago.Contains(v.FormaPago ?? ""))
                && (tipos.Count == 0 || tipos.Contains(v.TipoComprobante.ToString()))).ToList();
        }

        // marca = null: la venta no tiene tara ni lineas a mano.
        public bool CoincideBalanza(LineasVentaMarcaVenta? marca)
        {
            switch (Balanza)
            {
                case null: case "": return true;
                case "tara": return marca != null && marca.Tara != "";
                case "confirmada": return marca != null && marca.Tara == LineasVentaClasificacion.TaraConfirmada;
                case "mano": return marca != null && marca.ConLineasAMano;
                default: return false;
            }
        }

        private static bool Contiene(string? valor, string? filtro) =>
            string.IsNullOrEmpty(filtro) || (valor ?? "").Contains(filtro, StringComparison.OrdinalIgnoreCase);

        private static HashSet<string> Separar(string? csv) =>
            (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
