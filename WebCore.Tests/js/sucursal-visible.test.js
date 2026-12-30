// Tests de la sucursal siempre a la vista (2026-12-30): sucursal-estado.js, modal-sucursales.js (panel) y pos-sucursal.js (POS / expendio).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
// Los scripts reales se cargan en un sandbox (vm) con navegador, jQuery y SweetAlert2 simulados. El comportamiento visual se prueba a mano.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const leer = (nombre) => fs.readFileSync(path.join(APP, nombre), 'utf8');
const esperar = () => new Promise((r) => setTimeout(r, 5));

// Entorno minimo. o: servidor = {idSucursal, sucursalNombre} que devuelve urlEstado; post = respuesta de CambiarSucursal; respuestaSwal; iframes.
function crearEntorno(o = {}) {
    const e = { oyentes: {}, delegados: {}, swal: [], posts: [], fetchs: [], navegaciones: [], textos: { '#lblSucursalActual': 'San Martín' }, listos: [], sesion: new Map(), local: new Map(), intervalos: [] };
    e.servidor = o.servidor || { ok: true, idSucursal: 1, sucursalNombre: 'San Martín' };
    e.respuestaSwal = o.respuestaSwal || {};
    const escuchar = (tipo, fn) => { (e.oyentes[tipo] = e.oyentes[tipo] || []).push(fn); };
    const almacen = (m) => ({ getItem: (k) => (m.has(k) ? m.get(k) : null), setItem: (k, v) => m.set(k, String(v)), removeItem: (k) => m.delete(k) });
    const elementos = {};
    const elemento = (id) => (elementos[id] = elementos[id] || { id, hidden: true, disabled: false, textContent: '', clics: [], addEventListener(t, fn) { this.clics.push(fn); } });
    e.elementos = elementos;

    const $ = function (sel) {
        if (typeof sel === 'function') { e.listos.push(sel); return undefined; }
        return {
            on: (tipo, selector, fn) => { e.delegados[selector] = fn; return this; },
            text: (v) => { if (v === undefined) return e.textos[sel] || ''; e.textos[sel] = v; return undefined; },
            attr: (n) => sel.atributos[n],
            modal: () => {}, each: () => {}, toggleClass: () => {}
        };
    };
    $.post = (url, datos) => {
        e.posts.push(datos);
        const r = o.post === undefined ? { ok: true, sucursalNombre: 'Centro', idSucursal: 2 } : o.post;
        const cadena = { done(fn) { if (r) fn(r); return cadena; }, fail(fn) { if (!r) fn(); return cadena; } };
        return cadena;
    };
    const s = {
        console: { warn() {}, error() {} }, Date, Promise, setTimeout, jQuery: $,
        document: { visibilityState: 'visible', addEventListener: escuchar, getElementById: elemento, querySelectorAll: () => o.iframes || [] },
        localStorage: almacen(e.local), sessionStorage: almacen(e.sesion),
        location: { pathname: '/Stock', search: '?a=1', replace: (u) => e.navegaciones.push(u) },
        addEventListener: escuchar,
        setInterval: (fn, ms) => { e.intervalos.push({ fn, ms }); },
        fetch: (url, cfg) => {
            e.fetchs.push({ url, cfg });
            if (e.servidor === 'caido') return Promise.reject(new Error('sin red'));
            if (e.servidor === 'login') return Promise.resolve({ ok: true, redirected: true, json: () => Promise.reject(new Error('html')) });
            return Promise.resolve({ ok: true, redirected: false, json: () => Promise.resolve(e.servidor) });
        },
        Swal: { isVisible: () => !!o.cartelAbierto, close() {}, fire: (cfg) => { e.swal.push(cfg); return Promise.resolve(cfg.toast && !cfg.showCancelButton ? {} : e.respuestaSwal); } }
    };
    s.window = s;
    s.__protegerSalida = !!o.sinGuardar;
    Object.assign(s, o.globales || {});
    vm.createContext(s);
    vm.runInContext(leer('sucursal-estado.js'), s);
    e.s = s;
    e.disparar = (tipo, ev = {}) => (e.oyentes[tipo] || []).forEach((fn) => fn(ev));
    e.clicEn = (selector, atributos) => { const origen = { atributos }; e.delegados[selector].call(origen, { preventDefault() {} }); };
    return e;
}

function panel(o) {
    const e = crearEntorno(Object.assign({ globales: Object.assign({ SucursalPanelConfig: { idSucursal: 1, urlCambiar: '/c', urlEstado: '/e' } }, (o || {}).extra) }, o));
    vm.runInContext(leer('modal-sucursales.js'), e.s);
    return e;
}
const centro = { 'data-id': '2', 'data-nombre': 'Centro' };

