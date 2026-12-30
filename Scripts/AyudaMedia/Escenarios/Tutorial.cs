// Escenario "tutorial" (2026-11-09): videos largos del punto de venta, uno por tema, pedidos por el usuario en lugar
// de un clip por accion. Hoy: "venta" (desde 2026-12-07, recorrido rapido de todas las acciones de la pantalla: caja,
// barra de arriba, carga manual / con balanza / con lector, F10, cliente, renglon, F1 con los atajos, cobro y
// "Venta completada" con el ticket; no registra factura), "cliente", "ctacte", "egreso" y "lineas" (cantidad,
// eliminar y bonificar renglones del carrito, 2026-11-09) y "misventas" (Mis ventas: detalle, reimprimir, modificar
// venta y cambiar la forma de pago) y "sinconexion" (2026-12-07: PC preparada, corte simulado con SetOfflineAsync, venta
// en efectivo en pos-offline.html con ticket simulado, cola pendiente y vuelta sola al POS al volver la red; la venta se
// sube al servidor como cualquier venta del vendedor 9101) y "cargas" (2026-12-07: menu Cargas, ingreso de stock dentro del
// POS, minimizar, guardar, lista de lo cargado, ver con Modificar, aviso de duplicado y descartar) y "compra" (2026-12-08: F5, proveedor
// con F9, lineas con Enter, minimizar, una compra a la vez, guardar, Mis actividades con Modificar y descartar). Los atajos que se narran estan verificados en el codigo del POS.
// "recorrido" se quito el 2026-12-07 (lo cubre "venta"; decision del usuario). Escribe en la base de desarrollo (caja,
// ventas; solo "factura" registra una factura de prueba en HOMOLOGACION y corta si no ve el modo prueba).
// Antes de grabar: caja cerrada (sql/postventa-limpieza-grabacion.sql). Salida: Ventas.POS/tutorial-<tema>.mp4.
using AyudaMedia.Comun;
using Microsoft.Playwright;

namespace AyudaMedia.Escenarios;

public sealed class Tutorial : IEscenario
{
    public string Nombre => "tutorial";
    public string Descripcion => "Ventas.POS: tutorial <venta|cliente|ctacte|egreso|lineas|misventas|borradores|cierre|expendios|factura|sinconexion|cargas|compra>  (videos largos con voz)";

    private const string EanEjemplo = "7790000000010";
    private const string NombreEanEjemplo = "Gaseosa cola 1,5 L";

    // Tema "venta" (rehecho 2026-12-07, pedido del usuario: "todas las acciones de la pantalla, rapido, entendible y
    // resumido"): una frase por accion; el detalle de cada una queda en su propio video. Atajos verificados en el codigo
    // (_ModalAyudaPOS.cshtml, _FormaPagoModal.cshtml, _LayoutPOS.cshtml) el 2026-12-07.
    private static class Frases
    {
        public const string Entrar = "Para vender, entrá a Punto de Venta desde el menú.";
        public const string Apertura = "Si la caja está cerrada, escribí el monto inicial y tocá Abrir caja.";
        public const string SinCaja = "Con esta casilla hacés una venta rápida sin abrir la caja.";
        public const string CajaAbierta = "Caja abierta. Tocá Cerrar sin imprimir, o imprimí el ticket de apertura.";
        public const string Cargas = "Arriba, Cargas abre ingresos de stock, movimientos y elaborados sin salir de la caja.";
        public const string Campana = "La campana avisa si te quedó alguna venta sin guardar.";
        public const string Aspecto = "Estos tres botones cambian los colores, el brillo y el tamaño de letra del carrito.";
        public const string Duplicar = "Duplicar POS abre otra venta, para atender a dos clientes a la vez.";
        public const string Inicio = "E Inicio abre el menú en otra pestaña, sin cerrar el punto de venta.";
        public const string Codigo = "Para cargar un producto: código, y Enter. Después, la cantidad, y Enter.";
        public const string Balanza = "Con la balanza conectada, el peso entra solo. El asterisco la activa o la desactiva.";
        public const string EnterBalanza = "Enter, y queda agregado.";
        public const string Lector = "Con el lector de código de barras, el producto se agrega solo.";
        public const string Buscar = "Si no sabés el código, F10 busca el producto por nombre.";
        public const string Elegir = "Doble clic para elegirlo. Con Escape se cierra sin elegir.";
        public const string Cliente = "F9 busca el cliente y CF vuelve a consumidor final. Con un cliente, F8 muestra sus precios anteriores.";
        public const string Linea = "Tocá un renglón, o F4 para el último: cambiás la cantidad, lo eliminás o lo bonificás.";
        public const string Ayuda = "F1 muestra todos los atajos. Tocá cualquiera para usarlo.";
        public const string F2F6 = "F2 abre las cuentas corrientes, y F6 Mis actividades: tus ventas, movimientos y tu cierre.";
        public const string F7F3 = "F7 carga un egreso de caja y F3 abre el contador de billetes.";
        public const string F5AvPag = "F5 empieza una compra, y AvPag trae los expendios para cobrarlos.";
        public const string Abajo = "Comentario agrega una nota a la venta, y Cancelar venta la anula.";
        public const string Fin = "Para cobrar, presioná Fin o tocá Finalizar y cobrar.";
        public const string Numeros = "Cada forma de pago tiene su número: uno efectivo, dos débito y tres crédito.";
        public const string NumerosSigue = "Cuatro cuenta corriente, cinco QR y seis transferencia.";
        public const string Extras = "Más activa el pago mixto, y la barra hace un descuento o recargo a toda la venta.";
        public const string Uno = "Cobramos en efectivo con el uno.";
        public const string Opciones = "Venta completada: uno, nueva venta; dos, ticket; tres, factura; cuatro, PDF; cinco, email; y seis, WhatsApp.";
        public const string Dos = "Con el dos sale el ticket, y el punto de venta queda listo para la próxima.";
        public const string Listo = "Listo. Cada tema tiene su video con más detalle en esta misma ayuda.";

        // La usa RegistrarFacturaConAtajoAsync (tema "factura"); no se narra en "venta".
        public const string FacturaEnter = "Revisá los datos y registrá la factura con Alt más R, o tocando Registrar factura.";

        public static readonly string[] Todas =
        {
            Entrar, Apertura, SinCaja, CajaAbierta, Cargas, Campana, Aspecto, Duplicar, Inicio, Codigo, Balanza, EnterBalanza,
            Lector, Buscar, Elegir, Cliente, Linea, Ayuda, F2F6, F7F3, F5AvPag, Abajo, Fin, Numeros, NumerosSigue, Extras, Uno,
            Opciones, Dos, Listo
        };
    }

    public async Task EjecutarAsync(IBrowser browser, Config cfg, IReadOnlyList<string> args)
    {
        string tema = args.Count > 0 ? args[0].ToLowerInvariant() : "";
        string[] temas = { "venta", "cliente", "ctacte", "egreso", "lineas", "misventas", "borradores", "cierre", "expendios", "factura", "sinconexion", "cargas", "compra" };
        if (!temas.Contains(tema))
            throw new ArgumentException($"Tema del tutorial desconocido. Disponibles: {string.Join(", ", temas)}");

        var voz = PiperSintetizador.DesdeEntorno(PosComun.VelocidadVoz);
        await using var contexto = await PosComun.NuevoContextoAsync(browser);
        var balanza = new BalanzaSimulada { Conectada = false };
        await balanza.InstalarAsync(contexto);
        await contexto.AddInitScriptAsync(BalanzaSimulada.JsEscenas);
        var page = await contexto.NewPageAsync();

        await PosComun.IrAlInicioAsync(page, cfg);
        // "cliente" arranca con la caja abierta, una venta previa a cuenta corriente de la clienta (para que tenga saldo
        // y compras en el historial) y los productos de la venta nueva ya cargados: todo fuera de camara.
        if (tema == "cliente") await PrepararClienteAsync(page);
        // "ctacte" arranca en el POS vacio con la caja abierta y la clienta con una deuda (aparece en F2).
        if (tema == "ctacte") await PrepararDeudaClienteAsync(page);
        // "egreso" arranca en el POS vacio con la caja abierta.
        if (tema == "egreso") await PosComun.EntrarAlPosAsync(page, null);
        // "lineas" arranca con la caja abierta y tres productos ya cargados en el carrito.
        if (tema == "lineas") await PrepararLineasAsync(page);
        // "misventas" arranca con la caja abierta y dos ventas hechas (una a consumidor final y otra a la clienta).
        (string, string) ventasPrevias = ("", "");
        if (tema == "misventas") ventasPrevias = await PrepararMisVentasAsync(page);
        // "borradores" arranca con la caja abierta y una venta a la clienta cargada en el carrito, sin cobrar.
        if (tema == "borradores") await PrepararBorradoresAsync(page);
        // "cierre" arranca con la caja abierta, dos ventas en efectivo hechas y el POS vacio.
        if (tema == "cierre") ventasPrevias = await PrepararMisVentasAsync(page);
        // "expendios" arranca en el POS vacio con la caja abierta (los expendios los crea sql/expendios-datos-ejemplo.sql).
        if (tema == "expendios") await PosComun.EntrarAlPosAsync(page, null);
        // "sinconexion" arranca en el POS vacio con la caja abierta y la PC preparada para vender sin conexion.
        if (tema == "sinconexion") await PrepararSinConexionAsync(page);
        // "cargas" arranca en el POS vacio con la caja abierta (las cargas se hacen desde ahi).
        if (tema == "cargas") await PosComun.EntrarAlPosAsync(page, null);
        // "compra" arranca en el POS vacio con la caja abierta (F5 abre la compra desde ahi).
        if (tema == "compra") await PosComun.EntrarAlPosAsync(page, null);
        // "factura" arranca con la caja abierta y dos productos en el carrito.
        if (tema == "factura")
        {
            await PosComun.EntrarAlPosAsync(page, null);
            await CargarSilencioAsync(page, ("9901", "1.25"), ("9902", "1"));
            await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
            await page.WaitForTimeoutAsync(800);
        }

        string carpeta = cfg.CarpetaPantalla("Ventas.POS");
        await using var grabador = PosComun.NuevoGrabador(page, voz);
        await grabador.PrepararVocesAsync(tema switch { "venta" => Frases.Todas, "cliente" => FrasesCliente.Todas, "ctacte" => FrasesCtaCte.Todas, "egreso" => FrasesEgreso.Todas, "lineas" => FrasesLineas.Todas, "misventas" => FrasesMisVentas.Todas, "borradores" => FrasesBorradores.Todas, "cierre" => FrasesCierre.Todas, "expendios" => FrasesExpendios.Todas, "factura" => FrasesFactura.Todas, "sinconexion" => FrasesSinConexion.Todas, "cargas" => FrasesCargas.Todas, "compra" => FrasesCompra.Todas, _ => throw new ArgumentException("Tema sin frases: " + tema) });
        await page.EvaluateAsync("() => sessionStorage.removeItem('__fugaFicticios')");
        await grabador.IniciarAsync();
        await page.WaitForTimeoutAsync(700);

        string idVenta;
        try
        {
        if (tema == "venta")
        {
            idVenta = await GrabarVentaAsync(page, grabador, balanza);
        }
        else if (tema == "cliente")
        {
            idVenta = await GrabarClienteAsync(page, grabador);
        }
        else if (tema == "ctacte")
        {
            await GrabarCtaCteAsync(page, grabador);
            idVenta = "-";
        }
        else if (tema == "egreso")
        {
            await GrabarEgresoAsync(page, grabador);
            idVenta = "-";
        }
        else if (tema == "lineas")
        {
            idVenta = await GrabarLineasAsync(page, grabador);
        }
        else if (tema == "borradores")
        {
            idVenta = await GrabarBorradoresAsync(page, grabador);
        }
        else if (tema == "cierre")
        {
            await GrabarCierreAsync(page, grabador);
            idVenta = $"{ventasPrevias.Item1} y {ventasPrevias.Item2}";
        }
        else if (tema == "expendios")
        {
            idVenta = await GrabarExpendiosAsync(page, grabador);
        }
        else if (tema == "sinconexion")
        {
            idVenta = await GrabarSinConexionAsync(page, grabador);
        }
        else if (tema == "cargas")
        {
            idVenta = await GrabarCargasAsync(page, grabador);
        }
        else if (tema == "compra")
        {
            idVenta = await GrabarCompraAsync(page, grabador);
        }
        else if (tema == "factura")
        {
            idVenta = await GrabarFacturaAsync(page, grabador);
        }
        else if (tema == "misventas")
        {
            await GrabarMisVentasAsync(page, grabador, ventasPrevias.Item1, ventasPrevias.Item2);
            idVenta = $"{ventasPrevias.Item1} y {ventasPrevias.Item2}";
        }
        else
        {
            throw new ArgumentException("Tema sin escena: " + tema);
        }
        }
        catch (Exception)
        {
            // Si un paso falla, deja una captura de como quedo la pantalla (para diagnosticar) y sigue el error.
            string captura = Path.Combine(carpeta, $"tutorial-{tema}-error.png");
            await page.ScreenshotAsync(new PageScreenshotOptions { Path = captura });
            Console.WriteLine($"Captura del error: {captura}");
            throw;
        }

        await Ficticios.VerificarSinFugasAsync(page);
        await grabador.FinalizarAsync(Path.Combine(carpeta, $"tutorial-{tema}.mp4"));
        Console.WriteLine($"Venta de prueba: id {idVenta}. tutorial-{tema}.mp4  {new FileInfo(Path.Combine(carpeta, $"tutorial-{tema}.mp4")).Length / 1024} KB");
    }

    // Marca uno o mas elementos (selectores CSS, en orden 1, 2, 3...) y narra; despues borra las marcas.
    private static async Task MarcarVariosYNarrarAsync(IPage page, Grabador g, string frase, params string[] selectores)
    {
        await page.EvaluateAsync("(s) => { limpiarMarcas(); s.forEach(function (x, i) { var e = document.querySelector(x); if (e) marcar(e, i + 1); }); }", selectores);
        await g.NarrarAsync(frase);
        await page.EvaluateAsync("() => limpiarMarcas()");
    }

