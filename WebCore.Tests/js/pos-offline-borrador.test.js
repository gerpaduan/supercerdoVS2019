// Pruebas del borrador de venta sin conexion (WebCore/wwwroot/Scripts/app/pos-offline-borrador.js). Corren con:
//   node --test WebCore.Tests/js
// Cubren lo que decide si una venta abandonada queda registrada: cuando se puede subir, que lleve las lineas anuladas y la
// bitacora, el tope de tamano y el texto del aviso al reabrir.
const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Borrador = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-borrador.js'));

const lineaDe = (codigo, cantKg, precioBase, extra) => Object.assign({ codigo, nombre: 'Prod ' + codigo, cantKg, precioBase, origenPrecio: 'catalogo', balanza: false }, extra || {});
const ms = (anio, mes, dia, h, m, s) => new Date(anio, mes - 1, dia, h, m, s).getTime();

test('horaLocalIso devuelve la hora local de la PC sin zona', () => {
    assert.equal(Borrador.horaLocalIso(ms(2026, 12, 25, 9, 5, 7)), '2026-12-25T09:05:07');
});

test('agregarEvento no modifica la lista recibida y conserva solo los ultimos MAX_EVENTOS', () => {
    const base = [];
    const una = Borrador.agregarEvento(base, 'agregado', 'Asado 1.5', ms(2026, 12, 25, 10, 0, 0));
    assert.equal(base.length, 0);
    assert.deepEqual(una, [{ t: '2026-12-25T10:00:00', tipo: 'agregado', detalle: 'Asado 1.5' }]);
    let lista = [];
    for (let i = 0; i < Borrador.MAX_EVENTOS + 20; i++) lista = Borrador.agregarEvento(lista, 'agregado', 'n' + i, ms(2026, 12, 25, 10, 0, 0));
    assert.equal(lista.length, Borrador.MAX_EVENTOS);
    assert.equal(lista[lista.length - 1].detalle, 'n' + (Borrador.MAX_EVENTOS + 19));
});

test('armarLineas conserva las anuladas y usa el formato del POS normal', () => {
    const carrito = [lineaDe(10, 1.5, 100), lineaDe(11, 2, 50, { anulado: true, balanza: true }), null];
    const lineas = Borrador.armarLineas(carrito, l => l.precioBase * 1.1, codigo => codigo * 100);
    assert.equal(lineas.length, 2);
    assert.equal(lineas[0].cant, '1.500');
    assert.equal(lineas[0].precio, '$ 110.00');
    assert.equal(lineas[0].subtotal, '$ 165.00');
    assert.equal(lineas[0].idCorte, 1000);
    assert.equal(lineas[0].anulado, false);
    assert.equal(lineas[1].anulado, true);
    assert.equal(lineas[1].balanza, true);
    assert.equal(lineas[1].index, 1);
});

test('armarPayload marca el origen y lleva las horas de la PC y la bitacora', () => {
    const payload = Borrador.armarPayload({
        lineas: Borrador.armarLineas([lineaDe(10, 1, 100)], l => l.precioBase, () => 0),
        idSucursal: 3, idVendedor: 7, idPersona: 1, observaciones: 'Para Juan',
        inicioMs: ms(2026, 12, 25, 14, 0, 0), ultimaSenalMs: ms(2026, 12, 25, 14, 5, 30),
        eventos: Borrador.agregarEvento([], 'agregado', 'Prod 10 1', ms(2026, 12, 25, 14, 0, 5))
    });
    assert.equal(payload.origen, 'sinconexion');
    assert.equal(payload.inicioPc, '2026-12-25T14:00:00');
    assert.equal(payload.ultimaSenalPc, '2026-12-25T14:05:30');
    assert.equal(payload.idSucursalPOS, 3);
    assert.equal(payload.idUsuarioPOS, 7);
    assert.equal(payload.observaciones, 'Para Juan');
    assert.equal(payload.eventosPc.length, 1);
    assert.equal(payload.lineas.length, 1);
});

test('armarPayload recorta eventos viejos si no entra en el tope, pero nunca las lineas', () => {
    const lineas = Borrador.armarLineas([lineaDe(10, 1, 100), lineaDe(11, 2, 100)], l => l.precioBase, () => 0);
    const eventos = [];
    for (let i = 0; i < Borrador.MAX_EVENTOS; i++) eventos.push({ t: '2026-12-25T10:00:00', tipo: 'agregado', detalle: 'x'.repeat(160) + i });
    // Tope bajo a proposito para forzar el recorte: se prueba con una observacion enorme que ocupa casi todo el espacio.
    const payload = Borrador.armarPayload({
        lineas, idSucursal: 1, idVendedor: 1, observaciones: 'o'.repeat(Borrador.MAX_BYTES - 3000),
        inicioMs: 0, ultimaSenalMs: 0, eventos
    });
    assert.ok(JSON.stringify(payload).length <= Borrador.MAX_BYTES);
    assert.ok(payload.eventosPc.length < eventos.length);
    assert.equal(payload.eventosOmitidos, eventos.length - payload.eventosPc.length);
    assert.equal(payload.lineas.length, 2);
    // Se descartan los mas viejos: el ultimo evento sigue.
    assert.equal(payload.eventosPc[payload.eventosPc.length - 1].detalle, eventos[eventos.length - 1].detalle);
});

