// Los agentes (net472, C# 7.3) no conocen las anotaciones de nulabilidad; WebCore.Tests (net10) compila este archivo para probarlo.
#if NETCOREAPP
#nullable disable
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Carnisys.Balanza.Agent
{
    // Una pesada como se guarda en el archivo y como la recibe la web (GET /pesadas).
    [DataContract]
    internal sealed class RegistroPesada
    {
        public const string FormatoHora = "yyyy-MM-ddTHH:mm:ss.fff";

        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "numero")] public long Numero { get; set; }
        [DataMember(Name = "desde")] public string Desde { get; set; }
        [DataMember(Name = "hasta")] public string Hasta { get; set; }
        [DataMember(Name = "peso")] public decimal Peso { get; set; }
        [DataMember(Name = "tramos")] public List<decimal> Tramos { get; set; }
        [DataMember(Name = "marca")] public string Marca { get; set; }
        // Pantalla que estaba leyendo la balanza; null = ninguna.
        [DataMember(Name = "pantalla")] public string Pantalla { get; set; }
        [DataMember(Name = "idSucursal")] public int IdSucursal { get; set; }
        [DataMember(Name = "idUsuario")] public int IdUsuario { get; set; }
        // Codigos de producto que estuvieron en pantalla con el peso quieto, en orden.
        [DataMember(Name = "productos")] public List<long> Productos { get; set; }
        // A quien pertenece: "https://carnisys.com|9" (sitio y empresa). null = no habia ninguna pantalla; va a la primera que la pida.
        [DataMember(Name = "destino")] public string Destino { get; set; }
        // Numerada con pantalla abierta (cada destino lleva su propia numeracion; las sin pantalla, otra).
        [DataMember(Name = "conPantalla")] public bool ConPantalla { get; set; }
        [DataMember(Name = "terminada")] public bool Terminada { get; set; }
        [DataMember(Name = "entregada")] public bool Entregada { get; set; }

        public RegistroPesada Clone()
        {
            var copia = (RegistroPesada)MemberwiseClone();
            copia.Tramos = new List<decimal>(Tramos ?? new List<decimal>());
            copia.Productos = new List<long>(Productos ?? new List<long>());
            return copia;
        }
    }

    // Archivo del historial de pesadas (2026-12-26): un archivo por dia en <carpeta del agente>\pesadas, una linea por cambio y vale
    // la ultima de cada pesada (asi un corte de luz pierde como mucho el ultimo cambio). estado.json guarda el codigo de esta
    // instalacion y el ultimo numero usado de cada serie. En memoria quedan solo las que falta entregar a la web.
    // No es seguro entre hilos por si mismo: lo usa RegistradorPesadas con su propio candado. Los errores de disco se propagan.
    internal sealed class HistorialPesadas
    {
        public const int DiasRetencion = 60;
        private const string FormatoDia = "yyyyMMdd";

        [DataContract]
        private sealed class EstadoHistorial
        {
            [DataMember(Name = "instalacion")] public string Instalacion { get; set; }
            [DataMember(Name = "series")] public List<SerieNumeros> Series { get; set; }
        }

        [DataContract]
        private sealed class SerieNumeros
        {
            [DataMember(Name = "destino")] public string Destino { get; set; }
            [DataMember(Name = "ultimo")] public long Ultimo { get; set; }
        }

        private readonly string _carpeta;
        private readonly Action<string> _avisar;
        private readonly Dictionary<string, RegistroPesada> _pendientes = new Dictionary<string, RegistroPesada>();
        private EstadoHistorial _estado;
        private DateTime _ultimaLimpieza = DateTime.MinValue;

        public HistorialPesadas(string carpeta, Action<string> avisar)
        {
            _carpeta = carpeta;
            _avisar = avisar ?? (m => { });
        }

        public string Instalacion { get { return _estado != null ? _estado.Instalacion : null; } }

        // Lee el estado y las pesadas que faltaba entregar. Una que quedo abierta (se corto la luz) se da por terminada.
        public void Cargar(DateTime ahora)
        {
            Directory.CreateDirectory(_carpeta);
            LimpiarViejos(ahora);
            _pendientes.Clear();
            var maximos = new Dictionary<string, long>();
            foreach (string archivo in Directory.GetFiles(_carpeta, "pesadas-*.jsonl").OrderBy(a => a, StringComparer.Ordinal))
            {
                int danadas = 0;
                foreach (string linea in File.ReadLines(archivo, Encoding.UTF8))
                {
                    var registro = Leer<RegistroPesada>(linea);
                    if (registro == null || string.IsNullOrEmpty(registro.Id))
                    {
                        // Linea cortada por un apagon: las demas del archivo sirven igual.
                        if (!string.IsNullOrWhiteSpace(linea)) danadas++;
                        continue;
                    }

                    string serie = Serie(registro);
                    long maximo;
                    maximos[serie] = Math.Max(maximos.TryGetValue(serie, out maximo) ? maximo : 0, registro.Numero);
                    if (registro.Entregada) _pendientes.Remove(registro.Id);
                    else _pendientes[registro.Id] = registro;
                }
                if (danadas > 0) _avisar("Pesadas: " + danadas + " linea(s) ilegibles en " + Path.GetFileName(archivo) + ".");
            }

            foreach (var registro in _pendientes.Values) registro.Terminada = true;
            CargarEstado(maximos);
        }

        // Numero siguiente de la serie (destino, o "" sin pantalla). Se guarda antes de usarlo: un numero nunca se repite.
        public long SiguienteNumero(string destino)
        {
            string clave = destino ?? string.Empty;
            var serie = _estado.Series.FirstOrDefault(s => s.Destino == clave);
            if (serie == null)
            {
                serie = new SerieNumeros { Destino = clave };
                _estado.Series.Add(serie);
            }
            serie.Ultimo++;
            GuardarEstado();
            return serie.Ultimo;
        }

        // Agrega el estado actual de la pesada al archivo del dia en que empezo.
        public void Guardar(RegistroPesada registro, DateTime ahora)
        {
            Escribir(registro);
            if (registro.Entregada) _pendientes.Remove(registro.Id);
            else _pendientes[registro.Id] = registro;
            LimpiarViejos(ahora);
        }

        // Pesadas terminadas que faltan entregar a ese destino, de la mas vieja a la mas nueva (las sin destino van a quien pida).
        public List<RegistroPesada> Pendientes(string destino, int maximo)
        {
            return _pendientes.Values
                .Where(r => r.Terminada && LeCorresponde(r, destino))
                .OrderBy(r => r.Desde, StringComparer.Ordinal).ThenBy(r => r.Numero)
                .Take(maximo)
                .Select(r => r.Clone())
                .ToList();
        }

        // La web confirmo que llegaron al servidor. Devuelve cuantas se marcaron.
        public int MarcarEntregadas(IEnumerable<string> ids, string destino)
        {
            int marcadas = 0;
            foreach (string id in (ids ?? Enumerable.Empty<string>()).Distinct().ToList())
            {
                RegistroPesada registro;
                if (id == null || !_pendientes.TryGetValue(id, out registro) || !registro.Terminada || !LeCorresponde(registro, destino)) continue;
                registro.Entregada = true;
                Escribir(registro);
                _pendientes.Remove(id);
                marcadas++;
            }
            return marcadas;
        }

        private static bool LeCorresponde(RegistroPesada registro, string destino)
        {
            return string.IsNullOrEmpty(registro.Destino) || string.Equals(registro.Destino, destino, StringComparison.Ordinal);
        }

        private static string Serie(RegistroPesada registro)
        {
            return registro.ConPantalla ? registro.Destino ?? string.Empty : string.Empty;
        }

        private void Escribir(RegistroPesada registro)
        {
            // "2026-12-26T10:00:00.000" -> 20261226
            string dia = registro.Desde.Substring(0, 10).Replace("-", string.Empty);
            File.AppendAllText(Path.Combine(_carpeta, "pesadas-" + dia + ".jsonl"), Texto(registro) + Environment.NewLine, new UTF8Encoding(false));
        }

        private string RutaEstado { get { return Path.Combine(_carpeta, "estado.json"); } }

        private void CargarEstado(Dictionary<string, long> maximos)
        {
            _estado = File.Exists(RutaEstado) ? Leer<EstadoHistorial>(File.ReadAllText(RutaEstado, Encoding.UTF8)) : null;
            Guid codigo;
            bool nuevo = _estado == null || !Guid.TryParse(_estado.Instalacion, out codigo);
            if (nuevo)
            {
                // Sin estado (primera vez, o lo borraron): codigo de instalacion nuevo. El servidor lo ve como historial reiniciado.
                _estado = new EstadoHistorial { Instalacion = Guid.NewGuid().ToString() };
            }
            _estado.Series = _estado.Series ?? new List<SerieNumeros>();
            foreach (var maximo in maximos)
            {
                var serie = _estado.Series.FirstOrDefault(s => s.Destino == maximo.Key);
                if (serie == null) _estado.Series.Add(new SerieNumeros { Destino = maximo.Key, Ultimo = maximo.Value });
                else serie.Ultimo = Math.Max(serie.Ultimo, maximo.Value);
            }
            if (nuevo) GuardarEstado();
        }

        // Se escribe aparte y se reemplaza: un corte de luz a mitad de la escritura no deja el estado roto.
        private void GuardarEstado()
        {
            string temporal = RutaEstado + ".tmp";
            File.WriteAllText(temporal, Texto(_estado), new UTF8Encoding(false));
            if (File.Exists(RutaEstado)) File.Replace(temporal, RutaEstado, null);
            else File.Move(temporal, RutaEstado);
        }

        // Borra los archivos de mas de DiasRetencion dias; corre como mucho una vez por hora.
        private void LimpiarViejos(DateTime ahora)
        {
            if (Math.Abs((ahora - _ultimaLimpieza).TotalHours) < 1) return;
            _ultimaLimpieza = ahora;
            string limite = ahora.Date.AddDays(-DiasRetencion).ToString(FormatoDia, CultureInfo.InvariantCulture);
            foreach (string archivo in Directory.GetFiles(_carpeta, "pesadas-*.jsonl"))
            {
                string dia = Path.GetFileNameWithoutExtension(archivo).Substring("pesadas-".Length);
                if (string.CompareOrdinal(dia, limite) < 0) File.Delete(archivo);
            }
            string limiteHora = ahora.Date.AddDays(-DiasRetencion).ToString(RegistroPesada.FormatoHora, CultureInfo.InvariantCulture);
            foreach (string id in _pendientes.Values.Where(r => string.CompareOrdinal(r.Desde, limiteHora) < 0).Select(r => r.Id).ToList())
            {
                _pendientes.Remove(id);
            }
        }

        private static string Texto<T>(T valor)
        {
            using (var memoria = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(T)).WriteObject(memoria, valor);
                return Encoding.UTF8.GetString(memoria.ToArray());
            }
        }

        // null si el texto no es un objeto valido (linea cortada).
        private static T Leer<T>(string texto) where T : class
        {
            if (string.IsNullOrWhiteSpace(texto)) return null;
            try
            {
                using (var memoria = new MemoryStream(Encoding.UTF8.GetBytes(texto)))
                {
                    return new DataContractJsonSerializer(typeof(T)).ReadObject(memoria) as T;
                }
            }
            catch (SerializationException)
            {
                return null; // lo cuenta y avisa quien llama
            }
        }
    }
}
