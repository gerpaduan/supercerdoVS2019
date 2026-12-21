// Tests de la validación del alta de producto en Elaborados/EditarFormula (WebCore/wwwroot/Scripts/app/formula-producto-nuevo.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'formula-producto-nuevo.js'), 'utf8');
const sandbox = {};
sandbox.window = sandbox;
vm.createContext(sandbox);
vm.runInContext(SCRIPT, sandbox);
const { validar, leerPrecio } = sandbox.FormulaProductoNuevo;

const datos = (cambios) => Object.assign({ codigo: '350', nombre: 'Promo Coca + Sprite', precio: '4200', idAlicuotaIva: '5' }, cambios);

test('precio: punto y coma son decimales', () => {
    assert.equal(leerPrecio('4200'), 4200);
    assert.equal(leerPrecio('4200,50'), 4200.5);
    assert.equal(leerPrecio(' 4200.5 '), 4200.5);
});

test('precio: miles, signos, texto y vacío se rechazan (no se adivinan)', () => {
    ['1.234,50', '1.234', '-5', '$ 4200', 'abc', '', null, undefined].forEach((v) => {
        assert.ok(Number.isNaN(leerPrecio(v)), 'debe rechazar ' + v);
    });
});

test('datos completos: sin error', () => {
    assert.equal(validar(datos()), null);
});

test('marca el campo con el primer error', () => {
    assert.equal(validar(datos({ codigo: '' })).campo, 'codigo');
    assert.equal(validar(datos({ codigo: '0' })).campo, 'codigo');
    assert.equal(validar(datos({ codigo: '-1' })).campo, 'codigo');
    assert.equal(validar(datos({ codigo: '12a' })).campo, 'codigo');
    assert.equal(validar(datos({ codigo: '99999999999999999999' })).campo, 'codigo');
    assert.equal(validar(datos({ nombre: '   ' })).campo, 'nombre');
    assert.equal(validar(datos({ nombre: 'x'.repeat(51) })).campo, 'nombre');
    assert.equal(validar(datos({ precio: '0' })).campo, 'precio');
    assert.equal(validar(datos({ idAlicuotaIva: null })).campo, 'iva');
});

test('acepta códigos de barra de 13 dígitos', () => {
    assert.equal(validar(datos({ codigo: '7790895000997' })), null);
});
