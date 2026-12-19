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

test('el carrito esta entre los archivos que se guardan para trabajar sin conexion', () => {
    const { ARCHIVOS } = cargarSw('/');
    assert.ok(ARCHIVOS.indexOf('/Scripts/app/pos-offline-carrito.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/Scripts/app/pos-offline-pdf.js') >= 0);
    assert.ok(ARCHIVOS.indexOf('/pos-offline.html') >= 0);
});
