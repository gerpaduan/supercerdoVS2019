// Permiso «Control de stock: ver diferencia en vivo» (docs/DECISIONS.md 2026-12-24 (c)): quien pesa no ve lo que falta o sobra
// salvo que se le otorgue; el permiso de Stock y el de los reportes no lo reemplazan.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using WebCore.Helpers;

namespace WebCore.Tests
{
    public class ControlStockPermisoTests
    {
        private sealed class Empresa : Utilidades.IEmpresaContext
        {
            public int IdEmpresa => 1;
        }

        private static bool VeDiferencia(bool admin, params (int IdForm, string Consulta, string Edicion)[] filas) =>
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
            }, Permisos.Stock.VerDiferenciaControl, DateTime.Today, -1);

        [Fact]
        public void SoloLaVenAdministradoresYQuienTieneElPermiso()
        {
            Assert.True(VeDiferencia(true));
            Assert.True(VeDiferencia(false, (IdFormPermiso.ControlStockDiferencia, "formControlStockDiferencia", "")));
            Assert.False(VeDiferencia(false));
        }

        [Fact]
        public void CargarStockOVerElReporteNoAlcanza()
        {
            Assert.False(VeDiferencia(false,
                (IdFormPermiso.Stocks, "formStock", "formAddOrEditStock"),
                (IdFormPermiso.ReporteStockRetroactivo, "Stock Retroactivo", "Stock Retroactivo")));
        }

        [Fact]
        public void SeOfreceSoloEnPostgres_JuntoAStock()
        {
            var definicion = CatalogoPermisos.TodasDeMotor(true).Single(d => d.IdForm == IdFormPermiso.ControlStockDiferencia);
            Assert.Equal(CatalogoPermisos.ModuloStock, definicion.Modulo);
            Assert.Equal(TipoPermiso.SoloVer, definicion.Tipo);
            Assert.DoesNotContain(CatalogoPermisos.TodasDeMotor(false), d => d.IdForm == IdFormPermiso.ControlStockDiferencia);
        }
    }
}
