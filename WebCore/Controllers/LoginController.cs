// Port de Web/Controllers/LoginController.cs -- login real con Cookie Authentication de ASP.NET
// Core en vez de Session["Usuario"]+Forms Auth (ver docs/DECISIONS.md "Login/Sesion real para
// WebCore"). Alcance v1 (decidido con el usuario): login + rate limiting por IP + bloqueo de
// cuenta por intentos fallidos + dispositivo seguro + horario laboral. Fuera de alcance v1
// (documentado como gap para v2): geo-validacion de ubicacion de login (ValidarUbicacion,
// LoginUbicacionLog). (El mail de desbloqueo de cuenta que en v1 quedaba fuera se agrego
// 2026-10-02: SolicitarDesbloqueo/UnlockAccount abajo; un admin tambien puede desbloquear via
// UsuariosController.DesbloquearUsuario.) Recuperacion de contraseña por email (ForgotPassword/ResetPassword) se agrego 2026-09-09
// (item 1 de los 12 pendientes, Batch E, ver docs/DECISIONS.md "Batch E: recuperacion de
// contraseña"), con mejoras de seguridad deliberadas sobre el clasico (confirmadas con el
// usuario): rate limiting propio por IP (PasswordResetRateLimiter, nuevo) y clave minima de 6
// caracteres (el clasico aceptaba 1) -- desde 2026-10-02 la politica es Negocio.PoliticaClave (8+,
// letra, numero y caracter especial).
//
// 2026-10-02 (ver docs/DECISIONS.md "Login por CUIT, clave rapida (PIN), politica de clave segura,
// bloqueo por origen y desbloqueo por mail"): /Login/{cuit} con lista de usuarios (solo en
// dispositivo autorizado), PIN (solo dispositivo seguro, no admin), 7 intentos por usuario con
// bloqueo segun el origen del intento, aviso de intentos restantes desde el 3.er error, desbloqueo por
// mail, solicitud de autorizacion de dispositivo al admin e IP real solo tras proxies de confianza.
using System.Globalization;
using System.Security.Claims;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Utilidades;
using WebCore.Helpers;
using WebCore.Infrastructure;
using WebCore.Models;
using VerificacionDispositivoStore = Negocio.VerificacionDispositivoStore;

namespace WebCore.Controllers
{
    [AllowAnonymous]
    public class LoginController : Controller
    {
        private readonly Negocio.Usuario _oUsuarioN;
        private readonly Negocio.Sucursal _oSucursalN;
        private readonly Negocio.Empresa _oEmpresaN;
        private readonly WebCore.Services.IUsuarioSesionService _sesion;
        private readonly ILogger<LoginController> _logger;

        // _sesion solo lo usa CambiarSucursal (2026-09-07, ver docs/DECISIONS.md): esa accion
        // corre YA logueado, con la empresa real del usuario -- distinto de _oUsuarioN/_oSucursalN
        // de arriba, que a proposito usan EmpresaContextNulo porque Index/ValidarLogin corren
        // ANTES de saber a que empresa pertenece el usuario.
        public LoginController(WebCore.Services.IUsuarioSesionService sesion, ILogger<LoginController> logger)
        {
            IEmpresaContext empresaNula = new EmpresaContextNulo();
            _oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(empresaNula);
            _oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(empresaNula);
            _oEmpresaN = WebCore.Infrastructure.NegocioFactory.CrearEmpresa(empresaNula);
            _sesion = sesion;
            _logger = logger;
        }

        [HttpGet]
        public IActionResult Index(string returnUrl = "")
        {
            // Deja emitida la cookie de identificacion del navegador (dispositivo seguro) antes del POST.
            DispositivoNavegador.AsegurarToken(HttpContext);

            var model = new LoginIndexVm
            {
                ReturnUrl = returnUrl ?? "",
                Error = TempData["Error"] as string,
                Success = TempData["Success"] as string
            };

            return VistaLogin(model, cuit: null);
        }

        // Login por CUIT (2026-10-02, ver docs/DECISIONS.md "Login por CUIT, clave rapida (PIN) y
        // politica de clave"): /Login/20306210786. Identifica la empresa desde la URL. Si el
        // dispositivo ya esta autorizado para esa empresa, el input de usuario pasa a ser una lista
        // de sus usuarios activos (no admin) y la clave acepta el PIN; si no (o si el CUIT no existe),
        // se muestra el formulario normal, sin listar a nadie ni revelar si el CUIT existe.
        [HttpGet("Login/{cuit:long}")]
        public IActionResult IndexPorCuit(long cuit, string returnUrl = "", string? serie = "",
            string? pcClave = "", string? pcFirma = "", string? pcDesafio = "", string? pcOrigen = "")
        {
            DispositivoNavegador.AsegurarToken(HttpContext);

            var model = new LoginIndexVm
            {
                ReturnUrl = returnUrl ?? "",
                // Identidad de la PC que el JS de la pagina obtiene del agente de impresion y reenvia aca para que una PC
                // autorizada (no por cookie) tambien vea la lista de usuarios: la firma (agente 2.2.0+) o, del agente
                // viejo, el codigo de procesador. ArmarVistaLogin los verifica y los descarta.
                NumeroSerieDispositivo = LimitarSerie(serie),
                PcClave = pcClave ?? "",
                PcFirma = pcFirma ?? "",
                PcDesafio = pcDesafio ?? "",
                PcOrigen = pcOrigen ?? "",
                Error = TempData["Error"] as string,
                Success = TempData["Success"] as string
            };

            return VistaLogin(model, cuit);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> Index(LoginIndexVm model)
        {
            return ProcesarLoginAsync(model, cuit: null);
        }

        [HttpPost("Login/{cuit:long}")]
        [ValidateAntiForgeryToken]
        public Task<IActionResult> IndexPorCuit(long cuit, LoginIndexVm model)
        {
            return ProcesarLoginAsync(model, cuit);
        }

        // Mensajes del login (el maximo de intentos por usuario, hoy 7, sale de GetAccountLockoutMaxAttempts).
        private const string MensajeCuentaBloqueada = "Tu usuario está bloqueado por intentos fallidos. Podés desbloquearlo con el botón de abajo (te mandamos un mail) o pedirle a un administrador que lo desbloquee.";
        private const string MensajeBloqueadoDesdeNoSeguro = "Se bloqueó el ingreso a este usuario desde dispositivos no autorizados por demasiados intentos fallidos. Podés ingresar desde tu dispositivo habitual o desbloquearlo con el botón de abajo (te mandamos un mail).";
        private const string MensajeCredencialesInvalidas = "No fue posible iniciar sesión con los datos ingresados.";

        private async Task<IActionResult> ProcesarLoginAsync(LoginIndexVm model, long? cuit)
        {
            model.Usuario = (model.Usuario ?? "").Trim();
            model.Clave = model.Clave ?? "";
            model.ReturnUrl = model.ReturnUrl ?? "";
            // El CUIT sale solo de la URL (nunca de un campo del formulario).
            model.Cuit = cuit;

            if (!ModelState.IsValid)
                return VistaLogin(model, cuit);

            string ip = ObtenerDireccionIp();
            var empresaCuit = cuit.HasValue ? BuscarEmpresaActivaPorCuit(cuit.Value) : null;

            // Resuelto ANTES del rate limiter por IP: (a) decide si este login viene de un
            // dispositivo seguro y saltea el bloqueo por IP -- NO el bloqueo por cuenta, que sigue
            // igual mas abajo sin excepcion; (b) lo reusa el chequeo de cuenta bloqueada.
            var candidato = _oUsuarioN.ObtenerUsuarioPorIdentificador(model.Usuario);

            // Con un CUIT valido en la URL el usuario tiene que ser de esa empresa; si no, se trata
            // como inexistente (mismo mensaje generico y sin contar intentos contra otra empresa).
            if (candidato != null && empresaCuit != null && candidato.IdEmpresa != empresaCuit.IdEmpresa)
                candidato = null;

            // Un dispositivo es "seguro" por (a) la firma de la PC que hace el agente de impresion 2.2.0+
            // (IdentidadPc), (b) la cookie del navegador ya autorizada (celular / PC sin agente) o, en la
            // transicion, (c) el codigo de procesador del agente viejo. Un dispositivo bloqueado por el
            // admin no cuenta como seguro ni se puede re-autorizar.
            string tokenNavegador = DispositivoNavegador.AsegurarToken(HttpContext);
            string serieToken = Negocio.DispositivoSeguro.SerieDeToken(tokenNavegador);
            string? seriePc = VerificarFirmaPc(model.PcClave, model.PcFirma, model.PcDesafio, model.PcOrigen, serieToken);
            Entidades.DispositivoSeguro? dispositivoAutorizado = null;
            Entidades.DispositivoSeguro? dispositivoBloqueado = null;
            if (candidato != null)
                (dispositivoAutorizado, dispositivoBloqueado) = ResolverDispositivo(candidato.IdEmpresa, model.NumeroSerieDispositivo, serieToken, seriePc);
            bool esDispositivoSeguro = dispositivoAutorizado != null;

            if (!esDispositivoSeguro && LoginRateLimiter.IsBlocked(ip, model.Usuario, out var retryAfter))
            {
                Response.StatusCode = 429;
                model.Clave = "";
                model.Error = string.Format(
                    CultureInfo.CurrentCulture,
                    "Se supero el maximo de intentos. Espera {0} minuto(s) y volve a intentar.",
                    Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes)));
                return VistaLogin(model, cuit);
            }

            // Cuenta bloqueada por intentos fallidos (distinto del rate limiter por IP de arriba):
            // se chequea antes de validar la contraseña, para no seguir contando intentos contra
            // una cuenta ya bloqueada. Dos bloqueos segun el origen de los fallos (ver
            // Entidades.Usuario.BloqueadoNoSeguro): el de cuenta completa (fallos desde dispositivo
            // seguro) bloquea todo; el "no seguro" solo bloquea los logins desde dispositivos no
            // seguros, asi un desconocido no puede dejar afuera al dueño de la cuenta.
            bool cuentaBloqueada = candidato != null && candidato.Activo && candidato.Bloqueado;
            bool bloqueadoDesdeNoSeguro = candidato != null && candidato.Activo && !esDispositivoSeguro && candidato.BloqueadoNoSeguro;
            if (cuentaBloqueada || bloqueadoDesdeNoSeguro)
            {
                // En dispositivo seguro no se suma contra la IP (misma regla que el resto del login).
                if (!esDispositivoSeguro)
                    LoginRateLimiter.RegisterFailure(ip, model.Usuario);
                model.Clave = "";
                model.Error = cuentaBloqueada ? MensajeCuentaBloqueada : MensajeBloqueadoDesdeNoSeguro;
                model.OfrecerDesbloqueo = true;
                return VistaLogin(model, cuit);
            }

