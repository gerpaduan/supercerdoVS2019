// Utilidades: asistente «Preparar esta PC» (2026-12-09). Para un usuario sin experiencia, en pasos cortos:
//   1) balanza y 2) impresora de tickets: si el agente ya responde lo informa; si no, pregunta si la PC lo usa y, si si, lo instala con la
//      descarga guiada de agente-instalador.js (detecta solo cuando queda instalado);
//   3) inicio automatico: abre carnisys-agentes://asegurar para que Chrome pregunte AHORA (con la explicacion en pantalla) y no en medio
//      de una venta; con «Permitir siempre» no vuelve a preguntar;
//   4) acceso en el escritorio: instala Punto de venta / Punto de expendio como app (reusa los botones de «Aplicaciones instalables»); solo si esa
//      tarjeta se muestra (desde 2026-12-20 esta oculta por defecto: el asistente queda en 4 pasos);
//   5) resumen.
// Con un agente instalado pero mas viejo que el publicado, ofrece «Actualizar» / «Seguir sin actualizar» (2026-12-20).
// Se abre con el boton #btnPrepararPc o solo, con ?preparar=1 (lo usa el aviso de agentes-locales.js). Detalle del arranque de los agentes:
// docs/06-datos-e-integraciones/balanzas-e-impresoras.md. Pantalla: docs/11-manual-de-uso/pantallas/Home.Utilidades.md.
(function (window, document) {
    'use strict';

    var raiz = document.getElementById('agentesEstaPc');
    var btn = document.getElementById('btnPrepararPc');
    if (!raiz || !btn || !window.Swal || !window.CarnisysAgenteInstalador) return;

    var PASOS = [
        { clave: 'balanza', titulo: 'Balanza', pregunta: '¿Esta PC tiene una balanza conectada?', para: 'pesar desde CarniSys (POS, Elaborados, Stock)' },
        { clave: 'impresion', titulo: 'Impresora de tickets', pregunta: '¿Esta PC tiene una impresora de tickets?', para: 'imprimir los tickets del POS sin el cuadro de impresión del navegador' }
    ];
    // El paso 4 (apps en el escritorio) existe solo si Utilidades muestra los botones de «Aplicaciones instalables». Desde 2026-12-20 esa tarjeta
    // esta oculta por defecto (Pwa:MiniAppsInstalables, WebCore/Helpers/MiniAppsPwa.cs): entonces el asistente tiene 4 pasos y el resumen no muestra esa fila.
    var HAY_PASO_ESCRITORIO = !!(document.getElementById('btnUtilidadesInstalarVentas') || document.getElementById('btnUtilidadesInstalarPuntosExpendio'));
    var TOTAL_PASOS = HAY_PASO_ESCRITORIO ? 5 : 4;

    function encabezado(numero, titulo) {
        return 'Paso ' + numero + ' de ' + TOTAL_PASOS + ' · ' + titulo;
    }

    // Paso de un agente. Resuelve con 'ok' (instalado y al dia), 'desactualizado' (eligio seguir con una version vieja), 'pendiente' (eligio
    // instalar o actualizar pero no se detecto), 'omitido' o 'cancelado'.
    // Usa refrescar() (la misma comprobacion que la fila del agente: compara con la version publicada). Antes usaba detectar() y con un agente
    // viejo (p. ej. 2.1.0 con la 2.3.0 publicada) decia «ya está instalado y funcionando» sin ofrecer actualizar (aviso del usuario, 2026-12-20).
    function pasoAgente(numero, paso) {
        var instancia = window.CarnisysAgenteInstalador.obtener(paso.clave);
        if (!instancia) return Promise.resolve('omitido');

        return instancia.refrescar().then(function (agente) {
            var comprobacion = instancia.estadoActual ? instancia.estadoActual() : { accion: null };
            if (agente && comprobacion.accion === 'actualizar') {
                return window.Swal.fire({
                    icon: 'info',
                    title: encabezado(numero, paso.titulo),
                    html: '<p class="small mb-0">El agente está instalado' + (agente.version ? ' (versión ' + agente.version + ')' : '') +
                        ', pero hay una versión nueva' + (comprobacion.publicada ? ': ' + comprobacion.publicada : '') + '.</p>',
                    showDenyButton: true,
                    showCancelButton: true,
                    confirmButtonText: 'Actualizar',
                    denyButtonText: 'Seguir sin actualizar',
                    denyButtonColor: '#6e7881', // gris: seguir no es una accion peligrosa
                    cancelButtonText: 'Salir'
                }).then(function (r) {
                    if (r.isConfirmed) {
                        return instancia.instalar().then(function () {
                            var despues = instancia.estadoActual();
                            return despues.agente && despues.accion !== 'actualizar' ? 'ok' : 'pendiente';
                        });
                    }
                    if (r.isDenied) return 'desactualizado';
                    return 'cancelado';
                });
            }
            if (agente) {
                return window.Swal.fire({
                    icon: 'success',
                    title: encabezado(numero, paso.titulo),
                    html: '<p class="small mb-0">El agente ya está instalado y funcionando en esta PC' +
                        (agente.version ? ' (versión ' + agente.version + ')' : '') + '.</p>',
                    confirmButtonText: 'Siguiente',
                    showCancelButton: true,
                    cancelButtonText: 'Salir'
                }).then(function (r) { return r.isConfirmed ? 'ok' : 'cancelado'; });
            }

            return window.Swal.fire({
                icon: 'question',
                title: encabezado(numero, paso.titulo),
                html: '<p class="mb-2">' + paso.pregunta + '</p><p class="small text-muted mb-0">El agente es un programa chico que queda junto al reloj de Windows y sirve para ' + paso.para + '.</p>',
                showDenyButton: true,
                showCancelButton: true,
                confirmButtonText: 'Sí, instalar',
                denyButtonText: 'No, saltar',
                denyButtonColor: '#6e7881', // gris: saltar no es una acción peligrosa (el rojo por defecto lo sugería)
                cancelButtonText: 'Salir'
            }).then(function (r) {
                if (r.isConfirmed) return instancia.instalar().then(function (instalado) { return instalado ? 'ok' : 'pendiente'; });
                if (r.isDenied) return 'omitido';
                return 'cancelado';
            });
        });
    }

    // Paso 3: el aviso de Chrome para el enlace propio, con la explicacion a la vista.
    function pasoInicioAutomatico(resultados) {
        // Un agente instalado aunque sin actualizar tambien necesita el inicio automatico.
        var instalado = function (r) { return r === 'ok' || r === 'desactualizado'; };
        var alguno = instalado(resultados.balanza) || instalado(resultados.impresion);
        if (!alguno) return Promise.resolve('omitido');

        return window.Swal.fire({
            icon: 'info',
            title: encabezado(3, 'Inicio automático'),
            html:
                '<div class="text-start small">' +
                '<p class="mb-2">Los agentes se abren solos al prender la PC. Para que también se abran si alguien los cierra, CarniSys los abre al entrar.</p>' +
                '<ol class="ps-3 mb-0">' +
                '<li class="mb-1">Tocá <strong>Activar</strong>.</li>' +
                '<li class="mb-1">El navegador pregunta si querés abrir el agente de CarniSys: tildá <strong>«Permitir siempre…»</strong> y tocá <strong>Abrir</strong>.</li>' +
                '</ol></div>',
            showCancelButton: true,
            confirmButtonText: 'Activar',
            cancelButtonText: 'Saltar'
        }).then(function (r) {
            if (!r.isConfirmed) return 'omitido';
            if (window.CarnisysAgentesLocales && window.CarnisysAgentesLocales.abrirEnlace) window.CarnisysAgentesLocales.abrirEnlace();
            return window.Swal.fire({
                icon: 'success',
                title: encabezado(3, 'Inicio automático'),
                html: '<p class="small mb-0">Si el navegador mostró la pregunta, ya quedó. Si no la mostró, también está bien: puede que ya estuviera permitido.</p>',
                confirmButtonText: 'Siguiente'
            }).then(function () { return 'ok'; });
        });
    }

    // Paso 4: apps en el escritorio. Reusa los botones de «Aplicaciones instalables» (utilidades-instalar-apps.js abre la ventana chica).
    function pasoEscritorio() {
        var enAppInstalada = window.matchMedia && window.matchMedia('(display-mode: standalone)').matches;
        var pos = document.getElementById('btnUtilidadesInstalarVentas');
        var expendio = document.getElementById('btnUtilidadesInstalarPuntosExpendio');
        if (!pos && !expendio) return Promise.resolve('omitido');

        return window.Swal.fire({
            icon: 'info',
            title: encabezado(4, 'Acceso en el escritorio'),
            html:
                '<div class="text-start small">' +
                '<p class="mb-2">Instalá el punto de venta como aplicación: se abre desde su ícono, en su propia ventana.' +
                (enAppInstalada ? ' (Estás usando CarniSys como aplicación: si el botón no hace nada, hacelo desde Chrome o Edge.)' : '') + '</p>' +
                '<p class="mb-0">Se abre una ventana chica: tocá <strong>Instalar</strong> y confirmá. Después, clic derecho sobre el ícono → <strong>Anclar a la barra de tareas</strong>.</p>' +
                '</div>',
            showDenyButton: !!expendio,
            showCancelButton: true,
            confirmButtonText: 'Punto de venta',
            denyButtonText: 'Punto de expendio',
            denyButtonColor: '#7066e0', // mismo color que «Punto de venta»: el rojo por defecto de «deny» sugiere algo peligroso
            cancelButtonText: 'Saltar'
        }).then(function (r) {
            // El clic del usuario en el boton del cuadro sigue vigente: la ventana chica no la bloquea el navegador.
            if (r.isConfirmed && pos) { pos.click(); return 'ok'; }
            if (r.isDenied && expendio) { expendio.click(); return 'ok'; }
            return 'omitido';
        });
    }

    function textoResultado(estado) {
        switch (estado) {
            case 'ok': return '<span class="text-success"><i class="fas fa-check me-1"></i>Listo</span>';
            case 'pendiente': return '<span class="text-warning"><i class="fas fa-exclamation-triangle me-1"></i>No se detectó: volvé a intentar con «Instalar»</span>';
            case 'desactualizado': return '<span class="text-warning"><i class="fas fa-exclamation-triangle me-1"></i>Instalado, sin actualizar: podés hacerlo con «Actualizar»</span>';
            default: return '<span class="text-muted">Saltado</span>';
        }
    }

    function resumen(resultados) {
        return window.Swal.fire({
            icon: 'success',
            title: encabezado(TOTAL_PASOS, 'Resumen'),
            html:
                '<table class="table table-sm small text-start mb-0">' +
                '<tr><td>Balanza</td><td>' + textoResultado(resultados.balanza) + '</td></tr>' +
                '<tr><td>Impresora de tickets</td><td>' + textoResultado(resultados.impresion) + '</td></tr>' +
                '<tr><td>Inicio automático</td><td>' + textoResultado(resultados.inicio) + '</td></tr>' +
                (HAY_PASO_ESCRITORIO ? '<tr><td>Acceso en el escritorio</td><td>' + textoResultado(resultados.escritorio) + '</td></tr>' : '') +
                '</table>',
            confirmButtonText: 'Terminar'
        });
    }

    function preparar() {
        var resultados = {};
        var cancelado = false;
        function seguir(fn) {
            return function () { return cancelado ? null : fn(); };
        }

        pasoAgente(1, PASOS[0])
            .then(function (r) { resultados.balanza = r; cancelado = r === 'cancelado'; })
            .then(seguir(function () { return pasoAgente(2, PASOS[1]).then(function (r) { resultados.impresion = r; cancelado = r === 'cancelado'; }); }))
            .then(seguir(function () { return pasoInicioAutomatico(resultados).then(function (r) { resultados.inicio = r; }); }))
            .then(seguir(function () { return pasoEscritorio().then(function (r) { resultados.escritorio = r; }); }))
            .then(seguir(function () { return resumen(resultados); }))
            .catch(function (error) {
                if (window.console) window.console.error('agentes-preparar-pc: el asistente se interrumpio', error);
                window.Swal.fire({ icon: 'error', title: 'No se pudo completar', text: 'Volvé a intentar con «Preparar esta PC».' });
            });
    }

    btn.addEventListener('click', preparar);
    // Llegada desde el aviso «Preparar esta PC» de otra pantalla.
    if (/[?&]preparar=1(&|$)/.test(window.location.search)) preparar();
})(window, document);
