using System;
using System.Collections.Generic;
using System.Data;
using Entidades;
using Xunit;

namespace NegocioTests
{
    // Negocio.Sucursal.GuardarColor (2026-12-30, docs/DECISIONS.md "Color por sucursal").
    public class SucursalColorTests
    {
        private sealed class RepoFake : Contratos.ISucursalRepository
        {
            public bool Libre = true;
            public readonly List<string> Guardados = new List<string>();
            public bool GuardarColor(int idSucursal, string color) { Guardados.Add(idSucursal + ":" + color); return Libre; }
            public DataTable obtenerSucursales() => new DataTable();
            public Sucursal findById(int id) => null;
            public List<Sucursal> findAll() => new List<Sucursal>();
            public Empresa findEmpresaById(int idEmpresa) => null;
            public Empresa findEmpresaByCuit(long cuit) => null;
            public void ActualizarDatosBasicos(Sucursal oSucursalE) { }
            public DataTable obtenerSucursalSanMartin() => new DataTable();
            public DataTable obtenerSucursalSanLorenzo() => new DataTable();
            public DataTable obtenerConexiones(bool? mostrarEnPrincipal, bool? mostrarEnStockActual) => new DataTable();
            public int getIdSucursalByConexion(string nameConnString) => 0;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ColorValido_DevuelveLoQueDiceLaBase(bool libre)
        {
            var repo = new RepoFake { Libre = libre };
            Assert.Equal(libre, new Negocio.Sucursal(repo, null).GuardarColor(2, "teal"));
            Assert.Equal(new[] { "2:teal" }, repo.Guardados);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("#ff0000")]
        [InlineData("Teal")]
        public void ColorQueNoEstaEnLaLista_NoLlegaALaBase(string color)
        {
            var repo = new RepoFake();
            Assert.Throws<ArgumentException>(() => new Negocio.Sucursal(repo, null).GuardarColor(2, color));
            Assert.Empty(repo.Guardados);
        }
    }
}
