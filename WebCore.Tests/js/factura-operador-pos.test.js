// Las acciones de factura-electronica.js tienen que decirle al servidor desde qué pestaña del POS se opera (2026-12-21): con la
// cuenta compartida de producción el permiso para facturar es el del operador de esa pestaña.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'factura-electronica.js'), 'utf8');
const cuerpo = SCRIPT.match(/function conPos\(url\) \{[\s\S]*?\r?\n    \}/)[0];
const conPos = (window, url) => new Function('window', 'url', cuerpo + '\nreturn conPos(url);')(window, url);

test('dentro del POS agrega la pestaña, codificada', () => {
    const w = { POSModo: { instanceId: 'a b&1' }, location: { search: '' } };
    assert.equal(conPos(w, '/Ventas/GenerarFactura'), '/Ventas/GenerarFactura?posInstanceId=a%20b%261');
    assert.equal(conPos(w, '/x?y=1'), '/x?y=1&posInstanceId=a%20b%261');
});

test('en el detalle abierto desde el POS la toma de la URL; fuera del POS no agrega nada', () => {
    assert.equal(conPos({ location: { search: '?id=5&posInstanceId=abc' } }, '/x'), '/x?posInstanceId=abc');
    assert.equal(conPos({ location: { search: '' } }, '/x'), '/x');
});

test('las cinco acciones que exigen permiso la mandan', () => {
    ['ventasGenerarNotaCredito', 'ventasGenerarFactura', 'ventasLimpiarLineasVentaManual', 'ventasCrearVentaManual', 'ventasCerrarSinFacturar'].forEach((url) => {
        assert.match(SCRIPT, new RegExp('url: conPos\\(.*' + url), url);
    });
});
