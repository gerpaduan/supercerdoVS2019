// Edicion de productos en planilla (docs/DECISIONS.md 2026-12-24 (h)): permiso, controles al guardar y lectura de lo que manda la
// pantalla. Sin base.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using WebCore.Helpers;
using WebCore.Models;

namespace WebCore.Tests
{
    public class ProductosPlanillaTests
    {
        private static readonly OpcionesPlanilla Opciones = new OpcionesPlanilla
        {
            Tipos = new List<string> { "Corte", "Almacen", "Producto Generico" },
            Marcas = new HashSet<int> { 7 },
            Alicuotas = new Dictionary<int, decimal> { [4] = 10.5m, [5] = 21m }
        };

        private static List<ProductoPlanilla> Productos() => new List<ProductoPlanilla>
        {
            new ProductoPlanilla { IdCorte = 1, Codigo = 10, Nombre = "Asado", Tipo = "Corte" },
            new ProductoPlanilla { IdCorte = 2, Codigo = 20, Nombre = "Vacio", Tipo = "Corte" },
            new ProductoPlanilla { IdCorte = 3, Codigo = 30, Nombre = "Viejo", Tipo = "Corte", Habilitado = false },
            new ProductoPlanilla { IdCorte = 4, Codigo = 0, Nombre = "Media Res", Tipo = "Corte" },
            new ProductoPlanilla { IdCorte = 5, Codigo = -1, Nombre = "Ajuste", Tipo = "Otro" },
            new ProductoPlanilla { IdCorte = 6, Codigo = 999999, Nombre = "Generico", Tipo = "Producto Generico" }
        };

        private static List<ErrorPlanilla> Validar(params CambioProductoPlanilla[] cambios) => ProductosPlanilla.Validar(Productos(), cambios, Opciones);

        [Fact]
        public void LosProductosInternosNoSeEditan()
        {
            Assert.Equal(new[] { 1, 2, 3 }, Productos().Where(ProductosPlanilla.SeEdita).Select(p => p.IdCorte));
            foreach (int id in new[] { 4, 5, 6, 99 })
                Assert.Equal(id, Assert.Single(Validar(new CambioProductoPlanilla { IdCorte = id, Nombre = "Otro" })).IdCorte);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-5)]
        public void CodigoMenorAUno_NoSeGuarda(long codigo) =>
            Assert.Equal("codigo", Assert.Single(Validar(new CambioProductoPlanilla { IdCorte = 1, Codigo = codigo })).Campo);

        [Theory]
        [InlineData(20)]     // otro de la hoja
        [InlineData(30)]     // deshabilitado
        [InlineData(999999)] // interno, no se ve en la hoja
        public void CodigoRepetido_MarcaALosDos(long codigo)
        {
            var errores = Validar(new CambioProductoPlanilla { IdCorte = 1, Codigo = codigo });
            Assert.Equal(2, errores.Count);
            Assert.Contains(errores, e => e.IdCorte == 1);
            Assert.All(errores, e => Assert.Contains("repetido", e.Mensaje));
        }

        [Fact]
        public void DosProductosPuedenIntercambiarElCodigo() =>
            Assert.Empty(Validar(new CambioProductoPlanilla { IdCorte = 1, Codigo = 20 }, new CambioProductoPlanilla { IdCorte = 2, Codigo = 10 }));

        [Fact]
        public void DatosInvalidos_SeInformanTodosJuntos()
        {
            var errores = Validar(
                new CambioProductoPlanilla { IdCorte = 1, Nombre = "  ", Precio = -1, Promedio = -1, PuntoStock = -1 },
                new CambioProductoPlanilla { IdCorte = 2, Nombre = new string('a', 51), Tipo = "Inexistente", IdMarca = 8, IdAlicuotaIva = 9 });
            Assert.Equal(new[] { "nombre", "precio", "promedio", "punto" }, errores.Where(e => e.IdCorte == 1).Select(e => e.Campo));
            Assert.Equal(new[] { "nombre", "tipo", "marca", "iva" }, errores.Where(e => e.IdCorte == 2).Select(e => e.Campo));
        }

        [Fact]
        public void NadiePasaAProductoGenerico() =>
            Assert.Equal("tipo", Assert.Single(Validar(new CambioProductoPlanilla { IdCorte = 1, Tipo = "Producto Generico" })).Campo);

        [Fact]
        public void CompletaPorcentajeDeIvaYNormalizaTextos()
        {
            var cambio = new CambioProductoPlanilla { IdCorte = 1, Nombre = " Asado especial ", Tipo = "ALMACEN", IdMarca = 0, IdAlicuotaIva = 5 };
            Assert.Empty(Validar(cambio));
            Assert.Equal(("Asado especial", "Almacen", 21m), (cambio.Nombre, cambio.Tipo, cambio.AlicuotaIva));
        }

