/*
 * POS sin conexion: borrador de la venta en curso que se sube al servidor como "venta sin cerrar" (2026-12-25).
 * Funciones puras, sin DOM ni IndexedDB, para probarlas en Node (WebCore.Tests/js/pos-offline-borrador.test.js). Las usan
 * pos-offline-app.js (arma y guarda el borrador en la PC) y pos-offline-sync.js (decide cuando subirlo).
 * Por que existe: sin conexion el carrito vive solo en la PC; si el cajero cierra la ventana, borra los datos del navegador
 * o corta internet despues de pesar, el servidor no se entera de nada. El borrador deja rastro de lo que se cargo y se
 * subio al volver la red (ver docs/DECISIONS.md 2026-12-25 y docs/09-cambios-y-pendientes/mejoras-futuras.md).
 * Forma del carrito subido: la misma de POSDraft del POS normal (lineas[] con index, idCorte, producto, cant, precio,
 * subtotal, anulado) mas origen='sinconexion', inicioPc, ultimaSenalPc y eventosPc; asi se lista y se puede cargar en el
 * POS normal con "Ver ventas sin cerrar".
 */
(function (root) {
    'use strict';

    // Tope de la bitacora de eventos y del JSON subido (el servidor rechaza mas de PosBorrador:MaxPayloadKb, 512 KB por defecto).
    var MAX_EVENTOS = 80;
    var MAX_BYTES = 56 * 1024;
    // Un borrador cuya pagina no dio senal en este tiempo se considera abandonado y se sube (la pagina viva lo renueva cada 15 s).
    var SEGUNDOS_SIN_SENAL = 90;

    function dos(n) { return (n < 10 ? '0' : '') + n; }

    // Hora local de la PC como texto ISO sin zona ("2026-12-25T14:32:10"): es lo que el servidor muestra como hora de la PC.
    function horaLocalIso(ms) {
        var d = new Date(ms);
        return d.getFullYear() + '-' + dos(d.getMonth() + 1) + '-' + dos(d.getDate()) + 'T' + dos(d.getHours()) + ':' + dos(d.getMinutes()) + ':' + dos(d.getSeconds());
    }

    function aNumero(n) { n = Number(n); return isFinite(n) ? n : 0; }
    function redondear(n) { return Math.round((aNumero(n) + Number.EPSILON) * 100) / 100; }
    function dinero(n) { return '$ ' + redondear(n).toFixed(2); }

    // Agrega un evento a la bitacora (copia nueva; no modifica la recibida). Se queda con los ultimos MAX_EVENTOS.
    function agregarEvento(eventos, tipo, detalle, ahoraMs) {
        var lista = Array.isArray(eventos) ? eventos.slice() : [];
        lista.push({ t: horaLocalIso(ahoraMs), tipo: String(tipo || ''), detalle: String(detalle || '').substring(0, 160) });
        return lista.length > MAX_EVENTOS ? lista.slice(lista.length - MAX_EVENTOS) : lista;
    }

    // Lineas con la forma del POS normal. precioFn(linea) = precio por kg/unidad; idCorteFn(codigo) = id del producto en el
    // catalogo guardado (0 si no esta). Las anuladas viajan marcadas (queda el registro de que se cargaron).
    function armarLineas(carrito, precioFn, idCorteFn) {
        return (Array.isArray(carrito) ? carrito : []).filter(function (l) { return !!l; }).map(function (l, i) {
            var cant = aNumero(l.cantKg);
            var precio = aNumero(precioFn(l));
            return {
                index: i,
                idCorte: aNumero(idCorteFn ? idCorteFn(l.codigo) : 0),
                producto: l.nombre || '',
                descripcion: l.nombre || '',
                codigo: l.codigo,
                cant: cant.toFixed(3),
                precio: dinero(precio),
                precioOriginal: dinero(aNumero(l.precioBase)),
                subtotal: dinero(cant * precio),
                bonificacion: 0,
                anulado: !!l.anulado,
                indexAnulado: -1,
                balanza: !!l.balanza,
                idPesada: l.idPesada || null,
                esHistorica: false
            };
        });
    }

    // JSON que se sube. datos: { lineas (ya armadas), idSucursal, idVendedor, observaciones, inicioMs, ultimaSenalMs, eventos }.
    // Si no entra en MAX_BYTES se van descartando los eventos mas viejos (las lineas nunca se recortan: son lo que importa).
    function armarPayload(datos) {
        var eventos = Array.isArray(datos.eventos) ? datos.eventos.slice() : [];
        var omitidos = 0;
        function construir() {
            return {
                origen: 'sinconexion',
                idSucursalPOS: datos.idSucursal,
                idUsuarioPOS: datos.idVendedor,
                idPersona: datos.idPersona || 0,
                razonSocial: 'Consumidor Final',
                observaciones: String(datos.observaciones || ''),
                lineas: datos.lineas || [],
                inicioPc: horaLocalIso(datos.inicioMs),
                ultimaSenalPc: horaLocalIso(datos.ultimaSenalMs),
                eventosPc: eventos,
                eventosOmitidos: omitidos
            };
        }
        var payload = construir();
        while (eventos.length > 0 && JSON.stringify(payload).length > MAX_BYTES) {
            eventos.splice(0, Math.max(1, Math.floor(eventos.length / 4)));
            omitidos = (datos.eventos || []).length - eventos.length;
            payload = construir();
        }
        return payload;
    }

    // true si este borrador de la cola se puede subir ahora: no es el carrito vivo de esta pagina y, o se cerro la pagina /
    // se salio / cambio el vendedor (cerrado), o no hay senal de la pagina hace SEGUNDOS_SIN_SENAL (otra pestana colgada,
    // corte de luz). Asi nunca se sube como "abandonada" una venta que el cajero esta armando en este momento.
    function puedeSubir(item, ahoraMs, vivoId) {
        if (!item || item.rechazada) return false;
        if (vivoId && item.clientId === vivoId) return false;
        if (item.cerrado) return true;
        // Valor absoluto: una senal "del futuro" es de un reloj que estaba adelantado, no de una pagina viva.
        return Math.abs(ahoraMs - aNumero(item.ultimaSenal)) >= SEGUNDOS_SIN_SENAL * 1000;
    }

    // Marca de "la pagina se cerro con esta venta sin terminar". Va en localStorage porque se escribe en pagehide: lo que se manda
    // a IndexedDB en ese momento el navegador lo corta y se pierde; localStorage es inmediato.
    var PREFIJO_CIERRE = 'carnisys-pos-offline-cierre:';

    function marcarCierre(almacen, idBorrador, ahoraMs) {
        try { almacen.setItem(PREFIJO_CIERRE + idBorrador, String(ahoraMs)); }
        catch (e) { console.warn('POS sin conexión: no se pudo marcar el cierre de la venta', e); }
    }

    // Hora (ms) del cierre marcado, o 0 si no hay.
    function leerCierre(almacen, idBorrador) {
        try { return aNumero(almacen.getItem(PREFIJO_CIERRE + idBorrador)); }
        catch (e) { console.warn('POS sin conexión: no se pudo leer el cierre de la venta', e); return 0; }
    }

    function borrarCierre(almacen, idBorrador) {
        try { almacen.removeItem(PREFIJO_CIERRE + idBorrador); }
        catch (e) { console.warn('POS sin conexión: no se pudo borrar la marca de cierre', e); }
    }

    // Copia del borrador guardado con el cierre anotado en la bitacora y listo para subirse ya.
    function conCierre(item, cierreMs) {
        if (!item || !cierreMs) return item;
        var payload = Object.assign({}, item.pedido.payload, { eventosPc: agregarEvento(item.pedido.payload.eventosPc, 'cierre', '', cierreMs) });
        return Object.assign({}, item, { cerrado: true, pedido: Object.assign({}, item.pedido, { payload: payload }) });
    }

    // Copia del borrador con otro codigo. Para una venta traida del POS normal que el servidor ya tenia cerrada (la guardo justo
    // al cortarse) y a la que despues se le agrego o quito algo: con el codigo viejo ese cambio se perderia.
    function conCodigoNuevo(item, codigo) {
        return Object.assign({}, item, { clientId: codigo, traspasoCambiado: false, pedido: Object.assign({}, item.pedido, { clientId: codigo }) });
    }

    // "Hay una venta sin terminar de las 14:32 (3 productos, $ 4.500,00)" para el aviso al reabrir el POS sin conexion.
    function textoVentaSinTerminar(inicioMs, cantidadProductos, totalTexto) {
        var d = new Date(aNumero(inicioMs));
        var hora = dos(d.getHours()) + ':' + dos(d.getMinutes());
        var productos = cantidadProductos + (cantidadProductos === 1 ? ' producto' : ' productos');
        return 'Hay una venta sin terminar de las ' + hora + ' (' + productos + ', ' + totalTexto + ').';
    }

    var api = {
        MAX_EVENTOS: MAX_EVENTOS,
        MAX_BYTES: MAX_BYTES,
        SEGUNDOS_SIN_SENAL: SEGUNDOS_SIN_SENAL,
        horaLocalIso: horaLocalIso,
        agregarEvento: agregarEvento,
        armarLineas: armarLineas,
        armarPayload: armarPayload,
        puedeSubir: puedeSubir,
        marcarCierre: marcarCierre,
        leerCierre: leerCierre,
        borrarCierre: borrarCierre,
        conCierre: conCierre,
        conCodigoNuevo: conCodigoNuevo,
        textoVentaSinTerminar: textoVentaSinTerminar
    };
    root.PosOfflineBorrador = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
