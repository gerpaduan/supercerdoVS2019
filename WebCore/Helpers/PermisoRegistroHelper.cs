using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Utilidades;

namespace WebCore.Helpers
{
    // Decide si se puede guardar un registro de Elaborados, Stock, Movimientos o Compras cuando el permiso depende de la
    // fecha, y si no, que hay que pedir en pantalla (2026-12-12, ver docs/DECISIONS.md "Autorizacion de otro usuario al
    // guardar"). Orden: permiso de la cuenta -> clave de la persona elegida (cuenta de produccion) -> autorizacion de otro
    // usuario con permiso (o administrador). El registro queda siempre a nombre del operador.
    // El "pedido" rechazado queda en Session: el endpoint que autoriza lo lee de ahi y nunca confia en el navegador para
    // saber que permiso, fecha o creador se estan evaluando.
    public sealed class PedidoPermisoRegistro
    {
        public string Modulo { get; set; }
        public string Accion { get; set; }
        public int IdRegistro { get; set; }
        public DateTime Fecha { get; set; }
        public string Permiso { get; set; }

        // Creador del registro existente. Null en un alta: se evalua con el id de quien se esta evaluando.
        public int? IdCreador { get; set; }

        // Usuario cuyo permiso se mira primero (la cuenta de la sesion; en Compras, el operador ya autorizado).
        public int IdBase { get; set; }
        public int IdSesion { get; set; }
        public int IdEmpresa { get; set; }

        // Persona a cuyo nombre queda el registro.
        public int IdOperador { get; set; }
        public string NombreOperador { get; set; }

        public bool SesionEsProduccion { get; set; }

        // El operador ya se identifico con su clave (login propio, o el modulo Compras con la cuenta de produccion).
        public bool OperadorConClave { get; set; }

        public static PedidoPermisoRegistro Crear(string modulo, string accion, int idRegistro, DateTime fecha, string permiso,
            int? idCreador, Entidades.Usuario sesion, Entidades.Usuario operador, Entidades.Usuario baseEvaluada = null,
            bool operadorConClave = false)
        {
            var evaluada = baseEvaluada ?? sesion;
            var persona = operador ?? sesion;
            return new PedidoPermisoRegistro
            {
                Modulo = modulo,
                Accion = accion,
                IdRegistro = idRegistro,
                Fecha = fecha.Date,
                Permiso = permiso,
                IdCreador = idCreador,
                IdBase = evaluada.Id,
                IdSesion = sesion.Id,
                IdEmpresa = sesion.IdEmpresa,
                IdOperador = persona.Id,
                NombreOperador = persona.Nombre ?? "",
                SesionEsProduccion = sesion.EsUsuarioProduccion,
                OperadorConClave = operadorConClave || !sesion.EsUsuarioProduccion
            };
        }
    }

    public sealed class ResultadoPermisoRegistro
    {
        public bool Permitido { get; set; }
        public PedidoPermisoRegistro Pedido { get; set; }

        // Persona que puso su clave y cuyo permiso alcanzo (null si no hizo falta).
        public Entidades.Usuario Elevado { get; set; }

        // Otro usuario que autorizo, y la fila de auditoria de esa autorizacion (null/0 si no hizo falta).
        public Entidades.Usuario Autorizante { get; set; }
        public int IdAuditoria { get; set; }

        // JSON de rechazo cuando Permitido = false; PuedeAutorizarse = ese JSON ofrece el modal.
        public object Rechazo { get; set; }
        public bool PuedeAutorizarse { get; set; }
        public string Mensaje { get; set; }
    }

    public static class PermisoRegistroHelper
    {
        private const string ClaveAutorizaciones = "AutorizacionesRegistro";
        private const string PrefijoPedido = "AutorizacionPendiente_";

        public const string PasoClave = "clave";
        public const string PasoAutorizante = "autorizante";

