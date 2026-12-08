// Tests del orden "últimos elegidos primero" en Eliminar registro (WebCore/wwwroot/Scripts/app/eliminar-registro.js, 2026-12-08):
// con la cuenta de producción, la lista «Elegí tu nombre…» pone primero a los últimos elegidos en la PC (usuarios-recientes.js) y,
// al eliminar con éxito, quien puso su clave pasa a ser el último. Con un usuario propio no hay lista ni se guarda nada.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const SCRIPT = fs.readFileSync(path.join(APP, 'eliminar-registro.js'), 'utf8');
const RECIENTES = fs.readFileSync(path.join(APP, 'usuarios-recientes.js'), 'utf8');
const CLAVE = 'carnisys-seleccion-usuario-recientes';

function memoria(inicial) {
    const datos = Object.assign({}, inicial);
    return { datos, getItem: (k) => (k in datos ? datos[k] : null), setItem: (k, v) => { datos[k] = String(v); } };
}

// jQuery falso: guarda los handlers por evento+selector, el HTML que se agrega al <body> y devuelve valores fijos en .val().
// respuestaEliminar: lo que contesta el POST de eliminar.
function crearSandbox(cfg, almacen, valores, respuestaEliminar) {
    const handlers = {};
    const agregados = [];
    function envolver(selector) {
        let texto = '';
        const obj = new Proxy(function () {}, {
            get(_, nombre) {
                if (nombre === 'on') return (evento, sel, fn) => {
                    if (typeof sel === 'function') { fn = sel; sel = ''; }
                    evento.split(' ').forEach((e) => { handlers[e + '|' + sel] = fn; });
                    return obj;
                };
                if (nombre === 'append') return (html) => { if (selector === 'body') agregados.push(html); return obj; };
                if (nombre === 'val') return (v) => (v === undefined ? (valores[selector] !== undefined ? valores[selector] : '') : obj);
                if (nombre === 'text') return (t) => { if (t === undefined) return texto; texto = String(t); return obj; };
                if (nombre === 'html') return (h) => (h === undefined ? texto.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;') : obj);
                if (nombre === 'prop') return (k, v) => (v === undefined ? false : obj);
                if (nombre === 'length') return 0;
                return () => obj;
            },
        });
        return obj;
    }
    const jq = (selector) => envolver(typeof selector === 'string' ? selector : '(objeto)');
    jq.getJSON = () => ({ done(cb) { cb({ ok: true, idRegistro: 5, tipo: 'Pesaje', fecha: '08/12/2026', sucursal: 'Centro', cantLineas: 0, totalKgTexto: '0', lineas: [], bloqueos: [], avisos: [] }); return { fail() {} }; } });
    jq.ajax = () => ({ done(cb) { cb(respuestaEliminar); return { fail() {} }; } });
    const sandbox = {
        jQuery: jq,
        document: { getElementById: (id) => (id === 'eliminarRegistroConfig' ? { getAttribute: () => JSON.stringify(cfg), closest: () => null } : null) },
        addEventListener: () => {},
        Swal: { fire: () => ({ then() {} }) },
        console: { warn() {}, error() {} },
        setInterval, clearInterval,
        localStorage: almacen,
    };
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    vm.runInContext(RECIENTES, sandbox);
    vm.runInContext(SCRIPT, sandbox);
    return { handlers, agregados };
}

const USUARIOS = [{ id: 1, nombre: 'Ana' }, { id: 2, nombre: 'Bruno' }, { id: 3, nombre: 'Carla' }];
const CFG_PRODUCCION = { esCuentaProduccion: true, usuarios: USUARIOS, sustantivo: 'movimiento', idRegistro: 5, urlEliminar: '/x', urlPrevisualizar: '/p' };

function opcionesDelSelect(html) {
    return Array.from(html.matchAll(/<option value="(\d+)">/g), (m) => Number(m[1]));
}

test('cuenta de producción: la lista de usuarios pone primero a los últimos elegidos en la PC', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([3, 2]) });
    const { handlers, agregados } = crearSandbox(CFG_PRODUCCION, almacen, {}, { ok: true });
    handlers['click.eliminarRegistro|#btnEliminarRegistro'].call({});
    assert.deepEqual(opcionesDelSelect(agregados[0]), [3, 2, 1]);
});

test('cuenta de producción: eliminar con éxito anota a quien puso la clave como el último elegido', () => {
    const almacen = memoria({ [CLAVE]: JSON.stringify([3]) });
    const { handlers } = crearSandbox(CFG_PRODUCCION, almacen, { '#erUsuario': '2' }, { ok: true, redirectUrl: '/Movimientos' });
    handlers['click.eliminarRegistro|#btnEliminarRegistro'].call({});
    handlers['click|#erConfirmar']();
    assert.deepEqual(JSON.parse(almacen.datos[CLAVE]), [2, 3]);
});

test('cuenta de producción: si el servidor rechaza la clave no se guarda nada', () => {
    const almacen = memoria();
    const { handlers } = crearSandbox(CFG_PRODUCCION, almacen, { '#erUsuario': '2' }, { ok: false, mensaje: 'Usuario o contraseña incorrectos.' });
    handlers['click.eliminarRegistro|#btnEliminarRegistro'].call({});
    handlers['click|#erConfirmar']();
    assert.equal(almacen.datos[CLAVE], undefined);
});

test('usuario propio (no producción): no hay lista y no se guarda nada', () => {
    const almacen = memoria();
    const cfg = { esCuentaProduccion: false, idUsuarioSesion: 9, nombreUsuarioSesion: 'Yo', sustantivo: 'movimiento', idRegistro: 5, urlEliminar: '/x', urlPrevisualizar: '/p' };
    const { handlers, agregados } = crearSandbox(cfg, almacen, {}, { ok: true });
    handlers['click.eliminarRegistro|#btnEliminarRegistro'].call({});
    assert.deepEqual(opcionesDelSelect(agregados[0]), []);
    handlers['click|#erConfirmar']();
    assert.equal(almacen.datos[CLAVE], undefined);
});
