namespace Contratos
{
    // Eliminar un usuario sin registros a su nombre (docs/DECISIONS.md, 2026-12-30 "Eliminar usuario"). Solo Postgres: con
    // SQL Server no hay implementacion y la pantalla no muestra la opcion. Aparte de IUsuarioRepository a proposito, para no
    // sumarle a ese contrato metodos que SQL Server no tiene.
    public interface IEliminacionUsuarioRepository
    {
        // Que tiene el usuario a su nombre. Solo completa EsSuperAdmin, Registros (Descripcion = tabla),
        // Pendientes y CantAccesos.
        Entidades.RevisionEliminarUsuario Revisar(int idUsuario);

        // Vuelve a revisar y borra al usuario con sus datos propios (permisos, huellas, etc.), todo en una transaccion, y guarda
        // `constancia` en la auditoria de accesos. false = ya no se podia (aparecio un registro, no existe o es superadministrador) y no borro nada.
        bool Eliminar(int idUsuario, Entidades.LoginUbicacionLog constancia);
    }
}
