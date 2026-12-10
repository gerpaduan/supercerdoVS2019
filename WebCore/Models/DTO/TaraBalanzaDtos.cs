using System;
using System.Collections.Generic;

namespace WebCore.Models.DTO
{
    // Lo que manda Scripts/app/pos-tara-registro.js al resolverse una advertencia de tara de balanza (ver docs/DECISIONS.md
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
        public string Confirmacion { get; set; } = "";       // ESPACIO | BOTON (solo con MotivoCierre CONFIRMADA)
        public decimal TaraKg { get; set; }
        public double? SegundosDesdeEvento { get; set; }   // desde que se taro o se movio la bolsa, al momento de advertir
        public double SegundosDesdeAdvertencia { get; set; } // desde la advertencia hasta el envio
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
