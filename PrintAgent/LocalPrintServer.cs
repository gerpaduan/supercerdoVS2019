using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using CarniSys.Agentes.Comun;

namespace CarniSys.PrintAgent
{
    internal sealed class LocalPrintServer : IDisposable
    {
        // Puerto fijo del agente: lo usan ticket-print.js y la deteccion de agentes de WebCore.
        public const int Puerto = 18777;

        // Timeout de lectura/escritura por conexion. 2026-12-10: Chrome abre conexiones que nunca mandan el pedido (preconexion);
        // con un solo hilo y sin timeout, una de esas dejaba el agente colgado para siempre. Mismo arreglo que el agente de balanza (2026-11-20).
        private const int ClienteTimeoutMs = 2000;

        // Las conexiones se atienden en paralelo; la config se guarda de a una (los tickets van de a uno por EscPosTicketPrinter).
        private readonly object _bloqueoImpresora = new object();

        // Avisa al contexto de la bandeja si cada ticket salio (true) o no (false, con el motivo): colorea el icono.
        private readonly Action<bool, string, string> _alImprimir;
        private readonly Func<AgentConfig> _getConfig;
        private readonly Action<AgentConfig> _saveConfig;
        private readonly JavaScriptSerializer _serializer;
        private TcpListener _listener;
        private bool _running;
        private Thread _worker;

        public LocalPrintServer(Action<bool, string, string> alImprimir, Func<AgentConfig> getConfig, Action<AgentConfig> saveConfig)
        {
            _alImprimir = alImprimir;
            _getConfig = getConfig;
            _saveConfig = saveConfig;
            _serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        }

        public void Start()
        {
            _listener = new TcpListener(IPAddress.Loopback, Puerto);
            _listener.Start();
            _running = true;
            _worker = new Thread(ListenLoop);
            _worker.IsBackground = true;
            _worker.Start();
        }

        public static List<PrinterInfo> GetInstalledPrinters()
        {
            string defaultPrinter = new PrinterSettings().PrinterName;
            return PrinterSettings.InstalledPrinters
                .Cast<string>()
                .Select(name => new PrinterInfo
                {
                    Name = name,
                    IsDefault = string.Equals(name, defaultPrinter, StringComparison.OrdinalIgnoreCase)
                })
                .OrderByDescending(x => x.IsDefault)
                .ThenBy(x => x.Name)
                .ToList();
        }

