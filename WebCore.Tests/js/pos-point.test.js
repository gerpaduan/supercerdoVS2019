// Cobro con Mercado Pago Point desde el POS (etapa 3, 2026-12-15): WebCore/wwwroot/Scripts/app/pos-point.js y su enganche
// en forma-pago.js. Lo central: SIN Points habilitados el POS guarda la venta exactamente como antes (mismo pedido).
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const DIR = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app');
const FORMA_PAGO = fs.readFileSync(path.join(DIR, 'forma-pago.js'), 'utf8');
const POS_POINT = fs.readFileSync(path.join(DIR, 'pos-point.js'), 'utf8');

// Campos del pedido de "guardar venta" antes de la etapa 3: no puede cambiar sin Point.
const CAMPOS_PEDIDO = ['idVenta', 'fechaVenta', 'formaPago', 'esPagoMixto', 'efectivo', 'idPersona', 'idSucursalPOS',
    'soloFormaPago', 'Observaciones', 'listaExpendios', 'lineasVenta', 'posInstanceId', 'clientId',
    'confirmarCajaCerrada', 'cobroSaldo'];

// jQuery falso: cualquier llamada devuelve el mismo objeto encadenable; val() vacio, is()/hasClass() falso. Los $.ajax
// quedan anotados (no se manda nada).
function crearJQuery(ajaxes) {
    let encadenable;
    const manejador = {
        get(_, prop) {
            if (prop === 'val') return () => '';
            if (prop === 'is' || prop === 'hasClass') return () => false;
            if (prop === 'length') return 0;
            if (prop === 'then') return undefined;
            if (prop === Symbol.toPrimitive) return () => '';
            return () => encadenable;
        }
    };
    encadenable = new Proxy(function () { }, manejador);
    const $ = function () { return encadenable; };
    $.ajax = function (opciones) { ajaxes.push(opciones); return encadenable; };
    return $;
}

// POS minimo con forma-pago.js cargado (y pos-point.js si se pasa config).
function crearPos(configPoint) {
    const ajaxes = [];
    const $ = crearJQuery(ajaxes);
    const window = {
        POSState: {
            getLineas: () => [{ codigo: 10, cant: '1.5', precio: '823', bonificacion: 0, anulado: false, balanza: false }],
            getObservaciones: () => '',
            getListaExpendios: () => []
        },
        POSModo: { soloFormaPago: false, instanceId: 'pos-1' },
        POSBorrador: { getClientId: () => 'cliente-1' },
        jQuery: $
    };
    const sandbox = {
        window: window,
        $: $,
        jQuery: $,
        document: { querySelector: () => null, activeElement: null },
        api: { venta: { finalizar: '/Ventas/FinalizarVenta', modificar: '/Ventas/ModificarVenta' } },
        Swal: { fire: () => ({ then: () => { } }) },
        console: console,
        setTimeout: setTimeout,
        clearTimeout: clearTimeout
    };
    window.window = window;
    vm.createContext(sandbox);
    vm.runInContext(FORMA_PAGO, sandbox);
    if (configPoint) {
        window.POSPointConfig = configPoint;
        vm.runInContext(POS_POINT, sandbox);
    }
    return { sandbox, window, ajaxes };
}

const pedidoNormal = forma => ({ formaPago: forma, esPagoMixto: false, efectivo: 0, idPersona: '1', cobroSaldo: null });

for (const forma of ['Debito', 'Credito', 'Qr']) {
    test(`sin Points (script no cargado): ${forma} guarda la venta como siempre, mismo pedido`, () => {
        const pos = crearPos(null);
        pos.sandbox.finalizarVenta(pedidoNormal(forma));
        assert.equal(pos.ajaxes.length, 1);
        assert.equal(pos.ajaxes[0].url, '/Ventas/FinalizarVenta');
        const pedido = JSON.parse(pos.ajaxes[0].data);
        assert.deepEqual(Object.keys(pedido).sort(), CAMPOS_PEDIDO.slice().sort());
        assert.equal(pedido.formaPago, forma);
        assert.equal(pedido.clientId, 'cliente-1');
    });

    test(`Points cargados pero ninguno habilitado: ${forma} guarda la venta como siempre`, () => {
        const pos = crearPos({ points: [{ id: 1, alias: 'Caja 1', habilitado: false, motivo: 'necesita reconectarse' }], elegido: null, urls: {} });
        let cobros = 0;
        pos.window.POSPoint.cobrar = () => { cobros++; };
        pos.sandbox.finalizarVenta(pedidoNormal(forma));
        assert.equal(cobros, 0);
        assert.equal(pos.ajaxes.length, 1);
        assert.deepEqual(Object.keys(JSON.parse(pos.ajaxes[0].data)).sort(), CAMPOS_PEDIDO.slice().sort());
    });

    test(`con Point habilitado: ${forma} va al Point y NO guarda la venta`, () => {
        const pos = crearPos({ points: [{ id: 1, alias: 'Caja 1', habilitado: true }], elegido: 1, urls: {} });
        const llamadas = [];
        pos.window.POSPoint.cobrar = (pedido, data, opciones) => llamadas.push({ pedido, opciones });
        pos.sandbox.finalizarVenta(pedidoNormal(forma));
        assert.equal(pos.ajaxes.length, 0);
        assert.equal(llamadas.length, 1);
        assert.equal(llamadas[0].pedido.formaPago, forma);
        for (const f of ['alAprobar', 'liberar', 'rechazo', 'guardarManual']) assert.equal(typeof llamadas[0].opciones[f], 'function');
    });
}

