// Control de stock provisorio: compara lo pesado en un registro «Control Stock» con el stock teórico desde el último cierre
// hasta la fecha del control (Corte.CierreStockWeb, la misma cuenta que Reportes → Stock Retroactivo) y arma el Ajuste Stock
// con las diferencias que elige el administrador. El control en sí no mueve stock. Reglas: docs/DECISIONS.md (2026-12-24 (c)).
//
// Sintaxis a propósito conservadora (C# 7.3): Negocio también compila para net472.
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Contratos;
using Entidades;

namespace Negocio
{
    // Rechazo con un mensaje pensado para el usuario (el controller lo muestra tal cual).
    public class ControlStockException : Exception
    {
        public ControlStockException(string mensaje) : base(mensaje) { }
    }

    public class ControlStock
    {
        // Decimales con los que se maneja el stock.
        private const int Decimales = 3;
        // Un control es de un solo día. Se tolera el que cruza la medianoche si todo se pesó dentro de estas horas.
        private const double HorasMaximasCruzandoMedianoche = 6;

        private readonly Corte _corteN;
        private readonly IControlStockRepository _repo;

        public ControlStock(Corte corteN, IControlStockRepository repo)
        {
            if (corteN == null) throw new ArgumentNullException(nameof(corteN));
            if (repo == null) throw new ArgumentNullException(nameof(repo));
            _corteN = corteN;
            _repo = repo;
        }

        // Fecha del cierre contra el que se compara; el controller la necesita antes para el permiso por fecha.
        public DateTime? UltimoCierre(int idSucursal, DateTime hasta)
        {
            return _repo.ObtenerUltimoCierreAntesDe(idSucursal, hasta);
        }

        // idControl > 0: si ese control ya tiene su ajuste, sus kilos se descuentan del teórico (el ajuste lleva la fecha del
        // control y ya está sumado): si no, un control ajustado mostraría todo «Coincide».
        public ControlStockResultadoVm Verificar(int idSucursal, DateTime cierre, DateTime hasta, ICollection<ControlStockLineaVm> lineas, int idControl)
        {
            if (idSucursal <= 0) throw new ControlStockException("Elegí una sucursal.");
            if (hasta <= cierre) throw new ControlStockException("La fecha del control tiene que ser posterior al último cierre.");
            if (lineas == null || lineas.Count == 0) throw new ControlStockException("Cargá al menos un producto para comparar.");

            var mapa = _repo.ObtenerMapaCorteStock(idSucursal, lineas.Select(l => l.IdCorte).Distinct().ToList());
            var teorico = LeerTeorico(_corteN.CierreStockWeb("", idSucursal, cierre, hasta, "", 0, 0));
            if (idControl > 0) DescontarAjustePropio(teorico, _repo.ObtenerKilosAjustados(idControl));

            var resultado = Comparar(lineas, mapa, teorico);
            resultado.FechaCierre = cierre;
            resultado.Hasta = hasta;
            return resultado;
        }

        // Comparación de un control ya guardado. FechaCierre = null y sin filas si la sucursal no tiene un cierre anterior.
        public ControlStockResultadoVm VerificarGuardado(Entidades.Compra control, IEnumerable<CortePorCompra> lineas)
        {
            var cierre = UltimoCierre(control.Sucursal.IdSucursal, control.FechaCompra);
            if (cierre == null) return new ControlStockResultadoVm { Hasta = control.FechaCompra };

            return Verificar(control.Sucursal.IdSucursal, cierre.Value, control.FechaCompra, ALineas(lineas), control.IdCompra);
        }

        // Deja en el control cuánto faltó y cuánto sobró, para el listado. Se recalcula cada vez que se guarda el control.
        public void ActualizarResumen(Entidades.Compra control, IEnumerable<CortePorCompra> lineas)
        {
            var resultado = VerificarGuardado(control, lineas);
            bool comparado = resultado.FechaCierre != null;
            _repo.GuardarResumen(control.IdCompra, resultado.FechaCierre,
                comparado ? -resultado.Filas.Where(f => f.Diferencia < 0).Sum(f => f.Diferencia) : (decimal?)null,
                comparado ? resultado.Filas.Where(f => f.Diferencia > 0).Sum(f => f.Diferencia) : (decimal?)null);
        }

        public List<ControlStockResumenVm> Resumenes(ICollection<int> ids)
        {
            return ids == null || ids.Count == 0 ? new List<ControlStockResumenVm>() : _repo.ObtenerResumenes(ids);
        }