            // Credencial: en dispositivo seguro, un usuario no admin con PIN configurado puede entrar
            // con el PIN (clave rapida, 4-6 digitos); si no coincide (o no aplica) se prueba como
            // clave completa. El PIN NUNCA vale desde un dispositivo no seguro ni para admins.
            Entidades.Usuario? user = null;
            string metodoAuth = MetodoAuthClave;
            if (candidato != null && candidato.Activo && esDispositivoSeguro && !candidato.Admin
                && Negocio.PoliticaClave.TieneFormaDePin(model.Clave) && _oUsuarioN.VerificarPin(candidato, model.Clave))
            {
                user = candidato;
                metodoAuth = MetodoAuthPin;
            }
            else
            {
                user = _oUsuarioN.ValidarUsuarioWeb(model.Usuario, model.Clave);
            }

            // Misma regla que el candidato: con un CUIT valido en la URL, la credencial tiene que ser de esa empresa.
            if (user != null && empresaCuit != null && user.IdEmpresa != empresaCuit.IdEmpresa)
                user = null;

            if (user != null && user.Activo)
            {
                IEmpresaContext empresa = new EmpresaContextFijo(user.IdEmpresa);
                var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(empresa);
                var oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(empresa);

                user = oUsuarioN.getUsuarioById(user.Id, sinRestriccionDeTenant: true);
                if (user == null)
                {
                    model.Clave = "";
                    model.Error = MensajeCredencialesInvalidas;
                    return VistaLogin(model, cuit);
                }

                user.Sucursal = user.IdSucursal > 0 ? oSucursalN.findById(user.IdSucursal) : null;
                user.SucursalNombre = user.Sucursal?.SucursalNombre ?? "";
                user.Permisos = oUsuarioN.getPermisosUsuario(user.Id);

                // Resetea el contador del origen desde el que entro (seguro / no seguro).
                oUsuarioN.RegistrarLoginExitoso(user, esDispositivoSeguro);

                // Horario laboral (a nivel empresa): un empleado no-admin que intenta loguearse
                // fuera de las 2 jornadas configuradas queda bloqueado aca, ANTES de crear sesion
                // -- no se toca el rate limiter (las credenciales eran correctas).
                switch (EvaluarReglasPostCredencial(user, esDispositivoSeguro))
                {
                    case ReglaPostCredencial.FueraDeHorario:
                        model.Clave = "";
                        model.Error = MensajeFueraDeHorario;
                        return VistaLogin(model, cuit);
                    case ReglaPostCredencial.DispositivoNoAutorizado:
                        // Con el agente nuevo se autoriza la PC (sirve con cualquier navegador); si no, este navegador.
                        return DispositivoNoAutorizadoTrasClaveValida(user, ip, model, seriePc ?? serieToken, dispositivoBloqueado);
                }

                string motivoLogin = metodoAuth == MetodoAuthPin
                    ? "Login con clave rápida (PIN) desde dispositivo seguro"
                    : (dispositivoAutorizado != null ? "Login desde dispositivo seguro" : "Login correcto");
                return await CompletarLoginAsync(
                    user, model.ReturnUrl, ip, model.Usuario, dispositivoAutorizado, motivoLogin, metodoAuth, model.RecordarUsuario);
            }

            // Solo cuenta contra el bloqueo persistente si el usuario/email existe y esta activo --
            // no tiene sentido bloquear por intentos contra una cuenta que no existe o inactiva.
            string mensajeError = MensajeCredencialesInvalidas;
            if (candidato != null && candidato.Activo)
            {
                int maxIntentos = GetAccountLockoutMaxAttempts();
                var resultado = _oUsuarioN.RegistrarIntentoFallido(candidato, maxIntentos, esDispositivoSeguro, sinRestriccionDeTenant: true);

                string origen = esDispositivoSeguro ? "dispositivo seguro" : "dispositivo no seguro";
                RegistrarAcceso(candidato, false,
                    string.Format(CultureInfo.InvariantCulture, "Credencial incorrecta ({0}/{1}, {2})", resultado.IntentosFallidos, maxIntentos, origen),
                    ip, null);

                if (resultado.SeAcabaDeBloquear)
                {
                    RegistrarAcceso(candidato, false,
                        resultado.BloqueoCuentaCompleta
                            ? "Usuario bloqueado por intentos fallidos"
                            : "Usuario bloqueado para ingresos desde dispositivos no seguros por intentos fallidos",
                        ip, null);
                    mensajeError = resultado.BloqueoCuentaCompleta ? MensajeCuentaBloqueada : MensajeBloqueadoDesdeNoSeguro;
                    model.OfrecerDesbloqueo = true;
                }
                else
                {
                    // "Te quedan N intentos" recien desde el 3.er error (ver Negocio.Usuario).
                    int? restantes = Negocio.Usuario.IntentosRestantesParaAvisar(resultado);
                    if (restantes.HasValue)
                    {
                        mensajeError = string.Format(
                            CultureInfo.CurrentCulture,
                            "{0} Te quedan {1} intento(s) antes de que se bloquee {2}.",
                            MensajeCredencialesInvalidas,
                            restantes.Value,
                            esDispositivoSeguro ? "tu usuario" : "el ingreso desde dispositivos no autorizados");
                    }
                }
            }

            // En dispositivo seguro no se suma contra la IP: una oficina entera detras de la misma IP
            // no debe quedar afuera porque alguien se equivoca en un equipo autorizado.
            if (!esDispositivoSeguro)
                LoginRateLimiter.RegisterFailure(ip, model.Usuario);
            model.Clave = "";
            model.Error = mensajeError;
            return VistaLogin(model, cuit);
        }

        // El ID de hardware viaja por query string: se acota el largo y los caracteres (nunca se refleja
        // crudo) antes de usarlo.
        private static string LimitarSerie(string? serie)
        {
            serie = (serie ?? "").Trim();
            if (serie.Length == 0 || serie.Length > 100 || serie.Any(c => !(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ':')))
                return "";
            return serie;
        }

        // Busca la empresa del CUIT de la URL. null si no existe o esta inactiva: el formulario se
        // comporta como el login generico, sin revelar si el CUIT existe.
        private Entidades.Empresa? BuscarEmpresaActivaPorCuit(long cuit)
        {
            try
            {
                var empresa = _oSucursalN.findEmpresaByCuit(cuit);
                return empresa != null && empresa.Activa != 0 ? empresa : null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo resolver la empresa por CUIT para el login.");
                return null;
            }
        }

        private IActionResult VistaLogin(LoginIndexVm model, long? cuit)
        {
            return View("Index", ArmarVistaLogin(model, cuit));
        }

        // Completa lo que el formulario no manda: empresa del CUIT y, SOLO si este dispositivo ya
        // esta autorizado para esa empresa, la lista de usuarios. La URL con CUIT es publica (el CUIT
        // de una empresa se averigua facil): listar nombres de empleados a cualquiera filtraria
        // informacion y serviria para enumerar y bloquear cuentas ajenas.
        private LoginIndexVm ArmarVistaLogin(LoginIndexVm model, long? cuit)
        {
            model.Cuit = null;
            model.EmpresaNombre = "";
            model.UsuariosLista = new List<LoginUsuarioItem>();
            model.DispositivoSeguro = false;

            // Identidad de la PC (2026-12-16): se toma la firma recibida (por la URL del login por CUIT o por el POST) y la
            // pagina sale con un desafio nuevo para que el agente firme otra vez (cada desafio sirve una sola vez).
            string serieToken = Negocio.DispositivoSeguro.SerieDeToken(DispositivoNavegador.AsegurarToken(HttpContext));
            var firmaRecibida = new FirmaPc { Clave = model.PcClave, Firma = model.PcFirma, Desafio = model.PcDesafio, Origen = model.PcOrigen };
            model.PcClave = "";
            model.PcFirma = "";
            model.PcOrigen = "";
            model.PcDesafio = IdentidadPc.CrearDesafio(HttpContext.RequestServices.GetRequiredService<IDataProtectionProvider>(), serieToken);

            // Login desde el celular (2026-12-08): usuario recordado en este navegador. Se usa si el
            // formulario viene vacio (GET) o vuelve con ese mismo usuario (clave mal); si tipeo otro, no.
            string? recordado = LoginCelularCookies.LeerUltimoUsuario(HttpContext);
            model.UsuarioRecordado = "";
            if (recordado != null && (string.IsNullOrEmpty(model.Usuario) || string.Equals(model.Usuario, recordado, StringComparison.OrdinalIgnoreCase)))
            {
                model.UsuarioRecordado = recordado;
                model.Usuario = recordado;
            }

            // Huella automatica: solo si ya se uso en este navegador, sin error en pantalla y sin venir de
            // un "Cerrar sesion" elegido por el usuario (TempData lo deja Logout). El JS ademas exige celular.
            bool vieneDeCerrarSesion = TempData[TempSinHuellaAutomatica] is bool sinHuella && sinHuella;
            model.HuellaAutomatica = PasskeySettings.Habilitado
                && LoginCelularCookies.TieneHuella(HttpContext)
                && string.IsNullOrWhiteSpace(model.Error)
                && !vieneDeCerrarSesion;

            if (!cuit.HasValue)
                return model;

            var empresa = BuscarEmpresaActivaPorCuit(cuit.Value);
            if (empresa == null)
                return model;

            model.Cuit = cuit;
            model.EmpresaNombre = !string.IsNullOrWhiteSpace(empresa.NombreFantasia) ? empresa.NombreFantasia : (empresa.RazonSocialAfip ?? "");

            // Una identidad recibida por la URL solo se usa si esta IP no viene probando muchas (evita
            // adivinar codigos de procesador de equipos autorizados para ver la lista de usuarios).
            string ip = ObtenerDireccionIp();
            string? serieHardware = model.NumeroSerieDispositivo;
            bool vinoIdentidad = !string.IsNullOrEmpty(serieHardware) || !firmaRecibida.Vacia;
            string? seriePc = null;
            if (vinoIdentidad && SerieProbeThrottle.EstaBloqueada(ip))
                serieHardware = null;
            else
                seriePc = VerificarFirmaPc(firmaRecibida.Clave, firmaRecibida.Firma, firmaRecibida.Desafio, firmaRecibida.Origen, serieToken);

            var (autorizado, _) = ResolverDispositivo(empresa.IdEmpresa, serieHardware, serieToken, seriePc);
            if (autorizado == null)
            {
                if (vinoIdentidad)
                    SerieProbeThrottle.RegistrarIntentoFallido(ip);
                return model;
            }

            model.DispositivoSeguro = true;
            try
            {
                model.UsuariosLista = (_oUsuarioN.ListarUsuariosParaLogin(empresa.IdEmpresa) ?? new List<Entidades.Usuario>())
                    .Where(u => u != null && !string.IsNullOrWhiteSpace(u.User))
                    .Select(u => new LoginUsuarioItem
                    {
                        Usuario = u.User,
                        Nombre = string.IsNullOrWhiteSpace(u.Nombre) ? u.User : u.Nombre
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                // Si no se puede armar la lista, el login sigue con el input de texto normal.
                _logger.LogWarning(ex, "No se pudo listar los usuarios de la empresa {IdEmpresa} para el login por CUIT.", empresa.IdEmpresa);
            }

            return model;
        }

        // Valores del claim SesionClaims.AuthMethod.
        private const string MetodoAuthClave = "clave";
        private const string MetodoAuthPin = "pin";
        private const string MetodoAuthHuella = "huella";

        // Mensaje generico deliberado (2026-09-09, port de Web/Controllers/LoginController.cs:22):
        // nunca revela si el usuario/email ingresado existe -- evita que este endpoint sirva para
        // enumerar cuentas reales.
        private const string GenericRecoveryMessage = "Si los datos ingresados corresponden a un usuario registrado, recibirás instrucciones para recuperar tu contraseña. Si no te llega el mail, comunicate con el administrador de tu empresa.";

        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View(new PasswordRecoveryRequestVm());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ForgotPassword(PasswordRecoveryRequestVm model)
        {
            model ??= new PasswordRecoveryRequestVm();
            model.UsuarioOEmail = (model.UsuarioOEmail ?? "").Trim();

            if (!ModelState.IsValid)
                return View(model);

            string ip = ObtenerDireccionIp();

            // Rate limiting por IP (mejora de seguridad nueva, ver cabecera del archivo) -- se
            // registra el intento ANTES de chequear el bloqueo para que el propio intento que
            // dispara el bloqueo ya cuente, igual que LoginRateLimiter.
            if (PasswordResetRateLimiter.IsBlocked(ip, out var retryAfter))
            {
                Response.StatusCode = 429;
                model.Mensaje = string.Format(
                    CultureInfo.CurrentCulture,
                    "Se superó el máximo de solicitudes. Esperá {0} minuto(s) y volvé a intentar.",
                    Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes)));
                return View(model);
            }

            PasswordResetRateLimiter.RegisterRequest(ip);

            try
            {
                var usuarios = _oUsuarioN.BuscarUsuariosPorIdentificador(model.UsuarioOEmail, true)
                    .Where(u => u != null && u.Activo)
                    .ToList();

                foreach (var usuario in usuarios)
                {
                    if (string.IsNullOrWhiteSpace(usuario.Email))
                        continue;

                    string rawToken = PasswordSecurity.GenerateToken();
                    string tokenHash = PasswordSecurity.ComputeSha256Base64(rawToken);
                    int expirationMinutes = GetPasswordResetExpirationMinutes();
                    DateTime nowUtc = DateTime.UtcNow;

                    _oUsuarioN.CrearTokenRecuperacion(new Entidades.UsuarioPasswordResetToken
                    {
                        IdUsuario = usuario.Id,
                        IdEmpresa = usuario.IdEmpresa,
                        TokenHash = tokenHash,
                        FechaCreacionUtc = nowUtc,
                        FechaExpiracionUtc = nowUtc.AddMinutes(expirationMinutes),
                        Usado = false,
                        IdentificadorSolicitado = model.UsuarioOEmail,
                        EmailDestino = usuario.Email ?? ""
                    });

                    if (SmtpMailHelper.IsConfigured())
                    {
                        string resetUrl = Url.Action("ResetPassword", "Login", new { token = rawToken }, Request.Scheme) ?? "";
                        SmtpMailHelper.SendPasswordReset(usuario.Email, usuario.Nombre, resetUrl, expirationMinutes);
                    }
                }
            }
            catch
            {
                // Se responde igual para no filtrar informacion sensible (mismo criterio que
                // clasico) -- un fallo de SMTP/DB no debe revelar si la cuenta existe.
            }

            TempData["Success"] = GenericRecoveryMessage;
            return RedirectToAction("Index");
        }

