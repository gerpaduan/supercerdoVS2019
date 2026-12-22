// Tests de las funciones puras de wwwroot/Scripts/app/listado-por-tramos.js (listados de a 100).
const test = require('node:test');
const assert = require('node:assert');
const { armarUrl, encabezadoRepetido } = require('../../WebCore/wwwroot/Scripts/app/listado-por-tramos.js');

test('pide el tramo siguiente conservando los filtros de la pagina', () => {
    const url = new URL('http://x' + armarUrl('/Ventas', '?fechaDesde=2026-12-01T00:00&idSucursal=2', {}, { despuesDe: 55, omitir: 100 }));
    assert.equal(url.pathname, '/Ventas');
    assert.deepEqual(Object.fromEntries(url.searchParams), {
        fechaDesde: '2026-12-01T00:00', idSucursal: '2', tramo: 'true', despuesDe: '55', omitir: '100'
    });
});

test('los filtros en vivo reemplazan a los de la URL y los vacios se quitan', () => {
    const url = new URL('http://x' + armarUrl('/Ventas', '?cliente=viejo&vendedor=ana', { cliente: 'juan & co', vendedor: '' }, {}));
    assert.deepEqual(Object.fromEntries(url.searchParams), { cliente: 'juan & co', tramo: 'true' });
});

test('al volver a empezar no viaja ninguna posicion', () => {
    assert.equal(armarUrl('/Ventas', '?despuesDe=9&omitir=9', {}, { cantidad: undefined }), '/Ventas?tramo=true');
});

test('el encabezado del dia se quita solo si el tramo anterior termino en ese dia', () => {
    assert.equal(encabezadoRepetido('2026-12-21', '2026-12-21'), true);
    assert.equal(encabezadoRepetido('2026-12-21', '2026-12-20'), false);
    assert.equal(encabezadoRepetido('2026-12-21', undefined), false);
});
