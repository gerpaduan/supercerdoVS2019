/* Botones − / + para achicar o agrandar el ANCHO de las pantallas independientes (2026-11-17, pedido del usuario; ajustado el mismo dia: solo el ancho
   y junto al boton «... sin guardar»).
   Donde hay un boton «Stock / Movimientos / Elaborados sin guardar» (o «Borradores sin guardar» en Existencia) el par − / + se inserta justo ANTES de ese
   boton, en la misma barra de la derecha. Los listados de esas cargas (Stock, Movimientos, Elaborados, Ingreso rapido) se marcan con .vt-lugar y llevan
   el par en la franja de titulo (titulo-ventana.js), porque su barra se reacomoda al cambiar el ancho y los botones se iban de abajo del mouse (2026-12-31). En las demas (POS, Expendio) no aparece nada: una pastilla flotante abajo a la derecha
   se probo y tapaba «Guardar» / «Cancelar» (aviso del usuario, 2026-11-17).
   Aparece solo en: (a) cualquier pantalla en modo ventana (html.modo-ventana, ver _Layout.cshtml), tambien si Chrome la trata como parte de la app instalada
   (2026-11-24), (b) las mini-apps instaladas (display-mode: standalone con la marca window.__appIndependiente), (c) las ventanas emergentes de
   _LayoutEmbed (tienen window.opener). Nunca en iframes ni en una pestana normal. La regla es decidirAplica() (pura, con tests).
   Cada clic cambia el ANCHO de la ventana un 10 % del ancho que tenia al abrirse, con el borde DERECHO fijo (crece o se achica hacia la izquierda; si llega al borde
   izquierdo de la pantalla sigue hacia la derecha, 2026-12-31) (window.resizeTo + moveTo, el mismo mecanismo que ya usan el boton «Ensanchar» de
   Movimientos y el cartel de Existencia), con minimo del 50 % y maximo el ancho de la pantalla; el alto no cambia. Si el navegador no deja redimensionar esa
   ventana avisa «no permite cambiar el tamano». El ultimo nivel se recuerda por seccion (localStorage) y se reaplica al abrir, salvo en las apps
   instaladas: ahi el tamano ya lo recuerda Chrome y aplicarlo otra vez la agrandaria en cada apertura (decidirReaplicar).
   Sin boton «sin guardar» (SQL Server: borradores apagados) el par va antes de «Pantalla completa» (2026-11-24, aviso del usuario: en SM no aparecia).
   Limites: otros scripts que cambian el tamano (Movimientos a 1/3 del ancho, «Ensanchar») pueden pisar lo recordado. Decision: docs/DECISIONS.md (2026-11-17 e). */
