// Un borrador de un registro ya guardado se carga sobre ESE registro, no como uno nuevo (docs/DECISIONS.md, 2026-12-24 (g)).
// Corre el borrador-generico.js real con red, URL y carteles simulados.
//   node --test WebCore.Tests/js/borrador-de-registro-guardado.test.js
const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');

const FUENTE = fs.readFileSync(path.join(__dirname, '../../WebCore/wwwroot/Scripts/app/borrador-generico.js'), 'utf8');
const ORIGEN = 'http://prueba.local';

// Elemento minimo: guarda hijos y escuchas para poder tocar el boton «Cargar» de la lista.
function elemento(tag) {
    return {
        tag, hijos: [], escuchas: {}, style: {}, classList: { toggle() { } }, disabled: false, _texto: '',
        get textContent() { return this._texto; },
        set textContent(v) { this._texto = v; this.hijos = []; },
        appendChild(h) { this.hijos.push(h); return h; },
        addEventListener(ev, fn) { this.escuchas[ev] = fn; }
    };
}
function buscar(nodo, cond) {
    if (cond(nodo)) return nodo;
    for (const h of nodo.hijos) { const r = buscar(h, cond); if (r) return r; }
    return null;
}
const vaciar = () => new Promise(r => setTimeout(r, 10));

function abrir(t, { pagina, idRegistro = 0, cambios = false, lineas = 0, borradores, urlRegistro = id => '/Compras/Editar?id=' + id }) {
    const cont = elemento('div');
    const $ = sel => ({
        length: 1, get: () => sel === '#contenedorBorradoresGenerico' ? cont : null,
        text() { return this; }, toggleClass() { return this; }, modal() { return this; }
    });
    const inicial = new URL(pagina, ORIGEN);
    const p = { llamadas: [], carteles: [], aplicado: null, cambios };
    const location = { origin: ORIGEN, href: inicial.href, search: inicial.search };
    p.location = location;
    const window = {
        jQuery: $, location, addEventListener() { }, crypto: { randomUUID: () => 'nuevo' },
        history: { state: null, replaceState: (_, __, url) => { location.href = ORIGEN + url; location.search = new URL(url, ORIGEN).search; } }
    };
    const timers = [];
    const sandbox = {
        window, document: { querySelector: () => null, createElement: elemento }, console, Promise, URL, URLSearchParams, setTimeout, clearTimeout,
        setInterval: () => 0, clearInterval() { },
        Swal: { fire: o => { p.carteles.push(o); return Promise.resolve({ isConfirmed: true }); } },
        fetch: (url, op) => {
            const cuerpo = JSON.parse(op.body);
            p.llamadas.push({ url, cuerpo });
            const r = url === '/listar' ? { ok: true, pendientes: borradores }
                : url === '/recuperar' ? { ok: true, clientId: 'c1', idRegistro: borradores[0].idRegistro, payload: { de: 'borrador' } } : { ok: true };
            return Promise.resolve({ json: () => Promise.resolve(r) });
        }
    };
    vm.runInNewContext(FUENTE, sandbox);
    p.b = window.BorradorGenerico.crear({
        modulo: 'COMPRA', habilitado: true, urls: { guardar: '/guardar', listar: '/listar', recuperar: '/recuperar' },
        obtenerIdSucursal: () => 19, obtenerIdRegistro: () => idRegistro, hayFormularioCargado: () => lineas > 0,
        hayCambios: () => p.cambios, urlRegistro, aplicarPayload: x => { p.aplicado = x; }
    });
    p.tocarCargar = async () => {
        p.b.abrirModalBorradores(); await vaciar();
        buscar(cont, n => n.tag === 'button' && n._texto === 'Cargar').escuchas.click({ stopPropagation() { } });
        await vaciar();
    };
    p.recuperado = () => p.llamadas.some(l => l.url === '/recuperar');
    return p;
}
const deCompra = { id: 7, idRegistro: 55, puedeCargar: true };
const deAlta = { id: 8, idRegistro: null, puedeCargar: true };

