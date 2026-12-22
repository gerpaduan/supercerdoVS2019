// Tests del formato recordado de Existencia por sucursales (WebCore/wwwroot/Scripts/app/existencia-formato.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'existencia-formato.js'), 'utf8');
const sandbox = {};
sandbox.window = sandbox;
vm.createContext(sandbox);
vm.runInContext(SCRIPT, sandbox);
const F = sandbox.ExistenciaFormato;
// Los objetos vienen de otro "realm" (vm): se pasan por JSON para que deepEqual los compare bien.
const plano = (valor) => JSON.parse(JSON.stringify(valor));
const DEFECTO = { letra: 100, mostrarEstado: true, orden: { clave: 'cod', dir: 1 } };

test('A+ y A- recorren los tamaños y se quedan en los extremos', () => {
    assert.equal(F.tamanoVecino(100, 1), 110);
    assert.equal(F.tamanoVecino(100, -1), 90);
    assert.equal(F.tamanoVecino(80, -1), 80);
    assert.equal(F.tamanoVecino(160, 1), 160);
    assert.equal(F.tamanoVecino(999, 1), 110);
});

test('sin nada guardado, o con algo roto, queda el formato por defecto', () => {
    for (const texto of [null, undefined, '', '{roto', '[]', '123', 'null', '"texto"']) {
        assert.deepEqual(plano(F.leer(texto)), DEFECTO, 'entrada: ' + String(texto));
    }
});

test('leer(serializar(x)) conserva letra, columna Estado y orden', () => {
    const formato = { letra: 125, mostrarEstado: false, orden: { clave: 's3', dir: -1 } };
    assert.deepEqual(plano(F.leer(F.serializar(formato))), formato);
});

test('cada dato invalido se descarta sin perder los demas', () => {
    assert.deepEqual(plano(F.leer('{"letra":5000,"mostrarEstado":"no","orden":{"clave":"nom","dir":-1}}')),
        { letra: 100, mostrarEstado: true, orden: { clave: 'nom', dir: -1 } });
    assert.deepEqual(plano(F.leer('{"letra":90,"orden":{"clave":"cod\\"]","dir":1}}')), { ...DEFECTO, letra: 90 });
    assert.deepEqual(plano(F.leer('{"orden":{"clave":"nom","dir":5}}')), DEFECTO);
});

test('no se recuerda el orden por columnas del pedido ni por el sugerido', () => {
    for (const clave of ['p3', 'tp', 'imp', 'g3']) assert.equal(F.esOrdenRecordable({ clave, dir: 1 }), false, clave);
    for (const clave of ['cod', 'nom', 'st', 'et', 's3', 'e12']) assert.equal(F.esOrdenRecordable({ clave, dir: 1 }), true, clave);
});

test('cada modo de la pantalla guarda con su propia clave', () => {
    assert.equal(new Set(['normal', 'popup', 'movimiento'].map(F.claveAlmacen)).size, 3);
    assert.equal(F.claveAlmacen('otro'), F.claveAlmacen('normal'));
    assert.equal(F.claveAlmacen('toString'), F.claveAlmacen('normal'));
});