        public static ResultadoPermisoRegistro Evaluar(ISession session, Negocio.Usuario usuarioN, PedidoPermisoRegistro pedido,
            Entidades.Usuario baseEvaluada, string mensajeRechazo)
        {
            var resultado = new ResultadoPermisoRegistro { Pedido = pedido };

            // 1) La cuenta (o el operador autorizado de Compras) ya alcanza.
            if (usuarioN.tienePermiso(baseEvaluada, pedido.Permiso, pedido.Fecha, pedido.IdCreador ?? baseEvaluada.Id))
            {
                resultado.Permitido = true;
                return resultado;
            }

            // 2) La persona elegida en la cuenta de produccion, si ya puso su clave.
            Entidades.Usuario elevado = null;
            bool personaDistinta = pedido.IdOperador != pedido.IdSesion;
            if (!pedido.OperadorConClave && personaDistinta)
                elevado = ElevacionRegistroHelper.Obtener(session, pedido.Modulo, pedido.IdOperador);

            if (elevado != null && usuarioN.tienePermiso(elevado, pedido.Permiso, pedido.Fecha, pedido.IdCreador ?? elevado.Id))
            {
                resultado.Permitido = true;
                resultado.Elevado = elevado;
                return resultado;
            }

            // 3) Otro usuario ya autorizo ESTA accion sobre ESTE registro y fecha.
            var vigente = Negocio.AutorizacionesRegistro.Vigente(session.GetString(ClaveAutorizaciones), pedido.Modulo,
                pedido.Accion, pedido.IdRegistro, pedido.IdOperador, pedido.Fecha, DateTime.UtcNow);
            if (vigente != null)
            {
                // Se relee en cada uso: si le sacaron el permiso o lo desactivaron, deja de valer.
                var autorizante = usuarioN.getUsuarioConPermisos(vigente.IdAutorizador);
                if (PuedeAutorizar(usuarioN, autorizante, pedido))
                {
                    resultado.Permitido = true;
                    resultado.Autorizante = autorizante;
                    resultado.IdAuditoria = vigente.IdAuditoria;
                    return resultado;
                }
            }

            // No alcanza.
            resultado.Mensaje = elevado != null
                ? ElevacionRegistroHelper.MensajeSinPermisoFecha(elevado, pedido.Permiso, false)
                : mensajeRechazo;

            // La cuenta de produccion sin persona elegida no puede pedir autorizacion: no habria a nombre de quien.
            if (pedido.SesionEsProduccion && !personaDistinta)
            {
                resultado.Rechazo = new { ok = false, mensaje = resultado.Mensaje };
                return resultado;
            }

            session.SetString(ClaveSessionPedido(pedido.Modulo, pedido.Accion, pedido.IdRegistro), JsonSerializer.Serialize(pedido));

            string paso = !pedido.OperadorConClave && elevado == null ? PasoClave : PasoAutorizante;
            resultado.PuedeAutorizarse = true;
            resultado.Rechazo = new
            {
                ok = false,
                mensaje = resultado.Mensaje,
                requiereAutorizacion = true,
                paso,
                modulo = pedido.Modulo,
                accion = pedido.Accion,
                idRegistro = pedido.IdRegistro,
                operador = new { id = pedido.IdOperador, nombre = pedido.NombreOperador },
                aviso = paso == PasoClave ? "" : AvisoAutorizante(pedido),
                usuarios = paso == PasoClave ? null : UsuariosParaAutorizar(usuarioN, pedido)
            };
            return resultado;
        }

        // Quien autoriza: otro usuario activo de la empresa (nunca la cuenta de produccion) que sea administrador o tenga
        // el permiso para esa fecha. En un alta vale lo que el mismo podria cargar.
        public static bool PuedeAutorizar(Negocio.Usuario usuarioN, Entidades.Usuario candidato, PedidoPermisoRegistro pedido)
        {
            if (candidato == null || pedido == null) return false;
            if (!candidato.Activo || candidato.EsUsuarioProduccion) return false;
            if (candidato.Id == pedido.IdOperador || candidato.Id == pedido.IdSesion) return false;
            if (pedido.IdEmpresa > 0 && candidato.IdEmpresa > 0 && candidato.IdEmpresa != pedido.IdEmpresa) return false;

            return candidato.Admin
                || usuarioN.tienePermiso(candidato, pedido.Permiso, pedido.Fecha, pedido.IdCreador ?? candidato.Id);
        }

        public static PedidoPermisoRegistro LeerPedido(ISession session, string modulo, string accion, int idRegistro)
        {
            string json = session.GetString(ClaveSessionPedido(modulo, accion, idRegistro));
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<PedidoPermisoRegistro>(json);
        }

        // Deja habilitado el guardado de ese pedido con la autorizacion de otro usuario (ya auditada).
        public static void RegistrarAutorizacion(ISession session, PedidoPermisoRegistro pedido, int idAutorizador, int idAuditoria)
        {
            session.SetString(ClaveAutorizaciones, Negocio.AutorizacionesRegistro.Registrar(
                session.GetString(ClaveAutorizaciones), pedido.Modulo, pedido.Accion, pedido.IdRegistro, pedido.IdOperador,
                pedido.Fecha, idAutorizador, idAuditoria, DateTime.UtcNow, ElevacionRegistroHelper.Duracion));
        }

