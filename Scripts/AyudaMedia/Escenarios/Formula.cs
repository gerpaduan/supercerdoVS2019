// Escenario "formula" (2026-12-21, pedido del usuario): un video que sigue un ejemplo de punta a punta: formula de un
// chorizo (alta del elaborado sin salir, ingredientes, costeo), Ingreso rapido, venta, stock, y un combo corto.
// Antes: sql/formula-datos-ejemplo.sql y el usuario 9101 (sucursal 2). Despues: sql/formula-limpieza.sql.
// Salida: Elaborados.EditarFormula/tutorial-formula.mp4.
using AyudaMedia.Comun;
using Microsoft.Playwright;

namespace AyudaMedia.Escenarios;

public sealed class Formula : IEscenario
{
    public string Nombre => "formula";
    public string Descripcion => "Elaborados.EditarFormula: formula, costeo, ingreso rapido, venta y stock (con voz)";

    private static class F
    {
        public const string Que = "Una fórmula es la receta de un producto: con qué se hace y cuánto lleva.";
        public const string Ejemplo = "Vamos a armar un chorizo, desde cero hasta venderlo.";
        public const string Codigo = "En Nueva fórmula, escribí el código del producto que vas a elaborar.";
        public const string NoExiste = "Si ese código no existe, el sistema te ofrece crearlo acá mismo.";
        public const string Datos = "Completá nombre, precio de venta, IVA y si se vende por kilo.";
        public const string Guardar = "Guardá el producto. Ya queda elegido en la fórmula.";
        public const string Porcentaje = "Como se vende por kilo, la fórmula va en porcentaje: cuánto lleva cada kilo.";
        public const string Carne = "Escribí el código del ingrediente y Enter. Carne de cerdo: setenta por ciento.";
        public const string Grasa = "Grasa de cerdo: veintisiete por ciento.";
        public const string Condimento = "Y condimento: tres por ciento. En total, cien.";
        public const string Costeo = "Ahora el costeo. Activá Mostrar costeo. Solo lo ve el administrador.";
        public const string PrecioCompra = "Toma el último precio de compra de cada ingrediente. También lo podés cambiar.";
        public const string Total = "Hacer un kilo de chorizo cuesta cinco mil cien pesos.";
        public const string Margen = "Escribí cuánto querés ganar sobre el costo. Por ejemplo, ochenta por ciento.";
        public const string Sugerido = "Sugiere venderlo a nueve mil ciento ochenta, y muestra la diferencia.";
        public const string Aplicar = "Si te sirve, con este botón se actualiza el precio del producto.";
        public const string Confirmar = "Confirmá, y el precio queda cambiado.";
        public const string Rapido = "Marcá Ingreso Rápido, para cargarlo después con la cantidad sola.";
        public const string GuardarFormula = "Guardá la fórmula. Se hace una sola vez.";
        public const string Elaborar = "Cada vez que hacés chorizos, entrá a Ingreso Rápido y elegí el producto.";
        public const string Cantidad = "Escribí cuántos kilos hiciste. Diez kilos.";
        public const string Calcula = "El sistema calcula solo cuánto se usó de cada ingrediente.";
        public const string Stock = "En Existencia: entraron diez kilos de chorizo y bajaron los ingredientes.";
        public const string Antes = "Había veinte de carne, diez de grasa y uno de condimento.";
        public const string Vender = "Ahora vendemos dos kilos en el punto de venta, como cualquier producto.";
        public const string Cobrar = "Fin para cobrar, y uno para efectivo.";
        public const string Despues = "Quedan ocho kilos. La venta baja el chorizo; los ingredientes ya habían bajado.";
        public const string Importante = "Por eso, primero cargá lo que elaborás y después vendelo.";
        public const string Combo = "Un combo se arma igual. Elegí el producto de la promo.";
        public const string ComboUnidad = "Como se vende por unidad, se cargan unidades: una cola y una lima.";
        public const string ComboGuardar = "Guardá, y cargá las promos que armes con Ingreso Rápido.";
        public const string Listo = "Listo: fórmula una vez, ingreso cada vez que elaborás, y venta normal.";

