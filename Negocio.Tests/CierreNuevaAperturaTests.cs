using System;
using System.Data;
using Entidades;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // Negocio.CierreCaja.AplicarNuevaApertura (2026-12-26): cambiar la apertura de una caja ya cerrada.
    public class CierreNuevaAperturaTests
    {
        private static readonly DateTime Apertura = new DateTime(2026, 12, 20, 8, 0, 30);
        private static readonly DateTime Cierre = new DateTime(2026, 12, 20, 14, 0, 0);

        private static (Negocio.CierreCaja cierreN, FakeCierreCajaRepository repo, CierreCaja caja) Crear()
        {
            var repo = new FakeCierreCajaRepository();
            var cierreN = new Negocio.CierreCaja(repo, new EmpresaContextFake(1), null, null, new FakeSucursalRepository());
            var caja = new CierreCaja
            {
                Id = 10,
                FechaHoraInicio = Apertura,
                FechaHoraCierre = Cierre,
                UsuarioInicio = new Usuario { Id = 7 },
                Sucursal = new Sucursal { IdSucursal = 2 }
            };
            return (cierreN, repo, caja);
        }

        private static DataTable OtraCaja(object cierre)
        {
            var dt = new DataTable();
            dt.Columns.Add("id", typeof(int));
            dt.Columns.Add("fechaHoraCierre", typeof(DateTime));
            dt.Rows.Add(9, cierre);
            return dt;
        }

        [Fact]
        public void MismoMinuto_ConservaLosSegundos()
        {
            var (cierreN, repo, caja) = Crear();
            Assert.Null(cierreN.AplicarNuevaApertura(caja, new DateTime(2026, 12, 20, 8, 0, 0)));
            Assert.Equal(Apertura, caja.FechaHoraInicio);
            Assert.Empty(repo.TramosConsultados);
        }

        [Fact]
        public void Adelantarla_SinOtraCaja_Aplica()
        {
            var (cierreN, repo, caja) = Crear();
            var nueva = new DateTime(2026, 12, 20, 7, 0, 0);
            Assert.Null(cierreN.AplicarNuevaApertura(caja, nueva));
            Assert.Equal(nueva, caja.FechaHoraInicio);
            Assert.Equal((10, 7, 2, nueva, Apertura), Assert.Single(repo.TramosConsultados));
        }

        [Fact]
        public void Adelantarla_SobreOtraCaja_NoCambia()
        {
            var (cierreN, repo, caja) = Crear();
            repo.CierreSuperpuesto = OtraCaja(new DateTime(2026, 12, 20, 7, 30, 15));
            string error = cierreN.AplicarNuevaApertura(caja, new DateTime(2026, 12, 20, 7, 0, 0));
            Assert.Contains("#9", error);
            Assert.Contains("07:30:15", error);
            Assert.Equal(Apertura, caja.FechaHoraInicio);
        }

        [Fact]
        public void Adelantarla_SobreOtraCajaAbierta_LoDice()
        {
            var (cierreN, repo, caja) = Crear();
            repo.CierreSuperpuesto = OtraCaja(DBNull.Value);
            Assert.Contains("sigue abierta", cierreN.AplicarNuevaApertura(caja, new DateTime(2026, 12, 20, 7, 0, 0)));
        }

        [Fact]
        public void Atrasarla_Aplica_SinConsultarOtras()
        {
            var (cierreN, repo, caja) = Crear();
            var nueva = new DateTime(2026, 12, 20, 9, 0, 0);
            Assert.Null(cierreN.AplicarNuevaApertura(caja, nueva));
            Assert.Equal(nueva, caja.FechaHoraInicio);
            Assert.Empty(repo.TramosConsultados);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(60)]
        public void EnElCierreODespues_NoCambia(int minutosDespues)
        {
            var (cierreN, _, caja) = Crear();
            Assert.Contains("anterior al cierre", cierreN.AplicarNuevaApertura(caja, Cierre.AddMinutes(minutosDespues)));
            Assert.Equal(Apertura, caja.FechaHoraInicio);
        }

        [Fact]
        public void CajaAbierta_NoSePuede()
        {
            var (cierreN, _, caja) = Crear();
            caja.FechaHoraCierre = null;
            Assert.NotNull(cierreN.AplicarNuevaApertura(caja, new DateTime(2026, 12, 20, 7, 0, 0)));
            Assert.Equal(Apertura, caja.FechaHoraInicio);
        }
    }
}
