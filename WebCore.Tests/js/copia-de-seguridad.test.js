// Corte de conexion mientras se carga (2026-12-26): el aviso dice hasta que producto quedo guardada la copia. Prueba juntos
// borrador-generico.js, pos-offline-red.js y pos-offline-online.js (WebCore/wwwroot/Scripts/app) con un DOM minimo.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');

const leer = nombre => fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', nombre), 'utf8');
const BORRADOR = leer('borrador-generico.js'), RED = leer('pos-offline-red.js'), ONLINE = leer('pos-offline-online.js');
const esperar = ms => new Promise(r => setTimeout(r, ms));

function nodoHtml() {
    const n = { style: {}, hijos: [], oyentes: {}, textContent: '', setAttribute() { }, remove() { n.quitado = true; } };
    n.appendChild = h => { n.hijos.push(h); return h; };
    n.addEventListener = (ev, fn) => { n.oyentes[ev] = fn; };
    return n;
}

// Pantalla con sesion bajo `base`, con `lineas` cargadas. red.corte = true corta la conexion con el servidor.
function abrir(t, { base = '/', ruta = 'Movimientos/Editar', servidor = true, registroGuardado = false } = {}) {
    const p = { lineas: [], red: { corte: false }, guardados: [], pings: [], oyentes: {}, ajaxError: null, avisos: [] };
    const intervalos = [], esperas = [];
    const nodo = new Proxy(function () { }, {
        get: (_, prop) => prop === 'length' ? 0 : prop === 'val' ? () => '' : prop === 'ajaxError' ? fn => { p.ajaxError = fn; } : () => nodo,
        apply: () => nodo
    });
    const datos = { 'data-login': '1|1|x', 'data-sw-scope': base, 'data-sw-url': base + 'sw-pos.js' };
    const almacen = new Map();
    const document = {
        body: nodoHtml(), hidden: false, querySelector: () => null, createElement: nodoHtml, createTextNode: x => ({ textContent: x }),
        getElementById: id => id === 'posOfflineDatos' ? { getAttribute: a => datos[a] || '' } : null,
        addEventListener: (ev, fn) => { p.oyentes[ev] = fn; }
    };
    const window = {
        document, jQuery: nodo, isSecureContext: true, indexedDB: {}, crypto: { getRandomValues: b => crypto.randomFillSync(b) },
        location: { pathname: base + ruta, href: 'https://sitio.test' + base + ruta, origin: 'https://sitio.test' },
        sessionStorage: { setItem() { } }, navigator: { onLine: true },
        localStorage: { getItem: k => almacen.has(k) ? almacen.get(k) : null, setItem: (k, v) => almacen.set(k, v) },
        addEventListener: () => { }, alert: x => p.avisos.push(x),
        PosOfflineDb: { leer: () => Promise.resolve(null), cola: () => Promise.resolve([]), guardar: () => Promise.resolve() },
        PosOfflineSync: { recordarEstado: () => Promise.resolve(), actualizarCatalogo: () => Promise.resolve({ ok: false }), contactar: () => Promise.resolve() }
    };
    const fetch = window.fetch = (url, op) => {
        if (url.includes('pos-offline-ping.txt')) {
            p.pings.push(url);
            const existe = url.startsWith(base + 'pos-offline-ping.txt');
            return p.red.corte ? Promise.reject(new Error('sin red')) : Promise.resolve({ ok: existe, status: existe ? 200 : 404 });
        }
        if (p.red.corte) return Promise.reject(new Error('sin red'));
        p.guardados.push(JSON.parse(op.body));
        return Promise.resolve({ json: () => Promise.resolve({ ok: true }) });
    };
    const registro = { scope: base, unregister() { } };
    const navigator = { serviceWorker: { register: () => Promise.resolve(registro), getRegistrations: () => Promise.resolve([]) } };
    const sandbox = {
        window, document, navigator, jQuery: nodo, $: nodo, console, Promise, URL, fetch, clearTimeout, clearInterval,
        setTimeout: (fn, ms) => { const id = setTimeout(fn, ms); esperas.push(id); return id; },
        setInterval: (fn, ms) => { const id = setInterval(fn, ms); intervalos.push(id); return id; }
    };
    vm.createContext(sandbox);
    [BORRADOR, RED, ONLINE].forEach(f => vm.runInContext(f, sandbox));
    t.after(() => { intervalos.forEach(clearInterval); esperas.forEach(clearTimeout); });
    p.window = window;
    p.banda = () => { const b = document.body.hijos.filter(h => !h.quitado).at(-1); return b && { fondo: b.style.background, texto: b.hijos[0].hijos.map(h => h.textContent).join('') }; };
    p.agregar = n => { for (let i = 0; i < n; i++) p.lineas.push({ producto: 'Producto ' + (p.lineas.length + 1), kg: 1 }); };
    if (servidor) {
        p.borrador = window.BorradorGenerico.crear({
            modulo: 'MOVIMIENTO', habilitado: true, latidoSegundos: 60, urls: { guardar: base + 'guardar' },
            obtenerSnapshot: () => ({ lineas: p.lineas.slice(), aMedioCargar: p.aMedias }), obtenerContenido: () => JSON.stringify(p.lineas),
            obtenerCantLineas: () => p.lineas.length, renderizarLineas: s => s.lineas,
            hayCambios: () => !registroGuardado
        });
    } else {
        p.local = window.BorradorGenerico.crearCopiaLocal({
            modulo: 'STOCK', cantLineas: () => p.lineas.length, ultimo: () => p.lineas.at(-1).producto, registroGuardado: () => registroGuardado
        });
        p.guardarLocal = () => { const x = JSON.stringify(p.lineas); window.localStorage.setItem('k', x); p.local.guardada('k', x); };
    }
    return p;
}

