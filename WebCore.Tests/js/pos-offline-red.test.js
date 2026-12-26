// Tests de la vuelta automatica al POS normal (puedeVolverSolo en WebCore/wwwroot/Scripts/app/pos-offline-red.js).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Red = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-red.js'));

const ctx = (extra) => Object.assign({
    online: true, ventaEnCurso: false, dialogo: false, escribiendo: false, ultimaVueltaMs: 0, ahoraMs: 1000000, ventanaMs: 60000
}, extra || {});

test('con conexion y nada en curso, vuelve sola', () => {
    assert.equal(Red.puedeVolverSolo(ctx()), true);
});

test('sin conexion no vuelve', () => {
    assert.equal(Red.puedeVolverSolo(ctx({ online: false })), false);
    assert.equal(Red.puedeVolverSolo(null), false);
});

test('con una venta en curso (aunque sean solo lineas anuladas) no vuelve', () => {
    assert.equal(Red.puedeVolverSolo(ctx({ ventaEnCurso: true })), false);
});

test('con un aviso abierto o algo escrito no vuelve', () => {
    assert.equal(Red.puedeVolverSolo(ctx({ dialogo: true })), false);
    assert.equal(Red.puedeVolverSolo(ctx({ escribiendo: true })), false);
});

test('si ya volvio sola hace menos de la ventana, no repite; pasada la ventana, si', () => {
    assert.equal(Red.puedeVolverSolo(ctx({ ultimaVueltaMs: 1000000 - 59000 })), false);
    assert.equal(Red.puedeVolverSolo(ctx({ ultimaVueltaMs: 1000000 - 61000 })), true);
});

test('la ventana en cero deja volver siempre', () => {
    assert.equal(Red.puedeVolverSolo(ctx({ ultimaVueltaMs: 999999, ventanaMs: 0 })), true);
});

// Aviso al cerrar o recargar (2026-12-25): mismas reglas que el POS normal.
test('aviso al salir: con venta en curso pide "Cancelar Venta" (aunque solo haya lineas anuladas)', () => {
    assert.equal(Red.textoAvisoSalida({ ventaEnCurso: true }), 'Debe presionar "Cancelar Venta".');
    assert.equal(Red.textoAvisoSalida({ ventaEnCurso: true, dialogo: true }), 'Debe presionar "Cancelar Venta".');
});

test('aviso al salir: con una ventana abierta avisa; sin nada, sale sin preguntar', () => {
    assert.equal(Red.textoAvisoSalida({ dialogo: true }), 'Hay una ventana abierta en el POS.');
    assert.equal(Red.textoAvisoSalida({ cuadroAbierto: true }), 'Hay una ventana abierta en el POS.');
    assert.equal(Red.textoAvisoSalida({}), null);
    assert.equal(Red.textoAvisoSalida(null), null);
});

test('aviso al salir: mientras se registra la venta no pregunta (como el POS normal al finalizar)', () => {
    assert.equal(Red.textoAvisoSalida({ ventaEnCurso: true, registrando: true }), null);
});