test('con Point habilitado: efectivo y cuenta corriente siguen como siempre', () => {
    for (const forma of ['Efectivo', 'CtaCte', 'Transferencia']) {
        const pos = crearPos({ points: [{ id: 1, habilitado: true }], urls: {} });
        let cobros = 0;
        pos.window.POSPoint.cobrar = () => { cobros++; };
        pos.sandbox.finalizarVenta(pedidoNormal(forma));
        assert.equal(cobros, 0, forma);
        assert.equal(pos.ajaxes.length, 1, forma);
    }
});

test('cobro ingresado a mano: guarda la venta por el camino de siempre con los datos del cobro manual', () => {
    const pos = crearPos({ points: [{ id: 1, habilitado: true }], urls: {} });
    let cobros = 0;
    pos.window.POSPoint.cobrar = () => { cobros++; };
    const pointManual = { idPoint: 1, nroOperacion: '123', idCobroPendiente: 7 };
    pos.sandbox.finalizarVenta(Object.assign(pedidoNormal('Debito'), { pointManual }));
    assert.equal(cobros, 0);
    assert.equal(pos.ajaxes.length, 1);
    assert.deepEqual(JSON.parse(pos.ajaxes[0].data).pointManual, pointManual);
});

// ------------------------------------------------------------------ reglas puras

function puro() {
    const pos = crearPos({ points: [], urls: {} });
    return pos.window.POSPoint._puro;
}

test('aplica: solo venta nueva, pago simple con tarjeta o QR y algun Point habilitado', () => {
    const p = puro();
    const cfg = { points: [{ id: 1, habilitado: true }] };
    const base = { idVenta: 0, formaPago: 'Debito', esPagoMixto: false, soloFormaPago: false, cobroSaldo: null };
    assert.equal(p.aplica(base, cfg), true);
    assert.equal(p.aplica(Object.assign({}, base, { formaPago: 'Qr' }), cfg), true);
    assert.equal(p.aplica(Object.assign({}, base, { formaPago: 'Efectivo' }), cfg), false);
    assert.equal(p.aplica(Object.assign({}, base, { idVenta: 5 }), cfg), false);
    assert.equal(p.aplica(Object.assign({}, base, { esPagoMixto: true }), cfg), false);
    assert.equal(p.aplica(Object.assign({}, base, { soloFormaPago: true }), cfg), false);
    assert.equal(p.aplica(Object.assign({}, base, { cobroSaldo: { formaPago: 'Debito' } }), cfg), false);
    assert.equal(p.aplica(base, { points: [{ id: 1, habilitado: false }] }), false);
    assert.equal(p.aplica(base, null), false);
});

test('accion: que hacer con cada respuesta del servidor', () => {
    const p = puro();
    assert.equal(p.accion({ point: true, ok: true, idCobro: 3, final: true, ventaId: 50 }), 'aprobado');
    // Carrito que ya era una venta (reintento): la respuesta de la venta, sin cobro.
    assert.equal(p.accion({ ok: true, ventaId: 50, yaRegistrada: true }), 'aprobado');
    assert.equal(p.accion({ point: true, ok: true, idCobro: 3, estado: 'en_point' }), 'esperar');
    assert.equal(p.accion({ point: true, ok: true, idCobro: 3, estado: 'aprobada' }), 'esperar');
    assert.equal(p.accion({ point: true, ok: true, idCobro: 3, final: true, volverAFormaPago: true }), 'volver');
    assert.equal(p.accion({ point: true, ok: true, idCobro: 3, final: true, estado: 'revisar' }), 'detenido');
    assert.equal(p.accion({ point: true, ok: false, pointOcupado: true, idCobroOcupado: 2 }), 'ocupado');
    assert.equal(p.accion({ point: true, ok: false, msg: 'Ese Point no está disponible.' }), 'error');
    assert.equal(p.accion(null), 'error');
});

test('rechazo de la venta misma (sin marca point) se distingue de un error del Point', () => {
    const p = puro();
    assert.equal(p.esRechazoDeVenta({ ok: false, cajaCerrada: true }), true);
    assert.equal(p.esRechazoDeVenta({ ok: false, requiereOperador: true, msg: 'x' }), true);
    assert.equal(p.esRechazoDeVenta({ point: true, ok: false, msg: 'Ese Point no está disponible.' }), false);
    assert.equal(p.esRechazoDeVenta({ ok: true, ventaId: 1 }), false);
});

test('formatearMonto en pesos argentinos', () => {
    const p = puro();
    assert.match(p.formatearMonto(1234.5), /^\$ 1\.234,50$/);
});

// ------------------------------------------------------------------ cobros aprobados sin recoger al abrir el POS

