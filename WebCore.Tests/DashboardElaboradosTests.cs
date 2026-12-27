using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    // Ultimos elaborados y total de kilos del tablero (Helpers/DashboardElaborados.cs).
    public class DashboardElaboradosTests
    {
        private static DataTable Filas(params object?[][] filas)
        {
            var tabla = new DataTable();
            tabla.Columns.Add("Id", typeof(int));
            tabla.Columns.Add("Fecha", typeof(DateTime));
            tabla.Columns.Add("Corte", typeof(string));
            tabla.Columns.Add("Kgs", typeof(double));
            tabla.Columns.Add("Sucursal", typeof(string));
            tabla.Columns.Add("Estado", typeof(string));
            tabla.Columns.Add("Observaciones", typeof(string));
            tabla.Columns.Add("Creado Por", typeof(string));
            foreach (var f in filas) tabla.Rows.Add(f.Select(v => v ?? DBNull.Value).ToArray());
            return tabla;
        }

        private static object?[] Fila(int id, int dia, double kilos, string? estado = null, string? obs = null) =>
            new object?[] { id, new DateTime(2026, 12, dia), "Chorizo", kilos, "Centro", estado, obs, "Ana" };

        private static readonly HashSet<int> Ninguno = new();

        [Fact]
        public void Los_anulados_no_se_listan_ni_suman()
        {
            var r = DashboardElaborados.Construir(Filas(Fila(1, 1, 10), Fila(2, 2, 50, "Anulado"), Fila(3, 3, 5.5)), Ninguno, 5);

            Assert.Equal(new[] { 3, 1 }, r.Ultimos.Select(x => x.Id));
            Assert.Equal(15.5m, r.TotalKilos);
            Assert.Equal(2, r.Cantidad);
        }

        [Fact]
        public void El_total_es_de_todo_el_periodo_aunque_se_muestren_pocos()
        {
            var r = DashboardElaborados.Construir(Filas(Fila(1, 1, 1), Fila(2, 2, 2), Fila(3, 3, 4)), Ninguno, 2);

            Assert.Equal(new[] { 3, 2 }, r.Ultimos.Select(x => x.Id));
            Assert.Equal(7m, r.TotalKilos);
        }

        [Fact]
        public void La_formula_secreta_no_muestra_ni_suma_kilos()
        {
            var r = DashboardElaborados.Construir(Filas(Fila(1, 1, 10), Fila(2, 2, 50)), new HashSet<int> { 2 }, 5);

            Assert.Null(r.Ultimos[0].Kilos);
            Assert.Equal(10m, r.TotalKilos);
            Assert.Equal(1, r.SinKilos);
        }

        [Fact]
        public void Desarme_es_kilos_negativos_con_la_observacion()
        {
            var r = DashboardElaborados.Construir(Filas(Fila(1, 3, -4, null, "Desarme de media res"), Fila(2, 2, 4, null, "desarme"), Fila(3, 1, -4)), Ninguno, 5);

            Assert.Equal(new[] { true, false, false }, r.Ultimos.Select(x => x.EsDesarme));
        }

        [Fact]
        public void Sin_filas_da_vacio()
        {
            var r = DashboardElaborados.Construir(null, Ninguno, 5);
            Assert.Empty(r.Ultimos);
            Assert.Equal(0m, r.TotalKilos);
        }
    }
}
