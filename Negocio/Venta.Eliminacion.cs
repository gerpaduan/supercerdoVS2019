// Eliminar ventas cargadas por error o de prueba (2026-12-10): reglas de que se puede eliminar, vista previa y borrado. Solo un
// administrador desde su propia sesion; las ventas con comprobante electronico o en cuenta corriente NO se eliminan (se anulan
// con la linea opuesta, como siempre). El borrado lo hace el repositorio en una sola operacion.
// Ver docs/DECISIONS.md "Eliminar ventas".
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Transactions;

namespace Negocio
{
    public partial class Venta
    {
        public const string MensajeSoloAdminEliminaVentas = "Solo un administrador, desde su propia sesión, puede eliminar ventas.";
        public const string BloqueoPorComprobante = "Tiene factura electrónica o nota de crédito: no se elimina, se anula como siempre (línea opuesta).";
        public const string BloqueoPorCtaCte = "Está en cuenta corriente: no se elimina, se anula como siempre (línea opuesta).";

        // persona puso la clave; sesion es la cuenta con la que esta abierta la pantalla (null al decidir si se muestra el boton:
        // se pasa el mismo usuario). Con la cuenta compartida de produccion no se eliminan ventas, ni confirmando un admin.
        public static bool PuedeEliminarVentas(Entidades.Usuario persona, Entidades.Usuario sesion)
        {
            return persona != null && persona.Admin && sesion != null && !sesion.EsUsuarioProduccion && sesion.Id == persona.Id;
        }

        // Resumen, lineas, efectos y bloqueos para la ventana de confirmacion. null si la venta no existe.
        public VistaPreviaEliminacion obtenerVistaPreviaEliminacion(int idVenta, bool ignorarFacturasPrueba)
        {
            Entidades.Venta venta = idVenta > 0 ? oVentaD.getVentaById(idVenta) : null;
            return venta == null || venta.IdVenta <= 0 ? null : VistaPreviaDe(venta, ignorarFacturasPrueba);
        }

