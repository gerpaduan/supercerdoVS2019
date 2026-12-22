// Dirección a la que llevan los botones "Por fecha" / "Últimos cargados" (wwwroot/Scripts/app/ultimos-cargados.js).
const test = require('node:test');
const assert = require('node:assert');
const { armarUrl } = require('../../WebCore/wwwroot/Scripts/app/ultimos-cargados.js');

test('se lleva los filtros elegidos y agrega recientes', () => {
    assert.strictEqual(armarUrl('/Stock', [['idSucursal', '2'], ['tipoCompra', 'Ver Todos']], true), '/Stock?idSucursal=2&tipoCompra=Ver+Todos&recientes=true');
});

test('al volver a Por fecha saca recientes y deja los filtros vacíos afuera', () => {
    assert.strictEqual(armarUrl('/Ventas', [['fechaDesde', '2026-12-22T00:00'], ['idSucursal', ''], ['recientes', 'true']], false), '/Ventas?fechaDesde=2026-12-22T00%3A00');
});

test('sin filtros queda la ruta sola', () => {
    assert.strictEqual(armarUrl('/Movimientos', [], false), '/Movimientos');
});
