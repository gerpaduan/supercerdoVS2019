// Subida del historial de pesadas (WebCore/wwwroot/Scripts/app/balanza-pesadas.js) con el agente y el servidor simulados. Lo que
// se protege: que una pesada solo se confirme al agente cuando el servidor la guardo, y que nunca moleste al cajero.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'balanza-pesadas.js'), 'utf8');
const OPCIONES = { url: '/Ventas/RegistrarPesadas', empresa: '9' };

function entorno({ pendientes = [], servidor, guardaPesadas = true, locks } = {}) {
    const e = { pendientes: pendientes.slice(), pedidos: [], avisos: 0 };
    const json = (cuerpo, status = 200, redirected = false) => ({ ok: status < 300, status, redirected, json: async () => cuerpo });
    const window = {
        document: { currentScript: null, querySelector: () => ({ value: 'TOKEN' }) },
        navigator: { locks },
        AbortController, setTimeout, clearTimeout, setInterval: () => 0,
        console: { warn: () => { e.avisos++; } },
        CarnisysBalanza: { guardaPesadas: () => guardaPesadas, urlAgente: () => 'http://agente' },
        fetch: async (url, o) => {
            const cuerpo = o.body ? JSON.parse(o.body) : null;
            e.pedidos.push({ url, cuerpo, token: o.headers && o.headers.RequestVerificationToken });
            if (url.startsWith('http://agente/pesadas/entregadas')) {
                const antes = e.pendientes.length;
                e.pendientes = e.pendientes.filter(p => !cuerpo.ids.includes(p.id));
                return json({ ok: true, marcadas: antes - e.pendientes.length });
            }
            if (url.startsWith('http://agente/pesadas')) return json({ ok: true, instalacion: 'I', equipo: 'CAJA1', ahora: 'A', pesadas: e.pendientes.slice(0, 200) });
            return servidor ? servidor(cuerpo, json) : json({ ok: true, ids: cuerpo.pesadas.map(p => p.id) });
        }
    };
    vm.runInNewContext(SCRIPT, { window, Promise, JSON, Error, encodeURIComponent, Number });
    e.subir = () => window.BalanzaPesadas.subir(OPCIONES);
    e.alServidor = () => e.pedidos.filter(p => p.url === OPCIONES.url);
    return e;
}
const pesadas = n => Array.from({ length: n }, (_, i) => ({ id: 'p' + i }));

test('sube lo pendiente tal cual lo dio el agente y lo confirma', async () => {
    const e = entorno({ pendientes: pesadas(2) });
    await e.subir();
    assert.deepEqual(e.alServidor()[0], { url: OPCIONES.url, token: 'TOKEN', cuerpo: { instalacion: 'I', equipo: 'CAJA1', ahora: 'A', pesadas: pesadas(2) } });
    assert.equal(e.pendientes.length, 0);
    assert.ok(e.pedidos[0].url.endsWith('/pesadas?empresa=9'));
});

test('mas de una tanda: sigue hasta vaciar', async () => {
    const e = entorno({ pendientes: pesadas(450) });
    await e.subir();
    assert.equal(e.pendientes.length, 0);
    assert.deepEqual(e.alServidor().map(p => p.cuerpo.pesadas.length), [200, 200, 50]);
});

test('sin pendientes no molesta al servidor', async () => {
    const e = entorno();
    await e.subir();
    assert.equal(e.alServidor().length, 0);
});

for (const [caso, servidor] of Object.entries({
    'el servidor falla': (c, json) => json({ ok: false }, 500),
    'el servidor las rechaza': (c, json) => json({ ok: false, deshabilitado: true }),
    'se vencio la sesion': (c, json) => json({}, 200, true),
    'no hay conexion': () => { throw new TypeError('Failed to fetch'); }
})) {
    test(caso + ': no se confirman y la vuelta siguiente reintenta', async () => {
        const e = entorno({ pendientes: pesadas(1), servidor });
        await e.subir();
        await e.subir();
        assert.equal(e.pendientes.length, 1);
        assert.equal(e.pedidos.filter(p => p.url.includes('entregadas')).length, 0);
        assert.equal(e.alServidor().length, 2);
    });
}

test('si el servidor guarda solo algunas, solo esas se confirman', async () => {
    const e = entorno({ pendientes: pesadas(3), servidor: (c, json) => json({ ok: true, ids: ['p1'] }) });
    await e.subir();
    assert.deepEqual(e.pendientes.map(p => p.id), ['p0', 'p2']);
});

test('agente viejo: no le pide nada', async () => {
    const e = entorno({ pendientes: pesadas(1), guardaPesadas: false });
    await e.subir();
    assert.equal(e.pedidos.length, 0);
});

test('otra pestaña esta subiendo: esta no hace nada', async () => {
    const e = entorno({ pendientes: pesadas(1), locks: { request: async (n, o, fn) => fn(null) } });
    await e.subir();
    assert.equal(e.pedidos.length, 0);
    const libre = entorno({ pendientes: pesadas(1), locks: { request: async (n, o, fn) => fn({}) } });
    await libre.subir();
    assert.equal(libre.pendientes.length, 0);
});
