using System.Collections.Generic;

namespace WebCore.Models
{
    public class DispositivosSegurosIndexVm
    {
        public bool PuedeAdministrar { get; set; }
        public List<Entidades.DispositivoSeguro> Items { get; set; } = new List<Entidades.DispositivoSeguro>();

        // Solicitudes de autorizacion de dispositivo pendientes (2026-10-02, Fase 1c): las crean los
        // usuarios desde la pantalla "dispositivo no autorizado" del login; el admin las aprueba o rechaza.
        public List<Entidades.DispositivoSolicitud> Solicitudes { get; set; } = new List<Entidades.DispositivoSolicitud>();

        // Cobro con Mercado Pago Point (etapa 3, 2026-12-15): sucursal y Point predeterminado de cada PC. null = la empresa
        // no tiene Points cargados (la seccion no se muestra).
        public List<DispositivoPointFilaVm>? Points { get; set; }
        public List<DispositivoPointOpcionVm> PointsOpciones { get; set; } = new List<DispositivoPointOpcionVm>();
        public List<DispositivoPointOpcionVm> Sucursales { get; set; } = new List<DispositivoPointOpcionVm>();
    }

    public class DispositivoPointFilaVm
    {
        public int IdDispositivo { get; set; }
        public string Descripcion { get; set; } = "";
        public int? IdSucursal { get; set; }
        public int? IdPointPredeterminado { get; set; }
    }

    // Opcion de un desplegable: Points (con su sucursal, para filtrar) o sucursales.
    public class DispositivoPointOpcionVm
    {
        public int Id { get; set; }
        public string Nombre { get; set; } = "";
        public int? IdSucursal { get; set; }
    }
}
