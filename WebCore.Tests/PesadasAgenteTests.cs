// Historial de pesadas del agente de balanza (2026-12-26): que cuenta como pesada, como se guarda y a quien se entrega. Usa las
// capturas reales de la Systel (WebCore.Tests/js/fixtures), tambien leidas como una marca que no informa el peso estable.
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Carnisys.Balanza.Agent;

namespace WebCore.Tests
{
    public class PesadasAgenteTests : IDisposable
    {
        private static readonly DateTime Dia = new DateTime(2026, 12, 26, 10, 0, 0);
        private const string Sitio = "https://carnisys.com";
        private readonly string _carpeta = Path.Combine(Path.GetTempPath(), "pesadas-" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(_carpeta)) Directory.Delete(_carpeta, true);
        }

        private sealed record Lectura(long Ms, decimal Peso, bool Estable);

        // ---------------------------------------------------------------- detector

        [Theory]
        [InlineData("systel-notebook-20261212.tsv", 1)]
        [InlineData("systel-notebook-20261212b.tsv", 1)]
        [InlineData("systel-sl-20261208.tsv", 4)]
        [InlineData("systel-sm-20261211.tsv", 4)]
        [InlineData("systel-sm-20261211b.tsv", 6)]
        public void CapturasReales_DanLasPesadasDeVerdad(string archivo, int esperadas)
        {
            Assert.Equal(esperadas, Detectar(Captura(archivo), informaEstable: true).Count);
        }

        // La misma mercaderia leida por una marca que no dice si el peso esta estable, y mas lento: la regla no depende de la marca.
        [Theory]
        [InlineData(0)]
        [InlineData(300)]
        [InlineData(800)]
        public void SinDatoDeEstable_YAOtraVelocidad_DanLasMismas(int cadaMs)
        {
            int total = 0;
            foreach (string archivo in Directory.GetFiles(CarpetaCapturas(), "systel-*.tsv"))
            {
                long ultima = -100000;
                var lecturas = Captura(Path.GetFileName(archivo)).Where(l =>
                {
                    if (l.Ms - ultima < cadaMs - 15) return false;
                    ultima = l.Ms;
                    return true;
                }).ToList();
                total += Detectar(lecturas, informaEstable: false).Count;
            }
            Assert.InRange(total, 16, 17);
        }

        [Fact]
        public void UnPesoQuePasaSinQuedarseQuieto_NoEsPesada()
        {
            var lecturas = Enumerable.Range(0, 30).Select(i => new Lectura(i * 110, 0.1m * i, true)).Append(new Lectura(3500, 0m, true));
            Assert.Empty(Detectar(lecturas, true));
        }

        [Fact]
        public void MenosDe20Gramos_EsElPlatoVacio()
        {
            Assert.Empty(Detectar(Quieto(0, 2000, 0.015m).Append(new Lectura(2100, 0m, true)), true));
        }

        [Fact]
        public void DosProductosSinVolverACero_SonUnaPesadaConDosPesos()
        {
            var pesadas = Detectar(Quieto(0, 1000, 1.670m).Concat(Quieto(1100, 1000, 1.115m)).Append(new Lectura(2300, 0m, true)), true);
            var pesada = Assert.Single(pesadas);
            Assert.Equal(new[] { 1.670m, 1.115m }, pesada.Tramos);
            Assert.Equal(1.670m, pesada.Peso);
        }

        [Fact]
        public void ElMismoPesoDespuesDeMoverse_NoSeRepite()
        {
            var lecturas = Quieto(0, 800, 0.5m).Append(new Lectura(900, 0.7m, false)).Concat(Quieto(1000, 800, 0.5m)).Append(new Lectura(1900, 0m, true));
            Assert.Equal(new[] { 0.5m }, Assert.Single(Detectar(lecturas, true)).Tramos);
        }

        [Fact]
        public void LaTara_CierraLaPesada_YLoQueSigueEsOtra()
        {
            var lecturas = Quieto(0, 800, 0.2m).Concat(Quieto(900, 500, 0m)).Concat(Quieto(1500, 800, 1.3m)).Append(new Lectura(2400, -0.2m, true));
            Assert.Equal(new[] { 0.2m, 1.3m }, Detectar(lecturas, true).Select(p => p.Peso));
        }

