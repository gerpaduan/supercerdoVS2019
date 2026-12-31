// Tests del ancho inicial de las apps instaladas (docs/DECISIONS.md 2026-12-31): app-independiente.js las abre a la mitad de la pantalla la primera vez.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'app-independiente.js'), 'utf8');

function almacen() {
    const datos = {};
    return { getItem: (k) => (k in datos ? datos[k] : null), setItem: (k, v) => { datos[k] = String(v); } };
}

// Abre una pagina; devuelve los cambios de ventana que pidio. pc = localStorage de la PC (sobrevive entre aperturas).
function abrir(pc, { search = '?ventana=1', pathname = '/Ventas/POS', standalone = true, screenX = 100, pantalla = { availWidth: 1536, availLeft: 0 } } = {}) {
    const pedidos = [];
    const window = {
        matchMedia: () => ({ matches: standalone }), navigator: {}, location: { search, pathname }, sessionStorage: almacen(), localStorage: pc,
        screen: pantalla, screenX, screenY: 20, outerWidth: 1200, outerHeight: 800,
        resizeTo: (w, h) => pedidos.push(['resizeTo', w, h]), moveTo: (x, y) => pedidos.push(['moveTo', x, y]),
    };
    vm.runInNewContext(SCRIPT, { window });
    return pedidos;
}

test('la primera vez abre a la mitad del ancho, con el mismo alto; despues respeta el tamaño del usuario', () => {
    const pc = almacen();
    assert.deepEqual(abrir(pc), [['resizeTo', 768, 800], ['moveTo', 100, 20]]);
    assert.deepEqual(abrir(pc), []);
});

test('cada app tiene su primera vez', () => {
    const pc = almacen();
    abrir(pc);
    assert.equal(abrir(pc, { pathname: '/Stock/Index' }).length, 2);
});

test('usa la pantalla donde esta la ventana y no la deja salirse por la derecha', () => {
    assert.deepEqual(abrir(almacen(), { screenX: 3000, pantalla: { availWidth: 1920, availLeft: 1536 } }), [['resizeTo', 960, 800], ['moveTo', 2496, 20]]);
});

test('no toca la app general, una pestaña ni las paginas siguientes de la app', () => {
    assert.deepEqual(abrir(almacen(), { search: '?source=pwa', pathname: '/Home/Index' }), []);
    assert.deepEqual(abrir(almacen(), { standalone: false }), []);
    assert.deepEqual(abrir(almacen(), { search: '' }), []);
});
