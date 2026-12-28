using System;
using System.Collections.Generic;

namespace Contratos
{
    // Links de descarga de comprobantes enviados por WhatsApp (comprobantelink). Solo Postgres: no hay implementacion SQL Server
    // (mismo criterio que IPesadaBalanzaRepository).
    public interface IComprobanteLinkRepository
    {
        // false si falta correr la migracion 20261229: la funcion queda apagada.
        bool TablaDisponible();

        // Guarda el link y devuelve su vencimiento. Repetir el mismo codigo (el usuario volvio a tocar "Abrir WhatsApp") actualiza
        // el telefono y no crea otro. Devuelve null si ese link ya fue anulado.
        DateTime? Guardar(Entidades.ComprobanteLink link, int diasVigencia);

        // Links de un registro (Entidades.ComprobanteLink.Origen*), del mas nuevo al mas viejo, sin el PDF.
        List<Entidades.ComprobanteLink> Listar(string origen, int idOrigen);

        // false si no existe, no es de ese registro o ya estaba anulado.
        bool Anular(int id, string origen, int idOrigen, int idUsuario);

        // Cambia SOLO el telefono de una persona de la empresa (no toca el resto de la ficha ni a las personas globales).
        bool GuardarTelefonoPersona(int idPersona, string telefono);
    }

    // Lado publico: sin sesion ni empresa, solo con el codigo del link.
    public interface IComprobanteLinkPublicoRepository
    {
        // null si no existe, vencio o se anulo.
        Entidades.ComprobanteLink Ver(string codigoHash);

        // PDF y nombre del archivo; cuenta la descarga. null en los mismos casos.
        Entidades.ComprobanteLink Descargar(string codigoHash);
    }
}
