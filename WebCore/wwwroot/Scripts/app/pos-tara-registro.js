// Registro silencioso de las taras de balanza del POS (Ventas y Expendios) para el admin. Recibe los eventos del detector
// (Scripts/carnisys-tara.js, via pos-balanza.js) y los manda al servidor, que los guarda como advertencia en Actividades
// (sin campanita). Ver docs/DECISIONS.md "Taras de balanza".
//
// Reglas que conviene no romper:
//  - El cajero no se entera de este envio: cualquier falla se ignora (el aviso visible lo da pos-balanza.js).
//  - Los tiempos viajan como "segundos atras" medidos con el reloj monotonico del detector (performance.now); el servidor
//    calcula las horas reales con su propio reloj. Cambiar la hora de la PC no altera el registro.
//  - Al cerrar la pestana se entrega el episodio abierto (keepalive) para no perder lo que estaba en curso.
(function (window) {
    'use strict';

    function ahora() {
        return window.performance && typeof window.performance.now === 'function' ? window.performance.now() : Date.now();
    }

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

    function segundosAtras(t, referencia) {
        return typeof t === 'number' ? Math.max(0, Math.round((referencia - t) / 100) / 10) : null;
    }

    // opciones: { habilitado, url, pantalla: 'VENTA' | 'EXPENDIO', idSucursalPOS, posInstanceId }
    function create(opciones) {
        var cfg = opciones || {};
        var activo = cfg.habilitado === true && !!cfg.url;

        // Convierte el evento del detector al cuerpo del POST (sin referencias a objetos de la pantalla).
        function armarCuerpo(evento) {
            var t = ahora();
            return {
                idEpisodio: nuevoId(),
                pantalla: cfg.pantalla || 'VENTA',
                idSucursalPOS: Number(cfg.idSucursalPOS) || 0,
                posInstanceId: cfg.posInstanceId || '',
                tipo: evento.tipo,
                motivoCierre: evento.motivoCierre || '',
                taraKg: Number(evento.taraKg) || 0,
                taraObservada: evento.taraObservada === true,
                negativoMaxKg: Number(evento.negativoMaxKg) || 0,
                cortadaAntesDeLaTara: evento.cortadaAntesDeLaTara === true,
                taraBorradaEnNegativo: evento.taraBorradaEnNegativo === true,
                cruces: Number(evento.cruces) || 0,
                segundosDesdeTara: segundosAtras(evento.tTara, t),
                segundosDesdeNegativo: segundosAtras(evento.tNegativo, t),
                segundosDesdePrimerCruce: segundosAtras(evento.tPrimerCruce, t),
                segundosDesdeFin: segundosAtras(evento.tFin, t),
                lineas: (evento.lineas || []).map(function (l) {
                    return {
                        estado: l.estado,
                        codigo: l.codigo,
                        kg: Number(l.kg) || 0,
                        precio: Number(l.precio) || 0,
                        clientId: l.clientId || null,
                        segundosAtras: segundosAtras(l.t, t)
                    };
                })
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
            // Para pasar como options.tara.onEvento de pos-balanza.js.
            onEvento: function (evento) { enviar(evento, keepaliveSiguiente); },
            // Engancha el cierre de pestana: cerrarPendiente(motivo) cierra el episodio abierto y el detector lo entrega por
            // onEvento en el mismo momento; la marca keepaliveSiguiente hace que ese envio sobreviva al cierre.
            engancharCierre: function (cerrarPendiente) {
                if (!activo || typeof cerrarPendiente !== 'function') return;
                window.addEventListener('pagehide', function () {
                    keepaliveSiguiente = true;
                    try { cerrarPendiente('CIERRE_PESTANA'); } finally { keepaliveSiguiente = false; }
                });
            }
        };
    }

    // El detector llama onEvento de forma sincronica dentro de cerrarPendiente: esta marca hace que ese envio use keepalive.
    var keepaliveSiguiente = false;

    window.POSTaraRegistro = { create: create };
})(window);
