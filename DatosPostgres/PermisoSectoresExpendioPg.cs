using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace DatosPostgres
{
    // Tabla usuariosectoresexpendio: una fila por usuario con los sectores elegidos. Sin fila = todos los sectores (asi un
    // sector nuevo queda incluido solo). VentaPg mantiene la lista al renombrar o eliminar un sector: si el usuario se queda
    // sin ninguno, la fila sigue y no ve nada (nunca pasa a "todos"). Ver Contratos.IPermisoSectoresExpendioRepository.
    public class PermisoSectoresExpendioPg : Contratos.IPermisoSectoresExpendioRepository
    {
        private readonly string _connectionString;
        private readonly int _idEmpresa;

        public PermisoSectoresExpendioPg(string connectionString, int idEmpresa)
        {
            _connectionString = connectionString;
            _idEmpresa = idEmpresa;
        }

        public List<string> obtenerSectoresDeUsuario(int idUsuario)
        {
            DataTable filas = DbPg.DataTable(_connectionString, _idEmpresa,
                "SELECT sectores FROM usuariosectoresexpendio WHERE idusuario = @idUsuario;",
                p => p.AddWithValue("idUsuario", idUsuario));
            return filas.Rows.Count == 0 ? null : ((string[])filas.Rows[0]["sectores"]).ToList();
        }

        public void guardarSectoresDeUsuario(int idUsuario, ICollection<string> sectores)
        {
            if (sectores == null)
            {
                DbPg.NonQuery(_connectionString, _idEmpresa,
                    "DELETE FROM usuariosectoresexpendio WHERE idusuario = @idUsuario;",
                    p => p.AddWithValue("idUsuario", idUsuario));
                return;
            }

            DbPg.NonQuery(_connectionString, _idEmpresa, @"
                INSERT INTO usuariosectoresexpendio (idempresa, idusuario, sectores)
                VALUES (@idEmpresa, @idUsuario, @sectores)
                ON CONFLICT (idempresa, idusuario) DO UPDATE SET sectores = EXCLUDED.sectores;",
                p =>
                {
                    p.AddWithValue("idEmpresa", _idEmpresa);
                    p.AddWithValue("idUsuario", idUsuario);
                    p.AddWithValue("sectores", sectores.ToArray());
                });
        }
    }
}
