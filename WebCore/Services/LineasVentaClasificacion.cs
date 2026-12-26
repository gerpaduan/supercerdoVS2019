// Clasifica las lineas de una venta para los filtros "Descuento / recargo" y "Anulaciones" de Ventas > Lineas
// (2026-11-27, ver docs/DECISIONS.md) y, desde 2026-12-07, "Peso" (balanza / a mano) y "Tara de balanza" (ver
// docs/DECISIONS.md "Taras de balanza"). La usan la pantalla (marcas y atributos de cada fila) y los exports (filtrado).
// El filtrado en pantalla lo hace lineas-agrupadas.js con las mismas reglas. Sin dependencias de base: tiene tests.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Entidades;

namespace WebCore.Services
{
    // Resultado por linea.
    public class LineaVentaMarcas
    {
        public string TipoDescuento { get; set; } = "";
        public string DescuentoTexto { get; set; } = "";
        // "original" = item que despues se anulo; "contra" = el renglon negativo que lo anula; "" = linea normal.
        public string TipoAnulacion { get; set; } = "";
        // Entra en "Solo lo anulado": una fila por item anulado.
        public bool SoloAnulado { get; set; }
        // "bal" = peso leido de la balanza, "mano" = cargado a mano, "" = sin dato confiable (venta vieja o no pesable).
        public string Peso { get; set; } = "";
        // "confirmada" = registrada pese a una advertencia de tara (registro del POS, Postgres); "con" = pesada con tara
        // (lineaventa.tarakg, los dos motores, desde 2026-12-09); "posible" = filas viejas del registro 2026-12-07; "" = sin tara.
        public string Tara { get; set; } = "";
        public decimal TaraKg { get; set; }
        // Peso de balanza y se sabe que no habia tara (BalanzaTaraSettings.SinTaraConfiable). Tara vacia sola no alcanza: tambien
        // es una venta vieja, un peso a mano o un producto por unidad.
        public bool SinTara { get; set; }
    }

    // Resultado de una venta completa.
    public class VentaMarcas
    {
        public bool ConAnulacion { get; set; }
        // Todo lo cargado quedo anulado (la venta cancelada desde el POS queda asi).
        public bool Cancelada { get; set; }
        // Alguna linea se vendio con tara de balanza (y si alguna esta confirmada); alguna linea pesable se cargo a mano.
        public bool ConTara { get; set; }
        public bool ConTaraConfirmada { get; set; }
        public bool ConLineasAMano { get; set; }
        public Dictionary<LineaVenta, LineaVentaMarcas> Lineas { get; } = new Dictionary<LineaVenta, LineaVentaMarcas>();
    }

    // Marca de una venta entera para el filtro "Balanza" de Ventas (listado): tara ("confirmada" / "con" / "posible" / "") y
    // si tiene lineas pesables cargadas a mano.
    public class LineasVentaMarcaVenta
    {
        public string Tara { get; set; } = "";
        public bool ConLineasAMano { get; set; }
    }

    public static class LineasVentaClasificacion
    {
        public const string Descuento = "desc";
        public const string Recargo = "rec";
        public const string PrecioDistinto = "precio";
        public const string Original = "original";
        public const string Contra = "contra";
        public const string VentasConAnulaciones = "ventas";
        public const string SoloAnulado = "solo";
        public const string PesoBalanza = "bal";
        public const string PesoAMano = "mano";
        public const string TaraConfirmada = "confirmada";
        public const string TaraPosible = "posible";
        public const string TaraLinea = "con";
        // Valores del filtro "Tara de balanza": cualquier tara, pesadas sin tara o solo las registradas con advertencia.
        public const string FiltroConTara = "con";
        public const string FiltroSinTara = "sin";
        public const string FiltroTaraConfirmada = "confirmada";

        // Tolerancia para reconocer la linea de venta de una tara registrada (mismo producto y mismos kg).
        private const decimal ToleranciaKgTara = 0.0005m;

        // Diferencias menores son ruido de los float con los que se guardan precio y porcentaje.
        private const float BonificacionMinima = 0.005f;
        private const float AjusteMinimo = 0.01f;

        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");

        // El porcentaje manda: bonificacion > 0 es descuento y < 0 recargo. Sin porcentaje, ajustePrecio (precio cobrado
        // menos precio de lista al grabar) distinto de cero marca "precio distinto al de lista".
        public static string TipoDescuento(float bonificacion, float ajustePrecio)
        {
            if (bonificacion > BonificacionMinima) return Descuento;
            if (bonificacion < -BonificacionMinima) return Recargo;
            return Math.Abs(ajustePrecio) >= AjusteMinimo ? PrecioDistinto : "";
        }

