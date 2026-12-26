// «Qué dicen las pesadas» en Analizar faltantes: reparte las pesadas de la balanza de un período según cuánto tienen que ver con
// el producto que faltó. Puro: sin base de datos, con tests en WebCore.Tests/PesadaBalanzaTests.cs. Reglas y porqués:
// docs/DECISIONS.md (2026-12-26, "Historial de pesadas").
//
// Sintaxis a propósito conservadora (C# 7.3): Negocio también compila para net472.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;

namespace Negocio
{
    public static class AnalisisFaltantePesadas
    {
        // Lo que puede pasar entre que se pesa y se guarda la venta.
        public const int HorasPreviasVenta = 2;

        // codigosDelFaltante: códigos de producto que cuentan como el que faltó. Las pesadas de Stock, Movimientos, Elaborados y
        // Expendios no participan. Cada grupo queda ordenado por hora, salvo Posibles, que va del peso más parecido al menos.
        public static PesadasFaltanteVm Agrupar(IEnumerable<Entidades.PesadaBalanza> pesadas, ICollection<long> codigosDelFaltante,
            ProductoAnalisisVm faltante, double cantidad, AnalisisFaltanteParametros p)
        {
            var grupos = new PesadasFaltanteVm();
            double margen = p.MargenPara(true);
            foreach (var pesada in pesadas.Where(x => PesadaBalanza.DeberiaVenderse(x.Pantalla)).OrderBy(x => x.Desde))
            {
                var cobradas = pesada.Ventas.Where(v => !v.Anulada).ToList();
                // Lo que se sabe de qué era: lo que hubo en pantalla y con qué código se había cargado si después se quitó.
                bool hayProducto = pesada.Productos.Count > 0 || pesada.Ventas.Count > cobradas.Count;
                bool eraFaltante = pesada.Productos.Any(x => codigosDelFaltante.Contains(x.Codigo))
                    || pesada.Ventas.Any(v => v.Anulada && codigosDelFaltante.Contains(v.Codigo));

                if (cobradas.Any(v => codigosDelFaltante.Contains(v.Codigo)))
                {
                    decimal deMenos = PesadaBalanza.KgDeMenos(pesada);
                    if (deMenos > 0) grupos.DeMenos.Add(new PesadaFaltanteVm { Pesada = pesada, Kg = deMenos });
                }
                else if (cobradas.Count > 0)
                {
                    if (eraFaltante) grupos.OtroCodigo.Add(new PesadaFaltanteVm { Pesada = pesada, Kg = cobradas.Sum(v => v.Kg) });
                }
                else if (eraFaltante)
                {
                    grupos.SinVender.Add(new PesadaFaltanteVm { Pesada = pesada, Kg = pesada.Peso });
                }
                else if (!hayProducto)
                {
                    double kg = (double)pesada.Peso;
                    int piezas;
                    AnalisisFaltanteCalculador.EncajaEnPiezas(kg, faltante.Promedio, p.DesvioPorcPromedio, p.MaxPiezas, out piezas);
                    bool parecida = AnalisisFaltanteCalculador.Encaja(kg, cantidad, margen, p.ProporcionMinima);
                    if (parecida || piezas > 0)
                        grupos.Posibles.Add(new PesadaFaltanteVm { Pesada = pesada, Kg = pesada.Peso, Piezas = parecida ? 0 : piezas });
                }
            }
            grupos.Posibles = grupos.Posibles.OrderBy(x => Math.Abs((double)x.Kg - cantidad)).ThenBy(x => x.Pesada.Desde).ToList();
            return grupos;
        }

        // Completa en cada línea sospechosa lo que marcó la balanza y si el producto que faltó estuvo en pantalla. La línea y su pesada
        // se unen por venta, código y kilos; cada enlace se usa una vez.
        public static void MarcarLineas(IEnumerable<LineaSospechosaVm> lineas, IEnumerable<Entidades.PesadaBalanza> pesadas, ICollection<long> codigosDelFaltante)
        {
            var enlaces = pesadas.SelectMany(p => p.Ventas.Where(v => !v.Anulada).Select(v => new { Pesada = p, Venta = v }))
                .GroupBy(x => x.Venta.IdVenta).ToDictionary(g => g.Key, g => g.ToList());
            // Una línea puede figurar en dos candidatos (stock repartido): se resuelve una sola vez.
            foreach (var grupo in lineas.GroupBy(l => l.Linea.IdLineaVenta))
            {
                var linea = grupo.First().Linea;
                if (!enlaces.TryGetValue(linea.IdVenta, out var deLaVenta)) continue;
                var enlace = deLaVenta.FirstOrDefault(x => x.Venta.Codigo == linea.Codigo && Math.Abs((double)x.Venta.Kg - linea.CantKg) < 0.002);
                if (enlace == null) continue;
                deLaVenta.Remove(enlace);
                foreach (var l in grupo)
                {
                    l.KgBalanza = enlace.Pesada.Peso;
                    l.FaltanteEnPantalla = enlace.Pesada.Productos.Any(x => codigosDelFaltante.Contains(x.Codigo));
                }
            }
        }
    }
}
