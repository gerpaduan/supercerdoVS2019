// PC que perdio los datos del POS y tiempo sin conexion en el cierre de caja (2026-12-26, Negocio.PosInstalacion). Protege
// cuando se avisa y, sobre todo, cuando NO: un aviso de mas acusa a un cajero que no hizo nada.
using System;
using System.Collections.Generic;
using System.Linq;
using Entidades;
using Negocio;
using Xunit;

namespace WebCore.Tests
{
    public class PosInstalacionTests
    {
        private static readonly DateTime T = new DateTime(2026, 12, 26, 15, 40, 0);
        private const string Chrome = "Chrome en Windows";

        private static PosInstalacionOpciones Opciones() => new PosInstalacionOpciones { DiasMaximosPerdida = 3, HorasAusente = 24, MinutosEspera = 15 };

        private static Entidades.PosInstalacion Anterior(Action<Entidades.PosInstalacion>? cambios = null)
        {
            var p = new Entidades.PosInstalacion
            {
                Id = 1, IdSucursal = 1, NombreSucursal = "San Martín", IdDispositivoSeguro = 5, NombreDispositivo = "Caja 1", HuellaCookie = "web:a",
                Navegador = Chrome, UsadaEnPos = true, UltimoVendedor = 7, NombreUltimoVendedor = "Ana",
                PrimerContacto = T.AddDays(-30), UltimoContacto = new DateTime(2026, 12, 26, 14, 2, 0), EstadoAviso = Entidades.PosInstalacion.AvisoNinguno
            };
            cambios?.Invoke(p);
            return p;
        }

        private static Entidades.PosInstalacion Nueva(Action<Entidades.PosInstalacion>? cambios = null)
        {
            var p = new Entidades.PosInstalacion
            {
                Id = 2, IdSucursal = 1, NombreSucursal = "San Martín", HuellaCookie = "web:b", Navegador = Chrome, UsadaEnPos = true,
                PrimerContacto = T, UltimoContacto = T, EstadoAviso = Entidades.PosInstalacion.AvisoPendiente
            };
            cambios?.Invoke(p);
            return p;
        }

        private static string? Estado(Entidades.PosInstalacion nueva, Entidades.PosInstalacion anterior, DateTime ahora) =>
            Negocio.PosInstalacion.Clasificar(nueva, new[] { anterior, nueva }, ahora, Opciones()).Estado;

        // ------------------------------------------------------------------ seguro

        [Fact]
        public void MismaCookie_AvisaEnseguidaYSinEspera()
        {
            var d = Negocio.PosInstalacion.Clasificar(Nueva(n => n.HuellaCookie = "web:a"), new[] { Anterior() }, T, Opciones());
            Assert.Equal(Entidades.PosInstalacion.AvisoSegura, d.Estado);
            Assert.Equal(1, d.Anterior.Id);
            Assert.True(d.PorCookie);
        }

        [Fact]
        public void MismoDispositivo_EsperaPorSiEsOtroPerfilYDespuesAvisa()
        {
            var nueva = Nueva(n => n.IdDispositivoSeguro = 5);
            Assert.Null(Estado(nueva, Anterior(), T.AddMinutes(14)));
            Assert.Equal(Entidades.PosInstalacion.AvisoSegura, Estado(nueva, Anterior(), T.AddMinutes(15)));
        }

        [Fact]
        public void TresDiasSinContacto_AvisaJustoEnElLimiteYNoDespues()
        {
            var nueva = Nueva(n => n.HuellaCookie = "web:a");
            Assert.Equal(Entidades.PosInstalacion.AvisoSegura, Estado(nueva, Anterior(a => a.UltimoContacto = T.AddDays(-3)), T));
            Assert.Equal(Entidades.PosInstalacion.AvisoNinguno, Estado(nueva, Anterior(a => a.UltimoContacto = T.AddDays(-3).AddSeconds(-1)), T));
        }

        [Fact]
        public void NuncaSeUsoEnElPos_NoAvisa() =>
            Assert.Equal(Entidades.PosInstalacion.AvisoNinguno, Estado(Nueva(n => n.HuellaCookie = "web:a"), Anterior(a => a.UsadaEnPos = false), T));

        // ------------------------------------------------------------------ no es la misma, o sigue activa

        [Fact]
        public void LaOtraSigueActiva_NoAvisaNunca()
        {
            var otroPerfil = Nueva(n => n.IdDispositivoSeguro = 5);
            var activa = Anterior(a => a.UltimoContacto = T.AddMinutes(4));
            Assert.Null(Estado(otroPerfil, activa, T.AddMinutes(20)));
            Assert.Equal(Entidades.PosInstalacion.AvisoNinguno, Estado(otroPerfil, activa, T.AddHours(24)));
        }