        [Fact]
        public void BalanzaDesenchufada_CierraLaPesadaPasadoUnMinuto()
        {
            var detector = new DetectorPesadas();
            foreach (var l in Quieto(0, 800, 2m)) detector.Procesar(true, l.Peso, true, true, l.Ms, Dia);
            Assert.Null(detector.Procesar(false, 0m, false, true, 30000, Dia));
            Assert.NotNull(detector.Actual);
            Assert.Equal(2m, detector.Procesar(false, 0m, false, true, 70000, Dia)!.Terminada.Peso);
            Assert.Null(detector.Actual);
        }

        [Fact]
        public void AlgoSiempreApoyado_NoPierdePesos()
        {
            // Un objeto de 25 g que nunca se saca y 100 productos encima: todos los pesos quedan, repartidos en varias pesadas.
            var lecturas = new List<Lectura>();
            for (int i = 0; i < 100; i++)
            {
                lecturas.AddRange(Quieto(i * 2000, 800, 0.025m));
                lecturas.AddRange(Quieto(i * 2000 + 900, 800, 1m + i / 100m));
            }
            lecturas.Add(new Lectura(300000, 0m, true));
            var pesadas = Detectar(lecturas, true);
            Assert.True(pesadas.Count > 1);
            Assert.Equal(100, pesadas.SelectMany(p => p.Tramos).Count(t => t >= 1m));
            Assert.All(pesadas, p => Assert.True(p.Tramos.Count <= DetectorPesadas.TramosMaximos));
        }

        // ---------------------------------------------------------------- registrador e historial

        [Fact]
        public void GuardaQuienPantallaYProducto_YSeEntregaUnaSolaVez()
        {
            using (var registrador = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia))
            {
                Pesar(registrador, 0, 2.085m, Contexto("9.2.31", "ventas", 16));
                Pesar(registrador, 5000, 0.700m, Contexto("9.2.31", "ventas", 0));
                var pendientes = Esperar(registrador, Sitio + "|9", 2);

                Assert.Equal(new[] { 2.085m, 0.700m }, pendientes.Select(p => p.Peso));
                Assert.Equal(new long[] { 1, 2 }, pendientes.Select(p => p.Numero));
                Assert.Equal(new long[] { 16 }, pendientes[0].Productos);
                Assert.Empty(pendientes[1].Productos);
                Assert.Equal((31, 2, "ventas"), (pendientes[0].IdUsuario, pendientes[0].IdSucursal, pendientes[0].Pantalla));

                Assert.Equal(1, registrador.MarcarEntregadas(new[] { pendientes[0].Id, "no-existe" }, Sitio + "|9"));
                Assert.Equal(0.700m, Assert.Single(registrador.Pendientes(Sitio + "|9")).Peso);
            }

