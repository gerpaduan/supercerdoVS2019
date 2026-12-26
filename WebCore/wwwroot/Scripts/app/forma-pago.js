// Port literal de Web/Scripts/app/forma-pago.js (batch 3, ver
// docs/10-migracion-aspnet-core/PLAN-POS-UI.md). Sin cambios de logica -- finalizarVenta() postea
// a window.api.venta.finalizar/modificar (definidos en Ventas/POS.cshtml), ya portados y
// verificados contra la base real (ver PLAN-POS.md). window.mostrarModalPostVenta esta
// sobreescrito en POS.cshtml con una version simple (Swal + reload) porque modal-postventa.js
// (1298 lineas, ticket/email/AFIP) todavia no esta portado -- llega en el batch 6.
// ===============================
// VARIABLES GLOBALES
// ===============================
let totalVentaActual = 0;
let otroTipoPagoSeleccionado = null;
let ventaEnProceso = false;

// Bonificacion por % a todos los productos, desde el modal de forma de pago (2026-09-06, pedido
// explicito del usuario; UI rediseñada 2026-09-07 -- ver docs/DECISIONS.md). totalVentaOriginal es
// el total REAL del carrito, fijo, usado solo para calcular. totalVentaActual es el monto A
// COBRAR (con el descuento/recargo ya restado si esta activo, o igual al original si no) -- es lo
// que ya usaba el resto de este archivo para dividir el pago mixto, sin tocar esa logica, y
// ademas es lo que se muestra en "Total de la Venta" (azul, #totalVenta). El verde
// (#lblTotalConDescuentoTotalVenta) muestra el MONTO del descuento/recargo en si (la diferencia
// entre original y actual), no el total resultante.
let totalVentaOriginal = 0;
let porcentajeTotalVentaActivo = 0;
// true mientras el bloque de descuento/recargo % esta desplegado (2026-09-30). Flag y no
// is(':visible'): durante el slideUp/slideDown el bloque sigue "visible" y daria el estado viejo.
// Lo usa actualizarModoCompactoModal. Declarado aca arriba para no caer en la TDZ de let.
let bloqueDescuentoAbierto = false;

// Edicion de una venta abierta DESDE LA PANTALLA DIVIDIDA (2026-11-24, docs/DECISIONS.md "Pantalla dividida"): el detalle de venta de un panel abre
// «Modificar venta» en una ventana aparte (window.open) y espera que esta ventana avise al terminar. alTerminar(guardada) le avisa a la pagina que la
// abrio (window.opener.PantallaDividida.edicionDeVentaTerminada) y, si ella la reconoce como una edicion suya, cierra esta ventana: el detalle del panel
// se recarga solo (guardada=true). Devuelve true si la ventana se cerro; false (sin hacer nada) si no la abrio la pantalla dividida, en cuyo caso el
// llamador sigue con su flujo de siempre (volver al detalle).
window.PosEdicionDesdePanel = {
    alTerminar: function (guardada) {
        try {
            var origen = window.opener;
            if (!origen || origen.closed || !origen.PantallaDividida || typeof origen.PantallaDividida.edicionDeVentaTerminada !== 'function') return false;
            if (!origen.PantallaDividida.edicionDeVentaTerminada(window, guardada === true)) return false;
            if (typeof window.desactivarAvisoSalidaPOS === 'function') window.desactivarAvisoSalidaPOS();   // cerrar no debe preguntar «¿abandonar?»
            window.close();
            return true;
        } catch (e) {
            console.warn('[POS] no se pudo avisar a la pantalla dividida que terminó la edición de la venta', e);
            return false;
        }
    }
};

function getPOSStateFormaPago() {
    return window.POSState || null;
}

function normalizarTipoFormaPago(tipo) {
    if (window.POSFormaPagoPrecios && typeof window.POSFormaPagoPrecios.normalizeFormaPago === 'function') {
        return window.POSFormaPagoPrecios.normalizeFormaPago(tipo);
    }

    return tipo || '';
}

function getModoFormaPagoActual() {
    return getPOSStateFormaPago()?.getModoFormaPago?.() || 'finalizacion';
}

function requierePreseleccionFormaPago() {
    return getPOSStateFormaPago()?.getRequierePreseleccionFormaPago?.() === true;
}

function getFormaPagoPreseleccionada() {
    return getPOSStateFormaPago()?.getFormaPagoPreseleccionada?.() || null;
}

function setFormaPagoPreseleccionada(data) {
    return getPOSStateFormaPago()?.setFormaPagoPreseleccionada?.(data || null);
}

function formatearImporteFormaPago(valor) {
    const numero = Number(valor || 0);
    return numero.toLocaleString('es-AR', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });
}

function normalizarNombreFormaPago(tipo) {
    const mapa = {
        Debito: 'Débito',
        Credito: 'Crédito',
        CtaCte: 'Cta. Cte.',
        QR: 'QR',
        Qr: 'QR',
        Transferencia: 'Transferencia',
        Efectivo: 'Efectivo'
    };

    return mapa[tipo] || tipo || '';
}

function obtenerAtajoFormaPago(tipo) {
    const mapa = {
        Efectivo: '1',
        Debito: '2',
        Credito: '3',
        CtaCte: '4',
        QR: '5',
        Qr: '5',
        Transferencia: '6'
    };

    return mapa[tipo] || '';
}

function formatearNombreFormaPagoConAtajo(tipo) {
    const nombre = normalizarNombreFormaPago(tipo);
    const atajo = obtenerAtajoFormaPago(tipo);
    return atajo ? (nombre + ' ' + atajo) : nombre;
}

// "Enter mantiene la forma de pago": en modificar venta (2026-09-07) y, desde 2026-09-25, tambien
// en venta NUEVA cuando el negocio tiene precios distintos por forma de pago y ya hay una forma
// preseleccionada (es la "original" de la venta en curso). Sin preseleccion no hay nada que mantener.
function puedeMantenerFormaPagoConEnter() {
    if (window.esEdicionVenta) return true;
    if (getModoFormaPagoActual() !== 'finalizacion') return false;
    const preseleccion = getFormaPagoPreseleccionada();
    return requierePreseleccionFormaPago() && !!(preseleccion && preseleccion.tipo);
}

// "Cargar a precio de lista" (2026-09-26, pedido explicito del usuario -- ver docs/DECISIONS.md):
// con precios distintos por forma de pago, el POS abre el modal de forma de pago al cargar la
// pagina. Si el cajero lo cierra SIN elegir (Escape, X o click afuera), acepta trabajar a precio de
// lista: pos-product.js y pos-cart.js dejan de pedirle la forma de pago al tipear/agregar (ver
// window.POSPrecioListaAceptado) y la forma se elige recien al cobrar, donde el carrito se recalcula.
let precioListaAceptado = false;
window.POSPrecioListaAceptado = function () { return precioListaAceptado; };

$('#modalFormaPago').on('hidden.bs.modal', function () {
    if (getModoFormaPagoActual() !== 'preseleccion') return;
    const seleccion = getFormaPagoPreseleccionada();
    // Elegir una forma cierra el modal por codigo, pero ya con preseleccion: eso no es "precio de lista".
    if (seleccion && seleccion.tipo) return;
    precioListaAceptado = true;
});

// Vuelve al estado "precio de lista" (sin forma preseleccionada y cada linea a su precio original)
// cuando el cajero cancela el aviso de cambio de total al cobrar sin haber preseleccionado nada.
// El recalculo con tipo '' usa factor 1 (ver obtenerFactorFormaPago), o sea el precio original.
function revertirAPreciosDeListaSinFormaPago() {
    setFormaPagoPreseleccionada(null);
    actualizarPOSFormaPagoActual({ tipo: '', pagoMixtoEfectivo: 0, total: obtenerTotalVenta() });

    if (window.POSFormaPagoPrecios && window.POSState?.getLineas) {
        const lineas = window.POSState.getLineas() || [];
        const recalculadas = window.POSFormaPagoPrecios.recalcularCarritoSegunFormaPago(lineas, '', window.POSFormaPagoConfig || {});
        if (recalculadas > 0) {
            window.renderTablaProductos?.(lineas);
            window.recalcularTotal?.();
            window.actualizarEstadoVentaEnCurso?.();
        }
    }

    window.actualizarResumenFormaPagoPOS?.();
    limpiarSeleccionFormaPago();
}

// true mientras se muestra el aviso de cambio de forma de pago al finalizar: evita que un click
// doble o el Enter que confirma el aviso dispare otra finalizacion.
let cambioFormaPagoPendiente = false;

// Venta nueva: al elegir al cobrar una forma distinta a la preseleccionada, se recalcula el
// carrito con esa forma y se pide confirmar mostrando total anterior -> nuevo. Cancelar revierte
// (recalcular es idempotente: parte siempre de precioOriginal). Devuelve Promise<boolean>.
function confirmarCambioFormaPagoAlFinalizar(tipoNuevo) {
    const anterior = getFormaPagoPreseleccionada();
    const totalAnterior = Number(obtenerTotalVenta() || 0);

    aplicarFormaPagoPreseleccionada(tipoNuevo);
    const totalNuevo = Number(obtenerTotalVenta() || 0);

    // Mismo total (ej. ambas formas con el mismo factor): no hay nada que avisar.
    if (Math.abs(totalNuevo - totalAnterior) < 0.005 || !window.Swal) return Promise.resolve(true);

    return window.Swal.fire({
        icon: 'question',
        title: 'Cambio de forma de pago',
        html: 'Con <strong>' + normalizarNombreFormaPago(tipoNuevo) + '</strong> el total pasa de $ ' +
            formatearImporteFormaPago(totalAnterior) + ' a <strong>$ ' + formatearImporteFormaPago(totalNuevo) + '</strong>.',
        showCancelButton: true,
        confirmButtonText: 'Confirmar y finalizar',
        cancelButtonText: 'Cancelar'
    }).then(function (r) {
        if (r && r.isConfirmed) return true;
        // Cancelado: volver a la forma y los precios anteriores.
        if (anterior && anterior.tipo) {
            aplicarFormaPagoPreseleccionada(anterior.tipo);
            marcarFormaPagoSeleccionada(anterior.tipo);
        } else {
            revertirAPreciosDeListaSinFormaPago();
        }
        return false;
    });
}

function actualizarLeyendaFormaPagoActual() {
    const $info = $('#formaPagoActualInfo');
    if (!$info.length) return;

    const data = window.POSFormaPagoActual || {};
    const formaPago = String(data.formaPago || '').trim();
    const efectivo = Number(data.pagoMixtoEfectivo || 0);
    const total = Number(data.total || obtenerTotalVenta() || 0);

    if (!formaPago) {
        $info.hide().html('');
        return;
    }

    let texto = '<strong>Forma de pago actual:</strong> ' + formatearNombreFormaPagoConAtajo(formaPago);

    if (efectivo > 0) {
        const otroMonto = total - efectivo;
        texto = '<strong>Forma de pago actual:</strong> Mixto - Efectivo $' + formatearImporteFormaPago(efectivo) +
            ' + ' + formatearNombreFormaPagoConAtajo(formaPago) + ' $' + formatearImporteFormaPago(otroMonto > 0 ? otroMonto : 0);
    }

    // Atajo "mantener la forma de pago actual" (2026-09-07, pedido explicito del usuario -- ver
    // docs/DECISIONS.md): solo tiene sentido al MODIFICAR una venta ya guardada (esEdicionVenta),
    // donde "la actual" es un dato real de la venta -- en modo preseleccion (armar precios antes
    // de cargar productos) no hay nada que "mantener" todavia.
    if (puedeMantenerFormaPagoConEnter()) {
        texto += '<br><span class="text-muted"><i class="fas fa-level-down-alt fa-rotate-90 mr-1"></i>Presione <strong>Enter</strong> para mantener la misma forma de pago.</span>';
    }

    $info.html(texto).show();
}

function limpiarSeleccionFormaPago() {
    $('.btn-forma-pago').removeClass('active');
}

function getBotonFormaPago(tipo) {
    const normalized = normalizarTipoFormaPago(tipo);
    return $('.btn-forma-pago').filter(function () {
        return normalizarTipoFormaPago($(this).data('tipo')) === normalized;
    }).first();
}

function marcarFormaPagoSeleccionada(tipo) {
    limpiarSeleccionFormaPago();
    if (!tipo) return;
    getBotonFormaPago(tipo).addClass('active');
}

