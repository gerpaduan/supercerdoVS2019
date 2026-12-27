/* Volver al listado desde donde se abrio un registro (2026-12-27, docs/DECISIONS.md "Volver al origen", etapa 2).
   Los enlaces marcados con data-volver llevan returnUrl = la direccion de la pantalla en ese momento, con sus filtros. Al salir se
   anota el registro y la altura; al volver a la misma direccion se cargan las filas que habia, se vuelve a esa altura y se resalta
   la fila. Se arma en el navegador y no en el servidor porque las filas que llegan de a tramos se piden con otra direccion.
   Lo carga _Layout.cshtml antes que app-instalada.js y que los manejadores de cada pantalla. El tablero tiene el suyo
   (home-dashboard-filas.js), que ademas despliega detalles. */
(function (root) {
    'use strict';

    // Enlace al registro con la direccion de vuelta. Pisa la que traiga: la del servidor puede no tener los filtros en vivo.
    function conVuelta(enlace, vuelta, base) {
        var url = new URL(enlace, base);
        url.searchParams.set('returnUrl', vuelta);
        return url.pathname + url.search + url.hash;
    }

    // Identifica el registro sin importar desde donde se lo abre.
    function claveRegistro(enlace, base) {
        var url = new URL(enlace, base);
        url.searchParams.delete('returnUrl');
        return url.pathname + url.search;
    }

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { conVuelta: conVuelta, claveRegistro: claveRegistro };
    }
    if (!root || !root.document) return;

    var document = root.document;
    var PREFIJO = 'volver-al-origen:';
    var CLASE_FILA = 'fila-vuelta';
    var usuarioSeMovio = false;     // si la persona ya se desplazo, no se le mueve la pantalla

    function direccionActual() { return root.location.pathname + root.location.search; }

    function guardar(enlace) {
        try {
            root.sessionStorage.setItem(PREFIJO + direccionActual(), JSON.stringify({
                registro: claveRegistro(enlace.href, root.location.href),
                y: Math.round(root.scrollY),
                mostradas: root.ListadoPorTramos ? root.ListadoPorTramos.mostradas() : 0
            }));
        } catch (error) {
            // Sin sessionStorage se vuelve igual, con los filtros; solo se pierde la altura.
            console.warn('volver-al-origen: no se pudo recordar la posicion', error);
        }
    }

    // Lee la marca y la borra: vale para una sola vuelta.
    function leer() {
        try {
            var clave = PREFIJO + direccionActual();
            var texto = root.sessionStorage.getItem(clave);
            root.sessionStorage.removeItem(clave);
            return texto ? JSON.parse(texto) : null;
        } catch (error) {
            console.warn('volver-al-origen: no se pudo leer la posicion', error);
            return null;
        }
    }

    function resaltar(registro) {
        Array.prototype.forEach.call(document.querySelectorAll('.' + CLASE_FILA), function (fila) { fila.classList.remove(CLASE_FILA); });
        Array.prototype.forEach.call(document.querySelectorAll('a[data-volver]'), function (enlace) {
            // Los enlaces a otros registros (data-volver="otro", p. ej. "Compra #12" en la fila de un pesaje) no marcan su fila.
            if (enlace.getAttribute('data-volver') === 'otro' || claveRegistro(enlace.href, root.location.href) !== registro) return;
            var fila = enlace.closest('tr, .js-registro-card');
            if (fila) fila.classList.add(CLASE_FILA);
        });
    }

    // Fase de captura en window: corre antes que los manejadores de las pantallas, que leen el href y navegan por su cuenta.
    function alAbrir(evento) {
        var enlace = evento.target instanceof root.Element ? evento.target.closest('a[data-volver]') : null;
        if (!enlace) return;
        enlace.href = conVuelta(enlace.href, direccionActual(), root.location.href);
        // Con Ctrl, Shift o la rueda se abre otra pestaña: este listado no se va, no hay nada que recordar.
        if (evento.type === 'click' && !evento.ctrlKey && !evento.metaKey && !evento.shiftKey) guardar(enlace);
    }
    ['click', 'auxclick', 'contextmenu'].forEach(function (tipo) { root.addEventListener(tipo, alAbrir, true); });

    ['wheel', 'touchmove', 'mousedown', 'keydown'].forEach(function (tipo) {
        root.addEventListener(tipo, function () { usuarioSeMovio = true; }, { passive: true });
    });

    // En "load": las pantallas ya aplicaron sus filtros recordados y asegurar() espera lo que hayan pedido.
    root.addEventListener('load', function () {
        var marca = leer();
        if (!marca) return;
        var listo = root.ListadoPorTramos ? root.ListadoPorTramos.asegurar(marca.mostradas) : Promise.resolve();
        listo.then(function () {
            resaltar(marca.registro);
            if (!usuarioSeMovio) root.scrollTo({ top: marca.y, behavior: 'instant' });
        });
    });

    // "Atras" del navegador con la pagina guardada en memoria: ya esta como se dejo, solo falta resaltar.
    root.addEventListener('pageshow', function (evento) {
        var marca = evento.persisted ? leer() : null;
        if (marca) resaltar(marca.registro);
    });
})(typeof window !== 'undefined' ? window : null);
