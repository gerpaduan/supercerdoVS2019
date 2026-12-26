// Pesadas que el navegador le pide al agente de balanza (GET /pesadas) y sube tal cual a Ventas/RegistrarPesadas.
using System;
using System.Collections.Generic;

namespace WebCore.Models.DTO
{
    public class RegistrarPesadasRequest
    {
        public Guid Instalacion { get; set; }
        public string? Equipo { get; set; }
        // Hora de la PC al responder el agente.
        public DateTime Ahora { get; set; }
        public List<PesadaDto>? Pesadas { get; set; }
    }

    public class PesadaDto
    {
        public Guid Id { get; set; }
        public long Numero { get; set; }
        public bool ConPantalla { get; set; }
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public decimal Peso { get; set; }
        public List<decimal>? Tramos { get; set; }
        public string? Marca { get; set; }
        public string? Pantalla { get; set; }
        public int IdSucursal { get; set; }
        public int IdUsuario { get; set; }
        public List<long>? Productos { get; set; }
    }
}
