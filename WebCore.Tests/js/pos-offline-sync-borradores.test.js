// Tests de la subida de ventas sin conexion no terminadas (WebCore/wwwroot/Scripts/app/pos-offline-sync.js, subirBorradores)
// con la base local y el servidor simulados. Lo que se protege: nunca frenan la subida de las ventas ni se pierden.
// Corren con el runner de Node:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const Borrador = require(path.join(APP, 'pos-offline-borrador.js'));
const CODIGO_SYNC = fs.readFileSync(path.join(APP, 'pos-offline-sync.js'), 'utf8');

const borrador = (id, extra) => Object.assign({
    clientId: id, idSucursal: 1, idVendedor: 7, orden: 1, ultimaSenal: Date.now(), cerrado: true,
    pedido: { clientId: id, payload: { lineas: [{ codigo: 3 }], eventosPc: [] } }
}, extra);
const venta = id => ({ clientId: id, tipo: 'venta', estado: 'pendiente', orden: 1, idSucursal: 1, fechaTexto: 'hoy', pedido: { formaPago: 'Efectivo' } });

// responder(cuerpo) = respuesta del servidor para cada borrador; puede lanzar (corte de red).
function preparar({ borradores, cola = [], carrito = null, responder }) {
    const kv = { carrito };
    const guardados = new Map(borradores.map(b => [b.clientId, b]));
    const ventas = new Map(cola.map(v => [v.clientId, v]));
    const pedidos = [];
    const json = j => ({ ok: true, redirected: false, headers: { get: () => 'application/json' }, json: async () => j });
    const root = {
        console: { warn() {} }, crypto: { randomUUID: () => 'nuevo-codigo' },
        localStorage: { getItem: () => null, removeItem() {} },
        PosOfflineBorrador: Borrador,
        PosOfflineRed: { base: () => '/' },
        PosOfflineDb: {
            leer: async k => kv[k], guardar: async (k, v) => { kv[k] = v; }, borrar: async k => { kv[k] = null; },
            borradores: async () => [...guardados.values()], leerBorrador: async id => guardados.get(id),
            guardarBorrador: async b => { guardados.set(b.clientId, b); }, quitarBorrador: async id => { guardados.delete(id); },
            cola: async () => [...ventas.values()], quitarItem: async id => { ventas.delete(id); }, actualizarItem: async () => {}
        },
        fetch: async (url, opciones) => {
            if (url.includes('EstadoPosOffline')) return json({ ok: true, token: 't', sucursal: { id: 1 } });
            const cuerpo = JSON.parse(opciones.body);
            pedidos.push({ accion: url.replace('/Ventas/', ''), id: cuerpo.clientId });
            return json(url.includes('SincronizarBorradorOffline') ? responder(cuerpo) : { ok: true });
        }
    };
    root.window = root;
    vm.runInNewContext(CODIGO_SYNC, root);
    return { subir: o => root.PosOfflineSync.subirCola(o || {}), kv, guardados, ventas, pedidos };
}

for (const [caso, responder] of [
    ['el servidor da error', () => ({ ok: false, msg: 'x' })],
    ['responde el login (sin JSON util)', () => null],
    ['se corta la red', () => { throw new Error('red'); }]
]) {
    test('si falla una venta sin terminar porque ' + caso + ', las ventas se suben igual y el borrador se conserva', async () => {
        const t = preparar({ borradores: [borrador('a')], cola: [venta('v1')], carrito: { idBorrador: 'a' }, responder });
        const r = await t.subir();
        assert.equal(r.subidas, 1);
        assert.equal(t.ventas.size, 0);
        assert.ok(t.guardados.has('a'));
        assert.ok(t.kv.carrito);
    });
}

test('subida correcta: va antes que las ventas y se quitan el borrador y el carrito de la PC', async () => {
    const t = preparar({ borradores: [borrador('a')], cola: [venta('v1')], carrito: { idBorrador: 'a' }, responder: () => ({ ok: true }) });
    const r = await t.subir();
    assert.deepEqual(t.pedidos.map(p => p.accion), ['SincronizarBorradorOffline', 'SincronizarVentaOffline']);
    assert.equal(r.borradoresSubidos, 1);
    assert.equal(t.guardados.size, 0);
    assert.equal(t.kv.carrito, null);
});

test('la venta que se esta armando no se sube ni se borra', async () => {
    const t = preparar({ borradores: [borrador('a')], carrito: { idBorrador: 'a' }, responder: () => ({ ok: true }) });
    await t.subir({ borradorVivo: 'a' });
    assert.equal(t.pedidos.length, 0);
    assert.ok(t.guardados.has('a') && t.kv.carrito);
});

test('SQL Server (deshabilitado): se quita el borrador pero el carrito queda en la PC y no se cuenta', async () => {
    const t = preparar({ borradores: [borrador('a')], carrito: { idBorrador: 'a' }, responder: () => ({ ok: true, deshabilitado: true }) });
    const r = await t.subir();
    assert.equal(r.borradoresSubidos, 0);
    assert.equal(t.guardados.size, 0);
    assert.ok(t.kv.carrito);
});

test('ya vendida en el servidor y sin cambios: se quita sin anunciarla', async () => {
    const t = preparar({ borradores: [borrador('a')], responder: () => ({ ok: true, cerrado: true }) });
    const r = await t.subir();
    assert.equal(r.borradoresSubidos, 0);
    assert.equal(t.guardados.size, 0);
});

test('traida del POS normal, ya vendida y con cambios: se sube con otro codigo para no perder lo agregado', async () => {
    const t = preparar({
        borradores: [borrador('a', { traspasoCambiado: true })], carrito: { idBorrador: 'a' },
        responder: c => (c.clientId === 'a' ? { ok: true, cerrado: true } : { ok: true })
    });
    const r = await t.subir();
    assert.deepEqual(t.pedidos.map(p => p.id), ['a', 'nuevo-codigo']);
    assert.equal(r.borradoresSubidos, 1);
    assert.equal(t.guardados.size, 0);
    assert.equal(t.kv.carrito, null);
});
