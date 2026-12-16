// Configuracion > Cobros con tarjeta: conexion de la cuenta de Mercado Pago de cada titular de facturacion (OAuth con
// PKCE). Etapa 1 de Mercado Pago Point por titular (2026-12-15) -- detalle en docs/03-modulos/mercadopago-point.md.
// Solo el administrador de la empresa de la sesion. Solo Postgres. Los Points (etapa 2) y el cobro desde el POS
// (etapa 3) se suman a este mismo controller.
//
// Seguridad (reglas del usuario): credenciales de la aplicacion y clave de cifrado por variables de entorno; tokens
// cifrados en la base y nunca en logs; state y verifier de un solo uso que vencen a los 10 minutos.
using Microsoft.AspNetCore.Mvc;
using WebCore.Models;
using WebCore.Services;
using WebCore.Services.MercadoPago;

namespace WebCore.Controllers
{
    public class MercadoPagoController : Controller
    {
        // Vencimiento del flujo de conexion (state + PKCE verifier). Coincide con lo que dura el codigo de Mercado Pago.
        public static readonly TimeSpan VigenciaConexion = TimeSpan.FromMinutes(10);

        private const string TempMensaje = "MercadoPagoMensaje";
        private const string TempError = "MercadoPagoError";
        private const string TempAviso = "MercadoPagoAviso";
        // Titular cuyo "Conectar" se toco desde el asistente (etapa 4): la vuelta de Mercado Pago regresa al asistente.
        // Va en TempData porque entre el Conectar y la vuelta el navegador pasa por la pagina de Mercado Pago.
        private const string TempAsistente = "MercadoPagoAsistenteTitular";

        private readonly IUsuarioSesionService _sesion;
        private readonly IMercadoPagoOAuthClient _oauth;
        private readonly IMpAvisoAdmins _aviso;
        private readonly ILogger<MercadoPagoController> _log;

        public MercadoPagoController(IUsuarioSesionService sesion, IMercadoPagoOAuthClient oauth, IMpAvisoAdmins aviso, ILogger<MercadoPagoController> log)
        {
            _sesion = sesion;
            _oauth = oauth;
            _aviso = aviso;
            _log = log;
        }

        private bool EsAdmin => _sesion.UsuarioActual != null && _sesion.UsuarioActual.Admin;
        private int IdEmpresa => _sesion.Empresa.IdEmpresa;

        // ------------------------------------------------------------------ listado

        // Titulares de la empresa con el estado de su cuenta de Mercado Pago.
        [HttpGet]
        public IActionResult Index()
        {
            if (!EsAdmin) return AccesoDenegado();

            var repo = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var titulares = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa);
            var vm = new MercadoPagoIndexVm
            {
                Soportado = repo != null && titulares != null,
                Configurado = Helpers.MercadoPagoSettings.OAuthConfigurado,
                Faltantes = Helpers.MercadoPagoSettings.Faltantes()
            };

            if (vm.Soportado)
            {
                var cuentas = repo!.Listar().ToDictionary(c => c.IdTitular);
                vm.OfrecerAsistente = MpAsistente.OfrecerAlEntrar(cuentas.Values);
                // Titulares con la titularidad cancelada no facturan: no se ofrecen para cobrar.
                foreach (var t in titulares!.Listar(IdEmpresa, false).Where(t => !t.Revocado)
                             .OrderByDescending(t => t.EsPredeterminado).ThenBy(t => t.RazonSocial))
                {
                    cuentas.TryGetValue(t.IdTitular, out var cuenta);
                    vm.Titulares.Add(new MercadoPagoTitularVm
                    {
                        IdTitular = t.IdTitular,
                        Nombre = t.RazonSocial ?? "",
                        Cuit = t.Cuit,
                        EsPrincipal = t.EsPredeterminado,
                        Habilitado = t.Habilitado,
                        Cuenta = cuenta
                    });
                }

                // La misma cuenta de Mercado Pago en dos titulares casi siempre es un error de quien conecto (cada titular
                // cobra con su CUIT): se avisa en las dos filas.
                foreach (var fila in vm.Titulares.Where(f => f.Estado != Entidades.MpCuenta.EstadoSinConectar && !string.IsNullOrEmpty(f.Cuenta?.MpUserId)))
                {
                    var otros = vm.Titulares.Where(o => o.IdTitular != fila.IdTitular && o.Estado != Entidades.MpCuenta.EstadoSinConectar
                                                        && o.Cuenta?.MpUserId == fila.Cuenta!.MpUserId).Select(o => o.Nombre).ToList();
                    if (otros.Count > 0) fila.CompartidaCon = string.Join(", ", otros);
                }
            }

