using System.Collections.Generic;

namespace Contratos
{
    // Sectores de punto de expendio elegidos para cada usuario con el permiso "Puntos de expendio" (2026-12-22, ver
    // docs/DECISIONS.md "Permisos: Cuentas corrientes, Ventas y puntos de expendio"). Solo existe implementacion Postgres.
    // Una sola convencion en todos los metodos: null = TODOS los sectores (tambien los que se creen despues);
    // una lista (aunque este vacia) = solo esos.
    public interface IPermisoSectoresExpendioRepository
    {
        List<string> obtenerSectoresDeUsuario(int idUsuario);
        void guardarSectoresDeUsuario(int idUsuario, ICollection<string> sectores);
    }
}
