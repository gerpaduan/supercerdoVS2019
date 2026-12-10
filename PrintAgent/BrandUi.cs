using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace CarniSys.PrintAgent
{
    // Estado de la impresora para colorear el icono de la bandeja y el panel de estado de la configuracion.
    internal enum EstadoImpresora
    {
        SinConfigurar,   // gris: todavia no se eligio impresora
        Lista,           // verde: Windows la ve disponible y el ultimo ticket salio
        Atencion,        // ambar: pausada, poco papel o tickets esperando en la cola
        Error            // rojo: desconectada, con error, sin papel, no instalada, ticket que no salio o puerto ocupado
    }

    // Colores, fuente, botones e icono del agente de impresion (2026-12-10). Mismos colores que BrandUi del agente de balanza
    // (los del login web: --login-navy y --login-orange de site.css), copiados a proposito: cada agente es un .exe independiente y
    // compartir el archivo obligaria a mover tambien el enum de estado y la logica de clasificacion de la balanza.
    internal static class BrandUi
    {
        public static readonly Color Navy = ColorTranslator.FromHtml("#062d63");
        public static readonly Color Naranja = ColorTranslator.FromHtml("#ee5c0b");
        public static readonly Color NaranjaClaro = ColorTranslator.FromHtml("#ff7c2a");
        public static readonly Color Texto = ColorTranslator.FromHtml("#1b2433");
        public static readonly Color TextoSuave = ColorTranslator.FromHtml("#5b6676");
        public static readonly Color Borde = ColorTranslator.FromHtml("#cfd6e0");
        public static readonly Color Fondo = Color.White;

        public static readonly Color VerdeFondo = ColorTranslator.FromHtml("#e6f4ea");
        public static readonly Color VerdeTexto = ColorTranslator.FromHtml("#146c35");
        public static readonly Color AmbarFondo = ColorTranslator.FromHtml("#fff3dc");
        public static readonly Color AmbarTexto = ColorTranslator.FromHtml("#8a5200");
        public static readonly Color RojoFondo = ColorTranslator.FromHtml("#fdeceb");
        public static readonly Color RojoTexto = ColorTranslator.FromHtml("#a8261d");
        public static readonly Color GrisFondo = ColorTranslator.FromHtml("#eef1f5");
        public static readonly Color GrisTexto = ColorTranslator.FromHtml("#4b5563");

        public static Font Fuente(float puntos, FontStyle estilo = FontStyle.Regular)
        {
            return new Font("Segoe UI", puntos, estilo, GraphicsUnit.Point);
        }

        public static Color ColorPunto(EstadoImpresora estado)
        {
            switch (estado)
            {
                case EstadoImpresora.Lista: return ColorTranslator.FromHtml("#2eb85c");
                case EstadoImpresora.Atencion: return ColorTranslator.FromHtml("#f5a623");
                case EstadoImpresora.Error: return ColorTranslator.FromHtml("#e0443a");
                default: return ColorTranslator.FromHtml("#9aa5b4");
            }
        }

        public static Color FondoEstado(EstadoImpresora estado)
        {
            switch (estado)
            {
                case EstadoImpresora.Lista: return VerdeFondo;
                case EstadoImpresora.Atencion: return AmbarFondo;
                case EstadoImpresora.Error: return RojoFondo;
                default: return GrisFondo;
            }
        }

        public static Color TextoEstado(EstadoImpresora estado)
        {
            switch (estado)
            {
                case EstadoImpresora.Lista: return VerdeTexto;
                case EstadoImpresora.Atencion: return AmbarTexto;
                case EstadoImpresora.Error: return RojoTexto;
                default: return GrisTexto;
            }
        }

        // Boton con la estetica de la marca: primario = relleno (naranja/navy), secundario = borde.
        public static Button Boton(string texto, bool primario, Color? relleno = null)
        {
            var boton = new Button
            {
                Text = texto,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(96, 34),
                Padding = new Padding(10, 2, 10, 2),
                FlatStyle = FlatStyle.Flat,
                Font = Fuente(9.5f, primario ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
                Margin = new Padding(4, 4, 0, 4)
            };

            boton.FlatAppearance.BorderSize = primario ? 0 : 1;
            boton.FlatAppearance.BorderColor = Borde;
            if (primario)
            {
                Color fondo = relleno ?? Naranja;
                boton.BackColor = fondo;
                boton.ForeColor = Color.White;
                boton.FlatAppearance.MouseOverBackColor = ControlPaint.Light(fondo, 0.15f);
                boton.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(fondo, 0.1f);
            }
            else
            {
                boton.BackColor = Color.White;
                boton.ForeColor = Texto;
                boton.FlatAppearance.MouseOverBackColor = GrisFondo;
            }

            return boton;
        }

        // ---- Iconos ----

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private static readonly Dictionary<string, Icon> Cache = new Dictionary<string, Icon>();

        // Icono de impresora para la bandeja con un punto de estado abajo a la derecha. Se cachea por (estado, tamano): el icono
        // se crea una vez y vive todo el proceso (sin fuga de handles de GDI).
        public static Icon IconoBandeja(EstadoImpresora? estado)
        {
            int lado = Math.Max(16, SystemInformation.SmallIconSize.Width);
            string clave = (estado.HasValue ? estado.Value.ToString() : "sin") + lado;
            Icon icono;
            lock (Cache)
            {
                if (!Cache.TryGetValue(clave, out icono))
                {
                    icono = AIcono(lado, estado);
                    Cache[clave] = icono;
                }
            }

            return icono;
        }

        // Icono de ventana (barra de titulo y barra de tareas): el dibujo a 32 px, sin punto.
        public static Icon IconoVentana()
        {
            return AIcono(32, null);
        }

        private static Icon AIcono(int lado, EstadoImpresora? estado)
        {
            using (Bitmap bitmap = Dibujar(lado, estado))
            {
                IntPtr handle = bitmap.GetHicon();
                try
                {
                    // Clone: el Icon de GetHicon no es dueno del handle; se copia y se libera el original.
                    return (Icon)Icon.FromHandle(handle).Clone();
                }
                finally
                {
                    DestroyIcon(handle);
                }
            }
        }

        // Dibujo base (grilla de 16x16 escalada): cuadrado redondeado navy, impresora blanca con la ranura de salida y un ticket
        // naranja saliendo por abajo, y el punto de estado opcional (como el icono de la balanza).
        public static Bitmap Dibujar(int lado, EstadoImpresora? estado)
        {
            var bitmap = new Bitmap(lado, lado);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float u = lado / 16f;
                using (GraphicsPath fondo = Redondeado(new RectangleF(0, 0, lado, lado), 3.2f * u))
                using (var pincel = new SolidBrush(Navy))
                {
                    g.FillPath(pincel, fondo);
                }

                // Sin punto de estado (icono de ventana) la impresora va centrada; con punto se corre arriba a la izquierda.
                if (!estado.HasValue)
                {
                    g.TranslateTransform(1.2f * u, 0.6f * u);
                }

                using (var blanco = new SolidBrush(Color.White))
                using (var navy = new SolidBrush(Navy))
                using (var naranja = new SolidBrush(NaranjaClaro))
                using (var lineaTicket = new Pen(Navy, Math.Max(0.8f, 0.7f * u)))
                {
                    // Hoja de arriba (entra a la impresora)
                    g.FillRectangle(blanco, 4.2f * u, 2.2f * u, 5.6f * u, 3.4f * u);
                    g.FillRectangle(navy, 4.9f * u, 2.9f * u, 4.2f * u, 2.7f * u);

                    // Cuerpo
                    using (GraphicsPath cuerpo = Redondeado(new RectangleF(1.6f * u, 5.2f * u, 10.8f * u, 4.8f * u), 1.2f * u))
                    {
                        g.FillPath(blanco, cuerpo);
                    }

                    // Ranura de salida
                    g.FillRectangle(navy, 3.6f * u, 8.2f * u, 6.8f * u, 1.0f * u);
                    // Luz de encendido
                    g.FillEllipse(naranja, 10.2f * u, 6.0f * u, 1.3f * u, 1.3f * u);

                    // Ticket saliendo, con dos renglones
                    g.FillRectangle(naranja, 4.4f * u, 8.7f * u, 5.2f * u, 5.3f * u);
                    g.DrawLine(lineaTicket, 5.4f * u, 11.0f * u, 8.6f * u, 11.0f * u);
                    g.DrawLine(lineaTicket, 5.4f * u, 12.6f * u, 7.8f * u, 12.6f * u);
                }

                g.ResetTransform();

                if (estado.HasValue)
                {
                    float d = 5.4f * u;
                    float x = lado - d - 0.6f * u;
                    float y = lado - d - 0.6f * u;
                    using (var aro = new SolidBrush(Color.White))
                    using (var punto = new SolidBrush(ColorPunto(estado.Value)))
                    {
                        g.FillEllipse(aro, x - 0.9f * u, y - 0.9f * u, d + 1.8f * u, d + 1.8f * u);
                        g.FillEllipse(punto, x, y, d, d);
                    }
                }
            }

            return bitmap;
        }

        public static GraphicsPath Redondeado(RectangleF r, float radio)
        {
            float d = radio * 2;
            var ruta = new GraphicsPath();
            ruta.AddArc(r.X, r.Y, d, d, 180, 90);
            ruta.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            ruta.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            ruta.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            ruta.CloseFigure();
            return ruta;
        }
    }
}
