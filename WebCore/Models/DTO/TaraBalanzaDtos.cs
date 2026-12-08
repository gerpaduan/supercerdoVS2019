using System;
using System.Collections.Generic;

namespace WebCore.Models.DTO
{
    // Lo que manda Scripts/app/pos-tara-registro.js al cerrarse un episodio de tara de balanza (ver docs/DECISIONS.md
    // "Taras de balanza"). Nada de esto se toma como verdad para precios ni horas: el servidor re-resuelve el producto por
    // codigo y calcula las horas con el reloj de la base.
    public class TaraBalanzaRequest
    {
        public Guid IdEpisodio { get; set; }
        public string Pantalla { get; set; } = "";
        public int IdSucursalPOS { get; set; }
        public string PosInstanceId { get; set; } = "";
        public string Tipo { get; set; } = "";
        public string MotivoCierre { get; set; } = "";
        public decimal TaraKg { get; set; }
        public bool TaraObservada { get; set; }
        public decimal NegativoMaxKg { get; set; }
        public bool CortadaAntesDeLaTara { get; set; }
        public bool TaraBorradaEnNegativo { get; set; }
        public int Cruces { get; set; }
        public double? SegundosDesdeTara { get; set; }
        public double SegundosDesdeNegativo { get; set; }
        public double? SegundosDesdePrimerCruce { get; set; }
        public double SegundosDesdeFin { get; set; }
        public List<TaraBalanzaLineaRequest> Lineas { get; set; } = new();
    }

    public class TaraBalanzaLineaRequest
    {
        public string Estado { get; set; } = "";
        public string Codigo { get; set; } = "";
        public decimal Kg { get; set; }
        public Guid? ClientId { get; set; }
        public double SegundosAtras { get; set; }
    }
}
