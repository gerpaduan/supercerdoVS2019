// Los agentes (net472, C# 7.3) no conocen las anotaciones de nulabilidad; WebCore.Tests (net10) compila este archivo para probarlo.
#if NETCOREAPP
#nullable disable
#endif
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Carnisys.Balanza.Agent
{
    // Lo que la web cuenta en cada consulta de /peso: quien opera, en que pantalla y que producto tiene elegido.
    internal sealed class ContextoPesada
    {
        private static readonly Regex PatronQuien = new Regex(@"^(\d{1,9})\.(\d{1,9})\.(\d{1,9})$", RegexOptions.CultureInvariant);
        private static readonly Regex PatronPantalla = new Regex(@"^[a-z-]{1,20}$", RegexOptions.CultureInvariant);

        public string Destino { get; private set; }
        public int IdSucursal { get; private set; }
        public int IdUsuario { get; private set; }
        public string Pantalla { get; private set; }
        public long Producto { get; private set; }
        // Ultima pesada que la pantalla ya cargo en una linea: desde ahi, el producto en pantalla es del cliente siguiente.
        public string Usada { get; private set; }
        public bool Visible { get; private set; }

        // origen: sitio ya validado contra la lista de permitidos. parametros: los de la consulta. null si falta o no es valido algo.
        public static ContextoPesada Leer(string origen, IDictionary<string, string> parametros)
        {
            string quien, pantalla, texto;
            if (string.IsNullOrEmpty(origen) || parametros == null
                || !parametros.TryGetValue("quien", out quien) || !parametros.TryGetValue("pantalla", out pantalla)) return null;
            Match m = PatronQuien.Match(quien);
            if (!m.Success || !PatronPantalla.IsMatch(pantalla)) return null;

            long producto = 0;
            if (parametros.TryGetValue("producto", out texto))
            {
                long.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out producto);
            }
            Guid usada = Guid.Empty;
            if (parametros.TryGetValue("usada", out texto)) Guid.TryParse(texto, out usada);
            return new ContextoPesada
            {
                Destino = ClaveDestino(origen, m.Groups[1].Value),
                IdSucursal = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                IdUsuario = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture),
                Pantalla = pantalla,
                Producto = producto,
                Usada = usada == Guid.Empty ? null : usada.ToString(),
                Visible = !parametros.TryGetValue("visible", out texto) || texto != "0"
            };
        }

        // null si la empresa no es un numero.
        public static string ClaveDestino(string origen, string empresa)
        {
            int id;
            return !string.IsNullOrEmpty(origen) && int.TryParse(empresa, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id > 0
                ? origen + "|" + id.ToString(CultureInfo.InvariantCulture)
                : null;
        }
    }

    // Une el detector con el historial (2026-12-26): recibe cada lectura del hilo lector, le agrega quien estaba y que producto habia
    // en pantalla, y la guarda. El disco se toca en un hilo aparte y ningun error de aca llega a la lectura de la balanza: se avisa
    // en el registro del agente y se sigue leyendo.
    internal sealed class RegistradorPesadas : IDisposable
    {
        // Una pantalla que no consulta hace mas que esto se cerro (en segundo plano el navegador consulta cada ~1 s).
        public const int ContextoVigenteMs = 5000;
        private const int ProductosMaximos = 10;
        private const int EntregaMaxima = 200;
        // Los errores de disco se repiten en cada pesada: se avisan como mucho una vez en este tiempo.
        private const int PausaAvisosMs = 10 * 60 * 1000;

        private readonly object _sync = new object();        // detector, contexto y pesada en curso
        private readonly object _syncHistorial = new object(); // archivo y pendientes
        private readonly DetectorPesadas _detector = new DetectorPesadas();
        private readonly HistorialPesadas _historial;
        private readonly Action<string> _avisar;
        private readonly BlockingCollection<RegistroPesada> _cola = new BlockingCollection<RegistroPesada>();
        private readonly Thread _escritor;
        private readonly Func<DateTime> _ahora;
        private bool _cargado;
        private RegistroPesada _enCurso;
        private bool _enCursoUsada;
        private string _ultimaUsada;
        private ContextoPesada _visible;
        private ContextoPesada _oculto;
        private long _visibleMs;
        private long _ocultoMs;
        private long _ultimoAvisoMs = long.MinValue;

        public RegistradorPesadas(string carpeta, Action<string> avisar, Func<DateTime> ahora = null)
        {
            _avisar = avisar ?? (m => { });
            _ahora = ahora ?? (() => DateTime.Now);
            _historial = new HistorialPesadas(carpeta, _avisar);
            _escritor = new Thread(Escribir) { IsBackground = true, Name = "Carnisys.Balanza.Pesadas" };
            _escritor.Start();
        }

        // Codigo de la pesada en curso (null con el plato vacio). Va en /peso para que la pantalla lo guarde con la linea.
        public string IdActual
        {
            get { lock (_sync) { return _detector.Actual != null ? _detector.Actual.Id.ToString() : null; } }
        }

        // Una lectura nueva del hilo lector. ms: reloj monotono.
        public void Procesar(bool valida, decimal peso, bool estable, bool informaEstable, string marca, long ms, DateTime hora)
        {
            try
            {
                lock (_sync)
                {
                    var cambio = _detector.Procesar(valida, peso, estable, informaEstable, ms, hora);
                    var contexto = Contexto(ms);
                    bool guardar = false;
                    if (cambio != null && cambio.Terminada != null) Terminar(cambio.Terminada);

                    var actual = _detector.Actual;
                    if (cambio != null && cambio.Actualizada != null)
                    {
                        if (_enCurso == null) _enCurso = Nueva(actual, marca, contexto);
                        Completar(_enCurso, actual);
                        guardar = true;
                    }

                    if (_enCurso != null && actual != null)
                    {
                        // La pantalla se abrio con el producto ya sobre la balanza.
                        if (_enCurso.Pantalla == null && contexto != null)
                        {
                            Asignar(_enCurso, contexto);
                            guardar = true;
                        }
                        guardar |= AnotarProducto(actual, contexto);
                    }
                    if (guardar) _cola.Add(_enCurso.Clone());
                }
            }
            catch (Exception ex)
            {
                AvisarError("Pesadas: no se pudo procesar una lectura", ex, ms);
            }
        }

        // La web consulto /peso y dijo quien esta y con que producto.
        public void ActualizarContexto(ContextoPesada contexto, long ms)
        {
            if (contexto == null) return;
            lock (_sync)
            {
                if (contexto.Visible) { _visible = contexto; _visibleMs = ms; }
                else { _oculto = contexto; _ocultoMs = ms; }
                if (contexto.Usada != null) _ultimaUsada = contexto.Usada;
            }
        }

        public string Instalacion
        {
            get { lock (_syncHistorial) { return _historial.Instalacion; } }
        }

        public List<RegistroPesada> Pendientes(string destino)
        {
            lock (_syncHistorial)
            {
                return _cargado ? _historial.Pendientes(destino, EntregaMaxima) : new List<RegistroPesada>();
            }
        }

        public int MarcarEntregadas(IEnumerable<string> ids, string destino)
        {
            lock (_syncHistorial)
            {
                return _cargado ? _historial.MarcarEntregadas(ids, destino) : 0;
            }
        }

        private ContextoPesada Contexto(long ms)
        {
            if (_visible != null && ms - _visibleMs <= ContextoVigenteMs) return _visible;
            return _oculto != null && ms - _ocultoMs <= ContextoVigenteMs ? _oculto : null;
        }

        private RegistroPesada Nueva(PesadaDetectada pesada, string marca, ContextoPesada contexto)
        {
            _enCursoUsada = false;
            var registro = new RegistroPesada { Id = pesada.Id.ToString(), Marca = marca, Productos = new List<long>() };
            if (contexto != null)
            {
                registro.ConPantalla = true;
                Asignar(registro, contexto);
            }
            return registro;
        }

        private static void Asignar(RegistroPesada registro, ContextoPesada contexto)
        {
            registro.Destino = contexto.Destino;
            registro.IdSucursal = contexto.IdSucursal;
            registro.IdUsuario = contexto.IdUsuario;
            registro.Pantalla = contexto.Pantalla;
        }

        private static void Completar(RegistroPesada registro, PesadaDetectada pesada)
        {
            registro.Desde = pesada.Desde.ToString(RegistroPesada.FormatoHora, CultureInfo.InvariantCulture);
            registro.Hasta = pesada.Hasta.ToString(RegistroPesada.FormatoHora, CultureInfo.InvariantCulture);
            registro.Peso = pesada.Peso;
            registro.Tramos = new List<decimal>(pesada.Tramos);
        }

        // Producto en pantalla con el peso quieto. Despues de cargada la linea ya no se anota: el que sigue es de otro cliente.
        private bool AnotarProducto(PesadaDetectada pesada, ContextoPesada contexto)
        {
            if (_ultimaUsada == _enCurso.Id) _enCursoUsada = true;
            if (_enCursoUsada || !pesada.Quieta || contexto == null || contexto.Producto <= 0 || contexto.Destino != _enCurso.Destino) return false;
            if (_enCurso.Productos.Contains(contexto.Producto) || _enCurso.Productos.Count >= ProductosMaximos) return false;
            _enCurso.Productos.Add(contexto.Producto);
            return true;
        }

        private void Terminar(PesadaDetectada pesada)
        {
            var registro = _enCurso;
            _enCurso = null;
            if (registro == null) return;
            Completar(registro, pesada);
            registro.Terminada = true;
            _cola.Add(registro);
        }

        // Hilo que escribe: carga lo que habia y despues guarda en orden. El numero se asigna aca, la primera vez que se guarda.
        private void Escribir()
        {
            Intentar("Pesadas: no se pudo leer el historial", () => { _historial.Cargar(_ahora()); _cargado = true; });
            string idNumerado = null;
            long numero = 0;
            foreach (var registro in _cola.GetConsumingEnumerable())
            {
                Intentar("Pesadas: no se pudo guardar una pesada", () =>
                {
                    if (!_cargado) { _historial.Cargar(_ahora()); _cargado = true; }
                    if (registro.Id != idNumerado)
                    {
                        numero = _historial.SiguienteNumero(registro.ConPantalla ? registro.Destino : null);
                        idNumerado = registro.Id;
                    }
                    registro.Numero = numero;
                    _historial.Guardar(registro, _ahora());
                });
            }
        }

        private void Intentar(string que, Action accion)
        {
            try
            {
                lock (_syncHistorial) { accion(); }
            }
            catch (Exception ex)
            {
                AvisarError(que, ex, Environment.TickCount);
            }
        }

        private void AvisarError(string que, Exception ex, long ms)
        {
            if (_ultimoAvisoMs != long.MinValue && Math.Abs(ms - _ultimoAvisoMs) < PausaAvisosMs) return;
            _ultimoAvisoMs = ms;
            _avisar(que + ": " + ex.GetType().Name + ": " + ex.Message);
        }

        // Guarda lo que quedo en la cola y termina (el agente se cierra o se actualiza).
        public void Dispose()
        {
            _cola.CompleteAdding();
            _escritor.Join(2000);
        }
    }
}
