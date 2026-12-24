// Aviso de presupuestos vencidos (2026-12-23, docs/DECISIONS.md): quien lo recibe y hasta que fecha se extiende. Sin base.
using System;
using System.Collections.Generic;
using Negocio;

namespace WebCore.Tests
{
    public class PresupuestosVencidosTests
    {
        private static readonly HashSet<string> Ninguno = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> Solo(string sector) => new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sector };

        [Fact]
        public void Admin_Decide_AunqueNoTengaSectores() =>
            Assert.True(PresupuestosVencidos.PuedeDecidir(new Entidades.Usuario { Admin = true }, Ninguno));

        [Fact]
        public void Empleado_DecideSoloSiPuedeUsarElSectorPresupuesto()
        {
            var empleado = new Entidades.Usuario { Id = 40 };
            Assert.True(PresupuestosVencidos.PuedeDecidir(empleado, null)); // null = todos los sectores
            Assert.True(PresupuestosVencidos.PuedeDecidir(empleado, Solo("Presupuesto")));
            Assert.False(PresupuestosVencidos.PuedeDecidir(empleado, Solo("REMITOS")));
            Assert.False(PresupuestosVencidos.PuedeDecidir(empleado, Ninguno));
        }

        [Fact]
        public void CuentaDeProduccion_YSinUsuario_NoDeciden()
        {
            Assert.False(PresupuestosVencidos.PuedeDecidir(new Entidades.Usuario { EsUsuarioProduccion = true }, null));
            Assert.False(PresupuestosVencidos.PuedeDecidir(null, null));
        }

        [Theory]
        [InlineData("2026-12-10", 1, "2026-12-24")]
        [InlineData("2026-12-10", 30, "2027-01-22")]
        [InlineData("2026-12-23", 365, "2027-12-23")]
        [InlineData("2026-12-26", 1, "2026-12-27")] // todavia vale: los dias se suman, nunca lo acortan
        [InlineData("2026-12-26", 7, "2027-01-02")]
        public void Extension_CuentaDesdeHoy_ODesdeElVencimientoSiTodaviaVale(string caduca, int dias, string esperado)
        {
            var caducaEl = DateTime.Parse(caduca, System.Globalization.CultureInfo.InvariantCulture);
            var nueva = PresupuestosVencidos.ResolverExtension(new DateTime(2026, 12, 23, 18, 30, 0), caducaEl, dias, out string error);
            Assert.Null(error);
            Assert.Equal(DateTime.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture), nueva);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        [InlineData(366)]
        public void Extension_FueraDeRango_SeRechaza(int dias)
        {
            Assert.Null(PresupuestosVencidos.ResolverExtension(new DateTime(2026, 12, 23), new DateTime(2026, 12, 23), dias, out string error));
            Assert.NotNull(error);
        }
    }
}
