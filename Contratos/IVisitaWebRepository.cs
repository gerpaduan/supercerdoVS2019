using System;

namespace Contratos
{
    // Visitas a la pagina de presentacion (visitaweb). Solo Postgres: no hay implementacion SQL Server.
    public interface IVisitaWebRepository
    {
        // false si falta correr la migracion 20261230: no se cuenta nada.
        bool TablaDisponible();

        // Lado publico, sin sesion. codigoHash: el link de comprobante por el que llego, o null. La base transforma IP y dispositivo
        // con la clave del mes: no se guardan. false si no sumo (recarga, o demasiadas de la misma IP).
        bool Registrar(string origen, string codigoHash, string ip, string dispositivo, bool usaElSistema);

        // El visitante toco el boton de WhatsApp: se anota en su ultima visita.
        void Escribio(string dispositivo);

        // Un navegador abrio la pagina de un comprobante.
        void ComprobanteVisto(string codigoHash);

        // Resumen de un mes. Cruza todas las empresas: quien la llame debe haber comprobado que es superadministrador.
        Entidades.VisitasResumen Resumen(DateTime mes);
    }
}
