using System.Data;
using Contratos;
using Microsoft.AspNetCore.Html;

namespace WebCore.Services
{
    // Cuándo y quién cargó un registro, con la fecha que se le puso.
    public sealed record CargaRegistro(int Id, DateTime? Fecha, DateTime? Cargado, string Cargo)
    {
        // La fecha está a un mes o más del día en que se cargó: probablemente mal escrita.
        public bool RevisarFecha => Fecha.HasValue && Cargado.HasValue && Negocio.FechaSospechosa.Es(Fecha.Value, Cargado.Value);
    }

    // Vista "Últimos cargados" de Stock, Movimientos, Elaborados, Pagos, Egresos y Ventas (2026-12-22, ver docs/DECISIONS.md).
    // Elige los registros por orden de carga; el listado de esos números lo arma cada pantalla y aca se ordena. Compras tiene su
    // propia consulta pero la misma regla de qué ve cada usuario (RegistrosRecientes).
    public sealed class UltimosCargados
    {
        private readonly Dictionary<int, CargaRegistro> _porId;

        // De la carga más nueva a la más vieja.
        public int[] Ids { get; }

        public UltimosCargados(IEnumerable<CargaRegistro> cargas)
        {
            var lista = cargas.ToList();
            Ids = lista.Select(c => c.Id).ToArray();
            _porId = lista.ToDictionary(c => c.Id);
        }

        // puedeVerFecha: hasta qué fechas alcanza el permiso de ver; null si la pantalla no limita por fecha. Lo que cargó el
        // propio operador se incluye siempre.
        public static UltimosCargados Leer(IRegistrosRecientesRepository repositorio, TipoRegistroReciente tipo, int idSucursal, int idOperador, Func<DateTime, bool>? puedeVerFecha = null)
        {
            DataTable Elegir(int idCreador) => repositorio.elegirUltimosCargados(tipo, idSucursal, idCreador, RegistrosRecientes.Maximo);

            DataTable elegidos = Elegir(0);
            if (puedeVerFecha != null)
                elegidos = RegistrosRecientes.Visibles(elegidos, () => Elegir(idOperador), puedeVerFecha, idOperador, "id", "fecha");

            return new UltimosCargados(elegidos.Rows.Cast<DataRow>().Select(f => new CargaRegistro(
                Convert.ToInt32(f["id"]),
                f["fecha"] == DBNull.Value ? null : Convert.ToDateTime(f["fecha"]),
                f["creado"] == DBNull.Value ? null : Convert.ToDateTime(f["creado"]),
                Convert.ToString(f["creador"]) ?? "")));
        }

        public CargaRegistro? Carga(int id) => _porId.GetValueOrDefault(id);

        // El listado llega en su orden de siempre (por fecha): se reordena por carga.
        public List<T> Ordenar<T>(IEnumerable<T> filas, Func<T, int> idDe)
        {
            var posicion = Ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            return filas.Where(f => posicion.ContainsKey(idDe(f))).OrderBy(f => posicion[idDe(f)]).ToList();
        }

        public DataTable Ordenar(DataTable tabla, string columnaId)
        {
            DataTable resultado = tabla.Clone();
            foreach (DataRow fila in Ordenar(tabla.Rows.Cast<DataRow>(), f => Convert.ToInt32(f[columnaId])))
                resultado.ImportRow(fila);
            return resultado;
        }

        // Etiqueta "Revisar fecha" para el listado; vacía si no corresponde o si no se está en "Últimos cargados" (recientes null).
        public static IHtmlContent MarcaFecha(UltimosCargados? recientes, int id)
        {
            return recientes?.Carga(id)?.RevisarFecha == true
                ? new HtmlString(" <span class=\"badge badge-warning\" title=\"La fecha está a un mes o más del día en que se cargó\">Revisar fecha</span>")
                : HtmlString.Empty;
        }
    }
}