test('puedeSubir: el carrito vivo de la pagina nunca se sube', () => {
    const ahora = ms(2026, 12, 25, 15, 0, 0);
    const item = { clientId: 'a', cerrado: true, ultimaSenal: ahora - 600000 };
    assert.equal(Borrador.puedeSubir(item, ahora, 'a'), false);
    assert.equal(Borrador.puedeSubir(item, ahora, 'otro'), true);
});

test('puedeSubir: cerrado se sube ya; abierto solo cuando deja de haber senal', () => {
    const ahora = ms(2026, 12, 25, 15, 0, 0);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: true, ultimaSenal: ahora }, ahora, ''), true);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: false, ultimaSenal: ahora - 30000 }, ahora, ''), false);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: false, ultimaSenal: ahora - Borrador.SEGUNDOS_SIN_SENAL * 1000 }, ahora, ''), true);
});

test('puedeSubir: un borrador rechazado por el servidor no se reintenta', () => {
    const ahora = ms(2026, 12, 25, 15, 0, 0);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: true, rechazada: 'motivo', ultimaSenal: 0 }, ahora, ''), false);
    assert.equal(Borrador.puedeSubir(null, ahora, ''), false);
});

test('textoVentaSinTerminar usa la hora de inicio y el singular/plural', () => {
    assert.equal(Borrador.textoVentaSinTerminar(ms(2026, 12, 25, 9, 4, 0), 1, '$ 1.000,00'), 'Hay una venta sin terminar de las 09:04 (1 producto, $ 1.000,00).');
    assert.equal(Borrador.textoVentaSinTerminar(ms(2026, 12, 25, 14, 32, 0), 3, '$ 4.500,00'), 'Hay una venta sin terminar de las 14:32 (3 productos, $ 4.500,00).');
});

test('cierre de la pagina: queda marcado, se anota con su hora y habilita la subida', () => {
    const datos = {};
    const almacen = { setItem: (k, v) => { datos[k] = v; }, getItem: k => (k in datos ? datos[k] : null), removeItem: k => { delete datos[k]; } };
    const cierre = ms(2026, 12, 25, 15, 0, 0);
    const item = { clientId: 'a', cerrado: false, ultimaSenal: cierre, pedido: { payload: { eventosPc: [], lineas: [] } } };

    assert.equal(Borrador.leerCierre(almacen, 'a'), 0);
    assert.equal(Borrador.conCierre(item, 0), item);
    Borrador.marcarCierre(almacen, 'a', cierre);
    const cerrado = Borrador.conCierre(item, Borrador.leerCierre(almacen, 'a'));
    assert.equal(Borrador.puedeSubir(cerrado, cierre + 1000, ''), true);
    assert.deepEqual(cerrado.pedido.payload.eventosPc, [{ t: '2026-12-25T15:00:00', tipo: 'cierre', detalle: '' }]);
    // No toca el borrador guardado, y al borrar la marca no queda nada.
    assert.equal(item.cerrado, false);
    assert.equal(item.pedido.payload.eventosPc.length, 0);
    Borrador.borrarCierre(almacen, 'a');
    assert.equal(Borrador.leerCierre(almacen, 'a'), 0);
});

test('marca de cierre: con el almacenamiento bloqueado avisa y no rompe', () => {
    const bloqueado = { setItem: () => { throw new Error('x'); }, getItem: () => { throw new Error('x'); }, removeItem: () => { throw new Error('x'); } };
    assert.doesNotThrow(() => { Borrador.marcarCierre(bloqueado, 'a', 1); Borrador.borrarCierre(bloqueado, 'a'); });
    assert.equal(Borrador.leerCierre(bloqueado, 'a'), 0);
});

test('puedeSubir: una señal del futuro (reloj que estaba adelantado) no la deja trabada', () => {
    const ahora = ms(2026, 12, 25, 15, 0, 0);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: false, ultimaSenal: ahora + 3600000 }, ahora, ''), true);
    assert.equal(Borrador.puedeSubir({ clientId: 'a', cerrado: false, ultimaSenal: ahora + 5000 }, ahora, ''), false);
});
