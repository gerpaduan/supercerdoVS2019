// Modelos de la pantalla "¿Con qué código se vendió el faltante?" (AnalisisFaltante/Index y su resultado parcial).
// Los datos del análisis en sí son de Entidades (AnalisisFaltanteResultadoVm); acá solo van listas de la pantalla y el
// estado inicial del formulario. Ayuda: docs/11-manual-de-uso/pantallas/AnalisisFaltante.Index.md.
using System;
using System.Collections.Generic;

namespace WebCore.Models
{
    public class AnalisisFaltanteViewModel
    {
        public bool Disponible { get; set; }
        public string Mensaje { get; set; } = "";

        public List<AnalisisFaltanteSucursalVm> Sucursales { get; set; } = new List<AnalisisFaltanteSucursalVm>();
        // Cierres de stock de todas las sucursales, del más nuevo al más viejo (la vista filtra por sucursal).
        public List<AnalisisFaltanteCierreVm> Cierres { get; set; } = new List<AnalisisFaltanteCierreVm>();
        public List<Entidades.ProductoAnalisisVm> Productos { get; set; } = new List<Entidades.ProductoAnalisisVm>();

        // Estado inicial del formulario (viene del botón de Cierre Stock o de la sucursal del usuario).
        public int IdSucursal { get; set; }
        public string DesdeValor { get; set; } = "";
        public string HastaValor { get; set; } = "";
        // true si desde/hasta no son cierres de la sucursal: se muestran como fechas libres.
        public bool FechasLibres { get; set; }
        public long Codigo { get; set; }
        public string Cantidad { get; set; } = "";
        public int MargenGramos { get; set; }
        public int MargenUnidades { get; set; }
        public int DesvioPorcPromedio { get; set; }
        // true si llegaron sucursal y fechas: la pantalla analiza sola al abrir.
        public bool AnalizarAlAbrir { get; set; }
    }

    public class AnalisisFaltanteSucursalVm
    {
        public int IdSucursal { get; set; }
        public string Nombre { get; set; } = "";
    }

    public class AnalisisFaltanteCierreVm
    {
        public int IdSucursal { get; set; }
        public DateTime Fecha { get; set; }
        // Fecha exacta (con milisegundos) para que el balance sea el mismo que el de Reportes.
        public string Valor { get; set; } = "";
        public string Texto { get; set; } = "";
    }

    // Modelo del resultado parcial (AnalisisFaltante/_Resultado).
    public class AnalisisFaltanteResultadoPantallaVm
    {
        public Entidades.AnalisisFaltanteResultadoVm? Resultado { get; set; }
        // Error de validación o de consulta (si hay, no hay resultado).
        public string Mensaje { get; set; } = "";
        public string Sucursal { get; set; } = "";
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        // No se pudo leer el historial de pesadas (el resto del análisis está bien).
        public bool PesadasConError { get; set; }
    }
}