function actualizarPOSFormaPagoActual(data) {
    window.POSFormaPagoActual = window.POSFormaPagoActual || {};
    window.POSFormaPagoActual.formaPago = normalizarTipoFormaPago(data?.tipo || data?.formaPago || '');
    window.POSFormaPagoActual.pagoMixtoEfectivo = Number(data?.pagoMixtoEfectivo || 0);
    window.POSFormaPagoActual.total = Number(data?.total || obtenerTotalVenta() || 0);
}

// CAMBIO DELIBERADO respecto al original (2026-09-04, autorizado explicitamente por el usuario --
// ver docs/DECISIONS.md): en el Web clasico, pago mixto solo se habilitaba si el negocio tiene
// preseleccion de forma de pago activa (precios distintos segun forma de pago, ver
// ObtenerConfiguracionFormaPagoPOS en VentasController.cs) Y esa preseleccion coincide con la
// forma de pago elegida como "otro medio". El usuario pidio desacoplar esto: "Pago Mixto" se
// puede tildar siempre en modo finalizacion, sin necesitar preseleccion -- la unica regla es que
// el "otro medio" (la forma de pago que se mezcla con Efectivo) no puede ser Efectivo ni CtaCte.
function bloquearFormasPagoNoPreseleccionadas() {
    const modo = getModoFormaPagoActual();
    const preseleccion = getFormaPagoPreseleccionada();

    // 2026-09-25 (pedido explicito del usuario -- ver docs/DECISIONS.md): en venta NUEVA con pago
    // normal se puede elegir cualquier forma al cobrar; si difiere de la preseleccionada, el click
    // recalcula el carrito y pide confirmacion (confirmarCambioFormaPagoAlFinalizar). El bloqueo
    // solo sigue vigente para pago mixto y para modificar venta (precios historicos fijos).
    const restringirALaPreseleccionada = window.esEdicionVenta === true || $('#chkPagoMixto').is(':checked');

    if (modo === 'finalizacion' && restringirALaPreseleccionada && requierePreseleccionFormaPago() && preseleccion && preseleccion.tipo) {
        // Preseleccion real activa (negocio con precio distinto por forma de pago): el "otro
        // medio" del pago mixto tiene que ser la MISMA forma de pago preseleccionada, para no
        // mezclar un precio ya ajustado con una forma de pago distinta a la que lo genero.
        const tipoSeleccionado = normalizarTipoFormaPago(preseleccion.tipo);
        $('.btn-forma-pago').each(function () {
            const coincide = normalizarTipoFormaPago($(this).data('tipo')) === tipoSeleccionado;
            $(this).prop('disabled', ventaEnProceso || !coincide);
        });
        // El cuadro del saldo depende de que el boton Cta. Cte. este habilitado (recien recalculado arriba).
        aplicarBloqueoCobroSaldo();
        actualizarSaldoCtaCteFormaPago();
        return;
    }

    // Sin preseleccion real: el unico bloqueo es el propio de pago mixto (no puede combinarse
    // con Efectivo -- ya está cubierto por Efectivo -- ni con CtaCte, que no admite pago mixto).
    const esPagoMixto = $('#chkPagoMixto').is(':checked');
    $('.btn-forma-pago').each(function () {
        const tipo = normalizarTipoFormaPago($(this).data('tipo'));
        const excluidoPorMixto = esPagoMixto && (tipo === 'Efectivo' || tipo === 'CtaCte');
        $(this).prop('disabled', ventaEnProceso || excluidoPorMixto);
    });
    // El cuadro del saldo depende de que el boton Cta. Cte. este habilitado (recien recalculado arriba).
    aplicarBloqueoCobroSaldo();
    actualizarSaldoCtaCteFormaPago();
}

window.actualizarResumenFormaPagoPOS = function () {
    const $wrap = $('#posFormaPagoActual');
    const $nombre = $('#posFormaPagoNombre');
    if (!$wrap.length || !$nombre.length) return;

    const seleccion = getFormaPagoPreseleccionada();
    if (!seleccion || !seleccion.tipo) {
        $wrap.addClass('d-none');
        $nombre.text('-');
        return;
    }

    $nombre.text(normalizarNombreFormaPago(seleccion.nombre || seleccion.tipo));
    $wrap.removeClass('d-none');

    // El banner solo es clickeable en venta nueva con precios distintos por forma de pago.
    const editable = puedeCambiarFormaPagoDesdeBanner();
    $wrap.toggleClass('pos-forma-pago-banner-editable', editable)
        .attr('title', editable ? 'Click para cambiar la forma de pago' : null);
    $('#posFormaPagoEditar').toggleClass('d-none', !editable);
};

function puedeCambiarFormaPagoDesdeBanner() {
    return requierePreseleccionFormaPago() && window.esEdicionVenta !== true &&
        !(window.POSModo && window.POSModo.soloFormaPago === true);
}

// Cambiar la forma de pago con el carrito cargado (2026-09-25, pedido explicito del usuario -- ver
// docs/DECISIONS.md). Reusa el modal en modo preseleccion: al elegir, aplicarFormaPagoPreseleccionada
// recalcula los precios del carrito y el total.
$(document).on('click', '#posFormaPagoActual', function () {
    if (!puedeCambiarFormaPagoDesdeBanner()) return;
    if ($('.modal.show').length) return;
    window.abrirModalFormaPagoPreseleccion();
});

function configurarModalFormaPagoSegunModo() {
    const modo = getModoFormaPagoActual();
    // Pago mixto disponible en modo finalizacion siempre -- ya no depende de haber
    // preseleccionado una forma de pago (ver el comentario de bloquearFormasPagoNoPreseleccionadas
    // mas arriba y docs/DECISIONS.md, cambio deliberado 2026-09-04).
    const mostrarPagoMixto = modo === 'finalizacion';

    $('#chkPagoMixto').prop('checked', false);
    $('#bloquePagoMixto').hide();
    $('#montoEfectivo, #montoOtroPago').val('');
    $('#labelOtroPago').text('Otro Medio');
    otroTipoPagoSeleccionado = null;
    actualizarHintPagoMixto();
    actualizarModoCompactoModal();

    $('.form-group.form-check.mb-4').toggle(modo === 'finalizacion');
    $('#totalVenta').val(modo === 'preseleccion' ? '-' : formatearImporteFormaPago(totalVentaOriginal));
    $('#totalVenta').closest('.form-group').toggle(true);
    // En preseleccion (que retorna mas abajo, antes de bloquearFormasPagoNoPreseleccionadas) esto oculta el cuadro del saldo.
    actualizarSaldoCtaCteFormaPago();

    // Bonificacion por % a todos: solo tiene sentido al finalizar una venta real (2026-09-06,
    // ver docs/DECISIONS.md) -- en modo "preseleccion" (elegir forma de pago para que el carrito
    // recalcule precios ANTES de tener productos cargados) no hay un total real que bonificar.
    $('#btnTogglePorcentajeTotalVenta').toggle(modo === 'finalizacion');
    $('#lblAtajoDescuentoTotalVenta').toggle(modo === 'finalizacion');
    // El interruptor de Pago Mixto (y su leyenda/atajo "+") solo existe al finalizar una venta.
    $('#lblAtajoPagoMixto').toggle(modo === 'finalizacion');
    if (modo !== 'finalizacion' && $('#bloquePorcentajeTotalVenta').is(':visible')) {
        cerrarBloquePorcentajeTotalVenta();
    }

    if (modo === 'preseleccion') {
        $('.btn-forma-pago').prop('disabled', ventaEnProceso);
        return;
    }

    $('#chkPagoMixto').prop('disabled', ventaEnProceso || !mostrarPagoMixto);
    bloquearFormasPagoNoPreseleccionadas();
}

window.preCargarFormaPagoActual = function () {
    const preseleccion = getFormaPagoPreseleccionada();
    if (preseleccion && preseleccion.tipo) {
        actualizarPOSFormaPagoActual({
            tipo: preseleccion.tipo,
            pagoMixtoEfectivo: window.POSFormaPagoActual?.pagoMixtoEfectivo || 0,
            total: obtenerTotalVenta()
        });
    }

    const data = window.POSFormaPagoActual || {};
    const total = Number(data.total || obtenerTotalVenta() || 0);
    const formaPago = normalizarTipoFormaPago(data.formaPago || '');
    const efectivo = Number(data.pagoMixtoEfectivo || 0);
    const esMixto = efectivo > 0;
    const otroMonto = total - efectivo;

    totalVentaActual = total;
    totalVentaOriginal = total;
    porcentajeTotalVentaActivo = 0;
    $('#txtPorcentajeTotalVenta').val('').prop('disabled', false);
    $('#modalFormaPago').removeClass('pos-descuento-input-activo');
    actualizarHintDescuentoInput(true);
    $('#bloquePorcentajeTotalVenta').hide();
    bloqueDescuentoAbierto = false;
    limpiarSeleccionFormaPago();
    actualizarLeyendaFormaPagoActual();
    configurarModalFormaPagoSegunModo();

    if (!formaPago) return;

    marcarFormaPagoSeleccionada(formaPago);

    if (esMixto) {
        $('#chkPagoMixto').prop('checked', true);
        $('#bloquePagoMixto').show();
        $('#montoEfectivo').val(efectivo.toFixed(2));
        $('#montoOtroPago').val((otroMonto > 0 ? otroMonto : 0).toFixed(2));
        $('#labelOtroPago').text(normalizarNombreFormaPago(formaPago));
        otroTipoPagoSeleccionado = formaPago;
        $('#bloquePagoMixto').css('--fp-otro-color', getBotonFormaPago(formaPago).css('background-color'));
        $('.btn-forma-pago').each(function () {
            const tipo = normalizarTipoFormaPago($(this).data('tipo'));
            $(this).prop('disabled', ventaEnProceso || tipo !== formaPago);
        });
        // Mixto precargado (modificar venta): este camino no dispara el evento change del switch.
        actualizarHintPagoMixto();
        actualizarModoCompactoModal();
    }
};

function setEstadoVentaEnProceso(activa) {
    ventaEnProceso = !!activa;

    // Deshabilitamos los puntos de accion que podrian repetir la venta
    // mientras el servidor aun no termino de responder.
    $('#btnFinalizar').prop('disabled', ventaEnProceso);
    $('#btnFinalizarPagoMixto').prop('disabled', ventaEnProceso);
    configurarModalFormaPagoSegunModo();
}

function aplicarFormaPagoPreseleccionada(tipo) {
    const formaPago = normalizarTipoFormaPago(tipo);
    if (!formaPago) return;

    setFormaPagoPreseleccionada({
        id: formaPago,
        nombre: formaPago,
        tipo: formaPago
    });

    actualizarPOSFormaPagoActual({
        tipo: formaPago,
        pagoMixtoEfectivo: 0,
        total: obtenerTotalVenta()
    });

    if (window.POSFormaPagoPrecios && window.POSState?.getLineas) {
        const lineas = window.POSState.getLineas() || [];
        const recalculadas = window.POSFormaPagoPrecios.recalcularCarritoSegunFormaPago(lineas, formaPago, window.POSFormaPagoConfig || {});
        if (recalculadas > 0) {
            window.renderTablaProductos?.(lineas);
            window.recalcularTotal?.();
            window.actualizarEstadoVentaEnCurso?.();
        }
    }

    window.actualizarResumenFormaPagoPOS?.();
    if (window.esEdicionVenta === true && window.POSState?.getLineas) {
        const lineas = window.POSState.getLineas() || [];
        const historicas = lineas.filter(function (linea) {
            return !!linea && linea.esHistorica === true;
        }).length;
        const nuevas = lineas.filter(function (linea) {
            return !!linea && linea.esHistorica !== true && linea.anulado !== true && linea.anulado !== 1 && linea.anulado !== '1' && linea.anulado !== 'true';
        }).length;

        if (historicas > 0 && nuevas === 0) {
            window.Swal?.fire({
                icon: 'info',
                title: 'Forma de pago actualizada',
                text: 'Los productos ya cargados mantienen su precio original. Los nuevos productos usarán la forma de pago seleccionada.'
            });
        }
    }
}

// true si hay OTRO modal activo en el POS: un modal de Bootstrap abierto o un popup de SweetAlert2
// (los toasts no cuentan: no bloquean nada). El modal de forma de pago de preseleccion nunca se
// apila sobre otro modal (pedido explicito del usuario, 2026-09-26).
function hayOtroModalActivoEnPOS() {
    if ($('.modal.show').not('#modalFormaPago').length) return true;
    return !!document.querySelector('.swal2-popup.swal2-show:not(.swal2-toast)');
}

