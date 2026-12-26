// Presentacion de los avisos de la campana del topbar (2026-12-24, docs/DECISIONS.md): en que grupo va cada tipo ("Para
// decidir", "Para controlar", "Quedo sin guardar"), que icono lleva y como se acortan sus textos. Logica pura, sin base ni
// sesion; la usa NotificacionesController y la dibuja wwwroot/Scripts/app/advertencias-admin.js.
using System.Globalization;
using System.Text.RegularExpressions;
using Entidades;
using WebCore.Models;

namespace WebCore.Helpers
{
    public sealed record EnlaceAviso(string Accion, string Controlador, object Valores, string Texto);

    public static class CampanaNotificaciones
    {
        // Claves de grupo: son tambien el sufijo de las clases CSS "campana-<clave>" de custom.css.
        public const string GrupoDecidir = "decidir";
        public const string GrupoControlar = "controlar";
        public const string GrupoSinGuardar = "sin-guardar";

        // Avisos pendientes que se leen para agrupar. Si hubiera mas, el globo muestra el total real y los grupos cuentan
        // solo los mas recientes.
        public const int MaximoLeidos = 200;

        // Avisos que se mandan por grupo: el navegador muestra unos pocos y despliega el resto con "Ver mas".
        public const int MaximoPorGrupo = 20;

        private const int DiasFechaRelativa = 30;
        private const string PrefijoTituloPresupuesto = "Vence el presupuesto de ";
        private const string ClienteSinNombre = "un cliente sin nombre";

        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");

        // Orden en pantalla: primero lo que espera una respuesta.
        private static readonly (string Clave, string Titulo, string Icono)[] Grupos =
        {
            (GrupoDecidir, "Para decidir", "fa-hand-point-right"),
            (GrupoControlar, "Para controlar", "fa-search-dollar"),
            (GrupoSinGuardar, "Quedó sin guardar", "fa-pencil-alt")
        };

        // Modulo de un borrador (lo que sigue al prefijo del tipo) -> nombre corto e icono.
        private static readonly Dictionary<string, (string Nombre, string Icono)> Modulos = new(StringComparer.Ordinal)
        {
            ["COMPRA"] = ("Compra", "fa-truck"),
            ["STOCK"] = ("Stock", "fa-boxes"),
            ["MOVIMIENTO"] = ("Movimiento", "fa-exchange-alt"),
            ["EMBUTIDO_CARGA"] = ("Elaborado", "fa-drumstick-bite"),
            ["EMBUTIDO_RAPIDO"] = ("Ingreso rápido de elaborado", "fa-drumstick-bite"),
            ["PEDIDO_STOCK"] = ("Pedido de stock", "fa-clipboard-list")
        };

