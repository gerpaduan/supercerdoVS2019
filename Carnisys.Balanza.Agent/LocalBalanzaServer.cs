using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using CarniSys.Agentes.Comun;

namespace Carnisys.Balanza.Agent
{
    // Servidor HTTP minimo en 127.0.0.1 (puerto de config, 5100 por defecto) que consumen las pantallas web: /status, /peso,
    // /config, /puertos, /probar, y desde 2.4.0 /pesadas (historial de pesadas). 2026-11-20: cada conexion se atiende en el ThreadPool con timeouts de lectura/escritura, asi
    // un cliente que abre el socket y no manda nada ya no deja colgado al agente entero (todas las pantallas sin peso nuevo).
    internal sealed class LocalBalanzaServer : IDisposable
    {
        // Tiempo maximo para recibir el pedido o enviar la respuesta; los pedidos del navegador tardan milisegundos.
        private const int ClienteTimeoutMs = 2000;

        private readonly JavaScriptSerializer _serializer;
        private readonly Func<AgentConfig> _getConfig;
        private readonly Action<AgentConfig> _saveConfig;
        private readonly Func<LecturaPeso> _getLectura;
        private readonly Func<string[]> _getPuertos;
        private readonly Func<BalanzaConfig, LecturaPeso> _probarLectura;
        // Lecturas guardadas posteriores a una secuencia (/peso?desde=, 2026-12-12). Puede ser null: /peso responde como siempre.
        private readonly Func<long, LecturaPeso[]> _getRecientes;
        // Historial de pesadas (2026-12-26). null: /peso responde como siempre y /pesadas no existe.
        private readonly RegistradorPesadas _pesadas;
        private readonly Action<string> _notify;
        private readonly int _port;
        private TcpListener _listener;
        private bool _running;
        private System.Threading.Thread _worker;

        public LocalBalanzaServer(
            int port,
            Func<AgentConfig> getConfig,
            Action<AgentConfig> saveConfig,
            Func<LecturaPeso> getLectura,
            Func<string[]> getPuertos,
            Func<BalanzaConfig, LecturaPeso> probarLectura,
            Action<string> notify,
            Func<long, LecturaPeso[]> getRecientes = null,
            RegistradorPesadas pesadas = null)
        {
            _pesadas = pesadas;
            _port = port;
            _getConfig = getConfig;
            _saveConfig = saveConfig;
            _getLectura = getLectura;
            _getPuertos = getPuertos;
            _probarLectura = probarLectura;
            _notify = notify;
            _getRecientes = getRecientes;
            _serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Parse("127.0.0.1"), _port);
            _listener.Start();
            NoHeredable(_listener.Server.Handle);
            _running = true;
            _worker = new System.Threading.Thread(ListenLoop)
            {
                IsBackground = true,
                Name = "Carnisys.Balanza.Http"
            };
            _worker.Start();
        }

        // .NET Framework crea los sockets como heredables: un proceso hijo (el instalador al actualizar) heredaba el socket de escucha y
        // mantenia el puerto tomado despues de cerrarse este agente. Se marca como no heredable.
        private const uint HandleFlagInherit = 0x00000001;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

        private static void NoHeredable(IntPtr handle)
        {
            if (!SetHandleInformation(handle, HandleFlagInherit, 0))
            {
                AgentLog.Warn("No se pudo marcar el socket como no heredable (error " + System.Runtime.InteropServices.Marshal.GetLastWin32Error() + ").");
            }
        }

        private void ListenLoop()
        {
            while (_running && _listener != null)
            {
                TcpClient client = null;
                try
                {
                    client = _listener.AcceptTcpClient();
                }
                catch (Exception ex)
                {
                    if (!_running)
                    {
                        break;
                    }

                    AgentLog.Warn("HTTP: fallo al aceptar una conexion: " + ex.Message);
                    continue;
                }

                client.ReceiveTimeout = ClienteTimeoutMs;
                client.SendTimeout = ClienteTimeoutMs;
                ThreadPool.QueueUserWorkItem(AtenderCliente, client);
            }
        }