        [HttpGet]
        public IActionResult ResetPassword(string token = "")
        {
            var model = new PasswordResetVm
            {
                Token = token ?? "",
                TokenValido = TokenEsValido(token, "reset")
            };

            if (!model.TokenValido)
                model.Mensaje = "El enlace de recuperación no es válido o ya venció.";

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ResetPassword(PasswordResetVm model)
        {
            model ??= new PasswordResetVm();
            model.Token = model.Token ?? "";
            model.TokenValido = TokenEsValido(model.Token, "reset");

            // Politica de clave segura (min. 8, letra + numero + caracter especial, sin espacios).
            // Un reset por mail no sabe el usuario hasta resolver el token: se valida sin comparar
            // contra el nombre de usuario (esa comparacion se hace abajo, ya con el usuario cargado).
            if (!string.IsNullOrEmpty(model.NuevaClave))
            {
                string? errorClave = Negocio.PoliticaClave.ValidarClave(model.NuevaClave);
                if (errorClave != null)
                    ModelState.AddModelError(nameof(model.NuevaClave), errorClave);
            }

            if (!model.TokenValido)
                ModelState.AddModelError("", "El enlace de recuperación no es válido o ya venció.");

            if (!ModelState.IsValid)
                return View(model);

            string tokenHash = PasswordSecurity.ComputeSha256Base64(model.Token);
            var token = _oUsuarioN.ObtenerTokenRecuperacion(tokenHash);
            if (token == null || token.Usado || token.Proposito != "reset" || token.FechaExpiracionUtc < DateTime.UtcNow)
            {
                model.TokenValido = false;
                model.Mensaje = "El enlace de recuperación no es válido o ya venció.";
                ModelState.AddModelError("", model.Mensaje);
                return View(model);
            }

            var usuario = _oUsuarioN.getUsuarioById(token.IdUsuario, sinRestriccionDeTenant: true);
            if (usuario == null || !usuario.Activo)
            {
                model.TokenValido = false;
                ModelState.AddModelError("", "No fue posible actualizar la contraseña.");
                return View(model);
            }

            // Ahora que se conoce el usuario: la clave no puede ser igual a su nombre de acceso.
            string? errorClaveUsuario = Negocio.PoliticaClave.ValidarClave(model.NuevaClave, usuario.User);
            if (errorClaveUsuario != null)
            {
                ModelState.AddModelError(nameof(model.NuevaClave), errorClaveUsuario);
                return View(model);
            }

            _oUsuarioN.ActualizarPasswordWebSeguro(usuario.Id, model.NuevaClave, sinRestriccionDeTenant: true);
            _oUsuarioN.MarcarTokenRecuperacionComoUsado(token.Id);
            _oUsuarioN.InvalidarTokensPendientesUsuario(usuario.Id, "reset");

            TempData["Success"] = "Tu contraseña fue actualizada correctamente. Ya podés iniciar sesión.";
            return RedirectToAction("Index");
        }

        // ---------------------------------------------------------------------------------
        // Desbloqueo de usuario por mail (2026-10-02, ver docs/DECISIONS.md "Login por CUIT, clave
        // rapida (PIN) y politica de clave"). Cierra el gap "mail de desbloqueo no portado a
        // WebCore" (cabecera de este archivo): al bloquearse un usuario (por intentos fallidos) el
        // login ofrece "Desbloquear usuario", que manda un link de un solo uso al mail registrado
        // del usuario. Reusa el mecanismo de tokens de recuperacion de contraseña (mismo token de 32
        // bytes, hash SHA-256, un solo uso) con proposito "unlock". El desbloqueo y el pedido quedan
        // en la auditoria de accesos. Limpia ambos bloqueos (seguro y no seguro).
        // ---------------------------------------------------------------------------------

        // Respuesta unica del pedido: no revela si el usuario existe, esta bloqueado o tiene mail.
        private const string MensajeSolicitudDesbloqueo = "Si el usuario existe, está bloqueado y tiene un mail cargado, te enviamos un enlace para desbloquearlo. Revisá tu correo (también la carpeta de spam). Si no te llega, comunicate con el administrador de tu empresa.";

        private const string MensajeEnlaceDesbloqueoInvalido = "El enlace de desbloqueo no es válido o ya venció.";

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SolicitarDesbloqueo(string? usuario, long? cuit)
        {
            usuario = (usuario ?? "").Trim();
            string ip = ObtenerDireccionIp();

            IActionResult Volver() => cuit.HasValue
                ? RedirectToAction(nameof(IndexPorCuit), new { cuit = cuit.Value })
                : RedirectToAction(nameof(Index));

            if (usuario.Length == 0)
            {
                TempData["Error"] = "Ingresá tu usuario o email para desbloquearlo.";
                return Volver();
            }

            // Rate limit propio por IP (el mismo de "olvidé mi contraseña"): evita usar este boton
            // para llenar de mails la casilla de alguien.
            if (PasswordResetRateLimiter.IsBlocked(ip, out var retryAfter))
            {
                Response.StatusCode = 429;
                TempData["Error"] = string.Format(
                    CultureInfo.CurrentCulture,
                    "Se superó el máximo de solicitudes. Esperá {0} minuto(s) y volvé a intentar.",
                    Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes)));
                return Volver();
            }

            PasswordResetRateLimiter.RegisterRequest(ip);

            try
            {
                var bloqueados = _oUsuarioN.BuscarUsuariosPorIdentificador(usuario, true)
                    .Where(u => u != null && u.Activo && (u.Bloqueado || u.BloqueadoNoSeguro))
                    .ToList();

                foreach (var bloqueado in bloqueados)
                {
                    RegistrarAcceso(bloqueado, false, "Desbloqueo solicitado por mail", ip, null);
                    EnviarMailDesbloqueo(bloqueado);
                }
            }
            catch (Exception ex)
            {
                // Se responde igual (no filtrar si la cuenta existe); el fallo queda en el log.
                _logger.LogError(ex, "No se pudo procesar la solicitud de desbloqueo.");
            }

