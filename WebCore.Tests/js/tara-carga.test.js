// Logica de Scripts/app/tara-carga.js (aviso de tara en Movimientos, Stock y Elaborados) con el detector real y una vista
// falsa: cuando frena, como se confirma y que tara queda en cada linea.
const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const scripts = path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts');

function entorno() {
    const reloj = { t: 1000 };
    const window = { performance: { now: () => reloj.t } };
    const contexto = vm.createContext({ window, Date, JSON, Math, Number, Object, Array, isFinite });
    ['carnisys-tara.js', path.join('app', 'tara-carga.js')].forEach(archivo =>
        vm.runInContext(fs.readFileSync(path.join(scripts, archivo), 'utf8'), contexto));

    const vista = { estados: [], sacudidas: 0, pintar(e) { this.estados.push(e); }, sacudir() { this.sacudidas++; } };
    const confirmaciones = [];
    const detector = window.CarnisysTara.create({ ahora: () => reloj.t });
    const tara = window.CarnisysTaraCarga.create({
        config: {}, detector, vista, carga: 'del movimiento',
        onConfirmar: via => confirmaciones.push(via)
    });

    // Lecturas de a 250 ms, estables.
    function leer(...pesos) {
        pesos.forEach(peso => { reloj.t += 250; tara.lectura({ conectada: true, peso, inestable: false }); });
    }
    return { window, tara, vista, confirmaciones, leer, ultimo: () => vista.estados[vista.estados.length - 1], reloj };
}

test('sin tara no frena y la linea queda sin tara', () => {
    const e = entorno();
    e.leer(2.35, 2.35);
    assert.strictEqual(e.tara.antesDeAgregar(true), true);
    assert.deepStrictEqual({ ...e.tara.registrar(true) }, { taraGramos: 0, advertida: false });
});

test('primer producto con tara: frena, se confirma con espacio y guarda la tara en gramos', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0, 2.35, 2.35);   // tara de 1,040 y producto arriba
    assert.strictEqual(e.ultimo().taraKg, 1.04);
    assert.strictEqual(e.tara.antesDeAgregar(true), false);
    assert.match(e.ultimo().advertencia, /Primer producto del movimiento .* 1,040 kg/);

    assert.strictEqual(e.tara.antesDeAgregar(true), false);   // Enter de nuevo: no registra, parpadea
    assert.strictEqual(e.vista.sacudidas, 1);

    assert.strictEqual(e.tara.confirmar('ESPACIO'), true);
    assert.deepStrictEqual(e.confirmaciones, ['ESPACIO']);
    assert.strictEqual(e.tara.antesDeAgregar(true), true);
    assert.deepStrictEqual({ ...e.tara.registrar(true) }, { taraGramos: 1040, advertida: true });
    assert.strictEqual(e.ultimo().advertencia, '');
});

test('el segundo producto con la misma tara advierte; volver a tarar borra la advertencia', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0, 2.35, 2.35);
    e.tara.antesDeAgregar(true);
    e.tara.confirmar('BOTON');
    e.tara.registrar(true);

    e.leer(3.1, 3.1);
    assert.strictEqual(e.tara.antesDeAgregar(true), false);
    assert.match(e.ultimo().advertencia, /ya se usó/);

    e.leer(0, 0);   // tara de nuevo con la bolsa arriba: se suma
    assert.strictEqual(e.tara.tieneAdvertencia(), false);
    e.leer(1.5, 1.5);
    assert.strictEqual(e.tara.antesDeAgregar(true), true);
    assert.strictEqual(e.tara.registrar(true).taraGramos, 4140);
});

test('kilos cargados a mano no pasan por las reglas ni guardan tara', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0);
    assert.strictEqual(e.tara.antesDeAgregar(false), true);
    assert.deepStrictEqual({ ...e.tara.registrar(false) }, { taraGramos: 0, advertida: false });
});

test('una carga nueva vuelve a advertir en el primer producto', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0, 2.35, 2.35);
    e.tara.antesDeAgregar(true);
    e.tara.confirmar('ESPACIO');
    e.tara.registrar(true);
    e.tara.nuevaCarga();
    assert.strictEqual(e.tara.antesDeAgregar(true), false);
    assert.match(e.ultimo().advertencia, /Primer producto/);
});

