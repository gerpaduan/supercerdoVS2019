// Utilidades: Instalar / Actualizar / Reinstalar de los agentes locales (balanza 2026-11-20; generalizado a impresion 2026-12-09, antes
// utilidades-agente-balanza.js). Una instancia por cada elemento .js-agente-instalador, configurada con data-attributes:
//   data-clave (balanza | impresion), data-titulo («agente de balanza»), data-api (http://127.0.0.1:5100), data-rutas (/status,/health),
//   data-manifiesto (JSON con la version publicada), data-exe, data-nombre-exe, data-actualizable (true si el agente se actualiza solo).
// La pagina detecta el agente de ESTA PC (GET <api>/status: version) y la version publicada:
//  - sin agente   -> "Instalar": baja el .exe y muestra la guia para abrirlo (el navegador no deja ejecutar un archivo descargado;
//                    lo maximo es el boton «Abrir» de su barra de descargas) y detecta solo cuando el agente queda instalado;
//                    la guia anticipa que el navegador retiene el .exe sin firma y, si a los 20 s no aparece el agente, explica
//                    como destrabar el «Sin confirmar NNN.crdownload» (2026-12-19);
//  - agente viejo -> "Actualizar": si es actualizable le pide al agente (POST /actualizar) que se baje e instale solo la version publicada
//                    (verifica la firma y solo acepta pedidos de los sitios autorizados en su config.json); si no, descarga guiada;
//  - al dia       -> "Reinstalar" (misma guia que Instalar).
// Instalar con ayuda del otro agente (2026-12-19): si el OTRO agente de la PC responde y declara en /status que sabe instalar este
// (puedeInstalar, agentes 2.3.0+), se le pide POST /instalar-agente?agente=<clave>: lo baja, verifica la firma y lo instala sin
// pasar por el navegador (sin el aviso de Chrome/Edge ni el de Windows). Si no hay ayudante o falla, sigue la descarga guiada.
// window.CarnisysAgenteInstalador.obtener(clave) expone detectar() e instalar() para el asistente «Preparar esta PC»
// (agentes-preparar-pc.js). Cada deteccion se anota en agentes-locales.js (la PC tiene ese agente).
(function (window, document) {
    'use strict';

    var TIMEOUT_DETECCION_MS = 2000;
    var INTERVALO_ESPERA_INSTALACION_MS = 2500;
    var ESPERA_MAXIMA_INSTALACION_MS = 5 * 60 * 1000;
    // Si a los 20 s el agente no responde, la guia muestra el recuadro «¿No se abre?»: lo habitual es que el navegador haya retenido
    // el .exe (sin firma digital y con pocas descargas) como «Sin confirmar NNN.crdownload» hasta que el usuario elija conservarlo
    // (caso real 2026-12-19). Antes de eso el usuario todavia esta abriendo el archivo y el recuadro solo distraeria.
    var AYUDA_DESCARGA_RETENIDA_MS = 20 * 1000;
    var INTERVALO_ACTUALIZACION_MS = 1000;
    var ESPERA_MAXIMA_ACTUALIZACION_MS = 120 * 1000;
    // Instalar con ayuda del otro agente: bajar ~150 KB e instalar lleva segundos; el de balanza ademas busca la balanza en los
    // puertos COM (hasta ~1 min con muchos puertos). Pasado este tiempo se sigue con la descarga guiada.
    var ESPERA_MAXIMA_AYUDANTE_MS = 150 * 1000;

    var instancias = {};
    window.CarnisysAgenteInstalador = {
        obtener: function (clave) { return instancias[clave] || null; }
    };

    if (!window.fetch || !window.Swal) return;

    function conTimeout(url, opciones, ms) {
        var controlador = typeof AbortController === 'function' ? new AbortController() : null;
        var temporizador = controlador ? window.setTimeout(function () { controlador.abort(); }, ms) : null;
        var config = opciones || {};
        if (controlador) config.signal = controlador.signal;
        return window.fetch(url, config).then(function (r) {
            if (temporizador) window.clearTimeout(temporizador);
            return r;
        }, function (err) {
            if (temporizador) window.clearTimeout(temporizador);
            throw err;
        });
    }

    // -1 / 0 / 1 comparando x.y.z numericamente; una version ausente cuenta como la mas vieja.
    function compararVersiones(a, b) {
        if (!a && !b) return 0;
        if (!a) return -1;
        if (!b) return 1;
        var pa = a.split('.'), pb = b.split('.');
        for (var i = 0; i < 3; i++) {
            var x = parseInt(pa[i], 10) || 0, y = parseInt(pb[i], 10) || 0;
            if (x !== y) return x < y ? -1 : 1;
        }
        return 0;
    }

    function crearInstancia(raiz) {
        var clave = raiz.getAttribute('data-clave');
        var titulo = raiz.getAttribute('data-titulo') || 'agente';
        var apiBase = (raiz.getAttribute('data-api') || '').replace(/\/+$/, '');
        var rutas = (raiz.getAttribute('data-rutas') || '/status').split(',');
        var urlManifiesto = raiz.getAttribute('data-manifiesto');
        var urlExe = raiz.getAttribute('data-exe');
        var nombreExe = raiz.getAttribute('data-nombre-exe') || 'agente.exe';
        var actualizable = raiz.getAttribute('data-actualizable') === 'true';
        var lblEstado = raiz.querySelector('.js-agente-estado');
        var btn = raiz.querySelector('.js-agente-boton');
        var btnTexto = btn ? btn.querySelector('.agente-btn-texto') : null;
        var btnIcono = btn ? btn.querySelector('i') : null;
        if (!clave || !apiBase || !btn || !btnTexto || !btnIcono || !lblEstado) return null;

        var estado = { accion: 'instalar', agente: null, publicada: null };
        var tituloMayuscula = titulo.charAt(0).toUpperCase() + titulo.slice(1);

        // Agente de esta PC: { version (null si es una version anterior sin ese dato), actualizacion, puedeInstalar (claves de los
        // agentes que sabe instalar, 2.3.0+), instalacion (estado de esa instalacion) } o null si no responde.
        // Prueba las rutas en orden: el agente de impresion anterior a 2.0.0 solo tiene /health.
        function detectar() {
            var i = 0;
            function probar() {
                if (i >= rutas.length) return Promise.resolve(null);
                var ruta = rutas[i++].trim();
                return conTimeout(apiBase + ruta, { cache: 'no-store' }, TIMEOUT_DETECCION_MS)
                    .then(function (r) { return r.ok ? r.json() : null; })
                    .then(function (j) {
                        if (!j || j.ok !== true) return probar();
                        if (window.CarnisysAgentesLocales && window.CarnisysAgentesLocales.anotar) window.CarnisysAgentesLocales.anotar([clave]);
                        return {
                            version: j.version || null,
                            actualizacion: j.actualizacion || null,
                            puedeInstalar: Array.isArray(j.puedeInstalar) ? j.puedeInstalar : [],
                            instalacion: j.instalacion || null
                        };
                    })
                    .catch(function () { return probar(); });
            }
            return probar();
        }

        // Version publicada en el servidor (string "x.y.z") o null.
        function leerPublicada() {
            if (!urlManifiesto) return Promise.resolve(null);
            return window.fetch(urlManifiesto, { cache: 'no-store' })
                .then(function (r) { return r.ok ? r.json() : null; })
                .then(function (j) { return j && j.version ? String(j.version) : null; })
                .catch(function () { return null; });
        }

        function pintarBoton(accion, texto, icono, primario) {
            estado.accion = accion;
            btnTexto.textContent = texto;
            btnIcono.className = 'fas ' + icono + ' me-1';
            btn.className = 'btn btn-sm js-agente-boton ' + (primario ? 'btn-primary' : 'btn-outline-secondary');
            btn.disabled = false;
        }

        function refrescar() {
            return Promise.all([detectar(), leerPublicada()]).then(function (r) {
                estado.agente = r[0];
                estado.publicada = r[1];

                if (!estado.agente) {
                    lblEstado.textContent = 'No está instalado en esta PC (o no está abierto).';
                    pintarBoton('instalar', 'Instalar', 'fa-download', true);
                } else if (!estado.agente.version || compararVersiones(estado.agente.version, estado.publicada) < 0) {
                    lblEstado.textContent = 'Instalado' + (estado.agente.version ? ' (versión ' + estado.agente.version + ')' : ' (versión anterior)') +
                        (estado.publicada ? '. Hay una versión nueva: ' + estado.publicada + '.' : '. Hay una versión nueva.');
                    pintarBoton('actualizar', 'Actualizar', 'fa-sync-alt', true);
                } else {
                    lblEstado.textContent = 'Instalado y al día (versión ' + estado.agente.version + ').';
                    pintarBoton('reinstalar', 'Reinstalar', 'fa-download', false);
                }
                return estado.agente;
            });
        }

        function dispararDescarga() {
            var enlace = document.createElement('a');
            enlace.href = urlExe;
            enlace.download = nombreExe;
            enlace.style.display = 'none';
            document.body.appendChild(enlace);
            enlace.click();
            document.body.removeChild(enlace);
        }

        // ---- Instalar: descarga guiada. Resuelve al cerrar el cuadro con el agente detectado o null. ----

        // versionMinima (opcional): al actualizar, el agente viejo sigue respondiendo mientras se descarga la nueva; sin esto la guía
        // lo daba por instalado al instante (2026-12-10). Solo se da «Listo» cuando responde con esa versión o una posterior.
        // Los .exe de los agentes no tienen firma digital (DECISIONS 2026-11-20: certificado pago descartado), así que dos avisos son
        // esperables y la guía los anticipa en orden: primero el navegador retiene la descarga (paso 2) y después Windows avisa al
        // abrirla (paso 4). Ver docs/11-manual-de-uso/pantallas/Home.Utilidades.md.
        function guiaDescarga(introduccion, versionMinima) {
            dispararDescarga();
            var sondeo = null;
            var temporizadorAyuda = null;
            var inicio = Date.now();
            var detectado = null;

            // Muestra u oculta el recuadro «¿No se abre?» (se oculta al detectar el agente).
            function mostrarAyudaRetenida(visible) {
                var ayuda = document.getElementById('agenteGuiaRetenida');
                if (ayuda) ayuda.style.display = visible ? '' : 'none';
            }

            return window.Swal.fire({
                icon: 'info',
                title: 'Instalar el ' + titulo,
                html:
                    '<div class="text-start small">' +
                    '<p id="agenteGuiaIntro" class="mb-2"></p>' +
                    '<ol class="ps-3 mb-2">' +
                    '<li class="mb-1">Se está descargando <strong>' + nombreExe + '</strong>.</li>' +
                    '<li class="mb-1">Si el navegador avisa que <strong>no se descarga con frecuencia</strong> o <strong>no está verificado</strong>: es normal, es el agente de CarniSys y todavía no tiene firma digital. Abrí las descargas (flecha arriba a la derecha, o <kbd>Ctrl</kbd>+<kbd>J</kbd>) y elegí <strong>Conservar</strong> o <strong>Descargar de todos modos</strong>.</li>' +
                    '<li class="mb-1">Abrilo con <strong>Abrir</strong> en las descargas del navegador, o desde la carpeta <em>Descargas</em>.</li>' +
                    '<li class="mb-1">Si Windows muestra <strong>«Windows protegió su PC»</strong>: tocá <strong>Más información</strong> y <strong>Ejecutar de todas formas</strong>.</li>' +
                    '<li class="mb-1">Esperá a que el instalador diga <strong>Listo</strong> (no pide permisos de administrador).</li>' +
                    '</ol>' +
                    '<div id="agenteGuiaRetenida" class="alert alert-warning py-2 px-3 mb-2" style="display:none">' +
                    '<strong>¿No se abre?</strong> Si en <em>Descargas</em> quedó <strong>«Sin confirmar … .crdownload»</strong>, el navegador lo está reteniendo: ' +
                    '<kbd>Ctrl</kbd>+<kbd>J</kbd> y elegí <strong>Conservar</strong> o <strong>Descargar de todos modos</strong>. ' +
                    '¿No está en la lista? <a href="#" id="agenteGuiaReintentar">Descargalo de nuevo</a>.' +
                    '</div>' +
                    '<div id="agenteGuiaEstado" class="fw-bold text-muted"><i class="fas fa-spinner fa-spin me-1"></i>Esperando que se instale… (esta pantalla lo detecta sola)</div>' +
                    '</div>',
                // Mas ancho que el de SweetAlert (32em): con el recuadro «¿No se abre?» a la vista la guia tiene que entrar entera en
                // una pantalla Full HD con Windows al 125 % (~686 px de alto), sin esconder el estado ni «Cerrar» (medido 2026-12-19).
                width: '42em',
                confirmButtonText: 'Cerrar',
                allowOutsideClick: false,
                didOpen: function () {
                    var intro = document.getElementById('agenteGuiaIntro');
                    if (intro) intro.textContent = introduccion || '';
                    if (intro && !introduccion) intro.style.display = 'none';

                    // «descargalo de nuevo»: por si el usuario descartó la descarga retenida en vez de conservarla.
                    var reintentar = document.getElementById('agenteGuiaReintentar');
                    if (reintentar) {
                        reintentar.addEventListener('click', function (ev) {
                            ev.preventDefault();
                            dispararDescarga();
                        });
                    }

                    temporizadorAyuda = window.setTimeout(function () {
                        temporizadorAyuda = null;
                        if (!detectado) mostrarAyudaRetenida(true);
                    }, AYUDA_DESCARGA_RETENIDA_MS);

                    sondeo = window.setInterval(function () {
                        if (Date.now() - inicio > ESPERA_MAXIMA_INSTALACION_MS) {
                            window.clearInterval(sondeo);
                            var e = document.getElementById('agenteGuiaEstado');
                            if (e) e.textContent = 'No se detectó el agente. Si ya lo instalaste, cerrá este cuadro y recargá la página.';
                            return;
                        }
                        detectar().then(function (agente) {
                            if (!agente || sondeo === null) return;
                            if (versionMinima && (!agente.version || compararVersiones(agente.version, versionMinima) < 0)) return;
                            window.clearInterval(sondeo);
                            sondeo = null;
                            detectado = agente;
                            mostrarAyudaRetenida(false);
                            window.Swal.update({ icon: 'success', title: tituloMayuscula + ' instalado' });
                            var e = document.getElementById('agenteGuiaEstado');
                            if (e) {
                                e.className = 'fw-bold text-success';
                                e.textContent = 'Listo: el agente está funcionando' + (agente.version ? ' (versión ' + agente.version + ')' : '') + '.';
                            }
                            refrescar();
                        });
                    }, INTERVALO_ESPERA_INSTALACION_MS);
                },
                willClose: function () {
                    if (sondeo !== null) window.clearInterval(sondeo);
                    sondeo = null;
                    if (temporizadorAyuda !== null) window.clearTimeout(temporizadorAyuda);
                    temporizadorAyuda = null;
                }
            }).then(function () {
                return refrescar().then(function (agente) { return detectado || agente; });
            });
        }

        // ---- Instalar con ayuda del otro agente (2026-12-19) ----

        // Otro agente de esta PC que responde y sabe instalar este, o null. Se prueban en orden (hoy hay uno solo).
        function buscarAyudante() {
            var otras = Object.keys(instancias).filter(function (k) { return k !== clave; }).map(function (k) { return instancias[k]; });
            var i = 0;
            function probar() {
                if (i >= otras.length) return Promise.resolve(null);
                var otra = otras[i++];
                return otra.detectar().then(function (agente) {
                    return agente && agente.puedeInstalar.indexOf(clave) >= 0 ? otra : probar();
                }, probar);
            }
            return probar();
        }

        // Instalar: primero con ayuda del otro agente; si no hay o falla, la descarga guiada. Resuelve con el agente detectado o null.
        function instalarGuiado() {
            return buscarAyudante().then(function (ayudante) {
                if (!ayudante) return guiaDescarga();
                return instalarConAyudante(ayudante).then(function (r) {
                    if (r.agente) return r.agente;
                    return guiaDescarga(r.motivo
                        ? 'No se pudo instalar desde el ' + ayudante.titulo + ' (' + r.motivo.replace(/\.\s*$/, '') + '). Se instala con la descarga.'
                        : null);
                });
            });
        }

        // Le pide al ayudante que baje e instale este agente y espera a que responda. Resuelve { agente } si quedo instalado o
        // { motivo } para seguir con la descarga guiada (motivo null = el ayudante no acepto el pedido, por ejemplo un sitio de red
        // local que no esta en su config.json: se sigue sin explicar).
        function instalarConAyudante(ayudante) {
            return window.fetch(ayudante.api + '/instalar-agente?agente=' + encodeURIComponent(clave), { method: 'POST' })
                .then(function (r) { return r.status === 202; }, function () { return false; })
                .then(function (aceptado) {
                    if (!aceptado) return { motivo: null };
                    return mostrarProgresoConAyudante(ayudante);
                });
        }

        function mostrarProgresoConAyudante(ayudante) {
            var inicio = Date.now();
            var sondeo = null;
            var resultado = null;

            function terminar(r, icono, tituloFinal, texto) {
                resultado = r;
                if (sondeo !== null) window.clearInterval(sondeo);
                sondeo = null;
                if (!icono) { window.Swal.close(); return; }
                window.Swal.update({ icon: icono, title: tituloFinal });
                var p = document.getElementById('agenteAyudanteTexto');
                if (p) p.textContent = texto;
                var nota = document.getElementById('agenteAyudanteNota');
                if (nota) nota.style.display = 'none';
                window.Swal.hideLoading();
            }

            return window.Swal.fire({
                title: 'Instalando el ' + titulo,
                html: '<p id="agenteAyudanteTexto" class="mb-1 small">El ' + ayudante.titulo + ' lo está bajando de CarniSys. No hace falta descargar ni abrir nada.</p>' +
                    '<p id="agenteAyudanteNota" class="mb-0 small text-muted">Puede aparecer unos segundos la ventana azul del instalador; se cierra sola.</p>',
                showConfirmButton: true,
                confirmButtonText: 'Cerrar',
                // Mientras instala no se cierra (el cartel termina solo: instalado, error o tiempo agotado).
                allowOutsideClick: false,
                allowEscapeKey: false,
                didOpen: function () {
                    // showLoading cambia «Cerrar» por el indicador de carga hasta que termine (hideLoading).
                    window.Swal.showLoading();

                    sondeo = window.setInterval(function () {
                        if (resultado) return;
                        if (Date.now() - inicio > ESPERA_MAXIMA_AYUDANTE_MS) {
                            terminar({ motivo: 'El ' + ayudante.titulo + ' tardó demasiado en instalarlo.' });
                            return;
                        }
                        detectar().then(function (agente) {
                            if (resultado) return;
                            if (agente) {
                                terminar({ agente: agente }, 'success', tituloMayuscula + ' instalado',
                                    'Listo: el agente está funcionando' + (agente.version ? ' (versión ' + agente.version + ')' : '') + '.');
                                refrescar();
                                return;
                            }
                            return ayudante.detectar().then(function (otro) {
                                if (resultado) return;
                                var inst = otro && otro.instalacion;
                                var texto = document.getElementById('agenteAyudanteTexto');
                                if (inst && inst.agente === clave && inst.estado === 'error') {
                                    terminar({ motivo: inst.mensaje || 'El ' + ayudante.titulo + ' no pudo instalarlo.' });
                                } else if (inst && inst.agente === clave && inst.mensaje && texto) {
                                    texto.textContent = inst.mensaje;
                                }
                            });
                        });
                    }, INTERVALO_ACTUALIZACION_MS);
                },
                willClose: function () {
                    if (sondeo !== null) window.clearInterval(sondeo);
                    sondeo = null;
                }
            }).then(function () {
                return resultado || { motivo: 'El ' + ayudante.titulo + ' no terminó de instalarlo.' };
            });
        }

        // ---- Actualizar: lo hace el agente (solo los actualizables) ----

        function actualizarAutomatico() {
            if (!actualizable) {
                return guiaDescarga('Se instala la versión nueva encima de la anterior; se conserva la configuración.', estado.publicada);
            }
            btn.disabled = true;
            return window.fetch(apiBase + '/actualizar', { method: 'POST' }).then(function (r) {
                return r.json().then(function (j) { return { status: r.status, json: j || {} }; }, function () { return { status: r.status, json: {} }; });
            }).then(function (res) {
                if (res.status === 202) {
                    return mostrarProgresoActualizacion();
                } else if (res.status === 404) {
                    // Agente anterior a la auto-actualizacion: no conoce /actualizar.
                    return guiaDescarga('Esta versión del agente todavía no se actualiza sola. Se instala la nueva a mano, una única vez.', estado.publicada);
                }
                return guiaDescarga((res.json.mensaje || 'No se pudo actualizar automáticamente.') + ' Se instala la nueva a mano.', estado.publicada);
            }).catch(function () {
                return refrescar().then(function () { return guiaDescarga('No se pudo hablar con el agente de esta PC. Se instala la nueva versión a mano.', estado.publicada); });
            });
        }

        function mostrarProgresoActualizacion() {
            var inicio = Date.now();
            var sondeo = null;
            var termino = false;
            var objetivo = estado.publicada;

            function terminar(ok, texto) {
                termino = true;
                if (sondeo !== null) window.clearInterval(sondeo);
                sondeo = null;
                window.Swal.update({ icon: ok ? 'success' : 'error', title: ok ? tituloMayuscula + ' actualizado' : 'No se pudo actualizar' });
                var p = document.getElementById('agenteActualizandoTexto');
                if (p) p.textContent = texto;
                window.Swal.hideLoading();
                var acciones = window.Swal.getActions();
                if (acciones) acciones.style.display = '';
            }

            return window.Swal.fire({
                title: 'Actualizando el ' + titulo,
                html: '<p id="agenteActualizandoTexto" class="mb-0 small">Buscando una versión nueva…</p>',
                showConfirmButton: true,
                confirmButtonText: 'Cerrar',
                allowOutsideClick: false,
                didOpen: function () {
                    window.Swal.showLoading();
                    var acciones = window.Swal.getActions();
                    if (acciones) acciones.style.display = 'none';

                    sondeo = window.setInterval(function () {
                        if (termino) return;
                        if (Date.now() - inicio > ESPERA_MAXIMA_ACTUALIZACION_MS) {
                            terminar(false, 'La actualización tardó demasiado. Recargá la página y volvé a intentar; si sigue igual, usá «Reinstalar».');
                            return;
                        }
                        detectar().then(function (agente) {
                            if (termino) return;
                            var texto = document.getElementById('agenteActualizandoTexto');
                            if (!agente) {
                                if (texto) texto.textContent = 'Reiniciando el agente…';
                                return;
                            }
                            var act = agente.actualizacion || {};
                            if (act.estado === 'error') {
                                terminar(false, (act.mensaje || 'Falló la actualización.') + ' Podés instalarla a mano con «Reinstalar».');
                            } else if (agente.version && compararVersiones(agente.version, objetivo) >= 0) {
                                if (act.estado === 'instalando') return;
                                terminar(true, 'Listo: el agente quedó en la versión ' + (agente.version || objetivo) + '.');
                            } else if (texto && act.mensaje) {
                                texto.textContent = act.mensaje;
                            }
                        });
                    }, INTERVALO_ACTUALIZACION_MS);
                },
                willClose: function () {
                    if (sondeo !== null) window.clearInterval(sondeo);
                    sondeo = null;
                }
            }).then(refrescar);
        }

        btn.addEventListener('click', function () {
            if (estado.accion === 'actualizar') actualizarAutomatico();
            else if (estado.accion === 'instalar') instalarGuiado();
            else guiaDescarga();
        });
        btn.disabled = true;
        refrescar();

        return {
            clave: clave,
            titulo: titulo,
            detectar: detectar,
            refrescar: refrescar,
            // Lo que mostro la ultima comprobacion (refrescar): agente detectado, version publicada y accion del boton
            // ('instalar' | 'actualizar' | 'reinstalar'). Lo usa el asistente «Preparar esta PC» para ofrecer actualizar un agente viejo (2026-12-20).
            estadoActual: function () { return { agente: estado.agente, publicada: estado.publicada, accion: estado.accion }; },
            // Instala (o actualiza si hay uno viejo) y resuelve con el agente detectado o null.
            instalar: function () {
                if (estado.accion === 'actualizar') return actualizarAutomatico().then(refrescar);
                return estado.accion === 'instalar' ? instalarGuiado() : guiaDescarga();
            },
            // Para que el otro agente lo use de ayudante (buscarAyudante).
            api: apiBase
        };
    }

    Array.prototype.forEach.call(document.querySelectorAll('.js-agente-instalador'), function (raiz) {
        var instancia = crearInstancia(raiz);
        if (instancia) instancias[instancia.clave] = instancia;
    });
})(window, document);
