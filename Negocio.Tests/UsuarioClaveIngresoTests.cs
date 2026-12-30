using System;
using System.Data;
using NegocioTests.Fakes;
using Utilidades;
using Xunit;

namespace NegocioTests
{
    // Con que clave se entra a la web: la cifrada manda cuando existe y, si no, vale la cargada sin cifrar.
    // Ver docs/DECISIONS.md 2026-12-30 "La clave cifrada manda". Sin base de datos: repositorio en memoria.
    public class UsuarioClaveIngresoTests
    {
        private const int IdUsuario = 26;
        private const string ClaveCargada = "Milagros-1";
        private const string ClaveNueva = "Otra-Clave-2";

        private static FakeUsuarioRepository CrearRepo(bool conClaveCifrada)
        {
            var tabla = new DataTable();
            foreach (var columna in new[] { "nombre", "usuario", "clave", "email", "passwordHash", "passwordSalt", "colorForm" })
                tabla.Columns.Add(columna, typeof(string));
            foreach (var columna in new[] { "id", "passwordHashIterations", "idSucursalUser", "idEmpresa" })
                tabla.Columns.Add(columna, typeof(int));
            foreach (var columna in new[] { "admin", "activo" })
                tabla.Columns.Add(columna, typeof(bool));

            var fila = tabla.NewRow();
            fila["id"] = IdUsuario;
            fila["nombre"] = "Milagros";
            fila["usuario"] = "milagros";
            fila["clave"] = ClaveCargada;
            fila["admin"] = false;
            fila["activo"] = true;
            fila["idEmpresa"] = 0; // sin empresa ni sucursal: el login no las busca y el test no necesita esos datos
            if (conClaveCifrada)
            {
                var hash = PasswordSecurity.HashPassword(ClaveCargada);
                fila["passwordHash"] = hash.Hash;
                fila["passwordSalt"] = hash.Salt;
                fila["passwordHashIterations"] = hash.Iterations;
            }
            tabla.Rows.Add(fila);
            return new FakeUsuarioRepository { Tabla = tabla };
        }

        // Una instancia nueva por intento, como en cada pedido web (Negocio.Usuario guarda la lista en memoria).
        private static Negocio.Usuario CrearNegocio(FakeUsuarioRepository repo)
        {
            return new Negocio.Usuario(repo, new EmpresaContextFake(1), null, new FakeSucursalRepository());
        }

        private static bool EntraEnLaWeb(FakeUsuarioRepository repo, string clave)
        {
            return CrearNegocio(repo).ValidarUsuarioWeb("milagros", clave) != null;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void LaClaveCargadaSigueSirviendo_TengaONoVersionCifrada(bool conClaveCifrada)
        {
            var repo = CrearRepo(conClaveCifrada);

            Assert.True(EntraEnLaWeb(repo, ClaveCargada));
            Assert.True(EntraEnLaWeb(repo, ClaveCargada)); // y tambien despues de cifrarse en el primer ingreso
            Assert.False(EntraEnLaWeb(repo, "cualquiera-9"));
            Assert.Equal(ClaveCargada, repo.Tabla.Rows[0]["clave"]); // la cargada no se borra
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AlCambiarLaClave_SoloSirveLaNueva(bool conClaveCifrada)
        {
            var repo = CrearRepo(conClaveCifrada);

            CrearNegocio(repo).ActualizarPasswordWebSeguro(IdUsuario, ClaveNueva);

            Assert.True(EntraEnLaWeb(repo, ClaveNueva));
            Assert.False(EntraEnLaWeb(repo, ClaveCargada));
            Assert.False(EntraEnLaWeb(repo, ClaveCargada.ToLowerInvariant()));
        }

        [Fact]
        public void PrimerIngresoEnMinusculas_CifraLaClaveCargadaYNoLoTecleado()
        {
            var repo = CrearRepo(conClaveCifrada: false);

            Assert.True(EntraEnLaWeb(repo, ClaveCargada.ToLowerInvariant()));

            Assert.Equal(1, repo.VecesCifroClave);
            Assert.True(EntraEnLaWeb(repo, ClaveCargada));
            // Desde que hay clave cifrada se distinguen mayusculas.
            Assert.False(EntraEnLaWeb(repo, ClaveCargada.ToLowerInvariant()));
        }

        [Fact]
        public void ClaveIncorrecta_NoCifraNada()
        {
            var repo = CrearRepo(conClaveCifrada: false);

            Assert.False(EntraEnLaWeb(repo, "cualquiera-9"));
            Assert.Equal(0, repo.VecesCifroClave);
        }

        // El programa de escritorio usa otra validacion y no cambia: sigue aceptando la cargada.
        [Fact]
        public void Escritorio_SigueAceptandoLaCargadaDespuesDelCambio()
        {
            var repo = CrearRepo(conClaveCifrada: true);

            CrearNegocio(repo).ActualizarPasswordWebSeguro(IdUsuario, ClaveNueva);

            Assert.NotNull(CrearNegocio(repo).validarUsuario("milagros", ClaveCargada, false));
            Assert.NotNull(CrearNegocio(repo).validarUsuario("milagros", ClaveNueva, false));
        }
    }
}
