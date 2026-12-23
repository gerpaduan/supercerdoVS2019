// Rediseno de permisos del 2026-12-22 (docs/DECISIONS.md "Permisos: Cuentas corrientes, Ventas y puntos de expendio"), solo
// Postgres: Cuentas corrientes (menu) separado del POS, Ventas (menu) que modifica cualquier venta, Puntos de expendio por
// sector y el catalogo de la ficha de usuario. Prueba las reglas puras, sin base.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class PermisosRedisenoTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 22, 15, 0, 0);

        private static PermisosUsuarios Fila(string consulta, string edicion, int ver, int editar, bool propios = true) => new PermisosUsuarios
        {
            DiasPermitidosVer = ver,
            DiasPermitidosEditar = editar,
            SoloRegistrosPropios = propios,
            Formulario = new Formulario { FormConsulta = consulta, FormEdicion = edicion, FormEdicionExtra1 = "", FormEdicionExtra2 = "" }
        };

        private static Entidades.Usuario Con(params PermisosUsuarios[] filas) =>
            new Entidades.Usuario { Id = 40, Activo = true, Permisos = new List<PermisosUsuarios>(filas) };

        private static readonly Entidades.Usuario Admin = new Entidades.Usuario { Id = 1, Admin = true, Permisos = new List<PermisosUsuarios>() };

        private static PermisosUsuarios CtasCtes(int ver, int editar, bool propios = true) => Fila("formCtasCtes", "", ver, editar, propios);
        private static PermisosUsuarios PosCtaCte(int ver, int editar) => Fila("formCtaCtePersona", "formAddOrEditPago", ver, editar);
        private static PermisosUsuarios Pagos(int ver, int editar) => Fila("formPagos", "formAddOrEditPago", ver, editar);
        private static PermisosUsuarios Ventas(int ver, int editar) => Fila("formVentas", "formNuevaVenta", ver, editar);

        // ---------- Cuentas corrientes (menu) ----------

        [Fact]
        public void Menu_NoLoHabilitanElPosNiLosPermisosReemplazados()
        {
            var usuario = Con(PosCtaCte(30, 5), Pagos(30, 5));
            Assert.False(PermisoCuentasCorrientes.PuedeVer(usuario));
            Assert.False(PermisoCuentasCorrientes.PuedeModificar(usuario));
        }

        [Fact]
        public void Pos_NoLoHabilitaElMenu()
        {
            Assert.False(PermisoCuentasCorrientes.PosPuedeModificar(Con(CtasCtes(30, 30), Pagos(0, 0))));
            Assert.True(PermisoCuentasCorrientes.PosPuedeModificar(Con(PosCtaCte(30, 0))));
        }

        [Theory]
        [InlineData(30, -1, false)] // solo ver
        [InlineData(-1, 0, false)]  // "editar" suelto: no habilita nada
        [InlineData(30, 0, true)]
        public void Menu_Modificar_ExigeVerYModificar(int ver, int editar, bool esperado)
        {
            Assert.Equal(esperado, PermisoCuentasCorrientes.PuedeModificar(Con(CtasCtes(ver, editar))));
        }

        [Fact]
        public void Menu_Modificar_RespetaDiasYAlcance()
        {
            var suyos = Con(CtasCtes(30, 2));
            Assert.True(PermisoCuentasCorrientes.PuedeModificar(suyos, Ahora.AddDays(-2), 40, Ahora));
            Assert.False(PermisoCuentasCorrientes.PuedeModificar(suyos, Ahora.AddDays(-3), 40, Ahora));
            Assert.False(PermisoCuentasCorrientes.PuedeModificar(suyos, Ahora, 99, Ahora));
            Assert.True(PermisoCuentasCorrientes.PuedeModificar(Con(CtasCtes(30, 2, false)), Ahora, 99, Ahora));
            Assert.True(PermisoCuentasCorrientes.PuedeModificar(Admin, Ahora.AddYears(-5), 99, Ahora));
        }

        [Fact]
        public void Menu_FechaMinimaDeVer()
        {
            Assert.Equal(Ahora.Date.AddDays(-30), PermisoCuentasCorrientes.FechaMinimaVer(Con(CtasCtes(30, -1)), Ahora));
            Assert.Null(PermisoCuentasCorrientes.FechaMinimaVer(Admin, Ahora));
        }

        // ---------- Ventas (menu) ----------

        [Theory]
        [InlineData(30, 0, true)]
        [InlineData(30, -1, false)]
        [InlineData(-1, 0, false)] // hoy alcanza para puntos de expendio, pero no para modificar ventas
        [InlineData(-1, -1, false)]
        public void Ventas_Modificar_ExigeVerYModificar(int ver, int editar, bool esperado)
        {
            Assert.Equal(esperado, PermisoVentasMenu.PuedeModificar(Con(Ventas(ver, editar))));
        }

        [Fact]
        public void Ventas_Modificar_NoLoDaElPermisoDelPos()
        {
            Assert.False(PermisoVentasMenu.PuedeModificar(Con(Fila("formVentasVendedor", "formUltimaVenta", 0, 30))));
            Assert.False(PermisoVentasMenu.PuedeModificar(null));
            Assert.True(PermisoVentasMenu.PuedeModificar(Admin));
        }

        // ---------- Puntos de expendio por sector ----------

        [Fact]
        public void Expendio_SinPermiso_NingunSector()
        {
            Assert.False(PermisoPuntosExpendio.Tiene(Con(Fila("formPuntosExpendio", null!, -1, -1), Ventas(30, -1))));
            Assert.Empty(PermisoPuntosExpendio.Sectores(false, false, null)!);
        }

        [Fact]
        public void Expendio_ConPermiso_TodosOSoloLosElegidos()
        {
            Assert.True(PermisoPuntosExpendio.Tiene(Con(Fila("formPuntosExpendio", null!, 0, -1))));

            var todos = PermisoPuntosExpendio.Sectores(false, true, null);
            Assert.Null(todos);
            Assert.True(PermisoPuntosExpendio.Incluye(todos, "SECTOR CREADO DESPUES"));

            var elegidos = PermisoPuntosExpendio.Sectores(false, true, new[] { "Presupuesto " });
            Assert.True(PermisoPuntosExpendio.Incluye(elegidos, "PRESUPUESTO"));
            Assert.False(PermisoPuntosExpendio.Incluye(elegidos, "REMITOS"));
            Assert.False(PermisoPuntosExpendio.Incluye(elegidos, ""));
        }

        [Fact]
        public void Expendio_ListaVacia_NoSignificaTodos()
        {
            // Pasa si se elimina el unico sector que tenia marcado.
            var ninguno = PermisoPuntosExpendio.Sectores(false, true, new string[0]);
            Assert.NotNull(ninguno);
            Assert.Empty(ninguno);
        }

        [Fact]
        public void Expendio_CambiarPrecios_EsLaParteEditarDeLaFilaYNoAbreElPos()
        {
            var def = CatalogoPermisos.TodasDeMotor(true).Single(d => d.IdForm == IdFormPermiso.PuntosExpendio);
            foreach (bool cambia in new[] { true, false })
            {
                var guardada = AsistentePermisosMapper.Aplicar(7, new EstadoPermisoAsistente { Nivel = 1, CambiaPrecios = cambia }, def, null);
                guardada.Formulario = new Formulario { FormConsulta = Permisos.Venta.PuntosExpendio, FormEdicion = "", FormEdicionExtra1 = "", FormEdicionExtra2 = "" };
                var estado = AsistentePermisosMapper.EstadoDesde(guardada, def);
                Assert.Equal(cambia, estado.CambiaPrecios);
                Assert.False(estado.Personalizado);
                Assert.False(AsistentePermisosMapper.DaAccesoAlPos(new[] { (def, estado) }));

                var usuario = new Entidades.Usuario { Id = 7, Activo = true, Permisos = new System.Collections.Generic.List<PermisosUsuarios> { guardada } };
                Assert.True(PermisoPuntosExpendio.Tiene(usuario));
                Assert.Equal(cambia, PermisoPuntosExpendio.PuedeCambiarPrecios(usuario));

                // Desmarcar la casilla la quita aunque estuviera guardada; sacar el permiso tambien.
                Assert.Equal(-1, AsistentePermisosMapper.Aplicar(7, new EstadoPermisoAsistente { Nivel = 1 }, def, guardada).DiasPermitidosEditar);
                Assert.Equal(-1, AsistentePermisosMapper.Aplicar(7, new EstadoPermisoAsistente { Nivel = 0, CambiaPrecios = true }, def, guardada).DiasPermitidosEditar);
            }
            Assert.False(PermisoPuntosExpendio.PuedeCambiarPrecios(null!));
        }

        [Fact]
        public void Expendio_PorVentas_SigueConTodosAunqueTengaSectoresElegidos()
        {
            Assert.Null(PermisoPuntosExpendio.Sectores(true, true, new[] { "REMITOS" }));
        }

        // ---------- Catalogo con Postgres ----------

        private static DefinicionPermiso Pg(int idForm) => CatalogoPermisos.DeMotor(idForm, true);

        [Fact]
        public void Catalogo_SeparaVentasDelPos()
        {
            Assert.Equal(CatalogoPermisos.ModuloVentasMenu, Pg(IdFormPermiso.Ventas).Modulo);
            var pos = CatalogoPermisos.TodasDeMotor(true).Where(d => d.Modulo == CatalogoPermisos.ModuloPos).OrderBy(d => d.Orden).Select(d => d.IdForm);
            Assert.Equal(new[]
            {
                IdFormPermiso.PosCtaCtePersona, IdFormPermiso.PosBonificacion, IdFormPermiso.PosUltimasVentas,
                IdFormPermiso.PosUltimas5VentasCliente, IdFormPermiso.PuntosExpendio
            }, pos);
        }

        [Fact]
        public void Catalogo_AlPosSoloLoDanLosCuatroPermisosDelPos()
        {
            var danPos = CatalogoPermisos.TodasDeMotor(true).Where(d => d.PosConVer || d.PosConModificar).Select(d => d.IdForm).OrderBy(i => i);
            Assert.Equal(new[] { 18, 32, 33, 34 }, danPos);
        }

        [Fact]
        public void Catalogo_CuentasCorrientesReemplazaPagosYCheques()
        {
            var cuentas = Pg(IdFormPermiso.CuentasCorrientes);
            Assert.Equal(TipoPermiso.VerYModificar, cuentas.Tipo);
            Assert.True(cuentas.UsaDiasVer && cuentas.UsaDiasEditar && cuentas.UsaAlcance);
            Assert.NotEqual("", Pg(IdFormPermiso.Pagos).SinEfectoHoy);
            Assert.NotEqual("", Pg(IdFormPermiso.Cheques).SinEfectoHoy);
        }

        [Fact]
        public void Catalogo_SqlServer_QuedaComoEstaba()
        {
            var sql = CatalogoPermisos.TodasDeMotor(false);
            Assert.DoesNotContain(sql, d => d.IdForm == IdFormPermiso.PuntosExpendio);
            Assert.Equal(CatalogoPermisos.ModuloVentas, CatalogoPermisos.DeMotor(IdFormPermiso.Ventas, false).Modulo);
            Assert.Equal(TipoPermiso.SoloVer, CatalogoPermisos.DeMotor(IdFormPermiso.CuentasCorrientes, false).Tipo);
            Assert.Equal("", CatalogoPermisos.DeMotor(IdFormPermiso.Pagos, false).SinEfectoHoy);
        }

        [Fact]
        public void Catalogo_VisiblesConTextosYModuloConOrden()
        {
            foreach (var def in CatalogoPermisos.TodasDeMotor(true).Where(d => d.SinEfectoHoy == ""))
            {
                Assert.False(string.IsNullOrWhiteSpace(def.Titulo) || string.IsNullOrWhiteSpace(def.TextoVer), $"idform {def.IdForm}");
                Assert.True(def.Tipo != TipoPermiso.VerYModificar || !string.IsNullOrWhiteSpace(def.TextoModificar), $"idform {def.IdForm}");
                Assert.Contains(def.Modulo, CatalogoPermisos.OrdenModulos);
            }
        }

        [Fact]
        public void Produccion_NuncaTienePuntosDeExpendio()
        {
            Assert.True(CatalogoPermisos.EsFormularioBloqueadoParaProduccion(new Formulario { FormConsulta = Permisos.Venta.PuntosExpendio }));
        }

        // Guardar la ficha sin tocar nada no cambia lo que ya estaba guardado, tampoco en las filas que cambiaron de tipo.
        [Theory]
        [InlineData(-1, -1)]
        [InlineData(30, -1)]
        [InlineData(30, 0)]
        [InlineData(-1, 0)]
        public void Ficha_GuardarSinTocar_NoCambiaCuentasCorrientesNiVentas(int ver, int editar)
        {
            foreach (int idForm in new[] { IdFormPermiso.CuentasCorrientes, IdFormPermiso.Ventas })
            {
                var guardada = new PermisosUsuarios { IdUsuario = 5, IdForm = idForm, DiasPermitidosVer = ver, DiasPermitidosEditar = editar, SoloRegistrosPropios = true };
                var estado = AsistentePermisosMapper.EstadoDesde(guardada, Pg(idForm));
                var resultado = AsistentePermisosMapper.Aplicar(5, estado, Pg(idForm), guardada);
                Assert.Equal((ver, editar), (resultado.DiasPermitidosVer, resultado.DiasPermitidosEditar));
            }
        }

        // ---------- Detalle de una venta por su numero (2026-12-23) ----------

        private static Negocio.Usuario UsuarioN() => (Negocio.Usuario)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Negocio.Usuario));

        private static Entidades.Venta VentaDe(int idVendedor) => new Entidades.Venta
        {
            IdVenta = 1, Vendedor = new Entidades.Usuario { Id = idVendedor }, FormaPago = "Efectivo", FechaVenta = DateTime.Today.AddHours(10)
        };

        // diasEnCtaCte: hace cuantos dias se cargo en la cuenta corriente (null = no figura en ninguna).
        private static bool VeVenta(Entidades.Usuario quien, Entidades.Venta venta, int? diasEnCtaCte = null) =>
            PermisosAcciones.PuedeVerVenta(UsuarioN(), quien, venta, () => diasEnCtaCte.HasValue ? DateTime.Today.AddDays(-diasEnCtaCte.Value).AddHours(10) : (DateTime?)null, true);

        [Fact]
        public void DetalleVenta_AjenaSinPermiso_NoSeVe_YLaPropiaSi()
        {
            var cajero = Con(Fila("formVentasVendedor", "", 0, -1), Fila("formVentas", "formNuevaVenta", -1, 0));
            Assert.False(VeVenta(cajero, VentaDe(99)));
            Assert.True(VeVenta(cajero, VentaDe(40)));
            Assert.False(VeVenta(null, VentaDe(99)));
            Assert.False(VeVenta(cajero, null));
        }

        [Theory]
        [InlineData("formVentas")]
        [InlineData("formCerrarCaja")]
        [InlineData("formCierresDeCaja")]
        public void DetalleVenta_Ajena_ConVentasOCaja_SeVe(string permiso)
        {
            Assert.True(VeVenta(Con(Fila(permiso, "", 0, -1)), VentaDe(99)));
        }

        [Fact]
        public void DetalleVenta_CuentaCorriente_SeVeDentroDeSusDias()
        {
            foreach (var quien in new[] { Con(CtasCtes(30, -1)), Con(PosCtaCte(30, -1)) })
            {
                Assert.True(VeVenta(quien, VentaDe(99), 30));
                Assert.False(VeVenta(quien, VentaDe(99), 31));
                Assert.False(VeVenta(quien, VentaDe(99)));
            }
            Assert.False(VeVenta(Con(), VentaDe(99), 0));
        }

        [Fact]
        public void DetalleVenta_AdminVeTodo_YConSqlServerNoCambia()
        {
            Assert.True(VeVenta(Admin, VentaDe(99)));
            Assert.True(PermisosAcciones.PuedeVerVenta(UsuarioN(), Con(), VentaDe(99), null, false));
        }
    }
}
