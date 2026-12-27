using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace WebCore.Helpers
{
    // Port de Web/Helpers/PermisosHelper.cs (2026-09-09, ver docs/DECISIONS.md "Batch B: permisos
    // reales + operador de produccion") -- SOLO la parte de "operador de modulo" para la cuenta
    // compartida de produccion (ResolverOperadorModulo/RegistrarOperadorModulo/etc). El chequeo de
    // permiso en si (TienePermiso) NO se replica aca: cada controller de WebCore ya construye su
    // propia instancia de Negocio.Usuario (_oUsuarioN, via NegocioFactory.CrearUsuario) en el
    // constructor, y esta accesible directo como "_oUsuarioN.tienePermiso(user, permiso, fecha,
    // idCreador)" -- exactamente lo mismo que hace PermisosHelper.TienePermiso(session, ...) del
    // clasico por debajo, sin necesitar un wrapper nuevo.
    //
    // ASP.NET Core ISession solo guarda string/byte[] (a diferencia de HttpSessionStateBase, que
    // guardaba el objeto Entidades.Usuario tal cual) -- se serializa a JSON, mismo criterio ya
    // usado en VentasController.cs (RegistrarOperadorPOS/ObtenerOperadorPOS) antes de que existiera
    // este helper compartido. VentasController/ComprasController siguen con su propia copia
    // privada (ya portada y verificada en el Batch 5) -- no se migran a este helper en este mismo
    // cambio para no mezclar un refactor de codigo que ya funciona con el fix de los controllers
    // que nunca tuvieron nada (CLAUDE.md §5, "no refactorices de paso").
    public static class PermisosHelper
    {
        // Mismo criterio que el clasico: que controllers usan el mecanismo de "operador de
        // modulo" (cuenta compartida de produccion que se identifica UNA vez por sesion+modulo,
        // sin contraseña -- distinto del step-up CON contraseña de Ventas/Compras/PuntosExpendio,
        // que vive aparte en cada controller). Clasico solo lo usa en Movimientos/Stock/Elaborados
        // (Web/Controllers/SeleccionUsuarioController.cs) -- confirmado con grep, no hay
        // "SeleccionUsuario"/"EsUsuarioProduccion" en Reportes/Finanzas/Personas/Productos/Empresa.
        private static readonly HashSet<string> ControllersConSeleccionUsuario =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Movimientos", "Stock", "Elaborados" };

        private static string ClaveSessionOperadorModulo(string modulo) => "OperadorModulo_" + (modulo ?? "");

        public static void RegistrarOperadorModulo(ISession session, string modulo, Entidades.Usuario operador)
        {
            if (session == null || string.IsNullOrWhiteSpace(modulo) || operador == null) return;
            session.SetString(ClaveSessionOperadorModulo(modulo), JsonSerializer.Serialize(operador));
        }

        public static Entidades.Usuario ObtenerOperadorModulo(ISession session, string modulo)
        {
            if (session == null || string.IsNullOrWhiteSpace(modulo)) return null;
            var json = session.GetString(ClaveSessionOperadorModulo(modulo));
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<Entidades.Usuario>(json);
        }

        // Quien mira una pantalla del modulo: el usuario de la sesion o, con la cuenta compartida de produccion, el que se
        // identifico en OperadorModulo/Autorizar (o la pantalla propia del modulo). null = todavia no se identifico nadie.
        public static Entidades.Usuario OperadorDe(ISession session, Entidades.Usuario usuarioSesion, string modulo)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return usuarioSesion;
            return ObtenerOperadorModulo(session, modulo);
        }

        // Manda a identificarse y vuelve a la pantalla pedida.
        public static RedirectToActionResult PedirOperador(Controller controller, string modulo)
        {
            var request = controller.Request;
            return controller.RedirectToAction("Autorizar", "OperadorModulo",
                new { modulo, returnUrl = request.PathBase + request.Path + request.QueryString });
        }

        // Para "Acceso denegado": con la cuenta de produccion ofrece identificarse con otro usuario (si no, el operador sin
        // permiso quedaria registrado hasta salir del modulo).
        public static string UrlOtroOperador(Controller controller, Entidades.Usuario usuarioSesion, string modulo)
        {
            if (usuarioSesion == null || !usuarioSesion.EsUsuarioProduccion) return null;
            var request = controller.Request;
            return controller.Url.Action("Autorizar", "OperadorModulo",
                new { modulo, returnUrl = request.PathBase + request.Path + request.QueryString });
        }

        public static void LimpiarOperadorModulo(ISession session, string modulo)
        {
            if (session == null || string.IsNullOrWhiteSpace(modulo)) return;
            session.Remove(ClaveSessionOperadorModulo(modulo));
        }

        // Port literal de Web/Helpers/PermisosHelper.cs:199-213 -- se llama desde
        // WebCore/Views/Shared/_Layout.cshtml y _LayoutPOS.cshtml en cada render (mismo criterio
        // que el clasico en _LayoutBase.cshtml/_LayoutPOS.cshtml): si hay un operador de "Ventas"
        // o "Compras" activo y el controller actual no es ese modulo, lo limpia ahi mismo.
        // Movimientos/Stock/Elaborados NO entran aca -- no usan este mecanismo de sesion, usan
        // SeleccionUsuarioController (ver ControllersConSeleccionUsuario arriba), que no necesita
        // limpieza porque no persiste nada entre requests (el idUsuarioCreador viaja en la URL,
        // no en Session).
        //
        // BUG real (2026-09-10, reporte del usuario: "Compras pierde el permiso al clickear
        // afuera pero Ventas lo tiene en memoria todo el tiempo"): el port original de este batch
        // (2026-09-09) solo incluyo "Compras" en este array, a diferencia del clasico
        // (ControllersPorModulo en Web/Helpers/PermisosHelper.cs:143-148), que siempre tuvo los
        // dos. VentasController.ObtenerOperadorModulo/RegistrarOperadorModulo (privados, mismo
        // formato de clave "OperadorModulo_"+modulo) nunca se limpiaban, asi que el operador de
        // Ventas quedaba autorizado el resto de la sesion sin importar a que otro modulo navegara.
        //
        // 2026-10-22: se suma "DispositivosSeguros" (login de un admin para operar la pantalla, ver
        // DispositivosSegurosController): el operador vive solo mientras se esta en ese controller.
        // 2026-11-02: se suma "Finanzas" (operador de la cuenta corriente de una persona, ver
        // FinanzasController.AutorizarModuloCtaCte): vive mientras se navega dentro de Finanzas.
        private static readonly string[] ControllersConOperadorModuloSesion = { "Compras", "Ventas", "DispositivosSeguros", "Finanzas", "Reportes", "PuntosExpendio", "Elaborados" };

        // Cargas desde el POS (2026-11-18): el navegador marca con "Sec-Fetch-Dest: iframe" el pedido de una pagina que se
        // muestra dentro de un iframe. Un render asi no es navegar "afuera" del modulo ni del POS, y los layouts no deben
        // limpiar el operador de modulo ni el bypass de caja (ver _Layout.cshtml). Sin ese encabezado (navegador viejo o
        // HTTP sin contexto seguro) devuelve false: queda el comportamiento de siempre.
        public static bool EsPedidoDeIframe(string secFetchDest) =>
            string.Equals((secFetchDest ?? "").Trim(), "iframe", StringComparison.OrdinalIgnoreCase);

        public static void LimpiarOperadorModuloSiSalioDelModulo(ISession session, string controllerActual)
        {
            if (session == null) return;

            foreach (var modulo in ControllersConOperadorModuloSesion)
            {
                if (string.IsNullOrEmpty(session.GetString(ClaveSessionOperadorModulo(modulo)))) continue;
                if (!string.Equals(controllerActual ?? "", modulo, StringComparison.OrdinalIgnoreCase))
                    session.Remove(ClaveSessionOperadorModulo(modulo));
            }
        }

        // 2026-11-03: operador que vive solo mientras se muestra UNA pantalla, no todo el controller. Cajas tiene
        // muchas vistas (Cajas abiertas, Mi cierre...) y el pedido es que el permiso de ver Egresos de Caja caduque
        // al cambiar de vista, asi que la regla de arriba (por controller) no alcanza. Se evalua con los mismos
        // layouts: solo los pedidos que renderizan un layout (navegacion de pagina) la ejecutan; los AJAX de la
        // propia pantalla (tabla, modales) no pasan por ahi y no lo limpian.
        public const string ModuloOperadorEgresosCaja = "EgresosCaja";

        private static readonly (string Modulo, string Controller, string Action)[] OperadoresPorPantalla =
        {
            (ModuloOperadorEgresosCaja, "Cajas", "EgresosCaja")
        };

        public static void LimpiarOperadorModuloSiSalioDeLaPantalla(ISession session, string controllerActual, string actionActual)
        {
            if (session == null) return;

            foreach (var (modulo, controller, action) in OperadoresPorPantalla)
            {
                if (string.IsNullOrEmpty(session.GetString(ClaveSessionOperadorModulo(modulo)))) continue;

                bool sigueEnLaPantalla = string.Equals(controllerActual ?? "", controller, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(actionActual ?? "", action, StringComparison.OrdinalIgnoreCase);
                if (!sigueEnLaPantalla)
                    session.Remove(ClaveSessionOperadorModulo(modulo));
            }
        }

        // Item 7 (2026-09-12, ver docs/DECISIONS.md "gate de caja abierta"): "el permiso para
        // registrar ventas sin apertura de caja termina al salir de la vista del pos venta" --
        // mismo criterio que LimpiarOperadorModuloSiSalioDelModulo de arriba (llamado en cada
        // render desde _Layout.cshtml/_LayoutPOS.cshtml), pero para el flag de bypass de caja
        // (VentasController.ClaveSessionBypassCaja/ContinuarSinCajaAbierta/TieneBypassCajaActivo
        // -- clave duplicada aca a proposito, mismo criterio de duplicacion ya establecido en este
        // archivo para OperadorModulo/OperadorPOS, cada controller mantiene su propia copia
        // privada para su uso interno). Simplificacion aceptada: usa el Id del usuario de sesion,
        // no el operador real resuelto por posInstanceId (cuentas de produccion) -- los layouts no
        // tienen ese dato facilmente disponible, y el caso de una cuenta de produccion usando
        // ESTE bypass puntual es marginal.
        private static string ClaveSessionBypassCajaPOS(int idOperador) => "BypassCajaPOS_" + idOperador;

        public static void LimpiarBypassCajaSiSalioDePOS(ISession session, string controllerActual, string actionActual, int idOperador)
        {
            if (session == null || idOperador <= 0) return;

            bool enPOS = string.Equals(controllerActual ?? "", "Ventas", StringComparison.OrdinalIgnoreCase)
                && string.Equals(actionActual ?? "", "POS", StringComparison.OrdinalIgnoreCase);
            if (enPOS) return;

            session.Remove(ClaveSessionBypassCajaPOS(idOperador));
        }

        // Pantalla dividida (2026-11-20, docs/DECISIONS.md "Pantalla dividida"): varias pantallas conviven en paneles <iframe> de UNA pagina.
        // Un render dentro de un iframe no limpia el operador (ver EsPedidoDeIframe), asi que sin este paso el operador de Compras o el de
        // Egresos de Caja quedaria vivo despues de cerrar su panel. La pantalla dividida avisa que rutas siguen abiertas en los paneles y
        // aca se borra el operador de todo modulo/pantalla que ya NO esta abierto en ninguno (mismas claves y mismos modulos que las reglas de arriba).
        // No agrega permisos: solo quita. Con la lista vacia quita todo (no hay ningun panel abierto).
        public static void LimpiarOperadoresFueraDe(ISession session, IReadOnlyCollection<(string Controller, string Action)> abiertas)
        {
            if (session == null) return;
            var rutas = abiertas ?? Array.Empty<(string Controller, string Action)>();

            // Por controller: sigue vivo mientras haya alguna pantalla de ese controller abierta.
            foreach (var modulo in ControllersConOperadorModuloSesion)
            {
                if (string.IsNullOrEmpty(session.GetString(ClaveSessionOperadorModulo(modulo)))) continue;
                bool sigueAbierto = rutas.Any(r => string.Equals(r.Controller ?? "", modulo, StringComparison.OrdinalIgnoreCase));
                if (!sigueAbierto) session.Remove(ClaveSessionOperadorModulo(modulo));
            }

            // Por pantalla puntual: sigue vivo solo mientras esa pantalla exacta (controller + accion) siga abierta.
            foreach (var (modulo, controller, action) in OperadoresPorPantalla)
            {
                if (string.IsNullOrEmpty(session.GetString(ClaveSessionOperadorModulo(modulo)))) continue;
                bool sigueAbierta = rutas.Any(r =>
                    string.Equals(r.Controller ?? "", controller, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(r.Action ?? "", action, StringComparison.OrdinalIgnoreCase));
                if (!sigueAbierta) session.Remove(ClaveSessionOperadorModulo(modulo));
            }
        }

        // ===== Ventana de dias por permiso (Ver/Editar) =====
        // Port literal de Web/Helpers/PermisosHelper.cs:263-299 (item 2, 2026-09-12, ver
        // docs/DECISIONS.md) -- mismo mecanismo ya usado por Negocio.Usuario.tienePermiso para
        // decidir SI un usuario tiene un permiso valido en una fecha dada; este helper devuelve
        // la FECHA MINIMA que ese mismo calculo permite, para poder acotar listados/filtros (no
        // solo un true/false por registro individual). null = admin, o el usuario no tiene el
        // permiso asignado (Formulario.FormConsulta/FormEdicion* no matchea ninguna fila de
        // usuario.Permisos), o el permiso esta configurado sin limite (DiasPermitidosVer/Editar
        // < 0) -- en los 3 casos, "sin restriccion de fecha", el llamador no debe filtrar nada.
        public static DateTime? ObtenerFechaMinimaPermitida(Entidades.Usuario user, string permiso, int idCreador = -1)
        {
            if (user == null || user.Admin || user.Permisos == null || user.Permisos.Count == 0)
                return null;

            string permisoNormalizado = (permiso ?? string.Empty).Trim().ToUpperInvariant();
            bool esEdicion = idCreador >= 0;

            var permisoUsuario = user.Permisos.FirstOrDefault(p =>
            {
                if (p == null || p.Formulario == null)
                    return false;

                if (esEdicion)
                {
                    return string.Equals(p.Formulario.FormEdicion ?? string.Empty, permisoNormalizado, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(p.Formulario.FormEdicionExtra1 ?? string.Empty, permisoNormalizado, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(p.Formulario.FormEdicionExtra2 ?? string.Empty, permisoNormalizado, StringComparison.OrdinalIgnoreCase);
                }

                return string.Equals(p.Formulario.FormConsulta ?? string.Empty, permisoNormalizado, StringComparison.OrdinalIgnoreCase);
            });

            if (permisoUsuario == null)
                return null;

            int dias = esEdicion ? permisoUsuario.DiasPermitidosEditar : permisoUsuario.DiasPermitidosVer;
            if (dias < 0)
                return null;

            return DateTime.Today.AddDays(-dias).Date;
        }

        // 2026-11-10: variante de ObtenerFechaMinimaPermitida para pantallas que aceptan MAS DE UN permiso de ver (ej. la
        // cuenta corriente de una persona: "Cuentas corrientes" o "POS - Ctas.Ctes Persona"). Solo cuentan los permisos
        // OTORGADOS (DiasPermitidosVer >= 0): uno sin otorgar no debe volver "sin limite" a uno otorgado con limite. Gana la
        // ventana mas amplia (la fecha minima mas vieja). null = admin, o ningun permiso otorgado (el llamador ya valido el
        // acceso antes con tienePermiso). "Todo el historial" se guarda como un numero grande de dias, no como -1.
        public static DateTime? ObtenerFechaMinimaPermitidaEntre(Entidades.Usuario user, params string[] permisos)
        {
            if (user == null || user.Admin) return null;
            return FechaMinimaMasAmplia(user.Permisos, permisos, DateTime.Today);
        }

        // Parte pura de ObtenerFechaMinimaPermitidaEntre (recibe "hoy" para poder probarla).
        public static DateTime? FechaMinimaMasAmplia(IEnumerable<Entidades.PermisosUsuarios>? permisosUsuario, string[]? permisos, DateTime hoy)
        {
            if (permisosUsuario == null || permisos == null || permisos.Length == 0) return null;

            int? maxDias = null;
            foreach (var fila in permisosUsuario)
            {
                if (fila == null || fila.Formulario == null || fila.DiasPermitidosVer < 0) continue;

                bool coincide = permisos.Any(p => string.Equals(fila.Formulario.FormConsulta ?? string.Empty,
                    (p ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
                if (!coincide) continue;

                if (!maxDias.HasValue || fila.DiasPermitidosVer > maxDias.Value) maxDias = fila.DiasPermitidosVer;
            }

            return maxDias.HasValue ? hoy.AddDays(-maxDias.Value).Date : (DateTime?)null;
        }

        // Port de Web/Controllers/MovimientosController.cs:174-181 (mismo gate en Stock/
        // Elaborados) -- si la sesion es la cuenta de produccion y todavia no se identifico quien
        // esta operando (idUsuarioCreador<=0), redirige a la pantalla compartida "SeleccionUsuario"
        // (sin contraseña, port de Web/Controllers/SeleccionUsuarioController.cs). Devuelve null si
        // no hace falta redirigir (usuario normal, o ya viene con idUsuarioCreador>0).
        public static RedirectToActionResult RequiereSeleccionUsuario(
            Controller controller,
            Entidades.Usuario user,
            int idUsuarioCreador,
            string returnUrl)
        {
            if (user == null || !user.EsUsuarioProduccion || idUsuarioCreador > 0) return null;

            return controller.RedirectToAction("Index", "SeleccionUsuario", new
            {
                returnUrl,
                // Cancelar deja a la persona donde estaba: el listado que abrio el registro o, si no vino, el del modulo.
                cancelUrl = VolverAlOrigen.Normalizar(controller.Request.Query["returnUrl"]) is { Length: > 0 } origen
                    ? origen
                    : controller.Url.Action("Index", controller.ControllerContext.ActionDescriptor.ControllerName)
            });
        }

        // ===== Autorizacion temporal de Cierre de Caja (step-up de credenciales) =====
        // Port de Web/Helpers/PermisosHelper.cs:11-79 (tercera ronda de pedidos, 2026-09-10, ver
        // docs/DECISIONS.md). Clasico guarda la elevacion en MemoryCache (proceso, no Session)
        // porque su CajasController tiene [SessionState(SessionStateBehavior.ReadOnly)] --
        // restriccion de ASP.NET Framework para no serializar las varias llamadas AJAX
        // concurrentes de esa pantalla por el lock exclusivo de sesion; ASP.NET Core no tiene ese
        // lock exclusivo (ISession no serializa requests entre si) y WebCore/Controllers/
        // CajasController.cs no tiene ningun atributo de sesion especial -- se usa ISession+JSON,
        // mismo patron ya establecido arriba (RegistrarOperadorModulo/RegistrarOperadorPOS).
        // Desviacion deliberada de MECANISMO respecto al clasico (no de comportamiento
        // observable), documentada explicitamente en vez de asumida en silencio.
        private const string ClaveSessionElevacionCierre = "CierreCajaElevacion";

        // Cuanto vale la autorizacion de Cierre de Caja desde que se valida la clave. Fuente unica: la usa el
        // controller al registrar la elevacion y la vista (CajasAbiertas.cshtml) para el contador regresivo.
        public static readonly TimeSpan DuracionElevacionCierre = TimeSpan.FromMinutes(5);

        private sealed class ElevacionCierre
        {
            public Entidades.Usuario Usuario { get; set; }
            public DateTime ExpiraUtc { get; set; }
        }

        /// <summary>
        /// Registra que, para esta sesion, un usuario CON permiso de cerrar caja autorizo las
        /// acciones de Cierre de Caja por un tiempo limitado (step-up de credenciales).
        /// </summary>
        public static void RegistrarElevacionCierre(ISession session, Entidades.Usuario usuarioAutorizado, TimeSpan duracion)
        {
            if (session == null || usuarioAutorizado == null) return;

            var elevacion = new ElevacionCierre { Usuario = usuarioAutorizado, ExpiraUtc = DateTime.UtcNow.Add(duracion) };
            session.SetString(ClaveSessionElevacionCierre, JsonSerializer.Serialize(elevacion));
        }

        /// <summary>
        /// Revoca la elevacion temporal de Cierre de Caja de esta sesion -- se llama al navegar
        /// afuera de la vista (antes de que expire el tope de tiempo).
        /// </summary>
        public static void RevocarElevacionCierre(ISession session)
        {
            if (session == null) return;
            session.Remove(ClaveSessionElevacionCierre);
        }

        /// <summary>
        /// Usuario habilitado a operar sobre Cierre de Caja en esta sesion: el logueado si
        /// tienePermisoDirecto ya es true (ya lo calculo el controller contra Permisos.Caja.
        /// CerrarCaja), o el que autorizo via step-up si hay una elevacion vigente y no vencida.
        /// Null si ninguna de las dos aplica -- es la unica fuente de verdad de "quien puede
        /// actuar" para las acciones de Cierre de Caja, tambien determina el UsuarioCierre que se
        /// graba al cerrar la caja.
        /// </summary>
        public static Entidades.Usuario ObtenerUsuarioAutorizadoCierre(ISession session, Entidades.Usuario usuarioLogueado, bool tienePermisoDirecto)
        {
            if (usuarioLogueado != null && tienePermisoDirecto) return usuarioLogueado;
            if (session == null) return null;

            var json = session.GetString(ClaveSessionElevacionCierre);
            if (string.IsNullOrEmpty(json)) return null;

            var elevacion = JsonSerializer.Deserialize<ElevacionCierre>(json);
            if (elevacion == null || elevacion.ExpiraUtc <= DateTime.UtcNow)
            {
                session.Remove(ClaveSessionElevacionCierre);
                return null;
            }

            return elevacion.Usuario;
        }
    }
}
