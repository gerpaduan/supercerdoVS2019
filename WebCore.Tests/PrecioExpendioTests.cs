// Control de precios del punto de expendio (2026-12-23): que precio cuenta como "cambiado" y exige permiso de bonificar.
using System.Collections.Generic;
using System.Linq;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class PrecioExpendioTests
    {
        [Theory]
        [InlineData(17200f, true)]
        [InlineData(17200.01f, true)]  // redondeo del navegador
        [InlineData(15000f, false)]    // bonificado
        [InlineData(18000f, false)]    // recargo
        [InlineData(float.NaN, false)]
        public void ContraLaLista(float precio, bool sinCambio)
        {
            Assert.Equal(sinCambio, PrecioExpendio.SinCambio(precio, 17200f, null));
        }

        [Fact]
        public void AceptaLoInformadoPorElServidorSoloParaEseProducto()
        {
            string estado = PrecioExpendio.Recordar(PrecioExpendio.Recordar("", 5, 9500.5f), 55, 100f);
            Assert.True(PrecioExpendio.SinCambio(9500.5f, 17200f, PrecioExpendio.Recordados(estado, 5)));
            Assert.False(PrecioExpendio.SinCambio(100f, 17200f, PrecioExpendio.Recordados(estado, 5)));
            Assert.Empty(PrecioExpendio.Recordados(estado, 7));
        }

        [Fact]
        public void PresupuestoVigente_AceptaSoloSuPrecioYSoloMientrasRige()
        {
            var ahora = new System.DateTime(2026, 12, 23, 20, 0, 0);
            Negocio.PresupuestoCliente P(int id, int desde, int hasta, double precio) => new Negocio.PresupuestoCliente
            {
                IdExpendio = id, Vigencia = ahora.AddDays(desde), FechaCaducidad = ahora.Date.AddDays(hasta),
                Lineas = new List<Negocio.LineaPresupuestoCliente> { new Negocio.LineaPresupuestoCliente { IdCorte = 5, PrecioKg = precio } }
            };
            List<float> Precios(params Negocio.PresupuestoCliente[] lista)
            {
                Negocio.PresupuestosCliente.Evaluar(lista, ahora);
                return Negocio.PresupuestosCliente.PreciosAplicables(lista, 5);
            }

            var vigente = Precios(P(1, -2, 10, 16000));
            Assert.True(PrecioExpendio.SinCambio(16000f, 17200f, vigente));
            Assert.False(PrecioExpendio.SinCambio(15000f, 17200f, vigente));
            Assert.Empty(Precios(P(1, -30, -1, 16000)));   // caducado
            Assert.Empty(Precios(P(1, 3, 10, 16000)));     // futuro
            Assert.Equal(new List<float> { 16500f }, Precios(P(2, -1, 10, 16500), P(1, -2, 10, 16000))); // reemplazado
            Assert.Empty(Negocio.PresupuestosCliente.PreciosAplicables(null, 5));
        }

        [Fact]
        public void EstadoIlegibleNoHabilitaYNoCreceSinLimite()
        {
            Assert.Empty(PrecioExpendio.Recordados("5:abc;basura;;5", 5));
            string estado = "";
            foreach (int i in Enumerable.Range(1, 400)) estado = PrecioExpendio.Recordar(estado, i, i);
            Assert.Equal(300, estado.Split(';').Length);
            Assert.Empty(PrecioExpendio.Recordados(estado, 1));
            Assert.Equal(new List<float> { 400f }, PrecioExpendio.Recordados(estado, 400));
        }
    }
}
