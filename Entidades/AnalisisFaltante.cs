// Modelos del análisis "¿Con qué código se vendió el faltante?": a partir del balance de stock de una sucursal entre dos
// cierres, sugiere qué otro producto se cobró en lugar del que faltó. Los llena Negocio.AnalisisFaltante (orquesta) y
// Negocio.AnalisisFaltanteCalculador (reglas, puro y con tests). Reglas y porqués:
// docs/11-manual-de-uso/pantallas/AnalisisFaltante.Index.md y docs/DECISIONS.md (2026-12-07, "Análisis de faltantes").
// Sin dependencias: solo tipos simples, para poder usarse desde Negocio, WebCore y los tests.
using System;
using System.Collections.Generic;

namespace Entidades
{
    // Un producto del catálogo con lo que el análisis necesita comparar (código, precio, promedio por pieza, familia).
    public class ProductoAnalisisVm
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Corte { get; set; } = "";
        public double PrecioKg { get; set; }
        // Peso promedio de una pieza que cargó la empresa en el producto (0 = no tiene). Base de la señal "peso de pieza".
        public double Promedio { get; set; }
        public bool Pesable { get; set; }
        public string Tipo { get; set; } = "";
        public int IdCorteMaestro { get; set; }
    }

    // Una fila del balance (Cierre Stock) de la sucursal en el período: Faltante > 0 = faltó mercadería, < 0 = vendido de más.
    public class BalanceCorteVm
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Corte { get; set; } = "";
        public double Faltante { get; set; }
        public bool Pesable { get; set; }
    }

    // Una línea de venta del período (sin ventas anuladas ni líneas de anulación), ya asignada al producto que lleva el stock
    // (jerarquía madre/hija, mismo mapa que el Cierre Stock). Si un producto reparte stock en varios, hay una fila por cada uno.
    public class LineaVentaAnalisisVm
    {
        public int IdLineaVenta { get; set; }
        public int IdVenta { get; set; }
        public DateTime FechaVenta { get; set; }
        public int IdVendedor { get; set; }
        public string Vendedor { get; set; } = "";
        // Producto cobrado (el código que tipeó el vendedor).
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Corte { get; set; } = "";
        // Kilos (o unidades) físicos de la línea: cantkg menos el ajuste por tarjeta, igual que el balance.
        public double CantKg { get; set; }
        public double PrecioKg { get; set; }
        public double Promedio { get; set; }
        public bool Pesable { get; set; }
        // Producto que lleva el stock de esa venta y factor de conversión (1 si es el mismo producto).
        public int IdCorteStock { get; set; }
        public double Factor { get; set; } = 1;
    }

    // Parámetros del análisis. Los valores por defecto salen de configuración (WebCore.Helpers.AnalisisFaltanteSettings).
    public class AnalisisFaltanteParametros
    {
        // Margen de tolerancia: el faltante nunca da exacto. Gramos para pesables, unidades para los que no lo son.
        public double MargenGramos { get; set; } = 200;
        public double MargenUnidades { get; set; } = 1;
        // Desvío aceptado alrededor del promedio por pieza (0,25 = ±25 %). Decisión del usuario 2026-12-07: se estima como
        // porcentaje del promedio cargado, no con un estudio sobre los Pesajes.
        public double DesvioPorcPromedio { get; set; } = 0.25;
        // Hasta cuántas piezas juntas se consideran en una línea (una línea de 2 kg de matambre pueden ser 2 piezas).
        // n piezas aceptan n × promedio ± √n × desvío (ver AnalisisFaltanteCalculador.EncajaEnPiezas).
        public int MaxPiezas { get; set; } = 3;
        // Además del margen, la cantidad comparada tiene que ser proporcional a lo que faltó: la menor de las dos al menos
        // esta fracción de la mayor (0,5 = la mitad). Sin esto, con margen de 200 g un faltante de 55 g quedaba "explicado"
        // por 1 g vendido de más (prueba en pantalla del 2026-12-08). Solo pesa en faltantes chicos (menos de 2 × margen).
        public double ProporcionMinima { get; set; } = 0.5;
        // Semanas previas al período que se usan como ritmo "normal" de ventas de cada producto.
        public int SemanasHistoria { get; set; } = 8;
        // Cuántos candidatos se muestran.
        public int MaxCandidatos { get; set; } = 10;
        // Peso de cada señal en el puntaje (se normaliza por la suma, así el puntaje queda entre 0 y 1).
        public double PesoBalance { get; set; } = 0.35;
        public double PesoPesada { get; set; } = 0.25;
        public double PesoPieza { get; set; } = 0.15;
        public double PesoRitmo { get; set; } = 0.10;
        public double PesoCodigo { get; set; } = 0.05;
        public double PesoPrecio { get; set; } = 0.10;

        // Margen en la unidad del producto (kg para pesables, unidades si no).
        public double MargenPara(bool pesable)
        {
            return pesable ? MargenGramos / 1000.0 : MargenUnidades;
        }
    }

    // Emparejamiento de un faltante con un "vendido de más" del mismo balance. Cada vendido de más se asigna a un solo faltante.
    public class RepartoFaltanteVm
    {
        public BalanceCorteVm Faltante { get; set; }
        // null = no hay ningún vendido de más libre dentro del margen.
        public BalanceCorteVm Sobrante { get; set; }
        // |faltante| - |sobrante| del par asignado (o de la mejor alternativa si no se explicó).
        public double Diferencia { get; set; }
        public bool Explicado { get; set; }
        // Si no se explicó: el vendido de más más cercano que queda (aunque esté fuera del margen o ya asignado), como pista.
        public BalanceCorteVm MejorAlternativa { get; set; }
        public bool MejorAlternativaYaAsignada { get; set; }
    }

    // Una línea marcada para revisar el ticket.
    public class LineaSospechosaVm
    {
        public LineaVentaAnalisisVm Linea { get; set; }
        // El peso coincide con el faltante (± margen).
        public bool Coincide { get; set; }
        // El producto cobrado tiene promedio por pieza y la línea queda fuera de 1..N piezas (± desvío).
        public bool FueraDePromedioPropio { get; set; }
        // La línea pesa como N piezas del producto que faltó (0 = no encaja).
        public int PiezasDelFaltante { get; set; }
        // Plata perdida si en realidad era el producto que faltó: kg × (precio del faltante − precio cobrado). Positivo = se cobró de menos.
        public double ImpactoPesos { get; set; }
        // Lo que marcó la balanza al pesar esta línea (null: sin historial de pesadas o cargada a mano).
        public decimal? KgBalanza { get; set; }
        // Mientras se pesaba, el producto que faltó estuvo en pantalla.
        public bool FaltanteEnPantalla { get; set; }
    }

    // Una pesada que tiene que ver con el faltante.
    public class PesadaFaltanteVm
    {
        public PesadaBalanza Pesada { get; set; }
        // Kilos que aporta a su grupo: lo pesado, lo cobrado con otro código o la diferencia, según el grupo.
        public decimal Kg { get; set; }
        // Piezas del producto que faltó que pesa (solo en Posibles; 0 = entró por parecerse a la cantidad).
        public int Piezas { get; set; }
    }

    // «Qué dicen las pesadas» (2026-12-26): las pesadas del período en cuatro grupos, de lo más firme a lo más débil. Una pesada
    // está en un solo grupo. Es información para revisar: no cambia el puntaje de los candidatos.
    public class PesadasFaltanteVm
    {
        // Se pesó con el producto en pantalla y no se vendió, o se quitó de la venta.
        public List<PesadaFaltanteVm> SinVender { get; set; } = new List<PesadaFaltanteVm>();
        // Se pesó con el producto en pantalla y se cobró con otro código.
        public List<PesadaFaltanteVm> OtroCodigo { get; set; } = new List<PesadaFaltanteVm>();
        // Se vendió el producto con menos kilos que los que marcó la balanza.
        public List<PesadaFaltanteVm> DeMenos { get; set; } = new List<PesadaFaltanteVm>();
        // Sin venta y sin producto en pantalla; por el peso podría ser.
        public List<PesadaFaltanteVm> Posibles { get; set; } = new List<PesadaFaltanteVm>();
        // Primera pesada guardada de la sucursal; null = todavía no hay ninguna.
        public DateTime? PrimeraPesada { get; set; }
        // El período empieza antes de la primera pesada guardada.
        public bool Parcial { get; set; }
    }

    // Un producto candidato a haber absorbido el faltante, con el puntaje y el aporte de cada señal (0..1).
    public class CandidatoFaltanteVm
    {
        public ProductoAnalisisVm Producto { get; set; }
        public double Puntaje { get; set; }
        // Vendido de más del candidato en el balance (positivo), 0 si no tuvo.
        public double VendidoDeMas { get; set; }
        // Si su vendido de más ya explica otro faltante del período (reparto), ese producto; si no, null.
        public BalanceCorteVm SobranteAsignadoA { get; set; }
        // Kg vendidos en el período por encima de su ritmo histórico (0 si no hubo exceso o no hay historia).
        public double ExcesoRitmo { get; set; }
        public double SenalBalance { get; set; }
        public double SenalPesada { get; set; }
        public double SenalPieza { get; set; }
        public double SenalRitmo { get; set; }
        public double SenalCodigo { get; set; }
        public double SenalPrecio { get; set; }
        // Plata perdida estimada (positivo = se cobró de menos): la de la línea que coincide, o kg × diferencia de precio.
        public double ImpactoPesos { get; set; }
        public List<LineaSospechosaVm> LineasSospechosas { get; set; } = new List<LineaSospechosaVm>();
    }

    // Resultado completo de un análisis.
    public class AnalisisFaltanteResultadoVm
    {
        // Producto que faltó y cantidad analizada (null si solo se pidió el reparto del período).
        public ProductoAnalisisVm ProductoFaltante { get; set; }
        public double Cantidad { get; set; }
        public double Margen { get; set; }
        // Rango aceptado para una pieza del producto que faltó (0/0 si no tiene promedio).
        public double PiezaMinimo { get; set; }
        public double PiezaMaximo { get; set; }
        // true si desde/hasta son cierres de stock de la sucursal (hay balance, reparto y señal de balance).
        public bool HayBalance { get; set; }
        // Faltante del producto en el balance (null si no hay balance o no figura).
        public double? FaltanteEnBalance { get; set; }
        public List<RepartoFaltanteVm> Reparto { get; set; } = new List<RepartoFaltanteVm>();
        public List<CandidatoFaltanteVm> Candidatos { get; set; } = new List<CandidatoFaltanteVm>();
        public List<string> Avisos { get; set; } = new List<string>();
        // null: no corresponde mostrarlo (usuario no administrador, producto por unidad o sin historial de pesadas).
        public PesadasFaltanteVm Pesadas { get; set; }
    }

    // Filtro que llega de la pantalla (ya validado por el controller contra la empresa).
    public class AnalisisFaltanteFiltro
    {
        public int IdSucursal { get; set; }
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        // 0 = sin producto: solo reparto de sobrantes del período.
        public long CodigoFaltante { get; set; }
        public double Cantidad { get; set; }
        // true si desde y hasta coinciden con cierres de stock de la sucursal (lo decide el controller con la lista de cierres).
        public bool PeriodoEntreCierres { get; set; }
        public AnalisisFaltanteParametros Parametros { get; set; } = new AnalisisFaltanteParametros();
    }
}
