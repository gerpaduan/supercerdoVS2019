// Tests del filtro "Cantidad / kg" de Ventas > Lineas (2026-12-12) en WebCore/wwwroot/Scripts/app/lineas-agrupadas.js.
// Mismas reglas que LineasVentaClasificacion.NormalizarCantidad / CoincideCantidad (LineasVentaClasificacionTests.cs).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const { parseCantidadFiltro, cantidadEnRango, parseDecimal } =
    require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'lineas-agrupadas.js'));

test('el limite acepta punto o coma y lo invalido es sin limite', () => {
    assert.equal(parseCantidadFiltro('1.5'), 1.5);
    assert.equal(parseCantidadFiltro('1,5'), 1.5);
    assert.equal(parseCantidadFiltro(' 2 '), 2);
    assert.equal(parseCantidadFiltro('.5'), 0.5);
    assert.equal(parseCantidadFiltro('0.12345'), 0.123);
    assert.equal(parseCantidadFiltro(''), null);
    assert.equal(parseCantidadFiltro(null), null);
    assert.equal(parseCantidadFiltro('-1'), null);
    assert.equal(parseCantidadFiltro('abc'), null);
    assert.equal(parseCantidadFiltro('1.000,5'), null);
});

test('el rango es inclusive y se compara con la cantidad que se ve (3 decimales)', () => {
    assert.equal(cantidadEnRango(1, 1, 2), true);
    assert.equal(cantidadEnRango(2, 1, 2), true);
    assert.equal(cantidadEnRango(1.5, 1, 2), true);
    assert.equal(cantidadEnRango(2.001, 1, 2), false);
    assert.equal(cantidadEnRango(0.999, 1, 2), false);
    assert.equal(cantidadEnRango(1.9999, 1, 2), true);
});

test('el renglon de anulacion (negativo) entra por su valor absoluto', () => {
    assert.equal(cantidadEnRango(-1.5, 1, 2), true);
    assert.equal(cantidadEnRango(-3, 1, 2), false);
});

test('cada limite es opcional y minimo mayor que maximo no deja nada', () => {
    assert.equal(cantidadEnRango(5, 1, null), true);
    assert.equal(cantidadEnRango(0.5, null, 1), true);
    assert.equal(cantidadEnRango(7, null, null), true);
    assert.equal(cantidadEnRango(1.5, 2, 1), false);
});

test('data-kg del servidor (punto decimal invariante) se lee bien', () => {
    assert.equal(cantidadEnRango(parseDecimal('1.250'), parseCantidadFiltro('1,25'), parseCantidadFiltro('1,25')), true);
});
