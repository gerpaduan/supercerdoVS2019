using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace CarniSys.Agentes.Comun
{
    // Un agente baja e instala un agente de CarniSys (2026-12-19; archivo enlazado en los dos .csproj):
    //  - ACTUALIZARSE: POST /actualizar -> baja su propia version nueva (antes Carnisys.Balanza.Agent/Actualizador.cs, 2026-11-20);
    //  - INSTALAR AL OTRO: POST /instalar-agente {"agente":"impresion"|"balanza"} -> baja e instala el otro agente. Asi en una PC
    //    nueva solo el primer agente pasa por el navegador (aviso de Chrome/Edge y de Windows): lo que baja un programa no lleva la
    //    marca de «descargado de Internet», asi que no hay avisos.
    // Las dos usan las mismas reglas (VerificacionAgentes): pedido solo desde un Origin permitido en config.json, descarga solo de ese
    // origen (/Content/downloads/<Agente>.exe y .json), firma RSA con la clave embebida y version mas nueva que la instalada.
    // El .exe se guarda en <carpeta del agente destino>\actualizacion y se ejecuta con --actualizacion: como corre fuera de la
    // carpeta del agente es su instalador, que se instala sin esperar clics y se cierra solo. El agente destino borra esa carpeta al
    // arrancar (LimpiarRestos). Una operacion por vez: actualizarse cierra este agente y no debe pisarse con otra.
    internal static class InstalacionRemota
    {
        private const string RutaDescargas = "/Content/downloads/";
        private const string CarpetaDescarga = "actualizacion";
        private const string ArgumentoInstalacionAutomatica = "--actualizacion";
        private const int TamanoMaximoExe = 20 * 1024 * 1024;
        private const int TamanoMaximoManifiesto = 16 * 1024;
        private const int TimeoutMs = 30000;

        private static readonly object Sync = new object();
        private static int _enCurso;
        private static readonly Estado Actualizacion = new Estado(null);
        private static readonly Estado Instalacion = new Estado(null);

        // Lo fija cada agente al arrancar (Program.Main): cual es el propio, su version y el User-Agent de sus descargas.
        private static ArranqueAgentes.AgenteConocido _propio;
        private static Version _versionPropia;
        private static string _userAgent = "CarniSysAgente";

        public static void Configurar(ArranqueAgentes.AgenteConocido propio, Version versionPropia, string userAgent)
        {
            _propio = propio;
            _versionPropia = VerificacionAgentes.ParsearVersion(versionPropia != null ? versionPropia.ToString() : null);
            _userAgent = string.IsNullOrWhiteSpace(userAgent) ? _userAgent : userAgent;
        }

        // Agentes que este puede instalar (todos los conocidos menos el propio). Va en /status: la web sabe a quien pedirselo.
        public static string[] AgentesInstalables()
        {
            return ArranqueAgentes.Todos.Where(a => _propio == null || a.Nombre != _propio.Nombre).Select(a => a.Nombre).ToArray();
        }

        // Para /status: { estado, mensaje } (ninguna | verificando | descargando | instalando | al-dia | error).
        public static object EstadoActualizacion()
        {
            return Actualizacion.Leer();
        }

        // Para /status: { agente, estado, mensaje }.
        public static object EstadoInstalacion()
        {
            return Instalacion.Leer();
        }

        public static bool IniciarActualizacion(string origenPedido, IEnumerable<string> permitidos, out string motivo)
        {
            if (_propio == null)
            {
                motivo = "El agente no está preparado para actualizarse.";
                return false;
            }

            return Iniciar(_propio, Actualizacion, origenPedido, permitidos, out motivo);
        }

        // nombreAgente: "balanza" | "impresion" (el pedido no puede nombrar otro programa ni una URL).
        public static bool IniciarInstalacion(string nombreAgente, string origenPedido, IEnumerable<string> permitidos, out string motivo)
        {
            ArranqueAgentes.AgenteConocido destino = ArranqueAgentes.Todos.FirstOrDefault(
                a => string.Equals(a.Nombre, (nombreAgente ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase));
            if (destino == null || (_propio != null && destino.Nombre == _propio.Nombre))
            {
                motivo = "Agente desconocido.";
                return false;
            }

            return Iniciar(destino, Instalacion, origenPedido, permitidos, out motivo);
        }

        private static bool Iniciar(ArranqueAgentes.AgenteConocido destino, Estado estado, string origenPedido,
            IEnumerable<string> permitidos, out string motivo)
        {
            string origen;
            if (!VerificacionAgentes.ResolverOrigen(origenPedido, permitidos, out origen, out motivo))
            {
                ArranqueAgentes.LogWarn("Pedido para el agente de " + destino.Nombre + " rechazado (origen '" + origenPedido + "'): " + motivo);
                return false;
            }

            if (Interlocked.CompareExchange(ref _enCurso, 1, 0) != 0)
            {
                motivo = "Ya hay una instalación o actualización en curso.";
                return false;
            }

            estado.Agente = destino.Nombre;
            estado.Poner("verificando", "Buscando la versión publicada…", destino.Nombre);
            motivo = "Iniciado.";
            new Thread(() => Ejecutar(destino, estado, origen)) { IsBackground = true, Name = "CarniSys.Agentes.Instalacion" }.Start();
            return true;
        }

        private static void Ejecutar(ArranqueAgentes.AgenteConocido destino, Estado estado, string origen)
        {
            string carpeta = Path.Combine(destino.Carpeta, CarpetaDescarga);
            string archivoNuevo = Path.Combine(carpeta, destino.NombreExe);
            bool lanzado = false;
            try
            {
                Version instalada = VersionInstalada(destino);
                ManifiestoAgente manifiesto = DescargarManifiesto(origen, destino);
                Version publicada = manifiesto != null ? VerificacionAgentes.ParsearVersion(manifiesto.Version) : null;
                if (publicada == null)
                {
                    estado.Poner("error", "El servidor no publicó los datos del agente.", destino.Nombre);
                    return;
                }

                if (!VerificacionAgentes.EsMasNueva(publicada, instalada))
                {
                    // Ya esta instalado y al dia: si no estaba corriendo (por eso la web no lo vio), se lo levanta.
                    int levantados = EsPropio(destino) ? 0 : ArranqueAgentes.AsegurarAgentes();
                    estado.Poner("al-dia", "El agente de " + NombreVisible(destino) + " ya está instalado (" + instalada.ToString(3) + ")" +
                        (levantados > 0 ? "; se abrió." : "."), destino.Nombre);
                    return;
                }

                estado.Poner("descargando", "Descargando la versión " + manifiesto.Version + "…", destino.Nombre);
                byte[] datos = Descargar(origen + RutaDescargas + destino.NombreExe, TamanoMaximoExe);

                string error;
                if (!VerificacionAgentes.Verificar(datos, manifiesto, VerificacionAgentes.ClavePublicaXml, out error))
                {
                    estado.Poner("error", error, destino.Nombre);
                    return;
                }

                Directory.CreateDirectory(carpeta);
                File.WriteAllBytes(archivoNuevo, datos);

                // La version que vale es la del propio .exe firmado, no la del manifiesto (que no esta firmado).
                Version delArchivo = VerificacionAgentes.ParsearVersion(FileVersionInfo.GetVersionInfo(archivoNuevo).FileVersion);
                if (!VerificacionAgentes.EsMasNueva(delArchivo, instalada))
                {
                    estado.Poner("error", "El archivo descargado no es más nuevo que el instalado.", destino.Nombre);
                    BorrarSilencioso(archivoNuevo);
                    return;
                }

                estado.Poner("instalando", "Instalando la versión " + delArchivo.ToString(3) + "…", destino.Nombre);
                // UseShellExecute = true: el hijo NO hereda los handles de este proceso (si no, heredaba el socket de escucha y el puerto
                // quedaba tomado por una copia que nadie atiende). Hereda el entorno: en modo prueba sigue usando la carpeta de prueba.
                Process.Start(new ProcessStartInfo(archivoNuevo)
                {
                    Arguments = ArgumentoInstalacionAutomatica,
                    WorkingDirectory = carpeta,
                    UseShellExecute = true
                });
                lanzado = true;
                // Al actualizarse, el instalador le pide salir a este agente; al instalar al otro, la web detecta cuando responde.
                if (!EsPropio(destino))
                {
                    estado.Poner("instalado", "Se abrió el instalador del agente de " + NombreVisible(destino) + ".", destino.Nombre);
                }
            }
            catch (Exception ex)
            {
                ArranqueAgentes.LogError("Fallo la descarga del agente de " + destino.Nombre + ".", ex);
                estado.Poner("error", "No se pudo descargar el agente: " + ex.Message, destino.Nombre);
                if (!lanzado) BorrarSilencioso(archivoNuevo);
            }
            finally
            {
                // Al actualizarse queda "en curso" hasta que el instalador cierre este proceso: no se aceptan mas pedidos.
                if (!(lanzado && EsPropio(destino)))
                {
                    Interlocked.Exchange(ref _enCurso, 0);
                }
            }
        }

        // Nombre para los mensajes que muestra la web ("impresion" es la clave tecnica, sin tilde).
        private static string NombreVisible(ArranqueAgentes.AgenteConocido agente)
        {
            return agente.Nombre == "impresion" ? "impresión" : agente.Nombre;
        }

        private static bool EsPropio(ArranqueAgentes.AgenteConocido agente)
        {
            return _propio != null && agente.Nombre == _propio.Nombre;
        }

        // Version del agente instalado (null si no esta). La del propio es la del ensamblado en ejecucion; la del otro, la del .exe en
        // su carpeta de instalacion.
        private static Version VersionInstalada(ArranqueAgentes.AgenteConocido agente)
        {
            if (EsPropio(agente))
            {
                return _versionPropia;
            }

            string exe = agente.RutaExeInstalado;
            return File.Exists(exe) ? VerificacionAgentes.ParsearVersion(FileVersionInfo.GetVersionInfo(exe).FileVersion) : null;
        }

        private static ManifiestoAgente DescargarManifiesto(string origen, ArranqueAgentes.AgenteConocido destino)
        {
            string nombre = Path.GetFileNameWithoutExtension(destino.NombreExe) + ".json";
            byte[] datos = Descargar(origen + RutaDescargas + nombre, TamanoMaximoManifiesto);
            using (var memoria = new MemoryStream(datos))
            {
                return new DataContractJsonSerializer(typeof(ManifiestoAgente)).ReadObject(memoria) as ManifiestoAgente;
            }
        }

        private static byte[] Descargar(string url, int maximo)
        {
            var pedido = (HttpWebRequest)WebRequest.Create(url);
            pedido.Timeout = TimeoutMs;
            pedido.ReadWriteTimeout = TimeoutMs;
            pedido.AllowAutoRedirect = false; // una redireccion podria sacar la descarga del origen autorizado
            pedido.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.BypassCache);
            pedido.UserAgent = _userAgent;

            using (var respuesta = (HttpWebResponse)pedido.GetResponse())
            {
                if (respuesta.StatusCode != HttpStatusCode.OK)
                {
                    throw new IOException("El servidor respondió " + (int)respuesta.StatusCode + ".");
                }

                if (respuesta.ContentLength > maximo)
                {
                    throw new IOException("El archivo es más grande de lo esperado.");
                }

                using (var flujo = respuesta.GetResponseStream())
                using (var memoria = new MemoryStream())
                {
                    var buffer = new byte[81920];
                    int leidos;
                    while ((leidos = flujo.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        memoria.Write(buffer, 0, leidos);
                        if (memoria.Length > maximo)
                        {
                            throw new IOException("El archivo es más grande de lo esperado.");
                        }
                    }
                    return memoria.ToArray();
                }
            }
        }

        private static void BorrarSilencioso(string ruta)
        {
            try { if (File.Exists(ruta)) File.Delete(ruta); }
            catch (Exception ex) { ArranqueAgentes.LogWarn("No se pudo borrar " + ruta + ": " + ex.Message); }
        }

        // Valor de "agente" en la query de /instalar-agente ("agente=impresion"); null si no esta. Va por query (no por cuerpo JSON)
        // para que el pedido del navegador sea simple, como /actualizar.
        public static string AgenteDeQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (string par in query.Split('&'))
            {
                if (par.StartsWith("agente=", StringComparison.OrdinalIgnoreCase))
                {
                    return Uri.UnescapeDataString(par.Substring("agente=".Length));
                }
            }
            return null;
        }

        // Borra lo que dejo una descarga anterior en la carpeta del agente (el .exe ya instalado no la necesita). true cuando ya no queda
        // nada. Al arrancar el agente el instalador puede seguir abierto (corre desde esa carpeta): el agente reintenta cada tanto.
        public static bool LimpiarRestos(string carpetaAgente)
        {
            string carpeta = Path.Combine(carpetaAgente, CarpetaDescarga);
            try
            {
                if (Directory.Exists(carpeta))
                {
                    Directory.Delete(carpeta, true);
                }
                return true;
            }
            catch (IOException)
            {
                return false; // el instalador todavia no cerro: se vuelve a intentar
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        // Estado de una operacion, leido por /status desde otros hilos.
        private sealed class Estado
        {
            private string _estado = "ninguna";
            private string _mensaje = string.Empty;

            public Estado(string agente)
            {
                Agente = agente;
            }

            public string Agente { get; set; }

            public void Poner(string estado, string mensaje, string agente)
            {
                lock (Sync)
                {
                    _estado = estado;
                    _mensaje = mensaje ?? string.Empty;
                }
                ArranqueAgentes.LogInfo("Agente de " + agente + ": " + estado + (string.IsNullOrEmpty(mensaje) ? string.Empty : " - " + mensaje));
            }

            public object Leer()
            {
                lock (Sync)
                {
                    return new { agente = Agente, estado = _estado, mensaje = _mensaje };
                }
            }
        }
    }
}
