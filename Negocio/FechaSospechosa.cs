using System;

namespace Negocio
{
    // Detecta fechas probablemente mal escritas (año o mes equivocado) al cargar un registro. Regla única para todos los
    // módulos: hoy la usa Compras (aviso al guardar y marca en "Últimos cargados"). Ver docs/DECISIONS.md (2026-12-21).
    public static class FechaSospechosa
    {
        public const int MesesTolerancia = 1;

        // true si la fecha está a un mes o más de la referencia, para atrás o para adelante. Es inclusive a propósito: el error
        // típico es escribir 21/11 en vez de 21/12, que es un mes exacto. La hora no cuenta.
        // referencia: hoy al guardar; el día en que se cargó al revisar un registro ya guardado.
        public static bool Es(DateTime fecha, DateTime referencia)
        {
            return fecha.Date <= referencia.Date.AddMonths(-MesesTolerancia)
                || fecha.Date >= referencia.Date.AddMonths(MesesTolerancia);
        }
    }
}
