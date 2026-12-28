// Tests de la pantalla "Solicitud enviada" del login (docs/DECISIONS.md 2026-12-28): espera-autorizacion.js pregunta cada 5 segundos si
//   el administrador ya resolvio el pedido y, cuando lo resolvio, recarga la pagina.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(
    path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'espera-autorizacion.js'), 'utf8');

const respuesta = (estado) => ({ ok: true, json: () => Promise.resolve({ estado }) });

// Carga la pantalla con las respuestas del servidor en orden. avanzar() dispara el temporizador pendiente.
function cargar(respuestas, { conAviso = true } = {}) {
    const escuchas = {};
    const aviso = { textContent: '', getAttribute: (n) => (n === 'data-estado-url' ? '/Login/EstadoAutorizacionDispositivo' : null) };
    const registro = { consultas: [], recargas: 0, avisos: 0, pendiente: null, demora: null };
    const document = {
        hidden: false,
        getElementById: (id) => (conAviso && id === 'esperaAutorizacion' ? aviso : null),
        addEventListener: (evento, fn) => { escuchas[evento] = fn; },
    };
    const sandbox = {
        document,
        console: { warn: () => { registro.avisos++; } },
        setTimeout: (fn, ms) => { registro.pendiente = fn; registro.demora = ms; return 1; },
        clearTimeout: () => { registro.pendiente = null; },
        fetch: (url) => {
            registro.consultas.push(url);
            const siguiente = respuestas.shift();
            return siguiente instanceof Error ? Promise.reject(siguiente) : Promise.resolve(siguiente);
        },
        location: { reload: () => { registro.recargas++; } },
    };
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    vm.runInContext(SCRIPT, sandbox);
    escuchas.DOMContentLoaded();

    const asentar = () => new Promise((listo) => setImmediate(listo));
    return {
        aviso, document, registro, asentar,
        avanzar: () => { const fn = registro.pendiente; registro.pendiente = null; fn(); return asentar(); },
        cambiarVisibilidad: (oculta) => { document.hidden = oculta; escuchas.visibilitychange(); return asentar(); },
    };
}

test('sigue preguntando mientras este pendiente y recarga una sola vez cuando se resuelve', async () => {
    const p = cargar([respuesta('pendiente'), respuesta('pendiente'), respuesta('resuelta')]);
    assert.equal(p.registro.demora, 5000);
    assert.equal(p.registro.consultas.length, 0);
    assert.match(p.aviso.textContent, /te avisamos acá/);

    await p.avanzar();
    await p.avanzar();
    assert.equal(p.registro.recargas, 0);
    await p.avanzar();

    assert.equal(p.registro.consultas.length, 3);
    assert.equal(p.registro.consultas[0], '/Login/EstadoAutorizacionDispositivo');
    assert.equal(p.registro.recargas, 1);
    assert.equal(p.registro.pendiente, null);
});

test('pedido vencido: deja de preguntar, no recarga (caeria en el login con un error) y lo explica', async () => {
    const p = cargar([respuesta('vencida')]);
    await p.avanzar();

    assert.equal(p.registro.recargas, 0);
    assert.equal(p.registro.pendiente, null);
    assert.match(p.aviso.textContent, /tu solicitud sigue en pie/);
    await p.cambiarVisibilidad(false);
    assert.equal(p.registro.consultas.length, 1);
});

test('sin conexion o error del servidor: vuelve a probar', async () => {
    const p = cargar([new Error('sin red'), { ok: false, status: 502 }, respuesta('resuelta')]);
    await p.avanzar();
    await p.avanzar();
    assert.equal(p.registro.avisos, 2);
    assert.equal(p.registro.recargas, 0);
    await p.avanzar();
    assert.equal(p.registro.recargas, 1);
});

test('al volver a la pestaña consulta en el momento; al ocultarla no', async () => {
    const p = cargar([respuesta('resuelta')]);
    await p.cambiarVisibilidad(true);
    assert.equal(p.registro.consultas.length, 0);
    await p.cambiarVisibilidad(false);
    assert.equal(p.registro.recargas, 1);
});

test('no consulta dos veces a la vez', async () => {
    const p = cargar([respuesta('pendiente'), respuesta('pendiente')]);
    const fn = p.registro.pendiente;
    fn();
    fn();
    assert.equal(p.registro.consultas.length, 1);
    await p.asentar();
});

test('sin el aviso en la pagina no hace nada', () => {
    const p = cargar([], { conAviso: false });
    assert.equal(p.registro.pendiente, null);
});
