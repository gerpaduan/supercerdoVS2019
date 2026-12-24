using System;
using System.Globalization;

namespace Entidades
{
    // Control de edicion simultanea: la "version" de un registro es su fecha de ultima modificacion (columna actualizado) tal como
    // estaba cuando se abrio la pantalla. Viaja en un campo oculto y al guardar el UPDATE exige que siga siendo la misma.
    // Solo lo usa la implementacion Postgres. Ver docs/DECISIONS.md (2026-12-24 (e)).
    public sealed class VersionEdicion
    {
        // Texto de un registro que nunca se modifico (actualizado NULL). Distinto de vacio, que significa "no vino la version".
        private const string SinModificaciones = "0";

        public DateTime? Actualizado { get; }

        public VersionEdicion(DateTime? actualizado)
        {
            Actualizado = actualizado;
        }

        // Para el campo oculto. Van los ticks completos y como TEXTO: la base compara al microsegundo, y como numero de JavaScript
        // se redondearian (ya paso en Pedidos).
        public static string Texto(DateTime? actualizado)
        {
            return actualizado.HasValue ? actualizado.Value.Ticks.ToString(CultureInfo.InvariantCulture) : SinModificaciones;
        }

        // Lo que mando la pantalla. Null si no vino o no es una version (ej. una pantalla abierta desde antes de publicar esto):
        // en ese caso se guarda sin comparar, como siempre.
        public static VersionEdicion DesdeTexto(string texto)
        {
            long ticks;
            if (!long.TryParse((texto ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out ticks)) return null;
            if (ticks > DateTime.MaxValue.Ticks) return null;
            return new VersionEdicion(ticks == 0 ? (DateTime?)null : new DateTime(ticks));
        }
    }
}