test('panel: elegir otra sucursal la cambia, avisa a las otras pestañas y vuelve a pedir la pantalla', async () => {
    const e = panel();
    e.clicEn('.js-elegir-sucursal', centro);
    await esperar();
    assert.equal(e.posts[0].idSucursal, 2);
    assert.deepEqual(e.navegaciones, ['/Stock?a=1']);
    assert.equal(e.sesion.get('carnisys-sucursal-recien-elegida'), 'Centro');
    assert.ok(e.local.has('carnisys-sucursal-cambiada'));
    assert.equal(e.swal.length, 0, 'sin nada cargado no pregunta');
});

test('panel: despues de recargar dice «Ahora estás en …» una sola vez', () => {
    const e = panel();
    e.sesion.set('carnisys-sucursal-recien-elegida', 'Centro');
    e.listos.forEach((fn) => fn());
    e.listos.forEach((fn) => fn());
    assert.deepEqual(e.swal.map((x) => x.title), ['Ahora estás en Centro.']);
});

test('panel: tocar la sucursal actual no hace nada', async () => {
    const e = panel();
    e.clicEn('.js-elegir-sucursal', { 'data-id': '1', 'data-nombre': 'San Martín' });
    await esperar();
    assert.equal(e.posts.length + e.navegaciones.length, 0);
});

test('panel: con una carga sin guardar pregunta, y «Seguir en …» no cambia nada', async () => {
    const e = panel({ sinGuardar: true, respuestaSwal: { isConfirmed: false } });
    e.clicEn('.js-elegir-sucursal', centro);
    await esperar();
    assert.equal(e.swal[0].title, 'Tenés una carga sin guardar');
    assert.equal(e.swal[0].cancelButtonText, 'Seguir en San Martín');
    assert.equal(e.swal[0].focusCancel, true);
    assert.equal(e.posts.length, 0);
    assert.equal(e.s.__protegerSalida, true, 'la carga sigue protegida');
});

test('panel: «Cambiar igual» suelta la proteccion para que el navegador no pregunte de nuevo, tambien en los paneles', async () => {
    const marco = { contentWindow: { __protegerSalida: true } };
    let descartadas = 0;
    const e = panel({ iframes: [marco], respuestaSwal: { isConfirmed: true }, extra: { PantallaDividida: { descartarCargas: () => { descartadas++; } } } });
    e.clicEn('.js-elegir-sucursal', centro);
    await esperar();
    assert.equal(e.posts.length, 1);
    assert.equal(marco.contentWindow.__protegerSalida, false);
    assert.equal(descartadas, 1);
    assert.equal(e.navegaciones.length, 1);
});

for (const [caso, post] of [['el servidor la rechaza', { ok: false, msg: 'Sucursal inválida' }], ['no hay conexion', null]]) {
    test('panel: si ' + caso + ', avisa, no recarga y deja reintentar', async () => {
        const e = panel({ post });
        e.clicEn('.js-elegir-sucursal', centro);
        e.clicEn('.js-elegir-sucursal', centro);
        await esperar();
        assert.equal(e.swal[0].icon, 'error');
        assert.equal(e.navegaciones.length, 0);
        assert.equal(e.posts.length, 2);
    });
}

test('panel: si la cambian en otra pestaña muestra la verdadera y ofrece actualizar, una sola vez', async () => {
    const e = panel({ servidor: { ok: true, idSucursal: 2, sucursalNombre: 'Centro' } });
    e.disparar('storage', { key: 'carnisys-sucursal-cambiada' });
    await esperar();
    e.disparar('storage', { key: 'carnisys-sucursal-cambiada' });
    await esperar();
    assert.equal(e.textos['#lblSucursalActual'], 'Centro');
    assert.equal(e.swal.length, 1);
    assert.equal(e.swal[0].confirmButtonText, 'Actualizar');
    assert.equal(e.navegaciones.length, 0, 'no recarga sola');
});

for (const servidor of ['caido', 'login', { ok: false }, { ok: true }]) {
    test('estado: una respuesta que no sirve (' + JSON.stringify(servidor) + ') no avisa nada y se puede volver a consultar', async () => {
        const e = panel({ servidor });
        e.disparar('storage', { key: 'carnisys-sucursal-cambiada' });
        await esperar();
        e.disparar('storage', { key: 'carnisys-sucursal-cambiada' });
        await esperar();
        assert.equal(e.swal.length, 0);
        assert.equal(e.fetchs.length, 2);
        assert.equal(e.textos['#lblSucursalActual'], 'San Martín');
    });
}

