using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace CarniSys.PrintAgent
{
    // Lo que la ventana necesita del agente (delegados: la ventana no conoce el servidor ni la bandeja).
    internal sealed class ConfigHost
    {
        public Func<List<PrinterInfo>> ListarImpresoras;
        // Estado de una impresora (consulta a Windows: llamar fuera del hilo de la ventana).
        public Func<string, EstadoImpresoraInfo> Diagnosticar;
        // Imprime el ticket de prueba; devuelve null si salio hacia Windows o el motivo si no.
        public Func<string, int, string> ImprimirPrueba;
    }

    // Ventana de configuracion del agente de impresion (rediseno 2026-12-10, mismo estilo que la de balanza): estado de la impresora
    // elegida arriba (se actualiza solo), lista de impresoras de Windows, ancho del papel y "Imprimir ticket de prueba" antes de
    // guardar. Colores de la marca (BrandUi).
    internal sealed class ConfigForm : Form
    {
        private const int RefrescoEstadoMs = 3000;
        private const int Ancho = 516;

        private readonly ConfigHost _host;
        private readonly AgentConfig _inicial;
        private readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer { Interval = RefrescoEstadoMs };

        private Panel _panelEstado;
        private Label _lblPunto;
        private Label _lblEstado;
        private Label _lblDetalle;
        private ComboBox _cmbImpresoras;
        private RadioButton _rb58;
        private RadioButton _rb80;
        private Label _lblResultado;
        private Button _btnProbar;
        private Button _btnGuardar;
        private int _diagnosticando;
        private bool _cerrada;

        public AgentConfig ResultConfig { get; private set; }

        public ConfigForm(AgentConfig config, ConfigHost host)
        {
            _host = host;
            _inicial = config ?? new AgentConfig { TicketMm = 58 };

            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Impresora de tickets · CarniSys";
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
            CargarImpresoras();

            _timer.Tick += (s, e) => DiagnosticarEnFondo();
            _timer.Start();
            Shown += (s, e) => DiagnosticarEnFondo();
            FormClosed += (s, e) => { _cerrada = true; _timer.Dispose(); };
        }

        // ---- Construccion de la interfaz ----

        private void ConstruirUi()
        {
            var raiz = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Padding = Padding.Empty };
            raiz.Controls.Add(CrearEncabezado());

            var cuerpo = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                Padding = new Padding(22, 16, 22, 4),
                Margin = Padding.Empty,
                MinimumSize = new Size(560, 0)
            };

            cuerpo.Controls.Add(CrearPanelEstado());

            cuerpo.Controls.Add(Etiqueta("Impresora de tickets", 16));
            _cmbImpresoras = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = LogicalToDeviceUnits(Ancho),
                Font = BrandUi.Fuente(10.5f),
                Margin = new Padding(0, 0, 0, 4),
                FormattingEnabled = true
            };
            // La predeterminada de Windows se marca: suele ser la termica en las PCs de caja.
            _cmbImpresoras.Format += (s, e) =>
            {
                var p = e.ListItem as PrinterInfo;
                if (p != null) e.Value = p.Name + (p.IsDefault ? "   (predeterminada de Windows)" : string.Empty);
            };
            _cmbImpresoras.SelectedIndexChanged += (s, e) => { _lblResultado.Text = string.Empty; DiagnosticarEnFondo(); };
            cuerpo.Controls.Add(_cmbImpresoras);
            cuerpo.Controls.Add(Texto("Es la que tiene el nombre de la térmica (ej. Xprinter, 3nStar, Epson TM). No elijas «Microsoft Print to PDF».", BrandUi.TextoSuave, 8.5f, 0, 0, 0, 12));

            cuerpo.Controls.Add(Etiqueta("Ancho del papel", 0));
            var anchos = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4), WrapContents = false };
            _rb58 = Segmento("58 mm");
            _rb80 = Segmento("80 mm");
            anchos.Controls.Add(_rb58);
            anchos.Controls.Add(_rb80);
            cuerpo.Controls.Add(anchos);
            cuerpo.Controls.Add(Texto("El más común en las térmicas chicas es 58 mm. Si el ticket sale cortado a la derecha, probá el otro.", BrandUi.TextoSuave, 8.5f, 0, 0, 0, 12));

            _btnProbar = BrandUi.Boton("Imprimir ticket de prueba", true);
            _btnProbar.Margin = new Padding(0, 2, 0, 0);
            _btnProbar.Click += (s, e) => ProbarAsync();
            cuerpo.Controls.Add(_btnProbar);

            _lblResultado = Texto(string.Empty, BrandUi.TextoSuave, 9.5f, 0, 6, 0, 6);
            _lblResultado.MaximumSize = new Size(LogicalToDeviceUnits(Ancho), 0);
            _lblResultado.Visible = false;
            _lblResultado.TextChanged += (s, e) => _lblResultado.Visible = !string.IsNullOrEmpty(_lblResultado.Text);
            cuerpo.Controls.Add(_lblResultado);

            raiz.Controls.Add(cuerpo);
            raiz.Controls.Add(CrearPie());
            Controls.Add(raiz);

            bool es80 = _inicial.TicketMm == 80;
            _rb58.Checked = !es80;
            _rb80.Checked = es80;
        }

        private Control CrearEncabezado()
        {
            var encabezado = new Panel { BackColor = BrandUi.Navy, Height = 64, MinimumSize = new Size(560, 64), Margin = Padding.Empty };
            encabezado.Controls.Add(new PictureBox { Image = BrandUi.Dibujar(34, null), SizeMode = PictureBoxSizeMode.AutoSize, Left = 22, Top = 15, BackColor = Color.Transparent });
            encabezado.Controls.Add(new Label { Text = "Impresora de tickets", ForeColor = Color.White, Font = BrandUi.Fuente(13f, FontStyle.Bold), AutoSize = true, Left = 68, Top = 9, BackColor = Color.Transparent });
            encabezado.Controls.Add(new Label { Text = "CarniSys · configuración del agente", ForeColor = BrandUi.NaranjaClaro, AutoSize = true, Left = 69, Top = 36, BackColor = Color.Transparent });
            return encabezado;
        }

        // Panel de color con el estado de la impresora elegida en la lista (aunque todavia no se haya guardado).
        private Control CrearPanelEstado()
        {
            _panelEstado = new TableLayoutPanel
            {
                ColumnCount = 2,
                // Alto segun el texto (el detalle puede ocupar 1 a 3 renglones); ancho fijo, igual al de la lista de impresoras.
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(LogicalToDeviceUnits(Ancho), LogicalToDeviceUnits(64)),
                MaximumSize = new Size(LogicalToDeviceUnits(Ancho), 0),
                BackColor = BrandUi.GrisFondo,
                Padding = new Padding(12, 10, 12, 8),
                Margin = Padding.Empty
            };
            var tabla = (TableLayoutPanel)_panelEstado;
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            _lblPunto = new Label { Text = "●", AutoSize = true, Font = BrandUi.Fuente(15f), ForeColor = BrandUi.ColorPunto(EstadoImpresora.SinConfigurar), Margin = new Padding(0, 0, 6, 0), BackColor = Color.Transparent };
            _lblEstado = new Label { Text = "Revisando la impresora…", AutoSize = true, Font = BrandUi.Fuente(11f, FontStyle.Bold), ForeColor = BrandUi.GrisTexto, Margin = new Padding(0, 3, 0, 2), BackColor = Color.Transparent };
            _lblDetalle = new Label { Text = string.Empty, AutoSize = true, MaximumSize = new Size(LogicalToDeviceUnits(Ancho - 60), 0), ForeColor = BrandUi.GrisTexto, Margin = Padding.Empty, BackColor = Color.Transparent };
            tabla.Controls.Add(_lblPunto, 0, 0);
            tabla.SetRowSpan(_lblPunto, 2);
            tabla.Controls.Add(_lblEstado, 1, 0);
            tabla.Controls.Add(_lblDetalle, 1, 1);
            return _panelEstado;
        }

        private Control CrearPie()
        {
            var pie = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = Padding.Empty, Padding = new Padding(18, 8, 18, 8), MinimumSize = new Size(560, 0) };
            pie.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pie.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var izquierda = BrandUi.Boton("Ver registro", false);
            izquierda.Click += (s, e) => AbrirRegistro();
            izquierda.Anchor = AnchorStyles.Left;
            pie.Controls.Add(izquierda, 0, 0);

            var derecha = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            var cancelar = BrandUi.Boton("Cancelar", false);
            cancelar.DialogResult = DialogResult.Cancel;
            _btnGuardar = BrandUi.Boton("Guardar", true, BrandUi.Navy);
            _btnGuardar.Click += (s, e) => Guardar();
            derecha.Controls.Add(cancelar);
            derecha.Controls.Add(_btnGuardar);
            pie.Controls.Add(derecha, 1, 0);

            var version = new Label
            {
                Text = "Versión " + AgentPaths.Version() + " · http://127.0.0.1:" + LocalPrintServer.Puerto + "/",
                AutoSize = true,
                ForeColor = BrandUi.TextoSuave,
                Font = BrandUi.Fuente(8.5f),
                Margin = new Padding(6, 0, 0, 0)
            };
            pie.Controls.Add(version, 0, 1);
            pie.SetColumnSpan(version, 2);

            AcceptButton = _btnGuardar;
            CancelButton = cancelar;
            return pie;
        }

        // Boton segmentado (radio con aspecto de boton), como las marcas de la ventana de balanza.
        private RadioButton Segmento(string texto)
        {
            var radio = new RadioButton
            {
                Text = texto,
                Appearance = Appearance.Button,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Width = LogicalToDeviceUnits(110),
                Height = LogicalToDeviceUnits(34),
                Margin = new Padding(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            radio.FlatAppearance.BorderColor = BrandUi.Borde;
            radio.FlatAppearance.CheckedBackColor = BrandUi.Navy;
            radio.CheckedChanged += (s, e) => EstilizarSegmento((RadioButton)s);
            EstilizarSegmento(radio);
            return radio;
        }

        private static void EstilizarSegmento(RadioButton radio)
        {
            radio.BackColor = radio.Checked ? BrandUi.Navy : Color.White;
            radio.ForeColor = radio.Checked ? Color.White : BrandUi.Texto;
            radio.Font = BrandUi.Fuente(9.5f, radio.Checked ? FontStyle.Bold : FontStyle.Regular);
        }

        private Label Etiqueta(string texto, int arriba)
        {
            return Texto(texto, BrandUi.Texto, 9.5f, 0, arriba, 0, 4, FontStyle.Bold);
        }

        private Label Texto(string texto, Color color, float puntos, int izq, int arr, int der, int abj, FontStyle estilo = FontStyle.Regular)
        {
            return new Label { Text = texto, AutoSize = true, ForeColor = color, Font = BrandUi.Fuente(puntos, estilo), MaximumSize = new Size(LogicalToDeviceUnits(Ancho), 0), Margin = new Padding(izq, arr, der, abj) };
        }

        // ---- Datos ----

        private void CargarImpresoras()
        {
            List<PrinterInfo> impresoras;
            try { impresoras = _host.ListarImpresoras() ?? new List<PrinterInfo>(); }
            catch (Exception ex)
            {
                AgentLog.Error("No se pudieron listar las impresoras de Windows.", ex);
                impresoras = new List<PrinterInfo>();
            }

            // Si la impresora guardada ya no esta en Windows, se la muestra igual (el panel de estado dice que no esta instalada).
            if (!string.IsNullOrWhiteSpace(_inicial.PrinterName)
                && !impresoras.Any(p => string.Equals(p.Name, _inicial.PrinterName, StringComparison.OrdinalIgnoreCase)))
            {
                impresoras.Insert(0, new PrinterInfo { Name = _inicial.PrinterName });
            }

            _cmbImpresoras.DataSource = impresoras;
            PrinterInfo elegida = impresoras.FirstOrDefault(p => string.Equals(p.Name, _inicial.PrinterName, StringComparison.OrdinalIgnoreCase))
                ?? impresoras.FirstOrDefault(p => p.IsDefault)
                ?? impresoras.FirstOrDefault();
            if (elegida != null) _cmbImpresoras.SelectedItem = elegida;

            if (impresoras.Count == 0)
            {
                _lblResultado.ForeColor = BrandUi.RojoTexto;
                _lblResultado.Text = "Windows no tiene impresoras instaladas. Instalá el driver de la térmica y volvé a abrir esta ventana.";
            }
        }

        private string ImpresoraElegida()
        {
            var p = _cmbImpresoras.SelectedItem as PrinterInfo;
            return p != null ? p.Name : null;
        }

        private int MmElegido()
        {
            return _rb80.Checked ? 80 : 58;
        }

        // Consulta el estado de la impresora elegida fuera del hilo de la ventana (WMI tarda) y pinta el panel al volver.
        private void DiagnosticarEnFondo()
        {
            if (_cerrada || Interlocked.CompareExchange(ref _diagnosticando, 1, 0) != 0) return;
            string impresora = ImpresoraElegida();
            var hilo = new Thread(() =>
            {
                EstadoImpresoraInfo estado;
                try { estado = _host.Diagnosticar(impresora); }
                catch (Exception ex)
                {
                    AgentLog.Error("No se pudo revisar la impresora.", ex);
                    estado = new EstadoImpresoraInfo { Estado = EstadoImpresora.Atencion, Titulo = "No se pudo revisar la impresora", Detalle = ex.Message };
                }
                Ui(() =>
                {
                    Interlocked.Exchange(ref _diagnosticando, 0);
                    // Si mientras tanto se eligio otra, se descarta: el proximo turno consulta la nueva.
                    if (string.Equals(impresora, ImpresoraElegida(), StringComparison.OrdinalIgnoreCase)) PintarEstado(estado);
                });
            }) { IsBackground = true, Name = "CarniSys.PrintAgent.Diagnostico" };
            hilo.Start();
        }

        private void PintarEstado(EstadoImpresoraInfo estado)
        {
            _panelEstado.BackColor = BrandUi.FondoEstado(estado.Estado);
            _lblPunto.ForeColor = BrandUi.ColorPunto(estado.Estado);
            _lblEstado.ForeColor = BrandUi.TextoEstado(estado.Estado);
            _lblDetalle.ForeColor = BrandUi.TextoEstado(estado.Estado);
            _lblEstado.Text = estado.Titulo;
            _lblDetalle.Text = estado.Detalle;
        }

        private void ProbarAsync()
        {
            string impresora = ImpresoraElegida();
            if (string.IsNullOrWhiteSpace(impresora))
            {
                MessageBox.Show(this, "Elegí una impresora.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            int mm = MmElegido();
            _btnProbar.Enabled = false;
            _lblResultado.ForeColor = BrandUi.TextoSuave;
            _lblResultado.Text = "Enviando el ticket de prueba…";
            var hilo = new Thread(() =>
            {
                string error = _host.ImprimirPrueba(impresora, mm);
                Ui(() =>
                {
                    _btnProbar.Enabled = true;
                    if (error == null)
                    {
                        _lblResultado.ForeColor = BrandUi.VerdeTexto;
                        _lblResultado.Text = "Ticket enviado. Si no salió en unos segundos, mirá el estado de arriba (cable, papel, tapa).";
                    }
                    else
                    {
                        _lblResultado.ForeColor = BrandUi.RojoTexto;
                        _lblResultado.Text = "No se pudo imprimir: " + error;
                    }
                    DiagnosticarEnFondo();
                });
            }) { IsBackground = true, Name = "CarniSys.PrintAgent.Prueba" };
            hilo.Start();
        }

        private void Guardar()
        {
            string impresora = ImpresoraElegida();
            if (string.IsNullOrWhiteSpace(impresora))
            {
                MessageBox.Show(this, "Elegí la impresora de tickets.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ResultConfig = new AgentConfig { PrinterName = impresora, TicketMm = MmElegido() };
            DialogResult = DialogResult.OK;
            Close();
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

        // Ejecuta en el hilo de la ventana si sigue abierta (los hilos de fondo pueden volver despues de cerrarla).
        private void Ui(Action accion)
        {
            if (_cerrada || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(accion); }
            catch (InvalidOperationException) { /* la ventana se cerro entre el chequeo y el BeginInvoke: no hay nada que pintar */ }
        }
    }
}
