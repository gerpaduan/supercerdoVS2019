// "¿Con qué código se vendió el faltante?": orquesta las consultas (balance del Cierre Stock, líneas de venta del período,
// ritmo histórico, catálogo) y delega las reglas en AnalisisFaltanteCalculador (puro, con tests). Solo lectura.
// Depende de Negocio.Corte (CierreStockWeb, el mismo balance que muestra Reportes), de Contratos.IAnalisisFaltanteRepository
// y de Contratos.IActividadStockRepository (ritmo, el mismo de "Qué pedir"); solo Postgres.
// Reglas y porqués: docs/11-manual-de-uso/pantallas/AnalisisFaltante.Index.md y docs/DECISIONS.md (2026-12-07).
//
// Sintaxis a propósito conservadora (C# 7.3): Negocio también compila para net472.
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using Contratos;
using Entidades;

namespace Negocio
{
    public class AnalisisFaltante
    {
        private readonly Corte _corteN;
        private readonly IAnalisisFaltanteRepository _repo;
        private readonly IActividadStockRepository _actividadRepo;

        public AnalisisFaltante(Corte corteN, IAnalisisFaltanteRepository repo, IActividadStockRepository actividadRepo)
        {
            if (corteN == null) throw new ArgumentNullException(nameof(corteN));
            if (repo == null) throw new ArgumentNullException(nameof(repo));
            if (actividadRepo == null) throw new ArgumentNullException(nameof(actividadRepo));
            _corteN = corteN;
            _repo = repo;
            _actividadRepo = actividadRepo;
        }

        // Catálogo para el selector de producto de la pantalla.
        public List<ProductoAnalisisVm> ObtenerProductos()
        {
            return _repo.ObtenerProductosAnalisis() ?? new List<ProductoAnalisisVm>();
        }

        // Análisis completo. Lanza ArgumentException ante un filtro inválido (el controller lo muestra como mensaje).
        //  - Si el período va de un cierre de stock a otro: balance, reparto de sobrantes y señal de balance.
        //  - Si no: solo las señales que salen de las ventas (pesada, pieza, ritmo, código, precio), con un aviso.
        //  - Sin producto (CodigoFaltante = 0): solo el reparto del período.
        public AnalisisFaltanteResultadoVm Analizar(AnalisisFaltanteFiltro filtro)
        {
            if (filtro == null) throw new ArgumentNullException(nameof(filtro));
            if (filtro.IdSucursal <= 0) throw new ArgumentException("Elegí una sucursal.");
            if (filtro.Hasta <= filtro.Desde) throw new ArgumentException("La fecha hasta tiene que ser posterior a la fecha desde.");
            if (filtro.Desde > DateTime.Now) throw new ArgumentException("La fecha desde no puede ser futura.");
            var p = filtro.Parametros ?? new AnalisisFaltanteParametros();

            var resultado = new AnalisisFaltanteResultadoVm { HayBalance = filtro.PeriodoEntreCierres };

            // Catálogo por idcorte y producto que faltó (por código).
            var productos = ObtenerProductos();
            var catalogo = productos.GroupBy(x => x.IdCorte).ToDictionary(g => g.Key, g => g.First());
            ProductoAnalisisVm faltante = null;
            if (filtro.CodigoFaltante != 0)
            {
                faltante = productos.FirstOrDefault(x => x.Codigo == filtro.CodigoFaltante);
                if (faltante == null)
                    throw new ArgumentException("No existe un producto con el código " + filtro.CodigoFaltante.ToString(CultureInfo.InvariantCulture) + ".");
                if (filtro.Cantidad <= 0)
                    throw new ArgumentException("Indicá cuánto faltó (mayor que cero).");
            }

            // Balance del período (mismo cálculo que Reportes → Cierre Stock) y reparto de sobrantes entre faltantes.
            var balance = new List<BalanceCorteVm>();
            if (filtro.PeriodoEntreCierres)
            {
                balance = LeerBalance(_corteN.CierreStockWeb("", filtro.IdSucursal, filtro.Desde, filtro.Hasta, "", 0, 0));
                resultado.Reparto = AnalisisFaltanteCalculador.Repartir(balance, p);
            }
            else
            {
                resultado.Avisos.Add("El período no va de un cierre de stock a otro: no se usa el balance ni el reparto de sobrantes, solo las ventas.");
            }

            if (faltante == null) return resultado;

            resultado.ProductoFaltante = faltante;
            resultado.Cantidad = filtro.Cantidad;
            resultado.Margen = p.MargenPara(faltante.Pesable);
            double piezaMin, piezaMax;
            AnalisisFaltanteCalculador.RangoPieza(faltante.Promedio, p.DesvioPorcPromedio, out piezaMin, out piezaMax);
            resultado.PiezaMinimo = piezaMin;
            resultado.PiezaMaximo = piezaMax;

            var filaBalance = balance.FirstOrDefault(b => b.IdCorte == faltante.IdCorte);
            if (filaBalance != null) resultado.FaltanteEnBalance = filaBalance.Faltante;
            if (filtro.PeriodoEntreCierres && (filaBalance == null || filaBalance.Faltante <= 0))
                resultado.Avisos.Add("En el balance de este período " + faltante.Corte + " no dio faltante: el análisis usa la cantidad que indicaste.");
            if (faltante.Pesable && faltante.Promedio <= 0)
                resultado.Avisos.Add(faltante.Corte + " no tiene promedio por pieza cargado: no se marcan pesadas por peso de pieza. Se carga en Productos.");

            // Líneas del período y ritmo normal de cada producto en las semanas previas.
            var lineas = _repo.ObtenerLineasVentaAnalisis(filtro.IdSucursal, filtro.Desde, filtro.Hasta) ?? new List<LineaVentaAnalisisVm>();
            int diasHistoria = Math.Max(1, p.SemanasHistoria) * 7;
            var actividad = _actividadRepo.ObtenerActividadStock(filtro.IdSucursal, filtro.Desde.AddDays(-diasHistoria), filtro.Desde)
                            ?? new List<ActividadStockVm>();
            var kgDia = actividad
                .Where(a => a.IdSucursal == filtro.IdSucursal)
                .GroupBy(a => a.IdCorte)
                .ToDictionary(g => g.Key, g => g.Sum(a => (double)a.VentasVentana) / diasHistoria);

            double dias = (filtro.Hasta - filtro.Desde).TotalDays;
            resultado.Candidatos = AnalisisFaltanteCalculador.Analizar(
                faltante, filtro.Cantidad, balance, resultado.Reparto, lineas, kgDia, dias, catalogo, p);

            if (!AnalisisFaltanteCalculador.HayExplicacion(resultado.Candidatos))
                resultado.Avisos.Add("Ningún código explica bien el faltante: puede ser merma, un error de conteo u otra causa.");

            return resultado;
        }

