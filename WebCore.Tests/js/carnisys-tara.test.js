// Tests de las reglas de tara (WebCore/wwwroot/Scripts/carnisys-tara.js). Ver docs/DECISIONS.md "Taras de balanza" (2026-12-09).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
// Cada escenario es una secuencia de lecturas cada 250 ms (lo que pide el POS) con un reloj controlado. Un peso con sufijo
// 'i' ('0.5i') es inestable: asi se escriben los ascensos y descensos de a poco, que la balanza marca inestables.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'carnisys-tara.js'), 'utf8');
const PASO_MS = 250;

// Almacenamiento en memoria con la interfaz de sessionStorage (para la recarga del POS).
function almacen() {
    const datos = {};
    return {
        getItem: (k) => (k in datos ? datos[k] : null),
        setItem: (k, v) => { datos[k] = String(v); },
        removeItem: (k) => { delete datos[k]; },
        datos
    };
}

// Detector nuevo con reloj manual. Devuelve helpers: leer(...pesos), esperar(ms), evaluar(), registrar().
function crear(opciones, reloj) {
    reloj = reloj || { t: 1000, epoch: 1_800_000_000_000 };
    const window = { performance: { now: () => reloj.t } };
    vm.runInNewContext(SCRIPT, { window });
    const det = window.CarnisysTara.create(Object.assign({ ahora: () => reloj.t, ahoraEpoch: () => reloj.epoch }, opciones || {}));
    const eventos = [];
    function leer(...pesos) {
        pesos.forEach((p) => {
            reloj.t += PASO_MS;
            reloj.epoch += PASO_MS;
            const texto = String(p);
            const r = det.registrarLectura({ peso: parseFloat(texto), inestable: texto.endsWith('i') });
            if (r.evento) eventos.push(r.evento);
        });
    }
    function esperar(ms) { reloj.t += ms; reloj.epoch += ms; }
    // Registrar = lo que hace el POS al Enter: evaluar y, si no advierte (o se confirma), agregar la linea.
    function registrar() {
        const ev = det.evaluarRegistro();
        const linea = det.registrarLinea();
        return { regla: ev.advertir ? ev.regla : '', taraKg: linea.taraKg };
    }
    return { det, leer, esperar, registrar, eventos, reloj };
}

// Tarar la bolsa de 10 g: meseta estable y salto directo a cero.
function tararBolsa(e) { e.leer('0.005i', 0.01, 0.01, 0.01, 0); }

test('ejemplo 1: sin tara nunca advierte', () => {
    const e = crear();
    e.leer('0.3i', 0.8, 0.8);
    assert.deepEqual(e.registrar(), { regla: '', taraKg: 0 });
    e.esperar(120000);
    e.leer('0.4i', 0.6, 0.6);
    assert.deepEqual(e.registrar(), { regla: '', taraKg: 0 });
});

test('ejemplo 2 y caso A: tarar y registrar el primero advierte por ser el primero; sacar el producto dejando la bolsa y poner otro sin tarar advierte', () => {
    const e = crear();
    tararBolsa(e);
    assert.equal(e.det.estado().taraKg, 0.01);
    e.leer('0.4i', 0.8, 0.8);
    assert.deepEqual(e.registrar(), { regla: 'TARA_VENTA_ANTERIOR', taraKg: 0.01 });
    // Se saca la carne: baja de a poco hasta cero (la bolsa queda). No es movimiento: nunca paso a negativo.
    e.leer('0.5i', '0.1i', 0, 0);
    e.leer('0.3i', 0.6, 0.6);
    assert.equal(e.registrar().regla, 'TARA_CONSUMIDA');
});

test('ejemplo 4b (flujo habitual): el producto queda en la bolsa y se vuelve a tarar; la tara acumula y no advierte', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    assert.equal(e.registrar().regla, 'TARA_VENTA_ANTERIOR');
    // Se vuelve a tarar con el producto 1 adentro: la tara pasa a 0,810.
    e.leer(0.8, 0);
    assert.equal(e.det.estado().taraKg, 0.81);
    e.leer('0.2i', 0.5, 0.5);
    assert.deepEqual(e.registrar(), { regla: '', taraKg: 0.81 });
});

test('caso A2: flujo 4b sin volver a tarar -> tara consumida', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    e.leer('1.0i', 1.3, 1.3);   // el producto 2 encima del 1, sin tarar
    assert.equal(e.registrar().regla, 'TARA_CONSUMIDA');
});

