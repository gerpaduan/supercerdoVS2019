using System;
using System.Threading;
using System.Windows.Forms;
using CarniSys.Agentes.Comun;

namespace CarniSys.PrintAgent
{
    // Contexto de la app de bandeja del agente de impresion: arranca el servidor HTTP local (127.0.0.1:18777), muestra el icono de
    // impresora (cambia de color segun el estado que informa Windows y el resultado del ultimo ticket; el globo dice que pasa) y abre
    // la configuracion. Atiende a otras instancias: si se vuelve a abrir el .exe muestra la configuracion; si el instalador pide
    // "salir" se cierra solo. Si el puerto esta ocupado no se cae: lo loguea y reintenta cada segundo.
    internal sealed class AgentApplicationContext : ApplicationContext
    {
        private const int TickMs = 1000;
        // Cada cuantos ticks se le pregunta a Windows por la impresora (WMI cuesta ~100-500 ms: no hace falta cada segundo).
        private const int TicksPorConsulta = 5;
        private const string Titulo = "CarniSys Impresión";

        private readonly NotifyIcon _notifyIcon;
        private readonly LocalPrintServer _server;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = TickMs };
        private readonly Control _hiloUi = new Control();
        private readonly EventWaitHandle _eventoConfigurar;
        private readonly EventWaitHandle _eventoSalir;
        private readonly object _bloqueoUltimo = new object();
        private AgentConfig _config;
        private ResultadoTicket _ultimo;
        private DatosImpresoraWindows _datos;
        private EstadoImpresoraInfo _estadoMostrado;
        private bool _servidorActivo;
        private bool _registrado;
        private bool _configAbierta;
        private int _consultando;
        private int _ticks;
        private int _servidorFallosLogueados;
        private bool _restosPendientes;

        public AgentApplicationContext(bool abrirConfiguracionAlInicio)
        {
            // Borra el .exe que dejo una instalacion o actualizacion hecha por un agente (carpeta "actualizacion"); si el instalador
            // sigue abierto se reintenta en cada tick.
            _restosPendientes = !InstalacionRemota.LimpiarRestos(AgentPaths.Carpeta);
            _config = ConfigStore.Load();

            // Handle creado ya, para poder hacer BeginInvoke desde los hilos de fondo.
            var handle = _hiloUi.Handle;

            var menu = new ContextMenuStrip();
            menu.Items.Add("Configurar impresora", null, (s, e) => ShowConfigDialog());
            menu.Items.Add("Imprimir ticket de prueba", null, (s, e) => ImprimirPruebaDesdeMenu());
            menu.Items.Add("Estado", null, OnStatus);
            menu.Items.Add("Ver registro", null, (s, e) => AbrirRegistro());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Salir", null, OnExit);

            _notifyIcon = new NotifyIcon
            {
                Icon = BrandUi.IconoBandeja(null),
                Visible = true,
                Text = Titulo,
                ContextMenuStrip = menu
            };
            _notifyIcon.DoubleClick += (s, e) => ShowConfigDialog();

            _eventoConfigurar = new EventWaitHandle(false, EventResetMode.AutoReset, AgentPaths.NombreEventoConfigurar());
            _eventoSalir = new EventWaitHandle(false, EventResetMode.AutoReset, AgentPaths.NombreEventoSalir());
            new Thread(EsperarSenales) { IsBackground = true, Name = "CarniSys.PrintAgent.Senales" }.Start();

            _server = new LocalPrintServer(AlImprimir, () => _config, SaveConfig);
            IntentarIniciarServidor();

            _timer.Tick += (s, e) =>
            {
                if (!_servidorActivo) IntentarIniciarServidor();
                if (_restosPendientes) _restosPendientes = !InstalacionRemota.LimpiarRestos(AgentPaths.Carpeta);
                if (++_ticks % TicksPorConsulta == 0) ConsultarWindowsEnFondo();
            };
            _timer.Start();
            ActualizarIcono();
            ConsultarWindowsEnFondo();

            if (abrirConfiguracionAlInicio || string.IsNullOrWhiteSpace(_config.PrinterName))
            {
                // Despues de que arranque el bucle de mensajes: un dialogo modal dentro del constructor bloquearia el inicio.
                _hiloUi.BeginInvoke(new Action(ShowConfigDialog));
            }
        }

        // Arranca el servidor HTTP. El registro en Windows (inicio, enlace, vigilante) se hace recien cuando el servidor quedo
        // escuchando: una copia que no puede trabajar no debe pisar el registro de la que si funciona.
        private void IntentarIniciarServidor()
        {
            try
            {
                _server.Start();
                _servidorActivo = true;
                _servidorFallosLogueados = 0;
                if (!_registrado)
                {
                    _registrado = true;
                    StartupRegistration.EnsureRegistered();
                }
                ActualizarIcono();
            }
            catch (Exception ex)
            {
                _servidorActivo = false;
                if (_servidorFallosLogueados++ == 0)
                {
                    AgentLog.Error("No se pudo abrir el servidor local en el puerto " + LocalPrintServer.Puerto + " (se reintenta cada segundo).", ex);
                    ActualizarIcono();
                }
            }
        }

