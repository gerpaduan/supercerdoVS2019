using System;
using System.Collections.Generic;

namespace Contratos
{
    // Instalaciones del POS y cortes de conexion (posinstalacion + poscorte). Solo Postgres: no hay implementacion SQL Server
    // (mismo criterio que ITaraBalanzaRepository). Opera sobre la empresa del tenant con que se creo (RLS).
    public interface IPosInstalacionRepository
    {
        // true si las tablas existen y el usuario de la app puede escribirlas. Si no, la funcion queda apagada.
        bool TablaDisponible();

        // Hora de la base: es la que se compara con los contactos.
        DateTime Ahora();

        // Crea la instalacion o actualiza su ultimo contacto. Devuelve su id; esNueva = se creo ahora.
        // Los datos que vienen vacios (dispositivo, cookie, vendedor) no pisan los que ya se sabian.
        int RegistrarContacto(Entidades.PosInstalacion instalacion, out bool esNueva);

        // La instalacion volvio a aparecer: si se la habia dado por reemplazada sin certeza (no por cookie), se deshace y se
        // cierra ese aviso. Devuelve cuantas se deshicieron.
        int DeshacerReemplazo(int idInstalacion);

        // Guarda los cortes de una instalacion. Uno ya guardado solo puede alargarse (reenvio).
        void GuardarCortes(int idInstalacion, IReadOnlyCollection<Entidades.PosCorte> cortes);

        // Borra cortes e instalaciones sin contacto desde hace mas de esos dias.
        int BorrarViejos(int dias);

        // Instalaciones que todavia no se decidio si reemplazan a otra.
        List<Entidades.PosInstalacion> ListarPendientes();

        // Todas las que tuvieron contacto desde esa hora (candidatas a ser la anterior).
        List<Entidades.PosInstalacion> ListarConContactoDesde(DateTime desde);

        // Guarda la decision. No hace nada si otro pedido ya la habia tomado.
        void GuardarDecision(int idInstalacion, string estadoAviso, int? idReemplazada, bool porCookie);

        // Cortes que tocan el rango, del vendedor o sin vendedor en esa sucursal.
        List<Entidades.PosCorte> ListarCortes(int idVendedor, int idSucursal, DateTime desde, DateTime hasta);

        // Perdidas de datos seguras cuyo rato sin informacion toca el rango; mismo criterio de vendedor y sucursal.
        List<Entidades.PosPerdida> ListarPerdidas(int idVendedor, int idSucursal, DateTime desde, DateTime hasta);

        // Hora de inicio (en la PC) de las ventas sin conexion que ese vendedor no termino, desde esa fecha.
        List<DateTime> ListarInicioVentasSinTerminar(int idVendedor, int idSucursal, DateTime desde);
    }
}
