using System;
using System.Collections.Generic;

namespace Entidades
{
    // Episodio de tara de balanza registrado por el POS (tabla ventataraepisodio, ver docs/DECISIONS.md "Taras de balanza"):
    // desde que la balanza marca negativo (se retiro lo tarado) hasta que vuelve a cero. Es una ADVERTENCIA para el admin,
    // no una acusacion: una bandeja tarada y retirada a proposito tambien lo dispara. Las horas las fija la base.
    public class TaraBalanzaEpisodio
    {
        public const string PantallaVenta = "VENTA";
        public const string PantallaExpendio = "EXPENDIO";

        // Tipos (el detector del navegador elige el mas grave del episodio).
        public const string TipoCruceSinCero = "CRUCE_SIN_CERO";                  // el peso paso de negativo a positivo sin parar en cero
        public const string TipoVentaPreviaANegativo = "VENTA_PREVIA_A_NEGATIVO"; // ventas pesadas con la tara puesta antes del negativo
        public const string TipoTaraQuitadaEnNegativo = "TARA_QUITADA_EN_NEGATIVO"; // la tara se borro antes de que el negativo llegara a la tara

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
        public const string EstadoConfirmada = "CONFIRMADA"; // agregada con el peso ya cruzado de negativo a positivo
        public const string EstadoPosible = "POSIBLE";       // pesada antes del negativo, probablemente con la tara puesta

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
