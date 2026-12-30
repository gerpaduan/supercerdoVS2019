// Escenario "agentes" (2026-12-29, pedido del usuario): instalar los agentes de impresion y balanza, para alguien sin
// experiencia: descarga retenida por Chrome, cartel azul de Windows, instalador, conectar la balanza, detectar el puerto y
// comprobar el peso. A diferencia de los otros escenarios NO usa WebCore ni la base: Playwright no puede capturar los avisos
// de Chrome y de Windows, asi que se graba una escena dibujada (Escenas/agentes.html) con los textos reales de cada programa.
// Salida: Home.Utilidades/tutorial-agentes.mp4.
using AyudaMedia.Comun;
using Microsoft.Playwright;

namespace AyudaMedia.Escenarios;

public sealed class Agentes : IEscenario
{
    public string Nombre => "agentes";
    public string Descripcion => "Home.Utilidades: instalar los agentes de impresion y balanza (con voz, escena dibujada)";

    private const int AltoFranja = 80;
    // La escena ya tiene su propio ritmo: no hace falta acelerar las imagenes como en los videos del POS.
    private const double VelocidadImagenes = 1.0;

    private static class F
    {
        // Impresion
        public const string Intro = "Vamos a instalar los agentes de CarniSys: primero el de impresión y después el de balanza. Se hace una sola vez.";
        public const string Instalar = "Paso uno. En Utilidades, buscá Agente de impresión y tocá el botón Instalar.";
        public const string Aviso = "Paso dos. Chrome puede frenar el archivo con este aviso. Es normal: aparece con programas poco conocidos.";
        public const string Conservar = "Fijate que diga CarniSys PrintAgent y tocá Conservar, o Descargar de todos modos.";
        public const string Descargas = "Si no ves el aviso, apretá las teclas Control y J juntas: se abre la lista de descargas.";
        public const string Abrir = "Listo, ya se descargó. Ahora tocá el archivo para abrirlo.";
        public const string CartelAzul = "Paso tres. Windows puede mostrar este cartel azul. Primero tocá Más información.";
        public const string Ejecutar = "Recién ahí aparece el botón Ejecutar de todas formas. Tocalo.";
        public const string Espera = "Ahora no toques nada: se instala solo y no pide ninguna clave.";
        public const string Impresora = "Paso cuatro. Elegí tu impresora de tickets en la lista y tocá Guardar.";
        public const string ImpresionLista = "¡Listo! CarniSys avisa que el agente está funcionando. Desde ahora se abre solo al prender la computadora.";

        // Balanza
        public const string Balanza = "Ahora, la balanza. También son cuatro pasos. Sirve para balanzas Systel y Kretz.";
        public const string Cable = "Paso uno. Conectá el cable de la balanza a la computadora y prendela.";
        public const string InstalarBalanza = "Paso dos. En Utilidades, buscá Agente de balanza y tocá Instalar.";
        public const string BajaSolo = "Si ya tenés el de impresión, se baja solo. Si aparecen los avisos de Chrome o Windows, permitilos igual que antes.";
        public const string Puerto = "Paso tres. El instalador prueba los puertos y encuentra la balanza. En este caso está en el puerto COM3.";
        public const string Icono = "Paso cuatro. Comprobá el peso: hacé doble clic en el ícono de la balanza, junto al reloj de Windows.";
        public const string Flechita = "Si no ves el ícono, tocá la flechita que está al lado del reloj.";
        public const string Cero = "Acá ves el puerto y el peso en vivo. Sin nada encima, tiene que marcar cero.";
        public const string Apoyar = "Ahora poné algo sobre la balanza y esperá a que diga estable.";
        public const string Coinciden = "Los dos números tienen que ser iguales: el de la pantalla y el de la balanza. Si coinciden, ya está lista.";
        public const string NoEncontro = "¿Y si no encontró la balanza? Se abre esta misma ventana. Revisá que esté prendida y con el cable conectado.";
        public const string Buscar = "Después tocá Buscar balanza automáticamente.";
        public const string PruebaPuertos = "El programa prueba cada puerto y te marca cuál responde.";
        public const string Guardar = "Cuando diga Balanza encontrada, tocá Guardar. Y comprobá el peso como recién.";

        // Cierre
        public const string Actualizar = "Si más adelante hay una versión nueva, tocá Actualizar en esta misma pantalla.";
        public const string Cuidado = "Importante: hacé esto solo con archivos que bajaste desde CarniSys. Con cualquier otro, hacele caso al aviso.";
        public const string Ayuda = "Y si Windows no te deja continuar, no desactives nada: escribinos y te ayudamos.";

