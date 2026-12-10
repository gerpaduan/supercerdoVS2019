// Conversion a decimal de valores que llegan de la base (DataRow). Los numeros se convierten SIN pasar por
// texto: con el servidor en es-AR (VPS: LC_ALL es_AR) 0,6 se volvia "0,6" y al releerlo como invariante daba 6
// (modal Expendios del POS, 2026-12-09). Regla (docs/DECISIONS.md 2026-12-09): no usar ToString() + Parse con
// numeros de la base.
using System;
using System.Globalization;

namespace WebCore.Helpers
{
    public static class NumeroDesdeBase
    {
        // null, DBNull y texto que no es numero -> 0.
        public static decimal ADecimal(object? valor) => TryADecimal(valor, out decimal numero) ? numero : 0m;

        // Igual que ADecimal, pero avisa cuando no hay numero (para probar otra columna o mostrar el valor crudo).
        public static bool TryADecimal(object? valor, out decimal numero)
        {
            numero = 0m;
            switch (valor)
            {
                case null:
                case DBNull:
                    return false;
                case string texto:
                    return TryDesdeTexto(texto, out numero);
                case float simple:
                    // Columnas "real": Convert.ToDecimal deja 7 cifras (1234567,9 -> 1234568). El formato "R" invariante
                    // conserva el numero guardado y no depende de la cultura del servidor.
                    return decimal.TryParse(simple.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out numero);
                case double doble when !double.IsFinite(doble):
                    return false;
                default:
                    numero = Convert.ToDecimal(valor, CultureInfo.InvariantCulture);
                    return true;
            }
        }

        // Texto con coma o punto decimal. Si aparecen los dos, el ultimo es el decimal y el otro separa miles;
        // un separador repetido tambien es de miles.
        private static bool TryDesdeTexto(string texto, out decimal numero)
        {
            string limpio = texto.Trim();
            char separadorDecimal = limpio.LastIndexOf(',') > limpio.LastIndexOf('.') ? ',' : '.';
            string separadorMiles = separadorDecimal == ',' ? "." : ",";
            limpio = limpio.Replace(separadorMiles, "");
            if (limpio.IndexOf(separadorDecimal) != limpio.LastIndexOf(separadorDecimal))
                limpio = limpio.Replace(separadorDecimal.ToString(), "");

            return decimal.TryParse(limpio.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out numero);
        }
    }
}
