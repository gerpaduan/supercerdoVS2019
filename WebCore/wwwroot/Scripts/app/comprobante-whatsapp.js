// Comprobante por WhatsApp (2026-12-27, ver docs/DECISIONS.md "Comprobante por WhatsApp con link de descarga"). Arma la ventana "Enviar
// por WhatsApp" (telefono, mensaje con el link) y la lista de links enviados. La usan ventas, punto de expendio, cuenta corriente y
// pagos: opciones.origen dice que registro es ("venta" si no se pasa) y opciones.parametros viaja en cada pedido al servidor.
// El mensaje lo manda la persona desde su WhatsApp: aca solo se abre el chat con el texto escrito.
//
// ComprobanteWhatsApp.abrir(id, { origen: 'expendio', parametros: {}, alCerrar: function (seAbrioWhatsApp) {} })
// ComprobanteWhatsApp.mostrarLinks(id, contenedor, opciones)
// Depende de: jQuery, Bootstrap 5, SweetAlert2 y window.ComprobanteWhatsAppConfig (Shared/_EnvioWhatsApp.cshtml).
(function (window, $) {
    'use strict';

    if (!$ || window.ComprobanteWhatsApp) return;

    var ID = 'modalWhatsAppComprobante';
    var AYUDA_TELEFONO = 'Todo seguido o con espacios: es lo mismo.';
    var estado = null;   // { id, opciones, datos, abierto, enviando }

    function token() {
        var input = document.querySelector('#tokenWhatsAppComprobante input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function urls(opciones) {
        return window.ComprobanteWhatsAppConfig[(opciones && opciones.origen) || 'venta'];
    }

    // Lo que viaja en todos los pedidos: el registro, la pestaña del punto de venta y lo propio de cada pantalla.
    function parametros(id, opciones, mas) {
        return $.extend({ id: id, posInstanceId: (window.POSModo && window.POSModo.instanceId) || '' }, opciones && opciones.parametros, mas);
    }

    function publicar(url, datos) {
        return $.ajax({ url: url, type: 'POST', dataType: 'json', data: datos, headers: { RequestVerificationToken: token() } });
    }

    function mensajeError(xhr) {
        return (xhr && xhr.responseJSON && (xhr.responseJSON.msg || xhr.responseJSON.mensaje)) || 'Error de conexión.';
    }

    // Igual que Negocio.TelefonoWhatsApp.Normalizar: 549 + 10 digitos, o "" si falta algo. El servidor lo vuelve a controlar.
    function normalizar(escrito) {
        var n = String(escrito || '').replace(/[^0-9]/g, '').replace(/^00/, '');
        if (n.length > 10 && n.indexOf('54') === 0) n = n.slice(2);
        if (n.length > 10 && n.charAt(0) === '9') n = n.slice(1);
        n = n.replace(/^0/, '');
        if (n.length === 12) {
            var area = n.indexOf('11') === 0 ? 2 : (n.substr(3, 2) === '15' ? 3 : 4);
            if (n.substr(area, 2) === '15') n = n.slice(0, area) + n.slice(area + 2);
        }
        return n.length === 10 && n.charAt(0) !== '0' ? '549' + n : '';
    }

    function legible(numero) {
        return '+54 9 ' + String(numero || '').slice(3);
    }

    var HTML =
        '<div class="modal fade" id="' + ID + '" tabindex="-1" role="dialog" aria-hidden="true" aria-labelledby="cwTitulo" data-bs-backdrop="static">' +
        '<div class="modal-dialog modal-dialog-centered" role="document"><div class="modal-content modal-postventa-compact">' +
        '<div class="modal-header bg-success text-white"><h5 class="modal-title" id="cwTitulo"><i class="fab fa-whatsapp me-2"></i>Enviar por WhatsApp</h5>' +
        '<button type="button" class="btn-close btn-close-white" data-bs-dismiss="modal" aria-label="Cerrar"></button></div>' +
        '<div class="modal-body">' +
        '<div class="mb-2"><strong id="cwComprobante"></strong><span id="cwTotal"></span><div class="text-muted" id="cwCliente"></div></div>' +
        '<div class="alert alert-warning py-2 mb-2 d-none" id="cwSinFactura">Esta venta no tiene factura electrónica: se envía el comprobante común, que no es válido como factura.</div>' +
        '<div class="alert alert-warning py-2 mb-2 d-none" id="cwRedLocal">Entraste al sistema por la dirección de la red del local: el cliente no va a poder abrir este link desde su casa.</div>' +
        '<div class="form-group d-none" id="cwDocumentoGrupo"><label for="cwDocumento">PDF a enviar</label><select class="form-control" id="cwDocumento"></select></div>' +
        '<div class="form-group"><label for="cwTelefono">Celular del cliente, con código de área</label>' +
        '<input type="tel" class="form-control" id="cwTelefono" maxlength="100" placeholder="Ej.: 3415550134" autocomplete="off" aria-describedby="cwNumero">' +
        '<div class="small text-muted mt-1" id="cwNumero"></div></div>' +
        '<div class="form-check mb-2 d-none" id="cwGuardarGrupo"><input class="form-check-input" type="checkbox" id="cwGuardar">' +
        '<label class="form-check-label" for="cwGuardar" id="cwGuardarTexto"></label></div>' +
        '<div class="form-group mb-0"><label for="cwMensaje">Mensaje</label><textarea class="form-control" id="cwMensaje" rows="8" maxlength="1500"></textarea></div>' +
        '<div class="alert alert-danger d-none mb-0 mt-2" id="cwError" role="alert"></div>' +
        '<div class="alert alert-success d-none mb-0 mt-2" id="cwAbierto" role="status"></div>' +
        '<div class="d-none mt-3" id="cwLinks"></div>' +
        '</div><div class="modal-footer"><button type="button" class="btn btn-secondary" id="cwCerrar" data-bs-dismiss="modal">Cancelar</button>' +
        '<button type="button" class="btn btn-success" id="cwAbrir"><i class="fab fa-whatsapp me-1"></i><span>Abrir WhatsApp</span></button></div>' +
        '</div></div></div>';

    function error(texto) {
        $('#cwError').toggleClass('d-none', !texto).text(texto || '');
    }

    function refrescarTelefono() {
        var escrito = $('#cwTelefono').val();
        var numero = normalizar(escrito);
        $('#cwNumero').text(numero ? 'Se abre el chat con ' + legible(numero) : (escrito ? 'Falta el código de área o algún número.' : AYUDA_TELEFONO));
        // Se ofrece guardar solo un numero valido y distinto al de la ficha.
        var ofrecer = estado.datos.puedeGuardarTelefono && numero !== '' && numero !== estado.datos.telefonoWhatsApp;
        $('#cwGuardarGrupo').toggleClass('d-none', !ofrecer);
        if (!ofrecer) $('#cwGuardar').prop('checked', false);
    }

    // conservarTelefono: al cambiar de comprobante no se pierde el numero ya escrito.
    function pintar(datos, conservarTelefono) {
        estado.datos = datos;
        $('#cwComprobante').text(datos.comprobante);
        $('#cwTotal').text(datos.resumen ? ' · ' + datos.resumen : '');
        $('#cwCliente').text(datos.clienteVisible);
        $('#cwSinFactura').toggleClass('d-none', !datos.avisarSinFactura);
        $('#cwRedLocal').toggleClass('d-none', !datos.soloRedLocal);
        $('#cwGuardarTexto').text('Guardar este número en la ficha de ' + datos.cliente);

        var $documento = $('#cwDocumento').empty();
        datos.opciones.forEach(function (o) { $('<option>').val(o.valor).text(o.texto).appendTo($documento); });
        $documento.val(datos.documento);
        $('#cwDocumentoGrupo').toggleClass('d-none', datos.opciones.length === 0);

        if (!conservarTelefono) $('#cwTelefono').val(datos.telefono);
        $('#cwMensaje').val(datos.mensaje);
        marcarAbierto('');
        error('');
        refrescarTelefono();
    }

    function marcarAbierto(numero) {
        $('#cwAbierto').toggleClass('d-none', !numero)
            .text(numero ? 'Se abrió WhatsApp con ' + legible(numero) + '. Fijate de haber tocado enviar.' : '');
        $('#cwCerrar').text(estado.abierto ? 'Listo' : 'Cancelar');
        $('#cwAbrir span').text(numero ? 'Volver a abrir WhatsApp' : 'Abrir WhatsApp');
    }

    function pedirDatos(documento) {
        return $.ajax({ url: urls(estado.opciones).datos, type: 'GET', dataType: 'json', cache: false,
            data: parametros(estado.id, estado.opciones, { documento: documento || '' }) });
    }

    // El detalle de venta ya muestra sus links en la pantalla; los demas registros los muestran al pie de esta ventana.
    function refrescarLinks() {
        var enVentana = estado.opciones.origen && estado.opciones.origen !== 'venta';
        $('#cwLinks').addClass('d-none').empty();
        if (enVentana) mostrarLinks(estado.id, document.getElementById('cwLinks'), estado.opciones);
    }

    function enviar() {
        if (estado.enviando) return;
        error('');

        var numero = normalizar($('#cwTelefono').val());
        var mensaje = $('#cwMensaje').val();
        if (!numero) {
            error('Revisá el número: tiene que llevar el código de área. Ejemplo: 3415550134.');
            $('#cwTelefono').trigger('focus');
            return;
        }
        if (mensaje.indexOf(estado.datos.link) === -1) {
            error('Al mensaje le falta el link de descarga. Volvé a pegarlo: ' + estado.datos.link);
            $('#cwMensaje').trigger('focus');
            return;
        }

        // La pestaña se abre ACA, con el toque del usuario: abierta despues de la respuesta del servidor, el navegador la bloquea.
        var pestana = window.open('', '_blank');
        var actual = estado;
        actual.enviando = true;
        $('#cwAbrir').prop('disabled', true);

        publicar(urls(actual.opciones).crear, parametros(actual.id, actual.opciones, {
            documento: actual.datos.documento,
            sello: actual.datos.sello,
            telefono: $('#cwTelefono').val(),
            guardarTelefono: $('#cwGuardar').prop('checked')
        })).done(function (resp) {
            if (!resp || !resp.ok) {
                if (pestana) pestana.close();
                if (estado === actual) error((resp && resp.msg) || 'No se pudo generar el link.');
                return;
            }

            var chat = 'https://wa.me/' + resp.numero + '?text=' + encodeURIComponent(mensaje);
            if (pestana) {
                pestana.opener = null;
                pestana.location.href = chat;
            }
            if (estado !== actual) return;

            actual.abierto = true;
            marcarAbierto(resp.numero);
            if (!pestana) {
                // Ventanas emergentes bloqueadas: el link ya esta creado, se ofrece para abrirlo con un toque.
                $('#cwAbierto').text('El navegador no dejó abrir la ventana. ')
                    .append($('<a>', { href: chat, target: '_blank', rel: 'noopener', 'class': 'alert-link' }).text('Abrir el chat de WhatsApp'));
            }
            if (resp.telefonoGuardado) {
                actual.datos.telefonoWhatsApp = resp.numero;
                refrescarTelefono();
                $('#cwAbierto').append(document.createTextNode(' El número quedó guardado en la ficha.'));
            }
            refrescarLinks();
        }).fail(function (xhr) {
            if (pestana) pestana.close();
            if (estado === actual) error(mensajeError(xhr));
        }).always(function () {
            actual.enviando = false;
            $('#cwAbrir').prop('disabled', false);
        });
    }

    function crearModal() {
        if (document.getElementById(ID)) return;
        $(document.body).append(HTML);
        $('#cwTelefono').on('input', function () { error(''); refrescarTelefono(); });
        $('#cwAbrir').on('click', enviar);
        $('#cwDocumento').on('change', function () {
            var actual = estado;
            $('#cwAbrir').prop('disabled', true);
            pedirDatos(this.value).done(function (resp) {
                if (estado !== actual) return;
                if (resp && resp.ok) pintar(resp, true); else error((resp && resp.msg) || 'No se pudo preparar el mensaje.');
            }).fail(function (xhr) {
                if (estado === actual) error(mensajeError(xhr));
            }).always(function () { $('#cwAbrir').prop('disabled', false); });
        });
        $('#' + ID).on('shown.bs.modal', function () {
            $('#cwTelefono').trigger('focus');
        }).on('hidden.bs.modal', function () {
            var cerrado = estado;
            estado = null;
            if (cerrado && cerrado.opciones.alCerrar) cerrado.opciones.alCerrar(cerrado.abierto);
        });
    }

    function abrir(id, opciones) {
        if (estado) return;   // doble clic
        var actual = estado = { id: id, opciones: opciones || {}, datos: null, abierto: false, enviando: false };

        function falla(texto) {
            if (estado === actual) estado = null;
            Swal.fire({ icon: 'error', title: 'No se pudo preparar el envío', text: texto });
        }

        pedirDatos('').done(function (resp) {
            if (!resp || !resp.ok) return falla((resp && resp.msg) || 'Error desconocido.');
            crearModal();
            pintar(resp, false);
            refrescarLinks();
            $('#' + ID).modal('show');
        }).fail(function (xhr) { falla(mensajeError(xhr)); });
    }

    // Links enviados de un registro. El bloque queda oculto si no hay ninguno.
    function mostrarLinks(id, contenedor, opciones) {
        if (!contenedor) return;
        $.ajax({ url: urls(opciones).links, type: 'GET', dataType: 'json', cache: false, data: parametros(id, opciones) })
            .done(function (resp) {
                var links = (resp && resp.ok && resp.links) || [];
                var $caja = $(contenedor).empty().toggleClass('d-none', links.length === 0);
                if (!links.length) return;

                $('<div class="font-weight-bold text-secondary mb-1">').append('<i class="fab fa-whatsapp me-2"></i>', document.createTextNode('Links enviados por WhatsApp')).appendTo($caja);
                links.forEach(function (l) {
                    var color = l.estado === 'Vigente' ? 'badge-success' : 'badge-secondary';
                    var descargas = l.descargas === 0 ? 'sin descargas' : (l.descargas === 1 ? 'descargado 1 vez' : 'descargado ' + l.descargas + ' veces');
                    var $texto = $('<div class="flex-grow-1">')
                        .append($('<div>').append($('<strong>').text(legible(l.telefono)), ' ', $('<span class="badge">').addClass(color).text(l.estado)))
                        .append($('<div class="small text-muted">').text(l.comprobante + ' · ' + l.creado + ' · ' + l.usuario))
                        .append($('<div class="small text-muted">').text((l.estado === 'Vigente' ? 'Vence el ' : 'Vencía el ') + l.vence + ' · ' + descargas));
                    var $fila = $('<div class="d-flex align-items-center border-top py-2" style="gap:.5rem;">').append($texto).appendTo($caja);
                    if (l.estado === 'Vigente') {
                        $('<button type="button" class="btn btn-sm btn-outline-danger">').text('Anular link')
                            .on('click', function () { anular(id, l, contenedor, opciones); }).appendTo($fila);
                    }
                });
            })
            .fail(function (xhr) {
                // Informativo: si falla, la pantalla sigue igual, sin el bloque.
                console.warn('No se pudieron leer los links de WhatsApp', xhr && xhr.status);
            });
    }

    function anular(id, link, contenedor, opciones) {
        Swal.fire({
            icon: 'warning', title: '¿Anular el link?',
            text: 'Quien lo tenga ya no va a poder descargar el PDF. No se puede deshacer, pero podés enviar uno nuevo.',
            showCancelButton: true, confirmButtonText: 'Anular link', cancelButtonText: 'Cancelar'
        }).then(function (r) {
            if (!r.isConfirmed) return;
            publicar(urls(opciones).anular, parametros(id, opciones, { idLink: link.id }))
                .done(function (resp) {
                    if (!resp || !resp.ok) Swal.fire({ icon: 'error', title: 'No se pudo anular', text: (resp && resp.msg) || 'Error desconocido.' });
                    mostrarLinks(id, contenedor, opciones);
                })
                .fail(function (xhr) { Swal.fire({ icon: 'error', title: 'No se pudo anular', text: mensajeError(xhr) }); });
        });
    }

    window.ComprobanteWhatsApp = { abrir: abrir, mostrarLinks: mostrarLinks, normalizar: normalizar };
})(window, window.jQuery);
