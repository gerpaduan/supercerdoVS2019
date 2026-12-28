using System;
using System.Collections.Generic;

namespace Entidades
{
    // Un renglon de los cuadros de "Visitas y publicidad": de donde llegaron o de que provincia.
    public class VisitasRenglon
    {
        public string Nombre { get; set; }
        public int Visitas { get; set; }
        public int Escribieron { get; set; }
    }

    // Lo que trajeron los comprobantes que envio un comercio por WhatsApp.
    public class VisitasComercio
    {
        public int IdEmpresa { get; set; }
        public string Comercio { get; set; }
        public int Links { get; set; }
        public int Abiertos { get; set; }
        public int Descargados { get; set; }
        public int Visitas { get; set; }
        public int Escribieron { get; set; }
    }

    // Visitas a la pagina de presentacion en un mes calendario (visitaweb). Los totales no incluyen los equipos que ya usan el sistema.
    public class VisitasResumen
    {
        public int Visitas { get; set; }
        public int IpDistintas { get; set; }
        public int Dispositivos { get; set; }
        public int Escribieron { get; set; }
        public int DelSistema { get; set; }          // equipos que ya abrieron el ingreso: aparte
        public DateTime? PrimeraVisita { get; set; } // desde cuando se cuenta (de toda la historia)
        public bool HayProvincias { get; set; }      // false: falta cargar ipprovincia
        public List<VisitasRenglon> Origenes { get; set; } = new List<VisitasRenglon>();
        public List<VisitasRenglon> Lugares { get; set; } = new List<VisitasRenglon>();
        public List<VisitasComercio> Comercios { get; set; } = new List<VisitasComercio>();
    }
}
