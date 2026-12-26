// QuestPDF (reemplazo de iTextSharp para generacion de PDF, ver docs/10-migracion-aspnet-core/
// README.md): la license Community es gratis para el porte de CarniSys, pero hay que declararla
// una vez al arrancar o cada generacion de PDF tira excepcion.
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// SuppressImplicitRequiredAttributeForNonNullableReferenceTypes=true: ASP.NET Core, a diferencia de
// MVC5, marca "Required" implicito a toda propiedad string no-nullable cuando el proyecto tiene
// Nullable habilitado (que es el caso de WebCore). Los ViewModels portados desde Web/Models/*.cs
// solo deben ser obligatorios donde el original tiene [Required] explicito -- sin este flag,
// paridad rota detectada por el juez en el slice de Empresas (docs/DECISIONS.md, 2026-09-01).
builder.Services.AddControllersWithViews(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});

// Login/sesion real (2026-09-06, ver docs/DECISIONS.md "Login/Sesion real para WebCore"). Cookie
// Authentication (no Identity, no OIDC -- el modelo de usuario es 100% custom, Entidades.Usuario/
// Negocio.Usuario ya compartido net472;net10.0) reemplaza a Session["Usuario"]+Forms Auth del
// clasico. Mejora real de paso: todo el estado de sesion vive en la cookie firmada, no en memoria
// del proceso -- resuelve de raiz el bug ya documentado en produccion clasica ("la sesion vencia a
// los pocos minutos" por el idle-timeout del App Pool matando la Session in-proc).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<WebCore.Services.IUsuarioSesionService, WebCore.Services.UsuarioSesionService>();
// Manual de uso / ayuda por pantalla (2026-10-03): lee los .md embebidos una sola vez, por eso singleton.
builder.Services.AddSingleton<WebCore.Helpers.IAyudaService, WebCore.Helpers.AyudaService>();
builder.Services.AddScoped<WebCore.Services.ICtaCteReservadaService, WebCore.Services.CtaCteReservadaService>();
// Guardado unico (2026-11-26): registro en memoria de los guardados en curso y recientes, compartido por todos los
// pedidos (por eso singleton). Ver Helpers/GuardadoUnico.cs y docs/DECISIONS.md.
builder.Services.AddSingleton<WebCore.Helpers.RegistroGuardadoUnico>();

// Config de AFIP por empresa (URLs por entorno + clave cifrada del pfx del certificado ARCA). Usa
// Data Protection (default de ASP.NET Core, ya presente por la cookie de autenticacion).
builder.Services.AddScoped<WebCore.Services.IAfipConfigProvider, WebCore.Services.AfipConfigProvider>();
builder.Services.AddScoped<WebCore.Services.ICertificadoArcaEstado, WebCore.Services.CertificadoArcaEstadoService>();
// Padron de ARCA para el alta de clientes: certificado de plataforma (super-admin) con salvaguardas y fallback al de la empresa.
builder.Services.AddScoped<WebCore.Services.IPadronPlataforma, WebCore.Services.PadronPlataformaService>();
builder.Services.AddScoped<WebCore.Services.IPadronAfipGateway, WebCore.Services.PadronAfipGateway>();

