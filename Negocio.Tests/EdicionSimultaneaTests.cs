using System;
using System.Collections.Generic;
using Entidades;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // Control de edicion simultanea (docs/DECISIONS.md 2026-12-24 (e)): la version viaja como texto sin perder precision, el aviso dice
    // quien y cuando, y Negocio.Compra lo deja pasar tal cual y deshace la transaccion. La comparacion en si la hace el UPDATE de
    // Postgres. El caso de Pedidos esta en PedidoTests.
    public class EdicionSimultaneaTests
    {
        [Fact]
        public void Version_IdaYVuelta_ConservaLosMicrosegundos()
        {
            // timestamp(6): 7 decimales de .NET, el ultimo siempre cero.
            var actualizado = new DateTime(2026, 12, 24, 10, 32, 15).AddTicks(1234560);

            var version = VersionEdicion.DesdeTexto(VersionEdicion.Texto(actualizado));

            Assert.Equal(actualizado, version.Actualizado);
        }

        [Fact]
        public void Version_DeUnRegistroNuncaModificado_SeComparaContraNull()
        {
            var version = VersionEdicion.DesdeTexto(VersionEdicion.Texto(null));

            Assert.NotNull(version);
            Assert.Null(version.Actualizado);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("abc")]
        [InlineData("-5")]
        [InlineData("9223372036854775807")] // entra en un long, pero no es una fecha
        public void Version_AusenteOInvalida_NoCompara(string texto)
        {
            Assert.Null(VersionEdicion.DesdeTexto(texto));
        }

        [Fact]
        public void Aviso_DiceQuienYCuando()
        {
            var ex = Contratos.ConflictoEdicionException.Modificado("este producto", "Juan", new DateTime(2026, 12, 24, 10, 32, 0));

            Assert.StartsWith("Juan modificó este producto el 24/12/2026 a las 10:32", ex.Message);
            Assert.Contains("No se guardó nada", ex.Message);
        }

        [Fact]
        public void Aviso_SinUsuario_NoInventaUnNombre()
        {
            var ex = Contratos.ConflictoEdicionException.Modificado("esta compra", " ", null);

            Assert.StartsWith("Alguien modificó esta compra, mientras", ex.Message);
        }

        [Fact]
        public void GuardarCompra_ConConflicto_PropagaElAvisoSinEnvolverloYNoConfirma()
        {
            var conflicto = Contratos.ConflictoEdicionException.Modificado("esta compra", "Juan", null);
            var unidad = new FakeUnitOfWork();
            var compraN = new Negocio.Compra(new FakeCompraRepository(unidad, conflicto), new EmpresaContextFake(1), ctaCteN: new Negocio.CuentaCorriente(new FakeCuentaCorrienteRepository(), new EmpresaContextFake(1)));
            var compra = new Compra { IdCompra = 5, TipoCompra = Compra.tipoCompraToString(Compra.tipoCompraEnum.Cortes) };

            var ex = Assert.Throws<Contratos.ConflictoEdicionException>(() =>
                compraN.AddOrEditCompra(compra, compra.TipoCompra, new List<MediaRes>(), new List<CortePorCompra>(), false, null));

            Assert.Same(conflicto, ex);
            Assert.False(unidad.CompletarLlamado);
        }
    }
}