test('ejemplo 4: tarar con A, registrar, tarar con B -> sin advertencia', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    // Se saca todo (negativo) y se borra la tara con el plato vacio: salto de -0,010 a 0.
    e.leer('0.3i', -0.01, -0.01, 0);
    assert.equal(e.det.estado().taraKg, 0);
    // Recipiente distinto: bandeja de 0,200.
    e.leer('0.1i', 0.2, 0.2, 0);
    assert.equal(e.det.estado().taraKg, 0.2);
    e.leer('0.3i', 0.5, 0.5);
    assert.deepEqual(e.registrar(), { regla: '', taraKg: 0.2 });
});

test('caso B: volver a tarar con el mismo valor sin movimiento -> advierte', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    // Se saca el producto (la bolsa queda en 0) y se aprieta TARA: el visor sigue en 0, no hay nada que ver.
    e.leer('0.2i', 0, 0, 0);
    e.leer('0.3i', 0.6, 0.6);
    const r = e.registrar();
    assert.ok(r.regla === 'TARA_CONSUMIDA' || r.regla === 'TARA_REPETIDA', 'advierte: ' + r.regla);
});

test('regla 4: misma tara volviendo a tarar fuera de la ventana desde el consumo -> TARA_REPETIDA', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    // Se saca todo y se borra la tara; pasados 2 minutos se vuelve a tarar otra bolsa de 10 g.
    e.leer('0.3i', -0.01, -0.01, 0);
    e.esperar(120000);
    tararBolsa(e);
    e.leer('0.3i', 0.5, 0.5);
    assert.equal(e.registrar().regla, 'TARA_REPETIDA');
});

test('ejemplo 3: bolsa levantada (con y sin estacionarse en cero) y apoyada con el producto dentro de la ventana -> nada', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    // Sin estacionarse en cero: de positivo a negativo y de vuelta a positivo rapido.
    e.leer('0.3i', '-0.01i', -0.01, '0.4i', 1.1, 1.1);
    assert.equal(e.eventos.at(-1), 'MOVIMIENTO');
    assert.equal(e.registrar().regla, '');
    // Estacionandose en cero un rato antes de bajar a negativo.
    e.leer('0.3i', 0, 0, 0, 0, -0.01, -0.01);
    e.esperar(20000);
    e.leer('0.3i', 0.7, 0.7);
    assert.equal(e.registrar().regla, '');
});

test('caso D: la bolsa estuvo afuera mas que la ventana -> advierte por tiempo', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    e.leer('0.3i', -0.01, -0.01);
    e.esperar(120000);
    e.leer('0.3i', 0.7, 0.7);
    assert.equal(e.eventos.includes('MOVIMIENTO'), false);
    assert.equal(e.registrar().regla, 'TARA_CONSUMIDA');
});

test('caso C: tara y registro pasada la ventana -> TARA_VENCIDA (la ventana es configurable)', () => {
    const e = crear();
    e.registrar();              // la venta ya tiene una linea pesada (sin tara): no aplica la regla 5
    tararBolsa(e);
    e.esperar(90000);
    e.leer('0.4i', 0.8, 0.8);
    const ev = e.det.evaluarRegistro();
    assert.equal(ev.regla, 'TARA_VENCIDA');
    assert.ok(ev.segundos >= 90);

    const e30 = crear({ ventanaMs: 30000 });
    e30.registrar();
    tararBolsa(e30);
    e30.esperar(40000);
    e30.leer('0.4i', 0.8, 0.8);
    assert.equal(e30.registrar().regla, 'TARA_VENCIDA');
});

test('caso E / regla 5: el primer producto pesado de cada venta con tara advierte, venga de donde venga la tara', () => {
    // Tara que quedo de la venta anterior (mover la bolsa no alcanza).
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.8, 0.8);
    e.registrar();
    e.det.nuevaVenta();
    e.leer('0.2i', -0.01, '0.3i', 0.5, 0.5);
    assert.equal(e.registrar().regla, 'TARA_VENTA_ANTERIOR');

    // Tara hecha recien en la venta nueva: tambien advierte; el segundo producto, vuelto a tarar, ya no.
    const e2 = crear();
    e2.det.nuevaVenta();
    tararBolsa(e2);
    e2.leer('0.4i', 0.8, 0.8);
    assert.equal(e2.registrar().regla, 'TARA_VENTA_ANTERIOR');
    e2.leer(0.8, 0);
    e2.leer('0.3i', 0.5, 0.5);
    assert.equal(e2.registrar().regla, '');

    // Advertido pero no agregado (sin registrarLinea): sigue siendo el primero.
    const e3 = crear();
    tararBolsa(e3);
    e3.leer('0.4i', 0.8, 0.8);
    assert.equal(e3.det.evaluarRegistro().regla, 'TARA_VENTA_ANTERIOR');
    assert.equal(e3.det.evaluarRegistro().regla, 'TARA_VENTA_ANTERIOR');

    // Venta nueva sin tara: nada.
    const e4 = crear();
    e4.det.nuevaVenta();
    e4.leer('0.4i', 0.8, 0.8);
    assert.equal(e4.registrar().regla, '');
});

