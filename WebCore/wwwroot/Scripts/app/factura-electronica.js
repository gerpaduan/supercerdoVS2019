// Port de Web/Scripts/app/factura-electronica.js (modal de Factura Electronica AFIP), 2026-09-06
// (retomado -- ver docs/DECISIONS.md). Logica identica al clasico, salvo el dialogo de
// #btnGenerarNotaCredito: WebCore.VentasController.GenerarNotaCredito NO soporta anularVenta
// (recorte deliberado y ya documentado en el controller, ver su propia cabecera) -- se ofrece
// directo "Generar nota de credito" en vez del choice "Generar y anular venta" / "Generar sin
// anular" del clasico, para no ofrecer una opcion que el servidor ignoraria en silencio.
(function () {

    // Este archivo puede cargarse DOS veces (el POS lo incluye y, al embeber el detalle de venta,
    // _ModalComprobanteVenta lo inyecta de nuevo): sin este guard los handlers delegados de document
    // quedan duplicados y un submit podria emitir la factura dos veces (titulares fiscales, 2026-10-09).
    if (window.__feInit) return;
    window.__feInit = true;

    // El auto-inject de modal-request-loading.js (ajaxSend global) no siempre llega a tiempo en
    // los flujos de modal del POS -- mismo problema ya encontrado y resuelto en forma-pago.js
    // para FinalizarVenta/ModificarVenta (ver ese archivo). _FacturaElectronica.cshtml ademas
    // tiene su propio @Html.AntiForgeryToken() comentado, asi que el $.post de este modulo
    // dependia 100% del fallback global -- si ese timing fallaba, el filtro antiforgery global
    // rechazaba el POST con 400 y el jQuery .fail() mostraba "Error en la peticion", dejando la
    // venta colgada (bug real reportado probando "Cerrar sin facturar", 2026-08-21, ver
    // docs/DECISIONS.md). Mismo fix en los 5 $.post de este archivo: leer el token a mano y
    // mandarlo siempre por header. (WebCore.VentasController no exige antiforgery en estas
    // acciones hoy -- se mantiene igual por fidelidad y por si se agrega mas adelante.)
    function tokenAntiForgery() {
        const input = document.querySelector('#globalAntiForgeryToken input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        return (input && input.value) || '';
    }

    // Pestaña del POS (vacío fuera del POS): con la cuenta compartida de producción el servidor valida el permiso del
    // operador de esa pestaña, no el de la cuenta (2026-12-21, docs/DECISIONS.md). El detalle de una venta abierto desde
    // el POS no tiene POSModo: la trae en su propia URL.
    function conPos(url) {
        const instancia = (window.POSModo && window.POSModo.instanceId)
            || new URLSearchParams(window.location.search).get('posInstanceId') || '';
        if (!instancia) return url;
        return url + (url.indexOf('?') >= 0 ? '&' : '?') + 'posInstanceId=' + encodeURIComponent(instancia);
    }

    // Alt+1..9 selecciona la fila N -- fila superior (DigitN) o numpad (NumpadN), matcheado por
    // e.code (no e.key: en layouts no-US Alt puede alterar el caracter que reporta e.key).
    // Duplicado a proposito en cada modal de seleccion (no hay modulo de utils compartido en este
    // proyecto, mismo criterio que form-hotkeys.js/persona-buscar.js).
    function altDigitFromEvent(e) {
        if (!e.altKey || e.ctrlKey || e.metaKey || e.shiftKey || e.repeat) return null;

        const m = /^(?:Digit|Numpad)([1-9])$/.exec(e.code || '');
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
    let suprimirCaracterAlt = false;
    let suprimirCaracterAltTimer = null;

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

    // =========================
    // Helpers formato
    // =========================
    const nfMoney = new Intl.NumberFormat('es-AR', {
        minimumFractionDigits: 2,
        maximumFractionDigits: 2
    });

    const nfQty = new Intl.NumberFormat('es-AR', {
        minimumFractionDigits: 3,
        maximumFractionDigits: 3
    });

    function toServerDec(n, dec) {
        const x = Number(n);
        const safe = isNaN(x) ? 0 : x;
        return safe.toFixed(dec).replace('.', ',');
    }

    function toNum(v) {
        if (v == null) return 0;

        let s = String(v).trim();
        s = s.replace(/\s/g, '');

        if (s.indexOf('.') !== -1 && s.indexOf(',') !== -1) {
            // 1.234,56 -> 1234.56
            s = s.replace(/\./g, '').replace(',', '.');
        } else if (s.indexOf(',') !== -1 && s.indexOf('.') === -1) {
            // 123,45 -> 123.45
            s = s.replace(',', '.');
        }

        const n = parseFloat(s);
        return isNaN(n) ? 0 : n;
    }

    function clamp(n, min, max) {
        if (n < min) return min;
        if (n > max) return max;
        return n;
    }

    // =========================
    // Estado
    // =========================
    let updating = false;

    function $root() {
        return $('#formFacturaElectronica');
    }

    function isYaEmitida() {
        return $root().data('ya-emitida') === 1 || $root().data('ya-emitida') === "1";
    }

    function esModoSinVenta() {
        return $root().data('sin-venta') === 1 || $root().data('sin-venta') === "1";
    }

    function normalizarFormaPagoFactura(valor) {
        const texto = String(valor || '').trim().toLowerCase();
        if (!texto) return '';

        if (texto.indexOf('ctacte') >= 0 || texto.indexOf('cta cte') >= 0 || texto.indexOf('cta. cte') >= 0) {
            return 'ctacte';
        }

        if (texto.indexOf('efectivo') >= 0 || texto.indexOf('efvo') >= 0) {
            return 'efectivo';
        }

        if (texto.indexOf('debito') >= 0 || texto.indexOf('débito') >= 0) {
            return 'debito';
        }

        if (texto.indexOf('credito') >= 0 || texto.indexOf('crédito') >= 0) {
            return 'credito';
        }

        if (texto.indexOf('transferencia') >= 0) {
            return 'transferencia';
        }

        if (texto === 'qr' || texto.indexOf('qr') >= 0) {
            return 'qr';
        }

        return texto;
    }

    function requiereConfirmacionCancelarSinFacturar() {
        if (isYaEmitida()) return false;

        const formaPago = normalizarFormaPagoFactura($root().find('input[name="FormaPago"]').val());
        return formaPago && formaPago !== 'efectivo' && formaPago !== 'ctacte';
    }

    function dataNum(name, fallback) {
        const v = $root().data(name);
        const n = parseFloat(String(v));
        return isNaN(n) ? (fallback || 0) : n;
    }

    function totalOriginal() {
        return dataNum('total-orig', toNum($('#feInputTotal').val()) || toNum($('#feInputTotalUI').val()));
    }

    function netoOriginal() {
        return dataNum('neto-orig', toNum($('#feInputNeto').val()) || toNum($('#feInputNetoUI').val()));
    }

    function ivaOriginal() {
        return dataNum('iva-orig', toNum($('#feInputIva').val()) || toNum($('#feInputIvaUI').val()));
    }

    function showPctWarning(show) {
        const $w = $('#fePctWarning');
        if (show) {
            $w.show();
        } else {
            $w.hide();
        }
    }

    function setPorcentaje(p) {
        $('#fePorcentajeFacturacion').val(toServerDec(p || 0, 4));

        const $ui = $('#feInputPorcentajeUI');
        if (document.activeElement === $ui[0]) return;

        $ui.val(toServerDec(p || 0, 2));
    }

    function setTotalFacturar(t) {
        const $input = $('#feInputTotalFacturar');
        if (document.activeElement === $input[0]) return;

        $input.val(toServerDec(t || 0, 2));
    }

    function setTotales(totales) {
        const total = totales.total || 0;
        const neto = totales.neto || 0;
        const iva = totales.iva || 0;

        // Hidden
        $('#feInputTotal').val(toServerDec(total, 2));
        $('#feInputNeto').val(toServerDec(neto, 2));
        $('#feInputIva').val(toServerDec(iva, 2));

        // UI
        $('#feInputTotalUI').val(nfMoney.format(total));
        $('#feInputNetoUI').val(nfMoney.format(neto));
        $('#feInputIvaUI').val(nfMoney.format(iva));
    }

    function modoEdicion() {
        return $('#feSwitchAjuste').is(':checked');
    }

    function modo() {
        return $('#feModoTotal').is(':checked') ? 'total' : 'porcentaje';
    }

    function porcentajeActual() {
        return toNum($('#fePorcentajeFacturacion').val());
    }

    function esFacturacionParcial() {
        return porcentajeActual() < 99.9999;
    }

    function asegurarDescripcionAgrupada() {
        const $desc = $('#feDescItemUnitario');
        if (!$desc.val().trim()) {
            $desc.val('Productos varios');
        }
    }

    function actualizarEstadoAgruparItemUnitario() {
        // En modo sin venta asociada agrupar en item individual es obligatorio (no
        // se puede apagar), igual que ya pasa hoy con la facturacion parcial.
        const forzarAgrupacion = esFacturacionParcial() || esModoSinVenta();
        const $check = $('#feAgruparItemUnitario');

        if (forzarAgrupacion) {
            $check.prop('checked', true);
            asegurarDescripcionAgrupada();
        }

        $check.prop('disabled', forzarAgrupacion);
        syncAgruparItemUnitario();
    }

    function syncAgruparItemUnitario() {
        const activo = $('#feAgruparItemUnitario').is(':checked');
        const $desc = $('#feDescItemUnitario');

        $('#feAgruparItemUnitarioHidden').val(activo ? 'true' : 'false');
        $('#feAgruparItemWrap').toggle(activo);
        $desc.prop('disabled', !activo);

        if (activo && !$desc.val()) {
            asegurarDescripcionAgrupada();
        }
    }

    function syncObservacionesComprobante() {
        const activo = $('#feUsarObservaciones').is(':checked');
        const $obs = $('#feObservaciones');

        $('#feObservacionesWrap').toggle(activo);
        $obs.prop('disabled', !activo);
    }

    function syncResumenSticky() {
        const $tipo = $root().find('select[name="CodTipoCbteAfip"]');
        const $pto = $root().find('input[name="PtoVtaAfip"]');
        const $cliente = $root().find('input[name="RazonSocialAFIP"]');

        $('#feStickyTipo').text(($tipo.find('option:selected').text() || '').trim() || '-');
        $('#feStickyPuntoVenta').text(($pto.val() || '').trim() || '-');
        $('#feStickyCliente').text(($cliente.val() || '').trim() || '-');
    }

    function generarNotaCredito() {
        const idFactura = parseInt($root().find('input[name="IdFactura"]').val(), 10) || 0;
        if (!idFactura) {
            Swal.fire({
                icon: 'error',
                title: 'Nota de crédito',
                text: 'No se encontró la factura origen.'
            });
            return;
        }

        const $btn = $('#btnGenerarNotaCredito').prop('disabled', true);

        $.ajax({
            url: conPos((window.AppUrls && window.AppUrls.ventasGenerarNotaCredito) || '/Ventas/GenerarNotaCredito'),
            type: 'POST',
            headers: { RequestVerificationToken: tokenAntiForgery() },
            data: {
                idFactura: idFactura
            }
        })
            .done(function (resp) {
                if (resp && resp.ok) {
                    const titulo = resp.already ? 'Nota de crédito existente' : 'Nota de crédito generada';
                    const texto = resp.mensaje || (resp.already
                        ? 'Ya existe una nota de crédito para esta venta.'
                        : 'La nota de crédito se generó correctamente.');

                    Swal.fire({
                        icon: 'success',
                        title: titulo,
                        text: texto
                    }).then(function () {
                        if (resp.detalleUrl) {
                            window.location.href = resp.detalleUrl;
                            return;
                        }

                        window.location.reload();
                    });
                } else {
                    Swal.fire({
                        icon: 'error',
                        title: 'Error',
                        text: (resp && resp.msg) ? resp.msg : 'No se pudo generar la nota de crédito.'
                    });
                }
            })
            .fail(function () {
                Swal.fire({
                    icon: 'error',
                    title: 'Error',
                    text: 'Error en la petición'
                });
            })
            .always(function () {
                $btn.prop('disabled', false);
            });
    }

    function habilitarInputsEdicion(on) {
        const editable = !!on;

        $('#feAjusteBlock').toggleClass('d-none', !editable);

        $('#feInputPorcentajeUI').prop('readonly', !editable || modo() !== 'porcentaje');
        $('#feInputTotalFacturar').prop('readonly', !editable || modo() !== 'total');

        $('#feModoPorcentaje, #feModoTotal').prop('disabled', !editable);

        if (editable) {
            if (modo() === 'porcentaje') {
                $('#feInputPorcentajeUI').focus().select();
            } else {
                $('#feInputTotalFacturar').focus().select();
            }
        }
    }

    function getFilasItems() {
        return $('#feTablaItems tbody tr.fe-item');
    }

    function renderTablaIva(grupos) {
        const $tb = $('#feTablaIva tbody');
        $tb.empty();

        const keys = Object.keys(grupos || {}).sort((a, b) => parseFloat(a) - parseFloat(b));

        keys.forEach(k => {
            const g = grupos[k];
            const aliTxt = (g.ali % 1 === 0) ? g.ali.toFixed(0) : g.ali.toFixed(1);

            $tb.append(`
                <tr>
                    <td>${aliTxt}%</td>
                    <td class="text-right">${nfMoney.format(g.neto)}</td>
                    <td class="text-right">${nfMoney.format(g.iva)}</td>
                    <td class="text-right font-weight-bold">${nfMoney.format(g.total)}</td>
                </tr>
            `);
        });
    }

    // =========================
    // Recalcular
    // =========================
    function recalcularDesdePorcentaje(pct) {
        const p = clamp(pct, 0, 100);
        const factor = p / 100;

        const $filas = getFilasItems();

        // Fallback robusto:
        // si no hay filas cargadas, no pisamos con 0; escalamos desde los totales originales
        if (!$filas.length) {
            const total = totalOriginal() * factor;
            const neto = netoOriginal() * factor;
            const iva = ivaOriginal() * factor;

            const r = {
                total: total,
                neto: neto,
                iva: iva,
                porcentaje: p
            };

            setTotales(r);
            renderTablaIva({});
            return r;
        }

        let total = 0;
        let neto = 0;
        let iva = 0;

        const grupos = {};

        $filas.each(function () {
            const $tr = $(this);

            const qty = toNum($tr.data('qty'));
            const precioOrig = toNum($tr.data('precio-orig'));
            const ali = toNum($tr.data('iva'));

            const precio = precioOrig * factor;
            const subtotal = qty * precio;

            $tr.find('.fe-precio').text(toServerDec(precio, 2));
            $tr.find('.fe-subtotal').text(toServerDec(subtotal, 2));
            $tr.find('.fe-qty').text(nfQty.format(qty));
            $tr.find('.fe-iva').text((ali || 0).toFixed(ali % 1 === 0 ? 0 : 1));

            total += subtotal;

            const divisor = 1 + (ali / 100);
            const net = divisor > 0 ? (subtotal / divisor) : subtotal;
            const iv = subtotal - net;

            neto += net;
            iva += iv;

            const key = (ali || 0).toFixed(2);
            if (!grupos[key]) {
                grupos[key] = {
                    ali: ali || 0,
                    neto: 0,
                    iva: 0,
                    total: 0
                };
            }

            grupos[key].neto += net;
            grupos[key].iva += iv;
            grupos[key].total += subtotal;
        });

        const r = {
            total: total,
            neto: neto,
            iva: iva,
            porcentaje: p
        };

        setTotales(r);
        renderTablaIva(grupos);

        return r;
    }

    function aplicarPorcentaje(p) {
        if (updating) return;
        updating = true;

        try {
            const r = recalcularDesdePorcentaje(p);
            setPorcentaje(r.porcentaje);
            setTotalFacturar(r.total);
            actualizarEstadoAgruparItemUnitario();
        } finally {
            updating = false;
        }
    }

    function aplicarTotalObjetivo(totalObj) {
        if (updating) return;
        updating = true;

        try {
            const orig = totalOriginal();
            const t = Math.max(0, totalObj || 0);

            let pct = 0;
            if (orig > 0) {
                pct = (t / orig) * 100;
            }

            pct = clamp(pct, 0, 100);

            const r = recalcularDesdePorcentaje(pct);
            setPorcentaje(r.porcentaje);
            setTotalFacturar(r.total);
        } finally {
            updating = false;
        }
    }

    // =========================
    // Alturas modal
    // =========================
    function ajustarAlturasModal() {
        try {
            const $modal = $('#modalFacturaElectronica');
            if (!$modal.length) return;

            const vh = Math.max(window.innerHeight || document.documentElement.clientHeight, 600);
            const maxModal = Math.round(vh * 0.92);
            const headerH = $modal.find('.modal-header').outerHeight(true) || 0;
            const footerH = $modal.find('.modal-footer').outerHeight(true) || 0;
            const contentPad = 24;

            const bodyMax = Math.max(120, maxModal - (headerH + footerH + contentPad));
            $modal.find('.modal-body.fe-body').css('max-height', bodyMax + 'px');

            const topH = $modal.find('.fe-top').outerHeight(true) || 0;
            const summaryH = $modal.find('.fe-summary').outerHeight(true) || 0;
            const availForTable = Math.max(120, bodyMax - (topH + summaryH + 24));

            $modal.find('.fe-table-scroll').css('max-height', availForTable + 'px');
        } catch (e) {
            console.warn('ajuste alturas modal', e);
        }
    }

    // =========================
    // Init
    // =========================
    function initFacturaModal() {
        const $f = $root();
        if (!$f.length) return;
        const porcentajeInicial = clamp(porcentajeActual() || 100, 0, 100);
        const ajusteInicialActivo = porcentajeInicial < 99.9999;

        // Estado inicial consistente
        $('#feModoPorcentaje').prop('checked', true);
        $('#feModoTotal').prop('checked', false);
        $('#feSwitchAjuste').prop('checked', ajusteInicialActivo);

        setPorcentaje(porcentajeInicial);
        setTotalFacturar(totalOriginal());

        showPctWarning(false);
        $('#feInputPorcentajeUI').removeClass('is-invalid');
        $('#feAjusteBlock').toggleClass('d-none', !ajusteInicialActivo);

        if (isYaEmitida()) {
            $('#feInputPorcentajeUI').prop('readonly', true);
            $('#feInputTotalFacturar').prop('readonly', true);
            $('#feModoPorcentaje, #feModoTotal').prop('disabled', true);
            // No recalcular: los importes ya vienen correctos desde el server
            // (Model.ImporteTotal/ImporteNetoGravado/Iva, ya persistidos con el
            // % aplicado en su momento). Si se llamara a aplicarPorcentaje aca,
            // volveria a multiplicar ese total ya reducido por el mismo % de
            // nuevo (bug: 56% de un total ya facturado al 56% -> 31.36%).
        } else {
            habilitarInputsEdicion(ajusteInicialActivo);
            // Recalcular desde el % actual: solo aplica a una factura nueva
            // (el total todavia es el 100% de la venta).
            aplicarPorcentaje(porcentajeInicial);
        }

        $('#feAgruparItemUnitario').prop('checked', $f.data('agrupar-item') === 1 || $f.data('agrupar-item') === "1");
        actualizarEstadoAgruparItemUnitario();
        syncObservacionesComprobante();
        syncResumenSticky();

        setTimeout(() => {
            ajustarAlturasModal();

            const el = document.getElementById('feLblTotal');
            if (el && el.scrollIntoView) {
                el.scrollIntoView({ block: 'center', behavior: 'auto' });
            }

            $('#btnRegistrarFactura').trigger('focus');
        }, 150);
    }

    // =========================
    // Eventos
    // =========================
    $(document).on('shown.bs.modal', '#modalFacturaElectronica', function () {
        initFacturaModal();
        ajustarAlturasModal();
        $(window).on('resize.factura', ajustarAlturasModal);
    });

    $(document).on('hidden.bs.modal', '#modalFacturaElectronica', function () {
        $(window).off('resize.factura');
    });

    $(document).on('keydown', function (e) {
        const $modal = $('#modalFacturaElectronica');
        if (!$modal.hasClass('show')) return;
        if (window.Swal && Swal.isVisible && Swal.isVisible()) return;

        const esAsterisco = e.key === '*' || e.code === 'NumpadMultiply';
        if (esAsterisco) {
            const $btnCerrarSinFacturar = $('#btnCerrarVentaSinFacturar');
            if (!$btnCerrarSinFacturar.length || $btnCerrarSinFacturar.prop('disabled')) return;

            e.preventDefault();
            $btnCerrarSinFacturar.trigger('click');
            return;
        }

        // Supr: cerrar venta sin facturar. Sin modificador, asi que a diferencia de un atajo con
        // Alt hay que ignorar el foco en campos de texto -- si no, borrar texto seleccionado con
        // Supr en Razon Social, Observaciones, etc. dispararia el cierre en vez de borrar.
        if (e.key === 'Delete' && !e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat) {
            const tagName = (document.activeElement && document.activeElement.tagName || '').toLowerCase();
            if (tagName === 'input' || tagName === 'select' || tagName === 'textarea') return;

            const $btnCerrarSinFacturar = $('#btnCerrarVentaSinFacturar');
            if (!$btnCerrarSinFacturar.length || $btnCerrarSinFacturar.prop('disabled') || !$btnCerrarSinFacturar.is(':visible')) return;

            e.preventDefault();
            e.stopPropagation();
            $btnCerrarSinFacturar.trigger('click');
            return;
        }

        // Atajo Alt+R (registrar factura)
        const esAtajoValido = e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat;
        if (!esAtajoValido) return;

        const tecla = String(e.key || '').toLowerCase();
        if (tecla === 'r') {
            const $btnRegistrar = $('#btnRegistrarFactura');
            if (!$btnRegistrar.length || $btnRegistrar.prop('disabled') || !$btnRegistrar.is(':visible')) return;

            e.preventDefault();
            e.stopPropagation();
            $btnRegistrar.trigger('click');
        }
    });

    // Enter en un campo del formulario no debe disparar el submit (Registrar factura).
    // Si el foco esta en el propio boton, el comportamiento nativo (Enter = click) sigue andando
    // porque este handler solo escucha sobre input/select, nunca sobre el boton.
    $(document).on('keydown', '#formFacturaElectronica input, #formFacturaElectronica select', function (e) {
        if (e.key === 'Enter') {
            e.preventDefault();
        }
    });

    $(document).on('change', '#feSwitchAjuste', function () {
        if (isYaEmitida()) return;

        const on = $(this).is(':checked');
        habilitarInputsEdicion(on);

        if (!on) {
            $('#feModoPorcentaje').prop('checked', true);
            $('#feModoTotal').prop('checked', false);
            habilitarInputsEdicion(false);
            aplicarPorcentaje(100);
            showPctWarning(false);
            $('#feInputPorcentajeUI').removeClass('is-invalid');
        } else {
            setTimeout(() => {
                const el = document.getElementById('feAjusteBlock');
                if (el && el.scrollIntoView) {
                    el.scrollIntoView({ block: 'center', behavior: 'smooth' });
                }
                ajustarAlturasModal();
            }, 80);
        }
    });

    $(document).on('change', '#feModoPorcentaje, #feModoTotal', function () {
        if (isYaEmitida()) return;
        habilitarInputsEdicion(modoEdicion());
        ajustarAlturasModal();
    });

    $(document).on('change', '#feAgruparItemUnitario', function () {
        if (esFacturacionParcial()) {
            $(this).prop('checked', true);
            asegurarDescripcionAgrupada();
        }

        syncAgruparItemUnitario();
        ajustarAlturasModal();
    });

    $(document).on('change', '#feUsarObservaciones', function () {
        syncObservacionesComprobante();
        ajustarAlturasModal();
    });

    $(document).on('change', '#formFacturaElectronica select[name="CodTipoCbteAfip"]', function () {
        syncResumenSticky();
    });

    $(document).on('input change', '#formFacturaElectronica input[name="RazonSocialAFIP"], #formFacturaElectronica input[name="PtoVtaAfip"]', function () {
        syncResumenSticky();
    });

    $(document).on('input', '#feInputPorcentajeUI', function () {
        if (isYaEmitida()) return;
        if (!modoEdicion() || modo() !== 'porcentaje') return;

        const raw = $(this).val();
        const p = toNum(raw);

        if (p > 100) {
            showPctWarning(true);
            $(this).addClass('is-invalid');
        } else {
            showPctWarning(false);
            $(this).removeClass('is-invalid');
        }

        aplicarPorcentaje(Math.min(p, 100));
    });

    $(document).on('blur', '#feInputPorcentajeUI', function () {
        const p = toNum($(this).val());
        const fixed = Math.min(Math.max(p || 0, 0), 100);

        $(this).val(toServerDec(fixed, 2));
        $('#fePorcentajeFacturacion').val(toServerDec(fixed, 4));
        ajustarAlturasModal();
    });

    $(document).on('input', '#feInputTotalFacturar', function () {
        if (isYaEmitida()) return;
        if (!modoEdicion() || modo() !== 'total') return;

        const t = toNum($(this).val());
        aplicarTotalObjetivo(t);
    });

    $(document).on('blur', '#feInputTotalFacturar', function () {
        const t = toNum($(this).val());
        $(this).val(toServerDec(t || 0, 2));
        ajustarAlturasModal();
    });

    // =========================
    // Facturación manual (sin venta asociada)
    // =========================
    function recalcularDesdeTotalManual() {
        const total = toNum($('#feMontoTotalManual').val());
        const alicuotaPct = toNum($('#feAlicuotaManual option:selected').data('pct'));
        const neto = alicuotaPct > 0 ? total / (1 + alicuotaPct / 100) : total;
        const iva = total - neto;

        setTotales({ total: total, neto: neto, iva: iva });
    }

    $(document).on('input change', '#feMontoTotalManual, #feAlicuotaManual', function () {
        if (!esModoSinVenta()) return;
        recalcularDesdeTotalManual();
    });

    $(document).on('shown.bs.modal', '#modalFacturaElectronica', function () {
        if (esModoSinVenta()) {
            recalcularDesdeTotalManual();
        }
    });

    // Buscar cliente: reusa la ventana _BuscarPersona.cshtml pero con logica propia
    // (la de persona-buscar.js escribe en #idPersona/#razonSocial, ids del POS que no
    // existen aca, y no expone el CUIT como data-attribute).
    function cargarPersonasFactura(filtro) {
        // PersonasController.Listar ya devuelve iva/domicilio/ciudad por persona (no hace
        // falta un endpoint aparte) -- se agregan como data-* para no pedirlos de nuevo al
        // seleccionar.
        $.get(window.AppUrls.personaListar, { filtro: filtro || '' }, function (data) {
            let html = '';
            (data || []).forEach(function (p, index) {
                const numTexto = (index < 9) ? String(index + 1) : '–';
                html += '<tr class="fila-persona" data-id="' + p.idPersona + '" data-razon="' + (p.razonSocial || '') + '" data-cuit="' + (p.cuit || '') + '"'
                    + ' data-iva="' + (p.iva || '') + '" data-idiva="' + (p.idIva || 0) + '" data-domicilio="' + (p.domicilio || '') + '" data-ciudad="' + (p.ciudad || '') + '">'
                    + '<td class="col-numero-cell d-none d-md-table-cell">' + numTexto + '</td>'
                    + '<td>' + (p.cuit || '') + '</td>'
                    + '<td>' + (p.razonSocial || '') + '</td>'
                    + '<td>' + (p.identificacion || '') + '</td>'
                    + '</tr>';
            });
            $('#tablaPersonas').html(html);
            $('#tablaPersonas tr.fila-persona:first').addClass('is-selected');
        });
    }

    function seleccionarPersonaFactura($fila) {
        const idPersona = $fila.data('id');
        const razonSocial = $fila.data('razon') || '';
        const cuit = ($fila.data('cuit') || '').toString().replace(/-/g, '');
        const iva = $fila.data('iva') || '';
        const domicilio = $fila.data('domicilio') || '';
        const ciudad = $fila.data('ciudad') || '';

        $('#feIdPersonaSeleccionada').val(idPersona);
        $('#feRazonSocialAFIP').val(razonSocial);
        $('#NroDocAfip').val(cuit).trigger('input');
        $('#feTipoDocAfip').val(cuit ? '80' : '99');

        // El formato del domicilio replica el que arma BuildFacturaDTO (VentasController.cs) para
        // una venta real: "Domicilio - Ciudad".
        // Titulares fiscales: la condicion IVA y la letra salen de la persona (id numerico de la condicion; si el
        // motor no lo informa se deduce de la abreviatura), no de un select editable.
        const idIva = parseInt($fila.attr('data-idiva'), 10) || idIvaDesdeTexto(iva);
        aplicarCondicionIvaCliente(idIva, '');
        recalcularTipo();
        evaluarSugerenciaInline();
        $('input[name="DomicilioAFIP"]').val(domicilio ? (domicilio + (ciudad ? ' - ' + ciudad : '')) : '');

        $('#modalBuscarPersona').modal('hide');
    }

    // =========================
    // Titulares fiscales (2026-10-09, ver docs/DECISIONS.md "Titulares fiscales por empresa y por sucursal")
    // =========================
    // La letra se FUERZA segun el emisor (titular) y el cliente, con la misma regla que el servidor
    // (FacturaElectronica.getCodTipoCbteAFIP + Persona.RequiereFacturaA): titular que no es RI -> C;
    // titular RI + cliente RI o monotributista -> A; titular RI + otra condicion -> B. Los codigos y la lista
    // de condiciones que reciben A llegan del servidor en data-* del form (una sola fuente). El select "Tipo" y
    // la "Cond. IVA" son informativos (deshabilitados): lo que se envia va en los hidden.
    // Reemplaza al viejo "elegir Responsable Inscripto fuerza Factura A", que ignoraba al emisor.
    const COND_IVA_TEXTO = { 1: 'Consumidor Final', 2: 'Responsable Inscripto', 3: 'Monotributista', 4: 'Exento' };

    function emisorEsRRII() {
        return String($root().attr('data-emisor-rrii')) === '1';
    }

    function codigoLetra(letra, porDefecto) {
        const v = parseInt($root().attr('data-cod-' + letra), 10);
        return isNaN(v) ? porDefecto : v;
    }

    function reglaFacturaA() {
        return String($root().attr('data-regla-a') || '2,3').split(',').map(function (x) { return parseInt(x, 10); });
    }

    function tipoForzado(idIvaCliente) {
        if (!emisorEsRRII()) return codigoLetra('c', 11);
        return reglaFacturaA().indexOf(idIvaCliente) >= 0 ? codigoLetra('a', 1) : codigoLetra('b', 6);
    }

    function aplicarTipo(cod) {
        $('#feSelectTipo').val(String(cod));
        $('#feHiddenTipo').val(String(cod));
        syncResumenSticky();
    }

    // Recalcula la letra con el emisor y el cliente actuales. Una factura ya emitida conserva la suya.
    function recalcularTipo() {
        if (isYaEmitida()) return;
        const idIva = parseInt($root().attr('data-cliente-idiva'), 10) || 0;
        aplicarTipo(tipoForzado(idIva));
    }

    // Condicion IVA del cliente: viene de la persona (select informativo + hidden que se envia).
    function aplicarCondicionIvaCliente(idIva, textoRespaldo) {
        const texto = COND_IVA_TEXTO[idIva] || textoRespaldo || '';
        if (texto) {
            $('select[name="CondicionIvaAFIP"]').val(texto);
            $('#feHiddenCondicionIva').val(texto);
        }
        $root().attr('data-cliente-idiva', idIva || 0);
    }

    // Si el motor no informa el id numerico de la condicion (SQL Server), se deduce de la abreviatura.
    function idIvaDesdeTexto(texto) {
        const t = String(texto || '').toLowerCase();
        if (t.indexOf('resp') === 0) return 2;
        if (t.indexOf('mono') === 0) return 3;
        if (t.indexOf('exent') === 0) return 4;
        if (t.indexOf('cons') === 0) return 1;
        return 0;
    }

    function datosTitulares() {
        const el = document.getElementById('feTitularesData');
        if (!el) return null;
        try { return JSON.parse(el.textContent); } catch (e) { return null; }
    }

    function textoOpcionTitular(t) {
        let s = t.nombre + ' · CUIT ' + t.cuit + ' · ' + (t.esRRII ? 'Resp. Inscripto' : 'Monotributo');
        if (t.pto) s += ' · PV ' + t.pto;
        if (t.vence) s += ' · cert. vence ' + t.vence;
        if (!t.disponible && t.motivo) s += ' (' + t.motivo + ')';
        return s;
    }

    // Completa el select "Facturar a nombre de" con los titulares del modal (los no disponibles, deshabilitados).
    function inicializarSelectorTitular() {
        const cfg = datosTitulares();
        const $sel = $('#feSelectTitular');
        if (!cfg || !$sel.length || $sel.data('fe-lleno')) return;

        $sel.empty();
        (cfg.titulares || []).forEach(function (t) {
            const $o = $('<option></option>').val(t.id).text(textoOpcionTitular(t));
            if (!t.disponible) $o.prop('disabled', true);
            $sel.append($o);
        });
        const actual = cfg.actual || (cfg.titulares.length ? cfg.titulares[0].id : 0);
        $sel.val(String(actual));
        $sel.data('fe-lleno', true);
        evaluarSugerenciaInline();
    }

    // Cambiar de titular vale SOLO para esta factura (no se recuerda ni toca la sucursal) y no recarga el modal:
    // actualiza el bloque del emisor, el punto de venta y la letra, y conserva todo lo que el usuario ya edito.
    function aplicarTitular(id) {
        const cfg = datosTitulares();
        if (!cfg) return;
        const t = (cfg.titulares || []).filter(function (x) { return x.id === id; })[0];
        if (!t || !t.disponible) return;

        $('#feIdTitular').val(t.id);
        $('#feEmisorNombre').text(t.nombre);
        $('#feHeaderEmisor').text(t.nombre);
        $('#feEmisorCuit').text(t.cuit);
        $root().attr('data-emisor-rrii', t.esRRII ? '1' : '0');
        $('input[name="PtoVtaAfip"]').val(t.pto);
        $('#feSelectTitular').val(String(t.id));
        recalcularTipo();
        syncResumenSticky();
        evaluarSugerenciaInline();
    }

    $(document).on('change.feTitular', '#feSelectTitular', function () {
        aplicarTitular(parseInt($(this).val(), 10) || 0);
    });

    // "Nueva factura sin venta": el cliente se elige DENTRO del modal, asi que la sugerencia "para Factura A hay
    // que facturar con un titular RI" se evalua aca al elegir cliente (con venta ya se mostro antes de abrir).
    function evaluarSugerenciaInline() {
        const $aviso = $('#feSugerenciaTitular');
        if (!$aviso.length) return;
        $aviso.addClass('d-none').empty();
        if (!esModoSinVenta() || isYaEmitida() || emisorEsRRII()) return;
        if ((parseInt($root().attr('data-cliente-idiva'), 10) || 0) !== 2) return;

        const cfg = datosTitulares();
        const candidatos = ((cfg && cfg.titulares) || []).filter(function (t) { return t.esRRII && t.disponible; });
        if (!candidatos.length) return;

        const $texto = $('<span></span>').text('El cliente es Responsable Inscripto: este titular solo puede emitirle Factura C. Si quiere Factura A, facturá con ');
        $aviso.append($texto);
        candidatos.forEach(function (t, i) {
            if (i > 0) $aviso.append(document.createTextNode(' o '));
            $aviso.append($('<button type="button" class="btn btn-sm btn-outline-primary py-0 mx-1"></button>')
                .text('Usar ' + t.nombre)
                .attr('data-fe-usar-titular', t.id));
        });
        $aviso.removeClass('d-none');
    }

    $(document).on('click.feTitular', '[data-fe-usar-titular]', function () {
        aplicarTitular(parseInt($(this).attr('data-fe-usar-titular'), 10) || 0);
    });

    // El selector se llena al mostrarse el modal (los datos viajan embebidos en el propio modal).
    $(document).on('shown.bs.modal.feTitular', '#modalFacturaElectronica', function () {
        inicializarSelectorTitular();
    });

    // Sugerencia ANTES de abrir el modal de una venta: si el cliente es Responsable Inscripto y el titular de la
    // sucursal no lo es, pregunta si se quiere facturar con un titular RI (solo para esta factura). abrirFn(idTitular)
    // abre el modal (0 = el titular de la sucursal). Cualquier cierre que no sea confirmar equivale a "No", y
    // el modal SIEMPRE se abre (una falla de la consulta nunca bloquea la factura).
    window.FacturaElectronica = window.FacturaElectronica || {};
    window.FacturaElectronica.sugerirTitular = function (idVenta, abrirFn) {
        let abierto = false;
        function abrir(idTitular) {
            if (abierto) return;
            abierto = true;
            abrirFn(idTitular || 0);
        }

        if (!idVenta || typeof Swal === 'undefined') { abrir(0); return; }

        $.ajax({
            url: (window.AppUrls && window.AppUrls.ventasSugerenciaTitular) || '/Ventas/SugerenciaTitular',
            type: 'GET',
            dataType: 'json',
            data: { idVenta: idVenta },
            timeout: 8000
        })
            .done(function (resp) {
                if (!resp || !resp.ok || !resp.sugerir || !resp.opciones || !resp.opciones.length) { abrir(0); return; }

                const opciones = resp.opciones;
                const varias = opciones.length > 1;
                const opts = {
                    icon: 'question',
                    title: 'Cliente Responsable Inscripto',
                    html: '<div class="text-left">'
                        + $('<div></div>').text((resp.actual && resp.actual.nombre ? resp.actual.nombre : 'El titular actual')
                            + ' solo puede emitir Factura C. Para hacerle Factura A hay que facturar a nombre de un titular Responsable Inscripto.').html()
                        + '</div>',
                    showCancelButton: true,
                    allowOutsideClick: false,
                    confirmButtonText: varias ? 'Facturar con el titular elegido' : ('Sí, facturar con ' + opciones[0].nombre),
                    cancelButtonText: 'No, seguir con Factura C'
                };
                if (varias) {
                    const inputOptions = {};
                    opciones.forEach(function (o) { inputOptions[o.id] = o.nombre + ' (CUIT ' + o.cuit + ')'; });
                    opts.input = 'select';
                    opts.inputOptions = inputOptions;
                }

                Swal.fire(opts).then(function (r) {
                    if (r && r.isConfirmed) {
                        abrir(varias ? (parseInt(r.value, 10) || 0) : opciones[0].id);
                    } else {
                        abrir(0);
                    }
                }, function () { abrir(0); });
            })
            .fail(function () { abrir(0); });
    };

    // Bug real (tercera ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md "modal Factura
    // Electronica: bloque blanco"): _FacturaElectronica.cshtml (solo en el flujo "Nueva factura
    // sin venta") inyecta #modalBuscarPersona ANIDADO dentro de #contenedorFacturaElectronica
    // (que tiene overflow:hidden), en vez de vivir como hijo directo de <body> como cualquier
    // otro modal de Bootstrap. custom.css fuerza el mismo z-index fijo para TODOS los modales
    // (sin incrementar por anidamiento), asi que al abrir este 2do modal sobre el de factura, su
    // backdrop terminaba tapando el contenido del modal de factura en vez de quedar bien apilado
    // -- exactamente el "bloque blanco" reportado. Fix: mover el nodo a <body> antes de
    // mostrarlo (patron estandar de Bootstrap para modales), y sacarlo de ahi al cerrarse para
    // que la proxima inyeccion AJAX de #contenedorFacturaElectronica (con su propio
    // #modalBuscarPersona nuevo) no quede duplicando el id. #modalBuscarPersona se reusa tal
    // cual en otros 2 contextos (buscador normal de POS.cshtml, compras.js) -- ninguno de los 2
    // lo tiene nunca como hijo directo de <body>, asi que el chequeo de mas abajo no los afecta.
    $(document).on('click', '#btnFeBuscarCliente', function () {
        $('body > #modalBuscarPersona').remove();
        $('#modalBuscarPersona').appendTo(document.body);
        $('#modalBuscarPersona').modal('show');
        $('#filtroPersona').val('');
        cargarPersonasFactura('');
    });

    // Bug real encontrado verificando el fix de arriba con capturas reales (2026-09-10, ver
    // docs/DECISIONS.md): con #modalBuscarPersona ya como hijo directo de <body>, el fade-out de
    // Bootstrap (~150-300ms, semi-transparente) quedaba SIN el recorte que antes le daba
    // #contenedorFacturaElectronica (overflow:hidden) -- durante esa transicion se veia un
    // "fantasma" de la tabla de busqueda de personas flotando encima del modal de factura. Se
    // corta la transicion apenas empieza a cerrarse (hide.bs.modal, antes de que arranque el
    // fade) en vez de esperar a que termine sola -- solo afecta esta reapertura (se remueve del
    // DOM igual al terminar), no cambia nada en los otros 2 usos de #modalBuscarPersona (ahi no
    // hay otro modal detras para que el fade-out se note como bug).
    $(document).on('hide.bs.modal', '#modalBuscarPersona', function () {
        if ($(this).parent().is('body')) $(this).css({ display: 'none', opacity: '0' });
    });

    $(document).on('hidden.bs.modal', '#modalBuscarPersona', function () {
        if ($(this).parent().is('body')) $(this).remove();
    });

    $(document).on('shown.bs.modal', '#modalBuscarPersona', function () {
        if (!esModoSinVenta()) return;
        $('#filtroPersona').trigger('focus');
    });

    $(document).on('input', '#filtroPersona', function () {
        if (!esModoSinVenta()) return;
        cargarPersonasFactura($(this).val());
    });

    $(document).on('click', '#tablaPersonas tr.fila-persona', function () {
        if (!esModoSinVenta()) return;
        $('#tablaPersonas tr.fila-persona').removeClass('is-selected');
        $(this).addClass('is-selected');
    });

    $(document).on('dblclick', '#tablaPersonas tr.fila-persona', function () {
        if (!esModoSinVenta()) return;
        seleccionarPersonaFactura($(this));
    });

    $(document).on('keydown', '#filtroPersona', function (e) {
        if (!esModoSinVenta()) return;

        if (e.key === 'Enter') {
            e.preventDefault();

            const $target = $('#tablaPersonas tr.fila-persona.is-selected').first().length
                ? $('#tablaPersonas tr.fila-persona.is-selected').first()
                : $('#tablaPersonas tr.fila-persona').first();

            if ($target.length) seleccionarPersonaFactura($target);
            return;
        }

        const digit = altDigitFromEvent(e);
        if (digit != null) {
            e.preventDefault();
            armarSupresionCaracterAlt();
            const $targetDigit = $('#tablaPersonas tr.fila-persona').eq(digit - 1);
            if ($targetDigit.length) seleccionarPersonaFactura($targetDigit);
        }
    });

    // =========================
    // Submit
    // =========================
    function enviarGenerarFactura($form, $btn, esSinVenta) {
        const datos = $form.serialize();

        $.ajax({
            url: conPos((window.AppUrls && window.AppUrls.ventasGenerarFactura) || '/Ventas/GenerarFactura'),
            type: 'POST',
            headers: { RequestVerificationToken: tokenAntiForgery() },
            data: datos
        })
            .done(function (resp) {
                if (resp && resp.ok) {
                    const esActualizacion = isYaEmitida() || resp.updated === true;
                    const tituloFactura = esActualizacion ? 'Factura actualizada correctamente' : 'Factura registrada correctamente';
                    const detalleFactura = esActualizacion ? (resp.msg || 'Los cambios se guardaron correctamente.') : ('Nro: ' + (resp.nro || ''));

                    // En el POS el resultado se muestra resaltado DENTRO del modal "Venta completada"
                    // (pedido del usuario 2026-09-25: un solo modal en vez de dos, el aviso de factura
                    // no tapa al de venta). POS.cshtml lo consume en mostrarModalPostVenta. En las demas
                    // pantallas (listado de facturas, detalle) no existe ese modal: se mantiene el aviso.
                    if (document.getElementById('modalPostVentaBasico')) {
                        window.__pvbFacturaResultado = { titulo: tituloFactura, detalle: detalleFactura };
                    } else {
                        Swal.fire({
                            icon: 'success',
                            title: tituloFactura,
                            text: detalleFactura
                        });
                    }

                    // Bug real (2026-09-11, ver docs/DECISIONS.md): el evento se disparaba
                    // sincronicamente justo despues de pedir el hide, pero modal('hide') de
                    // Bootstrap 5 es asincronico (~150-300ms de fade) -- el modal seguia
                    // display:block mientras el listener de abajo (POS.cshtml) ya abria
                    // #modalPostVentaBasico, y como ambos quedaban empatados en el mismo
                    // z-index forzado por custom.css, el modal de Factura (todavia visible,
                    // mas adelante en el DOM) tapaba los clicks del modal recien reabierto.
                    // Se espera a que termine de cerrarse de verdad (hidden.bs.modal) antes
                    // de disparar el evento -- se asume que el modal esta abierto y sin otra
                    // transicion en curso en este punto (el boton que llega hasta aca ya se
                    // deshabilita antes del AJAX, evita el doble submit).
                    $('#modalFacturaElectronica').one('hidden.bs.modal', function () {
                        if (esActualizacion) {
                            $(document).trigger('factura:actualizada', [resp]);
                        } else {
                            $(document).trigger('venta:facturada', [resp]);
                        }
                    });
                    $('#modalFacturaElectronica').modal('hide');

                    // La linea temporal de la venta manual ya cumplio su proposito
                    // (la factura ya tiene CAE): se limpia sin bloquear el cierre del modal.
                    if (esSinVenta) {
                        const idVentaCreada = parseInt($('#feIdVenta').val() || '0', 10) || 0;
                        if (idVentaCreada) {
                            $.ajax({
                                url: conPos(window.AppUrls.ventasLimpiarLineasVentaManual),
                                type: 'POST',
                                headers: { RequestVerificationToken: tokenAntiForgery() },
                                data: { idVenta: idVentaCreada }
                            });
                        }
                    }
                } else {
                    // Titulares fiscales: si el servidor corrigio la letra (el titular o el cliente cambiaron), el modal
                    // queda abierto con la letra correcta para reintentar.
                    if (resp && resp.codigo === 'LETRA_CAMBIO' && resp.tipoEsperado && !isYaEmitida()) {
                        aplicarTipo(resp.tipoEsperado);
                    }
                    Swal.fire({
                        icon: 'error',
                        title: 'Error',
                        text: (resp && resp.msg) ? resp.msg : 'Error desconocido'
                    });
                }
            })
            .fail(function () {
                Swal.fire({
                    icon: 'error',
                    title: 'Error',
                    text: 'Error en la petición'
                });
            })
            .always(function () {
                $btn.prop('disabled', false);
            });
    }

    $(document).on('submit', '#formFacturaElectronica', function (e) {
        e.preventDefault();

        const $form = $(this);
        if (!$('#feAgruparItemUnitario').is(':checked') || $('#feDescItemUnitario').is(':disabled')) {
            $('#feAgruparItemUnitarioHidden').val('false');
            $('#feDescItemUnitario').val('');
        }
        if (!$('#feUsarObservaciones').is(':checked') || $('#feObservaciones').is(':disabled')) {
            $('#feObservaciones').val('');
        }

        const $btn = $form.find('#btnRegistrarFactura').prop('disabled', true);
        const esSinVenta = esModoSinVenta();

        if (!esSinVenta) {
            enviarGenerarFactura($form, $btn, false);
            return;
        }

        // Modo sin venta asociada: primero se crea una venta real minima (Efectivo,
        // 1 linea con el Total ingresado) para que GenerarFactura funcione sin cambios.
        const idPersona = parseInt($('#feIdPersonaSeleccionada').val() || '0', 10) || 0;
        const montoTotal = toNum($('#feMontoTotalManual').val());
        const idAlicuota = parseInt($('#feAlicuotaManual').val() || '0', 10) || 0;
        const alicuotaPct = toNum($('#feAlicuotaManual option:selected').data('pct'));

        if (!idPersona) {
            Swal.fire({ icon: 'error', title: 'Error', text: 'Seleccioná un cliente.' });
            $btn.prop('disabled', false);
            return;
        }
        if (!montoTotal || montoTotal <= 0) {
            Swal.fire({ icon: 'error', title: 'Error', text: 'Ingresá el monto total a facturar.' });
            $btn.prop('disabled', false);
            return;
        }

        $.ajax({
            url: conPos(window.AppUrls.ventasCrearVentaManual),
            type: 'POST',
            headers: { RequestVerificationToken: tokenAntiForgery() },
            data: {
                idPersona: idPersona,
                montoTotal: toServerDec(montoTotal, 2),
                idAlicuotaIva: idAlicuota,
                alicuotaIva: alicuotaPct,
                // Titulares fiscales: el servidor valida titular, certificado y letra ANTES de crear la venta manual
                // (si no, cada rechazo dejaria una venta huerfana).
                idTitular: parseInt($('#feIdTitular').val() || '0', 10) || 0,
                cbteTipo: parseInt($('#feHiddenTipo').val() || '0', 10) || 0
            }
        })
            .done(function (resp) {
                if (!resp || !resp.ok) {
                    if (resp && resp.codigo === 'LETRA_CAMBIO' && resp.tipoEsperado) aplicarTipo(resp.tipoEsperado);
                    Swal.fire({ icon: 'error', title: 'Error', text: (resp && resp.msg) ? resp.msg : 'No se pudo crear la venta.' });
                    $btn.prop('disabled', false);
                    return;
                }

                $('#feIdVenta').val(resp.idVenta);
                enviarGenerarFactura($form, $btn, true);
            })
            .fail(function () {
                Swal.fire({ icon: 'error', title: 'Error', text: 'Error en la petición' });
                $btn.prop('disabled', false);
            });
    });

    $(document).on('click', '#btnCerrarVentaSinFacturar', function () {
        const $btn = $(this);
        const $form = $('#formFacturaElectronica');
        const idVenta = parseInt($form.find('input[name="IdVenta"]').val() || '0', 10) || 0;

        if (!idVenta) {
            Swal.fire({
                icon: 'error',
                title: 'Error',
                text: 'No se encontró la venta a cerrar.'
            });
            return;
        }

        // El didOpen puntual que este Swal tenia (desactivar focusin.bs.modal + forzar foco a
        // mano) quedo redundante 2026-09-10 -- ver docs/DECISIONS.md "Batch 1: Enter en
        // SweetAlert2 (items 4+9)": swal-single-confirm.js ahora tambien envuelve los Swal con
        // showCancelButton:true, y su listener de Enter dispara Swal.clickConfirm() directo en
        // fase de captura sobre document (no depende de que el boton tenga el foco real), asi que
        // el robo de foco de Bootstrap ya no afecta si Enter confirma o no.
        Swal.fire({
            icon: 'warning',
            title: 'Cerrar venta sin facturar',
            text: 'Se cerrará la venta sin emitir factura electrónica y se continuará con una nueva venta.',
            showCancelButton: true,
            focusConfirm: true,
            confirmButtonText: 'Sí, cerrar venta',
            cancelButtonText: 'Cancelar'
        }).then(function (result) {
            if (!result.isConfirmed) return;

            $btn.prop('disabled', true);
            $('#btnRegistrarFactura').prop('disabled', true);

            $.ajax({
                url: conPos((window.AppUrls && window.AppUrls.ventasCerrarSinFacturar) || '/Ventas/CerrarVentaSinFacturar'),
                type: 'POST',
                headers: { RequestVerificationToken: tokenAntiForgery() },
                data: { idVenta: idVenta }
            })
                .done(function (resp) {
                    if (resp && resp.ok) {
                        // Mismo bug y mismo fix que en enviarGenerarFactura (2026-09-11, ver
                        // docs/DECISIONS.md): esperar hidden.bs.modal real antes de disparar el
                        // evento, para no dejar 2 modales de Bootstrap transicionando a la vez.
                        $('#modalFacturaElectronica').one('hidden.bs.modal', function () {
                            $(document).trigger('venta:cerradaSinFacturar', [resp]);
                        });
                        $('#modalFacturaElectronica').modal('hide');
                        return;
                    }

                    Swal.fire({
                        icon: 'error',
                        title: 'Error',
                        text: (resp && resp.msg) ? resp.msg : 'No se pudo cerrar la venta sin facturar.'
                    });
                })
                .fail(function () {
                    Swal.fire({
                        icon: 'error',
                        title: 'Error',
                        text: 'Error en la petición'
                    });
                })
                .always(function () {
                    $btn.prop('disabled', false);
                    $('#btnRegistrarFactura').prop('disabled', false);
                });
        });
    });

    // La X del header no debe cerrar el modal "por atras": debe pasar por
    // la misma logica que el boton Cancelar (que ya decide si hace falta
    // forzar "Cerrar venta sin facturar" segun la forma de pago).
    $(document).on('click', '#btnCerrarXFacturaElectronica', function (e) {
        e.preventDefault();
        $('#btnCancelarFacturaElectronica').trigger('click');
    });

    $(document).on('click', '#btnCancelarFacturaElectronica', function (e) {
        if (!requiereConfirmacionCancelarSinFacturar()) return;

        const $btnCerrarSinFacturar = $('#btnCerrarVentaSinFacturar');
        if (!$btnCerrarSinFacturar.length || $btnCerrarSinFacturar.prop('disabled')) return;

        e.preventDefault();
        e.stopImmediatePropagation();
        $btnCerrarSinFacturar.trigger('click');
    });

    $(document).on('click', '#btnGenerarNotaCredito', function () {
        if (!window.Swal) {
            generarNotaCredito();
            return;
        }

        Swal.fire({
            icon: 'question',
            title: 'Generar nota de crédito',
            text: '¿Confirmás generar la nota de crédito para esta factura?',
            showCancelButton: true,
            confirmButtonText: 'Generar nota de crédito',
            cancelButtonText: 'Cancelar'
        }).then(function (result) {
            if (result.isConfirmed) {
                generarNotaCredito();
            }
        });
    });

})();