        // Crea el Ajuste Stock de un control guardado con los productos elegidos. Las diferencias se recalculan acá: lo que manda
        // la pantalla solo dice qué se ajusta y con cuánto. Lleva la fecha del control, porque la diferencia es a ese momento.
        // Quién puede hacerlo lo decide el controller (solo administradores).
        public int GenerarAjuste(Entidades.Compra control, IEnumerable<CortePorCompra> lineasControl, ICollection<ControlStockAjusteItemVm> items,
            string observaciones, Entidades.Persona proveedor, Entidades.Usuario usuario)
        {
            var resultado = VerificarGuardado(control, lineasControl);
            if (resultado.FechaCierre == null)
                throw new ControlStockException("La sucursal no tiene un cierre de stock anterior al control: no hay contra qué comparar.");

            var ajuste = new Entidades.Compra
            {
                TipoCompra = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.AjusteStock),
                FechaCompra = control.FechaCompra,
                Sucursal = control.Sucursal,
                Proveedor = proveedor,
                NroRemito = "",
                Estado = "",
                Observaciones = (observaciones ?? "").Trim(),
                IdPesajeAjustado = control.IdCompra,
                EnCtaCte = false,
                CreadoPor = usuario
            };

            int idAjuste = _repo.CrearAjuste(control.IdCompra, ajuste, ArmarLineasAjuste(resultado, items, ajuste, DateTime.Now));
            if (idAjuste <= 0)
                throw new ControlStockException("El control ya tiene un ajuste generado o fue eliminado. Volvé a abrirlo.");
            return idAjuste;
        }

        // Regla pura (con tests). Una línea por producto elegido; si la cantidad no es la calculada queda la constancia de quién
        // la cambió y cuándo. Se rechaza si la diferencia ya no es la que se vio en pantalla (cambió el stock o el control).
        public static List<CortePorCompra> ArmarLineasAjuste(ControlStockResultadoVm resultado, ICollection<ControlStockAjusteItemVm> items,
            Entidades.Compra ajuste, DateTime ahora)
        {
            if (items == null || items.Count == 0)
                throw new ControlStockException("Elegí al menos un producto para ajustar.");
            if (items.Select(i => i.IdCorte).Distinct().Count() != items.Count)
                throw new ControlStockException("Hay un producto repetido en el ajuste.");

            var filas = resultado.Filas.ToDictionary(f => f.IdCorte);
            var lineas = new List<CortePorCompra>();
            foreach (var item in items)
            {
                ControlStockFilaVm fila;
                if (!filas.TryGetValue(item.IdCorte, out fila) || fila.Diferencia == 0 || fila.Diferencia != Redondear(item.Calculado))
                    throw new ControlStockException("Las diferencias cambiaron desde que se abrió la ventana. Volvé a abrirla para verlas actualizadas.");

                decimal cantidad = Redondear(item.Cantidad);
                if (cantidad == 0)
                    throw new ControlStockException("El ajuste de " + fila.Producto + " no puede ser cero. Si no querés ajustarlo, quitalo de la lista.");

                bool aMano = cantidad != fila.Diferencia;
                lineas.Add(new CortePorCompra
                {
                    Compra = ajuste,
                    Corte = new Entidades.Corte { IdCorte = fila.IdCorte },
                    Sucursal = ajuste.Sucursal,
                    CantKgs = (float)cantidad,
                    CantCalculada = fila.Diferencia,
                    IdModificadoPor = aMano ? ajuste.CreadoPor.Id : (int?)null,
                    ModificadoFecha = aMano ? ahora : (DateTime?)null,
                    Creado = ahora,
                    CreadoPor = ajuste.CreadoPor
                });
            }
            return lineas;
        }

        // Regla pura (con tests). Al modificar desde Stock un ajuste que salió de un control, sus líneas se borran y se vuelven a
        // grabar: acá se les devuelve la constancia. Cantidad cambiada = modificada ahora por `usuario`; vuelta a la calculada =
        // sin modificación; producto agregado = modificado a mano sin cantidad calculada.
        public static void ConservarConstancia(IEnumerable<CortePorCompra> anteriores, IEnumerable<CortePorCompra> nuevas,
            Entidades.Usuario usuario, DateTime ahora)
        {
            var pendientes = anteriores.Where(l => l.CantCalculada != null || l.ModificadoFecha != null).ToList();
            foreach (var linea in nuevas)
            {
                decimal cantidad = Redondear((decimal)linea.CantKgs);
                var previa = pendientes.FirstOrDefault(p => p.Corte.IdCorte == linea.Corte.IdCorte && Redondear((decimal)p.CantKgs) == cantidad)
                    ?? pendientes.FirstOrDefault(p => p.Corte.IdCorte == linea.Corte.IdCorte);
                if (previa != null) pendientes.Remove(previa);

                linea.CantCalculada = previa != null ? previa.CantCalculada : null;
                if (previa != null && Redondear((decimal)previa.CantKgs) == cantidad)
                {
                    linea.IdModificadoPor = previa.IdModificadoPor;
                    linea.ModificadoFecha = previa.ModificadoFecha;
                }
                else if (linea.CantCalculada != cantidad)
                {
                    linea.IdModificadoPor = usuario.Id;
                    linea.ModificadoFecha = ahora;
                }
            }
        }

