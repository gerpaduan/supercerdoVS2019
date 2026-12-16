// Cobro con Mercado Pago Point desde el POS (etapa 3, 2026-12-15). Solo se carga si la sucursal tiene Points
// habilitados (POS.cshtml embebe window.POSPointConfig); sin eso el POS funciona exactamente como siempre.
// Flujo: forma-pago.js arma el pedido de la venta y, si va al Point, llama a POSPoint.cobrar en vez de guardar. Aca se
// manda el monto al Point, se consulta el estado cada ~2 s y:
//   - aprobado: el servidor ya creo la venta -> se sigue como una venta guardada (factura con el titular del Point);
//   - rechazado/cancelado/vencido: vuelve el modal de formas de pago con el carrito intacto;
//   - "Ingresé el cobro manualmente": se guarda la venta por el camino de siempre y queda registrado el cobro manual.
// Detalle: docs/03-modulos/mercadopago-point.md "Cobro desde el POS".
(function (window) {
    'use strict';

    var FORMAS_POINT = ['Debito', 'Credito', 'Qr'];
    var INTERVALO_MS = 2000;

    // ------------------------------------------------------------------ reglas puras (con tests)

    function hayHabilitados(cfg) {
        return !!cfg && Array.isArray(cfg.points) && cfg.points.some(function (p) { return p && p.habilitado; });
    }

    // true si este pedido de venta se cobra con el Point. Venta nueva, pago simple con Debito/Credito/Qr y al menos un
    // Point habilitado. Pago mixto, cobro de saldo, modificar una venta y "cambiar forma de pago" siguen como siempre.
    function aplica(payload, cfg) {
        if (!hayHabilitados(cfg) || !payload) return false;
        if ((parseInt(payload.idVenta, 10) || 0) > 0) return false;
        if (payload.soloFormaPago || payload.esPagoMixto || payload.cobroSaldo) return false;
        return FORMAS_POINT.indexOf(payload.formaPago) >= 0;
    }

    function buscarPoint(cfg, idPoint) {
        if (!cfg || !Array.isArray(cfg.points)) return null;
        for (var i = 0; i < cfg.points.length; i++) {
            if (cfg.points[i].id === idPoint) return cfg.points[i];
        }
        return null;
    }

    // Que hacer con una respuesta del servidor (crear, estado o cancelar).
    //   aprobado   -> la venta existe: pasar a facturacion.
    //   volver     -> no se cobro: volver a formas de pago.
    //   ocupado    -> el Point tiene otro cobro abierto: ofrecer cancelarlo.
    //   detenido   -> termino sin venta (para revisar): no se sigue consultando.
    //   error      -> no se pudo (mensaje): el cajero elige que hacer.
    //   esperar    -> sigue abierto: seguir consultando.
    function accion(resp) {
        if (!resp) return 'error';
        if (resp.ok && resp.ventaId && (resp.final || !resp.idCobro)) return 'aprobado';
        if (resp.pointOcupado) return 'ocupado';
        if (resp.volverAFormaPago) return 'volver';
        if (resp.final) return 'detenido';
        if (!resp.ok && !resp.idCobro) return 'error';
        return 'esperar';
    }

    // Rechazo de la venta misma (caja cerrada, falta autorizacion, vendedor vencido...): lo arma PrepararVentaPos igual que
    // FinalizarVenta y no trae la marca "point". forma-pago.js lo maneja como hoy.
    function esRechazoDeVenta(resp) {
        return !!resp && !resp.ok && !resp.point && !resp.idCobro;
    }

    // Lista nueva de Points que el servidor manda cuando el elegido ya no sirve (resp.pos). Actualiza la configuracion
    // del POS; false si la respuesta no trae lista.
    function actualizarLista(cfg, resp) {
        if (!cfg || !resp || !resp.pos || !Array.isArray(resp.pos.points)) return false;
        cfg.points = resp.pos.points;
        cfg.elegido = resp.pos.elegido || null;
        return true;
    }

    // "¿No ves el monto en el Point?" solo mientras el monto puede estar en un aparato esperando el pago: no cuando ya se
    // pidio la cancelacion ni cuando el pago ya esta aprobado.
    function avisarSiNoVeElMonto(resp) {
        return !!resp && !resp.cancelacionPendiente && (resp.estado === 'creada' || resp.estado === 'en_point');
    }

    // Que paso con el cobro que ocupaba el Point despues de pedir cancelarlo (2026-12-16). Antes decia siempre
    // "cancelado", aunque el cliente de la otra caja ya hubiera pagado (ahi CarniSys registra esa venta, no la cancela).
    function mensajeTrasCancelarOcupado(c) {
        if (!c || !c.final) return null;
        if (c.ventaId) return 'El cobro anterior ya estaba pagado: su venta quedó registrada en la caja que lo mandó. Enviando el nuevo…';
        if (c.estado === 'cancelada') return 'Cobro anterior cancelado. Enviando el nuevo…';
        if (c.estado === 'revisar') return 'El cobro anterior terminó con una diferencia y quedó para que lo revise el administrador. Enviando el nuevo…';
        return 'El cobro anterior ya había terminado sin pagarse. Enviando el nuevo…';
    }

    function formatearMonto(valor) {
        var n = Number(valor) || 0;
        return '$ ' + n.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    // ------------------------------------------------------------------ estado del cobro en curso

    var actual = null;      // { payload, data, opciones, idCobro, timer, consultando }

    function $() { return window.jQuery.apply(null, arguments); }
    // Total del carrito (forma-pago.js lo tiene en una variable global "let", que no cuelga de window).
    function totalPos() {
        /* global totalVentaActual */
        return typeof totalVentaActual !== 'undefined' ? totalVentaActual : 0;
    }
    function cfg() { return window.POSPointConfig || null; }
    function urls() { return (cfg() && cfg().urls) || {}; }

    function token() {
        var el = window.document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')
            || window.document.querySelector('input[name="__RequestVerificationToken"]');
        return el ? el.value : '';
    }

    function post(url, datos, json) {
        return window.jQuery.ajax({
            url: url,
            type: 'POST',
            dataType: 'json',
            contentType: json ? 'application/json' : 'application/x-www-form-urlencoded; charset=UTF-8',
            headers: { RequestVerificationToken: token() },
            data: json ? JSON.stringify(datos) : datos
        });
    }

    function idPointElegido() {
        var v = parseInt($('#pointSelect').val(), 10);
        return isNaN(v) ? null : v;
    }

    // ------------------------------------------------------------------ pantalla

    function pintarSelector() {
        var c = cfg();
        var $sel = $('#pointSelect').empty();
        if (!c) return;
        var grupoOtro = null;
        c.points.forEach(function (p) {
            var texto = p.alias + (p.otroTitular ? ' (' + p.titular + ')' : '') + (p.habilitado ? '' : ' - no disponible');
            var $op = $('<option>').val(p.id).text(texto).prop('disabled', !p.habilitado);
            if (p.otroTitular) {
                if (!grupoOtro) grupoOtro = $('<optgroup>').attr('label', 'Points de otros titulares').appendTo($sel);
                grupoOtro.append($op);
            } else {
                $sel.append($op);
            }
        });
        if (c.elegido) $sel.val(String(c.elegido));
        else $sel.prepend($('<option>').val('').text('Elegí el Point…').prop('selected', true));
        pintarAvisoTitular();
    }

    // Aviso del titular del Point elegido (decision 4) o el motivo por el que no se puede usar.
    function pintarAvisoTitular() {
        var p = buscarPoint(cfg(), idPointElegido());
        var $aviso = $('#pointAvisoTitular');
        if (p && p.otroTitular) {
            $aviso.text('Este Point es de ' + p.titular + ': la factura se va a preseleccionar a nombre de ' + p.titular + '.').show();
        } else {
            $aviso.text('').hide();
        }
    }

    function pintarEstado(texto, tipo) {
        $('#pointEstado')
            .removeClass('alert-info alert-success alert-warning alert-danger')
            .addClass('alert-' + (tipo || 'info'))
            .text(texto || '');
    }

    // Botones segun haya o no un cobro abierto en el Point.
    function pintarBotones(abierto) {
        $('#btnPointEnviar').toggle(!abierto);
        $('#btnPointVolver').toggle(!abierto);
        $('#btnPointCancelar').toggle(!!abierto);
        $('#btnPointVerificar').toggle(!!abierto);
        $('#pointSelect').prop('disabled', !!abierto);
        $('#pointEsperando').toggle(!!abierto);
    }

    function abrirModal() {
        pintarSelector();
        $('#pointMonto').text(formatearMonto(totalPos()));
        pintarEstado('', 'info');
        $('#pointEstado').hide();
        pintarBotones(false);

        var $fp = $('#modalFormaPago');
        var mostrar = function () { $('#modalPointCobro').modal('show'); };
        if ($fp.hasClass('show')) {
            $fp.one('hidden.bs.modal', mostrar);
            $fp.modal('hide');
        } else {
            mostrar();
        }
    }

    function cerrarModal(despues) {
        var $m = $('#modalPointCobro');
        if ($m.hasClass('show')) {
            if (despues) $m.one('hidden.bs.modal', despues);
            $m.modal('hide');
        } else if (despues) {
            despues();
        }
    }

    // ------------------------------------------------------------------ flujo

    function detenerConsultas() {
        if (actual && actual.timer) {
            window.clearTimeout(actual.timer);
            actual.timer = null;
        }
    }

    function programarConsulta() {
        detenerConsultas();
        if (!actual || !actual.idCobro) return;
        actual.timer = window.setTimeout(function () { consultar(false); }, INTERVALO_MS);
    }

    function enviar() {
        if (!actual) return;
        var idPoint = idPointElegido();
        if (!idPoint) {
            pintarEstado('Elegí el Point donde va a pagar el cliente.', 'warning');
            $('#pointEstado').show();
            return;
        }
        $('#btnPointEnviar').prop('disabled', true);
        pintarEstado('Enviando ' + formatearMonto(totalPos()) + ' al Point…', 'info');
        $('#pointEstado').show();

        post(urls().crear, { idPoint: idPoint, venta: actual.payload }, true)
            .done(function (resp) { procesar(resp, true); })
            .fail(function (xhr) {
                pintarEstado((xhr.responseJSON && xhr.responseJSON.msg) || 'No se pudo enviar el cobro al Point. Revisá la conexión y probá de nuevo.', 'danger');
            })
            .always(function () { $('#btnPointEnviar').prop('disabled', false); });
    }

    function consultar(verificar) {
        if (!actual || !actual.idCobro || actual.consultando) return;
        actual.consultando = true;
        window.jQuery.ajax({
            url: urls().estado,
            type: 'GET',
            dataType: 'json',
            cache: false,
            data: { idCobro: actual.idCobro, verificar: !!verificar }
        })
            .done(function (resp) { if (actual) { actual.consultando = false; procesar(resp, false); } })
            .fail(function () {
                if (!actual) return;
                actual.consultando = false;
                // Sin conexion con el servidor: el cobro sigue en el Point; se reintenta solo.
                pintarEstado('Sin conexión con el servidor. Reintentando… (el cobro sigue en el Point)', 'warning');
                programarConsulta();
            });
    }

    // desdeCrear: respuesta al enviar el cobro. Si ahi falla (Point no disponible, cuenta a reconectar, Mercado Pago
    // rechazo la orden) el cajero se queda en este modal con el mensaje: puede probar otro Point, ingresar el cobro a
    // mano o volver. Si falla despues (rechazado o cancelado en el Point), vuelve solo a formas de pago.
    function procesar(resp, desdeCrear) {
        if (!actual) return;
        if (desdeCrear && esRechazoDeVenta(resp)) {
            var a = actual;
            actual = null;
            cerrarModal(function () {
                if (a.opciones && typeof a.opciones.rechazo === 'function') a.opciones.rechazo(resp);
            });
            return;
        }
        if (resp && resp.idCobro) actual.idCobro = resp.idCobro;
        var que = accion(resp);
        var msg = (resp && resp.msg) || '';
        $('#pointEstado').show();

        if (desdeCrear && (que === 'volver' || que === 'error')) {
            detenerConsultas();
            actual.idCobro = null;
            var listaNueva = actualizarLista(cfg(), resp);
            if (listaNueva) pintarSelector();
            pintarBotones(false);
            if (listaNueva && !hayHabilitados(cfg())) {
                // Sin Points el POS vuelve a cobrar como siempre; este cobro se termina a mano o con "Volver".
                $('#btnPointEnviar').hide();
                pintarEstado((msg || 'Ese Point ya no está disponible.') + ' No queda ningún Point para cobrar: ingresá el cobro manualmente o volvé y elegí otra forma de pago.', 'danger');
                return;
            }
            pintarEstado(msg || 'No se pudo enviar el cobro al Point.', 'danger');
            return;
        }

        if (que === 'aprobado') {
            detenerConsultas();
            pintarEstado('Pago aprobado.', 'success');
            aprobado(resp);
            return;
        }
        if (que === 'ocupado') {
            ofrecerCancelarOcupado(resp);
            return;
        }
        if (que === 'volver') {
            detenerConsultas();
            volverAFormaPago(msg || 'No se cobró.', 'info');
            return;
        }
        if (que === 'detenido') {
            detenerConsultas();
            actual.idCobro = null;
            pintarBotones(false);
            $('#btnPointEnviar').hide();
            pintarEstado(msg, 'danger');
            return;
        }
        if (que === 'error') {
            pintarBotones(false);
            pintarEstado(msg || 'No se pudo cobrar con el Point.', 'danger');
            return;
        }

        // Sigue abierto en el Point.
        pintarBotones(true);
        pintarEstado(msg, resp.sinTomar || (resp.ok === false) ? 'warning' : 'info');
        $('#pointEsperandoMonto').text(formatearMonto(resp.monto));
        var elegido = buscarPoint(cfg(), idPointElegido());
        $('#pointAvisoEsperaAlias').text(elegido ? elegido.alias : '');
        $('#pointAvisoEspera').toggle(!!elegido && avisarSiNoVeElMonto(resp));
        programarConsulta();
    }

    function aprobado(resp) {
        var a = actual;
        actual = null;
        var ventaId = resp.ventaId;
        var idTitular = resp.idTitular || null;
        if (idTitular) {
            window.POSPointTitularPorVenta = window.POSPointTitularPorVenta || {};
            window.POSPointTitularPorVenta[ventaId] = idTitular;
        }
        if (resp.idCobro) {
            post(urls().recoger, { idCobro: resp.idCobro, posInstanceId: (window.POSModo && window.POSModo.instanceId) || '' }, false);
        }
        cerrarModal(function () {
            if (a.opciones && typeof a.opciones.alAprobar === 'function') a.opciones.alAprobar({ ok: true, ventaId: ventaId }, idTitular);
        });
    }

    function volverAFormaPago(mensaje, icono) {
        var a = actual;
        actual = null;
        cerrarModal(function () {
            if (a && a.opciones && typeof a.opciones.liberar === 'function') a.opciones.liberar();
            var reabrir = function () { $('#modalFormaPago').modal('show'); };
            if (mensaje && window.Swal) {
                window.Swal.fire({ icon: icono || 'info', title: 'Cobro con Point', text: mensaje }).then(reabrir);
            } else {
                reabrir();
            }
        });
    }

    function ofrecerCancelarOcupado(resp) {
        pintarBotones(false);
        pintarEstado(resp.msg, 'warning');
        if (!resp.idCobroOcupado || !window.Swal) return;
        window.Swal.fire({
            icon: 'warning',
            title: 'Point ocupado',
            text: resp.msg,
            showCancelButton: true,
            confirmButtonText: 'Sí, cancelarlo',
            cancelButtonText: 'No'
        }).then(function (r) {
            if (!r.isConfirmed) return;
            post(urls().cancelar, { idCobro: resp.idCobroOcupado }, false).done(function (c) {
                if (c && c.final) {
                    pintarEstado(mensajeTrasCancelarOcupado(c), 'info');
                    enviar();
                } else {
                    pintarEstado((c && c.msg) || 'No se pudo cancelar el cobro anterior.', 'warning');
                }
            });
        });
    }

    function cancelar() {
        if (!actual || !actual.idCobro) return;
        $('#btnPointCancelar').prop('disabled', true);
        post(urls().cancelar, { idCobro: actual.idCobro }, false)
            .done(function (resp) { procesar(resp, false); })
            .fail(function () { pintarEstado('No se pudo pedir la cancelación. Probá de nuevo o cancelá en el Point.', 'danger'); })
            .always(function () { $('#btnPointCancelar').prop('disabled', false); });
    }

    // El cajero cobro tipeando el monto en el Point (o en otro postnet): se guarda la venta por el camino de siempre
    // con los datos del cobro manual. Si quedaba una orden pendiente en el Point, el servidor la cancela.
    function manual() {
        if (!actual) return;
        var a = actual;
        var seguir = function (nro) {
            detenerConsultas();
            actual = null;
            var pointManual = { idPoint: idPointElegido(), nroOperacion: nro || null, idCobroPendiente: a.idCobro || null };
            cerrarModal(function () {
                if (a.opciones && typeof a.opciones.liberar === 'function') a.opciones.liberar();
                if (a.opciones && typeof a.opciones.guardarManual === 'function') a.opciones.guardarManual(pointManual);
            });
        };
        if (!window.Swal) { seguir(null); return; }
        window.Swal.fire({
            title: 'Cobro ingresado a mano',
            text: 'Se guarda la venta como siempre. Número de operación del ticket del Point (opcional):',
            input: 'text',
            inputAttributes: { maxlength: 40, autocomplete: 'off' },
            showCancelButton: true,
            confirmButtonText: 'Guardar la venta',
            cancelButtonText: 'Volver'
        }).then(function (r) {
            if (r.isConfirmed) seguir(String(r.value || '').trim());
        });
    }

    // Punto de entrada desde forma-pago.js. opciones: alAprobar(resp, idTitular), liberar(), guardarManual(pointManual),
    // rechazo(resp) (la venta misma fue rechazada: se maneja como la respuesta de FinalizarVenta).
    function cobrar(payload, data, opciones) {
        detenerConsultas();
        actual = { payload: payload, data: data, opciones: opciones || {}, idCobro: null, timer: null, consultando: false };
        abrirModal();
        // Con un Point ya elegido se manda enseguida (un clic, como hoy); si no, el cajero elige y toca Enviar.
        if (idPointElegido()) enviar();
    }

    // Al abrir el POS: cobros aprobados de esta PC que no pasaron a facturacion (la PC se cerro durante el cobro).
    // La primera carga de /Ventas/POS puede ser solo la apertura de caja: ahi todavia no existe el modal de factura
    // (VentasFacturaModal) y "Continuar sin abrir caja" recarga la pagina. Se espera a que el POS este listo (hasta
    // ~10 s); si no llega, no se avisa ni se marca recogido: lo levanta la carga siguiente del POS.
    var ESPERA_POS_MS = 500;
    var ESPERA_POS_INTENTOS = 20;

    function posListoParaFacturar() {
        return !!(window.VentasFacturaModal && typeof window.VentasFacturaModal.abrir === 'function');
    }

    function revisarPendientes(intento) {
        if (!urls().sinRecoger) return;
        intento = intento || 0;
        if (!posListoParaFacturar()) {
            if (intento < ESPERA_POS_INTENTOS) setTimeout(function () { revisarPendientes(intento + 1); }, ESPERA_POS_MS);
            return;
        }
        window.jQuery.ajax({ url: urls().sinRecoger, type: 'GET', dataType: 'json', cache: false }).done(function (resp) {
            var lista = (resp && resp.cobros) || [];
            if (!lista.length || !window.Swal) return;
            var c = lista[0];
            window.Swal.fire({
                icon: 'info',
                title: 'Cobro con Point aprobado',
                text: 'Hay un cobro de ' + formatearMonto(c.monto) + ' aprobado en el Point cuya venta ya se registró. Seguimos con la factura.',
                confirmButtonText: 'Continuar'
            }).then(function () {
                // El carrito de esa venta (si quedo en pantalla) ya no hace falta.
                var clientIdActual = window.POSBorrador && window.POSBorrador.getClientId ? window.POSBorrador.getClientId() : null;
                if (clientIdActual && c.clientId && clientIdActual === c.clientId) {
                    if (window.POSDraft && window.POSDraft.clear) window.POSDraft.clear();
                    if (window.POSState && window.POSState.clear) window.POSState.clear();
                }
                window.POSPointTitularPorVenta = window.POSPointTitularPorVenta || {};
                if (c.idTitular) window.POSPointTitularPorVenta[c.ventaId] = c.idTitular;
                post(urls().recoger, { idCobro: c.idCobro, posInstanceId: (window.POSModo && window.POSModo.instanceId) || '' }, false);
                if (window.VentasFacturaModal && window.VentasFacturaModal.abrir) {
                    window.VentasFacturaModal.abrir(c.ventaId, { idTitular: c.idTitular });
                }
            });
        });
    }

    function enlazar() {
        var $ = window.jQuery;
        if (!$ || !hayHabilitados(cfg())) return;
        $(function () {
            $('#pointSelect').on('change', function () {
                pintarAvisoTitular();
                var id = idPointElegido();
                if (!id) return;
                cfg().elegido = id;
                // Vale hasta el logout (decision 8): el servidor lo guarda en la sesion.
                post(urls().elegir, { idPoint: id }, false);
            });
            $('#btnPointEnviar').on('click', enviar);
            $('#btnPointCancelar').on('click', cancelar);
            $('#btnPointVerificar').on('click', function () { consultar(true); });
            $('#btnPointManual').on('click', manual);
            $('#btnPointVolver').on('click', function () { detenerConsultas(); volverAFormaPago(null); });
            revisarPendientes();
        });
    }

    window.POSPoint = {
        aplica: function (payload) { return aplica(payload, cfg()); },
        cobrar: cobrar,
        // Para los tests (node --test WebCore.Tests/js/pos-point.test.js).
        _revisarPendientes: revisarPendientes,
        _puro: { aplica: aplica, hayHabilitados: hayHabilitados, accion: accion, buscarPoint: buscarPoint, formatearMonto: formatearMonto, esRechazoDeVenta: esRechazoDeVenta, actualizarLista: actualizarLista, avisarSiNoVeElMonto: avisarSiNoVeElMonto, mensajeTrasCancelarOcupado: mensajeTrasCancelarOcupado }
    };

    enlazar();
})(window);
