// La descripcion del egreso en Actividades llega con otro nombre de columna segun la base: "Descripcion" (Postgres) o
// "Descripción" (SQL Server). Leer solo la primera hacia fallar la pantalla en SQL Server (2026-12-25).
using System;
using System.Data;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    public class ActividadesEgresoDescripcionTests
    {
        private static DataRow Fila(string columna, object valor)
        {
            var tabla = new DataTable();
            tabla.Columns.Add(columna, typeof(string));
            return tabla.Rows.Add(valor);
        }

        [Theory]
        [InlineData("Descripcion")]
        [InlineData("Descripción")]
        public void LeeLaDescripcion_ConYSinTilde(string columna) =>
            Assert.Equal("Bolsas", ActividadesFeedService.DescripcionEgreso(Fila(columna, "Bolsas")));

        [Theory]
        [InlineData("Descripcion")]
        [InlineData("Descripción")]
        public void SinDescripcion_DevuelveVacio(string columna) =>
            Assert.Equal("", ActividadesFeedService.DescripcionEgreso(Fila(columna, DBNull.Value)));
    }
}
