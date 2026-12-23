using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Entidades;

namespace WebCore.Services
{
    // Cuenta corriente reservada (docs/DECISIONS.md, 2026-10-01).
    //
    // Una persona con Persona.CtaCteReservada = true tiene sus movimientos (ventas, compras,
    // cobros, pagos y movimientos de cta cte) visibles solo para un usuario "autorizado" (admin o
    // con el permiso formCtaCteReservada, "Ver cuentas corrientes reservadas"; hasta 2026-11-10 era
    // formCtasCtes, que ahora es solo "entrar a Cuentas corrientes"). Cualquier otro usuario es "restringido": sigue pudiendo
    // venderle/cobrarle/pagarle. Sus propias VENTAS las ve y opera siempre, como las de cualquier
    // cliente (2026-12-12); de compras, pagos y movimientos solo ve lo que cargo el mismo desde la
    // apertura de su caja. Este servicio concentra esa regla para que los controllers no la dupliquen:
    //   - ObtenerRestriccion: null si el usuario es autorizado; si no, {operador, apertura de caja}.
    //   - IdsOcultos / RegistroOculto: ids de registros que el restringido no debe ver.
    //   - PersonaReservada: si una persona es reservada.
    // Todo se cachea por request (instancia scoped).
    public interface ICtaCteReservadaService
    {
        // true si el usuario de sesion NO es admin ni tiene formCtaCteReservada.
        bool EsRestringido { get; }

        // null si el usuario es autorizado (no hay nada que ocultar). Si es restringido devuelve
        // el operador y la hora de apertura de SU caja abierta (SinCajaAbierta si no tiene).
        // `operador` es quien carga los registros: en la cuenta compartida de produccion es el
        // operador resuelto por step-up; si es null se usa el usuario de sesion.
        RestriccionCtaCteReservada ObtenerRestriccion(Usuario operador = null);

        // Ids de los registros de `tabla` (RestriccionCtaCteReservada.Tabla*) que el usuario
        // restringido no puede ver. Vacio si es autorizado.
        HashSet<int> IdsOcultos(string tabla, Usuario operador = null);

        // true si el registro `idRegistro` de `tabla` esta oculto para el usuario actual.
        bool RegistroOculto(string tabla, int idRegistro, Usuario operador = null);

        // true si la persona es "cuenta corriente reservada" (con independencia del usuario).
        bool PersonaReservada(int idPersona);

        // true si el usuario restringido no debe ver el saldo/estado de cuenta de esta persona.
        bool SaldoOculto(int idPersona);

        // Personas identificadas en esta sesion con la cuenta compartida de produccion (vacio con un usuario normal).
        IReadOnlyCollection<Usuario> PersonasIdentificadas { get; }

        // true si hay que avisar en un listado que algunas cuentas estan reservadas: el usuario es
        // restringido y existe al menos una persona reservada. No cuenta lo que realmente se oculto
        // (revelaria cuantos movimientos hay) y asi el aviso no depende del rango de fechas ni de la
        // busqueda AJAX de la pantalla.
        bool MostrarAvisoEnListados { get; }
    }

    public sealed class CtaCteReservadaService : ICtaCteReservadaService
    {
        private readonly IUsuarioSesionService _sesion;
        private readonly Negocio.Persona _personaN;
        private readonly Negocio.Usuario _usuarioN;
        private readonly Negocio.CierreCaja _cierreN;

        private bool? _esRestringido;
        private HashSet<int> _personasReservadas;
        private readonly Dictionary<string, HashSet<int>> _idsOcultosPorTabla = new Dictionary<string, HashSet<int>>();
        private readonly Dictionary<int, RestriccionCtaCteReservada> _restriccionPorOperador = new Dictionary<int, RestriccionCtaCteReservada>();

        private readonly IHttpContextAccessor _http;
        private readonly ILogger<CtaCteReservadaService> _log;

