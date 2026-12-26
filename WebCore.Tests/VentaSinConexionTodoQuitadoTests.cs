// Aviso en la campana del administrador cuando una venta hecha sin conexion se abandona con TODOS los productos quitados
// (Negocio.VentaBorrador.RegistrarAbandonoSinConexion). Ver docs/DECISIONS.md 2026-12-25 (n).
using System;
using System.Collections.Generic;
using System.Reflection;
using Entidades;
using Xunit;

namespace WebCore.Tests
{
    public class VentaSinConexionTodoQuitadoTests
    {
        private static readonly Guid Codigo = Guid.NewGuid();
        private static readonly DateTime SenalPc = new DateTime(2026, 12, 25, 14, 40, 5);

        // Repositorio de mentira: solo responde lo que usa este caso; cualquier otro metodo falla fuerte.
        public class RepoFalso : DispatchProxy
        {
            public VentaBorrador? Borrador;
            public List<VentaBorradorEvento> Eventos = new();
            public List<(Notificacion Aviso, bool Reabrir)> Avisos = new();

            protected override object? Invoke(MethodInfo? metodo, object?[]? args)
            {
                switch (metodo!.Name)
                {
                    case "ObtenerPorClientId": return Borrador;
                    case "AgregarEvento": Eventos.Add((VentaBorradorEvento)args![0]!); return null;
                    case "UpsertNotificacion": Avisos.Add(((Notificacion)args![0]!, (bool)args[1]!)); return null;
                    default: throw new NotImplementedException(metodo.Name);
                }
            }
        }

        private static (RepoFalso Repo, bool Resultado) Abandonar(int activas, int quitados, decimal importe,
            string estado = VentaBorrador.EstadoActiva, int idOperador = 7)
        {
            var contrato = DispatchProxy.Create<Contratos.IVentaBorradorRepository, RepoFalso>();
            var repo = (RepoFalso)(object)contrato;
            repo.Borrador = new VentaBorrador
            {
                Id = 31, ClientId = Codigo, IdOperador = idOperador, IdSucursal = 2, NombreOperador = "Ana",
                Estado = estado, CantLineas = activas, UltimoLatido = new DateTime(2026, 12, 25, 18, 0, 0)
            };
            bool ok = new Negocio.VentaBorrador(contrato).RegistrarAbandonoSinConexion(Codigo, 7, 2, 1, "detalle", quitados, importe, SenalPc);
            return (repo, ok);
        }

        [Fact]
        public void ConTodoQuitado_AvisaConCantidadImporteYHoraDeLaPc()
        {
            var (repo, ok) = Abandonar(0, 3, 4500m);

            Assert.True(ok);
            Assert.Single(repo.Eventos);
            var (aviso, reabrir) = Assert.Single(repo.Avisos);
            Assert.True(reabrir);
            Assert.Equal(Notificacion.TipoVentaInterrumpida, aviso.Tipo);
            Assert.Equal(31, aviso.RefId);
            Assert.Equal(2, aviso.IdSucursal);
            Assert.Equal("Venta sin conexión con todo quitado", aviso.Titulo);
            Assert.Equal("Ana quitó todos los productos de una venta hecha sin conexión y no la terminó: 3 productos por $ 4.500,00, última señal 25/12/2026 14:40:05.", aviso.Mensaje);
        }

        [Fact]
        public void UnSoloProducto_VaEnSingular() =>
            Assert.Contains(": 1 producto por $ 900,50,", Assert.Single(Abandonar(0, 1, 900.50m).Repo.Avisos).Aviso.Mensaje);

        // Si quedan productos, el aviso lo crea la deteccion de siempre (CrearNotificacionesVentasInterrumpidas): aca no se duplica.
        [Theory]
        [InlineData(2, 1)]
        [InlineData(2, 0)]
        [InlineData(0, 0)]
        public void SiQuedanProductosONoHubo_NoAvisaDesdeAca(int activas, int quitados)
        {
            var (repo, ok) = Abandonar(activas, quitados, 100m);
            Assert.True(ok);
            Assert.Single(repo.Eventos);
            Assert.Empty(repo.Avisos);
        }

        [Theory]
        [InlineData(VentaBorrador.EstadoFinalizada, 7)]
        [InlineData(VentaBorrador.EstadoActiva, 8)]
        public void YaFinalizadaODeOtroVendedor_NoRegistraNada(string estado, int idOperador)
        {
            var (repo, ok) = Abandonar(0, 3, 100m, estado, idOperador);
            Assert.False(ok);
            Assert.Empty(repo.Eventos);
            Assert.Empty(repo.Avisos);
        }
    }
}
