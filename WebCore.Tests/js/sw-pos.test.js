// Tests de las rutas de entrada del service worker del POS sin conexion (esEntradaApp en WebCore/wwwroot/sw-pos.js).
// El archivo es un script de worker (usa self): se carga en un contexto aislado con un self simulado.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

function cargarSw(base) {
    const codigo = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'sw-pos.js'), 'utf8');
    const escuchas = {};
    const self = {
        location: { href: 'https://carnisys.test' + base + 'sw-pos.js?v=prueba', origin: 'https://carnisys.test' },
        addEventListener: (nombre, fn) => { escuchas[nombre] = fn; }
    };
    const contexto = vm.createContext({ self, URL, Response, console });
    vm.runInContext(codigo, contexto);
    return { esEntradaApp: contexto.esEntradaApp, ARCHIVOS: contexto.ARCHIVOS, escuchas };
}

test('entrada a la app en la raiz: inicio, login y raiz si; el resto no', () => {
    const { esEntradaApp } = cargarSw('/');
    assert.equal(esEntradaApp('/', '/'), true);
    assert.equal(esEntradaApp('/Home/Index', '/'), true);
    assert.equal(esEntradaApp('/home', '/'), true);
    assert.equal(esEntradaApp('/Login', '/'), true);
    assert.equal(esEntradaApp('/Login/Index', '/'), true);
    assert.equal(esEntradaApp('/Stock/Index', '/'), false);
    assert.equal(esEntradaApp('/Compras', '/'), false);
    assert.equal(esEntradaApp('/Ventas/POS', '/'), false);
    assert.equal(esEntradaApp('/HomeCosas/Index', '/'), false);
    assert.equal(esEntradaApp('/Loginx', '/'), false);
});

test('con la app detras de una ruta base (PathBase) respeta la base', () => {
    const { esEntradaApp } = cargarSw('/CarniSysWeb/');
    assert.equal(esEntradaApp('/CarniSysWeb/', '/CarniSysWeb/'), true);
    assert.equal(esEntradaApp('/CarniSysWeb', '/CarniSysWeb/'), true);
    assert.equal(esEntradaApp('/carnisysweb/home/index', '/CarniSysWeb/'), true);
    assert.equal(esEntradaApp('/CarniSysWeb/Login', '/CarniSysWeb/'), true);
    assert.equal(esEntradaApp('/CarniSysWeb/Stock', '/CarniSysWeb/'), false);
    assert.equal(esEntradaApp('/Home/Index', '/CarniSysWeb/'), false);
    assert.equal(esEntradaApp('/Otra/Home', '/CarniSysWeb/'), false);
});

// Dispara el evento fetch del service worker con una navegacion y devuelve el texto de la respuesta (o null si el worker
// no la toma). La red falla siempre; la cache devuelve 'PAGINA-OFFLINE'.
async function navegar(base, ruta, extraConsulta) {
    const codigo = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'sw-pos.js'), 'utf8');
    const escuchas = {};
    const self = {
        location: { href: 'https://carnisys.test' + base + 'sw-pos.js?v=prueba', origin: 'https://carnisys.test' },
        addEventListener: (nombre, fn) => { escuchas[nombre] = fn; }
    };
    const contexto = vm.createContext({
        self, URL, Response, console, setTimeout, clearTimeout,
        fetch: () => Promise.reject(new Error('sin red')),
        caches: { match: () => Promise.resolve(new Response('PAGINA-OFFLINE')) }
    });
    vm.runInContext(codigo, contexto);
    let respuesta = null;
    const url = 'https://carnisys.test' + ruta + (extraConsulta || '');
    escuchas.fetch({ request: { method: 'GET', mode: 'navigate', url }, respondWith: (p) => { respuesta = p; } });
    return respuesta ? (await respuesta).text() : null;
}

test('sin red: abrir el POS va directo al POS sin conexion (como antes)', async () => {
    assert.equal(await navegar('/', '/Ventas/POS'), 'PAGINA-OFFLINE');
    assert.equal(await navegar('/', '/Ventas/POS', '?ventana=1'), 'PAGINA-OFFLINE');
});

test('sin red: abrir Inicio o Login muestra la pantalla de espera, no el POS sin conexion', async () => {
    for (const ruta of ['/', '/Home/Index', '/Login']) {
        const html = await navegar('/', ruta);
        assert.ok(html.includes('Esperando que vuelva la conexión'), ruta);
        assert.ok(html.includes('href="/Ventas/POS?modo=offline"'), ruta);
        assert.ok(html.includes('id="reintentar"'), ruta);
        assert.ok(html.includes('src="/Content/img/CarniSys_Login.png"'), ruta);
        assert.ok(!html.includes('PAGINA-OFFLINE'), ruta);
    }
});

// 2026-12-25 (pedido del usuario: "desde cualquier URL"): antes solo Inicio/Login; ahora cualquier navegacion de la app.
test('sin red: cualquier otra pantalla (Stock, Compras, una URL inexistente) muestra la pantalla de espera', async () => {
    for (const ruta of ['/Stock/Index', '/Compras', '/Algo/Que/No/Existe']) {
        const html = await navegar('/', ruta);
        assert.ok(html && html.includes('No se pudo conectar con el servidor'), ruta);
        assert.ok(!html.includes('PAGINA-OFFLINE'), ruta);
    }
});

test('sin red: los archivos de la pagina sin conexion no pasan por la pantalla de espera', async () => {
    const html = await navegar('/', '/pos-offline.html');
    assert.ok(!html || !html.includes('No se pudo conectar con el servidor'));
});

test('pantalla de espera: respeta la ruta base, carga los scripts de diagnostico y su codigo es JS valido', async () => {
    const html = await navegar('/CarniSysWeb/', '/CarniSysWeb/Home/Index');
    assert.ok(html.includes('src="/CarniSysWeb/Scripts/app/pos-offline-db.js"'));
    assert.ok(html.includes('src="/CarniSysWeb/Scripts/app/pos-offline-red.js"'));
    assert.ok(html.includes('href="/CarniSysWeb/Ventas/POS?modo=offline"'));
    const { ARCHIVOS } = cargarSw('/CarniSysWeb/');
    assert.ok(ARCHIVOS.indexOf('/CarniSysWeb/Scripts/app/pos-offline-db.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/CarniSysWeb/Scripts/app/pos-offline-red.js') >= 0);
    const inline = html.split('<script>')[1].split('</script>')[0];
    assert.doesNotThrow(() => new vm.Script(inline));
});

test('el carrito esta entre los archivos que se guardan para trabajar sin conexion', () => {
    const { ARCHIVOS } = cargarSw('/');
    assert.ok(ARCHIVOS.indexOf('/Scripts/app/pos-offline-carrito.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/Scripts/app/pos-offline-borrador.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/Content/img/CarniSys_Login.png') >= 0);
    assert.ok(ARCHIVOS.indexOf('/Scripts/app/pos-offline-pdf.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/pos-offline.html') >= 0);
});
