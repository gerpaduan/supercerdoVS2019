// Tests de las reglas del asistente de Nuevo movimiento (WebCore/wwwroot/Scripts/app/movimiento-asistente.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'movimiento-asistente.js'), 'utf8');
const sandbox = {};
sandbox.window = sandbox;
vm.createContext(sandbox);
vm.runInContext(SCRIPT, sandbox);
const R = sandbox.MovimientoAsistente.reglas;
// Los objetos vienen de otro "realm" (vm): se pasan por JSON para que deepEqual los compare bien.
const plano = (valor) => JSON.parse(JSON.stringify(valor));

const DOS = ['1', '2'];
const TRES = ['1', '2', '3'];

test('con dos sucursales el destino viene puesto y se invierte de los dos lados', () => {
    const inicial = R.estadoInicial(DOS, { origen: '1' });
    assert.deepEqual(plano(inicial), { origen: '1', destino: '2' });
    assert.deepEqual(plano(R.cambiarOrigen(DOS, inicial, '2')), { origen: '2', destino: '1' });
    assert.deepEqual(plano(R.cambiarDestino(DOS, inicial, '1')), { origen: '2', destino: '1' });
    assert.deepEqual(plano(R.destinosPosibles(DOS, '1')), DOS);
});

test('con tres o mas el destino arranca sin elegir y no ofrece la de origen', () => {
    assert.deepEqual(plano(R.estadoInicial(TRES, { origen: '1' })), { origen: '1', destino: '' });
    assert.deepEqual(plano(R.destinosPosibles(TRES, '1')), ['2', '3']);
});

test('con tres o mas, cambiar el origen vacia el destino solo si era esa misma', () => {
    const estado = { origen: '1', destino: '2' };
    assert.deepEqual(plano(R.cambiarOrigen(TRES, estado, '2')), { origen: '2', destino: '' });
    assert.deepEqual(plano(R.cambiarOrigen(TRES, estado, '3')), { origen: '3', destino: '2' });
    assert.deepEqual(plano(R.cambiarDestino(TRES, estado, '3')), { origen: '1', destino: '3' });
});

test('sin sucursal del usuario no se inventa ninguna, y al elegir una de dos se completa la otra', () => {
    for (const origen of ['', '0', '99']) {
        assert.deepEqual(plano(R.estadoInicial(DOS, { origen })), { origen: '', destino: '' });
    }
    assert.deepEqual(plano(R.cambiarDestino(DOS, { origen: '', destino: '' }, '1')), { origen: '2', destino: '1' });
});

test('validar pide lo que falta y no deja la misma sucursal de los dos lados', () => {
    assert.equal(R.validar({ origen: '', destino: '' }).campo, 'origen');
    assert.equal(R.validar({ origen: '1', destino: '' }).campo, 'destino');
    assert.equal(R.validar({ origen: '1', destino: '1' }).campo, 'destino');
    assert.equal(R.validar({ origen: '1', destino: '2' }), null);
});
