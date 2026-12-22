// Existencia por sucursales: formato de la tabla que se recuerda en cada PC (tamaño de letra, columna Estado y orden). Solo logica pura,
// sin DOM: los tamaños posibles y leer / escribir lo guardado en localStorage. Lo aplica existencia-sucursales.js. Los anchos de columna
// se guardan aparte (existencia-anchos.js). Tests: WebCore.Tests/js/existencia-formato.test.js. Porque: docs/DECISIONS.md 2026-12-22.
(function (global) {
    'use strict';

    // Tamaños de letra en porcentaje: el alto de la fila acompaña en la misma proporcion.
    var TAMANOS = [80, 90, 100, 110, 125, 140, 160];
    var TAMANO_NORMAL = 100;

    // Clave de localStorage por modo de la pantalla (igual que los anchos): cada uno tiene otro ancho y recuerda lo suyo.
    var CLAVES = { normal: 'existenciaFormato', popup: 'existenciaFormatoPopup', movimiento: 'existenciaFormatoMov' };

    // Ordenes que se recuerdan: codigo, producto y stock / estado del total o de una sucursal (s<id>, e<id>). Los del pedido (p<id>, tp, imp)
    // y el sugerido (g<id>) no: dependen de lo que se esta cargando en ese momento.
    var ORDEN_RECORDABLE = /^(cod|nom|st|et|[se]\d+)$/;

    function claveAlmacen(modo) {
        return Object.prototype.hasOwnProperty.call(CLAVES, modo) ? CLAVES[modo] : CLAVES.normal;
    }

    // Tamaño siguiente (paso 1) o anterior (paso -1); en los extremos devuelve el mismo. Un tamaño desconocido arranca del normal.
    function tamanoVecino(actual, paso) {
        var i = TAMANOS.indexOf(actual);
        if (i < 0) i = TAMANOS.indexOf(TAMANO_NORMAL);
        return TAMANOS[Math.min(TAMANOS.length - 1, Math.max(0, i + paso))];
    }

    function esOrdenRecordable(orden) {
        return !!orden && typeof orden.clave === 'string' && ORDEN_RECORDABLE.test(orden.clave) && (orden.dir === 1 || orden.dir === -1);
    }

    // Lee lo guardado (texto JSON). Es entrada externa: lo que falte o no sea valido queda en su valor por defecto.
    function leer(texto) {
        var formato = { letra: TAMANO_NORMAL, mostrarEstado: true, orden: { clave: 'cod', dir: 1 } };
        if (typeof texto !== 'string' || !texto) return formato;
        var crudo;
        try {
            crudo = JSON.parse(texto);
        } catch (e) {
            return formato; // guardado corrupto: se arranca con el formato por defecto (no es un error que valga avisar)
        }
        if (!crudo || typeof crudo !== 'object') return formato;
        if (TAMANOS.indexOf(crudo.letra) >= 0) formato.letra = crudo.letra;
        if (typeof crudo.mostrarEstado === 'boolean') formato.mostrarEstado = crudo.mostrarEstado;
        if (esOrdenRecordable(crudo.orden)) formato.orden = { clave: crudo.orden.clave, dir: crudo.orden.dir };
        return formato;
    }

    // Texto para guardar (pasa por leer: nunca se guarda algo invalido).
    function serializar(formato) {
        return JSON.stringify(leer(JSON.stringify(formato || {})));
    }

    global.ExistenciaFormato = {
        TAMANOS: TAMANOS,
        TAMANO_NORMAL: TAMANO_NORMAL,
        claveAlmacen: claveAlmacen,
        tamanoVecino: tamanoVecino,
        esOrdenRecordable: esOrdenRecordable,
        leer: leer,
        serializar: serializar
    };
})(window);