        // Regla pura (con tests). Un control no puede juntar cargas de días distintos: con una sola fecha, lo vendido en el medio
        // aparecería como faltante. No mira la fecha del control: se puede pasar hoy lo que se anotó ayer en papel.
        public static bool MezclaDias(IEnumerable<DateTime> cargas)
        {
            var fechas = cargas.ToList();
            if (fechas.Count == 0) return false;
            DateTime primera = fechas.Min(), ultima = fechas.Max();
            return primera.Date != ultima.Date && (ultima - primera).TotalHours > HorasMaximasCruzandoMedianoche;
        }

        // Regla pura (con tests). Cada producto pesado se lleva al producto que tiene el stock (mapa) y se suma; después se
        // compara con el teórico. Solo salen los productos pesados: lo que no se cargó no se controla. Un pesado en cero
        // también cuenta (se controló y no había).
        public static ControlStockResultadoVm Comparar(IEnumerable<ControlStockLineaVm> lineas,
            IEnumerable<MapaCorteStockVm> mapa, IEnumerable<StockTeoricoVm> teorico)
        {
            var resultado = new ControlStockResultadoVm();
            var teoricoPorCorte = teorico.GroupBy(t => t.IdCorte).ToDictionary(g => g.Key, g => g.First());
            var mapaPorOrigen = mapa.ToLookup(m => m.IdCorteOrigen);
            var filas = new Dictionary<int, ControlStockFilaVm>();

            foreach (var pesado in lineas.GroupBy(l => l.IdCorte))
            {
                decimal cantidad = pesado.Sum(l => l.Cantidad);
                bool comparado = false;

                foreach (var destino in mapaPorOrigen[pesado.Key])
                {
                    StockTeoricoVm stock;
                    if (!teoricoPorCorte.TryGetValue(destino.IdCorteStock, out stock)) continue;
                    comparado = true;

                    ControlStockFilaVm fila;
                    if (!filas.TryGetValue(stock.IdCorte, out fila))
                    {
                        fila = new ControlStockFilaVm { IdCorte = stock.IdCorte, Codigo = stock.Codigo, Producto = stock.Producto, Teorico = Redondear(stock.Teorico) };
                        filas.Add(stock.IdCorte, fila);
                    }

                    fila.Pesado += cantidad * destino.Factor;
                    if (!fila.Origenes.Contains(pesado.Key)) fila.Origenes.Add(pesado.Key);
                }

                if (!comparado) resultado.SinComparar.Add(pesado.Key);
            }

            // Se redondea al final, cuando ya se sumaron todas las cargas.
            foreach (var fila in filas.Values)
            {
                fila.Pesado = Redondear(fila.Pesado);
                fila.Diferencia = fila.Pesado - fila.Teorico;
            }

            resultado.Filas = filas.Values.ToList();
            return resultado;
        }

        public static void DescontarAjustePropio(IEnumerable<StockTeoricoVm> teorico, IDictionary<int, decimal> kilosAjustados)
        {
            foreach (var stock in teorico)
            {
                decimal kilos;
                if (kilosAjustados.TryGetValue(stock.IdCorte, out kilos)) stock.Teorico -= kilos;
            }
        }

        private static List<ControlStockLineaVm> ALineas(IEnumerable<CortePorCompra> lineas)
        {
            // CantKgs es float: se redondea para no arrastrar su error a la comparación.
            return lineas.Select(l => new ControlStockLineaVm { IdCorte = l.Corte.IdCorte, Cantidad = Redondear((decimal)l.CantKgs) }).ToList();
        }

        private static decimal Redondear(decimal valor)
        {
            return Math.Round(valor, Decimales, MidpointRounding.AwayFromZero);
        }

        // DIF es el teórico sin restar ningún cierre. "Faltante" no sirve: resta un cierre que caiga en el minuto del control.
        private static List<StockTeoricoVm> LeerTeorico(DataTable tabla)
        {
            return tabla.Rows.Cast<DataRow>().Select(r => new StockTeoricoVm
            {
                IdCorte = Convert.ToInt32(r["idCorte"]),
                Codigo = Convert.ToString(r["Codigo"]),
                Producto = Convert.ToString(r["Corte"]),
                Teorico = Convert.ToDecimal(r["DIF"])
            }).ToList();
        }
    }
}
