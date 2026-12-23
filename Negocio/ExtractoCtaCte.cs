// Reglas del extracto de cuenta corriente de una persona (Finanzas/CtaCtePersona, PDF y Excel): en que orden van los
// movimientos, como se acumula el saldo y cuanto pesan los que la pantalla oculta. No accede a datos: trabaja sobre el
// DataTable de ICuentaCorrienteRepository.getCtaCteByIdPersona. Ver docs/DECISIONS.md (2026-12-23, saldos del extracto).
using System;
using System.Data;
using System.Linq;

namespace Negocio
{
    public static class ExtractoCtaCte
    {
        // Devuelve una copia ordenada con la columna "Saldo" acumulada. Orden: la fila "Saldo Anterior" (id 0), despues por
        // fecha y hora, y en el empate por id. El desempate importa: la base ordena solo por fecha, y sin el la ultima fila
        // (de donde sale el "Saldo actual") podia quedar con un saldo intermedio.
        // Suma en decimal: con float se perdian los centavos en saldos de cientos de miles.
        public static DataTable OrdenarYAcumular(DataTable extracto)
        {
            if (extracto == null) return null;

            DataTable ordenado = extracto.Clone();
            var filas = extracto.AsEnumerable()
                .OrderBy(fila => LeerId(fila) == 0 ? 0 : 1)
                .ThenBy(fila => Convert.ToDateTime(fila["fecha"]))
                .ThenBy(LeerId);
            foreach (DataRow fila in filas)
                ordenado.ImportRow(fila);

            decimal acumulado = 0m;
            foreach (DataRow fila in ordenado.Rows)
            {
                acumulado += LeerImporte(fila);
                fila["Saldo"] = acumulado;
            }
            return ordenado;
        }

        // Saldo de la cuenta: el de la ultima fila del extracto COMPLETO (ya acumulado). Con la lista filtrada no sirve: si la
        // ultima fila es una version anterior oculta, daria el saldo de antes. 0 si no hay movimientos.
        public static decimal SaldoFinal(DataTable extractoCompleto)
        {
            if (extractoCompleto == null || extractoCompleto.Rows.Count == 0) return 0m;
            object saldo = extractoCompleto.Rows[extractoCompleto.Rows.Count - 1]["Saldo"];
            return saldo == DBNull.Value ? 0m : Convert.ToDecimal(saldo);
        }

        // Neto de los movimientos que estan en el extracto completo y no en el visible (versiones anteriores y anulaciones, con
        // "Mostrar anulados" apagado). Es lo que falta para que saldo anterior - debitos + creditos + ajuste = saldo actual.
        public static decimal AjusteOculto(DataTable extractoCompleto, DataTable visible)
        {
            return SumarImportes(extractoCompleto) - SumarImportes(visible);
        }

        private static decimal SumarImportes(DataTable extracto)
        {
            return extracto == null ? 0m : extracto.AsEnumerable().Sum(LeerImporte);
        }

        private static int LeerId(DataRow fila)
        {
            return fila["id"] == DBNull.Value ? 0 : Convert.ToInt32(fila["id"]);
        }

        private static decimal LeerImporte(DataRow fila)
        {
            return fila["importe"] == DBNull.Value ? 0m : Convert.ToDecimal(fila["importe"]);
        }
    }
}
