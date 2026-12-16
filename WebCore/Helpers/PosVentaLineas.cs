// Armado de las lineas de una venta del POS a partir de lo que manda el navegador. Extraido de VentasController
// (2026-12-15, etapa 3 de Mercado Pago Point) para que la venta cobrada con el Point se cree con EXACTAMENTE la misma
// logica aunque la cree el aviso de Mercado Pago sin la PC (sin HttpContext). Sin cambios de comportamiento.
using System;
using System.Collections.Generic;
using WebCore.Models.DTO;

namespace WebCore.Helpers
{
    public static class PosVentaLineas
    {
        // Tara valida de una linea pesada en balanza; fuera de rango = sin tara.
        public static decimal? TaraKgValida(decimal? taraKg)
        {
            if (!taraKg.HasValue || taraKg.Value <= 0m || taraKg.Value > Negocio.TaraBalanza.MaximoKg) return null;
            return Math.Round(taraKg.Value, 3, MidpointRounding.AwayFromZero);
        }

        // Una LineaVenta por linea del pedido. buscarCorte: codigo -> corte de la empresa (null si no existe).
        public static List<Entidades.LineaVenta> Construir(IEnumerable<LineaVentaDto> lineas, Func<long, Entidades.Corte> buscarCorte)
        {
            var lineasVenta = new List<Entidades.LineaVenta>();

            foreach (var l in lineas)
            {
                var linea = new Entidades.LineaVenta
                {
                    Corte = buscarCorte(l.Codigo),
                    KgsTotalCalculado = l.CantKg,
                    CantKg = l.CantKg,
                    PrecioKg = l.PrecioKg,
                    Bonificacion = l.Bonificacion,
                    Estado = l.Estado,
                    IndexAnulado = l.IndexAnulado,
                    PesoBalanza = l.Balanza,
                    // Solo con el peso leido de la balanza; el navegador no decide la tara de una linea tipeada.
                    TaraKg = l.Balanza ? TaraKgValida(l.TaraKg) : null,
                    IdExpendio = l.IdExpendio
                };

                lineasVenta.Add(linea);
            }

            return lineasVenta;
        }

        // Cada linea anulada sin su contrapartida (IndexAnulado == -1) recibe una linea negativa al final que la anula.
        public static void CompletarAnulaciones(List<Entidades.LineaVenta> lineasVenta)
        {
            var lineasAnuladas = new List<Entidades.LineaVenta>();
            int cantLineaParam = lineasVenta.Count;

            for (int index = 0; index < lineasVenta.Count; index++)
            {
                if (Entidades.LineaVenta.esAnulado(lineasVenta[index].Estado) && lineasVenta[index].IndexAnulado == -1)
                {
                    lineasVenta[index].Estado = 0;

                    var oLineaVenta = new Entidades.LineaVenta
                    {
                        Corte = lineasVenta[index].Corte,
                        Venta = lineasVenta[index].Venta,
                        CantKg = lineasVenta[index].CantKg * -1,
                        KgsTotalCalculado = lineasVenta[index].KgsTotalCalculado * -1,
                        KgsAjusteTarj = lineasVenta[index].KgsAjusteTarj * -1,
                        PrecioKg = lineasVenta[index].PrecioKg,
                        Estado = 1,
                        Bonificacion = lineasVenta[index].Bonificacion,
                        IndexAnulado = index,
                        IdExpendio = lineasVenta[index].IdExpendio
                    };

                    lineasVenta[index].IndexAnulado = cantLineaParam++;
                    lineasAnuladas.Add(oLineaVenta);
                }
            }

            for (int index = 0; index < lineasAnuladas.Count; index++)
                lineasVenta.Add(lineasAnuladas[index]);
        }
    }
}