    // Cierra una ventana con Escape (se ve la tecla); si no se cerro, con su cruz.
    private static async Task CerrarConEscapeAsync(IPage page, string selModal)
    {
        await PosComun.ApretarAsync(page, "Escape", "Esc");
        try
        {
            await page.Locator(selModal).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 2500 });
        }
        catch (TimeoutException)
        {
            // Escape no la cerro (foco fuera de la ventana): se cierra con la cruz.
            await PosComun.MoverYClicAsync(page, $"{selModal} .close, {selModal} [data-dismiss='modal'], {selModal} [data-bs-dismiss='modal']");
            await page.Locator(selModal).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 5000 });
        }
        await page.WaitForTimeoutAsync(400);
    }

    // Recorrido rapido de todas las acciones: caja, barra de arriba, carga, renglon, F1 con los atajos, cobro y
    // "Venta completada" con el ticket. La factura no se registra (tiene su video): no hace falta AFIP.
    private static async Task<string> GrabarVentaAsync(IPage page, Grabador g, BalanzaSimulada balanza)
    {
        // 1) Menu -> POS -> apertura de caja (la venta rapida sin caja se senala, no se usa).
        await page.EvaluateAsync($"() => marcar(document.querySelector(\"{PosComun.SelMenuPos}\"), 1)");
        await g.NarrarAsync(Frases.Entrar);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, PosComun.SelMenuPos);
        await page.WaitForURLAsync(url => url.Contains("/Ventas/POS"), new PageWaitForURLOptions { Timeout = 20000 });
        await page.Locator("#modalAbrirCaja").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(600);
        if (await page.Locator("#chkOperarSinCaja").CountAsync() > 0)
            await MarcarVariosYNarrarAsync(page, g, Frases.SinCaja, "label[for='chkOperarSinCaja']");
        await page.EvaluateAsync("() => marcar(document.getElementById('montoInicial'), 1)");
        await g.NarrarAsync(Frases.Apertura, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#montoInicial");
        await page.Keyboard.TypeAsync(PosComun.MontoInicialCaja, new KeyboardTypeOptions { Delay = 120 });
        await PosComun.MoverYClicAsync(page, "#modalAbrirCaja button:has-text('Abrir Caja')");
        await page.Locator("#btnPcCerrar").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(400);
        await g.NarrarAsync(Frases.CajaAbierta);
        await page.RunAndWaitForNavigationAsync(() => PosComun.MoverYClicAsync(page, "#btnPcCerrar"),
            new PageRunAndWaitForNavigationOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 20000 });
        await PosComun.EsperarPosListoAsync(page);

        // 2) Barra de arriba: solo se senala.
        await MarcarVariosYNarrarAsync(page, g, Frases.Cargas, "#btnCargasPOS");
        await MarcarVariosYNarrarAsync(page, g, Frases.Campana, "#campanaVentasPOS");
        await MarcarVariosYNarrarAsync(page, g, Frases.Aspecto, "#btnToggleTheme", "#btnBrilloPOS", "#btnFuenteCarritoPOS");
        await MarcarVariosYNarrarAsync(page, g, Frases.Duplicar, "#btnDuplicarPOS");
        await MarcarVariosYNarrarAsync(page, g, Frases.Inicio, "#btnSalirPOS");

        // 3) Carga manual (sin balanza): codigo, Enter, cantidad, Enter.
        await g.NarrarAsync(Frases.Codigo, 100);
        await PosComun.MoverYClicAsync(page, "#inputCodigo");
        await page.Keyboard.TypeAsync("9901", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'inputCantidad'");
        await page.Keyboard.TypeAsync("1.25", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(900);

        // 4) Con balanza: el agente simulado pasa a responder; el POS lo detecta en su consulta periodica.
        balanza.Peso = 0;
        balanza.Conectada = true;
        await page.WaitForFunctionAsync("() => /Conectada/i.test(document.getElementById('estadoBalanza')?.textContent || '')",
            null, new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 250 });
        await page.EvaluateAsync("() => marcar(document.getElementById('estadoBalanza'), 1)");
        await g.NarrarAsync(Frases.Balanza, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#inputCodigo");
        await page.Keyboard.TypeAsync("9902", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(400);
        var escena = page.EvaluateAsync("() => window.__balanza(0.8)");
        await page.WaitForTimeoutAsync(1200);
        balanza.Peso = 0.8;
        await escena;
        await page.WaitForFunctionAsync("() => parseFloat((document.getElementById('inputCantidad')?.value || '0').replace(',', '.')) > 0",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(400);
        await g.NarrarAsync(Frases.EnterBalanza, 100);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(800);
        balanza.Peso = 0;
        await page.EvaluateAsync("() => window.__perifericoOcultar()");

        // 5) Lector: el EAN tipeado rapido + Enter entra como lectura (no es pesable: la balanza no interviene).
        await g.NarrarAsync(Frases.Lector, 100);
        await PosComun.MoverYClicAsync(page, "#inputCodigo");
        await page.EvaluateAsync("(a) => window.__lector(a.ean, a.nombre)", new { ean = EanEjemplo, nombre = NombreEanEjemplo });
        await page.Keyboard.TypeAsync(EanEjemplo, new KeyboardTypeOptions { Delay = 12 });
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 3",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync("() => window.__perifericoOcultar()");

        // 6) F10: se busca y se senala el producto de ejemplo, y se cierra sin elegir (no repetir un renglon).
        await g.NarrarAsync(Frases.Buscar, 100);
        await PosComun.ApretarAsync(page, "F10", "F10");
        await page.Locator("#modalBuscarProducto").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(500);
        await page.Keyboard.TypeAsync("Chorizo", new KeyboardTypeOptions { Delay = 110 });
        await page.Locator("#modalBuscarProducto tbody tr[data-codigo='9902']").First
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(500);
        await MarcarVariosYNarrarAsync(page, g, Frases.Elegir, "#modalBuscarProducto tbody tr[data-codigo='9902']");
        await CerrarConEscapeAsync(page, "#modalBuscarProducto");

        // 7) Cliente (F9, F8, CF): se senala.
        await MarcarVariosYNarrarAsync(page, g, Frases.Cliente, "#btnBuscarPersona", "#btnConsumidorFinal");

        // 8) Renglon: F4 abre el ultimo; se senalan Cantidad, Eliminar y Bonificar y se cierra sin cambios.
        await PosComun.ApretarAsync(page, "F4", "F4");
        await page.Locator("#modalLineaVenta").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
        await MarcarVariosYNarrarAsync(page, g, Frases.Linea, "#btnMostrarCantidad", "#btnEliminarItem", "#btnMostrarBonificar");
        await CerrarConEscapeAsync(page, "#modalLineaVenta");

        // 9) F1: el panel con todos los atajos; se senalan de a dos y se cierra.
        await PosComun.ApretarAsync(page, "F1", "F1");
        try
        {
            await page.Locator("#modalAyudaPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 3000 });
        }
        catch (TimeoutException)
        {
            await PosComun.MoverYClicAsync(page, "#btnAyuda");
            await page.Locator("#modalAyudaPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        }
        await page.WaitForTimeoutAsync(600);
        const string Accion = "#modalAyudaPOS .pos-help-action[data-accion='{0}']";
        await g.NarrarAsync(Frases.Ayuda);
        await MarcarVariosYNarrarAsync(page, g, Frases.F2F6, string.Format(Accion, "F2"), string.Format(Accion, "F6"));
        await MarcarVariosYNarrarAsync(page, g, Frases.F7F3, string.Format(Accion, "F7"), string.Format(Accion, "F3"));
        await MarcarVariosYNarrarAsync(page, g, Frases.F5AvPag, string.Format(Accion, "F5"), string.Format(Accion, "AvPag"));
        await CerrarConEscapeAsync(page, "#modalAyudaPOS");

        // 10) Botones de abajo: se senalan.
        await MarcarVariosYNarrarAsync(page, g, Frases.Abajo, "#btnLimpiar", "#btnCancelarItem");

        // 11) Cobro: Fin, numeros de las formas de pago, + y / senalados, y el uno.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnFinalizar'), 1)");
        await g.NarrarAsync(Frases.Fin, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(500);
        await g.NarrarAsync(Frases.Numeros);
        await g.NarrarAsync(Frases.NumerosSigue);
        await MarcarVariosYNarrarAsync(page, g, Frases.Extras, "#lblAtajoPagoMixto", "#lblAtajoDescuentoTotalVenta");
        await g.NarrarAsync(Frases.Uno, 100);
        await PosComun.ApretarAsync(page, "1", "1");

        // 12) Venta completada: las seis opciones y el ticket con el dos (impresora simulada).
        string idVenta = await PosComun.EsperarPostVentaAsync(page);
        await page.WaitForTimeoutAsync(400);
        await g.NarrarAsync(Frases.Opciones);
        await g.NarrarAsync(Frases.Dos, 100);
        await PosComun.ApretarAsync(page, "2", "2");
        await page.Mouse.MoveAsync(PosComun.AnchoVista - 120, 140, new MouseMoveOptions { Steps = 20 });
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 15000 });
        await PosComun.EsperarVentaNuevaAsync(page);
        await PosComun.EsperarPosListoAsync(page);
        await g.NarrarAsync(Frases.Listo);
        await page.WaitForTimeoutAsync(800);
        return idVenta;
    }

    // Factura electronica registrada con Alt+R. Freno de seguridad:
    // sin el banner de modo prueba NO se registra (la empresa estaria en produccion).
    private static async Task RegistrarFacturaConAtajoAsync(IPage page, Grabador g)
    {
        await page.Locator("#modalFacturaElectronica").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
        await page.Locator("#btnRegistrarFactura").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
        if (await page.Locator("#feBannerModoPrueba").CountAsync() == 0)
            throw new InvalidOperationException("La factura no esta en modo prueba (homologacion): NO se registra. Poner la empresa de desarrollo en HOMO.");
        await page.EvaluateAsync("() => { var b = document.getElementById('feBannerModoPrueba'); if (b) b.style.display = 'none'; }");
        await page.WaitForTimeoutAsync(1000);
        await g.NarrarAsync(Frases.FacturaEnter, 200);
        // Alt+R registra (atajo de factura-electronica.js, escrito en el pie del modal). Enter dentro de los campos NO
        // registra a proposito (el modal lo bloquea para no emitir sin querer).
        await PosComun.ApretarAsync(page, "Alt+r", "Alt + R");
        await page.WaitForFunctionAsync(
            "() => !!document.querySelector('#modalPostVentaBasico.show') && !document.getElementById('pvbFacturaRegistrada').classList.contains('d-none')",
            null, new PageWaitForFunctionOptions { Timeout = 90000, PollingInterval = 300 });
        await page.WaitForTimeoutAsync(900);
    }

    // ===================== Tema "cliente": cliente, cuenta corriente y cobro con la venta =====================

    private static class FrasesCliente
    {
        public const string F9 = "Para venderle a un cliente, presioná F9 o tocá la lupa, y buscalo por el nombre.";
        public const string Enter = "Con Enter elegís el primero de la lista.";
        public const string Saldo = "Debajo del nombre ves el saldo de su cuenta corriente.";
        public const string Cf = "Si elegiste mal, el botón CF, al lado del buscador, vuelve a consumidor final.";
        public const string Otra = "Volvemos a elegir a la clienta.";
        public const string F8 = "Con un cliente elegido aparece el botón de historial de precios, también con la tecla F8.";
        public const string Compras = "En Compras ves sus últimas compras, con el precio y la fecha de cada producto.";
        public const string Presupuestos = "En Presupuestos están los precios que le pasaste en un presupuesto.";
        public const string Copiar = "Tocá copiar en un producto que ya está en el carrito, y confirmá: queda con el precio del presupuesto.";
        public const string Cerrar = "Cerrá el historial y seguí con la venta.";
        public const string Fin = "Presioná Fin para cobrar.";
        public const string CuadroSaldo = "Arriba ves cómo quedaría su saldo si la venta va a cuenta corriente, con el cuatro.";
        public const string LetraC = "Si además paga una parte de lo que debe, presioná la letra C: el cliente paga ahora.";
        public const string Importe = "Escribí cuánto paga. Abajo ves cuánto le queda debiendo.";
        public const string PagaTodo = "O tildá Paga todo para saldar toda la cuenta.";
        public const string Forma = "Elegí con qué paga: el uno es efectivo. En efectivo, el cobro suma a tu caja.";
        public const string Quedo = "La venta quedó en su cuenta y el pago descontado. Este es el saldo que le queda.";
        public const string Ticket = "Al imprimir el ticket, sale el saldo anterior, la venta, lo que pagó y el saldo que le queda.";
        public const string Listo = "Listo. Así se le vende a un cliente con cuenta corriente.";

        public static readonly string[] Todas =
        {
            F9, Enter, Saldo, Cf, Otra, F8, Compras, Presupuestos, Copiar, Cerrar, Fin, CuadroSaldo, LetraC, Importe,
            PagaTodo, Forma, Quedo, Ticket, Listo
        };
    }

    // Fuera de camara: caja abierta (si hace falta), una venta previa de la clienta a cuenta corriente (le deja saldo
    // y compras para el historial) y los productos de la venta nueva cargados con las cantidades del presupuesto.
    private static async Task PrepararClienteAsync(IPage page)
    {
        await PrepararDeudaClienteAsync(page);
        await CargarSilencioAsync(page, ("9901", "2"), ("9902", "1"));
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
        await page.WaitForTimeoutAsync(800);
    }

    // Fuera de camara: caja abierta (si hace falta) y una venta de la clienta a cuenta corriente (le deja saldo, un
    // movimiento en F2 y compras en el historial). Termina con el POS vacio.
    private static async Task PrepararDeudaClienteAsync(IPage page)
    {
        await PosComun.EntrarAlPosAsync(page, null);
        await CargarSilencioAsync(page, ("9901", "1.25"));
        await ElegirClienteAsync(page, null);
        await PosComun.ApretarAsync(page, "End", "Fin", false);
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(600);
        await PosComun.ApretarAsync(page, "4", "4", false);
        await PosComun.EsperarPostVentaAsync(page);
        await PosComun.ApretarAsync(page, "1", "1", false);
        await PosComun.EsperarVentaNuevaAsync(page);
        await PosComun.EsperarPosListoAsync(page);
    }

    private static async Task CargarSilencioAsync(IPage page, params (string Codigo, string Cantidad)[] productos)
    {
        foreach (var (codigo, cantidad) in productos)
        {
            await page.ClickAsync("#inputCodigo");
            await page.Keyboard.TypeAsync(codigo, new KeyboardTypeOptions { Delay = 30 });
            await page.Keyboard.PressAsync("Enter");
            await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'inputCantidad'");
            await page.Keyboard.TypeAsync(cantidad, new KeyboardTypeOptions { Delay = 30 });
            await page.Keyboard.PressAsync("Enter");
            await page.WaitForTimeoutAsync(700);
        }
    }

    // F9 (o lupa) -> "Laura" -> Enter. Con grabador lo narra.
    private static async Task ElegirClienteAsync(IPage page, Grabador? g)
    {
        if (g != null) await g.NarrarAsync(FrasesCliente.F9, 200);
        await PosComun.ApretarAsync(page, "F9", "F9", g != null);
        var filtro = page.Locator("#filtroPersona");
        await filtro.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(400);
        await filtro.PressSequentiallyAsync("Laura", new LocatorPressSequentiallyOptions { Delay = g != null ? 150 : 30 });
        await page.GetByText(PosComun.ClienteEjemplo, new PageGetByTextOptions { Exact = true }).First
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(500);
        if (g != null) await g.NarrarAsync(FrasesCliente.Enter, 100);
        await PosComun.ApretarAsync(page, "Enter", "Enter", g != null);
        await page.WaitForFunctionAsync(
            "(n) => (document.getElementById('razonSocial')?.value || document.getElementById('razonSocial')?.textContent || '').includes(n)",
            PosComun.ClienteEjemplo, new PageWaitForFunctionOptions { Timeout = 15000 });
        await page.WaitForFunctionAsync("() => !document.querySelector('.modal.show')", null, new PageWaitForFunctionOptions { Timeout = 15000 });
        await page.WaitForTimeoutAsync(800);
    }

    private static async Task<string> GrabarClienteAsync(IPage page, Grabador g)
    {
        // Elegir cliente y su saldo.
        await ElegirClienteAsync(page, g);
        await page.EvaluateAsync("() => marcar(document.getElementById('clienteSaldoWrap'), 1)");
        await g.NarrarAsync(FrasesCliente.Saldo);

        // Volver a consumidor final con CF, y elegir otra vez.
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('btnConsumidorFinal'), 1); }");
        await g.NarrarAsync(FrasesCliente.Cf, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#btnConsumidorFinal");
        await page.WaitForFunctionAsync(
            "(n) => !(document.getElementById('razonSocial')?.value || document.getElementById('razonSocial')?.textContent || '').includes(n)",
            PosComun.ClienteEjemplo, new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.WaitForTimeoutAsync(900);
        await g.NarrarAsync(FrasesCliente.Otra, 100);
        await ElegirClienteAsync(page, null);

        // Historial de precios (F8): compras y presupuestos; copiar el precio del presupuesto al carrito.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnHistorialPreciosCliente'), 1)");
        await g.NarrarAsync(FrasesCliente.F8, 200);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.ApretarAsync(page, "F8", "F8");
        await page.Locator("#modalFinanzasPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.Locator("#hpcTabCompras").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(800);
        // Con presupuestos vigentes el historial abre en la solapa Presupuestos: se muestra primero Compras.
        await PosComun.MoverYClicAsync(page, "#hpcTabCompras");
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesCliente.Compras);
        await g.NarrarAsync(FrasesCliente.Presupuestos, 100);
        await PosComun.MoverYClicAsync(page, "#hpcTabPresupuestos");
        await page.WaitForTimeoutAsync(900);
        const string SelCopiar = "#hpcPanePresupuestos .js-copiar-precio-historial[data-codigo='9901']";
        await page.Locator(SelCopiar).First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.EvaluateAsync("(s) => marcar(document.querySelector(s), 1)", SelCopiar);
        await g.NarrarAsync(FrasesCliente.Copiar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, SelCopiar);
        await page.Locator(".swal2-confirm").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(900);
        await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        await page.WaitForTimeoutAsync(2400);
        await g.NarrarAsync(FrasesCliente.Cerrar, 100);
        await PosComun.ApretarAsync(page, "Escape", "Esc");
        await page.WaitForFunctionAsync("() => !document.querySelector('.modal.show') && !document.querySelector('.swal2-popup')",
            null, new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.WaitForTimeoutAsync(800);

        // Cobro: saldo que quedaria, "El cliente paga ahora" (C) con un pago parcial, en efectivo.
        await g.NarrarAsync(FrasesCliente.Fin, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.Locator("#fpSaldoCtaCteBox").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(700);
        await page.EvaluateAsync("() => marcar(document.getElementById('fpSaldoCtaCteBox'), 1)");
        await g.NarrarAsync(FrasesCliente.CuadroSaldo);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesCliente.LetraC, 200);
        await PosComun.ApretarAsync(page, "c", "C");
        await page.WaitForFunctionAsync("() => document.getElementById('chkCobrarSaldoFp')?.checked === true");
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesCliente.Importe, 100);
        bool enImporte = await page.EvaluateAsync<bool>("() => document.activeElement && document.activeElement.id === 'txtImporteCobroFp'");
        if (!enImporte) await PosComun.MoverYClicAsync(page, "#txtImporteCobroFp");
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("30000", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(700);
        await page.EvaluateAsync("() => marcar(document.getElementById('fpCobroSaldoQueda'), 1)");
        await page.WaitForTimeoutAsync(1500);
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('chkPagaTodoFp').closest('label, .form-check, .custom-control, .form-switch') || document.getElementById('chkPagaTodoFp'), 1); }");
        await g.NarrarAsync(FrasesCliente.PagaTodo);
        await page.EvaluateAsync("() => limpiarMarcas()");
        // Los numeros eligen la forma de pago solo con el foco fuera del importe.
        await page.EvaluateAsync("() => { if (document.activeElement) document.activeElement.blur(); }");
        await g.NarrarAsync(FrasesCliente.Forma, 200);
        await PosComun.ApretarAsync(page, "1", "1");
        string idVenta = await PosComun.EsperarPostVentaAsync(page);
        // El puntero queda donde estaba el boton de la forma de pago y resaltaria un boton del post-venta.
        await page.Mouse.MoveAsync(PosComun.AnchoVista - 120, 140, new MouseMoveOptions { Steps = 15 });
        await page.EvaluateAsync("() => marcar(document.getElementById('pvbSaldoClienteWrap'), 1)");
        await g.NarrarAsync(FrasesCliente.Quedo);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // Ticket con saldo: con cobro el POS lo imprime sin preguntar.
        await g.NarrarAsync(FrasesCliente.Ticket, 100);
        await PosComun.ApretarAsync(page, "2", "2");
        await page.Mouse.MoveAsync(PosComun.AnchoVista - 120, 140, new MouseMoveOptions { Steps = 20 });
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 15000 });
        await PosComun.EsperarVentaNuevaAsync(page);
        await PosComun.EsperarPosListoAsync(page);
        await g.NarrarAsync(FrasesCliente.Listo);
        await page.WaitForTimeoutAsync(800);
        return idVenta;
    }

    // ===================== Tema "ctacte": cuentas corrientes (F2), pagos y cobros, y Mis actividades (F6) ==========

    private static class FrasesCtaCte
    {
        public const string Ayuda = "Las cuentas corrientes se abren con la tecla F2, o desde el botón Ayuda.";
        public const string PanelAyuda = "En la ayuda están todos los atajos. Tocá Cuentas corrientes.";
        public const string Buscar = "Buscá al cliente por nombre, identificación o CUIT.";
        public const string Tocar = "Tocá el cliente para ver su cuenta.";
        public const string Movimientos = "Acá ves sus últimos movimientos: ventas, pagos y cobros, con el saldo de la cuenta.";
        public const string Agregar = "Para registrar dinero que recibís o entregás, tocá Agregar pago o cobro.";
        public const string Tipos = "Recibir un cobro es cuando el cliente te da dinero. Realizar un pago, cuando vos le entregás dinero.";
        public const string Cobro = "Primero un cobro: elegí Recibir un cobro, la forma de pago y el importe.";
        public const string CobroCaja = "En efectivo, el cobro entra en tu caja. Guardá con Alt más Enter.";
        public const string Recibo = "Se guarda y podés imprimir o mandar el recibo. Con el uno se cierra sin imprimir.";
        public const string Pago = "Ahora un pago: elegí Realizar un pago y el importe.";
        public const string PagoCaja = "Un pago en efectivo sale de tu caja: queda registrado como egreso. Guardá con Alt más Enter.";
        public const string Cerrar = "Cerrá la cuenta corriente con Escape.";
        public const string F6 = "Para ver cómo quedó en tu caja, presioná F6: Mis actividades. También está en la ayuda.";
        public const string Signos = "Ahí están el pago y el cobro. El pago figura en positivo: es dinero que salió de tu caja. El cobro, en negativo: es dinero que entró.";
        public const string Filtros = "Con los filtros ves solo egresos, pagos electrónicos o cuenta corriente.";
        public const string Listo = "Listo. Así se registran pagos y cobros de cuenta corriente desde el punto de venta.";

        public static readonly string[] Todas =
        {
            Ayuda, PanelAyuda, Buscar, Tocar, Movimientos, Agregar, Tipos, Cobro, CobroCaja, Recibo, Pago, PagoCaja, Cerrar,
            F6, Signos, Filtros, Listo
        };
    }

    private static async Task GrabarCtaCteAsync(IPage page, Grabador g)
    {
        // Ayuda (F1) -> Cuentas corrientes: muestra donde esta el atajo y lo usa desde el panel.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnAyuda'), 1)");
        await g.NarrarAsync(FrasesCtaCte.Ayuda, 200);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#btnAyuda");
        await page.Locator("#modalAyudaPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(700);
        const string SelAccionF2 = "#modalAyudaPOS .pos-help-action[data-accion='F2']";
        await page.EvaluateAsync("(s) => marcar(document.querySelector(s), 1)", SelAccionF2);
        await g.NarrarAsync(FrasesCtaCte.PanelAyuda, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, SelAccionF2);

        // Lista de cuentas corrientes (solo se ve la clienta ficticia) -> buscar -> abrir su cuenta.
        await page.Locator("#txtBuscar").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesCtaCte.Buscar, 100);
        await PosComun.MoverYClicAsync(page, "#txtBuscar");
        await page.Keyboard.TypeAsync("Laura", new KeyboardTypeOptions { Delay = 150 });
        await page.WaitForTimeoutAsync(900);
        string selFila = $"#tablaCtasCtes tr[data-id-persona='{PosComun.IdClienteEjemplo}']";
        await g.NarrarAsync(FrasesCtaCte.Tocar, 100);
        await PosComun.MoverYClicAsync(page, selFila);
        await page.Locator("#tablaPersona").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(800);
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaPersona'), 1)");
        await g.NarrarAsync(FrasesCtaCte.Movimientos);
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('btnAgregarPagoCtaCte'), 1); }");
        await g.NarrarAsync(FrasesCtaCte.Agregar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // Cobro en efectivo.
        await AbrirPagoCobroAsync(page);
        await g.NarrarAsync(FrasesCtaCte.Tipos);
        await g.NarrarAsync(FrasesCtaCte.Cobro, 100);
        await ElegirTipoYImporteAsync(page, "Recibir un cobro", "5000");
        await g.NarrarAsync(FrasesCtaCte.CobroCaja, 100);
        await GuardarPagoCobroAsync(page, g);

        // Pago en efectivo.
        await AbrirPagoCobroAsync(page);
        await g.NarrarAsync(FrasesCtaCte.Pago, 100);
        await ElegirTipoYImporteAsync(page, "Realizar un pago", "2000");
        await g.NarrarAsync(FrasesCtaCte.PagoCaja, 100);
        await GuardarPagoCobroAsync(page, null);

        // Cerrar F2 y ver Mis actividades (F6).
        await g.NarrarAsync(FrasesCtaCte.Cerrar, 100);
        await PosComun.ApretarAsync(page, "Escape", "Esc");
        await page.WaitForFunctionAsync("() => !document.querySelector('.modal.show')", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesCtaCte.F6, 200);
        await PosComun.ApretarAsync(page, "F6", "F6");
        await page.Locator("#btnAbrirMisVentasDesdeActividades").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync(@"() => {
            var filas = [...document.querySelectorAll('.modal.show tbody tr')].filter(function (r) { return r.offsetParent && /Pago|Cobro/.test(r.innerText); }).slice(0, 2);
            filas.forEach(function (f, i) { marcar(f, i + 1); });
        }");
        await g.NarrarAsync(FrasesCtaCte.Signos);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await page.EvaluateAsync(@"() => {
            var b = [...document.querySelectorAll('.modal.show button, .modal.show a.btn')].filter(function (x) { return x.offsetParent && /^(Todos|Egresos de caja|Pagos electr|Cta Cte)/.test(x.textContent.trim()); });
            b.forEach(function (x, i) { marcar(x, i + 1); });
        }");
        await g.NarrarAsync(FrasesCtaCte.Filtros);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesCtaCte.Listo);
        await page.WaitForTimeoutAsync(800);
    }

    private static async Task AbrirPagoCobroAsync(IPage page)
    {
        await PosComun.MoverYClicAsync(page, "#btnAgregarPagoCtaCte");
        await page.Locator("#btnGuardarPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(800);
    }

    // Tipo (boton "Recibir un cobro" / "Realizar un pago"), forma Efectivo e importe.
    private static async Task ElegirTipoYImporteAsync(IPage page, string tipo, string importe)
    {
        var boton = page.Locator("#modalPagoPOS").GetByText(tipo, new LocatorGetByTextOptions { Exact = false }).First;
        var caja = await boton.BoundingBoxAsync() ?? throw new InvalidOperationException($"No se ubico '{tipo}'.");
        await page.Mouse.MoveAsync(caja.X + caja.Width / 2, caja.Y + caja.Height / 2, new MouseMoveOptions { Steps = 25 });
        await page.WaitForTimeoutAsync(300);
        await page.Mouse.ClickAsync(caja.X + caja.Width / 2, caja.Y + caja.Height / 2);
        await page.WaitForTimeoutAsync(600);
        await page.SelectOptionAsync("#FormaPago_", "Efectivo");
        await PosComun.MoverYClicAsync(page, "#txtImporte");
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync(importe, new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(600);
    }

    // Alt+Enter guarda; despues aparece "Cobro/Pago guardado" con las opciones del recibo: 1 = cerrar sin imprimir.
    private static async Task GuardarPagoCobroAsync(IPage page, Grabador? g)
    {
        await PosComun.ApretarAsync(page, "Alt+Enter", "Alt + Enter");
        await page.Locator("#btnPcCerrar").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(700);
        if (g != null) await g.NarrarAsync(FrasesCtaCte.Recibo, 100);
        await PosComun.ApretarAsync(page, "1", "1");
        await page.Locator("#modalPostComprobante").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.Locator("#btnAgregarPagoCtaCte").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(900);
    }

    // ===================== Tema "egreso": egreso de caja (F7), contador de billetes y detalle =====================

    private static class FrasesEgreso
    {
        public const string F7 = "Para registrar un egreso de caja, presioná F7, o entrá desde el botón Ayuda.";
        public const string Tipo = "Elegí el tipo de egreso.";
        public const string Descripcion = "Escribí una descripción.";
        public const string Contador = "Si entregás muchos billetes, tocá el botón de calcular efectivo, o Alt más B.";
        public const string Cantidades = "Cargá solo la cantidad de cada billete: el total se calcula solo.";
        public const string Aceptar = "Tocá Aceptar y el total pasa al importe del egreso.";
        public const string Detalle = "Si hace falta más información, tildá Detalle y escribila.";
        public const string Guardar = "Tocá Guardar egreso.";
        public const string Recibo = "El egreso queda guardado. Con el uno se cierra sin imprimir el comprobante.";
        public const string MisActividades = "El egreso queda en tu caja: lo ves en Mis actividades, con la tecla F6.";
        public const string Listo = "Listo. Así se registra un egreso de caja.";

        public static readonly string[] Todas = { F7, Tipo, Descripcion, Contador, Cantidades, Aceptar, Detalle, Guardar, Recibo, MisActividades, Listo };
    }

    private static async Task GrabarEgresoAsync(IPage page, Grabador g)
    {
        await page.EvaluateAsync("() => marcar(document.getElementById('btnAyuda'), 1)");
        await g.NarrarAsync(FrasesEgreso.F7, 200);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.ApretarAsync(page, "F7", "F7");
        await page.Locator("#egresoMonto").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(800);

        await g.NarrarAsync(FrasesEgreso.Tipo, 100);
        await PosComun.MoverYClicAsync(page, "#idTipoEgresoCaja");
        await page.WaitForTimeoutAsync(400);
        await page.SelectOptionAsync("#idTipoEgresoCaja", new SelectOptionValue { Label = "Flete" });
        await page.WaitForTimeoutAsync(600);
        await g.NarrarAsync(FrasesEgreso.Descripcion, 100);
        await PosComun.MoverYClicAsync(page, "#egresoDescripcion");
        await page.Keyboard.TypeAsync("Flete de mercadería", new KeyboardTypeOptions { Delay = 70 });
        await page.WaitForTimeoutAsync(500);

        // Contador de billetes: 2 de $ 20.000, 1 de $ 10.000 y 3 de $ 2.000.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnCalculadoraBilletesEgreso'), 1)");
        await g.NarrarAsync(FrasesEgreso.Contador, 200);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.ApretarAsync(page, "Alt+b", "Alt + B");
        await page.Locator("#modalCalculadoraBilletes").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesEgreso.Cantidades, 100);
        foreach (var (denominacion, cantidad) in new[] { ("20000", "2"), ("10000", "1"), ("2000", "3") })
        {
            await PosComun.MoverYClicAsync(page, $"#modalCalculadoraBilletes input[data-denominacion='{denominacion}']");
            await page.Keyboard.TypeAsync(cantidad, new KeyboardTypeOptions { Delay = 150 });
            await page.WaitForTimeoutAsync(500);
        }
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesEgreso.Aceptar, 100);
        await PosComun.MoverYClicAsync(page, "#btnAceptarCalculadoraBilletes");
        await page.Locator("#modalCalculadoraBilletes").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(900);

        // Detalle opcional.
        await g.NarrarAsync(FrasesEgreso.Detalle, 100);
        await PosComun.MoverYClicAsync(page, "label[for='egresoUsarDetalle']");
        await page.WaitForTimeoutAsync(600);
        var detalle = page.Locator("#modalFinanzasPOS textarea:visible").First;
        await detalle.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await detalle.ClickAsync();
        await page.Keyboard.TypeAsync("Pago al transportista", new KeyboardTypeOptions { Delay = 70 });
        await page.WaitForTimeoutAsync(600);

        // Guardar: puede aparecer la ventana del comprobante (1 = cerrar sin imprimir).
        await g.NarrarAsync(FrasesEgreso.Guardar, 100);
        await PosComun.MoverYClicAsync(page, "#btnGuardarEgresoCaja");
        await page.WaitForFunctionAsync(
            "() => (document.getElementById('btnPcCerrar') && document.getElementById('btnPcCerrar').offsetParent) || !document.getElementById('egresoMonto') || !document.getElementById('egresoMonto').offsetParent",
            null, new PageWaitForFunctionOptions { Timeout = 20000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(800);
        if (await page.Locator("#btnPcCerrar").IsVisibleAsync())
        {
            await g.NarrarAsync(FrasesEgreso.Recibo, 100);
            await PosComun.ApretarAsync(page, "1", "1");
            await page.WaitForTimeoutAsync(1000);
        }
        // Cierra lo que quede abierto y muestra el egreso en Mis actividades.
        for (int i = 0; i < 3 && await page.Locator(".modal.show").CountAsync() > 0; i++)
        {
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(600);
        }
        await g.NarrarAsync(FrasesEgreso.MisActividades, 200);
        await PosComun.ApretarAsync(page, "F6", "F6");
        await page.Locator("#btnAbrirMisVentasDesdeActividades").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync(@"() => {
            var f = [...document.querySelectorAll('.modal.show tbody tr')].find(function (r) { return r.offsetParent && /Flete/.test(r.innerText); });
            if (f) marcar(f, 1);
        }");
        await g.NarrarAsync(FrasesEgreso.Listo);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await page.WaitForTimeoutAsync(800);
    }

    // ===================== Tema "lineas": corregir y bonificar los renglones del carrito =====================
    // Atajos verificados en pos-cart.js (ventana "Linea de venta") y forma-pago.js (2026-11-09): clic en el renglon o
    // F4 (ultimo renglon); B o "/" bonificar; "/" otra vez = por porcentaje; "/" otra vez = aplicar a todos; C cantidad;
    // E eliminar (Enter = Si, N = No; la linea queda anulada y tachada); Enter aplica. En la forma de pago, "/" abre el
    // descuento o recargo a toda la venta, que se rechaza si algun producto ya tiene bonificacion propia.

    private static class FrasesLineas
    {
        public const string Intro = "Cada producto del carrito se puede corregir: tocá su renglón, o presioná F4 para abrir el último.";
        public const string Atajos = "Se abre la línea de venta. Abajo están los atajos: B o barra para bonificar, C para la cantidad y E para eliminar.";
        public const string Cantidad = "Con la C cambiás la cantidad. Escribila, o usá los botones más y menos.";
        public const string CantidadEnter = "Presioná Enter y la cantidad queda aplicada.";
        public const string F4 = "Con F4 se abre la última línea del carrito.";
        public const string Eliminar = "Con la E se elimina el producto. Confirmá con Enter, o con la N si te arrepentiste.";
        public const string Anulada = "La línea queda tachada y ya no suma al total.";
        public const string Precio = "Para bonificar un producto, tocá su renglón y presioná la B, o la barra.";
        public const string PrecioEscribir = "Escribí el precio bonificado: el porcentaje de descuento se calcula solo.";
        public const string Aplicar = "Presioná Enter para aplicar la bonificación.";
        public const string PrecioListo = "El renglón queda con el precio bonificado y el porcentaje al lado.";
        public const string Porcentaje = "Para bonificar por porcentaje, presioná la barra dos veces: la segunda tilda Bonificar por porcentaje.";
        public const string PorcentajeEscribir = "Escribí el porcentaje. Con un número negativo, en vez de descuento se aplica un recargo.";
        public const string Permiso = "Si tu usuario no tiene permiso para bonificar, el sistema pide que autorice otro usuario que lo tenga.";
        public const string TodasAbrir = "Para bonificar todos los productos a la vez, abrí cualquier renglón.";
        public const string TodasBarra = "Como este ya tiene bonificación, se abre directo en el porcentaje. Presioná la barra y se tilda Aplicar a todos los productos.";
        public const string TodasEscribir = "Escribí el porcentaje y presioná Enter.";
        public const string TodasListo = "Todos los productos quedan con el mismo porcentaje, y reemplaza las bonificaciones que tenían.";
        public const string GlobalFin = "Para hacer un descuento a toda la venta, también podés hacerlo al cobrar: presioná Fin y después la barra.";
        public const string GlobalPct = "Escribí el porcentaje y presioná Enter. Con un número negativo es un recargo.";
        public const string GlobalTotal = "Ves el descuento aplicado y el total a cobrar. Después elegís la forma de pago, como siempre.";
        public const string GlobalEscape = "En este ejemplo cerramos la ventana con la cruz: el descuento no se aplica y volvemos al carrito.";
        public const string Fin = "Presioná Fin para cobrar.";
        public const string GlobalNo = "Ojo: el descuento a toda la venta solo se puede si ningún producto tiene bonificación propia. Como acá ya hay, al presionar la barra el sistema avisa.";
        public const string Cobrar = "Cerrá el aviso y cobrá como siempre: el uno es efectivo.";
        public const string Listo = "Listo. Así se corrigen y se bonifican los productos del carrito.";

        public static readonly string[] Todas =
        {
            Intro, Atajos, Cantidad, CantidadEnter, F4, Eliminar, Anulada, Precio, PrecioEscribir, Aplicar, PrecioListo,
            Porcentaje, PorcentajeEscribir, Permiso, TodasAbrir, TodasBarra, TodasEscribir, TodasListo, GlobalFin,
            GlobalPct, GlobalTotal, GlobalEscape, Fin, GlobalNo, Cobrar, Listo
        };
    }

    private const string SelFilaVacio = "#tablaItems tr.fila-item:has-text('Vacío especial')";
    private const string SelFilaChorizo = "#tablaItems tr.fila-item:has-text('Chorizo casero')";

    // Fuera de camara: caja abierta (si hace falta) y tres productos en el carrito (dos pesables y la gaseosa por EAN).
    private static async Task PrepararLineasAsync(IPage page)
    {
        await PosComun.EntrarAlPosAsync(page, null);
        await CargarSilencioAsync(page, ("9901", "1.5"), ("9902", "1"));
        // El EAN tipeado rapido + Enter entra como lectura del lector: se agrega solo con cantidad 1.
        await page.ClickAsync("#inputCodigo");
        await page.Keyboard.TypeAsync(EanEjemplo, new KeyboardTypeOptions { Delay = 12 });
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 3",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
        await page.WaitForTimeoutAsync(800);
    }

    // Espera la ventana "Linea de venta" abierta (estado = Visible) o cerrada (Hidden), y la animacion.
    private static async Task EsperarLineaAsync(IPage page, WaitForSelectorState estado)
    {
        await page.Locator("#modalLineaVenta").WaitForAsync(new LocatorWaitForOptions { State = estado, Timeout = 10000 });
        await page.WaitForTimeoutAsync(estado == WaitForSelectorState.Visible ? 700 : 500);
    }

    // Deja el cursor en el campo y su contenido seleccionado (el POS ya lo hace al abrir el bloque, pero con la
    // animacion puede no llegar a tiempo): asi lo que se tipea reemplaza el valor.
    private static async Task SeleccionarCampoAsync(IPage page, string id)
    {
        await page.WaitForFunctionAsync("(id) => { var e = document.getElementById(id); return e && e.offsetParent && !e.readOnly; }", id,
            new PageWaitForFunctionOptions { Timeout = 5000, PollingInterval = 100 });
        await page.EvaluateAsync("(id) => { var e = document.getElementById(id); e.focus(); e.select(); }", id);
    }

    private static async Task<string> GrabarLineasAsync(IPage page, Grabador g)
    {
        // 1) Abrir una linea: clic en el renglon. La guia de atajos al pie de la ventana.
        await g.NarrarAsync(FrasesLineas.Intro, 100);
        await PosComun.MoverYClicAsync(page, SelFilaChorizo);
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await page.EvaluateAsync("() => marcar(document.getElementById('posLineaAtajosHint'), 1)");
        await g.NarrarAsync(FrasesLineas.Atajos);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Cantidad (C): 1 -> 2 unidades del chorizo.
        await PosComun.ApretarAsync(page, "c", "C");
        await page.Locator("#btnAplicarCantidad").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(400);
        await page.EvaluateAsync("() => { marcar(document.getElementById('btnCantMenos'), 1); marcar(document.getElementById('btnCantMas'), 2); }");
        await g.NarrarAsync(FrasesLineas.Cantidad, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await SeleccionarCampoAsync(page, "modalCantidad");
        await page.Keyboard.TypeAsync("2", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(600);
        await g.NarrarAsync(FrasesLineas.CantidadEnter, 100);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        await page.WaitForTimeoutAsync(600);

        // 3) Eliminar (F4 -> E -> Enter): la gaseosa queda anulada y tachada.
        await g.NarrarAsync(FrasesLineas.F4, 100);
        await PosComun.ApretarAsync(page, "F4", "F4");
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await g.NarrarAsync(FrasesLineas.Eliminar, 100);
        await PosComun.ApretarAsync(page, "e", "E");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await page.WaitForTimeoutAsync(900);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        await page.WaitForFunctionAsync("() => !!document.querySelector('#tablaItems tr.fila-anulada')", null,
            new PageWaitForFunctionOptions { Timeout = 5000, PollingInterval = 100 });
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("() => marcar(document.querySelector('#tablaItems tr.fila-anulada'), 1)");
        await g.NarrarAsync(FrasesLineas.Anulada);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 3b) Descuento a toda la venta al cobrar (Fin -> "/" -> 10 -> Enter), sin bonificaciones en el carrito todavia;
        // se cierra con la cruz (al reabrir la forma de pago el descuento arranca en cero, ver forma-pago.js). Escape no
        // sirve aca: tras el Enter el campo queda deshabilitado y el foco fuera de la ventana (probado 2026-11-09).
        await g.NarrarAsync(FrasesLineas.GlobalFin, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(800);
        await PosComun.ApretarAsync(page, "/", "/");
        await page.Locator("#bloquePorcentajeTotalVenta").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await SeleccionarCampoAsync(page, "txtPorcentajeTotalVenta");
        await page.WaitForTimeoutAsync(400);
        await g.NarrarAsync(FrasesLineas.GlobalPct, 100);
        await page.Keyboard.TypeAsync("10", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(600);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => { marcar(document.getElementById('lblTotalConDescuentoTotalVenta'), 1); marcar(document.getElementById('totalVenta'), 2); }");
        await g.NarrarAsync(FrasesLineas.GlobalTotal);
        await page.EvaluateAsync("() => limpiarMarcas()");
        // El aviso breve "Descuento aplicado" (toast de 2,2 s) ya se fue mientras se narraba.
        await g.NarrarAsync(FrasesLineas.GlobalEscape, 100);
        await PosComun.MoverYClicAsync(page, "#modalFormaPago .modal-header .close");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 5000 });
        await page.WaitForTimeoutAsync(700);

        // 4) Bonificar por precio (B): vacio de 12.500 a 11.000 el kilo (12 %).
        await g.NarrarAsync(FrasesLineas.Precio, 100);
        await PosComun.MoverYClicAsync(page, SelFilaVacio);
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await PosComun.ApretarAsync(page, "b", "B");
        await page.Locator("#btnAplicarBonificacion").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(500);
        await g.NarrarAsync(FrasesLineas.PrecioEscribir, 100);
        await SeleccionarCampoAsync(page, "txtPrecioKg");
        await page.Keyboard.TypeAsync("11000", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("() => marcar(document.getElementById('txtPorcentaje'), 1)");
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesLineas.Aplicar, 100);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        // El vacio es el primer renglon (querySelector no entiende :has-text de Playwright).
        await page.EvaluateAsync("() => marcar(document.querySelector('#tablaItems tr.fila-item'), 1)");
        await g.NarrarAsync(FrasesLineas.PrecioListo);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 5) Bonificar por porcentaje ("/" "/"): chorizo 10 %.
        await PosComun.MoverYClicAsync(page, SelFilaChorizo);
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await g.NarrarAsync(FrasesLineas.Porcentaje, 100);
        await PosComun.ApretarAsync(page, "/", "/");
        await page.Locator("#btnAplicarBonificacion").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await SeleccionarCampoAsync(page, "txtPrecioKg");
        await page.WaitForTimeoutAsync(500);
        await PosComun.ApretarAsync(page, "/", "/");
        await page.WaitForFunctionAsync("() => document.getElementById('chkPorcentaje').checked", null,
            new PageWaitForFunctionOptions { Timeout = 5000, PollingInterval = 100 });
        await page.WaitForTimeoutAsync(500);
        await g.NarrarAsync(FrasesLineas.PorcentajeEscribir, 100);
        await SeleccionarCampoAsync(page, "txtPorcentaje");
        await page.Keyboard.TypeAsync("10", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(700);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        await g.NarrarAsync(FrasesLineas.Permiso);

        // 6) Bonificar todas: el vacio ya bonificado se abre en el porcentaje; "/" tilda "Aplicar a todos".
        await g.NarrarAsync(FrasesLineas.TodasAbrir, 100);
        await PosComun.MoverYClicAsync(page, SelFilaVacio);
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await SeleccionarCampoAsync(page, "txtPorcentaje");
        await page.EvaluateAsync("() => marcar(document.getElementById('txtPorcentaje'), 1)");
        await g.NarrarAsync(FrasesLineas.TodasBarra, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await SeleccionarCampoAsync(page, "txtPorcentaje");
        await PosComun.ApretarAsync(page, "/", "/");
        await page.WaitForFunctionAsync("() => document.getElementById('chkBonificarTodos').checked", null,
            new PageWaitForFunctionOptions { Timeout = 5000, PollingInterval = 100 });
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("() => marcar(document.getElementById('msgBonificarTodos'), 1)");
        await g.NarrarAsync(FrasesLineas.TodasEscribir, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await SeleccionarCampoAsync(page, "txtPorcentaje");
        await page.Keyboard.TypeAsync("15", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(600);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaItems'), 1)");
        await g.NarrarAsync(FrasesLineas.TodasListo);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 7) Cobrar: el descuento a toda la venta ("/") ahora se rechaza porque ya hay bonificaciones por producto.
        await g.NarrarAsync(FrasesLineas.Fin, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesLineas.GlobalNo, 100);
        await PosComun.ApretarAsync(page, "/", "/");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        // Tiempo para leer el aviso (la voz ya lo explico antes de la barra).
        await page.WaitForTimeoutAsync(3500);
        await g.NarrarAsync(FrasesLineas.Cobrar, 100);
        await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 5000 });
        await page.WaitForTimeoutAsync(500);
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, 40, new MouseMoveOptions { Steps = 10 });
        // El aviso devuelve el foco al control anterior; si es un campo de texto, los numeros de forma de pago no
        // responden (forma-pago.js los ignora con el foco en un input).
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "1", "1");
        string idVenta = await PosComun.EsperarPostVentaAsync(page);
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesLineas.Listo);
        await page.WaitForTimeoutAsync(600);
        return idVenta;
    }

    // ===================== Tema "misventas": revisar, reimprimir y corregir ventas de la caja =====================
    // Verificado en el codigo (2026-11-09): F6 -> "Mis ventas" (_MisVentas.cshtml); tocar la tarjeta despliega el panel
    // (_DetalleVentaResumen: "Modificar venta", "Cambiar forma de pago", "Abrir detalle"); el detalle completo
    // (_DetalleVentaCard) suma "Factura / Imprimir" (_ModalComprobanteVenta: ticket, PDF, email, factura). "Modificar
    // venta" abre el POS en edicion (banner "Modificando venta #", "Salir edicion"); en la forma de pago Enter mantiene la
    // actual (forma-pago.js puedeMantenerFormaPagoConEnter) y al guardar sale "Venta actualizada" y vuelve al POS.
    // Reglas (VentasController.PuedeModificarUltimaVenta / PuedeCambiarFormaPago): ventas de la caja abierta del
    // vendedor y dentro de los dias del permiso "POS - Ultimas Ventas"; sin permiso, "(requiere autorizacion)".

    private static class FrasesMisVentas
    {
        public const string F6 = "Para revisar las ventas de tu caja, presioná F6 y tocá Mis ventas.";
        public const string Lista = "Están las ventas desde que abriste la caja. Tocá una para desplegarla.";
        public const string Panel = "Ves los productos y el total. Desde acá también podés modificarla o cambiarle la forma de pago.";
        public const string AbrirDetalle = "Con Abrir detalle ves la venta completa: cliente, comprobante, forma de pago y productos.";
        public const string Imprimir = "Con Factura o Imprimir volvés a sacar el comprobante: el ticket, el PDF, el email o la factura electrónica.";
        public const string Ticket = "Por ejemplo, el ticket otra vez.";
        public const string Modificar = "Para corregir la venta, tocá Modificar venta.";
        public const string Edicion = "Se abre en el punto de venta, en modo edición. Los productos que ya estaban mantienen su precio original.";
        public const string SalirEdicion = "Si te arrepentís, Salir edición vuelve sin cambiar nada.";
        public const string Cambio = "Corregí lo que haga falta. Acá, el chorizo pasa a dos unidades.";
        public const string FinEdicion = "Presioná Fin. Arriba dice la forma de pago actual: con Enter se mantiene.";
        public const string Actualizada = "La venta quedó actualizada. Con Enter volvés al punto de venta.";
        public const string CambiarFp = "Si solo cambia cómo se pagó, por ejemplo la clienta lo deja en su cuenta, usá Cambiar forma de pago.";
        public const string CambiarFpPos = "Los productos quedan fijos. Presioná Fin y elegí la nueva forma: el cuatro es cuenta corriente.";
        public const string Resultado = "En la lista ya se ven los cambios: la venta de la clienta pasó a cuenta corriente y la otra tiene el total nuevo.";
        public const string Reglas = "Solo podés modificar ventas de tu caja abierta, y dentro de los días que permite tu usuario.";
        public const string ReglasPermiso = "Sin ese permiso, el botón dice requiere autorización y otro usuario tiene que autorizarla.";
        public const string Listo = "Listo. Así se revisan, se reimprimen y se corrigen las ventas.";

        public static readonly string[] Todas =
        {
            F6, Lista, Panel, AbrirDetalle, Imprimir, Ticket, Modificar, Edicion, SalirEdicion, Cambio, FinEdicion,
            Actualizada, CambiarFp, CambiarFpPos, Resultado, Reglas, ReglasPermiso, Listo
        };
    }

    // Fuera de camara: caja abierta (si hace falta) y dos ventas en efectivo: una a consumidor final (vacio y chorizo)
    // y otra a la clienta (chorizo). Devuelve sus ids.
    private static async Task<(string, string)> PrepararMisVentasAsync(IPage page)
    {
        await PosComun.EntrarAlPosAsync(page, null);
        string venta1 = await VentaEfectivoSilencioAsync(page, false, ("9901", "1.25"), ("9902", "1"));
        string venta2 = await VentaEfectivoSilencioAsync(page, true, ("9902", "2"));
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
        await page.WaitForTimeoutAsync(800);
        return (venta1, venta2);
    }

    // Carga los productos, elige a la clienta si se pide, cobra en efectivo y deja el POS en una venta nueva.
    private static async Task<string> VentaEfectivoSilencioAsync(IPage page, bool conCliente, params (string Codigo, string Cantidad)[] productos)
    {
        await CargarSilencioAsync(page, productos);
        if (conCliente) await ElegirClienteAsync(page, null);
        await PosComun.ApretarAsync(page, "End", "Fin", false);
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(600);
        await PosComun.ApretarAsync(page, "1", "1", false);
        string id = await PosComun.EsperarPostVentaAsync(page);
        await PosComun.ApretarAsync(page, "1", "1", false);
        await PosComun.EsperarVentaNuevaAsync(page);
        await PosComun.EsperarPosListoAsync(page);
        return id;
    }

    // F6 -> Mis ventas (con o sin narracion).
    private static async Task AbrirMisVentasAsync(IPage page, Grabador g, bool narrar)
    {
        if (narrar) await g.NarrarAsync(FrasesMisVentas.F6, 100);
        await PosComun.ApretarAsync(page, "F6", "F6");
        await page.Locator("#btnAbrirMisVentasDesdeActividades").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1500);
        await PosComun.MoverYClicAsync(page, "#btnAbrirMisVentasDesdeActividades");
        await page.Locator("#misVentasFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1500);
    }

    // Toca la tarjeta de la venta y espera el panel desplegado con sus acciones.
    private static async Task DesplegarVentaAsync(IPage page, string idVenta)
    {
        await PosComun.MoverYClicAsync(page, $".venta-item[data-venta-id='{idVenta}'] .venta-total");
        await page.Locator($".venta-item[data-venta-id='{idVenta}'] .venta-abrir-detalle").WaitForAsync(
            new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(900);
    }

    // Hace clic en un link que navega (POS en edicion) y espera el POS cargado.
    private static async Task ClicYEsperarPosAsync(IPage page, string selector)
    {
        await page.RunAndWaitForNavigationAsync(() => PosComun.MoverYClicAsync(page, selector),
            new PageRunAndWaitForNavigationOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 20000 });
        await PosComun.EsperarPosListoAsync(page);
    }

    // "Venta actualizada" -> Enter -> vuelve al POS (navega).
    private static async Task CerrarVentaActualizadaAsync(IPage page, Grabador g)
    {
        await page.Locator(".swal2-popup:has-text('Venta actualizada')").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesMisVentas.Actualizada, 100);
        await page.RunAndWaitForNavigationAsync(() => PosComun.ApretarAsync(page, "Enter", "Enter"),
            new PageRunAndWaitForNavigationOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 20000 });
        await PosComun.EsperarPosListoAsync(page);
    }

    private static async Task GrabarMisVentasAsync(IPage page, Grabador g, string venta1, string venta2)
    {
        // 1) Lista y panel desplegado de la primera venta.
        await AbrirMisVentasAsync(page, g, true);
        await g.NarrarAsync(FrasesMisVentas.Lista, 100);
        await DesplegarVentaAsync(page, venta1);
        await page.EvaluateAsync("(id) => { var p = document.querySelector('.venta-item[data-venta-id=\"' + id + '\"] .venta-detalle-panel'); if (p) marcar(p, 1); }", venta1);
        await g.NarrarAsync(FrasesMisVentas.Panel);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Detalle completo y reimpresion del ticket (impresora simulada).
        await g.NarrarAsync(FrasesMisVentas.AbrirDetalle, 100);
        await PosComun.MoverYClicAsync(page, $".venta-item[data-venta-id='{venta1}'] .venta-abrir-detalle");
        await page.Locator("#btnFacturaImprimirDetalle").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1500);
        await g.NarrarAsync(FrasesMisVentas.Imprimir, 100);
        await PosComun.MoverYClicAsync(page, "#btnFacturaImprimirDetalle");
        await page.Locator("#btnCvTicket").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(1200);
        await g.NarrarAsync(FrasesMisVentas.Ticket, 100);
        await PosComun.MoverYClicAsync(page, "#btnCvTicket");
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 100 });
        await page.EvaluateAsync("() => window.__impresionEnCurso.then(function () { return null; })");
        await page.EvaluateAsync("() => { window.__impresionEnCurso = null; }");
        await page.WaitForTimeoutAsync(500);
        if (await page.Locator("#modalComprobanteVenta.show").CountAsync() > 0)
        {
            await PosComun.MoverYClicAsync(page, "#modalComprobanteVenta .btn-close");
            await page.Locator("#modalComprobanteVenta").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
            await page.WaitForTimeoutAsync(600);
        }

        // 3) Modificar venta: el chorizo pasa de 1 a 2 unidades y se guarda manteniendo la forma de pago (Enter).
        await page.EvaluateAsync("() => marcar(document.getElementById('btnModificarVentaDetalle'), 1)");
        await g.NarrarAsync(FrasesMisVentas.Modificar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await ClicYEsperarPosAsync(page, "#btnModificarVentaDetalle");
        await page.EvaluateAsync("() => { var b = document.querySelector('.pos-restore-banner'); if (b) marcar(b, 1); }");
        await g.NarrarAsync(FrasesMisVentas.Edicion);
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('btnCancelarItem'), 1); }");
        await g.NarrarAsync(FrasesMisVentas.SalirEdicion);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesMisVentas.Cambio, 100);
        await PosComun.MoverYClicAsync(page, SelFilaChorizo);
        await EsperarLineaAsync(page, WaitForSelectorState.Visible);
        await PosComun.ApretarAsync(page, "c", "C");
        await page.Locator("#btnAplicarCantidad").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await SeleccionarCampoAsync(page, "modalCantidad");
        await page.WaitForTimeoutAsync(300);
        await page.Keyboard.TypeAsync("2", new KeyboardTypeOptions { Delay = 170 });
        await page.WaitForTimeoutAsync(500);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await EsperarLineaAsync(page, WaitForSelectorState.Hidden);
        await page.WaitForTimeoutAsync(600);
        await g.NarrarAsync(FrasesMisVentas.FinEdicion, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await CerrarVentaActualizadaAsync(page, g);

        // 4) Cambiar forma de pago de la venta de la clienta: efectivo -> cuenta corriente.
        await AbrirMisVentasAsync(page, g, false);
        await DesplegarVentaAsync(page, venta2);
        string selCambiar = $".venta-item[data-venta-id='{venta2}'] a.venta-accion-pos:has-text('Cambiar forma de pago')";
        await page.EvaluateAsync("(id) => { var a = [...document.querySelectorAll('.venta-item[data-venta-id=\"' + id + '\"] a.venta-accion-pos')].find(function (x) { return /forma de pago/i.test(x.textContent); }); if (a) marcar(a, 1); }", venta2);
        await g.NarrarAsync(FrasesMisVentas.CambiarFp);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await ClicYEsperarPosAsync(page, selCambiar);
        await page.WaitForTimeoutAsync(500);
        await g.NarrarAsync(FrasesMisVentas.CambiarFpPos, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "4", "4");
        await CerrarVentaActualizadaAsync(page, g);

        // 5) Reglas y permisos, sobre la lista con las dos ventas ya corregidas.
        await AbrirMisVentasAsync(page, g, false);
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista - 60, new MouseMoveOptions { Steps = 15 });
        await page.EvaluateAsync("(ids) => ids.forEach(function (id, i) { var e = document.querySelector('.venta-item[data-venta-id=\"' + id + '\"]'); if (e) marcar(e, i + 1); })",
            new[] { venta2, venta1 });
        await g.NarrarAsync(FrasesMisVentas.Resultado);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesMisVentas.Reglas);
        await g.NarrarAsync(FrasesMisVentas.ReglasPermiso);
        await g.NarrarAsync(FrasesMisVentas.Listo);
        await page.WaitForTimeoutAsync(600);
    }

    // ===================== Tema "borradores": recuperar una venta sin guardar =====================
    // Verificado en el codigo (2026-11-10, pos-borrador.js, POS.cshtml POSDraft, VentasController.Borradores.cs):
    //  - el carrito se guarda en el navegador (localStorage) y en el servidor ("Venta resguardada HH:MM", latido cada
    //    20 s); al volver a entrar al POS en el mismo navegador, POSDraft.restore() lo vuelve a cargar solo;
    //  - si el navegador no lo tiene (otra PC, datos borrados), queda en el servidor: campana de arriba (las propias)
    //    y F1 -> "Ver ventas sin guardar" (toda la sucursal: usuario, inicio, ultima senal, estado, cliente, total);
    //  - "En uso" mientras tuvo latido en los ultimos 5 min (PosBorradorSettings); si es propia se carga igual
    //    confirmando ("Figura en uso" -> "Cargar igual"); "Interrumpida" se carga directo. Cerrar la pestana
    //    (pagehide) la deja interrumpida enseguida; un corte de luz no avisa nada.
    //  - "Descartar" pide motivo (queda registrado y se avisa al administrador); las de otro usuario piden supervisor.
    // Simulacion: el "corte de luz" es una recarga que no avisa al servidor (PosNavegandoInternoPOS) y la "otra
    // computadora" ademas borra el carrito del navegador antes de recargar.

    private static class FrasesBorradores
    {
        public const string Resguardo = "Mientras cargás una venta, el punto de venta la va guardando. Abajo dice venta resguardada, con la hora.";
        public const string Corte = "Si se corta la luz o se cierra el navegador antes de cobrar, la venta no se pierde.";
        public const string MismaPc = "Al volver a entrar al punto de venta en la misma computadora, la venta aparece sola en el carrito.";
        public const string Seguir = "Seguís con la venta como si nada.";
        public const string OtraPc = "Si entrás desde otra computadora, o el navegador no la guardó, la venta queda en el sistema.";
        public const string Campana = "La campana de arriba avisa que tenés una venta sin guardar.";
        public const string F1 = "Para verlas, presioná F1 y tocá Ver ventas sin guardar.";
        public const string Lista = "Ves quién la cargaba, cuándo empezó, la última señal, el estado, el cliente y el total.";
        public const string Items = "Con Ver ítems ves los productos.";
        public const string Descartar = "Si no se va a cobrar, Descartar pide un motivo; queda registrado y se avisa al administrador.";
        public const string Otro = "Las ventas de otro usuario piden la autorización de un supervisor.";
        public const string Cargar = "Para seguirla, tocá Cargar al carrito.";
        public const string EnUso = "Si el corte fue hace un rato, figura en uso unos minutos. Como es tuya, confirmá con Cargar igual.";
        public const string Cargada = "La venta vuelve al carrito. Revisá los precios: son los de cuando se armó la venta.";
        public const string Cobrar = "Y cobrala como siempre: Fin y el uno, efectivo.";
        public const string Listo = "Listo. Así se recupera una venta que quedó sin guardar.";

        public static readonly string[] Todas =
        {
            Resguardo, Corte, MismaPc, Seguir, OtraPc, Campana, F1, Lista, Items, Descartar, Otro, Cargar, EnUso, Cargada,
            Cobrar, Listo
        };
    }

    // Script de inicio: con la marca "__otraPc" (la deja CorteYVolverAsync), borra el carrito guardado en el navegador
    // antes de que el POS lo lea, como si la pagina se abriera en otra computadora.
    private const string ScriptOtraPc = @"(function () {
        try {
            if (sessionStorage.getItem('__otraPc') !== '1') return;
            sessionStorage.removeItem('__otraPc');
            Object.keys(localStorage).filter(function (k) { return k.indexOf('carnisys-pos-venta-en-curso') === 0; })
                .forEach(function (k) { localStorage.removeItem(k); });
        } catch (e) { console.warn('AyudaMedia: no se pudo simular la otra computadora', e); }
    })();";

    // Fuera de camara: caja abierta (si hace falta) y una venta a la clienta en el carrito, ya resguardada en el servidor.
    private static async Task PrepararBorradoresAsync(IPage page)
    {
        await page.Context.AddInitScriptAsync(ScriptOtraPc);
        await PosComun.EntrarAlPosAsync(page, null);
        await CargarSilencioAsync(page, ("9901", "1.5"), ("9902", "1"));
        await ElegirClienteAsync(page, null);
        await page.WaitForFunctionAsync("() => /resguardada/i.test(document.getElementById('posBorradorEstado')?.textContent || '')",
            null, new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
        await page.WaitForTimeoutAsync(1500);
    }

    // Pantalla negra con un cartel (el "corte de luz" / "otra computadora"), y recarga del POS sin avisar al servidor
    // (como un corte de luz). borrarNavegador = ademas se borra el carrito guardado en el navegador.
    private static async Task CorteYVolverAsync(IPage page, string cartel, bool borrarNavegador)
    {
        await page.EvaluateAsync(@"(t) => {
            var d = document.createElement('div');
            d.style.cssText = 'position:fixed;inset:0;background:#0b0f14;z-index:2147483647;display:flex;align-items:center;justify-content:center;color:#fff;font:600 34px Arial,sans-serif;opacity:0;transition:opacity .5s';
            d.textContent = t;
            document.body.appendChild(d);
            requestAnimationFrame(function () { d.style.opacity = '1'; });
        }", cartel);
        await page.WaitForTimeoutAsync(2600);
        // El carrito del navegador no se puede borrar antes de salir: el beforeunload de pos-multi-instance.js lo
        // vuelve a guardar. Se deja una marca y lo borra el script de inicio de la pagina nueva (ScriptOtraPc), antes
        // de que el POS lo lea.
        await page.RunAndWaitForNavigationAsync(() => page.EvaluateAsync(@"(borrar) => {
                window.PosNavegandoInternoPOS = true;
                if (window.desactivarAvisoSalidaPOS) window.desactivarAvisoSalidaPOS();
                if (borrar) sessionStorage.setItem('__otraPc', '1');
                location.reload();
            }", borrarNavegador),
            new PageRunAndWaitForNavigationOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 20000 });
        await PosComun.EsperarPosListoAsync(page);
        await page.WaitForTimeoutAsync(800);
    }

    private static async Task<string> GrabarBorradoresAsync(IPage page, Grabador g)
    {
        // 1) El resguardo automatico.
        await page.EvaluateAsync("() => marcar(document.getElementById('posBorradorEstado'), 1)");
        await g.NarrarAsync(FrasesBorradores.Resguardo);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Corte de luz y vuelta en la misma computadora: el navegador la restaura solo.
        await g.NarrarAsync(FrasesBorradores.Corte, 100);
        await CorteYVolverAsync(page, "Se cortó la luz…", false);
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 2", null,
            new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaItems'), 1)");
        await g.NarrarAsync(FrasesBorradores.MismaPc);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesBorradores.Seguir);

        // 3) Otra computadora: el navegador no la tiene; queda en el servidor.
        await g.NarrarAsync(FrasesBorradores.OtraPc, 100);
        await CorteYVolverAsync(page, "Otra computadora", true);
        await page.WaitForFunctionAsync(
            "() => !document.querySelector('#tablaItems tr.fila-item') && !document.getElementById('campanaVentasPOSContador').classList.contains('d-none')",
            null, new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.EvaluateAsync("() => marcar(document.getElementById('campanaVentasPOS'), 1)");
        await g.NarrarAsync(FrasesBorradores.Campana);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 4) F1 -> Ver ventas sin guardar.
        await g.NarrarAsync(FrasesBorradores.F1, 100);
        await PosComun.ApretarAsync(page, "F1", "F1");
        await page.Locator("#colVentasSinCerrarAyuda button").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(800);
        await PosComun.MoverYClicAsync(page, "#colVentasSinCerrarAyuda button");
        string selFila = "#contenedorVentasSinCerrarPOS > .table-responsive > table > tbody > tr[data-fic-revisada='si']:not(.bg-light)";
        await page.Locator(selFila).First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync("(s) => marcar(document.querySelector(s), 1)", selFila);
        await g.NarrarAsync(FrasesBorradores.Lista);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesBorradores.Items, 100);
        await PosComun.MoverYClicAsync(page, selFila + " button.btn-outline-secondary");
        await page.WaitForTimeoutAsync(1800);
        await page.EvaluateAsync("(s) => marcar(document.querySelector(s + ' button.btn-outline-danger'), 1)", selFila);
        await g.NarrarAsync(FrasesBorradores.Descartar);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesBorradores.Otro);

        // 5) Cargar al carrito (figura en uso: es propia, se confirma con "Cargar igual").
        await g.NarrarAsync(FrasesBorradores.Cargar, 100);
        await PosComun.MoverYClicAsync(page, selFila + " button.btn-success");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(900);
        if (await page.Locator(".swal2-popup:has-text('Figura en uso')").CountAsync() > 0)
        {
            await g.NarrarAsync(FrasesBorradores.EnUso, 100);
            await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        }
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 2", null,
            new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaItems'), 1)");
        await g.NarrarAsync(FrasesBorradores.Cargada);
        await page.EvaluateAsync("() => limpiarMarcas()");
        // El aviso "Venta cargada al carrito" se cierra solo (3,5 s); se espera que no quede encima antes de cobrar.
        await page.WaitForFunctionAsync("() => !document.querySelector('.swal2-popup')", null,
            new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });

        // 6) Cobrar.
        await g.NarrarAsync(FrasesBorradores.Cobrar, 100);
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista - 60, new MouseMoveOptions { Steps = 10 });
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "1", "1");
        string idVenta = await PosComun.EsperarPostVentaAsync(page);
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesBorradores.Listo);
        await page.WaitForTimeoutAsync(600);
        return idVenta;
    }

    // ===================== Tema "cierre": el conteo de cierre del cajero ("Mi cierre", F6) =====================
    // Verificado en el codigo (2026-11-10, Cajas/_MiCierreCaja.cshtml, _MisEgresosCaja.cshtml, post-comprobante.js):
    // F6 -> "Mi cierre" abre "Mi cierre de caja": efectivo contado (a mano o con el contador de billetes, que deja el
    // detalle en "Conteo de billetes") y "Guardar mi cierre". Al guardar sale la ventana del comprobante (1 cerrar,
    // 2 ticket, 3 PDF, 4 email). No cierra la caja ni es un egreso: el encargado lo ve al cerrar la caja (Cajas >
    // Cajas abiertas). Mientras la caja siga abierta se corrige: el boton pasa a "Actualizar mi cierre" ("Modo
    // actualizar"). Si el importe se cambia a mano y no coincide con el conteo, avisa que el conteo se borra.

    private static class FrasesCierre
    {
        public const string F6 = "Al terminar el turno, contá tu caja y cargá tu cierre: presioná F6 y tocá Mi cierre.";
        public const string Ventana = "Escribí el efectivo que contaste en la caja, billetes y monedas.";
        public const string Contador = "Es más fácil con el contador de billetes: tocá el botón del billete.";
        public const string Cantidades = "Cargá cuántos billetes tenés de cada uno: el total se calcula solo.";
        public const string Aceptar = "Tocá Aceptar.";
        public const string Detalle = "El total pasa al efectivo contado y abajo queda el detalle del conteo.";
        public const string Guardar = "Tocá Guardar mi cierre.";
        public const string Comprobante = "Quedó guardado. Podés imprimir el comprobante del conteo: el dos es el ticket.";
        public const string Corregir = "Si te equivocaste, el botón ahora dice Actualizar mi cierre.";
        public const string ModoActualizar = "Lo podés corregir las veces que haga falta, hasta que el encargado cierre la caja.";
        public const string Encargado = "El encargado ve tu conteo al cerrar tu caja, en Cajas abiertas.";
        public const string NoEgreso = "Tu cierre no saca plata de la caja: no es un egreso, es solo el conteo.";
        public const string Listo = "Listo. Así se carga el cierre de caja.";

        public static readonly string[] Todas =
        {
            F6, Ventana, Contador, Cantidades, Aceptar, Detalle, Guardar, Comprobante, Corregir, ModoActualizar, Encargado,
            NoEgreso, Listo
        };
    }

    // F6 -> espera "Mis actividades" con el boton de mi cierre.
    private static async Task AbrirMisActividadesAsync(IPage page)
    {
        await PosComun.ApretarAsync(page, "F6", "F6");
        await page.Locator("#btnMiCierreCaja").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1500);
    }

    private static async Task GrabarCierreAsync(IPage page, Grabador g)
    {
        // 1) F6 -> Mi cierre.
        await g.NarrarAsync(FrasesCierre.F6, 100);
        await AbrirMisActividadesAsync(page);
        await page.EvaluateAsync("() => marcar(document.getElementById('btnMiCierreCaja'), 1)");
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#btnMiCierreCaja");
        await page.Locator("#miCierreImporte").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync("() => marcar(document.getElementById('miCierreImporte').closest('.input-group'), 1)");
        await g.NarrarAsync(FrasesCierre.Ventana);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Contador de billetes: 3 x 20.000, 2 x 1.000, 1 x 200 y 1 x 100 = $ 62.300.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnCalculadoraBilletesMiCierre'), 1)");
        await g.NarrarAsync(FrasesCierre.Contador, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#btnCalculadoraBilletesMiCierre");
        await page.Locator("#modalCalculadoraBilletes").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(800);
        await g.NarrarAsync(FrasesCierre.Cantidades, 100);
        foreach (var (denominacion, cantidad) in new[] { ("20000", "3"), ("1000", "2"), ("200", "1"), ("100", "1") })
        {
            await PosComun.MoverYClicAsync(page, $"#modalCalculadoraBilletes input[data-denominacion='{denominacion}']");
            await page.Keyboard.TypeAsync(cantidad, new KeyboardTypeOptions { Delay = 150 });
            await page.WaitForTimeoutAsync(500);
        }
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesCierre.Aceptar, 100);
        await PosComun.MoverYClicAsync(page, "#btnAceptarCalculadoraBilletes");
        await page.Locator("#modalCalculadoraBilletes").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => { marcar(document.getElementById('miCierreImporte').closest('.input-group'), 1); marcar(document.getElementById('miCierreConteoBilletes'), 2); }");
        await g.NarrarAsync(FrasesCierre.Detalle);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 3) Guardar y ticket del conteo (impresora simulada).
        await g.NarrarAsync(FrasesCierre.Guardar, 100);
        await PosComun.MoverYClicAsync(page, "#btnGuardarMiCierre");
        await page.Locator("#btnPcCerrar").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(900);
        await g.NarrarAsync(FrasesCierre.Comprobante, 100);
        await PosComun.ApretarAsync(page, "2", "2");
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 100 });
        await page.EvaluateAsync("() => window.__impresionEnCurso.then(function () { return null; })");
        await page.EvaluateAsync("() => { window.__impresionEnCurso = null; }");
        await page.WaitForFunctionAsync("() => !document.querySelector('.modal.show')", null,
            new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(800);

        // 4) Corregir: el boton pasa a "Actualizar mi cierre" y la ventana abre en "Modo actualizar".
        await AbrirMisActividadesAsync(page);
        await page.EvaluateAsync("() => marcar(document.getElementById('btnMiCierreCaja'), 1)");
        await g.NarrarAsync(FrasesCierre.Corregir);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#btnMiCierreCaja");
        await page.Locator("#miCierreModoActualizar").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync("() => marcar(document.getElementById('miCierreModoActualizar'), 1)");
        await g.NarrarAsync(FrasesCierre.ModoActualizar);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesCierre.Encargado);
        await g.NarrarAsync(FrasesCierre.NoEgreso);
        await g.NarrarAsync(FrasesCierre.Listo);
        await page.WaitForTimeoutAsync(600);
    }

    // ===================== Tema "expendios": cobrar en la caja lo que se despacho en Punto de Expendio =====================
    // Verificado en el codigo (2026-11-10, ventas-expendios-pos.js, _ModalExpendiosPOS.cshtml): AvPag (PageDown) abre
    // "Expendios" con los de hoy, estado "Pendientes" y el cursor en "Busqueda" (numero / identificacion / remito, filtra
    // al escribir; Enter carga el primero que coincide). "Cargar" en la fila hace lo mismo. Lo cargado deja de figurar en
    // "Pendientes" y en el carrito muestra "Exp.Nro". Filtro "Persona": busca por cliente y amplia la fecha a 6 meses
    // (presupuestos). "Cargar todos los expendios mostrados" y "Quitar expendios" (los cargados en esta venta).

    private static class FrasesExpendios
    {
        public const string AvPag = "Lo que despacha el carnicero en Punto de Expendio se cobra en la caja: presioná AvPag.";
        public const string Lista = "Ves los expendios de hoy pendientes de cobrar, con su número, la identificación, el sector y los productos.";
        public const string Buscar = "Escribí el número del expendio, o la identificación del cliente, y presioná Enter.";
        public const string Cargado = "El expendio pasa al carrito: cada producto muestra su número de expendio.";
        public const string Otro = "Si el cliente trae otro, presioná AvPag de nuevo. Ya no aparece el que cargaste.";
        public const string Clic = "También podés tocar Cargar en la fila.";
        public const string Persona = "Para un presupuesto de días atrás, buscá a la persona: la búsqueda se amplía a los últimos meses.";
        public const string Presupuesto = "Aparecen sus expendios y presupuestos pendientes.";
        public const string Todos = "Cargar todos carga juntos los que se ven, y Quitar expendios saca los que cargaste en esta venta.";
        public const string Cerrar = "Cerramos sin cargar el presupuesto.";
        public const string Cobrar = "Cobrá como siempre: Fin y el uno, efectivo.";
        public const string Asignados = "Los expendios cobrados quedan asignados a esta venta y ya no figuran como pendientes.";
        public const string Listo = "Listo. Así se cobran los expendios en la caja.";

        public static readonly string[] Todas =
        {
            AvPag, Lista, Buscar, Cargado, Otro, Clic, Persona, Presupuesto, Todos, Cerrar, Cobrar, Asignados, Listo
        };
    }

    // AvPag -> espera la ventana "Expendios" con la tabla ya cargada (la fila del expendio pedido visible).
    private static async Task AbrirExpendiosAsync(IPage page, string idEsperado)
    {
        await PosComun.ApretarAsync(page, "PageDown", "AvPag");
        await page.Locator("#modalExpendiosPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        if (idEsperado != null)
            await page.Locator($"#tablaExpendiosPOS tbody tr.exp-group-header[data-id-expendio='{idEsperado}']").WaitForAsync(
                new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1000);
    }

    private static async Task<string> GrabarExpendiosAsync(IPage page, Grabador g)
    {
        // 1) AvPag y la lista de hoy.
        await g.NarrarAsync(FrasesExpendios.AvPag, 100);
        await AbrirExpendiosAsync(page, "9000002");
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaExpendiosPOS'), 1)");
        await g.NarrarAsync(FrasesExpendios.Lista);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Numero + Enter: carga el expendio 9000002.
        await page.EvaluateAsync("() => marcar(document.getElementById('expFiltroTexto'), 1)");
        await g.NarrarAsync(FrasesExpendios.Buscar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await SeleccionarCampoAsync(page, "expFiltroTexto");
        await page.Keyboard.TypeAsync("9000002", new KeyboardTypeOptions { Delay = 150 });
        await page.WaitForTimeoutAsync(900);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.Locator("#modalExpendiosPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 15000 });
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 2", null,
            new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(700);
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaItems'), 1)");
        await g.NarrarAsync(FrasesExpendios.Cargado);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 3) Segundo expendio con el boton Cargar.
        await g.NarrarAsync(FrasesExpendios.Otro, 100);
        await AbrirExpendiosAsync(page, "9000003");
        string selCargar = "#tablaExpendiosPOS .btnCargarExpendioPOS[data-id-expendio='9000003']";
        await page.EvaluateAsync("(s) => marcar(document.querySelector(s), 1)", selCargar);
        await g.NarrarAsync(FrasesExpendios.Clic, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, selCargar);
        await page.Locator("#modalExpendiosPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 15000 });
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaItems tr.fila-item').length >= 3", null,
            new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(900);

        // 4) Filtro Persona: el presupuesto de la clienta (de hace 2 dias); se muestra y no se carga.
        await AbrirExpendiosAsync(page, null);
        await page.EvaluateAsync("() => marcar(document.getElementById('expFiltroPersona'), 1)");
        await g.NarrarAsync(FrasesExpendios.Persona, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#expFiltroPersona");
        await page.Keyboard.TypeAsync("Laura", new KeyboardTypeOptions { Delay = 150 });
        string selPersona = "#expPersonaLista .exp-persona-item[data-fic-revisada='si']";
        await page.Locator(selPersona).First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(600);
        await PosComun.MoverYClicAsync(page, selPersona);
        await page.Locator("#tablaExpendiosPOS tbody tr.exp-group-header[data-id-expendio='9000001']").WaitForAsync(
            new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => marcar(document.querySelector(\"#tablaExpendiosPOS tbody tr.exp-group-header[data-id-expendio='9000001']\"), 1)");
        await g.NarrarAsync(FrasesExpendios.Presupuesto);
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('chkCargarTodosExpendiosPOS').closest('.custom-control'), 1); marcar(document.getElementById('btnQuitarExpendiosPOS'), 2); }");
        await g.NarrarAsync(FrasesExpendios.Todos);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesExpendios.Cerrar, 100);
        await PosComun.MoverYClicAsync(page, "#modalExpendiosPOS .modal-footer button[data-dismiss='modal']");
        await page.Locator("#modalExpendiosPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(700);

        // 5) Cobrar.
        await g.NarrarAsync(FrasesExpendios.Cobrar, 100);
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista - 60, new MouseMoveOptions { Steps = 10 });
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "1", "1");
        string idVenta = await PosComun.EsperarPostVentaAsync(page);
        await page.WaitForTimeoutAsync(700);
        await g.NarrarAsync(FrasesExpendios.Asignados);
        await g.NarrarAsync(FrasesExpendios.Listo);
        await page.WaitForTimeoutAsync(600);
        return idVenta;
    }

    // ===================== Tema "factura": formas de pago que abren la factura electronica sola =====================
    // Verificado en el codigo (2026-11-10, POS.cshtml facturaElectronicaRequeridaPorFormaPagoPOS, forma-pago.js,
    // factura-electronica.js): con certificado cargado, toda forma de pago que no sea Efectivo ni CtaCte abre la factura
    // al cobrar (facturaObligatoria). Alt+R registra; "Cerrar venta sin facturar" (Supr) cierra la venta sin factura y
    // pasa a una nueva. Escribe en AFIP: solo en homologacion (RegistrarFacturaConAtajoAsync corta sin el banner).

    private static class FrasesFactura
    {
        public const string Intro = "Si el cliente paga con débito, crédito, QR o transferencia, la venta lleva factura electrónica.";
        public const string Fin = "Presioná Fin y elegí la forma de pago: el dos es débito.";
        public const string SeAbre = "Al cobrar se abre sola la factura de la venta, con el cliente y los importes.";
        public const string SinFacturar = "Si en ese momento no se puede facturar, Cerrar venta sin facturar, o la tecla Supr, deja la venta registrada.";
        public const string Despues = "La podés facturar después desde Mis ventas, con Factura o Imprimir.";
        public const string Lista = "La factura quedó registrada con su número, y la venta sigue como siempre.";
        public const string Ticket = "El dos imprime el ticket de la factura.";
        public const string Otras = "Lo mismo pasa con crédito, QR y transferencia, y con la parte que no es efectivo de un pago mixto.";
        public const string Efectivo = "En efectivo o cuenta corriente no se abre sola: si el cliente la pide, usá el tres en Venta completada.";
        public const string Listo = "Listo. Así se factura una venta con tarjeta o transferencia.";

        public static readonly string[] Todas =
        {
            Intro, Fin, SeAbre, SinFacturar, Despues, Frases.FacturaEnter, Lista, Ticket, Otras, Efectivo, Listo
        };
    }

    private static async Task<string> GrabarFacturaAsync(IPage page, Grabador g)
    {
        // 1) Fin -> 2 (debito): la factura se abre sola.
        await page.EvaluateAsync("() => marcar(document.getElementById('tablaItems'), 1)");
        await g.NarrarAsync(FrasesFactura.Intro);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await g.NarrarAsync(FrasesFactura.Fin, 100);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#modalFormaPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible });
        await page.WaitForTimeoutAsync(900);
        await page.EvaluateAsync("() => { if (document.activeElement && document.activeElement.blur) document.activeElement.blur(); }");
        await PosComun.ApretarAsync(page, "2", "2");
        await page.Locator("#btnRegistrarFactura").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        // Freno: sin el banner de modo prueba (homologacion) no se sigue (RegistrarFacturaConAtajoAsync lo vuelve a mirar).
        if (await page.Locator("#feBannerModoPrueba").CountAsync() == 0)
            throw new InvalidOperationException("La factura no esta en modo prueba (homologacion): NO se registra. Poner la empresa de desarrollo en HOMO.");
        await page.EvaluateAsync("() => { var b = document.getElementById('feBannerModoPrueba'); if (b) b.style.display = 'none'; }");
        await page.WaitForTimeoutAsync(1200);
        await page.EvaluateAsync("() => marcar(document.getElementById('feStickyResumen'), 1)");
        await g.NarrarAsync(FrasesFactura.SeAbre);
        await page.EvaluateAsync("() => { limpiarMarcas(); marcar(document.getElementById('btnCerrarVentaSinFacturar'), 1); }");
        await g.NarrarAsync(FrasesFactura.SinFacturar);
        await g.NarrarAsync(FrasesFactura.Despues);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Alt+R registra (homologacion) y vuelve a "Venta completada" con la factura.
        await RegistrarFacturaConAtajoAsync(page, g);
        string idVenta = await page.EvaluateAsync<string>("() => String(window.jQuery('#btnPvbTicket').data('venta-id') || '')");
        await page.EvaluateAsync("() => { var e = document.getElementById('pvbFacturaRegistrada'); if (e) marcar(e, 1); }");
        await g.NarrarAsync(FrasesFactura.Lista);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 3) Ticket de la factura (impresora simulada; el POS pasa solo a una venta nueva).
        await g.NarrarAsync(FrasesFactura.Ticket, 100);
        await PosComun.ApretarAsync(page, "2", "2");
        await page.Mouse.MoveAsync(PosComun.AnchoVista - 120, 140, new MouseMoveOptions { Steps = 20 });
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 15000 });
        await PosComun.EsperarVentaNuevaAsync(page);
        await PosComun.EsperarPosListoAsync(page);
        await g.NarrarAsync(FrasesFactura.Otras);
        await g.NarrarAsync(FrasesFactura.Efectivo);
        await g.NarrarAsync(FrasesFactura.Listo);
        await page.WaitForTimeoutAsync(600);
        return idVenta;
    }
    // ===================== Tema "sinconexion": vender sin internet (2026-12-07) =====================
    // El corte se simula solo en el navegador que graba (BrowserContext.SetOfflineAsync): el servidor sigue andando y el
    // service worker del POS (sw-pos.js) sirve la pagina sin conexion desde su cache. Flujo verificado en el codigo
    // (pos-offline-online.js, pos-offline-app.js): banda "SIN CONEXION" -> "Seguir vendiendo sin conexion" (la venta en
    // curso pasa) -> cobro -> cola en la PC -> al volver la red se sube sola y vuelve al POS normal en 5 s.

    private static class FrasesSinConexion
    {
        public const string Intro = "Si se corta internet, el punto de venta sigue vendiendo.";
        public const string Preparada = "Alcanza con que alguien inicie sesión en la PC con internet: queda preparada por quince días.";
        public const string Lista = "Acá ves que esta PC está lista para vender sin conexión, y de cuándo son los precios.";
        public const string Cargando = "Estamos armando una venta y, de golpe, se corta internet.";
        public const string Banda = "Aparece la banda roja Sin conexión, con la causa probable del corte.";
        public const string Seguir = "Tocá Seguir vendiendo sin conexión: la venta que estabas armando pasa con vos.";
        public const string Vendedor = "Arriba dice que estás sin conexión y quién vende: seguís vos, sin volver a ingresar.";
        public const string Simple = "Sin conexión se vende solo a consumidor final, sin descuentos ni cuenta corriente.";
        public const string Cargar = "Se carga igual que siempre. Código, y Enter. La cantidad, y Enter.";
        public const string Buscar = "F10 busca un producto por nombre, y F3 agrega un comentario a la venta.";
        public const string Fin = "Para cobrar, Fin y el número de la forma de pago. El uno es efectivo.";
        public const string PagaCon = "Escribí con cuánto paga, mirá el vuelto, y Enter registra la venta.";
        public const string Ticket = "Sale el ticket de siempre, con un número que empieza con OFF.";
        public const string Registrada = "La venta queda guardada en esta PC. Enter cierra el aviso.";
        public const string Cola = "Abajo está la lista de ventas sin conexión de esta PC: esta queda pendiente de subir.";
        public const string Vuelve = "Cuando vuelve internet, la venta se sube sola, a nombre de quien vendió y con su hora.";
        public const string Cuenta = "Y si no estás cobrando, el punto de venta normal vuelve solo en cinco segundos.";
        public const string Listo = "Listo. La venta ya está en el sistema, como cualquier otra.";

        public static readonly string[] Todas =
        {
            Intro, Preparada, Lista, Cargando, Banda, Seguir, Vendedor, Simple, Cargar, Buscar, Fin, PagaCon, Ticket,
            Registrada, Cola, Vuelve, Cuenta, Listo
        };
    }

    // Fuera de camara: caja abierta y la PC preparada para vender sin conexion (el indicador del panel de la balanza
    // dice "Listo para vender sin conexión"; lo arma pos-offline-online.js apenas hay sesion).
    private static async Task PrepararSinConexionAsync(IPage page)
    {
        await PosComun.EntrarAlPosAsync(page, null);
        await page.WaitForFunctionAsync("() => /Listo para vender sin conexi/i.test(document.getElementById('posOfflineEstado')?.textContent || '')",
            null, new PageWaitForFunctionOptions { Timeout = 90000, PollingInterval = 500 });
        // La PC guarda el estado de la caja al prepararse, y eso paso antes de abrirla (la preparacion corre al cargar
        // el POS y no se repite hasta MinutosRefrescoCatalogo). Sin esto la pagina sin conexion pide abrir caja de nuevo.
        await page.EvaluateAsync("() => window.PosOfflineSync.recordarEstado('')");
        await page.Mouse.MoveAsync(PosComun.AnchoVista / 2f, PosComun.AltoVista / 2f);
        await page.WaitForTimeoutAsync(800);
    }

    private static async Task<string> GrabarSinConexionAsync(IPage page, Grabador g)
    {
        var contexto = page.Context;

        // 1) La PC preparada (indicador del panel de la balanza).
        await g.NarrarAsync(FrasesSinConexion.Intro);
        await page.EvaluateAsync("() => marcar(document.getElementById('posOfflineEstado'), 1)");
        await g.NarrarAsync(FrasesSinConexion.Preparada);
        await g.NarrarAsync(FrasesSinConexion.Lista);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 2) Venta a medio armar en el POS normal.
        await g.NarrarAsync(FrasesSinConexion.Cargando, 100);
        await PosComun.MoverYClicAsync(page, "#inputCodigo");
        await page.Keyboard.TypeAsync("9902", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'inputCantidad'");
        await page.Keyboard.TypeAsync("0.8", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(900);

        // 3) Corte: la banda roja con la causa.
        await contexto.SetOfflineAsync(true);
        await page.Locator("#posOfflineCorte").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.WaitForTimeoutAsync(700);
        await MarcarVariosYNarrarAsync(page, g, FrasesSinConexion.Banda, "#posOfflineCorte");

        // 4) Seguir vendiendo sin conexion: la venta pasa a la pagina sin conexion (con aviso solo si algo cambia).
        await page.EvaluateAsync("() => marcar(document.querySelector('#posOfflineCorte [data-ir-offline]'), 1)");
        await g.NarrarAsync(FrasesSinConexion.Seguir, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#posOfflineCorte [data-ir-offline]");
        try
        {
            await page.Locator(".swal2-confirm").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 2500 });
            await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        }
        catch (TimeoutException)
        {
            // Sin avisos (la venta pasa igual): no hay pregunta.
        }
        await page.WaitForURLAsync(url => url.Contains("modo=offline"), new PageWaitForURLOptions { Timeout = 20000 });
        await page.Locator("#vistaVenta").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
        await page.EvaluateAsync(Impresion.JsEscena);
        await page.WaitForTimeoutAsync(900);

        // 5) La pantalla sin conexion.
        await MarcarVariosYNarrarAsync(page, g, FrasesSinConexion.Vendedor, "#franja");
        await g.NarrarAsync(FrasesSinConexion.Simple);

        // 6) Otro producto: codigo y Enter, cantidad y Enter (sin balanza conectada se escribe).
        await g.NarrarAsync(FrasesSinConexion.Cargar, 100);
        await PosComun.MoverYClicAsync(page, "#inputCodigo");
        await page.Keyboard.TypeAsync("9901", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'inputCantidad'", null,
            new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.Keyboard.PressAsync("Control+A");
        await page.Keyboard.TypeAsync("1.25", new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(900);
        await MarcarVariosYNarrarAsync(page, g, FrasesSinConexion.Buscar, "#btnBuscar", "#btnComentario");

        // 7) Cobro en efectivo con "paga con" y vuelto; Enter registra.
        await g.NarrarAsync(FrasesSinConexion.Fin, 100);
        await PosComun.ApretarAsync(page, "End", "Fin");
        await page.Locator("#botonesPago").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
        await PosComun.ApretarAsync(page, "1", "1");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'inputEfectivo'", null,
            new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.Keyboard.TypeAsync("30000", new KeyboardTypeOptions { Delay = 140 });
        await page.WaitForTimeoutAsync(600);
        await page.EvaluateAsync("() => marcar(document.getElementById('textoVuelto'), 1)");
        await g.NarrarAsync(FrasesSinConexion.PagaCon, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.ApretarAsync(page, "Enter", "Enter");

        // 8) Ticket (impresora simulada) y aviso "Venta registrada".
        await page.WaitForFunctionAsync("() => !!window.__impresionEnCurso", null, new PageWaitForFunctionOptions { Timeout = 15000 });
        await g.NarrarAsync(FrasesSinConexion.Ticket);
        await page.EvaluateAsync("() => window.__impresionEnCurso");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(500);
        await g.NarrarAsync(FrasesSinConexion.Registrada, 100);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => !document.querySelector('.swal2-popup')", null, new PageWaitForFunctionOptions { Timeout = 10000 });
        await page.WaitForTimeoutAsync(500);

        // 9) La venta en la lista de la PC, pendiente de subir.
        await page.EvaluateAsync("() => { var e = document.getElementById('vistaCola'); if (e) e.scrollIntoView({ behavior: 'smooth', block: 'center' }); }");
        await page.WaitForTimeoutAsync(800);
        await MarcarVariosYNarrarAsync(page, g, FrasesSinConexion.Cola, "#listaCola");

        // 10) Vuelve la red: se sube sola y, sin venta en curso, cuenta 5 s y vuelve al POS normal.
        await contexto.SetOfflineAsync(false);
        await page.EvaluateAsync("() => window.scrollTo({ top: 0, behavior: 'smooth' })");
        await g.NarrarAsync(FrasesSinConexion.Vuelve);
        await page.Locator("#textoVuelta").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.EvaluateAsync("() => marcar(document.getElementById('textoVuelta'), 1)");
        var vuelta = page.WaitForURLAsync(url => url.Contains("/Ventas/POS") && !url.Contains("modo=offline"), new PageWaitForURLOptions { Timeout = 30000 });
        await g.NarrarAsync(FrasesSinConexion.Cuenta);
        await vuelta;
        await PosComun.EsperarPosListoAsync(page);
        await g.NarrarAsync(FrasesSinConexion.Listo);
        await page.WaitForTimeoutAsync(800);
        return "-";
    }

    // ===================== Tema "cargas": cargas de stock, movimientos y elaborados desde el POS (2026-12-07) =====================
    // Comportamiento verificado en pos-trabajos.js, _LayoutPOS.cshtml (menu Cargas), Ventas/POS.cshtml (#modalTrabajoPOS) y
    // stock.js (Enter en codigo y en kilos) el 2026-12-07. Graba un ingreso de stock real del usuario de prueba (compras +
    // corteporcompra): limpiarlo con sql/postventa-limpieza-grabacion.sql.
    private static class FrasesCargas
    {
        public const string Intro = "Con Cargas, arriba, cargás stock, movimientos y elaborados sin salir del punto de venta.";
        public const string Menu = "Arriba están las cargas nuevas: ingreso, egreso, pesaje y ajuste de stock, movimiento y elaborados.";
        public const string ListaVacia = "Abajo aparece lo que cargaste vos desde que abriste la caja. Todavía no hay nada.";
        public const string Abrir = "Elegimos Ingreso de stock. Se abre la pantalla de siempre, dentro del punto de venta.";
        public const string Cargar = "Código, y Enter. Los kilos, y Enter. El producto queda en la lista.";
        public const string Minimizar = "Si llega un cliente, tocá Minimizar. La carga queda abierta, con lo que cargaste.";
        public const string EnCurso = "Mientras vendés, este botón amarillo te la recuerda. Tocalo para volver a la carga.";
        public const string Guardar = "Tocá Guardar. La ventana se cierra sola y aparece el aviso.";
        public const string Lista = "Ahora el ingreso figura en Cargas, con la hora y lo cargado. Así no lo cargás dos veces.";
        public const string Ver = "Tocá la fila para ver el registro. Se abre en solo lectura.";
        public const string Modificar = "Con Modificar lo corregís y guardás, aunque no tengas ese permiso, porque lo cargaste vos.";
        public const string Descartar = "Descartar cierra la ventana sin guardar cambios. El registro no se borra.";
        public const string Duplicado = "Si cargás los mismos kilos en otra carga igual, una franja amarilla te avisa.";
        public const string Avisa = "Solo avisa: si de verdad es otra carga, la guardás igual.";
        public const string DescartarNueva = "Esta la descartamos: se pierde lo cargado y no se guarda nada.";
        public const string UnaPorTipo = "Podés tener abierta una carga de cada tipo a la vez, cada una con su botón amarillo.";
        public const string Permiso = "Si tu usuario no tiene permiso para una carga, otro usuario que lo tenga la autoriza con su clave.";
        public const string Listo = "Listo. Así cargás sin cerrar la caja.";

        public static readonly string[] Todas =
        {
            Intro, Menu, ListaVacia, Abrir, Cargar, Minimizar, EnCurso, Guardar, Lista, Ver, Modificar, Descartar, Duplicado,
            Avisa, DescartarNueva, UnaPorTipo, Permiso, Listo
        };
    }

    // La carga a la vista: cada carga abierta es un iframe de #contenedorTrabajoPOS y las otras quedan con d-none.
    private const string SelCargaVisible = "#contenedorTrabajoPOS iframe:not(.d-none)";
    private static IFrameLocator CargaVisible(IPage page) => page.FrameLocator(SelCargaVisible);

    // Marca controles de la carga a la vista. marcar() vive en la pagina de arriba: se le pasa un rectangulo corrido por la
    // posicion del iframe (solo usa getBoundingClientRect).
    private static async Task MarcarEnCargaAsync(IPage page, params string[] selectores)
    {
        await page.EvaluateAsync(@"([selIframe, sels]) => {
            limpiarMarcas();
            var f = document.querySelector(selIframe);
            if (!f || !f.contentDocument) return;
            sels.forEach(function (sel, i) {
                var el = f.contentDocument.querySelector(sel);
                if (!el) return;
                marcar({ getBoundingClientRect: function () {
                    var fr = f.getBoundingClientRect(), r = el.getBoundingClientRect();
                    return { left: fr.left + r.left, top: fr.top + r.top, width: r.width, height: r.height };
                } }, i + 1);
            });
        }", new object[] { SelCargaVisible, selectores });
    }

    // Espera la pantalla de la carga dentro del iframe (la de Stock arranca con el foco en el codigo).
    private static async Task EsperarCargaAsync(IPage page, string selControl)
    {
        await page.Locator("#modalTrabajoPOS.show").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await CargaVisible(page).Locator(selControl).WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.WaitForTimeoutAsync(1200);
    }

    // Codigo y Enter, kilos y Enter en la pantalla de Stock del iframe (se ven las teclas).
    private static async Task CargarEnStockAsync(IPage page, string codigo, string kilos)
    {
        var carga = CargaVisible(page);
        await PosComun.MoverYClicAsync(page, carga.Locator("#txtCodigoProducto"), "#txtCodigoProducto");
        await page.Keyboard.TypeAsync(codigo, new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync(@"(sel) => { var f = document.querySelector(sel); var d = f && f.contentDocument; return !!d && d.activeElement && d.activeElement.id === 'txtCantKgs'; }",
            SelCargaVisible, new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(400);
        await page.Keyboard.TypeAsync(kilos, new KeyboardTypeOptions { Delay = 160 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await carga.Locator("#tablaLineasStock tbody tr").Filter(new LocatorFilterOptions { HasText = codigo == "9901" ? "Vac" : "" }).First
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(600);
    }

    private static async Task AbrirMenuCargasAsync(IPage page)
    {
        await PosComun.MoverYClicAsync(page, "#btnCargasPOS");
        await page.Locator("#posCargasWrap .dropdown-menu.show").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        // La lista se pide al abrir el menu: se espera que deje de decir "Cargando...".
        await page.WaitForFunctionAsync("() => !/Cargando/.test(document.getElementById('posCargasLista')?.innerText || '')",
            null, new PageWaitForFunctionOptions { Timeout = 15000, PollingInterval = 200 });
        await page.WaitForTimeoutAsync(400);
    }

    // Descartar con su confirmacion (Swal "Descartar" / "Seguir con la carga").
    private static async Task DescartarCargaAsync(IPage page)
    {
        await PosComun.MoverYClicAsync(page, "#modalTrabajoPOS .js-trabajo-descartar");
        await page.Locator(".swal2-confirm").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await page.WaitForTimeoutAsync(900);
        await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        await page.Locator("#modalTrabajoPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
    }

    private static async Task<string> GrabarCargasAsync(IPage page, Grabador g)
    {
        // 1) Menu Cargas: tipos nuevos y lista (vacia) de lo cargado desde la apertura.
        await page.EvaluateAsync("() => marcar(document.getElementById('btnCargasPOS'), 1)");
        await g.NarrarAsync(FrasesCargas.Intro);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await AbrirMenuCargasAsync(page);
        await MarcarVariosYNarrarAsync(page, g, FrasesCargas.Menu, "#posCargasTipos");
        await MarcarVariosYNarrarAsync(page, g, FrasesCargas.ListaVacia, "#posCargasLista");

        // 2) Ingreso de stock nuevo: la pantalla de Stock dentro del POS.
        await g.NarrarAsync(FrasesCargas.Abrir, 100);
        await PosComun.MoverYClicAsync(page, "#posCargasTipos .js-pos-carga[data-tipo='ingreso']");
        await EsperarCargaAsync(page, "#txtCodigoProducto");

        await MarcarEnCargaAsync(page, "#txtCodigoProducto", "#txtCantKgs");
        await g.NarrarAsync(FrasesCargas.Cargar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await CargarEnStockAsync(page, "9901", "12,5");

        // 3) Minimizar y volver con el boton amarillo.
        await page.EvaluateAsync("() => marcar(document.querySelector('#modalTrabajoPOS .js-trabajo-minimizar'), 1)");
        await g.NarrarAsync(FrasesCargas.Minimizar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#modalTrabajoPOS .js-trabajo-minimizar");
        await page.Locator("#modalTrabajoPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.Locator("#posCargasEnCurso .js-pos-trabajo-en-curso").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("() => marcar(document.querySelector('#posCargasEnCurso .js-pos-trabajo-en-curso'), 1)");
        await g.NarrarAsync(FrasesCargas.EnCurso, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#posCargasEnCurso .js-pos-trabajo-en-curso");
        await EsperarCargaAsync(page, "#tablaLineasStock");

        // 4) Guardar: la ventana se cierra sola y sale el aviso "Ingreso de stock guardado".
        await MarcarEnCargaAsync(page, "#btnGuardarStock");
        await g.NarrarAsync(FrasesCargas.Guardar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, CargaVisible(page).Locator("#btnGuardarStock"), "#btnGuardarStock");
        await page.Locator(".swal2-toast").Filter(new LocatorFilterOptions { HasText = "guardado" })
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.Locator("#modalTrabajoPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(2200);

        // 5) La lista ya lo muestra; la fila abre el registro en solo lectura con Modificar.
        await AbrirMenuCargasAsync(page);
        await page.Locator("#posCargasLista .js-pos-carga-ver").First.WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await MarcarVariosYNarrarAsync(page, g, FrasesCargas.Lista, "#posCargasLista .js-pos-carga-ver");
        await g.NarrarAsync(FrasesCargas.Ver, 100);
        await PosComun.MoverYClicAsync(page, "#posCargasLista .js-pos-carga-ver");
        await EsperarCargaAsync(page, "#btnHabilitarEdicionStock");
        await MarcarEnCargaAsync(page, "#btnHabilitarEdicionStock");
        await g.NarrarAsync(FrasesCargas.Modificar);
        await page.EvaluateAsync("() => marcar(document.querySelector('#modalTrabajoPOS .js-trabajo-descartar'), 1)");
        await g.NarrarAsync(FrasesCargas.Descartar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await DescartarCargaAsync(page);

        // 6) Aviso de posible duplicado: otro ingreso con los mismos kilos.
        await AbrirMenuCargasAsync(page);
        await PosComun.MoverYClicAsync(page, "#posCargasTipos .js-pos-carga[data-tipo='ingreso']");
        await EsperarCargaAsync(page, "#txtCodigoProducto");
        await CargarEnStockAsync(page, "9901", "12,5");
        await page.Locator("#trabajoPOSAviso:not(.d-none)").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(400);
        await MarcarVariosYNarrarAsync(page, g, FrasesCargas.Duplicado, "#trabajoPOSAviso");
        await g.NarrarAsync(FrasesCargas.Avisa);
        await page.EvaluateAsync("() => marcar(document.querySelector('#modalTrabajoPOS .js-trabajo-descartar'), 1)");
        await g.NarrarAsync(FrasesCargas.DescartarNueva, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await DescartarCargaAsync(page);

        // 7) Reglas que no se muestran (una por tipo, autorizar con otro usuario) y cierre.
        await AbrirMenuCargasAsync(page);
        await MarcarVariosYNarrarAsync(page, g, FrasesCargas.UnaPorTipo, "#posCargasTipos");
        await g.NarrarAsync(FrasesCargas.Permiso);
        await PosComun.ApretarAsync(page, "Escape", "Esc");
        await page.WaitForTimeoutAsync(600);
        await g.NarrarAsync(FrasesCargas.Listo);
        await page.WaitForTimeoutAsync(800);
        return "-";
    }
    // ===================== Tema "compra": compra a un proveedor con F5, sin salir del POS (2026-12-08) =====================
    // Verificado en Ventas/POS.cshtml (window.POSCompras: #modalCompraPOS con Minimizar y Descartar, sin X; boton amarillo
    // #btnCompraEnCursoPOS; F5 con una compra abierta vuelve a ella y avisa "Ya hay una compra en curso") y en compras.js
    // (F9 abre el buscador de proveedores; Enter: codigo -> cantidad -> precio -> boton Agregar -> Enter agrega; desde el
    // POS la compra registra un egreso de caja "Compra a <proveedor>" que se ve en Mis actividades con Modificar). Probado
    // a mano en el navegador el 2026-12-08. Proveedor ficticio "Frigorifico San Ceferino" (sql/postventa-datos-ejemplo.sql).
    private static class FrasesCompra
    {
        public const string Intro = "Con F5 cargás una compra a un proveedor sin salir del punto de venta.";
        public const string Ventana = "La compra se abre en su propia ventana. Tocar afuera o Esc no la cierra: no perdés lo cargado.";
        public const string Proveedor = "F9 busca el proveedor: escribí parte del nombre y Enter.";
        public const string Remito = "Anotá el número de remito o de factura del proveedor.";
        public const string CtaCte = "Si la pagás más adelante, prendé Cuenta corriente. Si no, el importe sale de la caja.";
        public const string Productos = "Código, y Enter. La cantidad, y Enter. El precio, y Enter. Otro Enter agrega la línea.";
        public const string Otro = "Cargamos otro producto igual.";
        public const string Total = "A la derecha está el total de la compra, con los ítems y la cantidad.";
        public const string Minimizar = "Si llega un cliente, tocá Minimizar. La compra queda abierta, con lo que cargaste.";
        public const string EnCurso = "Mientras vendés, este botón amarillo te la recuerda. Tocalo para volver a la compra.";
        public const string UnaSola = "Se carga una compra a la vez: F5 te devuelve a la que está abierta y te avisa.";
        public const string Guardar = "Tocá Guardar compra. La ventana se cierra y aparece el aviso.";
        public const string Actividades = "La compra queda en Mis actividades, F6, como egreso de la caja.";
        public const string Modificar = "Mientras tu caja siga abierta, con Modificar la corregís o la eliminás.";
        public const string Descartar = "Si empezaste una compra por error, Descartar la tira sin guardar. Pide confirmar.";
        public const string Listo = "Listo. Así cargás compras sin cerrar la caja.";

        public static readonly string[] Todas =
        {
            Intro, Ventana, Proveedor, Remito, CtaCte, Productos, Otro, Total, Minimizar, EnCurso, UnaSola, Guardar,
            Actividades, Modificar, Descartar, Listo
        };
    }

    // F5 y espera el formulario de la compra (el modal se abre con "Cargando..." y despues llega #formCompra).
    private static async Task AbrirCompraAsync(IPage page)
    {
        await PosComun.ApretarAsync(page, "F5", "F5");
        await page.Locator("#modalCompraPOS.show #formCompra #txtCodigoProducto")
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 20000 });
        await page.WaitForTimeoutAsync(900);
    }

    // Codigo y Enter, cantidad y Enter, precio y Enter (pasa al boton Agregar) y Enter de nuevo: la linea queda en la lista.
    private static async Task CargarLineaCompraAsync(IPage page, string codigo, string cantidad, string precio)
    {
        await PosComun.MoverYClicAsync(page, "#formCompra #txtCodigoProducto");
        await page.Keyboard.TypeAsync(codigo, new KeyboardTypeOptions { Delay = 140 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'txtCantKgs'",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 150 });
        await page.WaitForTimeoutAsync(300);
        await page.Keyboard.TypeAsync(cantidad, new KeyboardTypeOptions { Delay = 160 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => document.activeElement && document.activeElement.id === 'txtPrecioKg'",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 150 });
        await page.WaitForTimeoutAsync(300);
        await page.Keyboard.TypeAsync(precio, new KeyboardTypeOptions { Delay = 160 });
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForTimeoutAsync(300);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.Locator("#tablaLineasCompra tbody tr").Filter(new LocatorFilterOptions { HasText = "Cód. " + codigo })
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(700);
    }

    private static async Task<string> GrabarCompraAsync(IPage page, Grabador g)
    {
        // 1) F5: la compra en su propia ventana.
        await g.NarrarAsync(FrasesCompra.Intro, 100);
        await AbrirCompraAsync(page);
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Ventana, "#modalCompraPOS .js-compra-minimizar", "#modalCompraPOS .js-compra-descartar");

        // 2) Proveedor con F9 (el buscador muestra solo el ficticio) y numero de remito.
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Proveedor, "#formCompra #btnBuscarProveedor");
        await PosComun.ApretarAsync(page, "F9", "F9");
        await page.Locator("#modalBuscarPersona.show #filtroPersona").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
        await page.Keyboard.TypeAsync("Ceferino", new KeyboardTypeOptions { Delay = 140 });
        await page.Locator("#tablaPersonas tr.fila-persona").Filter(new LocatorFilterOptions { HasText = PosComun.ProveedorEjemplo })
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        // Enter elige la fila activa: con el filtro escrito, la unica es la del proveedor ficticio.
        await page.WaitForFunctionAsync("() => document.querySelectorAll('#tablaPersonas tr.fila-persona').length === 1",
            null, new PageWaitForFunctionOptions { Timeout = 10000, PollingInterval = 150 });
        await page.WaitForTimeoutAsync(500);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.Locator("#modalBuscarPersona").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Remito, "#formCompra #NroRemito");
        await PosComun.MoverYClicAsync(page, "#formCompra #NroRemito");
        await page.Keyboard.TypeAsync("0001-00004521", new KeyboardTypeOptions { Delay = 110 });
        await page.WaitForTimeoutAsync(500);
        await page.EvaluateAsync("() => { limpiarMarcas(); var c = document.getElementById('EnCtaCte'); if (c) marcar(c.closest('.form-group') || c.parentElement.parentElement, 1); }");
        await g.NarrarAsync(FrasesCompra.CtaCte);
        await page.EvaluateAsync("() => limpiarMarcas()");

        // 3) Dos productos con Enter.
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Productos, "#formCompra #txtCodigoProducto", "#formCompra #txtCantKgs", "#formCompra #txtPrecioKg");
        await CargarLineaCompraAsync(page, "9901", "20", "9000");
        await g.NarrarAsync(FrasesCompra.Otro, 100);
        await CargarLineaCompraAsync(page, "9902", "10", "6200");
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Total, "#formCompra #totalImporte");

        // 4) Minimizar, el boton amarillo y la regla de una compra a la vez (F5 vuelve a la abierta y avisa).
        await page.EvaluateAsync("() => marcar(document.querySelector('#modalCompraPOS .js-compra-minimizar'), 1)");
        await g.NarrarAsync(FrasesCompra.Minimizar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#modalCompraPOS .js-compra-minimizar");
        await page.Locator("#modalCompraPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.Locator("#btnCompraEnCursoPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await page.WaitForTimeoutAsync(500);
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.EnCurso, "#btnCompraEnCursoPOS");
        await g.NarrarAsync(FrasesCompra.UnaSola, 100);
        await PosComun.ApretarAsync(page, "F5", "F5");
        await page.Locator(".swal2-popup").Filter(new LocatorFilterOptions { HasText = "Ya hay una compra en curso" })
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 10000 });
        await page.WaitForTimeoutAsync(2200);
        await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 5000 });
        await page.WaitForTimeoutAsync(600);

        // 5) Guardar: la ventana se cierra y sale "Compra registrada".
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Guardar, "#formCompra #btnGuardarCompra");
        await PosComun.MoverYClicAsync(page, "#formCompra #btnGuardarCompra");
        await page.Locator(".swal2-popup").Filter(new LocatorFilterOptions { HasText = "Compra registrada" })
            .WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 30000 });
        await page.Locator("#modalCompraPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.Locator(".swal2-popup").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);

        // 6) Mis actividades (F6): la compra como egreso de la caja, con Modificar.
        await g.NarrarAsync(FrasesCompra.Actividades, 100);
        await PosComun.ApretarAsync(page, "F6", "F6");
        await page.Locator("#btnAbrirMisVentasDesdeActividades").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 15000 });
        await page.WaitForTimeoutAsync(1000);
        await page.EvaluateAsync(@"() => {
            var f = [...document.querySelectorAll('#modalFinanzasPOS tbody tr')].find(function (r) { return r.offsetParent && /Ceferino/.test(r.innerText); });
            if (f) marcar(f, 1);
        }");
        await page.WaitForTimeoutAsync(1800);
        await MarcarVariosYNarrarAsync(page, g, FrasesCompra.Modificar, "#modalFinanzasPOS .btn-modificar-egreso[data-tipo-modificacion='compra']");
        await CerrarConEscapeAsync(page, "#modalFinanzasPOS");
        await page.WaitForTimeoutAsync(500);

        // 7) Descartar una compra empezada (con confirmacion) y cierre.
        await AbrirCompraAsync(page);
        await page.EvaluateAsync("() => marcar(document.querySelector('#modalCompraPOS .js-compra-descartar'), 1)");
        await g.NarrarAsync(FrasesCompra.Descartar, 100);
        await page.EvaluateAsync("() => limpiarMarcas()");
        await PosComun.MoverYClicAsync(page, "#modalCompraPOS .js-compra-descartar");
        await page.Locator(".swal2-confirm").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Visible, Timeout = 5000 });
        await page.WaitForTimeoutAsync(1200);
        await PosComun.MoverYClicAsync(page, ".swal2-confirm");
        await page.Locator("#modalCompraPOS").WaitForAsync(new LocatorWaitForOptions { State = WaitForSelectorState.Hidden, Timeout = 10000 });
        await page.WaitForTimeoutAsync(600);
        await g.NarrarAsync(FrasesCompra.Listo);
        await page.WaitForTimeoutAsync(800);
        return "-";
    }
}
