using System.Data;
using Contratos;
using WebCore.Helpers;
using WebCore.Services;
using Xunit;

namespace WebCore.Tests
{
    // Vista "Últimos cargados" de Stock, Movimientos, Elaborados, Pagos, Egresos y Ventas (Services/UltimosCargados.cs).
    public class UltimosCargadosTests
    {
        private const int Yo = 7, Otro = 8;
        private static readonly DateTime Hoy = new DateTime(2026, 12, 22);

        // Solo responde la elección de los últimos: devuelve las filas del creador pedido (0 = todas).
        private sealed class RepositorioFalso : IRegistrosRecientesRepository
        {
            private readonly (int Id, DateTime Fecha, int Creador)[] _filas;
            public List<int> CreadoresPedidos { get; } = new();

            public RepositorioFalso(params (int Id, DateTime Fecha, int Creador)[] filas) => _filas = filas;

            public DataTable elegirUltimosCargados(TipoRegistroReciente tipo, int idSucursal, int idCreador, int cantidad)
            {
                CreadoresPedidos.Add(idCreador);
                var tabla = new DataTable();
                tabla.Columns.Add("id", typeof(int));
                tabla.Columns.Add("fecha", typeof(DateTime));
                tabla.Columns.Add("creado", typeof(DateTime));
                tabla.Columns.Add("idcreador", typeof(int));
                tabla.Columns.Add("creador", typeof(string));
                foreach (var f in _filas.Where(f => idCreador == 0 || f.Creador == idCreador))
                    tabla.Rows.Add(f.Id, f.Fecha, Hoy.AddMinutes(f.Id), f.Creador, "Usuario " + f.Creador);
                return tabla;
            }

            public DataTable obtenerStock(int[] ids, string tipoCompra) => throw new NotSupportedException();
            public DataTable obtenerMovimientos(int[] ids, string sucOrigen, string sucDestino) => throw new NotSupportedException();
            public DataTable obtenerElaborados(int[] ids, string texto) => throw new NotSupportedException();
            public DataTable obtenerPagos(int[] ids, string texto) => throw new NotSupportedException();
            public DataTable obtenerEgresos(int[] ids, int idUsuario, int idTipoEgresoCaja, string texto) => throw new NotSupportedException();
            public List<Entidades.Venta> obtenerVentas(int[] ids) => throw new NotSupportedException();
        }

        [Fact]
        public void SinLimitePorFecha_TraeTodosEnOrdenDeCarga()
        {
            var repo = new RepositorioFalso((3, Hoy, Otro), (2, Hoy.AddYears(-1), Otro), (1, Hoy, Yo));

            var ultimos = UltimosCargados.Leer(repo, TipoRegistroReciente.Stock, 0, Yo);

            Assert.Equal(new[] { 3, 2, 1 }, ultimos.Ids);
            Assert.Equal(new[] { 0 }, repo.CreadoresPedidos);
        }

        [Fact]
        public void PermisoLimitado_VeElPropioConFechaVieja_YNoElAjeno()
        {
            var repo = new RepositorioFalso((3, Hoy, Otro), (2, Hoy.AddYears(-1), Otro), (1, Hoy.AddYears(-1), Yo));

            var ultimos = UltimosCargados.Leer(repo, TipoRegistroReciente.Pago, 0, Yo, fecha => fecha >= Hoy.AddDays(-2));

            Assert.Equal(new[] { 3, 1 }, ultimos.Ids);
        }

        [Fact]
        public void RevisarFecha_SoloSiEstaAUnMesOMasDeLaCarga()
        {
            var ultimos = new UltimosCargados(new[]
            {
                new CargaRegistro(1, Hoy.AddMonths(-1), Hoy, "Ana"),
                new CargaRegistro(2, Hoy.AddDays(-20), Hoy, "Ana"),
                new CargaRegistro(3, Hoy.AddYears(-1), null, "Ana")
            });

            Assert.True(ultimos.Carga(1)!.RevisarFecha);
            Assert.False(ultimos.Carga(2)!.RevisarFecha);
            Assert.False(ultimos.Carga(3)!.RevisarFecha);
            Assert.Contains("Revisar fecha", UltimosCargados.MarcaFecha(ultimos, 1).ToString());
            Assert.Equal("", UltimosCargados.MarcaFecha(ultimos, 2).ToString());
            Assert.Equal("", UltimosCargados.MarcaFecha(null, 1).ToString());
        }

        [Fact]
        public void Ordenar_ReordenaPorCarga_YDescartaLoQueNoSeEligio()
        {
            var ultimos = new UltimosCargados(new[] { 5, 9, 2 }.Select(id => new CargaRegistro(id, Hoy, Hoy, "")));
            var tabla = new DataTable();
            tabla.Columns.Add("Id Movimiento", typeof(int));
            foreach (int id in new[] { 2, 5, 7, 9 }) tabla.Rows.Add(id);

            var ordenada = ultimos.Ordenar(tabla, "Id Movimiento");

            Assert.Equal(new[] { 5, 9, 2 }, ordenada.Rows.Cast<DataRow>().Select(f => (int)f[0]));
        }

        [Fact]
        public void SinFechaLegible_NoAvisa_LoRechazaLaValidacion()
        {
            Assert.Null(FechaSospechosaRespuesta.SiHaceFalta(default, null, null, Hoy));
        }

        // Los listados por número salen de la consulta por fecha (RegistrosRecientesPg.PorIds). Si alguien cambia el filtro de fecha
        // de un listado, tiene que fallar acá y no cuando el usuario toca el botón. Sin base: se corta al querer conectarse.
        [Fact]
        public void ConsultasPorNumero_ReconocenElFiltroDeFechaDeCadaListado()
        {
            const string sinServidor = "Host=127.0.0.1;Port=1;Username=x;Database=x;Timeout=1";
            var personas = new DatosPostgres.PersonaPg(sinServidor, 1);
            var repositorio = new DatosPostgres.RegistrosRecientesPg(sinServidor, 1, new DatosPostgres.VentaPg(
                sinServidor, 1, personas, new DatosPostgres.SucursalPg(sinServidor, 1), new DatosPostgres.CortePg(sinServidor, 1, personas)));
            int[] ids = { 1 };

            foreach (Action consulta in new Action[]
            {
                () => repositorio.obtenerStock(ids, ""),
                () => repositorio.obtenerMovimientos(ids, "", ""),
                () => repositorio.obtenerElaborados(ids, ""),
                () => repositorio.obtenerPagos(ids, ""),
                () => repositorio.obtenerEgresos(ids, -1, 0, ""),
                () => repositorio.obtenerEgresos(ids, -1, 1, ""),
                () => repositorio.obtenerVentas(ids)
            })
            {
                var error = Record.Exception(consulta);
                Assert.IsAssignableFrom<System.Data.Common.DbException>(error);
            }
        }
    }
}
