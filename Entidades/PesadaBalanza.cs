// Historial de pesadas de la balanza: cada pesada que detecto el agente de una PC (tabla pesadabalanza), en que venta termino
// (pesadaventa) y lo que muestra la pantalla "Pesadas de la balanza". Solo Postgres. Reglas: Negocio.PesadaBalanza. Ver
// docs/03-modulos/balanzas-e-impresoras.md "Historial de pesadas".
using System;
using System.Collections.Generic;

namespace Entidades
{
    // En que termino una pesada.
    public enum ResultadoPesada
    {
        // No se cargo en ninguna venta.
        SinVenta,
        // Se cargo en una venta que sigue en pie.
        Vendida,
        // Se cargo y despues se quito la linea, o se anulo la venta.
        Anulada,
        // Se peso desde Stock, Movimientos, Elaborados o Expendios: no tenia que terminar en una venta.
        OtraPantalla
    }

    public class PesadaBalanza
    {
        // Nombres que manda cada pantalla (carnisys.balanza.js, opcion "pantalla").
        public const string PantallaVentas = "ventas";
        public const string PantallaVentasSinConexion = "ventas-sin-conexion";
        public const string PantallaInicio = "inicio";
        public const string PantallaExpendios = "expendios";
        public const string PantallaElaborados = "elaborados";
        public const string PantallaMovimientos = "movimientos";
        public const string PantallaStock = "stock";

        // Lo genera el agente.
        public Guid Codigo { get; set; }
        // Historial del agente en esa PC: cambia si alguien lo borra.
        public Guid Instalacion { get; set; }
        public string Equipo { get; set; } = "";
        public string Marca { get; set; } = "";
        public long Numero { get; set; }
        // Habia una pantalla del sistema leyendo la balanza. Con y sin pantalla llevan numeraciones separadas.
        public bool ConPantalla { get; set; }

        public int IdSucursal { get; set; }
        public string Sucursal { get; set; } = "";
        // null: no habia ninguna pantalla abierta.
        public int? IdOperador { get; set; }
        public string Operador { get; set; } = "";
        public string Pantalla { get; set; }

        // Productos que estuvieron en pantalla con el peso quieto, en orden.
        public List<ProductoPesada> Productos { get; set; } = new List<ProductoPesada>();

        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        // Mayor peso quieto, en kg.
        public decimal Peso { get; set; }
        // Pesos quietos en orden ("1,670 -> 1,115").
        public List<decimal> Tramos { get; set; } = new List<decimal>();

        public List<PesadaVenta> Ventas { get; set; } = new List<PesadaVenta>();
        public ResultadoPesada Resultado { get; set; }
        // Caja del operador en ese momento; null si no se encontro.
        public int? IdCierreCaja { get; set; }

        // Pesadas que faltan justo antes de esta (salto en la numeracion).
        public long FaltanAntes { get; set; }
        // El agente de esta PC empezo un historial nuevo con esta pesada.
        public bool HistorialReiniciado { get; set; }
    }

    public class ProductoPesada
    {
        public long Codigo { get; set; }
        // "" si el producto ya no existe.
        public string Nombre { get; set; } = "";
    }

    // Linea de una venta que se cargo con una pesada.
    public class PesadaVenta
    {
        public Guid CodigoPesada { get; set; }
        public int IdVenta { get; set; }
        public long Codigo { get; set; }
        public string Producto { get; set; } = "";
        public decimal Kg { get; set; }
        // La linea se quito, o la venta se anulo o se borro.
        public bool Anulada { get; set; }
        // La venta todavia existe (se puede abrir).
        public bool VentaExiste { get; set; }
    }

    // Filtro de la pantalla. 0 o vacio: todos.
    public class PesadasFiltro
    {
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public int IdSucursal { get; set; }
        public int IdOperador { get; set; }
        public string Equipo { get; set; } = "";
    }

    // Suma de pesadas sin venta de una caja o de un dia.
    public class TotalPesadasVm
    {
        public DateTime Dia { get; set; }
        public int? IdCierreCaja { get; set; }
        public string Operador { get; set; } = "";
        public string Sucursal { get; set; } = "";
        public int Cantidad { get; set; }
        public decimal Kg { get; set; }
    }

    public class PesadasResultadoVm
    {
        // Lo que se muestra: solo sin venta o anuladas, o todas; de la mas nueva a la mas vieja.
        public List<PesadaBalanza> Filas { get; set; } = new List<PesadaBalanza>();
        // Cuantas quedaron afuera por el tope de filas.
        public int FilasOmitidas { get; set; }
        public int TotalPesadas { get; set; }
        public TotalPesadasVm SinVenta { get; set; } = new TotalPesadasVm();
        public TotalPesadasVm Anuladas { get; set; } = new TotalPesadasVm();
        public List<TotalPesadasVm> PorDia { get; set; } = new List<TotalPesadasVm>();
        public List<TotalPesadasVm> PorCaja { get; set; } = new List<TotalPesadasVm>();
        // Avisos sobre el propio historial (pesadas que faltan, historial reiniciado).
        public List<string> Avisos { get; set; } = new List<string>();
        // Desde cuando hay pesadas guardadas con ese filtro de sucursal; null = todavia ninguna.
        public DateTime? PrimeraPesada { get; set; }
    }
}
