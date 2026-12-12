// Tests del modal de clave / autorizacion de otro usuario al guardar sin permiso (autorizacion-registro.js, 2026-12-12).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
// Sin jQuery ni DOM: SeleccionUsuario se reemplaza por uno falso que responde lo que cada prueba indica.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'autorizacion-registro.js'), 'utf8');

const CONFIG = { urlClave: '/clave', urlAutorizar: '/autorizar', urlRevocar: '/revocar', edicion: null };

// respuestas: por cada apertura del selector, el usuario que "valida" su clave (null = cancela).
function cargar(respuestas, extra) {
    const aperturas = [];
    const revocados = [];
    const escuchas = {};
    const window = {
        AutorizacionRegistroConfig: Object.assign({}, CONFIG, extra || {}),
        setTimeout,
        addEventListener: (evento, fn) => { escuchas[evento] = fn; },
        SeleccionUsuario: {
            abrir: (opciones) => {
                aperturas.push(opciones);
                const usuario = respuestas[aperturas.length - 1];
                if (!usuario) {
                    Promise.resolve().then(() => opciones.alCancelar());
                    return new Promise(() => { });
                }
                return Promise.resolve(usuario);
            }
        }
    };
    const navigator = { sendBeacon: (url, datos) => { revocados.push([url, datos.toString()]); return true; } };
    vm.runInNewContext(SCRIPT, { window, navigator, Promise, URLSearchParams, String });
    return { api: window.AutorizacionRegistro, aperturas, revocados, salir: () => escuchas.pagehide(), window };
}

const RECHAZO_CLAVE = {
    ok: false, requiereAutorizacion: true, paso: 'clave', modulo: 'Elaborados', accion: 'Alta', idRegistro: 0,
    operador: { id: 7, nombre: 'ANA' }, usuarios: []
};
const RECHAZO_AUTORIZANTE = {
    ok: false, requiereAutorizacion: true, paso: 'autorizante', modulo: 'Stock', accion: 'Modificacion', idRegistro: 42,
    aviso: 'ANA no tiene permiso', usuarios: [{ id: 9, nombre: 'BETO' }]
};

test('ofreceAutorizacion: solo con el pedido explicito del servidor', () => {
    const { api } = cargar([]);
    assert.equal(api.ofreceAutorizacion(RECHAZO_CLAVE), true);
    assert.equal(api.ofreceAutorizacion(RECHAZO_AUTORIZANTE), true);
    assert.equal(api.ofreceAutorizacion({ ok: false, mensaje: 'No tiene permisos.' }), false);
    assert.equal(api.ofreceAutorizacion({ requiereAutorizacion: true, paso: 'otro' }), false);
    assert.equal(api.ofreceAutorizacion(null), false);
});

test('la clave de la persona alcanza: un solo paso y se puede reintentar', async () => {
    const { api, aperturas } = cargar([{ id: 7, nombre: 'ANA', respuesta: { ok: true, alcanza: true } }]);
    assert.equal(await api.resolver(RECHAZO_CLAVE), true);
    assert.equal(aperturas.length, 1);
    assert.equal(aperturas[0].validarUrl, '/clave');
    assert.equal(aperturas[0].usuarios[0].id, 7);
});

test('la clave no alcanza: se pide otro usuario con el aviso del servidor', async () => {
    const { api, aperturas } = cargar([
        { id: 7, nombre: 'ANA', respuesta: { ok: true, alcanza: false, aviso: 'No alcanza', usuarios: [{ id: 9, nombre: 'BETO' }] } },
        { id: 9, nombre: 'BETO', respuesta: { ok: true } }
    ]);
    assert.equal(await api.resolver(RECHAZO_CLAVE), true);
    assert.equal(aperturas.length, 2);
    assert.equal(aperturas[1].validarUrl, '/autorizar');
    assert.equal(aperturas[1].aviso, 'No alcanza');
    assert.equal(aperturas[1].usuarios[0].id, 9);
    assert.equal(aperturas[1].datosExtra.modulo, 'Elaborados');
});

test('cancelar no reintenta ni deja nada para revocar', async () => {
    const { api, revocados, salir } = cargar([null]);
    assert.equal(await api.resolver(RECHAZO_AUTORIZANTE), false);
    salir();
    assert.equal(revocados.length, 0);
    assert.equal(api.enCurso(), false);
});

test('lo autorizado y no guardado se revoca al salir de la pantalla', async () => {
    const { api, revocados, salir } = cargar([{ id: 9, nombre: 'BETO' }]);
    await api.resolver(RECHAZO_AUTORIZANTE);
    salir();
    salir();
    assert.equal(revocados.length, 1);
    assert.equal(revocados[0][0], '/revocar');
    assert.equal(revocados[0][1], 'modulo=Stock&idRegistro=42');
});

test('el envio del formulario no cuenta como abandono', async () => {
    const { api, revocados, salir } = cargar([{ id: 9, nombre: 'BETO' }]);
    await api.resolver(RECHAZO_AUTORIZANTE);
    api.enviando();
    salir();
    assert.equal(revocados.length, 0);
});

test('antesDeModificar: sin pendiente habilita directo; con pendiente solo si se autoriza', async () => {
    const libre = cargar([]);
    let habilitado = 0;
    libre.api.antesDeModificar(() => { habilitado++; });
    assert.equal(habilitado, 1);

    const cancelado = cargar([null], { edicion: RECHAZO_AUTORIZANTE });
    cancelado.api.antesDeModificar(() => { habilitado++; });
    await new Promise((listo) => setTimeout(listo, 10));
    assert.equal(habilitado, 1);
    assert.notEqual(cancelado.window.AutorizacionRegistroConfig.edicion, null);

    const autorizado = cargar([{ id: 9, nombre: 'BETO' }], { edicion: RECHAZO_AUTORIZANTE });
    autorizado.api.antesDeModificar(() => { habilitado++; });
    await new Promise((listo) => setTimeout(listo, 10));
    assert.equal(habilitado, 2);
    assert.equal(autorizado.window.AutorizacionRegistroConfig.edicion, null);
});