test('regla 6: cero, negativos y fluctuaciones con la tara sin cambios no disparan nada', () => {
    const e = crear();
    e.registrar();              // ya hay una linea pesada: no aplica la regla 5
    tararBolsa(e);
    e.leer(0, -0.005, 0, '0.005i', 0, -0.01, 0, 0);
    assert.equal(e.det.estado().taraKg, 0.01);
    assert.equal(e.det.evaluarRegistro().advertir, false);
});

test('tara borrada con un producto arriba (salto x -> x + tara): vuelve a cero y apaga las reglas', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.2i', 0.5, 0.5, 0.51, 0.51);
    assert.equal(e.eventos.at(-1), 'TARA_BORRADA');
    assert.equal(e.det.estado().taraKg, 0);
    e.esperar(120000);
    assert.equal(e.registrar().regla, '');
});

test('recarga del POS: la tara vigente se restaura y el primer producto advierte; vencida o sin tara, no', () => {
    const storage = almacen();
    const reloj = { t: 1000, epoch: 1_800_000_000_000 };
    const e = crear({ storage }, reloj);
    tararBolsa(e);
    assert.ok(storage.datos['carnisys-tara']);

    // Recarga a los 5 minutos: el reloj monotonico vuelve a empezar, el de pared sigue.
    const recarga = { t: 50, epoch: reloj.epoch + 5 * 60000 };
    const e2 = crear({ storage }, recarga);
    assert.equal(e2.det.estado().taraKg, 0.01);
    e2.leer('0.4i', 0.8, 0.8);
    assert.equal(e2.registrar().regla, 'TARA_VENTA_ANTERIOR');

    // Recarga pasados los 15 minutos: se olvida.
    const vieja = { t: 50, epoch: recarga.epoch + 20 * 60000 };
    const e3 = crear({ storage }, vieja);
    assert.equal(e3.det.estado().taraKg, 0);
    assert.equal(storage.datos['carnisys-tara'], undefined);

    // Tara borrada: no queda nada guardado.
    const e4 = crear({ storage });
    tararBolsa(e4);
    e4.leer(-0.01, -0.01, 0);
    assert.equal(storage.datos['carnisys-tara'], undefined);
});

test('un descenso de a poco no es tara', () => {
    const e = crear();
    e.leer('0.4i', 0.8, 0.8, '0.5i', '0.2i', '0.01i', 0);
    assert.equal(e.det.estado().taraKg, 0);
});

