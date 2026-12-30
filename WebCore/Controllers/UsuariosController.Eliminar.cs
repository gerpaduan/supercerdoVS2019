// Eliminar y desactivar un usuario desde el listado o la ficha (docs/DECISIONS.md, 2026-12-30 "Eliminar usuario"). Solo Postgres y solo
// administradores. Las reglas viven en Negocio.EliminacionUsuario; el dialogo, en Views/Usuarios/_EliminarUsuario.cshtml.
using System;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace WebCore.Controllers
{
    public partial class UsuariosController
    {
        // Muestra "Eliminar usuario" en el listado y en la ficha.
        private bool PuedeEliminarUsuarios() =>
            WebCore.Infrastructure.NegocioFactory.UsarPostgres && _usuarioActual != null && _usuarioActual.Admin;

        // Busca que tiene el usuario a su nombre. Se llama al tocar "Eliminar usuario" y no al abrir el listado: recorre todas las tablas.
        [HttpGet]
        public IActionResult RevisarEliminar(int id)
        {
            var eliminacion = WebCore.Infrastructure.NegocioFactory.CrearEliminacionUsuario(_empresa);
            if (eliminacion == null) return NotFound();

            try
            {
                var usuario = ObtenerUsuarioSeguro(id);
                var revision = eliminacion.Revisar(usuario, _usuarioActual);
                return Json(new
                {
                    estado = revision.Estado,
                    motivo = revision.Motivo,
                    activo = usuario != null && usuario.Activo,
                    registros = revision.Registros.Select(r => new { texto = r.Descripcion, cantidad = r.Cantidad }),
                    pendientes = revision.Pendientes.Select(p => new { texto = TextoPendiente(p), venta = p.Modulo.Length == 0 }),
                    accesos = revision.CantAccesos
                });
            }
            catch (Exception ex)
            {
                LoggerUsuarios().LogError(ex, "No se pudo revisar si el usuario {IdUsuario} se puede eliminar.", id);
                return StatusCode(500);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Eliminar(int id)
        {
            var eliminacion = WebCore.Infrastructure.NegocioFactory.CrearEliminacionUsuario(_empresa);
            if (eliminacion == null) return NotFound();

            var usuario = ObtenerUsuarioSeguro(id);
            string motivo;
            try
            {
                motivo = eliminacion.Eliminar(usuario, _usuarioActual, WebCore.Helpers.ClientIp.Obtener(HttpContext));
            }
            catch (Exception ex)
            {
                LoggerUsuarios().LogError(ex, "No se pudo eliminar el usuario {IdUsuario}.", id);
                Avisar("error", "No se pudo eliminar el usuario. Si el problema sigue, avisá a soporte.");
                return RedirectToAction("Index");
            }

            if (motivo.Length > 0)
                Avisar("warning", motivo);
            else
                Avisar("success", "Se eliminó el usuario " + (usuario?.Nombre ?? "") + ".");
            return RedirectToAction("Index");
        }

        // La salida para quien no se puede eliminar: deja de ingresar y sus registros quedan como estan. Solo se ofrece desde el
        // dialogo de eliminar, por eso pide lo mismo; volver a activarlo se hace en la ficha.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Desactivar(int id, bool desdeFicha = false)
        {
            if (!WebCore.Infrastructure.NegocioFactory.UsarPostgres) return NotFound();

            var usuario = ObtenerUsuarioSeguro(id);
            string motivo = Negocio.EliminacionUsuario.MotivoNoPermitido(usuario, _usuarioActual);
            if (usuario == null || motivo.Length > 0)
            {
                Avisar("warning", motivo.Replace("eliminar", "desactivar"));
                return RedirectToAction("Index");
            }

            usuario.Activo = false;
            _oUsuarioN.addOrEditUser(usuario);
            RegistrarEventoAuditoria(usuario, "Usuario desactivado por administrador (" + (_usuarioActual.User ?? "") + ")");

            Avisar("success", usuario.Nombre + " quedó inactivo. Lo encontrás en el filtro «Inactivos».");
            return desdeFicha ? RedirectToAction("Asistente", new { id = usuario.Id }) : RedirectToAction("Index");
        }

        private static string TextoPendiente(Entidades.BorradoresDeUsuario pendiente)
        {
            string que = pendiente.Modulo switch
            {
                "" => pendiente.Cantidad == 1 ? "venta" : "ventas",
                Entidades.BorradorGenerico.ModuloCompra => "de Compras",
                Entidades.BorradorGenerico.ModuloStock => "de Stock",
                Entidades.BorradorGenerico.ModuloMovimiento => "de Movimientos",
                Entidades.BorradorGenerico.ModuloEmbutidoCarga or Entidades.BorradorGenerico.ModuloEmbutidoRapido => "de Elaborados",
                Entidades.BorradorGenerico.ModuloPedidoStock => "de Pedidos",
                _ => ""
            };
            string cosa = pendiente.Modulo.Length == 0 ? que : ((pendiente.Cantidad == 1 ? "carga " : "cargas ") + que).Trim();
            return pendiente.Cantidad + " " + cosa + " sin guardar (la última, del " + pendiente.Ultimo.ToString("dd/MM/yyyy") + ")";
        }

        private void Avisar(string tipo, string mensaje)
        {
            TempData["AlertType"] = tipo;
            TempData["AlertTitle"] = "Usuarios";
            TempData["AlertMsg"] = mensaje;
        }

        private ILogger<UsuariosController> LoggerUsuarios() =>
            HttpContext.RequestServices.GetRequiredService<ILogger<UsuariosController>>();
    }
}