test('San Lorenzo (/CarniSysWeb/): fuera del POS el chequeo va a la direccion correcta y no hay corte falso', async t => {
    for (const ruta of ['Movimientos/Editar', 'Stock/Index', 'Ventas/POS']) {
        const p = abrir(t, { base: '/CarniSysWeb/', ruta });
        await p.window.PosOfflineOnline.comprobar();
        assert.ok(p.pings[0].startsWith('/CarniSysWeb/pos-offline-ping.txt'), p.pings[0]);
        assert.equal(p.banda(), undefined);
    }
});

test('corte con todo copiado: dice los 60 productos, el ultimo y donde se recupera', async t => {
    const p = abrir(t);
    p.agregar(60);
    p.borrador.programarGuardado();
    await esperar(30);
    p.aMedias = 'codigo a medio escribir';   // no es algo que falte copiar
    p.red.corte = true;
    await p.window.PosOfflineOnline.comprobar();
    assert.match(p.banda().texto, /Copia de seguridad guardada en el servidor a las \d\d:\d\d.*: 60 productos, hasta «Producto 60»/);
    assert.match(p.banda().texto, /«Movimientos sin guardar»/);
    assert.equal(p.banda().fondo, '#d1ecf1');
});

test('lo cargado durante el corte no se da por copiado; al volver la conexion se copia solo', async t => {
    const p = abrir(t);
    p.agregar(58);
    p.borrador.programarGuardado();
    await esperar(30);
    p.red.corte = true;
    p.agregar(2);
    p.borrador.programarGuardado();
    await esperar(1700);   // el guardado falla y dispara el chequeo sin esperar los 30 s
    assert.match(p.banda().texto, /tiene 58 de 60 productos, hasta «Producto 58»/);
    assert.match(p.banda().texto, /No cierres esta pantalla/);
    assert.equal(p.banda().fondo, '#fff3cd');

    p.red.corte = false;
    await esperar(2300);
    assert.match(p.banda().texto, /Volvió la conexión/);
    assert.equal(p.guardados.at(-1).payload.lineas.length, 60);
    assert.equal(p.window.BorradorGenerico.estadoCopia().alDia, true);
});

