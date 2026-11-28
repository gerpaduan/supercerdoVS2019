// Identificador de la venta con el resguardo de ventas en curso APAGADO (SQL Server sin PosBorrador:Habilitado):
// WebCore/wwwroot/Scripts/app/pos-borrador.js. Es lo que evita duplicar una venta cuya respuesta se perdio.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');

const FUENTE = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-borrador.js'), 'utf8');

const linea = (codigo, cant, extra) => Object.assign({
    codigo: codigo, cant: cant, precio: '$ 100.00', precioOriginal: '$ 100.00', bonificacion: 0, anulado: false
}, extra || {});

// POS minimo: lineas del carrito, cliente y lo que el script usa al cargarse.
function crearPos(opciones) {
    const pos = { lineas: [], idPersona: '1' };
    const window = {
        POSBorradorConfig: { habilitado: false },
        POSState: { getLineas: () => pos.lineas },
        POSModo: { soloFormaPago: false, instanceId: 'x' },
        crypto: { randomUUID: () => crypto.randomUUID(), getRandomValues: b => crypto.randomFillSync(b) },
        jQuery: selector => ({ val: () => (selector === '#idPersona' ? pos.idPersona : '') })
    };
    Object.assign(window, opciones || {});
    const sandbox = { window: window, setTimeout: setTimeout, clearTimeout: clearTimeout };
    vm.createContext(sandbox);
    vm.runInContext(FUENTE, sandbox);
    // reiniciar() limpia el cartel de estado con jQuery.
    window.jQuery = null;
    pos.borrador = window.POSBorrador;
    return pos;
}

test('sin renglones no hay identificador; con renglones si, y se mantiene en cada reintento', () => {
    const pos = crearPos();
    assert.equal(pos.borrador.getClientId(), null);
    pos.lineas = [linea(101, '1.250')];
    const id = pos.borrador.getClientId();
    assert.match(id, /^[0-9a-f-]{36}$/);
    assert.equal(pos.borrador.getClientId(), id);
});

test('cambiar la forma de pago (precio con recargo) es la misma venta', () => {
    const pos = crearPos();
    pos.lineas = [linea(101, '1.000')];
    const id = pos.borrador.getClientId();
    pos.lineas[0].precio = '$ 110.00';
    pos.lineas[0].formaPagoAplicada = 'Debito';
    assert.equal(pos.borrador.getClientId(), id);
});

test('agregar, anular, bonificar, cambiar cantidad o cliente es otra venta', () => {
    const pos = crearPos();
    pos.lineas = [linea(101, '1.000')];
    const vistos = [pos.borrador.getClientId()];
    const cambios = [
        () => pos.lineas.push(linea(501, '2.000')),
        () => { pos.lineas[1].anulado = true; },
        () => { pos.lineas[0].bonificacion = 10; },
        () => { pos.lineas[0].cant = '3.000'; },
        () => { pos.idPersona = '55'; }
    ];
    cambios.forEach(cambio => { cambio(); vistos.push(pos.borrador.getClientId()); });
    assert.equal(new Set(vistos).size, vistos.length);
});

test('vaciar el carrito olvida el identificador: la venta siguiente igual a la anterior es otra', () => {
    const pos = crearPos();
    pos.lineas = [linea(501, '1.000')];
    const primero = pos.borrador.getClientId();
    pos.lineas = [];
    assert.equal(pos.borrador.getClientId(), null);
    pos.lineas = [linea(501, '1.000')];
    assert.notEqual(pos.borrador.getClientId(), primero);
});

test('despues de cobrar (reiniciar) la venta siguiente lleva otro', () => {
    const pos = crearPos();
    pos.lineas = [linea(501, '1.000')];
    const primero = pos.borrador.getClientId();
    pos.borrador.reiniciar();
    assert.notEqual(pos.borrador.getClientId(), primero);
});

test('al recargar el POS se retoma el identificador del carrito guardado', () => {
    const pos = crearPos();
    pos.lineas = [linea(101, '1.000')];
    pos.borrador.adoptarClientId('11111111-2222-4333-8444-555555555555');
    assert.equal(pos.borrador.getClientId(), '11111111-2222-4333-8444-555555555555');
    pos.lineas.push(linea(501, '1.000'));
    assert.notEqual(pos.borrador.getClientId(), '11111111-2222-4333-8444-555555555555');
});

test('al modificar una venta o cobrar una ya hecha no se manda identificador', () => {
    const edicion = crearPos({ esEdicionVenta: true });
    edicion.lineas = [linea(101, '1.000')];
    assert.equal(edicion.borrador.getClientId(), null);
    const soloCobro = crearPos({ POSModo: { soloFormaPago: true } });
    soloCobro.lineas = [linea(101, '1.000')];
    assert.equal(soloCobro.borrador.getClientId(), null);
});
