/*
 * POS sin conexion: calculos del carrito con lineas anuladas (2026-12-01). Funciones puras, sin DOM, para poder probarlas
 * en Node (WebCore.Tests/js/pos-offline-carrito.test.js). Las usa pos-offline-app.js.
 * Regla (la misma del POS normal): "Quitar" no borra la linea, la deja anulada y tachada; no suma al total pero viaja en
 * la venta con estado=1, y el servidor (CompletarAnulacionesVenta) le agrega la linea en negativo que la anula. Asi queda
 * registrado que el operador cargo y anulo ese producto. Cancelar la venta anula todas las lineas: total en cero.
 * Una linea del carrito: { codigo, nombre, cantKg, precioBase, origenPrecio, balanza, anulado? }.
 */
(function (root) {
    'use strict';

    // Mismo redondeo que pos-forma-pago-precios.js (roundPrice).
    function redondear(n) { return Math.round((Number(n) + Number.EPSILON) * 100) / 100; }

    function lista(carrito) { return Array.isArray(carrito) ? carrito.filter(function (l) { return !!l; }) : []; }

    // Lineas que se cobran (las no anuladas).
    function activas(carrito) { return lista(carrito).filter(function (l) { return !l.anulado; }); }

    function anuladas(carrito) { return lista(carrito).filter(function (l) { return !!l.anulado; }); }

    // Total de las lineas activas. precioFn(linea) devuelve el precio por kg/unidad con la forma de pago elegida.
    function total(carrito, precioFn) {
        return redondear(activas(carrito).reduce(function (suma, l) { return suma + precioFn(l) * l.cantKg; }, 0));
    }

    // Lineas del pedido que se sube al servidor: TODAS (activas con estado 0, anuladas con estado 1) y en el mismo orden
    // del carrito. indexAnulado -1: el servidor es quien arma la linea en negativo que anula a cada una.
    function armarLineasPedido(carrito, precioFn) {
        return lista(carrito).map(function (l) {
            return {
                codigo: l.codigo,
                cantKg: l.cantKg,
                precioKg: precioFn(l),
                bonificacion: 0,
                balanza: !!l.balanza,
                estado: l.anulado ? 1 : 0,
                indexAnulado: -1,
                origenPrecio: l.origenPrecio,
                // Pesada de la balanza de la que salio (historial de pesadas, 2026-12-26).
                idPesada: l.idPesada || null
            };
        });
    }

    // Lo que suma una venta ya armada tal como la ve la base: cada linea anulada se compensa con su negativa. Control de
    // "Cancelar venta": tiene que dar 0 antes de guardarla.
    function totalDePedido(lineasPedido) {
        return redondear(lista(lineasPedido).reduce(function (suma, l) {
            return l.estado === 1 ? suma : suma + l.precioKg * l.cantKg;
        }, 0));
    }

    // Copia del carrito con todas las lineas anuladas (Cancelar venta).
    function anularTodas(carrito) {
        return lista(carrito).map(function (l) {
            var copia = {};
            Object.keys(l).forEach(function (k) { copia[k] = l[k]; });
            copia.anulado = true;
            return copia;
        });
    }

    // "Cantidad de lineas anuladas" para el contador sobre la tabla.
    function textoAnuladas(carrito) {
        var n = anuladas(carrito).length;
        if (n === 0) return '';
        return n + (n === 1 ? ' anulada' : ' anuladas');
    }

    var api = {
        activas: activas,
        anuladas: anuladas,
        total: total,
        armarLineasPedido: armarLineasPedido,
        totalDePedido: totalDePedido,
        anularTodas: anularTodas,
        textoAnuladas: textoAnuladas
    };
    root.PosOfflineCarrito = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
