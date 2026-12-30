using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;

namespace Negocio
{
    // Reglas de "Eliminar usuario" (docs/DECISIONS.md, 2026-12-30): solo un administrador, nunca a si mismo, y solo si el usuario
    // no tiene ningun registro a su nombre. Que cuenta como registro lo resuelve el repositorio (DatosPostgres.EliminacionUsuarioPg).
    public class EliminacionUsuario
    {
        private const string LoginReservado = "admin";
        private const string MotivoReservado = "Es un usuario reservado del sistema: no se puede eliminar.";

        // Tabla -> texto para el administrador. Varias tablas pueden compartir texto: se suman. Una tabla que no este aca igual
        // impide eliminar y se muestra como "Otros registros".
        private static readonly Dictionary<string, string> TextoPorTabla = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ventas", "Ventas" }, { "temporallineaventa", "Líneas de venta cargadas" }, { "expendios", "Expendios" }, { "poscorte", "Expendios" },
            { "compras", "Compras" }, { "corteporcompra", "Productos cargados en compras" }, { "comprobantescompra", "Comprobantes de compra" },
            { "pagos", "Pagos" }, { "cheques", "Cheques" }, { "movctacte", "Movimientos de cuenta corriente" },
            { "cierrecaja", "Cierres de caja" }, { "egresoscaja", "Egresos de caja" }, { "egresoscajahistorial", "Egresos de caja" },
            { "egresoscajaatencion", "Egresos de caja" }, { "tiposegresocajaatencion", "Egresos de caja" },
            { "movimiento", "Movimientos de stock" }, { "movimientohistorial", "Movimientos de stock" },
            { "embutidos", "Elaborados" }, { "formulas", "Fórmulas" }, { "corte", "Productos modificados" },
            { "pedido", "Pedidos" }, { "pedidoevento", "Pedidos" },
            { "empleado", "Fichas de empleado" }, { "empleadotarifa", "Sueldos y jornadas" }, { "empleadovacacion", "Sueldos y jornadas" },
            { "liquidacionsueldo", "Sueldos y jornadas" }, { "tarifageneral", "Sueldos y jornadas" },
            { "registrojornada", "Sueldos y jornadas" }, { "registrojornadahistorial", "Sueldos y jornadas" },
            { "mp_cobros", "Cobros con Mercado Pago" }, { "mp_cobros_eventos", "Cobros con Mercado Pago" }, { "mp_conciliacion_items", "Cobros con Mercado Pago" },
            { "comprobantelink", "Comprobantes enviados por WhatsApp" },
            { "pesadabalanza", "Pesadas en balanza" }, { "ventataraepisodio", "Pesadas en balanza" }, { "ventaproductosinagregar", "Pesadas en balanza" },
            { "dispositivosseguros", "Dispositivos autorizados" }, { "dispositivosseguros_solicitudes", "Dispositivos autorizados" },
            { "auditoriaautorizacionespos", "Autorizaciones" }, { "auditoriaautorizacionesregistro", "Autorizaciones" },
            { "auditoriacambiosucursalcaja", "Registros de auditoría" }, { "auditoriacierrecaja", "Registros de auditoría" },
            { "auditoriaegresoscaja", "Registros de auditoría" }, { "auditoriaeliminaciones", "Registros de auditoría" },
            { "auditoriaformulas", "Registros de auditoría" }, { "auditoriapagos", "Registros de auditoría" },
            { "ventaborradorevento", "Registros de auditoría" }, { "borradorgenericoevento", "Registros de auditoría" }
        };

        private readonly Contratos.IEliminacionUsuarioRepository _repositorio;

        public EliminacionUsuario(Contratos.IEliminacionUsuarioRepository repositorio)
        {
            _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        }

        // Regla sobre quien elimina a quien, sin mirar registros. "" = permitido. No hace falta una regla para el ultimo
        // administrador: solo un administrador elimina y nunca a si mismo, asi que siempre queda uno.
        public static string MotivoNoPermitido(Entidades.Usuario usuario, Entidades.Usuario administrador)
        {
            if (usuario == null || usuario.Id <= 0)
                return "No se encontró el usuario.";
            if (administrador == null || !administrador.Admin)
                return "Solo un administrador puede eliminar usuarios.";
            if (usuario.IdEmpresa != administrador.IdEmpresa)
                return "Solo se pueden eliminar usuarios de tu empresa.";
            if (usuario.Id == administrador.Id)
                return "Es tu propio usuario: no se puede eliminar.";
            if (string.Equals((usuario.User ?? "").Trim(), LoginReservado, StringComparison.OrdinalIgnoreCase))
                return MotivoReservado;
            return "";
        }

        public RevisionEliminarUsuario Revisar(Entidades.Usuario usuario, Entidades.Usuario administrador)
        {
            string motivo = MotivoNoPermitido(usuario, administrador);
            if (motivo.Length > 0)
                return new RevisionEliminarUsuario { Estado = RevisionEliminarUsuario.EstadoNoPermitido, Motivo = motivo };

            var revision = _repositorio.Revisar(usuario.Id);
            if (revision.EsSuperAdmin)
                return new RevisionEliminarUsuario { Estado = RevisionEliminarUsuario.EstadoNoPermitido, Motivo = MotivoReservado };

            revision.Registros = AgruparPorTexto(revision.Registros);
            revision.Estado = revision.Registros.Count > 0 ? RevisionEliminarUsuario.EstadoRegistros
                : revision.Pendientes.Count > 0 ? RevisionEliminarUsuario.EstadoPendientes
                : RevisionEliminarUsuario.EstadoPuede;
            return revision;
        }

        // Elimina si se puede. Devuelve "" si lo elimino o el motivo si no. No confia en lo que mostro la pantalla: valida quien
        // es y el repositorio vuelve a buscar registros dentro de la misma transaccion que borra.
        public string Eliminar(Entidades.Usuario usuario, Entidades.Usuario administrador, string ip)
        {
            string motivo = MotivoNoPermitido(usuario, administrador);
            if (motivo.Length > 0) return motivo;

            bool eliminado = _repositorio.Eliminar(usuario.Id, new LoginUbicacionLog
            {
                IdUsuario = administrador.Id,
                IdSucursal = administrador.IdSucursal,
                FechaHora = DateTime.Now,
                Permitido = true,
                Motivo = "Eliminó al usuario " + usuario.Nombre + " (" + usuario.User + "), n.º " + usuario.Id,
                Ip = ip ?? ""
            });
            return eliminado ? "" : "No se eliminó: el usuario tiene registros a su nombre o ya no existe. Volvé a intentarlo para ver el detalle.";
        }

        private static List<RegistrosDeUsuario> AgruparPorTexto(IEnumerable<RegistrosDeUsuario> porTabla)
        {
            return porTabla
                .GroupBy(r => TextoPorTabla.TryGetValue(r.Descripcion, out string texto) ? texto : "Otros registros")
                .Select(g => new RegistrosDeUsuario { Descripcion = g.Key, Cantidad = g.Sum(r => r.Cantidad) })
                .OrderByDescending(r => r.Cantidad).ThenBy(r => r.Descripcion, StringComparer.Ordinal)
                .ToList();
        }
    }
}
