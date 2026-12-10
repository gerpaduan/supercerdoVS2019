// Tests del envio de advertencias de tara al servidor (WebCore/wwwroot/Scripts/app/pos-tara-registro.js).
// Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-tara-registro.js'), 'utf8');

// Carga el script con un fetch falso y devuelve el cuerpo que se mandaria al servidor por una advertencia.
function enviar(evento) {
    const enviados = [];
    const window = {
        fetch: (url, opciones) => { enviados.push(JSON.parse(opciones.body)); return Promise.resolve(); }
    };
    vm.runInNewContext(SCRIPT, { window, document: { querySelector: () => null }, Date, JSON, Math, Number, String });
    window.POSTaraRegistro.create({ habilitado: true, url: '/x', pantalla: 'VENTA', idSucursalPOS: 2 }).onAdvertencia(evento);
    return enviados[0];
}

test('el codigo del producto viaja como texto aunque el POS lo tenga como numero', () => {
    // El DTO del servidor (TaraBalanzaLineaRequest.Codigo) es string: con un numero el pedido entero se rechazaba sin error.
    const cuerpo = enviar({
        regla: 'TARA_CONSUMIDA', motivo: 'CONFIRMADA', confirmacion: 'ESPACIO', taraKg: 0.01, t: Date.now(),
        linea: { codigo: 1, kg: 2, clientId: null }
    });
    assert.equal(cuerpo.lineas[0].codigo, '1');
});

test('una advertencia descartada viaja sin lineas', () => {
    const cuerpo = enviar({ regla: 'TARA_CONSUMIDA', motivo: 'DESCARTADA', taraKg: 2.01, t: Date.now() });
    assert.equal(cuerpo.lineas.length, 0);
});