        public CtaCteReservadaService(IUsuarioSesionService sesion, IHttpContextAccessor http, ILogger<CtaCteReservadaService> log)
        {
            _sesion = sesion;
            _http = http;
            _log = log;
            var empresa = sesion.Empresa;
            var param = sesion.Parametros;
            _personaN = Infrastructure.NegocioFactory.CrearPersona(empresa, param);
            _usuarioN = Infrastructure.NegocioFactory.CrearUsuario(empresa, param);
            _cierreN = Infrastructure.NegocioFactory.CrearCierreCaja(empresa, param);
        }

        public bool EsRestringido
        {
            get
            {
                if (_esRestringido == null)
                {
                    // tienePermiso devuelve true para Admin de entrada (Negocio/Usuario.cs).
                    _esRestringido = !_usuarioN.tienePermiso(UsuarioParaPermisoCtasCtes(), Permisos.Finanza.VerCtaCteReservada, DateTime.Today, -1);
                }
                return _esRestringido.Value;
            }
        }

        // Con quien se evalua el permiso formCtaCteReservada. Normalmente el usuario de sesion. Excepcion (2026-11-02, ver
        // docs/DECISIONS.md): la cuenta compartida de produccion NO es una persona, asi que sin esta regla un operador que
        // se identifico en Finanzas (AutorizarModuloCtaCte) y tiene el permiso seguia viendo recortadas las cuentas
        // reservadas. Se usa su permiso SOLO mientras la peticion es del controller Finanzas: el operador caduca al
        // renderizar otra pantalla (el layout lo limpia al FINAL del request), asi que el primer request a Ventas o
        // Compras todavia lo veria en Session y no debe heredar el permiso. Sin operador: falla cerrado como siempre.
        private Usuario UsuarioParaPermisoCtasCtes()
        {
            var user = _sesion.UsuarioActual;
            if (user == null || !user.EsUsuarioProduccion) return user;

            var http = _http.HttpContext;
            if (http == null || !string.Equals(Convert.ToString(http.Request.RouteValues["controller"]), "Finanzas", StringComparison.OrdinalIgnoreCase))
                return user;

            var operador = WebCore.Helpers.PermisosHelper.ObtenerOperadorModulo(http.Session, "Finanzas");
            return operador != null && operador.Id > 0 ? operador : user;
        }

        public RestriccionCtaCteReservada ObtenerRestriccion(Usuario operador = null)
        {
            if (!EsRestringido) return null;

            var quien = operador ?? ResolverOperadorEfectivo();
            if (_restriccionPorOperador.TryGetValue(quien.Id, out var cacheada)) return cacheada;

            var restriccion = new RestriccionCtaCteReservada
            {
                IdUsuario = quien.Id,
                Desde = ObtenerAperturaCajaAbierta(quien) ?? RestriccionCtaCteReservada.SinCajaAbierta
            };
            _restriccionPorOperador[quien.Id] = restriccion;
            return restriccion;
        }

        public HashSet<int> IdsOcultos(string tabla, Usuario operador = null)
        {
            var restriccion = ObtenerRestriccion(operador);
            if (restriccion == null) return new HashSet<int>();

            // La clave incluye al operador: con la cuenta compartida de produccion pueden
            // convivir varios operadores en la misma sesion.
            string clave = tabla + "|" + restriccion.IdUsuario;
            if (!_idsOcultosPorTabla.TryGetValue(clave, out var ids))
            {
                ids = _personaN.idsRegistrosOcultos(tabla, restriccion);
                if (operador == null && tabla == RestriccionCtaCteReservada.TablaVentas)
                    QuitarVentasDeOperadoresIdentificados(ids);
                _idsOcultosPorTabla[clave] = ids;
            }
            return ids;
        }

