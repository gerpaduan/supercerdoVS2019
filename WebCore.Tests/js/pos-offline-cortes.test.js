// Tests de los ratos sin conexion (WebCore/wwwroot/Scripts/app/pos-offline-cortes.js) y de como se informan al servidor
// (contactar, en pos-offline-sync.js), con la base local y el servidor simulados. Lo que se protege: que el tiempo sin
// conexion sea el real (ni la PC apagada ni un parpadeo cuentan), que no se pierda ni se duplique, y que una falla no moleste.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const Cortes = require(path.join(APP, 'pos-offline-cortes.js'));
const Borrador = require(path.join(APP, 'pos-offline-borrador.js'));
const CODIGO_SYNC = fs.readFileSync(path.join(APP, 'pos-offline-sync.js'), 'utf8');

const T0 = new Date(2026, 11, 26, 14, 2, 0).getTime();
const SEG = 1000, MIN = 60000;
const sin = extra => Object.assign({ online: false, causa: 'sininternet', idVendedor: 7, idSucursal: 1 }, extra);
const con = extra => Object.assign({ online: true, causa: null, idVendedor: 7, idSucursal: 1 }, extra);
const abierto = extra => Object.assign({ id: 'c1', desde: T0, hasta: T0, causa: 'sinred', idVendedor: 7, idSucursal: 1, cerrado: false }, extra);

test('al cortarse abre un corte y al renovarlo sigue siendo el mismo', () => {
    const uno = Cortes.siguiente([], sin(), T0, 'c1', 60);
    assert.deepEqual(uno, { guardar: [{ id: 'c1', desde: T0, hasta: T0, causa: 'sininternet', idVendedor: 7, idSucursal: 1, cerrado: false }], quitar: [] });
    const dos = Cortes.siguiente(uno.guardar, sin(), T0 + 15 * SEG, 'c2', 60);
    assert.equal(dos.guardar.length, 1);
    assert.equal(dos.guardar[0].id, 'c1');
    assert.equal(dos.guardar[0].desde, T0);
    assert.equal(dos.guardar[0].hasta, T0 + 15 * SEG);
});

test('al volver la conexion lo cierra con la hora de la vuelta', () => {
    const r = Cortes.siguiente([abierto({ hasta: T0 + 97 * MIN })], con(), T0 + 98 * MIN, 'x', 60);
    assert.deepEqual(r.quitar, []);
    assert.equal(r.guardar[0].cerrado, true);
    assert.equal(r.guardar[0].hasta, T0 + 98 * MIN);
});

test('un corte de menos del minimo no se registra; el justo si', () => {
    assert.deepEqual(Cortes.siguiente([abierto({ hasta: T0 + 50 * SEG })], con(), T0 + 59 * SEG, 'x', 60), { guardar: [], quitar: ['c1'] });
    assert.equal(Cortes.siguiente([abierto({ hasta: T0 + 50 * SEG })], con(), T0 + 60 * SEG, 'x', 60).guardar.length, 1);
});

test('PC apagada en pleno corte: cuenta hasta la ultima renovacion', () => {
    const viejo = abierto({ hasta: T0 + 10 * MIN });
    const alVolverConRed = Cortes.siguiente([viejo], con(), T0 + 300 * MIN, 'x', 60);
    assert.equal(alVolverConRed.guardar[0].hasta, T0 + 10 * MIN);
    assert.equal(alVolverConRed.guardar[0].cerrado, true);
    // Si se prende y sigue sin conexion, empieza otro corte: el rato apagada no se suma.
    const alVolverSinRed = Cortes.siguiente([viejo], sin(), T0 + 300 * MIN, 'c2', 60);
    assert.deepEqual(alVolverSinRed.guardar.map(c => [c.id, c.desde, c.hasta, c.cerrado]),
        [['c1', T0, T0 + 10 * MIN, true], ['c2', T0 + 300 * MIN, T0 + 300 * MIN, false]]);
});

test('reloj de la PC atrasado: cierra el corte sin alargarlo; una diferencia minima entre pestañas no lo parte', () => {
    const r = Cortes.siguiente([abierto({ hasta: T0 + 10 * MIN })], sin(), T0 - 60 * MIN, 'c2', 60);
    assert.equal(r.guardar[0].hasta, T0 + 10 * MIN);
    assert.equal(r.guardar[1].id, 'c2');
    const otraPestana = Cortes.siguiente([abierto({ hasta: T0 + 10 * MIN + 80 })], sin(), T0 + 10 * MIN, 'c2', 60);
    assert.deepEqual(otraPestana.guardar.map(c => [c.id, c.hasta]), [['c1', T0 + 10 * MIN + 80]]);
});

