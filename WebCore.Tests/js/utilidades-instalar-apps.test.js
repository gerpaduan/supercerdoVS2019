// Tests del instalador de apps de Utilidades (docs/DECISIONS.md 2026-12-31): utilidades-instalar-apps.js instala de a una con navigator.install().
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const WEB = path.join(__dirname, '..', '..', 'WebCore');
const SCRIPT = fs.readFileSync(path.join(WEB, 'wwwroot', 'Scripts', 'app', 'utilidades-instalar-apps.js'), 'utf8');
const VISTA = fs.readFileSync(path.join(WEB, 'Views', 'Home', 'Utilidades.cshtml'), 'utf8');

// Nodo minimo de pagina.
function nodo(atributos = {}) {
    const escuchas = {};
    const clases = new Set();
    return {
        textContent: '', disabled: false, checked: false, style: {},
        classList: { toggle: (c, poner) => (poner ? clases.add(c) : clases.delete(c)), contains: (c) => clases.has(c) },
        getAttribute: (n) => atributos[n],
        addEventListener: (evento, fn) => { escuchas[evento] = fn; },
        focus() {},
        clic() { escuchas.click(); },
    };
}

const APPS = [['Ventas', 'Punto de venta', '/CarniSysWeb/manifest-pos.json'], ['Movimientos', 'Movimientos', '/CarniSysWeb/manifest-movimientos.json'],
    ['Stock', 'Stock', '/CarniSysWeb/manifest-stock.json']];

// install: funcion que reemplaza a navigator.install; undefined = navegador que no la trae.
function cargar({ install, seguro = true, conTarjeta = true, permiso = 'granted' } = {}) {
    const ids = {};
    ['instalarAppsBarra', 'instalarAppsAviso', 'instalarAppsAsistente', 'instalarAppsPaso', 'instalarAppsTitulo', 'instalarAppsTexto',
        'btnInstalarAppActual', 'btnOmitirApp', 'btnInstalarAppsTodas', 'btnInstalarAppsElegidas'].forEach((id) => { ids[id] = nodo(); });
    ids.instalarAppsAsistente.style.display = 'none';
    const filas = APPS.map(([clave, nombre, manifest]) => {
        const f = nodo({ 'data-app': clave, 'data-nombre': nombre, 'data-manifest': manifest });
        f.casilla = nodo();
        f.estado = nodo();
        f.querySelector = (s) => (s === '.instalar-apps-estado' ? f.estado : f.casilla);
        return f;
    });
    if (conTarjeta) ids.instalarApps = { querySelectorAll: () => filas };
    const almacen = Object.create({ removeItem(k) { delete this[k]; } });
    const window = {
        isSecureContext: seguro, navigator: install ? { install, permissions: { query: () => Promise.resolve({ state: permiso }) } } : {}, console: { warn() {} },
        location: { href: 'https://sl.carnisys.com/CarniSysWeb/Home/Utilidades' },
        localStorage: almacen,
    };
    vm.runInNewContext(SCRIPT, { window, document: { getElementById: (id) => ids[id] || null }, URL, Promise });
    return { ids, filas, window, marcar: (...n) => n.forEach((i) => { filas[i].casilla.checked = true; }) };
}

const esperar = () => new Promise((r) => setImmediate(r));
const error = (name) => Object.assign(new Error(name), { name });

test('instala de a una las elegidas, cada una con SU ficha y respetando la subcarpeta del sitio', async () => {
    const pedidos = [];
    const p = cargar({ install: (o) => { pedidos.push(o.manifest); return Promise.resolve({}); } });
    p.marcar(0, 2);
    p.ids.btnInstalarAppsElegidas.clic();
    assert.equal(pedidos.length, 0, 'no pide nada hasta el clic de cada app');
    assert.equal(p.ids.instalarAppsPaso.textContent, 'Aplicación 1 de 2');
    assert.equal(p.ids.instalarAppsTitulo.textContent, 'Punto de venta');

    p.ids.btnInstalarAppActual.clic();
    assert.deepEqual(pedidos, ['https://sl.carnisys.com/CarniSysWeb/manifest-pos.json'], 'el pedido sale en el mismo clic');
    await esperar();
    assert.equal(p.filas[0].estado.textContent, 'Instalada');
    assert.equal(p.ids.instalarAppsTitulo.textContent, 'Stock');

    p.ids.btnInstalarAppActual.clic();
    await esperar();
    assert.equal(pedidos[1], 'https://sl.carnisys.com/CarniSysWeb/manifest-stock.json');
    assert.equal(p.ids.instalarAppsTitulo.textContent, '2 de 2 instaladas');
    assert.equal(p.ids.btnInstalarAppActual.style.display, 'none');
    assert.equal(p.filas[1].estado.textContent, '', 'la que no se eligio no se toca');
});

