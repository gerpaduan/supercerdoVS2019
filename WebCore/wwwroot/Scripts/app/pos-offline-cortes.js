/*
 * POS sin conexion: anota en la PC cada rato que el POS estuvo sin conexion (2026-12-26). Se sube al volver
 * (pos-offline-sync.js, contactar) y el cierre de caja lo muestra: "El POS estuvo sin conexión de 14:02 a 15:40".
 * Lo usan el POS normal (pos-offline-online.js) y la pagina sin conexion (pos-offline-app.js) en cada chequeo de red.
 *  - Un registro por corte en kv ('corte:<id>', ver pos-offline-db.js): { id, desde, hasta, causa, idVendedor, idSucursal,
 *    cerrado }, con horas de la PC en milisegundos. Es de la PC, no de la pestaña: la pagina sin conexion sigue el corte que
 *    empezo a anotar el POS normal.
 *  - Mientras dura se renueva 'hasta' cada SEGUNDOS_RENOVAR: si se corta la luz queda anotado hasta ahi.
 *  - Si no se renovo en MAX_PAUSA_MS la PC estuvo apagada, suspendida o con el POS cerrado: ese rato no cuenta como corte.
 * Nunca frena una venta ni la subida: un error se registra en la consola y se sigue.
 */
(function (root) {
    'use strict';

    var SEGUNDOS_RENOVAR = 15;
    // Mayor que lo que tarda en correr un temporizador en una pestaña en segundo plano (el navegador lo lleva a 1 por minuto).
    var MAX_PAUSA_MS = 3 * 60000;
    // Dos pestañas anotan el mismo corte: una puede leer un 'hasta' apenas posterior a su propia hora. Mas que esto es que se
    // atraso el reloj de la PC.
    var TOLERANCIA_RELOJ_MS = 60000;
    // Un corte que no se pudo subir en este plazo se descarta (el servidor tampoco aceptaria uno tan viejo).
    var DIAS_GUARDADO = 20;
    var SEGUNDOS_MINIMOS_DEFAULT = 60;

    // Que hay que guardar despues de un chequeo de red. abiertos = cortes sin cerrar de esta PC. lectura = { online, causa,
    // idVendedor, idSucursal }. Devuelve { guardar: [...], quitar: [ids] } sin tocar lo recibido.
    function siguiente(abiertos, lectura, ahora, nuevoId, segundosMinimos) {
        var minimoMs = (segundosMinimos || SEGUNDOS_MINIMOS_DEFAULT) * 1000;
        var r = { guardar: [], quitar: [] };
        var vigente = null;

        function cerrar(corte, hasta) {
            // Los cortes muy cortos (un parpadeo de la red) no se registran.
            if (hasta - corte.desde < minimoMs) r.quitar.push(corte.id);
            else r.guardar.push(Object.assign({}, corte, { hasta: hasta, cerrado: true }));
        }

        (abiertos || []).forEach(function (corte) {
            var pausa = ahora - corte.hasta;
            if (pausa > MAX_PAUSA_MS || pausa < -TOLERANCIA_RELOJ_MS) { cerrar(corte, corte.hasta); return; }
            var fin = Math.max(ahora, corte.hasta);
            if (lectura.online) { cerrar(corte, fin); return; }
            var otroVendedor = corte.idVendedor > 0 && lectura.idVendedor > 0 && corte.idVendedor !== lectura.idVendedor;
            if (vigente || otroVendedor || corte.idSucursal !== lectura.idSucursal) { cerrar(corte, fin); return; }
            vigente = corte;
        });

        // Sin sucursal no se sabe de que caja es: no se anota.
        if (lectura.online || !(lectura.idSucursal > 0)) return r;
        r.guardar.push(vigente
            ? Object.assign({}, vigente, { hasta: Math.max(ahora, vigente.hasta), causa: lectura.causa || vigente.causa || '', idVendedor: lectura.idVendedor || vigente.idVendedor || 0 })
            : { id: nuevoId, desde: ahora, hasta: ahora, causa: lectura.causa || '', idVendedor: lectura.idVendedor || 0, idSucursal: lectura.idSucursal, cerrado: false });
        return r;
    }

    // Cortes terminados de esa sucursal: los que se pueden subir.
    function paraSubir(cortes, idSucursal) {
        return (cortes || []).filter(function (c) { return c.cerrado && c.idSucursal === idSucursal; });
    }

    function vencidos(cortes, ahora) {
        return (cortes || []).filter(function (c) { return ahora - c.hasta > DIAS_GUARDADO * 24 * 3600 * 1000; });
    }

    // Anotador de una pagina. opciones: db, datos() -> { idVendedor, idSucursal }, segundosMinimos(), nuevoId(), ahora().
    //  - anotar(online, causa): se llama en cada chequeo de red; solo toca la base si hace falta.
    //  - listo(): se resuelve cuando termino de guardar lo que habia en curso.
    function crearAnotador(opciones) {
        var ahora = opciones.ahora || function () { return Date.now(); };
        var nuevoId = opciones.nuevoId || function () { return root.crypto.randomUUID(); };
        var cadena = Promise.resolve();
        var ultimoOnline = null;
        var ultimaEscritura = 0;

        function anotar(online, causa) {
            var momento = ahora();
            var cambio = online !== ultimoOnline;
            // Con conexion y sin novedad no hay nada que hacer; sin conexion se renueva cada tanto.
            if (!cambio && (online || Math.abs(momento - ultimaEscritura) < SEGUNDOS_RENOVAR * 1000)) return cadena;
            ultimoOnline = online;
            ultimaEscritura = momento;
            cadena = cadena.then(function () {
                return opciones.db.cortes();
            }).then(function (cortes) {
                var quien = opciones.datos();
                var r = siguiente(cortes.filter(function (c) { return !c.cerrado; }),
                    { online: online, causa: causa, idVendedor: quien.idVendedor || 0, idSucursal: quien.idSucursal || 0 },
                    momento, nuevoId(), opciones.segundosMinimos ? opciones.segundosMinimos() : 0);
                return Promise.all(r.guardar.map(opciones.db.guardarCorte).concat(r.quitar.map(opciones.db.quitarCorte)));
            }).catch(function (e) {
                // Se vuelve a intentar en el proximo chequeo.
                ultimoOnline = null;
                console.warn('POS sin conexión: no se pudo anotar el tiempo sin conexión', e);
            });
            return cadena;
        }

        return { anotar: anotar, listo: function () { return cadena; } };
    }

    var api = {
        SEGUNDOS_RENOVAR: SEGUNDOS_RENOVAR,
        MAX_PAUSA_MS: MAX_PAUSA_MS,
        DIAS_GUARDADO: DIAS_GUARDADO,
        siguiente: siguiente,
        paraSubir: paraSubir,
        vencidos: vencidos,
        crearAnotador: crearAnotador
    };
    root.PosOfflineCortes = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