test('el vendedor se completa cuando entra; si cambia empieza otro corte', () => {
    const sinNadie = abierto({ idVendedor: 0, hasta: T0 + 5 * MIN });
    assert.deepEqual(Cortes.siguiente([sinNadie], sin(), T0 + 5 * MIN, 'c2', 60).guardar.map(c => [c.id, c.idVendedor]), [['c1', 7]]);
    // Sale y nadie entro todavia: sigue siendo el del que estaba.
    assert.equal(Cortes.siguiente([abierto({ hasta: T0 + 5 * MIN })], sin({ idVendedor: 0 }), T0 + 5 * MIN, 'c2', 60).guardar[0].idVendedor, 7);
    const cambio = Cortes.siguiente([abierto({ hasta: T0 + 5 * MIN })], sin({ idVendedor: 9 }), T0 + 5 * MIN, 'c2', 60);
    assert.deepEqual(cambio.guardar.map(c => [c.id, c.idVendedor, c.cerrado]), [['c1', 7, true], ['c2', 9, false]]);
});

test('sin sucursal conocida no se anota', () => {
    assert.deepEqual(Cortes.siguiente([], sin({ idSucursal: 0 }), T0, 'c1', 60), { guardar: [], quitar: [] });
});

// Base local simulada, compartida por las "pestañas" de una prueba.
function baseLocal(inicial) {
    const kv = Object.assign({}, inicial && inicial.kv);
    const cortes = new Map(((inicial && inicial.cortes) || []).map(c => [c.id, c]));
    return {
        kv, guardados: cortes, escrituras: 0,
        leer: async k => kv[k], guardar: async (k, v) => { kv[k] = v; }, borrar: async k => { delete kv[k]; },
        cortes: async () => [...cortes.values()],
        guardarCorte: async function (c) { cortes.set(c.id, c); }, quitarCorte: async id => { cortes.delete(id); },
        instalacion: async esPos => (kv.instalacion = { id: (kv.instalacion || {}).id || 'inst-1', usadaEnPos: !!esPos || !!(kv.instalacion || {}).usadaEnPos })
    };
}

test('anotador: con conexion no toca la base; sin conexion renueva cada 15 s; dos pestañas anotan un solo corte', async () => {
    const db = baseLocal();
    let lecturas = 0, reloj = T0, n = 0;
    const contada = Object.assign({}, db, { cortes: () => { lecturas++; return db.cortes(); } });
    const crear = () => Cortes.crearAnotador({ db: contada, datos: () => ({ idVendedor: 7, idSucursal: 1 }), segundosMinimos: () => 60, ahora: () => reloj, nuevoId: () => 'c' + (++n) });
    const a = crear(), b = crear();
    await a.anotar(true, null);
    for (let i = 0; i < 5; i++) await a.anotar(true, null);
    assert.equal(lecturas, 1); // solo la primera, para cerrar lo que hubiera quedado de antes
    reloj += 1000; await a.anotar(false, 'sinred');
    reloj += 2000; await a.anotar(false, 'sinred');
    assert.equal(lecturas, 2); // a los 2 s no se renueva
    await b.anotar(false, 'sinred');
    for (let i = 0; i < 20; i++) { reloj += 15000; await a.anotar(false, 'sinred'); await b.anotar(false, 'sinred'); }
    await a.anotar(true, null); await b.anotar(true, null);
    const quedaron = [...db.guardados.values()];
    assert.equal(quedaron.length, 1);
    assert.equal(quedaron[0].cerrado, true);
    assert.equal(quedaron[0].desde, T0 + 1000);
    assert.equal(quedaron[0].hasta, reloj);
});

test('anotador: si falla la base no rechaza y vuelve a intentar', async () => {
    const db = baseLocal();
    let falla = true;
    const a = Cortes.crearAnotador({ db: Object.assign({}, db, { cortes: () => falla ? Promise.reject(new Error('sin espacio')) : db.cortes() }),
        datos: () => ({ idVendedor: 7, idSucursal: 1 }), ahora: () => T0, nuevoId: () => 'c1' });
    const consola = console.warn; console.warn = () => {};
    await a.anotar(false, 'sinred');
    console.warn = consola;
    falla = false;
    await a.anotar(false, 'sinred');
    assert.equal(db.guardados.size, 1);
});

// ------------------------------------------------------------------ contactar

function servidor(db, responder, estado) {
    const pedidos = [];
    const json = j => ({ ok: true, redirected: false, headers: { get: () => 'application/json' }, json: async () => j });
    const root = {
        console: { warn() {} }, PosOfflineBorrador: Borrador, PosOfflineCortes: Cortes, PosOfflineRed: { base: () => '/' }, PosOfflineDb: db,
        fetch: async (url, opciones) => {
            if (url.includes('EstadoPosOffline')) return json(estado || { ok: true, token: 't', sucursal: { id: 1 } });
            const cuerpo = JSON.parse(opciones.body);
            pedidos.push({ url, cuerpo, token: opciones.headers.RequestVerificationToken });
            return json(responder(cuerpo));
        }
    };
    root.window = root;
    vm.runInNewContext(CODIGO_SYNC, root);
    return { contactar: o => root.PosOfflineSync.contactar(Object.assign({ config: { minutosContacto: 5 }, esPos: true, idVendedor: 7, login: 'L1' }, o)), pedidos };
}
const guarda = cuerpo => ({ ok: true, cortes: cuerpo.cortes.map(c => c.idCorte) });

