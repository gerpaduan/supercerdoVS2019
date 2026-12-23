using System;
using System.Collections.Generic;
using Negocio;
using Xunit;

namespace NegocioTests
{
    // Regla "modificar y eliminar pagos/cobros" (2026-12-12): el cajero solo los suyos de hoy y posteriores a la
    // apertura de su caja; admin y encargado, ademas. Ver docs/DECISIONS.md.
    public class ModificacionPagoTests
    {
        private static readonly DateTime Ahora = new DateTime(2026, 12, 12, 15, 0, 0);
        private static readonly DateTime Apertura = new DateTime(2026, 12, 12, 8, 0, 0);
        private const int Cajero = 7;
        private const int Otro = 9;

        private static Entidades.Usuario Usuario(bool admin = false, int? diasPagos = null, bool soloPropios = false,
            string formConsulta = "formPagos")
        {
            var usuario = new Entidades.Usuario { Id = Cajero, Admin = admin };
            usuario.Permisos = new List<Entidades.PermisosUsuarios>();
            if (diasPagos.HasValue)
            {
                usuario.Permisos.Add(new Entidades.PermisosUsuarios
                {
                    Formulario = new Entidades.Formulario { FormConsulta = formConsulta },
                    DiasPermitidosEditar = diasPagos.Value,
                    SoloRegistrosPropios = soloPropios
                });
            }
            return usuario;
        }

        // Por defecto = cajero sobre su propio cobro de hoy, despues de abrir la caja.
        private static bool Puede(Entidades.Usuario quien = null, int creador = Cajero, bool deSuCaja = true,
            DateTime? inicio = null, DateTime? actual = null, DateTime? nueva = null, DateTime? ahora = null)
        {
            var fecha = actual ?? Apertura.AddHours(2);
            return ModificacionPago.Puede(quien ?? Usuario(), creador, deSuCaja, inicio ?? Apertura,
                fecha, nueva ?? fecha, ahora ?? Ahora);
        }

        [Fact]
        public void CajeroSobreLoSuyoDeHoyYPosteriorALaApertura_Permite() => Assert.True(Puede());

        [Fact]
        public void PagoQueNoEsDeSuCajaAbierta_Niega() => Assert.False(Puede(creador: Otro, deSuCaja: false));

        [Fact]
        public void FechaAnteriorALaApertura_Niega() => Assert.False(Puede(actual: Apertura.AddMinutes(-1)));

        [Fact]
        public void PagoDeAyerConCajaAbiertaDesdeAyer_Niega() =>
            Assert.False(Puede(inicio: Apertura.AddDays(-1), actual: Apertura.AddDays(-1).AddHours(2)));

        [Fact]
        public void CambiarLaFechaAOtroDia_Niega() => Assert.False(Puede(nueva: Apertura.AddDays(-1).AddHours(2)));

        [Fact]
        public void CambiarLaFechaAAntesDeLaApertura_Niega() => Assert.False(Puede(nueva: Apertura.AddMinutes(-30)));

        [Fact]
        public void SinCajaAbierta_Niega() => Assert.False(ModificacionPago.Puede(
            Usuario(), Cajero, false, null, Ahora, Ahora, Ahora));

        [Fact]
        public void Admin_PermiteCualquiera() =>
            Assert.True(Puede(Usuario(admin: true), creador: Otro, deSuCaja: false, actual: Ahora.AddDays(-400)));

        [Fact]
        public void PermisoDePagosConCeroDias_NoHabilitaLoAjeno() =>
            Assert.False(Puede(Usuario(diasPagos: 0), creador: Otro, deSuCaja: false));

        [Fact]
        public void EncargadoConDias_PermiteLoAjenoDentroDeEsosDias() =>
            Assert.True(Puede(Usuario(diasPagos: 5), creador: Otro, deSuCaja: false, actual: Ahora.AddDays(-5)));

        [Fact]
        public void EncargadoConDias_FueraDeEsosDias_Niega() =>
            Assert.False(Puede(Usuario(diasPagos: 5), creador: Otro, deSuCaja: false, actual: Ahora.AddDays(-6)));

        [Fact]
        public void EncargadoSoloRegistrosPropios_NoPermiteLoAjeno() =>
            Assert.False(Puede(Usuario(diasPagos: 5, soloPropios: true), creador: Otro, deSuCaja: false));

        [Fact]
        public void PermisoDelPosNoCuentaComoEncargado() =>
            Assert.False(Puede(Usuario(diasPagos: 5, formConsulta: "formCtaCtePersona"), creador: Otro, deSuCaja: false));

        // ----- Regla nueva (2026-12-22, solo Postgres): "Cuentas corrientes: Ver y modificar" en lugar de "Pagos" -----

        private static bool PuedeReglaNueva(string formConsulta, DateTime fecha, bool deSuCaja = false)
        {
            var usuario = Usuario(diasPagos: 5, formConsulta: formConsulta);
            usuario.Permisos[0].DiasPermitidosVer = 30; // "Ver y modificar" exige las dos partes
            return ModificacionPago.Puede(usuario, Otro, deSuCaja, Apertura, fecha, fecha, Ahora, permisoCuentasCorrientes: true);
        }

        [Fact]
        public void ReglaNueva_MandaCuentasCorrientesConSusDias()
        {
            Assert.True(PuedeReglaNueva("formCtasCtes", Ahora.AddDays(-5)));
            Assert.False(PuedeReglaNueva("formCtasCtes", Ahora.AddDays(-6)));
        }

        [Fact]
        public void ReglaNueva_PagosYaNoHabilita() => Assert.False(PuedeReglaNueva("formPagos", Ahora.AddDays(-1)));

        [Fact]
        public void ReglaNueva_ElCajeroSigueConLoDeSuCajaAbierta() =>
            Assert.True(PuedeReglaNueva("formCtaCtePersona", Apertura.AddHours(1), deSuCaja: true));
    }
}
