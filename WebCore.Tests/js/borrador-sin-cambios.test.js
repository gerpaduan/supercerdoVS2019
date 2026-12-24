// Borrador en servidor (WebCore/wwwroot/Scripts/app/borrador-generico.js): mirar un registro guardado no tiene que crear un borrador,
// porque al salir la campana avisaria "Quedo sin guardar" (caso real en Stock, 2026-12-24).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');

const FUENTE = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'borrador-generico.js'), 'utf8');
const LATIDO_SEGUNDOS = 0.02;
const esperar = ms => new Promise(r => setTimeout(r, ms));

// Pantalla minima con un registro de 2 lineas. `hayCambios` undefined = pantalla que no usa el gancho.
function abrir(t, hayCambios) {
    const pantalla = { cambios: false, llamadas: [], alSalir: null };
    const intervalos = [];
    // jQuery de mentira: cualquier metodo devuelve el mismo objeto, y val() un texto vacio.
    const nodo = new Proxy(function () { }, {
        get: (_, prop) => (prop === 'length' ? 0 : prop === 'val' ? () => '' : () => nodo),
        apply: () => nodo
    });
    const window = {
        jQuery: nodo,
        crypto: { getRandomValues: b => crypto.randomFillSync(b) },
        addEventListener: (evento, fn) => { if (evento === 'pagehide') pantalla.alSalir = fn; }
    };
    const sandbox = {
        window, document: { querySelector: () => null }, jQuery: nodo, $: nodo, console, Promise, setTimeout, clearTimeout,
        setInterval: (fn, ms) => { const id = setInterval(fn, ms); intervalos.push(id); return id; }, clearInterval,
        fetch: (url, opciones) => {
            pantalla.llamadas.push({ url, cuerpo: JSON.parse(opciones.body) });
            return Promise.resolve({ json: () => Promise.resolve({ ok: true }) });
        }
    };
    vm.createContext(sandbox);
    vm.runInContext(FUENTE, sandbox);
    const cfg = {
        modulo: 'STOCK', habilitado: true, latidoSegundos: LATIDO_SEGUNDOS, urls: { guardar: '/guardar', evento: '/evento' },
        obtenerSnapshot: () => ({ lineas: [1, 2] }), obtenerCantLineas: () => 2
    };
    if (hayCambios) cfg.hayCambios = () => pantalla.cambios;
    pantalla.borrador = window.BorradorGenerico.crear(cfg);
    t.after(() => intervalos.forEach(clearInterval));
    return pantalla;
}

test('sin cambios no se guarda nada: ni al abrir, ni con el latido, ni al salir', async t => {
    const p = abrir(t, true);
    p.borrador.programarGuardado();
    await esperar(100);
    p.alSalir();
    assert.deepEqual(p.llamadas, []);
});

test('un cambio que no llamo a programarGuardado igual lo resguarda el latido', async t => {
    const p = abrir(t, true);
    p.cambios = true;
    await esperar(100);
    assert.equal(p.llamadas[0].url, '/guardar');
    assert.equal(p.llamadas[0].cuerpo.soloLatido, false);
});

test('con el borrador ya creado se sigue resguardando aunque se vuelva a los valores originales, y salir avisa', async t => {
    const p = abrir(t, true);
    p.cambios = true;
    p.borrador.programarGuardado();
    await esperar(50);
    p.cambios = false;
    const antes = p.llamadas.length;
    await esperar(100);
    assert.ok(p.llamadas.length > antes);
    p.alSalir();
    assert.equal(p.llamadas.at(-1).url, '/evento');
});

test('registro guardado y pantalla soltada: el latido y la salida no crean otro borrador', async t => {
    const p = abrir(t, true);
    p.cambios = true;
    p.borrador.programarGuardado();
    await esperar(50);
    p.borrador.marcarFinalizado(5);
    p.borrador.soltar();
    const antes = p.llamadas.length;
    await esperar(100);
    p.alSalir();
    assert.equal(p.llamadas.length, antes);
});

test('una pantalla que no usa el gancho se comporta como siempre', async t => {
    const p = abrir(t, false);
    p.borrador.programarGuardado();
    await esperar(50);
    assert.equal(p.llamadas[0].url, '/guardar');
});

// ---- vigilarCambios: la regla que usan Compras, Stock, Movimientos y Elaborados para contestar `hayCambios` ----
function vigia(registroGuardado) {
    const window = { jQuery: null };
    vm.runInNewContext(FUENTE, { window });
    const p = { enLectura: true, contenido: { obs: 'a', kilos: 10 } };
    p.v = window.BorradorGenerico.vigilarCambios({
        registroGuardado: () => registroGuardado, enLectura: () => p.enLectura, contenido: () => p.contenido
    });
    return p;
}

test('una carga nueva siempre se resguarda', () => {
    assert.equal(vigia(false).v.hayCambios(), true);
});

test('registro guardado: ni mirarlo ni tocar Modificar cuenta como cambio, y corregirlo si', () => {
    const p = vigia(true);
    assert.equal(p.v.hayCambios(), false, 'mientras la pantalla se arma');
    p.v.fotografiar();
    p.contenido.kilos = 11;   // la pantalla acomodo un valor sola mientras se miraba
    assert.equal(p.v.hayCambios(), false);
    p.v.fotografiar();
    p.enLectura = false;
    assert.equal(p.v.hayCambios(), false);
    p.contenido.obs = 'b';
    assert.equal(p.v.hayCambios(), true);
});

test('lo recuperado se resguarda aunque nadie lo toque, hasta que se guarda', () => {
    const p = vigia(true);
    p.v.fotografiar();
    p.v.marcarRecuperado();
    p.enLectura = false;
    p.v.fotografiar();
    assert.equal(p.v.hayCambios(), true);
    p.v.marcarGuardado();
    assert.equal(p.v.hayCambios(), false);
});
