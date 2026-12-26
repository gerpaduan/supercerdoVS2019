// Un navegador que abre el sistema (tabla posinstalacion) y los ratos que su POS estuvo sin conexion (tabla poscorte).
// Sirven para avisar que una PC perdio los datos guardados del POS sin conexion y para mostrar en el cierre de caja cuanto
// tiempo estuvo sin conexion. Solo Postgres. Ver docs/03-modulos/ventas-y-pos.md "POS sin conexion".
using System;

namespace Entidades
{
    public class PosInstalacion
    {
        // Todavia no se sabe si reemplaza a otra (puede faltar esperar a que la otra vuelva a aparecer).
        public const string AvisoPendiente = "PENDIENTE";
        // Es la misma PC que otra instalacion: perdio sus datos.
        public const string AvisoSegura = "SEGURA";
        // Aparecio esta y otra de la sucursal dejo de aparecer: puede ser la misma PC o no.
        public const string AvisoPosible = "POSIBLE";
        public const string AvisoNinguno = "NINGUNO";

        public int Id { get; set; }

        // Codigo que genera y guarda el navegador.
        public Guid InstallId { get; set; }

        public int IdSucursal { get; set; }
        public string NombreSucursal { get; set; }

        // Dispositivo autorizado con el que se inicio sesion; null si no se reconocio ninguno.
        public int? IdDispositivoSeguro { get; set; }
        public string NombreDispositivo { get; set; }

        // El dispositivo se identifico por la firma del agente de impresion: es una PC concreta, no un navegador.
        public bool DispositivoEsPc { get; set; }

        // Hash de la cookie del navegador (Negocio.DispositivoSeguro.SerieDeToken); null si no la mando.
        public string HuellaCookie { get; set; }

        // Navegador y sistema ("Chrome en Windows").
        public string Navegador { get; set; }

        public bool UsadaEnPos { get; set; }
        public int? UltimoVendedor { get; set; }
        public string NombreUltimoVendedor { get; set; }

        // Horas de la base.
        public DateTime PrimerContacto { get; set; }
        public DateTime UltimoContacto { get; set; }

        public string EstadoAviso { get; set; }

        // Ya figura como la instalacion anterior de otra: no se la vuelve a usar para un segundo aviso.
        public bool YaReemplazada { get; set; }
    }

    // Rato que un POS estuvo sin conexion.
    public class PosCorte
    {
        public Guid IdCorte { get; set; }
        public int IdInstalacion { get; set; }
        public int IdSucursal { get; set; }

        // null: nadie habia entrado al POS sin conexion.
        public int? IdVendedor { get; set; }

        // Horas de la PC.
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }

        // 'sinred', 'sininternet' o 'servidor'; null si no se supo.
        public string Causa { get; set; }
    }

    // Rato del que no hay informacion porque la PC perdio sus datos. Horas de la base.
    public class PosPerdida
    {
        public DateTime UltimoContacto { get; set; }
        public DateTime Volvio { get; set; }
    }
}
