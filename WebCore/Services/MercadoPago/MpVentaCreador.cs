// Mercado Pago Point, etapa 3 (2026-12-15): crea la venta de un cobro aprobado a partir del snapshot del carrito, sin
// depender de la PC ni de la sesion (lo puede llamar el aviso de Mercado Pago o la consulta de respaldo). Arma la venta
// igual que VentasController.FinalizarVenta (mismas lineas por Helpers.PosVentaLineas) y la graba con
// agregarVentaConClave + el ClientId del carrito, asi un reintento nunca duplica la venta. Las validaciones del POS
// (permisos, caja abierta, fecha) ya se hicieron al crear el cobro; si la caja se cerro despues, la venta se crea igual
// porque la plata ya entro (decision del plan) y queda para la conciliacion.
using System;
using System.Linq;
using Microsoft.Extensions.Logging;

namespace WebCore.Services.MercadoPago
{
    public sealed class MpVentaCreador : IMpVentaCreador
    {
        private readonly ILogger<MpVentaCreador> _log;

        public MpVentaCreador(ILogger<MpVentaCreador> log)
        {
            _log = log;
        }

        public MpVentaCreada Crear(int idEmpresa, MpVentaSnapshot s)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            if (s.Request?.LineasVenta == null || s.Request.LineasVenta.Count == 0)
                throw new InvalidOperationException("La venta no tiene productos.");
            if (s.ClientId == Guid.Empty) throw new InvalidOperationException("La venta no tiene clave de carrito.");

            var empresa = new MpEmpresaFija(idEmpresa);
            var param = Infrastructure.NegocioFactory.CrearParametros(empresa);

            var persona = Infrastructure.NegocioFactory.CrearPersona(empresa, param).findById(s.Request.IdPersona)
                          ?? throw new InvalidOperationException("El cliente de la venta ya no existe.");
            var sucursal = Infrastructure.NegocioFactory.CrearSucursal(empresa, param).findById(s.IdSucursal)
                           ?? throw new InvalidOperationException("La sucursal de la venta ya no existe.");
            var vendedor = Infrastructure.NegocioFactory.CrearUsuario(empresa, param).getUsuarioById(s.IdOperador)
                           ?? throw new InvalidOperationException("El vendedor de la venta ya no existe.");

            var corteN = Infrastructure.NegocioFactory.CrearCorte(empresa, param);
            var lineas = Helpers.PosVentaLineas.Construir(s.Request.LineasVenta,
                codigo => corteN.findCorteByCodigoEmpresa(codigo, idEmpresa, false));
            if (lineas.Any(l => l.Corte == null))
                throw new InvalidOperationException("Un producto de la venta ya no existe.");
            Helpers.PosVentaLineas.CompletarAnulaciones(lineas);

            // Venta cobrada con el Point: forma Debito/Credito/Qr, sin cuenta corriente ni pago mixto.
            var venta = new Entidades.Venta
            {
                Persona = persona,
                Sucursal = sucursal,
                Vendedor = vendedor,
                FechaVenta = s.FechaVenta,
                TipoComprobante = Convert.ToChar(Entidades.Venta.tipoComprobanteEnum.X.ToString()),
                Observaciones = s.Request.Observaciones ?? "",
                FormaPago = s.Request.FormaPago,
                EnCtaCte = false,
                PagoMixtoEfectivo = 0,
                LineasVenta = lineas,
                ListaExpendios = (s.Request.ListaExpendios ?? new System.Collections.Generic.List<int>())
                    .Where(x => x > 0).Distinct().ToList()
            };

            // La plata ya entro: si la caja del vendedor se cerro mientras se cobraba, la venta se crea igual y queda marcada.
            bool cajaAbierta = Infrastructure.NegocioFactory.CrearCierreCaja(empresa, param)
                .validarCajaAbiertaVendedor(venta.FechaVenta, sucursal, vendedor);

            var resultado = Infrastructure.NegocioFactory.CrearVenta(empresa, param).agregarVentaConClave(venta, new Entidades.PosClaveUnica
            {
                ClientId = s.ClientId,
                Origen = Entidades.PosClaveUnica.OrigenOnline,
                IdSucursal = s.IdSucursal,
                IdUsuario = s.IdOperador,
                IdUsuarioSync = s.IdUsuario,
                FechaLocal = venta.FechaVenta
            });

            PesadasVentaService.Registrar(empresa, resultado.IdVenta, s.Request.LineasVenta);

            // Ventas en curso: igual que FinalizarVenta, mejor esfuerzo (si falla queda como "interrumpida", la venta esta bien).
            if (Helpers.PosBorradorSettings.Habilitado)
            {
                try
                {
                    Infrastructure.NegocioFactory.CrearVentaBorrador(empresa).MarcarFinalizada(s.ClientId, resultado.IdVenta);
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "Mercado Pago: no se pudo marcar como finalizada la venta en curso de la venta {IdVenta}.", resultado.IdVenta);
                }
            }

            return new MpVentaCreada { IdVenta = resultado.IdVenta, CajaCerrada = !cajaAbierta };
        }
    }
}
