// Tests del detector de taras (WebCore/wwwroot/Scripts/carnisys-tara.js). Ver docs/DECISIONS.md "Taras de balanza".
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
// Cada escenario es una secuencia de lecturas cada 250 ms (lo que pide el POS) con un reloj controlado.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'carnisys-tara.js'), 'utf8');
const PASO_MS = 250;

// Detector nuevo con reloj manual. `leer(...pesos)` agrega lecturas cada 250 ms; un peso con sufijo 'i' ('0.5i') es inestable.
function crear(opciones) {
    const reloj = { t: 1000 };
    const eventos = [];
    const window = { performance: { now: () => reloj.t } };
    vm.runInNewContext(SCRIPT, { window });
    const det = window.CarnisysTara.create(Object.assign({ ahora: () => reloj.t, onEvento: (e) => eventos.push(JSON.parse(JSON.stringify(e))) }, opciones || {}));
    const cruces = [];
    function leer(...pesos) {
        pesos.forEach((p) => {
            reloj.t += PASO_MS;
            const texto = String(p);
            const inestable = texto.endsWith('i');
            const r = det.registrarLectura({ peso: parseFloat(texto), inestable });
            if (r.cruceNuevo) cruces.push(reloj.t);
        });
    }
    function esperar(ms) { reloj.t += ms; }
    function linea(codigo, kg, precio) { return det.registrarLinea({ codigo, kg, precio: precio || 1000, clientId: 'venta-' + codigo }); }
    return { det, leer, esperar, linea, eventos, cruces };
}

// Tara con un producto de 1 kg: meseta estable y salto directo a cero.
function tarar1kg(e) {
    e.leer(0, 0.4, 0.9, 1.0, 1.0, 1.0, 0);
}

test('salto directo a cero desde una meseta = tara; un descenso de a poco no lo es', () => {
    const e = crear();
    tarar1kg(e);
    // Retirar lo tarado: el peso baja de a poco hasta -1,000 y aparece el episodio con la tara observada.
    e.leer(-0.3, -0.7, -1.0, -1.0);
    let st = e.det.estado();
    assert.equal(st.taraActiva, true);
    assert.equal(st.taraObservada, true);
    assert.equal(st.taraKg, 1);

    // Sin tara: retirar un producto (descenso) y luego negativo por ruido nunca llega a "tara observada".
    const e2 = crear();
    e2.leer(1.0, 1.0, 0.6, 0.2, 0);
    e2.leer(-0.05, -0.05);
    st = e2.det.estado();
    assert.equal(st.taraActiva, true);
    assert.equal(st.taraObservada, false, 'el descenso con valores intermedios no es una tara');
});

test('caso original: -1,000 y se apoya otro producto sin parar en cero -> cruce y linea CONFIRMADA', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(-0.5, -1.0, -1.0, -1.0);
    e.leer('-0.4i', '0.1i', 0.1, 0.1);
    assert.equal(e.cruces.length, 1, 'un solo pitido por cruce');
    const st = e.det.estado();
    assert.equal(st.cruceSinCero, true);

    const r = e.linea(101, 0.1);
    assert.equal(r.estado, 'CONFIRMADA');
    assert.equal(r.taraKg, 1);

    // Se retira el producto y se repone lo tarado: cero sostenido 500 ms cierra el episodio y se reporta.
    e.leer(-0.6, -1.0, -0.3, 0, 0, 0);
    assert.equal(e.det.estado().taraActiva, false);
    assert.equal(e.eventos.length, 1);
    const ev = e.eventos[0];
    assert.equal(ev.tipo, 'CRUCE_SIN_CERO');
    assert.equal(ev.taraKg, 1);
    assert.equal(ev.lineas.length, 1);
    assert.equal(ev.lineas[0].estado, 'CONFIRMADA');
    assert.equal(ev.lineas[0].codigo, '101');
});

test('negativo que se queda en cero medio segundo antes de pesar: sin aviso ni evento', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(-0.5, -1.0, -1.0);
    // Se borra la tara con el plato vacio (o se repone lo tarado): cero sostenido.
    e.leer(-0.5, 0, 0, 0);
    assert.equal(e.det.estado().taraActiva, false);
    e.leer(0.6, 1.1, 1.1);
    assert.equal(e.cruces.length, 0);
    assert.equal(e.linea(102, 1.1).estado, '');
    assert.equal(e.eventos.length, 0);
});

