// Filas del tablero (Home/Index) que abren un registro (2026-12-27, docs/DECISIONS.md "Volver al origen").
//   - tr[data-fila][data-resumen-url]: tocarla despliega el detalle en el lugar (HTML del servidor, se pide una sola vez).
//   - tr[data-fila][data-abrir-url]: tocarla abre el registro directamente (cuenta corriente, pago).
// data-fila = "tipo:id". Al salir hacia un registro se guarda la fila y su posicion en sessionStorage; al volver al tablero con la
// misma direccion se resalta, se vuelve a desplegar si lo estaba y queda a la misma altura de la pantalla.
// Lo usa home-dashboard.js, que dibuja las tablas y avisa cuando cada bloque termino de cargar.
(function (window, document) {
    'use strict';

    var CLAVE = 'dashboard:fila-abierta';
    var MENSAJE_GENERICO = 'No se pudo cargar el detalle. Probá de nuevo.';
    var origen = null;              // fila a restaurar en esta carga: { url, fila, abierta, top, scroll }
    var usuarioSeMovio = false;     // si la persona ya se desplazo, no se le mueve mas la pantalla

    // Direccion del tablero con los filtros elegidos: es la vuelta que reciben los registros.
    function urlTablero() {
        var parametros = new URLSearchParams(window.location.search);
        parametros.set('periodo', document.getElementById('dashboardPeriodo').value);
        parametros.set('idSucursal', document.getElementById('dashboardSucursal').value);
        return window.location.pathname + '?' + parametros.toString();
    }

    // Deja los filtros en la direccion sin recargar (F5 y el "atras" del navegador tambien los conservan).
    function actualizarDireccion() {
        window.history.replaceState(window.history.state, '', urlTablero());
    }

    function conVolver(url) {
        return url + (url.indexOf('?') >= 0 ? '&' : '?') + 'returnUrl=' + encodeURIComponent(urlTablero());
    }

    function buscarFila(clave) {
        return Array.prototype.find.call(document.querySelectorAll('#dashboardHome [data-fila]'), function (fila) {
            return fila.dataset.fila === clave;
        }) || null;
    }

    function guardarOrigen(fila) {
        actualizarDireccion();
        try {
            window.sessionStorage.setItem(CLAVE, JSON.stringify({
                url: urlTablero(),
                fila: fila.dataset.fila,
                abierta: fila.getAttribute('aria-expanded') === 'true',
                top: Math.round(fila.getBoundingClientRect().top),
                scroll: Math.round(window.scrollY)
            }));
        } catch (error) {
            // Sin sessionStorage se vuelve igual al tablero con sus filtros; solo se pierde la posicion.
            console.warn('home-dashboard-filas: no se pudo guardar la fila abierta', error);
        }
    }

    // Lee la marca y la borra: vale para una sola vuelta. Si la direccion no coincide se entro al tablero por otro camino.
    function leerOrigen() {
        origen = null;
        usuarioSeMovio = false;
        try {
            var texto = window.sessionStorage.getItem(CLAVE);
            window.sessionStorage.removeItem(CLAVE);
            var marca = texto ? JSON.parse(texto) : null;
            if (marca && marca.url === window.location.pathname + window.location.search) origen = marca;
        } catch (error) {
            console.warn('home-dashboard-filas: no se pudo leer la fila abierta', error);
        }
        return origen;
    }

    // Tipo de la fila a restaurar ("venta", "deudor"...): home-dashboard.js carga primero ese bloque.
    function tipoPendiente() {
        return origen ? origen.fila.split(':')[0] : '';
    }

    function ubicar(fila) {
        if (usuarioSeMovio) return;
        // Si el registro ya no esta en la lista (p. ej. un elaborado modificado es un registro nuevo) se usa el desplazamiento guardado.
        var destino = fila ? window.scrollY + fila.getBoundingClientRect().top - origen.top : origen.scroll;
        window.scrollTo({ top: Math.max(0, destino), behavior: 'instant' });
    }

    // Resalta y ubica la fila guardada. Se llama al terminar su bloque y otra vez al terminar todos, porque los bloques de arriba
    // cambian de alto mientras cargan.
    function restaurar() {
        if (!origen) return;
        var fila = buscarFila(origen.fila);
        if (fila) {
            fila.classList.add('dash-fila-vuelta');
            if (origen.abierta && fila.getAttribute('aria-expanded') === 'false') {
                alternar(fila).then(function () { if (origen) ubicar(fila); });
            }
        }
        ubicar(fila);
    }

    // Mensaje corto del servidor (texto o JSON {msg}); cualquier otra cosa (una pagina de error) se cambia por uno generico.
    function mensajeDeError(texto) {
        try {
            var json = JSON.parse(texto);
            if (json && typeof json.msg === 'string' && json.msg) return json.msg;
        } catch (errorJson) {
            // No era JSON: se evalua como texto plano.
        }
        return texto && texto.length <= 200 && texto.indexOf('<') < 0 ? texto : MENSAJE_GENERICO;
    }

    function cargarDetalle(fila, panel) {
        panel.innerHTML = '<div class="dashboard-subtle py-2">Cargando detalle…</div>';

        return fetch(conVolver(fila.dataset.resumenUrl), { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (respuesta) {
                // Con la sesion vencida el servidor redirige al login y el fetch lo sigue solo.
                if (respuesta.redirected) throw new Error('Tu sesión venció. Recargá la página.');
                return respuesta.text().then(function (texto) {
                    if (!respuesta.ok) throw new Error(mensajeDeError(texto));
                    return texto;
                });
            })
            .then(function (html) {
                panel.innerHTML = html;
                // El detalle de venta ya trae su "Abrir detalle"; a elaborados y movimientos se les agrega el boton.
                if (!panel.querySelector('.venta-abrir-detalle')) {
                    var boton = document.createElement('a');
                    boton.className = 'btn btn-sm btn-outline-primary mt-2';
                    boton.href = conVolver(fila.dataset.abrirUrl);
                    boton.innerHTML = '<i class="fas fa-file-alt"></i> Abrir completo';
                    panel.appendChild(boton);
                }
            })
            .catch(function (error) {
                console.error('home-dashboard-filas: no se pudo cargar el detalle de ' + fila.dataset.fila, error);
                panel.textContent = error && error.message ? error.message : MENSAJE_GENERICO;
                fila.dataset.recargar = 'true';     // al volver a desplegar se reintenta
            });
    }

    // Despliega o pliega el detalle. Devuelve una promesa que termina cuando el contenido esta puesto.
    function alternar(fila) {
        var abrir = fila.getAttribute('aria-expanded') !== 'true';
        var detalle = fila.nextElementSibling;
        if (!detalle || !detalle.classList.contains('dash-detalle')) {
            detalle = document.createElement('tr');
            detalle.className = 'dash-detalle';
            detalle.dataset.filaDetalle = fila.dataset.fila;
            detalle.innerHTML = '<td colspan="' + fila.cells.length + '"><div class="dash-panel"></div></td>';
            fila.after(detalle);
            fila.dataset.recargar = 'true';
        }

        fila.setAttribute('aria-expanded', abrir ? 'true' : 'false');
        detalle.hidden = !abrir;
        if (!abrir || fila.dataset.recargar !== 'true') return Promise.resolve();
        delete fila.dataset.recargar;
        return cargarDetalle(fila, detalle.querySelector('.dash-panel'));
    }

    function activar(fila) {
        if (fila.dataset.resumenUrl) {
            alternar(fila);
            return;
        }
        guardarOrigen(fila);
        window.location.href = conVolver(fila.dataset.abrirUrl);
    }

    function alHacerClic(evento) {
        if (evento.defaultPrevented || !(evento.target instanceof Element)) return;
        var link = evento.target.closest('a[href]');
        var detalle = evento.target.closest('.dash-detalle');
        var fila = detalle ? buscarFila(detalle.dataset.filaDetalle) : evento.target.closest('[data-fila]');
        if (!fila) return;

        if (link) {
            // Ctrl / Shift + clic abre otra pestaña: el tablero no se va, no hay nada que recordar.
            if (!evento.ctrlKey && !evento.metaKey && !evento.shiftKey) guardarOrigen(fila);
            return;
        }
        // Dentro del detalle, o seleccionando texto para copiar, no se pliega ni se abre nada.
        if (detalle || !fila.matches('tr') || String(window.getSelection())) return;
        activar(fila);
    }

    function alPresionarTecla(evento) {
        if (evento.key !== 'Enter' && evento.key !== ' ') return;
        if (!(evento.target instanceof Element) || !evento.target.matches('tr[data-fila]')) return;
        evento.preventDefault();
        activar(evento.target);
    }

    function iniciar() {
        var tablero = document.getElementById('dashboardHome');
        tablero.addEventListener('click', alHacerClic);
        tablero.addEventListener('keydown', alPresionarTecla);
        ['wheel', 'touchmove', 'mousedown', 'keydown'].forEach(function (tipo) {
            window.addEventListener(tipo, function () { usuarioSeMovio = true; }, { passive: true });
        });
        // "Atras" del navegador con la pagina guardada en memoria: ya esta como se dejo; solo falta resaltar la fila.
        window.addEventListener('pageshow', function (evento) {
            if (evento.persisted && leerOrigen()) restaurar();
        });
        leerOrigen();
    }

    window.DashboardFilas = {
        iniciar: iniciar,
        conVolver: conVolver,
        actualizarDireccion: actualizarDireccion,
        tipoPendiente: tipoPendiente,
        restaurar: restaurar,
        terminar: function () { restaurar(); origen = null; },
        olvidar: function () { origen = null; }
    };
})(window, document);
