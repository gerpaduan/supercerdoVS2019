/* Menu en el pie para celular (2026-12-04, docs/DECISIONS.md "Menu en el pie en celular").
   Abre y cierra la hoja «Mas» (el mismo #accordionSidebar del menu lateral, mostrado desde abajo por Content/css/menu-pie.css) y esconde la barra
   mientras el teclado esta abierto. Solo actua debajo de 768 px; en escritorio no hace nada. Marcado en Views/Shared/_Layout.cshtml (.menu-pie).
   Dependencias: ninguna (JS plano). */
(function (window, document) {
    'use strict';

    var CONSULTA_CELULAR = '(max-width: 767.98px)';
    var CLASE_ABIERTO = 'menu-pie-abierto';
    var CLASE_TECLADO = 'menu-pie-teclado';
    // Deslizar la hoja hacia abajo para cerrarla: distancia minima y desvio horizontal maximo (si se va de costado no es el gesto).
    var DESLIZAR_CIERRA_PX = 70;
    var DESLIZAR_DESVIO_MAX_PX = 60;

    var raiz = document.documentElement;
    var botonMas = document.getElementById('menuPieMas');
    var hoja = document.getElementById('accordionSidebar');
    var velo = document.getElementById('menuPieVelo');
    if (!botonMas || !hoja || !velo) return;

    var mqCelular = window.matchMedia ? window.matchMedia(CONSULTA_CELULAR) : null;
    function esCelular() { return !!(mqCelular && mqCelular.matches); }

    // ---------- hoja «Mas» ----------
    function estaAbierta() { return raiz.classList.contains(CLASE_ABIERTO); }

    function abrir() {
        raiz.classList.add(CLASE_ABIERTO);
        botonMas.setAttribute('aria-expanded', 'true');
        hoja.scrollTop = 0;
        // El foco pasa a la hoja (ya tiene tabindex=0) para que el teclado y los lectores de pantalla arranquen ahi.
        try { hoja.focus({ preventScroll: true }); } catch (e) { hoja.focus(); }
    }

    // devolverFoco: false cuando se cierra porque se eligio un destino (la pagina se va igual).
    function cerrar(devolverFoco) {
        if (!estaAbierta()) return;
        raiz.classList.remove(CLASE_ABIERTO);
        botonMas.setAttribute('aria-expanded', 'false');
        if (devolverFoco !== false) botonMas.focus();
    }

    botonMas.addEventListener('click', function () {
        if (estaAbierta()) cerrar(); else abrir();
    });
    velo.addEventListener('click', function () { cerrar(); });

    document.addEventListener('keydown', function (evento) {
        if (evento.key === 'Escape' && estaAbierta()) cerrar();
    });

    // Elegir un destino cierra la hoja (los items con submenu solo despliegan: tienen href="#").
    hoja.addEventListener('click', function (evento) {
        if (!estaAbierta()) return;
        var enlace = evento.target && evento.target.closest ? evento.target.closest('a[href]') : null;
        if (!enlace || enlace.getAttribute('href') === '#' || enlace.hasAttribute('data-bs-toggle')) return;
        cerrar(false);
    });

    // Deslizar hacia abajo cerrando: solo si la hoja esta en su tope (si no, el dedo esta scrolleando el menu).
    var inicioY = null;
    var inicioX = null;
    hoja.addEventListener('touchstart', function (evento) {
        if (!estaAbierta() || !evento.touches || evento.touches.length !== 1 || hoja.scrollTop > 0) { inicioY = null; return; }
        inicioY = evento.touches[0].clientY;
        inicioX = evento.touches[0].clientX;
    }, { passive: true });
    hoja.addEventListener('touchend', function (evento) {
        if (inicioY === null) return;
        var toque = evento.changedTouches && evento.changedTouches[0];
        var dy = toque ? toque.clientY - inicioY : 0;
        var dx = toque ? Math.abs(toque.clientX - inicioX) : 0;
        inicioY = null;
        if (dy >= DESLIZAR_CIERRA_PX && dx <= DESLIZAR_DESVIO_MAX_PX) cerrar();
    }, { passive: true });

    // Si la pantalla pasa a escritorio (rotar una tablet, agrandar la ventana) con la hoja abierta, se cierra: alli el menu lateral es el de siempre.
    if (mqCelular) {
        var alCambiar = function () { if (!esCelular()) { cerrar(false); raiz.classList.remove(CLASE_TECLADO); } };
        if (mqCelular.addEventListener) mqCelular.addEventListener('change', alCambiar);
        else if (mqCelular.addListener) mqCelular.addListener(alCambiar);
    }

    // Volver con «Atras» puede restaurar la pagina desde la cache del navegador con la hoja abierta: se cierra.
    window.addEventListener('pageshow', function () { cerrar(false); });

    // ---------- teclado ----------
    // Con el foco en un campo de texto el celular muestra el teclado: la barra se esconde (y --menu-pie-alto pasa a 0) para no tapar lo que se escribe.
    // Se decide por el foco y no por el alto de la pantalla porque Chrome y Safari no achican igual la ventana al abrir el teclado.
    var TIPOS_SIN_TECLADO = /^(checkbox|radio|button|submit|reset|file|range|color|image|hidden)$/i;
    function abreTeclado(elemento) {
        if (!elemento || elemento.readOnly || elemento.disabled) return false;
        if (elemento.isContentEditable) return true;
        if (elemento.tagName === 'TEXTAREA') return true;
        if (elemento.tagName !== 'INPUT') return false;
        // inputmode="none": campos con el teclado numerico propio de la pantalla, el del celular no aparece.
        if ((elemento.getAttribute('inputmode') || '').toLowerCase() === 'none') return false;
        return !TIPOS_SIN_TECLADO.test(elemento.type || 'text');
    }

    document.addEventListener('focusin', function (evento) {
        if (!esCelular()) return;
        raiz.classList.toggle(CLASE_TECLADO, abreTeclado(evento.target));
    });
    document.addEventListener('focusout', function () {
        // Al pasar de un campo a otro llega focusout y despues focusin: se espera al siguiente cuadro para leer el foco real.
        window.setTimeout(function () {
            raiz.classList.toggle(CLASE_TECLADO, esCelular() && abreTeclado(document.activeElement));
        }, 0);
    });
})(window, document);
