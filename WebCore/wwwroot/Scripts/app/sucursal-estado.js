/* Sucursal en la que esta parado el usuario: avisarle a las otras pestañas que cambio y enterarse de que la cambiaron (2026-12-30).
   La sucursal es del USUARIO (columna de Usuarios) y el servidor la relee en cada pedido: cambiarla en una pestaña o en otra PC con la misma cuenta
   cambia la de todas. Como ahora el nombre esta siempre a la vista, una pantalla abierta de antes mostraria un nombre que ya no vale.
   Que expone (window.SucursalEstado):
    - anunciarCambio(): lo llama quien cambio la sucursal; despierta a las otras pestañas de este navegador (evento storage).
    - vigilar({urlEstado, segundos, puedeConsultar, alRecibir}): le pregunta al servidor (Login/SucursalActual) al volver a la pestaña, cuando otra pestaña
      anuncia un cambio y, si segundos > 0, cada tanto (sirve para otra PC). alRecibir({id, nombre}) corre con cada respuesta valida; el que llama compara.
   Un fallo de red, la sesion caida o una respuesta rara NUNCA avisan nada: se reintenta en la proxima vuelta.
   Lo usan modal-sucursales.js (panel) y pos-sucursal.js (punto de venta y expendio). Decision: docs/DECISIONS.md (2026-12-30, «Sucursal siempre a la vista»). */
(function (window, document) {
    'use strict';

    var CLAVE_ANUNCIO = 'carnisys-sucursal-cambiada';
    var MS_SEGUNDO = 1000;
    // Volver a la ventana dispara focus y visibilitychange casi juntos (y con cada Alt+Tab): una sola consulta cada tanto.
    var MIN_ENTRE_CONSULTAS_MS = 3000;

    function anunciarCambio() {
        try {
            window.localStorage.setItem(CLAVE_ANUNCIO, String(Date.now()));
        } catch (e) {
            console.warn('[sucursal] sin localStorage: las otras pestañas se enteran recien al volver a ellas', e);
        }
    }

    // Saca {id, nombre} de la respuesta del servidor, o null si no es la esperada (HTML del login, error, sin sesion).
    function leerRespuesta(resp) {
        if (!resp || resp.ok !== true || typeof resp.idSucursal !== 'number') return null;
        return { id: resp.idSucursal, nombre: String(resp.sucursalNombre || '') };
    }

    function vigilar(cfg) {
        if (!cfg || !cfg.urlEstado || typeof cfg.alRecibir !== 'function') return null;
        var consultando = false;
        var ultima = 0;

        function consultar() {
            if (consultando || (typeof cfg.puedeConsultar === 'function' && !cfg.puedeConsultar())) return;
            consultando = true;
            ultima = Date.now();
            window.fetch(cfg.urlEstado, { credentials: 'same-origin', cache: 'no-store', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
                .then(function (r) { return r.ok && !r.redirected ? r.json() : null; })
                .then(function (resp) {
                    var estado = leerRespuesta(resp);
                    if (estado) cfg.alRecibir(estado);
                })
                .catch(function (e) { console.warn('[sucursal] no se pudo consultar la sucursal actual; se reintenta', e); })
                .then(function () { consultando = false; });
        }

        function alVolver() {
            if (document.visibilityState === 'hidden' || Date.now() - ultima < MIN_ENTRE_CONSULTAS_MS) return;
            consultar();
        }

        if (cfg.segundos > 0) {
            // Con la pestaña oculta no se consulta: al volver a ella se consulta en el momento.
            window.setInterval(function () { if (document.visibilityState !== 'hidden') consultar(); }, cfg.segundos * MS_SEGUNDO);
        }
        document.addEventListener('visibilitychange', alVolver);
        window.addEventListener('focus', alVolver);
        // storage solo llega a las OTRAS pestañas del mismo navegador, no a la que hizo el cambio.
        window.addEventListener('storage', function (evento) { if (evento.key === CLAVE_ANUNCIO) consultar(); });
        return { consultar: consultar };
    }

    window.SucursalEstado = { anunciarCambio: anunciarCambio, vigilar: vigilar, leerRespuesta: leerRespuesta };
})(window, document);