        // Atiende una conexion (en un hilo del ThreadPool). Un pedido que no llega a tiempo corta por ReceiveTimeout y se descarta.
        private void AtenderCliente(object estado)
        {
            var client = (TcpClient)estado;
            using (client)
            {
                try
                {
                    HandleClient(client);
                }
                catch (IOException ex)
                {
                    // Timeout o cliente que corto la conexion (pestaña cerrada a mitad del pedido): no hay a quien responder.
                    AgentLog.Warn("HTTP: conexion descartada: " + ex.Message);
                }
                catch (Exception ex)
                {
                    AgentLog.Error("HTTP: error atendiendo un pedido.", ex);
                    try
                    {
                        WriteJson(client.GetStream(), new { ok = false, error = ex.Message }, 500);
                    }
                    catch (Exception exRespuesta)
                    {
                        AgentLog.Warn("HTTP: no se pudo enviar el error al cliente: " + exRespuesta.Message);
                    }
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8, false, 8192, true))
            {
                string requestLine = reader.ReadLine();
                if (string.IsNullOrWhiteSpace(requestLine))
                {
                    WriteJson(stream, new { ok = false, error = "Solicitud inválida." }, 400);
                    return;
                }

                string[] parts = requestLine.Split(' ');
                if (parts.Length < 2)
                {
                    WriteJson(stream, new { ok = false, error = "Solicitud inválida." }, 400);
                    return;
                }

                string method = parts[0].Trim().ToUpperInvariant();
                string rawPath = parts[1].Trim();
                string path = rawPath;
                int queryIndex = rawPath.IndexOf('?');
                if (queryIndex >= 0)
                {
                    path = rawPath.Substring(0, queryIndex);
                }

                int contentLength = 0;
                string origin = null;
                string line;
                while (!string.IsNullOrEmpty(line = reader.ReadLine()))
                {
                    if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(line.Substring("Content-Length:".Length).Trim(), out contentLength);
                    }
                    else if (line.StartsWith("Origin:", StringComparison.OrdinalIgnoreCase))
                    {
                        origin = line.Substring("Origin:".Length).Trim();
                    }
                }

                string body = string.Empty;
                if (contentLength > 0)
                {
                    char[] buffer = new char[contentLength];
                    int read = 0;
                    while (read < contentLength)
                    {
                        int chunk = reader.Read(buffer, read, contentLength - read);
                        if (chunk <= 0)
                        {
                            break;
                        }

                        read += chunk;
                    }

                    body = new string(buffer, 0, read);
                }

                string query = queryIndex >= 0 ? rawPath.Substring(queryIndex + 1) : string.Empty;
                HandleRequest(stream, method, path.ToLowerInvariant(), query, body, origin);
            }
        }

        private void HandleRequest(Stream stream, string method, string path, string query, string body, string origin)
        {
            if (method == "OPTIONS")
            {
                WriteJson(stream, new { ok = true });
                return;
            }

            if (path == "/status")
            {
                var config = _getConfig();
                var lectura = _getLectura();
                WriteJson(stream, new
                {
                    ok = true,
                    app = "Carnisys.Balanza.Agent",
                    host = "127.0.0.1",
                    port = config.Api.Port,
                    configurada = !string.IsNullOrWhiteSpace(config.Balanza.Puerto),
                    disponible = lectura.Ok,
                    conectada = lectura.Conectada,
                    marca = config.Balanza.Marca,
                    modelo = config.Balanza.Modelo,
                    puerto = config.Balanza.Puerto,
                    error = lectura.Error,
                    fechaHora = lectura.FechaHora.ToString("yyyy-MM-ddTHH:mm:ss"),
                    edadMs = lectura.EdadMs,
                    secuencia = lectura.Secuencia,
                    // Version del agente y estado de la actualizacion en curso: la web decide si ofrece Instalar o Actualizar.
                    version = AgentPaths.Version(),
                    actualizacion = InstalacionRemota.EstadoActualizacion(),
                    // Desde 2.3.0 (2026-12-19): agentes que este puede instalar (POST /instalar-agente) y estado de esa instalacion.
                    puedeInstalar = InstalacionRemota.AgentesInstalables(),
                    instalacion = InstalacionRemota.EstadoInstalacion()
                });
                return;
            }

            // La web pide actualizar (solo desde un Origin permitido en config.json; ver InstalacionRemota). Responde enseguida y
            // sigue en segundo plano: la web consulta el avance en /status.
            if (path == "/actualizar" && method == "POST")
            {
                string motivo;
                bool aceptada = InstalacionRemota.IniciarActualizacion(origin, OrigenesPermitidos(), out motivo);
                WriteJson(stream, new { ok = aceptada, mensaje = motivo, version = AgentPaths.Version() }, aceptada ? 202 : 403);
                return;
            }

            // POST /instalar-agente?agente=impresion (2026-12-19): baja e instala el agente de impresion con las mismas reglas que
            // /actualizar. Asi la PC pasa por el navegador (y sus avisos) una sola vez. Avance en /status -> instalacion.
            if (path == "/instalar-agente" && method == "POST")
            {
                string motivo;
                bool aceptada = InstalacionRemota.IniciarInstalacion(InstalacionRemota.AgenteDeQuery(query), origin, OrigenesPermitidos(), out motivo);
                WriteJson(stream, new { ok = aceptada, mensaje = motivo, version = AgentPaths.Version() }, aceptada ? 202 : 403);
                return;
            }

            // /peso?desde=<secuencia> (2026-12-12): ademas de la ultima lectura manda "recientes", las lecturas guardadas posteriores
            // a esa secuencia (la ultima incluida). Sin "desde" la respuesta es exactamente la de siempre.
            if (path == "/peso")
            {
                long desde;
                AnotarContexto(query, origin);
                var lectura = _getLectura();
                if (_getRecientes != null && TryParseDesde(query, out desde))
                {
                    WriteJson(stream, ToPesoPayloadConRecientes(lectura, _getRecientes(desde)));
                }
                else
                {
                    WriteJson(stream, ToPesoPayload(lectura));
                }
                return;
            }

            // GET /pesadas?empresa=9 y POST /pesadas/entregadas?empresa=9 {ids:[...]} (2026-12-26): la web sube al servidor las pesadas
            // que faltan y confirma cuales llegaron. Solo desde los sitios permitidos (la misma lista que /actualizar).
            if (_pesadas != null && (path == "/pesadas" && method == "GET" || path == "/pesadas/entregadas" && method == "POST"))
            {
                string sitio = OrigenPermitido(origin);
                string empresa;
                Parametros(query).TryGetValue("empresa", out empresa);
                string destino = ContextoPesada.ClaveDestino(sitio, empresa);
                if (destino == null)
                {
                    WriteJson(stream, new { ok = false, error = "Este sitio no está autorizado para leer las pesadas." }, 403);
                    return;
                }

                if (method == "POST")
                {
                    var pedido = Deserialize<EntregadasRequest>(body);
                    WriteJson(stream, new { ok = true, marcadas = _pesadas.MarcarEntregadas(pedido != null ? pedido.Ids : null, destino) });
                    return;
                }

                WriteJson(stream, new
                {
                    ok = true,
                    instalacion = _pesadas.Instalacion,
                    equipo = Environment.MachineName,
                    // Hora de esta PC: el servidor la compara con la suya para corregir un reloj mal puesto.
                    ahora = DateTime.Now.ToString(RegistroPesada.FormatoHora, System.Globalization.CultureInfo.InvariantCulture),
                    pesadas = _pesadas.Pendientes(destino).Select(p => new
                    {
                        id = p.Id,
                        numero = p.Numero,
                        conPantalla = p.ConPantalla,
                        desde = p.Desde,
                        hasta = p.Hasta,
                        peso = p.Peso,
                        tramos = p.Tramos,
                        marca = p.Marca,
                        pantalla = p.Pantalla,
                        idSucursal = p.IdSucursal,
                        idUsuario = p.IdUsuario,
                        productos = p.Productos
                    }).ToArray()
                });
                return;
            }

            if (path == "/config" && method == "GET")
            {
                var config = _getConfig();
                WriteJson(stream, new
                {
                    ok = true,
                    balanza = config.Balanza,
                    api = config.Api
                });
                return;
            }

            if (path == "/config" && method == "POST")
            {
                var req = Deserialize<SaveConfigRequest>(body) ?? new SaveConfigRequest();
                var current = _getConfig();
                var next = new AgentConfig
                {
                    Actualizacion = current.Actualizacion,
                    Balanza = ConfigStore.NormalizeBalanza(req.Balanza ?? new BalanzaConfig
                    {
                        Marca = req.Marca,
                        Modelo = req.Modelo,
                        Puerto = req.Puerto,
                        BaudRate = req.BaudRate,
                        DataBits = req.DataBits,
                        Parity = req.Parity,
                        StopBits = req.StopBits,
                        IntervaloLecturaMs = req.IntervaloLecturaMs
                    }),
                    Api = ConfigStore.NormalizeApi(req.Api ?? current.Api)
                };

                _saveConfig(next);
                _notify("Configuración de balanza guardada.");

                WriteJson(stream, new
                {
                    ok = true,
                    mensaje = "Configuración guardada.",
                    balanza = next.Balanza,
                    api = next.Api
                });
                return;
            }

            if (path == "/puertos")
            {
                WriteJson(stream, new
                {
                    ok = true,
                    puertos = _getPuertos()
                });
                return;
            }

            if (path == "/probar" && method == "POST")
            {
                var req = Deserialize<ProbeRequest>(body) ?? new ProbeRequest();
                var config = ConfigStore.NormalizeBalanza(new BalanzaConfig
                {
                    Marca = req.Marca,
                    Modelo = req.Modelo,
                    Puerto = req.Puerto,
                    BaudRate = req.BaudRate,
                    DataBits = req.DataBits,
                    Parity = req.Parity,
                    StopBits = req.StopBits,
                    IntervaloLecturaMs = req.IntervaloLecturaMs
                });

                var lectura = _probarLectura(config);
                WriteJson(stream, new
                {
                    ok = lectura.Ok,
                    conectada = lectura.Conectada,
                    peso = lectura.Peso,
                    pesoDisplay = lectura.PesoDisplay,
                    mensaje = lectura.Ok ? "Lectura correcta" : (lectura.Error ?? ("No se pudo leer desde " + config.Puerto))
                });
                return;
            }

            WriteJson(stream, new { ok = false, error = "Operación no soportada." }, 404);
        }

        // La pantalla cuenta en /peso quien opera y que producto tiene elegido. De un sitio que no esta permitido se ignora: podria
        // anotar una pesada a nombre de otro. El peso se le responde igual que siempre.
        private void AnotarContexto(string query, string origin)
        {
            if (_pesadas == null || query.IndexOf("quien=", StringComparison.Ordinal) < 0) return;
            string sitio = OrigenPermitido(origin);
            if (sitio != null) _pesadas.ActualizarContexto(ContextoPesada.Leer(sitio, Parametros(query)), BalanzaReaderService.RelojMs());
        }

        // Sitio del pedido normalizado, o null si no vino o no esta permitido.
        private string OrigenPermitido(string origin)
        {
            string sitio, motivo;
            return !string.IsNullOrWhiteSpace(origin) && VerificacionAgentes.ResolverOrigen(origin, OrigenesPermitidos(), out sitio, out motivo)
                ? sitio
                : null;
        }

        private static System.Collections.Generic.Dictionary<string, string> Parametros(string query)
        {
            var parametros = new System.Collections.Generic.Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string par in (query ?? string.Empty).Split('&'))
            {
                int igual = par.IndexOf('=');
                if (igual > 0) parametros[par.Substring(0, igual)] = Uri.UnescapeDataString(par.Substring(igual + 1));
            }
            return parametros;
        }

        // Sitios autorizados a pedir /actualizar e /instalar-agente (config.json -> actualizacion.origenesPermitidos).
        private System.Collections.Generic.IEnumerable<string> OrigenesPermitidos()
        {
            var config = _getConfig();
            return config != null && config.Actualizacion != null ? config.Actualizacion.OrigenesPermitidos : null;
        }

        // Parametro "desde" de la query (entero >= 0); cualquier otra cosa se ignora y /peso responde como siempre.
        private static bool TryParseDesde(string query, out long desde)
        {
            desde = 0;
            if (string.IsNullOrEmpty(query)) return false;
            foreach (string par in query.Split('&'))
            {
                if (par.StartsWith("desde=", StringComparison.OrdinalIgnoreCase))
                {
                    return long.TryParse(par.Substring("desde=".Length), System.Globalization.NumberStyles.None,
                        System.Globalization.CultureInfo.InvariantCulture, out desde);
                }
            }
            return false;
        }

        // La respuesta de siempre mas "recientes": cada lectura guardada con lo justo para el detector de tara de la web. Se parte
        // del mismo ToPesoPayload (ida y vuelta por el serializador) para que los campos de siempre salgan de un solo lugar.
        private object ToPesoPayloadConRecientes(LecturaPeso lectura, LecturaPeso[] recientes)
        {
            var payload = (System.Collections.Generic.IDictionary<string, object>)_serializer.DeserializeObject(_serializer.Serialize(ToPesoPayload(lectura)));
            payload["recientes"] = (recientes ?? new LecturaPeso[0]).Select(r => new
            {
                secuencia = r.Secuencia,
                ok = r.Ok,
                conectada = r.Conectada,
                peso = r.Peso,
                inestable = r.Inestable,
                edadMs = r.EdadMs,
                error = r.Error,
                codigo = r.Codigo
            }).ToArray();
            return payload;
        }

        private object ToPesoPayload(LecturaPeso lectura)
        {
            return new
            {
                ok = lectura.Ok,
                conectada = lectura.Conectada,
                peso = lectura.Peso,
                pesoTexto = lectura.PesoTexto,
                pesoDisplay = lectura.PesoDisplay,
                unidad = string.IsNullOrWhiteSpace(lectura.Unidad) ? "kg" : lectura.Unidad,
                estable = lectura.Estable,
                inestable = lectura.Inestable,
                negativo = lectura.Negativo,
                marca = lectura.Marca ?? string.Empty,
                modelo = lectura.Modelo ?? string.Empty,
                puerto = lectura.Puerto ?? string.Empty,
                raw = lectura.Raw ?? string.Empty,
                fechaHora = lectura.FechaHora.ToString("yyyy-MM-ddTHH:mm:ss"),
                // Antiguedad (ms) de la lectura al servirla y numero de lectura: la web descarta pesos viejos con edadMs.
                edadMs = lectura.EdadMs,
                secuencia = lectura.Secuencia,
                error = lectura.Error,
                // Codigo de error de la balanza ("E3") o null (agente 2.2+).
                codigo = lectura.Codigo,
                // Codigo de la pesada en curso (agente 2.4+) o null con el plato vacio: la pantalla lo guarda con la linea.
                pesada = _pesadas != null ? _pesadas.IdActual : null
            };
        }

        private T Deserialize<T>(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return default(T);
            }

            return _serializer.Deserialize<T>(raw);
        }

        private void WriteJson(Stream stream, object data, int statusCode = 200)
        {
            byte[] bodyBytes = Encoding.UTF8.GetBytes(_serializer.Serialize(data));
            string statusText = statusCode == 200 ? "OK" :
                statusCode == 404 ? "Not Found" :
                statusCode == 400 ? "Bad Request" :
                statusCode == 202 ? "Accepted" :
                statusCode == 403 ? "Forbidden" :
                "Internal Server Error";

            string headers =
                "HTTP/1.1 " + statusCode + " " + statusText + "\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Headers: Content-Type\r\n" +
                "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                "Access-Control-Allow-Private-Network: true\r\n" +
                "Cache-Control: no-store\r\n" +
                "Content-Length: " + bodyBytes.Length + "\r\n" +
                "Connection: close\r\n\r\n";

            byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            stream.Write(bodyBytes, 0, bodyBytes.Length);
            stream.Flush();
        }

        public void Dispose()
        {
            _running = false;
            if (_listener != null)
            {
                try { _listener.Stop(); } catch { }
                _listener = null;
            }
        }

        private sealed class SaveConfigRequest
        {
            public BalanzaConfig Balanza { get; set; }
            public ApiConfig Api { get; set; }
            public string Marca { get; set; }
            public string Modelo { get; set; }
            public string Puerto { get; set; }
            public int BaudRate { get; set; }
            public int DataBits { get; set; }
            public string Parity { get; set; }
            public string StopBits { get; set; }
            public int IntervaloLecturaMs { get; set; }
        }

        private sealed class EntregadasRequest
        {
            public string[] Ids { get; set; }
        }

        private sealed class ProbeRequest
        {
            public string Marca { get; set; }
            public string Modelo { get; set; }
            public string Puerto { get; set; }
            public int BaudRate { get; set; }
            public int DataBits { get; set; }
            public string Parity { get; set; }
            public string StopBits { get; set; }
            public int IntervaloLecturaMs { get; set; }
        }
    }
}
