using System;
using System.Collections.Generic;

namespace Entidades
{
    // Advertencia de tara de balanza registrada por el POS (tabla ventataraepisodio, ver docs/DECISIONS.md "Taras de balanza").
    // Desde 2026-12-09 cada fila es una advertencia de las reglas de tara (primer producto con tara, tara usada, repetida o vencida)
    // y como la resolvio el cajero (registro igual, la descarto o cerro la pantalla). Las filas del 2026-12-07 (episodios de
    // negativo y cruce) se siguen leyendo con sus tipos viejos. Es una ADVERTENCIA para el admin, no una acusacion.
    public class TaraBalanzaEpisodio
    {
        public const string PantallaVenta = "VENTA";
        public const string PantallaExpendio = "EXPENDIO";

        // Reglas de tara (2026-12-09, Scripts/carnisys-tara.js evaluarRegistro).
        public const string TipoTaraVentaAnterior = "TARA_VENTA_ANTERIOR";   // primer producto pesado de la venta con tara (nombre previo al 2026-12-10)
        public const string TipoTaraConsumida = "TARA_CONSUMIDA";            // la tara ya se uso en el producto anterior
        public const string TipoTaraRepetida = "TARA_REPETIDA";              // se volvio a tarar con el mismo valor sin mover nada
        public const string TipoTaraVencida = "TARA_VENCIDA";                // paso la ventana desde que se taro o se movio la bolsa

        // Tipos viejos (2026-12-07): solo lectura de filas ya guardadas.
        public const string TipoCruceSinCero = "CRUCE_SIN_CERO";                  // el peso paso de negativo a positivo sin parar en cero
        public const string TipoVentaPreviaANegativo = "VENTA_PREVIA_A_NEGATIVO"; // ventas pesadas con la tara puesta antes del negativo
        public const string TipoTaraQuitadaEnNegativo = "TARA_QUITADA_EN_NEGATIVO"; // la tara se borro antes de que el negativo llegara a la tara

        // Como termino la advertencia (2026-12-09).
        public const string MotivoConfirmada = "CONFIRMADA";   // el cajero registro igual (Espacio o boton)
        public const string MotivoDescartada = "DESCARTADA";   // volvio a tarar, movio la bolsa o cambio de producto

        // Como confirmo el cajero (solo con MotivoConfirmada).
        public const string ConfirmacionEspacio = "ESPACIO";
        public const string ConfirmacionBoton = "BOTON";

        // Motivos viejos (2026-12-07), salvo CIERRE_PESTANA que sigue vigente.
        public const string MotivoCero = "CERO";
        public const string MotivoTaraBorrada = "TARA_BORRADA";
        public const string MotivoCierrePestana = "CIERRE_PESTANA";
        public const string MotivoSalida = "SALIDA";

        public const string RevisionJustificada = "JUSTIFICADA";
        public const string RevisionSospechosa = "SOSPECHOSA";

        public int Id { get; set; }
        public int IdEmpresa { get; set; }
        public int IdSucursal { get; set; }
        public string NombreSucursal { get; set; }
        public int IdOperador { get; set; }
        public string NombreOperador { get; set; }
        public int IdUsuarioSesion { get; set; }
        public string Pantalla { get; set; }
        public string PosInstanceId { get; set; }
        public Guid IdEpisodio { get; set; }
        public string Tipo { get; set; }
        public string MotivoCierre { get; set; }
        public string Confirmacion { get; set; }   // ESPACIO | BOTON | null
        public decimal TaraKg { get; set; }
        public bool TaraObservada { get; set; }
        public decimal NegativoMaxKg { get; set; }
        public bool CortadaAntes { get; set; }
        public bool TaraBorrada { get; set; }
        public int Cruces { get; set; }

        // Duraciones que informa el navegador (segundos hacia atras desde el envio); el servidor las pasa a horas con now().
        public double? SegundosDesdeTara { get; set; }
        public double SegundosDesdeNegativo { get; set; }
        public double? SegundosDesdePrimerCruce { get; set; }
        public double SegundosDesdeFin { get; set; }

        public DateTime? HoraTara { get; set; }
        public DateTime HoraNegativo { get; set; }
        public DateTime? HoraPrimerCruce { get; set; }
        public DateTime HoraFin { get; set; }

        public int CantLineas { get; set; }
        public decimal Importe { get; set; }
        public decimal Diferencia { get; set; }
        public DateTime Creado { get; set; }

        public string Revision { get; set; }
        public int? RevisadaPor { get; set; }
        public string NombreRevisor { get; set; }
        public DateTime? RevisadaEn { get; set; }
        public string ComentarioRevision { get; set; }

        public List<TaraBalanzaLinea> Lineas { get; set; } = new List<TaraBalanzaLinea>();
    }

    // Linea vendida con la tara del episodio (tabla ventataralinea).
    public class TaraBalanzaLinea
    {
        public const string EstadoConfirmada = "CONFIRMADA"; // registrada pese a la advertencia (2026-12-07: con el peso cruzado)
        public const string EstadoPosible = "POSIBLE";       // solo filas viejas (2026-12-07): pesada antes del negativo

        public int Id { get; set; }
        public int IdEpisodio { get; set; }
        public string Estado { get; set; }
        public int IdCorte { get; set; }
        public string Codigo { get; set; }
        public string Producto { get; set; }
        public decimal PrecioKg { get; set; }
        public decimal CantKg { get; set; }
        public decimal KgRealPosible { get; set; }
        public decimal Importe { get; set; }
        public decimal Diferencia { get; set; }
        public Guid? ClientId { get; set; }
        public double SegundosAtras { get; set; }
        public DateTime Hora { get; set; }

        // Venta guardada que contiene la linea (por clientid -> ventaborrador.idventa); null si no se cerro o es de Expendios.
        public int? IdVenta { get; set; }
    }
}
