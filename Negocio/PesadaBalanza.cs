using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Negocio
{
    // Historial de pesadas de la balanza (2026-12-26, ver docs/DECISIONS.md "Historial de pesadas"): valida lo que sube el
    // navegador desde el agente, lo une con las ventas y arma la pantalla "Pesadas de la balanza". Una pesada sin venta no prueba
    // nada por si sola (tambien quedan asi las pruebas, las tapas y las repesadas): la pantalla lo dice. Solo Postgres.
    public class PesadaBalanza
    {
        // Topes de sanidad de lo que manda el navegador (el agente entrega hasta 200 por vez).
        public const int MaximoPorEnvio = 200;
        private const int ProductosMaximos = 10;
        private const int TramosMaximos = 40;
        private const decimal PesoMaximoKg = 1000m;
        private const int LargoEquipo = 64;
        private const int LargoMarca = 40;
        private static readonly TimeSpan DuracionMaxima = TimeSpan.FromHours(24);
        private static readonly Regex PatronPantalla = new Regex("^[a-z-]{1,20}$", RegexOptions.CultureInvariant);

        // Con menos diferencia que esto entre el reloj de la PC y el de la base, se respeta la hora de la PC (la de la venta tambien sale de ahi).
        public static readonly TimeSpan ToleranciaReloj = TimeSpan.FromMinutes(2);

        // Diferencia entre lo pesado y lo vendido que no se muestra: dos pasos de la balanza.
        public const decimal ToleranciaVendidoKg = 0.010m;

        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");

        private readonly Contratos.IPesadaBalanzaRepository _repo;

        public PesadaBalanza(Contratos.IPesadaBalanzaRepository repositorio)
        {
            _repo = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        }

        // ------------------------------------------------------------------ reglas (sin base)

        // Deja las pesadas validas, con la hora corregida si el reloj de la PC esta mal. ahoraPc: hora de la PC en el momento del envio.
        public static List<Entidades.PesadaBalanza> Preparar(IEnumerable<Entidades.PesadaBalanza> pesadas, DateTime ahoraPc, DateTime ahora, int diasRetencion)
        {
            TimeSpan diferencia = ahora - ahoraPc;
            TimeSpan correccion = diferencia.Duration() > ToleranciaReloj ? diferencia : TimeSpan.Zero;
            var validas = new List<Entidades.PesadaBalanza>();
            foreach (var p in pesadas ?? Enumerable.Empty<Entidades.PesadaBalanza>())
            {
                if (p == null || p.Codigo == Guid.Empty || p.Instalacion == Guid.Empty || p.Numero <= 0
                    || p.Peso <= 0m || p.Peso > PesoMaximoKg || p.Desde == default(DateTime)) continue;

                // Algo quedo sobre el plato todo el fin de semana, o cambiaron la hora de la PC a mitad de la pesada: se acorta en vez
                // de descartarla, porque descartada deja un hueco en la numeracion y la pantalla avisaria que falta.
                TimeSpan duracion = p.Hasta - p.Desde;
                if (duracion < TimeSpan.Zero) duracion = TimeSpan.Zero;
                if (duracion > DuracionMaxima) duracion = DuracionMaxima;
                // Si el reloj se cambio entre la pesada y el envio podria quedar en el futuro: como mucho, ahora.
                DateTime hasta = p.Desde > DateTime.MaxValue.AddYears(-1) ? ahora : p.Desde + duracion + correccion;
                if (hasta > ahora + ToleranciaReloj) hasta = ahora;
                DateTime desde = hasta - duracion;
                if (desde < ahora.AddDays(-diasRetencion)) continue;

                validas.Add(new Entidades.PesadaBalanza
                {
                    Codigo = p.Codigo,
                    Instalacion = p.Instalacion,
                    Equipo = Recortar(p.Equipo, LargoEquipo),
                    Marca = Recortar(p.Marca, LargoMarca),
                    Numero = p.Numero,
                    ConPantalla = p.ConPantalla,
                    IdSucursal = p.IdSucursal,
                    IdOperador = p.IdOperador,
                    Pantalla = p.Pantalla != null && PatronPantalla.IsMatch(p.Pantalla) ? p.Pantalla : null,
                    Productos = (p.Productos ?? new List<Entidades.ProductoPesada>()).Where(x => x != null && x.Codigo > 0).Take(ProductosMaximos).ToList(),
                    Desde = desde,
                    Hasta = hasta,
                    Peso = Math.Round(p.Peso, 3, MidpointRounding.AwayFromZero),
                    Tramos = (p.Tramos ?? new List<decimal>()).Where(t => t > 0m && t <= PesoMaximoKg).Take(TramosMaximos).ToList()
                });
            }
            return validas;
        }

        private static string Recortar(string texto, int largo)
        {
            string limpio = (texto ?? "").Trim();
            return limpio.Length <= largo ? limpio : limpio.Substring(0, largo);
        }

        // De estas pantallas se espera que termine en una venta. null: no habia ninguna abierta.
        public static bool DeberiaVenderse(string pantalla)
        {
            return string.IsNullOrEmpty(pantalla) || pantalla == Entidades.PesadaBalanza.PantallaVentas
                || pantalla == Entidades.PesadaBalanza.PantallaVentasSinConexion || pantalla == Entidades.PesadaBalanza.PantallaInicio;
        }

        public static Entidades.ResultadoPesada Clasificar(Entidades.PesadaBalanza pesada)
        {
            if (pesada.Ventas.Any(v => !v.Anulada)) return Entidades.ResultadoPesada.Vendida;
            if (pesada.Ventas.Count > 0) return Entidades.ResultadoPesada.Anulada;
            return DeberiaVenderse(pesada.Pantalla) ? Entidades.ResultadoPesada.SinVenta : Entidades.ResultadoPesada.OtraPantalla;
        }

        // Kilos que marco la balanza y no se cobraron en las ventas de esa pesada (0 si la diferencia es de redondeo).
        public static decimal KgDeMenos(Entidades.PesadaBalanza pesada)
        {
            var vigentes = pesada.Ventas.Where(v => !v.Anulada).ToList();
            if (vigentes.Count == 0) return 0m;
            decimal diferencia = pesada.Peso - vigentes.Sum(v => v.Kg);
            return diferencia > ToleranciaVendidoKg ? diferencia : 0m;
        }

        // Filas, totales y avisos de la pantalla. pesadas: todas las del filtro, de la mas vieja a la mas nueva.
        public static Entidades.PesadasResultadoVm Resumir(IReadOnlyCollection<Entidades.PesadaBalanza> pesadas, bool verTodas, int filasMaximas)
        {
            foreach (var p in pesadas) p.Resultado = Clasificar(p);
            var sinVenta = pesadas.Where(p => p.Resultado == Entidades.ResultadoPesada.SinVenta).ToList();
            var filas = pesadas.Where(p => verTodas || p.Resultado == Entidades.ResultadoPesada.SinVenta || p.Resultado == Entidades.ResultadoPesada.Anulada)
                .Reverse().ToList();

            return new Entidades.PesadasResultadoVm
            {
                TotalPesadas = pesadas.Count,
                Filas = filas.Take(filasMaximas).ToList(),
                FilasOmitidas = Math.Max(0, filas.Count - filasMaximas),
                SinVenta = Sumar(sinVenta),
                Anuladas = Sumar(pesadas.Where(p => p.Resultado == Entidades.ResultadoPesada.Anulada).ToList()),
                PorDia = sinVenta.GroupBy(p => p.Desde.Date).OrderBy(g => g.Key).Select(g =>
                {
                    var total = Sumar(g.ToList());
                    total.Dia = g.Key;
                    return total;
                }).ToList(),
                // Sin caja encontrada se separa por dia y operador, para no mezclar turnos.
                PorCaja = sinVenta.GroupBy(p => new { p.IdCierreCaja, Dia = p.IdCierreCaja.HasValue ? DateTime.MinValue : p.Desde.Date, p.Operador, p.Sucursal })
                    .OrderBy(g => g.Min(p => p.Desde)).Select(g =>
                    {
                        var total = Sumar(g.ToList());
                        total.Dia = g.Min(p => p.Desde).Date;
                        total.IdCierreCaja = g.Key.IdCierreCaja;
                        total.Operador = g.Key.Operador;
                        total.Sucursal = g.Key.Sucursal;
                        return total;
                    }).ToList(),
                Avisos = Avisos(pesadas)
            };
        }

        private static Entidades.TotalPesadasVm Sumar(IReadOnlyCollection<Entidades.PesadaBalanza> pesadas)
        {
            return new Entidades.TotalPesadasVm { Cantidad = pesadas.Count, Kg = pesadas.Sum(p => p.Peso) };
        }

        // Huecos en la numeracion e historiales que empezaron de nuevo: alguien pudo borrar los archivos del agente.
        private static List<string> Avisos(IEnumerable<Entidades.PesadaBalanza> pesadas)
        {
            var avisos = new List<string>();
            foreach (var equipo in pesadas.GroupBy(p => p.Equipo).OrderBy(g => g.Key))
            {
                var saltos = equipo.Where(p => p.FaltanAntes > 0).ToList();
                if (saltos.Count > 0)
                {
                    long faltan = saltos.Sum(p => p.FaltanAntes);
                    avisos.Add((faltan == 1 ? "Falta 1 pesada" : "Faltan " + faltan.ToString("N0", CulturaAr) + " pesadas") + " de la PC " + equipo.Key
                        + " (antes de la de " + string.Join(", ", saltos.Take(5).Select(p => p.Desde.ToString("dd/MM HH:mm", CulturaAr)))
                        + (saltos.Count > 5 ? "…" : "") + "): puede que se haya borrado parte de su historial, o que esa PC la use también otra empresa.");
                }
                foreach (var p in equipo.Where(p => p.HistorialReiniciado))
                {
                    avisos.Add("El historial de la PC " + equipo.Key + " empezó de nuevo el " + p.Desde.ToString("dd/MM HH:mm", CulturaAr)
                        + ": se borró o se reinstaló Windows. Lo pesado antes que no se había subido no está.");
                }
            }
            return avisos;
        }

        // A que pesada corresponde cada linea de una venta guardada (al reabrirla para modificar): mismo producto y mismos kilos.
        // clave: identificador de la linea que elige quien llama. Cada enlace se usa una sola vez.
        public static Dictionary<int, Guid> EmparejarLineas(IEnumerable<Entidades.PesadaVenta> enlaces, IEnumerable<KeyValuePair<int, Entidades.PesadaVenta>> lineas)
        {
            var libres = enlaces.ToList();
            var resultado = new Dictionary<int, Guid>();
            foreach (var linea in lineas)
            {
                var enlace = libres.FirstOrDefault(e => e.Codigo == linea.Value.Codigo && Math.Abs(e.Kg - linea.Value.Kg) < 0.002m);
                if (enlace == null) continue;
                libres.Remove(enlace);
                resultado[linea.Key] = enlace.CodigoPesada;
            }
            return resultado;
        }

        // ------------------------------------------------------------------ operaciones

        // Guarda lo que subio el navegador y borra lo vencido. Devuelve cuantas pesadas entraron.
        public int Registrar(IReadOnlyCollection<Entidades.PesadaBalanza> pesadas, DateTime ahoraPc, int idSucursalSesion, int diasRetencion)
        {
            var validas = Preparar(pesadas, ahoraPc, _repo.Ahora(), diasRetencion);
            if (validas.Count == 0) return 0;
            int guardadas = _repo.Guardar(validas, idSucursalSesion);
            _repo.BorrarViejas(diasRetencion);
            return guardadas;
        }

        // Anota en que venta terminaron las pesadas de sus lineas.
        public void RegistrarVenta(int idVenta, IEnumerable<Entidades.PesadaVenta> enlaces)
        {
            var validos = (enlaces ?? Enumerable.Empty<Entidades.PesadaVenta>())
                .Where(e => e != null && e.CodigoPesada != Guid.Empty && e.Codigo > 0 && e.Kg > 0m && e.Kg <= PesoMaximoKg).ToList();
            if (idVenta > 0 && validos.Count > 0) _repo.GuardarVentas(idVenta, validos);
        }

        public List<Entidades.PesadaVenta> ListarDeVenta(int idVenta)
        {
            return _repo.ListarDeVenta(idVenta);
        }

        public Entidades.PesadasResultadoVm Consultar(Entidades.PesadasFiltro filtro, bool verTodas, int filasMaximas)
        {
            var resultado = Resumir(_repo.Listar(filtro), verTodas, filasMaximas);
            resultado.PrimeraPesada = _repo.PrimeraPesada(filtro.IdSucursal);
            return resultado;
        }

        public List<KeyValuePair<string, string>> ListarEquipos()
        {
            return _repo.ListarEquipos();
        }

        // Para Analizar faltantes.
        public List<Entidades.PesadaBalanza> Listar(Entidades.PesadasFiltro filtro)
        {
            return _repo.Listar(filtro);
        }

        public DateTime? PrimeraPesada(int idSucursal)
        {
            return _repo.PrimeraPesada(idSucursal);
        }
    }
}
