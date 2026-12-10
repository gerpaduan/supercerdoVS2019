// Agentes locales (balanza 127.0.0.1:5100 e impresion 127.0.0.1:18777): que esten levantados al abrir cualquier pantalla (2026-12-09).
// Cargado en _Layout.cshtml y _LayoutPOS.cshtml. Solo actua en Windows de escritorio y en la ventana principal (no en los paneles de
// Pantalla dividida, que son iframes).
//  - Si esta PC ya tuvo un agente (quedo anotado en localStorage cuando respondio) y ahora no responde, abre el enlace
//    carnisys-agentes://asegurar, que registran los agentes al instalarse: Windows ejecuta el agente, que levanta los dos. Chrome pregunta
//    la primera vez («Permitir siempre» evita la pregunta). Si a los ~15 s sigue sin responder, muestra un aviso con «Iniciar agentes».
//  - Si nunca tuvo agentes y no se descarto, sugiere una vez por sesion «Preparar esta PC» (asistente de Utilidades, ?preparar=1).
// Sondeo: siempre que pueda terminar en una accion (levantar o sugerir); se omite solo si no haria nada igual (nunca tuvo agentes y la
// sugerencia ya se mostro en la sesion o se descarto). El permiso de red local de Chrome no se evita: el Dashboard (pagina de entrada)
// ya consulta la balanza en toda PC. Sin sondear, la sugerencia salia en PCs que si tenian agentes. En el POS siempre (data-sondear-siempre).
// Las decisiones son funciones puras (window.CarnisysAgentesLocales) con tests en WebCore.Tests/js/agentes-locales.test.js.
// Agentes: docs/06-datos-e-integraciones/balanzas-e-impresoras.md («Arranque de los agentes»).
(function (window) {
    'use strict';

    var CLAVE_ESTADO = 'carnisys.agentes';
    var CLAVE_SUGERIDA_SESION = 'carnisys.agentes.sugerida';
    var ENLACE = 'carnisys-agentes://asegurar';
    // Pausa entre intentos automaticos de abrir el enlace: cada intento puede mostrar el aviso de Chrome.
    var PAUSA_LANZAR_MS = 10 * 60 * 1000;
    var TIMEOUT_DETECCION_MS = 1500;
    var INTERVALO_ESPERA_MS = 1500;
    var ESPERA_MAXIMA_MS = 15000;

    // Agentes conocidos. Impresion: /status desde el agente 2.0.0; /health en las versiones anteriores (zip).
    var AGENTES = [
        { clave: 'balanza', nombre: 'balanza', base: 'http://127.0.0.1:5100', rutas: ['/status'] },
        { clave: 'impresion', nombre: 'impresión', base: 'http://127.0.0.1:18777', rutas: ['/status', '/health'] }
    ];

    // ---- Funciones puras (testeadas) ----

    // Estado guardado en localStorage, validado (es dato del navegador: se asume que puede venir roto).
    // { vistos: { balanza?: ms, impresion?: ms }, descartada: bool, ultimoIntento: ms }
    function leerEstado(texto) {
        var vacio = { vistos: {}, descartada: false, ultimoIntento: 0 };
        if (!texto) return vacio;
        var crudo;
        try { crudo = JSON.parse(texto); } catch (e) { return vacio; }
        if (!crudo || typeof crudo !== 'object') return vacio;
        var vistos = {};
        if (crudo.vistos && typeof crudo.vistos === 'object') {
            AGENTES.forEach(function (a) {
                var v = crudo.vistos[a.clave];
                if (typeof v === 'number' && isFinite(v) && v > 0) vistos[a.clave] = v;
            });
        }
        return {
            vistos: vistos,
            descartada: crudo.descartada === true,
            ultimoIntento: typeof crudo.ultimoIntento === 'number' && isFinite(crudo.ultimoIntento) ? crudo.ultimoIntento : 0
        };
    }

    // Anota como vistos (instalados en esta PC) los agentes que respondieron. Devuelve un estado nuevo.
    function marcarVistos(estado, respondieron, ahora) {
        var vistos = {};
        Object.keys(estado.vistos).forEach(function (k) { vistos[k] = estado.vistos[k]; });
        (respondieron || []).forEach(function (k) { vistos[k] = ahora; });
        return { vistos: vistos, descartada: estado.descartada, ultimoIntento: estado.ultimoIntento };
    }

    // Agentes que esta PC tuvo y que no respondieron ahora.
    function faltantes(estado, respondieron) {
        return Object.keys(estado.vistos).filter(function (k) { return (respondieron || []).indexOf(k) < 0; });
    }

    // Que hacer al abrir una pantalla.
    //   p = { estado, respondieron: [claves], sugeridaEnSesion: bool, ahora: ms }
    // Devuelve { accion: 'lanzar' | 'avisar' | 'sugerir' | 'nada', faltan: [claves] }.
    // 'avisar': faltan agentes pero se intento hace menos de PAUSA_LANZAR_MS; no se abre el enlace solo (cada intento puede mostrar
    // el aviso de Chrome) y se muestra el boton «Iniciar agentes», que lo abre con un clic.
    function decidir(p) {
        var faltan = faltantes(p.estado, p.respondieron);
        if (faltan.length > 0) {
            return { accion: p.ahora - p.estado.ultimoIntento >= PAUSA_LANZAR_MS ? 'lanzar' : 'avisar', faltan: faltan };
        }
        var nuncaTuvo = Object.keys(p.estado.vistos).length === 0 && (p.respondieron || []).length === 0;
        if (nuncaTuvo && !p.estado.descartada && !p.sugeridaEnSesion) {
            return { accion: 'sugerir', faltan: [] };
        }
        return { accion: 'nada', faltan: [] };
    }

    // Si vale la pena consultar a los agentes: solo se omite cuando el resultado no cambiaria nada.
    function debeSondear(estado, sugeridaEnSesion, sondearSiempre) {
        if (sondearSiempre || Object.keys(estado.vistos).length > 0) return true;
        return !estado.descartada && !sugeridaEnSesion;
    }

    // Solo Windows de escritorio: los agentes son programas de Windows.
    function esWindowsEscritorio(userAgent) {
        var ua = String(userAgent || '');
        return /Windows NT/i.test(ua) && !/Mobile|Windows Phone/i.test(ua);
    }

    // Texto del aviso cuando faltan agentes: singular o plural y qué deja de andar sin cada uno.
    function textoNoArranco(claves) {
        var balanza = claves.indexOf('balanza') >= 0, impresion = claves.indexOf('impresion') >= 0;
        var efecto = balanza && impresion ? 'no se lee la balanza ni se imprimen los tickets'
            : balanza ? 'no se lee la balanza' : 'no se imprimen los tickets';
        return claves.length > 1
            ? 'Los agentes de ' + nombresFaltan(claves) + ' de esta PC no están abiertos. Sin ellos ' + efecto + ' desde CarniSys.'
            : 'El agente de ' + nombresFaltan(claves) + ' de esta PC no está abierto. Sin él ' + efecto + ' desde CarniSys.';
    }

    // Texto de los agentes faltantes: «balanza», «impresión» o «balanza e impresión».
    function nombresFaltan(claves) {
        var nombres = AGENTES.filter(function (a) { return claves.indexOf(a.clave) >= 0; }).map(function (a) { return a.nombre; });
        return nombres.join(' e ');
    }

    var api = {
        AGENTES: AGENTES,
        PAUSA_LANZAR_MS: PAUSA_LANZAR_MS,
        leerEstado: leerEstado,
        marcarVistos: marcarVistos,
        faltantes: faltantes,
        decidir: decidir,
        debeSondear: debeSondear,
        esWindowsEscritorio: esWindowsEscritorio,
        nombresFaltan: nombresFaltan,
        textoNoArranco: textoNoArranco
    };
    window.CarnisysAgentesLocales = api;

    // ---- Navegador (desde aca necesita document, fetch y localStorage) ----

    var document = window.document;
    if (!document || typeof window.fetch !== 'function') return;

    var script = document.currentScript;
    var urlPreparar = script ? script.getAttribute('data-url-preparar') : null;
    var sondearSiempre = script ? script.getAttribute('data-sondear-siempre') === 'true' : false;

    function cargar() {
        try { return leerEstado(window.localStorage.getItem(CLAVE_ESTADO)); }
        catch (e) { return leerEstado(null); } // almacenamiento bloqueado (modo privado estricto): se sigue sin recordar
    }

    function guardar(estado) {
        try { window.localStorage.setItem(CLAVE_ESTADO, JSON.stringify(estado)); }
        catch (e) { if (window.console) window.console.warn('agentes-locales: no se pudo guardar el estado', e); }
    }

    function conTimeout(url, ms) {
        var controlador = typeof AbortController === 'function' ? new AbortController() : null;
        var reloj = controlador ? window.setTimeout(function () { controlador.abort(); }, ms) : null;
        return window.fetch(url, { cache: 'no-store', signal: controlador ? controlador.signal : undefined })
            .then(function (r) { if (reloj) window.clearTimeout(reloj); return r; },
                  function (err) { if (reloj) window.clearTimeout(reloj); throw err; });
    }

    // true si el agente responde ok en alguna de sus rutas (en orden).
    function respondeAgente(agente) {
        var i = 0;
        function probar() {
            if (i >= agente.rutas.length) return Promise.resolve(false);
            var ruta = agente.rutas[i++];
            return conTimeout(agente.base + ruta, TIMEOUT_DETECCION_MS)
                .then(function (r) { return r.ok ? r.json() : null; })
                .then(function (j) { return (j && j.ok === true) ? true : probar(); })
                .catch(function () { return probar(); });
        }
        return probar();
    }

    // Claves de los agentes que responden ahora.
    function detectar() {
        return Promise.all(AGENTES.map(respondeAgente)).then(function (r) {
            return AGENTES.filter(function (a, i) { return r[i]; }).map(function (a) { return a.clave; });
        });
    }

    // Anota los que respondieron (lo usan tambien Utilidades y el asistente al detectar un agente recien instalado).
    function anotar(respondieron) {
        if (!respondieron || !respondieron.length) return;
        guardar(marcarVistos(cargar(), respondieron, Date.now()));
    }

    // Abre carnisys-agentes://asegurar desde un iframe oculto: navegar la pagina disparaba el aviso de «salir de la pagina» del POS.
    // Si los agentes no estan instalados (enlace sin registrar) el navegador no hace nada.
    function abrirEnlace() {
        var marco = document.createElement('iframe');
        marco.style.display = 'none';
        marco.setAttribute('aria-hidden', 'true');
        marco.src = ENLACE;
        document.body.appendChild(marco);
        window.setTimeout(function () { if (marco.parentNode) marco.parentNode.removeChild(marco); }, 5000);
    }

    // Espera hasta ESPERA_MAXIMA_MS a que respondan los agentes indicados. Resuelve con las claves que siguen sin responder.
    function esperarAgentes(claves) {
        var inicio = Date.now();
        return new Promise(function (resolver) {
            function vuelta() {
                detectar().then(function (respondieron) {
                    anotar(respondieron);
                    var siguen = claves.filter(function (k) { return respondieron.indexOf(k) < 0; });
                    if (!siguen.length || Date.now() - inicio >= ESPERA_MAXIMA_MS) resolver(siguen);
                    else window.setTimeout(vuelta, INTERVALO_ESPERA_MS);
                });
            }
            window.setTimeout(vuelta, INTERVALO_ESPERA_MS);
        });
    }

    // ---- Aviso flotante (abajo a la derecha, no toma el foco) ----

    var avisoActual = null;

    function cerrarAviso() {
        if (avisoActual && avisoActual.parentNode) avisoActual.parentNode.removeChild(avisoActual);
        avisoActual = null;
    }

    // botones: [{ texto, clase, alHacerClic(evento) | href }]
    function mostrarAviso(icono, texto, botones) {
        cerrarAviso();
        var caja = document.createElement('div');
        caja.className = 'agentes-locales-aviso shadow border rounded bg-white p-2';
        caja.setAttribute('role', 'status');
        caja.style.cssText = 'position:fixed;right:16px;bottom:16px;z-index:1080;max-width:340px;font-size:.82rem;';

        var cerrar = document.createElement('button');
        cerrar.type = 'button';
        cerrar.className = 'close ms-2';
        cerrar.setAttribute('aria-label', 'Cerrar');
        cerrar.textContent = '×';
        cerrar.addEventListener('click', cerrarAviso);
        caja.appendChild(cerrar);

        var cuerpo = document.createElement('div');
        cuerpo.className = 'mb-2 pe-3';
        var i = document.createElement('i');
        i.className = 'fas ' + icono + ' me-1';
        cuerpo.appendChild(i);
        cuerpo.appendChild(document.createTextNode(texto));
        caja.appendChild(cuerpo);

        var fila = document.createElement('div');
        fila.className = 'd-flex flex-wrap';
        botones.forEach(function (b) {
            var el = document.createElement(b.href ? 'a' : 'button');
            if (b.href) el.href = b.href; else el.type = 'button';
            el.className = 'btn btn-sm me-1 mb-1 ' + (b.clase || 'btn-outline-secondary');
            el.style.fontSize = '.8rem';
            el.textContent = b.texto;
            if (b.alHacerClic) el.addEventListener('click', b.alHacerClic);
            fila.appendChild(el);
        });
        caja.appendChild(fila);

        document.body.appendChild(caja);
        avisoActual = caja;
    }

    function avisoNoArranco(claves) {
        var botones = [{
            texto: 'Iniciar agentes',
            clase: 'btn-primary',
            alHacerClic: function () {
                abrirEnlace();
                cerrarAviso();
                esperarAgentes(claves).then(function (siguen) { if (siguen.length) avisoNoArranco(siguen); });
            }
        }];
        if (urlPreparar) botones.push({ texto: 'Cómo instalarlo', href: urlPreparar });
        mostrarAviso('fa-exclamation-triangle text-warning', textoNoArranco(claves), botones);
    }

    function avisoSugerencia() {
        try { window.sessionStorage.setItem(CLAVE_SUGERIDA_SESION, '1'); } catch (e) { /* sin sessionStorage: se vuelve a sugerir */ }
        var botones = [];
        if (urlPreparar) botones.push({ texto: 'Preparar esta PC', clase: 'btn-primary', href: urlPreparar });
        botones.push({
            texto: 'Esta PC no los usa',
            alHacerClic: function () {
                var estado = cargar();
                estado.descartada = true;
                guardar(estado);
                cerrarAviso();
            }
        });
        mostrarAviso('fa-plug text-primary', '¿Esta PC pesa con balanza o imprime tickets? Prepará la PC en 2 minutos.', botones);
    }

    function sugeridaEnSesion() {
        try { return window.sessionStorage.getItem(CLAVE_SUGERIDA_SESION) === '1'; } catch (e) { return false; }
    }

    // ---- Al abrir la pantalla ----

    function iniciar() {
        if (!esWindowsEscritorio(window.navigator.userAgent)) return;
        if (window.self !== window.top) return; // paneles de Pantalla dividida: lo hace la ventana principal
        // Utilidades tiene su propia tarjeta de agentes y el asistente: no se superpone el aviso.
        if (document.getElementById('agentesEstaPc')) return;

        var estado = cargar();
        (debeSondear(estado, sugeridaEnSesion(), sondearSiempre) ? detectar() : Promise.resolve([])).then(function (respondieron) {
            anotar(respondieron);
            estado = cargar();
            var d = decidir({ estado: estado, respondieron: respondieron, sugeridaEnSesion: sugeridaEnSesion(), ahora: Date.now() });
            if (d.accion === 'lanzar') {
                estado.ultimoIntento = Date.now();
                guardar(estado);
                abrirEnlace();
                esperarAgentes(d.faltan).then(function (siguen) { if (siguen.length) avisoNoArranco(siguen); });
            } else if (d.accion === 'avisar') {
                avisoNoArranco(d.faltan);
            } else if (d.accion === 'sugerir') {
                avisoSugerencia();
            }
        });
    }

    // Para Utilidades y el asistente «Preparar esta PC».
    api.detectar = detectar;
    api.anotar = anotar;
    api.abrirEnlace = abrirEnlace;
    api.esperarAgentes = esperarAgentes;

    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', iniciar);
    else iniciar();
})(window);
