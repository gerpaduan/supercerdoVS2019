// Tests del alta de usuarios (docs/DECISIONS.md 2026-12-30): usuarios-asistente.js crea el usuario al terminar el paso 1 y recien
//   despues muestra los permisos. No debe crearlo dos veces ni avanzar si el servidor lo rechazo.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(
    path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'usuarios-asistente.js'), 'utf8');

// Nodo minimo de pagina: recuerda sus clases, sus escuchas y los nodos que se le piden por selector.
function crearNodo(atributos = {}) {
    const clases = new Set();
    const hijos = {};
    const escuchas = {};
    return {
        value: '', textContent: '', innerHTML: '', disabled: false, style: {}, lastChild: { textContent: '' }, firstChild: null,
        classList: {
            add: (c) => clases.add(c), remove: (c) => clases.delete(c), contains: (c) => clases.has(c),
            toggle: (c, poner) => { if (poner === undefined ? !clases.has(c) : poner) clases.add(c); else clases.delete(c); },
        },
        getAttribute: (n) => (n in atributos ? atributos[n] : null),
        setAttribute: (n, v) => { atributos[n] = v; },
        querySelector: (s) => hijos[s] || (hijos[s] = crearNodo()),
        querySelectorAll: () => [],
        addEventListener: (evento, fn) => { escuchas[evento] = fn; },
        closest: () => null,
        disparar: (evento, datos) => escuchas[evento](datos),
    };
}

function cargarAlta(respuestas, tipo = 'empleado') {
    const nodos = {
        usrApp: crearNodo({ 'data-modo': 'alta', 'data-paso-inicial': '1', 'data-url-crear': '/crear', 'data-url-validar': '/validar', 'data-url-listado': '/listado' }),
        formAsistente: crearNodo(),
        asistenteDatos: crearNodo(),
    };
    nodos.asistenteDatos.textContent = JSON.stringify({ modulos: [], perfiles: [], usuarios: [] });
    const formulario = nodos.formAsistente;
    formulario.querySelector('input[name="TipoUsuario"]:checked').value = tipo;
    formulario.querySelector('input[name="Id"]').value = '0';
    formulario.querySelector('[name="Clave"]').value = 'Clave-de-prueba-1';

    const pedidos = [];
    const direcciones = [];
    const sandbox = {
        document: { getElementById: (id) => nodos[id] || (nodos[id] = crearNodo()), addEventListener: () => {} },
        FormData: class {},
        fetch: (url) => { pedidos.push(url); return Promise.resolve({ ok: true, json: () => Promise.resolve(respuestas.shift()) }); },
        location: { href: '/Usuarios/Asistente' },
        history: { replaceState: (a, b, url) => direcciones.push(url) },
        addEventListener: () => {}, scrollTo: () => {}, setTimeout: () => 0, clearTimeout: () => {}, console,
    };
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    vm.runInContext(SCRIPT, sandbox);

    return {
        pedidos, direcciones, nodos, sandbox,
        idGuardado: () => formulario.querySelector('input[name="Id"]').value,
        clave: () => formulario.querySelector('[name="Clave"]').value,
        enPaso1: () => nodos.usrAtras.style.visibility === 'hidden',
        siguiente: () => nodos.usrSiguiente.disparar('click', {}),
        atras: () => nodos.usrAtras.disparar('click', {}),
        asentar: () => new Promise((listo) => setImmediate(listo)),
    };
}

const CREADO = { ok: true, id: 41, terminado: false, urlFicha: '/Usuarios/Asistente/41' };

test('al terminar el paso 1 se crea el usuario y recien despues se pasa a los permisos', async () => {
    const alta = cargarAlta([CREADO]);
    assert.equal(alta.nodos.usrSiguienteTxt.textContent, 'Crear usuario y seguir');
    assert.ok(alta.nodos.usrCreado.classList.contains('d-none'));

    alta.siguiente();
    assert.ok(alta.enPaso1(), 'no avanza antes de que el servidor confirme');
    await alta.asentar();

    assert.deepEqual(alta.pedidos, ['/crear']);
    assert.equal(alta.idGuardado(), 41);
    assert.equal(alta.enPaso1(), false);
    assert.equal(alta.nodos.usrCreado.classList.contains('d-none'), false);
    assert.equal(alta.nodos.usrCancelar.textContent, 'Dar permisos después');
    assert.equal(alta.clave(), '', 'la clave ya quedo guardada: no se vuelve a mandar');
    assert.deepEqual(alta.direcciones, ['/Usuarios/Asistente/41'], 'recargar la pagina abre su ficha');
});

test('un doble clic no lo crea dos veces', async () => {
    const alta = cargarAlta([CREADO]);
    alta.siguiente();
    alta.siguiente();
    await alta.asentar();
    assert.deepEqual(alta.pedidos, ['/crear']);
});

test('volver al paso 1 y seguir no crea otro: solo valida los datos', async () => {
    const alta = cargarAlta([CREADO, { ok: true }]);
    alta.siguiente();
    await alta.asentar();
    alta.atras();
    assert.equal(alta.nodos.usrSiguienteTxt.textContent, 'Siguiente');
    alta.siguiente();
    await alta.asentar();
    assert.deepEqual(alta.pedidos, ['/crear', '/validar']);
    assert.equal(alta.enPaso1(), false);
});

test('si el servidor lo rechaza, queda en el paso 1 y se puede reintentar', async () => {
    const alta = cargarAlta([{ ok: false, errores: { Usuario: 'Ya existe un usuario con ese nombre.' } }, CREADO]);
    alta.siguiente();
    await alta.asentar();

    assert.ok(alta.enPaso1());
    assert.equal(alta.idGuardado(), '0');
    assert.equal(alta.clave(), 'Clave-de-prueba-1');
    assert.equal(alta.nodos.usrSiguiente.disabled, false);

    alta.siguiente();
    await alta.asentar();
    assert.equal(alta.idGuardado(), 41);
});

test('un administrador termina en el paso 1: se crea y vuelve al listado', async () => {
    const alta = cargarAlta([{ ok: true, id: 41, terminado: true, urlFicha: '/Usuarios/Asistente/41' }], 'admin');
    assert.equal(alta.nodos.usrSiguienteTxt.textContent, 'Crear usuario');
    alta.siguiente();
    await alta.asentar();
    assert.equal(alta.sandbox.location.href, '/listado');
});
