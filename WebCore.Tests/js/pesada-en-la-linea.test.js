// Historial de pesadas (2026-12-26): el codigo de la pesada tiene que acompañar a la linea hasta el pedido que se guarda, por
// todos los caminos (POS normal, paso a sin conexion, venta sin conexion y venta sin terminar que se recupera).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const APP = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const Traspaso = require(path.join(APP, 'pos-offline-traspaso.js'));
const Carrito = require(path.join(APP, 'pos-offline-carrito.js'));
const Borrador = require(path.join(APP, 'pos-offline-borrador.js'));

const catalogo = { idConsumidorFinal: 1, factores: { Efectivo: 1 }, productos: [{ id: 10, codigo: 101, nombre: 'Asado', precioKg: 100, pesable: true }] };
const delPos = extra => Object.assign({ codigo: 101, producto: 'Asado', cant: '1.250', precio: '$ 100.00', precioOriginal: '$ 100.00',
    subtotal: '$ 125.00', bonificacion: 0, anulado: false, balanza: true, idPesada: 'abc' }, extra);

test('POS normal -> sin conexion -> pedido, tambien la anulada', () => {
    const r = Traspaso.convertir({ lineas: [delPos(), delPos({ anulado: true, idPesada: 'def' })], idPersona: '1', clientId: 'c' }, catalogo);
    const pedido = Carrito.armarLineasPedido(r.lineas, l => l.precioBase);
    assert.deepEqual(pedido.map(l => [l.idPesada, l.estado]), [['abc', 0], ['def', 1]]);
    assert.deepEqual(Carrito.armarLineasPedido(Carrito.anularTodas(r.lineas), l => l.precioBase).map(l => l.idPesada), ['abc', 'def']);
    assert.deepEqual(Borrador.armarLineas(r.lineas, l => l.precioBase, () => 10).map(l => l.idPesada), ['abc', 'def']);
});

// jQuery que acepta cualquier llamada encadenada; val() devuelve lo que se haya cargado para ese selector.
function jqueryFalso(valores, ajaxes) {
    const $ = selector => {
        const p = new Proxy(function () { }, { get: (_, prop) => {
            if (prop === 'val') return v => v === undefined ? (valores[selector] || '') : p;
            if (prop === 'is' || prop === 'hasClass') return () => false;
            if (prop === 'length') return 0;
            if (prop === 'then') return undefined;
            if (prop === Symbol.toPrimitive) return () => '';
            return () => p;
        } });
        return p;
    };
    $.ajax = o => { ajaxes.push(o); return $(''); };
    return $;
}

function agregar(esDeBalanza) {
    const ajaxes = [], lineas = [];
    const $ = jqueryFalso({ '#inputCantidad': '1.250' }, ajaxes);
    const window = {
        jQuery: $, matchMedia: () => ({ matches: false }), addEventListener() { },
        CarnisysBalanza: { tomarPesada: () => 'abc' },
        POSState: { getLineas: () => lineas, addLinea: l => { lineas.push(l); }, nextIndex: () => 1, getObservaciones: () => '', getListaExpendios: () => [] },
        POSModo: { soloFormaPago: false, instanceId: 'pos-1' }, POSBorrador: { getClientId: () => 'c' }
    };
    window.window = window;
    const caja = vm.createContext({ window, $, jQuery: $, document: { querySelector: () => null, querySelectorAll: () => [], getElementById: () => null, addEventListener() { }, activeElement: null },
        navigator: {}, Swal: { fire: () => ({ then() { } }) }, api: { venta: { finalizar: '/F', modificar: '/M' } }, console, setTimeout, clearTimeout, requestAnimationFrame() { } });
    vm.runInContext(fs.readFileSync(path.join(APP, 'pos-cart.js'), 'utf8'), caja);
    vm.runInContext(fs.readFileSync(path.join(APP, 'forma-pago.js'), 'utf8'), caja);
    const nada = () => { };
    const cart = window.POSCart.create({ POSState: window.POSState, getProductoSeleccionado: () => ({ id: 1, codigo: 101, nombre: 'Asado', precioKg: 100, pesable: true }),
        setProductoSeleccionado: nada, beep: nada, focusCodigo: nada, showWaiting: nada, scrollPantallaMobile: nada, esCantidadDeBalanza: () => esDeBalanza });
    try { cart.addProduct(); } catch (e) { if (!lineas.length) throw e; }   // el dibujo de la tabla no importa aca
    caja.finalizarVenta({ formaPago: 'Efectivo', esPagoMixto: false, efectivo: 0, idPersona: '1', cobroSaldo: null });
    return JSON.parse(ajaxes.find(a => a.url === '/F').data).lineasVenta;
}

test('POS normal: la linea pesada lleva su pesada al pedido; la escrita a mano no', () => {
    const [deBalanza] = agregar(true);
    assert.deepEqual([deBalanza.Balanza, deBalanza.IdPesada], [true, 'abc']);
    const [aMano] = agregar(false);
    assert.deepEqual([aMano.Balanza, aMano.IdPesada], [false, null]);
});
