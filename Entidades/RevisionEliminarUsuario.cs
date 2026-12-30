using System;
using System.Collections.Generic;

namespace Entidades
{
    // Resultado de revisar si un usuario se puede eliminar (docs/DECISIONS.md, 2026-12-30 "Eliminar usuario").
    // La base informa por tabla (Tabla/Cantidad); Negocio.EliminacionUsuario lo traduce a lo que ve el administrador.
    public class RevisionEliminarUsuario
    {
        public const string EstadoPuede = "puede";
        // Hizo o modifico registros (o esta vinculado a un empleado): no se elimina, se puede desactivar.
        public const string EstadoRegistros = "registros";
        // Tiene ventas o cargas sin guardar: primero hay que recuperarlas o descartarlas.
        public const string EstadoPendientes = "pendientes";
        // Regla sobre quien elimina a quien (no es admin, es el propio usuario, el Admin reservado...).
        public const string EstadoNoPermitido = "nopermitido";

        public string Estado { get; set; } = "";
        public string Motivo { get; set; } = "";
        public List<RegistrosDeUsuario> Registros { get; set; } = new List<RegistrosDeUsuario>();
        public List<BorradoresDeUsuario> Pendientes { get; set; } = new List<BorradoresDeUsuario>();
        // Superadministrador de la plataforma: la marca vive solo en la base, por eso la informa el repositorio.
        public bool EsSuperAdmin { get; set; }
        // Filas del usuario en la auditoria de accesos. No impiden eliminar y no se borran.
        public int CantAccesos { get; set; }
    }

    public class RegistrosDeUsuario
    {
        // Nombre de la tabla en lo que devuelve la base; texto para el administrador en lo que devuelve Negocio.
        public string Descripcion { get; set; } = "";
        public long Cantidad { get; set; }
    }

    public class BorradoresDeUsuario
    {
        // "" = venta del punto de venta; si no, el modulo del borrador generico (Compras, Stock...).
        public string Modulo { get; set; } = "";
        public int Cantidad { get; set; }
        public DateTime Ultimo { get; set; }
    }
}