        // Lo que escriben BorradorGenericoPg y VentaBorradorPg al detectar un borrador interrumpido. Si el texto cambia y no
        // coincide, se muestra el mensaje entero.
        private static readonly Regex UltimaSenal = new(@", última señal \d{2}/\d{2}/\d{4} \d{2}:\d{2}:\d{2}\.$", RegexOptions.CultureInvariant);
        private static readonly Regex FormularioSinGuardar = new(@"^(?<quien>.+?) dejó un formulario sin guardar(?: \((?<resumen>.+)\))?$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

        // Grupo e icono (Font Awesome 5.15, la version que carga _Layout) de un tipo. Un tipo desconocido va a "Para
        // controlar" con la campana: que se vea, nunca que se pierda.
        public static (string Grupo, string Icono) Clasificar(string tipo)
        {
            if (Modulo(tipo, Notificacion.PrefijoBorradorGenericoInterrumpido, out var interrumpido)) return (GrupoSinGuardar, interrumpido.Icono);
            if (Modulo(tipo, Notificacion.PrefijoBorradorGenericoDescartado, out var descartado)) return (GrupoControlar, descartado.Icono);

            return tipo switch
            {
                Notificacion.TipoPresupuestoVencido => (GrupoDecidir, "fa-file-invoice-dollar"),
                Notificacion.TipoCertificadoArcaPorVencer => (GrupoDecidir, "fa-certificate"),
                Notificacion.TipoVentaInterrumpida => (GrupoSinGuardar, "fa-shopping-cart"),
                Notificacion.TipoVentaDescartada => (GrupoControlar, "fa-shopping-cart"),
                Notificacion.TipoCierreCajaConVenta => (GrupoControlar, "fa-cash-register"),
                Notificacion.TipoProductoSinAgregar => (GrupoControlar, "fa-weight"),
                Notificacion.TipoPagoEliminado => (GrupoControlar, "fa-trash-alt"),
                Notificacion.TipoRegistroEliminado => (GrupoControlar, "fa-trash-alt"),
                Notificacion.TipoPagoFechaDistinta => (GrupoControlar, "fa-calendar-alt"),
                Notificacion.TipoVentaSinConexionVendedor => (GrupoControlar, "fa-wifi"),
                Notificacion.TipoCajaSinConexionVendedor => (GrupoControlar, "fa-wifi"),
                Notificacion.TipoPosDatosPerdidos => (GrupoControlar, "fa-desktop"),
                Notificacion.TipoPosDatosPerdidosPosible => (GrupoControlar, "fa-desktop"),
                _ => (GrupoControlar, "fa-bell")
            };
        }

        // Avisos cuyo RefId es el id de una venta en curso (tabla ventaborrador): los unicos que abren ese detalle.
        public static bool EsDeVentaEnCurso(string tipo) =>
            tipo == Notificacion.TipoVentaInterrumpida || tipo == Notificacion.TipoVentaDescartada || tipo == Notificacion.TipoCierreCajaConVenta;

        // Pantalla donde se ve el registro de un aviso con detalle simple; null si no tiene. Las rutas validan sus permisos.
        public static EnlaceAviso Enlace(Notificacion n)
        {
            const long factorTitular = WebCore.Services.CertificadoArcaEstadoService.FactorTitular;
            return n.Tipo switch
            {
                // RefId = id del pago; un pago eliminado no se borra, se abre con la marca de eliminado.
                Notificacion.TipoPagoEliminado or Notificacion.TipoPagoFechaDistinta =>
                    new EnlaceAviso("AddOrEditPago", "Finanzas", new { idPago = n.RefId }, "Ver el pago"),
                // RefId = id de la auditoria, no del registro original.
                Notificacion.TipoRegistroEliminado =>
                    new EnlaceAviso("Detalle", "RegistrosEliminados", new { id = n.RefId }, "Ver el registro eliminado"),
                // Un titular no principal lleva su id en el RefId (idtitular * FactorTitular + fecha); 0 = el principal.
                Notificacion.TipoCertificadoArcaPorVencer =>
                    new EnlaceAviso("Index", "CertificadoArca", new { idTitular = n.RefId / factorTitular }, "Abrir Certificado ARCA"),
                _ => null
            };
        }

        // Arma los grupos no vacios en el orden de pantalla; dentro de cada uno respeta el orden recibido (mas reciente
        // primero). "detalleUrl" la resuelve el controlador, que es quien conoce las rutas.
        public static List<NotificacionGrupoVm> Agrupar(IEnumerable<Notificacion> pendientes, DateTime ahora, Func<Notificacion, string> detalleUrl)
        {
            var porGrupo = pendientes.ToLookup(n => Clasificar(n.Tipo).Grupo);
            return Grupos.Where(g => porGrupo.Contains(g.Clave)).Select(g => new NotificacionGrupoVm
            {
                Clave = g.Clave,
                Titulo = g.Titulo,
                Icono = g.Icono,
                Total = porGrupo[g.Clave].Count(),
                Items = porGrupo[g.Clave].Take(MaximoPorGrupo).Select(n => Item(n, ahora, detalleUrl(n))).ToList()
            }).ToList();
        }

        private static NotificacionItemVm Item(Notificacion n, DateTime ahora, string detalleUrl)
        {
            DateTime fecha = n.Actualizado ?? n.Creado;
            var item = new NotificacionItemVm
            {
                Id = n.Id,
                Tipo = n.Tipo,
                Severidad = n.Severidad,
                Icono = Clasificar(n.Tipo).Icono,
                Titulo = n.Titulo,
                Mensaje = n.Mensaje,
                Fecha = fecha.ToString("dd/MM/yyyy HH:mm:ss", CulturaAr),
                FechaCorta = FechaCorta(fecha, ahora),
                DetalleUrl = detalleUrl
            };

            // Presupuesto: importa cuanto falta o hace cuanto vencio, no cuando se genero el aviso. El refid trae numero y fecha de validez.
            if (n.Tipo == Notificacion.TipoPresupuestoVencido)
            {
                item.EsPresupuesto = true;
                item.Titulo = TituloPresupuesto(n.Titulo);
                if (Notificacion.TryDecodificarRefIdOperadorDia(n.RefId, out int idExpendio, out DateTime caducaEl))
                {
                    item.Mensaje = "N° " + idExpendio + ", " + Vencimiento(caducaEl, ahora) + " (" + caducaEl.ToString("dd/MM/yyyy", CulturaAr) + ")"
                        + (caducaEl.Date < ahora.Date ? ". Si no lo vas a extender, descartalo." : "");
                    item.FechaCorta = "";
                }
                return item;
            }

            // Sin guardar: el grupo ya dice que paso y la fecha corta reemplaza a "ultima señal".
            if (n.Tipo == Notificacion.TipoVentaInterrumpida)
                item.Mensaje = UltimaSenal.Replace(n.Mensaje ?? "", "");
            else if (Modulo(n.Tipo, Notificacion.PrefijoBorradorGenericoInterrumpido, out var modulo))
            {
                item.Titulo = modulo.Nombre;
                var partes = FormularioSinGuardar.Match(UltimaSenal.Replace(n.Mensaje ?? "", ""));
                if (partes.Success)
                    item.Mensaje = partes.Groups["quien"].Value + (partes.Groups["resumen"].Success ? ", " + partes.Groups["resumen"].Value : "");
            }
            return item;
        }

        // "10:41" si es de hoy, "Ayer", "Hace N días" hasta 30 y despues la fecha.
        public static string FechaCorta(DateTime fecha, DateTime ahora)
        {
            int dias = (ahora.Date - fecha.Date).Days;
            if (dias <= 0) return fecha.ToString("HH:mm", CulturaAr);
            if (dias == 1) return "Ayer";
            return dias <= DiasFechaRelativa ? "Hace " + dias + " días" : fecha.ToString("dd/MM/yyyy", CulturaAr);
        }

        // Se calcula al mostrar, asi cambia solo cada dia. El ultimo dia de validez todavia vale: por eso "vence hoy".
        public static string Vencimiento(DateTime caducaEl, DateTime ahora)
        {
            int dias = (ahora.Date - caducaEl.Date).Days;
            if (dias < -1) return "faltan " + -dias + " días para que venza";
            if (dias == -1) return "falta 1 día para que venza";
            return dias == 0 ? "vence hoy" : dias == 1 ? "venció ayer" : "venció hace " + dias + " días";
        }

        private static string TituloPresupuesto(string titulo)
        {
            if (titulo == null || !titulo.StartsWith(PrefijoTituloPresupuesto, StringComparison.Ordinal)) return titulo ?? "";
            string cliente = titulo.Substring(PrefijoTituloPresupuesto.Length);
            return cliente == ClienteSinNombre ? "Presupuesto sin nombre" : "Presupuesto de " + cliente;
        }

        // Un modulo nuevo que todavia no este en la tabla se muestra igual, con un icono generico.
        private static bool Modulo(string tipo, string prefijo, out (string Nombre, string Icono) modulo)
        {
            modulo = default;
            if (tipo == null || !tipo.StartsWith(prefijo, StringComparison.Ordinal)) return false;
            if (!Modulos.TryGetValue(tipo.Substring(prefijo.Length), out modulo)) modulo = ("Formulario", "fa-pencil-alt");
            return true;
        }
    }
}
