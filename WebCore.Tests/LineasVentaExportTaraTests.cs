// Tara de balanza en el Excel de Ventas > Lineas (2026-12-09, docs/DECISIONS.md "Taras de balanza"): columna "TARA KG"
// entre la cantidad y el precio, con la tara de la linea o vacia si se peso sin tara.
using System;
using System.IO;
using System.Linq;
using ClosedXML.Excel;
using WebCore.Models;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    public class LineasVentaExportTaraTests
    {
        [Fact]
        public void Excel_TraeLaTaraDeCadaLineaYDejaVaciaLaQueNoTiene()
        {
            var venta = new VentaLineasGrupoVm { IdVenta = 1, ResumenCompacto = "Venta 1", TotalImporte = 3000m };
            venta.Lineas.Add(new VentaLineaDetalleVm { Codigo = "1", Producto = "Carre", CantidadKg = 1.25m, Precio = 1000m, Total = 1250m, TaraKg = 0.010m });
            venta.Lineas.Add(new VentaLineaDetalleVm { Codigo = "2", Producto = "Matambre", CantidadKg = 0.5m, Precio = 3500m, Total = 1750m });
            var modelo = new VentaLineasIndexVm { FechaDesde = new DateTime(2026, 12, 9), FechaHasta = new DateTime(2026, 12, 9, 23, 59, 0) };
            modelo.Ventas.Add(venta);

            byte[] archivo = GenerarExcelCore.GenerarExcelLineasVenta(modelo, "Todas");

            using var libro = new XLWorkbook(new MemoryStream(archivo));
            var hoja = libro.Worksheets.First();
            var titulos = hoja.RowsUsed().First(fila => fila.Cell(4).GetString() == "TARA KG");
            Assert.Equal("CANTIDAD / KG", titulos.Cell(3).GetString());
            Assert.Equal("PRECIO", titulos.Cell(5).GetString());
            Assert.Equal("TOTAL LINEA", titulos.Cell(6).GetString());

            var filaConTara = hoja.Row(titulos.RowNumber() + 1);
            Assert.Equal(0.010, filaConTara.Cell(4).GetDouble(), 3);
            Assert.Equal(1250, filaConTara.Cell(6).GetDouble(), 2);

            var filaSinTara = hoja.Row(titulos.RowNumber() + 2);
            Assert.True(filaSinTara.Cell(4).IsEmpty());
            Assert.Equal(1750, filaSinTara.Cell(6).GetDouble(), 2);
        }
    }
}
