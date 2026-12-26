/*
 * Service worker del POS sin conexion (2026-11-26, ver docs/DECISIONS.md "POS sin conexion"). Lo registra cualquier
 * pantalla con sesion (Views/Shared/_PosOffline.cshtml). Es otro archivo que sw.js (ese es el "kill switch" del service
 * worker viejo del Web clasico y no se reutiliza, DECISIONS 2026-10-13).
 * Scope: hasta 2026-11-30 era <base>/Ventas/POS; desde 2026-12-01 es toda la app (<base>/), pero SOLO para poder llevar
 * al POS sin conexion cuando se abre la app CarniSys sin internet (ver "Entrada a la app"). Nada nuevo se guarda en cache.
 *
 * Que hace:
 *  - Al instalarse guarda en una cache versionada (?v= del registro) la pagina estatica pos-offline.html y sus archivos.
 *  - Entrada al POS (navegacion a <base>/Ventas/POS...): RED PRIMERO. Si la red falla, se pasa del tiempo o el proxy
 *    responde 502/503/504, devuelve pos-offline.html desde la cache (quien abre el POS esta por vender: pedido del
 *    usuario 2026-12-25, se queda como estaba). Con ?modo=offline la devuelve directo.
 *  - Cualquier otra navegacion de la app (Inicio, Login, Stock, Compras... cualquier URL bajo <base>): red primero; si la red
 *    falla (o el proxy responde 502/503/504) muestra la PANTALLA DE ESPERA (2026-12-25: antes redirigia directo al POS sin
 *    conexion, y quien no estaba vendiendo quedaba en una pantalla de venta por un microcorte; y hasta el mismo dia solo
 *    cubria Inicio/Login). Reintenta sola, dice la causa probable y ofrece "Vender sin conexión" (va a ?modo=offline).
 *    Inicio/Login ademas cortan por tiempo (15 s); el resto no, para no cortar un informe lento. Es lo que permite que la app
 *    CarniSys instalada ofrezca vender sin conexion. Sin conexion de verdad: al volver el servidor recarga la misma URL.
 *  - Archivos de la pagina offline: red primero, cache si falla.
 *  - Todo lo demas (pedidos del POS, imagenes, XHR, scripts): no lo toca, va a la red como siempre.
 *  - Freno de emergencia (PosOffline:Habilitado=false): las pantallas lo desregistran (ver _PosOffline.cshtml).
 */
'use strict';

var VERSION = new URL(self.location.href).searchParams.get('v') || 'dev';
var PREFIJO_CACHE = 'pos-offline-';
var CACHE = PREFIJO_CACHE + VERSION;
var BASE = new URL('./', self.location.href).pathname;
var TIMEOUT_NAVEGACION_MS = 8000;
// Inicio y Login pueden tardar mas que el POS (dashboard): solo un corte largo manda al POS sin conexion; la falta de red
// (fetch rechazado) y el 502/503/504 lo mandan enseguida.
var TIMEOUT_ENTRADA_APP_MS = 15000;
var ESTADOS_PROXY_CAIDO = [502, 503, 504];

var PAGINA_OFFLINE = BASE + 'pos-offline.html';
var ARCHIVOS = [
    'pos-offline.html',
    'Scripts/app/pos-offline-db.js',
    'Scripts/app/pos-offline-red.js',
    'Scripts/app/pos-offline-buscar.js',
    'Scripts/app/pos-offline-pin.js',
    'Scripts/app/pos-offline-vigencia.js',
    'Scripts/app/pos-offline-sync.js',
    'Scripts/app/pos-offline-ticket.js',
    'Scripts/app/pos-offline-pdf.js',
    'Scripts/app/pos-offline-carrito.js',
    'Scripts/app/pos-offline-borrador.js',
    'Scripts/app/pos-offline-cortes.js',
    'Scripts/app/usuarios-recientes.js',
    'Scripts/app/pos-offline-app.js',
    'Scripts/carnisys.balanza.js',
    'Scripts/carnisys-tara.js',
    'lib/bootstrap/dist/css/bootstrap.min.css',
    // Copia local de SweetAlert2 11.26.25 (aviso de venta registrada sin internet).
    'lib/sweetalert2/sweetalert2.all.min.js',
    // Logo de la pantalla de espera (2026-12-25): para que se sepa en que sistema se esta aunque no haya conexion.
    'Content/img/CarniSys_Login.png'
].map(function (a) { return BASE + a; });

self.addEventListener('install', function (event) {
    // cache: 'reload' para no guardar una copia vieja del cache HTTP del navegador.
    event.waitUntil(
        caches.open(CACHE)
            .then(function (cache) {
                return cache.addAll(ARCHIVOS.map(function (u) { return new Request(u, { cache: 'reload' }); }));
            })
            .then(function () { return self.skipWaiting(); })
    );
});

self.addEventListener('activate', function (event) {
    event.waitUntil(
        caches.keys()
            .then(function (nombres) {
                return Promise.all(nombres
                    .filter(function (n) { return n.indexOf(PREFIJO_CACHE) === 0 && n !== CACHE; })
                    .map(function (n) { return caches.delete(n); }));
            })
            .then(function () { return self.clients.claim(); })
    );
});

