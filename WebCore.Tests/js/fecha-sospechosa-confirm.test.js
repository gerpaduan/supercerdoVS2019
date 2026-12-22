// Tests de wwwroot/Scripts/app/fecha-sospechosa-confirm.js (aviso de fecha a un mes o mas de hoy).
const test = require('node:test');
const assert = require('node:assert');
const { manejar } = require('../../WebCore/wwwroot/Scripts/app/fecha-sospechosa-confirm.js');

const RESPUESTA = { ok: false, requiereConfirmacion: true, tipoConfirmacion: 'fechaSospechosa', fecha: '2025-12-21', mensaje: 'Pusiste…' };

async function responder(resultado) {
    const llamadas = [];
    globalThis.Swal = { fire: () => Promise.resolve(resultado) };
    const manejado = manejar(RESPUESTA, (fecha) => llamadas.push('reenviar ' + fecha), () => llamadas.push('corregir'));
    await new Promise(setImmediate);
    return { manejado, llamadas };
}

test('"Guardar igual" reenvia con la fecha que se confirmo', async () => {
    assert.deepEqual(await responder({ isDenied: true }), { manejado: true, llamadas: ['reenviar 2025-12-21'] });
});

test('"Corregir fecha" y Escape no guardan', async () => {
    assert.deepEqual((await responder({ isConfirmed: true })).llamadas, ['corregir']);
    assert.deepEqual((await responder({ isDismissed: true })).llamadas, ['corregir']);
});

test('no toca otras respuestas (caja cerrada, error, guardado)', () => {
    globalThis.Swal = { fire: () => { throw new Error('no debia abrirse'); } };
    [null, { ok: true }, { ok: false, mensaje: 'x' }, { requiereConfirmacion: true, tipoConfirmacion: 'cajaCerrada' }]
        .forEach((r) => assert.equal(manejar(r, assert.fail, assert.fail), false));
});
