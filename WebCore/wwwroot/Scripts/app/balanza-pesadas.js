/*
 * Historial de pesadas de la balanza (2026-12-26): con Ventas/POS abierto, le pide al agente local las pesadas que todavia no
 * estan en el servidor, las sube y le confirma cuales llegaron. Las guarda el agente (Carnisys.Balanza.Agent 2.4+), no el
 * navegador: si algo falla quedan ahi y se reintenta en la vuelta siguiente. El cajero no ve nada.
 * Una sola pestaña a la vez (navigator.locks). Configuracion: atributos data-* del <script> (Views/Shared/_BalanzaPesadas.cshtml).
 * Ver docs/DECISIONS.md "Historial de pesadas".
 */
(function (window) {
    'use strict';

    var CANDADO = 'balanza-pesadas-subida';
    // Tandas seguidas como maximo (de 200): una PC que estuvo dias sin conexion no ocupa la red de corrido.
    var TANDAS_MAXIMAS = 10;
    var ESPERA_AGENTE_MS = 4000;
    var PRIMERA_VUELTA_MS = 5000;

    var script = window.document && window.document.currentScript;
    var config = script ? script.dataset : null;
    var subiendo = false;

    function token() {
        var input = window.document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')
            || window.document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // Pedido con limite de tiempo que solo resuelve con una respuesta JSON correcta.
    function pedirJson(url, opciones, esperaMs) {
        var corte = new window.AbortController();
        var reloj = window.setTimeout(function () { corte.abort(); }, esperaMs);
        opciones.signal = corte.signal;
        opciones.cache = 'no-store';
        return window.fetch(url, opciones).then(function (r) {
            // Sin sesion el servidor redirige al login (HTML).
            if (!r.ok || r.redirected) throw new Error('respuesta ' + r.status);
            return r.json();
        }).finally(function () { window.clearTimeout(reloj); });
    }

    // Una tanda. Resuelve true si puede haber mas para subir.
    function subirTanda(opciones) {
        var agente = window.CarnisysBalanza.urlAgente();
        var empresa = '?empresa=' + encodeURIComponent(opciones.empresa);
        return pedirJson(agente + '/pesadas' + empresa, {}, ESPERA_AGENTE_MS).then(function (r) {
            var pesadas = (r && r.pesadas) || [];
            if (!pesadas.length) return false;
            return pedirJson(opciones.url, {
                method: 'POST',
                credentials: 'same-origin',
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token(), 'X-Requested-With': 'XMLHttpRequest' },
                body: JSON.stringify({ instalacion: r.instalacion, equipo: r.equipo, ahora: r.ahora, pesadas: pesadas })
            }, 30000).then(function (guardado) {
                var ids = guardado && guardado.ok ? guardado.ids || [] : [];
                if (!ids.length) return false;
                return pedirJson(agente + '/pesadas/entregadas' + empresa, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({ ids: ids })
                }, ESPERA_AGENTE_MS).then(function (c) { return !!c && c.marcadas > 0; });
            });
        });
    }

    function subirTodo(opciones, tanda) {
        return subirTanda(opciones).then(function (hayMas) {
            return hayMas && tanda < TANDAS_MAXIMAS ? subirTodo(opciones, tanda + 1) : undefined;
        });
    }

    // Una vuelta. Con un agente que no guarda pesadas (o sin agente) no pide nada.
    function subir(opciones) {
        if (subiendo || !window.CarnisysBalanza || !window.CarnisysBalanza.guardaPesadas()) return Promise.resolve();
        subiendo = true;
        var locks = window.navigator && window.navigator.locks;
        var tarea = locks && locks.request
            ? locks.request(CANDADO, { ifAvailable: true }, function (candado) { return candado ? subirTodo(opciones, 1) : undefined; })
            : subirTodo(opciones, 1);
        return Promise.resolve(tarea)
            .catch(function (e) { window.console.warn('Pesadas de la balanza: no se pudieron subir, se reintenta', e && e.message); })
            .then(function () { subiendo = false; });
    }

    window.BalanzaPesadas = { subir: subir };
    if (!config || !config.url) return;

    var opciones = { url: config.url, empresa: config.empresa };
    window.setTimeout(function () { subir(opciones); }, PRIMERA_VUELTA_MS);
    window.setInterval(function () { subir(opciones); }, (Number(config.segundos) || 60) * 1000);
})(window);
