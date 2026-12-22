using System;
using Entidades;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // El egreso de caja de un pago/cobro se lee y se guarda dentro de la MISMA unidad de trabajo que el pago (2026-12-21, ver
    // docs/DECISIONS.md "Pagos y formulas en una sola transaccion"). Antes se confirmaba aparte: si el pago fallaba despues,
    // la caja quedaba movida sin el pago. Sin base de datos: se verifica que unidad de trabajo recibe el repositorio de caja.
    public class CuentaCorrientePagoCajaMismaTransaccionTests
    {
        private const int IdPago = 90;
        private static readonly DateTime FechaPago = DateTime.Today.AddHours(10);
        private static readonly Sucursal SucursalUno = new Sucursal { IdSucursal = 1 };
        private static readonly Usuario Cajero = new Usuario { Id = 5, Nombre = "Cajero" };
        private static readonly Persona Ana = new Persona { idPersona = 13, razonSocial = "Ana" };
        private static readonly Persona Beto = new Persona { idPersona = 19, razonSocial = "Beto" };

        private static Pago CrearPago(float importe, Persona persona = null) => new Pago
        {
            Id = IdPago, Persona = persona ?? Ana, Fecha = FechaPago, NroRecibo = "TEST-090", FormaPago = "Efectivo",
            AProveedor = false, Importe = importe, Sucursal = SucursalUno, Observaciones = "",
            Creado = FechaPago, CreadoPor = Cajero, ActualizadoPor = Cajero
        };

        private static Entidades.CierreCaja CajaAbierta() =>
            new Entidades.CierreCaja { Id = 77, UsuarioInicio = Cajero, Sucursal = SucursalUno };

        private static EgresoCaja EgresoGuardado() => new EgresoCaja
        {
            Id = 40, Fecha = FechaPago, IdTipoEgresoCaja = EgresoCaja.idPagoCobroEgresoCaja, Descripcion = "Cobro a Ana - ID:90",
            Detalle = "", Monto = -100, Sucursal = SucursalUno, Tabla = "Pagos", IdTabla = IdPago, CreadoPor = Cajero.Id
        };

        private static (Negocio.CuentaCorriente, FakeCuentaCorrienteRepository, FakeCierreCajaRepository) CrearSut(Contratos.IUnitOfWork unitOfWork)
        {
            var repo = new FakeCuentaCorrienteRepository(unitOfWorkAEntregar: unitOfWork);
            var cierreRepo = new FakeCierreCajaRepository();
            var empresa = new EmpresaContextFake(1);
            var ctaCte = new Negocio.CuentaCorriente(repo, empresa) { CierreCajaFactory = () => new Negocio.CierreCaja(cierreRepo, empresa) };
            return (ctaCte, repo, cierreRepo);
        }

        // Todas las lecturas y escrituras de egresos usaron la unidad de trabajo del pago, y la operacion se confirmo.
        private static void AssertTodoEnLaMisma(FakeCierreCajaRepository cierreRepo, FakeUnitOfWork unitOfWork)
        {
            Assert.NotEmpty(cierreRepo.EgresosRecibidos);
            Assert.All(cierreRepo.UnidadesDeTrabajoRecibidas, u => Assert.Same(unitOfWork, u));
            Assert.True(unitOfWork.CompletarLlamado);
        }

        [Fact]
        public void AltaDesdeCaja_ElEgresoVaEnLaTransaccionDelPago()
        {
            var unitOfWork = new FakeUnitOfWork();
            var (ctaCte, _, cierreRepo) = CrearSut(unitOfWork);

            ctaCte.addOrEditPago(CrearPago(100), CajaAbierta(), null);

            AssertTodoEnLaMisma(cierreRepo, unitOfWork);
        }

        [Fact]
        public void EdicionDeImporte_ReversaYEgresoNuevoVanEnLaTransaccionDelPago()
        {
            var unitOfWork = new FakeUnitOfWork();
            var (ctaCte, _, cierreRepo) = CrearSut(unitOfWork);
            cierreRepo.EgresoCajaExistente = EgresoGuardado();

            ctaCte.addOrEditPago(CrearPago(150), null, CrearPago(100));

            Assert.Equal(2, cierreRepo.EgresosRecibidos.Count);
            AssertTodoEnLaMisma(cierreRepo, unitOfWork);
        }

        // Solo cambia el texto: se actualiza el mismo egreso, que ademas lee el valor anterior para el historial.
        [Fact]
        public void CambioDePersona_ElEgresoSeActualizaEnLaTransaccionDelPago()
        {
            var unitOfWork = new FakeUnitOfWork();
            var (ctaCte, _, cierreRepo) = CrearSut(unitOfWork);
            cierreRepo.EgresoCajaExistente = EgresoGuardado();

            ctaCte.addOrEditPago(CrearPago(100, Beto), null, CrearPago(100));

            AssertTodoEnLaMisma(cierreRepo, unitOfWork);
        }

        [Fact]
        public void Eliminacion_ElEgresoOpuestoVaEnLaTransaccionDelPago()
        {
            var unitOfWork = new FakeUnitOfWork();
            var (ctaCte, repo, cierreRepo) = CrearSut(unitOfWork);
            repo.PagosGuardados[IdPago] = CrearPago(100);
            cierreRepo.EgresoCajaExistente = EgresoGuardado();

            var (ok, mensaje) = ctaCte.eliminarPagoConContraasiento(IdPago, "Se cargó dos veces", Cajero);

            Assert.True(ok, mensaje);
            Assert.Equal(100f, cierreRepo.UltimoEgresoCajaRecibido.Monto);
            AssertTodoEnLaMisma(cierreRepo, unitOfWork);
        }

        [Fact]
        public void SiFallaElEgreso_NoSeConfirmaElPago()
        {
            var unitOfWork = new FakeUnitOfWork();
            var (ctaCte, _, cierreRepo) = CrearSut(unitOfWork);
            cierreRepo.ExcepcionAlGuardarEgreso = new InvalidOperationException("fallo simulado de la caja");

            Assert.Throws<Exception>(() => ctaCte.addOrEditPago(CrearPago(100), CajaAbierta(), null));

            Assert.False(unitOfWork.CompletarLlamado);
            Assert.True(unitOfWork.DisposeLlamado);
        }

        // SQL Server no entrega unidad de trabajo: el egreso recibe null y todo queda dentro del TransactionScope, como siempre.
        [Fact]
        public void SinUnidadDeTrabajo_ElEgresoSeGuardaIgualQueAntes()
        {
            var (ctaCte, _, cierreRepo) = CrearSut(null);

            ctaCte.addOrEditPago(CrearPago(100), CajaAbierta(), null);

            Assert.Single(cierreRepo.EgresosRecibidos);
            Assert.All(cierreRepo.UnidadesDeTrabajoRecibidas, Assert.Null);
        }
    }
}
