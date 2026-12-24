using System;
using Negocio;
using Xunit;

namespace NegocioTests
{
    // Autorizacion de otro usuario para un solo guardado (2026-12-12). Ver docs/DECISIONS.md.
    public class AutorizacionesRegistroTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        private static readonly DateTime Fecha = new DateTime(2026, 12, 10, 15, 30, 0);
        private static readonly TimeSpan Duracion = TimeSpan.FromMinutes(15);
        private const string Modulo = AutorizacionesRegistro.ModuloElaborados;
        private const string Accion = AutorizacionesRegistro.AccionModificacion;

        private static string Registrar(string estado = "", int idRegistro = 77) =>
            AutorizacionesRegistro.Registrar(estado, Modulo, Accion, idRegistro, 3, Fecha, 5, 9, Ahora, Duracion);

        private static AutorizacionesRegistro.Autorizacion Buscar(string estado, string modulo = Modulo, string accion = Accion,
            int idRegistro = 77, int idOperador = 3, DateTime? fecha = null, DateTime? ahora = null) =>
            AutorizacionesRegistro.Vigente(estado, modulo, accion, idRegistro, idOperador, fecha ?? Fecha, ahora ?? Ahora);

        [Fact]
        public void Registrada_QuedaVigenteConQuienAutorizo()
        {
            var vigente = Buscar(Registrar(), ahora: Ahora.AddMinutes(1));
            Assert.NotNull(vigente);
            Assert.Equal(5, vigente.IdAutorizador);
            Assert.Equal(9, vigente.IdAuditoria);
        }

        [Fact]
        public void OtraHoraDelMismoDia_SigueValiendo() =>
            Assert.NotNull(Buscar(Registrar(), fecha: Fecha.Date.AddHours(1)));

        [Fact]
        public void Vencida_YaNoVale() =>
            Assert.Null(Buscar(Registrar(), ahora: Ahora.Add(Duracion).AddSeconds(1)));

        [Fact]
        public void NoSirveParaOtroRegistroModuloAccionOperadorNiFecha()
        {
            var estado = Registrar();
            Assert.Null(Buscar(estado, idRegistro: 78));
            Assert.Null(Buscar(estado, modulo: AutorizacionesRegistro.ModuloStock));
            Assert.Null(Buscar(estado, accion: AutorizacionesRegistro.AccionAnulacion));
            Assert.Null(Buscar(estado, idOperador: 4));
            Assert.Null(Buscar(estado, fecha: Fecha.AddDays(-1)));
        }

        // Ver la diferencia de un control de stock no habilita a modificarlo, ni al revés.
        [Fact]
        public void VerDiferencia_EsUnaAccionAparte()
        {
            var estado = AutorizacionesRegistro.Registrar("", AutorizacionesRegistro.ModuloStock, AutorizacionesRegistro.AccionVerDiferencia, 77, 3, Fecha, 5, 9, Ahora, Duracion);
            Assert.NotNull(Buscar(estado, AutorizacionesRegistro.ModuloStock, AutorizacionesRegistro.AccionVerDiferencia));
            Assert.Null(Buscar(estado, AutorizacionesRegistro.ModuloStock));
            Assert.Null(Buscar(estado, AutorizacionesRegistro.ModuloStock, AutorizacionesRegistro.AccionVerDiferencia, idRegistro: 78));
        }

        [Fact]
        public void Consumida_NoValeParaUnSegundoGuardado()
        {
            var estado = AutorizacionesRegistro.Consumir(Registrar(), Modulo, Accion, 77, 3, Fecha, Ahora);
            Assert.Null(Buscar(estado));
        }

        [Fact]
        public void Consumir_NoTocaLasDeOtrosRegistros()
        {
            var estado = Registrar(Registrar(), idRegistro: 80);
            estado = AutorizacionesRegistro.Consumir(estado, Modulo, Accion, 77, 3, Fecha, Ahora);
            Assert.NotNull(Buscar(estado, idRegistro: 80));
        }

        [Fact]
        public void Revocada_AlSalirDeLaPantalla()
        {
            var estado = AutorizacionesRegistro.Revocar(Registrar(), Modulo, 77, Ahora);
            Assert.Null(Buscar(estado));
        }

        [Theory]
        [InlineData("basura")]
        [InlineData("Elaborados,Modificacion,77,3,20261210,0,9,639000000000000000")]
        [InlineData("Otro,Modificacion,77,3,20261210,5,9,999999999999999999")]
        public void EstadoManipulado_NoAutoriza(string estado) => Assert.Null(Buscar(estado));

        [Fact]
        public void ModuloOAccionInvalidos_NoSeRegistran()
        {
            Assert.Throws<ArgumentException>(() =>
                AutorizacionesRegistro.Registrar("", "Ventas", Accion, 1, 3, Fecha, 5, 9, Ahora, Duracion));
            Assert.Throws<ArgumentException>(() =>
                AutorizacionesRegistro.Registrar("", Modulo, "Borrar", 1, 3, Fecha, 5, 9, Ahora, Duracion));
        }
    }
}
