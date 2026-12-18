// Mail a los administradores cuando un usuario pide autorizar un dispositivo (2026-10-02, Fase 1c). Sacado de
// LoginController el 2026-12-16 para usarlo tambien desde el menu "Autorizar esta PC" (DispositivosSegurosController):
// mismo texto y mismo criterio. Nunca debe impedir la solicitud: la bandeja de /DispositivosSeguros es la via principal.
using Utilidades;

namespace WebCore.Helpers
{
    public static class AvisoSolicitudDispositivo
    {
        // Manda un mail (si hay SMTP) a cada administrador activo de la empresa del solicitante con mail cargado.
        // oUsuarioN: negocio de usuarios con el tenant de esa empresa. urlPantalla: link absoluto a /DispositivosSeguros.
        // Los errores se loggean y no se propagan.
        public static void Enviar(Negocio.Usuario oUsuarioN, Entidades.Usuario solicitante, string nombreDispositivo, string urlPantalla, ILogger logger)
        {
            if (!SmtpMailHelper.IsConfigured())
                return;

            try
            {
                var admins = oUsuarioN
                    .ListarAdministradoresActivos(solicitante.IdEmpresa)
                    .Where(a => SmtpMailHelper.IsValidEmail(a.Email))
                    .ToList();

                string nombre = (nombreDispositivo ?? "").Trim();
                foreach (var admin in admins)
                {
                    string cuerpo =
                        "<p>Hola " + System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(admin.Nombre) ? "administrador" : admin.Nombre) + ".</p>" +
                        "<p><strong>" + System.Net.WebUtility.HtmlEncode(solicitante.Nombre ?? solicitante.User ?? "Un usuario") + "</strong> pidió autorizar un dispositivo" +
                        (nombre.Length > 0 ? " (<em>" + System.Net.WebUtility.HtmlEncode(nombre) + "</em>)" : "") + " para poder ingresar a CarniSys.</p>" +
                        "<p><a href=\"" + System.Net.WebUtility.HtmlEncode(urlPantalla ?? "") + "\">Revisá y aprobá o rechazá la solicitud en Dispositivos seguros</a></p>" +
                        "<p>Si no reconocés el pedido, rechazalo.</p>";
                    SmtpMailHelper.SendMail(admin.Email, admin.Nombre, "Solicitud de autorización de dispositivo - CarniSys", cuerpo);
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo avisar por mail a los administradores de la solicitud de dispositivo del usuario {IdUsuario}.", solicitante.Id);
            }
        }
    }
}
