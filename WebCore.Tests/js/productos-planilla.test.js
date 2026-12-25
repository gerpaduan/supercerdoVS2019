// Edicion de productos en planilla (WebCore/wwwroot/Scripts/app/productos-planilla.js): numeros, controles y que se manda al guardar.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const FUENTE = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'productos-planilla.js'), 'utf8');
const sandbox = { window: {}, document: { getElementById: () => null } };
vm.runInNewContext(FUENTE, sandbox);
const P = sandbox.window.ProductosPlanilla;
const PRECIO = P.columnas.find(c => c.k === 'precio');

const producto = cambios => Object.assign({
    id: 1, version: '5', codigo: '10', nombre: 'Asado', precio: '9850,00', tipo: 'Corte', marca: '0', iva: '4', pesable: true, habilitado: true,
    promedio: '0,000', punto: '0', cierre: true, indep: false, rapido: false
}, cambios);
const errores = (filas, reservados = {}) => [...P.validar(filas, reservados, 50).keys()];

test('punto y coma son coma decimal; juntos, el ultimo es el decimal; repetido es de miles', () => {
    const casos = { '12.50': '12,50', '12,50': '12,50', '1.234,56': '1234,56', '1,234.56': '1234,56', '1.234.567': '1234567', '$ 9.850': '9,850', '100': '100' };
    for (const [escrito, esperado] of Object.entries(casos)) assert.equal(P.normalizar(escrito), esperado, escrito);
});

test('apagar Stock propio apaga En cierre stock; prenderlo no lo toca', () => {
    const fila = cambios => { const f = producto(cambios); P.ajustarCierre(f, 'indep'); return f.cierre; };
    assert.equal(fila({ indep: false, cierre: true }), false);
    assert.equal(fila({ indep: true, cierre: true }), true);
    assert.equal(fila({ indep: true, cierre: false }), false);
    const otra = producto({ indep: false, cierre: true });
    P.ajustarCierre(otra, 'pesable');
    assert.equal(otra.cierre, true);
});

test('un numero con decimales de mas o letras no es valido', () => {
    assert.equal(P.numero('12,5', 2), 12.5);
    assert.equal(P.numero(',5', 2), 0.5);
    for (const malo of ['', ',', '1,234', '-1', 'abc', '1,2,3']) assert.ok(Number.isNaN(P.numero(malo, 2)), malo);
});

test('se muestra con miles y dos decimales', () => assert.equal(P.mostrar(PRECIO, '9850'), '9.850,00'));

test('escribir el mismo precio de otra forma no es un cambio', () => {
    assert.equal(P.cambiadas(producto({ precio: '9850' }), producto()).length, 0);
    assert.deepEqual([...P.cambiadas(producto({ precio: '9850,5', pesable: false }), producto())].map(c => c.k), ['precio', 'pesable']);
});

test('se manda solo lo cambiado, con punto decimal', () => {
    assert.deepEqual({ ...P.paraGuardar(producto({ precio: '1234,5', nombre: ' Tira ', habilitado: false }), producto()) },
        { id: 1, version: '5', nombre: 'Tira', precio: '1234.50', habilitado: false });
});

test('codigos: repetidos marcan a los dos, tambien contra los que no se ven y con ceros adelante', () => {
    assert.deepEqual(errores([producto(), producto({ id: 2, codigo: '010' })]), ['1|codigo', '2|codigo']);
    assert.deepEqual(errores([producto({ codigo: '999999' })], { 999999: 'Generico' }), ['1|codigo']);
    assert.deepEqual(errores([producto(), producto({ id: 2, codigo: '20' })]), []);
});

test('codigos: menor a 1, vacio o largo de mas', () => {
    for (const codigo of ['0', '-1', '', 'abc', '1234567890123456']) assert.deepEqual(errores([producto({ codigo })]), ['1|codigo'], codigo);
});

test('nombre, precio, promedio y punto de stock', () => {
    assert.deepEqual(errores([producto({ nombre: ' ', precio: '', promedio: ',', punto: '1,5' })]), ['1|nombre', '1|precio', '1|promedio', '1|punto']);
    assert.deepEqual(errores([producto({ nombre: 'a'.repeat(51) })]), ['1|nombre']);
});

test('si otra persona cambio el producto quedan sus datos, salvo lo que toque yo', () => {
    const fila = P.ponerAlDia(producto({ precio: '100,00' }), producto(), producto({ version: '6', precio: '200,00', nombre: 'Asado nuevo' }));
    assert.deepEqual([fila.version, fila.precio, fila.nombre], ['6', '100,00', 'Asado nuevo']);
});
