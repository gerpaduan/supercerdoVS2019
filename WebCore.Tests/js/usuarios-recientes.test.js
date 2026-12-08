// Tests del ranking de últimos usuarios elegidos en la PC (WebCore/wwwroot/Scripts/app/usuarios-recientes.js, 2026-12-08).
// Lo usan la ventana de elegir usuario, eliminar registro y el POS sin conexión. Corren con el runner de Node, sin dependencias:
//   node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const RAIZ = path.join(__dirname, '..', '..', 'WebCore');
const SCRIPT = fs.readFileSync(path.join(RAIZ, 'wwwroot', 'Scripts', 'app', 'usuarios-recientes.js'), 'utf8');
const CLAVE = 'carnisys-seleccion-usuario-recientes';

function memoria(inicial) {
    const datos = Object.assign({}, inicial);
    return { datos, getItem: (k) => (k in datos ? datos[k] : null), setItem: (k, v) => { datos[k] = String(v); } };
}

// localStorage: objeto { getItem, setItem }, null (no disponible) o 'lanza' (el navegador lo bloquea).
function cargar(localStorage) {
    const avisos = [];
    const sandbox = { console: { warn: (...a) => avisos.push(a), error: (...a) => avisos.push(a) } };
    if (localStorage === 'lanza') {
        // Navegador que bloquea el almacenamiento (o cuota llena): cada acceso lanza.
        const lanzar = () => { throw new Error('SecurityError'); };
        sandbox.localStorage = { getItem: lanzar, setItem: lanzar };
    } else if (localStorage) {
        sandbox.localStorage = localStorage;
    }
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    vm.runInContext(SCRIPT, sandbox);
    return { R: sandbox.UsuariosRecientes, avisos };
}

const USUARIOS = [{ id: 1, nombre: 'Ana' }, { id: 2, nombre: 'Bruno' }, { id: 3, nombre: 'Carla' }, { id: 4, nombre: 'Diego' }];
const ids = (lista) => Array.from(lista, (u) => u.id);

test('ordenar: sin recientes deja el orden recibido', () => {
    const { R } = cargar(null);
    assert.deepEqual(ids(R.ordenar(USUARIOS, [])), [1, 2, 3, 4]);
});

test('ordenar: los recientes van primero en su orden y el resto queda como estaba', () => {
    const { R } = cargar(null);
    assert.deepEqual(ids(R.ordenar(USUARIOS, [4, 2])), [4, 2, 1, 3]);
});

test('ordenar: ignora ids que ya no están (usuario dado de baja) y datos basura', () => {
    const { R } = cargar(null);
    assert.deepEqual(ids(R.ordenar(USUARIOS, [99, 'x', -1, null, '3'])), [3, 1, 2, 4]);
});

test('ordenar: acepta ids de usuario como texto y no modifica el array recibido', () => {
    const { R } = cargar(null);
    const conTexto = [{ id: '7' }, { id: '8' }];
    assert.deepEqual(ids(R.ordenar(conTexto, [8])), ['8', '7']);
    const copia = USUARIOS.slice();
    R.ordenar(copia, [4]);
    assert.deepEqual(ids(copia), [1, 2, 3, 4]);
});

test('agregar: el nuevo queda primero, el anterior pasa a segundo y no se duplica', () => {
    const { R } = cargar(null);
    let lista = R.agregar([], 3);
    lista = R.agregar(lista, 1);
    assert.deepEqual(Array.from(lista), [1, 3]);
    lista = R.agregar(lista, 3);
    assert.deepEqual(Array.from(lista), [3, 1]);
});

test('agregar: id como texto, limpia duplicados guardados y corta en 30', () => {
    const { R } = cargar(null);
    const largo = Array.from({ length: 40 }, (_, i) => i + 1);
    const lista = Array.from(R.agregar(largo, '50'));
    assert.equal(lista.length, 30);
    assert.equal(lista[0], 50);
    assert.equal(lista[29], 29);
    assert.deepEqual(Array.from(R.agregar([5, 5, 6, 5], null)), [5, 6]);
});

test('registrar + leer: guarda en localStorage y ordenarConGuardados lo usa', () => {
    const almacen = memoria();
    const { R } = cargar(almacen);
    R.registrar(2);
    R.registrar('4');
    assert.deepEqual(JSON.parse(almacen.datos[CLAVE]), [4, 2]);
    assert.deepEqual(ids(R.ordenarConGuardados(USUARIOS)), [4, 2, 1, 3]);
});

test('registrar: id inválido no toca lo guardado', () => {
    const almacen = memoria({ [CLAVE]: '[3]' });
    const { R } = cargar(almacen);
    R.registrar('');
    R.registrar(undefined);
    assert.equal(almacen.datos[CLAVE], '[3]');
});

test('leer: JSON roto devuelve [] y avisa en consola', () => {
    const { R, avisos } = cargar(memoria({ [CLAVE]: '{no es json' }));
    assert.deepEqual(Array.from(R.leer()), []);
    assert.equal(avisos.length, 1);
});

test('sin localStorage o bloqueado: orden recibido, sin errores', () => {
    const sin = cargar(null).R;
    sin.registrar(1);
    assert.deepEqual(ids(sin.ordenarConGuardados(USUARIOS)), [1, 2, 3, 4]);

    const { R, avisos } = cargar('lanza');
    R.registrar(1);
    assert.deepEqual(ids(R.ordenarConGuardados(USUARIOS)), [1, 2, 3, 4]);
    assert.ok(avisos.length >= 1);
});

// El POS sin conexión solo tiene lo que el service worker guardó: si la página carga usuarios-recientes.js, tiene que estar
// en la lista de sw-pos.js y en la huella de versión de _PosOffline.cshtml (si no, sin internet faltaría el archivo).
test('POS sin conexión: cada script de pos-offline.html está en sw-pos.js y en _PosOffline.cshtml', () => {
    const html = fs.readFileSync(path.join(RAIZ, 'wwwroot', 'pos-offline.html'), 'utf8');
    const sw = fs.readFileSync(path.join(RAIZ, 'wwwroot', 'sw-pos.js'), 'utf8');
    const parcial = fs.readFileSync(path.join(RAIZ, 'Views', 'Shared', '_PosOffline.cshtml'), 'utf8');
    const scripts = Array.from(html.matchAll(/<script src="\.\.\/([^"]+)"/g), (m) => m[1]);
    assert.ok(scripts.includes('Scripts/app/usuarios-recientes.js'));
    scripts.forEach((s) => {
        assert.ok(sw.includes("'" + s + "'"), 'falta en sw-pos.js: ' + s);
        assert.ok(parcial.includes('"/' + s + '"'), 'falta en _PosOffline.cshtml: ' + s);
    });
});
