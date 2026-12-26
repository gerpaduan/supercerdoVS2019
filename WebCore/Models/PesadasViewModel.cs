// Modelo de la pantalla "Pesadas de la balanza" (PesadasController).
using System;
using System.Collections.Generic;

namespace WebCore.Models
{
    public class PesadasViewModel
    {
        // Motivo por el que no hay nada para mostrar (sin las tablas o con SQL Server); vacio = disponible.
        public string Mensaje { get; set; } = "";
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }
        public int DiasMaximos { get; set; }
        public int IdSucursal { get; set; }
        public int IdVendedor { get; set; }
        public string Equipo { get; set; } = "";
        public bool VerTodas { get; set; }
        public int DiasRetencion { get; set; }

        public List<KeyValuePair<int, string>> Sucursales { get; set; } = new();
        public List<KeyValuePair<int, string>> Vendedores { get; set; } = new();
        // PC y marca de su balanza.
        public List<KeyValuePair<string, string>> Equipos { get; set; } = new();

        public Entidades.PesadasResultadoVm Resultado { get; set; } = new();
    }
}
