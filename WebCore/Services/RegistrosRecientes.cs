using System.Data;

namespace WebCore.Services
{
    // Qué filas de "Últimos cargados" ve cada usuario, en todas las pantallas que lo tienen (2026-12-21, ver docs/DECISIONS.md).
    public static class RegistrosRecientes
    {
        // Registros que se miran hacia atrás, por orden de carga.
        public const int Maximo = 500;

        // Deja los registros cuya fecha el permiso alcanza a ver y, siempre, los que cargó el propio operador: si no, quien tiene
        // el permiso limitado por días no encontraría justo el que cargó con la fecha equivocada.
        // propias: consulta aparte de las del operador; solo se pide si el permiso ocultó alguna fila.
        // Las tablas traen creado, idcreador y las columnas de id y de fecha que se indiquen.
        public static DataTable Visibles(DataTable todas, Func<DataTable> propias, Func<DateTime, bool> puedeVerFecha, int idOperador,
            string columnaId = "idcompra", string columnaFecha = "fechacompra")
        {
            int IdDe(DataRow fila) => Convert.ToInt32(fila[columnaId]);
            bool EsVisible(DataRow fila) =>
                EsPropia(fila, idOperador)
                || (fila[columnaFecha] != DBNull.Value && puedeVerFecha(Convert.ToDateTime(fila[columnaFecha])));

            var visibles = todas.Rows.Cast<DataRow>().Where(EsVisible).ToList();
            if (visibles.Count == todas.Rows.Count) return todas;

            // Las propias pueden haber quedado fuera del tope general si otros cargaron mucho después.
            var ids = visibles.Select(IdDe).ToHashSet();
            visibles.AddRange(propias().Rows.Cast<DataRow>().Where(f => EsPropia(f, idOperador) && ids.Add(IdDe(f))));

            DataTable resultado = todas.Clone();
            foreach (DataRow fila in visibles
                .OrderByDescending(f => f["creado"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(f["creado"]))
                .ThenByDescending(IdDe)
                .Take(Maximo))
                resultado.ImportRow(fila);
            return resultado;
        }

        private static bool EsPropia(DataRow fila, int idOperador) =>
            fila["idcreador"] != DBNull.Value && Convert.ToInt32(fila["idcreador"]) == idOperador;
    }
}