        [Fact]
        public void MismoDispositivoConOtroNavegador_NoAvisa() =>
            Assert.Equal(Entidades.PosInstalacion.AvisoNinguno,
                Estado(Nueva(n => { n.IdDispositivoSeguro = 5; n.Navegador = "Edge en Windows"; }), Anterior(), T.AddHours(48)));

        [Fact]
        public void DosPcReconocidasPorSuAgente_NoSeConfunden() =>
            Assert.Equal(Entidades.PosInstalacion.AvisoNinguno,
                Estado(Nueva(n => { n.IdDispositivoSeguro = 6; n.DispositivoEsPc = true; }), Anterior(a => a.DispositivoEsPc = true), T.AddHours(24)));

        // ------------------------------------------------------------------ posible

        [Fact]
        public void SinSaberQuePcEs_EsperaUnDiaYAvisaComoPosible()
        {
            Assert.Null(Estado(Nueva(), Anterior(), T.AddHours(24).AddSeconds(-1)));
            Assert.Equal(Entidades.PosInstalacion.AvisoPosible, Estado(Nueva(), Anterior(), T.AddHours(24)));
            // La cookie se borro y se volvio a autorizar el navegador: figura como otro dispositivo, pero puede ser la misma PC.
            Assert.Equal(Entidades.PosInstalacion.AvisoPosible, Estado(Nueva(n => n.IdDispositivoSeguro = 6), Anterior(), T.AddHours(24)));
        }

        public static IEnumerable<object[]> NoEsPosible()
        {
            yield return new object[] { "otra sucursal", null!, (Action<Entidades.PosInstalacion>)(a => a.IdSucursal = 2) };
            yield return new object[] { "otro navegador", null!, (Action<Entidades.PosInstalacion>)(a => a.Navegador = "Safari en iPhone") };
            yield return new object[] { "la otra no era del POS", null!, (Action<Entidades.PosInstalacion>)(a => a.UsadaEnPos = false) };
            yield return new object[] { "hacia mas de un dia que no aparecia", null!, (Action<Entidades.PosInstalacion>)(a => a.UltimoContacto = T.AddHours(-24).AddSeconds(-1)) };
            yield return new object[] { "la otra volvio", null!, (Action<Entidades.PosInstalacion>)(a => a.UltimoContacto = T.AddHours(10)) };
            yield return new object[] { "la otra ya tuvo su aviso", null!, (Action<Entidades.PosInstalacion>)(a => a.YaReemplazada = true) };
            yield return new object[] { "la nueva no se uso en el POS", (Action<Entidades.PosInstalacion>)(n => n.UsadaEnPos = false), null! };
        }

        [Theory]
        [MemberData(nameof(NoEsPosible))]
        public void CasosQueNoSonAviso(string caso, Action<Entidades.PosInstalacion> enNueva, Action<Entidades.PosInstalacion> enAnterior)
        {
            Assert.True(Estado(Nueva(enNueva), Anterior(enAnterior), T.AddHours(24)) == Entidades.PosInstalacion.AvisoNinguno, caso);
        }

        // ------------------------------------------------------------------ registro (con repositorio simulado)

        private sealed class Repo : Contratos.IPosInstalacionRepository
        {
            public List<Entidades.PosInstalacion> Filas = new();
            public DateTime Hora = T;
            public int Deshacer, Borrados;
            public List<PosCorte> Cortes = new();
            public bool TablaDisponible() => true;
            public DateTime Ahora() => Hora;
            public int RegistrarContacto(Entidades.PosInstalacion i, out bool esNueva)
            {
                var f = Filas.FirstOrDefault(x => x.InstallId == i.InstallId);
                esNueva = f == null;
                if (f == null) { i.Id = Filas.Count + 1; i.PrimerContacto = Hora; i.EstadoAviso = Entidades.PosInstalacion.AvisoPendiente; Filas.Add(f = i); }
                f.UltimoContacto = Hora;
                return f.Id;
            }
            public int DeshacerReemplazo(int id) { Deshacer++; return 0; }
            public void GuardarCortes(int id, IReadOnlyCollection<PosCorte> cortes) => Cortes.AddRange(cortes);
            public int BorrarViejos(int dias) { Borrados = dias; return 0; }
            public List<Entidades.PosInstalacion> ListarPendientes() => Filas.Where(f => f.EstadoAviso == Entidades.PosInstalacion.AvisoPendiente).ToList();
            public List<Entidades.PosInstalacion> ListarConContactoDesde(DateTime d) => Filas.Where(f => f.UltimoContacto >= d).ToList();
            public void GuardarDecision(int id, string estado, int? reemplazada, bool porCookie) => Filas.Single(f => f.Id == id).EstadoAviso = estado;
            public List<PosCorte> ListarCortes(int v, int s, DateTime d, DateTime h) => Cortes;
            public List<PosPerdida> ListarPerdidas(int v, int s, DateTime d, DateTime h) => new();
            public List<DateTime> ListarInicioVentasSinTerminar(int v, int s, DateTime d) => new();
        }

