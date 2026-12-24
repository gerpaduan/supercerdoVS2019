using System;
using System.Collections.Generic;

namespace Contratos
{
    // Avisos de presupuestos vencidos (tabla notificaciones, tipo PRESUPUESTO_VENCIDO) y su extension (2026-12-23, ver
    // docs/DECISIONS.md). Interfaz propia, no parte de IVentaBorradorRepository, para no tocar la implementacion de SQL
    // Server. Solo existe implementacion Postgres. En todos los metodos idSucursal null = todas las sucursales.
    public interface IPresupuestoVencidoRepository
    {
        // Crea los avisos que falten (presupuestos cuya validez termino entre hoy - diasHaciaAtras y hoy) y cierra los que ya
        // no corresponden (extendido, vendido, borrado o reemplazado por otro mas reciente). Repetirla no duplica avisos.
        void SincronizarAvisos(DateTime hoy, int diasHaciaAtras, int diasValidezPorDefecto);

        // Avisos sin atender, del mas reciente al mas viejo.
        List<Entidades.Notificacion> ListarPendientes(int? idSucursal, int maximo);

        // Datos del presupuesto de un aviso pendiente; null si ya se atendio o no es de esa sucursal.
        Entidades.PresupuestoVencido Obtener(int idNotificacion, int? idSucursal, int diasValidezPorDefecto);

        // Cambia la validez y cierra el aviso, todo o nada. false si el aviso ya no estaba pendiente o el presupuesto cambio.
        bool Extender(int idNotificacion, int? idSucursal, DateTime nuevaCaducidad, int idUsuario, int diasValidezPorDefecto);

        // Cierra el aviso sin tocar el presupuesto. false si ya no estaba pendiente.
        bool NoExtender(int idNotificacion, int? idSucursal, int idUsuario);
    }
}