// Devuelve false (sin abrir nada) si hay otro modal activo; true si lo abrio.
window.abrirModalFormaPagoPreseleccion = function () {
    if (hayOtroModalActivoEnPOS()) return false;

    getPOSStateFormaPago()?.setModoFormaPago?.('preseleccion');
    window.preCargarFormaPagoActual?.();
    $('#modalFormaPago').modal('show');
    return true;
};

window.abrirModalFormaPagoFinalizacion = function () {
    getPOSStateFormaPago()?.setModoFormaPago?.('finalizacion');
    window.preCargarFormaPagoActual?.();
    $('#modalFormaPago').modal('show');
};

window.mostrarModalPostVenta = window.mostrarModalPostVenta || function (ventaId, telefonoCliente) {

    const tel = telefonoCliente || '';

    if (!window.PostModal || typeof window.PostModal.openVenta !== 'function') {
        console.error('PostModal no está listo. Revisá orden de carga de scripts.');
        return;
    }

    window.PostModal.openVenta(ventaId, { whatsapp: tel });
};


// ===============================
// AL ABRIR MODAL
// ===============================
$('#modalFormaPago').on('shown.bs.modal', function () {

    totalVentaActual = obtenerTotalVenta(); // ya existente
    totalVentaOriginal = totalVentaActual;
    porcentajeTotalVentaActivo = 0;
    $('#txtPorcentajeTotalVenta').val('').prop('disabled', false);
    $('#modalFormaPago').removeClass('pos-descuento-input-activo');
    actualizarHintDescuentoInput(true);
    $('#bloquePorcentajeTotalVenta').hide();
    bloqueDescuentoAbierto = false;
    // Cobro del saldo (2026-10-21): cada vez que se abre el modal arranca destildado.
    $('#chkCobrarSaldoFp').prop('checked', false);
    $('#chkPagaTodoFp').prop('checked', false);
    $('#txtImporteCobroFp').val('');
    limpiarConteoCobro(); // el conteo de billetes del cobro tampoco sobrevive a reabrir el modal
    resetPagoMixto();
    window.preCargarFormaPagoActual?.();
});

if (window.POSGuard) {
    window.POSGuard.bindModal('#modalFormaPago', 'formaPago');
}

// ===============================
// Atajos: seleccionar forma de pago (GLOBAL)
// ===============================
window.seleccionarFormaPago = function (tipo) {
    // modal abierto?
    if (!$('#modalFormaPago').hasClass('show')) return;
    if (window.POSGuard && !window.POSGuard.isModalOnTop('#modalFormaPago')) return;

    const $btn = getBotonFormaPago(tipo);
    if (!$btn.length) return;
    if ($btn.prop('disabled')) return;

    $btn.trigger('click');
};


// ===============================
// CHECK PAGO MIXTO
// ===============================
$('#chkPagoMixto').on('change', function () {
    if (getModoFormaPagoActual() !== 'finalizacion') {
        this.checked = false;
        return;
    }

    if (this.checked) {

        $('#bloquePagoMixto').slideDown();
        bloquearFormasPagoNoPreseleccionadas();

    } else {

        // Si el foco estaba en un input del bloque que se esconde (el atajo "+" funciona desde
        // cualquier lado), se suelta: sino los atajos 1-6 quedarian bloqueados por el foco.
        const enfocado = document.activeElement;
        if (enfocado && $('#bloquePagoMixto').has(enfocado).length) enfocado.blur();

        $('#bloquePagoMixto').slideUp();
        resetPagoMixto();
        bloquearFormasPagoNoPreseleccionadas();
    }

    actualizarHintPagoMixto();
    actualizarModoCompactoModal();
});

// ===============================
// CLICK FORMA DE PAGO
// ===============================
$('.btn-forma-pago').on('click', function () {

    const tipo = normalizarTipoFormaPago($(this).data('tipo'));
    const modo = getModoFormaPagoActual();
    const esPagoMixto = $('#chkPagoMixto').is(':checked');

    if (modo === 'preseleccion') {
        aplicarFormaPagoPreseleccionada(tipo);
        $('#modalFormaPago').modal('hide');
        setTimeout(function () {
            if ($('.modal.show').length === 0) {
                $('#inputCodigo').trigger('focus');
                const codigoPendiente = String($('#inputCodigo').val() || '').trim();
                if (codigoPendiente) {
                    $('#inputCodigo').trigger('keyup');
                }
            }
        }, 60);
        return;
    }

    // ---------------------------
    // PAGO NORMAL
    // ---------------------------
    if (!esPagoMixto) {

        const finalizarPagoNormal = function () {
            // El % de descuento (si hay) se aplica DESPUES de recalcular por forma de pago:
            // las lineas bonificadas quedan fuera del recalculo (ver puedeRecalcularLinea).
            if (!aplicarDescuentoTotalVentaAntesDeFinalizarSiCorresponde()) return;

            // El cliente paga ahora (2026-10-21): la venta va a Cta. Cte. y `tipo` es la forma del COBRO.
            const cobroSaldo = armarCobroSaldoFormaPago(tipo, false, 0);
            if (cobroSaldo === false) return;

            finalizarVenta({
                formaPago: cobroSaldo ? 'CtaCte' : tipo,
                esPagoMixto: false,
                efectivo: 0,
                idPersona: $('#idPersona').val(),
                cobroSaldo: cobroSaldo
            });
        };

        // Venta nueva con precios distintos por forma de pago: si la forma elegida difiere de la
        // preseleccionada -- o si no hay ninguna (carrito a precio de lista, el cajero cerro el
        // modal inicial con Escape; 2026-09-26) -- recalcular y confirmar antes de guardar
        // (2026-09-25, ver docs/DECISIONS.md).
        const preseleccionada = getFormaPagoPreseleccionada();
        const cambiaFormaPago = !window.esEdicionVenta && requierePreseleccionFormaPago() &&
            (!preseleccionada || !preseleccionada.tipo ||
                normalizarTipoFormaPago(preseleccionada.tipo) !== tipo);

        if (!cambiaFormaPago) {
            finalizarPagoNormal();
            return;
        }

        if (cambioFormaPagoPendiente) return;
        cambioFormaPagoPendiente = true;
        confirmarCambioFormaPagoAlFinalizar(tipo)
            .then(function (confirmado) {
                if (confirmado) finalizarPagoNormal();
            })
            .catch(function (err) {
                console.error('Error al cambiar la forma de pago al finalizar', err);
            })
            .finally(function () {
                cambioFormaPagoPendiente = false;
            });

        return;
    }

    // ---------------------------
    // PAGO MIXTO
    // ---------------------------
    otroTipoPagoSeleccionado = tipo;
    $('#labelOtroPago').text(normalizarNombreFormaPago(tipo));
    // La tarjeta del otro medio toma el color de su boton (ver .fp-mixto-otro en _FormaPagoModal).
    $('#bloquePagoMixto').css('--fp-otro-color', $(this).css('background-color'));
    marcarFormaPagoSeleccionada(tipo);
    actualizarHintPagoMixto();

    // Elegido el 2do medio, el foco pasa a Efectivo: el cajero tipea lo que recibe en efectivo y
    // el resto se completa solo en el otro medio (handlers "input" de abajo); con Tab pasa al
    // input del 2do medio si prefiere cargar ese importe. El timeout deja terminar el slideDown
    // del bloque (si recien se activo el mixto) antes de enfocar.
    setTimeout(function () {
        $('#montoEfectivo').trigger('focus').select();
    }, 60);

    // Sin forma preseleccionada (carrito a precio de lista), el "otro medio" define los precios:
    // se recalcula el carrito con esa forma y se resincroniza el total y el split del mixto.
    // Con preseleccion real este boton ya viene restringido a esa misma forma (ver
    // bloquearFormasPagoNoPreseleccionadas), asi que ahi no hay nada que recalcular.
    const preseleccionadaMixto = getFormaPagoPreseleccionada();
    if (!window.esEdicionVenta && requierePreseleccionFormaPago() &&
        (!preseleccionadaMixto || normalizarTipoFormaPago(preseleccionadaMixto.tipo) !== tipo)) {
        aplicarFormaPagoPreseleccionada(tipo);
        totalVentaOriginal = Number(obtenerTotalVenta() || 0);
        actualizarTotalConDescuento();
    }
});

// ===============================
// CALCULO AUTOMATICO
// ===============================
$('#montoEfectivo').on('input', function () {

    const efectivo = parseFloat(this.value) || 0;
    let restante = objetivoPagoMixto() - efectivo;
    if (restante < 0) restante = 0;

    $('#montoOtroPago').val(restante.toFixed(2));
});

$('#montoOtroPago').on('input', function () {

    const otro = parseFloat(this.value) || 0;
    let restante = objetivoPagoMixto() - otro;
    if (restante < 0) restante = 0;

    $('#montoEfectivo').val(restante.toFixed(2));
});

// ===============================
// FINALIZAR PAGO MIXTO
// ===============================
$('#btnFinalizarPagoMixto').on('click', function () {

    if (!otroTipoPagoSeleccionado) {
        Swal.fire({
            icon: 'info',
            title: 'Forma de pago',
            text: 'Seleccione la segunda forma de pago'
        });
        return;
    }

    const valorEfectivo = ($('#montoEfectivo').val() || '').trim();
    const valorOtro = ($('#montoOtroPago').val() || '').trim();
    const efectivo = parseFloat(valorEfectivo) || 0;
    const otro = parseFloat(valorOtro) || 0;

    if (!valorEfectivo || !valorOtro || efectivo <= 0 || otro <= 0) {
        Swal.fire({
            icon: 'warning',
            title: 'Pago mixto incompleto',
            text: 'Debe ingresar ambos importes y los dos deben ser mayores a cero.'
        });
        return;
    }

    const objetivo = objetivoPagoMixto();
    if ((efectivo + otro).toFixed(2) !== objetivo.toFixed(2)) {
        Swal.fire({
            icon: 'warning',
            title: 'Importes incorrectos',
            text: cobroSaldoTildado() ? 'La suma no coincide con el importe que paga el cliente' : 'La suma no coincide con el total'
        });
        return;
    }

    if (!aplicarDescuentoTotalVentaAntesDeFinalizarSiCorresponde()) return;

    // El cliente paga ahora: la venta va a Cta. Cte. y el pago mixto describe el COBRO (dos cobros en el servidor).
    const cobroSaldo = armarCobroSaldoFormaPago(otroTipoPagoSeleccionado, true, efectivo);
    if (cobroSaldo === false) return;

    finalizarVenta({
        formaPago: cobroSaldo ? 'CtaCte' : otroTipoPagoSeleccionado,
        esPagoMixto: cobroSaldo ? false : true,
        efectivo: cobroSaldo ? 0 : efectivo,
        idPersona: $('#idPersona').val(),
        cobroSaldo: cobroSaldo
    });
});


// ===============================
// FINALIZAR VENTA (POST)
// ===============================
function parseNumeroPOS(value) {
    let s = String(value ?? '').trim();
    s = s.replace(/[^0-9,.\-]/g, '');

    const hasComma = s.includes(',');
    const hasDot = s.includes('.');

    if (hasComma && hasDot) {
        s = s.replace(/\./g, '').replace(',', '.');
    } else if (hasComma) {
        s = s.replace(',', '.');
    }

    const n = parseFloat(s);
    return Number.isFinite(n) ? n : NaN;
}

function getMensajeErrorFinalizarVenta(resp) {
    const msg = resp?.msg || '';
    return msg || 'No se pudo finalizar la venta';
}

function esLineaAnuladaPOS(linea) {
    return linea && (linea.anulado === true || linea.anulado === 1 || linea.anulado === '1' || linea.anulado === 'true');
}

