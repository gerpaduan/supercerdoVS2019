// Reglas puras del listado de Egresos de Caja: hasta donde llega "Hasta", desde que fecha ve cada persona y los filtros
// de texto y "Atencion". Las usa CajasController; estan aparte para poder probarlas. Ver docs/DECISIONS.md "Egresos de caja: atencion,
// historial y eliminacion".
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace WebCore.Helpers
{
    public static class EgresosCajaListado
    {
        public const string AtencionTodos = "todos";
        public const string AtencionRequieren = "requieren";
        public const string AtencionSinAtender = "sinatender";
        public const string AtencionAtendidos = "atendidos";

        // Un permiso con mas dias que esto es "sin limite" (y evita salirse del rango de DateTime al restar).
        private const int DiasSinLimiteDeVista = 36500;

        public static string NormalizarFiltroAtencion(string? filtro)
        {
            string valor = (filtro ?? "").Trim().ToLowerInvariant();
            return valor == AtencionRequieren || valor == AtencionSinAtender || valor == AtencionAtendidos ? valor : AtencionTodos;
        }

        // El campo de fecha de la pantalla no tiene segundos: "Hasta 13:00" incluye todo el minuto 13:00, y 00:00 es el dia entero.
        public static DateTime CompletarHasta(DateTime hasta)
        {
            if (hasta.TimeOfDay == TimeSpan.Zero) return hasta.AddDays(1).AddSeconds(-1);
            // .997 es el ultimo valor que SQL Server (datetime) puede guardar dentro de un segundo.
            return hasta.Second == 0 && hasta.Millisecond == 0 ? hasta.AddSeconds(59).AddMilliseconds(997) : hasta;
        }

        // Primer dia que la persona puede consultar (misma regla que Usuario.tienePermiso para ver); null = sin limite.
        public static DateTime? PrimeraFechaVisible(Entidades.Usuario? persona, DateTime hoy)
        {
            if (persona == null || persona.Admin) return null;

            int dias = (persona.Permisos ?? new List<Entidades.PermisosUsuarios>())
                .Where(p => p?.Formulario != null && string.Equals(p.Formulario.FormConsulta, Entidades.Permisos.EgresoCaja.VerEgresosCaja, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.DiasPermitidosVer)
                .DefaultIfEmpty(0)
                .Max();

            return dias >= DiasSinLimiteDeVista ? (DateTime?)null : hoy.Date.AddDays(-Math.Max(dias, 0));
        }

        // Direccion del listado tal como se consulto, para que "Volver" desde la venta vinculada regrese con los mismos filtros.
        // La busqueda es por AJAX: se sacan sus parametros propios (ajax y el "_" que agrega jQuery para evitar la cache).
        public static string RutaParaVolver(string ruta, string? consulta)
        {
            var filtros = (consulta ?? "").TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !p.StartsWith("ajax=", StringComparison.OrdinalIgnoreCase) && !p.StartsWith("_=", StringComparison.Ordinal));
            string resultado = string.Join("&", filtros);
            return resultado.Length == 0 ? ruta : ruta + "?" + resultado;
        }

        // Busca el texto en la descripcion y en el detalle (la observacion), sin distinguir mayusculas. Se filtra aca y no en la
        // consulta porque esa busqueda tambien la usan Compras (por numero de compra) y el programa de escritorio.
        // incluirQuienModifico: sin tipo elegido, la consulta tambien buscaba por quien modifico el egreso; se conserva.
        public static DataTable FiltrarPorTexto(DataTable dt, string? texto, bool incluirQuienModifico)
        {
            if (string.IsNullOrEmpty(texto) || dt == null) return dt!;

            // SQL Server devuelve "Descripción" con acento y Postgres sin.
            var columnas = new List<string> { "Descripcion", "Descripción", "Detalle" };
            if (incluirQuienModifico) columnas.Add("Actualizado Por");
            columnas = columnas.Where(dt.Columns.Contains).ToList();

            DataTable resultado = dt.Clone();
            foreach (DataRow row in dt.Rows)
            {
                if (columnas.Any(c => (Convert.ToString(row[c]) ?? "").Contains(texto, StringComparison.OrdinalIgnoreCase)))
                    resultado.ImportRow(row);
            }
            return resultado;
        }

        // Filas que pasan el filtro. atenciones solo trae los egresos que requieren atencion o ya fueron atendidos.
        public static DataTable FiltrarPorAtencion(DataTable dt, IReadOnlyDictionary<int, Entidades.AtencionEgresoCaja> atenciones, string filtro)
        {
            if (filtro == AtencionTodos || dt == null || !dt.Columns.Contains("id")) return dt!;

            DataTable resultado = dt.Clone();
            foreach (DataRow row in dt.Rows)
            {
                if (!atenciones.TryGetValue(Convert.ToInt32(row["id"]), out var atencion)) continue;
                if (filtro == AtencionSinAtender && atencion.Atendido) continue;
                if (filtro == AtencionAtendidos && !atencion.Atendido) continue;
                resultado.ImportRow(row);
            }
            return resultado;
        }
    }
}
