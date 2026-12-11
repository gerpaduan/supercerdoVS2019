using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // Eliminar ventas (2026-12-10): quien puede, que ventas quedan afuera y que queda en la auditoria. El borrado en si lo
    // hace el repositorio (VentaPg / Datos.Venta) y se prueba contra las bases locales.
    public class EliminarVentaTests
    {
        private const string Motivo = "Venta de prueba";

        private static Usuario Admin(int id = 5) => new Usuario { Id = id, Nombre = "Ana", Admin = true };

        private static Venta CrearVenta(string formaPago = "Efectivo", float pagoMixtoEfectivo = 0) => new Venta
        {
            IdVenta = 61,
            FormaPago = formaPago,
            EnCtaCte = formaPago == Venta.FormaPagoEnum.CtaCte.ToString(),
            PagoMixtoEfectivo = pagoMixtoEfectivo,
            LineasVenta = new List<LineaVenta>
            {
                new LineaVenta { CantKg = 10, PrecioKg = 20, Corte = new Corte { idCorte = 3, codigo = 101 } },
            },
            Vendedor = new Usuario { Id = 2 },
            Persona = new Persona { idPersona = 13, razonSocial = "Cliente Test" },
            Sucursal = new Sucursal { IdSucursal = 1 },
            FechaVenta = new DateTime(2026, 12, 10, 10, 0, 0),
            Observaciones = "",
        };

        private static (Negocio.Venta negocio, FakeVentaRepository repo, FakeCuentaCorrienteRepository ctaCte) Armar(Venta venta)
        {
            var repo = new FakeVentaRepository(new FakeUnitOfWork());
            if (venta != null) repo.Ventas[venta.IdVenta] = venta;
            var ctaCte = new FakeCuentaCorrienteRepository();
            var negocio = new Negocio.Venta(repo, new EmpresaContextFake(1),
                ctaCteN: new Negocio.CuentaCorriente(ctaCte, new EmpresaContextFake(1)));
            return (negocio, repo, ctaCte);
        }

        private static Negocio.ResultadoEliminacion Eliminar(Negocio.Venta negocio, Usuario persona, Usuario sesion, string motivo = Motivo)
            => negocio.eliminarVenta(61, motivo, persona, sesion, "127.0.0.1", ignorarFacturasPrueba: true);

        [Fact]
        public void AdminDesdeSuSesion_EliminaYDejaLaFotoDeLaVenta()
        {
            var (negocio, repo, _) = Armar(CrearVenta("Debito", pagoMixtoEfectivo: 50));
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin);

            Assert.True(resultado.Ok, resultado.Mensaje);
            var auditoria = Assert.Single(repo.Eliminadas);
            Assert.Equal(AuditoriaEliminacion.ModuloVenta, auditoria.Modulo);
            Assert.Equal(61, auditoria.IdRegistro);
            Assert.Equal(200, auditoria.Importe);
            Assert.Equal("Debito + Efectivo", auditoria.TipoRegistro);
            Assert.Equal(5, auditoria.IdUsuarioElimino);
            Assert.Equal(Motivo, auditoria.Motivo);
            // Solo la parte que no entro en efectivo se compensa en la caja.
            Assert.Contains("150,00", auditoria.Efectos);
            Assert.True(repo.UltimoIgnorarPrueba);
        }

        [Fact]
        public void UnNoAdmin_NoElimina()
        {
            var (negocio, repo, _) = Armar(CrearVenta());
            var cajero = new Usuario { Id = 7, Admin = false };

            var resultado = Eliminar(negocio, cajero, cajero);

            Assert.False(resultado.Ok);
            Assert.Empty(repo.Eliminadas);
        }

        [Fact]
        public void ConLaCuentaDeProduccion_NoEliminaNiConfirmandoUnAdmin()
        {
            var (negocio, repo, _) = Armar(CrearVenta());
            var produccion = new Usuario { Id = 9, EsUsuarioProduccion = true };

            var resultado = Eliminar(negocio, Admin(), produccion);

            Assert.False(resultado.Ok);
            Assert.Empty(repo.Eliminadas);
        }

        [Theory]
        [InlineData(8, 0)]
        [InlineData(0, 9)]
        public void ConFacturaONotaDeCredito_QuedaBloqueada(int idFactura, int idNotaCredito)
        {
            var (negocio, repo, _) = Armar(CrearVenta());
            repo.IdFactura = idFactura;
            repo.IdNotaCredito = idNotaCredito;
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin);

            Assert.False(resultado.Ok);
            Assert.Equal(Negocio.Venta.BloqueoPorComprobante, resultado.Mensaje);
            Assert.Empty(repo.Eliminadas);
        }

        [Fact]
        public void EnCuentaCorriente_QuedaBloqueada()
        {
            var (negocio, repo, _) = Armar(CrearVenta(Venta.FormaPagoEnum.CtaCte.ToString()));
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin);

            Assert.False(resultado.Ok);
            Assert.Equal(Negocio.Venta.BloqueoPorCtaCte, resultado.Mensaje);
            Assert.Empty(repo.Eliminadas);
        }

        [Fact]
        public void ConMovimientoVigenteEnLaCuenta_QuedaBloqueadaAunqueDigaEfectivo()
        {
            var (negocio, repo, ctaCte) = Armar(CrearVenta());
            ctaCte.addOrEditMovCtaCte(new MovCtaCte
            {
                Tabla = MovCtaCte.tablas.Ventas.ToString(),
                IdTabla = 61,
                Tipo = MovCtaCte.tipoMov.Debito.ToString(),
                Importe = 200
            });
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin);

            Assert.False(resultado.Ok);
            Assert.Equal(Negocio.Venta.BloqueoPorCtaCte, resultado.Mensaje);
            Assert.Empty(repo.Eliminadas);
        }

        [Fact]
        public void MotivoCorto_NoElimina()
        {
            var (negocio, repo, _) = Armar(CrearVenta());
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin, motivo: "error");

            Assert.False(resultado.Ok);
            Assert.Empty(repo.Eliminadas);
        }

        [Fact]
        public void VentaQueNoExiste_Informa()
        {
            var (negocio, _, _) = Armar(null);
            var admin = Admin();

            Assert.False(Eliminar(negocio, admin, admin).Ok);
            Assert.Null(negocio.obtenerVistaPreviaEliminacion(61, true));
        }

        // Otro la elimino (o la facturo) entre la lectura y el borrado: el repositorio no escribe nada y devuelve 0.
        [Fact]
        public void SiElRepositorioNoBorra_NoDiceQueElimino()
        {
            var (negocio, repo, _) = Armar(CrearVenta());
            repo.IdAuditoriaADevolver = 0;
            var admin = Admin();

            var resultado = Eliminar(negocio, admin, admin);

            Assert.False(resultado.Ok);
            Assert.Contains("No se eliminó", resultado.Mensaje);
        }

        [Fact]
        public void TodosLosMotivosPredeterminados_SonValidos()
        {
            Assert.All(AuditoriaEliminacion.MotivosVenta,
                motivo => Assert.Null(Negocio.EliminacionRegistro.ValidarMotivo(motivo, out _)));
        }
    }
}