function finalizarVenta(data) {

    if (ventaEnProceso) return;
    if (window.POSGuard && !window.POSGuard.startAction('venta:finalizar')) return;

    const lineasParaFinalizar = window.POSState?.getLineas?.() || window.lineasVenta || [];

    if (!lineasParaFinalizar.length) {
        Swal.fire({
            icon: 'warning',
            title: 'Venta vacía',
            text: 'No hay productos cargados en la venta'
        });
        window.POSFinalizandoVenta = false;
        window.POSGuard?.endAction('venta:finalizar');
        return;
    }

    // Producto pesado todavia en pantalla sin agregar al confirmar el cobro: se registra como advertencia.
    // Cancelar Venta (omitirPostVenta) no cuenta.
    if (!data.omitirPostVenta) window.POSProductoPendiente?.alFinalizarVenta?.();

    window.POSFinalizandoVenta = true;
    window.POSVentaFinalizada = false;
    setEstadoVentaEnProceso(true);

    const lineasPayload = lineasParaFinalizar.map(l => ({
        Codigo: l.codigo,
        CantKg: parseNumeroPOS(l.cant),
        PrecioKg: parseNumeroPOS(l.precio),
        Bonificacion: parseNumeroPOS(l.bonificacion) || 0,
        Estado: (esLineaAnuladaPOS(l) ? 1 : 0),
        IndexAnulado: Number.isFinite(parseInt(l.indexAnulado, 10)) ? parseInt(l.indexAnulado, 10) : -1,
        Balanza: l.balanza,
        // Tara de balanza con que se peso (2026-12-09, docs/DECISIONS.md "Taras de balanza"); null sin tara.
        TaraKg: Number(l.taraKg) > 0 ? Number(l.taraKg) : null,
        // Pesada de la balanza de la que salio (historial de pesadas, 2026-12-26).
        IdPesada: l.idPesada || null,
        IdExpendio: parseInt(l.idExpendio, 10) || 0
    }));

    const lineaInvalida = lineasPayload.find(l =>
        l.Estado !== 1 && (
            !l.Codigo ||
            !Number.isFinite(l.CantKg) || l.CantKg < 0.010 ||
            !Number.isFinite(l.PrecioKg) || l.PrecioKg <= 0
        )
    );

    if (lineaInvalida) {
        Swal.fire({
            icon: 'error',
            title: 'Error',
            text: 'Hay una línea de venta con cantidad, precio o código inválido. Vuelva a cargar el producto.'
        });
        window.POSFinalizandoVenta = false;
        window.POSVentaFinalizada = false;
        setEstadoVentaEnProceso(false);
        window.POSGuard?.endAction('venta:finalizar');
        if (data.omitirPostVenta) {
            window.POSCancelacionEnCurso = false;
            $(document).trigger('ventaCancelacion:error');
        }
        return;
    }

    const payload = {
        idVenta: parseInt($('#idVentaEditar').val(), 10) || 0,
        fechaVenta: ($('#fechaVenta').val() || null),
        formaPago: data.formaPago,
        esPagoMixto: data.esPagoMixto,
        efectivo: data.efectivo,
        idPersona: data.idPersona,
        idSucursalPOS: parseInt($('#idSucursalPOS').val(), 10) || 0,
        soloFormaPago: !!window.POSModo?.soloFormaPago,
        // Venta abierta desde el menu Ventas (permiso "Ventas: Ver y modificar"): el servidor lo revalida.
        desdeVentas: !!window.POSModo?.desdeVentas,
        Observaciones: window.POSState?.getObservaciones?.() || '',
        listaExpendios: window.POSState?.getListaExpendios?.() || [],
        lineasVenta: lineasPayload,
        posInstanceId: window.POSModo?.instanceId || '',
        // Token del carrito: hace la finalizacion idempotente (clave unica del POS sin conexion y, si el resguardo de
        // ventas en curso esta activo, marca esa venta como FINALIZADA). Con el resguardo apagado tambien viaja, y cambia
        // si cambia el carrito (ver pos-borrador.js). null al modificar una venta o cobrar una ya hecha.
        clientId: window.POSBorrador?.getClientId?.() || null,
        // Segunda vuelta de "esta venta es de una caja ya cerrada": el usuario ya confirmo (caja-cerrada-confirm.js).
        confirmarCajaCerrada: !!data.confirmarCajaCerrada,
        // El cliente paga ahora (2026-10-21): cobro que se registra junto con la venta (ver armarCobroSaldoFormaPago).
        // Con esto formaPago/esPagoMixto/efectivo de arriba son los de la venta (Cta. Cte., sin mixto).
        cobroSaldo: data.cobroSaldo || null
    };
    // Cobro con Mercado Pago Point tipeado a mano ("Ingresé el cobro manualmente", pos-point.js): solo en ese caso viaja.
    if (data.pointManual) payload.pointManual = data.pointManual;

    // El filtro global de antiforgery (Web/Filters/ValidateAppAntiForgeryTokenAttribute.cs) exige el token
    // en el form o en el header RequestVerificationToken. Como este POST manda JSON crudo, Request.Form
    // queda vacio y hay que mandarlo a mano en el header (el auto-inject de modal-request-loading.js
    // no llega a tiempo/no corre en algunos flujos de navegacion del POS y el server devuelve 400 siempre).
    const tokenAntiForgeryFinalizar = document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')?.value
        || document.querySelector('input[name="__RequestVerificationToken"]')?.value
        || '';

    // Respuesta de "guardar venta". Con nombre (2026-12-15) porque tambien la usa el cobro con Point: venta aprobada en el
    // Point (la creo el servidor) o venta rechazada antes de mandar el cobro.
    const manejarRespuestaFinalizar = function (resp) {

            // La venta pertenece a una caja YA CERRADA y el cambio la deja inconsistente: el servidor pide confirmar
            // (no guardo nada). Se libera el estado "en proceso" y, si el usuario confirma, se reenvia con el flag.
            if (window.CajaCerradaConfirm && window.CajaCerradaConfirm.esConfirmacion(resp)) {
                window.POSFinalizandoVenta = false;
                window.POSVentaFinalizada = false;
                setEstadoVentaEnProceso(false);
                window.POSGuard?.endAction('venta:finalizar');

                window.CajaCerradaConfirm.manejar(
                    resp,
                    function () { finalizarVenta(Object.assign({}, data, { confirmarCajaCerrada: true })); },
                    {
                        onCancelar: function () {
                            if (data.omitirPostVenta) {
                                window.POSCancelacionEnCurso = false;
                                $(document).trigger('ventaCancelacion:error');
                            }
                        }
                    }
                );
                return;
            }

            // La caja del vendedor ya esta cerrada (se la cerraron desde otra terminal): en vez del error generico, el POS
            // corta la venta, la resguarda y pide abrir caja de nuevo (pos-caja-vigilante.js). Se libera el estado "en
            // proceso" como en cualquier rechazo; el corte vuelve a marcar POSFinalizandoVenta para frenar los latidos.
            if (!resp.ok && resp.cajaCerrada === true && window.POSCajaVigilante) {
                window.POSFinalizandoVenta = false;
                window.POSVentaFinalizada = false;
                setEstadoVentaEnProceso(false);
                window.POSGuard?.endAction('venta:finalizar');
                if (data.omitirPostVenta) {
                    window.POSCancelacionEnCurso = false;
                    $(document).trigger('ventaCancelacion:error');
                }
                window.POSCajaVigilante.cortarPorCajaCerrada();
                return;
            }

            if (!resp.ok) {
                Swal.fire({
                    icon: 'error',
                    title: 'Error',
                    text: getMensajeErrorFinalizarVenta(resp)
                });
                window.POSFinalizandoVenta = false;
                window.POSVentaFinalizada = false;
                setEstadoVentaEnProceso(false);
                window.POSGuard?.endAction('venta:finalizar');
                if (data.omitirPostVenta) {
                    window.POSCancelacionEnCurso = false;
                    $(document).trigger('ventaCancelacion:error');
                }
                return;
            }


            // ✅ Venta OK
            window.POSFinalizandoVenta = true;
            window.POSVentaFinalizada = true;
            window.desactivarAvisoSalidaPOS?.();
            window.POSDraft?.clear?.();

            const ventaId = resp.ventaId;
            const tel = resp.whatsapp || ''; // o de donde lo saques

            if (data.omitirPostVenta) {
                window.POSCancelacionEnCurso = false;
                setEstadoVentaEnProceso(false);
                window.POSGuard?.endAction('venta:finalizar');
                // Con una compra o carga minimizada no se recarga (se perderian): la venta se limpia en el lugar (2026-11-24).
                if (window.POSNuevaVenta?.hayCargasEnCurso?.()) {
                    window.POSNuevaVenta.reiniciarSinRecargar();
                } else if (typeof window.resetPOSDespuesDeFinalizar === 'function') {
                    window.resetPOSDespuesDeFinalizar();
                } else {
                    window.POSState?.clear?.();
                    window.location.href = (window.AppUrls && window.AppUrls.ventasPos) || (window.api && window.api.venta && window.api.venta.pos) || baseUrl;
                }
                return;
            }

            if (payload.idVenta > 0) {
                if (window.POSModo?.soloFormaPago) {
                    window.POSSoloFormaPagoGuardado = true;
                }
                const $fpEdicion = $('#modalFormaPago');
                $fpEdicion.find(':focus').trigger('blur');
                if (document.activeElement) document.activeElement.blur();
                $fpEdicion.modal('hide');

                Swal.fire({
                    icon: 'success',
                    title: 'Venta actualizada',
                    text: 'Los cambios se guardaron correctamente.'
                }).then(function () {
                    // Abierta desde un panel de la pantalla dividida: se avisa (el detalle del panel se recarga) y esta ventana se cierra sola.
                    if (window.PosEdicionDesdePanel.alTerminar(true)) return;
                    const returnUrl = window.POSModo?.returnUrl || $('#returnUrlPOS').val() || '';
                    if (returnUrl) {
                        // Vuelve a la misma pestaña de POS (2026-10-20): el pagehide no debe borrar al operador de la
                        // cuenta de produccion (window.PosEsMismaPestana, ver POS.cshtml).
                        if (window.PosEsMismaPestana?.(returnUrl)) window.PosConservarOperadorAlSalir = true;
                        window.location.href = returnUrl;
                        return;
                    }

                    window.location.href = api.venta.detalle + '?id=' + encodeURIComponent(ventaId);
                });

                hayVentaEnCurso = false;
                window.POSGuard?.endAction('venta:finalizar');
                setEstadoVentaEnProceso(false);
                return;
            }

            // Cobro junto con la venta (2026-10-21): el post-venta lo necesita para el ticket (ids de los cobros) y la
            // factura obligatoria se decide con la forma de pago del COBRO (la venta quedo en Cta. Cte., que no la exige).
            window.POSCobroTrasVenta = payload.cobroSaldo ? { ventaId: ventaId, cobros: resp.cobros || [] } : null;
            const formaPagoParaFactura = payload.cobroSaldo ? payload.cobroSaldo.formaPago : payload.formaPago;

            const $fp = $('#modalFormaPago');
            // Pago mixto con parte en efectivo (de la venta o, con cobro, del cobro): el parametro formasPagoFacturaAutomatica
            // decide si ese efectivo tambien abre la factura (formaPagoParaFactura es solo la otra parte).
            const conEfectivo = payload.cobroSaldo
                ? (payload.cobroSaldo.esMixto === true && Number(payload.cobroSaldo.efectivo) > 0)
                : (payload.esPagoMixto === true && Number(payload.efectivo) > 0);
            const requiereFacturaAutomatica = window.VentasFacturaModal
                && typeof window.VentasFacturaModal.requiereFacturaAutomatica === 'function'
                && window.VentasFacturaModal.requiereFacturaAutomatica(formaPagoParaFactura, conEfectivo);

            // 1) Sacar el foco de adentro ANTES de ocultar (evita el warning)
            $fp.find(':focus').trigger('blur');
            if (document.activeElement) document.activeElement.blur();

            // 2) Cuando el modal terminó de ocultarse, recién ahí abrimos PostVenta. Si ya estaba oculto (cobro con
            //    Point: el modal de forma de pago se cerro al abrir el del Point) se sigue enseguida.
            const siguientePasoVenta = function () {
                if (requiereFacturaAutomatica && window.VentasFacturaModal && typeof window.VentasFacturaModal.abrir === 'function') {
                    window.VentasFacturaModal.abrir(ventaId, { facturaObligatoria: true });
                    return;
                }

                window.mostrarModalPostVenta(ventaId, tel);
            };
            if ($fp.hasClass('show')) $fp.one('hidden.bs.modal', siguientePasoVenta);
            else siguientePasoVenta();

            // La venta quedo en Cta. Cte. pero el cobro no se pudo registrar: se avisa para que el cajero lo cargue por
            // F2 (Cuenta corriente). Se muestra al cerrarse el modal de forma de pago, encima del post-venta.
            if (payload.cobroSaldo && resp.cobroError) {
                $fp.one('hidden.bs.modal', function () {
                    if (!window.Swal) return;
                    window.Swal.fire({
                        icon: 'warning',
                        title: 'La venta se registró, pero el cobro no',
                        text: 'La venta quedó en Cta. Cte. ' + resp.cobroError + ' Registrá el cobro desde F2 (Cuentas corrientes).'
                    });
                });
            }

            // 3) Ocultar modal forma pago
            $fp.modal('hide');

            hayVentaEnCurso = false;
    };

    // Mercado Pago Point (etapa 3, 2026-12-15): con Points habilitados en la sucursal y forma Debito/Credito/Qr, la venta
    // NO se guarda aca: se cobra con el Point (pos-point.js) y la crea el servidor cuando el pago se aprueba. Sin Points
    // (window.POSPoint no cargado o sin ninguno habilitado) sigue exactamente como siempre.
    if (!data.pointManual && !data.omitirPostVenta && window.POSPoint && window.POSPoint.aplica(payload)) {
        window.POSPoint.cobrar(payload, data, {
            alAprobar: function (resp) { manejarRespuestaFinalizar(resp); },
            // No se cobro (o se vuelve a formas de pago): se libera como en cualquier rechazo; el carrito queda intacto.
            liberar: function () {
                window.POSFinalizandoVenta = false;
                window.POSVentaFinalizada = false;
                setEstadoVentaEnProceso(false);
                window.POSGuard?.endAction('venta:finalizar');
            },
            rechazo: function (resp) {
                $('#modalFormaPago').modal('show');
                manejarRespuestaFinalizar(resp);
            },
            guardarManual: function (pointManual) {
                finalizarVenta(Object.assign({}, data, { pointManual: pointManual }));
            }
        });
        return;
    }

    $.ajax({
        url: payload.idVenta > 0 ? api.venta.modificar : api.venta.finalizar,
        type: 'POST',
        contentType: 'application/json',
        dataType: 'json', // 🔥 CLAVE
        headers: { RequestVerificationToken: tokenAntiForgeryFinalizar },
        data: JSON.stringify(payload),

        success: manejarRespuestaFinalizar,

        error: function (xhr) {
            // POS sin conexion (2026-11-27): si Finalizar no llego al servidor (sin red o proxy caido) y la PC esta preparada,
            // se ofrece seguir con ESTA venta sin conexion (pos-offline-online.js la lleva con su mismo clientId).
            const sinServidor = xhr.status === 0 || xhr.status === 502 || xhr.status === 503 || xhr.status === 504;
            const ofrecerSinConexion = sinServidor && !payload.cobroSaldo
                && window.PosOfflineOnline && window.PosOfflineOnline.disponible();
            Swal.fire({
                icon: 'error',
                title: 'Error',
                text: getMensajeErrorFinalizarVenta(xhr.responseJSON) || 'Error del servidor',
                showDenyButton: !!ofrecerSinConexion,
                denyButtonText: 'Seguir sin conexión con esta venta'
            }).then(function (r) {
                if (!r.isDenied) return;
                const $modalFp = $('#modalFormaPago');
                if (!$modalFp.hasClass('show')) { window.PosOfflineOnline.pasarASinConexion(); return; }
                $modalFp.one('hidden.bs.modal', function () { window.PosOfflineOnline.pasarASinConexion(); });
                $modalFp.modal('hide');
            });
            window.POSFinalizandoVenta = false;
            window.POSVentaFinalizada = false;
            setEstadoVentaEnProceso(false);
            window.POSGuard?.endAction('venta:finalizar');
            if (data.omitirPostVenta) {
                window.POSCancelacionEnCurso = false;
                $(document).trigger('ventaCancelacion:error');
            }
        }
    });

}


