// Reglas de WebCore.Helpers.PermisosAcciones (2026-12-21): quien puede facturar, ver cheques, cuentas corrientes y empleados,
// eliminar formulas y generar el ajuste de un pesaje. Claves reales de la tabla `formularios` y el mismo
// Negocio.Usuario.tienePermiso que usan los controllers. Ademas revisa que cada accion llame a su control.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Entidades;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class PermisosAccionesTests
    {
        private sealed class Empresa : Utilidades.IEmpresaContext
        {
            public int IdEmpresa => 1;
        }

        private static readonly Negocio.Usuario N = new Negocio.Usuario(new Empresa());

        private static PermisosUsuarios Fila(string consulta, string edicion, int ver, int editar) => new PermisosUsuarios
        {
            DiasPermitidosVer = ver,
            DiasPermitidosEditar = editar,
            SoloRegistrosPropios = true,
            Formulario = new Formulario { FormConsulta = consulta, FormEdicion = edicion, FormEdicionExtra1 = "", FormEdicionExtra2 = "" }
        };

        private static Entidades.Usuario Con(params PermisosUsuarios[] filas) =>
            new Entidades.Usuario { Id = 40, Activo = true, Permisos = new List<PermisosUsuarios>(filas) };

        // Las filas tal cual estan en `formularios`.
        private static PermisosUsuarios Ventas(int ver, int editar) => Fila("formVentas", "formNuevaVenta", ver, editar);
        private static PermisosUsuarios PosCtaCte(int ver, int editar) => Fila("formCtaCtePersona", "formAddOrEditPago", ver, editar);
        private static PermisosUsuarios PosBonificar(int ver) => Fila("formBonificar", "formBonificar", ver, -1);
        private static PermisosUsuarios PosUltimasVentas(int ver, int editar) => Fila("formVentasVendedor", "formUltimaVenta", ver, editar);
        private static PermisosUsuarios Cheques(int ver, int editar) => Fila("formCheques", "formCheques", ver, editar);
        private static PermisosUsuarios CtasCtes(int ver) => Fila("formCtasCtes", "", ver, -1);
        private static PermisosUsuarios Empleados(int ver, int editar) => Fila("formEmpleados", "formNuevoEmpleado", ver, editar);
        private static PermisosUsuarios Formulas(int ver, int editar) => Fila("formFormulas", "formIngresoFormula", ver, editar);
        private static PermisosUsuarios Stock(int ver, int editar) => Fila("formStock", "formAddOrEditStock", ver, editar);

        public static IEnumerable<object[]> TodasLasReglas()
        {
            yield return new object[] { "facturar", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeFacturar(N, u)) };
            yield return new object[] { "cheques", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeVerCheques(N, u)) };
            yield return new object[] { "ctacte", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeVerCtaCtePersona(N, u)) };
            yield return new object[] { "empleados", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeVerEmpleados(N, u)) };
            yield return new object[] { "liquidaciones", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeVerLiquidaciones(N, u)) };
            yield return new object[] { "formula", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeEliminarFormula(N, u)) };
            yield return new object[] { "ajuste", (Func<Entidades.Usuario, bool>)(u => PermisosAcciones.PuedeGenerarAjustePesaje(N, u)) };
        }

        [Theory]
        [MemberData(nameof(TodasLasReglas))]
        public void AdminSiempre_SinPermisosOSinUsuarioNunca(string regla, Func<Entidades.Usuario, bool> puede)
        {
            Assert.False(string.IsNullOrEmpty(regla));
            Assert.True(puede(new Entidades.Usuario { Id = 1, Admin = true, Permisos = new List<PermisosUsuarios>() }));
            Assert.False(puede(Con()));
            Assert.False(puede(null!));
            // Filas presentes pero sin otorgar (-1), como las guarda la pantalla de permisos.
            Assert.False(puede(Con(Ventas(-1, -1), PosCtaCte(-1, -1), Cheques(-1, -1), CtasCtes(-1), Empleados(-1, -1), Formulas(-1, -1), Stock(-1, -1))));
        }

        [Fact]
        public void Facturar_AlcanzaConCualquierPermisoDelPos_SinElPermisoVentas()
        {
            // El cajero real: vende con permisos "POS - ..." y no tiene "Ventas" (que es el historial).
            Assert.True(PermisosAcciones.PuedeFacturar(N, Con(Ventas(-1, -1), PosCtaCte(14, 0))));
            Assert.True(PermisosAcciones.PuedeFacturar(N, Con(PosBonificar(0))));
            Assert.True(PermisosAcciones.PuedeFacturar(N, Con(PosUltimasVentas(0, -1))));
            Assert.True(PermisosAcciones.PuedeFacturar(N, Con(Ventas(-1, 0))));
        }

        [Fact]
        public void Facturar_NoAlcanzaConVerElHistorialNiConOtrosModulos()
        {
            Assert.False(PermisosAcciones.PuedeFacturar(N, Con(Ventas(30, -1))));
            Assert.False(PermisosAcciones.PuedeFacturar(N, Con(Stock(5, 5), Formulas(0, 0), Cheques(30, 0))));
        }

        [Fact]
        public void Cheques_ConPermisoDeCheques_OCargandoPagos_NoSoloViendoCuentas()
        {
            Assert.True(PermisosAcciones.PuedeVerCheques(N, Con(Cheques(30, -1))));
            Assert.True(PermisosAcciones.PuedeVerCheques(N, Con(Cheques(-1, 0))));
            Assert.True(PermisosAcciones.PuedeVerCheques(N, Con(PosCtaCte(-1, 0))));
            Assert.False(PermisosAcciones.PuedeVerCheques(N, Con(PosCtaCte(14, -1))));
        }

        [Fact]
        public void CuentaCorriente_ConCualquieraDeLosDosPermisosDeVer()
        {
            Assert.True(PermisosAcciones.PuedeVerCtaCtePersona(N, Con(CtasCtes(30))));
            Assert.True(PermisosAcciones.PuedeVerCtaCtePersona(N, Con(PosCtaCte(14, -1))));
            Assert.False(PermisosAcciones.PuedeVerCtaCtePersona(N, Con(PosCtaCte(-1, 0))));
        }

        [Fact]
        public void Empleados_VerOEditar_YFormulaYAjuste_ExigenEditar()
        {
            Assert.True(PermisosAcciones.PuedeVerEmpleados(N, Con(Empleados(0, -1))));
            Assert.True(PermisosAcciones.PuedeVerEmpleados(N, Con(Empleados(-1, 0))));
            Assert.False(PermisosAcciones.PuedeEliminarFormula(N, Con(Formulas(0, -1))));
            Assert.True(PermisosAcciones.PuedeEliminarFormula(N, Con(Formulas(0, 0))));
            Assert.False(PermisosAcciones.PuedeGenerarAjustePesaje(N, Con(Stock(5, -1))));
            Assert.True(PermisosAcciones.PuedeGenerarAjustePesaje(N, Con(Stock(-1, 0))));
        }

        [Fact]
        public void Liquidaciones_VerOEditar_NoAlcanzaConElPermisoDeEmpleados()
        {
            Assert.True(PermisosAcciones.PuedeVerLiquidaciones(N, Con(Fila("formLiquidaciones", "formNuevaLiquidacion", 0, -1))));
            Assert.True(PermisosAcciones.PuedeVerLiquidaciones(N, Con(Fila("formLiquidaciones", "formNuevaLiquidacion", -1, 0))));
            Assert.False(PermisosAcciones.PuedeVerLiquidaciones(N, Con(Empleados(0, 0))));
        }

        // El control tiene que ser lo primero que hace la accion: si alguien lo saca (o lo pone despues de operar), falla aca.
        [Theory]
        [InlineData("UsuariosController", "CrearDesdeAsistente", "PuedeAdministrarUsuarios(")]
        [InlineData("VentasController", "NuevaFacturaSinVenta", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "CrearVentaManualParaFactura", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "GenerarFactura", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "GenerarNotaCredito", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "LimpiarLineasVentaManual", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "CerrarVentaSinFacturar", "MotivoSinPermisoFacturar(")]
        [InlineData("VentasController", "PreviewFacturaDto", "MotivoSinPermisoFacturar(")]
        [InlineData("FinanzasController", "GetCheques", "PuedeVerDatosDeCheques(")]
        [InlineData("FinanzasController", "GetCheque", "PuedeVerDatosDeCheques(")]
        [InlineData("FinanzasController", "BuscarChequePorNro", "PuedeVerDatosDeCheques(")]
        [InlineData("FinanzasController", "ValidarChequeParaPago", "PuedeVerDatosDeCheques(")]
        [InlineData("FinanzasController", "ExportarPdfPersona", "ValidarSalidaCtaCte(")]
        [InlineData("FinanzasController", "ExportarExcelPersona", "ValidarSalidaCtaCte(")]
        [InlineData("FinanzasController", "ObtenerDatosEmailCuentaCorriente", "ValidarSalidaCtaCte(")]
        [InlineData("FinanzasController", "EnviarCuentaCorrienteEmail", "ValidarSalidaCtaCte(")]
        [InlineData("ElaboradosController", "EliminarFormula", "PuedeEliminarFormula(")]
        [InlineData("StockController", "GenerarAjustePesaje", "PuedeGenerarAjustePesaje(")]
        [InlineData("LiquidacionesController", "Index", "PuedeVerLiquidaciones(")]
        [InlineData("EmpleadosController", "Index", "PuedeVer(")]
        [InlineData("EmpleadosController", "Vacaciones", "PuedeVer(")]
        [InlineData("EmpleadosController", "Historial", "PuedeVer(")]
        [InlineData("EmpleadosController", "BuscarPersonas", "PuedeAdministrar(")]
        [InlineData("EmpleadosController", "BuscarUsuarios", "PuedeAdministrar(")]
        public void LaAccionControlaElPermisoAntesDeOperar(string controller, string accion, string control)
        {
            string codigo = File.ReadAllText(Path.Combine(RaizRepo(), "WebCore", "Controllers", controller + ".cs"));
            var firma = Regex.Match(codigo, @"public (?:IActionResult|JsonResult) " + accion + @"\([^\r\n]*\)\s*\{");
            Assert.True(firma.Success, "No se encontró " + controller + "." + accion);

            string inicio = codigo.Substring(firma.Index + firma.Length, 900);
            int posControl = inicio.IndexOf(control, StringComparison.Ordinal);
            Assert.True(posControl >= 0, accion + " no controla el permiso.");

            // Ninguna llamada al negocio ni a la base antes del control (salvo pasarlo como argumento del propio control).
            string antes = inicio.Substring(0, posControl);
            Assert.DoesNotMatch(@"_o\w+N\.", antes);
        }

        private static string RaizRepo()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "WebCore", "Controllers"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return dir!.FullName;
        }
    }
}
