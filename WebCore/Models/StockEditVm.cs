using System;
using System.Collections.Generic;

namespace WebCore.Models
{
    public class StockEditVm
    {
        // Fecha a un mes o más de hoy que el usuario confirmó (ver CompraEditVm.FechaConfirmada).
        public DateTime? FechaConfirmada { get; set; }

        public int IdCompra { get; set; }

        // Version del registro al abrir la pantalla (Entidades.VersionEdicion): si otro lo guardo en el medio, no se pisa.
        public string? VersionEdicion { get; set; }

        public bool EsEdicion { get; set; }
        public bool SoloLecturaInicial { get; set; }
        public bool PuedeHabilitarEdicion { get; set; }

        public string TipoCompra { get; set; } = "";

        public int IdSucursal { get; set; }

        public string SucursalNombre { get; set; } = "";

        public DateTime FechaCompra { get; set; }

        public string Observaciones { get; set; } = "";

        public string Estado { get; set; } = "";

        // Quien esta operando esta pantalla ahora -- con la cuenta de produccion, es el
        // operador real ya seleccionado antes de entrar (ver StockController.Editar,
        // docs/DECISIONS.md), no "User Produccion". Mismo campo que ya usan Movimientos y
        // Elaborados.
        public string UsuarioNombre { get; set; } = "";

        public int IdProveedor { get; set; }

        public string ProveedorNombre { get; set; } = "";

        public string ProveedorCuit { get; set; } = "";

        public int? CantMedias { get; set; }

        public float? KgsMedias { get; set; }

        public bool GuardarSinPesaje { get; set; }

        // El usuario confirmo (aviso de stock.js) guardar un pesaje con Cant.Medias y/o Kgs.Medias en cero porque no
        // los sabe todavia. Distinto de GuardarSinPesaje («Solo productos»): aca el proveedor y los vinculos se conservan.
        public bool ConfirmaMediasEnCero { get; set; }

        public string Creado { get; set; } = "";

        public string CreadoPor { get; set; } = "";

        public string Actualizado { get; set; } = "";

        public string ActualizadoPor { get; set; } = "";

        public int? IdPesajeAjustado { get; set; }

        public DateTime? FechaCompraVinculada { get; set; }

        public string ProveedorCompraVinculada { get; set; } = "";

        public int? CantMediasCompraVinculada { get; set; }

        public float? KgsCompraVinculada { get; set; }

        public string EstadoCompraVinculada { get; set; } = "";

        public bool CompraVinculadaEsPesaje { get; set; }

        // El idPesajeAjustado de este pesaje apunta a un Cierre Stock: el pesaje esta unificado en ese cierre (2026-11-26).
        public bool CompraVinculadaEsCierre { get; set; }

        public DateTime? FechaPesajeAjustado { get; set; }

        public string ProveedorPesajeAjustado { get; set; } = "";

        public int? CantMediasPesajeAjustado { get; set; }

        public float? KgsPesajeAjustado { get; set; }

        public string EstadoPesajeAjustado { get; set; } = "";

        // Control de stock (docs/DECISIONS.md 2026-12-24 (c)). Ajuste ya generado por este control (0 = ninguno).
        public int IdAjusteControl { get; set; }

        // Este ajuste salió de un control de stock: IdPesajeAjustado apunta al control y las líneas llevan constancia.
        public bool EsAjusteDeControl { get; set; }

        // La pantalla pidió «Generar ajuste»: después de guardar el control se vuelve a abrir con esa ventana.
        public bool AbrirAjuste { get; set; }

        public List<StockLineaVm> Lineas { get; set; }

        public List<int> PesajesVinculadosIds { get; set; }

        public int CantItems { get; set; }

        public float TotalKg { get; set; }

        public string DraftKey { get; set; } = "";

        // Borrador en servidor (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/
        // Embutidos"): clientId del formulario, para que StockController.Guardar marque el borrador
        // como FINALIZADA al confirmar. A diferencia de Compras/Movimientos/Elaborados (AJAX, el JS
        // llama a marcarFinalizado tras recibir la respuesta), Stock guarda con un POST tradicional
        // (RedirectToAction) sin callback en el navegador -- por eso viaja como hidden y se resuelve
        // del lado del servidor, no del cliente.
        public string BorradorGenericoClientId { get; set; } = "";

        public StockEditVm()
        {
            TipoCompra = Entidades.Compra.tipoCompraToString(Entidades.Compra.tipoCompraEnum.IngresoStock);
            FechaCompra = DateTime.Now;
            Lineas = new List<StockLineaVm>();
            PesajesVinculadosIds = new List<int>();
        }
    }

    public class StockLineaVm
    {
        public int Index { get; set; }

        public int? IdCorte { get; set; }

        public long? Codigo { get; set; }

        public string Producto { get; set; } = "";

        public float CantKgs { get; set; }

        public bool Balanza { get; set; }

        // Tara de balanza de la linea en gramos (0 = sin tara). Entero para que viaje sin depender de la coma decimal.
        public int TaraGramos { get; set; }

        public string CreadoTexto { get; set; } = "";

        public bool Pesable { get; set; }

        public int? IdPesajeVinculado { get; set; }

        public string PesajeVinculadoTexto { get; set; } = "";

        public bool NoContado { get; set; }

        // Solo para mostrar en un ajuste que salió de un control: lo que calculó el sistema y quién lo cambió. No se leen del
        // formulario al guardar (Negocio.ControlStock.ConservarConstancia).
        public decimal? CantCalculada { get; set; }
        public string ConstanciaTexto { get; set; } = "";
    }
}
