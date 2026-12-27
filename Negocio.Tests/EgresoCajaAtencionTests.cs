using System;
using System.Linq;
using Entidades;
using NegocioTests.Fakes;
using Xunit;

namespace NegocioTests
{
    // Atencion, historial y eliminacion de egresos de caja (2026-12-08, ver docs/DECISIONS.md). Sin base de datos.
    public class EgresoCajaAtencionTests
    {
        private static readonly Usuario Cajero = new Usuario { Id = 5, Nombre = "Cajero" };
        private static readonly Usuario Otro = new Usuario { Id = 6, Nombre = "Otro" };
        private static readonly Usuario Admin = new Usuario { Id = 2, Nombre = "Admin", Admin = true };
        private static readonly DateTime FechaEgreso = new DateTime(2026, 12, 8, 12, 0, 45);
        private static readonly DateTime Ahora = new DateTime(2026, 12, 8, 18, 30, 0);
        private const int IdEgreso = 40;
        private const int TipoEntregas = 16;

        private static EgresoCaja Egreso(int tipo = TipoEntregas, float monto = 180000, int? idCompra = null, string tabla = null, int? idTabla = null) => new EgresoCaja
        {
            Id = IdEgreso,
            Fecha = FechaEgreso,
            IdTipoEgresoCaja = tipo,
            Descripcion = "Entrega",
            Detalle = "",
            Monto = monto,
            Sucursal = new Sucursal { IdSucursal = 1 },
            IdCompra = idCompra,
            Tabla = tabla,
            IdTabla = idTabla,
            CreadoPor = Cajero.Id
        };

        private static (Negocio.CierreCaja sut, FakeCierreCajaRepository repo) CrearSut(bool requiereAtencion = true)
        {
            var repo = new FakeCierreCajaRepository();
            repo.NombresDeTipo[TipoEntregas] = "Entregas Dinero";
            repo.Egresos[IdEgreso] = Egreso();
            if (requiereAtencion)
                repo.Atenciones[IdEgreso] = new AtencionEgresoCaja { IdEgresoCaja = IdEgreso, Requiere = true, Usuario = Cajero.Nombre };
            return (new Negocio.CierreCaja(repo, new EmpresaContextFake(1)), repo);
        }

        // ===== Que se puede eliminar =====
        [Theory]
        [InlineData(TipoEntregas, 0, null, 0, true)]
        [InlineData(19, 0, null, 0, true)]      // tipo Compra cargado a mano, sin compra vinculada
        [InlineData(19, 55, null, 0, false)]    // egreso de una compra
        [InlineData(TipoEntregas, 0, "Compras", 55, false)]
        [InlineData(100, 0, null, 0, false)]    // cuenta corriente
        [InlineData(300, 0, null, 0, false)]    // pago / cobro
        [InlineData(TipoEntregas, 0, "Pagos", 9, false)]
        [InlineData(200, 0, null, 0, false)]    // pago electronico
        [InlineData(TipoEntregas, 0, "Ventas", 9, false)]
        [InlineData(TipoEntregas, 0, "MovCtaCte", 9, false)]
        public void SoloSeEliminanEgresosPuros(int tipo, int idCompra, string tabla, int idTabla, bool eliminable)
        {
            var egreso = Egreso(tipo, idCompra: idCompra, tabla: tabla, idTabla: idTabla);

            Assert.Equal(eliminable, Negocio.EgresoCajaReglas.MotivoNoEliminable(egreso) == null);
        }

        [Fact]
        public void Eliminar_UnNoAdministrador_NoBorra()
        {
            var (sut, repo) = CrearSut();

            var resultado = sut.eliminarEgreso(IdEgreso, Cajero, Cajero, "cargado dos veces por error", "1.1.1.1");

            Assert.False(resultado.Ok);
            Assert.True(repo.Egresos.ContainsKey(IdEgreso));
            Assert.Empty(repo.Historial);
        }

        [Fact]
        public void Eliminar_SinMotivoSuficiente_NoBorra()
        {
            var (sut, repo) = CrearSut();

            Assert.False(sut.eliminarEgreso(IdEgreso, Admin, Admin, "error", "").Ok);
            Assert.True(repo.Egresos.ContainsKey(IdEgreso));
        }

        [Fact]
        public void Eliminar_EgresoPuro_BorraYDejaFotoEHistorial()
        {
            var (sut, repo) = CrearSut();
            repo.Atenciones[IdEgreso].FechaAtencion = Ahora;

            var resultado = sut.eliminarEgreso(IdEgreso, Admin, Admin, "cargado dos veces por error", "1.1.1.1");

            Assert.True(resultado.Ok, resultado.Mensaje);
            var foto = Assert.Single(repo.Eliminaciones);
            Assert.Equal(AuditoriaEliminacion.ModuloEgreso, foto.Modulo);
            Assert.Equal("Entregas Dinero", foto.TipoRegistro);
            Assert.Equal(180000, foto.Importe);
            Assert.Equal(Admin.Id, foto.IdUsuarioElimino);
            Assert.Contains("Estaba atendido", foto.Efectos);
            var linea = Assert.Single(repo.Historial);
            Assert.Equal(HistorialEgresoCaja.AccionEliminacion, linea.Accion);
            Assert.Contains("motivo: cargado dos veces", linea.Detalle);
        }

