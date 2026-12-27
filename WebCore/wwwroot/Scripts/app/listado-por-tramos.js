/* Listados de a 100 registros (2026-12-21, ver docs/DECISIONS.md "Listados de a 100" y Helpers/ListadoPorTramos.cs).
   La pagina trae el primer tramo; al acercarse al final (o con "Mostrar más") se pide el siguiente a la misma URL y se
   agregan sus filas. La lista se marca con data-tramo-filas y el pie con data-tramo-pie (Views/Shared/_ListadoTramo.cshtml).
   Un solo listado por pagina. Avisa con el evento "listado-tramos:cambio" en document (detail: { reinicio, total, importe, filas }). */
(function (root) {
    'use strict';

    // Tope del servidor por pedido (ListadoPorTramos.MaximoPorPedido).
    var MAXIMO_POR_PEDIDO = 1000;

    // URL del tramo: la de la pagina, con los filtros en vivo (extras) y desde donde seguir. Los extras vacios no viajan.
    function armarUrl(ruta, busqueda, extras, pedido) {
        var params = new URLSearchParams(busqueda || '');
        Object.keys(extras || {}).forEach(function (clave) {
            if (extras[clave]) params.set(clave, extras[clave]);
            else params.delete(clave);
        });
        params.set('tramo', 'true');
        ['despuesDe', 'omitir', 'cantidad'].forEach(function (clave) {
            if (pedido && pedido[clave] > 0) params.set(clave, String(pedido[clave]));
            else params.delete(clave);
        });
        return ruta + '?' + params.toString();
    }

    // El primer encabezado de dia que llega ya esta puesto si el tramo anterior termino en ese mismo dia.
    function encabezadoRepetido(ultimaFecha, primeraFecha) {
        return !!primeraFecha && primeraFecha === ultimaFecha;
    }

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { armarUrl: armarUrl, encabezadoRepetido: encabezadoRepetido };
    }
    if (!root || !root.document) return;

    var document = root.document;
    var lista = document.querySelector('[data-tramo-filas]');
    var pie = document.querySelector('[data-tramo-pie]');
    if (!lista || !pie) return;

    var extras = {};
    var solicitud = 0;          // descarta la respuesta de un pedido que otro mas nuevo dejo viejo
    var enCurso = null;         // promesa del pedido en curso
    var observador = null;

    function numero(nombre) { return parseInt(pie.getAttribute('data-' + nombre), 10) || 0; }
    function hayMas() { return pie.getAttribute('data-hay-mas') === '1'; }

    function mostrarError(reintentar) {
        pie.textContent = '';
        var texto = document.createElement('span');
        texto.className = 'text-danger';
        texto.textContent = 'No se pudo cargar el listado. ';
        var boton = document.createElement('button');
        boton.type = 'button';
        boton.className = 'btn btn-sm btn-outline-secondary';
        boton.textContent = 'Reintentar';
        boton.addEventListener('click', reintentar);
        pie.appendChild(texto);
        pie.appendChild(boton);
    }

    function aplicar(html, reinicio) {
        var recibido = new DOMParser().parseFromString(html, 'text/html');
        var filas = recibido.querySelector('[data-tramo-filas]');
        var pieNuevo = recibido.querySelector('[data-tramo-pie]');
        // Sin las marcas no es un tramo (p. ej. "Acceso denegado"): se avisa en vez de vaciar la lista.
        if (!filas || !pieNuevo) throw new Error('La respuesta no es un tramo del listado.');

        if (reinicio) {
            lista.textContent = '';
        } else {
            var actuales = lista.querySelectorAll('[data-fecha-grupo]');
            var primero = filas.querySelector('[data-fecha-grupo]');
            if (primero && actuales.length && encabezadoRepetido(actuales[actuales.length - 1].getAttribute('data-fecha-grupo'), primero.getAttribute('data-fecha-grupo'))) {
                primero.remove();
            }
        }
        var fragmento = document.createDocumentFragment();
        while (filas.firstChild) fragmento.appendChild(document.adoptNode(filas.firstChild));
        var nuevas = Array.prototype.slice.call(fragmento.children);
        lista.appendChild(fragmento);

        pieNuevo = document.adoptNode(pieNuevo);
        pie.replaceWith(pieNuevo);
        pie = pieNuevo;
        observar();
        document.dispatchEvent(new CustomEvent('listado-tramos:cambio', {
            detail: { reinicio: reinicio, total: numero('total'), importe: parseFloat(pie.getAttribute('data-importe')) || 0, filas: nuevas }
        }));
    }

    function pedir(reinicio, cantidad) {
        var actual = ++solicitud;
        var url = armarUrl(root.location.pathname, root.location.search, extras, reinicio
            ? { cantidad: cantidad }
            : { despuesDe: numero('ultimo'), omitir: numero('mostradas'), cantidad: cantidad });
        var boton = pie.querySelector('[data-tramo-mas]');
        if (boton) { boton.disabled = true; boton.textContent = 'Cargando…'; }
        if (reinicio) lista.style.opacity = '.5';

        // silentLoading: no abre el cartel global de "Cargando".
        enCurso = root.fetch(url, { silentLoading: true, credentials: 'same-origin', cache: 'no-store', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (respuesta) {
                // Sesion vencida: el servidor redirige al login y fetch lo sigue solo.
                if (!respuesta.ok || respuesta.redirected) throw new Error('Respuesta ' + respuesta.status);
                return respuesta.text();
            })
            .then(function (html) { if (actual === solicitud) aplicar(html, reinicio); })
            .catch(function (error) {
                if (actual !== solicitud) return;
                console.error('listado-por-tramos: no se pudo cargar', error);
                mostrarError(function () { pedir(reinicio, cantidad); });
            })
            .then(function () {
                if (actual !== solicitud) return;
                enCurso = null;
                if (reinicio) lista.style.opacity = '';
            });
        return enCurso;
    }

    function cargarMas() {
        if (!enCurso && hayMas()) pedir(false);
    }

    // Carga sola al acercarse al final. Tras un error el pie queda sin observar: se sigue con "Reintentar".
    function observar() {
        if (observador) observador.disconnect();
        if (!hayMas() || typeof root.IntersectionObserver !== 'function') return;
        observador = new root.IntersectionObserver(function (entradas) {
            if (entradas.some(function (entrada) { return entrada.isIntersecting; })) {
                observador.disconnect();
                cargarMas();
            }
        }, { rootMargin: '400px' });
        observador.observe(pie);
    }

    document.addEventListener('click', function (evento) {
        if (evento.target instanceof root.Element && evento.target.closest('[data-tramo-mas]')) cargarMas();
    });

    // Espera el pedido en curso y los que lo hayan reemplazado.
    function listo() {
        return enCurso ? enCurso.then(listo) : Promise.resolve();
    }

    root.ListadoPorTramos = {
        // Filtros en vivo que ya aplico el servidor en la pagina: solo se guardan para los tramos siguientes.
        usar: function (nuevosExtras) { extras = nuevosExtras || {}; },
        // Vuelve a pedir desde el principio con otros filtros en vivo.
        recargar: function (nuevosExtras) { extras = nuevosExtras || {}; return pedir(true); },
        // Filas cargadas ahora; asegurar(n) carga hasta tener n (tope: un pedido) para volver a la misma fila.
        mostradas: function () { return numero('mostradas'); },
        asegurar: function (cantidad) {
            return listo().then(function () {
                var faltan = Math.min(cantidad - numero('mostradas'), MAXIMO_POR_PEDIDO);
                return faltan > 0 && hayMas() ? pedir(false, faltan) : undefined;
            });
        }
    };

    // Volver con "atras" o recargar: se cargan otra vez las filas que habia y se vuelve a la misma altura (el navegador solo no puede:
    // la pagina llega con un tramo). Ventas/Index lo resuelve aparte, junto con las tarjetas abiertas (data-tramo-vuelta-propia).
    // La direccion se lee cada vez: las pantallas de Lineas la cambian al filtrar en vivo.
    function claveVuelta() { return 'listado-tramos-vuelta:' + root.location.pathname + root.location.search; }
    if (!lista.hasAttribute('data-tramo-vuelta-propia')) {
        root.addEventListener('pagehide', function () {
            try {
                root.sessionStorage.setItem(claveVuelta(), JSON.stringify({ mostradas: numero('mostradas'), y: Math.round(root.scrollY) }));
            } catch (error) {
                console.warn('listado-por-tramos: no se pudo recordar la posicion', error);
            }
        });
        // En "load": las pantallas ya pidieron su vista o sus filtros recordados y asegurar() los espera.
        root.addEventListener('load', function () {
            var navegacion = root.performance.getEntriesByType('navigation')[0];
            if (!navegacion || (navegacion.type !== 'back_forward' && navegacion.type !== 'reload')) return;
            var vuelta = null;
            try {
                vuelta = JSON.parse(root.sessionStorage.getItem(claveVuelta()));
            } catch (error) {
                console.warn('listado-por-tramos: no se pudo leer la posicion', error);
            }
            if (!vuelta || !(vuelta.y > 0)) return;
            root.ListadoPorTramos.asegurar(vuelta.mostradas).then(function () { root.scrollTo(0, vuelta.y); });
        });
    }

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', observar);
    else observar();
})(typeof window !== 'undefined' ? window : null);
