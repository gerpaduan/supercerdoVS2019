// Donde se lleva el stock de un producto en la ficha (Productos/AddOrEdit): que se sugiere, que se bloquea y que avisa cada caso.
// Solo decide y arma los textos; la pantalla los aplica. Al guardar vuelve a controlar el servidor (Entidades/LugarDelStock.cs).
// Tests: WebCore.Tests/js/producto-stock.test.js. Reglas: docs/DECISIONS.md (2026-12-25 (d)).
(function () {
    'use strict';

    // Los porcentajes se escriben con decimales (33,33 + 66,67): se tolera el error de sumar en punto flotante.
    var TOLERANCIA = 0.001;

    // Todo el maestro es este producto (Bombon 100 + 0, Costeleta 95 + 5): es la misma mercaderia y conviene contarla una sola vez.
    function esElMismoProducto(porcentaje, desperdicio) {
        return (porcentaje || 0) + (desperdicio || 0) >= 100 - TOLERANCIA;
    }

    // datos: modo (Ninguno, CorteMaestro, Presentacion), maestro (nombre), porcentaje, desperdicio, unidades,
    //   propioElegido y cierreElegido: lo que eligio el usuario; null si todavia no eligio.
    // Devuelve: propio (true = en este producto), eligeLugar, eligeCierre, cierre y aviso { texto, atencion }.
    function decidir(datos) {
        var maestro = datos.maestro || 'el maestro';
        var mismo = datos.modo === 'CorteMaestro' && esElMismoProducto(datos.porcentaje, datos.desperdicio);
        var propio = datos.modo === 'Ninguno' ? true
            : datos.modo === 'Presentacion' ? false
            : datos.propioElegido === null ? !mismo : datos.propioElegido;
        var cierre = propio && datos.cierreElegido !== false;
        var aviso = { atencion: false };

        if (datos.modo === 'Presentacion') {
            // Solo se dice "se apago" si estaba prendido: un producto ya guardado como presentacion no cambio nada.
            aviso.atencion = datos.cierreElegido === true;
            aviso.texto = (aviso.atencion ? 'Se apagó “En cierre stock”: el stock' : 'El stock') + ' de esta presentación se lleva en ' + maestro + '.';
            if (datos.unidades > 0)
                aviso.texto += ' Cada una que vendas descuenta ' + datos.unidades.toLocaleString('es-AR') + (datos.unidades === 1 ? ' unidad.' : ' unidades.');
        } else if (!propio) {
            aviso.texto = 'Su stock se cuenta en ' + maestro + '. Por eso no aparece aparte en el cierre de stock.';
        } else if (mismo) {
            aviso.atencion = true;
            aviso.texto = 'Atención: al vender ' + maestro + ' también se va a descontar de este producto. Si es el mismo producto, elegí “En ' + maestro + '”.';
        } else {
            aviso.texto = cierre ? 'Lleva su propio stock y aparece en el cierre de stock.' : 'Lleva su propio stock, pero no aparece en el cierre de stock.';
        }

        return { propio: propio, eligeLugar: datos.modo === 'CorteMaestro', eligeCierre: propio, cierre: cierre, aviso: aviso };
    }

    // Una sucursal. datos: sucursal, producto y maestro (nombres), propio y cierre (lo de esa sucursal), propioProducto y cierreProducto.
    // Devuelve: distinta (de lo guardado en el producto) y aviso { texto, atencion }.
    function decidirSucursal(datos) {
        var distinta = datos.propio !== datos.propioProducto || datos.cierre !== datos.cierreProducto;
        var en = 'n ' + datos.sucursal + ' ';
        var aviso = { atencion: false };

        if (!datos.propio)
            aviso.texto = 'E' + en + 'su stock se cuenta en ' + datos.maestro + '. Por eso no aparece aparte en el cierre.';
        else if (!distinta)
            aviso.texto = 'E' + en + 'lleva su propio stock' + (datos.cierre ? ' y aparece en el cierre' : ', pero no aparece en el cierre') + ', igual que el producto.';
        else if (datos.cierre)
            aviso.texto = 'E' + en + 'lleva su propio stock: vender ' + datos.producto + ' no descuenta de ' + datos.maestro + '.';
        else {
            aviso.atencion = true;
            aviso.texto = 'Atención: e' + en + 'no va a aparecer en el cierre de stock, y en ' + datos.maestro + ' tampoco se cuenta.';
        }

        return { distinta: distinta, aviso: aviso };
    }

    window.ProductoStock = { decidir: decidir, decidirSucursal: decidirSucursal };
})();
