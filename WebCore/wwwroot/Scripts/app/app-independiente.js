/* Marca «esta ventana es una app independiente» (2026-11-17): una de las apps instaladas desde Utilidades (Stock, Movimientos, Elaborados, Punto de venta,
   Punto de expendio, Existencia), NO la app general «CarniSys».
   Por que hace falta: display-mode: standalone es verdadero en CUALQUIER app instalada, incluida la general (CarniSys), y no dice cual es. Antes se usaba
   «standalone + <meta carnisys-app-scope>» (que _PwaHead emite en toda pagina de esos controladores) y la app general tambien perdia el menu lateral y los enlaces
   de Elaborados / Stock / Movimientos / POS. Ahora la marca es el ?ventana=1 que traen los start_url de manifest-{stock,movimientos,elaborados,pos,expendio,existencia}.json
   (la app general arranca en Home/Index?source=pwa, sin ?ventana=1).
   Al abrirse la app con ?ventana=1 en modo standalone se guarda la marca en sessionStorage (por ventana: sobrevive a la navegacion dentro de la app y no pasa a la
   app general ni a una pestana). Se usa sessionStorage y no window.name porque pos-multi-instance.js reescribe window.name en el POS.
   Expone window.__appIndependiente (true/false). Script SINCRONO en el <head> (lo cargan _PwaHead.cshtml y _LayoutEmbed.cshtml): lo leen el script de modo ventana de
   _Layout.cshtml, app-instalada.js y ventana-tamano.js. Decision: docs/DECISIONS.md (2026-11-17 i).
   Ademas guarda la direccion con la que arranco la app (su start_url, ej. /Ventas/POS?ventana=1) y la expone en window.__appInicio (o null): el login la usa
   para volver a la app despues de cerrar sesion dentro de esta ventana, en vez de ir al dashboard (login-volver-app.js, docs/DECISIONS.md 2026-11-21 «Login en una app instalada vuelve a la app»).
   Y la PRIMERA vez que se abre cada app en esta PC le pone a la ventana la mitad del ancho de la pantalla (docs/DECISIONS.md 2026-12-31). */
(function () {
    'use strict';

    var CLAVE = 'carnisys-app-independiente';
    var CLAVE_INICIO = 'carnisys-app-inicio';
    // localStorage + direccion de arranque: esa app ya se abrio una vez en esta PC. utilidades-instalar-apps.js la borra al instalarla de nuevo.
    var CLAVE_ANCHO_INICIAL = 'carnisys-app-ancho-inicial-';
    var FRACCION_ANCHO_INICIAL = 1 / 2;
    var standalone = false;
    try {
        standalone = (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches) || window.navigator.standalone === true;
    } catch (e) { /* sin matchMedia: no es una app instalada */ }

    var esApp = false;
    var inicio = null;
    try {
        if (standalone && /[?&]ventana=1(&|$)/.test(window.location.search)) {
            window.sessionStorage.setItem(CLAVE, '1');
            // Direccion de arranque de la app (incluye el PathBase del sitio, ej. /CarniSysWeb/Ventas/POS?ventana=1).
            window.sessionStorage.setItem(CLAVE_INICIO, window.location.pathname + window.location.search);
        }
        esApp = standalone && window.sessionStorage.getItem(CLAVE) === '1';
        // Se lee aunque esta pagina no sea standalone: el login queda fuera del scope de la app y no se sabe si Chrome lo informa como standalone.
        // Solo la escribe una ventana de app independiente, asi que una pestana normal o la app general no la tienen.
        inicio = window.sessionStorage.getItem(CLAVE_INICIO);
    } catch (e) {
        // sin sessionStorage (modo restringido): solo cuenta la carga que trae ?ventana=1 y no se puede recordar el inicio
        esApp = standalone && /[?&]ventana=1(&|$)/.test(window.location.search);
    }

    // Primera apertura de la app: mitad del ancho de la pantalla donde esta, mismo alto. Despues no se toca mas: Chrome recuerda el tamaño que le deje el
    // usuario. Se corre la ventana solo si asi se saldria por la derecha.
    function ponerAnchoInicial() {
        var clave = CLAVE_ANCHO_INICIAL + window.location.pathname.toLowerCase();
        var pantalla = window.screen;
        try {
            if (window.localStorage.getItem(clave)) return;
            window.localStorage.setItem(clave, '1');
        } catch (e) {
            return; // sin almacenamiento no se podria recordar y pisaria el tamaño del usuario en cada apertura
        }
        var ancho = Math.round(pantalla.availWidth * FRACCION_ANCHO_INICIAL);
        var izquierda = Math.max(pantalla.availLeft, Math.min(window.screenX, pantalla.availLeft + pantalla.availWidth - ancho));
        window.resizeTo(ancho, window.outerHeight);
        window.moveTo(izquierda, window.screenY);
    }
    if (esApp && /[?&]ventana=1(&|$)/.test(window.location.search)) ponerAnchoInicial();

    window.__appIndependiente = esApp;
    window.__appInicio = inicio || null;
})();
