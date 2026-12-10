// Tests de las decisiones de agentes-locales.js (levantar los agentes de balanza/impresion al abrir una pantalla, 2026-12-09).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
// Se carga el script en un contexto sin document: solo quedan las funciones puras en window.CarnisysAgentesLocales.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'agentes-locales.js'), 'utf8');

function cargar() {
    const window = {};
    vm.runInNewContext(SCRIPT, { window, JSON, Object, Math, isFinite, String });
    return window.CarnisysAgentesLocales;
}

const A = cargar();
// Los objetos del script nacen en otro contexto de vm (otro Object.prototype): se comparan como datos planos.
const plano = (x) => JSON.parse(JSON.stringify(x));
const AHORA = 1_800_000_000_000;

function estado(vistos, extra) {
    return Object.assign({ vistos: vistos || {}, descartada: false, ultimoIntento: 0 }, extra || {});
}

test('leerEstado: vacio, roto o con basura devuelve un estado limpio', () => {
    assert.deepEqual(plano(A.leerEstado(null)), estado());
    assert.deepEqual(plano(A.leerEstado('no es json')), estado());
    assert.deepEqual(plano(A.leerEstado('[1,2]').vistos), {});
    const e = A.leerEstado(JSON.stringify({ vistos: { balanza: 5, impresion: 'x', otro: 9 }, descartada: 'si', ultimoIntento: 'ayer' }));
    assert.deepEqual(plano(e), estado({ balanza: 5 }));
});

test('leerEstado: conserva lo valido', () => {
    const e = A.leerEstado(JSON.stringify({ vistos: { balanza: 1, impresion: 2 }, descartada: true, ultimoIntento: 3 }));
    assert.deepEqual(plano(e), { vistos: { balanza: 1, impresion: 2 }, descartada: true, ultimoIntento: 3 });
});

test('marcarVistos anota los que respondieron sin perder los anteriores ni modificar el original', () => {
    const original = estado({ balanza: 1 });
    const nuevo = A.marcarVistos(original, ['impresion'], AHORA);
    assert.deepEqual(plano(nuevo.vistos), { balanza: 1, impresion: AHORA });
    assert.deepEqual(plano(original.vistos), { balanza: 1 });
});

test('PC que ya tuvo la balanza y no responde: se lanza el enlace', () => {
    const d = A.decidir({ estado: estado({ balanza: 1 }), respondieron: [], sugeridaEnSesion: false, ahora: AHORA });
    assert.equal(d.accion, 'lanzar');
    assert.deepEqual(plano(d.faltan), ['balanza']);
});

test('solo falta uno de los dos: se lanza por ese', () => {
    const d = A.decidir({ estado: estado({ balanza: 1, impresion: 1 }), respondieron: ['balanza'], sugeridaEnSesion: false, ahora: AHORA });
    assert.equal(d.accion, 'lanzar');
    assert.deepEqual(plano(d.faltan), ['impresion']);
});

test('dentro de la pausa no se vuelve a lanzar solo: se avisa con el boton (cada intento puede mostrar el aviso de Chrome)', () => {
    const e = estado({ balanza: 1 }, { ultimoIntento: AHORA - A.PAUSA_LANZAR_MS + 1000 });
    assert.equal(A.decidir({ estado: e, respondieron: [], sugeridaEnSesion: false, ahora: AHORA }).accion, 'avisar');
    const vencida = estado({ balanza: 1 }, { ultimoIntento: AHORA - A.PAUSA_LANZAR_MS });
    assert.equal(A.decidir({ estado: vencida, respondieron: [], sugeridaEnSesion: false, ahora: AHORA }).accion, 'lanzar');
});

test('todos los agentes que tuvo responden: nada', () => {
    const d = A.decidir({ estado: estado({ balanza: 1, impresion: 1 }), respondieron: ['balanza', 'impresion'], sugeridaEnSesion: false, ahora: AHORA });
    assert.equal(d.accion, 'nada');
});

test('PC que nunca tuvo agentes: se sugiere preparar, una vez por sesion y hasta que se descarte', () => {
    assert.equal(A.decidir({ estado: estado(), respondieron: [], sugeridaEnSesion: false, ahora: AHORA }).accion, 'sugerir');
    assert.equal(A.decidir({ estado: estado(), respondieron: [], sugeridaEnSesion: true, ahora: AHORA }).accion, 'nada');
    assert.equal(A.decidir({ estado: estado({}, { descartada: true }), respondieron: [], sugeridaEnSesion: false, ahora: AHORA }).accion, 'nada');
});

test('un agente responde por primera vez (instalado antes de esta version): no se sugiere', () => {
    assert.equal(A.decidir({ estado: estado(), respondieron: ['impresion'], sugeridaEnSesion: false, ahora: AHORA }).accion, 'nada');
});

test('descartada no impide levantar un agente que la PC ya tuvo', () => {
    const d = A.decidir({ estado: estado({ impresion: 1 }, { descartada: true }), respondieron: [], sugeridaEnSesion: true, ahora: AHORA });
    assert.equal(d.accion, 'lanzar');
});

test('esWindowsEscritorio: solo Windows de escritorio', () => {
    assert.equal(A.esWindowsEscritorio('Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0 Safari/537.36'), true);
    assert.equal(A.esWindowsEscritorio('Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36'), false);
    assert.equal(A.esWindowsEscritorio('Mozilla/5.0 (Macintosh; Intel Mac OS X 14_0) AppleWebKit/605.1.15 Safari/605.1.15'), false);
    assert.equal(A.esWindowsEscritorio(''), false);
});

test('nombresFaltan arma el texto en el orden de los agentes', () => {
    assert.equal(A.nombresFaltan(['impresion', 'balanza']), 'balanza e impresión');
    assert.equal(A.nombresFaltan(['impresion']), 'impresión');
});

test('debeSondear: se consulta salvo que el resultado no cambie nada', () => {
    assert.equal(A.debeSondear(estado(), false, false), true, 'nunca tuvo y no se sugirio: consultar antes de sugerir');
    assert.equal(A.debeSondear(estado({ balanza: 1 }), true, false), true, 'ya tuvo agentes: consultar para levantarlos');
    assert.equal(A.debeSondear(estado(), true, false), false, 'ya se sugirio en la sesion: no hace falta');
    assert.equal(A.debeSondear(estado({}, { descartada: true }), false, false), false, 'descartada: no hace falta');
    assert.equal(A.debeSondear(estado({}, { descartada: true }), true, true), true, 'POS: siempre');
});

test('textoNoArranco: singular, plural y qué deja de andar', () => {
    assert.match(A.textoNoArranco(['balanza']), /^El agente de balanza .* no está abierto. Sin él no se lee la balanza /);
    assert.match(A.textoNoArranco(['impresion']), /Sin él no se imprimen los tickets/);
    assert.match(A.textoNoArranco(['balanza', 'impresion']), /^Los agentes de balanza e impresión .* no están abiertos. Sin ellos no se lee la balanza ni se imprimen los tickets/);
});
