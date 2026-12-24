// Port de Web/Models/CompraIndexVm.cs (ver docs/DECISIONS.md, migracion ASP.NET Core, Modulo 4).
using System;
using System.Collections.Generic;
using System.Data;

namespace WebCore.Models
{
    public class CompraIndexVm
    {
        public DataTable Compras { get; set; } = new DataTable();
        public Dictionary<int, CompraIndexDetalleVm> Detalles { get; set; } = new Dictionary<int, CompraIndexDetalleVm>();
    }

    public class CompraIndexDetalleVm
    {
        public int IdCompra { get; set; }
        public DateTime? FechaCompra { get; set; }
        public string NumeroDocumento { get; set; } = "";
        public string Proveedor { get; set; } = "";
        public string TipoCompra { get; set; } = "";
        public float Cantidad { get; set; }
        public int CantidadMedias { get; set; }
        public float Total { get; set; }
        public string Sucursal { get; set; } = "";
        public string Observaciones { get; set; } = "";
        public string Estado { get; set; } = "";
        public bool EnCtaCte { get; set; }
        public int? IdCompraVinculada { get; set; }
        public DateTime? FechaCompraVinculada { get; set; }
        public string ProveedorCompraVinculada { get; set; } = "";
        public int? CantMediasCompraVinculada { get; set; }
        public float? KgsCompraVinculada { get; set; }
        public string EstadoCompraVinculada { get; set; } = "";
        public int? IdPesajeRelacionado { get; set; }
        public int? IdAjusteRelacionado { get; set; }
        public DateTime? FechaPesajeRelacionado { get; set; }
        public string ProveedorPesajeRelacionado { get; set; } = "";
        public int? CantMediasPesajeRelacionado { get; set; }
        public float? KgsPesajeRelacionado { get; set; }
        public string EstadoPesajeRelacionado { get; set; } = "";
        public bool EsPesaje { get; set; }
        public bool EsAjuste { get; set; }
        public bool CompraVinculadaEsPesaje { get; set; }
        // Unificar pesajes en un Cierre Stock (2026-11-26): la fila es un cierre / el pesaje esta unificado en un cierre.
        public bool EsCierre { get; set; }
        public bool CompraVinculadaEsCierre { get; set; }
        public List<int> PesajesHijosVinculadosIds { get; set; } = new List<int>();
        // Control de stock (2026-12-24 (c)): la fila es un control / es un ajuste que salió de un control. Falta y Sobra quedan
        // en null si no hay con qué comparar o si el usuario no tiene el permiso de ver la diferencia.
        public bool EsControl { get; set; }
        public bool OrigenEsControl { get; set; }
        public decimal? ControlFalta { get; set; }
        public decimal? ControlSobra { get; set; }
        public string UsuarioCreacion { get; set; } = "";
        public DateTime? FechaCreacion { get; set; }
        public string UsuarioActualizacion { get; set; } = "";
        public DateTime? FechaActualizacion { get; set; }
        public List<StockLineaDetalleVm> Lineas { get; set; } = new List<StockLineaDetalleVm>();
    }

    public class StockLineaDetalleVm
    {
        public string Codigo { get; set; } = "";
        public string Producto { get; set; } = "";
        public string CantidadKgTexto { get; set; } = "";
        public string Signo { get; set; } = "";
        public string Observacion { get; set; } = "";
        public bool Balanza { get; set; }
        // Tara de la balanza en kg ("1,040"); vacio = sin tara. Hoy solo la completa el detalle de Stock.
        public string TaraTexto { get; set; } = "";
        public string CreadoTexto { get; set; } = "";
        public decimal CantidadKg { get; set; }
        // Ajuste que salió de un control: lo calculado y su constancia (vacíos en el resto).
        public string CalculadoTexto { get; set; } = "";
        public string ConstanciaTexto { get; set; } = "";
        public bool ModificadoAMano { get; set; }
    }
}