test('al instalar una app se olvida que ya se habia abierto, solo la suya: vuelve a arrancar a la mitad de la pantalla', async () => {
    const p = cargar({ install: () => Promise.resolve({}) });
    const PRE = 'carnisys-app-ancho-inicial-/carnisysweb/';
    p.window.localStorage[PRE + 'ventas/pos'] = '1';
    p.window.localStorage[PRE + 'stock/index'] = '1';
    await p.window.CarnisysInstalarApps.instalar('Ventas');
    assert.deepEqual(Object.keys(p.window.localStorage), [PRE + 'stock/index']);
});

test('si se cancela, no avanza: se puede reintentar u omitir', async () => {
    let respuestas = [Promise.reject(error('AbortError')), Promise.resolve({})];
    const p = cargar({ install: () => respuestas.shift() });
    p.marcar(0);
    p.ids.btnInstalarAppsElegidas.clic();
    p.ids.btnInstalarAppActual.clic();
    assert.equal(p.ids.btnInstalarAppActual.disabled, true, 'mientras espera el cartel no se pide dos veces');
    await esperar();
    assert.equal(p.ids.instalarAppsTitulo.textContent, 'Punto de venta');
    assert.match(p.ids.instalarAppsTexto.textContent, /No se completó.*ya estaba instalada/);
    assert.equal(p.ids.btnInstalarAppActual.disabled, false);
    p.ids.btnInstalarAppActual.clic();
    await esperar();
    assert.equal(p.ids.instalarAppsTitulo.textContent, '1 de 1 instalada');
});

test('omitir pasa a la siguiente, y un resultado que llega tarde no mueve el asistente', async () => {
    let resolver;
    const p = cargar({ install: () => new Promise((r) => { resolver = r; }) });
    p.marcar(0, 1);
    p.ids.btnInstalarAppsElegidas.clic();
    p.ids.btnInstalarAppActual.clic();
    p.ids.btnOmitirApp.clic();
    assert.equal(p.ids.instalarAppsTitulo.textContent, 'Movimientos');
    resolver({});
    await esperar();
    assert.equal(p.ids.instalarAppsTitulo.textContent, 'Movimientos', 'sigue en la segunda');
    assert.equal(p.filas[0].estado.textContent, 'Instalada', 'pero la fila dice lo que paso de verdad');
});

test('permiso bloqueado y ficha con problemas se explican distinto', async () => {
    // Chrome 159 informa el permiso bloqueado como AbortError (igual que cancelar): se distingue preguntando el permiso.
    for (const [nombre, permiso, patron] of [['AbortError', 'denied', /bloqueado/], ['NotAllowedError', 'prompt', /bloqueado/], ['DataError', 'granted', /no pudo instalar/]]) {
        const p = cargar({ install: () => Promise.reject(error(nombre)), permiso });
        p.marcar(0);
        p.ids.btnInstalarAppsElegidas.clic();
        p.ids.btnInstalarAppActual.clic();
        await esperar();
        assert.match(p.ids.instalarAppsTexto.textContent, patron);
    }
});

test('sin ninguna marcada avisa y no abre el asistente; «Marcar todas» las marca', () => {
    const p = cargar({ install: () => Promise.resolve({}) });
    p.ids.btnInstalarAppsElegidas.clic();
    assert.match(p.ids.instalarAppsAviso.textContent, /al menos una/);
    assert.equal(p.ids.instalarAppsAsistente.style.display, 'none');
    p.ids.btnInstalarAppsTodas.clic();
    assert.equal(p.filas.every((f) => f.casilla.checked), true);
    assert.equal(p.ids.instalarAppsAviso.textContent, '');
});

test('navegador viejo o entrada sin https: dice que hace falta y esconde los botones', () => {
    const viejo = cargar();
    assert.match(viejo.ids.instalarAppsAviso.textContent, /158/);
    assert.equal(viejo.ids.instalarAppsBarra.style.display, 'none');
    assert.equal(viejo.window.CarnisysInstalarApps.disponible(), false);
    const sinHttps = cargar({ seguro: false });
    assert.match(sinHttps.ids.instalarAppsAviso.textContent, /https/);
});

test('con las apps apagadas (sin tarjeta) no hace nada', () => {
    assert.equal(cargar({ conTarjeta: false }).window.CarnisysInstalarApps, undefined);
});

test('cada app de Utilidades tiene su ficha y su icono en disco, y su clave es la carpeta de la ficha', () => {
    const apps = [...VISTA.matchAll(/Clave = "(\w+)", Nombre = "([^"]+)".*?Icono = "(\w+)", Manifest = "([^"]+)"/g)];
    assert.equal(apps.length, 6);
    for (const [, clave, nombre, icono, manifest] of apps) {
        const ficha = JSON.parse(fs.readFileSync(path.join(WEB, 'wwwroot', manifest), 'utf8').replace(/^\uFEFF/, ''));
        assert.equal(ficha.name, nombre);
        assert.equal(ficha.scope.replace(/[./]/g, ''), clave);
        assert.ok(ficha.id, 'navigator.install exige id en la ficha');
        assert.ok(fs.existsSync(path.join(WEB, 'wwwroot', 'Content', 'img', 'ventanas', icono + '.svg')));
    }
});
