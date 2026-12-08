// Tests de "login desde el celular" (docs/DECISIONS.md 2026-12-08 «Login desde el celular: huella automatica y ultimo usuario»):
//   WebCore/wwwroot/Scripts/app/login-celular.js decide si el navegador es un celular, avisa al servidor que recuerde el usuario,
//   arma "Cambiar usuario" y pide la huella sola cuando el servidor lo habilita.
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(
    path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'login-celular.js'), 'utf8');

// Equipos tipicos: pointer = puntero principal, fino = hay algun mouse/trackpad, ancho/alto = pantalla en px CSS.
const CELULAR = { pointer: 'coarse', fino: false, ancho: 390, alto: 844 };
const CELULAR_HORIZONTAL = { pointer: 'coarse', fino: false, ancho: 844, alto: 390 };
const TABLET = { pointer: 'coarse', fino: false, ancho: 820, alto: 1180 };
const PC = { pointer: 'fine', fino: true, ancho: 1920, alto: 1080 };
const PC_TACTIL = { pointer: 'coarse', fino: true, ancho: 1366, alto: 768 };

function elemento(props = {}) {
    const escuchas = {};
    return Object.assign({
        hidden: false,
        disabled: false,
        value: '',
        atributos: {},
        enfocado: false,
        getAttribute(nombre) { return Object.prototype.hasOwnProperty.call(this.atributos, nombre) ? this.atributos[nombre] : null; },
        addEventListener(evento, fn) { escuchas[evento] = fn; },
        disparar(evento) { escuchas[evento](); },
        focus() { this.enfocado = true; },
    }, props);
}

// Carga la pagina de login con el equipo y los elementos indicados y dispara DOMContentLoaded.
function cargarLogin({ equipo, huellaAutomatica = null, conRecordado = false, conPasskey = true }) {
    const elementos = { RecordarUsuario: elemento({ value: 'false' }) };
    if (huellaAutomatica !== null)
        elementos.passkeyLogin = elemento({ atributos: { 'data-huella-automatica': huellaAutomatica ? 'true' : 'false' } });
    if (conRecordado) {
        const texto = elemento({ value: 'germán', disabled: true });
        elementos.btnCambiarUsuario = elemento();
        elementos.campoUsuarioRecordado = elemento();
        elementos.campoUsuarioTexto = elemento({ hidden: true, querySelector: () => texto, texto });
        elementos.UsuarioRecordadoValor = elemento({ value: 'germán' });
    }

    let alCargar = null;
    let pedidosDeHuella = 0;
    const sandbox = {
        matchMedia: (consulta) => ({
            matches: consulta === '(pointer: coarse)' ? equipo.pointer === 'coarse'
                : consulta === '(any-pointer: fine)' ? equipo.fino
                    : false,
        }),
        screen: { width: equipo.ancho, height: equipo.alto },
        document: {
            getElementById: (id) => elementos[id] || null,
            addEventListener: (evento, fn) => { if (evento === 'DOMContentLoaded') alCargar = fn; },
        },
    };
    if (conPasskey)
        sandbox.CarniSysPasskey = { ingresarAutomatico: () => { pedidosDeHuella++; return true; } };
    sandbox.window = sandbox;
    vm.createContext(sandbox);
    vm.runInContext(SCRIPT, sandbox);
    alCargar();
    return { elementos, sandbox, pedidosDeHuella: () => pedidosDeHuella };
}

test('esCelular: telefono (vertical u horizontal) si; tablet, PC y PC tactil no', () => {
    for (const [equipo, esperado] of [[CELULAR, true], [CELULAR_HORIZONTAL, true], [TABLET, false], [PC, false], [PC_TACTIL, false]]) {
        const { sandbox } = cargarLogin({ equipo });
        assert.equal(sandbox.LoginCelular.esCelular(sandbox), esperado, JSON.stringify(equipo));
    }
});

test('esCelular: navegador sin matchMedia o sin datos de pantalla -> no es celular (no recuerda nada)', () => {
    const { sandbox } = cargarLogin({ equipo: CELULAR });
    assert.equal(sandbox.LoginCelular.esCelular({}), false);
    assert.equal(sandbox.LoginCelular.esCelular({ matchMedia: sandbox.matchMedia, screen: {} }), false);
});

test('celular: avisa al servidor que recuerde el usuario', () => {
    const { elementos } = cargarLogin({ equipo: CELULAR });
    assert.equal(elementos.RecordarUsuario.value, 'true');
});

test('PC o tablet: no se recuerda el usuario (equipos compartidos)', () => {
    assert.equal(cargarLogin({ equipo: PC }).elementos.RecordarUsuario.value, 'false');
    assert.equal(cargarLogin({ equipo: TABLET }).elementos.RecordarUsuario.value, 'false');
});

test('celular con huella automatica habilitada por el servidor: la pide sola una vez', () => {
    const { pedidosDeHuella } = cargarLogin({ equipo: CELULAR, huellaAutomatica: true });
    assert.equal(pedidosDeHuella(), 1);
});

test('sin huella automatica (cerro sesion a mano, hubo error o nunca uso huella): no la pide', () => {
    assert.equal(cargarLogin({ equipo: CELULAR, huellaAutomatica: false }).pedidosDeHuella(), 0);
    assert.equal(cargarLogin({ equipo: CELULAR, huellaAutomatica: null }).pedidosDeHuella(), 0);
});

test('PC con huella automatica habilitada: no la pide sola (queda el boton)', () => {
    assert.equal(cargarLogin({ equipo: PC, huellaAutomatica: true }).pedidosDeHuella(), 0);
});

test('ambiente sin ingreso con huella (passkey.js no cargado): no rompe', () => {
    const { elementos } = cargarLogin({ equipo: CELULAR, huellaAutomatica: true, conPasskey: false });
    assert.equal(elementos.RecordarUsuario.value, 'true');
});

test('"Cambiar usuario": oculta el recordado, habilita el campo de texto vacio y deja de mandar el recordado', () => {
    const { elementos } = cargarLogin({ equipo: CELULAR, conRecordado: true });
    elementos.btnCambiarUsuario.disparar('click');
    const texto = elementos.campoUsuarioTexto.texto;
    assert.equal(elementos.campoUsuarioRecordado.hidden, true);
    assert.equal(elementos.campoUsuarioTexto.hidden, false);
    assert.equal(elementos.UsuarioRecordadoValor.disabled, true);
    assert.equal(texto.disabled, false);
    assert.equal(texto.value, '');
    assert.equal(texto.enfocado, true);
});
