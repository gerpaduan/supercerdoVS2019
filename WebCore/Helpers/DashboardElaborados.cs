// Bloque "Ultimos elaborados" del tablero (2026-12-27): de los elaborados del periodo saca los ultimos y el total de kilos.
// Entrada: las filas de Negocio.Corte.buscarEmbutido (la misma consulta que el listado de Elaborados, para que los totales coincidan).
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace WebCore.Helpers
{
    public sealed class DashboardElaborado
    {
        public int Id { get; init; }
        public DateTime Fecha { get; init; }
        public string Producto { get; init; } = "";
        // null = formula secreta sin autorizar: no se informa, igual que en el listado de Elaborados.
        public decimal? Kilos { get; init; }
        public string Sucursal { get; init; } = "";
        public string Usuario { get; init; } = "";
        public bool EsDesarme { get; init; }
    }

    public sealed class DashboardElaborados
    {
        public List<DashboardElaborado> Ultimos { get; init; } = new();
        public int Cantidad { get; init; }
        public decimal TotalKilos { get; init; }
        // Elaborados del periodo que no suman en TotalKilos por tener la formula secreta oculta.
        public int SinKilos { get; init; }

        // idsOcultos: elaborados con formula secreta que esta sesion no puede ver. Los anulados no se listan ni suman: modificar un
        // elaborado anula el registro y carga otro, asi que contarlos duplicaria los kilos.
        public static DashboardElaborados Construir(DataTable? filas, ISet<int> idsOcultos, int cuantosUltimos)
        {
            var vigentes = (filas?.Rows.Cast<DataRow>() ?? Enumerable.Empty<DataRow>())
                .Where(fila => Texto(fila, "Estado") == "")
                .Select(fila =>
                {
                    int id = Convert.ToInt32(fila["Id"]);
                    decimal kilos = fila["Kgs"] == DBNull.Value ? 0m : Math.Round(Convert.ToDecimal(fila["Kgs"]), 3);
                    return new DashboardElaborado
                    {
                        Id = id,
                        Fecha = Convert.ToDateTime(fila["Fecha"]),
                        Producto = Texto(fila, "Corte", "Embutido"),
                        Kilos = idsOcultos.Contains(id) ? null : kilos,
                        Sucursal = Texto(fila, "Sucursal"),
                        Usuario = Texto(fila, "Creado Por"),
                        // Mismo criterio que ElaboradosController.MapElaborados.
                        EsDesarme = kilos < 0 && Texto(fila, "Observaciones").Contains("desarme", StringComparison.OrdinalIgnoreCase)
                    };
                })
                .OrderByDescending(x => x.Fecha).ThenByDescending(x => x.Id)
                .ToList();

            return new DashboardElaborados
            {
                Ultimos = vigentes.Take(cuantosUltimos).ToList(),
                Cantidad = vigentes.Count,
                TotalKilos = vigentes.Sum(x => x.Kilos ?? 0m),
                SinKilos = vigentes.Count(x => x.Kilos == null)
            };
        }

        // Primer nombre de columna que exista (Postgres y SQL Server no nombran igual el producto); "" si es null.
        private static string Texto(DataRow fila, params string[] columnas)
        {
            string? columna = columnas.FirstOrDefault(c => fila.Table.Columns.Contains(c));
            return columna == null || fila[columna] == DBNull.Value ? "" : Convert.ToString(fila[columna])!.Trim();
        }
    }
}