// ===============================
// RESET MIXTO
// ===============================
function resetPagoMixto() {

    otroTipoPagoSeleccionado = null;
    limpiarSeleccionFormaPago();

    $('#chkPagoMixto').prop('checked', false);
    $('#montoEfectivo').val('');
    $('#montoOtroPago').val('');
    $('#labelOtroPago').text('Otro Medio');
    $('#bloquePagoMixto').css('--fp-otro-color', '');
    actualizarHintPagoMixto();
    actualizarModoCompactoModal();

    if (!ventaEnProceso) {
        bloquearFormasPagoNoPreseleccionadas();
        $('#chkPagoMixto').prop('disabled', getModoFormaPagoActual() !== 'finalizacion');
        $('#btnFinalizarPagoMixto').prop('disabled', false);
    }
}

// ===============================
// LEYENDA DEL PAGO MIXTO Y MODO COMPACTO (2026-09-30, pedido explicito del usuario -- ver
// docs/DECISIONS.md "Modal Forma de Pago: atajo + para Pago Mixto")
// ===============================
// Texto chico junto al interruptor: sin mixto muestra el atajo; con mixto guia al cajero (el mixto
// SIEMPRE es Efectivo + otro medio, asi que lo unico que se elige es el "otro").
function actualizarHintPagoMixto() {
    const $lbl = $('#lblAtajoPagoMixto');
    if (!$lbl.length) return;

    const explicacion = 'El pago mixto siempre incluye Efectivo: elegí la otra forma de pago.';
    let texto;
    let guia = true;
    if (!$('#chkPagoMixto').is(':checked')) {
        texto = 'Atajo: presioná "+"';
        guia = false;
    } else if (!otroTipoPagoSeleccionado) {
        texto = 'Elegí la forma de pago además de Efectivo (el pago mixto siempre incluye Efectivo)';
    } else {
        texto = 'Ingresá el efectivo recibido: el resto se completa en ' +
            normalizarNombreFormaPago(otroTipoPagoSeleccionado);
    }

    // Enfasis de los botones (2026-10-01): mientras falta elegir el 2do medio, los elegibles brillan
    // y el resto se apaga; ya elegido, el elegido (.active) queda como protagonista (ver CSS en
    // _FormaPagoModal.cshtml). Este metodo ya se llama en cada transicion del mixto.
    const mixtoActivo = $('#chkPagoMixto').is(':checked');
    $('#modalFormaPago')
        .toggleClass('pos-mixto-eligiendo', mixtoActivo && !otroTipoPagoSeleccionado)
        .toggleClass('pos-mixto-elegido', mixtoActivo && !!otroTipoPagoSeleccionado);

    $lbl.text(texto)
        .toggleClass('text-muted', !guia)
        .toggleClass('text-primary', guia)
        .attr('title', guia ? explicacion : 'Activa o desactiva el pago mixto (Efectivo + otra forma de pago)');
}

// Modo compacto del modal (botones en una linea, campos lado a lado): activo si hay descuento
// desplegado, pago mixto activo O el cobro del saldo tildado ("El cliente paga ahora", 2026-10-29: el bloque
// del importe empujaba "Total de la Venta" fuera de la vista), para que no haga falta scrollear.
function actualizarModoCompactoModal() {
    const compacto = bloqueDescuentoAbierto || $('#chkPagoMixto').is(':checked') || cobroSaldoTildado();
    $('#modalFormaPago').toggleClass('pos-modal-compacto', compacto);
}

// ===============================
// BONIFICACION POR % A TODOS (2026-09-06, pedido explicito del usuario -- ver docs/DECISIONS.md)
// ===============================
// Solo se ofrece si NINGUN producto del carrito ya tiene su propia bonificacion (evita mezclar
// una bonificacion por linea con una global, que daria un resultado ambiguo/incorrecto).
function hayLineasBonificadasEnCarrito() {
    return (window.POSState?.getLineas?.() || []).some(function (linea) {
        return linea && !linea.anulado && Math.abs(Number(linea.bonificacion) || 0) > 0.0001;
    });
}

// totalVentaActual pasa a ser el monto A COBRAR (con el % ya restado/sumado si esta activo) --
// el resto del archivo (division de pago mixto, validacion de suma) ya lo usaba para eso, sin
// cambios ahi.
//
// Diseño 2026-09-07 (reemplaza al del dia anterior, pedido explicito del usuario tras verlo
// confuso -- ver docs/DECISIONS.md): "Total de la Venta" (azul, #totalVenta) pasa a mostrar
// SIEMPRE el monto real a cobrar -- con descuento/recargo si hay uno activo, o el total tal cual
// si no. El verde (#lblTotalConDescuentoTotalVenta) ya NO muestra el total resultante -- muestra
// el MONTO del descuento/recargo en si (la diferencia). Ej: total $10, 10% de descuento -> verde
// "$1", azul "$9".
// Cuadro "Si elegis Cta. Cte. (4), el saldo queda: ..." bajo los botones (2026-10-19, ver docs/DECISIONS.md
// "Finalizar venta: saldo que quedaria con Cta. Cte."). Un clic en un boton de forma de pago FINALIZA la venta,
// asi que el cajero tiene que ver ANTES lo que le pasa a la cuenta del cliente si toca Cta. Cte.: el saldo que le
// queda = saldo actual - esta venta (una venta a cta cte genera un Debito por su importe). Sirve igual con deuda
// ("$ X DEBE", rojo, saldo actual + venta) que con saldo a favor ("$ X A FAVOR", azul, saldo actual - venta; si el
// a favor no alcanza queda "DEBE" por la diferencia). Usa el total vigente (totalVentaActual: con descuento o
// recargo si hay uno activo). El saldo y la formula los pone Ventas/POS.cshtml (obtenerSaldoParaTotalPOS ya aplica
// Consumidor Final, cuenta reservada, saldo chico y la venta en edicion; calcularSaldoResultantePOS); si esas
// funciones no existen el cuadro queda oculto. Tambien queda oculto al preseleccionar la forma de pago (todavia no
// hay total real) y cuando el boton Cta. Cte. no se puede usar (Pago Mixto no admite Cta. Cte., o en una edicion
// el boton esta bloqueado por la forma preseleccionada): por eso se vuelve a calcular al final de
// bloquearFormasPagoNoPreseleccionadas, y POS.cshtml la llama cuando llega el saldo con el modal ya abierto.
//
// Cobro del saldo junto con la venta (2026-10-21, ver docs/DECISIONS.md "Cobrar el saldo del cliente al finalizar la
// venta"): si con esta venta el cliente quedaria DEBIENDO, el mismo cuadro ofrece el switch "El cliente paga ahora".
// Tildado, la venta va sola a Cta. Cte. (su boton queda inhabilitado, tecla 4 incluida), la forma de pago que se toca
// es la del COBRO y el cuadro pasa a decir cuanto debe en total con esta venta; debajo, el importe que paga, "Paga
// todo" y lo que le queda a la cuenta. Con Pago Mixto el cuadro del saldo se oculta (Cta. Cte. no admite mixto) pero
// el switch sigue disponible: el mixto reparte el importe del cobro (dos cobros: Efectivo + otro medio).
const TITULO_SALDO_CTACTE = 'Si elegís Cta. Cte. (4), el saldo queda:';
const TITULO_SALDO_CON_COBRO = 'Con esta venta el cliente debe en total:';
let actualizandoImporteCobro = false;

function cobroSaldoTildado() {
    return $('#chkCobrarSaldoFp').is(':checked');
}

// Con el cobro tildado la venta ya va a Cta. Cte.: ese boton no se puede usar como forma de cobro.
function aplicarBloqueoCobroSaldo() {
    if (cobroSaldoTildado()) {
        $('.btn-forma-pago[data-tipo="CtaCte"]').prop('disabled', true);
    }
}

// Deuda con la que quedaria el cliente con esta venta a Cta. Cte. (0 si no queda debiendo).
function deudaTrasVentaFormaPago() {
    const saldo = typeof window.obtenerSaldoParaTotalPOS === 'function' ? window.obtenerSaldoParaTotalPOS() : null;
    if (saldo === null || typeof window.calcularSaldoResultantePOS !== 'function') return 0;
    const resultado = window.calcularSaldoResultantePOS(Number(totalVentaActual) || 0, saldo);
    return resultado.estado === 'debe' ? resultado.monto : 0;
}

// Importe que el cliente paga: con "Paga todo" la deuda mostrada (el servidor la recalcula con el saldo real); si
// no, lo tipeado. El campo usa la mascara es-AR: getRawValue lo devuelve sin puntos de miles ("1234,5").
function importeCobroFormaPago() {
    if ($('#chkPagaTodoFp').is(':checked')) return deudaTrasVentaFormaPago();
    const crudo = window.MoneyInputMask ? window.MoneyInputMask.getRawValue('#txtImporteCobroFp') : ($('#txtImporteCobroFp').val() || '');
    const importe = parseNumeroPOS(crudo);
    return Number.isFinite(importe) && importe > 0 ? importe : 0;
}