        public static string TextoDescuento(float bonificacion, float ajustePrecio)
        {
            switch (TipoDescuento(bonificacion, ajustePrecio))
            {
                case Descuento: return "Desc. " + bonificacion.ToString("0.##", CulturaAr) + " %";
                case Recargo: return "Rec. " + Math.Abs(bonificacion).ToString("0.##", CulturaAr) + " %";
                case PrecioDistinto: return "Lista " + (ajustePrecio < 0 ? "-" : "+") + " $ " + Math.Abs(ajustePrecio).ToString("N2", CulturaAr);
                default: return "";
            }
        }

        // Valores de filtro recibidos por querystring (input externo): solo los conocidos; lo demas es "sin filtro".
        public static string NormalizarFiltroDescuento(string? valor)
        {
            string limpio = (valor ?? "").Trim().ToLowerInvariant();
            return limpio == Descuento || limpio == Recargo || limpio == PrecioDistinto ? limpio : "";
        }

        public static string NormalizarFiltroAnulaciones(string? valor)
        {
            string limpio = (valor ?? "").Trim().ToLowerInvariant();
            return limpio == VentasConAnulaciones || limpio == SoloAnulado ? limpio : "";
        }

        public static string NormalizarFiltroPeso(string? valor)
        {
            string limpio = (valor ?? "").Trim().ToLowerInvariant();
            return limpio == PesoBalanza || limpio == PesoAMano ? limpio : "";
        }

        public static string NormalizarFiltroTara(string? valor)
        {
            string limpio = (valor ?? "").Trim().ToLowerInvariant();
            return limpio == FiltroConTara || limpio == FiltroSinTara || limpio == FiltroTaraConfirmada ? limpio : "";
        }

        // Recibe TODAS las lineas de la venta (antes de cualquier filtro): la anulacion se reconoce por la pareja.
        // marcaBalanzaConfiable: la venta es de cuando el POS ya guardaba bien si el peso vino de la balanza
        // (BalanzaTaraSettings.MarcaBalanzaConfiable); sin eso no hay marca de peso. taras: lineas registradas como
        // vendidas con tara para ESTA venta (ITaraBalanzaRepository.ListarLineasConVenta); se enlazan por producto y kg.
        // sinTaraConfiable: la venta es de cuando ya se guardaba la tara de cada linea (BalanzaTaraSettings.SinTaraConfiable).
        public static VentaMarcas Clasificar(IReadOnlyCollection<LineaVenta> lineas, bool marcaBalanzaConfiable = false,
            IReadOnlyCollection<TaraBalanzaLinea>? taras = null, bool sinTaraConfiable = false)
        {
            var resultado = new VentaMarcas();
            var ids = new HashSet<int>(lineas.Select(l => l.IdLineaVenta));
            // Ids de las lineas anuladas: cada renglon que anula (estado Anulado) apunta a la original.
            var anuladas = new HashSet<int>(lineas
                .Where(l => LineaVenta.esAnulado(l.Estado) && l.IndexAnulado > 0)
                .Select(l => l.IndexAnulado));

            foreach (var linea in lineas)
            {
                bool esContra = LineaVenta.esAnulado(linea.Estado);
                bool esOriginal = !esContra && anuladas.Contains(linea.IdLineaVenta);
                resultado.Lineas[linea] = new LineaVentaMarcas
                {
                    TipoDescuento = TipoDescuento(linea.Bonificacion, linea.AjustePrecio),
                    DescuentoTexto = TextoDescuento(linea.Bonificacion, linea.AjustePrecio),
                    TipoAnulacion = esContra ? Contra : (esOriginal ? Original : ""),
                    // Un renglon de anulacion sin su original (datos viejos) se muestra el, para no perderlo.
                    SoloAnulado = esOriginal || (esContra && !ids.Contains(linea.IndexAnulado))
                };
            }

            foreach (var linea in lineas)
            {
                // Peso: solo productos pesables de ventas con el dato confiable. Los renglones de anulacion no cuentan.
                if (marcaBalanzaConfiable && linea.Corte != null && linea.Corte.Pesable && !LineaVenta.esAnulado(linea.Estado))
                    resultado.Lineas[linea].Peso = linea.PesoBalanza ? PesoBalanza : PesoAMano;
            }
            AsignarTaras(lineas, resultado, taras);
            // Tara guardada en la linea (2026-12-09): manda su valor; si no hubo advertencia, la linea queda como "con tara".
            foreach (var linea in lineas)
            {
                if (!linea.TaraKg.HasValue || linea.TaraKg.Value <= 0m || LineaVenta.esAnulado(linea.Estado)) continue;
                var marcas = resultado.Lineas[linea];
                marcas.TaraKg = linea.TaraKg.Value;
                if (marcas.Tara == "") marcas.Tara = TaraLinea;
            }
            foreach (var marcas in resultado.Lineas.Values)
                marcas.SinTara = sinTaraConfiable && marcas.Peso == PesoBalanza && marcas.Tara == "";

            resultado.ConTara = resultado.Lineas.Values.Any(m => m.Tara != "");
            resultado.ConTaraConfirmada = resultado.Lineas.Values.Any(m => m.Tara == TaraConfirmada);
            resultado.ConLineasAMano = resultado.Lineas.Values.Any(m => m.Peso == PesoAMano);
            resultado.ConAnulacion = resultado.Lineas.Values.Any(m => m.TipoAnulacion == Contra);
            resultado.Cancelada = resultado.Lineas.Values.Any(m => m.TipoAnulacion == Original)
                && resultado.Lineas.Values.All(m => m.TipoAnulacion != "");
            return resultado;
        }