        [Fact]
        public void BorrarLosDatosYVolver_UnSoloAvisoAunqueSeRepitaElContacto()
        {
            var repo = new Repo();
            var negocio = new Negocio.PosInstalacion(repo);
            var avisos = new List<Notificacion>();
            void Contacto(Guid codigo) => negocio.RegistrarContacto(Nueva(n => { n.InstallId = codigo; n.HuellaCookie = "web:a"; }), new List<PosCorte>(), Opciones(), 180, avisos.Add);

            Guid vieja = Guid.NewGuid(), nueva = Guid.NewGuid();
            Contacto(vieja);
            repo.Hora = T.AddMinutes(5);
            Contacto(vieja);
            Assert.Empty(avisos);

            repo.Hora = T.AddMinutes(98);
            Contacto(nueva);
            Contacto(nueva);
            negocio.EvaluarPendientes(Opciones(), avisos.Add);
            var aviso = Assert.Single(avisos);
            Assert.Equal(Notificacion.TipoPosDatosPerdidos, aviso.Tipo);
            Assert.Equal(2, aviso.RefId);
            Assert.Equal(180, repo.Borrados);
        }

        [Fact]
        public void SiFallaElAviso_SeReintentaDespues()
        {
            var repo = new Repo();
            repo.Filas.Add(Anterior());
            repo.Filas.Add(Nueva(n => n.HuellaCookie = "web:a"));
            var negocio = new Negocio.PosInstalacion(repo);
            Assert.Throws<InvalidOperationException>(() => negocio.EvaluarPendientes(Opciones(), _ => throw new InvalidOperationException()));
            Assert.Equal(1, negocio.EvaluarPendientes(Opciones(), _ => { }));
            Assert.Equal(0, negocio.EvaluarPendientes(Opciones(), _ => { }));
        }

        [Fact]
        public void DosNuevas_NoCulpanALaMismaAnterior()
        {
            var repo = new Repo { Hora = T.AddHours(24) };
            repo.Filas.Add(Anterior());
            // Las dos se siguieron usando.
            repo.Filas.Add(Nueva(n => n.UltimoContacto = T.AddHours(23)));
            repo.Filas.Add(Nueva(n => { n.Id = 3; n.HuellaCookie = "web:c"; n.UltimoContacto = T.AddHours(23); }));
            Assert.Equal(1, new Negocio.PosInstalacion(repo).EvaluarPendientes(Opciones(), _ => { }));
        }

        // ------------------------------------------------------------------ textos

        [Fact]
        public void TextoDelAvisoSeguro()
        {
            var aviso = Negocio.PosInstalacion.ArmarAviso(Nueva(), new PosInstalacionDecision { Estado = Entidades.PosInstalacion.AvisoSegura, Anterior = Anterior() });
            Assert.Equal("La PC «Caja 1» (San Martín, Chrome en Windows) perdió los datos guardados del POS sin conexión. Último contacto: 26/12/2026 14:02. " +
                "Volvió: 26/12/2026 15:40. La última persona que la usó en el POS fue Ana. Si en ese rato se vendió sin conexión, esas ventas no quedaron registradas.", aviso.Mensaje);
        }

        [Fact]
        public void TextoDelAvisoPosible_NoAfirmaQueSeaLaMismaPc()
        {
            var aviso = Negocio.PosInstalacion.ArmarAviso(Nueva(), new PosInstalacionDecision
                { Estado = Entidades.PosInstalacion.AvisoPosible, Anterior = Anterior(a => { a.NombreUltimoVendedor = null; a.NombreDispositivo = null; }) });
            Assert.Equal(Notificacion.TipoPosDatosPerdidosPosible, aviso.Tipo);
            Assert.StartsWith("En San Martín apareció una PC o navegador nuevo (Chrome en Windows)", aviso.Mensaje);
            Assert.Contains("Puede ser un cambio de PC", aviso.Mensaje);
            Assert.DoesNotContain("última persona", aviso.Mensaje);
        }

