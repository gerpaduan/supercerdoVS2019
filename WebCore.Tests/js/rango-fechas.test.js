// Tests de wwwroot/Scripts/app/rango-fechas.js (Hasta anterior a Desde en los filtros).
const test = require('node:test');
const assert = require('node:assert');
const { evaluar } = require('../../WebCore/wwwroot/Scripts/app/rango-fechas.js');

const HORA = { conHora: true };

test('rango correcto, igual o incompleto: no avisa', () => {
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-27T08:01', HORA), null);
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-27T08:00', HORA), null);
    assert.equal(evaluar('2026-12-27', '2026-12-27'), null);
    assert.equal(evaluar('', '2026-12-27'), null);
    assert.equal(evaluar('2026-12-27', ''), null);
    // El navegador omite los segundos cuando son 00.
    assert.equal(evaluar('2026-12-27T08:00:00', '2026-12-27T08:00', HORA), null);
});

test('otro dia: nombra dia y hora de Desde y ofrece ese dia completo', () => {
    assert.deepEqual(evaluar('2026-12-27T08:00', '2026-12-26T23:59', HORA),
        { texto: 'Es anterior a Desde (27/12 08:00).', sugerido: '2026-12-27T23:59', textoBoton: 'Usar 27/12 23:59' });
});

test('mismo dia: el problema es la hora', () => {
    assert.equal(evaluar('2026-12-27T14:00', '2026-12-27T09:00', HORA).texto, 'La hora es anterior a Desde (14:00).');
    assert.equal(evaluar('2026-12-27T14:00:30', '2026-12-27T14:00', HORA).texto, 'La hora es anterior a Desde (14:00:30).');
});

test('solo fecha', () => {
    assert.deepEqual(evaluar('2026-12-27', '2026-12-26'),
        { texto: 'Es anterior a Desde (27/12).', sugerido: '2026-12-27', textoBoton: 'Usar 27/12' });
});

test('años distintos: se muestra el año', () => {
    const r = evaluar('2027-01-02', '2026-01-05');
    assert.equal(r.texto, 'Es anterior a Desde (02/01/2027).');
    assert.equal(r.textoBoton, 'Usar 02/01/2027');
});

test('campo con segundos: el dia sugerido llega al ultimo segundo', () => {
    assert.equal(evaluar('2026-12-27T08:00:00', '2026-12-26T00:00:00', { conHora: true, segundos: true }).sugerido, '2026-12-27T23:59:59');
});

test('estricto: tampoco vale igual y, si el dia no alcanza, ofrece el siguiente', () => {
    const estricto = { conHora: true, estricto: true };
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-27T08:00', estricto).texto, 'Tiene que ser posterior a Desde (27/12 08:00).');
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-27T08:01', estricto), null);
    assert.equal(evaluar('2026-12-31T23:59', '2026-12-31T23:59', estricto).sugerido, '2027-01-01T23:59');
});

test('dia entero: un Hasta a las 00:00 vale por todo el dia', () => {
    const entero = { conHora: true, diaEntero: true };
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-27T00:00', entero), null);
    assert.notEqual(evaluar('2026-12-27T08:00', '2026-12-27T00:00', HORA), null);
    assert.notEqual(evaluar('2026-12-27T08:00', '2026-12-27T07:00', entero), null);
    assert.notEqual(evaluar('2026-12-27T08:00', '2026-12-26T00:00', entero), null);
});

test('maximo del campo: no se ofrece una fecha que el campo no admite', () => {
    assert.equal(evaluar('2026-12-27T08:00', '2026-12-26T08:00', { conHora: true, max: '2026-12-27T15:00' }).sugerido, '2026-12-27T15:00');
    const fuera = evaluar('2026-12-28', '2026-12-26', { max: '2026-12-27' });
    assert.equal(fuera.sugerido, '');
    assert.equal(fuera.textoBoton, '');
});

test('año a medio escribir: no avisa mientras se escribe, si al buscar', () => {
    assert.equal(evaluar('2026-12-27', '0202-12-27', { escribiendo: true }), null);
    assert.notEqual(evaluar('2026-12-27', '0202-12-27'), null);
});
