using System;
using System.Threading;
using System.Windows.Forms;
using CarniSys.Agentes.Comun;

namespace CarniSys.PrintAgent
{
    // Punto de entrada del agente de impresion. Mismo esquema que el de balanza (2026-12-09):
    //  - ejecutado desde fuera de su carpeta (Descargas) es el instalador de un solo archivo;
    //  - desde su carpeta es el agente de bandeja, una sola instancia;
    //  - --asegurar (enlace carnisys-agentes:// y vigilante) levanta los agentes instalados que falten y termina.
    // Otros argumentos: --configure (abre la configuracion), --segundo-plano (si ya corre otro, sale en silencio),
    // --sin-instalar (desarrollo: corre como agente desde donde esta), --actualizacion (instalador sin clics, lo usa InstalacionRemota).
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Todo error no capturado queda en el registro (antes el agente se caia sin dejar rastro).
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                AgentLog.Error("Error no controlado (el agente se cierra).", e.ExceptionObject as Exception);
            Application.ThreadException += (s, e) => AgentLog.Error("Error no controlado en la interfaz.", e.Exception);

            ArranqueAgentes.LogInfo = AgentLog.Info;
            ArranqueAgentes.LogWarn = AgentLog.Warn;
            ArranqueAgentes.LogError = (m, ex) => AgentLog.Error(m, ex);
            // Actualizarse y bajar/instalar el agente de balanza (POST /actualizar y /instalar-agente, ver InstalacionRemota).
            InstalacionRemota.Configurar(ArranqueAgentes.Impresion, typeof(Program).Assembly.GetName().Version,
                "CarniSysPrintAgent/" + AgentPaths.Version());

            if (ArranqueAgentes.TieneArgumento(args, ArranqueAgentes.ArgAsegurar))
            {
                ArranqueAgentes.AsegurarAgentes();
                return;
            }

            bool abrirConfiguracion = ArranqueAgentes.TieneArgumento(args, "--configure") || ArranqueAgentes.TieneArgumento(args, "/configure");
            bool sinInstalar = ArranqueAgentes.TieneArgumento(args, "--sin-instalar");
            bool segundoPlano = ArranqueAgentes.TieneArgumento(args, ArranqueAgentes.ArgSegundoPlano);
            // --actualizacion: lo ejecuta un agente tras bajar y verificar este .exe (actualizarse, o instalarlo desde el de balanza):
            // se instala sin esperar clics y la ventana se cierra sola al terminar bien.
            bool automatica = ArranqueAgentes.TieneArgumento(args, "--actualizacion");

            // Ejecutado desde Descargas/Escritorio (no desde la carpeta del agente): es el instalador de un solo archivo.
            if (!sinInstalar && !AgentPaths.EsCopiaInstalada())
            {
                using (var instalador = new InstallerForm(automatica))
                {
                    Application.Run(instalador);
                }
                return;
            }

            // Una sola instancia por carpeta: una segunda chocaria con el puerto 18777. Si ya corre uno se le pide mostrar la
            // configuracion (salvo en segundo plano, donde se sale en silencio).
            bool esLaPrimera;
            using (var mutex = new Mutex(true, AgentPaths.NombreMutex(), out esLaPrimera))
            {
                if (!esLaPrimera)
                {
                    if (!segundoPlano)
                    {
                        PedirConfiguracionAlAgenteEnCurso();
                    }
                    return;
                }

                AgentLog.Info("Agente de impresion " + AgentPaths.Version() + " iniciado desde " + AgentPaths.RutaExeActual());
                Application.Run(new AgentApplicationContext(abrirConfiguracion));
                GC.KeepAlive(mutex);
            }
        }

        private static void PedirConfiguracionAlAgenteEnCurso()
        {
            try
            {
                using (var evento = EventWaitHandle.OpenExisting(AgentPaths.NombreEventoConfigurar()))
                {
                    evento.Set();
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                AgentLog.Warn("Ya hay un agente de impresion corriendo y no escucha pedidos de configuracion.");
            }
        }
    }
}
