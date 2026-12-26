// Tests de la lectura de importes escritos a mano (WebCore/wwwroot/Scripts/app/importe-tipeado.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'importe-tipeado.js'), 'utf8');
const sandbox = {};
sandbox.window = sandbox;
vm.createContext(sandbox);
vm.runInContext(SCRIPT, sandbox);
const I = sandbox.ImporteTipeado;

const lee = (casos) => { for (const [texto, esperado] of casos) assert.equal(I.leer(texto), esperado, texto); };

test('el punto de miles no achica el importe', () => {
    lee([['50.000', 50000], ['50.000,00', 50000], ['50.000,5', 50000.5], ['1.250.000', 1250000], ['1.250.000,75', 1250000.75],
        ['$ 50.000', 50000], ['-3.500', -3500], ['50.000,', 50000]]);
});

test('sin puntos de miles se lee igual que antes', () => {
    lee([['50000', 50000], ['50000,5', 50000.5], ['50000.5', 50000.5], ['1234.50', 1234.5], ['50.00', 50], ['0', 0], ['0.500', 0.5],
        ['0,500', 0.5], [',5', 0.5], ['.5', 0.5], ['50.', 50], ['1234.567', 1234.567], ['-120,5', -120.5]]);
});

test('lo que no se entiende da NaN y no un importe inventado', () => {
    for (const texto of ['', null, undefined, '   ', '-', '.', ',', 'abc', '1.50.000', '50.00,5', '1,234.50', '1,2,3', '0.500.000'])
        assert.ok(Number.isNaN(I.leer(texto)), String(texto));
});

test('limpiar no mueve puntos ni comas', () => {
    assert.equal(I.limpiar('50.000,00'), '50.000,00');
    assert.equal(I.limpiar('$ 50.000 pesos'), '50.000');
    assert.equal(I.limpiar('-5-0'), '-50');
    assert.equal(I.limpiar(null), '');
});
