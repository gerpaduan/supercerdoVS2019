// Componente reusable: modal de seleccion rapida de usuario, con o sin
// verificacion de contrasena. Primer caso de uso: autorizacion temporal en
// Cierre de Caja (ver cajas-abiertas.js), pero no depende de ese modulo --
// cualquier vista puede llamar a window.SeleccionUsuario.abrir(opciones).
(function (window, $) {
    'use strict';

    // Alt+1..9 selecciona el usuario N -- fila superior (DigitN) o numpad (NumpadN), matcheado
    // por e.code (no e.key: en layouts no-US Alt puede alterar el caracter que reporta e.key).
    // Duplicado a proposito en cada modal de seleccion (no hay modulo de utils compartido en
    // este proyecto).
    function altDigitFromEvent(e) {
        if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || e.repeat) return null;

        var m = /^(?:Digit|Numpad)([1-9])$/.exec(e.code || '');
        return m ? parseInt(m[1], 10) : null;
    }

    // En Windows, Alt+digito del NUMPAD dispara la composicion de "codigo Alt" del sistema
    // operativo (mantener Alt, tipear digitos, soltar Alt inserta un caracter, ej. Alt+4 = "♦")
    // -- independiente de que hayamos hecho preventDefault() en el keydown del digito, porque el
    // caracter se compone a nivel de SO y se entrega recien al soltar Alt, contra lo que tenga el
    // foco EN ESE MOMENTO (que ya puede ser otro campo si nuestro atajo cerro el modal). Bug real
    // reportado 2026-09-23 (ver docs/DECISIONS.md): sin este guard, el caracter aparecia tipeado
    // en el input que quedaba enfocado tras seleccionar con Alt+numero. armarSupresionCaracterAlt()
    // se llama junto con el preventDefault() del digito, y el listener de mas abajo cancela el
    // primer beforeinput/keypress que llegue mientras el guard esta activo, sea cual sea el
    // elemento que termine con el foco.
    var suprimirCaracterAlt = false;
    var suprimirCaracterAltTimer = null;

    function armarSupresionCaracterAlt() {
        suprimirCaracterAlt = true;
        clearTimeout(suprimirCaracterAltTimer);
        suprimirCaracterAltTimer = setTimeout(function () { suprimirCaracterAlt = false; }, 500);
    }

    function cancelarSiSupresionActiva(e) {
        if (!suprimirCaracterAlt) return;
        suprimirCaracterAlt = false;
        clearTimeout(suprimirCaracterAltTimer);
        e.preventDefault();
    }

    document.addEventListener('beforeinput', cancelarSiSupresionActiva, true);
    document.addEventListener('keypress', cancelarSiSupresionActiva, true);

    // Que salidas muestra el modal (2026-11-21, pedido del usuario: en el POS / Expendio de la app instalada, cerrar el modal de operador
    // dejaba la pantalla en blanco y el operador no sabia que habia que apretar F5).
    //  - No obligatorio (Cambiar operario, autorizaciones, etc.): X y «Cancelar», sin enlace (como siempre).
    //  - Obligatorio (POS sin operador resuelto): sin X ni «Cancelar»; el modal solo se cierra al confirmar. Si hay urlInicio y NO es la app instalada
    //    (pestana normal), queda el enlace «Ir a Inicio» como unica salida; en la app instalada se sale con la X de la ventana.
    // Funcion pura: la usa abrir() y la prueba WebCore.Tests/js/seleccion-usuario-obligatorio.test.js.
    function salidasDelModal(obligatorio, urlInicio, enAppInstalada) {
        return {
            mostrarCerrar: !obligatorio,
            mostrarCancelar: !obligatorio,
            mostrarIrInicio: !!obligatorio && !!urlInicio && !enAppInstalada
        };
    }

    // ===== Últimos usuarios elegidos en esta PC (2026-12-08, ver docs/DECISIONS.md) =====
    // La lógica y el guardado viven en usuarios-recientes.js (compartido con eliminar-registro.js y el POS sin conexión: un
    // solo ranking por PC). Lo carga el parcial _ModalSeleccionUsuario.cshtml, que toda pantalla con este modal incluye.
    // Si faltara, se avisa en consola y la lista queda en el orden del servidor (alfabético), como antes.
    function recientes() {
        if (window.UsuariosRecientes) return window.UsuariosRecientes;
        console.error('SeleccionUsuario: falta usuarios-recientes.js en la página; la lista queda sin el orden por últimos elegidos.');
        return null;
    }

    function ordenarPorRecientes(usuarios) {
        var r = recientes();
        return r ? r.ordenarConGuardados(usuarios) : usuarios;
    }

    function guardarReciente(id) {
        var r = recientes();
        if (r) r.registrar(id);
    }

    function createSeleccionUsuario() {
        var usuariosActuales = [];
        var requierePassword = false;
        var validarUrl = null;
        var datosExtra = null;
        var alCancelar = null;
        var resolverPromesa = null;
        var usuarioMarcado = null;
        var countdownInterval = null;

        // Mismo criterio de normalizacion (mayusculas + sacar acentos via NFD)
        // que ya usa ventas-expendios-pos.js (normalizeText), pero con \p{Diacritic}
        // (Unicode property escape, ES2018) en vez del rango ̀-ͯ -- mismo
        // resultado, sin tener que escribir el rango de caracteres combinados en el
        // codigo fuente.
        function normalizar(texto) {
            return (texto || '')
                .toString()
                .toUpperCase()
                .normalize('NFD')
                .replace(/\p{Diacritic}/gu, '');
        }

        function renderLista(filtro) {
            var $lista = $('#listaSeleccionUsuario');
            $lista.empty();

            var filtroNorm = normalizar(filtro);
            var coincidencias = usuariosActuales.filter(function (u) {
                return !filtroNorm || normalizar(u.nombre).indexOf(filtroNorm) >= 0;
            });

            coincidencias.forEach(function (u, index) {
                var $num = $('<span class="seleccion-usuario-num d-none d-md-inline-block"></span>')
                    .text((index < 9) ? String(index + 1) : '–');
                var $nombre = $('<span></span>').text(u.nombre);

                var $item = $('<button type="button" class="list-group-item list-group-item-action seleccion-usuario-item d-flex align-items-center"></button>')
                    .attr('data-id', u.id)
                    .attr('data-nombre', u.nombre)
                    .append($num)
                    .append($nombre);

                if (index === 0) $item.addClass('is-selected');
                $lista.append($item);
            });
        }

        function marcarUsuario($item) {
            if (!$item || !$item.length) return;

            usuarioMarcado = { id: parseInt($item.attr('data-id'), 10), nombre: $item.attr('data-nombre') };
            $('#listaSeleccionUsuario .seleccion-usuario-item').removeClass('is-selected');
            $item.addClass('is-selected');
            $('#txtSeleccionUsuario').val(usuarioMarcado.nombre);
        }

        function mostrarError(msg) {
            $('#seleccionUsuarioError').removeClass('d-none').text(msg);
        }

        function limpiarError() {
            $('#seleccionUsuarioError').addClass('d-none').text('');
        }

        function mostrarBloqueado(segundos) {
            $('#seleccionUsuarioFormulario').addClass('d-none');
            $('#seleccionUsuarioBloqueado').removeClass('d-none');
            iniciarCountdown(segundos);
        }

        function iniciarCountdown(segundos) {
            clearInterval(countdownInterval);
            var restante = Math.max(0, parseInt(segundos, 10) || 0);

            function tick() {
                var m = Math.floor(restante / 60);
                var s = restante % 60;
                $('#seleccionUsuarioCountdown').text(m + ':' + (s < 10 ? '0' : '') + s);

                if (restante <= 0) {
                    clearInterval(countdownInterval);
                    $('#seleccionUsuarioBloqueado').addClass('d-none');
                    $('#seleccionUsuarioFormulario').removeClass('d-none');
                    limpiarError();
                    return;
                }

                restante--;
            }

            tick();
            countdownInterval = setInterval(tick, 1000);
        }

        function confirmar() {
            limpiarError();

            if (!usuarioMarcado) {
                var $primera = $('#listaSeleccionUsuario .seleccion-usuario-item.is-selected').first();
                if ($primera.length) marcarUsuario($primera);
            }

            if (!usuarioMarcado) {
                mostrarError('Seleccioná un usuario.');
                return;
            }

            if (!requierePassword) {
                resolver({ id: usuarioMarcado.id, nombre: usuarioMarcado.nombre });
                return;
            }

            var clave = $('#passSeleccionUsuario').val() || '';
            if (!clave) {
                mostrarError('Ingresá la contraseña.');
                $('#passSeleccionUsuario').trigger('focus');
                return;
            }

            $('#btnConfirmarSeleccionUsuario').prop('disabled', true);

            $.ajax({
                url: validarUrl,
                type: 'POST',
                // datosExtra: parametros adicionales que necesite el endpoint (ej. idCorte en "Ver fórmula").
                data: $.extend({}, datosExtra, {
                    idUsuario: usuarioMarcado.id,
                    clave: clave,
                    __RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val()
                }),
                success: function (resp) {
                    $('#btnConfirmarSeleccionUsuario').prop('disabled', false);

                    if (resp && resp.ok) {
                        // respuesta: el JSON completo, para quien necesite mas que el id y el nombre.
                        resolver({ id: usuarioMarcado.id, nombre: resp.nombre || usuarioMarcado.nombre, respuesta: resp });
                        return;
                    }

                    if (resp && resp.bloqueado) {
                        mostrarBloqueado(resp.segundosRestantes || 0);
                        return;
                    }

                    mostrarError((resp && resp.msg) || 'Usuario o contraseña incorrectos.');
                    $('#passSeleccionUsuario').val('').trigger('focus');
                },
                error: function () {
                    $('#btnConfirmarSeleccionUsuario').prop('disabled', false);
                    mostrarError('No se pudo validar la autorización.');
                }
            });
        }

        // Se llama solo con la elección confirmada (sin clave, o con la clave ya validada por el servidor):
        // recién ahí cuenta como "último usuario elegido" en esta PC.
        function resolver(usuario) {
            guardarReciente(usuario && usuario.id);
            $('#modalSeleccionUsuario').data('resuelto', true);

            var cb = resolverPromesa;
            resolverPromesa = null;
            $('#modalSeleccionUsuario').modal('hide');

            if (typeof cb === 'function') cb(usuario);
        }

        function reset() {
            usuarioMarcado = null;
            clearInterval(countdownInterval);
            $('#txtSeleccionUsuario').val('');
            $('#passSeleccionUsuario').val('');
            $('#listaSeleccionUsuario').empty();
            $('#btnConfirmarSeleccionUsuario').prop('disabled', false);
            limpiarError();
            $('#seleccionUsuarioFormulario').removeClass('d-none');
            $('#seleccionUsuarioBloqueado').addClass('d-none');
            $('#seleccionUsuarioPasswordWrap').addClass('d-none');
        }

        // Recuadro «Vas a vender en X» (2026-12-30): solo si quien abre el modal pasa opciones.sucursal {nombre, haySucursales, claseColor}. El enlace «No es esta»
        // sale igual que «Ir a Inicio» y aparece en los mismos casos, si ademas hay otra sucursal para elegir.
        function mostrarSucursal(sucursal, mostrarIrInicio, urlInicio) {
            var hay = !!(sucursal && sucursal.nombre);
            $('#seleccionUsuarioSucursal').toggleClass('d-none', !hay);
            $('#seleccionUsuarioSucursalNombre').text(hay ? sucursal.nombre : '')
                .attr('class', hay && sucursal.claseColor ? 'sucursal-etiqueta ' + sucursal.claseColor : '');
            $('#lnkOtraSucursalSeleccionUsuario')
                .toggleClass('d-none', !(hay && sucursal.haySucursales && mostrarIrInicio))
                .attr('href', urlInicio || '#');
        }

        function abrir(opciones) {
            opciones = opciones || {};
            // Últimos elegidos en esta PC arriba (ver ordenarPorRecientes); el filtro por texto respeta este orden.
            usuariosActuales = ordenarPorRecientes(Array.isArray(opciones.usuarios) ? opciones.usuarios : []);
            requierePassword = !!opciones.requierePassword;
            validarUrl = opciones.validarUrl || null;
            datosExtra = opciones.datosExtra || null;
            // alCancelar (opcional): se invoca si el modal se cierra sin resolver (Cancelar/backdrop/Esc).
            // La promesa de abrir() NO se resuelve en ese caso (ver hidden.bs.modal), por eso existe.
            alCancelar = typeof opciones.alCancelar === 'function' ? opciones.alCancelar : null;

            // opciones.obligatorio (2026-09-10, reporte real: "en ventas al dar acceso, no se
            // termina al cliquear afuera"): cuando la autorizacion es obligatoria para poder
            // seguir (ej. Ventas/PuntosExpendio POS al entrar sin operador resuelto), un click
            // en el backdrop cerraba el modal SIN resolver -- el llamador interpreta eso como
            // cancelado y redirige a Home, perdiendo lo que el usuario ya habia tipeado. Con
            // backdrop:'static' + keyboard:false, clickear afuera o Escape ya no cierran el
            // modal. Desde 2026-11-21 tampoco hay X ni "Cancelar" en este modo (ver salidasDelModal): solo "Confirmar" lo cierra.
            // Comportamiento sin cambios para los usos NO obligatorios (Cambiar operario, Cierre de Caja, etc.).
            var obligatorio = !!opciones.obligatorio;

            // Sin X ni «Cancelar» si es obligatorio (opciones.urlInicio: destino del enlace «Ir a Inicio» en pestana normal). Se recalcula en cada
            // apertura: el mismo modal se reusa en la pagina (ej. «Cambiar operario», que no es obligatorio).
            var salidas = salidasDelModal(obligatorio, opciones.urlInicio, !!(window.AppInstalada && window.AppInstalada.activa));
            $('#btnCerrarSeleccionUsuario').toggleClass('d-none', !salidas.mostrarCerrar);
            $('#btnCancelarSeleccionUsuario').toggleClass('d-none', !salidas.mostrarCancelar);
            $('#lnkIrInicioSeleccionUsuario').toggleClass('d-none', !salidas.mostrarIrInicio).attr('href', opciones.urlInicio || '#');
            mostrarSucursal(opciones.sucursal, salidas.mostrarIrInicio, opciones.urlInicio);

            reset();
            $('#seleccionUsuarioTitulo').text(opciones.titulo || 'Seleccionar usuario');
            // opciones.aviso (opcional, 2026-11-03): texto fijo arriba del selector, por ejemplo "ZZ no tiene permiso para
            // modificar ventas" cuando se pide la autorizacion de otro usuario. Los demas usos no lo mandan.
            if (opciones.aviso) mostrarError(opciones.aviso);
            $('#seleccionUsuarioPasswordWrap').toggleClass('d-none', !requierePassword);
            renderLista('');

            return new Promise(function (resolve) {
                resolverPromesa = resolve;
                $('#modalSeleccionUsuario').data('resuelto', false).modal({
                    backdrop: obligatorio ? 'static' : true,
                    keyboard: !obligatorio,
                    show: true
                });
            });
        }

        function navegarLista(direccion) {
            var $items = $('#listaSeleccionUsuario .seleccion-usuario-item');
            if (!$items.length) return;

            var $actual = $items.filter('.is-selected').first();
            var $destino = direccion === 'down'
                ? ($actual.length ? $actual.next('.seleccion-usuario-item') : $items.first())
                : $actual.prev('.seleccion-usuario-item');

            if ($destino.length) {
                $items.removeClass('is-selected');
                $destino.addClass('is-selected');
                $destino[0].scrollIntoView({ block: 'nearest' });
            }
        }

        function bindEvents() {
            $(document)
                .off('shown.bs.modal.seleccionUsuario', '#modalSeleccionUsuario')
                .on('shown.bs.modal.seleccionUsuario', '#modalSeleccionUsuario', function () {
                    // Pedido real (2026-09-15): el usuario siempre tiene que arrancar vacio.
                    // reset() ya limpia los 2 campos al abrir, pero Chrome/Edge autocompletan
                    // usuario/contraseña igual (ignoran autocomplete="off") a veces recien
                    // cuando el campo termina de quedar visible -- despues de que reset() ya
                    // corrio. Se vuelve a limpiar aca, tras terminar la transicion del modal,
                    // para pisar un autocompletado tardio del navegador.
                    $('#txtSeleccionUsuario').val('');
                    $('#passSeleccionUsuario').val('');
                    $('#txtSeleccionUsuario').trigger('focus');
                })
                .off('hidden.bs.modal.seleccionUsuario', '#modalSeleccionUsuario')
                .on('hidden.bs.modal.seleccionUsuario', '#modalSeleccionUsuario', function () {
                    // Si se cerro sin resolver (Cancelar/backdrop/Esc) no queda ninguna
                    // promesa pendiente colgada -- se limpia sin invocar el callback.
                    // resolver() ya dejo resolverPromesa en null: si sigue seteada, fue una cancelacion.
                    var cancelado = resolverPromesa !== null;
                    var cbCancelar = alCancelar;
                    resolverPromesa = null;
                    alCancelar = null;
                    reset();
                    if (cancelado && cbCancelar) cbCancelar();
                })
                .off('input.seleccionUsuario', '#txtSeleccionUsuario')
                .on('input.seleccionUsuario', '#txtSeleccionUsuario', function () {
                    usuarioMarcado = null;
                    renderLista($(this).val());
                })
                .off('focus.seleccionUsuario click.seleccionUsuario', '#txtSeleccionUsuario')
                .on('focus.seleccionUsuario click.seleccionUsuario', '#txtSeleccionUsuario', function () {
                    if (!$(this).val()) renderLista('');
                })
                .off('click.seleccionUsuario', '.seleccion-usuario-item')
                .on('click.seleccionUsuario', '.seleccion-usuario-item', function () {
                    marcarUsuario($(this));
                    if (requierePassword) $('#passSeleccionUsuario').trigger('focus');
                })
                .off('dblclick.seleccionUsuario', '.seleccion-usuario-item')
                .on('dblclick.seleccionUsuario', '.seleccion-usuario-item', function () {
                    // Doble clic selecciona y confirma en un solo gesto -- solo tiene sentido
                    // sin password (con password igual hace falta tipearla, confirmar() lo
                    // maneja solo: si requierePassword, no resuelve y enfoca el campo de clave).
                    marcarUsuario($(this));
                    confirmar();
                })
                .off('keydown.seleccionUsuario', '#txtSeleccionUsuario')
                .on('keydown.seleccionUsuario', '#txtSeleccionUsuario', function (e) {
                    if (e.altKey) {
                        var digit = altDigitFromEvent(e);
                        if (digit != null) {
                            e.preventDefault();
                            armarSupresionCaracterAlt();
                            var $destino = $('#listaSeleccionUsuario .seleccion-usuario-item').eq(digit - 1);
                            if ($destino.length) {
                                marcarUsuario($destino);
                                if (requierePassword) {
                                    $('#passSeleccionUsuario').trigger('focus');
                                } else {
                                    confirmar();
                                }
                            }
                            return;
                        }
                    }

                    if (e.key === 'ArrowDown') { e.preventDefault(); navegarLista('down'); return; }
                    if (e.key === 'ArrowUp') { e.preventDefault(); navegarLista('up'); return; }

                    if (e.key === 'Enter') {
                        e.preventDefault();
                        var $marcar = $('#listaSeleccionUsuario .seleccion-usuario-item.is-selected').first();
                        if ($marcar.length) marcarUsuario($marcar);

                        if (requierePassword) {
                            $('#passSeleccionUsuario').trigger('focus');
                        } else {
                            confirmar();
                        }
                    }
                })
                .off('keydown.seleccionUsuario', '#passSeleccionUsuario')
                .on('keydown.seleccionUsuario', '#passSeleccionUsuario', function (e) {
                    if (e.key === 'Enter') {
                        e.preventDefault();
                        confirmar();
                    }
                })
                // Pedido real (2026-09-15): si a pesar de todo el navegador dejo algo
                // autocompletado en la contraseña (respaldo del fix de arriba, no siempre
                // alcanza a ganarle a la autocompletacion del navegador), seleccionar todo el
                // texto al entrar al campo -- que escribir directamente lo reemplace en vez de
                // insertarse en el medio de lo autocompletado.
                .off('focus.seleccionUsuario', '#passSeleccionUsuario')
                .on('focus.seleccionUsuario', '#passSeleccionUsuario', function () {
                    this.select();
                })
                // «Ir a Inicio» y «No es esta» (2026-12-30): cierran la ventana del POS y muestran la principal. Con Ctrl / Mayus / rueda, o si la
                // pagina no cargo pos-ventana-unica.js, queda el enlace comun.
                .off('click.seleccionUsuario', '#lnkIrInicioSeleccionUsuario, #lnkOtraSucursalSeleccionUsuario')
                .on('click.seleccionUsuario', '#lnkIrInicioSeleccionUsuario, #lnkOtraSucursalSeleccionUsuario', function (e) {
                    var unica = window.POSVentanaUnica;
                    if (!unica || typeof unica.salirAInicio !== 'function' || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) return;
                    e.preventDefault();
                    unica.salirAInicio(this.href);
                })
                .off('click.seleccionUsuario', '#btnConfirmarSeleccionUsuario')
                .on('click.seleccionUsuario', '#btnConfirmarSeleccionUsuario', confirmar);
        }

        bindEvents();

        return { abrir: abrir };
    }

    window.SeleccionUsuario = createSeleccionUsuario();
    window.SeleccionUsuario.salidasDelModal = salidasDelModal;
})(window, window.jQuery);
