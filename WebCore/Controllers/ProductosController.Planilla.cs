// Edicion de productos en planilla (Productos > Mas > Edicion en planilla): todos los productos en una hoja, se edita libremente y se
// controla todo junto al guardar. Solo Postgres. Reglas en Negocio/ProductosPlanilla.cs; ver docs/DECISIONS.md (2026-12-24 (h)).
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using WebCore.Models;

namespace WebCore.Controllers
{
    public partial class ProductosController
    {
        private const string SinPermisoPlanilla = "No tenés permiso para la edición de productos en planilla.";

        private static readonly JsonSerializerOptions JsonPlanilla = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        private bool PuedeEditarEnPlanilla() =>
            WebCore.Infrastructure.NegocioFactory.UsarPostgres
            && _oUsuarioN.tienePermiso(_sesion.UsuarioActual, Entidades.Permisos.Producto.EditarEnPlanilla, DateTime.Today, -1);

        [HttpGet]
        public IActionResult Planilla()
        {
            if (!PuedeEditarEnPlanilla())
            {
                ViewBag.Seccion = "Productos - Edición en planilla";
                return View("~/Views/Shared/AccesoDenegado.cshtml");
            }

            var productos = WebCore.Infrastructure.NegocioFactory.CrearProductosPlanillaRepository(_empresa).Listar();
            return View(new ProductosPlanillaVm
            {
                Productos = productos.Where(Negocio.ProductosPlanilla.SeEdita).Select(ProductoPlanillaVm.Desde).ToList(),
                // Codigos que no se ven en la hoja pero que tampoco se pueden repetir (el generico del POS).
                CodigosReservados = productos.Where(p => p.Codigo >= 1 && !Negocio.ProductosPlanilla.SeEdita(p))
                    .ToDictionary(p => p.Codigo.ToString(CultureInfo.InvariantCulture), p => p.Nombre),
                Tipos = ObtenerListaTipos().Select(t => t.Value).ToList(),
                Marcas = ObtenerListaMarcas().Select(m => new OpcionPlanillaVm { Id = ToInt(m.Value), Texto = m.Text }).ToList(),
                Alicuotas = ObtenerAlicuotasPlanilla(),
                LargoMaximoNombre = Negocio.ProductosPlanilla.LargoMaximoNombre
            });
        }

        // Guarda todo o nada. Los cambios viajan como JSON en un campo del formulario (sin el tope de elementos del model binder), igual
        // que en la reasignacion de tipos. Si otra persona modifico alguno, devuelve tambien como quedaron para que la hoja se ponga al dia.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult GuardarPlanilla(string cambiosJson)
        {
            if (!PuedeEditarEnPlanilla())
                return Json(new { ok = false, mensaje = SinPermisoPlanilla });

            List<CambioPlanillaVm>? recibidos;
            try
            {
                recibidos = JsonSerializer.Deserialize<List<CambioPlanillaVm>>(cambiosJson ?? "", JsonPlanilla);
            }
            catch (JsonException ex)
            {
                System.Diagnostics.Trace.TraceError("Planilla de productos - JSON de cambios invalido: {0}", ex);
                return Json(new { ok = false, mensaje = "No se guardó nada: los cambios llegaron incompletos. Recargá la planilla y volvé a intentar." });
            }

            if (recibidos == null || recibidos.Count == 0 || recibidos.Any(c => c == null))
                return Json(new { ok = false, mensaje = "No hay cambios para guardar." });

            var errores = new List<Entidades.ErrorPlanilla>();
            var cambios = recibidos.Select(c => c.ACambio(errores)).ToList();
            var repositorio = WebCore.Infrastructure.NegocioFactory.CrearProductosPlanillaRepository(_empresa);

            if (errores.Count == 0)
            {
                var opciones = new Entidades.OpcionesPlanilla
                {
                    Tipos = ObtenerListaTipos().Select(t => t.Value).ToList(),
                    Marcas = ObtenerListaMarcas().Select(m => ToInt(m.Value)).ToHashSet(),
                    Alicuotas = ObtenerAlicuotasPlanilla().ToDictionary(a => a.Id, a => (decimal)ParseAlicuotaDesdeTextoIva(a.Texto))
                };
                int? idUsuario = _sesion.UsuarioActual != null && _sesion.UsuarioActual.Id > 0 ? _sesion.UsuarioActual.Id : (int?)null;
                errores = repositorio.Guardar(cambios, actuales => Negocio.ProductosPlanilla.Validar(actuales, cambios, opciones), idUsuario);
            }

            bool conflicto = errores.Any(e => e.Conflicto);
            var ids = cambios.Select(c => c.IdCorte).ToHashSet();
            // Guardado o con choque: la hoja necesita los datos y la version que quedaron en la base.
            var actualizados = errores.Count == 0 || conflicto
                ? repositorio.Listar().Where(p => ids.Contains(p.IdCorte)).Select(ProductoPlanillaVm.Desde).ToList()
                : new List<ProductoPlanillaVm>();

            return Json(new
            {
                ok = errores.Count == 0,
                conflicto,
                errores = errores.Select(e => new { id = e.IdCorte, campo = e.Campo, mensaje = e.Mensaje }),
                productos = actualizados
            });
        }

        private List<OpcionPlanillaVm> ObtenerAlicuotasPlanilla()
        {
            DataTable alicuotas = _oCorteN.obtenerAlicuotasIva(false) ?? new DataTable();
            return alicuotas.AsEnumerable().Select(r => new OpcionPlanillaVm { Id = ToInt(r["idIva"]), Texto = ToStr(r["iva"]) }).ToList();
        }
    }
}
