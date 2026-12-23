using System;
using System.Data;
using System.Linq;
using Negocio;
using Xunit;

namespace NegocioTests
{
    // Saldos del extracto de cuenta corriente (2026-12-23, ver docs/DECISIONS.md): desempate por id, centavos y ajuste por ocultos.
    public class ExtractoCtaCteTests
    {
        private static readonly DateTime Dia = new DateTime(2026, 12, 12);

        // importe es double: asi viene movctacte.importe de Postgres.
        private static DataTable Extracto(params (int id, DateTime fecha, double importe)[] filas)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            dt.Columns.Add("fecha", typeof(DateTime));
            dt.Columns.Add("importe", typeof(double));
            dt.Columns.Add("saldo", typeof(decimal));
            foreach (var f in filas) dt.Rows.Add(f.id, f.fecha, f.importe, 0m);
            return dt;
        }

        private static int[] Ids(DataTable dt) => dt.Rows.Cast<DataRow>().Select(f => (int)f["id"]).ToArray();
        private static decimal[] Saldos(DataTable dt) => dt.Rows.Cast<DataRow>().Select(f => (decimal)f["saldo"]).ToArray();

        [Fact]
        public void MismaFechaYHora_DesempataPorId_YElSaldoFinalEsElDeLaUltimaFila()
        {
            // La base los devuelve en cualquier orden: 7 antes que 5.
            var r = ExtractoCtaCte.OrdenarYAcumular(Extracto((7, Dia, -300), (5, Dia, 1000), (0, Dia, 50)));

            Assert.Equal(new[] { 0, 5, 7 }, Ids(r));
            Assert.Equal(new[] { 50m, 1050m, 750m }, Saldos(r));
            Assert.Equal(750m, ExtractoCtaCte.SaldoFinal(r));
        }

        [Fact]
        public void SaldoDeMillones_NoPierdeCentavos()
        {
            var r = ExtractoCtaCte.OrdenarYAcumular(Extracto((1, Dia, 23927500.10), (2, Dia.AddDays(1), 0.01), (3, Dia.AddDays(2), 0.01)));
            Assert.Equal(23927500.12m, ExtractoCtaCte.SaldoFinal(r));
        }

        [Fact]
        public void AjusteOculto_CierraLaCuentaCuandoLaVersionAnteriorEsDeAntesDelPeriodo()
        {
            // Compra de 1.000 anterior al periodo, corregida a 1.500: se ven el saldo anterior y la version nueva, no la anulacion.
            var completo = ExtractoCtaCte.OrdenarYAcumular(Extracto((0, Dia, 1000), (8, Dia.AddDays(1), -1000), (9, Dia.AddDays(1), 1500)));
            var visible = completo.Clone();
            foreach (DataRow f in completo.Rows) if ((int)f["id"] != 8) visible.ImportRow(f);

            decimal ajuste = ExtractoCtaCte.AjusteOculto(completo, visible);

            Assert.Equal(-1000m, ajuste);
            Assert.Equal(ExtractoCtaCte.SaldoFinal(completo), 1000m + 1500m + ajuste);
        }

        [Fact]
        public void SinMovimientos_DaCeroYNoFalla()
        {
            Assert.Null(ExtractoCtaCte.OrdenarYAcumular(null));
            Assert.Equal(0m, ExtractoCtaCte.SaldoFinal(ExtractoCtaCte.OrdenarYAcumular(Extracto())));
            Assert.Equal(0m, ExtractoCtaCte.AjusteOculto(null, null));
        }
    }
}
