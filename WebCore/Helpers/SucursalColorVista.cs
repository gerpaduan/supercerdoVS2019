using System.Collections.Generic;
using System.Linq;

namespace WebCore.Helpers
{
    // Clases CSS del color de una sucursal (Content/css/sucursal-color.css), para que todas las pantallas decidan igual cuando va color y cuando no
    // (2026-12-30, docs/DECISIONS.md "Color por sucursal").
    public static class SucursalColorVista
    {
        // "" = etiqueta neutra: la empresa tiene una sola sucursal (no hay con que confundirla), la sucursal no tiene color o su codigo no existe.
        public static string Clase(IEnumerable<Entidades.Sucursal>? sucursalesDeLaEmpresa, int idSucursal)
        {
            var sucursales = (sucursalesDeLaEmpresa ?? Enumerable.Empty<Entidades.Sucursal>()).Where(s => s != null).ToList();
            if (sucursales.Count < 2) return "";
            return Clase(sucursales.FirstOrDefault(s => s.IdSucursal == idSucursal)?.Color);
        }

        public static string Clase(string? codigo)
        {
            var color = Entidades.ColorSucursal.Buscar(codigo);
            return color == null ? "" : "con-color sucursal-color-" + color.Codigo;
        }
    }
}
