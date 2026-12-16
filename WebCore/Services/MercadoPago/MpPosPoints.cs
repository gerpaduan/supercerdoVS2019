// Mercado Pago Point, etapa 3 (2026-12-15): que Points ofrece el POS en una sucursal y cual queda elegido. Logica
// pura (sin base ni HTTP) para poder probarla entera. Reglas del plan aprobado (decisiones 2, 3, 4 y 8), detalle en
// docs/03-modulos/mercadopago-point.md "Cobro desde el POS".
using System;
using System.Collections.Generic;
using System.Linq;

namespace WebCore.Services.MercadoPago
{
    // Lo que hace falta saber de la empresa y la sucursal para armar la lista.
    public sealed class MpPosContexto
    {
        public int IdSucursal { get; set; }
        // Titular asignado a la sucursal (sucursal.idtitularfacturacion). null = vacio: factura el principal.
        public int? IdTitularSucursal { get; set; }
        public int IdTitularPrincipal { get; set; }
        // "Permitir Points de otros titulares" de la sucursal (apagado por defecto).
        public bool PermiteOtrosTitulares { get; set; }
        public List<Entidades.MpPoint> Points { get; set; } = new List<Entidades.MpPoint>();
        // Estado de la cuenta de Mercado Pago por titular (mp_cuentas.estado). Sin entrada = sin conectar.
        public Dictionary<int, string> EstadoCuenta { get; set; } = new Dictionary<int, string>();
        public Dictionary<int, string> NombreTitular { get; set; } = new Dictionary<int, string>();
        // Titulares que pueden facturar en esta sucursal (TitularFiscal.OpcionesParaSucursal con Disponible).
        public HashSet<int> TitularesFacturables { get; set; } = new HashSet<int>();
    }

    // Un Point tal como lo muestra el selector del POS.
    public sealed class MpPosPoint
    {
        public int IdPoint { get; set; }
        public string Alias { get; set; } = "";
        public int IdTitular { get; set; }
        public string NombreTitular { get; set; } = "";
        // Es de un titular distinto del activo de la sucursal: el POS avisa que la factura sale a nombre de ese titular.
        public bool OtroTitular { get; set; }
        // false = se ve pero no se puede elegir (Motivo dice por que).
        public bool Habilitado { get; set; }
        public string? Motivo { get; set; }
    }

    public static class MpPosPoints
    {
        // Titular "activo" de la sucursal: el asignado o, si no hay, el principal (igual que TitularFiscal.ResolverEmisor).
        public static int TitularActivo(MpPosContexto c) => c.IdTitularSucursal ?? c.IdTitularPrincipal;

        // Points que el POS muestra en esta sucursal, con el activo primero y los de otros titulares agrupados.
        // Solo Points activos, vinculados a un aparato y cargados en esta sucursal.
        public static List<MpPosPoint> Listar(MpPosContexto c)
        {
            if (c == null) throw new ArgumentNullException(nameof(c));
            int activo = TitularActivo(c);
            // Sucursal sin titular asignado: se ven los Points de todos los titulares (decision 2).
            bool todos = !c.IdTitularSucursal.HasValue || c.PermiteOtrosTitulares;

            var lista = new List<MpPosPoint>();
            foreach (var p in c.Points)
            {
                if (!p.Activo || !p.Vinculado || p.IdSucursal != c.IdSucursal) continue;
                bool otro = p.IdTitular != activo;
                if (otro && !todos) continue;

                string nombre = c.NombreTitular.TryGetValue(p.IdTitular, out var n) && !string.IsNullOrWhiteSpace(n) ? n : "titular #" + p.IdTitular;
                var item = new MpPosPoint
                {
                    IdPoint = p.Id,
                    Alias = string.IsNullOrWhiteSpace(p.Alias) ? "Point #" + p.Id : p.Alias,
                    IdTitular = p.IdTitular,
                    NombreTitular = nombre,
                    OtroTitular = otro,
                    Habilitado = true
                };

                string? motivo = MotivoNoHabilitado(c, p, otro, nombre);
                if (motivo != null)
                {
                    item.Habilitado = false;
                    item.Motivo = motivo;
                }
                lista.Add(item);
            }

            return lista
                .OrderBy(x => x.OtroTitular)
                .ThenBy(x => x.NombreTitular, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x => x.Alias, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        private static string? MotivoNoHabilitado(MpPosContexto c, Entidades.MpPoint p, bool otro, string nombre)
        {
            c.EstadoCuenta.TryGetValue(p.IdTitular, out var estado);
            // 'error' = Mercado Pago no respondio al renovar y el token ya vencio: no se puede crear la orden.
            if (estado != Entidades.MpCuenta.EstadoConectada)
                return estado == Entidades.MpCuenta.EstadoVencida || estado == Entidades.MpCuenta.EstadoError
                    ? "La cuenta de Mercado Pago de " + nombre + " necesita reconectarse."
                    : "La cuenta de Mercado Pago de " + nombre + " no está conectada.";
            if (!p.EnModoPdv)
                return "El Point no está en modo integrado (activalo desde Points).";
            // Decision 4: el Point de otro titular se puede elegir solo si ese titular puede facturar en esta sucursal.
            if (otro && !c.TitularesFacturables.Contains(p.IdTitular))
                return nombre + " no puede facturar en esta sucursal (sin punto de venta o sin certificado).";
            return null;
        }

        // true si hay al menos un Point que se pueda elegir. Sin ninguno, el POS funciona exactamente como hoy.
        public static bool HayHabilitados(IEnumerable<MpPosPoint> lista) => lista != null && lista.Any(x => x.Habilitado);

        // Point preseleccionado (decision 8): el elegido en esta sesion, si no el ultimo usado en esta PC con el titular
        // activo, si no el predeterminado de la PC, si no el unico habilitado. null = el cajero tiene que elegir.
        public static int? Elegir(IReadOnlyList<MpPosPoint> lista, int? elegidoEnSesion, int? ultimoUsado, int? predeterminadoPc)
        {
            if (lista == null) return null;
            foreach (var candidato in new[] { elegidoEnSesion, ultimoUsado, predeterminadoPc })
            {
                if (candidato.HasValue && lista.Any(x => x.IdPoint == candidato.Value && x.Habilitado))
                    return candidato.Value;
            }
            var habilitados = lista.Where(x => x.Habilitado).ToList();
            return habilitados.Count == 1 ? habilitados[0].IdPoint : (int?)null;
        }

        // Formas de pago que pueden ir al Point. El resto (efectivo, cta cte, transferencia) sigue igual que hoy.
        public static bool FormaVaAlPoint(string? formaPago) =>
            formaPago == Entidades.MpCobro.FormaDebito || formaPago == Entidades.MpCobro.FormaCredito
            || formaPago == Entidades.MpCobro.FormaQr;

        // Tipo de pago por defecto en el Point para cada forma de CarniSys (config.payment_method.default_type).
        public static string TipoPagoMp(string formaPago) => formaPago switch
        {
            Entidades.MpCobro.FormaCredito => "credit_card",
            Entidades.MpCobro.FormaQr => "qr",
            _ => "debit_card"
        };
    }
}