        // Elimina una venta. Ok=false con el motivo en Mensaje (no se escribio nada). Una venta por llamada y por transaccion.
        public ResultadoEliminacion eliminarVenta(int idVenta, string motivo, Entidades.Usuario persona, Entidades.Usuario sesion,
            string ip, bool ignorarFacturasPrueba)
        {
            if (!PuedeEliminarVentas(persona, sesion)) return ResultadoEliminacion.Fallo(MensajeSoloAdminEliminaVentas);

            string errorMotivo = EliminacionRegistro.ValidarMotivo(motivo, out string motivoNormalizado);
            if (errorMotivo != null) return ResultadoEliminacion.Fallo(errorMotivo);

            Entidades.Venta venta = idVenta > 0 ? oVentaD.getVentaById(idVenta) : null;
            if (venta == null || venta.IdVenta <= 0) return ResultadoEliminacion.Fallo("La venta no existe o ya fue eliminada.");

            VistaPreviaEliminacion vista = VistaPreviaDe(venta, ignorarFacturasPrueba);
            if (vista.Bloqueos.Count > 0) return ResultadoEliminacion.Fallo(string.Join(" ", vista.Bloqueos));

            var efectos = new List<string>();
            double electronico = ImporteElectronico(venta, vista.Importe);
            if (electronico > 0)
                efectos.Add("Cobro " + venta.FormaPago + " por " + FormatearImporte(electronico) + " anulado en la caja del "
                    + venta.FechaVenta.ToString("dd/MM/yyyy HH:mm") + ".");

            var auditoria = new Entidades.AuditoriaEliminacion
            {
                Modulo = Entidades.AuditoriaEliminacion.ModuloVenta,
                IdRegistro = venta.IdVenta,
                TipoRegistro = vista.TipoRegistro,
                FechaRegistro = venta.FechaVenta,
                IdSucursal = vista.IdSucursal > 0 ? (int?)vista.IdSucursal : null,
                IdPersona = venta.Persona != null && venta.Persona.idPersona > 0 ? (int?)venta.Persona.idPersona : null,
                NroRemito = venta.NroRemito,
                EnCtaCte = false,
                Importe = vista.Importe,
                TotalKg = vista.TotalKg,
                CantLineas = vista.CantLineas,
                Observaciones = venta.Observaciones,
                IdUsuarioCreador = vista.IdUsuarioCreador > 0 ? (int?)vista.IdUsuarioCreador : null,
                // SQL Server no admite DateTime.MinValue (ventas viejas sin fecha de alta).
                Creado = venta.Creado > DateTime.MinValue ? venta.Creado : (DateTime?)null,
                IdUsuarioElimino = persona.Id,
                IdUsuarioSesion = sesion.Id,
                Motivo = motivoNormalizado,
                Ip = ip,
                Efectos = efectos.Count > 0 ? string.Join("\n", efectos) : null
            };

            int idAuditoria;
            try
            {
                var unitOfWork = oVentaD.IniciarUnitOfWork();
                if (unitOfWork == null)
                {
                    using (TransactionScope scope = new TransactionScope())
                    {
                        idAuditoria = oVentaD.eliminarVentaConAuditoria(venta.IdVenta, auditoria, ignorarFacturasPrueba, null);
                        scope.Complete();
                    }
                }
                else
                {
                    using (unitOfWork)
                    {
                        idAuditoria = oVentaD.eliminarVentaConAuditoria(venta.IdVenta, auditoria, ignorarFacturasPrueba, unitOfWork);
                        unitOfWork.Completar();
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception("Error al eliminar la venta: \n" + ex.Message, ex);
            }

            if (idAuditoria == 0) return ResultadoEliminacion.Fallo("No se eliminó: la venta cambió o ya había sido eliminada.");

            auditoria.Id = idAuditoria;
            var ctaCteN = _ctaCteN ?? new Negocio.CuentaCorriente(_empresa);
            ctaCteN.notificarRegistroEliminado(auditoria, persona.Nombre,
                "la venta #" + venta.IdVenta + " por " + FormatearImporte(vista.Importe));

            return new ResultadoEliminacion { Ok = true, IdAuditoria = idAuditoria, Auditoria = auditoria };
        }

        private VistaPreviaEliminacion VistaPreviaDe(Entidades.Venta venta, bool ignorarFacturasPrueba)
        {
            var lineas = venta.LineasVenta ?? new List<Entidades.LineaVenta>();
            double importe = Math.Round(lineas.Sum(l => (double)l.CantKg * l.PrecioKg), 2);

            var vista = new VistaPreviaEliminacion
            {
                Modulo = Entidades.AuditoriaEliminacion.ModuloVenta,
                IdRegistro = venta.IdVenta,
                TipoRegistro = venta.PagoMixtoEfectivo > 0 ? venta.FormaPago + " + Efectivo" : venta.FormaPago,
                FechaRegistro = venta.FechaVenta,
                IdSucursal = venta.Sucursal != null ? venta.Sucursal.idSucursal : 0,
                SucursalNombre = venta.Sucursal != null ? venta.Sucursal.SucursalNombre : "",
                PersonaNombre = venta.Persona != null ? venta.Persona.razonSocial : "",
                NroRemito = venta.NroRemito,
                IdUsuarioCreador = venta.Vendedor != null ? venta.Vendedor.Id : venta.IdVendedor,
                EnCtaCte = venta.EnCtaCte,
                Importe = importe,
                TotalKg = Math.Round(lineas.Sum(l => (double)l.CantKg), 3),
                CantLineas = lineas.Count,
                Lineas = lineas.Select(l => new Entidades.AuditoriaEliminacionLinea
                {
                    IdCorte = l.Corte != null ? (int?)l.Corte.idCorte : null,
                    Codigo = l.Corte != null ? (long?)l.Corte.codigo : null,
                    Producto = l.Corte != null ? l.Corte.CorteDesc : "",
                    CantKg = Math.Round((double)l.CantKg, 3),
                    PrecioKg = Math.Round((double)l.PrecioKg, 2)
                }).ToList()
            };

            if (existeFactuElectParaVenta(venta.IdVenta, ignorarFacturasPrueba) > 0
                || existeNotaCreditoParaVenta(venta.IdVenta, ignorarFacturasPrueba) > 0)
                vista.Bloqueos.Add(BloqueoPorComprobante);

            if (EstaEnCtaCte(venta)) vista.Bloqueos.Add(BloqueoPorCtaCte);

            double electronico = ImporteElectronico(venta, importe);
            if (electronico > 0)
                vista.Avisos.Add("El cobro " + venta.FormaPago + " de " + FormatearImporte(electronico)
                    + " se anula en la caja con la fecha de la venta.");
            vista.Avisos.Add("El stock vuelve solo. Si la venta cobró expendios, vuelven a quedar pendientes.");

            return vista;
        }

        private bool EstaEnCtaCte(Entidades.Venta venta)
        {
            if (venta.EnCtaCte || string.Equals(venta.FormaPago, Entidades.Venta.formaPagoEnum.CtaCte.ToString(), StringComparison.OrdinalIgnoreCase))
                return true;

            // Un movimiento vigente en la cuenta (no quitado) tambien cuenta, aunque la venta ya no lo marque.
            var ctaCteN = _ctaCteN ?? new Negocio.CuentaCorriente(_empresa);
            return ctaCteN.getMovCtaCteVigenteDeRegistro(Entidades.MovCtaCte.tablas.Ventas, venta.IdVenta) != null;
        }

        // Parte de la venta que se registro como egreso de caja (todo lo que no entro en efectivo).
        private static double ImporteElectronico(Entidades.Venta venta, double importe)
        {
            if (string.Equals(venta.FormaPago, Entidades.Venta.formaPagoEnum.Efectivo.ToString(), StringComparison.OrdinalIgnoreCase))
                return 0;
            return Math.Round(importe - venta.PagoMixtoEfectivo, 2);
        }

        private static string FormatearImporte(double importe)
        {
            return "$ " + importe.ToString("N2", CultureInfo.GetCultureInfo("es-AR"));
        }
    }
}
