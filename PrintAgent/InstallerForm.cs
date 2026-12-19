using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CarniSys.PrintAgent
{
    // Instalador de un solo archivo del agente de impresion (2026-12-09, mismo esquema que el de balanza): cuando
    // CarniSys.PrintAgent.exe corre desde cualquier carpeta que no sea la del agente (ej. Descargas), muestra esta ventana y se
    // instala: cierra la version anterior (tambien las viejas que corrian desde donde se descomprimio el zip), se copia a la carpeta
    // del usuario sin permisos de administrador, se registra en Windows (inicio, enlace carnisys-agentes://, vigilante) y arranca la
    // copia instalada. Si no hay impresora elegida, la copia instalada abre la configuracion. Se conserva config.json.
    internal sealed class InstallerForm : Form
    {
        private enum Paso { Pendiente, EnCurso, Hecho, Error }

        private const int CantidadPasos = 3;
        // Tiempo que se espera a que la version anterior cierre sola antes de forzarla.
        private const int EsperaCierreMs = 3000;
        // Reintentos al copiar: justo despues de cerrar el agente viejo Windows puede tardar en soltar el .exe.
        private const int ReintentosCopia = 10;
        private const int EsperaReintentoMs = 500;

        // Colores de la marca (BrandUi, 2026-12-10): los mismos del instalador de balanza.
        private static readonly Color Navy = BrandUi.Navy;
        private static readonly Color Verde = BrandUi.VerdeTexto;
        private static readonly Color Rojo = BrandUi.RojoTexto;
        private static readonly Color Gris = BrandUi.TextoSuave;

        private readonly Label[] _iconos = new Label[CantidadPasos];
        private readonly Label[] _textos = new Label[CantidadPasos];
        private readonly string[] _titulos =
        {
            "Cerrar la versión anterior",
            "Copiar el agente a tu usuario",
            "Iniciar solo al prender la PC"
        };

        private ProgressBar _progreso;
        private Label _resumen;
        private Button _btnCerrar;
        private Button _btnRegistro;
        private bool _terminado;
        // Instalacion pedida por un agente (--actualizacion: actualizarse, o instalarlo desde el de balanza): al terminar bien la
        // ventana se cierra sola, sin esperar el clic en «Listo» (2026-12-19, igual que el instalador de balanza).
        private readonly bool _automatica;
        private const int CierreAutomaticoMs = 2500;

        public InstallerForm(bool automatica = false)
        {
            _automatica = automatica;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Instalar agente de impresión · CarniSys";
            Icon = BrandUi.IconoVentana();
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = BrandUi.Fondo;
            Font = BrandUi.Fuente(9.5f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            ConstruirUi();
            FormClosing += (s, e) =>
            {
                // Cerrar a mitad de la instalacion dejaria el agente a medio copiar.
                if (!_terminado)
                {
                    e.Cancel = true;
                }
            };
            Shown += (s, e) => new Thread(Instalar) { IsBackground = true, Name = "CarniSys.PrintAgent.Instalador" }.Start();
        }

        private void ConstruirUi()
        {
            var raiz = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };

            var encabezado = new Panel { BackColor = Navy, Height = 68, MinimumSize = new Size(520, 68), Dock = DockStyle.Fill, Margin = Padding.Empty };
            encabezado.Controls.Add(new PictureBox { Image = BrandUi.Dibujar(36, null), SizeMode = PictureBoxSizeMode.AutoSize, Left = 22, Top = 16, BackColor = Color.Transparent });
            encabezado.Controls.Add(new Label { Text = "Instalar agente de impresión", ForeColor = Color.White, Font = BrandUi.Fuente(13f, FontStyle.Bold), AutoSize = true, Left = 70, Top = 11, BackColor = Color.Transparent });
            encabezado.Controls.Add(new Label { Text = "CarniSys · tickets en la impresora de esta PC", ForeColor = BrandUi.NaranjaClaro, AutoSize = true, Left = 71, Top = 39, BackColor = Color.Transparent });
            raiz.Controls.Add(encabezado, 0, 0);

            var cuerpo = new TableLayoutPanel
            {
                ColumnCount = 2,
                AutoSize = true,
                Padding = new Padding(24, 16, 24, 6),
                MinimumSize = new Size(520, 0)
            };
            cuerpo.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            cuerpo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var intro = new Label
            {
                Text = "Imprime los tickets de CarniSys en la impresora de esta PC. Se instala solo para tu usuario, sin permisos de administrador.",
                AutoSize = true,
                MaximumSize = new Size(470, 0),
                ForeColor = Gris,
                Margin = new Padding(0, 0, 0, 12)
            };
            cuerpo.Controls.Add(intro, 0, 0);
            cuerpo.SetColumnSpan(intro, 2);

            for (int i = 0; i < CantidadPasos; i++)
            {
                _iconos[i] = new Label
                {
                    AutoSize = false,
                    Size = new Size(26, 26),
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI Symbol", 12f, FontStyle.Bold),
                    Margin = new Padding(0, 2, 8, 2)
                };
                _textos[i] = new Label { AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 6, 0, 2) };
                cuerpo.Controls.Add(_iconos[i], 0, i + 1);
                cuerpo.Controls.Add(_textos[i], 1, i + 1);
                PintarPaso(i, Paso.Pendiente, _titulos[i]);
            }

            _progreso = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Height = 6, Dock = DockStyle.Fill, Margin = new Padding(0, 14, 0, 4) };
            cuerpo.Controls.Add(_progreso, 0, CantidadPasos + 1);
            cuerpo.SetColumnSpan(_progreso, 2);

            _resumen = new Label { AutoSize = true, MaximumSize = new Size(470, 0), Font = BrandUi.Fuente(9.5f, FontStyle.Bold), Visible = false, Margin = new Padding(0, 10, 0, 4) };
            cuerpo.Controls.Add(_resumen, 0, CantidadPasos + 2);
            cuerpo.SetColumnSpan(_resumen, 2);

            raiz.Controls.Add(cuerpo, 0, 1);

            var pie = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(20, 6, 20, 14), Dock = DockStyle.Fill };
            _btnCerrar = BrandUi.Boton("Listo", true, Navy);
            _btnCerrar.Enabled = false;
            _btnCerrar.Click += (s, e) => Close();
            _btnRegistro = BrandUi.Boton("Ver registro", false);
            _btnRegistro.Visible = false;
            _btnRegistro.Click += (s, e) => AbrirRegistro();
            pie.Controls.Add(_btnCerrar);
            pie.Controls.Add(_btnRegistro);
            raiz.Controls.Add(pie, 0, 2);

            Controls.Add(raiz);
        }

        // ---- Instalacion (hilo aparte) ----

        private void Instalar()
        {
            string destino = AgentPaths.RutaExeInstalado;
            try
            {
                AgentLog.Info("Instalador: inicio. Origen=" + AgentPaths.RutaExeActual() + " Destino=" + destino);

                Mostrar(0, Paso.EnCurso, "Cerrando la versión anterior…");
                int cerrados = CerrarVersionAnterior(destino);
                Mostrar(0, Paso.Hecho, cerrados > 0 ? "Se cerró la versión anterior" : "No había una versión anterior abierta");

                Mostrar(1, Paso.EnCurso, "Copiando el agente…");
                CopiarAgente(destino);
                Mostrar(1, Paso.Hecho, "Agente copiado en tu usuario");

                Mostrar(2, Paso.EnCurso, "Configurando el inicio automático…");
                StartupRegistration.Register(destino);
                Mostrar(2, Paso.Hecho, AgentPaths.ModoPrueba ? "Inicio automático omitido (modo prueba)" : "Se inicia solo al prender la PC y al abrir CarniSys");

                bool sinImpresora = string.IsNullOrWhiteSpace(ConfigStore.Load().PrinterName);
                IniciarAgente(destino, sinImpresora);
                AgentLog.Info("Instalador: terminado correctamente.");
                Terminar(true, sinImpresora
                    ? "Instalado. Elegí la impresora de tickets en la ventana que se abrió."
                    : "Listo. Se conservó tu impresora (" + ConfigStore.Load().PrinterName + "). El agente queda junto al reloj de Windows.");
            }
            catch (Exception ex)
            {
                AgentLog.Error("Instalador: fallo.", ex);
                // Si habia un agente instalado y esta instalacion fallo, se lo vuelve a abrir: que una actualizacion fallida no deje
                // la PC sin agente.
                ReabrirAgenteAnterior(destino);
                Terminar(false, "No se pudo instalar: " + ex.Message);
            }
        }

        // Cierra el agente anterior: primero se le pide salir (asi retira su icono de la bandeja) y, si no contesta, se lo fuerza.
        // Las versiones en zip no escuchan el evento y corren desde cualquier carpeta: se cierran por nombre de proceso.
        // En modo prueba solo se toca el agente de la carpeta de prueba (nunca el real de la PC).
        private static int CerrarVersionAnterior(string destino)
        {
            int propio = Process.GetCurrentProcess().Id;
            int cerrados = 0;

            try
            {
                using (var salir = EventWaitHandle.OpenExisting(AgentPaths.NombreEventoSalir()))
                {
                    salir.Set();
                }
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                // No hay agente nuevo escuchando (o no hay ninguno): se sigue con el cierre por proceso.
            }

            foreach (Process proceso in Process.GetProcessesByName(AgentPaths.NombreProceso))
            {
                using (proceso)
                {
                    if (proceso.Id == propio)
                    {
                        continue;
                    }

                    string ruta = null;
                    try { ruta = proceso.MainModule.FileName; }
                    catch (Exception ex) { AgentLog.Warn("No se pudo leer la ruta del proceso " + proceso.Id + ": " + ex.Message); }

                    if (AgentPaths.ModoPrueba && !string.Equals(ruta, destino, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    try
                    {
                        if (!proceso.WaitForExit(EsperaCierreMs))
                        {
                            proceso.Kill();
                            proceso.WaitForExit(EsperaCierreMs);
                        }
                        cerrados++;
                    }
                    catch (Exception ex)
                    {
                        AgentLog.Warn("No se pudo cerrar el proceso " + proceso.Id + ": " + ex.Message);
                    }
                }
            }

            return cerrados;
        }

        private static void CopiarAgente(string destino)
        {
            string origen = AgentPaths.RutaExeActual();
            if (string.IsNullOrWhiteSpace(origen) || !File.Exists(origen))
            {
                throw new InvalidOperationException("No se encontró el archivo del instalador.");
            }

            Directory.CreateDirectory(AgentPaths.Carpeta);
            CopiarConReintentos(origen, destino);

            // Si el .exe vino con su .config al lado (ej. ejecutado desde el zip viejo) se copia tambien; el .exe suelto no lo necesita.
            string configOrigen = origen + ".config";
            if (File.Exists(configOrigen))
            {
                CopiarConReintentos(configOrigen, destino + ".config");
            }
        }

        private static void CopiarConReintentos(string origen, string destino)
        {
            for (int intento = 1; ; intento++)
            {
                try
                {
                    File.Copy(origen, destino, true);
                    return;
                }
                catch (IOException ex)
                {
                    if (intento >= ReintentosCopia)
                    {
                        throw new IOException("El archivo del agente sigue en uso (" + ex.Message + "). Cerralo desde el ícono junto al reloj y volvé a intentar.");
                    }
                    Thread.Sleep(EsperaReintentoMs);
                }
            }
        }

        private static void ReabrirAgenteAnterior(string destino)
        {
            try
            {
                if (File.Exists(destino) && !Process.GetProcessesByName(AgentPaths.NombreProceso).Any(p => EsEseExe(p, destino)))
                {
                    Process.Start(new ProcessStartInfo(destino) { WorkingDirectory = AgentPaths.Carpeta, UseShellExecute = true });
                    AgentLog.Info("Instalador: se volvio a abrir el agente anterior.");
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("No se pudo reabrir el agente anterior: " + ex.Message);
            }
        }

        private static bool EsEseExe(Process proceso, string ruta)
        {
            try { return string.Equals(proceso.MainModule.FileName, ruta, StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { return false; }
        }

        private static void IniciarAgente(string destino, bool abrirConfiguracion)
        {
            Process.Start(new ProcessStartInfo(destino)
            {
                Arguments = abrirConfiguracion ? "--configure" : string.Empty,
                WorkingDirectory = AgentPaths.Carpeta,
                UseShellExecute = true
            });
        }

        // ---- Interfaz (siempre desde el hilo de la ventana) ----

        private void Mostrar(int indice, Paso paso, string texto)
        {
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(() => PintarPaso(indice, paso, texto)));
        }

        private void PintarPaso(int indice, Paso paso, string texto)
        {
            Label icono = _iconos[indice];
            Label etiqueta = _textos[indice];
            etiqueta.Text = texto;

            switch (paso)
            {
                case Paso.Hecho:
                    icono.Text = "✓";
                    icono.ForeColor = Verde;
                    etiqueta.ForeColor = BrandUi.Texto;
                    break;
                case Paso.Error:
                    icono.Text = "✗";
                    icono.ForeColor = Rojo;
                    etiqueta.ForeColor = Rojo;
                    break;
                case Paso.EnCurso:
                    icono.Text = "›";
                    icono.ForeColor = BrandUi.Naranja;
                    etiqueta.ForeColor = BrandUi.Texto;
                    break;
                default:
                    icono.Text = "•";
                    icono.ForeColor = Gris;
                    etiqueta.ForeColor = Gris;
                    break;
            }
        }

        private void Terminar(bool ok, string mensaje)
        {
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(() =>
            {
                _terminado = true;
                _progreso.Visible = false;
                _resumen.Visible = true;
                _resumen.ForeColor = ok ? Verde : Rojo;
                _resumen.Text = mensaje;
                _btnCerrar.Text = ok ? "Listo" : "Cerrar";
                _btnCerrar.Enabled = true;
                _btnRegistro.Visible = !ok;
                AcceptButton = _btnCerrar;
                if (ok && _automatica)
                {
                    var cierre = new System.Windows.Forms.Timer { Interval = CierreAutomaticoMs };
                    cierre.Tick += (s, e) => { cierre.Stop(); cierre.Dispose(); Close(); };
                    cierre.Start();
                }
            }));
        }

        private static void AbrirRegistro()
        {
            try
            {
                Directory.CreateDirectory(AgentPaths.CarpetaLogs);
                Process.Start(new ProcessStartInfo(AgentPaths.CarpetaLogs) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AgentLog.Warn("No se pudo abrir la carpeta de registros: " + ex.Message);
            }
        }
    }
}
