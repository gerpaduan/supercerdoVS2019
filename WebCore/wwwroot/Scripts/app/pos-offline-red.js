/*
 * POS sin conexion: chequeo de conexion y causa probable del corte (2026-11-26).
 *  - 'sinred':      navigator.onLine === false (cable o wifi de ESTA PC).
 *  - 'servidor':    el servidor no responde (o responde 502/503/504 del proxy) pero la URL externa de chequeo si.
 *  - 'sininternet': no responde ni el servidor ni la URL externa.
 *  - null:          no responde el servidor y no hay URL externa configurada (PosOffline:UrlChequeoInternet).
 * Es una causa PROBABLE: un firewall que bloquee la URL externa confunde 'sininternet' con 'servidor'.
 * El ping es un archivo estatico (pos-offline-ping.txt), servido sin login, asi una sesion vencida no se toma como corte.
 */
(function (root) {
    'use strict';

    var TIMEOUT_DEFAULT_MS = 4000;
    // Respuestas del proxy (Caddy/IIS) cuando la app no esta: cuentan como corte del servidor.
    var ESTADOS_PROXY_CAIDO = [502, 503, 504];

    // Ruta base de la app (con / final): '/', o '/CarniSysWeb/' detras de un PathBase (San Lorenzo).
    //  - La pantalla de espera del service worker (sw-pos.js) la fija en PosOfflineBaseApp.
    //  - En las pantallas con sesion la informa el servidor (_PosOffline.cshtml, data-sw-scope). Antes se sacaba solo de la URL
    //    del POS: en Stock, Movimientos, etc. daba '/' y en San Lorenzo el ping pedia un archivo que no existe (404), con un
    //    "Sin conexión" falso que ademas frenaba el guardado (2026-12-26).
    //  - La pagina sin conexion (estatica) la saca de su URL, que siempre es la del POS.
    function base() {
        if (root.PosOfflineBaseApp) return root.PosOfflineBaseApp;
        var datos = root.document && root.document.getElementById ? root.document.getElementById('posOfflineDatos') : null;
        var informada = datos ? datos.getAttribute('data-sw-scope') : '';
        if (informada) return informada;
        var ruta = root.location ? root.location.pathname : '/';
        var i = ruta.toLowerCase().indexOf('/ventas/pos');
        return i >= 0 ? ruta.substring(0, i + 1) : '/';
    }

    function conTimeout(promesa, ms) {
        return new Promise(function (resolve, reject) {
            var t = setTimeout(function () { reject(new Error('timeout')); }, ms);
            promesa.then(function (v) { clearTimeout(t); resolve(v); }, function (e) { clearTimeout(t); reject(e); });
        });
    }

    function servidorResponde(ms) {
        return conTimeout(root.fetch(base() + 'pos-offline-ping.txt?t=' + Date.now(), { cache: 'no-store' }), ms)
            .then(function (r) { return r.ok && ESTADOS_PROXY_CAIDO.indexOf(r.status) < 0; })
            .catch(function () { return false; });
    }

    function internetResponde(url, ms) {
        if (!url) return Promise.resolve(null);
        // no-cors: la respuesta es opaca, pero que resuelva ya prueba que hay salida a internet.
        return conTimeout(root.fetch(url + (url.indexOf('?') >= 0 ? '&' : '?') + 't=' + Date.now(), { mode: 'no-cors', cache: 'no-store' }), ms)
            .then(function () { return true; })
            .catch(function () { return false; });
    }

    // Resuelve { online: bool, causa: null | 'sinred' | 'sininternet' | 'servidor' }.
    function chequear(opciones) {
        opciones = opciones || {};
        var ms = (opciones.segundosTimeout || 0) * 1000 || TIMEOUT_DEFAULT_MS;
        if (root.navigator && root.navigator.onLine === false) return Promise.resolve({ online: false, causa: 'sinred' });

        return servidorResponde(ms).then(function (ok) {
            if (ok) return { online: true, causa: null };
            return internetResponde(opciones.urlChequeoInternet, ms).then(function (hayInternet) {
                if (hayInternet === null) return { online: false, causa: null };
                return { online: false, causa: hayInternet ? 'servidor' : 'sininternet' };
            });
        });
    }

    var TEXTOS_CAUSA = {
        sinred: 'Esta PC no tiene red (revisá el cable o el wifi).',
        sininternet: 'Sin internet en el local (llamá al proveedor de internet).',
        servidor: 'El servidor de CarniSys no responde (avisá al administrador).'
    };

    function textoCausa(causa) {
        return TEXTOS_CAUSA[causa] || 'Sin conexión con el servidor.';
    }

    // Vuelta automatica al POS normal (2026-12-01): cuando vuelve la conexion, la pagina sin conexion vuelve sola si no
    // molesta a nadie. ctx: { online, ventaEnCurso (cualquier linea, aunque este anulada), dialogo (aviso abierto),
    // escribiendo (algun campo con texto o un cuadro abierto), ultimaVueltaMs (cuando volvio sola la ultima vez, 0 si
    // nunca), ahoraMs, ventanaMs }. Dentro de la ventana no repite: si el POS normal tarda en cargar y cae otra vez aca,
    // no se arma un ciclo; queda el boton "Volver al POS normal".
    function puedeVolverSolo(ctx) {
        if (!ctx || !ctx.online) return false;
        if (ctx.ventaEnCurso || ctx.dialogo || ctx.escribiendo) return false;
        var ultima = Number(ctx.ultimaVueltaMs) || 0;
        var ventana = Number(ctx.ventanaMs) || 0;
        if (ultima > 0 && Number(ctx.ahoraMs) - ultima < ventana) return false;
        return true;
    }

    // Aviso al cerrar o recargar la pagina (2026-12-25, pedido del usuario: "la misma advertencia que tiene el POS normal").
    // Devuelve el texto para el aviso del navegador, o null si se puede salir sin preguntar. Mismas reglas que el POS normal
    // (pos-cart.js): venta en curso (cualquier linea, aunque este anulada) -> 'Debe presionar "Cancelar Venta".'; ventana
    // abierta (aviso o cuadro de busqueda/comentario) -> 'Hay una ventana abierta en el POS.'; sin nada de eso o mientras se
    // esta registrando la venta -> null. El navegador muestra su propio texto generico; este solo se usa en los que lo permiten.
    // ctx: { ventaEnCurso, dialogo, cuadroAbierto, registrando }
    function textoAvisoSalida(ctx) {
        if (!ctx || ctx.registrando) return null;
        if (ctx.ventaEnCurso) return 'Debe presionar "Cancelar Venta".';
        if (ctx.dialogo || ctx.cuadroAbierto) return 'Hay una ventana abierta en el POS.';
        return null;
    }

    var api = { base: base, chequear: chequear, textoCausa: textoCausa, conTimeout: conTimeout, puedeVolverSolo: puedeVolverSolo, textoAvisoSalida: textoAvisoSalida };
    root.PosOfflineRed = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
