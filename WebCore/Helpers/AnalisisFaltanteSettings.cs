// Valores por defecto del análisis "¿Con qué código se vendió el faltante?", leídos de App.config (appSettings, claves
// "AnalisisFaltante:*"). Mismo mecanismo que PedidoPrecioSettings: sin clave vale el default; un valor inválido o fuera de
// rango se recorta al límite en vez de romper la pantalla (CLAUDE.md 1.1: nada hardcodeado en la lógica).
// Qué hace cada uno: docs/11-manual-de-uso/referencia/configuraciones.md y docs/DECISIONS.md (2026-12-07).
using System.Globalization;

namespace WebCore.Helpers
{
    public static class AnalisisFaltanteSettings
    {
        // Margen por defecto de la pantalla (el usuario lo cambia en cada análisis).
        public static int MargenGramos => LeerEntero("AnalisisFaltante:MargenGramos", 200, 0, 5000);
        public static int MargenUnidades => LeerEntero("AnalisisFaltante:MargenUnidades", 1, 0, 1000);

        // Desvío aceptado alrededor del promedio por pieza, en % (25 = ±25 %).
        public static int DesvioPorcPromedio => LeerEntero("AnalisisFaltante:DesvioPorcPromedio", 25, 1, 100);

        // Hasta cuántas piezas juntas se buscan en una línea.
        public static int MaxPiezas => LeerEntero("AnalisisFaltante:MaxPiezas", 3, 1, 10);

        // Proporción mínima entre lo comparado y lo que faltó, en % (50 = la menor cantidad es al menos la mitad de la mayor).
        public static int ProporcionMinimaPorc => LeerEntero("AnalisisFaltante:ProporcionMinimaPorc", 50, 0, 100);

        // Semanas antes del período que marcan el ritmo normal de ventas de cada producto.
        public static int SemanasHistoria => LeerEntero("AnalisisFaltante:SemanasHistoria", 8, 1, 52);

        // Cuántos candidatos se muestran.
        public static int MaxCandidatos => LeerEntero("AnalisisFaltante:MaxCandidatos", 10, 1, 50);

        // Peso de cada señal en el puntaje, en puntos (se normalizan por la suma).
        public static int PesoBalance => LeerEntero("AnalisisFaltante:PesoBalance", 35, 0, 100);
        public static int PesoPesada => LeerEntero("AnalisisFaltante:PesoPesada", 25, 0, 100);
        public static int PesoPieza => LeerEntero("AnalisisFaltante:PesoPieza", 15, 0, 100);
        public static int PesoRitmo => LeerEntero("AnalisisFaltante:PesoRitmo", 10, 0, 100);
        public static int PesoCodigo => LeerEntero("AnalisisFaltante:PesoCodigo", 5, 0, 100);
        public static int PesoPrecio => LeerEntero("AnalisisFaltante:PesoPrecio", 10, 0, 100);

        // Parámetros del análisis con los márgenes que eligió el usuario y el resto desde configuración.
        public static Entidades.AnalisisFaltanteParametros Parametros(double margenGramos, double margenUnidades)
        {
            var p = new Entidades.AnalisisFaltanteParametros
            {
                MargenGramos = margenGramos,
                MargenUnidades = margenUnidades,
                DesvioPorcPromedio = DesvioPorcPromedio / 100.0,
                MaxPiezas = MaxPiezas,
                ProporcionMinima = ProporcionMinimaPorc / 100.0,
                SemanasHistoria = SemanasHistoria,
                MaxCandidatos = MaxCandidatos,
                PesoBalance = PesoBalance,
                PesoPesada = PesoPesada,
                PesoPieza = PesoPieza,
                PesoRitmo = PesoRitmo,
                PesoCodigo = PesoCodigo,
                PesoPrecio = PesoPrecio
            };
            // Todos los pesos en 0 dejaría el puntaje sin sentido: se vuelve a los valores por defecto.
            if (p.PesoBalance + p.PesoPesada + p.PesoPieza + p.PesoRitmo + p.PesoCodigo + p.PesoPrecio <= 0)
            {
                var porDefecto = new Entidades.AnalisisFaltanteParametros();
                p.PesoBalance = porDefecto.PesoBalance; p.PesoPesada = porDefecto.PesoPesada; p.PesoPieza = porDefecto.PesoPieza;
                p.PesoRitmo = porDefecto.PesoRitmo; p.PesoCodigo = porDefecto.PesoCodigo; p.PesoPrecio = porDefecto.PesoPrecio;
            }
            return p;
        }

        private static int LeerEntero(string clave, int porDefecto, int min, int max)
        {
            string texto = (System.Configuration.ConfigurationManager.AppSettings[clave] ?? "").Trim();
            if (!int.TryParse(texto, NumberStyles.Integer, CultureInfo.InvariantCulture, out int valor)) return porDefecto;
            if (valor < min) return min;
            if (valor > max) return max;
            return valor;
        }
    }
}
