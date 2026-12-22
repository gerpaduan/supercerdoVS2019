// Tests de la identificacion en las pantallas que antes daban "Acceso denegado" a la cuenta de produccion (2026-12-22):
//  - PermisosHelper.OperadorDe: con produccion, sin persona identificada no hay operador; un usuario normal no cambia.
//  - El operador de Reportes, Expendios y Formulas caduca al salir de su modulo.
//  - PermisosReportes.DesdePorDefecto: la fecha inicial se recorta a lo que deja ver el permiso.
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Entidades;
using Microsoft.AspNetCore.Http;
using WebCore.Helpers;
using Xunit;

namespace WebCore.Tests
{
    public class OperadorModuloPantallasTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 22);

        private sealed class SesionEnMemoria : ISession
        {
            private readonly Dictionary<string, byte[]> _valores = new Dictionary<string, byte[]>();

            public bool IsAvailable => true;
            public string Id => "sesion-de-prueba";
            public IEnumerable<string> Keys => _valores.Keys;
            public void Clear() => _valores.Clear();
            public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
            public void Remove(string key) => _valores.Remove(key);
            public void Set(string key, byte[] value) => _valores[key] = value;
            public bool TryGetValue(string key, out byte[] value) => _valores.TryGetValue(key, out value!);
        }

        private static Usuario Persona(params (string Clave, int Dias)[] permisos)
        {
            var usuario = new Usuario { Id = 7, Nombre = "Persona", Activo = true, Permisos = new List<PermisosUsuarios>() };
            foreach (var (clave, dias) in permisos)
                usuario.Permisos.Add(new PermisosUsuarios
                {
                    DiasPermitidosVer = dias,
                    Formulario = new Formulario { FormConsulta = clave }
                });
            return usuario;
        }

        [Fact]
        public void ReportesDeSoloHoyAbrenConHoy()
        {
            var desde = PermisosReportes.DesdePorDefecto(Persona((Permisos.Reporte.StockActual, 0)),
                PermisosReportes.StockActual, Hoy.AddDays(-7), Hoy);

            Assert.Equal(Hoy, desde);
        }

        [Fact]
        public void ConMasDiasQueLaPropuestaQuedaLaPropuesta()
        {
            var desde = PermisosReportes.DesdePorDefecto(Persona((Permisos.Reporte.StockActual, 30)),
                PermisosReportes.StockActual, Hoy.AddDays(-7), Hoy);

            Assert.Equal(Hoy.AddDays(-7), desde);
        }

        [Fact]
        public void SiElPedidoNoEstaOtorgadoUsaElPrimeroQueSi()
        {
            var desde = PermisosReportes.DesdePorDefecto(
                Persona((Permisos.Reporte.StockActual, -1), (Permisos.Reporte.CierreStock, 1)),
                PermisosReportes.StockActual, Hoy.AddDays(-7), Hoy);

            Assert.Equal(Hoy.AddDays(-1), desde);
        }

        [Fact]
        public void AdminYSinPermisosNoRecortan()
        {
            var propuesta = Hoy.AddDays(-7);

            Assert.Equal(propuesta, PermisosReportes.DesdePorDefecto(new Usuario { Admin = true }, PermisosReportes.StockActual, propuesta, Hoy));
            Assert.Equal(propuesta, PermisosReportes.DesdePorDefecto(Persona(), PermisosReportes.StockActual, propuesta, Hoy));
        }

        [Fact]
        public void ProduccionSinIdentificarNoTieneOperador()
        {
            var sesion = new SesionEnMemoria();
            var cuenta = new Usuario { Id = 27, EsUsuarioProduccion = true };

            Assert.Null(PermisosHelper.OperadorDe(sesion, cuenta, "Reportes"));

            PermisosHelper.RegistrarOperadorModulo(sesion, "Reportes", Persona());
            Assert.Equal(7, PermisosHelper.OperadorDe(sesion, cuenta, "Reportes")!.Id);
            // El de un modulo no vale para otro.
            Assert.Null(PermisosHelper.OperadorDe(sesion, cuenta, "Finanzas"));
        }

        [Fact]
        public void UsuarioNormalSigueSiendoElMismo()
        {
            var sesion = new SesionEnMemoria();
            var usuario = new Usuario { Id = 3 };

            Assert.Same(usuario, PermisosHelper.OperadorDe(sesion, usuario, "Reportes"));
        }

        [Theory]
        [InlineData("Reportes")]
        [InlineData("PuntosExpendio")]
        [InlineData("Elaborados")]
        public void ElOperadorCaducaAlSalirDelModulo(string modulo)
        {
            var sesion = new SesionEnMemoria();
            PermisosHelper.RegistrarOperadorModulo(sesion, modulo, Persona());

            PermisosHelper.LimpiarOperadorModuloSiSalioDelModulo(sesion, modulo);
            Assert.NotNull(PermisosHelper.ObtenerOperadorModulo(sesion, modulo));

            PermisosHelper.LimpiarOperadorModuloSiSalioDelModulo(sesion, "Home");
            Assert.Null(PermisosHelper.ObtenerOperadorModulo(sesion, modulo));
        }
    }
}
