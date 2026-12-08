// Reglas del análisis "¿Con qué código se vendió el faltante?": reparto de los "vendido de más" entre los faltantes del
// balance y ranking de productos candidatos con señales explicables (balance cruzado, pesada que coincide, peso de pieza,
// ventas por encima de su ritmo, código y precio parecidos). Puro: sin base de datos, con tests en
// Negocio.Tests/AnalisisFaltanteCalculadorTests.cs. Reglas y porqués: docs/DECISIONS.md (2026-12-07, "Análisis de faltantes").
//
// Sintaxis a propósito conservadora (C# 7.3): Negocio también compila para net472.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Entidades;

namespace Negocio
{
    public static class AnalisisFaltanteCalculador
    {
        // El balance se muestra y se clasifica redondeado a 3 decimales (mismo criterio que la tabla de Cierre Stock):
        // por debajo de medio gramo es "coincide".
        private const double UmbralBalance = 0.0005;
        // Holgura para comparar números con decimales binarios (2,194 - 2,045 no da exacto 0,149).
        private const double Holgura = 1e-9;

        // Empareja cada faltante con un "vendido de más" de la misma unidad (kg con kg, unidades con unidades) cuya cantidad
        // esté dentro del margen y sea proporcional (ver Encaja). Cada vendido de más se asigna a un solo faltante: el par
        // más parecido primero (de la prueba del 2026-12-07: el mismo osobuco "explicaba" matambre y colita a la vez).
        // Devuelve una fila por faltante, de mayor a menor; los no explicados llevan la alternativa más cercana como pista.
        public static List<RepartoFaltanteVm> Repartir(IEnumerable<BalanceCorteVm> balance, AnalisisFaltanteParametros parametros)
        {
            if (parametros == null) throw new ArgumentNullException(nameof(parametros));

            var filas = (balance ?? Enumerable.Empty<BalanceCorteVm>()).Where(b => b != null).ToList();
            var faltantes = filas.Where(b => b.Faltante > UmbralBalance).OrderByDescending(b => b.Faltante).ThenBy(b => b.Codigo).ToList();
            var sobrantes = filas.Where(b => b.Faltante < -UmbralBalance).ToList();

            // Todos los pares posibles que encajan (margen y proporción), del más parecido al menos parecido.
            var pares = new List<Tuple<BalanceCorteVm, BalanceCorteVm, double>>();
            foreach (var f in faltantes)
            {
                double margen = parametros.MargenPara(f.Pesable);
                foreach (var s in sobrantes)
                {
                    if (s.Pesable != f.Pesable) continue;
                    double dif = Math.Abs(f.Faltante - (-s.Faltante));
                    if (Encaja(-s.Faltante, f.Faltante, margen, parametros.ProporcionMinima))
                        pares.Add(Tuple.Create(f, s, dif));
                }
            }

            // Asignación de a uno, empezando por el par más parecido.
            var asignacion = new Dictionary<int, Tuple<BalanceCorteVm, double>>();
            var sobrantesUsados = new HashSet<int>();
            foreach (var par in pares.OrderBy(p => p.Item3).ThenBy(p => p.Item1.Codigo).ThenBy(p => p.Item2.Codigo))
            {
                if (asignacion.ContainsKey(par.Item1.IdCorte) || sobrantesUsados.Contains(par.Item2.IdCorte)) continue;
                asignacion[par.Item1.IdCorte] = Tuple.Create(par.Item2, par.Item3);
                sobrantesUsados.Add(par.Item2.IdCorte);
            }

            var resultado = new List<RepartoFaltanteVm>();
            foreach (var f in faltantes)
            {
                Tuple<BalanceCorteVm, double> asignado;
                if (asignacion.TryGetValue(f.IdCorte, out asignado))
                {
                    resultado.Add(new RepartoFaltanteVm { Faltante = f, Sobrante = asignado.Item1, Diferencia = asignado.Item2, Explicado = true });
                    continue;
                }

                // Sin pareja: la alternativa más cercana de la misma unidad, como pista (puede estar fuera de margen o ya usada).
                var alternativa = sobrantes
                    .Where(s => s.Pesable == f.Pesable)
                    .OrderBy(s => Math.Abs(f.Faltante - (-s.Faltante)))
                    .ThenBy(s => s.Codigo)
                    .FirstOrDefault();
                resultado.Add(new RepartoFaltanteVm
                {
                    Faltante = f,
                    Explicado = false,
                    MejorAlternativa = alternativa,
                    MejorAlternativaYaAsignada = alternativa != null && sobrantesUsados.Contains(alternativa.IdCorte),
                    Diferencia = alternativa == null ? 0 : Math.Abs(f.Faltante - (-alternativa.Faltante))
                });
            }
            return resultado;
        }

