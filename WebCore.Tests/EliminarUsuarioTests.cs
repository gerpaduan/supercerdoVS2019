// "Eliminar usuario" (docs/DECISIONS.md 2026-12-30): protecciones que no se ven en las reglas de Negocio y que nadie deberia sacar
// sin darse cuenta. Se revisan sobre el codigo.
using System;
using System.IO;

namespace WebCore.Tests
{
    public class EliminarUsuarioTests
    {
        // Una tabla nueva que guarde un usuario tiene que quedar controlada sola: las columnas se buscan en el catalogo de la base.
        [Fact]
        public void LasColumnasDeUsuario_SalenDelCatalogo()
        {
            string codigo = Leer("DatosPostgres/EliminacionUsuarioPg.cs");
            Assert.Contains("'(usuario|operador|vendedor|autorizador|por$)'", codigo);
            Assert.Contains("btrim(usuarioinicio) = @id::text", codigo);
        }

        // Se revisa de nuevo adentro de la transaccion y antes del primer borrado.
        [Fact]
        public void AntesDeBorrar_SeVuelveARevisar()
        {
            string codigo = Leer("DatosPostgres/EliminacionUsuarioPg.cs");
            int eliminar = codigo.IndexOf("public bool Eliminar(", StringComparison.Ordinal);
            int revisar = codigo.IndexOf("Revisar(cn, tx, idUsuario)", eliminar, StringComparison.Ordinal);
            int borrar = codigo.IndexOf("DELETE FROM", eliminar, StringComparison.Ordinal);
            Assert.True(eliminar >= 0 && revisar > eliminar && borrar > revisar);
        }

        [Fact]
        public void EliminarYDesactivar_SonPostConToken()
        {
            string codigo = Leer("WebCore/Controllers/UsuariosController.Eliminar.cs");
            foreach (string accion in new[] { "public IActionResult Eliminar(int id)", "public IActionResult Desactivar(int id" })
                Assert.Matches(@"\[HttpPost\]\s+\[ValidateAntiForgeryToken\]\s+" + System.Text.RegularExpressions.Regex.Escape(accion), codigo);
        }

        // Los accesos de un usuario eliminado se siguen viendo en la auditoria.
        [Fact]
        public void LaAuditoriaDeAccesos_IncluyeUsuariosEliminados()
        {
            string codigo = Leer("DatosPostgres/UsuarioPg.cs");
            Assert.Contains("LEFT JOIN usuarios u ON u.id = l.idusuario", codigo);
            Assert.Contains("u.id IS NULL AND s.idempresa = @idEmpresa", codigo);
        }

        private static string Leer(string archivo)
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "WebCore", "Controllers"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return File.ReadAllText(Path.Combine(dir!.FullName, archivo));
        }
    }
}