// Captura real de la Systel de San Lorenzo (2026-12-08), reproducida al ritmo del POS (una consulta cada 250 ms, tomando la
// ultima trama disponible). Las tramas se interpretan como SystelDriver del agente: signo, gramos y 'i' de inestable.
test('captura real Systel SL: dos taras de 0,555 y el retiro y apoyo dentro de la ventana no advierte (riesgo aceptado)', () => {
    const texto = fs.readFileSync(path.join(__dirname, 'fixtures', 'systel-sl-20261208.tsv'), 'utf8');
    const tramas = texto.split(/\r?\n/).filter((l) => l && !l.startsWith('#') && !l.startsWith('ms\t')).map((l) => {
        const [ms, trama] = l.split('\t');
        const negativo = trama.startsWith('-');
        const gramos = parseInt(trama.replace('-', '').slice(0, 6), 10);
        return { ms: Number(ms), peso: (negativo ? -gramos : gramos) / 1000, inestable: trama.includes('i') && !trama.includes('ei') };
    });

    const reloj = { t: 0 };
    const window = { performance: { now: () => reloj.t } };
    vm.runInNewContext(SCRIPT, { window });
    const det = window.CarnisysTara.create({ ahora: () => reloj.t });
    const eventos = [];
    const registros = [];
    det.registrarLinea();   // la venta ya tiene una linea pesada: aca se prueban las demas reglas, no la 5
    let i = 0;
    for (let t = tramas[0].ms; t <= tramas[tramas.length - 1].ms; t += PASO_MS) {
        while (i + 1 < tramas.length && tramas[i + 1].ms <= t) i++;
        reloj.t = t;
        const r = det.registrarLectura(tramas[i]);
        if (r.evento) eventos.push([r.evento, t, det.estado().taraKg]);
        // El vendedor registra el producto apoyado sobre el negativo cuando se estabiliza (~50 s y ~102 s de la captura).
        if ((t >= 50000 && t < 50250) || (t >= 102000 && t < 102250)) registros.push(det.evaluarRegistro());
    }

    const taras = eventos.filter((e) => e[0] === 'TARA');
    assert.equal(taras.length, 2);
    taras.forEach((e) => assert.equal(e[2], 0.555));
    assert.equal(eventos.filter((e) => e[0] === 'TARA_BORRADA').length, 2);
    // Sacar lo tarado y apoyar otro producto en menos de 60 s es "movimiento de la bolsa": no advierte.
    assert.equal(registros.length, 2);
    registros.forEach((r) => {
        assert.equal(r.advertir, false);
        assert.equal(r.taraKg, 0.555);
    });
    assert.equal(det.estado().taraKg, 0);
});

// Valor de la tara (2026-12-10, reporte del usuario: "queda fijo un valor de tara anterior" / "suma en vez de reiniciar").
test('regla del usuario: de positivo a cero de golpe se puso la tara; de negativo a cero de golpe se quito', () => {
    const e = crear();
    e.leer('1.0i', 1.595, 1.595, 0);                         // positivo -> 0: tara de 1,595
    assert.equal(e.eventos.at(-1), 'TARA');
    assert.equal(e.det.estado().taraKg, 1.595);
    e.leer('-0.8i', -1.595, -1.595);                         // se saca todo: plato vacio
    e.leer('-1.0i', '-0.6i', -0.555, -0.555, 0);             // negativo -> 0 (cualquier negativo): tara quitada
    assert.equal(e.eventos.at(-1), 'TARA_BORRADA');
    assert.equal(e.det.estado().taraKg, 0);
    e.leer(1.04, 1.04, 0);                                   // con el recipiente arriba se vuelve a tarar: 1,040
    assert.equal(e.det.estado().taraKg, 1.04);
});

// Desde 2026-12-11 (captura de SM) el negativo no baja la tara: una tara de mas se corrige con «No hay tara» y levantando la bolsa.
test('una tara de mas no baja sola con un negativo menor; «No hay tara» y la bolsa levantada la dejan bien', () => {
    const e = crear();
    e.leer('0.3i', 0.555, 0.555, 0);                         // tara de 0,555
    e.leer('-0.3i', '0i', '0.6i', 1.04, 1.04, 0);            // la balanza la borro sin que el POS lo viera y se taro 1,040
    assert.equal(e.det.estado().taraKg, 1.595);
    e.leer('-0.5i', -1.04, -1.04);                           // -1,040: igual a levantar una de dos bolsas, no la baja
    assert.equal(e.det.estado().taraKg, 1.595);
    e.det.quitarTara();
    e.leer(-1.04, -1.04);                                    // sin tara guardada, el negativo quieto se adopta
    assert.equal(e.det.estado().taraKg, 1.04);
    e.leer(0);                                               // TARA con el plato vacio: se borra
    assert.equal(e.det.estado().taraKg, 0);
});

test('levantar una sola de dos bolsas taradas no baja la tara; el negativo mas hondo la sube o la ajusta 5 g', () => {
    const e = crear();
    e.leer('0.3i', 0.56, 0.56, 0, '0.3i', 0.555, 0.555, 0);  // dos bolsas taradas: 1,115
    assert.equal(e.det.estado().taraKg, 1.115);
    e.leer('-0.3i', -0.56, -0.56, '-0.2i', 0, 0);            // se levanta y se vuelve a apoyar una sola
    assert.equal(e.det.estado().taraKg, 1.115);
    e.leer('-0.8i', -1.11, -1.11);                           // plato vacio: ajusta el paso de 5 g de la suma
    assert.equal(e.det.estado().taraKg, 1.11);
});