// ---- Contador de billetes en el cobro (2026-11-02, ver docs/DECISIONS.md "Contador de billetes en el cobro junto
// con la venta") ----
// El "$" junto al importe abre la calculadora de billetes (calculadora-billetes.js). Al aceptar deja el total en el
// campo oculto #fpImporteContadoFp y el detalle en #fpConteoBilletesCobro; de ahi el total pasa al importe que paga y
// el detalle se resume debajo. El detalle solo viaja con el cobro (data.cobroSaldo.conteoBilletes) si sigue valiendo:
// importe igual a lo contado, cobro simple y en Efectivo (el servidor lo vuelve a verificar: ConteoAGuardar).
//
// Total con el que se armo el detalle que hay en pantalla (null = no hay detalle). Si despues el importe se cambia a
// mano, el detalle deja de valer.
let importeDelConteoCobro = null;
// La calculadora se abrio desde este modal: al cerrarse hay que devolver el foco al importe (ella lo manda a
// #inputCodigo, que queda detras del modal).
let contadorCobroAbierto = false;

function conteoCobroTexto() {
    return ($('#fpConteoBilletesCobro').val() || '').trim();
}

// Detalle listo para enviar: '' si no hay, si el importe ya no coincide con lo contado o si es "Paga todo".
function conteoCobroVigente() {
    const conteo = conteoCobroTexto();
    if (!conteo || importeDelConteoCobro === null) return '';
    if ($('#chkPagaTodoFp').is(':checked')) return '';
    return Math.abs(importeCobroFormaPago() - importeDelConteoCobro) < 0.005 ? conteo : '';
}

// "1 x $20.000 · 4 x $2.000 · Monedas $ 2.000,00" a partir de las lineas del conteo (sin la linea TOTAL: el total
// se muestra aparte). Lineas del formato de calculadora-billetes.js -> buildDetalleLineas.
function resumirConteoCobro(conteo) {
    return conteo.split(/\r?\n/)
        .map(function (linea) { return linea.trim(); })
        .filter(function (linea) { return linea && !/^TOTAL/i.test(linea); })
        .map(function (linea) { return linea.split(' = ')[0].replace(/^Monedas:/, 'Monedas'); })
        .join(' · ');
}

function actualizarResumenConteoCobro() {
    const conteo = conteoCobroTexto();
    const $resumen = $('#fpCobroConteoResumen');
    if (!conteo || importeDelConteoCobro === null) {
        $resumen.addClass('d-none');
        return;
    }

    const contado = '$ ' + formatearImporteFormaPago(importeDelConteoCobro);
    const mixto = $('#chkPagoMixto').is(':checked');
    const vigente = conteoCobroVigente() !== '';
    let estado;
    if (!vigente) {
        estado = 'El importe ya no coincide con lo contado (' + contado + '): el detalle no se guarda.';
    } else if (mixto) {
        estado = 'En Pago Mixto el detalle no se guarda.';
    } else {
        estado = 'El detalle se guarda en el cobro si paga en Efectivo (1).';
    }

    $('#fpCobroConteoDetalle').text('Billetes contados: ' + resumirConteoCobro(conteo) + ' = ' + contado);
    $('#fpCobroConteoEstado').text(estado);
    $resumen.toggleClass('fp-cobro-conteo--aviso', !vigente || mixto).removeClass('d-none');
}

function limpiarConteoCobro() {
    $('#fpConteoBilletesCobro').val('');
    $('#fpImporteContadoFp').val('');
    importeDelConteoCobro = null;
    actualizarResumenConteoCobro();
}

function actualizarDetalleCobroSaldo(deuda) {
    const tildado = cobroSaldoTildado();
    actualizarModoCompactoModal(); // el cobro tildado achica el modal (igual que Pago Mixto)
    $('#fpCobroSaldoDetalle').toggleClass('d-none', !tildado);
    $('#fpCobroAvisoCtaCte').toggleClass('d-none', !tildado);
    $('#fpSaldoCtaCteTitulo').text(tildado ? TITULO_SALDO_CON_COBRO : TITULO_SALDO_CTACTE);
    $('#lblAtajoCobrarSaldo').text(tildado ? 'Atajo: presioná "C" para quitarlo' : 'Atajo: presioná "C"');
    if (!tildado) return;

    // Por que el pago va a la cuenta corriente: la venta queda a Cta. Cte. y el cobro se asienta contra esa deuda.
    $('#fpCobroAvisoCtaCte').text('La venta ($ ' + formatearImporteFormaPago(totalVentaActual) + ') y el pago van a la cuenta corriente del cliente: ' +
        'la venta se suma a su deuda y lo que paga ahora se le descuenta. Cta. Cte. queda inhabilitado; ' +
        'el botón que elijas indica solo con qué paga (en Pago Mixto, como dos cobros).');

    const pagaTodo = $('#chkPagaTodoFp').is(':checked');
    const $importe = $('#txtImporteCobroFp');
    if (pagaTodo) {
        // Lo completa el sistema: el campo queda de solo lectura con la deuda (se dispara 'input' para que la
        // mascara resincronice su estado interno; el guard evita que el propio handler vuelva a entrar).
        actualizandoImporteCobro = true;
        $importe.val(formatearImporteFormaPago(deuda));
        $importe.get(0)?.dispatchEvent(new Event('input', { bubbles: true }));
        actualizandoImporteCobro = false;
    }
    $importe.prop('readonly', pagaTodo || ventaEnProceso);
    // Con "Paga todo" el importe lo pone el sistema: no se cuenta ni se carga a mano.
    $('#btnContarBilletesCobroFp').prop('disabled', pagaTodo || ventaEnProceso);
    $('#chkCobrarSaldoFp, #chkPagaTodoFp').prop('disabled', ventaEnProceso);

    // Lo que le queda a la cuenta del cliente despues de cobrar: es lo que no se puede equivocar.
    const importe = importeCobroFormaPago();
    const queda = Math.round((deuda - importe) * 100) / 100;
    let texto;
    let clase = '';
    if (!(importe > 0)) {
        texto = 'Ingresá el importe que paga el cliente';
        clase = 'fp-cobro-queda--aviso';
    } else if (queda > 0) {
        texto = 'Le queda debiendo $ ' + formatearImporteFormaPago(queda);
        clase = 'fp-cobro-queda--debe';
    } else if (queda < 0) {
        texto = 'Paga de más: le queda a favor $ ' + formatearImporteFormaPago(-queda);
        clase = 'fp-cobro-queda--favor';
    } else {
        texto = 'La cuenta queda en $ 0,00';
    }
    $('#fpCobroSaldoQueda').removeClass('fp-cobro-queda--debe fp-cobro-queda--favor fp-cobro-queda--aviso')
        .addClass(clase).text(texto);
    actualizarResumenConteoCobro();
}

function actualizarSaldoCtaCteFormaPago() {
    const $box = $('#fpSaldoCtaCteBox');
    if (!$box.length) return;

    const saldo = typeof window.obtenerSaldoParaTotalPOS === 'function' ? window.obtenerSaldoParaTotalPOS() : null;
    const total = Number(totalVentaActual) || 0;
    if (getModoFormaPagoActual() !== 'finalizacion' || saldo === null ||
        typeof window.calcularSaldoResultantePOS !== 'function' || !(total > 0)) {
        // Sin saldo para informar (otro cliente, Consumidor Final, error de red...) no hay cobro posible.
        if (cobroSaldoTildado()) {
            $('#chkCobrarSaldoFp').prop('checked', false);
            bloquearFormasPagoNoPreseleccionadas(); // rehabilita Cta. Cte. y vuelve a llamar a esta funcion
            return;
        }
        $('#fpCobroSaldoWrap').addClass('d-none');
        actualizarDetalleCobroSaldo(0);
        $box.addClass('d-none');
        return;
    }

    const resultado = window.calcularSaldoResultantePOS(total, saldo);
    const aFavor = saldo > 0;
    const deuda = resultado.estado === 'debe' ? resultado.monto : 0;

    // El cobro necesita deuda tras la venta y caja abierta (lo decide POS.cshtml con POSCobroSaldoDisponible); no
    // aplica al modificar una venta ni a "solo forma de pago". Si deja de corresponder estando tildado (un descuento
    // que deja saldo a favor, otro cliente) se destilda solo y se rehabilitan las formas de pago.
    const cobroPosible = window.POSCobroSaldoDisponible === true && window.esEdicionVenta !== true &&
        !(window.POSModo && window.POSModo.soloFormaPago === true) && deuda > 0;
    if (!cobroPosible && cobroSaldoTildado()) {
        $('#chkCobrarSaldoFp').prop('checked', false);
        bloquearFormasPagoNoPreseleccionadas(); // vuelve a llamar a esta funcion, ya destildado
        return;
    }
    $('#fpCobroSaldoWrap').toggleClass('d-none', !cobroPosible);
    // En modo compacto el cuadro del saldo y el del cobro van lado a lado (CSS en _FormaPagoModal.cshtml).
    $box.toggleClass('fp-saldo-con-cobro', cobroPosible);

    // Con el cobro tildado Cta. Cte. esta inhabilitado a proposito pero el cuadro tiene que seguir visible.
    const ctaCteDisponible = cobroSaldoTildado() || !$('.btn-forma-pago[data-tipo="CtaCte"]').prop('disabled');
    $('#fpSaldoCtaCte').toggleClass('d-none', !ctaCteDisponible);
    if (!ctaCteDisponible && !cobroPosible) {
        $box.addClass('d-none');
        actualizarModoCompactoModal();
        return;
    }

    $('#fpSaldoCtaCteMonto').text('$ ' + formatearImporteFormaPago(resultado.monto));
    $('#fpSaldoCtaCteEstado').text(resultado.etiqueta);
    // La cuenta: con deuda la venta se SUMA a lo que debe; con saldo a favor se RESTA de lo que tiene.
    $('#fpSaldoCtaCteCuenta').text('saldo actual $ ' + formatearImporteFormaPago(Math.abs(saldo)) +
        (aFavor ? ' (a favor) − ' : ' (debe) + ') + 'esta venta $ ' + formatearImporteFormaPago(total));
    // Rojo si el cliente queda debiendo, azul si le queda a favor.
    window.marcarEstadoSaldoPOS?.($('#fpSaldoCtaCte'), 'fp-saldo-ctacte', resultado.estado);
    actualizarDetalleCobroSaldo(deuda);
    $box.removeClass('d-none');
}
window.actualizarSaldoCtaCteFormaPago = actualizarSaldoCtaCteFormaPago;

// Arma el cobro que viaja con la venta (data.cobroSaldo de finalizarVenta), o null si el switch no esta tildado, o
// false si falta el importe (ya avisa al cajero). `formaPago` es la forma del cobro; en pago mixto el "otro medio",
// con `efectivo` aparte. El servidor valida todo y con "Paga todo" recalcula la deuda real.
function armarCobroSaldoFormaPago(formaPago, esMixto, efectivo) {
    if (!cobroSaldoTildado()) return null;

    const pagaTodo = $('#chkPagaTodoFp').is(':checked');
    const importe = importeCobroFormaPago();
    if (!(importe > 0)) {
        if (window.Swal) {
            window.Swal.fire({ icon: 'warning', title: 'Cobro', text: 'Ingresá el importe que paga el cliente (o tildá "Paga todo").' });
        }
        return false;
    }

    // Detalle del contador de billetes: solo en un cobro simple en Efectivo y mientras el importe coincida con lo contado.
    const conteoBilletes = String(formaPago).toLowerCase() === 'efectivo' && !esMixto && !pagaTodo ? conteoCobroVigente() : '';

    return { formaPago: formaPago, esMixto: !!esMixto, efectivo: Number(efectivo) || 0, importe: importe, pagaTodo: pagaTodo, conteoBilletes: conteoBilletes };
}

// Monto que hay que repartir en el pago mixto: el total de la venta o, con cobro, el importe que paga el cliente.
function objetivoPagoMixto() {
    return cobroSaldoTildado() ? importeCobroFormaPago() : totalVentaActual;
}