test('estado: volver a la ventana (focus + visibilitychange juntos) hace una sola consulta, y otra clave de storage ninguna', async () => {
    const e = panel();
    e.disparar('storage', { key: 'otra' });
    assert.equal(e.fetchs.length, 0);
    e.disparar('focus');
    await esperar();
    e.disparar('visibilitychange');
    assert.equal(e.fetchs.length, 1);
});

// ---------- POS / expendio ----------
function pos(o) {
    const salidas = [];
    const e = crearEntorno(Object.assign({
        globales: {
            PosSucursalConfig: { idSucursal: 1, nombre: 'San Martín', urlInicio: '/', urlEstado: '/e', urlCambiar: '/c', segundos: 15, avisoCambio: 'Es de San Martín, ahora está en {actual}.' },
            POSVentanaUnica: { salirAInicio: (u) => salidas.push(u) }
        }
    }, o));
    vm.runInContext(leer('pos-sucursal.js'), e.s);
    e.salidas = salidas;
    e.aviso = e.elementos.posAvisoSucursal;
    return e;
}

test('POS: avisa si la cambiaron, y el aviso se va solo si vuelve a la suya', async () => {
    const e = pos({ servidor: { ok: true, idSucursal: 2, sucursalNombre: 'Centro' } });
    assert.equal(e.intervalos[0].ms, 15000);
    e.intervalos[0].fn();
    await esperar();
    assert.equal(e.aviso.hidden, false);
    assert.equal(e.elementos.posAvisoSucursalTexto.textContent, 'Es de San Martín, ahora está en Centro.');
    e.servidor = { ok: true, idSucursal: 1, sucursalNombre: 'San Martín' };
    e.intervalos[0].fn();
    await esperar();
    assert.equal(e.aviso.hidden, true);
});

test('POS: «Volver a …» repone la sucursal del POS, sin recargar', async () => {
    const e = pos({ servidor: { ok: true, idSucursal: 2, sucursalNombre: 'Centro' } });
    e.intervalos[0].fn();
    await esperar();
    e.elementos.btnVolverSucursalPOS.clics[0]();
    await esperar();
    const pedido = e.fetchs[e.fetchs.length - 1];
    assert.equal(pedido.url, '/c');
    assert.equal(pedido.cfg.body, 'idSucursal=1');
    assert.equal(e.aviso.hidden, true);
    assert.equal(e.elementos.btnVolverSucursalPOS.disabled, false);
    assert.equal(e.navegaciones.length, 0);
});

test('POS: si no se pudo volver, el aviso queda y se informa', async () => {
    const e = pos({ servidor: { ok: true, idSucursal: 2, sucursalNombre: 'Centro' } });
    e.intervalos[0].fn();
    await esperar();
    e.servidor = 'caido';
    e.elementos.btnVolverSucursalPOS.clics[0]();
    await esperar();
    assert.equal(e.aviso.hidden, false);
    assert.equal(e.swal[0].icon, 'error');
    assert.equal(e.elementos.btnVolverSucursalPOS.disabled, false);
});

test('POS: no consulta mientras se esta guardando la venta', async () => {
    const e = pos();
    e.s.POSFinalizandoVenta = true;
    e.intervalos[0].fn();
    assert.equal(e.fetchs.length, 0);
});

for (const [respuesta, salidas] of [[{ isConfirmed: false }, []], [{ isConfirmed: true }, ['/']]]) {
    test('expendio: con productos cargados pregunta antes de salir (' + (respuesta.isConfirmed ? 'sale' : 'se queda') + ')', async () => {
        const e = pos({ respuestaSwal: respuesta });
        e.s.PosSucursalConfig.preguntarAlSalir = true;
        e.s.POSState = { getLineas: () => [null, { anulado: true }, { idCorte: 3 }] };
        e.elementos.btnSalirDesdeSucursal.clics[0]();
        await esperar();
        assert.equal(e.swal[0].title, 'Tenés un expendio sin guardar');
        assert.equal(e.swal[0].focusCancel, true);
        assert.deepEqual(e.salidas, salidas);
    });
}

test('expendio: sin nada cargado (o todo anulado) sale sin preguntar', () => {
    const e = pos();
    e.s.PosSucursalConfig.preguntarAlSalir = true;
    e.s.POSState = { getLineas: () => [null, { anulado: true }] };
    e.elementos.btnSalirDesdeSucursal.clics[0]();
    assert.equal(e.swal.length, 0);
    assert.deepEqual(e.salidas, ['/']);
});

test('POS: el boton del globo sale a Inicio', () => {
    const e = pos();
    e.elementos.btnSalirDesdeSucursal.clics[0]();
    assert.deepEqual(e.salidas, ['/']);
});
