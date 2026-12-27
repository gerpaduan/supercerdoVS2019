// Direccion de vuelta de los enlaces data-volver (wwwroot/Scripts/app/volver-al-origen.js).
const test = require('node:test');
const assert = require('node:assert');
const { conVuelta, claveRegistro } = require('../../WebCore/wwwroot/Scripts/app/volver-al-origen.js');

const BASE = 'http://local/Stock?idSucursal=2';

test('agrega la direccion del listado con sus filtros', () => {
    const enlace = conVuelta('/Stock/Editar/5?tipoCompra=Ingreso%20Stock', '/Stock?idSucursal=2&producto=a%C3%B1o', BASE);
    const url = new URL(enlace, BASE);
    assert.equal(url.pathname, '/Stock/Editar/5');
    assert.equal(url.searchParams.get('tipoCompra'), 'Ingreso Stock');
    assert.equal(url.searchParams.get('returnUrl'), '/Stock?idSucursal=2&producto=a%C3%B1o');
});

test('pisa la vuelta anterior en vez de acumularla', () => {
    const enlace = conVuelta(conVuelta('/Compras/Editar/7', '/Compras?a=1', BASE), '/Compras?a=2', BASE);
    assert.deepEqual(new URL(enlace, BASE).searchParams.getAll('returnUrl'), ['/Compras?a=2']);
});

test('el registro es el mismo con o sin vuelta', () => {
    const enlace = conVuelta('/Compras/ModificarCompra/7?origen=layout', '/Compras', BASE);
    assert.equal(claveRegistro(enlace, BASE), claveRegistro('/Compras/ModificarCompra/7?origen=layout', BASE));
    assert.notEqual(claveRegistro(enlace, BASE), claveRegistro('/Compras/ModificarCompra/70?origen=layout', BASE));
});
