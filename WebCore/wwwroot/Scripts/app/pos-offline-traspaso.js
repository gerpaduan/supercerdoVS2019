/*
 * POS sin conexion: pasar la venta en curso del POS normal a la pantalla sin conexion (2026-11-27).
 * Funciones puras (sin DOM): las usa pos-offline-online.js (arma el traspaso al cortarse la conexion) y se prueban con Node
 * (WebCore.Tests/js/pos-offline-traspaso.test.js). Detalle: docs/03-modulos/ventas-y-pos.md "POS sin conexion".
 *
 * Reglas (sin conexion solo se vende a Consumidor Final, sin descuentos ni Cta. Cte.):
 *  - Pasan las lineas activas (no anuladas). Una linea cuyo producto no esta en los precios guardados en la PC se omite.
 *  - Precio: el que tenia la linea (precio de lista antes del recargo por forma de pago). Si coincide con el de la PC queda
 *    como precio de lista (lleva el factor de la forma de pago); si no (codigo generico, etiqueta con precio, lista
 *    cambiada en el medio) se respeta tal cual y sin factor, como las lineas de precio fijo del modo sin conexion.
 *  - Precio de cliente (historial): vuelve al precio de lista de la PC. Descuentos: se quitan.
 *  - Cada cosa que cambia genera un aviso para el cajero, que decide si la pasa igual.
 * El clientId del carrito se conserva: si la venta en realidad ya se habia guardado, el servidor la reconoce al subirla.
 */