(function () {
    'use strict';

    if (window !== window.top) return; // dentro de un iframe (panel de stock del destino, etc.) no

    var PASO = 0.10;                    // 10 % por clic
    var RATIO_MINIMO = 0.5;             // la ventana no baja del 50 % del ancho original
    var ESPERA_MEDIR_MS = 400;          // el navegador aplica el resizeTo un instante despues
    var CLAVE_BASE = 'carnisys-ventana-base';       // sessionStorage: ancho de la ventana al abrirse (sobrevive a la navegacion dentro de la ventana)
    var NOMBRE_VENTANA_APP = 'carnisys-trabajo-app'; // el que _Layout.cshtml le pone a la ventana propia de una app instalada
    var CLAVE_NIVEL = 'carnisys-ventana-nivel-';    // localStorage + seccion: { ratio }

    // Botones «sin guardar» junto a los que va el par − / +. 'envoltorio' = el contenedor que se mueve (en Existencia el boton va dentro de un .ex-ctl).
    // Existencia: si los borradores estan apagados no hay «Borradores sin guardar»; entonces el par va antes del bloque Excel / PDF (#btnExcelExistencia).
    // Ultimo recurso: pantalla completa (#btnPantallaCompleta, solo existe en Stock/Editar, Movimientos/Editar y Elaborados/Carga). Con SQL Server los borradores
    // genericos estan apagados (solo Postgres) y no hay boton «sin guardar»: sin este respaldo el par −/+ no aparecia en Servidor SM / San Lorenzo (2026-11-24).
    var ANCLAS = ['#btnVerBorradoresStock', '#btnVerBorradoresMovimientos', '#btnVerBorradoresElaborados', '#btnVerBorradoresPedido', '#btnExcelExistencia', '#btnPantallaCompleta'];
    var MARCA_LISTADO = '.vt-lugar';    // listados: el par va en la franja de titulo (ponerEnFranja)

    function enAppInstalada() {
        return (window.matchMedia && window.matchMedia('(display-mode: standalone)').matches) || window.navigator.standalone === true;
    }

    // Regla pura (testeable): ¿esta ventana es una ventana independiente (marco, franja de titulo y −/+)?
    //   e = { enPos: carga dentro del POS (iframe), enApp: display-mode standalone, appIndependiente: marca de app de Utilidades,
    //         modoVentana: html.modo-ventana (window.name carnisys-trabajo-*), embebida: layout embebido, conOpener: tiene window.opener }
    // Orden (2026-11-24, aviso del usuario: «Movimientos» abierta desde la app instalada no mostraba el marco, «Cajas Abiertas» si):
    //   1) una ventana que NOSOTROS abrimos (nombre carnisys-trabajo-* o emergente embebida con opener) es independiente SIEMPRE. Antes se miraba primero si
    //      Chrome la trataba como app instalada (una ventana emergente abierta desde la app lo hace: display-mode standalone) y ahi se la descartaba
    //      por no tener __appIndependiente, que solo tienen las apps de Utilidades: justo las ventanas del menu / «Abrir en ventana» quedaban sin marco;
    //   2) sin eso, una app instalada cuenta solo si es una de las apps de Utilidades; la app general CarniSys (ventana normal) no lleva el par −/+.
    function decidirAplica(e) {
        // Carga abierta dentro del POS (iframe, 2026-11-18): el tamano de la ventana no tiene sentido ahi (resizeTo no actua en un iframe).
        if (e.enPos) return false;
        if (e.modoVentana) return true;
        if (e.embebida && e.conOpener) return true;
        if (e.enApp) return e.appIndependiente === true;
        return false;
    }

    // Regla pura (testeable): ¿hay que volver a poner el ancho recordado al abrir? No en la ventana propia de una app instalada (la recuerda Chrome).
    // Una ventana que abrimos nosotros desde esa app hereda la marca pero se abre siempre con el mismo ancho: ahi si. Se la reconoce por su nombre y no
    // por html.modo-ventana, que las apps instaladas tambien llevan.
    function decidirReaplicar(e) {
        return !(e.enApp && e.appIndependiente === true && !e.abiertaPorNosotros && !e.conOpener);
    }

    function aplica() {
        return decidirAplica({
            enPos: window.parent !== window && /^carnisys-trabajo-pos-/.test(window.name || ''),
            enApp: enAppInstalada(),
            appIndependiente: window.__appIndependiente,
            modoVentana: document.documentElement.classList.contains('modo-ventana'),
            embebida: !!(document.body && document.body.classList.contains('app-embed')),
            conOpener: !!window.opener
        });
    }

    // marco-ventana.js (marco y agarres de la ventana) usa la misma condicion para decidir si esta ventana es independiente.
    window.VentanaTamano = { aplica: aplica, decidirAplica: decidirAplica, decidirReaplicar: decidirReaplicar, ponerEnFranja: ponerEnFranja, calcularDesplazamiento: calcularDesplazamiento, buscarAncla: function (buscar) { return buscarAncla(buscar); }, anclas: ANCLAS.slice() };

    function seccion() {
        // Con PathBase (/CarniSysWeb/Stock/...) el primer segmento seria el prefijo: si hay meta de scope se usa su ultimo segmento.
        var scope = (document.querySelector('meta[name="carnisys-app-scope"]') || {}).content || '';
        var segmentosScope = scope.toLowerCase().split('/').filter(Boolean);
        if (segmentosScope.length) return segmentosScope[segmentosScope.length - 1];
        return window.location.pathname.toLowerCase().split('/').filter(Boolean)[0] || 'inicio';
    }

    function leer(almacen, clave) {
        try { return JSON.parse(almacen.getItem(clave)); } catch (e) { return null; }
    }
    function escribir(almacen, clave, valor) {
        try { almacen.setItem(clave, JSON.stringify(valor)); } catch (e) { /* sin almacenamiento: el nivel simplemente no se recuerda */ }
    }

    function base() {
        var guardado = leer(window.sessionStorage, CLAVE_BASE);
        if (guardado && guardado.w > 0) return guardado;
        var nuevo = { w: window.outerWidth };
        escribir(window.sessionStorage, CLAVE_BASE, nuevo);
        return nuevo;
    }

    var claveNivel = null;
    var ratioActual = 1;

    function pantallaDisponible() {
        var s = window.screen || {};
        return { x: s.availLeft || 0, w: s.availWidth || window.outerWidth };
    }

    // El nivel actual se ve en el tooltip de los botones (no hay numero en pantalla: ocuparia lugar en la barra).
    function pintarNivel() {
        var detalle = 'Ancho de la ventana al ' + Math.round(ratioActual * 100) + ' %';
        var menos = document.querySelectorAll('.vt-menos'), mas = document.querySelectorAll('.vt-mas');
        Array.prototype.forEach.call(menos, function (b) { b.title = 'Achicar el ancho 10 %. ' + detalle; });
        Array.prototype.forEach.call(mas, function (b) { b.title = 'Agrandar el ancho 10 %. ' + detalle; });
    }

    function guardarNivel() { escribir(window.localStorage, claveNivel, { ratio: ratioActual }); }

    function avisar(texto) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({ toast: true, position: 'top', icon: 'info', title: texto, showConfirmButton: false, timer: 3000 });
        } else {
            window.alert(texto);
        }
    }

    // Pone el ancho de la ventana en "ratio" veces el original; avisa por alTerminar(cambio, ratioAplicado) si el navegador la redimensiono.
    function aplicarRatio(ratio, alTerminar) {
        var b = base();
        var p = pantallaDisponible();
        // El borde DERECHO de la ventana queda fijo: crece o se achica hacia la izquierda (pedido del usuario). Se lee antes de redimensionar.
        // Al llegar al borde izquierdo de la pantalla sigue creciendo hacia la derecha, hasta ocupar todo el ancho.
        var derecha = window.screenX + window.outerWidth;
        var tope = p.w / b.w;
        var r = Math.min(Math.max(ratio, RATIO_MINIMO), Math.max(tope, RATIO_MINIMO));
        var w = Math.round(b.w * r);
        var antes = window.outerWidth;
        try {
            window.resizeTo(w, window.outerHeight);
            window.moveTo(Math.max(p.x, derecha - w), window.screenY || 0);
        } catch (e) {
            console.warn('[ventana-tamano] no se pudo redimensionar la ventana', e);
        }
        window.setTimeout(function () {
            var cambio = Math.abs(window.outerWidth - antes) >= 2 || Math.abs(window.outerWidth - w) < 6;
            alTerminar(cambio, r);
        }, ESPERA_MEDIR_MS);
    }

    function cambiar(direccion) {
        var b = base();
        // Pasos enteros respecto del ancho original, a partir de donde esta la ventana hoy (puede haberla movido el usuario con el borde).
        var pasos = Math.round((window.outerWidth / b.w - 1) / PASO) + direccion;
        var meta = 1 + pasos * PASO;
        aplicarRatio(meta, function (cambio, r) {
            if (cambio) {
                ratioActual = Math.round(r * 100) / 100;
                pintarNivel();
                guardarNivel();
            } else if (r === meta) {
                // pidio un cambio valido y el navegador no lo hizo: esta ventana no se puede redimensionar desde la pagina
                avisar('El navegador no permite cambiar el tamaño de esta ventana.');
            } // si r !== meta se llego al minimo o al ancho de la pantalla: no hay nada mas que hacer
        });
    }

    // Par − / + con el estilo de los botones de la barra (Bootstrap), para insertarlo junto al boton «sin guardar».
    function crearGrupoEnBarra() {
        var grupo = document.createElement('span');
        grupo.className = 'btn-group vt-grupo';
        grupo.setAttribute('role', 'group');
        grupo.setAttribute('aria-label', 'Ancho de la ventana');
        grupo.innerHTML =
            '<button type="button" class="btn btn-outline-secondary vt-menos" aria-label="Achicar el ancho de la ventana"><i class="fas fa-minus"></i></button>' +
            '<button type="button" class="btn btn-outline-secondary vt-mas" aria-label="Agrandar el ancho de la ventana"><i class="fas fa-plus"></i></button>';
        return grupo;
    }

    function conectar(contenedor) {
        contenedor.querySelector('.vt-menos').addEventListener('click', function (evento) { fijarBajoElMouse(contenedor, evento); cambiar(-1); });
        contenedor.querySelector('.vt-mas').addEventListener('click', function (evento) { fijarBajoElMouse(contenedor, evento); cambiar(1); });
    }

    // ---------- Botones quietos bajo el mouse (2026-12-31, pedido del usuario: tocar varias veces sin mover el mouse) ----------
    // Con el borde derecho fijo casi no se mueven, pero si al crecer hacia la derecha o si la barra se reacomoda. Mientras el mouse no se aleje, el par se
    // corre (transform) para seguir en el mismo punto de la PANTALLA; al alejarse vuelve a su lugar.
    var MOVIMIENTO_REAL_PX = 3;     // al moverse la pagina el navegador avisa «movimientos» del mouse que no son: se ignoran
    var fijado = null;              // { grupo, x, y: donde tiene que quedar; mouseX, mouseY: donde se hizo clic; hasta: fin del seguimiento }

    // Regla pura (testeable): cuanto correr el par. objetivo y actual: { x, y } en pantalla; lugar: { left, top, width, height } en la ventana (sin correr);
    // ventana: { w, h }. Nunca lo saca de la ventana.
    function calcularDesplazamiento(objetivo, actual, lugar, ventana) {
        var left = Math.max(0, Math.min(lugar.left + objetivo.x - actual.x, ventana.w - lugar.width));
        var top = Math.max(0, Math.min(lugar.top + objetivo.y - actual.y, ventana.h - lugar.height));
        return { x: Math.round(left - lugar.left), y: Math.round(top - lugar.top) };
    }

    // Punto de la pantalla donde esta el par. El alto de la ventana no cambia: en vertical alcanza con la posicion dentro de la pagina.
    function puntoEnPantalla(lugar) {
        return { x: window.screenX + (window.outerWidth - window.innerWidth) / 2 + lugar.left, y: lugar.top };
    }

    function soltar() {
        if (!fijado) return;
        fijado.grupo.style.transform = '';
        fijado.grupo.classList.remove('vt-fijado');
        fijado = null;
    }

    // Sigue a la ventana cuadro por cuadro mientras el navegador aplica el cambio de tamano (resizeTo y moveTo llegan en momentos distintos).
    function seguir() {
        if (!fijado) return;
        fijado.grupo.style.transform = '';
        var lugar = fijado.grupo.getBoundingClientRect();
        var d = calcularDesplazamiento(fijado, puntoEnPantalla(lugar), lugar, { w: document.documentElement.clientWidth, h: window.innerHeight });
        if (d.x || d.y) fijado.grupo.style.transform = 'translate(' + d.x + 'px,' + d.y + 'px)';
        fijado.grupo.classList.toggle('vt-fijado', !!(d.x || d.y));
        if (Date.now() < fijado.hasta) window.requestAnimationFrame(seguir);
    }

    function fijarBajoElMouse(grupo, evento) {
        if (!evento || !evento.detail) return; // con el teclado no hay mouse que seguir
        var hasta = Date.now() + 2 * ESPERA_MEDIR_MS;
        if (fijado && fijado.grupo === grupo) {
            fijado.hasta = hasta; // clics seguidos: el punto es el del primero, para que no se acumulen redondeos
        } else {
            soltar();
            var punto = puntoEnPantalla(grupo.getBoundingClientRect());
            fijado = { grupo: grupo, x: punto.x, y: punto.y, hasta: hasta };
        }
        fijado.mouseX = evento.screenX;
        fijado.mouseY = evento.screenY;
        window.requestAnimationFrame(seguir);
    }

    document.addEventListener('pointermove', function (evento) {
        if (!fijado || fijado.grupo.contains(evento.target)) return;
        if (Date.now() < fijado.hasta - ESPERA_MEDIR_MS) return; // la ventana todavia se esta acomodando: la posicion del mouse no es confiable
        if (Math.abs(evento.screenX - fijado.mouseX) >= MOVIMIENTO_REAL_PX || Math.abs(evento.screenY - fijado.mouseY) >= MOVIMIENTO_REAL_PX) soltar();
    });

    // Listados: la franja de titulo (titulo-ventana.js la crea y llama aca) no se reacomoda con el ancho.
    function ponerEnFranja(franja) {
        if (!document.querySelector(MARCA_LISTADO) || buscarAncla()) return;
        var grupo = crearGrupoEnBarra();
        // La franja se arrastra para mover la ventana: tocar los botones no tiene que empezar un arrastre.
        grupo.addEventListener('pointerdown', function (evento) { evento.stopPropagation(); });
        franja.appendChild(grupo);
        conectar(grupo);
        pintarNivel();
    }

    // Busca el boton «sin guardar» de la pantalla; devuelve el elemento ANTES del cual insertar (en Existencia, su .ex-ctl).
    // "buscar" (selector -> elemento o null) se inyecta solo en los tests; en la pagina es document.querySelector.
    function buscarAncla(buscar) {
        buscar = buscar || function (selector) { return document.querySelector(selector); };
        // Existencia en modo movimiento (panel de stock del destino): ahi la barra no tiene Excel/PDF/borradores y el ancho lo maneja Movimientos.
        if (buscar('.ex-modo-mov')) return null;
        for (var i = 0; i < ANCLAS.length; i++) {
            var boton = buscar(ANCLAS[i]);
            if (!boton) continue;
            var envoltorio = boton.closest('.ex-ctl');
            return { boton: boton, referencia: envoltorio || boton, enExistencia: !!envoltorio };
        }
        return null;
    }

    function insertarEnBarra(ancla) {
        var grupo = crearGrupoEnBarra();
        if (ancla.enExistencia) {
            // Existencia: la barra son bloques .ex-ctl con una etiqueta de relleno arriba; se arma uno igual para el par.
            var bloque = document.createElement('div');
            bloque.className = 'ex-ctl ex-sec';
            bloque.innerHTML = '<label class="ex-lbl d-none d-md-block">&nbsp;</label>';
            bloque.appendChild(grupo);
            ancla.referencia.parentNode.insertBefore(bloque, ancla.referencia);
        } else {
            ancla.referencia.parentNode.insertBefore(grupo, ancla.referencia);
        }
        conectar(grupo);
    }

    document.addEventListener('DOMContentLoaded', function () {
        if (!aplica()) return;
        claveNivel = CLAVE_NIVEL + seccion();
        var guardado = leer(window.localStorage, claveNivel);
        var anchoBase = base().w; // fija el ancho original antes de que nadie lo cambie
        var reaplicar = decidirReaplicar({
            enApp: enAppInstalada(),
            appIndependiente: window.__appIndependiente,
            abiertaPorNosotros: /^carnisys-trabajo-/.test(window.name || '') && window.name !== NOMBRE_VENTANA_APP,
            conOpener: !!window.opener
        });
        if (!reaplicar) ratioActual = window.outerWidth / anchoBase;
        else if (guardado && guardado.ratio > 0) ratioActual = guardado.ratio;

        // Sin boton «sin guardar» en la pantalla ni marca de listado no se muestra nada (una pastilla flotante tapaba los botones de Guardar/Cancelar).
        var ancla = buscarAncla();
        if (!ancla && !document.querySelector(MARCA_LISTADO)) return;
        if (ancla) insertarEnBarra(ancla);
        pintarNivel();

        // Reaplica lo recordado (mejor esfuerzo: si el navegador no deja redimensionar al abrir, queda el 100 % y el usuario usa los botones).
        if (reaplicar && ratioActual !== 1) {
            aplicarRatio(ratioActual, function (cambio, r) { if (cambio) ratioActual = Math.round(r * 100) / 100; pintarNivel(); });
        }
    });
})();