        // Enlaza cada tara registrada con una linea de la venta: mismo producto (idcorte) y mismos kg, la primera linea
        // pesada en balanza todavia sin asignar (si no hay, cualquiera sin asignar). Con dos lineas identicas puede
        // marcarse la otra: riesgo aceptado (no cambia importes; ver docs/DECISIONS.md "Taras de balanza"). Confirmada
        // pisa a posible si la misma linea aparece en dos registros.
        private static void AsignarTaras(IReadOnlyCollection<LineaVenta> lineas, VentaMarcas resultado, IReadOnlyCollection<TaraBalanzaLinea>? taras)
        {
            if (taras == null || taras.Count == 0) return;
            var asignadas = new HashSet<LineaVenta>();
            foreach (var tara in taras.OrderBy(t => t.Estado == TaraBalanzaLinea.EstadoConfirmada ? 0 : 1))
            {
                var candidatas = lineas.Where(l => !asignadas.Contains(l) && !LineaVenta.esAnulado(l.Estado)
                    && l.Corte != null && l.Corte.IdCorte == tara.IdCorte
                    && Math.Abs((decimal)l.CantKg - tara.CantKg) < ToleranciaKgTara).ToList();
                var linea = candidatas.FirstOrDefault(l => l.PesoBalanza) ?? candidatas.FirstOrDefault();
                if (linea == null) continue;

                asignadas.Add(linea);
                var marcas = resultado.Lineas[linea];
                marcas.Tara = tara.Estado == TaraBalanzaLinea.EstadoConfirmada ? TaraConfirmada : TaraPosible;
                marcas.TaraKg = tara.KgRealPosible - tara.CantKg;
            }
        }

        // Filtro "Cantidad / kg" (2026-12-12, ver docs/DECISIONS.md): se compara con la cantidad tal como se ve (3 decimales).
        private const int DecimalesCantidad = 3;

        // Limite del filtro "Cantidad / kg" recibido por querystring (input externo). Acepta punto o coma decimal; vacio,
        // negativo o no numerico = sin limite (null). Se redondea a los mismos 3 decimales de la pantalla.
        public static decimal? NormalizarCantidad(string? valor)
        {
            string limpio = (valor ?? "").Trim().Replace(',', '.');
            if (limpio == "") return null;
            return decimal.TryParse(limpio, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal cantidad)
                ? Math.Round(cantidad, DecimalesCantidad, MidpointRounding.AwayFromZero)
                : null;
        }

        // La cantidad de la linea entra en [minima, maxima] (los dos inclusive; null = sin ese limite). Se mira el valor
        // ABSOLUTO: el renglon que anula un item es negativo y tiene que quedar junto a su original (mismos kg).
        // Mismas reglas que cantidadEnRango de lineas-agrupadas.js. Con minima > maxima no entra nada.
        public static bool CoincideCantidad(decimal cantidadKg, decimal? minima, decimal? maxima)
        {
            decimal cantidad = Math.Round(Math.Abs(cantidadKg), DecimalesCantidad, MidpointRounding.AwayFromZero);
            if (minima.HasValue && cantidad < minima.Value) return false;
            return !maxima.HasValue || cantidad <= maxima.Value;
        }

        // Mismas reglas que lineMatchesFilters de lineas-agrupadas.js. Los filtros llegan ya normalizados.
        public static bool Coincide(LineaVentaMarcas linea, bool ventaConAnulacion, string filtroDescuento, string filtroAnulaciones,
            string filtroPeso = "", string filtroTara = "")
        {
            if (filtroDescuento != "" && linea.TipoDescuento != filtroDescuento) return false;
            if (filtroPeso != "" && linea.Peso != filtroPeso) return false;
            if (filtroTara == FiltroConTara && linea.Tara == "") return false;
            if (filtroTara == FiltroSinTara && !linea.SinTara) return false;
            if (filtroTara == FiltroTaraConfirmada && linea.Tara != TaraConfirmada) return false;
            if (filtroAnulaciones == SoloAnulado) return linea.SoloAnulado;
            return filtroAnulaciones != VentasConAnulaciones || ventaConAnulacion;
        }
    }
}