        // ===== Marcar atendido =====
        [Fact]
        public void Marcar_ConElBotonRapido_UsaAhoraYQuedaEnElHistorial()
        {
            var (sut, repo) = CrearSut();

            var resultado = sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora);

            Assert.True(resultado.Ok, resultado.Mensaje);
            Assert.Equal(Ahora, repo.Atenciones[IdEgreso].FechaAtencion);
            Assert.Equal(Otro.Id, repo.Atenciones[IdEgreso].IdUsuario);
            Assert.Equal(HistorialEgresoCaja.AccionAtendido, Assert.Single(repo.Historial).Accion);
        }

        [Theory]
        [InlineData("", "  lo retiró Juan \r\n", "lo retiró Juan", "observación: «lo retiró Juan»")]
        [InlineData("sobre azul", "sobre azul\nlo retiró Juan", "sobre azul\nlo retiró Juan", "observación: «sobre azul» → «sobre azul lo retiró Juan»")]
        [InlineData("sobre azul", null, "", "observación borrada: «sobre azul»")] // el formulario manda vacio como null
        public void MarcarYQuitar_ConLaObservacionCambiada_LaReemplazanYQuedaEnElHistorial(string detalle, string nueva, string esperado, string historial)
        {
            foreach (bool quitar in new[] { false, true })
            {
                var (sut, repo) = CrearSut();
                repo.Egresos[IdEgreso].Detalle = detalle;
                if (quitar) sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora);

                var resultado = quitar
                    ? sut.quitarEgresoAtendido(IdEgreso, Cajero, nueva, detalle)
                    : sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora, nueva, detalle);

