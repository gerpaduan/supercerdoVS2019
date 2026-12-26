// Une las lineas de una venta con las pesadas de la balanza de donde salieron (2026-12-26, ver docs/DECISIONS.md "Historial de
// pesadas"). Lo usan todos los caminos que guardan una venta: finalizar, modificar, cobro con Point y venta sin conexion. Va
// DESPUES de guardar la venta y es mejor esfuerzo: si falla se registra en el log y la venta queda bien.
using System;
using System.Collections.Generic;
using System.Linq;
using Utilidades;
using WebCore.Helpers;
using WebCore.Infrastructure;
using WebCore.Models.DTO;

namespace WebCore.Services
{
    public static class PesadasVentaService
    {
        public static void Registrar(IEmpresaContext empresa, int idVenta, IEnumerable<LineaVentaDto>? lineas)
        {
            Registrar(empresa, idVenta, (lineas ?? Enumerable.Empty<LineaVentaDto>()).Where(l => l != null)
                .Select(l => Enlace(l.IdPesada, l.Codigo, (decimal)l.CantKg, l.Estado, l.IndexAnulado)));
        }

        public static void Registrar(IEmpresaContext empresa, int idVenta, IEnumerable<LineaVentaOfflineDto>? lineas)
        {
            Registrar(empresa, idVenta, (lineas ?? Enumerable.Empty<LineaVentaOfflineDto>()).Where(l => l != null)
                .Select(l => Enlace(l.IdPesada, l.Codigo, l.CantKg, l.Estado, l.IndexAnulado)));
        }

        // Pesada de cada linea de una venta guardada, por IdLineaVenta, para reabrirla en el POS sin perder el enlace.
        public static Dictionary<int, Guid> DeLineas(IEmpresaContext empresa, int idVenta, IEnumerable<Entidades.LineaVenta> lineas)
        {
            if (!PesadasSettings.Disponible(empresa)) return new Dictionary<int, Guid>();
            try
            {
                return Negocio.PesadaBalanza.EmparejarLineas(
                    NegocioFactory.CrearPesadaBalanza(empresa).ListarDeVenta(idVenta),
                    lineas.Where(l => l.PesoBalanza && l.Corte != null).Select(l => new KeyValuePair<int, Entidades.PesadaVenta>(
                        l.IdLineaVenta, new Entidades.PesadaVenta { Codigo = l.Corte.codigo, Kg = Math.Abs((decimal)l.CantKg) })));
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Pesadas: no se pudieron leer las de la venta #" + idVenta + ": " + ex.Message);
                return new Dictionary<int, Guid>();
            }
        }

        // null si la linea no salio de una pesada. El codigo llega como texto: uno mal formado no puede frenar la venta.
        private static Entidades.PesadaVenta? Enlace(string? idPesada, long codigo, decimal kg, int estado, int indexAnulado)
        {
            if (!Guid.TryParse(idPesada, out Guid pesada)) return null;
            return new Entidades.PesadaVenta
            {
                CodigoPesada = pesada,
                Codigo = codigo,
                Kg = Math.Round(kg, 3, MidpointRounding.AwayFromZero),
                Anulada = Entidades.LineaVenta.esAnulado(estado) || indexAnulado >= 0
            };
        }

        private static void Registrar(IEmpresaContext empresa, int idVenta, IEnumerable<Entidades.PesadaVenta?> enlaces)
        {
            try
            {
                var lista = enlaces.Where(e => e != null).Select(e => e!).ToList();
                if (lista.Count > 0 && PesadasSettings.Disponible(empresa))
                    NegocioFactory.CrearPesadaBalanza(empresa).RegistrarVenta(idVenta, lista);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Pesadas: no se pudo anotar la venta #" + idVenta + ": " + ex.Message);
            }
        }
    }
}
