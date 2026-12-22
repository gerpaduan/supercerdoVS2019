// Tests de wwwroot/Scripts/app/reportes-periodos.js: la fecha que propone "Agregar periodo" en Reportes.
const test = require('node:test');
const assert = require('node:assert');
const { inicioAnterior } = require('../../WebCore/wwwroot/Scripts/app/reportes-periodos.js');

const proponer = (desde, hasta) => inicioAnterior(new Date(desde), new Date(hasta) - new Date(desde));
const igual = (fecha, esperada) => assert.equal(fecha.getTime(), new Date(esperada).getTime());

test('dias completos: propone el periodo pegado al principal, como siempre', () => {
    igual(proponer('2026-11-01T00:00', '2026-11-30T23:59'), '2026-10-02T00:00');
    igual(proponer('2026-11-28T00:00', '2026-11-28T23:59'), '2026-11-27T00:00');
});

test('horario parcial: ya no se pisa con el principal', () => {
    igual(proponer('2026-11-01T09:00', '2026-11-30T14:30'), '2026-10-02T09:00');
});

test('rango dentro del mismo dia: propone el dia anterior, no el mismo periodo', () => {
    igual(proponer('2026-11-28T09:00', '2026-11-28T13:00'), '2026-11-27T09:00');
});

test('nunca se pisa y conserva la hora, tampoco agregando varios seguidos', () => {
    for (const minutos of [1, 240, 1439, 1440, 1441, 2 * 1440 - 1, 2 * 1440, 29 * 1440 + 330, 365 * 1440 - 1]) {
        const duracion = minutos * 60000;
        let inicio = new Date('2026-11-01T09:00');
        for (let i = 0; i < 3; i++) {
            const anterior = inicioAnterior(inicio, duracion);
            assert.ok(anterior.getTime() + duracion < inicio.getTime(), minutos + ' minutos se pisa');
            assert.equal(anterior.getHours(), 9);
            inicio = anterior;
        }
    }
});

test('sin fecha o sin duracion no propone nada', () => {
    assert.equal(inicioAnterior(null, 1000), null);
    assert.equal(inicioAnterior(new Date('x'), 1000), null);
    assert.equal(inicioAnterior(new Date(), 0), null);
});