            ViewBag.Title = "Cobros con tarjeta";
            ViewBag.Seccion = "Cobros con tarjeta";
            return View(vm);
        }

        // ------------------------------------------------------------------ conexion (OAuth)

        // Arranca la conexion: genera state + PKCE, los guarda (verifier cifrado, vencen en 10 min) y manda al admin a
        // iniciar sesion en Mercado Pago. El login en Mercado Pago lo hace la persona; CarniSys nunca ve la contraseña.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Conectar(int idTitular, bool desdeAsistente = false)
        {
            if (!EsAdmin) return AccesoDenegado();
            if (desdeAsistente) TempData[TempAsistente] = idTitular;
            else TempData.Remove(TempAsistente);
            var repo = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var cipher = MpTokenCipher.DesdeEntorno();
            if (repo == null || cipher == null || !Helpers.MercadoPagoSettings.OAuthConfigurado)
                return Volver(error: "Mercado Pago no está configurado en este servidor. Avisá a soporte.");

            // El titular tiene que ser de esta empresa (RLS) y poder facturar.
            var titular = Infrastructure.NegocioFactory.CrearTitularFiscal(_sesion.Empresa)?.Obtener(idTitular);
            if (titular == null || titular.IdEmpresa != IdEmpresa || titular.Revocado)
                return Volver(error: "El titular elegido no existe o tiene la titularidad cancelada.");

            string state = MercadoPagoOAuthClient.NuevoState();
            string verifier = MercadoPagoOAuthClient.NuevoCodeVerifier();
            repo.GuardarInicioConexion(idTitular, state,
                cipher.Cifrar(verifier, MpTokenCipher.ContextoVerifier(idTitular)), DateTime.UtcNow.Add(VigenciaConexion));

            _log.LogInformation("Mercado Pago: el usuario {IdUsuario} inicio la conexion del titular {IdTitular} (empresa {IdEmpresa}).",
                _sesion.UsuarioActual!.Id, idTitular, IdEmpresa);
            return Redirect(_oauth.UrlAutorizacion(state, MercadoPagoOAuthClient.CodeChallengeS256(verifier)));
        }

        // Vuelta desde Mercado Pago (MERCADOPAGO_REDIRECT_URI = https://<sitio>/MercadoPago/Callback). Requiere la sesion
        // del admin (la cookie viaja: es una navegacion GET de primer nivel). El state se consume UNA vez y solo si es de
        // esta empresa (RLS): un state inventado, reusado, de otra empresa o vencido se rechaza.
        [HttpGet]
        public async Task<IActionResult> Callback(string? code, string? state, string? error, CancellationToken ct)
        {
            if (!EsAdmin) return AccesoDenegado();
            var repo = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            var cipher = MpTokenCipher.DesdeEntorno();
            if (repo == null || cipher == null || !Helpers.MercadoPagoSettings.OAuthConfigurado)
                return Volver(error: "Mercado Pago no está configurado en este servidor. Avisá a soporte.");

            // Se consume aunque Mercado Pago devuelva error: el intento queda cerrado y hay que empezar de nuevo.
            var pendiente = repo.ConsumirState(state ?? "");
            var validacion = ValidarVuelta(pendiente, code, error, DateTime.UtcNow);
            if (validacion != null)
            {
                _log.LogWarning("Mercado Pago: vuelta de conexion rechazada (empresa {IdEmpresa}): {Motivo}.", IdEmpresa, validacion);
                return Volver(error: validacion);
            }

            int idTitular = pendiente!.IdTitular;
            string verifier;
            try
            {
                verifier = cipher.Descifrar(pendiente.OAuthVerifierCifrado, MpTokenCipher.ContextoVerifier(idTitular));
            }
            catch (MpTokenIlegibleException)
            {
                _log.LogError("Mercado Pago: no se pudo descifrar el verifier del titular {IdTitular} (empresa {IdEmpresa}).", idTitular, IdEmpresa);
                return Volver(error: "No se pudo completar la conexión. Probá conectar de nuevo.");
            }

            var resultado = await _oauth.CanjearCodigoAsync(code!, verifier, ct);
            if (!resultado.Ok)
            {
                string mensaje = resultado.Fallo switch
                {
                    MpOAuthFallo.Rechazado => "Mercado Pago no aceptó la autorización (venció o ya se usó). Probá conectar de nuevo.",
                    MpOAuthFallo.Configuracion => "Las credenciales de la aplicación de Mercado Pago del servidor son inválidas. Avisá a soporte.",
                    _ => "Mercado Pago no respondió. Probá conectar de nuevo en unos minutos."
                };
                return Volver(error: mensaje);
            }

            var servicio = new MpTokenService(_oauth, cipher, _aviso, _log);
            repo.GuardarConexion(idTitular, servicio.Cifrar(idTitular, resultado, DateTime.UtcNow), _sesion.UsuarioActual!.Id);
            _log.LogInformation("Mercado Pago: titular {IdTitular} (empresa {IdEmpresa}) conectado a la cuenta {MpUserId} por el usuario {IdUsuario}.",
                idTitular, IdEmpresa, resultado.UserId, _sesion.UsuarioActual.Id);

            // Nombre visible (opcional: /users/me no esta documentado; si falla queda el numero de cuenta).
            string? nombre = await _oauth.ObtenerNombreCuentaAsync(resultado.AccessToken, ct);
            if (!string.IsNullOrWhiteSpace(nombre)) repo.GuardarNombreCuenta(idTitular, nombre);

            var guardada = repo.Obtener(idTitular);
            if (guardada != null && !guardada.PermiteRenovar)
                TempData[TempAviso] = "La cuenta quedó conectada, pero Mercado Pago no dio permiso de renovación automática (offline_access). " +
                                      "Dentro de 6 meses va a haber que volver a conectarla a mano. Avisá a soporte para revisar la aplicación de Mercado Pago.";
            return Volver(mensaje: "Cuenta de Mercado Pago conectada.");
        }