        // Cuenta compartida de produccion con DOS o mas operadores identificados en la misma sesion (una
        // pestaña de POS cada uno): los pedidos de ticket / factura / email no dicen de que pestaña vienen,
        // asi que la venta de cualquiera de ellos se trata como propia (docs/DECISIONS.md, 2026-12-12).
        // Solo saca ids de la lista de ocultos; con un solo operador o un usuario normal no hace nada.
        private void QuitarVentasDeOperadoresIdentificados(HashSet<int> idsOcultos)
        {
            if (!_sesion.UsuarioActual.EsUsuarioProduccion) return;

            var operadores = OperadoresIdentificados();
            if (operadores.Count < 2) return;

            foreach (var identificado in operadores.Values)
                idsOcultos.IntersectWith(IdsOcultos(RestriccionCtaCteReservada.TablaVentas, identificado));
        }

        public bool RegistroOculto(string tabla, int idRegistro, Usuario operador = null)
        {
            if (!EsRestringido) return false;
            return IdsOcultos(tabla, operador).Contains(idRegistro);
        }

        public bool PersonaReservada(int idPersona)
        {
            return PersonasReservadas().Contains(idPersona);
        }

        public bool MostrarAvisoEnListados => EsRestringido && PersonasReservadas().Count > 0;

        private HashSet<int> PersonasReservadas()
        {
            if (_personasReservadas == null) _personasReservadas = _personaN.idsPersonasReservadas();
            return _personasReservadas;
        }

        public IReadOnlyCollection<Usuario> PersonasIdentificadas =>
            _sesion.UsuarioActual.EsUsuarioProduccion ? OperadoresIdentificados().Values : Array.Empty<Usuario>();

        public bool SaldoOculto(int idPersona)
        {
            return EsRestringido && PersonaReservada(idPersona);
        }

        // Quien carga los registros. Un usuario normal es el de sesion. En la cuenta compartida de
        // produccion es el operador identificado: si hay exactamente UNO en la sesion se usa ese; si hay
        // cero o varios (ambiguo) se cae al usuario compartido, cuyo id no coincide con ningun
        // creador -> falla cerrado (no ve nada reservado, salvo las ventas: ver
        // QuitarVentasDeOperadoresIdentificados).
        private Usuario ResolverOperadorEfectivo()
        {
            var usuarioSesion = _sesion.UsuarioActual;
            if (!usuarioSesion.EsUsuarioProduccion) return usuarioSesion;

            var operadores = OperadoresIdentificados();
            return operadores.Count == 1 ? operadores.Values.First() : usuarioSesion;
        }

        // Operadores de la cuenta compartida de produccion identificados en esta sesion, por id. Se
        // autentican por step-up y quedan en Session (OperadorPOS_<posInstanceId> /
        // OperadorModulo_<modulo>, ver VentasController y CajasController).
        private Dictionary<int, Usuario> OperadoresIdentificados()
        {
            var operadores = new Dictionary<int, Usuario>();
            var session = _http.HttpContext?.Session;
            if (session == null) return operadores;

            foreach (var clave in session.Keys.Where(k => k.StartsWith("OperadorPOS_", StringComparison.Ordinal)
                                                      || k.StartsWith("OperadorModulo_", StringComparison.Ordinal)))
            {
                var json = session.GetString(clave);
                if (string.IsNullOrEmpty(json)) continue;

                try
                {
                    var operador = JsonSerializer.Deserialize<Usuario>(json);
                    if (operador != null && operador.Id > 0) operadores[operador.Id] = operador;
                }
                catch (JsonException ex)
                {
                    // Un operador ilegible no cuenta: queda el usuario compartido (falla cerrado).
                    _log.LogWarning(ex, "Operador ilegible en Session ({Clave}); se ignora para cuenta corriente reservada.", clave);
                }
            }

            return operadores;
        }

        // Hora de apertura de la caja abierta del operador, buscada en la sucursal de la SESION (la misma con la que se abre
        // la caja; la sucursal propia de un operador de produccion puede ser otra o no existir). null si no tiene.
        private DateTime? ObtenerAperturaCajaAbierta(Usuario operador)
        {
            var cierre = _cierreN.CajaAbiertaDelVendedor(_sesion.UsuarioActual.IdSucursal, operador);
            return cierre != null && !cierre.FechaHoraCierre.HasValue ? cierre.FechaHoraInicio : null;
        }
    }
}