        public static readonly string[] Todas =
        {
            Intro, Instalar, Aviso, Conservar, Descargas, Abrir, CartelAzul, Ejecutar, Espera, Impresora, ImpresionLista,
            Balanza, Cable, InstalarBalanza, BajaSolo, Puerto, Icono, Flechita, Cero, Apoyar, Coinciden, NoEncontro, Buscar,
            PruebaPuertos, Guardar, Actualizar, Cuidado, Ayuda
        };
    }

    // Donde quedo el puntero: Playwright no lo informa y hace falta para moverlo de a poco.
    private float _x = 640, _y = 600;

    public async Task EjecutarAsync(IBrowser browser, Config cfg, IReadOnlyList<string> args)
    {
        var contexto = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = PosComun.AnchoVista, Height = PosComun.AltoVista },
            Locale = "es-AR"
        });
        await contexto.AddInitScriptAsync(Overlay.JsPuntero);
        var page = await contexto.NewPageAsync();
        // Un error de JavaScript en la escena dejaria el video con un paso mal: se corta la grabacion.
        string? errorPagina = null;
        page.PageError += (_, e) => errorPagina ??= e;
        await page.GotoAsync(new Uri(Path.Combine(cfg.RaizRepo, "Scripts", "AyudaMedia", "Escenas", "agentes.html")).AbsoluteUri);

        var voz = new VozConPronunciacion(PiperSintetizador.DesdeEntorno(PosComun.VelocidadVoz));
        await using var g = new Grabador(page, voz, VelocidadImagenes, PosComun.AnchoVista, PosComun.AltoVista, AltoFranja);
        await g.PrepararVocesAsync(F.Todas);
        await page.Mouse.MoveAsync(_x, _y);
        await page.EvaluateAsync("portada(true)");

        await g.IniciarAsync();
        await ImpresionAsync(page, g);
        await BalanzaAsync(page, g);
        await CierreAsync(page, g);
        if (errorPagina != null) throw new InvalidOperationException("La escena dio un error: " + errorPagina);

        string salida = Path.Combine(cfg.CarpetaPantalla("Home.Utilidades"), "tutorial-agentes.mp4");
        await g.FinalizarAsync(salida);
        Console.WriteLine("Video: " + salida);
    }

    private async Task ImpresionAsync(IPage page, Grabador g)
    {
        await g.NarrarAsync(F.Intro);
        await page.EvaluateAsync("portada(false); paso('impresion1')");
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("resaltar('#btnInstalar')");
        await g.NarrarAsync(F.Instalar);
        await ClicAsync(page, "#btnInstalar");
        await page.EvaluateAsync("paso('impresion2')");
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(F.Aviso);
        await page.EvaluateAsync("resaltar('#btnConservar')");
        await g.NarrarAsync(F.Conservar);
        g.MarcarTecla("Ctrl + J");
        await g.NarrarAsync(F.Descargas);
        await ClicAsync(page, "#btnConservar");
        await page.EvaluateAsync("resaltar('#filaArchivo')");
        await g.NarrarAsync(F.Abrir);
        await ClicAsync(page, "#filaArchivo");
        await page.EvaluateAsync("paso('impresion3')");
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("resaltar('#lnkMas')");
        await g.NarrarAsync(F.CartelAzul);
        await ClicAsync(page, "#lnkMas");
        await page.EvaluateAsync("resaltar('#btnEjecutar')");
        await g.NarrarAsync(F.Ejecutar);
        await ClicAsync(page, "#btnEjecutar");
        // La animacion del instalador corre mientras se habla; se espera a que terminen las dos.
        var instalando = page.EvaluateAsync("instalarImpresion()");
        await g.NarrarAsync(F.Espera, 900);
        await instalando;
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("abrirImpresora(); paso('impresion4')");
        await page.WaitForTimeoutAsync(600);
        await page.EvaluateAsync("resaltar('#impTermica')");
        await g.NarrarAsync(F.Impresora);
        await ClicAsync(page, "#impTermica");
        await page.EvaluateAsync("resaltar('#btnGuardar')");
        await ClicAsync(page, "#btnGuardar");
        await page.WaitForTimeoutAsync(400);
        await g.NarrarAsync(F.ImpresionLista);
    }

    private async Task BalanzaAsync(IPage page, Grabador g)
    {
        await page.EvaluateAsync("empezarBalanza()");
        await g.NarrarAsync(F.Balanza);
        await page.EvaluateAsync("portada(false); ver('#vCable', true); paso('balanza1')");
        var conectando = page.EvaluateAsync("conectar()");
        await g.NarrarAsync(F.Cable);
        await conectando;
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync("ver('#vCable', false); paso('balanza2'); resaltar('#btnBalanza')");
        await g.NarrarAsync(F.InstalarBalanza);
        await ClicAsync(page, "#btnBalanza");
        await g.NarrarAsync(F.BajaSolo);
        await page.EvaluateAsync("paso('balanza3')");
        var detectando = page.EvaluateAsync("instalarBalanza()");
        await g.NarrarAsync(F.Puerto);
        await detectando;
        await page.EvaluateAsync("resaltar('#liPuerto')");
        await page.WaitForTimeoutAsync(1800);

        // Comprobar el peso con la ventana del agente al lado de la balanza.
        await page.EvaluateAsync("ver('#vInstB', false); ver('#lupa', true); paso('balanza4'); resaltar('#trayB')");
        await g.NarrarAsync(F.Icono);
        await page.EvaluateAsync("resaltar('#flecha')");
        await g.NarrarAsync(F.Flechita);
        await page.EvaluateAsync("resaltar('#trayB')");
        await IrAsync(page, "#trayB");
        await page.WaitForTimeoutAsync(300);
        await page.Mouse.DblClickAsync(_x, _y);
        await page.WaitForTimeoutAsync(500);
        await IrAsync(page, "#aparte");
        await page.EvaluateAsync("resaltar('#pto3')");
        await g.NarrarAsync(F.Cero);
        await page.EvaluateAsync("resaltar(null)");
        var apoyando = page.EvaluateAsync("apoyar()");
        await g.NarrarAsync(F.Apoyar);
        await apoyando;
        await page.EvaluateAsync("coinciden()");
        await g.NarrarAsync(F.Coinciden, 1200);

        // Si el instalador no la encontro.
        await page.EvaluateAsync("noEncontrada(); paso('sinBalanza')");
        await g.NarrarAsync(F.NoEncontro);
        await page.EvaluateAsync("resaltar('#btnBuscar')");
        await g.NarrarAsync(F.Buscar, 100);
        await ClicAsync(page, "#btnBuscar");
        var buscando = page.EvaluateAsync("buscar()");
        await g.NarrarAsync(F.PruebaPuertos);
        await buscando;
        await page.EvaluateAsync("resaltar('#btnGuardarB')");
        await g.NarrarAsync(F.Guardar);
        await ClicAsync(page, "#btnGuardarB");
    }

    private static async Task CierreAsync(IPage page, Grabador g)
    {
        await page.EvaluateAsync("actualizar()");
        await g.NarrarAsync(F.Actualizar);
        await page.EvaluateAsync("cierre()");
        await g.NarrarAsync(F.Cuidado);
        await g.NarrarAsync(F.Ayuda, 1500);
        // El cierre es una imagen quieta: sin un cuadro nuevo al final, ffmpeg repite la duracion del ultimo y el video queda
        // con mas de 10 s mudos de cola. Este cambio invisible genera ese cuadro.
        await page.EvaluateAsync("ultimoCuadro()");
    }

    // Lleva el puntero despacio hasta el centro del control, para que se lo pueda seguir con la vista.
    private async Task IrAsync(IPage page, string selector)
    {
        const int Tramos = 26;
        var caja = await page.Locator(selector).BoundingBoxAsync() ?? throw new InvalidOperationException("No se ve " + selector);
        float destinoX = (float)(caja.X + caja.Width / 2), destinoY = (float)(caja.Y + caja.Height / 2);
        for (int i = 1; i <= Tramos; i++)
        {
            float t = i / (float)Tramos;
            t = t * t * (3 - 2 * t); // arranca y frena suave
            await page.Mouse.MoveAsync(_x + (destinoX - _x) * t, _y + (destinoY - _y) * t);
            await page.WaitForTimeoutAsync(24);
        }
        (_x, _y) = (destinoX, destinoY);
    }

    private async Task ClicAsync(IPage page, string selector)
    {
        await IrAsync(page, selector);
        await page.WaitForTimeoutAsync(350);
        await page.Mouse.DownAsync();
        await page.WaitForTimeoutAsync(170);
        await page.Mouse.UpAsync();
        await page.WaitForTimeoutAsync(650);
    }

    // Cambia solo como se PRONUNCIA cada nombre: el subtitulo sigue mostrando el texto original.
    private sealed class VozConPronunciacion(ISintetizadorVoz motor) : ISintetizadorVoz
    {
        public Task<TimeSpan> SintetizarAsync(string texto, string rutaWav) => motor.SintetizarAsync(
            texto.Replace("CarniSys PrintAgent", "Carnisis print eiyent")
                 .Replace("CarniSys", "Carnisis")
                 .Replace("Control y J juntas", "Control y jota juntas")
                 .Replace("Chrome", "Crom")
                 .Replace("COM3", "com tres")
                 .Replace("Systel", "Sístel")
                 .Replace("Kretz", "Krets"),
            rutaWav);
    }
}
