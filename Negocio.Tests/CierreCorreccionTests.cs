using System;
using Entidades;
using Xunit;

namespace NegocioTests
{
    // Negocio.CierreCaja.ArmarCorreccion (2026-12-26): registro de los cambios de caja inicial y apertura de un cierre.
    public class CierreCorreccionTests
    {
        private static readonly DateTime Apertura = new DateTime(2026, 12, 4, 16, 30, 7);
        private static readonly Usuario Autor = new Usuario { Id = 1, Nombre = "Encargado" };

        private static AuditoriaCierreCaja Armar(float? cajaInicial, DateTime apertura, float? cajaInicialAnterior = 48200f) =>
            Negocio.CierreCaja.ArmarCorreccion(new CierreCaja { Id = 10, CajaInicio = cajaInicial, FechaHoraInicio = apertura }, cajaInicialAnterior, Apertura, Autor);

        [Fact]
        public void SinCambios_NoRegistra()
        {
            Assert.Null(Armar(48200f, Apertura));
            Assert.Null(Armar(48200.001f, Apertura));
        }

        [Fact]
        public void CajaInicial_RegistraAntesYDespues()
        {
            var c = Armar(50000.5f, Apertura);
            Assert.Equal(AuditoriaCierreCaja.TipoCorreccion, c.Tipo);
            Assert.Equal(10, c.IdCierreCaja);
            Assert.Equal(1, c.IdUsuario);
            Assert.Equal("Encargado", c.Usuario);
            Assert.Equal(48200d, c.ImporteAnterior);
            Assert.Equal(50000.5d, c.ImporteNuevo);
            Assert.Equal("caja inicial $ 48.200,00 → $ 50.000,50", c.Detalle);
        }

        [Fact]
        public void Apertura_RegistraLasFechas_SinImportes()
        {
            var c = Armar(48200f, new DateTime(2026, 12, 4, 17, 0, 0));
            Assert.Null(c.ImporteAnterior);
            Assert.Null(c.ImporteNuevo);
            Assert.Equal("apertura 04/12/2026 16:30:07 → 04/12/2026 17:00:00", c.Detalle);
        }

        [Fact]
        public void LosDos_VanEnUnSoloRegistro()
        {
            string detalle = Armar(0f, new DateTime(2026, 12, 4, 17, 0, 0)).Detalle;
            Assert.StartsWith("caja inicial $ 48.200,00 → $ 0,00; apertura ", detalle);
        }

        [Fact]
        public void SinCajaInicialAnterior_CuentaComoCero()
        {
            Assert.Null(Armar(0f, Apertura, null));
            Assert.Equal(0d, Armar(100f, Apertura, null).ImporteAnterior);
        }
    }
}