// Mercado Pago Point por titular (2026-12-15, ver docs/03-modulos/mercadopago-point.md). Credenciales y clave de cifrado
// por variables de entorno (Helpers/MercadoPagoSettings). El HttpClient tiene timeout propio: un Mercado Pago lento no
// debe colgar el pedido del admin ni el job. El job diario solo trabaja si las variables estan cargadas.
builder.Services.AddHttpClient(WebCore.Services.MercadoPago.MercadoPagoOAuthClient.NombreHttpClient,
    cliente => cliente.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMercadoPagoOAuthClient, WebCore.Services.MercadoPago.MercadoPagoOAuthClient>();
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMpAvisoAdmins, WebCore.Services.MercadoPago.MpAvisoAdminsMail>();
// Ayuda y soporte de Lectores Point (etapa 5): textos del JSON embebido, mail a soporte y limite de pedidos por empresa.
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMpAyudaTextos, WebCore.Services.MercadoPago.MpAyudaTextos>();
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMpSoporteMail, WebCore.Services.MercadoPago.MpSoporteMailSmtp>();
builder.Services.AddSingleton<WebCore.Services.MercadoPago.MpSoporteLimite>();
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMercadoPagoPointApi, WebCore.Services.MercadoPago.MercadoPagoPointApi>();
// Etapa 3 (cobro desde el POS): servicio de cobro por empresa, creador de la venta y procesador en segundo plano
// (avisos de Mercado Pago, consulta de respaldo y conciliacion diaria).
builder.Services.AddSingleton<WebCore.Services.MercadoPago.IMpVentaCreador, WebCore.Services.MercadoPago.MpVentaCreador>();
builder.Services.AddSingleton<WebCore.Services.MercadoPago.MpCobroServicios>();
builder.Services.AddHostedService<WebCore.Services.MercadoPago.MpEventosService>();
builder.Services.AddHostedService<WebCore.Services.MercadoPago.MpConciliacionService>();
builder.Services.AddHostedService<WebCore.Services.MercadoPago.MpTokenRenewalService>();

builder.Services
    .AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login";
        options.LogoutPath = "/Login/Logout";
        options.AccessDeniedPath = "/Login";
        // 12hs deslizante, misma duracion que sessionState/forms timeout=720 del Web.config
        // clasico -- ver decision registrada en el plan, facil de ajustar despues.
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    // Toda accion requiere sesion real por default -- LoginController se marca [AllowAnonymous]
    // explicitamente (unico controller que lo necesita). Evita tener que poner [Authorize] a mano
    // en cada uno de los controllers ya portados (fan-out del Batch 3, ver docs/DECISIONS.md).
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Session de ASP.NET Core (in-memory, un solo servidor -- ya descartada la sesion distribuida en
// el plan original de esta migracion) SOLO para el estado transitorio del operador de produccion
// con contraseña (mecanismo B, Batch 5) -- la identidad principal del usuario va en la cookie de
// autenticacion de arriba, nunca en esta Session.
builder.Services.AddDistributedMemoryCache();
// IdleTimeout (2026-10-21, ver docs/DECISIONS.md "Autorizacion del operador: Session de 12 h"): el default de
// ASP.NET es 20 min y la autorizacion del operador de produccion se perdia en medio del turno ("La autorizacion del
// vendedor vencio") con el login todavia vigente. Ahora dura como la cookie de login (configurable) y se renueva abajo.
builder.Services.AddSession(options =>
{
    options.IdleTimeout = WebCore.Helpers.SesionServidorSettings.IdleTimeout;
});

// Login por huella (passkeys WebAuthn, ver docs/DECISIONS.md "Login por huella (passkeys)"). Solo se
// registra si el ambiente lo habilita (Postgres + Passkeys:* en App.config, ver PasskeySettings):
// los ambientes por IP con certificado autofirmado no pueden usar WebAuthn. El desafio de cada
// operacion se guarda en la Session de arriba (in-memory, un solo servidor).
if (WebCore.Helpers.PasskeySettings.Habilitado)
{
    builder.Services.AddFido2(options =>
    {
        // RPID/RPName: en Fido2 4.x ServerDomain/ServerName estan marcados obsoletos.
        options.RPID = WebCore.Helpers.PasskeySettings.ServerDomain;
        options.RPName = WebCore.Helpers.PasskeySettings.ServerName;
        options.Origins = WebCore.Helpers.PasskeySettings.Origenes;
    });
}

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();

// Bug real encontrado el 2026-09-05 (ver docs/DECISIONS.md), detectado recien con Playwright real
// -- curl sin --compressed nunca lo disparaba: MapStaticAssets() (pipeline de assets estaticos de
// .NET 9/10, con manifest de compresion generado en build) devolvia Content-Length: 0 para
// jquery.min.js (y probablemente otros archivos de wwwroot/lib) a CUALQUIER cliente que pida
// gzip -- osea, todo navegador real, siempre. Rompia jQuery en TODA la app silenciosamente (sin
// error de servidor, sin 404, el navegador solo recibia un archivo vacio). Reemplazado por
// UseStaticFiles(), el middleware clasico: sirve los archivos de wwwroot tal cual, sin manifest
// ni compresion de build -- mismo mecanismo que uso toda la migracion hasta ahora sin problemas.
app.UseStaticFiles();

// Direccion inexistente (2026-12-25): una navegacion del navegador (GET que acepta text/html) que termina en 404 sin cuerpo
// se re-ejecuta en Error/Estado, que muestra "Esta pagina no existe" con el logo y «Ir al inicio». Va antes de UseRouting
// (la re-ejecucion vuelve a rutear) y solo para navegaciones: los XHR/fetch, imagenes, scripts y APIs siguen con su 404 pelado.
// El 404 original se conserva como codigo de respuesta. Los demas codigos que llegan a este middleware los resuelve el
// mismo controlador devolviendolos vacios, o sea como antes.
app.UseWhen(
    contexto => HttpMethods.IsGet(contexto.Request.Method)
                && contexto.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase),
    rama => rama.UseStatusCodePagesWithReExecute("/Error/Estado", "?codigo={0}"));

app.UseRouting();

// Direccion que no corresponde a ninguna pantalla (2026-12-25): se responde 404 ACA, antes de la autenticacion. Sin esto el
// FallbackPolicy (login obligatorio) la mandaba a /Login a quien no tenia sesion y nunca llegaba a la pagina "no existe".
// Las pantallas reales protegidas siguen llevando al login (tienen endpoint). La pagina la arma el middleware de arriba.
app.Use(async (contexto, siguiente) =>
{
    if (contexto.GetEndpoint() is null)
    {
        contexto.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await siguiente();
});

app.UseSession();
app.UseAuthentication();
// Renueva la Session en cada request de un usuario logueado (2026-10-21): ASP.NET solo extiende el IdleTimeout si el
// request la CARGA, y la mayoria de los requests del POS (busqueda de productos, latidos, F6) no la tocan; sin esto el
// vencimiento contaba desde la ultima venta/autorizacion y no desde la ultima actividad. LoadAsync no escribe nada.
app.Use(async (context, next) =>
{
    if (context.User.Identity?.IsAuthenticated == true)
        await context.Session.LoadAsync(context.RequestAborted);
    await next();
});
app.UseAuthorization();

app.MapControllerRoute(
    name: "PublicHome",
    pattern: "",
    defaults: new { controller = "Landing", action = "Index" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");


app.Run();