        // Agrega a un análisis ya hecho lo que dicen las pesadas de la balanza (Pesadas y lo que marcó la balanza en cada línea
        // sospechosa). Va aparte para que un error acá no tire el resto del análisis. No cambia el puntaje.
        public void AgregarPesadas(AnalisisFaltanteResultadoVm resultado, AnalisisFaltanteFiltro filtro, PesadaBalanza pesadasN)
        {
            if (resultado == null) throw new ArgumentNullException(nameof(resultado));
            if (filtro == null) throw new ArgumentNullException(nameof(filtro));
            if (pesadasN == null) throw new ArgumentNullException(nameof(pesadasN));
            var faltante = resultado.ProductoFaltante;
            if (faltante == null || !faltante.Pesable) return;

            // Códigos que cuentan como el producto que faltó: él mismo y los que descuentan de su stock.
            var idsDelFaltante = new HashSet<int>(_repo.ObtenerMapaCorteStock(filtro.IdSucursal)
                .Where(m => m.Value == faltante.IdCorte).Select(m => m.Key)) { faltante.IdCorte };
            var codigos = new HashSet<long>(ObtenerProductos().Where(x => idsDelFaltante.Contains(x.IdCorte)).Select(x => x.Codigo));

            // Desde un rato antes: una venta del comienzo del período pudo pesarse antes.
            var pesadas = pesadasN.Listar(new PesadasFiltro
            {
                IdSucursal = filtro.IdSucursal,
                Desde = filtro.Desde.AddHours(-AnalisisFaltantePesadas.HorasPreviasVenta),
                Hasta = filtro.Hasta
            });
            var lineas = resultado.Candidatos.SelectMany(c => c.LineasSospechosas).ToList();
            AnalisisFaltantePesadas.MarcarLineas(lineas, pesadas, codigos);
            var grupos = AnalisisFaltantePesadas.Agrupar(pesadas.Where(x => x.Desde >= filtro.Desde), codigos, faltante, filtro.Cantidad,
                filtro.Parametros ?? new AnalisisFaltanteParametros());
            grupos.PrimeraPesada = pesadasN.PrimeraPesada(filtro.IdSucursal);
            grupos.Parcial = !grupos.PrimeraPesada.HasValue || grupos.PrimeraPesada.Value > filtro.Desde;
            resultado.Pesadas = grupos;
        }

        // Filas del CierreStockWeb -> BalanceCorteVm (Faltante con signo, como en la tabla de Reportes).
        private static List<BalanceCorteVm> LeerBalance(DataTable dt)
        {
            var filas = new List<BalanceCorteVm>();
            if (dt == null) return filas;
            foreach (DataRow row in dt.Rows)
            {
                long codigo;
                long.TryParse(Convert.ToString(row["Codigo"], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out codigo);
                filas.Add(new BalanceCorteVm
                {
                    IdCorte = Convert.ToInt32(row["idcorte"], CultureInfo.InvariantCulture),
                    Codigo = codigo,
                    Corte = Convert.ToString(row["Corte"], CultureInfo.InvariantCulture),
                    Faltante = row["Faltante"] == DBNull.Value ? 0 : Convert.ToDouble(row["Faltante"], CultureInfo.InvariantCulture),
                    Pesable = row["Pesable"] != DBNull.Value && Convert.ToBoolean(row["Pesable"], CultureInfo.InvariantCulture)
                });
            }
            return filas;
        }
    }
}
