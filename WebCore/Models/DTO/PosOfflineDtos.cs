// Pedidos que manda el POS sin conexion al subir lo que hizo mientras no habia red (2026-11-26). Ver
// VentasController.PosOffline.cs y docs/03-modulos/ventas-y-pos.md "POS sin conexion".
using System;
using System.Collections.Generic;

namespace WebCore.Models.DTO
{
    // Una venta hecha sin conexion. Todo lo que trae es dato del navegador: el servidor valida (Negocio.VentaOffline),
    // re-resuelve cada producto por codigo y nunca confia en la sucursal ni en el vendedor sin compararlos con la sesion.
    public class SincronizarVentaOfflineRequest
    {
        // Codigo unico de la venta generado en la PC: hace idempotente la subida.
        public Guid ClientId { get; set; }

        // Pestana de POS (para resolver el operador con la cuenta compartida de produccion).
        public string? PosInstanceId { get; set; }

        // Vendedor que entro con PIN sin conexion. Tiene que ser el operador de la sesion que sube.
        public int IdVendedor { get; set; }

        public int IdSucursalPOS { get; set; }
        public int IdPersona { get; set; }

        // Hora de la venta en la PC (la venta se graba con esta fecha).
        public DateTime FechaLocal { get; set; }

        public string? FormaPago { get; set; }
        public bool EsPagoMixto { get; set; }
        public decimal Efectivo { get; set; }
        public string? Observaciones { get; set; }

        // 'sinred', 'sininternet' o 'servidor' (ver pos-offline-red.js).
        public string? CausaCorte { get; set; }

        // Version del catalogo con la que se vendio (para revisar diferencias de precio).
        public string? VersionCatalogo { get; set; }

        // Codigo del borrador que la PC subio mientras armaba esta venta (ver SincronizarBorradorOfflineRequest): al
        // registrarse la venta ese borrador queda FINALIZADO y deja de figurar como venta abandonada.
        public Guid? BorradorId { get; set; }

        public List<LineaVentaOfflineDto>? Lineas { get; set; }
    }

    // Venta sin conexion que se armo y NO se termino (abandonada, o recien en curso al cerrarse la pagina): la PC la sube
    // como "venta sin cerrar" para que quede rastro en el servidor (2026-12-25, ver docs/DECISIONS.md). Solo Postgres.
    // Todo es dato del navegador: el servidor valida tamano y forma, y las horas de la base son las de recepcion; las de
    // la PC viajan dentro de Payload (inicioPc, ultimaSenalPc, eventosPc) y se muestran como tales.
    public class SincronizarBorradorOfflineRequest
    {
        // Codigo estable del carrito en la PC (no es el de la venta): idempotente, cada subida pisa la anterior.
        public Guid ClientId { get; set; }
        public string? PosInstanceId { get; set; }
        public int IdVendedor { get; set; }
        public int IdSucursalPOS { get; set; }

        // Carrito con la misma forma que POSDraft (lineas[], idPersona, razonSocial, observaciones) mas origen,
        // inicioPc, ultimaSenalPc y eventosPc.
        public System.Text.Json.JsonElement Payload { get; set; }
    }

    public class LineaVentaOfflineDto
    {
        public long Codigo { get; set; }
        public decimal CantKg { get; set; }
        public decimal PrecioKg { get; set; }
        public decimal Bonificacion { get; set; }
        public bool Balanza { get; set; }
        // Igual que LineaVentaDto.IdPesada.
        public string? IdPesada { get; set; }

        // Linea anulada en el carrito (misma convencion que LineaVentaDto.Estado / IndexAnulado del POS online).
        public int Estado { get; set; }
        public int IndexAnulado { get; set; } = -1;

        // De donde salio el precio: 'catalogo' (lista con factor de forma de pago), 'etiqueta' (precio impreso en la
        // etiqueta de balanza) o 'generico' (codigo generico con precio cargado a mano). Solo 'catalogo' se compara
        // contra la lista del servidor.
        public string? OrigenPrecio { get; set; }
    }

    // "Sigo aca" de una PC con sesion (2026-12-26, ver Negocio.PosInstalacion): el codigo de instalacion del navegador y los
    // ratos que su POS estuvo sin conexion.
    public class ContactoPosOfflineRequest
    {
        public Guid InstallId { get; set; }

        // El POS se uso alguna vez en este navegador.
        public bool UsadaEnPos { get; set; }

        // Ultimo que opero el POS en esta PC (0: ninguno).
        public int IdVendedor { get; set; }

        public List<CortePosOfflineDto>? Cortes { get; set; }
    }

    public class CortePosOfflineDto
    {
        public Guid IdCorte { get; set; }
        public int IdVendedor { get; set; }
        public int IdSucursal { get; set; }

        // Horas de la PC.
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public string? Causa { get; set; }
    }

    // Apertura de caja hecha sin conexion.
    public class SincronizarAperturaCajaOfflineRequest
    {
        public Guid ClientId { get; set; }
        public string? PosInstanceId { get; set; }
        public int IdVendedor { get; set; }
        public int IdSucursalPOS { get; set; }

        // Hora real de la apertura en la PC y monto inicial.
        public DateTime FechaLocal { get; set; }
        public decimal CajaInicio { get; set; }
        public string? CausaCorte { get; set; }
    }
}