function paginaOffline() {
    return caches.match(PAGINA_OFFLINE, { cacheName: CACHE }).then(function (r) {
        return r || caches.match(PAGINA_OFFLINE);
    }).then(function (r) {
        return r || new Response('<h3>Esta PC no está preparada para vender sin conexión.</h3>', { headers: { 'Content-Type': 'text/html; charset=utf-8' } });
    });
}

// Entrada a la app (donde cae la app CarniSys instalada, start_url Home/Index): la raiz, Home y Login, con o sin accion.
// Se separa y se prueba aparte (WebCore.Tests/js/sw-pos.test.js). Otras pantallas (Stock, Compras...) NO entran.
function esEntradaApp(pathname, base) {
    var p = String(pathname || '').toLowerCase();
    var b = String(base || '/').toLowerCase();
    if (p === b || p + '/' === b) return true;
    if (p.indexOf(b) !== 0) return false;
    return /^(home|login)(\/|$)/.test(p.substring(b.length));
}

// Pantalla de espera (2026-12-25): cuando la red falla al ENTRAR (POS o app) no se manda al cajero directo al POS sin
// conexion, porque un microcorte de unos segundos lo sacaba del POS normal sin necesidad. Se le muestra esta pantalla,
// que reintenta sola cada pocos segundos y, apenas el servidor responde, recarga la misma direccion. Siempre ofrece
// "Reintentar ahora" y "Vender sin conexión" (el cajero decide; despues de SEGUNDOS_AVISO_ESPERA lo destaca).
// Es HTML en linea (sin archivo nuevo en la cache). El sondeo usa el archivo estatico pos-offline-ping.txt: es un pedido
// que no es navegacion ni esta en ARCHIVOS, asi que este service worker no lo toca y va a la red de verdad.
var SEGUNDOS_REINTENTO_ESPERA = 3;
var SEGUNDOS_AVISO_ESPERA = 20;

// Devuelve el HTML de la pantalla de espera (funcion pura: se prueba aparte en WebCore.Tests/js/sw-pos.test.js).
function htmlEspera(base) {
    // Diagnostico (2026-12-25): con pos-offline-red.js (esta en cache) se distingue "esta PC sin red", "sin internet" y
    // "el servidor no responde" (el de internet requiere PosOffline:UrlChequeoInternet, guardada en la PC como
    // configOffline). Si esos archivos no estan, queda el sondeo simple al archivo estatico.
    var script = [
        'var BASE=' + JSON.stringify(base) + ';window.PosOfflineBaseApp=BASE;',
        'var PING=BASE+"pos-offline-ping.txt";',
        'var CADA=' + (SEGUNDOS_REINTENTO_ESPERA * 1000) + ';',
        'var AVISO=' + SEGUNDOS_AVISO_ESPERA + ';',
        'var inicio=Date.now(),probando=false,causa="";',
        'var estado=document.getElementById("estado"),ofl=document.getElementById("offline"),diag=document.getElementById("diagnostico");',
        'function actualizar(){var s=Math.floor((Date.now()-inicio)/1000);',
        ' estado.textContent=s>=AVISO?"Sigue sin conexión ("+s+" s). Podés seguir esperando o vender sin conexión.":"Esperando que vuelva la conexión ("+s+" s)…";',
        ' diag.textContent=causa;',
        ' if(s>=AVISO)ofl.className="principal";}',
        'function conexionVolvio(){location.reload();}',
        'function sondeoSimple(){var ctl=new AbortController();var t=setTimeout(function(){ctl.abort();},4000);',
        ' return fetch(PING+"?t="+Date.now(),{cache:"no-store",signal:ctl.signal})',
        '  .then(function(r){clearTimeout(t);return {online:r.ok&&[502,503,504].indexOf(r.status)<0,causa:null};})',
        '  .catch(function(){clearTimeout(t);return {online:false,causa:null};});}',
        'function chequear(){',
        ' if(!window.PosOfflineRed||!window.PosOfflineDb)return sondeoSimple();',
        ' return window.PosOfflineDb.leer("configOffline").catch(function(){return null;}).then(function(c){',
        '  return window.PosOfflineRed.chequear({segundosTimeout:(c&&c.segundosTimeoutPing)||4,urlChequeoInternet:(c&&c.urlChequeoInternet)||""});});}',
        'function probar(){if(probando)return;probando=true;',
        ' chequear().then(function(r){probando=false;if(r.online){conexionVolvio();return;}',
        '  causa=window.PosOfflineRed?window.PosOfflineRed.textoCausa(r.causa):"";actualizar();})',
        ' .catch(function(){probando=false;});}',
        'document.getElementById("reintentar").addEventListener("click",function(){inicio=Date.now();actualizar();probar();});',
        'setInterval(probar,CADA);setInterval(actualizar,1000);actualizar();probar();'
    ].join('\n');
    return '<!DOCTYPE html><html lang="es"><head><meta charset="utf-8">' +
        '<meta name="viewport" content="width=device-width, initial-scale=1"><title>Sin conexión</title>' +
        '<style>body{font-family:system-ui,Segoe UI,Arial,sans-serif;background:#f1f3f5;margin:0;display:flex;min-height:100vh;align-items:center;justify-content:center}' +
        '.caja{background:#fff;border:1px solid #dee2e6;border-radius:8px;padding:28px 32px;max-width:460px;text-align:center}' +
        'h1{font-size:1.25rem;margin:0 0 8px}p{margin:0 0 18px;color:#495057}' +
        'button,a{font:inherit;padding:8px 16px;border-radius:6px;border:1px solid #adb5bd;background:#fff;color:#212529;cursor:pointer;text-decoration:none;display:inline-block;margin:4px}' +
        '.principal{background:#198754;border-color:#198754;color:#fff}' +
        '.logo{display:block;width:min(220px,70%);height:auto;margin:0 auto 18px}</style></head><body><div class="caja">' +
        '<img class="logo" src="' + base + 'Content/img/CarniSys_Login.png" alt="CARNISYS" width="1087" height="241">' +
        '<h1>No se pudo conectar con el servidor</h1><p id="estado">Esperando que vuelva la conexión…</p>' +
        '<p id="diagnostico" style="font-size:.9rem;font-weight:500"></p>' +
        '<button id="reintentar" type="button">Reintentar ahora</button>' +
        '<a id="offline" href="' + base + 'Ventas/POS?modo=offline">Vender sin conexión</a>' +
        '</div><script src="' + base + 'Scripts/app/pos-offline-db.js"></script>' +
        '<script src="' + base + 'Scripts/app/pos-offline-red.js"></script>' +
        '<script>' + script + '</script></body></html>';
}