        // ¿La cantidad equivale a 1..maxPiezas piezas de un producto con ese promedio? Una pieza acepta ±desvío del promedio;
        // n piezas aceptan n × promedio ± √n × desvío (las piezas varían cada una por su lado y se compensan en parte; con
        // ±n × desvío los rangos se pisan y con promedio 1 kg una línea de 1,5 kg pasaría como "2 piezas", contra el ejemplo
        // del usuario del 2026-12-07). Devuelve la menor cantidad de piezas que encaja. Sin promedio (0) nunca encaja.
        public static bool EncajaEnPiezas(double cantidad, double promedio, double desvioPorc, int maxPiezas, out int piezas)
        {
            piezas = 0;
            if (promedio <= 0 || cantidad <= 0 || maxPiezas < 1) return false;
            for (int n = 1; n <= maxPiezas; n++)
            {
                if (Math.Abs(cantidad - n * promedio) <= Math.Sqrt(n) * promedio * desvioPorc + Holgura)
                {
                    piezas = n;
                    return true;
                }
            }
            return false;
        }

        // Rango aceptado para UNA pieza (para mostrar en pantalla). Sin promedio devuelve 0/0.
        public static void RangoPieza(double promedio, double desvioPorc, out double minimo, out double maximo)
        {
            if (promedio <= 0) { minimo = 0; maximo = 0; return; }
            minimo = promedio * (1 - desvioPorc);
            maximo = promedio * (1 + desvioPorc);
        }

        // Error de tipeo probable: los códigos difieren en un dígito (cambiado, de más o de menos) o en dos dígitos
        // vecinos invertidos (123 / 132). Distancia de Damerau-Levenshtein restringida <= 1.
        public static bool CodigoParecido(long codigoA, long codigoB)
        {
            if (codigoA == codigoB) return false;
            string a = codigoA.ToString(CultureInfo.InvariantCulture);
            string b = codigoB.ToString(CultureInfo.InvariantCulture);
            return DistanciaEdicion(a, b) <= 1;
        }

        private static int DistanciaEdicion(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int costo = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + costo);
                    // Dos dígitos vecinos invertidos cuentan como un solo error.
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
            return d[a.Length, b.Length];
        }

        // 1 si el valor está dentro del margen del objetivo y es proporcional a él (ver Encaja); si no:
        //  - fuera del margen baja linealmente hasta 0 cuando la diferencia (fuera del margen) llega al tamaño del objetivo;
        //  - desproporcionado baja en proporción (con proporción mínima 0,5: cociente 0,25 vale 0,5; cociente 0,01 vale 0,02).
        // Se queda con el menor de los dos.
        public static double Cercania(double valor, double objetivo, double margen, double proporcionMinima = 0)
        {
            if (objetivo <= 0) return 0;
            double dif = Math.Abs(valor - objetivo);
            double porMargen = dif <= margen + Holgura ? 1 : Math.Max(0, 1 - (dif - margen) / objetivo);
            double cociente = Cociente(valor, objetivo);
            double porProporcion = proporcionMinima <= 0 || cociente + Holgura >= proporcionMinima ? 1 : cociente / proporcionMinima;
            return Math.Min(porMargen, porProporcion);
        }

