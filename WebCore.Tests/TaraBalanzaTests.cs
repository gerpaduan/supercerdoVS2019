using System;
using System.Collections.Generic;
using Xunit;

namespace WebCore.Tests
{
    // Taras de balanza (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"): calculo de importe, kg real posible y
    // diferencia con el precio del servidor, y validacion de lo que manda el navegador antes de guardar.
    public class TaraBalanzaTests
    {
        // Repositorio en memoria: guarda lo ultimo que se le paso a Registrar.
        private sealed class RepoFalso : Contratos.ITaraBalanzaRepository
        {
            public Entidades.TaraBalanzaEpisodio? Guardado;
            public int Registrar(Entidades.TaraBalanzaEpisodio episodio) { Guardado = episodio; return 7; }
            public List<Entidades.TaraBalanzaEpisodio> ListarPorRango(DateTime desde, DateTime hasta) => new();
            public Entidades.TaraBalanzaEpisodio? Obtener(int id) => null;
            public List<Entidades.TaraBalanzaLinea> ListarLineasConVenta(IReadOnlyCollection<int> idsVenta) => new();
            public bool Revisar(int id, string revision, string comentario, int idUsuario) => true;
        }

        private static Entidades.TaraBalanzaEpisodio EpisodioValido() => new()
        {
            IdEpisodio = Guid.NewGuid(),
            IdSucursal = 1,
            IdOperador = 2,
            IdUsuarioSesion = 2,
            Pantalla = Entidades.TaraBalanzaEpisodio.PantallaVenta,
            // Advertencia confirmada con la barra espaciadora (reglas 2026-12-09).
            Tipo = Entidades.TaraBalanzaEpisodio.TipoTaraVencida,
            MotivoCierre = Entidades.TaraBalanzaEpisodio.MotivoConfirmada,
            Confirmacion = Entidades.TaraBalanzaEpisodio.ConfirmacionEspacio,
            TaraKg = 1.0m,
            SegundosDesdeTara = 95,
            SegundosDesdeNegativo = 3,
            SegundosDesdeFin = 0,
            Lineas = new List<Entidades.TaraBalanzaLinea>
            {
                new() { Estado = Entidades.TaraBalanzaLinea.EstadoConfirmada, CantKg = 0.1m, PrecioKg = 9000m, SegundosAtras = 20 }
            }
        };

        [Fact]
        public void CasoOriginal_SeCobran100GramosDe1100()
        {
            // Se taro 1 kg, se lo retiro y se puso uno de 1,1 kg: se cobro 0,100.
            var linea = new Entidades.TaraBalanzaLinea { CantKg = 0.1m, PrecioKg = 9000m };
            Negocio.TaraBalanza.CalcularLinea(linea, 1.0m);

            Assert.Equal(900.00m, linea.Importe);
            Assert.Equal(1.100m, linea.KgRealPosible);
            Assert.Equal(9000.00m, linea.Diferencia);
        }

        [Fact]
        public void Redondea_KgA3YPesosA2()
        {
            var linea = new Entidades.TaraBalanzaLinea { CantKg = 0.3335m, PrecioKg = 1234.567m };
            Negocio.TaraBalanza.CalcularLinea(linea, 0.5655m);

            Assert.Equal(0.334m, linea.CantKg);
            Assert.Equal(1234.57m, linea.PrecioKg);
            Assert.Equal(412.35m, linea.Importe);       // 0,334 * 1234,57 = 412,346...
            Assert.Equal(0.900m, linea.KgRealPosible);  // 0,334 + 0,566
            Assert.Equal(698.77m, linea.Diferencia);    // 0,566 * 1234,57 = 698,766...
        }

        [Fact]
        public void Registrar_SumaImportesYDiferencias()
        {
            var repo = new RepoFalso();
            var episodio = EpisodioValido();
            episodio.Lineas.Add(new Entidades.TaraBalanzaLinea { Estado = Entidades.TaraBalanzaLinea.EstadoConfirmada, CantKg = 0.5m, PrecioKg = 1000m, SegundosAtras = 60 });

            int id = new Negocio.TaraBalanza(repo).Registrar(episodio);

            Assert.Equal(7, id);
            Assert.NotNull(repo.Guardado);
            Assert.Equal(2, repo.Guardado!.CantLineas);
            Assert.Equal(900m + 500m, repo.Guardado.Importe);
            Assert.Equal(9000m + 1000m, repo.Guardado.Diferencia);
        }

        [Theory]
        [InlineData("tipo")]
        [InlineData("motivo")]
        [InlineData("pantalla")]
        [InlineData("estado")]
        [InlineData("kg")]
        [InlineData("segundos")]
        [InlineData("tara")]
        [InlineData("confirmacion")]
        [InlineData("tipoViejo")]
        [InlineData("posible")]
        [InlineData("lineasDescartada")]
        public void Registrar_RechazaDatosFueraDeRango(string campo)
        {
            var episodio = EpisodioValido();
            switch (campo)
            {
                case "tipo": episodio.Tipo = "OTRO"; break;
                case "motivo": episodio.MotivoCierre = "OTRO"; break;
                case "pantalla": episodio.Pantalla = "STOCK"; break;
                case "estado": episodio.Lineas[0].Estado = "SEGURA"; break;
                case "kg": episodio.Lineas[0].CantKg = 0m; break;
                case "segundos": episodio.SegundosDesdeNegativo = -1; break;
                case "tara": episodio.TaraKg = 5000m; break;
                case "confirmacion": episodio.Confirmacion = "TECLA"; break;
                // Los tipos y estados del 2026-12-07 solo se leen; ya no se aceptan altas nuevas.
                case "tipoViejo": episodio.Tipo = Entidades.TaraBalanzaEpisodio.TipoCruceSinCero; break;
                case "posible": episodio.Lineas[0].Estado = Entidades.TaraBalanzaLinea.EstadoPosible; break;
                // Una advertencia descartada no registro ninguna linea.
                case "lineasDescartada": episodio.MotivoCierre = Entidades.TaraBalanzaEpisodio.MotivoDescartada; break;
            }

            var repo = new RepoFalso();
            Assert.Throws<ArgumentException>(() => new Negocio.TaraBalanza(repo).Registrar(episodio));
            Assert.Null(repo.Guardado);
        }

        [Fact]
        public void Registrar_DescartadaSinLineasNoGuardaConfirmacion()
        {
            var repo = new RepoFalso();
            var episodio = EpisodioValido();
            episodio.MotivoCierre = Entidades.TaraBalanzaEpisodio.MotivoDescartada;
            episodio.Lineas.Clear();

            new Negocio.TaraBalanza(repo).Registrar(episodio);

            Assert.NotNull(repo.Guardado);
            Assert.Null(repo.Guardado!.Confirmacion);
            Assert.Equal(0, repo.Guardado.CantLineas);
        }

        [Fact]
        public void Revisar_SoloAceptaJustificadaOSospechosa()
        {
            var negocio = new Negocio.TaraBalanza(new RepoFalso());
            Assert.True(negocio.Revisar(1, "justificada", "bandeja", 2));
            Assert.True(negocio.Revisar(1, "", null!, 2)); // vuelve a "sin revisar"
            Assert.Throws<ArgumentException>(() => negocio.Revisar(1, "BORRAR", "", 2));
        }
    }
}
