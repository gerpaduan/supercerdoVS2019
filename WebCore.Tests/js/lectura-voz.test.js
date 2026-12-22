// Tests de lectura-voz.js (lectura en voz alta de los items de una compra, 2026-12-22): lo que se dice y como sigue si la tabla cambia.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'lectura-voz.js'), 'utf8');
const window = {};
vm.runInNewContext(SCRIPT, { window, console });
const L = window.LecturaVoz;
const plano = (x) => JSON.parse(JSON.stringify(x));

test('numeroHablado: enteros, decimales, miles y negativos', () => {
    assert.equal(L.numeroHablado(5), '5');
    assert.equal(L.numeroHablado(12.35), '12 coma 35');
    assert.equal(L.numeroHablado(12.5), '12 coma 5');
    assert.equal(L.numeroHablado(12.05), '12 coma cero 5');
    assert.equal(L.numeroHablado(1234), '1234');
    assert.equal(L.numeroHablado(-2.5), 'menos 2 coma 5');
    assert.equal(L.numeroHablado(-0.001), '0');
    assert.equal(L.numeroHablado('x'), '');
});

test('productoHablado: minusculas y abreviaturas de medida', () => {
    assert.equal(L.productoHablado('GASEOSA COLA X 2,25 LT'), 'gaseosa cola por 2 coma 25 litros');
    assert.equal(L.productoHablado('Papas fritas x500grs.'), 'papas fritas por 500 gramos');
    assert.equal(L.productoHablado('Asado c/hueso'), 'asado con hueso');
    assert.equal(L.productoHablado('Bondiola s/ hueso x kg'), 'bondiola sin hueso x kilos');
    assert.equal(L.productoHablado(null), '');
});

test('productoHablado: no toca palabras que contienen una abreviatura', () => {
    assert.equal(L.productoHablado('Matambre Extra Grande'), 'matambre extra grande');
    assert.equal(L.productoHablado('Pack 6 latas'), 'pack 6 latas');
});

test('fraseItem: con y sin nombrar el producto', () => {
    const item = { producto: 'Coca-Cola', cantidad: 5 };
    assert.equal(L.fraseItem(item, true), 'coca-cola, 5');
    assert.equal(L.fraseItem(item, false), '5');
    assert.equal(L.fraseItem({ producto: '', cantidad: 3 }, true), '3');
});

test('fraseFinal: singular y plural', () => {
    assert.equal(L.fraseFinal(1), 'Fin. 1 ítem');
    assert.equal(L.fraseFinal(23), 'Fin. 23 ítems');
});

test('elegirVoz: español, primero instalada en el equipo y despues la argentina', () => {
    const v = (name, lang, localService) => ({ name, lang, localService });
    assert.equal(L.elegirVoz([v('en', 'en-US', true)]), null);
    assert.equal(L.elegirVoz([v('est', 'est-EE', true)]), null);
    assert.equal(L.elegirVoz([v('es', 'es-ES', true), v('ar', 'es-AR', true)]).name, 'ar');
    assert.equal(L.elegirVoz([v('nube', 'es-AR', false), v('local', 'es-ES', true)]).name, 'local');
    assert.equal(L.elegirVoz([v('android', 'es_US', true), v('es', 'es_ES', true)]).name, 'android');
    assert.equal(L.elegirVoz([v('nube', 'es-ES', false)]).name, 'nube');
});

test('ubicar: sigue al item aunque cambie de lugar; si no esta, misma posicion', () => {
    const items = [{ clave: 'nuevo' }, { clave: 'a' }, { clave: 'b' }];
    assert.equal(L.ubicar(items, 'a', 0), 1);
    assert.equal(L.ubicar(items, 'quitado', 1), 1);
    assert.equal(L.ubicar(items, 'quitado', 9), 3);
});

test('normalizarPreferencias: por defecto nombra el producto; ignora lo invalido', () => {
    assert.deepEqual(plano(L.normalizarPreferencias(null)), { nombrarProducto: true, velocidad: 1 });
    assert.deepEqual(plano(L.normalizarPreferencias('roto{')), { nombrarProducto: true, velocidad: 1 });
    assert.deepEqual(plano(L.normalizarPreferencias('{"nombrarProducto":false,"velocidad":1.6}')), { nombrarProducto: false, velocidad: 1.6 });
    assert.deepEqual(plano(L.normalizarPreferencias('{"velocidad":99}')), { nombrarProducto: true, velocidad: 1 });
});
