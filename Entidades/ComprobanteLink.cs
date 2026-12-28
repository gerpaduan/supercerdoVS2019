// Link publico para descargar el PDF de una venta, un expendio, una cuenta corriente o un pago, enviado por WhatsApp (tabla comprobantelink).
using System;

namespace Entidades
{
    public class ComprobanteLink
    {
        // Que registro se envio, y de que es IdOrigen.
        public const string OrigenVenta = "venta";
        public const string OrigenExpendio = "expendio";
        public const string OrigenCtaCte = "ctacte";   // IdOrigen = persona
        public const string OrigenPago = "pago";

        public const string DocumentoFactura = "factura";
        public const string DocumentoNotaCredito = "nc";
        public const string DocumentoDetalle = "detalle";
        public const string DocumentoPrecios = "precios";   // presupuesto sin cantidades ni totales
        public const string DocumentoResumen = "resumen";
        public const string DocumentoRecibo = "recibo";

        public const string EstadoVigente = "Vigente";
        public const string EstadoVencido = "Vencido";
        public const string EstadoAnulado = "Anulado";

        public int Id { get; set; }
        public string Origen { get; set; }
        public int IdOrigen { get; set; }
        public string CodigoHash { get; set; }

        // Que PDF se envio: una de las constantes Documento*.
        public string Documento { get; set; }

        // Lo que muestra la pagina publica.
        public string Comercio { get; set; }
        public string Comprobante { get; set; }
        // null: la pagina no los muestra (resumen de cuenta corriente, lista de precios).
        public DateTime? FechaComprobante { get; set; }
        public decimal? Total { get; set; }

        public string NombreArchivo { get; set; }
        public byte[] Pdf { get; set; }

        // 549 + 10 digitos.
        public string Telefono { get; set; }
        public int IdUsuario { get; set; }
        public string NombreUsuario { get; set; }
        public DateTime Creado { get; set; }
        public DateTime Vence { get; set; }

        // Vigente, Vencido o Anulado: lo calcula la base con su propia hora.
        public string Estado { get; set; }
        public int Descargas { get; set; }
        public DateTime? UltimaDescarga { get; set; }
    }
}