        public static string[] Todas => typeof(F).GetFields().Select(c => (string)c.GetRawConstantValue()!).ToArray();
    }

    public async Task EjecutarAsync(IBrowser browser, Config cfg, IReadOnlyList<string> args)
    {
        var voz = PiperSintetizador.DesdeEntorno(PosComun.VelocidadVoz);
        await using var contexto = await PosComun.NuevoContextoAsync(browser);
        // Solo en la grabacion: los listados de formulas/elaborados y el stock muestran datos reales de la base.
        await contexto.AddInitScriptAsync(@"(function () {
            var p = location.pathname.toLowerCase();
            var listado = /^\/elaborados(\/(index|formulas))?\/?$/.test(p);
            var stock = p.indexOf('/stock/existenciaporsucursales') === 0;
            if (!listado && !stock) return;
            // La pantalla de stock corta en el minuto exacto (existencia-sucursales.js) y dejaria afuera una venta recien
            // hecha: solo en la grabacion, su reloj va un minuto adelantado.
            if (stock) {
                var Real = Date;
                window.Date = class extends Real {
                    constructor(...a) { if (a.length) super(...a); else super(Real.now() + 60000); }
                    static now() { return Real.now() + 60000; }
                };
            }
            function poner() {
                if (!document.documentElement) return false;
                var s = document.createElement('style');
                s.textContent = listado ? '#content > .container-fluid { visibility: hidden !important; }'
                    : 'tr.existencia-producto-row:not([data-ejemplo]) { display: none !important; }';
                document.documentElement.appendChild(s);
                if (stock) new MutationObserver(function () {
                    document.querySelectorAll('tr.existencia-producto-row:not([data-ejemplo])').forEach(function (tr) {
                        if (/^\s*991[1-4](\D|$)/.test(tr.textContent)) tr.setAttribute('data-ejemplo', '1');
                    });
                }).observe(document.documentElement, { childList: true, subtree: true });
                return true;
            }
            if (!poner()) { var o = new MutationObserver(function () { if (poner()) o.disconnect(); }); o.observe(document, { childList: true, subtree: true }); }
        })();");
        var page = await contexto.NewPageAsync();
        await PosComun.IrAlInicioAsync(page, cfg);
        // Fuera de camara: caja abierta.
        await PosComun.EntrarAlPosAsync(page, null);
        await IrAsync(page, cfg, "/Elaborados/EditarFormula");

