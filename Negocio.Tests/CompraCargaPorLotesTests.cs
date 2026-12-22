using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Runtime.Remoting;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // cargarComprasConLineas (listados "Lineas" de Compras y Stock): el camino por lotes (Postgres) y el de a una compra (SQL
    // Server) devuelven lo mismo, y los datos que se repiten (proveedor, productos) se leen una sola vez.
    public class CompraCargaPorLotesTests
    {
        // Repositorio simulado: responde solo los metodos cargados y cuenta las llamadas; cualquier otro falla. Evita escribir
        // a mano las decenas de metodos de ICorteRepository que este caso no usa.
        private sealed class RepositorioSimulado : RealProxy, IRemotingTypeInfo
        {
            private readonly Type[] _interfaces;
            private readonly Dictionary<string, Func<object[], object>> _respuestas;
            public Dictionary<string, int> Llamadas { get; } = new Dictionary<string, int>();

            public RepositorioSimulado(Dictionary<string, Func<object[], object>> respuestas, params Type[] interfaces) : base(interfaces[0])
            {
                _interfaces = interfaces;
                _respuestas = respuestas;
            }

            public string TypeName { get; set; }
            public bool CanCastTo(Type fromType, object o) => _interfaces.Contains(fromType);

            public override IMessage Invoke(IMessage msg)
            {
                var llamada = (IMethodCallMessage)msg;
                if (!_respuestas.TryGetValue(llamada.MethodName, out var responder))
                    return new ReturnMessage(new NotImplementedException(llamada.MethodName), llamada);
                Llamadas[llamada.MethodName] = Veces(llamada.MethodName) + 1;
                return new ReturnMessage(responder(llamada.Args), null, 0, llamada.LogicalCallContext, llamada);
            }

            public int Veces(string metodo) => Llamadas.TryGetValue(metodo, out int veces) ? veces : 0;
        }

        private static DataTable Tabla(string columnas, params object[][] filas)
        {
            var tabla = new DataTable();
            foreach (string columna in columnas.Split(',')) tabla.Columns.Add(columna, typeof(object));
            foreach (object[] fila in filas) tabla.Rows.Add(fila);
            return tabla;
        }

        private static DataTable Filtrar(DataTable tabla, params int[] ids)
        {
            var resultado = tabla.Clone();
            foreach (DataRow fila in tabla.Rows)
                if (ids.Contains((int)fila["idCompra"])) resultado.ImportRow(fila);
            return resultado;
        }

        private static readonly DateTime Fecha = new DateTime(2026, 11, 5, 9, 30, 0);

        // Compra 1: dos cortes. Compra 2: solo medias. Mismo proveedor. La 3 no existe.
        private static readonly DataTable Compras = Tabla(
            "idCompra,nroRemito,fechaCompra,idProveedor,tipoCompra,cantMedias,kgsMedias,enCtaCte,idSucursal,estado,observaciones,creado,actualizado,creadoPor,actualizadoPor",
            new object[] { 1, "R-1", Fecha, 18, "Cortes", DBNull.Value, DBNull.Value, false, 2, "", "", Fecha, DBNull.Value, 7, DBNull.Value },
            new object[] { 2, "R-2", Fecha, 18, "Media Res", 1, 90, true, 2, "", "", Fecha, DBNull.Value, 7, DBNull.Value });

        private static readonly DataTable Cortes = Tabla("idCompra,idCortePorCompra,idCorte,cantKg,precioKg,balanza,idSucursal,creado,creadoPor",
            new object[] { 1, 11, 100, 2.5, 1000, true, 2, DBNull.Value, 7 },
            new object[] { 1, 12, 101, 1.25, 2000, false, 2, Fecha, 7 });

        private static readonly DataTable Medias = Tabla("idCompra,idMedia,nroTropa,kgMedia,precioMedia,idSucursal",
            new object[] { 2, 21, "T-5", 90, 3000, 2 });

        private sealed class Escenario
        {
            public RepositorioSimulado Compras, Productos;
            public Negocio.Compra Sut;
        }

        private static Escenario Crear(bool conLotes)
        {
            var empresa = new EmpresaContextFake(1);
            var respuestas = conLotes
                ? new Dictionary<string, Func<object[], object>>
                {
                    ["findByIds"] = a => Filtrar(Compras, (int[])a[0]),
                    ["obtenerCortesPorCompras"] = a => Filtrar(Cortes, (int[])a[0]),
                    ["obtenerMediasPorCompras"] = a => Filtrar(Medias, (int[])a[0])
                }
                : new Dictionary<string, Func<object[], object>>
                {
                    ["findById"] = a => Filtrar(Compras, (int)a[0]),
                    ["obtenerCortesPorCompra"] = a => Filtrar(Cortes, (int)a[0]),
                    ["obtenerMediasPorCompra"] = a => Filtrar(Medias, (int)a[0])
                };
            var compras = conLotes
                ? new RepositorioSimulado(respuestas, typeof(Contratos.ICompraRepository), typeof(Contratos.ICompraLotesRepository))
                : new RepositorioSimulado(respuestas, typeof(Contratos.ICompraRepository));

            var productos = new RepositorioSimulado(new Dictionary<string, Func<object[], object>>
            {
                ["obtenerCortes"] = a => Tabla("idCorte,codigo,corte,precioKg", new object[] { 100, 5L, "Vacio", 1 }, new object[] { 101, 6L, "Asado", 2 })
            }, typeof(Contratos.ICorteRepository));

            var usuarios = new RepositorioSimulado(new Dictionary<string, Func<object[], object>>
            {
                ["obtenerUsuarios"] = a => Tabla("id,nombre,usuario,clave,email,admin,activo,colorForm,idSucursalUser,idEmpresa",
                    new object[] { 7, "Ana", "ana", "", "", false, true, "", 2, 1 }),
                ["getPermisosUsuario"] = a => new List<Entidades.PermisosUsuarios>()
            }, typeof(Contratos.IUsuarioRepository));

            // Fake que falla si se pide un proveedor no cargado.
            var personas = new FakePersonaRepository();
            personas.PersonasPorId[18] = new Entidades.Persona { IdPersona = 18, RazonSocial = "Frigorifico" };

            return new Escenario
            {
                Compras = compras,
                Productos = productos,
                Sut = new Negocio.Compra((Contratos.ICompraRepository)compras.GetTransparentProxy(), empresa,
                    corteN: new Negocio.Corte((Contratos.ICorteRepository)productos.GetTransparentProxy(), empresa),
                    sucursalN: new Negocio.Sucursal(new FakeSucursalRepository(), empresa),
                    usuarioN: new Negocio.Usuario((Contratos.IUsuarioRepository)usuarios.GetTransparentProxy(), empresa),
                    cierreCajaN: new Negocio.CierreCaja(new FakeCierreCajaRepository(), empresa),
                    personaN: new Negocio.Persona(personas, empresa),
                    ctaCteN: new Negocio.CuentaCorriente(new FakeCuentaCorrienteRepository(), empresa))
            };
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void DevuelveCadaCompraConSusLineasYOmiteLasQueNoExisten(bool conLotes)
        {
            var compras = Crear(conLotes).Sut.cargarComprasConLineas(new[] { 1, 2, 3, 2, 0 });

            Assert.Equal(new[] { 1, 2 }, compras.Keys.OrderBy(id => id));

            var conCortes = compras[1];
            Assert.Equal("Frigorifico", conCortes.Compra.Proveedor.RazonSocial);
            Assert.Equal("Ana", conCortes.Compra.CreadoPor.Nombre);
            Assert.Equal(new[] { 11, 12 }, conCortes.Cortes.Select(c => c.IdCortePorCompra));
            Assert.Equal(new[] { "Vacio", "Asado" }, conCortes.Cortes.Select(c => c.Corte.CorteDesc));
            Assert.Equal(2.5f, conCortes.Cortes[0].CantKgs);
            Assert.Equal(Fecha, conCortes.Cortes[0].Creado); // sin fecha propia toma la de la compra
            Assert.Same(conCortes.Compra, conCortes.Cortes[0].Compra);
            Assert.Empty(conCortes.Medias);

            Assert.Empty(compras[2].Cortes);
            Assert.Equal("T-5", Assert.Single(compras[2].Medias)["nroTropa"]);
        }

        [Fact]
        public void ConLotes_HaceUnaSolaConsultaDeCadaTipo()
        {
            var e = Crear(conLotes: true);
            e.Sut.cargarComprasConLineas(new[] { 1, 2 });

            Assert.All(new[] { "findByIds", "obtenerCortesPorCompras", "obtenerMediasPorCompras" }, m => Assert.Equal(1, e.Compras.Veces(m)));
            Assert.Equal(1, e.Productos.Veces("obtenerCortes"));
        }

        [Fact]
        public void SinLotes_LeeLosProductosUnaSolaVez()
        {
            var e = Crear(conLotes: false);
            e.Sut.cargarComprasConLineas(new[] { 1, 2 });

            Assert.Equal(1, e.Productos.Veces("obtenerCortes"));
        }

        [Fact]
        public void SinIds_NoConsultaNada()
        {
            var e = Crear(conLotes: true);

            Assert.Empty(e.Sut.cargarComprasConLineas(new int[0]));
            Assert.Empty(e.Compras.Llamadas);
        }
    }
}
