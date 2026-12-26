// Tests del carrito del POS sin conexion con lineas anuladas
// (WebCore/wwwroot/Scripts/app/pos-offline-carrito.js). Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Carrito = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-carrito.js'));

const linea = (codigo, cantKg, precioBase, extra) => Object.assign({
    codigo, nombre: 'P' + codigo, cantKg, precioBase, origenPrecio: 'catalogo', balanza: false
}, extra || {});
const precio = l => l.precioBase;

test('las lineas anuladas no suman al total ni cuentan como activas', () => {
    const carrito = [linea(1, 2, 1000), linea(2, 1, 500, { anulado: true }), linea(3, 1, 250)];
    assert.equal(Carrito.activas(carrito).length, 2);
    assert.equal(Carrito.anuladas(carrito).length, 1);
    assert.equal(Carrito.total(carrito, precio), 2250);
});

test('el pedido lleva TODAS las lineas: activas con estado 0 y anuladas con estado 1', () => {
    const carrito = [linea(1, 2, 1000), linea(2, 1, 500, { anulado: true, balanza: true })];
    const lineas = Carrito.armarLineasPedido(carrito, precio);
    assert.equal(lineas.length, 2);
    assert.deepEqual(lineas[0], { codigo: 1, cantKg: 2, precioKg: 1000, bonificacion: 0, balanza: false, estado: 0, indexAnulado: -1, origenPrecio: 'catalogo', idPesada: null });
    assert.equal(lineas[1].estado, 1);
    assert.equal(lineas[1].indexAnulado, -1);
    assert.equal(lineas[1].balanza, true);
    assert.equal(lineas[1].precioKg, 500);
});

test('el precio de la linea sale de la funcion de la forma de pago', () => {
    const lineas = Carrito.armarLineasPedido([linea(1, 1, 1000)], l => l.precioBase * 1.1);
    assert.equal(lineas[0].precioKg, 1100);
});

test('cancelar venta: todas las lineas quedan anuladas y la venta suma cero', () => {
    const carrito = [linea(1, 2, 1000), linea(2, 1, 500, { anulado: true }), linea(3, 0.75, 8000)];
    const cancelada = Carrito.anularTodas(carrito);
    assert.equal(Carrito.activas(cancelada).length, 0);
    assert.equal(Carrito.total(cancelada, precio), 0);
    const pedido = Carrito.armarLineasPedido(cancelada, precio);
    assert.equal(pedido.length, 3);
    assert.ok(pedido.every(l => l.estado === 1));
    assert.equal(Carrito.totalDePedido(pedido), 0);
    // El carrito original no se toca.
    assert.equal(Carrito.activas(carrito).length, 2);
});

test('totalDePedido: lo anulado se compensa con su linea en negativo y no suma', () => {
    const pedido = Carrito.armarLineasPedido([linea(1, 2, 1000), linea(2, 1, 500, { anulado: true })], precio);
    assert.equal(Carrito.totalDePedido(pedido), 2000);
});

test('contador de anuladas', () => {
    assert.equal(Carrito.textoAnuladas([linea(1, 1, 1)]), '');
    assert.equal(Carrito.textoAnuladas([linea(1, 1, 1, { anulado: true })]), '1 anulada');
    assert.equal(Carrito.textoAnuladas([linea(1, 1, 1, { anulado: true }), linea(2, 1, 1, { anulado: true })]), '2 anuladas');
});

test('entradas raras: carrito vacio, nulo o con huecos', () => {
    assert.equal(Carrito.total(null, precio), 0);
    assert.equal(Carrito.activas([null, undefined]).length, 0);
    assert.deepEqual(Carrito.armarLineasPedido([], precio), []);
});

test('redondeo a centavos', () => {
    assert.equal(Carrito.total([linea(1, 0.333, 100.01)], precio), 33.3);
});
