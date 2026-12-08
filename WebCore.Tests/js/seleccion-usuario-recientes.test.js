// Tests del orden "últimos elegidos primero" en el modal de selección de usuario (WebCore/wwwroot/Scripts/app/seleccion-usuario.js,
// 2026-12-08): en la PC, los últimos usuarios que confirmaron aparecen arriba de la lista (el más reciente primero) y el resto sigue
// en el orden del servidor. La lógica pura y el guardado están en usuarios-recientes.js (sus tests: usuarios-recientes.test.js); acá
// se prueba que el modal la use: al abrir, al confirmar sin clave y al confirmar con la clave validada por el servidor.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const SCRIPT = fs.readFileSync(path.join(APP, 'seleccion-usuario.js'), 'utf8');
const RECIENTES = fs.readFileSync(path.join(APP, 'usuarios-recientes.js'), 'utf8');
const CLAVE = 'carnisys-seleccion-usuario-recientes';

// Sandbox con un jQuery falso que registra lo que renderLista agrega a la lista (data-id en orden) y un localStorage en memoria.
// localStorage: objeto { getItem, setItem } o null (sin localStorage disponible).
// opciones.sinModulo: no carga usuarios-recientes.js (página a la que le falta). opciones.respuestaAjax: lo que "contesta el servidor"
// al validar la clave (por defecto no contesta).
function crearSandbox(localStorage, opciones) {
    opciones = opciones || {};
    const renderizados = [];
    const items = []; // wrappers de los botones de la lista, para simular un doble clic
    const handlers = {};
    function envolver(clave) {
        let attrs = {};
        const obj = new Proxy(function () {}, {
            get(_, nombre) {
                if (nombre === 'attr') return (k, v) => { if (v === undefined) return attrs[k]; attrs[k] = v; return obj; };
                if (nombre === 'append') return (hijo) => { if (clave === '#listaSeleccionUsuario' && hijo && hijo.__esFalso) { renderizados.push(hijo.__attrs['data-id']); items.push(hijo); } return obj; };
                if (nombre === '__esFalso') return true;
                if (nombre === '__attrs') return attrs;
                if (nombre === 'empty') return () => { if (clave === '#listaSeleccionUsuario') { renderizados.length = 0; items.length = 0; } return obj; };
                if (nombre === 'on') return (evento, selector, fn) => { handlers[evento + '|' + selector] = fn; return obj; };
                if (nombre === 'modal') return () => obj;
                if (nombre === 'data') return () => obj;
                return () => obj;
            },
        });
        return obj;
    }
    // $(this) dentro de un handler: si ya es un wrapper falso se devuelve el mismo (conserva sus attrs).
    const jq = (selector) => (selector && selector.__esFalso) ? selector : envolver(typeof selector === 'string' ? selector : '(documento)');
    jq.extend = Object.assign;
    jq.ajax = (o) => { if (opciones.respuestaAjax && o.success) o.success(opciones.respuestaAjax); };
    const avisos = [];
    const errores = [];
    const sandbox = {
        jQuery: jq,
        document: { addEventListener: () => {} },
        console: { warn: (...args) => avisos.push(args), error: (...args) => errores.push(args) },
        setTimeout, clearTimeout, setInterval, clearInterval,
        Promise,
    };
    if (localStorage) sandbox.localStorage = localStorage;
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    if (!opciones.sinModulo) vm.runInContext(RECIENTES, sandbox);
    vm.runInContext(SCRIPT, sandbox);
    return { sandbox, renderizados, avisos, errores, items, handlers };
}

function memoria(inicial) {
    const datos = Object.assign({}, inicial);
    return { datos, getItem: (k) => (k in datos ? datos[k] : null), setItem: (k, v) => { datos[k] = String(v); } };
}

const USUARIOS = [
    { id: 1, nombre: 'Ana' },
    { id: 2, nombre: 'Bruno' },
    { id: 3, nombre: 'Carla' },
    { id: 4, nombre: 'Diego' },
];


test('abrir: muestra arriba a los últimos guardados en esta PC', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([3, 4]) });
    const { sandbox, renderizados } = crearSandbox(almacen);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS });
    assert.deepEqual(renderizados, [3, 4, 1, 2]);
});

test('abrir: con localStorage roto (JSON inválido) usa el orden del servidor y avisa en consola', () => {
    const almacen = memoria({ [CLAVE]: '{no es json' });
    const { sandbox, renderizados, avisos } = crearSandbox(almacen);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS });
    assert.deepEqual(renderizados, [1, 2, 3, 4]);
    assert.equal(avisos.length, 1);
});

test('abrir: sin localStorage disponible usa el orden del servidor', () => {
    const { sandbox, renderizados } = crearSandbox(null);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS });
    assert.deepEqual(renderizados, [1, 2, 3, 4]);
});

test('elegir con doble clic (sin clave) guarda al usuario y la próxima apertura lo muestra primero', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([2]) });
    const { sandbox, renderizados, items, handlers } = crearSandbox(almacen);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: false });
    assert.deepEqual(renderizados, [2, 1, 3, 4]);

    const carla = items.find((it) => it.__attrs['data-id'] === 3);
    handlers['dblclick.seleccionUsuario|.seleccion-usuario-item'].call(carla);
    assert.deepEqual(JSON.parse(almacen.datos[CLAVE]), [3, 2]);

    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: false });
    assert.deepEqual(renderizados, [3, 2, 1, 4]);
});

test('con clave: mientras el servidor no la valida, no se guarda', () => {
    const almacen = memoria();
    const { sandbox, items, handlers } = crearSandbox(almacen);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: true, validarUrl: '/x' });
    const diego = items.find((it) => it.__attrs['data-id'] === 4);
    handlers['dblclick.seleccionUsuario|.seleccion-usuario-item'].call(diego);
    assert.equal(almacen.datos[CLAVE], undefined);
});

test('con clave incorrecta (el servidor contesta ok:false) no se guarda', () => {
    const almacen = memoria();
    const { sandbox, items, handlers } = crearSandbox(almacen, { respuestaAjax: { ok: false, msg: 'Usuario o contraseña incorrectos.' } });
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: true, validarUrl: '/x' });
    handlers['dblclick.seleccionUsuario|.seleccion-usuario-item'].call(items.find((it) => it.__attrs['data-id'] === 4));
    assert.equal(almacen.datos[CLAVE], undefined);
});

test('con clave validada por el servidor (POS / autorizaciones) se guarda y sube al primer lugar', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([1]) });
    const { sandbox, renderizados, items, handlers } = crearSandbox(almacen, { respuestaAjax: { ok: true, nombre: 'Diego' } });
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: true, validarUrl: '/x' });
    handlers['dblclick.seleccionUsuario|.seleccion-usuario-item'].call(items.find((it) => it.__attrs['data-id'] === 4));
    assert.deepEqual(JSON.parse(almacen.datos[CLAVE]), [4, 1]);
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS, requierePassword: true, validarUrl: '/x' });
    assert.deepEqual(renderizados, [4, 1, 2, 3]);
});

test('si la página no cargó usuarios-recientes.js: orden del servidor y error en consola (no se rompe el modal)', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([3]) });
    const { sandbox, renderizados, errores } = crearSandbox(almacen, { sinModulo: true });
    sandbox.SeleccionUsuario.abrir({ usuarios: USUARIOS });
    assert.deepEqual(renderizados, [1, 2, 3, 4]);
    assert.equal(errores.length, 1);
});
