using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace CarniSys.Agentes.Comun
{
    // Arranque compartido de los agentes locales de CarniSys (balanza e impresion), 2026-12-09. Archivo enlazado en los dos .csproj.
    // Objetivo: si un agente ya se instalo en la PC, que siempre este levantado. Tres mecanismos, todos sin permisos de administrador:
    //  - enlace propio carnisys-agentes:// (HKCU\Software\Classes): la app web lo abre cuando no detecta un agente y Windows ejecuta
    //    "<exe> --asegurar", que levanta los agentes instalados que no estan corriendo;
    //  - vigilante: tarea programada del usuario que cada pocos minutos ejecuta lo mismo (cubre «Salir» y el inicio desactivado);
    //  - el inicio con Windows (clave Run) sigue en StartupRegistration de cada agente.
    // Detalle y desinstalacion manual: docs/06-datos-e-integraciones/balanzas-e-impresoras.md.
    internal static class ArranqueAgentes
    {
        public const string Protocolo = "carnisys-agentes";
        public const string NombreTarea = @"CarniSys\Vigilante de agentes";
        // Argumento del enlace y del vigilante: levanta los agentes instalados que falten y termina (nunca queda corriendo).
        public const string ArgAsegurar = "--asegurar";
        // Argumento de un agente lanzado en segundo plano (por --asegurar o el inicio con Windows): si ya hay otro corriendo, sale en
        // silencio en vez de abrir la ventana de configuracion.
        public const string ArgSegundoPlano = "--segundo-plano";
        // Cada cuanto el vigilante revisa que los agentes esten levantados.
        private const int IntervaloVigilanteMinutos = 2;
        private const int EsperaSchtasksMs = 15000;

        private static readonly string CarpetaRaiz = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CarniSys");

        // Agentes conocidos: carpeta de instalacion fija bajo %LocalAppData%\CarniSys y variable de entorno de modo prueba.
        public static readonly AgenteConocido Balanza =
            new AgenteConocido("balanza", "BalanzaAgent", "Carnisys.Balanza.Agent.exe", "Carnisys.Balanza.Agent", "CARNISYS_BALANZA_DIR");
        public static readonly AgenteConocido Impresion =
            new AgenteConocido("impresion", "PrintAgent", "CarniSys.PrintAgent.exe", "CarniSys.PrintAgent", "CARNISYS_PRINT_DIR");

        public static IEnumerable<AgenteConocido> Todos
        {
            get { yield return Balanza; yield return Impresion; }
        }

        // Registro lo provee cada agente (su AgentLog); si no se asigna, se descarta.
        public static Action<string> LogInfo = m => { };
        public static Action<string> LogWarn = m => { };
        public static Action<string, Exception> LogError = (m, e) => { };

        // Modo prueba: alguna variable de carpeta de prueba esta puesta. No se toca el registro ni las tareas de Windows, y --asegurar
        // solo considera los agentes con carpeta de prueba (nunca levanta los reales de la PC).
        public static bool ModoPrueba
        {
            get { return Todos.Any(a => a.EnModoPrueba); }
        }

        // ---- --asegurar ----

        // Levanta cada agente instalado que no este corriendo (con --segundo-plano) y devuelve cuantos lanzo. No espera a que arranquen.
        public static int AsegurarAgentes()
        {
            bool prueba = ModoPrueba;
            int lanzados = 0;
            foreach (AgenteConocido agente in Todos)
            {
                if (prueba && !agente.EnModoPrueba)
                {
                    continue;
                }

                string exe = agente.RutaExeInstalado;
                if (!File.Exists(exe))
                {
                    continue; // no instalado en esta PC
                }

                if (EstaCorriendo(agente, exe))
                {
                    continue;
                }

                try
                {
                    Process.Start(new ProcessStartInfo(exe)
                    {
                        Arguments = ArgSegundoPlano,
                        WorkingDirectory = agente.Carpeta,
                        // Sin heredar handles de quien lanza (el navegador o el Programador de tareas).
                        UseShellExecute = true
                    });
                    lanzados++;
                    LogInfo("Asegurar: se levanto el agente de " + agente.Nombre + ".");
                }
                catch (Exception ex)
                {
                    LogError("Asegurar: no se pudo levantar el agente de " + agente.Nombre + ".", ex);
                }
            }

            return lanzados;
        }

        // true si hay un proceso de ese agente corriendo desde esa ruta. Si no se puede leer la ruta de un proceso con el mismo
        // nombre (otro usuario, permisos), se lo cuenta como corriendo: mejor no lanzar un duplicado que choque con el puerto.
        // El propio proceso --asegurar no cuenta (es el mismo exe y termina enseguida): contarlo impedia relanzar al agente que asegura.
        private static bool EstaCorriendo(AgenteConocido agente, string exe)
        {
            int propio;
            using (Process actual = Process.GetCurrentProcess())
            {
                propio = actual.Id;
            }

            foreach (Process proceso in Process.GetProcessesByName(agente.NombreProceso))
            {
                using (proceso)
                {
                    if (proceso.Id == propio)
                    {
                        continue;
                    }

                    try
                    {
                        if (string.Equals(proceso.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                    catch (Exception)
                    {
                        if (!agente.EnModoPrueba)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        // ---- Enlace carnisys-agentes:// ----

        // Registra el enlace apuntando a exeInstalado si falta o si apunta a un exe que ya no existe. Si ya apunta al otro agente y ese
        // existe, se deja: cualquiera de los dos levanta a ambos (asi no se pisan en cada arranque).
        // La URL (%1) NO se pasa al exe: la unica accion posible es --asegurar, ningun sitio puede inyectar argumentos.
        public static void RegistrarEnlace(string exeInstalado)
        {
            if (ModoPrueba || string.IsNullOrWhiteSpace(exeInstalado))
            {
                return;
            }

            try
            {
                string comando = "\"" + exeInstalado + "\" " + ArgAsegurar;
                string claveBase = @"Software\Classes\" + Protocolo;

                using (var comandoActual = Registry.CurrentUser.OpenSubKey(claveBase + @"\shell\open\command"))
                {
                    string valor = comandoActual != null ? comandoActual.GetValue(null) as string : null;
                    string exeActual = ExeDeComando(valor);
                    if (string.Equals(valor, comando, StringComparison.OrdinalIgnoreCase) ||
                        (exeActual != null && EsAgenteConocido(exeActual) && File.Exists(exeActual)))
                    {
                        return;
                    }
                }

                using (var raiz = Registry.CurrentUser.CreateSubKey(claveBase))
                {
                    raiz.SetValue(null, "URL:CarniSys agentes");
                    raiz.SetValue("URL Protocol", string.Empty);
                    using (var icono = raiz.CreateSubKey("DefaultIcon"))
                    {
                        icono.SetValue(null, "\"" + exeInstalado + "\",0");
                    }
                    using (var cmd = raiz.CreateSubKey(@"shell\open\command"))
                    {
                        cmd.SetValue(null, comando);
                    }
                }

                LogInfo("Enlace " + Protocolo + ":// registrado.");
            }
            catch (Exception ex)
            {
                LogError("No se pudo registrar el enlace " + Protocolo + "://.", ex);
            }
        }

        // ---- Vigilante (tarea programada del usuario) ----

        // Crea la tarea del vigilante si falta o si su exe ya no existe. Lanza schtasks.exe: llamarlo fuera del hilo de la interfaz.
        // Solo disparador por tiempo (cada IntervaloVigilanteMinutos, indefinido): un usuario sin permisos de administrador puede
        // crearlo para si mismo; el inicio de sesion ya lo cubre la clave Run.
        public static void RegistrarVigilante(string exeInstalado)
        {
            if (ModoPrueba || string.IsNullOrWhiteSpace(exeInstalado))
            {
                return;
            }

            try
            {
                string exeActual = ExeDeTareaExistente();
                if (exeActual != null && EsAgenteConocido(exeActual) && File.Exists(exeActual))
                {
                    return;
                }

                string archivoXml = Path.Combine(Path.GetTempPath(), "carnisys-vigilante-" + Guid.NewGuid().ToString("N") + ".xml");
                try
                {
                    // schtasks /XML exige UTF-16.
                    File.WriteAllText(archivoXml, XmlTarea(exeInstalado), Encoding.Unicode);
                    ResultadoSchtasks r = EjecutarSchtasks("/Create /TN \"" + NombreTarea + "\" /XML \"" + archivoXml + "\" /F");
                    if (r.Codigo == 0)
                    {
                        LogInfo("Vigilante de agentes registrado (cada " + IntervaloVigilanteMinutos + " min).");
                    }
                    else
                    {
                        LogWarn("No se pudo registrar el vigilante de agentes (schtasks " + r.Codigo + "): " + r.Salida.Trim());
                    }
                }
                finally
                {
                    if (File.Exists(archivoXml)) File.Delete(archivoXml);
                }
            }
            catch (Exception ex)
            {
                LogError("No se pudo registrar el vigilante de agentes.", ex);
            }
        }

        // Ruta del exe de la tarea del vigilante, o null si no existe o no se pudo leer.
        private static string ExeDeTareaExistente()
        {
            ResultadoSchtasks r = EjecutarSchtasks("/Query /TN \"" + NombreTarea + "\" /XML");
            if (r.Codigo != 0 || string.IsNullOrWhiteSpace(r.Salida))
            {
                return null;
            }

            try
            {
                XDocument doc = XDocument.Parse(r.Salida.Trim());
                XElement comando = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Command");
                return comando != null ? comando.Value.Trim().Trim('"') : null;
            }
            catch (Exception ex)
            {
                LogWarn("No se pudo leer la tarea del vigilante: " + ex.Message);
                return null;
            }
        }

        private static string XmlTarea(string exe)
        {
            string usuario = WindowsIdentity.GetCurrent().Name;
            string inicio = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ss");
            // IgnoreNew: si una corrida sigue viva no se apila otra. Sin limite de ejecucion por las dudas (--asegurar termina en
            // segundos; el agente que lanza es un proceso aparte). Corre con bateria y solo con la sesion iniciada (InteractiveToken).
            return
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>Mantiene levantados los agentes locales de CarniSys (balanza e impresion).</Description></RegistrationInfo>\r\n" +
                "  <Triggers><TimeTrigger><Repetition><Interval>PT" + IntervaloVigilanteMinutos + "M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>" +
                "<StartBoundary>" + inicio + "</StartBoundary><Enabled>true</Enabled></TimeTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(usuario) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><ExecutionTimeLimit>PT0S</ExecutionTimeLimit>" +
                "<Enabled>true</Enabled><Hidden>false</Hidden></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>\"" + SecurityElement.Escape(exe) + "\"</Command><Arguments>" + ArgAsegurar + "</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
        }

        private struct ResultadoSchtasks
        {
            public int Codigo;
            public string Salida;
        }

        private static ResultadoSchtasks EjecutarSchtasks(string argumentos)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), argumentos)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            using (var proceso = Process.Start(info))
            {
                // Lectura asincronica del error para que un buffer lleno no trabe la espera.
                var error = proceso.StandardError.ReadToEndAsync();
                string salida = proceso.StandardOutput.ReadToEnd();
                if (!proceso.WaitForExit(EsperaSchtasksMs))
                {
                    try { proceso.Kill(); } catch (InvalidOperationException) { /* ya termino */ }
                    return new ResultadoSchtasks { Codigo = -1, Salida = "schtasks no respondio" };
                }
                return new ResultadoSchtasks { Codigo = proceso.ExitCode, Salida = proceso.ExitCode == 0 ? salida : salida + error.Result };
            }
        }

        // ---- Utilidades ----

        // Primer token de una linea de comando ("C:\x\a.exe" --asegurar -> C:\x\a.exe).
        private static string ExeDeComando(string comando)
        {
            if (string.IsNullOrWhiteSpace(comando)) return null;
            string c = comando.Trim();
            if (c.StartsWith("\""))
            {
                int fin = c.IndexOf('"', 1);
                return fin > 1 ? c.Substring(1, fin - 1) : null;
            }
            int espacio = c.IndexOf(' ');
            return espacio > 0 ? c.Substring(0, espacio) : c;
        }

        private static bool EsAgenteConocido(string exe)
        {
            string nombre = Path.GetFileName(exe);
            return Todos.Any(a => string.Equals(a.NombreExe, nombre, StringComparison.OrdinalIgnoreCase));
        }

        public static bool TieneArgumento(string[] args, string nombre)
        {
            return args != null && args.Any(a => string.Equals(a, nombre, StringComparison.OrdinalIgnoreCase));
        }

        // Datos fijos de un agente instalable.
        internal sealed class AgenteConocido
        {
            public AgenteConocido(string nombre, string subcarpeta, string nombreExe, string nombreProceso, string variableCarpeta)
            {
                Nombre = nombre;
                Subcarpeta = subcarpeta;
                NombreExe = nombreExe;
                NombreProceso = nombreProceso;
                VariableCarpeta = variableCarpeta;
            }

            public string Nombre { get; }
            public string Subcarpeta { get; }
            public string NombreExe { get; }
            public string NombreProceso { get; }
            public string VariableCarpeta { get; }

            public bool EnModoPrueba
            {
                get { return !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(VariableCarpeta)); }
            }

            // Carpeta de instalacion: la de prueba si la variable esta puesta, si no %LocalAppData%\CarniSys\<Subcarpeta>.
            public string Carpeta
            {
                get
                {
                    string valor = Environment.GetEnvironmentVariable(VariableCarpeta);
                    return string.IsNullOrWhiteSpace(valor) ? Path.Combine(CarpetaRaiz, Subcarpeta) : Path.GetFullPath(valor.Trim());
                }
            }

            public string RutaExeInstalado
            {
                get { return Path.Combine(Carpeta, NombreExe); }
            }
        }
    }
}