test('cero de menos de medio segundo no corta el cruce', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(-1.0, -1.0, -0.5, 0, 0.1, 0.1);  // pasa por cero una sola lectura (subiendo de a poco)
    assert.equal(e.cruces.length, 1);
    assert.equal(e.det.estado().cruceSinCero, true);
});

test('el aviso de cruce sigue hasta el cero sostenido aunque se agregue la linea; un nuevo producto vuelve a confirmar', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(-1.0, -1.0, 0.1, 0.1);
    assert.equal(e.linea(103, 0.1).estado, 'CONFIRMADA');
    assert.equal(e.det.estado().cruceSinCero, true);
    // Cambio directo por otro producto (nunca baja a negativo): sigue la tara y la linea tambien es CONFIRMADA.
    e.leer(0.3, 0.45, 0.45);
    assert.equal(e.linea(104, 0.45).estado, 'CONFIRMADA');
    e.leer(-1.0, 0, 0, 0);
    assert.equal(e.eventos.length, 1);
    assert.equal(e.eventos[0].lineas.length, 2);
});

test('punto 3: el negativo se corta en -0,565 (no llega a la tara): la tara real sale del salto a cero', () => {
    const e = crear();
    tarar1kg(e);
    // Se esta levantando lo tarado y a la vez se apoya otro producto: el negativo no llega a -1,000.
    e.leer('-0.2i', '-0.565i', '-0.3i', '0.2i', 0.3, 0.3);
    assert.equal(e.cruces.length, 1);
    const st = e.det.estado();
    assert.equal(st.negativoMaxKg, 0.565);
    assert.equal(st.taraKg, 1, 'la tara estimada es la observada, no el negativo maximo');
    e.linea(105, 0.3);
    e.leer(-1.0, 0, 0, 0);
    assert.equal(e.eventos[0].taraKg, 1);
});

test('punto 3: tara borrada a mitad del negativo (salto igual a la tara) -> TARA_QUITADA_EN_NEGATIVO, sin cruce', () => {
    const e = crear();
    tarar1kg(e);
    e.leer('-0.3i', '-0.565i', 0.435, 0.2, 0, 0, 0);
    assert.equal(e.cruces.length, 0, 'borrar la tara no es un cruce');
    assert.equal(e.eventos.length, 1);
    assert.equal(e.eventos[0].tipo, 'TARA_QUITADA_EN_NEGATIVO');
    assert.equal(e.eventos[0].taraBorradaEnNegativo, true);
    assert.equal(e.eventos[0].cortadaAntesDeLaTara, true);
});

test('punto 4: varios productos cambiados sin vaciar el plato; el negativo aparece al final -> lineas POSIBLE', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(0.1, 0.1);
    e.linea(201, 0.1);
    e.leer(0.25, 0.45, 0.45);
    e.linea(202, 0.45);
    e.leer(0.3, 0.3);
    e.linea(203, 0.3);
    e.leer(0.2, 0.2);
    e.linea(204, 0.2);
    // Recien ahora se vacia el plato: -1,000.
    e.leer(-0.4, -1.0, -1.0, 0, 0, 0);
    assert.equal(e.eventos.length, 1);
    const ev = e.eventos[0];
    assert.equal(ev.tipo, 'VENTA_PREVIA_A_NEGATIVO');
    assert.deepEqual(ev.lineas.map((l) => [l.codigo, l.estado]), [['201', 'POSIBLE'], ['202', 'POSIBLE'], ['203', 'POSIBLE'], ['204', 'POSIBLE']]);
    assert.equal(ev.taraObservada, true);
});

test('lineas anteriores a la tara observada no se marcan', () => {
    const e = crear();
    e.leer(0.8, 0.8);
    e.linea(300, 0.8);           // venta normal antes de tarar
    e.leer(0.5, 0);
    tarar1kg(e);
    e.leer(0.2, 0.2);
    e.linea(301, 0.2);
    e.leer(-1.0, 0, 0, 0);
    assert.deepEqual(e.eventos[0].lineas.map((l) => l.codigo), ['301']);
});