            // Se reinicia el agente: la entregada no vuelve a salir y la numeracion sigue.
            using (var otro = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia))
            {
                Pesar(otro, 20000, 1m, Contexto("9.2.31", "ventas", 0));
                Assert.Equal(new long[] { 2, 3 }, Esperar(otro, Sitio + "|9", 2).Select(p => p.Numero));
            }
        }

        [Fact]
        public void OtraEmpresa_NoVeLasPesadasAjenas_YSinPantallaVanALaPrimera()
        {
            using var registrador = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia);
            Pesar(registrador, 0, 1m, Contexto("9.2.31", "ventas", 0));
            Pesar(registrador, 60000, 2m, null);
            Esperar(registrador, Sitio + "|9", 2);

            var deOtra = Assert.Single(registrador.Pendientes(Sitio + "|7"));
            Assert.Equal(2m, deOtra.Peso);
            Assert.False(deOtra.ConPantalla);
            Assert.Null(deOtra.Pantalla);
            Assert.Equal(1, registrador.MarcarEntregadas(registrador.Pendientes(Sitio + "|9").Select(p => p.Id), Sitio + "|7"));
            Assert.Equal(1m, Assert.Single(registrador.Pendientes(Sitio + "|9")).Peso);
        }

        [Fact]
        public void DespuesDeCargarLaLinea_ElProductoSiguienteNoSeAnota()
        {
            using var registrador = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia);
            registrador.ActualizarContexto(Contexto("9.2.31", "ventas", 16), 0);
            foreach (var l in Quieto(0, 800, 2m)) registrador.Procesar(true, l.Peso, true, true, "Systel", l.Ms, Dia);
            string id = registrador.IdActual;
            Assert.NotNull(id);

            // Se agrego la linea y el cajero ya escribe el codigo del cliente siguiente, con la carne todavia sobre la balanza.
            registrador.ActualizarContexto(Contexto("9.2.31", "ventas", 19, id), 900);
            foreach (var l in Quieto(900, 800, 2m)) registrador.Procesar(true, l.Peso, true, true, "Systel", l.Ms, Dia);
            registrador.Procesar(true, 0m, true, true, "Systel", 1900, Dia);

            Assert.Equal(new long[] { 16 }, Assert.Single(Esperar(registrador, Sitio + "|9", 1)).Productos);
            Assert.Null(registrador.IdActual);
        }

        [Fact]
        public void CorteDeLuz_LaPesadaAbiertaNoSePierde_YUnaLineaCortadaNoArruinaElResto()
        {
            using (var registrador = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia))
            {
                registrador.ActualizarContexto(Contexto("9.2.31", "ventas", 0), 0);
                foreach (var l in Quieto(0, 800, 3m)) registrador.Procesar(true, l.Peso, true, true, "Systel", l.Ms, Dia);
                Assert.Empty(registrador.Pendientes(Sitio + "|9")); // en curso: todavia no se entrega
            }
            File.AppendAllText(Directory.GetFiles(_carpeta, "pesadas-*.jsonl").Single(), "{\"id\":\"abc\",\"pe");

            var avisos = new List<string>();
            using var otro = new RegistradorPesadas(_carpeta, avisos.Add, () => Dia);
            Assert.Equal(3m, Assert.Single(Esperar(otro, Sitio + "|9", 1)).Peso);
            Assert.Single(avisos);
        }

        [Fact]
        public void SiBorranElHistorial_CambiaElCodigoDeInstalacion()
        {
            string? antes, despues;
            using (var r = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia)) { Pesar(r, 0, 1m, null); Esperar(r, Sitio + "|9", 1); antes = r.Instalacion; }
            Directory.Delete(_carpeta, true);
            using (var r = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia)) { Pesar(r, 0, 1m, null); Esperar(r, Sitio + "|9", 1); despues = r.Instalacion; }
            Assert.NotEqual(antes, despues);
        }

        [Fact]
        public void PasadosLos60Dias_SeBorran()
        {
            using (var r = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia)) { Pesar(r, 0, 1m, null); Esperar(r, Sitio + "|9", 1); }
            using var despues = new RegistradorPesadas(_carpeta, m => Assert.Fail(m), () => Dia.AddDays(61));
            SpinWait.SpinUntil(() => despues.Instalacion != null, 3000);
            Assert.Empty(despues.Pendientes(Sitio + "|9"));
            Assert.Empty(Directory.GetFiles(_carpeta, "pesadas-*.jsonl"));
        }

        [Fact]
        public void SinPoderEscribir_AvisaUnaVez_YNoRompeLaLectura()
        {
            File.WriteAllText(_carpeta, "ocupa el nombre de la carpeta");
            try
            {
                var avisos = new List<string>();
                using (var registrador = new RegistradorPesadas(_carpeta, avisos.Add, () => Dia))
                {
                    for (int i = 0; i < 5; i++) Pesar(registrador, i * 5000, 1m, null);
                    Assert.Empty(registrador.Pendientes(Sitio + "|9"));
                }
                Assert.Single(avisos);
            }
            finally { File.Delete(_carpeta); }
        }

        [Theory]
        [InlineData("9.2.31", "ventas", true)]
        [InlineData("9.2", "ventas", false)]
        [InlineData("0.2.31", "ventas", true)] // empresa 0: sin destino, no se la puede reclamar nadie en particular
        [InlineData("9.2.31", "Ventas/../x", false)]
        [InlineData("9.2.-1", "ventas", false)]
        public void ElContextoDeLaWeb_SeValida(string quien, string pantalla, bool valido)
        {
            var contexto = ContextoPesada.Leer(Sitio, new Dictionary<string, string> { ["quien"] = quien, ["pantalla"] = pantalla });
            Assert.Equal(valido, contexto != null);
            Assert.Null(ContextoPesada.Leer(null!, new Dictionary<string, string> { ["quien"] = "9.2.31", ["pantalla"] = "ventas" }));
        }

        // ---------------------------------------------------------------- ayudas

        private static ContextoPesada Contexto(string quien, string pantalla, long producto, string? usada = null)
        {
            var parametros = new Dictionary<string, string> { ["quien"] = quien, ["pantalla"] = pantalla, ["producto"] = producto.ToString(CultureInfo.InvariantCulture) };
            if (usada != null) parametros["usada"] = usada;
            return ContextoPesada.Leer(Sitio, parametros)!;
        }

        private static void Pesar(RegistradorPesadas registrador, long ms, decimal peso, ContextoPesada? contexto)
        {
            registrador.ActualizarContexto(contexto!, ms);
            foreach (var l in Quieto(ms, 800, peso)) registrador.Procesar(true, l.Peso, true, true, "Systel", l.Ms, Dia.AddMilliseconds(l.Ms));
            registrador.Procesar(true, 0m, true, true, "Systel", ms + 900, Dia.AddMilliseconds(ms + 900));
        }

        // El historial se escribe en otro hilo.
        private static List<RegistroPesada> Esperar(RegistradorPesadas registrador, string destino, int cuantas)
        {
            SpinWait.SpinUntil(() => registrador.Pendientes(destino).Count >= cuantas, 5000);
            return registrador.Pendientes(destino);
        }

        private static List<Lectura> Quieto(long desde, int duracion, decimal peso)
        {
            return Enumerable.Range(0, duracion / 100 + 1).Select(i => new Lectura(desde + i * 100, peso, true)).ToList();
        }

        private static List<PesadaDetectada> Detectar(IEnumerable<Lectura> lecturas, bool informaEstable)
        {
            var detector = new DetectorPesadas();
            var terminadas = new List<PesadaDetectada>();
            foreach (var l in lecturas)
            {
                var cambio = detector.Procesar(true, l.Peso, l.Estable, informaEstable, l.Ms, Dia.AddMilliseconds(l.Ms));
                if (cambio?.Terminada != null) terminadas.Add(cambio.Terminada);
            }
            if (detector.Actual != null && detector.Actual.Confirmada) terminadas.Add(detector.Actual);
            return terminadas;
        }

        private static string CarpetaCapturas([CallerFilePath] string aca = "") => Path.Combine(Path.GetDirectoryName(aca)!, "js", "fixtures");

        // Las capturas de SM traen el peso ya interpretado; las otras, la trama cruda (gramos + e/i).
        private static List<Lectura> Captura(string archivo)
        {
            var lecturas = new List<Lectura>();
            foreach (string linea in File.ReadLines(Path.Combine(CarpetaCapturas(), archivo)))
            {
                if (linea.Length == 0 || linea[0] == '#' || linea.StartsWith("ms\t", StringComparison.Ordinal)) continue;
                string[] c = linea.Split('\t');
                long ms = (long)double.Parse(c[0], CultureInfo.InvariantCulture);
                if (archivo.StartsWith("systel-sm", StringComparison.Ordinal))
                {
                    if (decimal.TryParse(c[1], NumberStyles.Float, CultureInfo.InvariantCulture, out decimal peso)) lecturas.Add(new Lectura(ms, peso, c[2] == "e"));
                    continue;
                }
                Match m = Regex.Match(c.Length > 1 ? c[1] : "", @"(-?)(\d{6})([ei])");
                if (m.Success) lecturas.Add(new Lectura(ms, (m.Groups[1].Length > 0 ? -1 : 1) * decimal.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) / 1000m, m.Groups[3].Value == "e"));
            }
            Assert.NotEmpty(lecturas);
            return lecturas;
        }
    }
}
