using System;
using System.Collections.Generic;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace WebCore.Models
{
    public class ReportesViewModel
    {
        public string TipoReporteSeleccionado { get; set; }
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }
        // Sucursal unica elegida (0 = varias o todas). Se conserva con el significado de siempre: asi todo el
        // codigo y el JS que ya la leian siguen valiendo cuando hay una sola sucursal.
        public int SucursalId { get; set; }
        // Sucursales tildadas en el selector (siempre explicitas: con "Todas" van todas las de la empresa).
        public List<int> SucursalesIds { get; set; }
        // true si estan tildadas todas las sucursales de la empresa.
        public bool EsTodasLasSucursales { get; set; }
        // Reportes de stock con 2+ sucursales: cada una se calcula con SUS propios cierres (ver docs/DECISIONS.md).
        public bool UsaCierresPorSucursal { get; set; }
        // Avisos no bloqueantes (ej. una sucursal sin cierres de stock que se omitio del reporte).
        public List<string> Avisos { get; set; }
        public string BusquedaProducto { get; set; }
        public string TipoProducto { get; set; }
        public int MarcaId { get; set; }
        public string EstadoStock { get; set; }
        public string AgrupacionTemporal { get; set; }
        public bool Buscar { get; set; }
        public bool ConsultaRealizada { get; set; }
        public bool HayResultados { get; set; }
        public bool UsaCierreEnFechaDesde { get; set; }
        public bool UsaCierreEnFechaHasta { get; set; }
        public bool MostrarFiltroBusquedaProducto { get; set; }
        public bool MostrarFiltroTipoProducto { get; set; }
        public bool MostrarFiltroMarca { get; set; }
        public bool MostrarFiltroEstadoStock { get; set; }
        public bool MostrarFiltroAgrupacionTemporal { get; set; }
        public bool MostrarGrafico { get; set; }
        public string Mensaje { get; set; }
        public string NotaReporte { get; set; }
        public string FechaDesdeValor { get; set; }
        public string FechaHastaValor { get; set; }
        public List<SelectListItem> TiposReporte { get; set; }
        public List<SelectListItem> Sucursales { get; set; }
        public List<SelectListItem> Marcas { get; set; }
        public List<SelectListItem> TiposProducto { get; set; }
        public List<SelectListItem> EstadosStock { get; set; }
        public List<SelectListItem> AgrupacionesTemporales { get; set; }
        public List<ReporteCierreOptionVm> CierresDisponibles { get; set; }
        public ReporteTotalesVm Totales { get; set; }
        public List<ReporteStockFilaVm> FilasStockActual { get; set; }
        public List<ReportePeriodoComparativoVm> PeriodosComparativosVentas { get; set; }
        public List<ReporteVentasProductoFilaVm> FilasVentasProducto { get; set; }
        public List<ReporteProyeccionVentasStockFilaVm> FilasProyeccionVentasStock { get; set; }
        public List<ReporteProyeccionSucursalVm> SucursalesProyeccion { get; set; }
        public bool IncluirVentasCuentaCorrienteBalance { get; set; }
        public List<ReporteBalancePeriodoVm> PeriodosBalance { get; set; }
        // Balance de las ultimas 6 semanas (grafico), de la mas vieja a la mas nueva.
        public List<ReporteBalanceSemanaVm> SemanasBalance { get; set; }

        public ReportesViewModel()
        {
            TipoReporteSeleccionado = "";
            SucursalesIds = new List<int>();
            Avisos = new List<string>();
            BusquedaProducto = "";
            TipoProducto = "";
            EstadoStock = "Todos";
            AgrupacionTemporal = "hora";
            Mensaje = "";
            NotaReporte = "";
            FechaDesdeValor = "";
            FechaHastaValor = "";
            TiposReporte = new List<SelectListItem>();
            Sucursales = new List<SelectListItem>();
            Marcas = new List<SelectListItem>();
            TiposProducto = new List<SelectListItem>();
            EstadosStock = new List<SelectListItem>();
            AgrupacionesTemporales = new List<SelectListItem>();
            CierresDisponibles = new List<ReporteCierreOptionVm>();
            Totales = new ReporteTotalesVm();
            FilasStockActual = new List<ReporteStockFilaVm>();
            PeriodosComparativosVentas = new List<ReportePeriodoComparativoVm>();
            FilasVentasProducto = new List<ReporteVentasProductoFilaVm>();
            FilasProyeccionVentasStock = new List<ReporteProyeccionVentasStockFilaVm>();
            SucursalesProyeccion = new List<ReporteProyeccionSucursalVm>();
            PeriodosBalance = new List<ReporteBalancePeriodoVm>();
            SemanasBalance = new List<ReporteBalanceSemanaVm>();
        }
    }

    public class ReporteCierreOptionVm
    {
        public int IdCompra { get; set; }
        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
        public DateTime FechaCompra { get; set; }
        public string ValorIso { get; set; } = "";
        public string Texto { get; set; } = "";
    }

    public class ReporteTotalesVm
    {
        public decimal TotalKg { get; set; }
        public decimal TotalIngresos { get; set; }
        public decimal TotalEgresos { get; set; }
        // Solo Cierre Stock: el Faltante tiene signo, asi que no se muestra en una sola cifra (los positivos y los
        // negativos se compensarian). Los dos se guardan en positivo: kg que faltaron / kg vendidos de mas.
        public decimal TotalFaltoMercaderia { get; set; }
        public decimal TotalVendidoDeMas { get; set; }
        public int CantidadProductos { get; set; }
        public int CantidadRegistros { get; set; }
    }

    public class ReporteStockFilaVm
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Producto { get; set; } = "";
        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
        public string TipoProducto { get; set; } = "";
        public int MarcaId { get; set; }
        public string Marca { get; set; } = "";
        // Inicio del calculo de esta fila (el cierre de partida) y fin del calculo; en el modo de varias
        // sucursales cada una tiene el suyo y la tabla los muestra bajo el codigo.
        public DateTime? FechaUltimoCierre { get; set; }
        public DateTime? FechaHastaConsulta { get; set; }
        public decimal StockInicial { get; set; }
        public decimal Compras { get; set; }
        public decimal IngresoElaborado { get; set; }
        public decimal IngresoStock { get; set; }
        public decimal IngresoMovimiento { get; set; }
        public decimal AjusteStock { get; set; }
        public decimal TotalIngresos { get; set; }
        public decimal EgresoStock { get; set; }
        public decimal EgresoMovimiento { get; set; }
        public decimal EgresoElaborado { get; set; }
        public decimal Ventas { get; set; }
        public decimal TotalEgresos { get; set; }
        public decimal StockActual { get; set; }
        public decimal StockCierre { get; set; }
        public decimal Promedio { get; set; }
        public decimal PuntoStock { get; set; }
        public bool Pesable { get; set; }
        public string EstadoStock { get; set; } = "";
    }

    public class ReportePeriodoComparativoVm
    {
        public string Id { get; set; } = "";
        public string Titulo { get; set; } = "";
        public bool EsPrincipal { get; set; }
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }
        public string FechaDesdeValor
        {
            get { return FechaDesde.ToString("yyyy-MM-ddTHH:mm"); }
        }
        public string FechaHastaValor
        {
            get { return FechaHasta.ToString("yyyy-MM-ddTHH:mm"); }
        }
    }

    public class ReporteVentasProductoFilaVm
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Producto { get; set; } = "";
        public string TipoProducto { get; set; } = "";
        public int MarcaId { get; set; }
        public string Marca { get; set; } = "";
        public List<ReporteVentasProductoValorVm> ValoresPeriodo { get; set; }

        public ReporteVentasProductoFilaVm()
        {
            ValoresPeriodo = new List<ReporteVentasProductoValorVm>();
        }
    }

    public class ReporteVentasProductoValorVm
    {
        public string PeriodoId { get; set; } = "";
        public decimal Kg { get; set; }
        public decimal Importe { get; set; }
    }

    public class ReporteProyeccionVentasStockFilaVm
    {
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Producto { get; set; } = "";
        public string TipoProducto { get; set; } = "";
        public int MarcaId { get; set; }
        public string Marca { get; set; } = "";
        public decimal StockActual { get; set; }
        public decimal Promedio { get; set; }
        public bool Pesable { get; set; }
        public List<ReporteProyeccionVentasStockValorVm> ValoresPeriodo { get; set; }
        public List<ReporteProyeccionSucursalStockVm> StocksPorSucursal { get; set; }
        public List<ReporteProyeccionVentasStockSucursalValorVm> ValoresPeriodoSucursal { get; set; }

        public ReporteProyeccionVentasStockFilaVm()
        {
            ValoresPeriodo = new List<ReporteProyeccionVentasStockValorVm>();
            StocksPorSucursal = new List<ReporteProyeccionSucursalStockVm>();
            ValoresPeriodoSucursal = new List<ReporteProyeccionVentasStockSucursalValorVm>();
        }
    }

    public class ReporteProyeccionVentasStockValorVm
    {
        public string PeriodoId { get; set; } = "";
        public decimal Ventas { get; set; }
        public decimal Diferencia { get; set; }
    }

    public class ReporteProyeccionSucursalVm
    {
        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
    }

    public class ReporteProyeccionSucursalStockVm
    {
        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
        public decimal StockActual { get; set; }
        public decimal Promedio { get; set; }
        public bool Pesable { get; set; }
    }

    public class ReporteProyeccionVentasStockSucursalValorVm
    {
        public string PeriodoId { get; set; } = "";
        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
        public decimal Ventas { get; set; }
        public decimal Diferencia { get; set; }
    }

    public class ReporteBalancePeriodoVm
    {
        public string PeriodoId { get; set; } = "";
        public string Titulo { get; set; } = "";
        public bool EsPrincipal { get; set; }
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }

        // Rango para mostrar: con dias completos (00:00 a 23:59) solo las fechas; con otra hora, fecha y hora.
        public string RangoTexto
        {
            get
            {
                bool diasCompletos = FechaDesde.TimeOfDay == TimeSpan.Zero && FechaHasta.Hour == 23 && FechaHasta.Minute == 59;
                string formato = diasCompletos ? "dd/MM/yyyy" : "dd/MM/yyyy HH:mm";
                return FechaDesde.ToString(formato, System.Globalization.CultureInfo.InvariantCulture) + " - " +
                    FechaHasta.ToString(formato, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        // Ventas al contado = todo lo que no es cuenta corriente = Efectivo + PagoElectronico + SinFormaPago.
        public decimal VentasContado { get; set; }
        public decimal Efectivo { get; set; }
        public List<ReporteBalanceDetalleVm> PagoElectronico { get; set; } = new List<ReporteBalanceDetalleVm>();
        public decimal VentasCuentaCorriente { get; set; }

        // Control: ventas al contado sin forma de pago reconocida. VentasSinFormaPago trae las primeras, para abrirlas.
        public decimal SinFormaPago { get; set; }
        public int CantidadSinFormaPago { get; set; }
        public List<ReporteBalanceDetalleVm> VentasSinFormaPago { get; set; } = new List<ReporteBalanceDetalleVm>();

        public List<ReporteBalanceDetalleVm> Compras { get; set; } = new List<ReporteBalanceDetalleVm>();
        public List<ReporteBalanceDetalleVm> Gastos { get; set; } = new List<ReporteBalanceDetalleVm>();

        public decimal KilosVendidos { get; set; }
        public decimal KilosVendidosPesables { get; set; }
        public int CantidadVentas { get; set; }
        public decimal Cobros { get; set; }
        public decimal Pagos { get; set; }
    }

    // Renglon del detalle (una forma de pago, un tipo de compra, una categoria de gasto o una venta por su numero).
    public class ReporteBalanceDetalleVm
    {
        public string Nombre { get; set; } = "";
        public decimal Total { get; set; }
    }

    // Una semana del grafico: el balance al contado y las ventas en cuenta corriente, que se suman solo si se elige.
    public class ReporteBalanceSemanaVm
    {
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }
        public decimal BalanceContado { get; set; }
        public decimal VentasCuentaCorriente { get; set; }
    }
}