test('informa la instalacion y los cortes terminados de la sucursal; se borran solo los confirmados', async () => {
    const ahora = Date.now();
    const db = baseLocal({ cortes: [
        abierto({ id: 'listo', desde: ahora - 60 * MIN, hasta: ahora - 5 * MIN, cerrado: true }),
        abierto({ id: 'sigue', desde: ahora - MIN, hasta: ahora }),
        abierto({ id: 'otra', desde: ahora - 60 * MIN, hasta: ahora - 5 * MIN, cerrado: true, idSucursal: 2 }),
        abierto({ id: 'viejo', desde: ahora - 30 * 24 * 60 * MIN, hasta: ahora - 29 * 24 * 60 * MIN, cerrado: true, idSucursal: 2 })
    ] });
    const s = servidor(db, guarda);
    assert.equal(await s.contactar(), true);
    assert.equal(s.pedidos.length, 1);
    assert.equal(s.pedidos[0].url, '/Ventas/ContactoPosOffline');
    assert.equal(s.pedidos[0].token, 't');
    const cuerpo = s.pedidos[0].cuerpo;
    assert.equal(cuerpo.installId, 'inst-1');
    assert.equal(cuerpo.usadaEnPos, true);
    assert.deepEqual(cuerpo.cortes, [{ idCorte: 'listo', idVendedor: 7, idSucursal: 1, desde: Borrador.horaLocalIso(ahora - 60 * MIN), hasta: Borrador.horaLocalIso(ahora - 5 * MIN), causa: 'sinred' }]);
    assert.deepEqual([...db.guardados.keys()].sort(), ['otra', 'sigue']);
});

test('no vuelve a informar hasta que toca: por tiempo, por otro inicio de sesion o por un corte nuevo', async () => {
    const db = baseLocal();
    const s = servidor(db, guarda);
    assert.equal(await s.contactar(), true);
    assert.equal(await s.contactar(), false);
    assert.equal(await s.contactar({ login: undefined }), false); // la pagina sin conexion no compara el inicio de sesion
    assert.equal(await s.contactar({ login: 'L2' }), true);
    db.kv.contacto.fecha -= 5 * MIN;
    assert.equal(await s.contactar({ login: 'L2' }), true);
    await db.guardarCorte(abierto({ id: 'nuevo', desde: Date.now() - 2 * MIN, hasta: Date.now() + 1, cerrado: true }));
    assert.equal(await s.contactar({ login: 'L2' }), true);
    assert.equal(s.pedidos.length, 4);
});

test('si el servidor falla, no hay sesion o la funcion no rige: no se pierde nada ni se rechaza', async () => {
    const corte = abierto({ id: 'listo', cerrado: true });
    const falla = baseLocal({ cortes: [corte] });
    assert.equal(await servidor(falla, () => ({ ok: false })).contactar(), false);
    assert.equal(falla.guardados.size, 1);
    assert.equal(falla.kv.contacto, undefined);

    const sinSesion = baseLocal({ cortes: [corte] });
    const s = servidor(sinSesion, guarda, { sinSesion: true });
    assert.equal(await s.contactar(), false);
    assert.equal(s.pedidos.length, 0);

    // SQL Server o sin las tablas: minutosContacto = 0 (o una configuracion guardada de antes, sin ese dato).
    const apagada = baseLocal();
    const a = servidor(apagada, guarda);
    assert.equal(await a.contactar({ config: { minutosContacto: 0 } }), false);
    assert.equal(await a.contactar({ config: {} }), false);
    assert.equal(a.pedidos.length, 0);
    assert.equal(apagada.kv.instalacion, undefined);

    const rota = Object.assign(baseLocal(), { leer: () => Promise.reject(new Error('base cerrada')) });
    assert.equal(await servidor(rota, guarda).contactar(), false);
});

test('la pagina sin conexion y el service worker cargan el archivo de cortes', () => {
    const raiz = path.join(APP, '..', '..');
    assert.match(fs.readFileSync(path.join(raiz, 'sw-pos.js'), 'utf8'), /Scripts\/app\/pos-offline-cortes\.js/);
    const html = fs.readFileSync(path.join(raiz, 'pos-offline.html'), 'utf8');
    const cortes = html.indexOf('app/pos-offline-cortes.js"></script>'), app = html.indexOf('app/pos-offline-app.js"></script>');
    assert.ok(cortes > 0 && cortes < app);
});
