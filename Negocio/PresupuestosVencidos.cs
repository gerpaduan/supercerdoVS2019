// Aviso de presupuestos vencidos y su extension (2026-12-23, ver docs/DECISIONS.md). Logica pura: quien lo recibe y hasta
// que fecha se extiende. Los datos estan en Contratos.IPresupuestoVencidoRepository (solo Postgres).
using System;
using System.Collections.Generic;

namespace Negocio
{
    public static class PresupuestosVencidos
    {
        // El aviso aparece estos dias antes de que termine la validez, y cada dia muestra cuanto falta.
        public const int DiasDeAnticipacion = 3;

        // Un presupuesto ya vencido solo genera aviso si vencio hace poco: sin este tope, el primer dia apareceria todo el
        // historial. No cierra nada: un aviso ya creado sigue hasta que cada usuario lo descarta.
        public const int DiasHaciaAtras = 7;

        // Lo que propone la pantalla al extender.
        public const int DiasExtensionPorDefecto = 30;

        // Avisa a quien puede modificar presupuestos: el admin, "Ventas" (ver y modificar) o "Puntos de expendio" con el
        // sector PRESUPUESTO. La cuenta de produccion no: es compartida y no quedaria registrado quien decidio.
        // sectores = resultado de PermisoPuntosExpendio.Sectores (null = todos).
        public static bool PuedeDecidir(Entidades.Usuario quien, HashSet<string> sectores)
        {
            if (quien == null) return false;
            if (quien.Admin) return true;
            return !quien.EsUsuarioProduccion && PermisoPuntosExpendio.Incluye(sectores, SectorPuntoExpendio.Presupuesto);
        }

        // Desde cuando se cuentan los dias de una extension: desde HOY si ya vencio y desde el vencimiento si todavia vale.
        // Contar siempre desde hoy acortaria la validez al extender 1 dia un presupuesto al que le quedan 3.
        public static DateTime BaseExtension(DateTime hoy, DateTime caducaEl) => caducaEl.Date > hoy.Date ? caducaEl.Date : hoy.Date;

        // Nuevo ultimo dia de validez, contado desde BaseExtension.
        // Fuera de 1..DiasMaximosCaducidadPresupuesto devuelve null y `error`.
        public static DateTime? ResolverExtension(DateTime hoy, DateTime caducaEl, int dias, out string error)
        {
            error = null;
            if (dias < 1 || dias > SectorPuntoExpendio.DiasMaximosCaducidadPresupuesto)
            {
                error = "Los días de extensión deben estar entre 1 y " + SectorPuntoExpendio.DiasMaximosCaducidadPresupuesto + ".";
                return null;
            }
            return BaseExtension(hoy, caducaEl).AddDays(dias);
        }
    }
}
