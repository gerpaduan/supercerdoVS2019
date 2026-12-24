using System;
using Entidades;
using Npgsql;
using NpgsqlTypes;

namespace DatosPostgres
{
    // Control de edicion simultanea en los UPDATE (ver Entidades/VersionEdicion.cs). La comparacion va DENTRO del UPDATE y no antes:
    // si dos personas guardan a la vez, la segunda espera a la primera, vuelve a evaluar la condicion y actualiza 0 filas.
    internal static class VersionEdicionPg
    {
        // Condicion para agregar al WHERE. IS NOT DISTINCT FROM y no "=": un registro nunca modificado tiene actualizado NULL.
        // Vacia si la pantalla no mando version.
        public static string Condicion(VersionEdicion version)
        {
            return version == null ? "" : " AND actualizado IS NOT DISTINCT FROM @versionEdicion";
        }

        public static void AgregarParametro(NpgsqlParameterCollection parametros, VersionEdicion version)
        {
            if (version == null) return;
            parametros.Add(FechaHora("versionEdicion", version.Actualizado));
        }

        // Parametro timestamp que admite NULL (con el tipo explicito: Postgres no lo puede deducir de un NULL).
        public static NpgsqlParameter FechaHora(string nombre, DateTime? valor)
        {
            return new NpgsqlParameter(nombre, NpgsqlDbType.Timestamp) { Value = valor.HasValue ? (object)valor.Value : DBNull.Value };
        }

        // Arma el aviso cuando el UPDATE con version no actualizo ninguna fila: busca quien y cuando lo modifico, o si ya no existe.
        // tabla y columnaId son constantes de los repositorios, nunca datos del usuario.
        public static Contratos.ConflictoEdicionException Conflicto(string connectionString, int idEmpresa, string tabla, string columnaId,
            int id, string registro, Contratos.IUnitOfWork unitOfWork = null)
        {
            var filas = DbPg.Reader(connectionString, idEmpresa,
                "SELECT t.actualizado, u.nombre FROM " + tabla + " t LEFT JOIN usuarios u ON u.id = t.actualizadopor WHERE t." + columnaId + " = @id;",
                dr => new
                {
                    Fecha = dr["actualizado"] == DBNull.Value ? (DateTime?)null : Convert.ToDateTime(dr["actualizado"]),
                    Usuario = Convert.ToString(dr["nombre"])
                },
                p => p.AddWithValue("id", id), unitOfWork);

            return filas.Count == 0
                ? Contratos.ConflictoEdicionException.Eliminado(registro)
                : Contratos.ConflictoEdicionException.Modificado(registro, filas[0].Usuario, filas[0].Fecha);
        }
    }
}
