using System;
using System.Collections.Generic;

namespace Contratos
{
    // Edicion de productos en planilla. Interfaz propia, no parte de ICorteRepository, para no tocar la implementacion de SQL Server:
    // solo existe en Postgres. Ver docs/DECISIONS.md (2026-12-24 (h)).
    public interface IProductosPlanillaRepository
    {
        // Todos los productos de la empresa, tambien los internos (codigo menor a 1 y generico): hacen falta para validar.
        List<Entidades.ProductoPlanilla> Listar();

        // Guarda todos los cambios o ninguno. Bloquea los productos a cambiar, controla que nadie los haya modificado desde que se
        // abrio la planilla y le pasa a `validar` los productos como estan en ese momento. Devuelve los motivos por los que no se
        // guardo; vacia = guardado.
        List<Entidades.ErrorPlanilla> Guardar(IList<Entidades.CambioProductoPlanilla> cambios,
            Func<List<Entidades.ProductoPlanilla>, List<Entidades.ErrorPlanilla>> validar, int? idUsuario);
    }
}