        // Reglas de la vuelta del OAuth (logica pura, con tests). Devuelve el mensaje de error para el admin o null si se
        // puede canjear el codigo.
        public static string? ValidarVuelta(Entidades.MpCuenta? pendiente, string? code, string? error, DateTime ahoraUtc)
        {
            if (pendiente == null)
                return "El enlace de conexión no es válido, ya se usó o es de otra empresa. Empezá de nuevo desde \"Conectar\".";
            if (!pendiente.OAuthVenceUtc.HasValue || pendiente.OAuthVenceUtc.Value < ahoraUtc)
                return "Pasaron más de 10 minutos desde que empezaste a conectar. Empezá de nuevo desde \"Conectar\".";
            if (!string.IsNullOrEmpty(error))
                return "Mercado Pago no autorizó la conexión (la cancelaste o no se completó). Podés volver a intentarlo.";
            if (string.IsNullOrWhiteSpace(code))
                return "Mercado Pago no devolvió el código de autorización. Empezá de nuevo desde \"Conectar\".";
            if (string.IsNullOrEmpty(pendiente.OAuthVerifierCifrado))
                return "No se pudo completar la conexión. Empezá de nuevo desde \"Conectar\".";
            return null;
        }

        // Borra los tokens guardados: los Points de ese titular dejan de recibir el monto. No revoca el permiso en Mercado
        // Pago (no hay endpoint documentado para eso): el admin lo puede quitar desde su cuenta de Mercado Pago.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Desconectar(int idTitular)
        {
            if (!EsAdmin) return AccesoDenegado();
            var repo = Infrastructure.NegocioFactory.CrearMpCuentaRepository(_sesion.Empresa);
            if (repo == null) return Volver(error: "No disponible en este ambiente.");
            TempData.Remove(TempAsistente);
            if (repo.Obtener(idTitular) == null) return Volver(error: "Ese titular no tiene una cuenta de Mercado Pago conectada.");

            repo.Desconectar(idTitular);
            _log.LogInformation("Mercado Pago: el usuario {IdUsuario} desconecto el titular {IdTitular} (empresa {IdEmpresa}).",
                _sesion.UsuarioActual!.Id, idTitular, IdEmpresa);
            Helpers.MpAvisoMenu.Invalidar(IdEmpresa);
            return Volver(mensaje: "Cuenta de Mercado Pago desconectada.");
        }

        // ------------------------------------------------------------------ auxiliares

        private IActionResult Volver(string? mensaje = null, string? error = null)
        {
            if (mensaje != null) TempData[TempMensaje] = mensaje;
            if (error != null) TempData[TempError] = error;
            Helpers.MpAvisoMenu.Invalidar(IdEmpresa);
            if (TempData[TempAsistente] is int idTitular)
                return RedirectToAction("Paso", "MercadoPagoAsistente", new { idTitular, paso = (int)MpPasoAsistente.Conectar });
            return RedirectToAction(nameof(Index));
        }

        private IActionResult AccesoDenegado()
        {
            ViewBag.Seccion = "Cobros con tarjeta";
            return View("~/Views/Shared/AccesoDenegado.cshtml");
        }
    }
}
