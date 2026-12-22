using System.Data;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    // Quién ve qué en "Últimos cargados" de Compras (Services/RegistrosRecientes.cs).
    public class RegistrosRecientesTests
    {
        private const int Yo = 7, Otro = 8;
        private static readonly DateTime Hoy = new DateTime(2026, 12, 21);

        private static DataTable Tabla(params (int Id, DateTime Fecha, DateTime? Creado, int? Creador)[] filas)
        {
            var tabla = new DataTable();
            tabla.Columns.Add("idcompra", typeof(int));
            tabla.Columns.Add("fechacompra", typeof(DateTime));
            tabla.Columns.Add("creado", typeof(DateTime));
            tabla.Columns.Add("idcreador", typeof(int));
            foreach (var f in filas)
                tabla.Rows.Add(f.Id, f.Fecha, (object?)f.Creado ?? DBNull.Value, (object?)f.Creador ?? DBNull.Value);
            return tabla;
        }

        private static int[] Ids(DataTable tabla) => tabla.Rows.Cast<DataRow>().Select(f => (int)f["idcompra"]).ToArray();

        [Fact]
        public void SiElPermisoAlcanzaTodo_NoHaceLaSegundaConsulta()
        {
            var todas = Tabla((2, Hoy.AddYears(-1), Hoy, Otro), (1, Hoy, Hoy, Yo));

            var visibles = RegistrosRecientes.Visibles(todas, () => throw new InvalidOperationException("no hacía falta"), _ => true, Yo);

            Assert.Equal(new[] { 2, 1 }, Ids(visibles));
        }

        [Fact]
        public void PermisoLimitado_VeLaPropiaConFechaVieja_PeroNoLaAjena()
        {
            var todas = Tabla(
                (4, Hoy.AddYears(-1), Hoy.AddHours(4), Otro),
                (3, Hoy.AddYears(-1), Hoy.AddHours(3), Yo),
                (2, Hoy, Hoy.AddHours(2), Otro));

            var visibles = RegistrosRecientes.Visibles(todas, () => Tabla((3, Hoy.AddYears(-1), Hoy.AddHours(3), Yo)), f => f >= Hoy, Yo);

            Assert.Equal(new[] { 3, 2 }, Ids(visibles));
        }

        [Fact]
        public void PropiasFueraDelTope_SeAgreganEnSuLugar_YSinCreadoVanAlFinal()
        {
            var todas = Tabla(
                (9, Hoy.AddYears(-1), Hoy.AddHours(5), Otro),
                (8, Hoy, Hoy.AddHours(1), Otro),
                (1, Hoy, null, null));
            var propias = Tabla((5, Hoy.AddYears(-1), Hoy.AddHours(2), Yo), (4, Hoy.AddYears(-1), Hoy.AddDays(-9), Yo));

            var visibles = RegistrosRecientes.Visibles(todas, () => propias, f => f >= Hoy, Yo);

            Assert.Equal(new[] { 5, 8, 4, 1 }, Ids(visibles));
        }
    }
}
