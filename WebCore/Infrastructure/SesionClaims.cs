// Nombres de los claims custom que viaja la cookie de autenticacion (ver LoginController.cs y
// UsuarioSesionService.cs). Se usa ClaimTypes.NameIdentifier para el Id y ClaimTypes.Name para el
// nombre de usuario (User) -- estos 6 son los unicos custom, ver docs/DECISIONS.md "Login/Sesion
// real" para el razonamiento completo de que va en la cookie y que se re-resuelve por request.
namespace WebCore.Infrastructure
{
    public static class SesionClaims
    {
        public const string IdEmpresa = "IdEmpresa";
        public const string IdSucursal = "IdSucursal";
        public const string Admin = "Admin";
        public const string EsUsuarioProduccion = "EsUsuarioProduccion";
        public const string PermitirLoginFueraSucursal = "PermitirLoginFueraSucursal";
        public const string NombreCompleto = "NombreCompleto";
        // Como se autentico en esta sesion: "clave", "pin" (clave rapida, solo dispositivo seguro) o
        // "huella" (passkey). Las acciones sensibles piden clave completa si fue "pin".
        public const string AuthMethod = "AuthMethod";
        // Bloqueo por inactividad (2026-10-15): "true" si el dispositivo desde el que se inicio sesion
        // esta marcado "No bloquear sesion". Se fija al loguearse: un cambio rige desde el proximo login.
        public const string SinBloqueoInactividad = "SinBloqueoInactividad";
        // POS sin conexion (2026-11-26): momento del inicio de sesion (ticks UTC). La PC lo usa para notar que alguien
        // volvio a iniciar sesion y actualizar enseguida los datos para vender sin conexion (renueva su vigencia).
        public const string MomentoLogin = "MomentoLogin";
        // POS sin conexion (2026-12-26): id del dispositivo autorizado con el que se inicio sesion; no va si no se reconocio
        // ninguno. Solo sirve para saber que PC es (Negocio.PosInstalacion): NO se usa para permitir ni negar nada.
        public const string IdDispositivoSeguro = "IdDispositivoSeguro";
    }
}
