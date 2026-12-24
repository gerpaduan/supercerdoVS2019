// Campana agrupada (2026-12-24, docs/DECISIONS.md): grupo e icono de cada tipo de aviso, orden, topes y textos. Sin base.
using System.Reflection;
using Entidades;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class CampanaNotificacionesTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 24, 10, 41, 0);

        private static Notificacion Aviso(string tipo, string mensaje = "m", DateTime? fecha = null, long refId = 1, string titulo = "t", int id = 1) =>
            new Notificacion { Id = id, Tipo = tipo, Titulo = titulo, Mensaje = mensaje, RefId = refId, Creado = fecha ?? Ahora };

        private static WebCore.Models.NotificacionItemVm Item(Notificacion n) =>
            CampanaNotificaciones.Agrupar(new[] { n }, Ahora, x => "/d/" + x.Id).Single().Items.Single();

        [Theory]
        [InlineData(Notificacion.TipoPresupuestoVencido, CampanaNotificaciones.GrupoDecidir)]
        [InlineData(Notificacion.TipoCertificadoArcaPorVencer, CampanaNotificaciones.GrupoDecidir)]
        [InlineData(Notificacion.TipoPagoEliminado, CampanaNotificaciones.GrupoControlar)]
        [InlineData(Notificacion.TipoVentaDescartada, CampanaNotificaciones.GrupoControlar)]
        [InlineData(Notificacion.TipoBorradorDescartadoCompra, CampanaNotificaciones.GrupoControlar)]
        [InlineData(Notificacion.TipoVentaInterrumpida, CampanaNotificaciones.GrupoSinGuardar)]
        [InlineData(Notificacion.TipoBorradorInterrumpidoMovimiento, CampanaNotificaciones.GrupoSinGuardar)]
        [InlineData("TIPO_NUEVO", CampanaNotificaciones.GrupoControlar)]
        [InlineData(null, CampanaNotificaciones.GrupoControlar)]
        public void CadaTipo_VaASuGrupo(string tipo, string grupo) =>
            Assert.Equal(grupo, CampanaNotificaciones.Clasificar(tipo).Grupo);

        // Si se agrega un tipo a Entidades.Notificacion hay que elegirle icono: la campana generica es solo para lo desconocido.
        [Fact]
        public void TodosLosTiposConocidos_TienenIconoPropio()
        {
            var tipos = typeof(Notificacion).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(c => c.IsLiteral && c.Name.StartsWith("Tipo")).Select(c => (string)c.GetRawConstantValue()).ToList();
            Assert.NotEmpty(tipos);
            Assert.All(tipos, t => Assert.DoesNotContain(CampanaNotificaciones.Clasificar(t).Icono, new[] { "fa-bell", "fa-pencil-alt" }));
        }

        // Regresion: pagos y registros eliminados abrian la venta en curso que tuviera ese mismo numero.
        [Theory]
        [InlineData(Notificacion.TipoVentaInterrumpida, true)]
        [InlineData(Notificacion.TipoVentaDescartada, true)]
        [InlineData(Notificacion.TipoCierreCajaConVenta, true)]
        [InlineData(Notificacion.TipoPagoEliminado, false)]
        [InlineData(Notificacion.TipoPagoFechaDistinta, false)]
        [InlineData(Notificacion.TipoRegistroEliminado, false)]
        [InlineData(Notificacion.TipoCertificadoArcaPorVencer, false)]
        [InlineData("TIPO_NUEVO", false)]
        [InlineData(null, false)]
        public void SoloLosAvisosDeVentas_AbrenUnaVentaEnCurso(string tipo, bool esperado) =>
            Assert.Equal(esperado, CampanaNotificaciones.EsDeVentaEnCurso(tipo));

        [Theory]
        [InlineData(Notificacion.TipoPagoEliminado, 77L, "Finanzas/AddOrEditPago { idPago = 77 }")]
        [InlineData(Notificacion.TipoPagoFechaDistinta, 77L, "Finanzas/AddOrEditPago { idPago = 77 }")]
        [InlineData(Notificacion.TipoRegistroEliminado, 5L, "RegistrosEliminados/Detalle { id = 5 }")]
        [InlineData(Notificacion.TipoCertificadoArcaPorVencer, 20270115L, "CertificadoArca/Index { idTitular = 0 }")]
        [InlineData(Notificacion.TipoCertificadoArcaPorVencer, 3020270115L, "CertificadoArca/Index { idTitular = 3 }")]
        [InlineData(Notificacion.TipoVentaSinConexionVendedor, 9L, null)]
        public void Enlace_LlevaAlRegistroDelAviso(string tipo, long refId, string esperado)
        {
            var enlace = CampanaNotificaciones.Enlace(Aviso(tipo, refId: refId));
            Assert.Equal(esperado, enlace == null ? null : enlace.Controlador + "/" + enlace.Accion + " " + enlace.Valores);
        }

        [Fact]
        public void Agrupar_PoneLoQueSeDecidePrimero_AunqueSeaLoMasViejo()
        {
            var grupos = CampanaNotificaciones.Agrupar(new[]
            {
                Aviso(Notificacion.TipoBorradorInterrumpidoCompra), Aviso(Notificacion.TipoPagoEliminado),
                Aviso(Notificacion.TipoPresupuestoVencido, fecha: Ahora.AddDays(-20))
            }, Ahora, x => "");
            Assert.Equal(new[] { "decidir", "controlar", "sin-guardar" }, grupos.Select(g => g.Clave));
        }

        [Fact]
        public void Agrupar_RecortaLosItems_PeroCuentaTodos()
        {
            var muchos = Enumerable.Range(1, 25).Select(i => Aviso(Notificacion.TipoPagoEliminado, id: i));
            var grupo = CampanaNotificaciones.Agrupar(muchos, Ahora, x => "").Single();
            Assert.Equal(25, grupo.Total);
            Assert.Equal(Enumerable.Range(1, CampanaNotificaciones.MaximoPorGrupo), grupo.Items.Select(i => i.Id));
        }

        [Fact]
        public void Presupuesto_MuestraHaceCuantoVencio()
        {
            var item = Item(Aviso(Notificacion.TipoPresupuestoVencido, refId: 28L * 100000000L + 20261218L, titulo: "Vence el presupuesto de acosta"));
            Assert.True(item.EsPresupuesto);
            Assert.Equal("Presupuesto de acosta", item.Titulo);
            Assert.Equal("N° 28, venció hace 6 días (18/12/2026). Si no lo vas a extender, descartalo.", item.Mensaje);
            Assert.Equal("", item.FechaCorta);
            Assert.Equal("N° 28, faltan 3 días para que venza (27/12/2026)", Item(Aviso(Notificacion.TipoPresupuestoVencido, refId: 28L * 100000000L + 20261227L)).Mensaje);
            Assert.Equal("Presupuesto sin nombre", Item(Aviso(Notificacion.TipoPresupuestoVencido, titulo: "Vence el presupuesto de un cliente sin nombre")).Titulo);
        }

        [Fact]
        public void Borrador_AcortaElTexto_YSiNoLoReconoceLoDejaEntero()
        {
            var item = Item(Aviso(Notificacion.TipoBorradorInterrumpidoMovimiento, fecha: new DateTime(2026, 12, 22, 18, 24, 23),
                mensaje: "Germán dejó un formulario sin guardar (San Martín → San Lorenzo — 1 línea), última señal 22/12/2026 18:24:23."));
            Assert.Equal("Movimiento", item.Titulo);
            Assert.Equal("Germán, San Martín → San Lorenzo — 1 línea", item.Mensaje);
            Assert.Equal("Hace 2 días", item.FechaCorta);
            Assert.Equal("22/12/2026 18:24:23", item.Fecha);

            Assert.Equal("Germán", Item(Aviso(Notificacion.TipoBorradorInterrumpidoStock, "Germán dejó un formulario sin guardar, última señal 22/12/2026 18:24:23.")).Mensaje);
            Assert.Equal("Otro texto.", Item(Aviso(Notificacion.TipoBorradorInterrumpidoStock, "Otro texto.")).Mensaje);
            Assert.Equal("Ana dejó una venta sin cerrar de $ 1.500,00 (2 ítem(s))",
                Item(Aviso(Notificacion.TipoVentaInterrumpida, "Ana dejó una venta sin cerrar de $ 1.500,00 (2 ítem(s)), última señal 22/12/2026 18:24:23.")).Mensaje);
        }

        [Theory]
        [InlineData("2026-12-24T08:05:00", "08:05")]
        [InlineData("2026-12-23T23:59:00", "Ayer")]
        [InlineData("2026-11-24T10:00:00", "Hace 30 días")]
        [InlineData("2026-11-23T10:00:00", "23/11/2026")]
        public void FechaCorta_EsRelativa(string fecha, string esperado) =>
            Assert.Equal(esperado, CampanaNotificaciones.FechaCorta(DateTime.Parse(fecha, System.Globalization.CultureInfo.InvariantCulture), Ahora));

        [Theory]
        [InlineData("2026-12-27", "faltan 3 días para que venza")]
        [InlineData("2026-12-26", "faltan 2 días para que venza")]
        [InlineData("2026-12-25", "falta 1 día para que venza")]
        [InlineData("2026-12-24", "vence hoy")]
        [InlineData("2026-12-23", "venció ayer")]
        [InlineData("2026-12-07", "venció hace 17 días")]
        public void Vencimiento_ElUltimoDiaTodaviaVale(string caduca, string esperado) =>
            Assert.Equal(esperado, CampanaNotificaciones.Vencimiento(DateTime.Parse(caduca, System.Globalization.CultureInfo.InvariantCulture), Ahora));
    }
}
