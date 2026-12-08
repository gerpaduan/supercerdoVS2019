// Login desde el celular (2026-12-08, ver docs/DECISIONS.md "Login desde el celular: huella automatica y
// ultimo usuario"): dos cookies de larga duracion emitidas por el servidor (no localStorage: Safari en iOS
// borra a los 7 dias lo escrito por script, mismo motivo que DispositivoNavegador).
//   - cs_ultimo_usuario: nombre de acceso del ultimo login hecho desde un celular. El login lo muestra y
//     solo pide la clave (con "Cambiar usuario"). Solo se escribe si el navegador avisa que es un celular
//     (campo RecordarUsuario del formulario, lo completa login-celular.js): en PCs/tablets compartidas no.
//   - cs_huella: este navegador ya ingreso con huella (o registro una). Habilita que el login del celular
//     pida la huella solo, sin tocar el boton. Se borra si el servidor rechaza la huella.
// Ninguna de las dos autentica nada: son solo comodidades de la pantalla de login.
namespace WebCore.Helpers
{
    public static class LoginCelularCookies
    {
        public const string CookieUltimoUsuario = "cs_ultimo_usuario";
        public const string CookieHuella = "cs_huella";

        // Mismo largo maximo que acepta el campo de usuario del login (nombre de acceso o email).
        public const int LargoMaximoUsuario = 100;

        private static readonly TimeSpan Duracion = TimeSpan.FromDays(730);

        // Ultimo usuario recordado en este navegador, o null si no hay (o si el valor no es valido:
        // la cookie viene del cliente y se trata como input externo).
        public static string? LeerUltimoUsuario(HttpContext contexto)
        {
            string? valor = contexto.Request.Cookies[CookieUltimoUsuario];
            return EsUsuarioValido(valor) ? valor : null;
        }

        public static void GuardarUltimoUsuario(HttpContext contexto, string usuario)
        {
            if (!EsUsuarioValido(usuario))
                return;
            contexto.Response.Cookies.Append(CookieUltimoUsuario, usuario, Opciones(contexto));
        }

        public static bool TieneHuella(HttpContext contexto)
        {
            return contexto.Request.Cookies[CookieHuella] == "1";
        }

        public static void MarcarHuella(HttpContext contexto)
        {
            contexto.Response.Cookies.Append(CookieHuella, "1", Opciones(contexto));
        }

        public static void QuitarHuella(HttpContext contexto)
        {
            contexto.Response.Cookies.Delete(CookieHuella, new CookieOptions { Path = RutaCookie(contexto) });
        }

        // Sin espacios ni caracteres de control, largo acotado: es lo que se reflejaria en la pantalla de
        // login (Razor igual lo codifica) y lo que viajaria de vuelta como usuario en el POST.
        public static bool EsUsuarioValido(string? usuario)
        {
            if (string.IsNullOrEmpty(usuario) || usuario.Length > LargoMaximoUsuario)
                return false;
            return usuario.All(c => !char.IsControl(c) && !char.IsWhiteSpace(c));
        }

        private static CookieOptions Opciones(HttpContext contexto)
        {
            return new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                MaxAge = Duracion,
                IsEssential = true,
                // Por PathBase: en Servidor SM conviven /CarniSysWeb y /SuperCerdoWeb en el mismo dominio y
                // cada sistema debe recordar su propio usuario.
                Path = RutaCookie(contexto),
                // Detras de un reverse proxy la app ve HTTP aunque el usuario use HTTPS (igual que DispositivoNavegador).
                Secure = contexto.Request.IsHttps
                    || string.Equals(contexto.Request.Headers["X-Forwarded-Proto"].ToString(), "https", StringComparison.OrdinalIgnoreCase)
            };
        }

        private static string RutaCookie(HttpContext contexto)
        {
            return contexto.Request.PathBase.HasValue ? contexto.Request.PathBase.Value! : "/";
        }
    }
}