        // Espera las senales de otras instancias: abrir configuracion (se volvio a ejecutar el .exe) o salir (lo pide el instalador).
        private void EsperarSenales()
        {
            WaitHandle[] esperas = { _eventoConfigurar, _eventoSalir };
            while (true)
            {
                int cual;
                try { cual = WaitHandle.WaitAny(esperas); }
                catch (ObjectDisposedException) { return; }

                try
                {
                    if (cual == 0)
                    {
                        _hiloUi.BeginInvoke(new Action(ShowConfigDialog));
                    }
                    else
                    {
                        AgentLog.Info("Cierre pedido por otra instancia (instalador).");
                        _hiloUi.BeginInvoke(new Action(ExitThread));
                        return;
                    }
                }
                catch (InvalidOperationException)
                {
                    return; // la app ya se estaba cerrando
                }
            }
        }

        // ---- Estado de la impresora ----

        // Le pregunta a Windows por la impresora en un hilo de fondo (una consulta a la vez) y repinta el icono al volver.
        private void ConsultarWindowsEnFondo()
        {
            if (Interlocked.CompareExchange(ref _consultando, 1, 0) != 0) return;
            string impresora = _config.PrinterName;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                DatosImpresoraWindows datos = MonitorImpresora.Consultar(impresora);
                try
                {
                    _hiloUi.BeginInvoke(new Action(() =>
                    {
                        // Si mientras tanto se cambio de impresora, el resultado ya no vale: se consulta de nuevo en el proximo turno.
                        if (string.Equals(impresora, _config.PrinterName, StringComparison.OrdinalIgnoreCase)) _datos = datos;
                        Interlocked.Exchange(ref _consultando, 0);
                        ActualizarIcono();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // La app se estaba cerrando: no hay icono que actualizar.
                }
            });
        }

        // Estado actual tal como lo ve el usuario (icono, globo, menu Estado).
        private EstadoImpresoraInfo EstadoActual()
        {
            ResultadoTicket ultimo;
            lock (_bloqueoUltimo) ultimo = _ultimo;
            return MonitorImpresora.Clasificar(_config.PrinterName, _servidorActivo, _datos, ultimo);
        }

        // Color del icono y texto al pasar el mouse (maximo 63 caracteres que admite Windows). Si pasa a error, avisa con un globo.
        private void ActualizarIcono()
        {
            EstadoImpresoraInfo estado = EstadoActual();
            if (_estadoMostrado == null || _estadoMostrado.Estado != estado.Estado)
            {
                _notifyIcon.Icon = BrandUi.IconoBandeja(estado.Estado);
                if (_estadoMostrado != null && estado.Estado == EstadoImpresora.Error)
                {
                    ShowBalloon(estado.Titulo + ". " + estado.Detalle, ToolTipIcon.Warning);
                }
            }
            _estadoMostrado = estado;

            string texto = Titulo + " · " + estado.Titulo;
            _notifyIcon.Text = texto.Length > 63 ? texto.Substring(0, 63) : texto;
        }

        // Lo llama el servidor (hilo de fondo) despues de cada ticket de la web.
        private void AlImprimir(bool ok, string impresora, string mensaje)
        {
            if (ok) AgentLog.Info("Ticket enviado a «" + impresora + "».");
            lock (_bloqueoUltimo)
            {
                _ultimo = new ResultadoTicket { Ok = ok, Impresora = impresora, Mensaje = mensaje, Fecha = DateTime.Now };
            }

            try
            {
                _hiloUi.BeginInvoke(new Action(() =>
                {
                    if (!ok) ShowBalloon("No se pudo imprimir el ticket: " + mensaje, ToolTipIcon.Error);
                    ActualizarIcono();
                    // La cola de Windows cambia al mandar un ticket: se vuelve a mirar ya.
                    ConsultarWindowsEnFondo();
                }));
            }
            catch (InvalidOperationException)
            {
                // La app se estaba cerrando.
            }
        }

        // ---- Acciones ----

        private void ShowConfigDialog()
        {
            // Una sola ventana de configuracion a la vez (doble clic repetido o .exe ejecutado de nuevo con la ventana abierta).
            if (_configAbierta)
            {
                return;
            }

            _configAbierta = true;
            try
            {
                var host = new ConfigHost
                {
                    ListarImpresoras = LocalPrintServer.GetInstalledPrinters,
                    Diagnosticar = impresora =>
                    {
                        ResultadoTicket ultimo;
                        lock (_bloqueoUltimo) ultimo = _ultimo;
                        return MonitorImpresora.Clasificar(impresora, _servidorActivo, MonitorImpresora.Consultar(impresora), ultimo);
                    },
                    ImprimirPrueba = ImprimirPrueba
                };

                using (var form = new ConfigForm(_config, host))
                {
                    if (form.ShowDialog() == DialogResult.OK && form.ResultConfig != null)
                    {
                        SaveConfig(form.ResultConfig);
                        ShowBalloon("Configuración guardada: " + _config.PrinterName + ", papel de " + _config.TicketMm + " mm.", ToolTipIcon.Info);
                    }
                }
            }
            finally
            {
                _configAbierta = false;
            }
        }

        // Imprime el ticket de prueba (lo usa la ventana de configuracion en un hilo de fondo). Devuelve null si Windows lo acepto o
        // el motivo si no. Cuenta como "ultimo ticket" para el icono.
        private string ImprimirPrueba(string impresora, int ticketMm)
        {
            try
            {
                EscPosTicketPrinter.ImprimirPrueba(impresora, ticketMm);
                AgentLog.Info("Ticket de prueba enviado a «" + impresora + "» (" + ticketMm + " mm).");
                lock (_bloqueoUltimo) _ultimo = new ResultadoTicket { Ok = true, Impresora = impresora, Fecha = DateTime.Now };
                return null;
            }
            catch (Exception ex)
            {
                AgentLog.Error("No se pudo imprimir el ticket de prueba en «" + impresora + "».", ex);
                lock (_bloqueoUltimo) _ultimo = new ResultadoTicket { Ok = false, Impresora = impresora, Mensaje = ex.Message, Fecha = DateTime.Now };
                return ex.Message;
            }
        }

        private void ImprimirPruebaDesdeMenu()
        {
            if (string.IsNullOrWhiteSpace(_config.PrinterName))
            {
                ShowConfigDialog();
                return;
            }

            string impresora = _config.PrinterName;
            int mm = _config.TicketMm;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string error = ImprimirPrueba(impresora, mm);
                try
                {
                    _hiloUi.BeginInvoke(new Action(() =>
                    {
                        if (error == null) ShowBalloon("Ticket de prueba enviado a " + impresora + ".", ToolTipIcon.Info);
                        else ShowBalloon("No se pudo imprimir la prueba: " + error, ToolTipIcon.Error);
                        ActualizarIcono();
                        ConsultarWindowsEnFondo();
                    }));
                }
                catch (InvalidOperationException)
                {
                    // La app se estaba cerrando.
                }
            });
        }

        private void OnStatus(object sender, EventArgs e)
        {
            EstadoImpresoraInfo estado = EstadoActual();
            string printer = !string.IsNullOrWhiteSpace(_config.PrinterName) ? _config.PrinterName : "Sin configurar";
            MessageBox.Show(
                estado.Titulo + "\n" + estado.Detalle + "\n\n" +
                "Impresora: " + printer + "\nPapel: " + _config.TicketMm + " mm" +
                "\nVersión: " + AgentPaths.Version() +
                "\n" + (_servidorActivo ? "Escuchando en http://127.0.0.1:" + LocalPrintServer.Puerto + "/" : "Puerto " + LocalPrintServer.Puerto + " ocupado (reintentando)"),
                Titulo,
                MessageBoxButtons.OK,
                estado.Estado == EstadoImpresora.Error ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private static void AbrirRegistro()
        {
            try
            {
                System.IO.Directory.CreateDirectory(AgentPaths.CarpetaLogs);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AgentPaths.CarpetaLogs) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AgentLog.Warn("No se pudo abrir la carpeta de registros: " + ex.Message);
            }
        }

        // «Salir» desde la bandeja pide confirmacion: cerrar el agente deja al POS sin impresion de tickets. El cierre que pide el
        // instalador (evento Salir) no pasa por aca.
        private void OnExit(object sender, EventArgs e)
        {
            var respuesta = MessageBox.Show(
                "Si cerrás el agente, el POS no va a poder imprimir tickets.\n\n" +
                "Se vuelve a abrir solo en unos minutos o al abrir CarniSys.\n\n¿Cerrar igual?",
                Titulo,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (respuesta == DialogResult.Yes)
            {
                AgentLog.Info("Cerrado por el usuario desde la bandeja.");
                ExitThread();
            }
        }

        protected override void ExitThreadCore()
        {
            _timer.Stop();
            _timer.Dispose();
            _server.Dispose();
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _eventoConfigurar.Dispose();
            _eventoSalir.Dispose();
            _hiloUi.Dispose();
            base.ExitThreadCore();
        }

        // Guarda la configuracion (ventana o POST /config de la web) y vuelve a mirar la impresora nueva. Puede venir de un hilo de
        // fondo (servidor): el repintado va por el hilo de la ventana.
        private void SaveConfig(AgentConfig config)
        {
            _config = config ?? new AgentConfig { TicketMm = 58 };
            ConfigStore.Save(_config);
            _datos = null;
            try
            {
                _hiloUi.BeginInvoke(new Action(() => { ActualizarIcono(); ConsultarWindowsEnFondo(); }));
            }
            catch (InvalidOperationException)
            {
                // La app se estaba cerrando.
            }
        }

        private void ShowBalloon(string message, ToolTipIcon icono)
        {
            _notifyIcon.BalloonTipTitle = Titulo;
            _notifyIcon.BalloonTipText = message;
            _notifyIcon.BalloonTipIcon = icono;
            _notifyIcon.ShowBalloonTip(3000);
        }
    }
}
