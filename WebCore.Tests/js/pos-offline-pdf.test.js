// Tests del PDF de la venta sin conexion (WebCore/wwwroot/Scripts/app/pos-offline-pdf.js, 2026-12-19).
// Validan que el archivo sea un PDF bien formado (cabecera, tabla xref con desplazamientos exactos, paginas) y su contenido.
// Corren con:  node --test WebCore.Tests/js/*.test.js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const path = require('node:path');

const Pdf = require(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-offline-pdf.js'));

const VENTA = {
    clientId: 'abcdef12-0000-4000-8000-000000000000',
    fecha: new Date(2026, 11, 19, 10, 5),
    formaPago: 'Efectivo',
    efectivoMixto: 0,
    lineas: [
        { nombre: 'Asado ñandú (especial)', cantKg: 1.5, precioKg: 10000 },
        { nombre: 'Chorizo', cantKg: 2, precioKg: 4500 }
    ],
    total: 24000,
    pagaCon: 30000,
    vuelto: 6000,
    vendedor: 'Prueba Cajero',
    observaciones: 'Entregar a las 18 hs'
};

// Texto del PDF como "binary string" (un caracter por byte), igual que lo arma el modulo.
function comoTexto(bytes) {
    let s = '';
    for (let i = 0; i < bytes.length; i++) s += String.fromCharCode(bytes[i]);
    return s;
}

test('es un PDF bien formado: cabecera, fin y tabla xref con los desplazamientos exactos', () => {
    const texto = comoTexto(Pdf.construir(VENTA, { negocio: 'MI NEGOCIO' }));
    assert.ok(texto.startsWith('%PDF-1.4\n'));
    assert.ok(texto.endsWith('%%EOF\n'));

    const inicio = Number(/startxref\n(\d+)\n%%EOF/.exec(texto)[1]);
    assert.equal(texto.substr(inicio, 5), 'xref\n');

    // Cada entrada de la tabla apunta justo al "N 0 obj" de su objeto.
    const entradas = texto.substring(inicio).match(/^\d{10} 00000 n $/gm);
    assert.ok(entradas.length >= 6);
    entradas.forEach((e, i) => {
        const desplazamiento = Number(e.substring(0, 10));
        assert.equal(texto.substr(desplazamiento, String(i + 1).length + 6), (i + 1) + ' 0 obj');
    });
    assert.match(texto, /\/Size (\d+) \/Root 1 0 R/);
});

test('/Length de cada contenido coincide con los bytes entre stream y endstream', () => {
    const texto = comoTexto(Pdf.construir(VENTA, {}));
    const re = /<< \/Length (\d+) >>\nstream\n([\s\S]*?)\nendstream/g;
    let m, vistos = 0;
    while ((m = re.exec(texto))) { assert.equal(Number(m[1]), m[2].length); vistos++; }
    assert.ok(vistos >= 1);
});

test('lleva los datos de la venta: numero OFF, fecha, vendedor, productos, total, pago y vuelto', () => {
    const l = Pdf.lineas(VENTA, { negocio: 'MI NEGOCIO', slogan1: 'Carnes', slogan3: '-' }).map(x => x.texto).join('\n');
    assert.match(l, /MI NEGOCIO/);
    assert.match(l, /Carnes/);
    assert.match(l, /Nro\. T\. OFF-ABCDEF12/);
    assert.match(l, /Fecha: 19\/12\/2026 {3}Hora: 10:05/);
    assert.match(l, /Cliente: Consumidor Final/);
    assert.match(l, /Vendedor: Prueba Cajero/);
    assert.match(l, /Forma de pago: Efectivo/);
    assert.match(l, /Observacion: Entregar a las 18 hs/);
    assert.match(l, /Chorizo +2,000 +4\.500,00 +9\.000,00/);
    assert.match(l, /TOTAL +24\.000,00/);
    assert.match(l, /Pago +30\.000,00/);
    assert.match(l, /Vuelto +6\.000,00/);
    assert.ok(!/\n-\n|^-$/m.test(l), 'el slogan "-" no se imprime');
});

test('ocultarEncabezado no imprime negocio ni slogans; sin pago no hay Pago ni Vuelto', () => {
    const venta = Object.assign({}, VENTA, { pagaCon: 0, vuelto: 0 });
    const l = Pdf.lineas(venta, { negocio: 'MI NEGOCIO', ocultarEncabezado: true }).map(x => x.texto).join('\n');
    assert.ok(!/MI NEGOCIO/.test(l));
    assert.ok(!/Vuelto/.test(l));
});

test('pago mixto muestra la parte en efectivo', () => {
    const l = Pdf.lineas(Object.assign({}, VENTA, { formaPago: 'Debito', efectivoMixto: 5000 }), {}).map(x => x.texto).join('\n');
    assert.match(l, /Forma de pago: Debito \(Efectivo 5\.000,00\)/);
});

test('los parentesis, la barra y las letras fuera de Latin-1 no rompen el PDF', () => {
    const venta = Object.assign({}, VENTA, { lineas: [{ nombre: 'A (b) \\ c \u20AC', cantKg: 1, precioKg: 1 }], total: 1 });
    const texto = comoTexto(Pdf.construir(venta, {}));
    assert.ok(texto.indexOf('(A \\(b\\) \\\\ c ?') >= 0);
    // Una sola pagina, con su tabla xref intacta.
    assert.match(texto, /\/Count 1 /);
});

test('una venta con muchos productos pasa a varias paginas y la cuenta de /Kids coincide', () => {
    const lineas = [];
    for (let i = 0; i < 150; i++) lineas.push({ nombre: 'Producto ' + i, cantKg: 1, precioKg: 100 });
    const texto = comoTexto(Pdf.construir(Object.assign({}, VENTA, { lineas, total: 15000 }), {}));
    const cuenta = Number(/\/Count (\d+) /.exec(texto)[1]);
    assert.ok(cuenta >= 3);
    assert.equal((texto.match(/\/Type \/Page \//g) || []).length, cuenta);
    const inicio = Number(/startxref\n(\d+)\n%%EOF/.exec(texto)[1]);
    assert.equal(texto.substr(inicio, 5), 'xref\n');
});
