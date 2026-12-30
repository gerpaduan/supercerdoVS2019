// Control de sucursal del punto de venta / expendio (2026-12-30): lo que se carga en un POS se guarda en la sucursal con la que se abrio.
// La sucursal es del usuario y se puede cambiar desde otra pestaña o PC con el POS abierto; sin este control el expendio se guardaba en la
// sucursal nueva sin avisar. Regla pura (sin base ni HTTP) para poder probarla. Ver docs/DECISIONS.md (2026-12-30).
namespace WebCore.Helpers
{
    public static class SucursalDelPos
    {
        // true si el guardado se puede hacer: la sucursal del POS es la actual del usuario.
        // idSucursalPos = 0: la pagina no la mando (quedo abierta desde antes de publicar este cambio); se acepta como siempre para no frenarla.
        public static bool Coincide(int idSucursalPos, int idSucursalUsuario)
            => idSucursalPos <= 0 || idSucursalPos == idSucursalUsuario;

        // Texto del rechazo. Nombres vacios (sucursal dada de baja) no dejan huecos en la frase.
        public static string MensajeCambio(string nombreSucursalPos, string nombreSucursalUsuario)
        {
            string delPos = string.IsNullOrWhiteSpace(nombreSucursalPos) ? "otra sucursal" : nombreSucursalPos.Trim();
            string actual = string.IsNullOrWhiteSpace(nombreSucursalUsuario) ? "otra sucursal" : nombreSucursalUsuario.Trim();
            return "Este punto de expendio es de " + delPos + ", pero tu usuario ahora está en " + actual +
                   ". Volvé a " + delPos + " para guardarlo.";
        }
    }
}
