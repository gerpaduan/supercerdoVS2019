using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Xunit;

namespace NegocioTests
{
    // Reglas de "Eliminar usuario" (docs/DECISIONS.md, 2026-12-30) sin base de datos. El SQL se prueba aparte contra Postgres local.
    public class EliminarUsuarioTests
    {
        private const int IdEmpresa = 1;

        private sealed class RepositorioFalso : Contratos.IEliminacionUsuarioRepository
        {
            public RevisionEliminarUsuario Revision = new RevisionEliminarUsuario();
            public bool ResultadoEliminar = true;
            public int Revisiones;
            public readonly List<int> Eliminados = new List<int>();
            public LoginUbicacionLog Constancia;

            public RevisionEliminarUsuario Revisar(int idUsuario) { Revisiones++; return Revision; }

            public bool Eliminar(int idUsuario, LoginUbicacionLog constancia)
            {
                Eliminados.Add(idUsuario);
                Constancia = constancia;
                return ResultadoEliminar;
            }
        }

        private static Usuario Objetivo(int id = 50, string user = "cdiaz", int idEmpresa = IdEmpresa, bool admin = false) =>
            new Usuario { Id = id, Nombre = "Carla Díaz", User = user, IdEmpresa = idEmpresa, Admin = admin };

        private static Usuario Administrador(bool admin = true) =>
            new Usuario { Id = 7, Nombre = "Ana Torres", User = "atorres", IdEmpresa = IdEmpresa, IdSucursal = 3, Admin = admin };

        private static RegistrosDeUsuario Fila(string tabla, long cantidad) => new RegistrosDeUsuario { Descripcion = tabla, Cantidad = cantidad };

        [Fact]
        public void SinRegistros_SePuedeYSeElimina()
        {
            var repo = new RepositorioFalso();
            var negocio = new Negocio.EliminacionUsuario(repo);

            Assert.Equal(RevisionEliminarUsuario.EstadoPuede, negocio.Revisar(Objetivo(), Administrador()).Estado);
            Assert.Equal("", negocio.Eliminar(Objetivo(), Administrador(), "10.0.0.1"));
            Assert.Equal(new[] { 50 }, repo.Eliminados);
        }

        // Queda a nombre del administrador: el eliminado ya no existe y su nombre no se podria recuperar.
        [Fact]
        public void LaConstancia_DiceQuienEliminoAQuien()
        {
            var repo = new RepositorioFalso();
            new Negocio.EliminacionUsuario(repo).Eliminar(Objetivo(), Administrador(), "10.0.0.1");

            Assert.Equal(7, repo.Constancia.IdUsuario);
            Assert.Equal(3, repo.Constancia.IdSucursal);
            Assert.Equal("Eliminó al usuario Carla Díaz (cdiaz), n.º 50", repo.Constancia.Motivo);
            Assert.Equal("10.0.0.1", repo.Constancia.Ip);
        }

        public static IEnumerable<object[]> NoPermitidos()
        {
            yield return new object[] { null, Administrador(), "No se encontró" };
            yield return new object[] { Objetivo(), null, "Solo un administrador" };
            yield return new object[] { Objetivo(), Administrador(admin: false), "Solo un administrador" };
            yield return new object[] { Objetivo(idEmpresa: 2), Administrador(), "tu empresa" };
            yield return new object[] { Objetivo(id: 7), Administrador(), "propio usuario" };
            yield return new object[] { Objetivo(user: "Admin"), Administrador(), "reservado" };
        }

        // Ni siquiera se consulta la base: la regla corta antes, al revisar y al eliminar.
        [Theory]
        [MemberData(nameof(NoPermitidos))]
        public void QuienNoCorresponde_NoRevisaNiElimina(Usuario usuario, Usuario administrador, string motivo)
        {
            var repo = new RepositorioFalso();
            var negocio = new Negocio.EliminacionUsuario(repo);

            var revision = negocio.Revisar(usuario, administrador);
            Assert.Equal(RevisionEliminarUsuario.EstadoNoPermitido, revision.Estado);
            Assert.Contains(motivo, revision.Motivo);
            Assert.Contains(motivo, negocio.Eliminar(usuario, administrador, ""));
            Assert.Equal(0, repo.Revisiones);
            Assert.Empty(repo.Eliminados);
        }

        [Fact]
        public void Superadministrador_NoPermitido()
        {
            var repo = new RepositorioFalso { Revision = new RevisionEliminarUsuario { EsSuperAdmin = true } };
            Assert.Equal(RevisionEliminarUsuario.EstadoNoPermitido, new Negocio.EliminacionUsuario(repo).Revisar(Objetivo(), Administrador()).Estado);
        }

        [Fact]
        public void OtroAdministrador_SePuedeEliminar()
        {
            Assert.Equal(RevisionEliminarUsuario.EstadoPuede, new Negocio.EliminacionUsuario(new RepositorioFalso()).Revisar(Objetivo(admin: true), Administrador()).Estado);
        }

        // Varias tablas con el mismo texto se suman y una tabla desconocida igual impide eliminar.
        [Fact]
        public void ConRegistros_LosAgrupaYNoPierdeNinguno()
        {
            var repo = new RepositorioFalso();
            repo.Revision.Registros.AddRange(new[] { Fila("ventas", 1248), Fila("egresoscaja", 2), Fila("egresoscajahistorial", 3), Fila("tabla_nueva", 1) });

            var revision = new Negocio.EliminacionUsuario(repo).Revisar(Objetivo(), Administrador());

            Assert.Equal(RevisionEliminarUsuario.EstadoRegistros, revision.Estado);
            Assert.Equal(new[] { "Ventas:1248", "Egresos de caja:5", "Otros registros:1" }, revision.Registros.Select(r => r.Descripcion + ":" + r.Cantidad));
        }

        [Fact]
        public void ConAlgoSinGuardar_QuedaPendiente_YConRegistrosGananLosRegistros()
        {
            var repo = new RepositorioFalso();
            repo.Revision.Pendientes.Add(new BorradoresDeUsuario { Cantidad = 1, Ultimo = DateTime.Today });
            var negocio = new Negocio.EliminacionUsuario(repo);
            Assert.Equal(RevisionEliminarUsuario.EstadoPendientes, negocio.Revisar(Objetivo(), Administrador()).Estado);

            repo.Revision.Registros.Add(Fila("ventas", 1));
            Assert.Equal(RevisionEliminarUsuario.EstadoRegistros, negocio.Revisar(Objetivo(), Administrador()).Estado);
        }

        // Se cargo una venta entre que se miro y se confirmo: el repositorio no borra y se avisa.
        [Fact]
        public void SiAparecioUnRegistro_DevuelveElMotivo()
        {
            var repo = new RepositorioFalso { ResultadoEliminar = false };
            Assert.Contains("No se eliminó", new Negocio.EliminacionUsuario(repo).Eliminar(Objetivo(), Administrador(), ""));
        }
    }
}
