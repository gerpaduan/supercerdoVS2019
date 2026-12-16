using System;

namespace Entidades
{
    // Point (terminal) de Mercado Pago de un titular (tabla mp_points). Mercado Pago Point por titular, etapa 2
    // (2026-12-15) -- detalle en docs/03-modulos/mercadopago-point.md.
    public class MpPoint
    {
        public const string OrigenApi = "api";
        public const string OrigenManual = "manual";
        // Modos de la terminal segun Mercado Pago (terminals/v1). Solo PDV recibe el monto desde CarniSys.
        public const string ModoPdv = "PDV";

        public int Id { get; set; }
        public int IdEmpresa { get; set; }
        public int IdTitular { get; set; }
        public int? IdSucursal { get; set; }
        // Id de hardware "TIPO__SERIAL" (config.point.terminal_id). null mientras el aparato no se vinculo a su caja.
        public string TerminalIdMp { get; set; }
        public string Alias { get; set; }
        // Habilitado para cobrar desde el POS (decision del admin; requiere modo PDV).
        public bool Activo { get; set; }
        public string ModoOperacion { get; set; }
        public string StoreIdMp { get; set; }
        public string PosIdMp { get; set; }
        public string ExternalPosIdMp { get; set; }
        public string Origen { get; set; } = OrigenApi;
        public DateTime? UltimaPruebaUtc { get; set; }
        public string UltimaPruebaResultado { get; set; }
        public DateTime CreadoUtc { get; set; }
        public DateTime ActualizadoUtc { get; set; }

        public bool Vinculado => !string.IsNullOrEmpty(TerminalIdMp);
        public bool EnModoPdv => string.Equals(ModoOperacion, ModoPdv, StringComparison.OrdinalIgnoreCase);
    }

    // "Sucursal de Mercado Pago" (store) creada en la cuenta de un titular para una sucursal de CarniSys (mp_tiendas).
    public class MpTienda
    {
        public int Id { get; set; }
        public int IdEmpresa { get; set; }
        public int IdTitular { get; set; }
        public int IdSucursal { get; set; }
        public string StoreIdMp { get; set; }
        public string ExternalId { get; set; }
        public string Nombre { get; set; }
        public string Calle { get; set; }
        public string Numero { get; set; }
        public string Ciudad { get; set; }
        public string Provincia { get; set; }
        public decimal Latitud { get; set; }
        public decimal Longitud { get; set; }
        public string Referencia { get; set; }
        public int IdUsuario { get; set; }
        public DateTime CreadoUtc { get; set; }
    }

    // Intento de cobro con Mercado Pago (mp_cobros). En la etapa 2 solo se usa para la prueba de $1 (Modo = prueba);
    // la etapa 3 lo usa para los cobros del POS.
    public class MpCobro
    {
        public const string ModoIntegrado = "integrado";
        public const string ModoManual = "manual";
        public const string ModoPrueba = "prueba";

        // Estados propios (CHECK ck_mp_cobros_estado). "creada" y "en_point" son los abiertos.
        public const string EstadoCreada = "creada";
        public const string EstadoEnPoint = "en_point";
        public const string EstadoAprobada = "aprobada";
        public const string EstadoRechazada = "rechazada";
        public const string EstadoCancelada = "cancelada";
        public const string EstadoVencida = "vencida";
        public const string EstadoAccionRequerida = "accion_requerida";
        public const string EstadoRevisar = "revisar";
        public const string EstadoDevuelta = "devuelta";
        // Cobro manual (el cajero tipeo el monto en el Point): queda registrado para la conciliacion (etapa 3).
        public const string EstadoManual = "manual";

        public const string FormaDebito = "Debito";
        public const string FormaCredito = "Credito";
        public const string FormaQr = "Qr";

