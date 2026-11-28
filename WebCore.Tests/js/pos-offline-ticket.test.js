// Ticket del POS sin conexion (WebCore/wwwroot/Scripts/app/pos-offline-ticket.js).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Ticket = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-ticket.js'));

// Sin los codigos ESC/POS de negrita y doble tamaño, para comparar texto.
const limpio = lineas => lineas.map(l => l.replace(/[\x1B\x1D][\s\S]{2}/g, ''));

const venta = {
    clientId: '4c6080d0-0000-4000-8000-000000000000',
    fecha: new Date(2026, 10, 28, 11, 42),
    formaPago: 'Efectivo',
    lineas: [{ nombre: 'Chorizo', cantKg: 1, precioKg: 10000 }],
    total: 10000,
    pagaCon: 20000,
    vuelto: 10000
};

test('el ticket no dice que la venta fue sin conexion (al cliente no le interesa)', () => {
    [58, 80].forEach(mm => {
        const texto = limpio(Ticket.lineas(venta, { negocio: 'Carniceria' }, mm)).join('\n');
        assert.doesNotMatch(texto, /SIN CONEXION/i);
        assert.doesNotMatch(texto, /volver la conexion/i);
    });
});

test('conserva el numero OFF-, el detalle, el total y el vuelto', () => {
    const texto = limpio(Ticket.lineas(venta, {}, 58));
    assert.ok(texto.includes('Nro. T. OFF-4C6080D0'));
    assert.ok(texto.some(l => l.startsWith('1,000 x 10.000,00') && l.endsWith('10.000,00')));
    assert.ok(texto.some(l => l.startsWith('Total') && l.endsWith('10.000,00')));
    assert.ok(texto.some(l => l.startsWith('Vuelto') && l.endsWith('10.000,00')));
    assert.equal(texto[texto.length - 1].startsWith('Vuelto'), true);
});
