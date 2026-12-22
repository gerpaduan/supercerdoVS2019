// Tests de WebCore/wwwroot/Scripts/app/lineas-agrupadas.js: los filtros en vivo de Lineas que viajan al servidor (2026-12-21).
// Filtrar, ordenar y sumar lo hace el servidor: LineasListadoTests.cs y LineasVentaClasificacionTests.cs.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const { armarFiltros } =
    require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'lineas-agrupadas.js'));

test('el texto viaja sin espacios de sobra y lo vacio viaja vacio', () => {
    assert.deepEqual(armarFiltros([
        { clave: 'producto', valor: '  asado ' },
        { clave: 'tipoCompra', valor: '' },
        { clave: 'cantidadMin', valor: '1.5' }
    ]), { producto: 'asado', tipoCompra: '', cantidadMin: '1.5' });
});

test('con seleccion exacta viajan los IDs y no el resumen que muestra el campo', () => {
    assert.deepEqual(armarFiltros([{ clave: 'cliente', valor: '2 clientes', ids: '7,9' }]), { idsCliente: '7,9', cliente: '' });
});

test('sin seleccion exacta viaja el texto y los IDs quedan vacios', () => {
    assert.deepEqual(armarFiltros([{ clave: 'proveedor', valor: 'frigo', ids: '' }]), { idsProveedor: '', proveedor: 'frigo' });
});

test('las formas de pago tildadas van juntas, separadas por coma', () => {
    const casilla = (valor, marcada) => ({ clave: 'formaPago', valor, casilla: true, marcada });
    assert.deepEqual(armarFiltros([casilla('Efectivo', true), casilla('Cta Cte', false), casilla('Tarjeta', true)]), { formasPago: 'Efectivo,Tarjeta' });
    assert.deepEqual(armarFiltros([casilla('Efectivo', false)]), { formasPago: '' });
});