// Switch "El cliente paga ahora": al tildarlo "Paga todo" arranca DESTILDADO (pedido del usuario, 2026-10-21: el
// cajero elige si cobra todo o escribe el importe) con el importe vacio, y Cta. Cte. se inhabilita.
$('#chkCobrarSaldoFp').on('change', function () {
    const tildado = this.checked;
    limpiarConteoCobro(); // tildado o destildado, el conteo de un cobro anterior no vale
    if (tildado) {
        $('#chkPagaTodoFp').prop('checked', false);
        actualizandoImporteCobro = true;
        $('#txtImporteCobroFp').val('').get(0)?.dispatchEvent(new Event('input', { bubbles: true }));
        actualizandoImporteCobro = false;
    }
    limpiarMontosPagoMixto();
    // Recalcula que botones se pueden usar: tildado, Cta. Cte. se inhabilita; destildado, vuelve a las reglas de siempre.
    bloquearFormasPagoNoPreseleccionadas();
    actualizarModoCompactoModal();
    // Con el importe vacio el cursor va directo al campo para tipear lo que recibe.
    if (tildado) {
        requestAnimationFrame(function () { $('#txtImporteCobroFp').trigger('focus').select(); });
    }
});

// "Paga todo": completa la deuda; destildado, el cajero tipea el importe.
$('#chkPagaTodoFp').on('change', function () {
    limpiarMontosPagoMixto();
    if (this.checked) limpiarConteoCobro(); // el importe pasa a ser el de la deuda, no lo contado
    if (!this.checked) {
        // Destildado: el campo arranca vacio (tenia la deuda completa) para que el cajero tipee lo que recibe.
        actualizandoImporteCobro = true;
        $('#txtImporteCobroFp').val('').get(0)?.dispatchEvent(new Event('input', { bubbles: true }));
        actualizandoImporteCobro = false;
    }
    actualizarSaldoCtaCteFormaPago();
    if (!this.checked) {
        requestAnimationFrame(function () { $('#txtImporteCobroFp').trigger('focus').select(); });
    }
});

$('#txtImporteCobroFp').on('input', function () {
    if (actualizandoImporteCobro) return;
    limpiarMontosPagoMixto();
    actualizarSaldoCtaCteFormaPago();
});

// La calculadora de billetes aplico su resultado (calculadora-billetes.js -> devolverResultado vuelca primero el total y
// despues el detalle, y dispara 'change' en este ultimo): el total pasa al importe que paga. Si no se conto nada
// (total 0) el importe queda como estaba y el conteo en blanco.
$('#fpConteoBilletesCobro').on('change', function () {
    const total = Math.round(Number(($('#fpImporteContadoFp').val() || '').replace(',', '.')) * 100) / 100;
    if (!(total > 0) || !conteoCobroTexto()) {
        limpiarConteoCobro();
        return;
    }

    // Se escribe ya formateado y se avisa a la mascara (que resincroniza su estado); el guard evita que el handler
    // de 'input' de abajo corra con el campo a medio actualizar.
    const $importe = $('#txtImporteCobroFp');
    actualizandoImporteCobro = true;
    $importe.val(formatearImporteFormaPago(total));
    $importe.get(0)?.dispatchEvent(new Event('input', { bubbles: true }));
    actualizandoImporteCobro = false;

    importeDelConteoCobro = total;
    limpiarMontosPagoMixto();
    actualizarSaldoCtaCteFormaPago();
});

$(document).on('click', '#btnContarBilletesCobroFp', function () {
    contadorCobroAbierto = true;
});

// Volver a contar: la calculadora siempre arranca en blanco (no precarga el conteo anterior).
$('#btnRecontarBilletesCobroFp').on('click', function () {
    $('#btnContarBilletesCobroFp').trigger('click');
});

$('#btnQuitarConteoCobroFp').on('click', function () {
    limpiarConteoCobro();
    $('#txtImporteCobroFp').trigger('focus').select();
});

// Pago Mixto cambia el aviso del resumen ("en Pago Mixto el detalle no se guarda").
$('#chkPagoMixto').on('change', actualizarResumenConteoCobro);

// Al cerrarse la calculadora (Aceptar o Cerrar) el foco vuelve al importe: ella lo manda a #inputCodigo.
$(document).on('hidden.bs.modal', '#modalCalculadoraBilletes', function () {
    if (!contadorCobroAbierto) return;
    contadorCobroAbierto = false;
    setTimeout(function () {
        if ($('#modalFormaPago').hasClass('show')) $('#txtImporteCobroFp').trigger('focus').select();
    }, 80);
});

$(document).ready(function () {
    // Mascara es-AR del importe del cobro (se carga junto con POS.cshtml; sin ella el campo sigue siendo valido).
    if (window.MoneyInputMask) window.MoneyInputMask.attach('#txtImporteCobroFp');
});

function actualizarTotalConDescuento() {
    const montoConDescuento = totalVentaOriginal * (1 - (porcentajeTotalVentaActivo / 100));
    totalVentaActual = montoConDescuento > 0 ? montoConDescuento : 0;

    const montoDescuento = totalVentaOriginal - totalVentaActual;
    const esRecargo = porcentajeTotalVentaActivo < 0;

    $('#totalVenta').val(formatearImporteFormaPago(totalVentaActual));
    actualizarSaldoCtaCteFormaPago();
    $('#lblTotalVentaConDescuentoTag').toggleClass('d-none', !porcentajeTotalVentaActivo);
    $('#lblEtiquetaMontoDescuento').text(esRecargo ? 'Recargo aplicado' : 'Descuento aplicado');
    $('#lblTotalConDescuentoTotalVenta').text('$ ' + formatearImporteFormaPago(Math.abs(montoDescuento)));

    // Pago mixto en curso: el total cambio, asi que los importes ya cargados dejan de valer.
    limpiarMontosPagoMixto();
}

// 2026-10-01 (pedido explicito del usuario -- ver docs/DECISIONS.md): si el total se recalcula
// (descuento/recargo nuevo, se quita el %, cambia la forma que define los precios) los importes
// del pago mixto se BORRAN en vez de resincronizarse -- el cajero vuelve a tipear el efectivo
// contra el total nuevo. Solo toca los 2 inputs; el switch y el "otro medio" elegido quedan.
function limpiarMontosPagoMixto() {
    $('#montoEfectivo').val('');
    $('#montoOtroPago').val('');
}

function cerrarBloquePorcentajeTotalVenta() {
    porcentajeTotalVentaActivo = 0;
    $('#txtPorcentajeTotalVenta').val('').prop('disabled', false);
    actualizarHintDescuentoInput(true);
    $('#modalFormaPago').removeClass('pos-descuento-input-activo');
    // Item 2 de la cuarta ronda de pedidos (2026-09-10, ver docs/DECISIONS.md "Batch 8: rediseño
    // modal Forma de Pago"): "reducir la altura de los botones para que todo quepa sin scroll... y
    // al desactivar que vuelvan al tamaño normal". A diferencia de pos-descuento-input-activo (atada
    // al foco/blur del input), esta clase queda atada a que el BLOQUE este desplegado, no al foco.
    // 2026-09-30: el compacto tambien lo activa el Pago Mixto, asi que ya no se quita a ciegas
    // sino que se recalcula (si el mixto sigue activo, el modal se queda compacto).
    bloqueDescuentoAbierto = false;
    actualizarModoCompactoModal();
    $('#bloquePorcentajeTotalVenta').slideUp(120);
    totalVentaActual = totalVentaOriginal;
    // Se quita el descuento: el azul vuelve a mostrar el total tal cual, sin el tag "(con descuento)".
    $('#totalVenta').val(formatearImporteFormaPago(totalVentaActual));
    actualizarSaldoCtaCteFormaPago();
    $('#lblTotalVentaConDescuentoTag').addClass('d-none');

    // El total volvio al original: los importes del mixto tambien se borran (ver limpiarMontosPagoMixto).
    limpiarMontosPagoMixto();
}

function habilitarYEnfocarInputDescuento() {
    $('#txtPorcentajeTotalVenta').prop('disabled', false);
    actualizarHintDescuentoInput(true);
    requestAnimationFrame(function () {
        $('#txtPorcentajeTotalVenta').focus().select();
    });
}

function abrirBloquePorcentajeTotalVenta() {
    if (getModoFormaPagoActual() !== 'finalizacion') return;

    // Sin el permiso "POS - Bonificacion" no se bonifica ni a toda la venta (2026-11-02). POS.cshtml fija
    // window.POSPuedeBonificar; si la pantalla no lo define (Expendios) no se restringe, como antes.
    if (window.POSPuedeBonificar === false) {
        // Con la autorizacion de otro usuario (pos-autorizacion.js, 2026-11-03) se puede seguir; el servidor decide.
        if (window.PosAutorizacion) {
            window.PosAutorizacion.pedir({
                accion: 'Bonificar',
                idRegistro: 0,
                motivo: 'El vendedor no tiene permiso para bonificar (POS - Bonificación).'
            }).then(function (autorizado) {
                if (!autorizado) return;
                window.POSPuedeBonificar = true;
                abrirBloquePorcentajeTotalVenta();
            });
        } else if (window.Swal) {
            window.Swal.fire({
                icon: 'warning',
                title: 'Bonificación',
                text: 'No tiene permiso para bonificar (POS - Bonificación).'
            });
        }
        return;
    }

    if (hayLineasBonificadasEnCarrito()) {
        if (window.Swal) {
            window.Swal.fire({
                icon: 'warning',
                title: 'Bonificación conjunta no disponible',
                text: 'No se puede aplicar un descuento o recargo a toda la venta porque ya existen productos bonificados dentro del carrito.'
            });
        }
        return;
    }

    bloqueDescuentoAbierto = true;
    actualizarModoCompactoModal();
    $('#bloquePorcentajeTotalVenta').slideDown(120);
    actualizarTotalConDescuento();
    habilitarYEnfocarInputDescuento();
}

// El atajo "/" (2026-09-07, refinado a pedido explicito del usuario -- ver docs/DECISIONS.md)
// distingue 3 estados en vez de solo abrir/cerrar: bloque oculto -> abrir + foco; bloque visible
// con el input YA CONFIRMADO (deshabilitado tras Enter, ver confirmarDescuentoInput) -> volver a
// habilitarlo y darle foco para poder editarlo; bloque visible con el input todavia editable ->
// cerrar (cancela el descuento, vuelve a ser una venta normal -- comportamiento ya existente).
// El caso "input editable con foco" nunca llega aca: el keydown global ignora "/" si el foco esta
// en un INPUT/TEXTAREA/SELECT.
function toggleBloquePorcentajeTotalVenta() {
    const bloqueVisible = $('#bloquePorcentajeTotalVenta').is(':visible');
    const inputDeshabilitado = $('#txtPorcentajeTotalVenta').prop('disabled');

    if (bloqueVisible && inputDeshabilitado) {
        habilitarYEnfocarInputDescuento();
    } else if (bloqueVisible) {
        cerrarBloquePorcentajeTotalVenta();
    } else {
        abrirBloquePorcentajeTotalVenta();
    }
}

// Lleva el foco a la edicion del descuento desde cualquier lado (atajo "/" con el foco en un input):
// bloque cerrado -> se abre y se enfoca; bloque abierto (input editable o ya confirmado) -> se
// rehabilita y se enfoca. A diferencia de toggleBloquePorcentajeTotalVenta, nunca lo cierra.
function enfocarEdicionDescuento() {
    if ($('#bloquePorcentajeTotalVenta').is(':visible')) {
        habilitarYEnfocarInputDescuento();
    } else {
        abrirBloquePorcentajeTotalVenta();
    }
}

$('#btnTogglePorcentajeTotalVenta').on('click', function () {
    if (ventaEnProceso) return;
    toggleBloquePorcentajeTotalVenta();
});

$('#txtPorcentajeTotalVenta').on('input', function () {
    porcentajeTotalVentaActivo = parseNumeroPOS($(this).val());
    if (!Number.isFinite(porcentajeTotalVentaActivo)) porcentajeTotalVentaActivo = 0;
    actualizarTotalConDescuento();
});

// Mientras el input tiene el foco: enfasis visual invertido (verde grande / azul chico, ver CSS
// en _FormaPagoModal.cshtml) Y los atajos numericos de forma de pago (1-6) quedan inhabilitados
// -- el keydown global los ignora mientras el foco esta en cualquier INPUT/TEXTAREA/SELECT (ver
// mas abajo). 2026-09-07, pedido explicito del usuario -- ver docs/DECISIONS.md.
$('#txtPorcentajeTotalVenta').on('focus', function () {
    $('#modalFormaPago').addClass('pos-descuento-input-activo');
});

