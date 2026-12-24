using System;
using System.Collections.Generic;

namespace WebCore.Models
{
    public class CompraEditVm
    {
        public int IdCompra { get; set; }

        // Version del registro al abrir la pantalla (Entidades.VersionEdicion): si otro lo guardo en el medio, no se pisa.
        public string? VersionEdicion { get; set; }

        // Generado fresco en cada GET de Editar.cshtml (nunca reutilizado entre cargas de
        // pagina). ComprasController.Guardar lo usa como clave de deduplicacion -- cualquier
        // reintento de ESTE mismo formulario queda bloqueado sin importar cuanto tiempo pase
        // entre uno y otro. Ver docs/DECISIONS.md.
        public string SubmissionToken { get; set; } = "";

        public string Origen { get; set; } = "layout";

        // Confirmacion del usuario para modificar una compra cuyo egreso de caja cae en una caja YA CERRADA (2026-10-06, ver
        // docs/DECISIONS.md "Cambios en cajas cerradas y reapertura"): Guardar responde requiereConfirmacion y compras.js
        // reenvia el formulario con ConfirmarCajaCerrada=true.
        public bool ConfirmarCajaCerrada { get; set; }

        // Fecha a un mes o más de hoy que el usuario confirmó (aviso de Negocio/FechaSospechosa.cs). Viaja la fecha y no un sí/no:
        // si después escribe otra, se vuelve a preguntar.
        public DateTime? FechaConfirmada { get; set; }

        public bool DesdePos { get; set; }

        // Origen "modal": embebida en un modal fuera del POS (Cta. Cte. de proveedor). Sin logica de caja.
        public bool EnModal { get; set; }

        public bool EsEdicion { get; set; }

        public long EmpresaCuit { get; set; }

        public bool PermiteMediaRes { get; set; }

        // Entidades.Empresa.EmpresaPropia (2026-09-15, ver docs/DECISIONS.md "Compras: Tipo Compra
        // y Media Res por rubro real de empresa"): gobierna si se muestra el selector "Tipo Compra"
        // en Editar.cshtml -- si es false, queda oculto y fijo en "Cortes"/"Producto".
        public bool EmpresaPropia { get; set; }

        public bool SucursalEditable { get; set; }

        public bool PuedeEditar { get; set; }

        public string TipoCompra { get; set; } = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.Cortes);

        public List<string> TiposCompraDisponibles { get; set; } = new List<string>();

        public int IdSucursal { get; set; }

        public string SucursalNombre { get; set; } = "";

        public DateTime FechaCompra { get; set; } = DateTime.Now;

        public int IdProveedor { get; set; }

        public string ProveedorNombre { get; set; } = "";

        public string ProveedorCuit { get; set; } = "";

        public bool EnCtaCte { get; set; }

        // Titular propio de la compra (alta; 2026-11-09, solo Postgres y solo con 2 o mas titulares). En una edicion se cambia desde
        // el modal Comprobantes, no desde este formulario.
        public int? IdTitular { get; set; }

        // "La factura vino con la mercaderia": en un alta, los datos de la factura se cargan junto con la compra.
        public bool ConFacturaProveedor { get; set; }
        public ComprobanteCompraFormVm FacturaProveedor { get; set; } = new ComprobanteCompraFormVm();

        public string NroRemito { get; set; } = "";

        public string Observaciones { get; set; } = "";

        public int? CantMedias { get; set; }

        public float? KgsMedias { get; set; }

        public string Creado { get; set; } = "";

        public string CreadoPor { get; set; } = "";

        public string Actualizado { get; set; } = "";

        public string ActualizadoPor { get; set; } = "";

        public List<CompraLineaVm> Lineas { get; set; } = new List<CompraLineaVm>();

        public int CantItems { get; set; }

        public float TotalKg { get; set; }

        public float TotalImporte { get; set; }

        public string DraftKey { get; set; } = "";
    }

    public class CompraLineaVm
    {
        public int Index { get; set; }

        public string TipoLinea { get; set; } = "";

        public int? IdCorte { get; set; }

        public long? Codigo { get; set; }

        public string CorteNombre { get; set; } = "";

        public float CantKgs { get; set; }

        public float PrecioKg { get; set; }

        public float PrecioVenta { get; set; }

        public bool ActualizarPrecioVenta { get; set; }

        public float Margen { get; set; }

        public float DescRecargo { get; set; }

        public float IvaCompra { get; set; }

        public bool Balanza { get; set; }

        public string NroTropa { get; set; } = "";

        public float KgMedia { get; set; }

        public float PrecioMedia { get; set; }

        public float TotalLinea { get; set; }

        public bool EsMediaRes => string.Equals(TipoLinea, "MediaRes", StringComparison.OrdinalIgnoreCase);
    }
}
