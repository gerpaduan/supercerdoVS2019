using System;
using System.Collections.Generic;
using Npgsql;

namespace DatosPostgres
{
    // Borrado completo de una empresa (2026-12-18, ver docs/03-modulos/administracion-sistema.md
    // "Borrado de empresas"). Capa fina sobre las funciones de la migracion 20261218b-Create_borrado_empresas.sql:
    // la lista de tablas, el orden de borrado y las reglas duras (empresa 0, empresa propia, superadmin,
    // empresa real desactivada y con copia) viven en la base, no aca, para que ningun camino las saltee.
    //
    // Solo Postgres. Corre como carnisys_sysadmin_bypass (SET LOCAL ROLE), igual que SystemAdministrationPg:
    // es el unico rol que puede ejecutar esas funciones.
    public class BorradoEmpresaPg
    {
        private readonly string _connectionString;

        public BorradoEmpresaPg(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString)) throw new ArgumentNullException(nameof(connectionString));
            _connectionString = connectionString;
        }

        // Una tabla y cuantas filas de la empresa tiene (vista previa, copia o resultado del borrado).
        public sealed class FilasTabla
        {
            public FilasTabla(string tabla, long filas)
            {
                Tabla = tabla;
                Filas = filas;
            }

            public string Tabla { get; }
            public long Filas { get; }
        }

        private NpgsqlConnection AbrirAdmin(out NpgsqlTransaction tx)
        {
            var cn = new NpgsqlConnection(_connectionString);
            cn.Open();
            tx = cn.BeginTransaction();
            using (var cmd = new NpgsqlCommand("SET LOCAL ROLE carnisys_sysadmin_bypass;", cn, tx))
                cmd.ExecuteNonQuery();
            return cn;
        }

        private static void ValidarId(int idEmpresa)
        {
            // La empresa 0 son los datos compartidos por todas: nunca se cuenta, copia ni borra.
            if (idEmpresa <= 0) throw new ArgumentOutOfRangeException(nameof(idEmpresa), "Empresa invalida.");
        }

        // Vista previa: filas por tabla que se borrarian (solo tablas con alguna fila). Solo lectura.
        public List<FilasTabla> ContarFilas(int idEmpresa)
        {
            ValidarId(idEmpresa);
            var resultado = new List<FilasTabla>();
            using (var cn = AbrirAdmin(out var tx))
            using (var cmd = new NpgsqlCommand("SELECT tabla, filas FROM empresa_borrado_conteo(@id);", cn, tx))
            {
                cmd.Parameters.AddWithValue("id", idEmpresa);
                using (var dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                        resultado.Add(new FilasTabla(dr.GetString(0), dr.GetInt64(1)));
                }
                // Solo lectura: no hay nada que confirmar.
                tx.Rollback();
            }
            return resultado;
        }

        // Fecha (UTC) de la ultima copia registrada de la empresa, o null si nunca se bajo una.
        public DateTime? UltimaCopiaUtc(int idEmpresa)
        {
            ValidarId(idEmpresa);
            using (var cn = AbrirAdmin(out var tx))
            using (var cmd = new NpgsqlCommand(@"
                SELECT max(fechahora) FROM empresas_borrado_registro
                WHERE idempresa_afectada = @id AND accion = 'copia';", cn, tx))
            {
                cmd.Parameters.AddWithValue("id", idEmpresa);
                var valor = cmd.ExecuteScalar();
                tx.Rollback();
                return valor is DateTime fecha ? DateTime.SpecifyKind(fecha, DateTimeKind.Utc) : (DateTime?)null;
            }
        }

        // Recorre las filas de UNA tabla de la empresa como JSON (sin claves ni tokens, los saca la funcion)
        // y llama a porFila con cada una. Devuelve cuantas filas paso. Una tabla por llamada para no tener
        // toda la empresa en memoria.
        public long RecorrerFilasCopia(int idEmpresa, string tabla, Action<string> porFila)
        {
            ValidarId(idEmpresa);
            if (string.IsNullOrWhiteSpace(tabla)) throw new ArgumentNullException(nameof(tabla));
            if (porFila == null) throw new ArgumentNullException(nameof(porFila));

            long filas = 0;
            using (var cn = AbrirAdmin(out var tx))
            using (var cmd = new NpgsqlCommand("SELECT empresa_copia_filas(@id, @tabla)::text;", cn, tx))
            {
                // Una empresa grande puede tener millones de filas en una tabla: sin limite de tiempo.
                cmd.CommandTimeout = 0;
                cmd.Parameters.AddWithValue("id", idEmpresa);
                cmd.Parameters.AddWithValue("tabla", tabla);
                using (var dr = cmd.ExecuteReader())
                {
                    while (dr.Read())
                    {
                        porFila(dr.GetString(0));
                        filas++;
                    }
                }
                tx.Rollback();
            }
            return filas;
        }

        // Deja constancia de que se bajo una copia completa: habilita el borrado de una empresa real
        // durante las horas configuradas (la funcion empresa_borrar lo verifica).
        public void RegistrarCopia(int idEmpresa, int idUsuario, string usuario, IList<FilasTabla> filasPorTabla)
        {
            ValidarId(idEmpresa);
            var detalle = new Dictionary<string, long>(StringComparer.Ordinal);
            long total = 0;
            foreach (var f in filasPorTabla ?? new List<FilasTabla>())
            {
                detalle[f.Tabla] = f.Filas;
                total += f.Filas;
            }

            using (var cn = AbrirAdmin(out var tx))
            using (var cmd = new NpgsqlCommand(@"
                INSERT INTO empresas_borrado_registro
                    (idempresa_afectada, accion, razonsocial, cuit, es_demo, idusuario, usuario, filas_por_tabla, total_filas)
                SELECT e.idempresa, 'copia', e.razonsocialafip, e.cuit, e.es_demo, @idUsuario, @usuario, @detalle::jsonb, @total
                FROM empresas e WHERE e.idempresa = @id;", cn, tx))
            {
                cmd.Parameters.AddWithValue("id", idEmpresa);
                cmd.Parameters.AddWithValue("idUsuario", idUsuario);
                cmd.Parameters.AddWithValue("usuario", (object)usuario ?? DBNull.Value);
                cmd.Parameters.AddWithValue("detalle", SerializarDetalle(detalle));
                cmd.Parameters.AddWithValue("total", total);
                if (cmd.ExecuteNonQuery() != 1)
                    throw new InvalidOperationException("La empresa " + idEmpresa + " no existe.");
                tx.Commit();
            }
        }

        // Borra la empresa y todos sus datos en una sola transaccion (o todo o nada) y devuelve las filas
        // borradas por tabla. Las reglas las valida la funcion de la base: si no se cumplen tira PostgresException
        // con el motivo y no se borra nada.
        public List<FilasTabla> Borrar(int idEmpresa, int idUsuario, string usuario, int horasValidezCopia)
        {
            ValidarId(idEmpresa);
            var resultado = new List<FilasTabla>();
            using (var cn = AbrirAdmin(out var tx))
            {
                using (var cmd = new NpgsqlCommand(
                    "SELECT tabla, filas FROM empresa_borrar(@id, @idUsuario, @usuario, @horas);", cn, tx))
                {
                    // Una empresa grande borra millones de filas: sin limite de tiempo.
                    cmd.CommandTimeout = 0;
                    cmd.Parameters.AddWithValue("id", idEmpresa);
                    cmd.Parameters.AddWithValue("idUsuario", idUsuario);
                    cmd.Parameters.AddWithValue("usuario", (object)usuario ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("horas", horasValidezCopia);
                    using (var dr = cmd.ExecuteReader())
                    {
                        while (dr.Read())
                            resultado.Add(new FilasTabla(dr.GetString(0), dr.GetInt64(1)));
                    }
                }
                tx.Commit();
            }
            return resultado;
        }

        // JSON minimo {"tabla":filas,...}: los nombres salen del catalogo de la base (solo letras, numeros y _),
        // asi que no hace falta una libreria de JSON en netstandard2.0.
        private static string SerializarDetalle(Dictionary<string, long> detalle)
        {
            var partes = new List<string>();
            foreach (var par in detalle)
                partes.Add("\"" + par.Key.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\":" + par.Value);
            return "{" + string.Join(",", partes) + "}";
        }
    }
}