        // Donde se lleva el stock (docs/DECISIONS.md 2026-12-25 (d)). Desperdicio 1900 = presentacion de 20 unidades.
        // estaba = Stock propio y En cierre stock guardados; pide = lo que se cambia (null = no se toca); queda = lo que se manda a guardar.
        [Theory]
        // Sin maestro: siempre propio.
        [InlineData(0, 0, false, false, null, null, true, null, null)]  // venia apagado: se corrige al guardar cualquier dato
        [InlineData(0, 0, true, false, null, true, null, true, null)]   // ya estaba bien: no se toca
        [InlineData(0, 0, true, true, false, null, false, null, "indep")]
        // Con maestro: elige el usuario, y en el cierre solo si es propio.
        [InlineData(2, 5, false, false, null, null, null, null, null)]
        [InlineData(2, 5, true, true, false, null, false, false, null)] // pasa al maestro: sale del cierre
        [InlineData(2, 5, false, false, true, true, true, true, null)]
        [InlineData(2, 5, false, false, null, true, null, true, "cierre")]
        [InlineData(2, 5, false, true, null, null, null, false, null)]  // venia mal guardado: no traba y se corrige
        // Presentacion: siempre en el maestro.
        [InlineData(2, 1900, true, false, null, null, false, null, null)]
        [InlineData(2, 1900, true, true, null, null, false, false, null)]
        [InlineData(2, 1900, false, false, true, null, true, null, "indep")]
        [InlineData(2, 1900, false, false, null, true, null, true, "cierre")]
        [InlineData(2, 100, false, false, true, null, true, null, "indep")] // de 2 unidades
        public void DondeSeLlevaElStock(int idMaestro, int desperdicio, bool estabaPropio, bool estabaCierre, bool? pidePropio, bool? pideCierre,
            bool? quedaPropio, bool? quedaCierre, string? error)
        {
            var productos = new List<ProductoPlanilla> { new ProductoPlanilla { IdCorte = 1, Codigo = 10, Nombre = "Panceta", Tipo = "Corte",
                IdCorteMaestro = idMaestro, Maestro = idMaestro > 0 ? "Carré" : null, PorcentajeHueso = desperdicio, Independiente = estabaPropio, EnCierreStock = estabaCierre } };
            var cambio = new CambioProductoPlanilla { IdCorte = 1, Precio = 100, Independiente = pidePropio, EnCierreStock = pideCierre };
            var errores = ProductosPlanilla.Validar(productos, new[] { cambio }, Opciones);
            Assert.Equal(error == null ? new string[0] : new[] { error }, errores.Select(e => e.Campo));
            Assert.Equal((quedaPropio, quedaCierre), (cambio.Independiente, cambio.EnCierreStock));
        }

        [Fact]
        public void LoQueNoViene_NoSeToca()
        {
            var errores = new List<ErrorPlanilla>();
            var cambio = new CambioPlanillaVm { Id = 1, Precio = "1234.50" }.ACambio(errores);
            Assert.Empty(errores);
            Assert.Equal(1234.50m, cambio.Precio);
            Assert.Null(cambio.Codigo);
            Assert.Null(cambio.Nombre);
            Assert.Null(cambio.IdMarca);
            Assert.Null(cambio.Habilitado);
        }

        [Theory]
        [InlineData("1,50")]
        [InlineData("1.234")]
        [InlineData("-1")]
        [InlineData("1e5")]
        [InlineData("")]
        public void PrecioConOtroFormato_SeRechaza(string precio)
        {
            var errores = new List<ErrorPlanilla>();
            Assert.Null(new CambioPlanillaVm { Id = 1, Precio = precio }.ACambio(errores).Precio);
            Assert.Equal("precio", Assert.Single(errores).Campo);
        }

        [Theory]
        [InlineData("-1")]
        [InlineData("1.5")]
        [InlineData("1234567890123456")]
        [InlineData("abc")]
        public void CodigoConOtroFormato_SeRechaza(string codigo)
        {
            var errores = new List<ErrorPlanilla>();
            Assert.Null(new CambioPlanillaVm { Id = 1, Codigo = codigo }.ACambio(errores).Codigo);
            Assert.Equal("codigo", Assert.Single(errores).Campo);
        }

        [Fact]
        public void PuntoDeStockQueNoEntraEnLaBase_SeRechaza()
        {
            var errores = new List<ErrorPlanilla>();
            new CambioPlanillaVm { Id = 1, Punto = "2147483648" }.ACambio(errores);
            Assert.Equal("punto", Assert.Single(errores).Campo);
        }

        private sealed class Empresa : Utilidades.IEmpresaContext
        {
            public int IdEmpresa => 1;
        }

        private static bool PuedeEditarEnPlanilla(bool admin, params (int IdForm, string Consulta, string Edicion)[] filas) =>
            new Negocio.Usuario(new Empresa()).tienePermiso(new Entidades.Usuario
            {
                Id = 40,
                Activo = true,
                Admin = admin,
                Permisos = filas.Select(f => new PermisosUsuarios
                {
                    IdForm = f.IdForm,
                    DiasPermitidosVer = 30,
                    DiasPermitidosEditar = 30,
                    Formulario = new Formulario { IdForm = f.IdForm, FormConsulta = f.Consulta, FormEdicion = f.Edicion, FormEdicionExtra1 = "", FormEdicionExtra2 = "" }
                }).ToList()
            }, Permisos.Producto.EditarEnPlanilla, DateTime.Today, -1);

        [Fact]
        public void Permiso_SoloAdministradoresYQuienLoTiene_ProductosNoAlcanza()
        {
            Assert.True(PuedeEditarEnPlanilla(true));
            Assert.True(PuedeEditarEnPlanilla(false, (IdFormPermiso.ProductosPlanilla, "formProductosPlanilla", "")));
            Assert.False(PuedeEditarEnPlanilla(false));
            Assert.False(PuedeEditarEnPlanilla(false, (IdFormPermiso.Productos, "formCortes", "formNuevoCorte")));
        }
    }
}
