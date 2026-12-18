using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using CarniSys.Agentes.Comun;

namespace CarniSys.PrintAgent
{
    // Rutas y nombres del agente de impresion en un solo lugar (2026-12-09): carpeta de instalacion fija, exe, logs, mutex y eventos.
    // Antes el agente corria desde donde el usuario descomprimia el zip (Descargas, carpeta temporal) y el inicio con Windows quedaba
    // apuntando ahi. Variable CARNISYS_PRINT_DIR (solo pruebas): reemplaza la carpeta y apaga el registro en Windows.
    internal static class AgentPaths
    {
        private static ArranqueAgentes.AgenteConocido Agente
        {
            get { return ArranqueAgentes.Impresion; }
        }

        public static string NombreExe
        {
            get { return Agente.NombreExe; }
        }

        public static string NombreProceso
        {
            get { return Agente.NombreProceso; }
        }

        // Carpeta donde se instala el agente y donde viven config.json y logs (%LocalAppData%\CarniSys\PrintAgent).
        public static string Carpeta
        {
            get { return Agente.Carpeta; }
        }

        public static bool ModoPrueba
        {
            get { return Agente.EnModoPrueba; }
        }

        public static string RutaExeInstalado
        {
            get { return Agente.RutaExeInstalado; }
        }

        public static string CarpetaLogs
        {
            get { return System.IO.Path.Combine(Carpeta, "logs"); }
        }

        public static string RutaExeActual()
        {
            try
            {
                using (var proceso = Process.GetCurrentProcess())
                {
                    return proceso.MainModule != null ? proceso.MainModule.FileName : null;
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("No se pudo leer la ruta del exe en ejecucion: " + ex.Message);
                return null;
            }
        }

        // El exe en ejecucion es el instalado (corre desde la carpeta del agente) y no el descargado a Descargas/Escritorio.
        public static bool EsCopiaInstalada()
        {
            string actual = RutaExeActual();
            if (string.IsNullOrWhiteSpace(actual))
            {
                // Sin poder saber desde donde corre, no se ofrece instalar: mejor arrancar el agente que reinstalar en bucle.
                return true;
            }

            return string.Equals(
                System.IO.Path.GetFullPath(actual),
                System.IO.Path.GetFullPath(RutaExeInstalado),
                StringComparison.OrdinalIgnoreCase);
        }

        // Sufijo estable por carpeta: el agente real y uno de prueba (otra carpeta) no comparten mutex ni eventos.
        private static string SufijoInstancia()
        {
            using (var sha = SHA1.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(Carpeta.ToLowerInvariant()));
                return BitConverter.ToString(hash, 0, 6).Replace("-", string.Empty);
            }
        }

        public static string NombreMutex()
        {
            return "CarniSys.PrintAgent.Instancia." + SufijoInstancia();
        }

        public static string NombreEventoConfigurar()
        {
            return "CarniSys.PrintAgent.Configurar." + SufijoInstancia();
        }

        // Nombre de la clave de identidad de la PC en el almacen de Windows (IdentidadEquipo, 2026-12-16): uno por carpeta,
        // asi un agente de prueba (CARNISYS_PRINT_DIR) no usa ni crea la identidad del real.
        public static string NombreClaveIdentidad()
        {
            return "CarniSys.PrintAgent.Identidad." + SufijoInstancia();
        }

        public static string NombreEventoSalir()
        {
            return "CarniSys.PrintAgent.Salir." + SufijoInstancia();
        }

        public static string Version()
        {
            var version = typeof(AgentPaths).Assembly.GetName().Version;
            return version != null ? version.ToString(3) : "?";
        }
    }
}