                Assert.True(resultado.Ok, resultado.Mensaje);
                Assert.Equal(esperado, repo.Egresos[IdEgreso].Detalle);
                Assert.Contains(historial, repo.Historial.Last().Detalle);
            }
        }

        [Fact]
        public void MarcarYQuitar_ConLaObservacionCambiadaPorOtraPersona_NoGuardanNada()
        {
            var (sut, repo) = CrearSut();
            repo.Egresos[IdEgreso].Detalle = "la cambió otro";

            Assert.False(sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora, "nueva", "sobre azul").Ok);
            Assert.False(repo.Atenciones[IdEgreso].Atendido);

            // Sin tocar la observacion se puede marcar igual: no hay nada que pisar.
            Assert.True(sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora, "sobre azul", "sobre azul").Ok);
            Assert.False(sut.quitarEgresoAtendido(IdEgreso, Cajero, "nueva", "sobre azul").Ok);

            Assert.True(repo.Atenciones[IdEgreso].Atendido);
            Assert.Equal("la cambió otro", repo.Egresos[IdEgreso].Detalle);
        }

        [Fact]
        public void Quitar_SinPermiso_NoTocaLaObservacion()
        {
            var (sut, repo) = CrearSut();
            sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora);

            Assert.False(sut.quitarEgresoAtendido(IdEgreso, Otro, "nueva", "").Ok);
            Assert.Equal("", repo.Egresos[IdEgreso].Detalle);
        }

        [Fact]
        public void Observacion_QueYaSuperabaElMaximo_SePuedeCorregirPeroNoAlargar()
        {
            var (sut, repo) = CrearSut();
            string larga = new string('x', Negocio.EgresoCajaReglas.LargoMaximoObservacion + 100);
            repo.Egresos[IdEgreso].Detalle = larga;

            Assert.False(sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora, larga + "y", larga).Ok);
            Assert.True(sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora, larga.Substring(1), larga).Ok);
        }

        [Fact]
        public void Marcar_ConObservacionSinCambiosODemasiadoLarga_NoTocaElDetalle()
        {
            var (sut, repo) = CrearSut();
            repo.Egresos[IdEgreso].Detalle = "sobre azul";

            Assert.False(sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora, new string('x', Negocio.EgresoCajaReglas.LargoMaximoObservacion + 1), "sobre azul").Ok);
            Assert.False(repo.Atenciones[IdEgreso].Atendido);
            Assert.True(sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora, " sobre azul ", "sobre azul").Ok);

            Assert.Equal("sobre azul", repo.Egresos[IdEgreso].Detalle);
            Assert.DoesNotContain("observación", Assert.Single(repo.Historial).Detalle);
        }

        [Fact]
        public void Marcar_YaAtendido_NoAgregaLaObservacion()
        {
            var (sut, repo) = CrearSut();
            sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora);

            Assert.False(sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora, "tarde").Ok);
            Assert.Equal("", repo.Egresos[IdEgreso].Detalle);
        }

        [Fact]
        public void Marcar_UnEgresoQueNoRequiereAtencion_NoHaceNada()
        {
            var (sut, repo) = CrearSut(requiereAtencion: false);

            Assert.False(sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora).Ok);
            Assert.Empty(repo.Historial);
        }

        [Fact]
        public void Marcar_DosVeces_LaSegundaNoPisaALaPrimera()
        {
            var (sut, repo) = CrearSut();
            sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora);

            var segunda = sut.marcarEgresoAtendido(IdEgreso, null, Otro, Ahora);

            Assert.False(segunda.Ok);
            Assert.Equal(Cajero.Id, repo.Atenciones[IdEgreso].IdUsuario);
            Assert.Single(repo.Historial);
        }

        [Theory]
        [InlineData("2026-12-08T11:59:00", false)] // antes del egreso
        [InlineData("2026-12-08T12:00:00", true)]  // mismo minuto (el egreso tiene 45 segundos)
        [InlineData("2026-12-08T18:30:00", true)]
        [InlineData("2026-12-08T18:31:00", false)] // futura
        public void Marcar_ConFechaElegida_NiAntesDelEgresoNiFutura(string fecha, bool valida)
        {
            var (sut, _) = CrearSut();

            Assert.Equal(valida, sut.marcarEgresoAtendido(IdEgreso, DateTime.Parse(fecha), Otro, Ahora).Ok);
        }

        [Fact]
        public void CambiarOQuitar_SoloQuienMarcoOUnAdministrador()
        {
            var (sut, repo) = CrearSut();
            sut.marcarEgresoAtendido(IdEgreso, null, Cajero, Ahora);

            Assert.False(sut.quitarEgresoAtendido(IdEgreso, Otro).Ok);
            Assert.False(sut.cambiarFechaAtencionEgreso(IdEgreso, Ahora.AddHours(-1), Otro, Ahora).Ok);
            Assert.True(sut.cambiarFechaAtencionEgreso(IdEgreso, Ahora.AddHours(-1), Cajero, Ahora).Ok);
            Assert.True(sut.quitarEgresoAtendido(IdEgreso, Admin).Ok);

            Assert.False(repo.Atenciones[IdEgreso].Atendido);
            Assert.Equal(new[] { HistorialEgresoCaja.AccionAtendido, HistorialEgresoCaja.AccionFechaAtencion, HistorialEgresoCaja.AccionQuitaAtendido },
                repo.Historial.Select(h => h.Accion).ToArray());
        }

        [Fact]
        public void ModificadoDespuesDeAtendido_SoloSiCambioElMonto()
        {
            var atencion = new AtencionEgresoCaja { FechaAtencion = Ahora, MontoAtendido = 180000.55, MontoActual = 180000.55 };
            Assert.False(Negocio.EgresoCajaReglas.ModificadoDespuesDeAtendido(atencion));

            atencion.MontoActual = 170000;
            Assert.True(Negocio.EgresoCajaReglas.ModificadoDespuesDeAtendido(atencion));
        }

        [Theory]
        [InlineData(19)]
        [InlineData(100)]
        [InlineData(200)]
        [InlineData(300)]
        public void TiposReservados_NoPuedenRequerirAtencion(int tipo)
        {
            var (sut, repo) = CrearSut();

            Assert.Throws<InvalidOperationException>(() => sut.establecerAtencionTipoEgreso(tipo, true, Admin.Id));
            sut.establecerAtencionTipoEgreso(tipo, false, Admin.Id);
            Assert.Empty(repo.TiposConAtencion);
        }

        // ===== Historial de modificaciones =====
        [Fact]
        public void ModificarAMano_DejaElAntesYElDespues()
        {
            var (sut, repo) = CrearSut();
            var anterior = Egreso(monto: 8500);
            var nuevo = Egreso(monto: 9500);

            sut.modificarEgresoCajaConHistorial(anterior, nuevo, Cajero.Id, Cajero.Nombre);

            var linea = Assert.Single(repo.Historial);
            Assert.Equal(HistorialEgresoCaja.AccionModificacion, linea.Accion);
            Assert.Equal("$ 8.500 → $ 9.500", linea.Detalle);
            linea.Usuario = "Agustina";
            Assert.Equal("Agustina modificó un egreso · Entregas Dinero: $ 8.500 → $ 9.500", Negocio.EgresoCajaReglas.Texto(linea));
        }

        [Fact]
        public void GuardarSinCambios_NoAgregaHistorial()
        {
            var (sut, repo) = CrearSut();
            var nuevo = Egreso();
            nuevo.Fecha = new DateTime(2026, 12, 8, 12, 0, 0); // el formulario no manda segundos

            sut.modificarEgresoCajaConHistorial(Egreso(), nuevo, Cajero.Id, Cajero.Nombre);

            Assert.Empty(repo.Historial);
        }

        [Fact]
        public void CambioDelSistema_QuedaComoAutomatico_YElAltaNo()
        {
            var (sut, repo) = CrearSut();
            var alta = Egreso();
            alta.Id = 0;
            sut.addOrEditEgresoCaja(alta);
            Assert.Empty(repo.Historial);

            var corregido = Egreso(monto: 0);
            corregido.ActualizadoPor = Admin.Id;
            sut.addOrEditEgresoCaja(corregido);

            var linea = Assert.Single(repo.Historial);
            Assert.Equal(HistorialEgresoCaja.AccionAutomatica, linea.Accion);
            Assert.Equal(Admin.Id, linea.IdUsuario);
        }
    }
}
