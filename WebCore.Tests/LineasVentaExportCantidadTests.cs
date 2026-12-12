// Filtro "Cantidad / kg" de Ventas > Lineas (2026-12-12, docs/DECISIONS.md): el encabezado de los exports dice que limites
// se aplicaron (LineasVentaExportHelper.Filtros), igual que con los demas filtros.
using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using WebCore.Models;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    public class LineasVentaExportCantidadTests
    {
        // Texto de todas las celdas usadas de la primera hoja del Excel generado con estos limites.
        private static string TextoExcel(decimal? minima, decimal? maxima)
        {
            var venta = new VentaLineasGrupoVm { IdVenta = 1, ResumenCompacto = "Venta 1", TotalImporte = 1000m };
            venta.Lineas.Add(new VentaLineaDetalleVm { Codigo = "1", Producto = "Carre", CantidadKg = 2m, Precio = 500m, Total = 1000m });
            var modelo = new VentaLineasIndexVm
            {
                FechaDesde = new DateTime(2026, 12, 12),
                FechaHasta = new DateTime(2026, 12, 12, 23, 59, 0),
                CantidadMinima = minima,
                CantidadMaxima = maxima
            };
            modelo.Ventas.Add(venta);

            using var libro = new XLWorkbook(new MemoryStream(GenerarExcelCore.GenerarExcelLineasVenta(modelo, "Todas")));
            return string.Join("\n", libro.Worksheets.First().CellsUsed().Select(c => c.GetString()));
        }

        [Theory]
        [InlineData(1.5, 3.0, "Cantidad / kg: entre 1,5 y 3")]
        [InlineData(0.25, null, "Cantidad / kg: desde 0,25")]
        [InlineData(null, 10.0, "Cantidad / kg: hasta 10")]
        public void Excel_ElEncabezadoDiceLosLimites(double? minima, double? maxima, string esperado)
        {
            string texto = TextoExcel(minima.HasValue ? (decimal)minima.Value : null, maxima.HasValue ? (decimal)maxima.Value : null);
            Assert.Contains(esperado, texto);
        }

        [Fact]
        public void Excel_SinLimitesNoMencionaLaCantidad()
            => Assert.DoesNotContain("Cantidad / kg:", TextoExcel(null, null));
    }
}