        [Theory]
        [InlineData(Notificacion.TipoPosDatosPerdidos)]
        [InlineData(Notificacion.TipoPosDatosPerdidosPosible)]
        public void LosAvisosVanAParaControlarYNoSonDeUnaVenta(string tipo)
        {
            Assert.Equal(WebCore.Helpers.CampanaNotificaciones.GrupoControlar, WebCore.Helpers.CampanaNotificaciones.Clasificar(tipo).Grupo);
            Assert.False(WebCore.Helpers.CampanaNotificaciones.EsDeVentaEnCurso(tipo));
        }

        // ------------------------------------------------------------------ cortes

        private static DateTime H(int hora, int minuto) => new DateTime(2026, 12, 26, hora, minuto, 0);
        private static PosCorte Corte(DateTime desde, DateTime hasta) => new PosCorte { IdCorte = Guid.NewGuid(), Desde = desde, Hasta = hasta };

        [Fact]
        public void UnirCortes_UneLosQueSePisanOSeTocan()
        {
            var unidos = Negocio.PosInstalacion.UnirCortes(new[]
            {
                Corte(H(18, 0), H(18, 10)), Corte(H(14, 2), H(14, 30)), Corte(H(14, 5), H(14, 20)), Corte(H(14, 31), H(15, 40)), Corte(H(15, 42), H(15, 50))
            });
            Assert.Equal(new[] { (H(14, 2), H(15, 40)), (H(15, 42), H(15, 50)), (H(18, 0), H(18, 10)) }, unidos.Select(c => (c.Desde, c.Hasta)));
        }

        [Fact]
        public void TextosCierre_CuentaLasVentasDelRato()
        {
            var ventas = new[] { H(13, 0), H(14, 1).AddSeconds(10), H(14, 2), H(14, 50), H(15, 40), H(15, 40).AddSeconds(50), H(17, 0) };
            var textos = Negocio.PosInstalacion.TextosCierre(
                new[] { Corte(H(14, 2), H(15, 40)), Corte(H(18, 0), H(18, 5)) },
                new[] { new PosPerdida { UltimoContacto = H(19, 0), Volvio = H(21, 0) } }, ventas, new[] { H(14, 10) });
            Assert.Equal(new[]
            {
                "El POS estuvo sin conexión el 26/12 de 14:02 a 15:40 (1 h 38 min). Entraron 3 ventas de ese rato y 1 quedó sin terminar.",
                "El POS estuvo sin conexión el 26/12 de 18:00 a 18:05 (5 min). No entró ninguna venta de ese rato.",
                "La PC perdió los datos guardados del POS: no hay información de lo que se haya vendido sin conexión el 26/12 de 19:00 a 21:00 (2 h)."
            }, textos);
            Assert.Equal("del 26/12 23:30 al 27/12 00:30 (1 h)", Negocio.PosInstalacion.TextoRato(H(23, 30), H(23, 30).AddHours(1)));
        }

        [Fact]
        public void CorteValido_RechazaHorasIncoherentes()
        {
            bool Valido(DateTime desde, DateTime hasta) => Negocio.PosInstalacion.CorteValido(Corte(desde, hasta), T, 60, 10, 20);
            Assert.True(Valido(T.AddMinutes(-1), T));
            Assert.False(Valido(T.AddSeconds(-59), T));
            Assert.False(Valido(T, T.AddHours(-1)));
            Assert.True(Valido(T.AddMinutes(-5), T.AddMinutes(10)));
            Assert.False(Valido(T.AddMinutes(-5), T.AddMinutes(11)));
            Assert.False(Valido(T.AddDays(-21), T.AddDays(-20)));
            Assert.False(Negocio.PosInstalacion.CorteValido(new PosCorte { Desde = T.AddHours(-1), Hasta = T }, T, 60, 10, 20));
            Assert.Null(Negocio.PosInstalacion.NormalizarCausa("<script>"));
            Assert.Equal("servidor", Negocio.PosInstalacion.NormalizarCausa("servidor"));
        }

        [Theory]
        [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36", "Chrome en Windows")]
        [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0", "Edge en Windows")]
        [InlineData("Mozilla/5.0 (Linux; Android 10; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Mobile Safari/537.36", "Chrome en Android")]
        [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.5 Mobile/15E148 Safari/604.1", "Safari en iPhone")]
        [InlineData(null, "otro navegador en otro sistema")]
        public void NavegadorUsado_Describe(string? ua, string esperado) => Assert.Equal(esperado, WebCore.Helpers.NavegadorUsado.Describir(ua));
    }
}