test('sin balanza se esconde la tara y la advertencia hasta la proxima lectura', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0, 2.35, 2.35);
    e.tara.antesDeAgregar(true);
    e.tara.pausar();
    assert.strictEqual(e.ultimo().taraKg, 0);
    assert.strictEqual(e.ultimo().advertencia, '');
    e.leer(2.35);
    assert.strictEqual(e.ultimo().taraKg, 1.04);
});

test('htmlLinea solo escribe cuando hubo tara', () => {
    const e = entorno();
    assert.strictEqual(e.window.CarnisysTaraCarga.htmlLinea(0), '');
    assert.match(e.window.CarnisysTaraCarga.htmlLinea(1040), /tara 1,040/);
});

test('«No hay tara» (tocar la etiqueta o el boton): la tara queda en 0, se cierra la advertencia y la linea va sin tara', () => {
    const e = entorno();
    e.leer(1.04, 1.04, 0, 0, 2.35, 2.35);
    assert.strictEqual(e.tara.antesDeAgregar(true), false);
    assert.strictEqual(e.tara.quitarTara(), true);
    assert.strictEqual(e.ultimo().taraKg, 0);
    assert.strictEqual(e.ultimo().advertencia, '');
    assert.strictEqual(e.tara.antesDeAgregar(true), true);
    assert.deepStrictEqual({ ...e.tara.registrar(true) }, { taraGramos: 0, advertida: false });
    assert.strictEqual(e.tara.quitarTara(), false);   // sin tara no hace nada
});

// Lectura de fondo (2026-12-11): con el tilde de balanza apagado la pantalla no lee los kilos, pero la tara se sigue viendo.
test('lecturaFondo: la respuesta cruda del agente pasa por el normalizador y la tara se detecta igual', () => {
    const e = entorno();
    e.window.CarnisysBalanzaUtils = { normalize: p => ({ conectada: p.conectada, peso: Number(p.pesoTexto), inestable: !p.estable }) };
    [1.04, 1.04, 0, 0].forEach(peso => { e.reloj.t += 250; e.tara.lecturaFondo({ conectada: true, pesoTexto: String(peso), estable: true }); });
    assert.strictEqual(e.ultimo().taraKg, 1.04);
    // Desconectada (2026-12-12): se esconde recien con mas de silencioMaxMs sin peso (la TARA calla a la balanza unos segundos).
    e.reloj.t += 7000; e.tara.lecturaFondo({ conectada: false, pesoTexto: '0', estable: true });
    assert.strictEqual(e.ultimo().taraKg, 0);
});

// Captura directa de la Systel (2026-12-12): mientras aplica la TARA no contesta y el agente informa "Sin respuesta de la
// balanza." (conectada:false, lectura fresca, sin "vencida"). La etiqueta no parpadea y la TARA se reconoce igual.
test('sin respuesta de la balanza: no esconde la tara antes de silencioMaxMs y la TARA en movimiento se reconoce', () => {
    const e = entorno();
    [1.04, 1.04, 0, 0].forEach(peso => { e.reloj.t += 250; e.tara.lectura({ conectada: true, peso, inestable: false }); });
    assert.strictEqual(e.ultimo().taraKg, 1.04);
    // Apoya 5 kg y aprieta TARA subiendo: silencio de 1,6 s con "Sin respuesta", despues 0 quieto.
    [1.2, 3.8, 4.4].forEach(peso => { e.reloj.t += 250; e.tara.lectura({ conectada: true, peso, inestable: true }); });
    for (let i = 0; i < 6; i++) {
        e.reloj.t += 280; e.tara.lectura({ conectada: false, peso: null, tienePesoValido: false, error: 'Sin respuesta de la balanza.' });
        assert.strictEqual(e.ultimo().taraKg, 1.04);
    }
    e.reloj.t += 280; e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    assert.strictEqual(Math.round(e.ultimo().taraKg * 1000), 5440);
    // Mas de silencioMaxMs sin peso: balanza cortada, se esconde.
    for (let i = 0; i < 25; i++) { e.reloj.t += 280; e.tara.lectura({ conectada: false, tienePesoValido: false, error: 'Sin respuesta de la balanza.' }); }
    assert.strictEqual(e.ultimo().taraKg, 0);
});