        public int Id { get; set; }
        public int IdEmpresa { get; set; }
        public int IdSucursal { get; set; }
        public int IdTitular { get; set; }
        public int? IdPoint { get; set; }
        public int? IdDispositivo { get; set; }
        public int IdUsuario { get; set; }
        public string Modo { get; set; }
        public decimal Monto { get; set; }
        public string FormaPago { get; set; }
        public string Estado { get; set; }
        public string StatusDetail { get; set; }
        public DateTime? ExpiraUtc { get; set; }
        public Guid IdempotencyKey { get; set; }
        public string MpOrderId { get; set; }
        public string ExternalReference { get; set; }
        public string PaymentIdMp { get; set; }
        public decimal? MontoAprobado { get; set; }
        public string TarjetaMarca { get; set; }
        public string TarjetaUltimos4 { get; set; }
        public int? Cuotas { get; set; }
        public string Snapshot { get; set; } = "{}";
        // ClientId del carrito del POS: la venta se graba con agregarVentaConClave y esa clave (nunca se duplica).
        public string ClientIdVenta { get; set; }
        public string NroOperacionManual { get; set; }
        public int? IdVenta { get; set; }
        // Titular con el que se emitio la factura de la venta (si difiere del que cobro, queda auditado).
        public int? IdTitularFactura { get; set; }
        // Cuando el POS levanto el resultado (paso a facturacion). NULL = aprobado sin recoger.
        public DateTime? RecogidoUtc { get; set; }
        public DateTime? UltimaConsultaMpUtc { get; set; }
        // Por que no se pudo crear la venta de un cobro aprobado (se reintenta desde la pantalla de cobros).
        public string ErrorVenta { get; set; }
        public string PaymentIdConciliado { get; set; }
        public string Conciliacion { get; set; }
        // La venta se creo con la caja del vendedor ya cerrada (se marca en la conciliacion).
        public bool CajaCerrada { get; set; }
        public DateTime CreadoUtc { get; set; }
        public DateTime ActualizadoUtc { get; set; }

        public bool Abierto => Estado == EstadoCreada || Estado == EstadoEnPoint;

        // Estados en los que el cobro ya no cambia por un aviso de Mercado Pago (salvo una devolucion posterior).
        public bool Final => !Abierto && Estado != EstadoAccionRequerida;
    }

    // Cambio de estado de un cobro con su auditoria (una fila en mp_cobros_eventos).
    public class MpCobroCambio
    {
        public string EstadoNuevo { get; set; }
        public string StatusDetail { get; set; }
        public string PaymentIdMp { get; set; }
        public decimal? MontoAprobado { get; set; }
        public string TarjetaMarca { get; set; }
        public string TarjetaUltimos4 { get; set; }
        public int? Cuotas { get; set; }
        // pos | webhook | consulta | job | admin (CHECK ck_mp_cobros_eventos_origen).
        public string Origen { get; set; }
        public int? IdUsuario { get; set; }
        // Texto de auditoria: nunca tokens ni datos completos de tarjeta.
        public string Detalle { get; set; }
    }
}

namespace Entidades
{
    // Una diferencia de la conciliacion diaria (mp_conciliacion_items), para que la revise el admin.
    public class MpConciliacionItem
    {
        public const string TipoAprobadoSinVenta = "aprobado_sin_venta";
        public const string TipoPagoSinCobro = "pago_sin_cobro";
        public const string TipoMontoDistinto = "monto_distinto";
        public const string TipoCajaCerrada = "caja_cerrada";
        public const string TipoManualProbable = "manual_probable";
        public const string TipoManualSinCoincidencia = "manual_sin_coincidencia";
        public const string TipoVentaAnulada = "venta_anulada";

        public long Id { get; set; }
        public int IdEmpresa { get; set; }
        public int IdTitular { get; set; }
        public DateTime Fecha { get; set; }
        public string Tipo { get; set; }
        public int? IdCobro { get; set; }
        public int? IdVenta { get; set; }
        public string PaymentIdMp { get; set; }
        public decimal? MontoMp { get; set; }
        public decimal? MontoCarniSys { get; set; }
        public string Detalle { get; set; }
        public DateTime? RevisadoUtc { get; set; }
        public int? IdUsuarioRevisado { get; set; }
    }

    // Aviso (webhook) de Mercado Pago tal como llego (mp_webhook_eventos, sin RLS: no tiene datos personales).
    public class MpWebhookEvento
    {
        public long Id { get; set; }
        public DateTime RecibidoUtc { get; set; }
        public string XRequestId { get; set; }
        public string DataId { get; set; }
        public string Tipo { get; set; }
        public string Accion { get; set; }
        public string Cuerpo { get; set; }
        public bool FirmaValida { get; set; }
        public int Intentos { get; set; }
        public string Error { get; set; }
    }

    // Configuracion de Points de una PC autorizada (columnas mp de dispositivosseguros).
    public class MpDispositivoConfig
    {
        public int IdDispositivo { get; set; }
        public string Descripcion { get; set; }
        public int? IdSucursal { get; set; }
        public int? IdPointPredeterminado { get; set; }
    }
}