test('desde una carga nueva abre el registro original y no toca el borrador todavia', async t => {
    const p = abrir(t, { pagina: '/Compras/Editar?ventana=1&idUsuarioCreador=3&tipoCompra=x', cambios: true, borradores: [deCompra] });
    await p.tocarCargar();
    assert.equal(p.location.href, '/Compras/Editar?id=55&ventana=1&idUsuarioCreador=3&borrador=7&borradorSucursal=19');
    assert.equal(p.recuperado(), false);
    assert.equal(p.aplicado, null);
});

test('mirando otro registro sin cambios tambien lo abre; con trabajo a medio hacer, no', async t => {
    const mirando = abrir(t, { pagina: '/Compras/Editar/9', idRegistro: 9, lineas: 2, borradores: [deCompra] });
    await mirando.tocarCargar();
    assert.match(mirando.location.href, /id=55/);

    const trabajando = abrir(t, { pagina: '/Compras/Editar', lineas: 2, cambios: true, borradores: [deCompra] });
    await trabajando.tocarCargar();
    assert.equal(trabajando.carteles[0].title, 'Hay un formulario en pantalla');
    assert.equal(trabajando.location.href, ORIGEN + '/Compras/Editar');
});

test('embebida no navega: avisa y el borrador queda en la lista', async t => {
    const p = abrir(t, { pagina: '/Ventas/POS', cambios: true, borradores: [deCompra], urlRegistro: () => null });
    await p.tocarCargar();
    assert.equal(p.carteles[0].title, 'Es de un registro ya guardado');
    assert.equal(p.recuperado(), false);
});

test('un borrador de una carga nueva, o una pantalla sin el gancho, se cargan en el lugar como siempre', async t => {
    const alta = abrir(t, { pagina: '/Compras/Editar', cambios: true, borradores: [deAlta] });
    await alta.tocarCargar();
    assert.deepEqual({ ...alta.aplicado }, { de: 'borrador' });

    const sinGancho = abrir(t, { pagina: '/Movimientos/Editar', cambios: true, borradores: [deCompra], urlRegistro: null });
    await sinGancho.tocarCargar();
    assert.deepEqual({ ...sinGancho.aplicado }, { de: 'borrador' });
});

test('en el registro original: toca Modificar, y al habilitarse carga encima de sus lineas una sola vez', async t => {
    const p = abrir(t, { pagina: '/Compras/Editar?id=55&borrador=7&borradorSucursal=4', idRegistro: 55, lineas: 2, borradores: [deCompra] });
    let clics = 0;
    p.b.iniciarPedido({ disabled: false, click: () => { clics++; } });
    assert.equal(clics, 1);
    p.b.recuperarPedido();
    await vaciar();
    assert.deepEqual({ ...p.aplicado }, { de: 'borrador' });
    assert.equal(p.llamadas.find(l => l.url === '/recuperar').cuerpo.idSucursal, 4, 'la sucursal del borrador, no la del registro');
    assert.equal(p.location.href, ORIGEN + '/Compras/Editar?id=55');

    p.llamadas.length = 0;
    p.b.recuperarPedido();
    await vaciar();
    assert.deepEqual(p.llamadas, []);
});

test('sin poder modificar, o si el borrador es de otro registro, no carga nada', async t => {
    const bloqueado = abrir(t, { pagina: '/Compras/Editar?id=55&borrador=7', idRegistro: 55, borradores: [deCompra] });
    bloqueado.b.iniciarPedido({ disabled: true, click: () => assert.fail('no se puede modificar') });
    assert.equal(bloqueado.carteles[0].title, 'No se puede cargar el borrador');

    const ajeno = abrir(t, { pagina: '/Compras/Editar?id=60&borrador=7', idRegistro: 60, borradores: [deCompra] });
    ajeno.b.recuperarPedido();
    await vaciar();
    assert.equal(ajeno.recuperado(), false);
    assert.equal(ajeno.aplicado, null);
});
