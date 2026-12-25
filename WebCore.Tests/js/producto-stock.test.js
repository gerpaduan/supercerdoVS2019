// Donde se lleva el stock en la ficha de producto (WebCore/wwwroot/Scripts/app/producto-stock.js): sugerencia, bloqueos y avisos.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const FUENTE = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'producto-stock.js'), 'utf8');
const sandbox = { window: {} };
vm.runInNewContext(FUENTE, sandbox);
const S = sandbox.window.ProductoStock;

const decidir = cambios => S.decidir(Object.assign({
    modo: 'CorteMaestro', maestro: 'Chorizo', porcentaje: 100, desperdicio: 0, unidades: null, propioElegido: null, cierreElegido: true
}, cambios));
const estado = d => [d.propio, d.eligeLugar, d.eligeCierre, d.cierre, d.aviso.atencion];

test('sin maestro: stock propio sin preguntar; el cierre lo elige el usuario', () => {
    const d = decidir({ modo: 'Ninguno', maestro: '' });
    assert.deepEqual(estado(d), [true, false, true, true, false]);
    assert.equal(d.aviso.texto, 'Lleva su propio stock y aparece en el cierre de stock.');
    assert.equal(decidir({ modo: 'Ninguno', cierreElegido: false }).aviso.texto, 'Lleva su propio stock, pero no aparece en el cierre de stock.');
    // Un "en el maestro" elegido antes no se arrastra.
    assert.equal(decidir({ modo: 'Ninguno', propioElegido: false }).propio, true);
});

test('% + desperdicio = 100: sugiere el maestro y apaga el cierre', () => {
    for (const [porcentaje, desperdicio] of [[100, 0], [95, 5], [98, 2], [33.4, 66.6], [70.1, 29.9]]) {
        const d = decidir({ porcentaje, desperdicio });
        assert.deepEqual(estado(d), [false, true, false, false, false], porcentaje + '+' + desperdicio);
        assert.equal(d.aviso.texto, 'Su stock se cuenta en Chorizo. Por eso no aparece aparte en el cierre de stock.');
    }
});

test('una parte del maestro: sugiere stock propio', () => {
    for (const [porcentaje, desperdicio] of [[11, 0], [9.8, 0], [90, 5], [null, null]])
        assert.deepEqual(estado(decidir({ porcentaje, desperdicio })), [true, true, true, true, false], porcentaje + '+' + desperdicio);
});

test('lo que elige el usuario le gana a la sugerencia', () => {
    const propio = decidir({ propioElegido: true });
    assert.deepEqual(estado(propio), [true, true, true, true, true]);
    assert.equal(propio.aviso.texto, 'Atención: al vender Chorizo también se va a descontar de este producto. Si es el mismo producto, elegí “En Chorizo”.');
    assert.equal(decidir({ porcentaje: 11, propioElegido: false }).propio, false);
});

test('el cierre se apaga mientras el stock va al maestro y despues vuelve lo elegido', () => {
    for (const [cierreElegido, esperado] of [[true, true], [false, false], [null, true]]) {
        assert.equal(decidir({ propioElegido: false, cierreElegido }).cierre, false);
        assert.equal(decidir({ propioElegido: true, cierreElegido }).cierre, esperado);
    }
});

test('presentacion: siempre en el maestro, y avisa si apago el cierre', () => {
    const d = decidir({ modo: 'Presentacion', maestro: 'Vinagre', unidades: 20, propioElegido: true });
    assert.deepEqual(estado(d), [false, false, false, false, true]);
    assert.equal(d.aviso.texto, 'Se apagó “En cierre stock”: el stock de esta presentación se lleva en Vinagre. Cada una que vendas descuenta 20 unidades.');
    // Ya guardada como presentacion: no cambio nada.
    const guardada = decidir({ modo: 'Presentacion', maestro: '', unidades: 1, cierreElegido: null });
    assert.equal(guardada.aviso.atencion, false);
    assert.equal(guardada.aviso.texto, 'El stock de esta presentación se lleva en el maestro. Cada una que vendas descuenta 1 unidad.');
});

const enSucursal = cambios => S.decidirSucursal(Object.assign({
    modo: 'CorteMaestro', producto: 'Costeleta', maestro: 'Carré',
    general: { propio: false, cierre: false, punto: '0' }, lugar: null, punto: null
}, cambios));
const PROPIO = { propio: true, cierre: true, punto: '5' };

test('por sucursal: sin nada propio sigue a lo general, sin aviso', () => {
    for (const general of [PROPIO, { propio: false, cierre: false, punto: '0' }]) {
        const d = enSucursal({ general });
        assert.deepEqual([d.propio, d.cierre, d.punto, d.distinta, d.aviso.texto], [general.propio, general.cierre, general.punto, false, '']);
    }
});

test('por sucursal: otro lugar, con su aviso', () => {
    const caso = (lugar, general) => { const d = enSucursal(Object.assign({ lugar }, general && { general })); return [d.distinta, d.aviso.atencion, d.aviso.texto]; };
    assert.deepEqual(caso({ propio: true, cierre: true }), [true, false, 'Lleva su propio stock: vender Costeleta no descuenta de Carré.']);
    assert.deepEqual(caso({ propio: true, cierre: false }), [true, true, 'Atención: no va a aparecer en el cierre de stock, y en Carré tampoco se cuenta.']);
    assert.deepEqual(caso({ propio: false, cierre: false }, PROPIO), [true, false, 'Su stock se cuenta en Carré. Por eso no aparece aparte en el cierre.']);
    assert.deepEqual(caso({ propio: true, cierre: true }, PROPIO), [false, false, '']);
});

test('por sucursal: otro punto de stock la hace distinta y no congela el lugar', () => {
    const d = enSucursal({ general: PROPIO, punto: '9' });
    assert.deepEqual([d.punto, d.distinta, d.aviso.texto], ['9', true, '']);
    // Lo general pasa al maestro: la fila lo sigue, y un punto que no se usa no la hace distinta.
    const enMaestro = enSucursal({ punto: '9' });
    assert.deepEqual([enMaestro.propio, enMaestro.distinta, enMaestro.punto], [false, false, '9']);
});

test('por sucursal: sin maestro solo cambia el punto; el lugar elegido antes no se arrastra', () => {
    const d = enSucursal({ modo: 'Ninguno', general: PROPIO, lugar: { propio: false, cierre: false }, punto: '9' });
    assert.deepEqual([d.propio, d.cierre, d.distinta, d.aviso.texto], [true, true, true, '']);
});
