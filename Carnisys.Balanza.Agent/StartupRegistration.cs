using System;
using System.Threading;
using CarniSys.Agentes.Comun;
using Microsoft.Win32;

namespace Carnisys.Balanza.Agent
{
    // Registro del agente en Windows, solo para el usuario actual y sin permisos de administrador: inicio con Windows (clave Run),
    // enlace carnisys-agentes:// y vigilante (ver AgentesComun/ArranqueAgentes.cs). En modo prueba (CARNISYS_BALANZA_DIR) no toca nada.
    internal static class StartupRegistration
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "Carnisys.Balanza.Agent";

        // Lo llama el agente al arrancar con la ruta del exe en ejecucion. El vigilante (lanza schtasks.exe) va en un hilo aparte
        // para no demorar el arranque.
        public static void EnsureRegistered()
        {
            string exe = GetExecutablePath();
            RegistrarInicio(exe);
            // Enlace y vigilante solo desde la copia instalada (no desde bin\ con --sin-instalar): apuntan a la carpeta fija.
            if (!AgentPaths.EsCopiaInstalada())
            {
                return;
            }
            ArranqueAgentes.RegistrarEnlace(exe);
            new Thread(() => ArranqueAgentes.RegistrarVigilante(exe)) { IsBackground = true, Name = "Carnisys.Balanza.Vigilante" }.Start();
        }

        // Lo llama el instalador (ya corre en un hilo aparte) con la ruta de la copia instalada.
        public static void Register(string executablePath)
        {
            RegistrarInicio(executablePath);
            ArranqueAgentes.RegistrarEnlace(executablePath);
            ArranqueAgentes.RegistrarVigilante(executablePath);
        }

        // Registra el agente para iniciar con Windows. Con --segundo-plano: si al iniciar sesion ya lo levanto el vigilante, esta
        // copia sale en silencio (sin abrir la configuracion).
        private static void RegistrarInicio(string executablePath)
        {
            if (AgentPaths.ModoPrueba)
            {
                return;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(executablePath))
                {
                    return;
                }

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
                AgentLog.Error("No se pudo registrar el inicio con Windows.", ex);
            }
        }

        private static string GetExecutablePath()
        {
            return AgentPaths.RutaExeActual();
        }
    }
}
