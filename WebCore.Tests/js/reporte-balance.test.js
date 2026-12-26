// Tests de las cuentas del Balance Economico (WebCore/wwwroot/Scripts/app/reporte-balance.js).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Balance = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'reporte-balance.js'));

const periodo = {
    contado: 1750, efectivo: 842, cuentaCorriente: 250,
    electronico: [{ nombre: 'Débito', total: 600 }, { nombre: 'QR', total: 308 }],
    compras: [{ nombre: 'Medias reses', total: 890 }, { nombre: 'Cortes', total: 230 }],
    gastos: [{ nombre: 'Sueldos', total: 310 }]
};

test('por defecto el balance es ventas contado menos compras menos gastos', () => {
    const c = Balance.calcular(periodo, false);
    assert.equal(c.base, 1750);
    assert.equal(c.balance, 320);
    assert.equal(c.total, 2000);
    assert.equal(c.efectivo + c.electronico, c.contado);
});

test('con cuenta corriente sumada solo cambian la base y el balance', () => {
    const c = Balance.calcular(periodo, true);
    assert.equal(c.base, 2000);
    assert.equal(c.balance, 570);
    assert.equal(c.contado, 1750);
});

test('periodo sin compras ni gastos', () => {
    const c = Balance.calcular({ contado: 0, efectivo: 0, cuentaCorriente: 0, electronico: [], compras: [], gastos: [] }, false);
    assert.equal(c.balance, 0);
});

test('variacion: sube, baja, igual, desde negativo y sin nada con que comparar', () => {
    assert.equal(Balance.variacion(120, 100), 20);
    assert.equal(Balance.variacion(50, 100), -50);
    assert.equal(Balance.variacion(100.2, 100), 0);
    assert.equal(Balance.variacion(100, -100), 200);
    assert.equal(Balance.variacion(100, 0), null);
    assert.equal(Balance.variacion(0, 0), 0);
});
