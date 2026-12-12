using System;
using System.Data;

namespace Contratos
{
    // Auditoria de las autorizaciones de OTRO usuario para guardar un registro de Elaborados, Stock, Movimientos o Compras
    // (2026-12-12, ver docs/DECISIONS.md "Autorizacion de otro usuario al guardar"). Tabla auditoriaautorizacionesregistro,
    // en Postgres y SQL Server. La fila se crea al autorizar (sin ella no se autoriza) y se confirma al guardar con el id
    // del registro; una fila sin fechaguardado es una autorizacion que no termino en un guardado.
    public interface IAutorizacionRegistroRepository
    {
        // Devuelve el id de la fila. idRegistro = 0 cuando es un alta (todavia no hay registro).
        int Registrar(string modulo, string accion, int idRegistro, DateTime fechaRegistro, string permiso,
            int idOperador, int idAutorizador, int idUsuarioSesion);

        // El guardado salio bien: completa el id del registro (en un alta, o el nuevo de un elaborado modificado).
        void Confirmar(int idAuditoria, int idRegistro);

        // Las confirmadas de un registro, la mas nueva primero. Columnas: accion, fechaguardado, operador, autorizador.
        DataTable ObtenerPorRegistro(string modulo, int idRegistro);

        // Las del rango, para el modulo Actividades. Columnas: id, fecha, modulo, accion, idregistro, fecharegistro,
        // fechaguardado, operador, autorizador, cuenta.
        DataTable ObtenerAutorizaciones(DateTime desde, DateTime hasta);
    }
}
