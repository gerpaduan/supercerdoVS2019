using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Negocio
{
    // Umbrales de la deteccion. Los valores salen de la configuracion de WebCore (PosOfflineSettings).
    public class PosInstalacionOpciones
    {
        // Pasados estos dias sin contacto no se avisa: el navegador puede haber borrado los datos solo (Safari, a los 7).
        public int DiasMaximosPerdida { get; set; }

        // Horas que se espera a que la otra PC vuelva a aparecer antes de dar el aviso "posible". Es tambien cuanto hacia
        // atras se la busca.
        public int HorasAusente { get; set; }

        // Minutos que se espera a que aparezca la otra instalacion del mismo dispositivo (otro perfil del navegador abierto).
        public int MinutosEspera { get; set; }
    }

    // Que se decidio sobre una instalacion nueva. Estado = null: todavia no se puede saber.
    public class PosInstalacionDecision
    {
        public string Estado { get; set; }
        public Entidades.PosInstalacion Anterior { get; set; }
        public bool PorCookie { get; set; }
    }

    // PC que perdio los datos guardados del POS sin conexion, y tiempo sin conexion para el cierre de caja (2026-12-26, ver
    // docs/DECISIONS.md "PC que perdio los datos del POS"). Si alguien borra los datos del navegador antes de que vuelva
    // internet, las ventas sin subir desaparecen: no se puede impedir, pero la PC vuelve con otro codigo de instalacion y
    // aca se lo compara con lo que se sabia de ella. Solo Postgres.
    public class PosInstalacion
    {
        // Topes de sanidad de lo que manda el navegador.
        public const int MaximoCortesPorEnvio = 50;

        // Dos cortes separados por menos que esto son el mismo (cambio de pantalla o dos pestanas mirando la misma red).
        public static readonly TimeSpan ToleranciaUnion = TimeSpan.FromMinutes(1);

        private static readonly CultureInfo CulturaAr = new CultureInfo("es-AR");
        private static readonly string[] Causas = { "sinred", "sininternet", "servidor" };

        private readonly Contratos.IPosInstalacionRepository _repo;

        public PosInstalacion(Contratos.IPosInstalacionRepository repositorio)
        {
            _repo = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        }

        // ------------------------------------------------------------------ reglas (sin base)

        // Decide si "nueva" es una PC que perdio sus datos. "otras" son las instalaciones de la empresa con contacto reciente;
        // "ahora" es la hora de la base.
        public static PosInstalacionDecision Clasificar(Entidades.PosInstalacion nueva, IEnumerable<Entidades.PosInstalacion> otras,
            DateTime ahora, PosInstalacionOpciones opciones)
        {
            // Solo las que ya existian y no volvieron a aparecer: si la otra sigue activa, son dos navegadores distintos.
            // La mas reciente primero.
            var anteriores = otras.Where(o => o.Id != nueva.Id && !o.YaReemplazada
                    && o.PrimerContacto <= nueva.PrimerContacto && o.UltimoContacto <= nueva.PrimerContacto)
                .OrderByDescending(o => o.UltimoContacto).ToList();

            // 1) Misma cookie: es el mismo navegador y el mismo perfil. No hace falta esperar.
            var porCookie = string.IsNullOrEmpty(nueva.HuellaCookie) ? null
                : anteriores.FirstOrDefault(o => o.HuellaCookie == nueva.HuellaCookie);
            if (porCookie != null) return DecidirSegura(nueva, porCookie, opciones, true);

            // 2) Mismo dispositivo autorizado y mismo tipo de navegador. Podria ser otro perfil de la misma PC: se espera un
            // rato por si el primero sigue abierto.
            var porDispositivo = nueva.IdDispositivoSeguro == null ? null
                : anteriores.FirstOrDefault(o => o.IdDispositivoSeguro == nueva.IdDispositivoSeguro && o.Navegador == nueva.Navegador);
            if (porDispositivo != null)
            {
                return ahora < nueva.PrimerContacto.AddMinutes(opciones.MinutosEspera)
                    ? new PosInstalacionDecision()
                    : DecidirSegura(nueva, porDispositivo, opciones, false);
            }

            // 3) No se sabe que PC es: se mira si otra de la misma sucursal dejo de aparecer justo antes.
            if (ahora < nueva.PrimerContacto.AddHours(opciones.HorasAusente)) return new PosInstalacionDecision();
            var ausente = !nueva.UsadaEnPos ? null : anteriores.FirstOrDefault(o => o.UsadaEnPos
                && o.IdSucursal == nueva.IdSucursal && o.Navegador == nueva.Navegador
                && o.UltimoContacto >= nueva.PrimerContacto.AddHours(-opciones.HorasAusente)
                // Mismo dispositivo con otro navegador, o dos PC reconocidas por su agente: se sabe que no es la misma.
                && !(o.IdDispositivoSeguro != null && o.IdDispositivoSeguro == nueva.IdDispositivoSeguro)
                && !(o.DispositivoEsPc && nueva.DispositivoEsPc));
            return ausente == null
                ? new PosInstalacionDecision { Estado = Entidades.PosInstalacion.AvisoNinguno }
                : new PosInstalacionDecision { Estado = Entidades.PosInstalacion.AvisoPosible, Anterior = ausente };
        }

        // Es la misma PC: se avisa si se usaba en el POS y no paso demasiado tiempo.
        private static PosInstalacionDecision DecidirSegura(Entidades.PosInstalacion nueva, Entidades.PosInstalacion anterior,
            PosInstalacionOpciones opciones, bool porCookie)
        {
            bool avisar = anterior.UsadaEnPos && nueva.PrimerContacto - anterior.UltimoContacto <= TimeSpan.FromDays(opciones.DiasMaximosPerdida);
            return new PosInstalacionDecision
            {
                Estado = avisar ? Entidades.PosInstalacion.AvisoSegura : Entidades.PosInstalacion.AvisoNinguno,
                Anterior = anterior,
                PorCookie = porCookie
            };
        }

        // Un solo corte por rato: une los que se pisan o se tocan (varias pestanas o varias PC de la caja). Ordenados por inicio.
        public static List<Entidades.PosCorte> UnirCortes(IEnumerable<Entidades.PosCorte> cortes)
        {
            var unidos = new List<Entidades.PosCorte>();
            foreach (var corte in cortes.OrderBy(c => c.Desde))
            {
                var ultimo = unidos.Count == 0 ? null : unidos[unidos.Count - 1];
                if (ultimo != null && corte.Desde <= ultimo.Hasta + ToleranciaUnion)
                {
                    if (corte.Hasta > ultimo.Hasta) ultimo.Hasta = corte.Hasta;
                    continue;
                }
                unidos.Add(new Entidades.PosCorte { IdSucursal = corte.IdSucursal, IdVendedor = corte.IdVendedor, Desde = corte.Desde, Hasta = corte.Hasta, Causa = corte.Causa });
            }
            return unidos;
        }

        // Horas coherentes: ni al reves, ni en el futuro, ni mas viejo que lo que se acepta de una venta sin conexion.
        public static bool CorteValido(Entidades.PosCorte corte, DateTime ahora, int segundosMinimos, int minutosToleranciaFuturo, int diasMaximos)
        {
            return corte != null && corte.IdCorte != Guid.Empty
                && corte.Hasta - corte.Desde >= TimeSpan.FromSeconds(segundosMinimos)
                && corte.Hasta <= ahora.AddMinutes(minutosToleranciaFuturo)
                && corte.Desde >= ahora.AddDays(-diasMaximos);
        }

        public static string NormalizarCausa(string causa)
        {
            return Array.IndexOf(Causas, causa) >= 0 ? causa : null;
        }

        // ------------------------------------------------------------------ textos

        public static Entidades.Notificacion ArmarAviso(Entidades.PosInstalacion nueva, PosInstalacionDecision decision)
        {
            var anterior = decision.Anterior;
            bool segura = decision.Estado == Entidades.PosInstalacion.AvisoSegura;
            string sucursal = string.IsNullOrWhiteSpace(anterior.NombreSucursal) ? "" : anterior.NombreSucursal.Trim();
            string vendedor = string.IsNullOrWhiteSpace(anterior.NombreUltimoVendedor) ? ""
                : " La última persona que la usó en el POS fue " + anterior.NombreUltimoVendedor.Trim() + ".";
            string mensaje = segura
                ? NombrePc(anterior, sucursal) + " perdió los datos guardados del POS sin conexión. Último contacto: " + Hora(anterior.UltimoContacto) +
                  ". Volvió: " + Hora(nueva.PrimerContacto) + "." + vendedor +
                  " Si en ese rato se vendió sin conexión, esas ventas no quedaron registradas."
                : (sucursal.Length > 0 ? "En " + sucursal + " apareció" : "Apareció") + " una PC o navegador nuevo (" + nueva.Navegador + ") el " + Hora(nueva.PrimerContacto) +
                  ", y otro que se usaba en el POS no volvió a aparecer desde el " + Hora(anterior.UltimoContacto) + "." + vendedor +
                  " Puede ser un cambio de PC, o la misma PC con los datos borrados: en ese caso, lo vendido sin conexión y sin subir no quedó registrado.";
            return new Entidades.Notificacion
            {
                IdSucursal = anterior.IdSucursal,
                Tipo = segura ? Entidades.Notificacion.TipoPosDatosPerdidos : Entidades.Notificacion.TipoPosDatosPerdidosPosible,
                Severidad = Entidades.Notificacion.SeveridadAdvertencia,
                Titulo = segura ? "Una PC perdió los datos del POS" : "PC nueva en el POS, y otra que no volvió",
                Mensaje = mensaje,
                RefId = nueva.Id
            };
        }

        // "La PC «Caja 1» (San Martín, Chrome en Windows)" o, sin nombre, "Una PC (San Martín, Chrome en Windows)".
        private static string NombrePc(Entidades.PosInstalacion pc, string sucursal)
        {
            string nombre = string.IsNullOrWhiteSpace(pc.NombreDispositivo) ? "Una PC" : "La PC «" + pc.NombreDispositivo.Trim() + "»";
            string datos = string.Join(", ", new[] { sucursal, pc.Navegador }.Where(t => !string.IsNullOrWhiteSpace(t)));
            return datos.Length == 0 ? nombre : nombre + " (" + datos + ")";
        }

        private static string Hora(DateTime fecha)
        {
            return fecha.ToString("dd/MM/yyyy HH:mm", CulturaAr);
        }

        // "el 26/12 de 14:02 a 15:40 (1 h 38 min)"; si cruza la medianoche lleva las dos fechas.
        public static string TextoRato(DateTime desde, DateTime hasta)
        {
            string rango = desde.Date == hasta.Date
                ? "el " + desde.ToString("dd/MM", CulturaAr) + " de " + desde.ToString("HH:mm", CulturaAr) + " a " + hasta.ToString("HH:mm", CulturaAr)
                : "del " + desde.ToString("dd/MM HH:mm", CulturaAr) + " al " + hasta.ToString("dd/MM HH:mm", CulturaAr);
            return rango + " (" + Duracion(hasta - desde) + ")";
        }

        private static string Duracion(TimeSpan tiempo)
        {
            int minutos = Math.Max(1, (int)Math.Round(tiempo.TotalMinutes));
            if (minutos < 60) return minutos + " min";
            return minutos / 60 + " h" + (minutos % 60 == 0 ? "" : " " + minutos % 60 + " min");
        }

        // Renglones del cierre de caja. ventas = hora (en la PC) de las ventas sin conexion de la caja; sinTerminar = inicio
        // de las que no se terminaron.
        public static List<string> TextosCierre(IEnumerable<Entidades.PosCorte> cortes, IEnumerable<Entidades.PosPerdida> perdidas,
            IReadOnlyCollection<DateTime> ventas, IReadOnlyCollection<DateTime> sinTerminar)
        {
            var textos = new List<string>();
            foreach (var corte in UnirCortes(cortes))
            {
                // Sin margen: la hora de la venta y la del corte salen del mismo reloj (el de la PC), y con margen se cuenta una venta
                // que no es de ese rato.
                Func<DateTime, bool> delRato = f => f >= corte.Desde && f <= corte.Hasta;
                int cobradas = ventas.Count(delRato), abandonadas = sinTerminar.Count(delRato);
                string entraron = cobradas == 0 ? "No entró ninguna venta de ese rato"
                    : cobradas == 1 ? "Entró 1 venta de ese rato" : "Entraron " + cobradas + " ventas de ese rato";
                string quedaron = abandonadas == 0 ? "" : abandonadas == 1 ? " y 1 quedó sin terminar" : " y " + abandonadas + " quedaron sin terminar";
                textos.Add("El POS estuvo sin conexión " + TextoRato(corte.Desde, corte.Hasta) + ". " + entraron + quedaron + ".");
            }
            foreach (var perdida in perdidas)
            {
                textos.Add("La PC perdió los datos guardados del POS: no hay información de lo que se haya vendido sin conexión "
                    + TextoRato(perdida.UltimoContacto, perdida.Volvio) + ".");
            }
            return textos;
        }

        // ------------------------------------------------------------------ operaciones

        // Registra "sigo aca" y los cortes que trae. Con una instalacion nueva evalua enseguida si perdio los datos.
        // notificar: crea el aviso en la campana (idempotente).
        public void RegistrarContacto(Entidades.PosInstalacion instalacion, IReadOnlyCollection<Entidades.PosCorte> cortes,
            PosInstalacionOpciones opciones, int diasRetencion, Action<Entidades.Notificacion> notificar)
        {
            int id = _repo.RegistrarContacto(instalacion, out bool esNueva);
            _repo.GuardarCortes(id, cortes);
            if (!esNueva)
            {
                _repo.DeshacerReemplazo(id);
                return;
            }
            // Una instalacion nueva es poco frecuente: se aprovecha para borrar lo vencido.
            _repo.BorrarViejos(diasRetencion);
            EvaluarPendientes(opciones, notificar);
        }

        // Decide las instalaciones pendientes que ya se pueden decidir y avisa. Se llama tambien al consultar la campana
        // (deteccion perezosa, sin proceso en segundo plano). Devuelve cuantos avisos genero.
        public int EvaluarPendientes(PosInstalacionOpciones opciones, Action<Entidades.Notificacion> notificar)
        {
            var pendientes = _repo.ListarPendientes();
            if (pendientes.Count == 0) return 0;

            // Lo mas viejo que puede hacer falta mirar: el tope de dias (o las horas de ausencia) antes de la primera pendiente.
            // Una anterior mas vieja que eso no genera aviso, asi que no hace falta traerla.
            var margen = TimeSpan.FromHours(Math.Max(opciones.DiasMaximosPerdida * 24, opciones.HorasAusente));
            var otras = _repo.ListarConContactoDesde(pendientes.Min(p => p.PrimerContacto) - margen);
            DateTime ahora = _repo.Ahora();
            int avisos = 0;
            foreach (var nueva in pendientes)
            {
                var decision = Clasificar(nueva, otras, ahora, opciones);
                if (decision.Estado == null) continue;
                bool avisa = decision.Estado != Entidades.PosInstalacion.AvisoNinguno;
                // Primero el aviso y despues la decision: si el aviso falla, se reintenta en la proxima consulta.
                if (avisa)
                {
                    notificar(ArmarAviso(nueva, decision));
                    avisos++;
                }
                _repo.GuardarDecision(nueva.Id, decision.Estado, decision.Anterior?.Id, decision.PorCookie);
                foreach (var usada in otras.Where(o => decision.Anterior != null && o.Id == decision.Anterior.Id)) usada.YaReemplazada = true;
            }
            return avisos;
        }

        // Renglones sobre la conexion para el cierre de una caja (vacio si no hubo nada que contar).
        public List<string> ResumenCierre(int idVendedor, int idSucursal, DateTime desde, DateTime hasta, IReadOnlyCollection<DateTime> ventas)
        {
            var cortes = _repo.ListarCortes(idVendedor, idSucursal, desde, hasta);
            var perdidas = _repo.ListarPerdidas(idVendedor, idSucursal, desde, hasta);
            if (cortes.Count == 0 && perdidas.Count == 0) return new List<string>();
            var sinTerminar = cortes.Count == 0 ? new List<DateTime>() : _repo.ListarInicioVentasSinTerminar(idVendedor, idSucursal, cortes.Min(c => c.Desde).Date);
            return TextosCierre(cortes, perdidas, ventas, sinTerminar);
        }
    }
}
