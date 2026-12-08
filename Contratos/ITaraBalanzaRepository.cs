using System;
using System.Collections.Generic;

namespace Contratos
{
    // Taras de balanza registradas por el POS (ventataraepisodio + ventataralinea, ver docs/DECISIONS.md "Taras de balanza").
    // Solo Postgres: no hay implementacion SQL Server (mismo criterio que IVentaBorradorRepository). Todos los metodos operan
    // sobre la empresa del tenant con que se creo el repositorio (RLS).
    public interface ITaraBalanzaRepository
    {
        // Inserta el episodio y sus lineas en una sola sentencia (o nada). Las horas salen de now() menos las duraciones del
        // episodio. Devuelve el id nuevo, o 0 si ese idEpisodio ya estaba guardado (reenvio).
        int Registrar(Entidades.TaraBalanzaEpisodio episodio);

        // Episodios cuya hora de fin cae en el rango (sin lineas), del mas nuevo al mas viejo.
        List<Entidades.TaraBalanzaEpisodio> ListarPorRango(DateTime desde, DateTime hasta);

        // Episodio con sus lineas (y la venta de cada linea, si ya se guardo). null si no existe.
        Entidades.TaraBalanzaEpisodio Obtener(int id);

        // Lineas registradas con venta guardada, para marcar ventas y lineas de venta (filtros "Tara de balanza").
        List<Entidades.TaraBalanzaLinea> ListarLineasConVenta(IReadOnlyCollection<int> idsVenta);

        // Agrega (o cambia) la revision del admin. false si no existe.
        bool Revisar(int id, string revision, string comentario, int idUsuario);
    }
}