        // ¿El valor "es" lo que faltó? Dentro del margen Y proporcional: la menor de las dos cantidades es al menos
        // proporcionMinima de la mayor. El margen solo hace que 1 g "explique" 55 g; la proporción solo, que 0,5 kg
        // explique 1 kg. Juntas: en faltantes grandes manda el margen, en los chicos la proporción.
        public static bool Encaja(double valor, double objetivo, double margen, double proporcionMinima)
        {
            if (valor <= 0 || objetivo <= 0) return false;
            return Math.Abs(valor - objetivo) <= margen + Holgura && Cociente(valor, objetivo) + Holgura >= proporcionMinima;
        }

        // Menor / mayor (0 si alguno no es positivo).
        private static double Cociente(double a, double b)
        {
            if (a <= 0 || b <= 0) return 0;
            return Math.Min(a, b) / Math.Max(a, b);
        }

        // Ranking de productos candidatos a haber absorbido `cantidad` del producto `faltante`.
        //  - balance: filas del Cierre Stock del período (null o vacío si el período no va de cierre a cierre).
        //  - reparto: resultado de Repartir sobre ese balance (un vendido de más ya asignado a OTRO faltante no cuenta).
        //  - lineas: líneas de venta del período asignadas a su producto de stock (ver LineaVentaAnalisisVm).
        //  - ventasKgDiaHistoricas: ritmo normal (kg/día) por producto de stock en las semanas previas.
        //  - catalogo: productos por idcorte (para los datos del candidato).
        // Solo quedan candidatos con alguna evidencia de venta (balance, pesada, pieza o ritmo); código y precio parecidos
        // suman pero nunca alcanzan solos.
        public static List<CandidatoFaltanteVm> Analizar(
            ProductoAnalisisVm faltante,
            double cantidad,
            IList<BalanceCorteVm> balance,
            IList<RepartoFaltanteVm> reparto,
            IList<LineaVentaAnalisisVm> lineas,
            IDictionary<int, double> ventasKgDiaHistoricas,
            double diasPeriodo,
            IDictionary<int, ProductoAnalisisVm> catalogo,
            AnalisisFaltanteParametros p)
        {
            if (faltante == null) throw new ArgumentNullException(nameof(faltante));
            if (catalogo == null) throw new ArgumentNullException(nameof(catalogo));
            if (p == null) throw new ArgumentNullException(nameof(p));
            if (cantidad <= 0) throw new ArgumentOutOfRangeException(nameof(cantidad), "La cantidad que faltó tiene que ser mayor que cero.");

            double margen = p.MargenPara(faltante.Pesable);
            var historico = ventasKgDiaHistoricas ?? new Dictionary<int, double>();

            // Vendido de más por producto (positivo), solo de la misma unidad que el faltante.
            var sobrantes = new Dictionary<int, BalanceCorteVm>();
            foreach (var b in balance ?? new List<BalanceCorteVm>())
            {
                if (b != null && b.Faltante < -UmbralBalance && b.Pesable == faltante.Pesable && b.IdCorte != faltante.IdCorte)
                    sobrantes[b.IdCorte] = b;
            }

            // Vendidos de más que el reparto ya usó para explicar OTRO faltante.
            var asignadoAOtro = new Dictionary<int, BalanceCorteVm>();
            foreach (var r in reparto ?? new List<RepartoFaltanteVm>())
            {
                if (r != null && r.Explicado && r.Sobrante != null && r.Faltante != null && r.Faltante.IdCorte != faltante.IdCorte)
                    asignadoAOtro[r.Sobrante.IdCorte] = r.Faltante;
            }

            // Líneas comparables: misma unidad, de otro producto, con cantidad positiva y producto de stock conocido (sin Media Res).
            var lineasComparables = (lineas ?? new List<LineaVentaAnalisisVm>())
                .Where(l => l != null && l.CantKg > 0 && l.Pesable == faltante.Pesable
                            && l.IdCorte != faltante.IdCorte && l.IdCorteStock != faltante.IdCorte
                            && catalogo.ContainsKey(l.IdCorteStock) && catalogo[l.IdCorteStock].Codigo != 0)
                .ToList();

            // Ventas del período por producto de stock (para comparar contra su ritmo).
            var ventasPeriodo = lineasComparables
                .GroupBy(l => l.IdCorteStock)
                .ToDictionary(g => g.Key, g => g.Sum(l => l.CantKg * l.Factor));

            // Marcas de cada línea, una vez por línea y producto de stock.
            var sospechosasPorStock = new Dictionary<int, List<LineaSospechosaVm>>();
            foreach (var l in lineasComparables)
            {
                bool coincide = Encaja(l.CantKg, cantidad, margen, p.ProporcionMinima);
                int piezasPropias;
                bool fueraPropio = faltante.Pesable && l.Promedio > 0
                    && !EncajaEnPiezas(l.CantKg, l.Promedio, p.DesvioPorcPromedio, p.MaxPiezas, out piezasPropias);
                int piezasFaltante = 0;
                if (faltante.Pesable) EncajaEnPiezas(l.CantKg, faltante.Promedio, p.DesvioPorcPromedio, p.MaxPiezas, out piezasFaltante);

                if (!coincide && !(fueraPropio && piezasFaltante > 0)) continue;

                List<LineaSospechosaVm> lista;
                if (!sospechosasPorStock.TryGetValue(l.IdCorteStock, out lista))
                {
                    lista = new List<LineaSospechosaVm>();
                    sospechosasPorStock[l.IdCorteStock] = lista;
                }
                if (lista.Any(x => x.Linea.IdLineaVenta == l.IdLineaVenta)) continue;
                lista.Add(new LineaSospechosaVm
                {
                    Linea = l,
                    Coincide = coincide,
                    FueraDePromedioPropio = fueraPropio,
                    PiezasDelFaltante = piezasFaltante,
                    ImpactoPesos = l.CantKg * (faltante.PrecioKg - l.PrecioKg)
                });
            }

            // Universo de candidatos: los que vendieron de más y los que tienen líneas sospechosas.
            var idsCandidatos = new HashSet<int>(sobrantes.Keys.Where(id => catalogo.ContainsKey(id) && catalogo[id].Codigo != 0));
            idsCandidatos.UnionWith(sospechosasPorStock.Keys);

            double sumaPesos = p.PesoBalance + p.PesoPesada + p.PesoPieza + p.PesoRitmo + p.PesoCodigo + p.PesoPrecio;
            if (sumaPesos <= 0) throw new ArgumentException("La suma de los pesos de las señales tiene que ser mayor que cero.", nameof(p));

            var candidatos = new List<CandidatoFaltanteVm>();
            foreach (int id in idsCandidatos)
            {
                var producto = catalogo[id];
                var cand = new CandidatoFaltanteVm { Producto = producto };

                // Balance cruzado: su vendido de más se parece a lo que faltó (si no lo usó otro faltante).
                BalanceCorteVm sobrante;
                if (sobrantes.TryGetValue(id, out sobrante))
                {
                    cand.VendidoDeMas = -sobrante.Faltante;
                    BalanceCorteVm otro;
                    if (asignadoAOtro.TryGetValue(id, out otro))
                        cand.SobranteAsignadoA = otro;
                    else
                        cand.SenalBalance = Cercania(cand.VendidoDeMas, cantidad, margen, p.ProporcionMinima);
                }

                // Pesadas: alguna línea pesa lo que faltó / alguna pesa como pieza del faltante y no como pieza propia.
                List<LineaSospechosaVm> sospechosas;
                if (sospechosasPorStock.TryGetValue(id, out sospechosas))
                {
                    cand.LineasSospechosas = sospechosas
                        .OrderByDescending(x => x.Coincide)
                        .ThenBy(x => Math.Abs(x.Linea.CantKg - cantidad))
                        .ThenBy(x => x.Linea.FechaVenta)
                        .ToList();
                    if (sospechosas.Any(x => x.Coincide)) cand.SenalPesada = 1;
                    if (sospechosas.Any(x => x.FueraDePromedioPropio && x.PiezasDelFaltante > 0)) cand.SenalPieza = 1;
                }

                // Ritmo: vendió en el período más que su ritmo normal, en una cantidad parecida a la que faltó.
                double vendidoPeriodo;
                if (ventasPeriodo.TryGetValue(id, out vendidoPeriodo) && diasPeriodo > 0)
                {
                    double kgDia;
                    historico.TryGetValue(id, out kgDia);
                    cand.ExcesoRitmo = Math.Max(0, vendidoPeriodo - kgDia * diasPeriodo);
                    if (cand.ExcesoRitmo > 0) cand.SenalRitmo = Cercania(cand.ExcesoRitmo, cantidad, margen, p.ProporcionMinima);
                }

                cand.SenalCodigo = CodigoParecido(producto.Codigo, faltante.Codigo) ? 1 : 0;

                // Precio parecido (cociente menor/mayor) y misma familia (misma madre o mismo tipo), mitad y mitad.
                double precioMayor = Math.Max(producto.PrecioKg, faltante.PrecioKg);
                double cocientePrecio = precioMayor > 0 ? Math.Min(producto.PrecioKg, faltante.PrecioKg) / precioMayor : 0;
                bool mismaFamilia = (producto.IdCorteMaestro > 0 && producto.IdCorteMaestro == faltante.IdCorteMaestro)
                    || (!string.IsNullOrWhiteSpace(producto.Tipo) && string.Equals(producto.Tipo.Trim(), (faltante.Tipo ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
                cand.SenalPrecio = 0.5 * Math.Max(0, cocientePrecio) + (mismaFamilia ? 0.5 : 0);

                // Sin evidencia de venta (balance, pesada, pieza o ritmo) no es candidato.
                if (cand.SenalBalance + cand.SenalPesada + cand.SenalPieza + cand.SenalRitmo <= 0) continue;

                cand.Puntaje = (p.PesoBalance * cand.SenalBalance + p.PesoPesada * cand.SenalPesada + p.PesoPieza * cand.SenalPieza
                                + p.PesoRitmo * cand.SenalRitmo + p.PesoCodigo * cand.SenalCodigo + p.PesoPrecio * cand.SenalPrecio) / sumaPesos;

                // Plata perdida: la de la línea que coincide (la más parecida); si no hay, la cantidad por la diferencia de precio.
                var lineaCoincide = cand.LineasSospechosas.FirstOrDefault(x => x.Coincide);
                cand.ImpactoPesos = lineaCoincide != null
                    ? lineaCoincide.ImpactoPesos
                    : cantidad * (faltante.PrecioKg - producto.PrecioKg);

                candidatos.Add(cand);
            }

            return candidatos
                .OrderByDescending(c => c.Puntaje)
                .ThenByDescending(c => c.VendidoDeMas)
                .ThenBy(c => c.Producto.Codigo)
                .Take(Math.Max(1, p.MaxCandidatos))
                .ToList();
        }

        // ¿Algún candidato explica bien el faltante? (balance o pesada que coincide). Si no, la pantalla avisa que puede ser
        // merma, error de conteo u otra causa en vez de forzar un culpable.
        public static bool HayExplicacion(IEnumerable<CandidatoFaltanteVm> candidatos)
        {
            return (candidatos ?? Enumerable.Empty<CandidatoFaltanteVm>())
                .Any(c => c != null && (c.SenalBalance >= 1 || c.SenalPesada >= 1));
        }
    }
}
