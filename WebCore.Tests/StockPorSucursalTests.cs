// Que se guarda por sucursal al guardar un producto (Negocio.StockPorSucursal, docs/DECISIONS.md 2026-12-25 (j)).
using System.Collections.Generic;
using System.Linq;
using Contratos;
using Entidades;
using Xunit;

namespace WebCore.Tests
{
    public class StockPorSucursalTests
    {
        private const int SanLorenzo = 1, SanMartin = 2;

        private class Puntos : ICortePuntoStockSucursalRepository
        {
            public readonly List<string> Hecho = new List<string>();
            public void CrearParaTodasLasSucursales(int idEmpresa, int idCorte, int punto) => Hecho.Add($"todas={punto}");
            public void GuardarPuntosStockLote(int idEmpresa, int idCorte, List<(int idSucursal, int puntoStock)> valores) =>
                Hecho.AddRange(valores.Select(v => $"{v.idSucursal}={v.puntoStock}"));
            public Dictionary<int, int> FindPorSucursal(int idSucursal) => new Dictionary<int, int>();
        }

        private class Excepciones : ICorteJerarquiaSucursalRepository
        {
            public readonly Dictionary<int, (bool independiente, bool enCierreStock)> Guardadas = new Dictionary<int, (bool, bool)>();
            public int Escrituras;
            public void GuardarExcepcion(int idEmpresa, int idCorte, int idSucursal, bool independiente, bool enCierreStock) { Guardadas[idSucursal] = (independiente, enCierreStock); Escrituras++; }
            public void QuitarExcepcion(int idEmpresa, int idCorte, int idSucursal) { Guardadas.Remove(idSucursal); Escrituras++; }
            public Dictionary<int, (bool independiente, bool enCierreStock)> ListarExcepcionesPorCorte(int idEmpresa, int idCorte) => new Dictionary<int, (bool, bool)>(Guardadas);
            public Dictionary<int, (bool independiente, bool enCierreStock)> ListarExcepcionesPorSucursal(int idEmpresa, int idSucursal) => new Dictionary<int, (bool, bool)>();
        }

        private readonly Puntos _puntos = new Puntos();
        private readonly Excepciones _excepciones = new Excepciones();

        private static Corte Producto(bool propio, bool cierre, int punto = 0, bool conMaestro = true, bool presentacion = false) => new Corte
        {
            IdCorte = 54, PuntoStock = punto, Independiente = propio ? 1 : 0, EnCierreStock = cierre, Presentacion = presentacion,
            CorteMaestro = conMaestro ? new Corte { IdCorte = 10 } : null
        };

        private static StockSucursal Fila(int sucursal, bool propio, bool cierre, int punto, int? alAbrir = null) =>
            new StockSucursal { IdSucursal = sucursal, Independiente = propio, EnCierreStock = cierre, PuntoStock = punto, PuntoStockAlAbrir = alAbrir };

        private void Guardar(Corte producto, bool esAlta, params StockSucursal[] filas) =>
            new Negocio.StockPorSucursal(new Negocio.CortePuntoStockSucursal(_puntos), new Negocio.CorteJerarquiaSucursal(_excepciones)).Guardar(1, producto, esAlta, filas);

        [Fact]
        public void Alta_SinFilas_TodasConLoGeneral()
        {
            Guardar(Producto(true, true, 8), true);
            Assert.Equal(new[] { "todas=8" }, _puntos.Hecho);
            Assert.Empty(_excepciones.Guardadas);
        }

        [Fact]
        public void Alta_SoloLaSucursalDistinta()
        {
            Guardar(Producto(false, false), true, Fila(SanLorenzo, false, false, 0), Fila(SanMartin, true, true, 10));
            Assert.Equal(new[] { "todas=0", "2=10" }, _puntos.Hecho);
            Assert.Equal((true, true), Assert.Single(_excepciones.Guardadas, e => e.Key == SanMartin).Value);
            Assert.Single(_excepciones.Guardadas);
        }

        [Fact]
        public void Edicion_SinCambios_NoEscribeNada()
        {
            _excepciones.Guardadas[SanMartin] = (true, true);
            Guardar(Producto(false, false), false, Fila(SanLorenzo, false, false, 3, 3), Fila(SanMartin, true, true, 10, 10));
            Assert.Empty(_puntos.Hecho);
            Assert.Equal(0, _excepciones.Escrituras);
        }

        [Fact]
        public void Edicion_EscribeSoloElPuntoQueCambio()
        {
            Guardar(Producto(true, true, 5), false, Fila(SanLorenzo, true, true, 5, 5), Fila(SanMartin, true, true, 7, 5));
            Assert.Equal(new[] { "2=7" }, _puntos.Hecho);
        }

        // El punto no se ve cuando el stock se cuenta en el maestro: se conserva el que tenia.
        [Fact]
        public void EnElMaestro_NoTocaElPunto()
        {
            Guardar(Producto(true, true, 5), false, Fila(SanLorenzo, false, false, 99, 5));
            Assert.Empty(_puntos.Hecho);
            Assert.Equal((false, false), _excepciones.Guardadas[SanLorenzo]);
        }

        [Fact]
        public void VolverALoGeneral_BorraLaExcepcion()
        {
            _excepciones.Guardadas[SanMartin] = (true, true);
            Guardar(Producto(false, false), false, Fila(SanMartin, false, false, 0, 0));
            Assert.Empty(_excepciones.Guardadas);
        }

        // En el cierre sin llevar stock propio no se puede: se corrige antes de comparar y de guardar.
        [Fact]
        public void CierreSinStockPropio_SeCorrige()
        {
            Guardar(Producto(false, false), false, Fila(SanMartin, false, true, 0, 0));
            Assert.Empty(_excepciones.Guardadas);
        }

        [Theory]
        [InlineData(false, false)] // sin maestro
        [InlineData(true, true)]   // presentacion
        public void SinMaestroOPresentacion_NoLlevaExcepciones(bool conMaestro, bool presentacion)
        {
            _excepciones.Guardadas[SanMartin] = (true, true);
            Guardar(Producto(!conMaestro, false, 0, conMaestro, presentacion), false, Fila(SanLorenzo, true, true, 4, 0));
            Assert.Empty(_excepciones.Guardadas);
            Assert.Equal(presentacion ? new string[0] : new[] { "1=4" }, _puntos.Hecho);
        }

        [Fact]
        public void SucursalQueNoVino_ConservaSuExcepcionSiSigueDistinta()
        {
            _excepciones.Guardadas[SanLorenzo] = (true, true);
            _excepciones.Guardadas[SanMartin] = (false, false);
            Guardar(Producto(false, false), false);
            Assert.Equal(new[] { SanLorenzo }, _excepciones.Guardadas.Keys);
        }
    }
}
