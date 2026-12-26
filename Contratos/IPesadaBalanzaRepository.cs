using System;
using System.Collections.Generic;

namespace Contratos
{
    // Historial de pesadas (pesadabalanza + pesadaventa). Solo Postgres: no hay implementacion SQL Server (mismo criterio que
    // IPosInstalacionRepository). Opera sobre la empresa del tenant con que se creo (RLS).
    public interface IPesadaBalanzaRepository
    {
        // true si las tablas existen y el usuario de la app puede escribirlas. Si no, la funcion queda apagada.
        bool TablaDisponible();

        // Hora de la base.
        DateTime Ahora();

        // Guarda las que no estaban. Una sucursal u operador que no es de la empresa se reemplaza: la sucursal por idSucursalSesion
        // y el operador por "sin operador". Devuelve cuantas entraron.
        int Guardar(IReadOnlyCollection<Entidades.PesadaBalanza> pesadas, int idSucursalSesion);

        // Reemplaza, dentro de esa venta, los enlaces de las pesadas que vienen. Los de otras pesadas no se tocan.
        void GuardarVentas(int idVenta, IReadOnlyCollection<Entidades.PesadaVenta> enlaces);

        // Enlaces de una venta.
        List<Entidades.PesadaVenta> ListarDeVenta(int idVenta);

        // Pesadas que empezaron en el rango [Desde, Hasta), con sus productos, ventas, caja y saltos de numeracion. Sin Resultado.
        List<Entidades.PesadaBalanza> Listar(Entidades.PesadasFiltro filtro);

        // Primera pesada guardada de la sucursal (0: todas). null si no hay.
        DateTime? PrimeraPesada(int idSucursal);

        // Nombres de PC (con la marca de su balanza) que tienen pesadas, para el filtro.
        List<KeyValuePair<string, string>> ListarEquipos();

        // Borra pesadas y enlaces de hace mas de esos dias.
        int BorrarViejas(int dias);
    }
}