        string carpeta = cfg.CarpetaPantalla("Elaborados.EditarFormula");
        await using var g = PosComun.NuevoGrabador(page, voz);
        await g.PrepararVocesAsync(F.Todas);
        await g.IniciarAsync();
        try
        {
            await g.NarrarAsync(F.Que);
            await g.NarrarAsync(F.Ejemplo);

            await ClicAsync(page, "#txtCodigoElaboradoFormula");
            await g.NarrarAsync(F.Codigo, 200);
            await EscribirAsync(page, "9914");
            await PosComun.ApretarAsync(page, "Enter", "Enter");
            await VerAsync(page, "#formulaProductoPregunta");
            await g.NarrarAsync(F.NoExiste);
            await ClicAsync(page, "#btnFormulaProductoSi");
            await VerAsync(page, "#formulaProductoAlta");
            await ClicAsync(page, "#formulaProductoNombre");
            await g.NarrarAsync(F.Datos, 200);
            await EscribirAsync(page, "Chorizo puro cerdo");
            await ClicAsync(page, "#formulaProductoPrecio");
            await page.Keyboard.PressAsync("Control+A");
            await EscribirAsync(page, "8900");
            await page.SelectOptionAsync("#formulaProductoIva", new SelectOptionValue { Value = "4" });
            await page.SelectOptionAsync("#formulaProductoUnidad", "true");
            await page.WaitForTimeoutAsync(900);
            await ClicAsync(page, "#btnFormulaProductoGuardar");
            await page.Locator("#formulaProductoAlta").WaitForAsync(new() { State = WaitForSelectorState.Hidden });
            await g.NarrarAsync(F.Guardar);

            await g.NarrarAsync(F.Porcentaje);
            await IngredienteAsync(page, g, "9911", "70", F.Carne);
            await IngredienteAsync(page, g, "9912", "27", F.Grasa);
            await IngredienteAsync(page, g, "9913", "3", F.Condimento);

            await ClicAsync(page, "label[for='chkMostrarCosteoFormula']");
            await g.NarrarAsync(F.Costeo);
            await VistaAsync(page, "#tablaLineasFormula");
            await g.NarrarAsync(F.PrecioCompra);
            await VistaAsync(page, "#bloqueCosteoFormula");
            await g.NarrarAsync(F.Total);
            await ClicAsync(page, "#txtMargenFormula");
            await g.NarrarAsync(F.Margen, 200);
            await EscribirAsync(page, "80");
            await page.Keyboard.PressAsync("Tab");
            await g.NarrarAsync(F.Sugerido);
            await g.NarrarAsync(F.Aplicar, 200);
            await ClicAsync(page, "#btnAplicarPrecioFormula");
            await VerAsync(page, ".swal2-confirm");
            await g.NarrarAsync(F.Confirmar, 200);
            await ClicAsync(page, ".swal2-confirm");
            await page.Locator(".swal2-popup").WaitForAsync(new() { State = WaitForSelectorState.Hidden, Timeout = 15000 });

            await ClicAsync(page, "label[for='chkIngresoRapidoElaborado']");
            await g.NarrarAsync(F.Rapido);
            string idElaborado = await page.InputValueAsync("#IdElaborado");
            await g.NarrarAsync(F.GuardarFormula, 200);
            await GuardarFormulaAsync(page);

            await IrAsync(page, cfg, "/Elaborados/EditarIngresoRapido?idElaborado=" + idElaborado);
            await g.NarrarAsync(F.Elaborar);
            await ClicAsync(page, "#CantidadRapida");
            await g.NarrarAsync(F.Cantidad, 200);
            await EscribirAsync(page, "10");
            await page.WaitForTimeoutAsync(800);
            await g.NarrarAsync(F.Calcula);
            await ClicAsync(page, "#btnGuardarIngresoRapido");
            await page.WaitForURLAsync(u => !u.Contains("EditarIngresoRapido"), new() { Timeout = 20000 });

            await VerStockAsync(page, cfg);
            await g.NarrarAsync(F.Stock);
            await g.NarrarAsync(F.Antes, 900);

            await ClicAsync(page, PosComun.SelMenuPos);
            await PosComun.EsperarPosListoAsync(page);
            await g.NarrarAsync(F.Vender, 200);
            await ClicAsync(page, "#inputCodigo");
            await EscribirAsync(page, "9914");
            await PosComun.ApretarAsync(page, "Enter", "Enter");
            await page.WaitForTimeoutAsync(1200);
            await EscribirAsync(page, "2");
            await PosComun.ApretarAsync(page, "Enter", "Enter");
            await page.WaitForTimeoutAsync(1200);
            await g.NarrarAsync(F.Cobrar, 200);
            await PosComun.ApretarAsync(page, "End", "Fin");
            await page.WaitForTimeoutAsync(1200);
            await PosComun.ApretarAsync(page, "1", "1");
            await PosComun.EsperarPostVentaAsync(page);
            await page.WaitForTimeoutAsync(800);

            await VerStockAsync(page, cfg);
            await g.NarrarAsync(F.Despues);
            await g.NarrarAsync(F.Importante);

            await IrAsync(page, cfg, "/Elaborados/EditarFormula");
            await ClicAsync(page, "#txtCodigoElaboradoFormula");
            await g.NarrarAsync(F.Combo, 200);
            await EscribirAsync(page, "9917");
            await PosComun.ApretarAsync(page, "Enter", "Enter");
            await page.WaitForTimeoutAsync(1500);
            await g.NarrarAsync(F.ComboUnidad, 200);
            await IngredienteAsync(page, g, "9915", "1", null);
            await IngredienteAsync(page, g, "9916", "1", null);
            await page.WaitForTimeoutAsync(1500);
            await ClicAsync(page, "label[for='chkIngresoRapidoElaborado']");
            await g.NarrarAsync(F.ComboGuardar, 200);
            await GuardarFormulaAsync(page);
            await VerStockAsync(page, cfg);
            await g.NarrarAsync(F.Listo, 1500);
        }
        catch (Exception)
        {
            string captura = Path.Combine(carpeta, "tutorial-formula-error.png");
            await page.ScreenshotAsync(new() { Path = captura });
            Console.WriteLine($"Captura del error: {captura} ({page.Url})");
            throw;
        }
        string mp4 = Path.Combine(carpeta, "tutorial-formula.mp4");
        await g.FinalizarAsync(mp4);
        Console.WriteLine("Listo: " + mp4);
    }

    private static Task ClicAsync(IPage page, string selector) => PosComun.MoverYClicAsync(page, selector);

    private static Task EscribirAsync(IPage page, string texto) => page.Keyboard.TypeAsync(texto, new() { Delay = 140 });

    private static Task VerAsync(IPage page, string selector) =>
        page.Locator(selector).First.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = 15000 });

    // Centra un bloque en la vista para que se vea mientras se explica.
    private static async Task VistaAsync(IPage page, string selector)
    {
        await page.EvaluateAsync("(s) => document.querySelector(s)?.scrollIntoView({ behavior: 'smooth', block: 'center' })", selector);
        await page.WaitForTimeoutAsync(900);
    }

    private static async Task IrAsync(IPage page, Config cfg, string ruta)
    {
        await page.GotoAsync(cfg.BaseUrl + ruta, new() { WaitUntil = WaitUntilState.Load });
        await page.WaitForTimeoutAsync(1200);
    }

    private static async Task IngredienteAsync(IPage page, Grabador g, string codigo, string valor, string? frase)
    {
        await ClicAsync(page, "#txtCodigoIngredienteFormula");
        await page.Keyboard.PressAsync("Control+A");
        if (frase != null) await g.NarrarAsync(frase, 100);
        await EscribirAsync(page, codigo);
        await PosComun.ApretarAsync(page, "Enter", "Enter");
        await page.WaitForFunctionAsync("() => !!document.getElementById('txtIngredienteFormulaNombre').value", null, new() { Timeout = 15000 });
        await page.WaitForTimeoutAsync(700);
        await ClicAsync(page, "#txtPorcentajeFormula");
        await page.Keyboard.PressAsync("Control+A");
        await EscribirAsync(page, valor);
        await ClicAsync(page, "#btnAgregarLineaFormula");
        await page.WaitForTimeoutAsync(900);
    }

    private static async Task GuardarFormulaAsync(IPage page)
    {
        await ClicAsync(page, "#btnGuardarFormula");
        await page.WaitForURLAsync(u => !u.Contains("EditarFormula"), new() { Timeout = 20000 });
        await page.WaitForTimeoutAsync(600);
    }

    // Existencia por sucursales: busca y deja a la vista solo los productos del ejemplo.
    private static async Task VerStockAsync(IPage page, Config cfg)
    {
        await IrAsync(page, cfg, "/Stock/ExistenciaPorSucursales");
        await ClicAsync(page, "button[title^='Buscar (actualiza']");
        await VerAsync(page, "tr.existencia-producto-row[data-ejemplo]");
        await page.WaitForTimeoutAsync(900);
    }
}