// TARA con la balanza callada (2026-12-11): positivo inestable, 1 a 5 s sin lecturas validas y cero estable.
test('TARA con la balanza callada: positivo inestable + silencio + cero estable pone la tara', () => {
    const e = crear();
    e.leer('0.4i', '0.555i');
    e.esperar(3250);                                         // la balanza no manda lecturas mientras tara
    e.leer(0);
    assert.equal(e.eventos.at(-1), 'TARA');
    assert.equal(e.det.estado().taraKg, 0.555);
});

test('silencio de menos de 1 s o de mas de 5 s, o cero inestable despues del silencio: no es tara', () => {
    for (const [hueco, cero] of [[500, 0], [6000, 0], [3000, '0i']]) {
        const e = crear();
        e.leer('0.4i', '0.555i');
        e.esperar(hueco);
        e.leer(cero);
        assert.equal(e.det.estado().taraKg, 0, 'hueco ' + hueco + ' cero ' + cero);
    }
});

// Captura real de Servidor SM (Ctrl+Alt+T, 2026-12-11): cada TARA se ve al apretarla y con el valor de la balanza.
test('captura de Servidor SM: todas las taras al apretar TARA, sin bajar al levantar una de dos bolsas', () => {
    const lineas = fs.readFileSync(path.join(__dirname, 'fixtures', 'systel-sm-20261211.tsv'), 'utf8').split(/\r?\n/)
        .filter((l) => /^\d/.test(l)).map((l) => l.split('\t'));
    const reloj = { t: 0, epoch: 1_800_000_000_000 };
    const e = crear(null, reloj);
    const tara = {};
    lineas.forEach(([ms, peso, ei]) => {
        reloj.t = 1000 + Number(ms);
        e.det.registrarLectura({ peso: Number(peso), inestable: ei === 'i' });
        tara[ms] = e.det.estado().taraKg;
    });
    const esperado = { 2973: 0.56, 10977: 1.115, 14991: 1.11, 26482: 1.11, 32722: 1.665, 45232: 1.67, 55481: 0,
        60237: 0.555, 67727: 1.11, 74230: 1.665, 83221: 1.67, 87734: 0, 92733: 0.555, 97731: 1.11, 105226: 1.67, 113473: 0 };
    Object.entries(esperado).forEach(([ms, kg]) => assert.equal(tara[ms], kg, 'a los ' + ms + ' ms'));
});

test('sacar el producto de golpe (el cero llega inestable) no es tarar: no suma', () => {
    const e = crear();
    tararBolsa(e);
    e.leer('0.4i', 0.555, 0.555, '0i', 0);
    assert.equal(e.det.estado().taraKg, 0.01);
});

test('un negativo a medio levantar no baja la tara si despues se ve el plato vacio, ni un paso de 5 g la toca', () => {
    const e = crear();
    e.leer('0.5i', 0.8, 0.8, 0);
    e.leer('-0.1i', -0.3, -0.3, '-0.6i', -0.8, -0.8, '-0.4i', 0, 0);
    assert.equal(e.det.estado().taraKg, 0.8);
    e.leer(-0.005, -0.005, -0.005, 0);
    assert.equal(e.det.estado().taraKg, 0.8);
});

// Tara quitada con lecturas inestables en el medio (2026-12-11, caso real de Servidor SM: la tara seguia despues de quitarla).
// Tara de 1,040 puesta y la bolsa afuera: el plato vacio muestra -1,040.
function tararYSacarBolsa(e) {
    e.leer('0.5i', '1.04i', 1.04, 1.04, 1.04, 0, 0, 0);
    e.leer('0i', '-0.5i', '-1.04i', -1.04, -1.04, -1.04, -1.04);
    assert.equal(e.det.estado().taraKg, 1.04);
}

test('tara quitada: el caso limpio (-1,040 quieto -> 0 quieto) la borra', () => {
    const e = crear();
    tararYSacarBolsa(e);
    e.leer(0, 0);
    assert.equal(e.det.estado().taraKg, 0);
    assert.equal(e.eventos.at(-1), 'TARA_BORRADA');
});