        // Mismo query WMI que Utilidades/Util_Form.cs (GetCPUId()) -- duplicado a proposito en vez
        // de referenciar el proyecto Utilidades completo, para mantener este agente minimo (unica
        // referencia extra hoy es System.Web.Extensions). Usado para "dispositivos seguros"
        // (Web/Controllers/DispositivosSegurosController.cs): identifica la PC por el ProcessorId,
        // no por IP (la IP cambia; el CPU ID no).
        private static string GetCpuId()
        {
            try
            {
                var mc = new ManagementClass("Win32_Processor");
                foreach (ManagementObject mo in mc.GetInstances())
                {
                    var value = mo.Properties["ProcessorId"].Value;
                    if (value != null && !string.IsNullOrWhiteSpace(value.ToString()))
                        return value.ToString();
                }

                return null;
            }
            catch
            {
                return null;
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
                    if (!_running) break;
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
                    // Timeout o cliente que corto la conexion (preconexion de Chrome, pestaña cerrada): no hay a quien responder.
                    AgentLog.Warn("HTTP: conexion descartada: " + ex.Message);
                }
                catch (Exception ex)
                {
                    AgentLog.Error("HTTP: error atendiendo un pedido.", ex);
                    try
                    {
                        WriteJson(client.GetStream(), new { ok = false, message = ex.Message }, 500);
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
                    WriteJson(stream, new { ok = false, message = "Solicitud inválida." }, 400);
                    return;
                }

                string[] parts = requestLine.Split(' ');
                if (parts.Length < 2)
                {
                    WriteJson(stream, new { ok = false, message = "Solicitud inválida." }, 400);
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
                // Origin lo pone el navegador (la pagina no lo puede cambiar): la firma de identidad lo incluye.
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

                string body = "";
                if (contentLength > 0)
                {
                    char[] buffer = new char[contentLength];
                    int read = 0;
                    while (read < contentLength)
                    {
                        int chunk = reader.Read(buffer, read, contentLength - read);
                        if (chunk <= 0) break;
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

            // Deteccion del agente (misma forma que el de balanza): la usan Utilidades y agentes-locales.js para saber si esta
            // instalado y en que version. /health se mantiene igual porque lo usa ticket-print.js.
            if (path == "/status")
            {
                WriteJson(stream, new
                {
                    ok = true,
                    app = "CarniSys.PrintAgent",
                    version = AgentPaths.Version(),
                    // Desde 2.3.0 (2026-12-19), igual que el de balanza: estado de la actualizacion, agentes que puede instalar
                    // (POST /instalar-agente) y estado de esa instalacion.
                    actualizacion = InstalacionRemota.EstadoActualizacion(),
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

            // POST /instalar-agente?agente=balanza (2026-12-19): baja e instala el agente de balanza con las mismas reglas que
            // /actualizar. Asi la PC pasa por el navegador (y sus avisos) una sola vez. Avance en /status -> instalacion.
            if (path == "/instalar-agente" && method == "POST")
            {
                string motivo;
                bool aceptada = InstalacionRemota.IniciarInstalacion(InstalacionRemota.AgenteDeQuery(query), origin, OrigenesPermitidos(), out motivo);
                WriteJson(stream, new { ok = aceptada, mensaje = motivo, version = AgentPaths.Version() }, aceptada ? 202 : 403);
                return;
            }

            if (path == "/health")
            {
                var config = _getConfig();
                WriteJson(stream, new
                {
                    ok = true,
                    app = "CarniSys.PrintAgent",
                    printerName = config != null ? config.PrinterName : "",
                    ticketMm = config != null ? config.TicketMm : 58
                });
                return;
            }

            if (path == "/device-id")
            {
                string deviceId = GetCpuId();
                WriteJson(stream, new
                {
                    ok = !string.IsNullOrEmpty(deviceId),
                    deviceId = deviceId ?? ""
                });
                return;
            }

            // Identidad propia de la PC (2026-12-16, ver IdentidadEquipo.cs): firma el desafio del servidor con la clave de
            // esta PC. Sin encabezado Origin (no viene de un navegador) no se firma.
            if (path == "/identidad/firmar" && method == "POST")
            {
                var req = Deserialize<FirmaIdentidadRequest>(body);
                string desafio = req != null ? req.Desafio : null;
                if (!IdentidadEquipo.OrigenValido(origin) || !IdentidadEquipo.DesafioValido(desafio))
                {
                    WriteJson(stream, new { ok = false, message = "Pedido de identidad inválido." }, 400);
                    return;
                }

                var firma = IdentidadEquipo.FirmarDesafio(AgentPaths.NombreClaveIdentidad(), origin, desafio);
                WriteJson(stream, new
                {
                    ok = true,
                    clave = IdentidadEquipo.Base64Url(firma.ClavePublica),
                    firma = IdentidadEquipo.Base64Url(firma.Valor),
                    origen = origin
                });
                return;
            }

            if (path == "/printers")
            {
                WriteJson(stream, new
                {
                    ok = true,
                    items = GetInstalledPrinters()
                });
                return;
            }

            if (path == "/config" && method == "GET")
            {
                var config = _getConfig() ?? new AgentConfig();
                WriteJson(stream, new
                {
                    ok = true,
                    printerName = config.PrinterName ?? "",
                    ticketMm = config.TicketMm
                });
                return;
            }

            if (path == "/config" && method == "POST")
            {
                var req = Deserialize<SaveConfigRequest>(body);
                var config = new AgentConfig
                {
                    PrinterName = req != null ? req.PrinterName : "",
                    TicketMm = req != null && req.TicketMm == 80 ? 80 : 58
                };
                lock (_bloqueoImpresora)
                {
                    _saveConfig(config);
                }
                WriteJson(stream, new { ok = true });
                return;
            }

            if (path == "/print/expendio" && method == "POST")
            {
                var req = Deserialize<TicketPrintRequest>(body);
                var config = _getConfig();
                string impresora = req != null && !string.IsNullOrWhiteSpace(req.PrinterName) ? req.PrinterName : config != null ? config.PrinterName : null;
                try
                {
                    EscPosTicketPrinter.Print(req, config);
                }
                catch (Exception ex)
                {
                    // Se avisa a la bandeja y se propaga: AtenderCliente lo loguea y responde 500 a la web (que cae al dialogo del navegador).
                    _alImprimir(false, impresora, ex.Message);
                    throw;
                }
                _alImprimir(true, impresora, null);
                WriteJson(stream, new { ok = true });
                return;
            }

            WriteJson(stream, new { ok = false, message = "Operación no soportada." }, 404);
        }

        // Sitios autorizados a pedir /actualizar e /instalar-agente (config.json -> actualizacion.origenesPermitidos).
        private System.Collections.Generic.IEnumerable<string> OrigenesPermitidos()
        {
            var config = _getConfig();
            return config != null && config.Actualizacion != null ? config.Actualizacion.OrigenesPermitidos : null;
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
                statusCode == 403 ? "Forbidden" : "Internal Server Error";

            string headers =
                "HTTP/1.1 " + statusCode + " " + statusText + "\r\n" +
                "Content-Type: application/json; charset=utf-8\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Headers: Content-Type\r\n" +
                "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                // Chrome pide este permiso para que un sitio publico (https) hable con 127.0.0.1 (Private Network Access).
                "Access-Control-Allow-Private-Network: true\r\n" +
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
    }
}
