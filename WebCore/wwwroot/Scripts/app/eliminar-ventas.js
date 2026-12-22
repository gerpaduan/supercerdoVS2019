// Eliminar ventas cargadas por error o de prueba (2026-12-10), solo administradores. Dos caminos:
//   - una venta: boton .js-eliminar-venta del detalle -> ventana con resumen, lineas, motivo y contraseña.
//   - varias (Ventas > Seleccionar): advertencia (cuantas, total, cuales quedan afuera) -> motivo y contraseña una vez.
// El servidor (VentasController.Eliminar.cs) decide que se puede y revalida la contraseña; si toca una caja ya cerrada pide
// confirmar (CajaCerradaConfirm, del layout). Config: data-config de #eliminarVentasConfig (Views/Ventas/_EliminarVentas.cshtml).
// Depende de: jQuery, Bootstrap (modal) y SweetAlert2. Aparte de eliminar-registro.js, que es de un solo registro.
// Ver docs/DECISIONS.md "Eliminar ventas".
function iniciarEliminarVentas(window, document, $) {
    'use strict';

    if (!$ || window.__eliminarVentasInit) return;
    window.__eliminarVentasInit = true;

    var MOTIVO_MIN = 10;
    var DETALLE_MAX = 250;
    var OTRO = '__otro';

    var nodoConfig = document.getElementById('eliminarVentasConfig');
    if (!nodoConfig) return;
    var cfg;
    try {
        cfg = JSON.parse(nodoConfig.getAttribute('data-config') || '');
    } catch (error) {
        console.error('eliminar-ventas: configuracion invalida', error);
        return;
    }

    var enviando = false;
    var timerBloqueo = null;
    // Pedido en curso del modal: ids que se van a eliminar, adonde volver y si es un lote (dos pasos).
    var pedido = null;

    // Todo texto que viene del servidor se inserta escapado (no se confia en el contenido).
    function escapar(texto) {
        return $('<div>').text(texto == null ? '' : String(texto)).html();
    }

    function pesos(importe) {
        return '$ ' + (importe || 0).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function token() {
        return $('#eliminarVentasToken input[name="__RequestVerificationToken"]').val() || '';
    }

    // ===== Ventana de confirmacion =====

    function htmlMotivoYClave() {
        var opciones = '<option value="">Elegí el motivo…</option>' + cfg.motivos.map(function (m) {
            return '<option value="' + escapar(m) + '">' + escapar(m) + '</option>';
        }).join('') + '<option value="' + OTRO + '">Otro (escribirlo)</option>';

        return '<div class="form-row">'
            + '<div class="col-md-6 mb-2"><label class="mb-1 ev-label" for="evMotivo">Motivo (obligatorio)</label>'
            + '<select id="evMotivo" class="form-control form-control-sm">' + opciones + '</select></div>'
            + '<div class="col-md-6 mb-2"><label class="mb-1 ev-label" for="evDetalle" id="evDetalleEtiqueta">Detalle (opcional)</label>'
            + '<input id="evDetalle" type="text" class="form-control form-control-sm" maxlength="' + DETALLE_MAX + '" autocomplete="off"></div>'
            + '</div>'
            + '<div class="border rounded p-2 bg-light"><div class="small mb-1"><i class="fas fa-lock mr-1"></i>Para eliminar volvé a poner tu contraseña.</div>'
            + '<div class="form-row"><div class="col-md-6 mb-1"><label class="mb-1 ev-label" for="evUsuario">Usuario</label>'
            + '<input id="evUsuario" class="form-control form-control-sm" readonly value="' + escapar(cfg.nombreUsuario) + '"></div>'
            + '<div class="col-md-6 mb-1"><label class="mb-1 ev-label" for="evClave">Contraseña</label>'
            + '<input id="evClave" type="password" class="form-control form-control-sm" autocomplete="off" data-lpignore="true"></div></div></div>';
    }

    // Motivo tal como se guarda ("Motivo" o "Motivo: detalle"); '' mientras falte algo.
    function motivoElegido() {
        var elegido = $('#evMotivo').val() || '';
        var detalle = ($('#evDetalle').val() || '').trim();
        if (!elegido) return '';
        if (elegido === OTRO) return detalle.length >= MOTIVO_MIN ? detalle : '';
        return detalle ? elegido + ': ' + detalle : elegido;
    }

    function tablaLineas(lineas) {
        if (!lineas || !lineas.length) return '';
        return '<div class="ev-caja border rounded mb-2"><table class="table table-sm table-striped mb-0"><thead><tr><th>Cód.</th><th>Producto</th>'
            + '<th class="text-right">Kg</th><th class="text-right">Precio</th></tr></thead><tbody>'
            + lineas.map(function (l) {
                return '<tr><td>' + escapar(l.codigo) + '</td><td>' + escapar(l.producto) + '</td><td class="text-right">'
                    + escapar(l.cantKg) + '</td><td class="text-right">' + escapar(l.precioKg) + '</td></tr>';
            }).join('') + '</tbody></table></div>';
    }

    function cierreDeAdvertencia(cantidad) {
        return '<div class="small mb-2"><i class="fas fa-exclamation-triangle text-danger mr-1"></i>'
            + (cantidad === 1 ? 'La venta se borra' : 'Las ventas se borran')
            + '. Queda constancia de quién lo hizo, cuándo, el motivo y todo su contenido en <b>Registros eliminados</b>. No se puede deshacer.</div>';
    }

    function cuerpoUnaVenta(v) {
        var filas = [['Fecha', v.fecha], ['Forma de pago', v.tipo], ['Cliente', v.persona], ['Sucursal', v.sucursal], ['Importe', v.importeTexto]];
        return '<table class="table table-sm table-borderless mb-2 ev-resumen"><tbody>' + filas.map(function (f) {
            return '<tr><td class="text-muted pr-3" style="width:35%">' + escapar(f[0]) + '</td><td><b>' + escapar(f[1]) + '</b></td></tr>';
        }).join('') + '</tbody></table>'
            + tablaLineas(v.lineas)
            + '<ul class="small pl-3 mb-2">' + (v.avisos || []).map(function (a) { return '<li>' + escapar(a) + '</li>'; }).join('') + '</ul>'
            + cierreDeAdvertencia(1);
    }

    // Paso 1 del lote: que se va a eliminar, por cuanto, y que queda afuera con su motivo.
    function cuerpoAdvertencia(eliminables, afuera) {
        var total = eliminables.reduce(function (suma, v) { return suma + v.importe; }, 0);
        var html = '';
        if (eliminables.length) {
            html += '<div class="alert alert-danger py-2 mb-2">Vas a eliminar <b>' + eliminables.length + (eliminables.length === 1 ? ' venta' : ' ventas')
                + '</b> por <b>' + pesos(total) + '</b>.</div>'
                + '<div class="ev-caja border rounded mb-2"><table class="table table-sm table-striped mb-0"><thead><tr><th>Venta</th><th>Fecha</th>'
                + '<th>Forma de pago</th><th>Cliente</th><th class="text-right">Importe</th></tr></thead><tbody>'
                + eliminables.map(function (v) {
                    return '<tr><td>#' + escapar(v.idRegistro) + '</td><td>' + escapar(v.fecha) + '</td><td>' + escapar(v.tipo) + '</td><td>'
                        + escapar(v.persona) + '</td><td class="text-right text-nowrap">' + escapar(v.importeTexto) + '</td></tr>';
                }).join('') + '</tbody></table></div>';
        }
        if (afuera.length) {
            html += '<div class="alert alert-warning py-2 small mb-2"><b>No se van a eliminar (' + afuera.length + '):</b><ul class="mb-0 pl-3">'
                + afuera.map(function (v) {
                    return '<li>Venta #' + escapar(v.idRegistro) + (v.importeTexto ? ' (' + escapar(v.importeTexto) + ')' : '') + ': '
                        + escapar(v.bloqueos.join(' ')) + '</li>';
                }).join('') + '</ul></div>';
        }
        if (eliminables.length) html += cierreDeAdvertencia(eliminables.length);
        return html;
    }

    function textoBotonEliminar() {
        return '<i class="fas fa-trash-alt mr-1"></i>' + (pedido.esLote
            ? 'Eliminar ' + pedido.ids.length + (pedido.ids.length === 1 ? ' venta' : ' ventas') + ' definitivamente'
            : 'Eliminar definitivamente');
    }

    function armarModal(titulo, paso1, paso2) {
        $('#modalEliminarVentas').remove();
        var dosPasos = paso2 !== null;

        var html = '<div class="modal fade" id="modalEliminarVentas" tabindex="-1" role="dialog" aria-modal="true"'
            + ' data-backdrop="static" data-keyboard="false" data-bs-backdrop="static" data-bs-keyboard="false">'
            + '<div class="modal-dialog modal-lg modal-dialog-scrollable" role="document"><div class="modal-content">'
            + '<div class="modal-header py-2 bg-danger text-white"><h6 class="modal-title mb-0">' + escapar(titulo) + '</h6></div>'
            + '<div class="modal-body py-2">'
            + '<div id="evPaso1">' + paso1 + '</div>'
            + (dosPasos ? '<div id="evPaso2" class="d-none">' + paso2 + '</div>' : '')
            + '<div id="evError" class="alert alert-danger py-2 small d-none mt-2 mb-0"></div>'
            + '</div>'
            + '<div class="modal-footer py-2">'
            + '<button type="button" class="btn btn-outline-secondary btn-sm" id="evCancelar">Cancelar</button>'
            + (dosPasos ? '<button type="button" class="btn btn-outline-secondary btn-sm d-none" id="evVolver">Volver</button>'
                + '<button type="button" class="btn btn-danger btn-sm" id="evContinuar">Continuar</button>' : '')
            + '<button type="button" class="btn btn-danger btn-sm' + (dosPasos ? ' d-none' : '') + '" id="evConfirmar" disabled></button>'
            + '</div></div></div></div>';

        $('body').append(html);
        var $m = $('#modalEliminarVentas');
        $('#evConfirmar').html(textoBotonEliminar());

        $m.on('input change keyup', '#evMotivo, #evDetalle, #evClave', actualizarEstado);
        $m.on('change', '#evMotivo', function () {
            $('#evDetalleEtiqueta').text($(this).val() === OTRO ? 'Escribí el motivo (mínimo ' + MOTIVO_MIN + ' caracteres)' : 'Detalle (opcional)');
        });
        $m.on('click', '#evCancelar', function () { if (!enviando) $m.modal('hide'); });
        $m.on('click', '#evContinuar', function () { mostrarPaso(2); });
        $m.on('click', '#evVolver', function () { if (!enviando) mostrarPaso(1); });
        $m.on('click', '#evConfirmar', function () { enviar(false); });
        $m.on('keydown', '#evClave', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                if (!$('#evConfirmar').prop('disabled')) enviar(false);
            }
        });
        $m.on('hidden.bs.modal', function () {
            // La clave nunca se conserva.
            $('#evClave').val('');
            window.clearInterval(timerBloqueo);
            timerBloqueo = null;
            $m.remove();
        });
        $m.modal('show');
        return $m;
    }

    function mostrarPaso(paso) {
        $('#evError').addClass('d-none');
        $('#evPaso1').toggleClass('d-none', paso !== 1);
        $('#evPaso2').toggleClass('d-none', paso !== 2);
        $('#evContinuar').toggleClass('d-none', paso !== 1);
        $('#evVolver').toggleClass('d-none', paso !== 2);
        $('#evConfirmar').toggleClass('d-none', paso !== 2);
        actualizarEstado();
    }

    function actualizarEstado() {
        var listo = !enviando && !timerBloqueo && !!motivoElegido() && ($('#evClave').val() || '').length > 0;
        $('#evConfirmar').prop('disabled', !listo);
    }

    function mostrarError(texto) {
        $('#evError').removeClass('d-none').text(texto);
    }

    // Cuenta regresiva cuando la sesion quedo bloqueada por intentos fallidos.
    function mostrarBloqueo(segundos) {
        window.clearInterval(timerBloqueo);
        var restante = segundos;
        function pintar() {
            if (restante <= 0) {
                window.clearInterval(timerBloqueo);
                timerBloqueo = null;
                $('#evError').addClass('d-none');
                actualizarEstado();
                return;
            }
            mostrarError('Demasiados intentos. Esperá ' + restante + ' segundos para volver a intentar.');
            restante--;
        }
        timerBloqueo = window.setInterval(pintar, 1000);
        pintar();
        $('#evConfirmar').prop('disabled', true);
    }

    // Solo rutas propias del sitio (nada de "//otro-host").
    function esRutaLocal(url) {
        return typeof url === 'string' && url.charAt(0) === '/' && url.charAt(1) !== '/' && url.charAt(1) !== '\\';
    }

    function terminar(resp) {
        var noEliminadas = resp.noEliminadas || [];
        var cantidad = (resp.eliminadas || []).length;
        $('#modalEliminarVentas').modal('hide');
        window.Swal.fire({
            icon: noEliminadas.length ? 'warning' : 'success',
            title: cantidad === 1 ? 'Venta eliminada' : cantidad + ' ventas eliminadas',
            html: noEliminadas.length
                ? '<div class="text-left small">No se eliminaron:<ul class="pl-3 mb-0">' + noEliminadas.map(function (n) {
                    return '<li>Venta #' + escapar(n.id) + ': ' + escapar(n.motivo) + '</li>';
                }).join('') + '</ul></div>'
                : '',
            timer: noEliminadas.length ? undefined : 1500,
            showConfirmButton: noEliminadas.length > 0
        }).then(function () {
            if (esRutaLocal(pedido.volver)) window.location.assign(pedido.volver);
            else window.location.reload();
        });
    }

    function enviar(confirmarCajaCerrada) {
        if (enviando) return;
        enviando = true;
        $('#evError').addClass('d-none');
        $('#evConfirmar').prop('disabled', true).html('<span class="spinner-border spinner-border-sm mr-1"></span>Eliminando…');

        $.ajax({
            url: cfg.urlEliminar,
            type: 'POST',
            traditional: true,
            data: {
                ids: pedido.ids,
                motivo: motivoElegido(),
                idUsuarioAutoriza: cfg.idUsuario,
                clave: $('#evClave').val(),
                confirmarCajaCerrada: !!confirmarCajaCerrada
            },
            headers: { RequestVerificationToken: token() }
        }).done(function (resp) {
            enviando = false;
            $('#evConfirmar').html(textoBotonEliminar());

            if (window.CajaCerradaConfirm && window.CajaCerradaConfirm.manejar(resp, function () { enviar(true); }, { textoConfirmar: 'Eliminar igual' })) {
                actualizarEstado();
                return;
            }
            if (resp && resp.bloqueado) {
                $('#evClave').val('');
                mostrarBloqueo(resp.segundosRestantes || 300);
                return;
            }
            if (!resp || !resp.ok) {
                $('#evClave').val('').trigger('focus');
                var detalle = ((resp && resp.noEliminadas) || []).map(function (n) { return ' Venta #' + n.id + ': ' + n.motivo; }).join('');
                mostrarError(((resp && resp.mensaje) || 'No se pudo eliminar.') + detalle);
                actualizarEstado();
                return;
            }

            $('#evClave').val('');
            terminar(resp);
        }).fail(function () {
            enviando = false;
            $('#evConfirmar').html(textoBotonEliminar());
            mostrarError('Error de conexión. Verificá en el listado que no se hayan eliminado antes de reintentar.');
            actualizarEstado();
        });
    }

    function noSePuede(texto, titulo) {
        window.Swal.fire({ icon: 'info', title: titulo || 'No se puede eliminar', text: texto });
    }

    // esLote: viene de la seleccion del listado (dos pasos), aunque sea una sola.
    function abrir(ids, esLote, volver) {
        $.ajax({ url: cfg.urlPrevisualizar, type: 'GET', dataType: 'json', traditional: true, data: { ids: ids } }).done(function (resp) {
            if (!resp || !resp.ok) {
                noSePuede((resp && resp.mensaje) || 'No se pudo leer la venta.');
                return;
            }
            var eliminables = resp.ventas.filter(function (v) { return !v.bloqueos.length; });
            var afuera = resp.ventas.filter(function (v) { return v.bloqueos.length; });
            pedido = { ids: eliminables.map(function (v) { return v.idRegistro; }), esLote: esLote, volver: volver || '' };

            if (!esLote) {
                if (!eliminables.length) {
                    noSePuede(afuera[0].bloqueos.join(' '), 'No se puede eliminar la venta #' + afuera[0].idRegistro);
                    return;
                }
                armarModal('Eliminar venta #' + eliminables[0].idRegistro, cuerpoUnaVenta(eliminables[0]) + htmlMotivoYClave(), null);
                return;
            }

            armarModal('Eliminar ventas', cuerpoAdvertencia(eliminables, afuera), htmlMotivoYClave());
            $('#evContinuar').prop('disabled', !eliminables.length);
        }).fail(function () {
            noSePuede('Error de conexión.');
        });
    }

    $(document).on('click', '.js-eliminar-venta', function (e) {
        e.preventDefault();
        abrir([$(this).data('id')], false, $(this).attr('data-volver'));
    });

    // ===== Seleccion de varias ventas (Ventas/Index) =====

    function iniciarSeleccion() {
        var boton = document.getElementById('btnSeleccionarVentas');
        var lista = document.getElementById('listaVentas');
        var barra = document.getElementById('evBarra');
        if (!boton || !lista || !barra) return;

        var activo = false;
        // Dentro de .app-shell la barra fija podria quedar recortada por el contenedor: va colgada del body.
        document.body.appendChild(barra);

        function tarjetas() {
            return Array.prototype.slice.call(lista.querySelectorAll('.venta-item[data-venta-id]'));
        }

        // Solo cuentan las que se ven: una oculta por los filtros no se elimina sin que se la vea.
        function visibles() {
            return tarjetas().filter(function (item) { return item.style.display !== 'none'; });
        }

        function seleccionadas() {
            return visibles().filter(function (item) { return item.classList.contains('venta-seleccionada'); });
        }

        function marcar(item, valor) {
            item.classList.toggle('venta-seleccionada', valor);
            item.setAttribute('aria-pressed', valor ? 'true' : 'false');
            var icono = item.querySelector('.venta-check i');
            if (icono) icono.className = valor ? 'fas fa-check-square' : 'far fa-square';
        }

        function pintarBarra() {
            var elegidas = seleccionadas();
            var total = elegidas.reduce(function (suma, item) {
                var importe = item.querySelector('.venta-total .importe');
                return suma + (importe ? parseFloat(importe.getAttribute('data-valor')) || 0 : 0);
            }, 0);
            barra.querySelector('.ev-barra-texto').textContent = elegidas.length
                ? elegidas.length + (elegidas.length === 1 ? ' seleccionada' : ' seleccionadas') + ' · ' + pesos(total)
                : 'Tocá las ventas a eliminar';
            barra.querySelector('#evBarraEliminar').disabled = elegidas.length === 0;
        }

        function activar(valor) {
            activo = valor;
            lista.classList.toggle('modo-seleccion', valor);
            barra.hidden = !valor;
            document.body.classList.toggle('ev-con-barra', valor);
            boton.classList.toggle('active', valor);
            tarjetas().forEach(function (item) {
                marcar(item, false);
                if (!valor) item.removeAttribute('aria-pressed');
            });
            pintarBarra();
        }

        function avisarTope() {
            window.Swal.fire({ icon: 'info', title: 'Hasta ' + cfg.maximo + ' ventas por tanda', timer: 2000, showConfirmButton: false });
        }

        function alternar(item) {
            var valor = !item.classList.contains('venta-seleccionada');
            if (valor && seleccionadas().length >= cfg.maximo) {
                avisarTope();
                return;
            }
            marcar(item, valor);
            pintarBarra();
        }

        // En modo seleccion, tocar una tarjeta la marca en vez de desplegarla: se intercepta en la fase de captura, antes del
        // manejador de _VentasExpandible.cshtml.
        function interceptar(evento) {
            if (!activo || !(evento.target instanceof Element)) return;
            if (evento.type === 'keydown' && evento.key !== 'Enter' && evento.key !== ' ') return;
            var item = evento.target.closest('#listaVentas .venta-item[data-venta-id]');
            if (!item) return;
            evento.preventDefault();
            evento.stopPropagation();
            alternar(item);
        }

        document.addEventListener('click', interceptar, true);
        document.addEventListener('keydown', interceptar, true);

        boton.addEventListener('click', function () { activar(!activo); });
        barra.querySelector('#evBarraCancelar').addEventListener('click', function () { activar(false); });
        barra.querySelector('#evBarraTodas').addEventListener('click', function () {
            var candidatas = visibles();
            tarjetas().forEach(function (item) { marcar(item, false); });
            candidatas.slice(0, cfg.maximo).forEach(function (item) { marcar(item, true); });
            pintarBarra();
            if (candidatas.length > cfg.maximo) avisarTope();
        });
        barra.querySelector('#evBarraEliminar').addEventListener('click', function () {
            var ids = seleccionadas().map(function (item) { return item.getAttribute('data-venta-id'); });
            if (ids.length) abrir(ids, true, '');
        });

        // Los filtros en vivo cambian la lista (la vuelven a pedir u ocultan tarjetas con su style): la barra se recalcula.
        new MutationObserver(function () { if (activo) pintarBarra(); })
            .observe(lista, { subtree: true, childList: true, attributes: true, attributeFilter: ['style'] });
    }

    iniciarSeleccion();
}

// La pantalla incluye este script en medio de la pagina, antes de que el layout cargue jQuery: se espera a la carga completa.
if (window.jQuery) {
    iniciarEliminarVentas(window, document, window.jQuery);
} else {
    window.addEventListener('load', function () { if (window.jQuery) iniciarEliminarVentas(window, document, window.jQuery); });
}