$('#txtPorcentajeTotalVenta').on('blur', function () {
    $('#modalFormaPago').removeClass('pos-descuento-input-activo');
});

function actualizarHintDescuentoInput(editable) {
    $('#pvbHintDescuento').text(editable
        ? 'Enter para confirmar'
        : 'Descuento confirmado -- presione / para editarlo');
}

// Enter en el input de descuento (2026-09-07, pedido explicito del usuario -- ver
// docs/DECISIONS.md): confirma el % tipeado, deshabilita el input (hasta que "/" lo vuelva a
// habilitar) y muestra un cartel breve -- recien ahi, al perder el foco, se vuelven a habilitar
// los atajos numericos de forma de pago para poder elegir con que se cobra.
function confirmarDescuentoInput() {
    $('#txtPorcentajeTotalVenta').prop('disabled', true).trigger('blur');
    actualizarHintDescuentoInput(false);

    if (window.Swal) {
        window.Swal.fire({
            toast: true,
            position: 'top-end',
            icon: 'success',
            title: (porcentajeTotalVentaActivo || 0) >= 0
                ? 'Descuento del ' + (porcentajeTotalVentaActivo || 0) + '% aplicado'
                : 'Recargo del ' + Math.abs(porcentajeTotalVentaActivo || 0) + '% aplicado',
            text: 'Total a cobrar: $ ' + formatearImporteFormaPago(totalVentaActual) + ' -- elija la forma de pago.',
            showConfirmButton: false,
            timer: 2200,
            timerProgressBar: true
        });
    }
}

$('#txtPorcentajeTotalVenta').on('keydown', function (e) {
    if (e.key === 'Enter') {
        e.preventDefault();
        e.stopPropagation();
        confirmarDescuentoInput();
    }
});

// Aplica el % (si esta activo) a TODAS las lineas del carrito -- misma funcion que usa el modal
// "Linea de venta" con "Bonificar por porcentaje" + "Aplicar a todos los productos" (expuesta
// globalmente desde pos-cart.js), asi que el resultado es identico byte a byte. Se llama justo
// antes de guardar la venta (finalizarVenta lee POSState.getLineas() recien en ese momento), NO
// al tipear el %, para no mutar el carrito mientras el usuario todavia puede arrepentirse.
function aplicarDescuentoTotalVentaAntesDeFinalizarSiCorresponde() {
    if (!porcentajeTotalVentaActivo) return true;
    if (typeof window.aplicarBonificacionPorcentajeATodoElCarrito !== 'function') return true;

    const ok = window.aplicarBonificacionPorcentajeATodoElCarrito(porcentajeTotalVentaActivo);
    if (ok) {
        window.renderTablaProductos?.(window.POSState.getLineas());
        window.recalcularTotal?.();
    }
    return ok;
}

// ===============================
// APERTURA AUTOMATICA AL CARGAR EL POS
// ===============================
// 2026-09-26 (pedido explicito del usuario -- ver docs/DECISIONS.md): con precios distintos por
// forma de pago, al cargar/recargar el POS -- incluido el reload tras "Nueva venta" en el modal de
// venta completada -- lo primero que aparece es el modal para elegir la forma de pago. Escape (o
// cerrarlo sin elegir) = trabajar a precio de lista (ver precioListaAceptado). No aplica a modificar
// venta ni a "solo forma de pago" (ya traen su forma), ni si ya hay una preseleccionada (borrador
// restaurado), ni si otro modal ya esta activo (abrirModalFormaPagoPreseleccion lo verifica).
// Vive aca y no en POS.cshtml para no depender de recompilar la vista. Corre en document.ready,
// o sea despues de que POS.cshtml restauro el borrador y seteo esEdicionVenta/POSModo/POSState.
function abrirFormaPagoAlCargarPOS() {
    if (!document.getElementById('inputCodigo')) return; // sin caja/operador el POS no se renderiza
    if (window.esEdicionVenta || window.POSModo?.soloFormaPago) return;
    if (window.POSMultiInstance?.isBlocked?.()) return;
    if (!requierePreseleccionFormaPago()) return;
    const preseleccion = getFormaPagoPreseleccionada();
    if (preseleccion && preseleccion.tipo) return;

    // Pequeña espera: deja terminar de armarse la pantalla y que otros modales de arranque
    // (ej. aviso de ventas sin cerrar) se abran primero -- en ese caso este no se apila.
    setTimeout(function () {
        if (window.POSGuard) {
            window.POSGuard.requestModalOpen('formaPago', window.abrirModalFormaPagoPreseleccion);
        } else {
            window.abrirModalFormaPagoPreseleccion();
        }
    }, 250);
}

$(document).ready(abrirFormaPagoAlCargarPOS);

// Nueva venta SIN recargar el POS (2026-11-24, docs/DECISIONS.md "Nueva venta sin recargar con cargas en curso"): con una compra o
// una carga minimizada, recargar la pagina las perderia, asi que Ventas/POS.cshtml limpia la venta en el lugar. Esta parte deja el
// estado de este archivo como lo deja una recarga: sin "venta en proceso" (Finalizar habilitado), sin forma de pago elegida, sin
// "precio de lista aceptado", sin cobro de la venta anterior, y vuelve a ofrecer la forma de pago como al cargar el POS.
// Asume que POSState ya se vacio (la forma preseleccionada y el total salen de ahi).
window.reiniciarFormaPagoParaNuevaVenta = function () {
    setEstadoVentaEnProceso(false);
    precioListaAceptado = false;
    cambioFormaPagoPendiente = false;
    otroTipoPagoSeleccionado = null;
    limpiarSeleccionFormaPago();
    window.POSCobroTrasVenta = null;
    actualizarPOSFormaPagoActual({ tipo: '', pagoMixtoEfectivo: 0, total: 0 });
    window.POSGuard?.endAction('venta:finalizar');
    abrirFormaPagoAlCargarPOS();
};

// ===============================
// ATAJOS DE TECLADO
// ===============================
$(document).ready(function () {

    $(document).on('keydown', function (e) {

        if (ventaEnProceso || cambioFormaPagoPendiente) return;
        if (!$('#modalFormaPago').hasClass('show')) return;
        if (window.POSGuard && !window.POSGuard.isModalOnTop('#modalFormaPago')) return;

        const esPagoMixto = $('#chkPagoMixto').is(':checked');

        // ---- "+" activa/desactiva el Pago Mixto (2026-09-30, pedido explicito del usuario -- ver
        // docs/DECISIONS.md). A diferencia de "/" y de los numeros, funciona desde CUALQUIER lado
        // del modal, incluso con el foco dentro de un input (por eso no lleva guarda de foco);
        // preventDefault evita que el "+" se escriba en el campo. Solo se ignora si el switch esta
        // deshabilitado (venta en proceso / modo preseleccion) o al repetirse la tecla mantenida.
        if (e.key === '+' && !e.ctrlKey && !e.metaKey && !e.altKey) {
            const $chkMixto = $('#chkPagoMixto');
            if (!$chkMixto.prop('disabled') && getModoFormaPagoActual() === 'finalizacion') {
                e.preventDefault();
                if (!e.repeat) {
                    $chkMixto.prop('checked', !esPagoMixto).trigger('change');
                }
            }
            return;
        }

        // ---- Enter: mantener la forma de pago actual al modificar una venta (2026-09-07,
        // pedido explicito del usuario -- ver docs/DECISIONS.md). Solo aplica en edicion de venta
        // real (esEdicionVenta) con una forma de pago actual conocida, y con el foco fuera de
        // cualquier input (el campo de % de descuento ya intercepta su propio Enter con
        // stopPropagation, asi que nunca llega hasta aca -- este guard cubre los demas inputs,
        // ej. montoEfectivo/montoOtroPago del bloque mixto). Si la venta era pago mixto, "mantener"
        // equivale a confirmar el split ya precargado (mismo botón que ya usa el atajo "End").
        // 2026-09-25: tambien en venta nueva con forma preseleccionada (puedeMantenerFormaPagoConEnter).
        if (e.key === 'Enter' && puedeMantenerFormaPagoConEnter() && window.POSFormaPagoActual?.formaPago &&
            (window.esEdicionVenta || !esPagoMixto)) { // venta nueva: el mixto no viene precargado, Enter no lo confirma
            const tagFocoEnter = (document.activeElement && document.activeElement.tagName) || '';
            if (tagFocoEnter !== 'INPUT' && tagFocoEnter !== 'TEXTAREA' && tagFocoEnter !== 'SELECT') {
                e.preventDefault();
                if (esPagoMixto) {
                    $('#btnFinalizarPagoMixto').click();
                } else {
                    window.seleccionarFormaPago(window.POSFormaPagoActual.formaPago);
                }
            }
            return;
        }

        // ---- "/" bonificacion % a todos (2026-09-06, ver docs/DECISIONS.md) ----
        // Va ANTES del branch de pago mixto: el descuento/recargo global es independiente de la
        // forma de pago elegida. Se ignora si el foco esta en un input (evita interferir con el
        // tipeo normal en los campos de pago mixto o en el propio campo de porcentaje).
        // 2026-10-01 (pedido explicito del usuario -- ver docs/DECISIONS.md): con el foco DENTRO de
        // otro input (ej. los importes del pago mixto) "/" ya no se ignora: devuelve el foco a la
        // edicion del descuento (abre el bloque si estaba cerrado, rehabilita el input si ya estaba
        // confirmado). En ese caso NO cierra el bloque (el toggle de abajo es solo para foco fuera
        // de inputs). Dentro del propio campo de % solo se evita que se escriba la barra.
        if (e.key === '/') {
            const tag = (document.activeElement && document.activeElement.tagName) || '';
            if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') {
                e.preventDefault();
                if (document.activeElement.id !== 'txtPorcentajeTotalVenta') {
                    enfocarEdicionDescuento();
                }
            } else {
                e.preventDefault();
                toggleBloquePorcentajeTotalVenta();
            }
            return;
        }

        // ---- MIXTO ----
        // End confirma "Finalizar Pago". Los numeros 1-6 tambien sirven para elegir el 2do medio
        // (2026-09-30): siguen el mismo camino que el pago normal -- abajo --, y
        // seleccionarFormaPago respeta los botones deshabilitados (Efectivo/CtaCte en mixto).
        if (esPagoMixto && e.key === 'End') {
            e.preventDefault();
            $('#btnFinalizarPagoMixto').click();
            return;
        }

        // Atajos numericos de forma de pago inhabilitados mientras el foco esta en un input
        // (2026-09-07, pedido explicito del usuario -- ver docs/DECISIONS.md): sin esto, escribir
        // "10" en el campo de % de descuento disparaba "1"=Efectivo/"0"=nada a mitad de tipeo,
        // finalizando la venta sin querer. Misma guarda que ya usa el atajo "/" mas arriba.
        // Un switch (checkbox) con el foco no bloquea los atajos: se llega ahi con el mouse al tildar "El cliente paga
        // ahora" o el Pago Mixto, y despues hay que poder tocar la forma de pago con 1-6. Solo bloquean los campos de
        // texto (donde se tipea un importe o un porcentaje).
        const focoEl = document.activeElement;
        const tagFoco = (focoEl && focoEl.tagName) || '';
        const tipoFoco = ((focoEl && focoEl.type) || '').toLowerCase();
        const focoEnSwitch = tagFoco === 'INPUT' && (tipoFoco === 'checkbox' || tipoFoco === 'radio');
        if (!focoEnSwitch && (tagFoco === 'INPUT' || tagFoco === 'TEXTAREA' || tagFoco === 'SELECT')) return;

        // "C": tilda/destilda "El cliente paga ahora" (solo si el switch esta disponible: queda debiendo con esta venta).
        if ((e.key === 'c' || e.key === 'C') && !e.ctrlKey && !e.metaKey && !e.altKey) {
            const $chkCobro = $('#chkCobrarSaldoFp');
            if ($chkCobro.is(':visible') && !$chkCobro.prop('disabled') && getModoFormaPagoActual() === 'finalizacion') {
                e.preventDefault();
                if (!e.repeat) $chkCobro.prop('checked', !$chkCobro.is(':checked')).trigger('change');
            }
            return;
        }

        const mapa ={ '1': 'Efectivo', '2': 'Debito', '3': 'Credito', '4': 'CtaCte', '5': 'Qr', '6': 'Transferencia' };
        const k = mapa[e.key] || mapa[(e.code || '').replace('Numpad', '')];
        if (k) window.seleccionarFormaPago(k);

    });
});