        // El guardado salio bien: la clave y la autorizacion no vuelven a servir, y la auditoria queda con el registro.
        // idRegistroNuevo: id final (alta, o el nuevo de un elaborado modificado). No lanza: el registro ya esta guardado.
        // resultado = null cuando no hizo falta evaluar (la cuenta ya alcanzaba): solo se consume la clave.
        public static void Confirmar(ISession session, IEmpresaContext empresa, string modulo,
            ResultadoPermisoRegistro resultado, int idRegistroNuevo)
        {
            ElevacionRegistroHelper.Revocar(session, modulo);
            if (resultado?.Pedido == null) return;
            var pedido = resultado.Pedido;

            session.Remove(ClaveSessionPedido(pedido.Modulo, pedido.Accion, pedido.IdRegistro));
            Guardar(session, Negocio.AutorizacionesRegistro.Consumir(session.GetString(ClaveAutorizaciones), pedido.Modulo,
                pedido.Accion, pedido.IdRegistro, pedido.IdOperador, pedido.Fecha, DateTime.UtcNow));

            if (resultado.IdAuditoria <= 0) return;
            try
            {
                WebCore.Infrastructure.NegocioFactory.CrearAutorizacionRegistroRepository(empresa)
                    .Confirmar(resultado.IdAuditoria, idRegistroNuevo);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo confirmar la auditoria de autorizacion "
                    + resultado.IdAuditoria + " (registro " + idRegistroNuevo + "): " + ex);
            }
        }

        // "Cargado por A con autorización de B el dd/MM/yyyy HH:mm" del ultimo guardado autorizado del registro, o "".
        // Solo informa: si la consulta falla (ej. falta la migracion) la pantalla se abre igual y queda el aviso en el log.
        public static string Leyenda(IEmpresaContext empresa, string modulo, int idRegistro)
        {
            if (idRegistro <= 0) return "";
            try
            {
                var filas = WebCore.Infrastructure.NegocioFactory.CrearAutorizacionRegistroRepository(empresa)
                    .ObtenerPorRegistro(modulo, idRegistro);
                if (filas == null || filas.Rows.Count == 0) return "";

                var fila = filas.Rows[0];
                string accion = Convert.ToString(fila["accion"]);
                string verbo = accion == Negocio.AutorizacionesRegistro.AccionAlta ? "Cargado"
                    : accion == Negocio.AutorizacionesRegistro.AccionAnulacion ? "Anulado" : "Modificado";
                return verbo + " por " + Convert.ToString(fila["operador"]) + " con autorización de "
                    + Convert.ToString(fila["autorizador"]) + " el "
                    + Convert.ToDateTime(fila["fechaguardado"]).ToString("dd/MM/yyyy HH:mm") + ".";
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceError("No se pudo leer la autorizacion de " + modulo + " " + idRegistro + ": " + ex);
                return "";
            }
        }

        // Al salir de la pantalla sin guardar.
        public static void Revocar(ISession session, string modulo, int idRegistro)
        {
            if (!Negocio.AutorizacionesRegistro.EsModuloValido(modulo)) return;
            ElevacionRegistroHelper.Revocar(session, modulo);
            Guardar(session, Negocio.AutorizacionesRegistro.Revocar(session.GetString(ClaveAutorizaciones), modulo,
                idRegistro, DateTime.UtcNow));
        }

        private static void Guardar(ISession session, string estado)
        {
            if (string.IsNullOrEmpty(estado)) session.Remove(ClaveAutorizaciones);
            else session.SetString(ClaveAutorizaciones, estado);
        }

        private static string ClaveSessionPedido(string modulo, string accion, int idRegistro) =>
            PrefijoPedido + modulo + "_" + accion + "_" + idRegistro;

        public static string AvisoAutorizante(PedidoPermisoRegistro pedido)
        {
            if (pedido.Accion == Negocio.AutorizacionesRegistro.AccionVerDiferencia)
                return "Un usuario con permiso puede habilitar que acá se vea lo que falta o sobra. Vale para este control, hasta salir de la pantalla.";

            string verbo = pedido.Accion == Negocio.AutorizacionesRegistro.AccionAlta ? "registrar"
                : pedido.Accion == Negocio.AutorizacionesRegistro.AccionAnulacion ? "anular" : "modificar";
            string nombre = string.IsNullOrWhiteSpace(pedido.NombreOperador) ? "El usuario" : pedido.NombreOperador;
            return nombre + " no tiene permiso para " + verbo + " con fecha " + pedido.Fecha.ToString("dd/MM/yyyy")
                + ". Que lo autorice un usuario con permiso.";
        }

        // Los usuarios activos del selector, sin el propio operador ni la cuenta de la sesion (ninguno puede autorizar).
        public static List<object> UsuariosParaAutorizar(Negocio.Usuario usuarioN, PedidoPermisoRegistro pedido)
        {
            var tabla = usuarioN.obtenerUsuarios(true);
            if (tabla == null || !tabla.Columns.Contains("id") || !tabla.Columns.Contains("nombre"))
                return new List<object>();

            return tabla.Rows.Cast<DataRow>()
                .Select(fila => new { id = Convert.ToInt32(fila["id"]), nombre = Convert.ToString(fila["nombre"]) })
                .Where(u => u.id > 0 && u.id != pedido.IdOperador && u.id != pedido.IdSesion && !string.IsNullOrWhiteSpace(u.nombre))
                .OrderBy(u => u.nombre, StringComparer.OrdinalIgnoreCase)
                .Cast<object>()
                .ToList();
        }
    }
}
