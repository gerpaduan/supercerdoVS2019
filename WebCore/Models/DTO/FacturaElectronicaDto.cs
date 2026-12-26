// Port de Web/Models/DTO/FacturaElectronicaDTO.cs y LineaVentaDto.cs -- solo los campos que usa
// el flujo "facturar sin venta" (VentasController.NuevaFacturaSinVenta/CrearVentaManualParaFactura/
// GenerarFactura/LimpiarLineasVentaManual, ver docs/DECISIONS.md, mini-spike AFIP).
using System;
using System.Collections.Generic;

namespace WebCore.Models.DTO
{
    public class FacturaElectronicaDto
    {
        public int IdVenta { get; set; }
        public int IdFactura { get; set; }

        // true si la factura ya emitida es de PRUEBA (se emitio en homologacion, sin validez fiscal).
        public bool EsPrueba { get; set; }

        public int CodTipoCbteAfip { get; set; }
        public string DescTipoCbteAfip { get; set; }
        public string LetraCbte { get; set; }
        public string PtoVtaAfip { get; set; }
        public string NroCbteAfip { get; set; }
        public DateTime? FechaEmisionAfip { get; set; }

        public string EmisorRazonSocial { get; set; }
        public string EmisorCUIT { get; set; }
        public string EmisorCondicionIVA { get; set; }
        public string EmisorDomicilio { get; set; }
        public string EmisorIngresosBrutos { get; set; }
        public string EmisorInicioActividad { get; set; }

        // Titulares fiscales (2026-10-09): titular con el que se factura (0 = el de la sucursal, que resuelve el
        // servidor), si es Responsable Inscripto y el domicilio tal como lo imprimen el PDF y el ticket.
        public int IdTitular { get; set; }
        public bool EmisorEsRRII { get; set; }
        // Condicion IVA numerica del cliente (2 = RI, 3 = monotributo...): con el emisor decide la letra, en servidor y en el modal.
        public int ClienteIdIva { get; set; }
        public string EmisorDomicilioTicket { get; set; }

        public string TipoDocAfip { get; set; }
        public string NroDocAfip { get; set; }
        public string RazonSocialAFIP { get; set; }
        public string CondicionIvaAFIP { get; set; }
        public string DomicilioAFIP { get; set; }
        public string Email { get; set; }
        public string Whatsapp { get; set; }

        public string CondicionVenta { get; set; }
        public string FormaPago { get; set; }
        public string DescItemUnitario { get; set; }
        public bool AgruparItemUnitario { get; set; }
        public string Observaciones { get; set; }

        public decimal PorcentajeFacturacion { get; set; }
        public decimal ImporteNetoGravado { get; set; }
        public decimal Iva { get; set; }
        public decimal ImporteTotal { get; set; }

        public string CAE { get; set; }
        public string FecVtoCAE { get; set; }

        public List<LineaVentaDto> Detalle { get; set; } = new List<LineaVentaDto>();
    }

    public class LineaVentaDto
    {
        public int IdLineaVenta { get; set; }
        public int IdCorte { get; set; }
        public long Codigo { get; set; }
        public string Descripcion { get; set; }
        public float CantKg { get; set; }
        public float PrecioKg { get; set; }
        public float Importe { get; set; }
        public float IdAlicuotaIva { get; set; }
        public float AlicuotaIva { get; set; }
        public float Bonificacion { get; set; }
        public int Estado { get; set; }
        public bool Balanza { get; set; }
        // Tara de balanza con que se peso la linea (2026-12-09, docs/DECISIONS.md "Taras de balanza"); null = sin tara.
        public decimal? TaraKg { get; set; }
        // Pesada de la balanza de donde salieron los kilos (2026-12-26, docs/DECISIONS.md "Historial de pesadas"); null si no se peso.
        // Texto y no Guid: un valor mal formado no puede hacer rechazar la venta.
        public string? IdPesada { get; set; }
        public int IndexAnulado { get; set; } = -1;
        public int IdExpendio { get; set; }
    }
}