test('un peso corregido durante el corte, con la misma cantidad de productos, tambien se avisa', async t => {
    const p = abrir(t);
    p.agregar(3);
    p.borrador.programarGuardado();
    await esperar(30);
    p.red.corte = true;
    p.lineas[1].kg = 9;
    await p.window.PosOfflineOnline.comprobar();
    assert.match(p.banda().texto, /le falta lo último que cambiaste/);
});

test('si nunca se llego a copiar, lo dice; y Guardar se frena con el mismo dato', async t => {
    const p = abrir(t);
    p.red.corte = true;
    p.agregar(1);
    p.borrador.programarGuardado();
    await esperar(50);
    assert.match(p.banda().texto, /Todavía no hay copia de seguridad/);
    let frenado = false;
    p.oyentes.submit({ preventDefault() { frenado = true; }, stopImmediatePropagation() { } });
    assert.equal(frenado, true);
    assert.match(p.avisos[0], /no se puede guardar ahora\. Todavía no hay copia/);
});

test('pantalla sin nada cargado o mirando un registro guardado: sigue el cartel general', async t => {
    const vacia = abrir(t), mirando = abrir(t, { registroGuardado: true }), mirandoLocal = abrir(t, { servidor: false, registroGuardado: true });
    for (const p of [vacia, mirando, mirandoLocal]) {
        if (p !== vacia) p.agregar(5);
        p.red.corte = true;
        await p.window.PosOfflineOnline.comprobar();
        assert.equal(p.banda().fondo, '#b02a37');
    }
});

test('copia en esta PC: se verifica leyendola; si no quedo escrita no se da por guardada', async t => {
    const p = abrir(t, { servidor: false });
    p.agregar(4);
    p.guardarLocal();
    let e = p.window.BorradorGenerico.estadoCopia();
    assert.equal(e.alDia, true);
    assert.match(p.window.BorradorGenerico.textoCopia(e), /guardada en esta PC a las .*: 4 productos, hasta «Producto 4».*«Recuperar»/);

    p.agregar(1);
    p.window.localStorage.setItem = () => { };   // disco lleno: no escribe
    p.guardarLocal();
    e = p.window.BorradorGenerico.estadoCopia();
    assert.equal(e.alDia, false);
    assert.match(p.window.BorradorGenerico.textoCopia(e), /tiene 4 de 5 productos/);
});

test('al volver a entrar, la pantalla vacia no pisa la copia ofrecida; si el usuario saca sus lineas, si', async t => {
    const p = abrir(t, { servidor: false });
    p.window.localStorage.setItem('k', JSON.stringify({ lineas: [1, 2, 3, 4] }));
    assert.equal(p.local.conservarAnterior('k'), true);
    assert.equal(p.local.conservarAnterior('otra'), false);
    p.agregar(1);
    assert.equal(p.local.conservarAnterior('k'), false);
    p.guardarLocal();
    p.lineas.pop();
    p.window.localStorage.setItem('k', JSON.stringify({ lineas: [1] }));
    assert.equal(p.local.conservarAnterior('k'), false);
});

test('un pedido que no llego al servidor comprueba ya; los del agente de la balanza y los cancelados no', async t => {
    const p = abrir(t);
    p.ajaxError({}, { status: 0, statusText: 'error' }, { url: 'http://127.0.0.1:5100/peso' });
    p.ajaxError({}, { status: 0, statusText: 'abort' }, { url: '/Productos/Buscar' });
    p.ajaxError({}, { status: 500, statusText: 'error' }, { url: '/Productos/Buscar' });
    assert.equal(p.pings.length, 0);
    p.ajaxError({}, { status: 0, statusText: 'error' }, { url: '/Productos/Buscar' });
    assert.equal(p.pings.length, 1);
});
