// Textos y botones del dialogo "Eliminar usuario" (wwwroot/Scripts/app/usuarios-eliminar.js). Correr: node --test WebCore.Tests/js/usuarios-eliminar.test.js
const test = require('node:test');
const assert = require('node:assert');
const { armar } = require('../../WebCore/wwwroot/Scripts/app/usuarios-eliminar.js');

const base = { estado: 'puede', motivo: '', activo: true, registros: [], pendientes: [], accesos: 0 };
const con = cambios => armar('Carla Díaz', Object.assign({}, base, cambios));

test('sin registros: ofrece eliminar, con Cancelar primero', () => {
    const d = con({});
    assert.deepEqual(d.botones, ['cancelar', 'eliminar']);
    assert.equal(d.caja, null);
    assert.match(d.final, /no se puede deshacer/);
});

test('sin registros pero con accesos: avisa que el historial se conserva', () => {
    assert.match(con({ accesos: 1 }).caja.textos[0], /Tiene 1 registro en/);
    assert.match(con({ accesos: 1500 }).caja.textos[0], /Tiene 1\.500 registros .*se conserva/);
});

test('con registros: nunca ofrece eliminar; desactivar solo si está activo', () => {
    const registros = [{ texto: 'Ventas', cantidad: 1248 }];
    const activo = con({ estado: 'registros', registros });
    assert.deepEqual(activo.botones, ['cancelar', 'desactivar']);
    assert.deepEqual(activo.caja.filas, [['Ventas', '1.248']]);
    assert.deepEqual(con({ estado: 'registros', registros, activo: false }).botones, ['entendido']);
});

test('sin guardar: dice qué y dónde resolverlo, y no ofrece eliminar', () => {
    const venta = { texto: '1 venta sin guardar', venta: true }, carga = { texto: '2 cargas de Stock sin guardar', venta: false };
    const d = con({ estado: 'pendientes', pendientes: [venta] });
    assert.deepEqual(d.botones, ['entendido']);
    assert.match(d.final, /desde el punto de venta,/);
    assert.match(con({ estado: 'pendientes', pendientes: [carga] }).final, /desde la pantalla donde se cargó,/);
    assert.match(con({ estado: 'pendientes', pendientes: [venta, carga] }).final, /punto de venta y la pantalla/);
});

test('no permitido o estado desconocido: muestra el motivo y no ofrece eliminar', () => {
    assert.deepEqual(con({ estado: 'nopermitido', motivo: 'Es tu propio usuario.' }).parrafos, ['Es tu propio usuario.']);
    assert.deepEqual(con({ estado: 'otro' }).botones, ['entendido']);
});