// Bug encontrado en la prueba del navegador (2026-12-15): la primera carga del POS es la apertura de caja, sin el modal de
// factura; el aviso salia igual, no abria la factura y marcaba el cobro como recogido (se perdia). Ahora espera al POS.
function crearPosConPendiente() {
    const pos = crearPos({ points: [{ id: 1, habilitado: true }], urls: { sinRecoger: '/Ventas/CobrosPointSinRecoger', recoger: '/Ventas/RecogerCobroPoint' } });
    const timers = [];
    pos.sandbox.setTimeout = fn => { timers.push(fn); return timers.length; };
    const swals = [];
    pos.window.Swal = { fire: opciones => { swals.push(opciones); return { then: fn => fn({ isConfirmed: true }) }; } };
    pos.window.document = { querySelector: () => null };
    pos.ajaxes.length = 0;
    // $.ajax responde enseguida con un cobro pendiente; los POST (recoger) quedan anotados.
    pos.window.jQuery.ajax = opciones => {
        pos.ajaxes.push(opciones);
        const respuesta = { cobros: [{ idCobro: 5, ventaId: 900, idTitular: 8, monto: 1500, clientId: 'otro' }] };
        return { done: fn => { if (opciones.type === 'GET') fn(respuesta); return { fail: () => { } }; }, fail: () => { } };
    };
    return { pos, timers, swals };
}

test('cobro sin recoger: con el POS todavia en la apertura de caja no avisa ni lo marca recogido', () => {
    const { pos, timers, swals } = crearPosConPendiente();
    pos.window.POSPoint._revisarPendientes();
    assert.equal(pos.ajaxes.length, 0);
    assert.equal(swals.length, 0);
    // Reintenta un rato y se rinde (la recarga del POS lo vuelve a revisar).
    for (let i = 0; i < 50 && timers.length; i++) timers.shift()();
    assert.equal(pos.ajaxes.length, 0);
});

test('cobro sin recoger: con el POS listo abre la factura con el titular del Point y lo marca recogido', () => {
    const { pos, timers, swals } = crearPosConPendiente();
    const abiertas = [];
    pos.window.POSPoint._revisarPendientes();
    pos.window.VentasFacturaModal = { abrir: (id, opciones) => abiertas.push({ id, opciones }) };
    timers.shift()();
    assert.equal(swals.length, 1);
    assert.deepEqual(abiertas.map(a => [a.id, a.opciones.idTitular]), [[900, 8]]);
    assert.ok(pos.ajaxes.some(a => a.url === '/Ventas/RecogerCobroPoint'));
});

// ------------------------------------------------------------------ Point que ya no esta en la sucursal (2026-12-16)

test('lista nueva del servidor: saca el Point movido y deja el POS sin Point cuando no queda ninguno', () => {
    const p = puro();
    const cfg = { points: [{ id: 1, habilitado: true }, { id: 2, habilitado: true }], elegido: 1, urls: {} };

    assert.equal(p.actualizarLista(cfg, { ok: false, pos: { points: [{ id: 2, habilitado: true }], elegido: 2 } }), true);
    assert.deepEqual(cfg.points.map(x => x.id), [2]);
    assert.equal(cfg.elegido, 2);

    assert.equal(p.actualizarLista(cfg, { ok: false, pos: { points: [], elegido: null } }), true);
    assert.equal(p.hayHabilitados(cfg), false);
    assert.equal(p.aplica({ formaPago: 'Debito' }, cfg), false);
});

test('respuesta sin lista: la configuracion del POS no cambia', () => {
    const cfg = { points: [{ id: 1, habilitado: true }], elegido: 1, urls: {} };
    assert.equal(puro().actualizarLista(cfg, { ok: false, msg: 'Mercado Pago no responde.' }), false);
    assert.equal(cfg.points.length, 1);
    assert.equal(cfg.elegido, 1);
});

test('aviso "no ves el monto": solo mientras el Point espera el pago', () => {
    const p = puro();
    assert.equal(p.avisarSiNoVeElMonto({ estado: 'creada' }), true);
    assert.equal(p.avisarSiNoVeElMonto({ estado: 'en_point' }), true);
    assert.equal(p.avisarSiNoVeElMonto({ estado: 'en_point', cancelacionPendiente: true }), false);
    assert.equal(p.avisarSiNoVeElMonto({ estado: 'aprobada' }), false);
    assert.equal(p.avisarSiNoVeElMonto(null), false);
});

test('despues de cancelar el cobro que ocupaba el Point: dice lo que paso de verdad', () => {
    const m = puro().mensajeTrasCancelarOcupado;
    assert.match(m({ final: true, ventaId: 77, estado: 'aprobada' }), /ya estaba pagado/);
    assert.match(m({ final: true, estado: 'cancelada' }), /^Cobro anterior cancelado/);
    assert.match(m({ final: true, estado: 'vencida' }), /terminado sin pagarse/);
    assert.match(m({ final: true, estado: 'revisar' }), /para que lo revise el administrador/);
    assert.equal(m({ final: false, estado: 'en_point', cancelacionPendiente: true }), null);
});
