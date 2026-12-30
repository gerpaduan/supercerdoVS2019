// Alta de usuarios (docs/DECISIONS.md 2026-12-30 "El usuario se crea en el paso 1"): lo que no se puede probar sin base de datos se
// revisa sobre el codigo, para que nadie lo saque sin darse cuenta.
using System;
using System.IO;

namespace WebCore.Tests
{
    public class AltaUsuarioTests
    {
        // Sin la empresa, el usuario nuevo quedaba guardado en San Lorenzo pero no aparecia en el listado.
        [Fact]
        public void EnSqlServer_ElAltaMandaLaEmpresa()
        {
            Assert.Contains("p.Add(\"@idEmpresa\"", Bloque("Datos/Usuario.cs", "public void addOrEditUser(", "public void setSucursalUsuario("));
        }

        [Fact]
        public void ElPaso1_CreaElUsuarioSinPermisos()
        {
            Assert.Contains("sinPermisosIniciales: true", Bloque("WebCore/Controllers/UsuariosController.cs", "public IActionResult CrearDesdeAsistente(", "public IActionResult PermisosParaCopiar("));
        }

        // En San Martin y San Lorenzo existe el usuario 0: el alta no puede arrancar con los permisos de ese usuario.
        [Fact]
        public void UnUsuarioNuevo_NoHeredaLosPermisosDelUsuarioCero()
        {
            string bloque = Bloque("WebCore/Controllers/UsuariosController.cs", "private List<PermisosUsuarios> FilasDePermisosUnicas(", "private List<string> SectoresDeLaEmpresa(");
            Assert.Contains("if (idUsuario <= 0)", bloque);
            Assert.Contains("fila.DiasPermitidosVer = -1;", bloque);
        }

        [Fact]
        public void ElNombreRepetido_SeAvisaEnElPaso1AunqueSeaDeOtraEmpresa()
        {
            Assert.Contains("_oUsuarioN.existeUsuario(model.Usuario, model.Id)", File.ReadAllText(Path.Combine(RaizRepo(), "WebCore/Controllers/UsuariosController.cs")));
        }

        private static string Bloque(string archivo, string desde, string hasta)
        {
            string codigo = File.ReadAllText(Path.Combine(RaizRepo(), archivo));
            int inicio = codigo.IndexOf(desde, StringComparison.Ordinal);
            Assert.True(inicio >= 0, "No se encontró " + desde);
            int fin = codigo.IndexOf(hasta, inicio, StringComparison.Ordinal);
            Assert.True(fin > inicio, "No se encontró " + hasta);
            return codigo.Substring(inicio, fin - inicio);
        }

        private static string RaizRepo()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "WebCore", "Controllers"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir!.FullName;
        }
    }
}
