using System;
using System.IO;
using System.Runtime.Serialization.Json;

namespace CarniSys.PrintAgent
{
    internal static class ConfigStore
    {
        // Misma carpeta donde se instala el agente (%LocalAppData%\CarniSys\PrintAgent, o la de prueba): la configuracion de las
        // versiones en zip ya vivia ahi, asi que se conserva al pasar al instalador.
        private static string BasePath
        {
            get { return AgentPaths.Carpeta; }
        }

        private static string ConfigPath
        {
            get { return Path.Combine(BasePath, "config.json"); }
        }

        public static AgentConfig Load()
        {
            try
            {
                if (!File.Exists(ConfigPath))
                {
                    return CreateDefault();
                }

                using (var stream = File.OpenRead(ConfigPath))
                {
                    var serializer = new DataContractJsonSerializer(typeof(AgentConfig));
                    var config = serializer.ReadObject(stream) as AgentConfig;
                    return Normalize(config);
                }
            }
            catch
            {
                return CreateDefault();
            }
        }

        public static void Save(AgentConfig config)
        {
            Directory.CreateDirectory(BasePath);
            // La ventana de configuracion y POST /config arman un AgentConfig solo con la impresora: se conservan los origenes
            // permitidos que ya tenia el archivo (por ejemplo uno de red local agregado a mano).
            if (config != null && config.Actualizacion == null)
            {
                config.Actualizacion = Load().Actualizacion;
            }
            using (var stream = File.Create(ConfigPath))
            {
                var serializer = new DataContractJsonSerializer(typeof(AgentConfig));
                serializer.WriteObject(stream, Normalize(config));
            }
        }

        private static AgentConfig CreateDefault()
        {
            return Normalize(new AgentConfig());
        }

        private static AgentConfig Normalize(AgentConfig config)
        {
            config = config ?? new AgentConfig();
            if (config.TicketMm != 80)
            {
                config.TicketMm = 58;
            }

            config.Actualizacion = config.Actualizacion ?? new ActualizacionConfig();
            if (config.Actualizacion.OrigenesPermitidos == null || config.Actualizacion.OrigenesPermitidos.Count == 0)
            {
                config.Actualizacion.OrigenesPermitidos =
                    new System.Collections.Generic.List<string>(CarniSys.Agentes.Comun.VerificacionAgentes.OrigenesPorDefecto);
            }

            return config;
        }
    }
}
