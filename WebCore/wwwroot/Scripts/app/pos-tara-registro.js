// Registro silencioso de las advertencias de tara del POS (Ventas y Expendios) para el admin. Recibe cada advertencia
// resuelta de pos-balanza.js (CONFIRMADA con ESPACIO/BOTON, DESCARTADA o CIERRE_PESTANA) y la manda al servidor, que la
// guarda en Actividades (sin campanita). Ver docs/DECISIONS.md "Taras de balanza" (reglas 2026-12-09).
//
// Reglas que conviene no romper:
//  - El cajero no se entera de este envio: cualquier falla se ignora (el aviso visible lo da pos-balanza.js).
//  - Los tiempos viajan como duraciones (segundos); el servidor calcula las horas reales con su propio reloj.
//  - Al cerrar la pestana se entrega la advertencia pendiente (keepalive) para no perderla.
(function (window) {
    'use strict';

    // Mismo token antiforgery que usan los demas POST del POS (partial #globalAntiForgeryToken de la vista).
    function token() {
        var input = document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // Identificador del episodio para que el servidor descarte un reenvio duplicado (pagehide + envio normal).
    function nuevoId() {
        if (window.crypto && typeof window.crypto.randomUUID === 'function') return window.crypto.randomUUID();
        return 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, function (c) {
            var r = Math.random() * 16 | 0;
            return (c === 'x' ? r : (r & 0x3 | 0x8)).toString(16);
        });
    }

    function segundosHasta(t, referencia) {
        return typeof t === 'number' ? Math.max(0, Math.round((referencia - t) / 100) / 10) : 0;
    }

    // opciones: { habilitado, url, pantalla: 'VENTA' | 'EXPENDIO', idSucursalPOS, posInstanceId }
    function create(opciones) {
        var cfg = opciones || {};
        var activo = cfg.habilitado === true && !!cfg.url;

        // Convierte la advertencia resuelta (pos-balanza.js resolverAdvertencia) al cuerpo del POST.
        function armarCuerpo(evento) {
            var l = evento.linea;
            return {
                idEpisodio: nuevoId(),
                pantalla: cfg.pantalla || 'VENTA',
                idSucursalPOS: Number(cfg.idSucursalPOS) || 0,
                posInstanceId: cfg.posInstanceId || '',
                tipo: evento.regla,
                motivoCierre: evento.motivo || '',
                confirmacion: evento.confirmacion || '',
                taraKg: Number(evento.taraKg) || 0,
                segundosDesdeEvento: typeof evento.segundosDesdeEvento === 'number' ? evento.segundosDesdeEvento : null,
                segundosDesdeAdvertencia: segundosHasta(evento.t, Date.now()),
                lineas: l ? [{
                    estado: 'CONFIRMADA',
                    // Como texto: el DTO del servidor lo declara string y System.Text.Json no convierte numeros; con un
                    // numero llegaba el pedido entero vacio y la advertencia se perdia sin error (prueba 2026-12-09).
                    codigo: String(l.codigo == null ? '' : l.codigo),
                    kg: Number(l.kg) || 0,
                    clientId: l.clientId || null,
                    segundosAtras: 0
                }] : []
            };
        }

        function enviar(evento, keepalive) {
            if (!activo || !evento) return;
            var cuerpo;
            try {
                cuerpo = JSON.stringify(armarCuerpo(evento));
            } catch (e) {
                // Un evento mal formado no puede romper el POS; se deja rastro en la consola para soporte.
                if (window.console) window.console.warn('Taras de balanza: no se pudo armar el registro', e);
                return;
            }
            window.fetch(cfg.url, {
                method: 'POST',
                credentials: 'same-origin',
                keepalive: keepalive === true,
                headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token() },
                body: cuerpo
            }).catch(function () { /* silencioso a proposito: el cajero no debe notar nada (ver cabecera) */ });
        }

        return {
            // Para pasar como options.tara.onAdvertencia de pos-balanza.js.
            onAdvertencia: function (evento) { enviar(evento, keepaliveSiguiente); },
            // Engancha el cierre de pestana: cerrarPendiente(motivo) resuelve la advertencia pendiente y pos-balanza.js la
            // entrega por onAdvertencia en el mismo momento; la marca keepaliveSiguiente hace que ese envio sobreviva al cierre.
            engancharCierre: function (cerrarPendiente) {
                if (!activo || typeof cerrarPendiente !== 'function') return;
                window.addEventListener('pagehide', function () {
                    keepaliveSiguiente = true;
                    try { cerrarPendiente('CIERRE_PESTANA'); } finally { keepaliveSiguiente = false; }
                });
            }
        };
    }

    // pos-balanza.js llama onAdvertencia de forma sincronica dentro de cerrarPendiente: esta marca hace que ese envio use keepalive.
    var keepaliveSiguiente = false;

    window.POSTaraRegistro = { create: create };
})(window);
