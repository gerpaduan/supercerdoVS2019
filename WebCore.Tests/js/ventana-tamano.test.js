// Tests de la eleccion del ancla de los botones − / + de tamano de ventana (WebCore/wwwroot/Scripts/app/ventana-tamano.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js/*.test.js
// buscarAncla decide ANTES de que boton se inserta el par; el script se carga en un sandbox (vm) con un document minimo.
// Regresion 2026-11-24: con SQL Server los borradores genericos estan apagados (no hay boton «sin guardar») y el par −/+ no aparecia en SM / San Lorenzo.
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'ventana-tamano.js'), 'utf8');
const sandbox = { document: { addEventListener() {} } };
sandbox.window = sandbox;
sandbox.top = sandbox; // el script no corre dentro de un iframe (window !== window.top)
vm.createContext(sandbox);
vm.runInContext(SCRIPT, sandbox);
const { buscarAncla } = sandbox.VentanaTamano;

// Arma un "buscar" que solo conoce los selectores indicados; closest() devuelve null salvo que se pida un envoltorio .ex-ctl.
function pantallaCon(selectores, envoltorios = {}) {
    return (selector) => {
        if (!selectores.includes(selector)) return null;
        return { id: selector, closest: (css) => (css === '.ex-ctl' ? envoltorios[selector] || null : null) };
    };
}

test('con el boton «Movimientos sin guardar» (Postgres) el par va antes de ese boton', () => {
    const ancla = buscarAncla(pantallaCon(['#btnVerBorradoresMovimientos', '#btnPantallaCompleta']));
    assert.equal(ancla.referencia.id, '#btnVerBorradoresMovimientos');
});

test('sin borradores (SQL Server) el par va antes de «Pantalla completa»: Movimientos, Stock y Elaborados', () => {
    const ancla = buscarAncla(pantallaCon(['#btnPantallaCompleta']));
    assert.equal(ancla.referencia.id, '#btnPantallaCompleta');
    assert.equal(ancla.enExistencia, false);
});

test('Existencia sin borradores sigue anclando en el bloque Excel / PDF, no en pantalla completa', () => {
    const envoltorio = { id: 'ex-ctl-excel' };
    const ancla = buscarAncla(pantallaCon(['#btnExcelExistencia'], { '#btnExcelExistencia': envoltorio }));
    assert.equal(ancla.referencia, envoltorio);
    assert.equal(ancla.enExistencia, true);
});

test('el panel de stock del destino (Existencia en modo movimiento) no lleva el par', () => {
    assert.equal(buscarAncla(pantallaCon(['.ex-modo-mov', '#btnPantallaCompleta'])), null);
});

test('pantallas sin ninguno de los botones (listados, POS, Expendio) no tienen ancla en su barra', () => {
    assert.equal(buscarAncla(pantallaCon([])), null);
});

// ---------- decidirAplica: cuando una ventana es independiente (marco, franja y −/+) ----------
// Regresion 2026-11-24: una ventana abierta por el menu / «Abrir en ventana» desde la app instalada (Chrome la trata como app: standalone) no mostraba el
// marco porque se la descartaba por no ser una app de Utilidades; la misma ventana abierta desde una pestana normal si lo mostraba.
const { decidirAplica } = sandbox.VentanaTamano;
const base = { enPos: false, enApp: false, appIndependiente: false, modoVentana: false, embebida: false, conOpener: false };
const con = (cambios) => decidirAplica({ ...base, ...cambios });

test('ventana abierta por nosotros (modo ventana) desde una pestana normal: es independiente', () => {
    assert.equal(con({ modoVentana: true }), true);
});

test('ventana abierta por nosotros (modo ventana) que Chrome trata como app instalada: tambien (el caso de «Movimientos»)', () => {
    assert.equal(con({ modoVentana: true, enApp: true, appIndependiente: false }), true);
});

test('emergente embebida con opener: es independiente, tambien si Chrome la trata como app instalada', () => {
    assert.equal(con({ embebida: true, conOpener: true }), true);
    assert.equal(con({ embebida: true, conOpener: true, enApp: true }), true);
});

test('embebida sin opener y sin app: no (por ejemplo un panel o una pagina embebida suelta)', () => {
    assert.equal(con({ embebida: true }), false);
});

test('app instalada de Utilidades (marca __appIndependiente): es independiente', () => {
    assert.equal(con({ enApp: true, appIndependiente: true }), true);
});

test('app general CarniSys abierta normalmente (standalone, sin marca ni nombre de ventana): no lleva marco', () => {
    assert.equal(con({ enApp: true, appIndependiente: false }), false);
});

test('pestana normal: no es independiente', () => {
    assert.equal(con({}), false);
});

test('carga dentro del POS (iframe): nunca, aunque este en modo ventana', () => {
    assert.equal(con({ enPos: true, modoVentana: true }), false);
    assert.equal(con({ enPos: true, enApp: true, appIndependiente: true }), false);
});

