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
    e.tara.lecturaFondo({ conectada: false, pesoTexto: '0', estable: true });   // balanza desconectada: se esconde
    assert.strictEqual(e.ultimo().taraKg, 0);
});
