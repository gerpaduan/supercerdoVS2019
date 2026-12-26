// Subida del historial de pesadas de la balanza (2026-12-26, ver docs/DECISIONS.md "Historial de pesadas"). El POS le pide al
// agente las que faltan y las manda aca; con la respuesta le avisa al agente cuales ya estan guardadas.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using WebCore.Helpers;
using WebCore.Models.DTO;

namespace WebCore.Controllers
{
    public partial class VentasController
    {
        // ok=true (ids): esas ya se pueden dar por entregadas, incluidas las repetidas y las que no son validas.
        // ok=false o error: el navegador reintenta en la proxima vuelta.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RegistrarPesadas([FromBody] RegistrarPesadasRequest request)
        {
            try
            {
                var user = _usuarioActual;
                if (user == null || user.IdSucursal <= 0 || !PesadasSettings.Disponible(_empresa))
                    return Json(new { ok = false, deshabilitado = true });
                if (request == null || request.Instalacion == Guid.Empty || request.Ahora == default)
                    return Json(new { ok = false, msg = "Faltan datos del agente de balanza." });

                var recibidas = (request.Pesadas ?? new List<PesadaDto>()).Where(p => p != null)
                    .Take(Negocio.PesadaBalanza.MaximoPorEnvio).ToList();
                var pesadas = recibidas.Select(p => new Entidades.PesadaBalanza
                {
                    Codigo = p.Id,
                    Instalacion = request.Instalacion,
                    Equipo = request.Equipo ?? "",
                    Marca = p.Marca ?? "",
                    Numero = p.Numero,
                    ConPantalla = p.ConPantalla,
                    IdSucursal = p.IdSucursal,
                    IdOperador = p.IdUsuario > 0 ? p.IdUsuario : null,
                    Pantalla = p.Pantalla,
                    Productos = (p.Productos ?? new List<long>()).Select(c => new Entidades.ProductoPesada { Codigo = c }).ToList(),
                    Desde = DateTime.SpecifyKind(p.Desde, DateTimeKind.Unspecified),
                    Hasta = DateTime.SpecifyKind(p.Hasta, DateTimeKind.Unspecified),
                    Peso = p.Peso,
                    Tramos = p.Tramos ?? new List<decimal>()
                }).ToList();

                WebCore.Infrastructure.NegocioFactory.CrearPesadaBalanza(_empresa).Registrar(
                    pesadas, DateTime.SpecifyKind(request.Ahora, DateTimeKind.Unspecified), user.IdSucursal, PesadasSettings.DiasRetencion);
                return Json(new { ok = true, ids = recibidas.Select(p => p.Id) });
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("RegistrarPesadas: " + ex);
                Response.StatusCode = 500;
                return Json(new { ok = false, msg = "No se pudieron guardar las pesadas." });
            }
        }
    }
}
