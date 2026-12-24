// Aviso de presupuestos vencidos y su extension (2026-12-23, ver docs/DECISIONS.md). Logica pura: quien lo recibe y hasta
// que fecha se extiende. Los datos estan en Contratos.IPresupuestoVencidoRepository (solo Postgres).
using System;
using System.Collections.Generic;

namespace Negocio
{
    public static class PresupuestosVencidos
    {
        // Solo se avisan los vencidos hace poco: sin este tope, el primer dia apareceria todo el historial.
        public const int DiasHaciaAtras = 30;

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

        // Nuevo ultimo dia de validez: se cuenta desde HOY (no desde el vencimiento), asi extender 7 dias siempre da 7 dias.
        // Fuera de 1..DiasMaximosCaducidadPresupuesto devuelve null y `error`.
        public static DateTime? ResolverExtension(DateTime hoy, int dias, out string error)
        {
            error = null;
            if (dias < 1 || dias > SectorPuntoExpendio.DiasMaximosCaducidadPresupuesto)
            {
                error = "Los días de extensión deben estar entre 1 y " + SectorPuntoExpendio.DiasMaximosCaducidadPresupuesto + ".";
                return null;
            }
            return hoy.Date.AddDays(dias);
        }
    }
}