test('sin tara observada: se miran las lineas de los ultimos minutos y la tara es "al menos" el negativo', () => {
    const e = crear({ minutosRetroactivos: 1 });
    e.linea(400, 0.3);            // hace mas de 1 minuto
    e.esperar(90000);
    e.leer(0.5, 0.5);
    e.linea(401, 0.5);
    e.leer(-0.7, -0.7, 0, 0, 0);
    const ev = e.eventos[0];
    assert.equal(ev.taraObservada, false);
    assert.equal(ev.taraKg, 0.7);
    assert.deepEqual(ev.lineas.map((l) => l.codigo), ['401']);
});

test('bandeja que queda arriba y ruido chico no generan nada', () => {
    const e = crear();
    e.leer(0.2, 0.2, 0.2, 0);      // tara con la bandeja
    e.leer(0.5, 0.5);
    e.linea(500, 0.5);
    e.leer(0.2, 0, 0, 0);          // se saca la carne, la bandeja sigue
    e.leer(-0.01, 0.01, -0.012, 0, 0, 0);
    assert.equal(e.det.estado().taraActiva, false);
    assert.equal(e.eventos.length, 0);
    assert.equal(e.cruces.length, 0);
});

test('cerrarPendiente entrega el episodio abierto (cierre de pestana)', () => {
    const e = crear();
    tarar1kg(e);
    e.leer(-1.0, -1.0, 0.1, 0.1);
    e.linea(600, 0.1);
    const ev = e.det.cerrarPendiente('CIERRE_PESTANA');
    assert.equal(ev.motivoCierre, 'CIERRE_PESTANA');
    assert.equal(e.eventos.length, 1);
    assert.equal(e.det.estado().taraActiva, false);
});

// Fase 0 (2026-12-08): captura real de la Systel de San Lorenzo, reproducida al ritmo del POS (una consulta cada 250 ms,
// tomando la ultima trama disponible). Las tramas se interpretan como SystelDriver del agente: signo, gramos y 'i' de inestable.
test('captura real Systel SL: dos taras de 0,555, dos cruces sin cero detectados en el momento y nada mas', () => {
    const texto = fs.readFileSync(path.join(__dirname, 'fixtures', 'systel-sl-20261208.tsv'), 'utf8');
    const tramas = texto.split(/\r?\n/).filter((l) => l && !l.startsWith('#') && !l.startsWith('ms\t')).map((l) => {
        const [ms, trama] = l.split('\t');
        const negativo = trama.startsWith('-');
        const gramos = parseInt(trama.replace('-', '').slice(0, 6), 10);
        return { ms: Number(ms), peso: (negativo ? -gramos : gramos) / 1000, inestable: trama.includes('i') && !trama.includes('ei') };
    });

    const reloj = { t: 0 };
    const eventos = [];
    const window = { performance: { now: () => reloj.t } };
    vm.runInNewContext(SCRIPT, { window });
    const det = window.CarnisysTara.create({ ahora: () => reloj.t, onEvento: (e) => eventos.push(JSON.parse(JSON.stringify(e))) });
    const cruces = [];
    let i = 0;
    for (let t = tramas[0].ms; t <= tramas[tramas.length - 1].ms; t += PASO_MS) {
        while (i + 1 < tramas.length && tramas[i + 1].ms <= t) i++;
        reloj.t = t;
        if (det.registrarLectura(tramas[i]).cruceNuevo) cruces.push(t);
    }

    // El producto se apoyo sobre el negativo a los ~45,6 s y ~97,9 s: el aviso sale en menos de un segundo.
    assert.equal(cruces.length, 2);
    assert.ok(cruces[0] > 45600 && cruces[0] < 46700, 'primer cruce a ' + cruces[0]);
    assert.ok(cruces[1] > 97900 && cruces[1] < 99000, 'segundo cruce a ' + cruces[1]);
    // Cada episodio: tara vista (salto directo de 0,555 estable a 0) y borrada con el plato vacio (salto de -0,555 a 0).
    assert.equal(eventos.length, 2);
    eventos.forEach((e) => {
        assert.equal(e.tipo, 'CRUCE_SIN_CERO');
        assert.equal(e.taraObservada, true);
        assert.equal(e.taraKg, 0.555);
        assert.equal(e.negativoMaxKg, 0.555);
        assert.equal(e.cortadaAntesDeLaTara, false);
    });
    assert.equal(det.estado().taraActiva, false);
});
