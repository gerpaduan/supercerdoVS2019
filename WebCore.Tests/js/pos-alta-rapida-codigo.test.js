// Tests de cuando el POS ofrece dar de alta un codigo inexistente (WebCore/wwwroot/Scripts/app/pos-product.js):
// solo si el codigo son digitos. Corren con el runner de Node, sin dependencias:  node --test WebCore.Tests/js
'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const SCRIPT = fs.readFileSync(path.join(__dirname, '..', '..', 'WebCore', 'wwwroot', 'Scripts', 'app', 'pos-product.js'), 'utf8');

// jQuery minimo: recuerda las clases y el valor de cada selector (lo unico que mira la sugerencia);
// cualquier otro metodo no hace nada y sigue encadenando.
function crearJQuery(codigo) {
    const elementos = {};
    const $ = (selector) => {
        if (elementos[selector]) return elementos[selector];
        const clases = new Set(['d-none']);
        const elemento = new Proxy({}, {
            get: (_, metodo) => {
                if (metodo === 'length') return 0;
                if (metodo === 'hasClass') return (clase) => clases.has(clase);
                if (metodo === 'addClass') return (clase) => { clases.add(clase); return elemento; };
                if (metodo === 'removeClass') return (clase) => { clases.delete(clase); return elemento; };
                if (metodo === 'val') return (nuevo) => (nuevo === undefined ? (selector === '#inputCodigo' ? codigo : '') : elemento);
                return () => elemento;
            }
        });
        elementos[selector] = elemento;
        return elemento;
    };
    // El servidor siempre contesta "no existe".
    $.ajax = (opciones) => { opciones.success({ success: false, message: 'Sin coincidencias' }); return { readyState: 4 }; };
    return $;
}

// Busca un codigo inexistente (como al apretar Enter) y dice si quedo ofrecida el alta.
function ofreceAlta(codigo) {
    const $ = crearJQuery(codigo);
    const window = { jQuery: $, POS_ALTA_RAPIDA_HABILITADA: true, buscarProductoUrl: '/x' };
    vm.runInNewContext(SCRIPT, {
        window, jQuery: $, $, console, setTimeout, clearTimeout,
        document: { querySelector: () => null, getElementById: () => null, addEventListener: () => {} }
    });
    const pos = window.POSProduct.create({ calculateSubtotal: () => null });
    pos.finishTyping(codigo);
    return pos.isSugerenciaAltaVisible();
}

test('un codigo inexistente de solo digitos ofrece el alta', () => {
    for (const codigo of ['123', ' 123 ', '7790001000019', '0012']) {
        assert.equal(ofreceAlta(codigo), true, codigo);
    }
});

test('con punto, coma, letras o signos no ofrece el alta', () => {
    for (const codigo of ['1.5', '12.', '.5', '1,5', '12A', 'ABC', '-5', '1 2', '1E3']) {
        assert.equal(ofreceAlta(codigo), false, codigo);
    }
});