// ---------- decidirReaplicar y el ancho al tocar − / + (2026-12-31) ----------
test('el ancho recordado no se reaplica en la app instalada (lo recuerda Chrome); si en las ventanas que abrimos nosotros, tambien desde la app', () => {
    const { decidirReaplicar } = sandbox.VentanaTamano;
    assert.equal(decidirReaplicar({ ...base, enApp: true, appIndependiente: true }), false);
    // regresion: las apps instaladas tambien llevan html.modo-ventana, y al reabrir crecian solas
    assert.equal(decidirReaplicar({ ...base, enApp: true, appIndependiente: true, modoVentana: true }), false);
    assert.equal(decidirReaplicar({ ...base, enApp: true, appIndependiente: true, modoVentana: true, abiertaPorNosotros: true }), true);
    assert.equal(decidirReaplicar({ ...base, modoVentana: true, abiertaPorNosotros: true }), true);
});

// Carga la pantalla entera con una ventana simulada y toca un boton; devuelve [izquierda, ancho] final.
function tocar(boton, { screenX, outerWidth, veces = 1, name = 'carnisys-trabajo-app', recordado }) {
    const almacen = () => { const d = {}; return { getItem: (k) => d[k] ?? null, setItem: (k, v) => { d[k] = v; } }; };
    const alTocar = {};
    const grupo = { setAttribute() {}, addEventListener() {}, querySelector: (s) => ({ addEventListener: (_, f) => { alTocar[s] = f; } }) };
    let alCargar;
    const w = {
        screenX, outerWidth, screenY: 0, outerHeight: 800, screen: { availLeft: 0, availWidth: 1536 }, navigator: {}, location: { pathname: '/Stock/Index' },
        __appIndependiente: true, matchMedia: () => ({ matches: true }), localStorage: almacen(), sessionStorage: almacen(), setTimeout: (f) => f(),
        resizeTo(a) { w.outerWidth = a; }, moveTo(x) { w.screenX = x; },
        document: {
            addEventListener: (tipo, f) => { if (tipo === 'DOMContentLoaded') alCargar = f; }, querySelector: (s) => (s === '.vt-lugar' ? {} : null), querySelectorAll: () => [],
            documentElement: { classList: { contains: () => false } }, body: { classList: { contains: () => false } }, createElement: () => grupo,
        },
    };
    if (recordado) w.localStorage.setItem('carnisys-ventana-nivel-stock', JSON.stringify({ ratio: recordado }));
    w.name = name;
    w.window = w.top = w.parent = w;
    vm.runInNewContext(SCRIPT, w);
    alCargar();
    w.VentanaTamano.ponerEnFranja({ appendChild() {} });
    for (let i = 0; i < veces; i++) alTocar[boton]();
    return [w.screenX, w.outerWidth];
}

test('con la ventana a la derecha crece hacia la izquierda con el borde derecho fijo', () => {
    assert.deepEqual(tocar('.vt-mas', { screenX: 768, outerWidth: 768 }), [691, 845]);
});

test('con la ventana contra el borde izquierdo (app recien abierta a la mitad) crece hacia la derecha, hasta el ancho de la pantalla', () => {
    assert.deepEqual(tocar('.vt-mas', { screenX: 0, outerWidth: 768 }), [0, 845]);
    assert.deepEqual(tocar('.vt-mas', { screenX: 0, outerWidth: 768, veces: 15 }), [0, 1536]);
});

test('− achica un 10 % con el borde derecho fijo', () => {
    assert.deepEqual(tocar('.vt-menos', { screenX: 0, outerWidth: 768 }), [77, 691]);
});

test('al reabrir la app instalada no crece sola; una ventana abierta por el menu si recupera el ancho recordado', () => {
    assert.deepEqual(tocar('.vt-mas', { screenX: 0, outerWidth: 922, veces: 0, recordado: 1.2 }), [0, 922]);
    assert.deepEqual(tocar('.vt-mas', { screenX: 1024, outerWidth: 512, veces: 0, recordado: 1.2, name: 'carnisys-trabajo-menu-stock' }), [922, 614]);
});

// ---------- calcularDesplazamiento: los botones quedan en el mismo punto de la pantalla ----------
test('si el par se corrio, se lo devuelve al punto donde estaba; sin salirse de la ventana', () => {
    const { calcularDesplazamiento } = sandbox.VentanaTamano;
    const calcular = (...a) => ({ ...calcularDesplazamiento(...a) });
    const lugar = { left: 780, top: 8, width: 68, height: 24 }, ventana = { w: 850, h: 700 };
    assert.deepEqual(calcular({ x: 700, y: 8 }, { x: 780, y: 8 }, lugar, ventana), { x: -80, y: 0 });
    assert.deepEqual(calcular({ x: 780, y: 8 }, { x: 780, y: 8 }, lugar, ventana), { x: 0, y: 0 });
    assert.deepEqual(calcular({ x: 900, y: 8 }, { x: 780, y: 8 }, lugar, ventana), { x: 2, y: 0 });
});