// La balanza no responde mientras aplica la TARA (lectura vencida, 2026-12-11): la etiqueta no se esconde y la tara se ve
// apenas vuelve en 0 quieto.
test('lectura vencida: no esconde la tara y marca el silencio para la TARA que la Systel aplica al estabilizar', () => {
    const e = entorno();
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 0.555, inestable: true });
    [1500, 1750].forEach(ms => { e.reloj.t += ms; e.tara.lectura({ conectada: false, vencida: true, peso: 0.555 }); });
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    assert.strictEqual(e.ultimo().taraKg, 0.555);
});

// Agente 2.2 (2026-12-12): la trama corta del peso estable llega en "recientes"; la etiqueta muestra la tara exacta.
test('agente 2.2: la tara sale de la lectura intermedia del peso estable antes del 0', () => {
    const e = entorno();
    e.tara.lectura({ conectada: true, peso: 0, inestable: false, secuencia: 1, recientes: null });
    [[2, 1.2], [3, 3.7]].forEach(([s, peso]) => { e.reloj.t += 250; e.tara.lectura({ conectada: true, peso, inestable: true, secuencia: s, recientes: [] }); });
    e.reloj.t += 1500;
    e.tara.lectura({ conectada: false, tienePesoValido: false, error: 'Sin respuesta de la balanza.', secuencia: 15, edadMs: 0, recientes: [] });
    e.reloj.t += 250;
    e.tara.lectura({ conectada: true, peso: 0, inestable: false, secuencia: 18, edadMs: 0, recientes: [
        { secuencia: 16, peso: 5.025, inestable: false, sinPeso: false, edadMs: 220 },
        { secuencia: 17, peso: 5.025, inestable: false, sinPeso: false, edadMs: 110 },
        { secuencia: 18, peso: 0, inestable: false, sinPeso: false, edadMs: 0 }] });
    assert.strictEqual(e.ultimo().taraKg, 5.025);
});

// Tara aproximada (2026-12-12): la balanza manda E3 en lugar del peso estable; la vista recibe el codigo para avisarlo.
test('codigo E3 al tarar: la vista recibe la tara aproximada', () => {
    const e = entorno();
    e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    [1.2, 3.7].forEach(peso => { e.reloj.t += 250; e.tara.lectura({ conectada: true, peso, inestable: true }); });
    e.reloj.t += 250; e.tara.lectura({ conectada: true, tienePesoValido: false, error: 'La balanza informa el código E3.', codigo: 'E3' });
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    assert.strictEqual(e.ultimo().taraKg, 3.7);
    assert.strictEqual(e.ultimo().aproximada, 'E3');
});

// 2026-12-12: el agente manda los errores de la balanza conectada con peso 0 (ok:false, error). No son un 0 estable.
test('error con la balanza conectada (ok:false, peso 0): no es un cero, no da una tara falsa y E3 queda aproximada', () => {
    const e = entorno();
    e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    [1.2, 1.2].forEach(peso => { e.reloj.t += 250; e.tara.lectura({ conectada: true, peso, inestable: false }); });
    // Lectura cortada con el producto quieto en el plato: antes pasaba como 0 estable (tara falsa de 1,2).
    e.reloj.t += 250; e.tara.lectura({ ok: false, conectada: true, peso: 0, tienePesoValido: true, error: 'Lectura Systel incompleta.' });
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 1.2, inestable: false });
    assert.strictEqual(e.ultimo().taraKg, 0);
    // TARA con E3 como lo manda el agente real (peso 0, ok:false, codigo).
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 3.7, inestable: true });
    e.reloj.t += 250; e.tara.lectura({ ok: false, conectada: true, peso: 0, tienePesoValido: true, error: 'La balanza informa el código E3.', codigo: 'E3' });
    e.reloj.t += 250; e.tara.lectura({ conectada: true, peso: 0, inestable: false });
    assert.strictEqual(e.ultimo().taraKg, 3.7);
    assert.strictEqual(e.ultimo().aproximada, 'E3');
});
