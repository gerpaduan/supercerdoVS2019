// Tests del paso de la venta en curso del POS normal al POS sin conexion
// (WebCore/wwwroot/Scripts/app/pos-offline-traspaso.js). Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Traspaso = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-traspaso.js'));

const catalogo = () => ({
    idConsumidorFinal: 1,
    factores: { Efectivo: 1, Debito: 1.1 },
    productos: [
        { id: 10, codigo: 101, nombre: 'Asado', precioKg: 12000, pesable: true },
        { id: 11, codigo: 501, nombre: 'Gaseosa', precioKg: 2500, pesable: false },
        { id: 12, codigo: 900, nombre: 'Genérico', precioKg: 0, pesable: false }
    ]
});

// Linea como la arma pos-cart.js (textos con "$ " y cantidad con 3 decimales).
const linea = (codigo, cant, precio, extra) => Object.assign({
    codigo: codigo, producto: 'P' + codigo, cant: cant.toFixed(3),
    precio: '$ ' + precio.toFixed(2), precioOriginal: '$ ' + precio.toFixed(2),
    subtotal: '$ ' + (cant * precio).toFixed(2), bonificacion: 0, anulado: false, balanza: false, esHistorica: false
}, extra || {});

const snapshot = (lineas, extra) => Object.assign({ lineas: lineas, idPersona: '1', clientId: 'abc-123' }, extra || {});

test('venta comun a Consumidor Final: pasa sin avisos, con el mismo clientId y precio de lista', () => {
    const r = Traspaso.convertir(snapshot([linea(101, 1.25, 12000, { balanza: true }), linea(501, 2, 2500)]), catalogo());
    assert.deepEqual(r.avisos, []);
    assert.equal(r.clientId, 'abc-123');
    assert.equal(r.lineas.length, 2);
    assert.deepEqual(r.lineas[0], { codigo: 101, nombre: 'Asado', cantKg: 1.25, precioBase: 12000, origenPrecio: 'catalogo', balanza: true, idPesada: null });
    assert.equal(r.totalEfectivo, 20000);
    assert.equal(r.totalAntes, 20000);
});

test('las lineas vacias no pasan; las anuladas pasan como anuladas y no cuentan en el total', () => {
    const r = Traspaso.convertir(snapshot([null, linea(101, 1, 12000, { anulado: true }), linea(501, 1, 2500)]), catalogo());
    assert.equal(r.lineas.length, 2);
    assert.equal(r.cantActivas, 1);
    assert.deepEqual(r.lineas[0], { codigo: 101, nombre: 'Asado', cantKg: 1, precioBase: 12000, origenPrecio: 'catalogo', balanza: false, idPesada: null, anulado: true });
    assert.equal(r.lineas[1].codigo, 501);
    assert.equal(r.lineas[1].anulado, undefined);
    assert.equal(r.totalEfectivo, 2500);
    assert.equal(r.totalAntes, 2500);
    assert.deepEqual(r.avisos, []);
});

test('una linea anulada de un producto que no esta guardado se ignora sin avisar', () => {
    const r = Traspaso.convertir(snapshot([linea(777, 1, 100, { anulado: true }), linea(501, 1, 2500)]), catalogo());
    assert.equal(r.lineas.length, 1);
    assert.deepEqual(r.avisos, []);
});

test('el comentario de la venta pasa recortado a 200', () => {
    const r = Traspaso.convertir(snapshot([linea(501, 1, 2500)], { observaciones: '  retira a las 18  ' }), catalogo());
    assert.equal(r.observaciones, 'retira a las 18');
    const largo = Traspaso.convertir(snapshot([linea(501, 1, 2500)], { observaciones: 'x'.repeat(300) }), catalogo());
    assert.equal(largo.observaciones.length, 200);
    assert.equal(Traspaso.convertir(snapshot([linea(501, 1, 2500)]), catalogo()).observaciones, '');
});

test('cliente distinto de Consumidor Final: avisa que se cobra como Consumidor Final', () => {
    const r = Traspaso.convertir(snapshot([linea(501, 1, 2500)], { idPersona: '55', razonSocial: 'Juan Pérez' }), catalogo());
    assert.equal(r.avisos.length, 1);
    assert.match(r.avisos[0], /Juan Pérez.*Consumidor Final/);
});

test('descuento: se quita y avisa; el precio queda el de lista', () => {
    const r = Traspaso.convertir(snapshot([linea(101, 1, 12000, { bonificacion: 10 })]), catalogo());
    assert.ok(r.avisos.some(a => /descuentos/.test(a)));
    assert.equal(r.lineas[0].precioBase, 12000);
});

test('precio de cliente (historial): vuelve al precio de lista y avisa', () => {
    const r = Traspaso.convertir(snapshot([linea(101, 1, 9000, { esHistorica: true })]), catalogo());
    assert.ok(r.avisos.some(a => /precios del cliente/.test(a)));
    assert.equal(r.lineas[0].precioBase, 12000);
    assert.equal(r.lineas[0].origenPrecio, 'catalogo');
});

test('precio distinto al guardado (generico o etiqueta): se respeta, sin factor de forma de pago', () => {
    const r = Traspaso.convertir(snapshot([linea(900, 1, 3456.5)]), catalogo());
    assert.deepEqual(r.avisos, []);
    assert.equal(r.lineas[0].precioBase, 3456.5);
    assert.equal(r.lineas[0].origenPrecio, 'etiqueta');
});

test('producto que no esta en los precios guardados: se omite y avisa con su nombre', () => {
    const r = Traspaso.convertir(snapshot([linea(777, 1, 100, { producto: 'Vacío' }), linea(501, 1, 2500)]), catalogo());
    assert.equal(r.lineas.length, 1);
    assert.ok(r.avisos.some(a => /Vacío/.test(a)));
});

test('Cta. Cte. preseleccionada: avisa que hay que elegir otra forma de pago', () => {
    const r = Traspaso.convertir(snapshot([linea(501, 1, 2500)], { formaPagoPreseleccionada: { tipo: 'CtaCte' } }), catalogo());
    assert.ok(r.avisos.some(a => /Cuenta corriente/.test(a)));
});

test('nada que pasar: sin lineas y con el aviso de lo omitido', () => {
    const r = Traspaso.convertir(snapshot([linea(777, 1, 100)]), catalogo());
    assert.equal(r.lineas.length, 0);
    assert.equal(r.avisos.length, 1);
});

test('aNumero entiende los formatos del POS', () => {
    assert.equal(Traspaso.aNumero('$ 1234.50'), 1234.5);
    assert.equal(Traspaso.aNumero('1.234,50'), 1234.5);
    assert.equal(Traspaso.aNumero('1,250'), 1.25);
    assert.ok(Number.isNaN(Traspaso.aNumero('')));
});
