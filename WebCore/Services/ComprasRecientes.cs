using System.Data;

namespace WebCore.Services
{
    // Qué filas de "Últimos cargados" (Compras) ve cada usuario (2026-12-21, ver docs/DECISIONS.md).
    public static class ComprasRecientes
    {
        // Compras que se miran hacia atrás, por orden de carga. La pantalla las muestra de a 100.
        public const int Maximo = 500;

        // Deja las compras cuya fecha el permiso alcanza a ver y, siempre, las que cargó el propio operador: si no, quien tiene
        // el permiso limitado por días no encontraría justo la que cargó con la fecha equivocada.
        // propias: consulta aparte de las del operador; solo se pide si el permiso ocultó alguna fila.
        public static DataTable Visibles(DataTable todas, Func<DataTable> propias, Func<DateTime, bool> puedeVerFecha, int idOperador)
        {
            bool EsVisible(DataRow fila) =>
                EsPropia(fila, idOperador)
                || (fila["fechacompra"] != DBNull.Value && puedeVerFecha(Convert.ToDateTime(fila["fechacompra"])));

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

        private static int IdDe(DataRow fila) => Convert.ToInt32(fila["idcompra"]);

        private static bool EsPropia(DataRow fila, int idOperador) =>
            fila["idcreador"] != DBNull.Value && Convert.ToInt32(fila["idcreador"]) == idOperador;
    }
}