            TempData["Success"] = MensajeSolicitudDesbloqueo;
            return Volver();
        }

        // Token de desbloqueo + mail, solo si SMTP esta configurado y el usuario tiene un mail valido.
        // Nunca propaga una excepcion: un fallo de envio no debe romper el login.
        private void EnviarMailDesbloqueo(Entidades.Usuario usuario)
        {
            if (usuario == null || !SmtpMailHelper.IsValidEmail(usuario.Email) || !SmtpMailHelper.IsConfigured())
                return;

            try
            {
                string rawToken = PasswordSecurity.GenerateToken();
                string tokenHash = PasswordSecurity.ComputeSha256Base64(rawToken);
                int expirationMinutes = GetPasswordResetExpirationMinutes();
                DateTime nowUtc = DateTime.UtcNow;

                // Un solo enlace vigente por usuario: se invalidan los anteriores.
                _oUsuarioN.InvalidarTokensPendientesUsuario(usuario.Id, "unlock");
                _oUsuarioN.CrearTokenRecuperacion(new Entidades.UsuarioPasswordResetToken
                {
                    IdUsuario = usuario.Id,
                    IdEmpresa = usuario.IdEmpresa,
                    TokenHash = tokenHash,
                    FechaCreacionUtc = nowUtc,
                    FechaExpiracionUtc = nowUtc.AddMinutes(expirationMinutes),
                    Usado = false,
                    IdentificadorSolicitado = usuario.User ?? "",
                    EmailDestino = usuario.Email ?? "",
                    Proposito = "unlock"
                });

                string unlockUrl = Url.Action("UnlockAccount", "Login", new { token = rawToken }, Request.Scheme) ?? "";
                SmtpMailHelper.SendAccountUnlock(usuario.Email, usuario.Nombre, unlockUrl, expirationMinutes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo enviar el mail de desbloqueo al usuario {IdUsuario}.", usuario.Id);
            }
        }

        // Mismo patron de 2 pasos que ResetPassword (GET muestra, POST actua): evita que un link
        // cargado pasivamente (ej. previsualizacion de un cliente de correo) dispare el
        // desbloqueo solo -- hace falta un click explicito en el boton del POST.
        [HttpGet]
        public IActionResult UnlockAccount(string token = "")
        {
            var model = new UnlockAccountVm
            {
                Token = token ?? "",
                TokenValido = TokenEsValido(token, "unlock")
            };

            if (!model.TokenValido)
                model.Mensaje = MensajeEnlaceDesbloqueoInvalido;

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UnlockAccount(UnlockAccountVm model)
        {
            model ??= new UnlockAccountVm();
            model.Token = model.Token ?? "";
            model.TokenValido = TokenEsValido(model.Token, "unlock");

            if (!model.TokenValido)
            {
                model.Mensaje = MensajeEnlaceDesbloqueoInvalido;
                return View(model);
            }

            string tokenHash = PasswordSecurity.ComputeSha256Base64(model.Token);
            var token = _oUsuarioN.ObtenerTokenRecuperacion(tokenHash);
            if (token == null || token.Usado || token.Proposito != "unlock" || token.FechaExpiracionUtc < DateTime.UtcNow)
            {
                model.TokenValido = false;
                model.Mensaje = MensajeEnlaceDesbloqueoInvalido;
                return View(model);
            }

            var usuario = _oUsuarioN.getUsuarioById(token.IdUsuario, sinRestriccionDeTenant: true);
            if (usuario == null || !usuario.Activo)
            {
                model.TokenValido = false;
                model.Mensaje = MensajeEnlaceDesbloqueoInvalido;
                return View(model);
            }

            _oUsuarioN.DesbloquearUsuario(token.IdUsuario, sinRestriccionDeTenant: true);
            _oUsuarioN.MarcarTokenRecuperacionComoUsado(token.Id);
            _oUsuarioN.InvalidarTokensPendientesUsuario(token.IdUsuario, "unlock");
            RegistrarAcceso(usuario, true, "Usuario desbloqueado por mail", ObtenerDireccionIp(), null);

            TempData["Success"] = "Tu usuario fue desbloqueado correctamente. Ya podés iniciar sesión.";
            return RedirectToAction(nameof(Index));
        }

        // ---------------------------------------------------------------------------------
        // Clave rapida (PIN) -- alta/cambio/baja por el propio usuario, con sesion iniciada
        // (2026-10-02, ver docs/DECISIONS.md "Login por CUIT, clave rapida (PIN) y politica de
        // clave"). Siempre pide la clave actual (un PIN nuevo es una credencial nueva: no debe poder
        // crearla quien deja la sesion abierta). No hay PIN para admin. El PIN solo sirve desde un
        // dispositivo seguro: eso lo aplica el login, no esta pantalla.
        // ---------------------------------------------------------------------------------

        [Authorize]
        [HttpGet]
        public IActionResult ChangePin()
        {
            // [Authorize] a nivel accion no pisa el [AllowAnonymous] de la clase: sin sesion UsuarioActual lanza,
            // asi que se chequea antes y se manda al ingreso.
            if (!_sesion.EstaAutenticado || _sesion.UsuarioActual == null)
                return RedirectToAction("Index");

            return View(ArmarChangePinVm(new ChangePinVm
            {
                Error = TempData["Error"] as string,
                Success = TempData["Success"] as string
            }));
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ChangePin(ChangePinVm model, string? accion)
        {
            if (!_sesion.EstaAutenticado || _sesion.UsuarioActual == null)
                return RedirectToAction("Index");

            model ??= new ChangePinVm();
            bool quitar = string.Equals(accion, "quitar", StringComparison.OrdinalIgnoreCase);

            var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_sesion.Empresa, _sesion.Parametros);
            var usuarioActual = oUsuarioN.getUsuarioById(_sesion.UsuarioActual.Id);

            if (usuarioActual == null || !usuarioActual.Activo)
                ModelState.AddModelError("", "No fue posible actualizar la clave rápida.");
            else if (usuarioActual.Admin && !WebCore.Helpers.PosOfflineDisponibilidad.Disponible(_sesion.Empresa))
                ModelState.AddModelError("", "Los administradores no usan clave rápida: ingresan siempre con su contraseña.");
            else if (string.IsNullOrEmpty(model.ClaveActual) || oUsuarioN.ValidarUsuarioWeb(usuarioActual.User, model.ClaveActual) == null)
                ModelState.AddModelError(nameof(model.ClaveActual), "La contraseña actual es incorrecta.");

            if (!quitar && usuarioActual != null)
            {
                string? errorPin = Negocio.PoliticaClave.ValidarPin(model.NuevoPin, usuarioActual.Id);
                if (errorPin != null)
                    ModelState.AddModelError(nameof(model.NuevoPin), errorPin);
                else if (!string.Equals(model.NuevoPin, model.ConfirmarPin, StringComparison.Ordinal))
                    ModelState.AddModelError(nameof(model.ConfirmarPin), "La confirmación no coincide con el PIN.");
            }

            if (!ModelState.IsValid)
                return View(ArmarChangePinVm(model));

            if (quitar)
            {
                oUsuarioN.QuitarPin(usuarioActual!.Id);
                RegistrarAcceso(usuarioActual, true, "Clave rápida (PIN) eliminada", ObtenerDireccionIp(), null);
                TempData["Success"] = "Tu clave rápida fue eliminada. Desde ahora ingresás solo con tu contraseña.";
            }
            else
            {
                oUsuarioN.ActualizarPin(usuarioActual!.Id, model.NuevoPin);
                RegistrarAcceso(usuarioActual, true, "Clave rápida (PIN) configurada", ObtenerDireccionIp(), null);
                // Admin (2026-11-26): el login con internet no acepta su PIN; solo sirve en el POS sin conexion.
                TempData["Success"] = usuarioActual.Admin
                    ? "Tu PIN quedó configurado. Como sos administrador, solo sirve para entrar al POS cuando no hay conexión; con internet seguís ingresando con tu contraseña."
                    : "Tu clave rápida quedó configurada. Solo funciona desde dispositivos autorizados; desde cualquier otro dispositivo seguís ingresando con tu contraseña.";
            }

            return RedirectToAction(nameof(ChangePin));
        }

        private ChangePinVm ArmarChangePinVm(ChangePinVm model)
        {
            var usuario = _sesion.UsuarioActual;
            model.EsAdmin = usuario != null && usuario.Admin;
            model.PinSoloSinConexion = model.EsAdmin && WebCore.Helpers.PosOfflineDisponibilidad.Disponible(_sesion.Empresa);
            model.TienePin = usuario != null && usuario.TienePin;
            // Nunca se reenvian los valores tipeados.
            model.ClaveActual = "";
            model.NuevoPin = "";
            model.ConfirmarPin = "";
            return model;
        }

        private bool TokenEsValido(string? tokenRaw, string proposito)
        {
            if (string.IsNullOrWhiteSpace(tokenRaw))
                return false;

            try
            {
                string tokenHash = PasswordSecurity.ComputeSha256Base64(tokenRaw);
                var token = _oUsuarioN.ObtenerTokenRecuperacion(tokenHash);
                return token != null && !token.Usado && token.Proposito == proposito && token.FechaExpiracionUtc >= DateTime.UtcNow;
            }
            catch
            {
                return false;
            }
        }

        private static int GetPasswordResetExpirationMinutes()
        {
            if (int.TryParse(System.Configuration.ConfigurationManager.AppSettings["Security:PasswordResetTokenMinutes"], out var minutes) && minutes > 0)
                return minutes;

            return 60;
        }

        // ---------------------------------------------------------------------------------
        // Login por huella (passkeys WebAuthn, 2026-09-21, ver docs/DECISIONS.md "Login por huella
        // (passkeys)"). Credencial "descubrible": el usuario no escribe nada, el navegador le
        // muestra sus huellas registradas para este sitio y la firma identifica al usuario. La
        // huella reemplaza SOLO la contraseña: cuenta activa/bloqueada, rate limit, horario
        // laboral, dispositivo seguro y auditoria se siguen aplicando (EvaluarReglasPostCredencial,
        // CompletarLoginAsync). Las dos acciones responden JSON: el JS de Login/Index navega a la
        // URL que devuelven. El registro de una huella nueva vive en PasskeyController (con sesion).
        // ---------------------------------------------------------------------------------

        private const string SessionAssertionOptions = "fido2.assertionOptions";

        // Clave que se usa en LoginRateLimiter para los intentos por huella (no hay usuario tipeado);
        // el limite efectivo es por IP.
        private const string ClaveRateLimiterHuella = "(huella)";

        private const string MensajeHuellaInvalida = "No fue posible iniciar sesión con la huella. Probá de nuevo o ingresá con usuario y contraseña.";

        private JsonResult PasskeyError(string mensaje, int status = 400)
        {
            Response.StatusCode = status;
            return Json(new { ok = false, error = mensaje });
        }

        // Paso 1: desafio para que el navegador pida la huella. El desafio se guarda en la Session
        // y se consume una sola vez en PasskeyLogin.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult PasskeyOptions()
        {
            if (!PasskeySettings.Habilitado)
                return NotFound();

            if (LoginRateLimiter.IsBlocked(ObtenerDireccionIp(), ClaveRateLimiterHuella, out var retryAfter))
                return PasskeyError(MensajeRateLimit(retryAfter), 429);

            var fido2 = HttpContext.RequestServices.GetRequiredService<IFido2>();
            var options = fido2.GetAssertionOptions(new GetAssertionOptionsParams
            {
                // Lista vacia = credencial descubrible (sin pedir usuario antes).
                AllowedCredentials = new List<PublicKeyCredentialDescriptor>(),
                // Exige que el autenticador verifique al usuario (huella / PIN), no solo presencia.
                UserVerification = UserVerificationRequirement.Required
            });

            HttpContext.Session.SetString(SessionAssertionOptions, options.ToJson());
            return Json(options);
        }

        // Paso 2: verifica la firma que devolvio el autenticador y, si es valida, inicia sesion.
        // serieDispositivo (codigo de procesador del agente viejo) y pcClave/pcFirma/pcDesafio/pcOrigen (firma de la PC del
        // agente 2.2.0+): igual que el login por clave, para que el dispositivo seguro se reconozca tambien con la huella.
        // recordarUsuario: mismo criterio que LoginIndexVm.RecordarUsuario (lo manda passkey.js en celulares).
        // cuit: el de la direccion /Login/{cuit}; solo sirve para volver a esa misma pagina, no decide ningun acceso.
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PasskeyLogin(
            [FromBody] AuthenticatorAssertionRawResponse clientResponse, string? returnUrl = "", string? serieDispositivo = "",
            bool recordarUsuario = false,
            string? pcClave = "", string? pcFirma = "", string? pcDesafio = "", string? pcOrigen = "", long? cuit = null)
        {
            if (!PasskeySettings.Habilitado)
                return NotFound();

            string ip = ObtenerDireccionIp();
            if (LoginRateLimiter.IsBlocked(ip, ClaveRateLimiterHuella, out var retryAfter))
                return PasskeyError(MensajeRateLimit(retryAfter), 429);

            // Desafio de un solo uso: se borra siempre, aunque la verificacion falle.
            string? optionsJson = HttpContext.Session.GetString(SessionAssertionOptions);
            HttpContext.Session.Remove(SessionAssertionOptions);
            if (string.IsNullOrEmpty(optionsJson))
                return PasskeyError("La solicitud venció. Volvé a intentar.");

            var options = AssertionOptions.FromJson(optionsJson);
            var oPasskeyN = WebCore.Infrastructure.NegocioFactory.CrearUsuarioPasskey(new EmpresaContextNulo());

            // El tenant sale de la propia credencial (login sin usuario tipeado, tenant desconocido).
            var guardada = oPasskeyN.ObtenerPorCredentialIdSinTenant(clientResponse.RawId);
            if (guardada == null)
            {
                // Huella desconocida (quitada desde "Mi huella" o de otro sistema): este navegador deja de
                // pedirla sola al abrir el login (ver LoginCelularCookies).
                LoginCelularCookies.QuitarHuella(HttpContext);
                LoginRateLimiter.RegisterFailure(ip, ClaveRateLimiterHuella);
                return PasskeyError(MensajeHuellaInvalida, 401);
            }

            VerifyAssertionResult resultado;
            try
            {
                var fido2 = HttpContext.RequestServices.GetRequiredService<IFido2>();
                resultado = await fido2.MakeAssertionAsync(new MakeAssertionParams
                {
                    AssertionResponse = clientResponse,
                    OriginalOptions = options,
                    StoredPublicKey = guardada.PublicKey,
                    StoredSignatureCounter = (uint)guardada.SignCount,
                    // La credencial debe pertenecer al userHandle que informa el autenticador.
                    IsUserHandleOwnerOfCredentialIdCallback = (args, cancellationToken) => Task.FromResult(
                        args.UserHandle != null
                        && args.UserHandle.AsSpan().SequenceEqual(guardada.UserHandle)
                        && args.CredentialId.AsSpan().SequenceEqual(guardada.CredentialId))
                });
            }
            catch (Fido2VerificationException ex)
            {
                _logger.LogWarning(ex, "Verificacion de huella fallida para la passkey {IdPasskey} (usuario {IdUsuario}).", guardada.Id, guardada.IdUsuario);
                LoginRateLimiter.RegisterFailure(ip, ClaveRateLimiterHuella);
                return PasskeyError(MensajeHuellaInvalida, 401);
            }

            var oUsuarioN = CrearUsuarioNegocio(guardada.IdEmpresa);
            var user = CargarUsuarioParaSesion(oUsuarioN, guardada.IdUsuario, guardada.IdEmpresa);
            if (user == null || !user.Activo)
            {
                LoginRateLimiter.RegisterFailure(ip, ClaveRateLimiterHuella);
                return PasskeyError(MensajeHuellaInvalida, 401);
            }

            if (user.Bloqueado)
            {
                LoginRateLimiter.RegisterFailure(ip, ClaveRateLimiterHuella);
                return PasskeyError("Tu cuenta está bloqueada por intentos fallidos. Pedile a un administrador que la desbloquee.", 403);
            }

            // Firma valida: se registra el uso (el contador detecta credenciales clonadas).
            oPasskeyN.RegistrarUsoSinTenant(guardada.Id, resultado.SignCount);
            // Este navegador tiene huella: el login del celular la va a pedir sola la proxima vez.
            LoginCelularCookies.MarcarHuella(HttpContext);
            oUsuarioN.RegistrarLoginExitoso(user);

            // Mismo criterio de dispositivo seguro que el login por clave.
            string serieToken = Negocio.DispositivoSeguro.SerieDeToken(DispositivoNavegador.AsegurarToken(HttpContext));
            string? seriePc = VerificarFirmaPc(pcClave, pcFirma, pcDesafio, pcOrigen, serieToken);
            var (dispositivoAutorizado, dispositivoBloqueado) = ResolverDispositivo(user.IdEmpresa, serieDispositivo, serieToken, seriePc);

            switch (EvaluarReglasPostCredencial(user, dispositivoAutorizado != null))
            {
                case ReglaPostCredencial.FueraDeHorario:
                    return PasskeyError(MensajeFueraDeHorario, 403);
                case ReglaPostCredencial.DispositivoNoAutorizado:
                    if (dispositivoBloqueado != null)
                    {
                        RegistrarAcceso(user, false, "Dispositivo bloqueado por el administrador", ip, dispositivoBloqueado);
                        return PasskeyError("Este dispositivo fue bloqueado por el administrador. Pedile que lo habilite o ingresá desde otro dispositivo autorizado.", 403);
                    }

                    // Mismo flujo que el login por clave: codigo por mail para autorizar el dispositivo.
                    string nonce = VerificacionDispositivoStore.Instancia.CrearPedido(user.Id, user.IdEmpresa, seriePc ?? serieToken, returnUrl ?? "", cuit);
                    DispositivoNavegador.GuardarNoncePedido(HttpContext, nonce);
                    RegistrarAcceso(user, false, "Dispositivo no autorizado", ip, null);
                    return Json(new { ok = true, redirectUrl = Url.Action(nameof(DispositivoNoAutorizado)) });
            }

            var destino = await CompletarLoginAsync(user, returnUrl ?? "", ip, ClaveRateLimiterHuella, dispositivoAutorizado, "Login con huella", MetodoAuthHuella, recordarUsuario);
            return Json(new { ok = true, redirectUrl = (destino as RedirectResult)?.Url ?? Url.Content("~/Home/Index") });
        }

        private static string MensajeRateLimit(TimeSpan retryAfter)
        {
            return string.Format(
                CultureInfo.CurrentCulture,
                "Se superó el máximo de intentos. Esperá {0} minuto(s) y volvé a intentar.",
                Math.Max(1, (int)Math.Ceiling(retryAfter.TotalMinutes)));
        }

        // motivo = "inactividad": cierre automatico de inactividad.js (nadie eligio salir). Cualquier otro
        // cierre (menu "Cerrar sesion", boton del cartel) es del usuario: el login siguiente NO pide la
        // huella solo, para que salir no vuelva a entrar de inmediato (ver LoginCelularCookies).
        public async Task<IActionResult> Logout(string? motivo = null)
        {
            RegistrarLogoutConVentaEnCurso();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();
            if (!string.Equals(motivo, MotivoLogoutInactividad, StringComparison.Ordinal))
                TempData[TempSinHuellaAutomatica] = true;
            return RedirectToAction("Index");
        }

        private const string MotivoLogoutInactividad = "inactividad";
        private const string TempSinHuellaAutomatica = "SinHuellaAutomatica";

        // Bloqueo por inactividad (2026-10-15, ver docs/DECISIONS.md "Bloqueo por inactividad"): el usuario
        // eligio "Extender sesion" en el cartel de inactividad (Scripts/app/inactividad.js). La accion solo
        // confirma que la sesion sigue viva (el request renueva la cookie deslizante); el contador de
        // inactividad vive en el navegador. Sin antiforgery a proposito: un CSRF solo lograria mantener
        // abierta la sesion de la propia victima. Con la clase [AllowAnonymous] hay que chequear a mano.
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public IActionResult ExtenderSesion()
        {
            if (!_sesion.EstaAutenticado)
                return Unauthorized();
            return NoContent();
        }

        // Ventas en curso (ver docs/DECISIONS.md "Ventas en curso"): si al cerrar sesion la cuenta tiene
        // ventas del POS sin finalizar, queda constancia en cada una (evento LOGOUT). Nunca debe impedir el
        // logout: si falla solo se loguea.
        private void RegistrarLogoutConVentaEnCurso()
        {
            try
            {
                if (!WebCore.Helpers.PosBorradorSettings.Habilitado || !_sesion.EstaAutenticado) return;

                var usuario = _sesion.UsuarioActual;
                WebCore.Infrastructure.NegocioFactory.CrearVentaBorrador(_sesion.Empresa).RegistrarLogout(usuario.Id);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar el logout con ventas en curso.");
            }
        }

        // Cambiar clave desde el menu de usuario del POS (2026-09-10, item 6 de la segunda ronda
        // de pedidos, ver docs/DECISIONS.md). Port de Web/Controllers/LoginController.cs:291-337,
        // adaptado a IUsuarioSesionService en vez de Session["Usuario"] (mismo patron que
        // CambiarSucursal, arriba) -- esta accion corre con sesion YA iniciada (a diferencia de
        // ForgotPassword/ResetPassword, pre-login), asi que usa el _Layout.cshtml normal con
        // sidebar, no el layout standalone de login. Mismo criterio de seguridad ya aplicado a
        // PasswordResetVm (Batch E): minimo 6 caracteres, no 1 como el clasico.
        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword()
        {
            // [Authorize] a nivel accion no pisa el [AllowAnonymous] de la clase: sin sesion UsuarioActual lanza (500),
            // asi que se chequea la autenticacion antes y se manda al ingreso.
            if (!_sesion.EstaAutenticado || _sesion.UsuarioActual == null)
                return RedirectToAction("Index");

            var model = new ChangePasswordVm
            {
                Error = TempData["Error"] as string,
                Success = TempData["Success"] as string
            };
            return View(model);
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ChangePassword(ChangePasswordVm model)
        {
            if (!_sesion.EstaAutenticado || _sesion.UsuarioActual == null)
                return RedirectToAction("Index");

            model ??= new ChangePasswordVm();

            var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_sesion.Empresa, _sesion.Parametros);
            var usuarioActual = oUsuarioN.getUsuarioById(_sesion.UsuarioActual.Id);

            if (usuarioActual == null || !usuarioActual.Activo)
                ModelState.AddModelError("", "No fue posible actualizar la contraseña.");
            else if (oUsuarioN.ValidarUsuarioWeb(usuarioActual.User, model.ClaveActual) == null)
                ModelState.AddModelError(nameof(model.ClaveActual), "La contraseña actual es incorrecta.");

            // Politica de clave segura (ver Negocio.PoliticaClave).
            if (usuarioActual != null && !string.IsNullOrEmpty(model.NuevaClave))
            {
                string? errorClave = Negocio.PoliticaClave.ValidarClave(model.NuevaClave, usuarioActual.User);
                if (errorClave != null)
                    ModelState.AddModelError(nameof(model.NuevaClave), errorClave);
            }

            if (!ModelState.IsValid)
                return View(model);

            oUsuarioN.ActualizarPasswordWebSeguro(usuarioActual.Id, model.NuevaClave);
            oUsuarioN.InvalidarTokensPendientesUsuario(usuarioActual.Id, "reset");

            TempData["Success"] = "Tu contraseña fue actualizada correctamente.";
            return RedirectToAction("ChangePassword");
        }

        // Cambiar sucursal desde el menu de usuario (2026-09-07, pedido explicito del usuario --
        // ver docs/DECISIONS.md). Port de Web/Controllers/LoginController.cs:562-600 -- misma
        // logica (persistir en Usuarios.idSucursal + devolver el nombre nuevo), adaptado a
        // IUsuarioSesionService en vez de Session["Usuario"]: el claim IdSucursal de la cookie NO
        // se reemite (nada lo lee para resolver sucursal -- UsuarioSesionService.UsuarioActual
        // relee Usuario/Sucursal frescos de la BD en cada request, asi que el proximo request ya
        // ve el cambio solo con la persistencia).
        [Authorize]
        [HttpPost]
        public IActionResult CambiarSucursal(int idSucursal)
        {
            try
            {
                var usuario = _sesion.UsuarioActual;
                var oUsuarioN = WebCore.Infrastructure.NegocioFactory.CrearUsuario(_sesion.Empresa, _sesion.Parametros);
                var oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(_sesion.Empresa, _sesion.Parametros);

                var sucursal = oSucursalN.findById(idSucursal);
                if (sucursal == null)
                    return Json(new { ok = false, msg = "Sucursal inválida" });

                usuario.IdSucursal = sucursal.IdSucursal;
                usuario.Sucursal = sucursal;
                usuario.SucursalNombre = sucursal.SucursalNombre;

                oUsuarioN.setSucursalUsuario(usuario);

                return Json(new { ok = true, sucursalNombre = usuario.SucursalNombre, idSucursal = usuario.IdSucursal });
            }
            catch (Exception ex)
            {
                return Json(new { ok = false, msg = ex.Message });
            }
        }

        // Sucursal que tiene AHORA el usuario (2026-12-30): la consultan las pantallas abiertas para enterarse de que la cambiaron desde otra pestaña o PC
        // (sucursal-estado.js). Solo lectura; UsuarioActual ya viene fresco de la base en cada pedido.
        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public IActionResult SucursalActual()
        {
            // La clase es [AllowAnonymous] y un [Authorize] en la accion no lo pisa: sin sesion se contesta sin datos.
            if (!_sesion.EstaAutenticado) return Json(new { ok = false });
            var usuario = _sesion.UsuarioActual;
            return Json(new { ok = true, idSucursal = usuario.Sucursal != null ? usuario.IdSucursal : 0, sucursalNombre = usuario.Sucursal != null ? usuario.SucursalNombre : "" });
        }

        // ---------------------------------------------------------------------------------
        // Login solo desde dispositivos seguros (2026-09-19, ver docs/DECISIONS.md "Dispositivo
        // seguro como condicion de login"). Flujo: clave valida + usuario que requiere dispositivo
        // seguro + dispositivo no autorizado -> pantalla DispositivoNoAutorizado con dos vias:
        // (1) PC con el agente de impresion: el usuario copia el ID de hardware y se lo pasa al
        // admin, que lo carga en /DispositivosSeguros; (2) celular / equipo sin agente: codigo de
        // 6 digitos por mail que se escribe en la misma pantalla y deja el navegador autorizado
        // sin intervencion del admin (el admin puede bloquearlo despues). Sin sesion emitida hasta
        // que el dispositivo queda autorizado.
        // ---------------------------------------------------------------------------------

        private const string TempDispError = "DispError";
        private const string TempDispSuccess = "DispSuccess";

        [HttpGet]
        public IActionResult DispositivoNoAutorizado()
        {
            var pedido = VerificacionDispositivoStore.Instancia.Obtener(DispositivoNavegador.LeerNoncePedido(HttpContext));
            if (pedido == null)
                return VolverAlLoginConError("La autorización venció. Ingresá de nuevo tu usuario y contraseña.");

            var vm = ArmarDispositivoNoAutorizadoVm(pedido);
            if (vm.Estado == Negocio.DispositivoSeguro.EstadoAutorizacion.Bloqueado)
                return VolverAlLoginConError("Este dispositivo fue bloqueado por el administrador.");

            return View(vm);
        }

        // Consulta de la pantalla de espera (espera-autorizacion.js, cada pocos segundos, 2026-12-28): "pendiente", "resuelta" (la
        // pagina se recarga y muestra como quedo) o "vencida" (pasaron los 30 minutos del pedido o se reinicio el servidor). Solo
        // responde a quien ya puso bien su clave (cookie del pedido). No autoriza ni inicia sesion: siempre hay que volver a ingresar.
        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult EstadoAutorizacionDispositivo()
        {
            var pedido = VerificacionDispositivoStore.Instancia.Obtener(DispositivoNavegador.LeerNoncePedido(HttpContext));
            if (pedido == null)
                return Json(new { estado = "vencida" });

            bool pendiente = ConsultarAutorizacion(pedido).Estado == Negocio.DispositivoSeguro.EstadoAutorizacion.Pendiente;
            return Json(new { estado = pendiente ? "pendiente" : "resuelta" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult EnviarCodigoDispositivo()
        {
            string? nonce = DispositivoNavegador.LeerNoncePedido(HttpContext);
            var store = VerificacionDispositivoStore.Instancia;
            var pedido = store.Obtener(nonce);
            if (pedido == null)
                return VolverAlLoginConError("La autorización venció. Ingresá de nuevo tu usuario y contraseña.");

            var user = CrearUsuarioNegocio(pedido.IdEmpresa).getUsuarioById(pedido.IdUsuario, sinRestriccionDeTenant: true);
            if (user == null || !user.Activo)
                return VolverAlLoginConError("No fue posible iniciar sesión con los datos ingresados.");

            if (!SmtpMailHelper.IsValidEmail(user.Email))
            {
                TempData[TempDispError] = "Tu usuario no tiene un mail válido cargado. Pedile a un administrador que lo cargue o que autorice este dispositivo.";
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            if (!SmtpMailHelper.IsConfigured())
            {
                TempData[TempDispError] = "El envío de mails no está configurado en este servidor. Pedile a un administrador que autorice este dispositivo.";
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            if (!store.PuedeEnviarCodigo(nonce!, out var espera))
            {
                TempData[TempDispError] = string.Format(CultureInfo.CurrentCulture, "Ya te enviamos un código. Esperá {0} segundo(s) para pedir otro.", Math.Max(1, (int)Math.Ceiling(espera.TotalSeconds)));
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            string? codigo = store.GenerarCodigo(nonce!);
            if (codigo == null)
                return VolverAlLoginConError("La autorización venció. Ingresá de nuevo tu usuario y contraseña.");

            try
            {
                SmtpMailHelper.SendDeviceVerification(user.Email, user.Nombre, codigo, (int)VerificacionDispositivoStore.VidaCodigo.TotalMinutes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo enviar el codigo de autorizacion de dispositivo al usuario {IdUsuario}.", user.Id);
                TempData[TempDispError] = "No pudimos enviar el mail. Intentá de nuevo en unos minutos o pedile a un administrador que autorice este dispositivo.";
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            TempData[TempDispSuccess] = "Te enviamos un código a " + EnmascararEmail(user.Email) + ". Escribilo abajo (vence en " + (int)VerificacionDispositivoStore.VidaCodigo.TotalMinutes + " minutos).";
            return RedirectToAction(nameof(DispositivoNoAutorizado));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerificarDispositivo(string? codigo, string? nombreDispositivo)
        {
            string? nonce = DispositivoNavegador.LeerNoncePedido(HttpContext);
            var store = VerificacionDispositivoStore.Instancia;
            var pedido = store.Obtener(nonce);
            if (pedido == null)
                return VolverAlLoginConError("La autorización venció. Ingresá de nuevo tu usuario y contraseña.");

            // El nombre se valida ANTES de gastar un intento del codigo.
            string nombre = (nombreDispositivo ?? "").Trim();
            if (nombre.Length == 0 || nombre.Length > 100)
            {
                TempData[TempDispError] = "Ingresá un nombre para este dispositivo (ej. \"Celular de Juan\", máximo 100 caracteres).";
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            var oDispositivoN = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(new EmpresaContextFijo(pedido.IdEmpresa));
            var existente = oDispositivoN.ObtenerPorSerie(pedido.SerieDispositivo, pedido.IdEmpresa);
            if (existente != null && existente.Bloqueado)
            {
                store.Quitar(nonce!);
                DispositivoNavegador.QuitarNoncePedido(HttpContext);
                return VolverAlLoginConError("Este dispositivo fue bloqueado por el administrador.");
            }

            switch (store.Verificar(nonce!, codigo))
            {
                case VerificacionDispositivoStore.ResultadoVerificacion.Ok:
                    break;
                case VerificacionDispositivoStore.ResultadoVerificacion.Incorrecto:
                    TempData[TempDispError] = "El código no es correcto. Revisalo e intentá de nuevo.";
                    return RedirectToAction(nameof(DispositivoNoAutorizado));
                case VerificacionDispositivoStore.ResultadoVerificacion.DemasiadosIntentos:
                    DispositivoNavegador.QuitarNoncePedido(HttpContext);
                    return VolverAlLoginConError("Demasiados intentos con un código incorrecto. Ingresá de nuevo tu usuario y contraseña.");
                default:
                    TempData[TempDispError] = "El código venció o todavía no pediste uno. Pedí un código nuevo.";
                    return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            DispositivoNavegador.QuitarNoncePedido(HttpContext);

            var oUsuarioN = CrearUsuarioNegocio(pedido.IdEmpresa);
            var user = CargarUsuarioParaSesion(oUsuarioN, pedido.IdUsuario, pedido.IdEmpresa);
            if (user == null || !user.Activo)
                return VolverAlLoginConError("No fue posible iniciar sesión con los datos ingresados.");

            if (existente == null)
            {
                oDispositivoN.Agregar(new Entidades.DispositivoSeguro
                {
                    IdEmpresa = pedido.IdEmpresa,
                    NumeroSerie = pedido.SerieDispositivo,
                    Descripcion = nombre,
                    IdUsuarioCreador = user.Id,
                    Origen = "Autoservicio",
                    EmailAlta = user.Email
                });
                existente = oDispositivoN.ObtenerPorSerie(pedido.SerieDispositivo, pedido.IdEmpresa);
            }

            oUsuarioN.RegistrarLoginExitoso(user);
            return await CompletarLoginAsync(
                user, pedido.ReturnUrl, ObtenerDireccionIp(), user.User ?? "", existente,
                "Dispositivo autorizado por mail: " + nombre);
        }

        // ---------------------------------------------------------------------------------
        // Solicitud de autorizacion al administrador (2026-10-02, ver docs/DECISIONS.md "Login por
        // CUIT, clave rapida (PIN) y politica de clave", Fase 1c): tercera via de la pantalla
        // "dispositivo no autorizado", para cualquier dispositivo (celular, PC con o sin agente, sin
        // mail cargado). El usuario ya puso bien su clave (hay pedido en memoria con su identidad), asi
        // que no es un endpoint anonimo. Crea una solicitud PENDIENTE que el admin aprueba o rechaza en
        // /DispositivosSeguros; no autoriza nada por si sola.
        // ---------------------------------------------------------------------------------

        // Tope de solicitudes pendientes por usuario: vive en Negocio (lo comparte el menu "Autorizar esta PC").
        private const int MaxSolicitudesPendientesPorUsuario = Negocio.DispositivoSeguro.MaxSolicitudesPendientesPorUsuario;

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult SolicitarAutorizacionDispositivo(string? nombreDispositivo, string? mensaje)
        {
            string? nonce = DispositivoNavegador.LeerNoncePedido(HttpContext);
            var pedido = VerificacionDispositivoStore.Instancia.Obtener(nonce);
            if (pedido == null)
                return VolverAlLoginConError("La autorización venció. Ingresá de nuevo tu usuario y contraseña.");

            var user = CrearUsuarioNegocio(pedido.IdEmpresa).getUsuarioById(pedido.IdUsuario, sinRestriccionDeTenant: true);
            if (user == null || !user.Activo)
                return VolverAlLoginConError("No fue posible iniciar sesión con los datos ingresados.");

            var oDispositivoN = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(new EmpresaContextFijo(pedido.IdEmpresa));

            var existente = oDispositivoN.ObtenerPorSerie(pedido.SerieDispositivo, pedido.IdEmpresa);
            if (existente != null && existente.Bloqueado)
            {
                VerificacionDispositivoStore.Instancia.Quitar(nonce!);
                DispositivoNavegador.QuitarNoncePedido(HttpContext);
                return VolverAlLoginConError("Este dispositivo fue bloqueado por el administrador.");
            }

            try
            {
                var pendientes = oDispositivoN.ListarSolicitudesPendientes(pedido.IdEmpresa);
                bool yaPedidaEsteDispositivo = pendientes.Any(s => s.Serie == pedido.SerieDispositivo);
                if (!yaPedidaEsteDispositivo && pendientes.Count(s => s.IdUsuario == user.Id) >= MaxSolicitudesPendientesPorUsuario)
                {
                    TempData[TempDispError] = "Ya tenés varias solicitudes pendientes. Esperá a que tu administrador las resuelva.";
                    return RedirectToAction(nameof(DispositivoNoAutorizado));
                }

                string ip = ObtenerDireccionIp();
                pedido.IdSolicitud = oDispositivoN.CrearSolicitud(new Entidades.DispositivoSolicitud
                {
                    IdEmpresa = pedido.IdEmpresa,
                    IdUsuario = user.Id,
                    Serie = pedido.SerieDispositivo,
                    Nombre = nombreDispositivo ?? "",
                    Mensaje = mensaje ?? "",
                    Ip = ip
                });

                RegistrarAcceso(user, false, "Autorización de dispositivo solicitada al administrador", ip, null);
                AvisarSolicitudDispositivoAAdministradores(user, (nombreDispositivo ?? "").Trim());
            }
            catch (ArgumentException ex)
            {
                // Dato invalido tipeado por el usuario (nombre vacio o demasiado largo): se le muestra.
                TempData[TempDispError] = ex.Message;
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "No se pudo registrar la solicitud de autorizacion de dispositivo del usuario {IdUsuario}.", user.Id);
                TempData[TempDispError] = "No pudimos enviar la solicitud. Intentá de nuevo en unos minutos o avisale a tu administrador.";
                return RedirectToAction(nameof(DispositivoNoAutorizado));
            }

            // Sin mensaje: la misma pantalla pasa a "Solicitud enviada".
            return RedirectToAction(nameof(DispositivoNoAutorizado));
        }

        // Como esta el pedido al administrador. Recuerda en el pedido la solicitud encontrada: asi, si la rechazan, se lo puede
        // decir a quien esta esperando (tambien cuando la habia mandado en un ingreso anterior).
        private static Negocio.DispositivoSeguro.ConsultaAutorizacion ConsultarAutorizacion(VerificacionDispositivoStore.Pedido pedido)
        {
            var oDispositivoN = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(new EmpresaContextFijo(pedido.IdEmpresa));
            var consulta = oDispositivoN.ConsultarAutorizacion(pedido.SerieDispositivo, pedido.IdEmpresa, pedido.IdSolicitud);
            pedido.IdSolicitud = consulta.IdSolicitud;
            return consulta;
        }

        // Mail a los administradores (ver Helpers/AvisoSolicitudDispositivo.cs, compartido con el menu "Autorizar esta PC").
        private void AvisarSolicitudDispositivoAAdministradores(Entidades.Usuario solicitante, string nombreDispositivo)
        {
            AvisoSolicitudDispositivo.Enviar(
                CrearUsuarioNegocio(solicitante.IdEmpresa), solicitante, nombreDispositivo,
                Url.Action("Index", "DispositivosSeguros", null, Request.Scheme) ?? "", _logger);
        }

        private IActionResult DispositivoNoAutorizadoTrasClaveValida(
            Entidades.Usuario user, string ip, LoginIndexVm model, string serieAAutorizar, Entidades.DispositivoSeguro? dispositivoBloqueado)
        {
            // serieAAutorizar: "pc:..." si el agente firmo (se autoriza la PC) o "web:..." (se autoriza este navegador). Es lo
            // que despues dan de alta el codigo por mail y la solicitud al administrador.
            if (dispositivoBloqueado != null)
            {
                RegistrarAcceso(user, false, "Dispositivo bloqueado por el administrador", ip, dispositivoBloqueado);
                model.Clave = "";
                model.Error = "Este dispositivo fue bloqueado por el administrador. Pedile que lo habilite o ingresá desde otro dispositivo autorizado.";
                return VistaLogin(model, model.Cuit);
            }

            string nonce = VerificacionDispositivoStore.Instancia.CrearPedido(user.Id, user.IdEmpresa, serieAAutorizar, model.ReturnUrl, model.Cuit);
            DispositivoNavegador.GuardarNoncePedido(HttpContext, nonce);
            RegistrarAcceso(user, false, "Dispositivo no autorizado", ip, null);
            return RedirectToAction(nameof(DispositivoNoAutorizado));
        }

        private DispositivoNoAutorizadoVm ArmarDispositivoNoAutorizadoVm(VerificacionDispositivoStore.Pedido pedido)
        {
            var user = CrearUsuarioNegocio(pedido.IdEmpresa).getUsuarioById(pedido.IdUsuario, sinRestriccionDeTenant: true);
            bool tieneEmail = user != null && SmtpMailHelper.IsValidEmail(user.Email);

            var consulta = new Negocio.DispositivoSeguro.ConsultaAutorizacion();
            try
            {
                consulta = ConsultarAutorizacion(pedido);
            }
            catch (Exception ex)
            {
                // Sin la tabla (script pendiente en algun servidor) la pantalla sigue funcionando.
                _logger.LogWarning(ex, "No se pudo consultar las solicitudes pendientes de dispositivo.");
            }

            return new DispositivoNoAutorizadoVm
            {
                UsuarioNombre = user?.Nombre ?? "",
                TieneEmail = tieneEmail,
                EmailEnmascarado = tieneEmail ? EnmascararEmail(user!.Email) : "",
                SmtpConfigurado = SmtpMailHelper.IsConfigured(),
                CodigoEnviado = pedido.CodigoExpiraUtc.HasValue && pedido.CodigoExpiraUtc.Value > DateTime.UtcNow,
                CodigoDispositivo = pedido.SerieDispositivo ?? "",
                EsPc = IdentidadPc.EsSeriePc(pedido.SerieDispositivo),
                UrlAgente = Url.Content("~/Content/downloads/CarniSys.PrintAgent.exe"),
                Estado = consulta.Estado,
                NombreDispositivo = consulta.Nombre,
                UrlLogin = (pedido.Cuit.HasValue ? Url.Content("~/Login/" + pedido.Cuit.Value) : Url.Action(nameof(Index), "Login")) ?? "",
                Error = TempData[TempDispError] as string,
                Success = TempData[TempDispSuccess] as string
            };
        }

        // Autorizado = ID de hardware (agente) o token del navegador registrado y NO bloqueado.
        // Bloqueado = alguno de los dos registrado pero bloqueado por el admin (solo se informa si
        // ninguno esta autorizado).
        // seriePc: identidad de la PC ya verificada (VerificarFirmaPc). serieHardware: lo que mando el navegador como codigo
        // de procesador del agente viejo; solo cuenta si DispositivoSeguro:AceptarCodigoProcesador sigue encendido y si de
        // verdad es un codigo de procesador (hasta 2026-12-16 se podia mandar ahi el "web:..." copiado de otro navegador o
        // una "pc:..." sin firma y pasaba por ese dispositivo).
        private (Entidades.DispositivoSeguro? autorizado, Entidades.DispositivoSeguro? bloqueado) ResolverDispositivo(
            int idEmpresa, string? serieHardware, string serieToken, string? seriePc = null)
        {
            // Con el tenant real de la empresa (dispositivosseguros tiene RLS en Postgres: con
            // EmpresaContextNulo el filtro nunca encuentra filas).
            var oDispositivoN = WebCore.Infrastructure.NegocioFactory.CrearDispositivoSeguro(new EmpresaContextFijo(idEmpresa));

            var candidatos = new List<Entidades.DispositivoSeguro?>();
            if (!string.IsNullOrWhiteSpace(seriePc))
                candidatos.Add(oDispositivoN.ObtenerPorSerie(seriePc, idEmpresa));
            if (!string.IsNullOrWhiteSpace(serieToken))
                candidatos.Add(oDispositivoN.ObtenerPorSerie(serieToken, idEmpresa));
            if (DispositivoSeguroSettings.AceptarCodigoProcesador && IdentidadPc.EsCodigoProcesador(serieHardware))
                candidatos.Add(oDispositivoN.ObtenerPorSerie(serieHardware!.Trim(), idEmpresa));

            var autorizado = candidatos.FirstOrDefault(d => d != null && !d.Bloqueado);
            var bloqueado = autorizado == null ? candidatos.FirstOrDefault(d => d != null && d.Bloqueado) : null;
            return (autorizado, bloqueado);
        }

        // Identidad de la PC firmada por el agente 2.2.0+ (2026-12-16, ver Helpers/IdentidadPc.cs). Devuelve "pc:<clave>" o
        // null (sin firma, firma invalida, desafio vencido/usado u origen no permitido). El resultado se recuerda para el
        // resto del pedido: el desafio sirve una vez y el POST con error vuelve a armar la pagina con la misma firma.
        private string? VerificarFirmaPc(string? clave, string? firma, string? desafio, string? origen, string serieToken)
        {
            var datos = new FirmaPc { Clave = clave ?? "", Firma = firma ?? "", Desafio = desafio ?? "", Origen = origen ?? "" };
            if (datos.Vacia) return null;

            string claveItem = ItemFirmaPcVerificada + datos.Desafio;
            if (HttpContext.Items.TryGetValue(claveItem, out object? yaVerificada))
                return yaVerificada as string;

            var origenes = IdentidadPc.OrigenesDelPedido(HttpContext);
            string? serie = IdentidadPc.Verificar(
                HttpContext.RequestServices.GetRequiredService<IDataProtectionProvider>(), datos, serieToken, origenes);
            if (serie == null)
            {
                // Sin datos secretos: el origen y la lista permitida sirven para diagnosticar un proxy que cambia el Host.
                _logger.LogWarning("Firma de PC rechazada en el login (origen informado {Origen}; permitidos {Permitidos}).",
                    datos.Origen, string.Join(",", origenes));
            }

            HttpContext.Items[claveItem] = serie;
            return serie;
        }

        private const string ItemFirmaPcVerificada = "IdentidadPc.Verificada:";

        // recordarUsuario: el login vino de un celular (ver LoginIndexVm.RecordarUsuario); se recuerda el
        // nombre de acceso real (no lo tipeado: puede ser el email) para el proximo ingreso.
        private async Task<IActionResult> CompletarLoginAsync(
            Entidades.Usuario user, string returnUrl, string ip, string usuarioTipeado,
            Entidades.DispositivoSeguro? dispositivo, string motivo, string metodoAuth = MetodoAuthClave,
            bool recordarUsuario = false)
        {
            RegistrarAcceso(user, true, motivo, ip, dispositivo);
            await FirmarCookieAsync(user, metodoAuth, dispositivo);
            LoginRateLimiter.Reset(ip, usuarioTipeado);

            if (recordarUsuario && !string.IsNullOrWhiteSpace(user.User))
                LoginCelularCookies.GuardarUltimoUsuario(HttpContext, user.User);

            // Modal de sucursal post-login (item 3 de la cuarta ronda de pedidos, 2026-09-10 --
            // ver docs/DECISIONS.md "Batch 2: modal de sucursal automatico al loguearse"). Port
            // de Web/Controllers/LoginController.cs:151-157: si la empresa tiene 2+ sucursales,
            // se avisa siempre en que sucursal va a operar -- sin condicion adicional (no
            // depende de admin ni de cuantas sucursales tenga ESTE usuario en particular).
            var oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(new EmpresaContextFijo(user.IdEmpresa));
            var sucursalesEmpresa = oSucursalN.findAll() ?? new List<Entidades.Sucursal>();
            if (sucursalesEmpresa.Count >= 2)
                TempData["MostrarModalSucursalPostLogin"] = true;

            return RedirigirPostLogin(returnUrl);
        }

        // Auditoria de accesos (LoginUbicacionLog, sin geolocalizacion): la auditoria nunca debe
        // impedir el login, pero un fallo se loguea (no se traga en silencio).
        private void RegistrarAcceso(Entidades.Usuario user, bool permitido, string motivo, string ip, Entidades.DispositivoSeguro? dispositivo)
        {
            try
            {
                _oUsuarioN.RegistrarLoginUbicacion(new Entidades.LoginUbicacionLog
                {
                    IdUsuario = user.Id,
                    IdSucursal = user.IdSucursal,
                    FechaHora = DateTime.Now,
                    Permitido = permitido,
                    Motivo = motivo.Length > 300 ? motivo.Substring(0, 300) : motivo,
                    Ip = ip,
                    IdDispositivoSeguro = dispositivo?.Id,
                    Dispositivo = dispositivo?.Descripcion
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No se pudo registrar el acceso del usuario {IdUsuario} en la auditoria.", user.Id);
            }
        }

        private static Negocio.Usuario CrearUsuarioNegocio(int idEmpresa)
        {
            return WebCore.Infrastructure.NegocioFactory.CrearUsuario(new EmpresaContextFijo(idEmpresa));
        }

        // Mismo armado de usuario que el login normal (sucursal + permisos) -- reusado al
        // completar el login tras autorizar el dispositivo por mail.
        private static Entidades.Usuario? CargarUsuarioParaSesion(Negocio.Usuario oUsuarioN, int idUsuario, int idEmpresa)
        {
            var user = oUsuarioN.getUsuarioById(idUsuario, sinRestriccionDeTenant: true);
            if (user == null)
                return null;

            var oSucursalN = WebCore.Infrastructure.NegocioFactory.CrearSucursal(new EmpresaContextFijo(idEmpresa));
            user.Sucursal = user.IdSucursal > 0 ? oSucursalN.findById(user.IdSucursal) : null;
            user.SucursalNombre = user.Sucursal?.SucursalNombre ?? "";
            user.Permisos = oUsuarioN.getPermisosUsuario(user.Id);
            return user;
        }

        private IActionResult VolverAlLoginConError(string mensaje)
        {
            TempData["Error"] = mensaje;
            return RedirectToAction(nameof(Index));
        }

        // "juan.perez@gmail.com" -> "j***@gmail.com"
        private static string EnmascararEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return "";

            int arroba = email.IndexOf('@');
            if (arroba <= 0)
                return "***";

            return email.Substring(0, 1) + "***" + email.Substring(arroba);
        }

        // dispositivo: el dispositivo seguro ya resuelto en el login (null si no se reconocio ninguno).
        // Si esta marcado "No bloquear sesion" se anota en la cookie para saltar el bloqueo por inactividad.
        private async Task FirmarCookieAsync(Entidades.Usuario user, string metodoAuth = MetodoAuthClave, Entidades.DispositivoSeguro? dispositivo = null)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(ClaimTypes.Name, user.User ?? ""),
                new Claim(SesionClaims.NombreCompleto, user.Nombre ?? ""),
                new Claim(SesionClaims.IdEmpresa, user.IdEmpresa.ToString(CultureInfo.InvariantCulture)),
                new Claim(SesionClaims.IdSucursal, user.IdSucursal.ToString(CultureInfo.InvariantCulture)),
                new Claim(SesionClaims.Admin, user.Admin ? "true" : "false"),
                new Claim(SesionClaims.EsUsuarioProduccion, user.EsUsuarioProduccion ? "true" : "false"),
                new Claim(SesionClaims.PermitirLoginFueraSucursal, user.PermitirLoginFueraSucursal ? "true" : "false"),
                new Claim(SesionClaims.AuthMethod, metodoAuth),
                new Claim(SesionClaims.SinBloqueoInactividad, dispositivo != null && dispositivo.NoBloquearSesion ? "true" : "false"),
            };

            // POS sin conexion (2026-11-26): ver SesionClaims.MomentoLogin.
            claims.Add(new Claim(SesionClaims.MomentoLogin, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)));
            // POS sin conexion (2026-12-26): que PC es, para avisar si perdio sus datos. No da ni quita permisos.
            if (dispositivo != null)
                claims.Add(new Claim(SesionClaims.IdDispositivoSeguro, dispositivo.Id.ToString(CultureInfo.InvariantCulture)));

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, new AuthenticationProperties
            {
                IsPersistent = true
            });
        }

        private IActionResult RedirigirPostLogin(string returnUrl)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            // Redirect LITERAL, no RedirectToAction("Index","Home") (2026-09-07, bug real
            // encontrado por el usuario -- ver docs/DECISIONS.md): controller=Home/action=Index
            // son los DEFAULTS de la ruta "default" (Program.cs), asi que el generador de links de
            // ASP.NET Core colapsa esa URL a "/" -- que ahora sirve la landing publica
            // (LandingController, ruta "PublicHome"), no el dashboard. El login terminaba
            // mostrando el landing en vez de mandar al usuario ya logueado al Home real.
            //
            // Bug real encontrado 2026-09-16 (cutover San Lorenzo, ver docs/DECISIONS.md): un
            // Redirect("/Home/Index") con ruta absoluta literal ignora el PathBase de la app --
            // funciona en carnisys.com (standalone, PathBase vacio) pero da 404 en cualquier
            // deploy hosteado como subaplicacion de IIS (San Lorenzo/Servidor SM, PathBase
            // "/CarniSysWeb"): el browser termina pidiendo "/Home/Index" sin el prefijo, y el
            // sitio IIS no tiene nada mapeado ahi. Url.Content("~/...") resuelve el "~" contra el
            // PathBase real de la request, evitando el 404 sin reintroducir el colapso a "/".
            return Redirect(Url.Content("~/Home/Index"));
        }

        // Reglas que se aplican DESPUES de validar la credencial (clave o huella), compartidas por
        // ambos caminos de login (2026-09-21, se extrajo del POST de Index para el login por huella,
        // ver docs/DECISIONS.md "Login por huella (passkeys)"): horario laboral y dispositivo seguro.
        // Solo a no-admin: los admin quedan exentos siempre (evita quedarse sin acceso para
        // autorizar dispositivos). Cada caller decide como mostrar el rechazo.
        private enum ReglaPostCredencial { Ok, FueraDeHorario, DispositivoNoAutorizado }

        private const string MensajeFueraDeHorario = "Fuera del horario laboral permitido para iniciar sesión.";

        private ReglaPostCredencial EvaluarReglasPostCredencial(Entidades.Usuario user, bool esDispositivoSeguro)
        {
            if (user.Admin)
                return ReglaPostCredencial.Ok;

            // Horario laboral (a nivel empresa): un empleado no-admin que intenta loguearse fuera de
            // las 2 jornadas configuradas queda bloqueado ANTES de crear sesion -- no se toca el rate
            // limiter (las credenciales eran correctas).
            var empresaActual = _oEmpresaN.findById(user.IdEmpresa);
            if (!EstaDentroDelHorarioPermitido(empresaActual, DateTime.Now))
                return ReglaPostCredencial.FueraDeHorario;

            // Login solo desde dispositivos seguros (2026-09-19, ver docs/DECISIONS.md): se exige a
            // los no-admin si la empresa lo activo o el usuario esta marcado.
            bool requiereDispositivo = user.RequiereDispositivoSeguro || (empresaActual?.ExigirDispositivoSeguro ?? false);
            if (requiereDispositivo && !esDispositivoSeguro)
                return ReglaPostCredencial.DispositivoNoAutorizado;

            return ReglaPostCredencial.Ok;
        }

        // Compara la hora actual del servidor contra las 2 jornadas configuradas en la empresa.
        // Admin ya viene exceptuado por el caller.
        private static bool EstaDentroDelHorarioPermitido(Entidades.Empresa? empresa, DateTime ahora)
        {
            if (empresa == null)
                return true; // fail-open: no se pudo resolver la empresa, no bloquear por un dato faltante

            var horaActual = ahora.TimeOfDay;
            return EstaEnJornada(horaActual, empresa.HorarioDiurnoDesde, empresa.HorarioDiurnoHasta)
                || EstaEnJornada(horaActual, empresa.HorarioTardeDesde, empresa.HorarioTardeHasta);
        }

        private static bool EstaEnJornada(TimeSpan horaActual, TimeSpan desde, TimeSpan hasta)
        {
            if (desde <= hasta)
                return horaActual >= desde && horaActual <= hasta;

            // Jornada que cruza medianoche (ej. 22:00-02:00) -- no es el caso por defecto.
            return horaActual >= desde || horaActual <= hasta;
        }

        private int GetAccountLockoutMaxAttempts()
        {
            if (int.TryParse(System.Configuration.ConfigurationManager.AppSettings["Security:AccountLockoutMaxAttempts"], out var intentos) && intentos > 0)
                return intentos;

            // 7 intentos por usuario (pedido del usuario, 2026-10-02; antes 5).
            return 7;
        }

        // IP real del cliente: X-Forwarded-For solo cuenta si la conexion viene de un proxy de confianza
        // (ver Helpers/ClientIp.cs y Negocio/ClientIpResolver.cs, Fase 4 de docs/DECISIONS.md).
        private string ObtenerDireccionIp()
        {
            return ClientIp.Obtener(HttpContext);
        }

        // IEmpresaContext fijo (no depende de HttpContext) -- usado durante el POST de login, antes
        // de que la cookie/claims existan, para resolver el usuario ya con su tenant real conocido.
        private sealed class EmpresaContextFijo : IEmpresaContext
        {
            public EmpresaContextFijo(int idEmpresa) => IdEmpresa = idEmpresa;
            public int IdEmpresa { get; }
        }
    }
}