// Respuesta de la pantalla de espera (sin cache: tiene que reflejar siempre el estado real).
function paginaEspera() {
    return new Response(htmlEspera(BASE), { status: 200, headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' } });
}

function conTimeout(promesa, ms) {
    return new Promise(function (resolve, reject) {
        var t = setTimeout(function () { reject(new Error('timeout')); }, ms);
        promesa.then(function (v) { clearTimeout(t); resolve(v); }, function (e) { clearTimeout(t); reject(e); });
    });
}

self.addEventListener('fetch', function (event) {
    var req = event.request;
    if (req.method !== 'GET') return;
    var url = new URL(req.url);
    if (url.origin !== self.location.origin) return;

    var esEntradaPos = req.mode === 'navigate' && url.pathname.toLowerCase().indexOf((BASE + 'ventas/pos').toLowerCase()) === 0;
    if (esEntradaPos) {
        if (url.searchParams.get('modo') === 'offline') {
            event.respondWith(paginaOffline());
            return;
        }
        event.respondWith(
            conTimeout(fetch(req), TIMEOUT_NAVEGACION_MS)
                .then(function (resp) { return ESTADOS_PROXY_CAIDO.indexOf(resp.status) >= 0 ? paginaOffline() : resp; })
                .catch(function () { return paginaOffline(); })
        );
        return;
    }

    // Cualquier otra pantalla de la app abierta sin internet (2026-12-25, pedido del usuario: "desde cualquier URL"): pantalla
    // de espera (reintenta sola y ofrece ir al POS sin conexion). Con el servidor sano pasa tal cual (sin cache, sin tocar
    // nada). La entrada a la app (Inicio/Login) corta ademas por tiempo (TIMEOUT_ENTRADA_APP_MS); el resto NO lleva tiempo
    // maximo, para no cortar un informe lento: solo la red caida (fetch rechazado) o el 502/503/504 del proxy. Los archivos
    // de la pagina sin conexion (ARCHIVOS) siguen su propio camino de abajo.
    if (req.mode === 'navigate' && ARCHIVOS.indexOf(url.pathname) < 0) {
        var pedido = esEntradaApp(url.pathname, BASE) ? conTimeout(fetch(req), TIMEOUT_ENTRADA_APP_MS) : fetch(req);
        event.respondWith(
            pedido
                .then(function (resp) { return ESTADOS_PROXY_CAIDO.indexOf(resp.status) >= 0 ? paginaEspera() : resp; })
                .catch(function () { return paginaEspera(); })
        );
        return;
    }

    if (ARCHIVOS.indexOf(url.pathname) >= 0) {
        // cache: 'no-cache' = revalidar siempre con el servidor: sin esto la cache HTTP del navegador puede devolver una
        // copia vieja de un archivo junto con la nueva de otro (versiones mezcladas, visto en la prueba del 2026-11-26).
        event.respondWith(
            fetch(req.url, { cache: 'no-cache', credentials: 'same-origin' }).then(function (resp) {
                if (!resp.ok) throw new Error('HTTP ' + resp.status);
                return resp;
            }).catch(function () {
                return caches.match(url.pathname, { cacheName: CACHE }).then(function (r) { return r || caches.match(url.pathname); })
                    .then(function (r) { return r || Response.error(); });
            })
        );
    }
    // Cualquier otro pedido: sin respondWith, el navegador lo resuelve como siempre.
});
