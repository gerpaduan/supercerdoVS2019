// Tests del selector de hora de los filtros en celular (WebCore/wwwroot/Scripts/app/hora-celular.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');

const web = path.join(__dirname, '..', '..', 'WebCore');
const { partir, armar, textoHora, moverMinuto, horaInicial } = require(path.join(web, 'wwwroot', 'Scripts', 'app', 'hora-celular.js'));

test('partir separa fecha, hora, minuto y segundos', () => {
    assert.deepEqual(partir('2026-12-25T23:59:59'), { fecha: '2026-12-25', hora: 23, minuto: 59, segundos: ':59' });
    assert.deepEqual(partir('2026-12-25T00:00'), { fecha: '2026-12-25', hora: 0, minuto: 0, segundos: '' });
    assert.deepEqual(partir('14:37:00'), { fecha: '', hora: 14, minuto: 37, segundos: ':00' });
});

test('partir de un valor vacio, de solo fecha o invalido no inventa una hora', () => {
    assert.equal(partir('').hora, null);
    assert.deepEqual(partir('2026-12-25'), { fecha: '2026-12-25', hora: null, minuto: null, segundos: '' });
    assert.deepEqual(partir('cualquier cosa'), { fecha: '', hora: null, minuto: null, segundos: '' });
});

test('armar conserva los segundos del campo: un «hasta» 23:59:59 pasa a 14:30:59', () => {
    const partes = partir('2026-12-25T23:59:59');
    assert.equal(armar({ ...partes, hora: 14, minuto: 30 }, true), '2026-12-25T14:30:59');
});

test('armar sin segundos y solo hora', () => {
    assert.equal(armar({ fecha: '2026-12-25', hora: 7, minuto: 5, segundos: '' }, true), '2026-12-25T07:05');
    assert.equal(armar({ fecha: '', hora: 0, minuto: 0, segundos: '' }, false), '00:00');
});

test('textoHora muestra la medianoche como hora elegida y el vacio como guiones', () => {
    assert.equal(textoHora(partir('2026-12-25T00:00')), '00:00');
    assert.equal(textoHora(partir('')), '--:--');
});

test('-1 y +1 giran dentro de la hora', () => {
    assert.equal(moverMinuto(59, 1), 0);
    assert.equal(moverMinuto(0, -1), 59);
    assert.equal(moverMinuto(35, 1), 36);
});

test('un campo vacio arranca en el comienzo del dia, o en el fin si es un hasta', () => {
    assert.deepEqual(horaInicial(false), { hora: 0, minuto: 0 });
    assert.deepEqual(horaInicial(true), { hora: 23, minuto: 59 });
});

// Marcar el campo sin incluir el partial (o al reves) deja la pantalla sin selector y sin aviso. Un formulario que entra por AJAX no lo
// incluye: lo arma con HoraCelular.iniciar() y el partial va en las pantallas que lo abren.
const PANTALLAS_QUE_ABREN_EGRESOS = ['Cajas/CajasAbiertas.cshtml', 'Cajas/EgresosCaja.cshtml', 'Ventas/_ModalExpendiosPOS.cshtml'];
test('toda vista que marca data-hora-celular incluye _HoraCelular, y al reves', () => {
    const vistas = fs.readdirSync(path.join(web, 'Views'), { recursive: true }).filter(f => f.endsWith('.cshtml') && !f.endsWith('_HoraCelular.cshtml'));
    let usan = 0;
    for (const vista of vistas) {
        const texto = fs.readFileSync(path.join(web, 'Views', vista), 'utf8');
        const marca = texto.includes('data-hora-celular'),
            // Ventas/POS lo recibe por la ventana Expendios, que ya lo incluye.
            incluye = /_HoraCelular\.cshtml|_ModalExpendiosPOS\.cshtml/.test(texto);
        const abreEgresos = PANTALLAS_QUE_ABREN_EGRESOS.includes(vista.replace(/\\/g, '/'));
        if (marca) { usan++; assert.ok(incluye || texto.includes('HoraCelular.iniciar()'), vista); }
        if (incluye) assert.ok(marca || abreEgresos, vista);
        if (abreEgresos) assert.ok(incluye, vista);
    }
    assert.ok(usan >= 28, 'vistas con selector: ' + usan);
});
