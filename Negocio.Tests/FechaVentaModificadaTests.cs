using System;
using System.Collections.Generic;
using Entidades;
using FechaVentaModificada = Negocio.FechaVentaModificada;
using Xunit;

namespace NegocioTests
{
    // Cubre las reglas puras del cambio de fecha al modificar una venta desde el POS (2026-12-03, ver docs/DECISIONS.md
    // "Fecha al modificar una venta"): hasta que fecha deja ir el permiso, si el cambio saca o mete la venta en la caja
    // abierta, y el texto del aviso.
    public class FechaVentaModificadaTests
    {
        private static readonly DateTime Hoy = new DateTime(2026, 12, 3);
        private const string FormUltimaVenta = "formUltimaVenta";

        private static Usuario UsuarioCon(int id, params PermisosUsuarios[] permisos)
        {
            return new Usuario { Id = id, Permisos = new List<PermisosUsuarios>(permisos) };
        }

        private static PermisosUsuarios Permiso(string formEdicion, int diasEditar, bool soloPropios = false,
            string extra1 = "", string extra2 = "")
        {
            return new PermisosUsuarios
            {
                DiasPermitidosEditar = diasEditar,
                SoloRegistrosPropios = soloPropios,
                Formulario = new Formulario { FormEdicion = formEdicion, FormEdicionExtra1 = extra1, FormEdicionExtra2 = extra2 }
            };
        }

        // ---------- FechaMinimaPorPermiso ----------

        [Fact]
        public void ConPermiso_FechaMinimaEsHoyMenosLosDiasEditar()
        {
            var usuario = UsuarioCon(5, Permiso(FormUltimaVenta, 30));
            Assert.Equal(new DateTime(2026, 11, 3), FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
        }

        [Fact]
        public void DiasEditarCero_SoloHoy()
        {
            var usuario = UsuarioCon(5, Permiso(FormUltimaVenta, 0));
            Assert.Equal(Hoy, FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy.AddHours(15)));
        }

        [Fact]
        public void SinElPermiso_Null()
        {
            var usuario = UsuarioCon(5, Permiso("formOtraCosa", 30));
            Assert.Null(FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
        }

        [Fact]
        public void DiasEditarNegativos_NoPuedeEditar_Null()
        {
            var usuario = UsuarioCon(5, Permiso(FormUltimaVenta, -1));
            Assert.Null(FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
        }

        [Fact]
        public void SoloPropios_RegistroDeOtro_Null_YPropio_Alcanza()
        {
            var usuario = UsuarioCon(5, Permiso(FormUltimaVenta, 10, soloPropios: true));
            Assert.Null(FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
            Assert.Equal(new DateTime(2026, 11, 23), FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 5, Hoy));
        }

        [Fact]
        public void ClaveEnExtra_SinDistinguirMayusculas()
        {
            // Misma comparacion que Usuario.tienePermiso: clave de edicion, extra 1 o extra 2, sin distinguir mayusculas.
            var usuario = UsuarioCon(5, Permiso("formAlgo", 7, extra2: "FORMULTIMAVENTA"));
            Assert.Equal(new DateTime(2026, 11, 26), FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
        }

        [Fact]
        public void VariosPermisosDelMismoFormulario_GanaElDeMasDias()
        {
            var usuario = UsuarioCon(5, Permiso(FormUltimaVenta, 3), Permiso(FormUltimaVenta, 15));
            Assert.Equal(new DateTime(2026, 11, 18), FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 99, Hoy));
        }

        [Fact]
        public void UsuarioNuloOFormularioNulo_Null()
        {
            Assert.Null(FechaVentaModificada.FechaMinimaPorPermiso(null, FormUltimaVenta, 1, Hoy));
            var usuario = UsuarioCon(5, new PermisosUsuarios { DiasPermitidosEditar = 30, Formulario = null });
            Assert.Null(FechaVentaModificada.FechaMinimaPorPermiso(usuario, FormUltimaVenta, 1, Hoy));
        }

        // ---------- CambiaDeCajaAbierta ----------

        private static readonly DateTime Apertura = new DateTime(2026, 12, 3, 8, 0, 0);

        [Fact]
        public void VentaDeLaCajaLlevadaAntesDeLaApertura_Sale()
        {
            Assert.True(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, Apertura.AddHours(2), new DateTime(2026, 11, 25, 18, 0, 0)));
        }

        [Fact]
        public void VentaAnteriorTraidaDespuesDeLaApertura_Entra()
        {
            Assert.True(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, new DateTime(2026, 11, 25, 18, 0, 0), Apertura.AddHours(1)));
        }

        [Fact]
        public void CambioDentroDeLaMismaCaja_NoCambia()
        {
            Assert.False(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, Apertura.AddHours(1), Apertura.AddHours(3)));
        }

        [Fact]
        public void CambioEntreFechasAnterioresALaApertura_NoCambia()
        {
            Assert.False(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, new DateTime(2026, 11, 20), new DateTime(2026, 11, 25)));
        }

        [Fact]
        public void JustoEnLaApertura_PerteneceALaCaja()
        {
            Assert.False(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, Apertura, Apertura.AddMinutes(5)));
            Assert.True(FechaVentaModificada.CambiaDeCajaAbierta(Apertura, Apertura, Apertura.AddMinutes(-1)));
        }

        [Fact]
        public void SinCajaAbierta_NoCambia()
        {
            Assert.False(FechaVentaModificada.CambiaDeCajaAbierta(null, Apertura, Apertura.AddDays(-5)));
        }

        // ---------- DetalleCambioFecha ----------

        [Fact]
        public void Detalle_DiceLasDosFechasYSiSale()
        {
            string detalle = FechaVentaModificada.DetalleCambioFecha(
                new DateTime(2026, 12, 3, 10, 15, 42), new DateTime(2026, 11, 25, 18, 0, 0), Apertura);
            Assert.Equal("fecha 03/12/2026 10:15 → 25/11/2026 18:00, sale de esta caja (abierta el 03/12/2026 08:00)", detalle);
        }

        [Fact]
        public void Detalle_DiceSiEntra()
        {
            string detalle = FechaVentaModificada.DetalleCambioFecha(
                new DateTime(2026, 11, 25, 18, 0, 0), new DateTime(2026, 12, 3, 9, 0, 0), Apertura);
            Assert.Contains(", entra en esta caja", detalle);
        }
    }
}
