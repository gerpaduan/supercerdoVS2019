// Tara de balanza por linea de las pantallas de carga (Movimientos, Stock, Elaborados): viaja entre la pantalla y el servidor en
// gramos enteros y se guarda en kg (columna tarakg). Ver docs/DECISIONS.md "Taras de balanza".
using System;

namespace WebCore.Helpers
{
    public static class TaraLinea
    {
        // Tope contra un dato roto o manipulado: ninguna balanza de mostrador tara mas que esto.
        private const int MaximoGramos = 100000;

        // Lo que manda la pantalla -> kg para guardar; null = sin tara o fuera de rango.
        public static decimal? AKg(int gramos) => gramos > 0 && gramos <= MaximoGramos ? gramos / 1000m : (decimal?)null;

        // Lo guardado -> gramos para la pantalla (0 = sin tara).
        public static int AGramos(decimal? taraKg) => taraKg.HasValue && taraKg.Value > 0m ? (int)Math.Round(taraKg.Value * 1000m) : 0;
    }
}