test('tara quitada con un instante inestable al apretar la tecla (en el negativo o en el primer cero) la borra igual', () => {
    for (const secuencia of [['-1.04i', 0, 0, 0], ['0i', 0, 0], ['0i', '0i', 0, 0], ['-1.04i', '0i', 0, 0]]) {
        const e = crear();
        tararYSacarBolsa(e);
        e.leer(...secuencia);
        assert.equal(e.det.estado().taraKg, 0, JSON.stringify(secuencia));
        assert.equal(e.eventos.at(-1), 'TARA_BORRADA', JSON.stringify(secuencia));
    }
});

test('tara quitada con el negativo oscilando un paso de 5 g la borra', () => {
    const e = crear();
    e.leer('0.5i', '1.04i', 1.04, 1.04, 1.04, 0, 0, 0);
    e.leer('0i', '-1.04i', -1.04, -1.035, -1.04, -1.035, 0, 0);
    assert.equal(e.det.estado().taraKg, 0);
});

test('volver a apoyar la bolsa (pasa por pesos intermedios hasta 0) no borra la tara', () => {
    const e = crear();
    tararYSacarBolsa(e);
    e.leer('-0.6i', '0.1i', '0i', 0, 0, 0);
    assert.equal(e.det.estado().taraKg, 1.04);
});

test('un hueco en las lecturas (pantalla sin leer la balanza) no se toma como tara quitada', () => {
    const e = crear();
    tararYSacarBolsa(e);
    e.esperar(3000);
    e.leer(0, 0, 0);
    assert.equal(e.det.estado().taraKg, 1.04);
});

test('quitarTara: el operador avisa que no hay tara; queda en 0, se borra del almacenamiento y no advierte', () => {
    const almacenamiento = almacen();
    const e = crear({ storage: almacenamiento, storageKey: 'k' });
    tararYSacarBolsa(e);
    assert.ok(almacenamiento.datos.k);
    assert.equal(e.det.quitarTara().evento, 'TARA_BORRADA');
    assert.equal(e.det.estado().taraKg, 0);
    assert.equal(almacenamiento.datos.k, undefined);
    e.leer('0.4i', 0.8, 0.8);
    assert.deepEqual(e.registrar(), { regla: '', taraKg: 0 });
    assert.equal(e.det.quitarTara().evento, null);
});

// Tara que no se vio poner (2026-12-11, Servidor SM): sin tara guardada, el negativo quieto del plato vacio la revela.
test('sin tara guardada, un negativo quieto (bolsa levantada) se adopta como la tara de la balanza', () => {
    const e = crear();
    e.leer(0, 0, '-0.4i', -1.04, -1.04);
    assert.equal(e.eventos.at(-1), 'TARA');
    assert.equal(e.det.estado().taraKg, 1.04);
    e.leer('-0.5i', '0.3i', 0, 0);                 // vuelve a apoyar la bolsa (pasa por intermedios): la tara sigue
    assert.equal(e.det.estado().taraKg, 1.04);
});

test('sin tara guardada, un negativo suelto, inestable o de un paso de 5 g no se adopta', () => {
    const e = crear();
    e.leer(0, -0.005, -0.005, 0, '-0.3i', '-0.3i', 0, -0.02, 0);
    assert.equal(e.det.estado().taraKg, 0);
});

test('sincronizar: la tara que detecta una pantalla la toma otra de la misma PC (misma clave en localStorage)', () => {
    const almacenamiento = almacen();
    const reloj = { t: 1000, epoch: 1_800_000_000_000 };
    const pos = crear({ storage: almacenamiento, storageKey: 'carnisys-tara-balanza' }, reloj);
    const carga = crear({ storage: almacenamiento, storageKey: 'carnisys-tara-balanza' }, reloj);
    pos.leer('0.5i', 1.04, 1.04, 0);
    assert.equal(pos.det.estado().taraKg, 1.04);
    assert.equal(carga.det.sincronizar().evento, 'TARA');
    assert.equal(carga.det.estado().taraKg, 1.04);
    assert.equal(carga.det.sincronizar().evento, null);   // sin cambios no hace nada
    pos.det.quitarTara();
    assert.equal(carga.det.sincronizar().evento, 'TARA_BORRADA');
    assert.equal(carga.det.estado().taraKg, 0);
});

test('diagnostico: una linea por lectura con peso, estable/inestable, tara guardada y evento', () => {
    const e = crear({ lecturasDiagnostico: 3 });
    e.leer('0.5i', 1.04, 1.04, 0);
    const lineas = e.det.diagnostico().split('\n');
    assert.equal(lineas.length, 3);
    assert.equal(lineas.at(-1), '500\t0.000\te\t1.040\tTARA');
});