(function (root) {
    'use strict';

    // Diferencia maxima para considerar que el precio de la linea es el de lista de la PC (redondeo a centavos).
    var TOLERANCIA_PRECIO = 0.005;

    function esVerdadero(v) { return v === true || v === 1 || v === '1' || v === 'true'; }

    // "$ 1234.50", "1.234,50", 1234.5 -> 1234.5. NaN si no se puede leer.
    function aNumero(v) {
        if (typeof v === 'number') return isFinite(v) ? v : NaN;
        var t = String(v == null ? '' : v).trim().replace(/[^0-9,.\-]/g, '');
        if (t.indexOf(',') >= 0 && t.indexOf('.') >= 0) t = t.replace(/\./g, '').replace(',', '.');
        else if (t.indexOf(',') >= 0) t = t.replace(',', '.');
        var n = parseFloat(t);
        return isFinite(n) ? n : NaN;
    }

    function redondear(n) { return Math.round((Number(n) + Number.EPSILON) * 100) / 100; }

    function factor(catalogo, forma) {
        var f = catalogo && catalogo.factores ? Number(catalogo.factores[forma]) : 1;
        return isFinite(f) && f > 0 ? f : 1;
    }

    function productoPorCodigo(catalogo, codigo) {
        var buscado = String(codigo);
        var lista = (catalogo && catalogo.productos) || [];
        for (var i = 0; i < lista.length; i++) {
            if (lista[i] && String(lista[i].codigo) === buscado) return lista[i];
        }
        return null;
    }

    // Convierte el snapshot del carrito del POS normal (POSDraft.snapshot()) en lineas del POS sin conexion.
    // Devuelve { lineas, avisos, totalAntes, totalEfectivo, clientId }. totalAntes: lo que mostraba el POS normal
    // (subtotales de las lineas activas); totalEfectivo: lo que se cobra sin conexion en efectivo.
    function convertir(snapshot, catalogo) {
        var avisos = [];
        var lineas = [];
        var omitidas = [];
        var conDescuento = false;
        var conPrecioCliente = false;
        var totalAntes = 0;

        // Las lineas anuladas del POS normal tambien pasan (como anuladas): asi queda el registro de que el operador las
        // cargo y anulo (2026-12-01). No cuentan para el total, los descuentos ni los avisos de lo omitido.
        var todas = ((snapshot && snapshot.lineas) || []).filter(function (l) { return !!l; });
        todas.forEach(function (l) {
            var cant = aNumero(l.cant);
            var anulada = esVerdadero(l.anulado);
            var nombre = l.producto || l.descripcion || String(l.codigo || '');
            var producto = productoPorCodigo(catalogo, l.codigo);
            if (anulada) {
                if (!producto || !(cant > 0)) return;
                var precioAnulada = Number(producto.precioKg);
                if (!(precioAnulada > 0)) precioAnulada = aNumero(l.precioOriginal);
                if (!(precioAnulada > 0)) precioAnulada = aNumero(l.precio);
                if (!(precioAnulada > 0)) return;
                lineas.push({
                    codigo: producto.codigo,
                    nombre: producto.nombre || nombre,
                    cantKg: Math.round(cant * 1000) / 1000,
                    precioBase: precioAnulada,
                    origenPrecio: 'catalogo',
                    balanza: esVerdadero(l.balanza),
                    idPesada: l.idPesada || null,
                    anulado: true
                });
                return;
            }
            var subtotal = aNumero(l.subtotal);
            if (isFinite(subtotal)) totalAntes += subtotal;
            if (!producto || !(cant > 0)) { omitidas.push(nombre); return; }

            if (Math.abs(aNumero(l.bonificacion) || 0) > 0.0001) conDescuento = true;

            var precioLinea = aNumero(l.precioOriginal);
            if (!(precioLinea > 0)) precioLinea = aNumero(l.precio);
            var precioLista = Number(producto.precioKg);
            var origen;
            var precioBase;
            if (esVerdadero(l.esHistorica)) {
                conPrecioCliente = true;
                precioBase = precioLista;
                origen = 'catalogo';
            } else if (precioLinea > 0 && Math.abs(precioLinea - precioLista) > TOLERANCIA_PRECIO) {
                precioBase = precioLinea;
                origen = 'etiqueta';
            } else {
                precioBase = precioLista;
                origen = 'catalogo';
            }
            if (!(precioBase > 0)) { omitidas.push(nombre); return; }

            lineas.push({
                codigo: producto.codigo,
                nombre: producto.nombre || nombre,
                cantKg: Math.round(cant * 1000) / 1000,
                precioBase: precioBase,
                origenPrecio: origen,
                balanza: esVerdadero(l.balanza),
                idPesada: l.idPesada || null
            });
        });

        // Cliente: sin conexion solo Consumidor Final.
        var idPersona = Number(snapshot && snapshot.idPersona);
        var idCf = Number(catalogo && catalogo.idConsumidorFinal);
        if (idPersona > 0 && idCf > 0 && idPersona !== idCf) {
            var cliente = String((snapshot && snapshot.razonSocial) || '').trim();
            avisos.push('La venta era para ' + (cliente || 'un cliente') + ': sin conexión se cobra como Consumidor Final.');
        }
        if (conDescuento) avisos.push('Se quitan los descuentos.');
        if (conPrecioCliente) avisos.push('Los precios del cliente pasan al precio de lista.');
        var preseleccion = snapshot && snapshot.formaPagoPreseleccionada;
        var formaPrevia = preseleccion && (preseleccion.tipo || preseleccion);
        if (String(formaPrevia || '').toLowerCase() === 'ctacte') {
            avisos.push('Cuenta corriente no está disponible sin conexión: elegí otra forma de pago.');
        }
        if (omitidas.length) {
            avisos.push('No se pasan (no están en los precios guardados en esta PC): ' + omitidas.join(', ') + '.');
        }

        var fEfectivo = factor(catalogo, 'Efectivo');
        var totalEfectivo = redondear(lineas.filter(function (l) { return !l.anulado; }).reduce(function (s, l) {
            var precio = l.origenPrecio === 'catalogo' ? redondear(l.precioBase * fEfectivo) : l.precioBase;
            return s + precio * l.cantKg;
        }, 0));

        return {
            lineas: lineas,
            // Lineas que se cobran (sin las anuladas): con 0 no hay venta que pasar, solo el registro de lo anulado.
            cantActivas: lineas.filter(function (l) { return !l.anulado; }).length,
            // Comentario de la venta (tope del POS normal: 200).
            observaciones: String((snapshot && snapshot.observaciones) || '').trim().substring(0, 200),
            avisos: avisos,
            totalAntes: redondear(totalAntes),
            totalEfectivo: totalEfectivo,
            clientId: (snapshot && snapshot.clientId) || null
        };
    }

    var api = { convertir: convertir, aNumero: aNumero };
    root.PosOfflineTraspaso = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
