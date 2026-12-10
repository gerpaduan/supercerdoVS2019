using System;
using System.Threading;
using CarniSys.Agentes.Comun;
using Microsoft.Win32;

namespace CarniSys.PrintAgent
{
    // Registro del agente en Windows, solo para el usuario actual y sin permisos de administrador: inicio con Windows (clave Run),
    // enlace carnisys-agentes:// y vigilante (ver AgentesComun/ArranqueAgentes.cs). En modo prueba (CARNISYS_PRINT_DIR) no toca nada.
    internal static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "CarniSys.PrintAgent";

        // Lo llama el agente al arrancar con la ruta del exe en ejecucion. El vigilante (lanza schtasks.exe) va en un hilo aparte
        // para no demorar el arranque.
        public static void EnsureRegistered()
        {
            string exe = AgentPaths.RutaExeActual();
            RegistrarInicio(exe);
            // Enlace y vigilante solo desde la copia instalada (no desde bin\ con --sin-instalar): apuntan a la carpeta fija.
            if (!AgentPaths.EsCopiaInstalada())
            {
                return;
            }
            ArranqueAgentes.RegistrarEnlace(exe);
            new Thread(() => ArranqueAgentes.RegistrarVigilante(exe)) { IsBackground = true, Name = "CarniSys.PrintAgent.Vigilante" }.Start();
        }

        // Lo llama el instalador (ya corre en un hilo aparte) con la ruta de la copia instalada.
        public static void Register(string executablePath)
        {
            RegistrarInicio(executablePath);
            ArranqueAgentes.RegistrarEnlace(executablePath);
            ArranqueAgentes.RegistrarVigilante(executablePath);
        }

        // Clave Run con --segundo-plano: si al iniciar sesion ya lo levanto el vigilante, esta copia sale en silencio.
        private static void RegistrarInicio(string executablePath)
        {
            if (AgentPaths.ModoPrueba || string.IsNullOrWhiteSpace(executablePath))
            {
                return;
            }

            try
            {
                string expectedValue = "\"" + executablePath + "\" " + ArranqueAgentes.ArgSegundoPlano;

                using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
                {
                    if (key == null)
                    {
                        return;
                    }

                    string currentValue = key.GetValue(ValueName) as string;
                    if (!string.Equals(currentValue, expectedValue, StringComparison.OrdinalIgnoreCase))
                    {
                        key.SetValue(ValueName, expectedValue);
                    }
                }
            }
            catch (Exception ex)
            {
                // Sin inicio automatico el agente sigue funcionando; el vigilante y el enlace lo levantan igual.
                AgentLog.Error("No se pudo registrar el inicio con Windows.", ex);
            }
        }
    }
}
