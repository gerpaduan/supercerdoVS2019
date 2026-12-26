// Borradores en servidor de Compras/Stock/Movimientos/Embutidos: resguardo en el servidor + "Ver
// borradores sin guardar". Analogo generico de pos-borrador.js -- ver docs/DECISIONS.md "Borradores de
// Compras/Stock/Movimientos/Embutidos".
//
// A diferencia de POSBorrador (singleton, un solo carrito por pestana), BorradorGenerico es una
// FACTORY: cada pantalla que lo usa llama BorradorGenerico.crear(config) y se queda con su propia
// instancia, porque un mismo tipo de formulario puede abrirse embebido en mas de un lugar (ej.
// Compras dentro de un modal de Cta. Cte.).
//
// El config no asume nombres de globals de cada modulo (a diferencia de POSDraft/POSState en POS):
// recibe callbacks (obtenerSnapshot, obtenerResumen, obtenerCantLineas, etc.) que cada pantalla
// implementa reusando literalmente lo que ya arma su buildDraft($form) local.
//
// Reglas que conviene no romper (identicas a pos-borrador.js):
//  - Nunca debe frenar ni ensuciar el formulario: cualquier falla de red/servidor se ignora en
//    silencio (el borrador local en localStorage sigue siendo el respaldo cuando esta activo).
//  - Las horas las pone el servidor; aca solo se mandan duraciones/estado, nunca fechas armadas en el navegador.
//  - Todo texto que viene del servidor se pinta con textContent, nunca con innerHTML.
(function (window, $) {
    'use strict';

    var DEBOUNCE_GUARDADO_MS = 1500;

    function nuevoGuid() {
        if (window.crypto && typeof window.crypto.randomUUID === 'function') return window.crypto.randomUUID();
        var bytes = new Uint8Array(16);
        window.crypto.getRandomValues(bytes);
        bytes[6] = (bytes[6] & 0x0f) | 0x40;
        bytes[8] = (bytes[8] & 0x3f) | 0x80;
        var hex = Array.prototype.map.call(bytes, function (b) { return ('0' + b.toString(16)).slice(-2); }).join('');
        return hex.slice(0, 8) + '-' + hex.slice(8, 12) + '-' + hex.slice(12, 16) + '-' + hex.slice(16, 20) + '-' + hex.slice(20);
    }

    function token() {
        var input = document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    // POST JSON con antiforgery. keepalive=true permite que la llamada sobreviva al cierre de la pestana.
    // Devuelve siempre una promesa que resuelve a un objeto (nunca rechaza): { ok:false } si algo falla.
    function post(url, cuerpo, keepalive) {
        if (!url) return Promise.resolve({ ok: false });
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            keepalive: keepalive === true,
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token() },
            body: JSON.stringify(cuerpo || {})
        }).then(function (respuesta) {
            return respuesta.json().catch(function () { return { ok: false, httpStatus: respuesta.status }; });
        }).catch(function () {
            return { ok: false, sinConexion: true };
        });
    }

    // ---- Verificacion de la copia de seguridad (2026-12-26, pedido del usuario) ----
    // Si se corta la conexion, el aviso (pos-offline-online.js) dice hasta que producto quedo guardada la copia y desde donde se
    // recupera. Cada pantalla deja aca su fuente: la copia del servidor (crear) o la de esta PC (crearCopiaLocal).
    var fuentesCopia = [];
    // boton: nombre del boton que lista los borradores en el servidor. unidad: como se cuentan las lineas ('' = no se cuentan).
    var MODULOS_COPIA = {
        MOVIMIENTO: { boton: 'Movimientos sin guardar', unidad: ['producto', 'productos'], ultimo: true },
        STOCK: { boton: 'Stock sin guardar', unidad: ['producto', 'productos'], ultimo: true },
        COMPRA: { boton: 'Compras sin guardar', unidad: ['producto', 'productos'], ultimo: true },
        EMBUTIDO_CARGA: { boton: 'Elaborados sin guardar', unidad: ['ingrediente', 'ingredientes'] },
        EMBUTIDO_RAPIDO: { boton: 'Elaborados sin guardar' },
        PEDIDO_STOCK: { boton: 'Borradores sin guardar', unidad: ['línea', 'líneas'] }
    };

    // Estado de la copia del trabajo en pantalla, o null si no hay nada cargado que cuidar:
    // { modulo, lugar: 'servidor' | 'pc', total, guardadas, ultimo, hora, alDia }. hora vacia = todavia no hay ninguna copia.
    function estadoCopia() {
        for (var i = fuentesCopia.length - 1; i >= 0; i--) {
            // Un formulario embebido que ya se cerro puede fallar al consultarlo: se sigue con el resto, el aviso de corte no se pierde.
            try {
                var e = fuentesCopia[i].estado();
                if (e) return e;
            } catch (err) { console.warn('No se pudo consultar la copia de seguridad', err); }
        }
        return null;
    }

    // Vuelve la conexion: se copia ya lo que falte, sin esperar al proximo latido.
    function copiarAhora() {
        fuentesCopia.forEach(function (f) { if (f.copiar) f.copiar(); });
    }

    // Texto para el usuario. Dice "guardada" solo si lo que hay en pantalla es igual a lo que se confirmo como guardado.
    function textoCopia(e) {
        var m = MODULOS_COPIA[e.modulo] || {};
        function cuantos(n) { return n + ' ' + (n === 1 ? m.unidad[0] : m.unidad[1]); }
        var hasta = m.ultimo && e.ultimo ? ', hasta «' + e.ultimo + '»' : '';
        if (!e.hora) return 'Todavía no hay copia de seguridad de lo que cargaste: no cierres esta pantalla.';
        var donde = e.lugar === 'pc' ? 'en esta PC' : 'en el servidor';
        if (e.alDia) {
            return 'Copia de seguridad guardada ' + donde + ' a las ' + e.hora
                + (m.unidad ? ': ' + cuantos(e.total) + hasta : '') + '. Cuando vuelva la conexión podés seguir desde acá. Si se cierra la pantalla, '
                + (e.lugar === 'pc' ? 'volvé a entrar en esta PC y tocá «Recuperar».' : 'lo recuperás en «' + m.boton + '».');
        }
        return 'La copia de seguridad ' + donde + ' es de las ' + e.hora
            + (m.unidad && e.guardadas < e.total ? ' y tiene ' + e.guardadas + ' de ' + cuantos(e.total) + hasta : ' y le falta lo último que cambiaste')
            + '. No cierres esta pantalla: ' + (e.lugar === 'pc' ? 'lo que falta está solo acá.' : 'el resto se copia cuando vuelva la conexión.');
    }

    // Copia en esta PC (localStorage), para las pantallas sin borrador en servidor (SQL Server). La pantalla llama a guardada()
    // despues de escribirla: se lee de vuelta para confirmar que quedo. cfg: { modulo, cantLineas(), ultimo(), registroGuardado() }.
    function crearCopiaLocal(cfg) {
        var copia = null;
        var fallo = false;
        fuentesCopia.push({
            estado: function () {
                var total = cfg.cantLineas();
                // Mirar un registro ya guardado, sin tocarlo, no es trabajo que haya que copiar.
                if (!(total > 0) || (!copia && !fallo && cfg.registroGuardado())) return null;
                return {
                    modulo: cfg.modulo, lugar: 'pc', total: total, guardadas: copia ? copia.cant : 0, ultimo: copia ? copia.ultimo : '',
                    hora: copia ? copia.hora : '', alDia: !!copia && !fallo && copia.cant === total
                };
            }
        });
        return {
            guardada: function (clave, texto) {
                var leido = null;
                try { leido = window.localStorage.getItem(clave); } catch (err) { console.warn('No se pudo verificar la copia local', err); }
                fallo = leido !== texto;
                if (!fallo) copia = { cant: cfg.cantLineas(), ultimo: cfg.ultimo ? cfg.ultimo() : '', hora: horaLocal().slice(0, 5) };
            },
            fallo: function () { fallo = true; },
            // Al volver a entrar, la pantalla vacia no tiene que pisar la copia que se esta ofreciendo con «Recuperar» (2026-12-26: en Stock
            // se perdia sola). true = no escribir ni borrar: hay una copia con lineas y en esta pantalla todavia no se cargo ninguna.
            conservarAnterior: function (clave) {
                if (copia || cfg.cantLineas() > 0) return false;
                try {
                    var anterior = JSON.parse(window.localStorage.getItem(clave));
                    return !!anterior && Array.isArray(anterior.lineas) && anterior.lineas.length > 0;
                } catch (err) { return false; }   // copia ilegible: no hay nada que conservar
            }
        };
    }

    function el(tag, clase, texto) {
        var nodo = document.createElement(tag);
        if (clase) nodo.className = clase;
        if (texto != null) nodo.textContent = texto;
        return nodo;
    }

    function horaLocal() {
        var d = new Date();
        function dos(n) { return ('0' + n).slice(-2); }
        return dos(d.getHours()) + ':' + dos(d.getMinutes()) + ':' + dos(d.getSeconds());
    }

    function pedirSupervisor(mensaje) {
        var $html = $('<div></div>');
        $html.append($('<p class="text-left"></p>').text(mensaje || 'Hace falta la autorización de un supervisor.'));
        $html.append('<input id="swalSupervisorUsuarioBG" class="swal2-input" placeholder="Usuario del supervisor" autocomplete="off">');
        $html.append('<input id="swalSupervisorClaveBG" type="password" class="swal2-input" placeholder="Contraseña" autocomplete="off">');

        return Swal.fire({
            title: 'Autorización de supervisor',
            html: $html.get(0),
            focusConfirm: false,
            showCancelButton: true,
            confirmButtonText: 'Autorizar',
            cancelButtonText: 'Cancelar',
            preConfirm: function () {
                var usuario = ($('#swalSupervisorUsuarioBG').val() || '').trim();
                var clave = $('#swalSupervisorClaveBG').val() || '';
                if (!usuario || !clave) {
                    Swal.showValidationMessage('Ingresá el usuario y la contraseña del supervisor.');
                    return false;
                }
                return { usuario: usuario, clave: clave };
            }
        }).then(function (r) { return r.isConfirmed ? r.value : null; });
    }

    function crear(cfg) {
        cfg = cfg || {};
        var urls = cfg.urls || {};
        var modulo = cfg.modulo;
        var habilitado = cfg.habilitado === true && !!modulo && !!urls.guardar;

        var $modal = $(cfg.modalSelector || '#modalBorradoresGenerico');
        var $contenedor = $(cfg.contenedorSelector || '#contenedorBorradoresGenerico');
        var $badge = $(cfg.badgeSelector || '#badgeBorradoresGenerico');

        var estado = {
            clientId: null,
            creadoEnServidor: false,
            pendiente: false,
            enviando: false,
            reintentar: false,
            timerGuardado: null,
            timerLatido: null,
            copia: null   // lo ultimo que el servidor confirmo: { contenido, cant, ultimo, hora }
        };

        function idSucursal() { return (cfg.obtenerIdSucursal && cfg.obtenerIdSucursal()) || 0; }
        function idRegistro() { return (cfg.obtenerIdRegistro && cfg.obtenerIdRegistro()) || null; }
        function idOperador() { return (cfg.obtenerIdOperador && cfg.obtenerIdOperador()) || 0; }
        function nombreOperador() { return (cfg.obtenerNombreOperador && cfg.obtenerNombreOperador()) || ''; }

        function snapshotActual() {
            return typeof cfg.obtenerSnapshot === 'function' ? cfg.obtenerSnapshot() : null;
        }

        function cantLineasActual() {
            return typeof cfg.obtenerCantLineas === 'function' ? (cfg.obtenerCantLineas() || 0) : 0;
        }

        // Lo que cargo el usuario, para comparar la pantalla con la copia. cfg.obtenerContenido (opcional) deja afuera la linea a medio
        // cargar; sin el gancho se compara el snapshot entero.
        function contenidoActual(snap) {
            return typeof cfg.obtenerContenido === 'function' ? cfg.obtenerContenido() : JSON.stringify(snap);
        }

        // Nombre de la ultima linea cargada (las lineas se agregan siempre al final).
        function ultimoDe(snap) {
            var lineas = typeof cfg.renderizarLineas === 'function' ? (cfg.renderizarLineas(snap) || []) : [];
            return lineas.length ? (lineas[lineas.length - 1].producto || '') : '';
        }

        function estadoDeCopia() {
            var total = cantLineasActual();
            if (!habilitado || !(total > 0) || finalizando() || sinCambios()) return null;
            var c = estado.copia;
            return {
                modulo: modulo, lugar: 'servidor', total: total, guardadas: c ? c.cant : 0, ultimo: c ? c.ultimo : '', hora: c ? c.hora : '',
                alDia: !!c && c.contenido === contenidoActual(snapshotActual())
            };
        }

        function resumenActual() {
            return typeof cfg.obtenerResumen === 'function' ? (cfg.obtenerResumen() || '') : '';
        }

        function mostrarEstado(texto, esError) {
            if (!cfg.estadoSelector) return;
            var $el = $(cfg.estadoSelector);
            if (!$el.length) return;
            $el.text(texto || '')
                .toggleClass('d-none', !texto)
                .toggleClass('text-danger', !!esError)
                .toggleClass('text-muted', !esError);
        }

        function getClientId() {
            if (!habilitado) return null;
            if (!estado.clientId) estado.clientId = nuevoGuid();
            return estado.clientId;
        }

        // Retoma el clientId de un borrador recuperado: el servidor puede o no conocerlo, se resuelve en
        // el proximo guardado.
        function adoptarClientId(clientId) {
            if (!habilitado) return;
            estado.clientId = clientId || nuevoGuid();
            estado.creadoEnServidor = false;
            estado.pendiente = true;
            estado.copia = null;
        }

        // Nuevo formulario (tras guardar/descartar, o si el servidor ya cerro el anterior).
        function reiniciar() {
            clearTimeout(estado.timerGuardado);
            estado.clientId = null;
            estado.creadoEnServidor = false;
            estado.pendiente = false;
            estado.reintentar = false;
            estado.copia = null;
            mostrarEstado('');
        }

        function deshabilitar() {
            habilitado = false;
            clearTimeout(estado.timerGuardado);
            clearInterval(estado.timerLatido);
            mostrarEstado('');
        }

        function finalizando() {
            return typeof cfg.finalizando === 'function' && cfg.finalizando() === true;
        }

        // La pantalla puede avisar que todavia no hay nada propio para resguardar (cfg.hayCambios, opcional): mirar un registro ya
        // guardado no tiene que dejar un borrador, que al salir se avisaria como "Quedo sin guardar". Con el borrador ya creado se
        // sigue guardando siempre, aunque se vuelva a los valores originales.
        function sinCambios() {
            return !estado.creadoEnServidor && typeof cfg.hayCambios === 'function' && cfg.hayCambios() !== true;
        }

        function enviarSnapshot() {
            if (!habilitado || finalizando() || sinCambios()) return;
            if (estado.enviando) { estado.reintentar = true; return; }

            var snap = snapshotActual();
            if (!snap) return;

            estado.enviando = true;
            estado.pendiente = false;
            estado.reintentar = false;
            // Se toma ahora: es lo que viaja en este guardado, aunque el usuario siga cargando mientras tanto.
            var enviado = { contenido: contenidoActual(snap), cant: cantLineasActual(), ultimo: ultimoDe(snap), hora: '' };

            post(urls.guardar, {
                modulo: modulo,
                clientId: getClientId(),
                idSucursal: idSucursal(),
                idRegistro: idRegistro(),
                idOperador: idOperador(),
                nombreOperador: nombreOperador(),
                soloLatido: false,
                resumen: resumenActual(),
                cantLineas: cantLineasActual(),
                payload: snap
            }).then(function (resp) {
                estado.enviando = false;

                if (resp.deshabilitado) { deshabilitar(); return; }

                // El servidor ya cerro ese borrador (se guardo o se descarto) o es de otro operador: se
                // sigue con un clientId nuevo para que lo que hay en pantalla no se pierda.
                if ((resp.ok && resp.cerrado) || resp.ajeno) {
                    if (finalizando()) return;
                    estado.clientId = nuevoGuid();
                    estado.creadoEnServidor = false;
                    estado.copia = null;
                    if (cantLineasActual() > 0) programarGuardado();
                    return;
                }

                if (resp.ok) {
                    estado.creadoEnServidor = true;
                    enviado.hora = horaLocal().slice(0, 5);
                    estado.copia = enviado;
                    mostrarEstado(cantLineasActual() > 0 ? 'Borrador resguardado ' + horaLocal() : '');
                } else {
                    estado.pendiente = true;
                    // Primer indicio de un corte: se comprueba ya, para que el aviso no espere al proximo chequeo.
                    if (resp.sinConexion && window.PosOfflineOnline && window.PosOfflineOnline.comprobar) window.PosOfflineOnline.comprobar();
                    mostrarEstado(resp.sinConexion || resp.httpStatus
                        ? 'Sin conexión con el servidor: el borrador solo está guardado en esta PC'
                        : '', true);
                }

                if (estado.reintentar || (estado.pendiente && resp.ok)) programarGuardado();
            });
        }

        // Agenda el guardado del formulario actual (debounce). Se llama en cada cambio del carrito.
        function programarGuardado() {
            if (!habilitado || finalizando() || sinCambios()) return;

            var snap = snapshotActual();
            if (!snap) return;
            if (cantLineasActual() <= 0 && !estado.creadoEnServidor) return;

            estado.pendiente = true;
            clearTimeout(estado.timerGuardado);
            estado.timerGuardado = setTimeout(enviarSnapshot, estado.creadoEnServidor ? DEBOUNCE_GUARDADO_MS : 0);
        }

        function latido() {
            if (!habilitado || finalizando()) return;
            if (cantLineasActual() <= 0) return;

            if (!estado.creadoEnServidor || estado.pendiente) { enviarSnapshot(); return; }

            post(urls.guardar, {
                modulo: modulo,
                clientId: getClientId(),
                idSucursal: idSucursal(),
                idRegistro: idRegistro(),
                idOperador: idOperador(),
                nombreOperador: nombreOperador(),
                soloLatido: true
            }).then(function (resp) {
                if (resp.deshabilitado) { deshabilitar(); return; }
                if (resp.ok && resp.necesitaGuardar) { estado.creadoEnServidor = false; estado.copia = null; enviarSnapshot(); return; }
                if (!resp.ok && resp.sinConexion) mostrarEstado('Sin conexión con el servidor: el borrador solo está guardado en esta PC', true);
                else if (resp.ok) mostrarEstado('Borrador resguardado ' + horaLocal());
            });
        }

        // Marca el borrador como guardado (el registro real ya se confirmo): el servidor lo pasa a
        // FINALIZADA y vacia el payload. Se llama en el success del submit, junto al clearDraft local.
        function marcarFinalizado(idResultado) {
            if (!habilitado || !estado.creadoEnServidor) { reiniciar(); return; }
            post(urls.marcarFinalizado, {
                modulo: modulo,
                clientId: getClientId(),
                idResultado: idResultado || 0
            });
            reiniciar();
        }

        // Aviso de cierre de pestana con el formulario sin guardar. Un corte de luz no dispara nada: se
        // distingue en el servidor por la falta de latido.
        function alCerrarPestana() {
            if (!habilitado || !estado.creadoEnServidor) return;
            if (finalizando()) return;
            if (cantLineasActual() <= 0) return;

            post(urls.evento, {
                modulo: modulo,
                clientId: getClientId(),
                idSucursal: idSucursal(),
                idOperador: idOperador()
            }, true);
        }

        // ------------------------------------------------------------------------------------------
        // "Ver borradores sin guardar"
        // ------------------------------------------------------------------------------------------

        function actualizarBadge(cantidad) {
            var n = cantidad || 0;
            $badge.text(n).toggleClass('d-none', n === 0);
        }

        // Arma la tabla de lineas de un borrador para la fila de detalle desplegable. cfg.renderizarLineas
        // (por modulo, ver compras.js/stock.js/movimientos.js/elaborados-*.js) recibe el payload crudo
        // (forma especifica de cada modulo) y devuelve un array de {codigo, producto, cantidad}. Sin
        // ese callback (o si no devuelve nada), se muestra un aviso en vez de inventar una forma.
        function construirDetalleLineas(p) {
            var lineas = typeof cfg.renderizarLineas === 'function' ? (cfg.renderizarLineas(p.payload) || []) : null;

            if (!lineas || !lineas.length) {
                return el('div', 'p-2 text-muted small', 'Sin detalle de líneas disponible.');
            }

            var tabla = el('table', 'table table-sm table-bordered mb-0 bg-white');
            var thead = el('thead');
            var trh = el('tr');
            ['Código', 'Producto', 'Cantidad'].forEach(function (t) { trh.appendChild(el('th', null, t)); });
            thead.appendChild(trh);
            tabla.appendChild(thead);

            var tbody = el('tbody');
            lineas.forEach(function (l) {
                var tr = el('tr');
                tr.appendChild(el('td', null, l.codigo || ''));
                tr.appendChild(el('td', null, l.producto || ''));
                tr.appendChild(el('td', 'text-right', l.cantidad || ''));
                tbody.appendChild(tr);
            });
            tabla.appendChild(tbody);

            var envoltorio = el('div', 'p-2');
            envoltorio.appendChild(tabla);
            return envoltorio;
        }

        function pintarLista(resp) {
            var cont = $contenedor.get(0);
            if (!cont) return;
            cont.textContent = '';

            var pendientes = (resp && resp.pendientes) || [];
            actualizarBadge((resp && resp.interrumpidas) || 0);

            if (!pendientes.length) {
                cont.appendChild(el('div', 'p-4 text-center text-muted', 'No hay borradores sin guardar en esta sucursal.'));
                return;
            }

            var tabla = el('table', 'table table-sm table-hover mb-0');
            var thead = el('thead', 'thead-light');
            var trh = el('tr');
            ['', 'Usuario', 'Inicio', 'Última señal', 'Estado', 'Resumen', ''].forEach(function (t) { trh.appendChild(el('th', null, t)); });
            thead.appendChild(trh);
            tabla.appendChild(thead);

            var tbody = el('tbody');
            pendientes.forEach(function (p) {
                var tr = el('tr', 'borrador-generico-fila');
                tr.style.cursor = 'pointer';
                tr.title = 'Doble clic para ver las líneas';

                var tdChevron = el('td', 'text-center');
                var btnChevron = el('button', 'btn btn-sm btn-link p-0 js-toggle-detalle', null);
                btnChevron.type = 'button';
                var icoChevron = el('i', 'fas fa-chevron-down');
                btnChevron.appendChild(icoChevron);
                btnChevron.title = 'Ver líneas';
                tdChevron.appendChild(btnChevron);
                tr.appendChild(tdChevron);

                var tdUsuario = el('td', null, p.operador);
                if (p.esMio) tdUsuario.appendChild(el('span', 'badge badge-info ml-1', 'mío'));
                tr.appendChild(tdUsuario);
                tr.appendChild(el('td', 'text-nowrap', p.inicio));
                // Fecha y hora reales de la ultima senal (no "hace N d": ver docs/DECISIONS.md 2026-10-05).
                tr.appendChild(el('td', 'text-nowrap', p.ultimaSenal || p.sinLatido));

                var tdEstado = el('td');
                tdEstado.appendChild(el('span', 'badge ' + (p.puedeCargar ? 'badge-warning' : 'badge-secondary'), p.estado));
                tr.appendChild(tdEstado);

                tr.appendChild(el('td', null, p.resumen));

                var tdAcciones = el('td', 'text-nowrap text-right');

                var btnCargar = el('button', 'btn btn-sm btn-success mr-1', 'Cargar');
                btnCargar.type = 'button';
                // Propio y "en uso": se habilita igual y pide confirmacion (corte de luz/cuelgue, sin esperar el umbral).
                btnCargar.disabled = !(p.puedeCargar || p.puedeForzar);
                if (p.puedeForzar && !p.puedeCargar) btnCargar.title = 'Figura en uso, pero es tuyo: podés cargarlo confirmando';
                else if (!p.puedeCargar) btnCargar.title = 'Está en uso en otra terminal';
                btnCargar.addEventListener('click', function (e) { e.stopPropagation(); cargar(p, null); });
                tdAcciones.appendChild(btnCargar);

                var btnDescartar = el('button', 'btn btn-sm btn-outline-danger', 'Descartar');
                btnDescartar.type = 'button';
                btnDescartar.disabled = !p.puedeCargar;
                if (!p.puedeCargar) btnDescartar.title = 'Está en uso en otra terminal';
                btnDescartar.addEventListener('click', function (e) { e.stopPropagation(); descartar(p, null); });
                tdAcciones.appendChild(btnDescartar);

                tr.appendChild(tdAcciones);
                tbody.appendChild(tr);

                // Fila de detalle con las lineas (oculta hasta desplegarla): interpretada del lado del
                // cliente por cada modulo (cfg.renderizarLineas), el payload es opaco para este JS
                // compartido. Se arma una sola vez y se cachea en el propio <tr>, no en cada toggle.
                var trDetalle = el('tr', 'd-none bg-light');
                var tdDetalle = el('td');
                tdDetalle.colSpan = 7;
                trDetalle.appendChild(tdDetalle);
                tbody.appendChild(trDetalle);

                var detalleCargado = false;
                function toggleDetalle() {
                    if (!detalleCargado) {
                        tdDetalle.appendChild(construirDetalleLineas(p));
                        detalleCargado = true;
                    }
                    trDetalle.classList.toggle('d-none');
                    icoChevron.classList.toggle('fa-chevron-down');
                    icoChevron.classList.toggle('fa-chevron-up');
                }

                btnChevron.addEventListener('click', function (e) { e.stopPropagation(); toggleDetalle(); });
                tr.addEventListener('dblclick', function () { toggleDetalle(); });
            });
            tabla.appendChild(tbody);

            var envoltorio = el('div', 'table-responsive');
            envoltorio.appendChild(tabla);
            cont.appendChild(envoltorio);
        }

        function cargarLista() {
            var cont = $contenedor.get(0);
            if (cont) cont.appendChild(el('div', 'p-4 text-center text-muted', 'Cargando...'));

            return post(urls.listar, {
                modulo: modulo,
                idSucursal: idSucursal(),
                idOperador: idOperador(),
                clientIdLocal: estado.clientId
            }).then(function (resp) {
                if (!resp.ok) {
                    if (cont) {
                        cont.textContent = '';
                        cont.appendChild(el('div', 'p-4 text-center text-danger', 'No se pudieron consultar los borradores sin guardar.'));
                    }
                    return resp;
                }
                pintarLista(resp);
                return resp;
            });
        }

        function abrirModalBorradores() {
            if (!habilitado || !$modal.length) return;
            var cont = $contenedor.get(0);
            if (cont) cont.textContent = '';
            $modal.modal('show');
            cargarLista();
        }

        // ---- Borrador de un registro YA GUARDADO (cfg.urlRegistro, opcional: Compras y Stock) ----
        // Cargarlo en una pantalla de alta lo convertia en un registro nuevo y guardarlo duplicaba la compra (docs/DECISIONS.md,
        // 2026-12-24 (g)). Se abre el registro original con el pedido en la URL, se toca "Modificar" (con sus permisos y avisos de
        // siempre) y recien ahi se recupera: si algo se cancela en el medio, el borrador sigue en la lista.
        var PARAM_BORRADOR = 'borrador';
        var PARAM_SUCURSAL = 'borradorSucursal';
        // De la pantalla actual: ventana independiente, caja del POS que la abrió, persona elegida en la cuenta de producción y origen.
        var PARAMS_QUE_SIGUEN = ['ventana', 'posInstanceId', 'idUsuarioCreador', 'origen'];

        function perteneceARegistro(item) {
            return typeof cfg.urlRegistro === 'function' && (parseInt(item.idRegistro, 10) || 0) > 0;
        }

        function abrirRegistro(item) {
            var destino = cfg.urlRegistro(item.idRegistro);
            if (!destino) {   // pantalla embebida (POS, cuenta corriente): navegar cerraria lo que hay detras
                Swal.fire({
                    icon: 'info',
                    title: 'Es de un registro ya guardado',
                    text: 'Este borrador es una modificación del registro N° ' + item.idRegistro + '. Cargalo desde la pantalla completa.'
                });
                return;
            }
            var url = new URL(destino, window.location.origin);
            var actuales = new URLSearchParams(window.location.search);
            PARAMS_QUE_SIGUEN.forEach(function (nombre) {
                if (actuales.get(nombre)) url.searchParams.set(nombre, actuales.get(nombre));
            });
            url.searchParams.set(PARAM_BORRADOR, item.id);
            // La sucursal del borrador puede no ser la del registro (se la pudo cambiar) y el servidor lo busca por ella.
            url.searchParams.set(PARAM_SUCURSAL, idSucursal());
            window.location.href = url.pathname + url.search;
        }

        // Borrador pedido por la URL, o null. Solo en la pantalla de un registro guardado.
        function pedidoEnUrl() {
            if (!habilitado || typeof cfg.urlRegistro !== 'function' || !idRegistro()) return null;
            var parametros = new URLSearchParams(window.location.search);
            var id = parseInt(parametros.get(PARAM_BORRADOR), 10) || 0;
            return id > 0 ? { id: id, idSucursal: parseInt(parametros.get(PARAM_SUCURSAL), 10) || idSucursal() } : null;
        }

        // Con la pantalla ya armada: si vino un pedido, toca "Modificar". La carga sigue en recuperarPedido.
        function iniciarPedido(botonModificar) {
            if (!pedidoEnUrl()) return;
            if (!botonModificar || botonModificar.disabled) {
                Swal.fire({
                    icon: 'warning',
                    title: 'No se puede cargar el borrador',
                    text: 'Este registro no se puede modificar. El borrador sigue en la lista de sin guardar.'
                });
                return;
            }
            botonModificar.click();
        }

        // Al habilitarse la edicion. Saca el pedido de la URL para que recargar la pagina no lo repita.
        function recuperarPedido() {
            var pedido = pedidoEnUrl();
            if (!pedido) return;
            var url = new URL(window.location.href);
            url.searchParams.delete(PARAM_BORRADOR);
            url.searchParams.delete(PARAM_SUCURSAL);
            window.history.replaceState(window.history.state, '', url.pathname + url.search + url.hash);

            post(urls.listar, { modulo: modulo, idSucursal: pedido.idSucursal, idOperador: idOperador(), clientIdLocal: estado.clientId })
                .then(function (resp) {
                    var item = ((resp && resp.pendientes) || []).filter(function (p) { return p.id === pedido.id; })[0];
                    if (!item || parseInt(item.idRegistro, 10) !== parseInt(idRegistro(), 10)) {
                        Swal.fire({ icon: 'warning', title: 'No se pudo cargar', text: 'Ese borrador ya no está disponible.' });
                        return;
                    }
                    item.idSucursal = pedido.idSucursal;
                    item.enSuRegistro = true;
                    cargar(item, null);
                });
        }

        // confirmadoEnUso: el operador ya confirmo cargar un borrador propio que figura "en uso".
        function cargar(item, supervisor, confirmadoEnUso) {
            // Mirar un registro sin cambiarlo no es trabajo que se pierda al ir a otro.
            var soloMirando = perteneceARegistro(item) && typeof cfg.hayCambios === 'function' && cfg.hayCambios() !== true;
            if (!item.enSuRegistro && !soloMirando && typeof cfg.hayFormularioCargado === 'function' && cfg.hayFormularioCargado()) {
                Swal.fire({
                    icon: 'warning',
                    title: 'Hay un formulario en pantalla',
                    text: 'Guardá o cancelá el formulario actual antes de cargar otro borrador.'
                });
                return;
            }

            if (perteneceARegistro(item) && !item.enSuRegistro) {
                abrirRegistro(item);
                return;
            }

            if (item.puedeForzar && !item.puedeCargar && !confirmadoEnUso) {
                Swal.fire({
                    icon: 'question',
                    title: 'Figura en uso',
                    text: 'Última señal ' + (item.ultimaSenal || item.sinLatido) + '. Si se cortó la luz o se colgó la PC, cargalo sin problema. ' +
                        'Si todavía está abierto en otra pestaña o terminal, esa pantalla va a seguir con una copia aparte y vas a ver dos borradores.',
                    showCancelButton: true,
                    confirmButtonText: 'Cargar igual',
                    cancelButtonText: 'Cancelar'
                }).then(function (r) { if (r.isConfirmed) cargar(item, supervisor, true); });
                return;
            }

            post(urls.recuperar, {
                modulo: modulo,
                id: item.id,
                idSucursal: item.idSucursal || idSucursal(),
                idOperador: idOperador(),
                supervisor: supervisor,
                confirmarEnUso: confirmadoEnUso === true
            }).then(function (resp) {
                if (resp.requiereSupervisor) {
                    pedirSupervisor(resp.msg).then(function (sup) { if (sup) cargar(item, sup, confirmadoEnUso); });
                    return;
                }

                if (!resp.ok) {
                    Swal.fire({ icon: 'error', title: 'No se pudo cargar', text: resp.msg || 'Intentá de nuevo.' });
                    cargarLista();
                    return;
                }

                adoptarClientId(resp.clientId);
                if (typeof cfg.aplicarPayload === 'function') cfg.aplicarPayload(resp.payload, resp.clientId, resp.idRegistro);
                $modal.modal('hide');
                actualizarBadge(0);
                Swal.fire({
                    icon: 'info',
                    title: 'Borrador cargado',
                    text: 'Revisá los datos antes de guardar: son los de cuando se armó el borrador.',
                    timer: 3500,
                    timerProgressBar: true
                });
            });
        }

        function descartar(item, supervisor) {
            var pedirMotivo = supervisor
                ? Promise.resolve({ isConfirmed: true, value: item.motivo })
                : Swal.fire({
                    icon: 'warning',
                    title: 'Descartar borrador sin guardar',
                    text: 'Indicá el motivo. Queda registrado y se le avisa al administrador.',
                    input: 'text',
                    inputAttributes: { maxlength: 300, autocomplete: 'off' },
                    showCancelButton: true,
                    confirmButtonText: 'Descartar',
                    cancelButtonText: 'Cancelar',
                    inputValidator: function (valor) { return (valor || '').trim() ? null : 'El motivo es obligatorio.'; }
                });

            pedirMotivo.then(function (r) {
                if (!r.isConfirmed) return;
                item.motivo = (r.value || '').trim();

                post(urls.descartar, {
                    modulo: modulo,
                    id: item.id,
                    idSucursal: idSucursal(),
                    idOperador: idOperador(),
                    motivo: item.motivo,
                    supervisor: supervisor
                }).then(function (resp) {
                    if (resp.requiereSupervisor) {
                        pedirSupervisor(resp.msg).then(function (sup) { if (sup) descartar(item, sup); });
                        return;
                    }

                    if (!resp.ok) {
                        Swal.fire({ icon: 'error', title: 'No se pudo descartar', text: resp.msg || 'Intentá de nuevo.' });
                    }
                    cargarLista();
                });
            });
        }

        // Cuenta los borradores interrumpidos para el badge, sin abrir el modal. Se llama al cargar la pantalla.
        function actualizarBadgeInicial() {
            if (!habilitado) return;
            post(urls.listar, { modulo: modulo, idSucursal: idSucursal(), idOperador: idOperador(), clientIdLocal: estado.clientId })
                .then(function (resp) {
                    if (resp.deshabilitado) { deshabilitar(); return; }
                    if (!resp.ok) return;
                    actualizarBadge(resp.interrumpidas || 0);
                });
        }

        if (habilitado) {
            clearInterval(estado.timerLatido);
            estado.timerLatido = setInterval(latido, (cfg.latidoSegundos || 20) * 1000);
            window.addEventListener('pagehide', alCerrarPestana);
            fuentesCopia.push({ estado: estadoDeCopia, copiar: function () { if (estado.pendiente) enviarSnapshot(); } });
        }

        return {
            estaHabilitado: function () { return habilitado; },
            getClientId: getClientId,
            adoptarClientId: adoptarClientId,
            // "Soltar" (2026-11-12): esta pestana le pasa el formulario a otra ventana (Abrir en ventana independiente, movimientos.js). Deja de
            // guardar, de latir y de avisar el cierre de pestana (pagehide), SIN avisarle nada al servidor: la ventana nueva retoma el mismo
            // clientId (adoptarClientId) y el servidor ve un unico borrador que sigue vivo, no uno "interrumpido".
            soltar: deshabilitar,
            reiniciar: reiniciar,
            programarGuardado: programarGuardado,
            marcarFinalizado: marcarFinalizado,
            abrirModalBorradores: abrirModalBorradores,
            iniciarPedido: iniciarPedido,
            recuperarPedido: recuperarPedido,
            actualizarBadgeInicial: actualizarBadgeInicial
        };
    }

    // Decide si una pantalla tiene algo propio para resguardar (cfg.hayCambios de crear()). Una carga nueva y un trabajo recuperado o traido
    // de otra pestaña, siempre; un registro ya guardado, recien cuando su contenido difiere del que tenia al abrirlo. La usan Compras, Stock,
    // Movimientos y Elaborados. cfg:
    //   registroGuardado() -> true si la pantalla edita un registro existente.
    //   enLectura()        -> true mientras se lo esta viendo, antes de tocar "Modificar".
    //   contenido()        -> objeto con lo que carga el usuario, SIN lo que la pantalla cambia sola (linea a medio cargar que mueve la
    //                         balanza, costos y formulas recalculados).
    function vigilarCambios(cfg) {
        var inicial = null;   // null = la pantalla todavia se esta armando
        var recuperado = false;

        function foto() { return JSON.stringify(cfg.contenido()); }

        return {
            // Lo cargado por el usuario, como texto comparable (verificacion de la copia, cfg.obtenerContenido de crear()).
            contenido: foto,
            // Al terminar de armar la pantalla y al tocar "Modificar": lo que se acomodo solo hasta ahi no es un cambio del usuario.
            fotografiar: function () { inicial = foto(); },
            // Lo que hay en pantalla vino de un borrador o de otra pestaña: se resguarda aunque nadie lo toque.
            marcarRecuperado: function () { recuperado = true; },
            // El registro se guardo y la pantalla sigue abierta: lo que se ve ya no es trabajo pendiente.
            marcarGuardado: function () { recuperado = false; inicial = foto(); },
            hayCambios: function () {
                if (recuperado || !cfg.registroGuardado()) return true;
                if (inicial === null) return false;
                if (cfg.enLectura()) { inicial = foto(); return false; }
                return foto() !== inicial;
            }
        };
    }

    window.BorradorGenerico = {
        crear: crear, vigilarCambios: vigilarCambios, crearCopiaLocal: crearCopiaLocal,
        estadoCopia: estadoCopia, textoCopia: textoCopia, copiarAhora: copiarAhora
    };
})(window, window.jQuery);
