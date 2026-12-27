(function (window, $) {
    'use strict';

    if (!window || !$) return;

    function parseNumber(value) {
        if (value === null || value === undefined) return { ok: false, value: 0 };

        var text = String(value).trim();
        if (!text) return { ok: false, value: 0 };

        text = text.replace(/\s/g, '');

        var lastComma = text.lastIndexOf(',');
        var lastDot = text.lastIndexOf('.');
        var decimalSep = '';

        if (lastComma >= 0 && lastDot >= 0) {
            decimalSep = lastComma > lastDot ? ',' : '.';
        } else if (lastComma >= 0) {
            decimalSep = ',';
        } else if (lastDot >= 0) {
            decimalSep = '.';
        }

        var normalized = '';
        var decimalIndex = decimalSep ? text.lastIndexOf(decimalSep) : -1;

        for (var i = 0; i < text.length; i++) {
            var ch = text.charAt(i);
            if (ch >= '0' && ch <= '9') {
                normalized += ch;
            } else if (ch === '-' && normalized.length === 0) {
                normalized += ch;
            } else if ((ch === ',' || ch === '.') && i === decimalIndex) {
                normalized += '.';
            }
        }

        if (!normalized || normalized === '-' || normalized === '.' || normalized === '-.') {
            return { ok: false, value: 0 };
        }

        var num = parseFloat(normalized);
        return { ok: !isNaN(num), value: isNaN(num) ? 0 : num };
    }

    function toNumber(value) {
        return parseNumber(value).value;
    }

    function escapeHtml(value) {
        return String(value == null ? '' : value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    // Alt+1..9 selecciona la fila N -- fila superior (DigitN) o numpad (NumpadN), matcheado por
    // e.code (no e.key: en layouts no-US Alt puede alterar el caracter que reporta e.key).
    // Duplicado a proposito en cada modal de seleccion (no hay modulo de utils compartido en este
    // proyecto, mismo criterio que form-hotkeys.js/persona-buscar.js/compras.js).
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

    function formatNumber(value, decimals) {
        var places = typeof decimals === 'number' ? decimals : 3;
        return toNumber(value).toFixed(places);
    }

    function formatNumberForPost(value) {
        var parsed = parseNumber(value);
        if (!parsed.ok) return '';
        return String(parsed.value).replace('.', ',');
    }

    function buildState(config) {
        return {
            config: config || {},
            lineas: [],
            noCargados: [],
            draftTimer: null,
            filtrosComprasPesajeTimer: null,
            filtrosPesajesTimer: null,
            productoTimer: null,
            productoRequestSeq: 0,
            focoCodigoTimer: null,   // foco a Codigo pendiente (focusCodigo); una busqueda nueva lo cancela
            comprasPesajeDetalle: {},
            loadingDetalleCompraPesaje: {},
            // Pesajes que el usuario desvinculo en esta edicion (id -> true). Se aplican al Guardar:
            // getPesajesVinculados() los omite y SincronizarPesajesVinculados les saca el vinculo.
            pesajesDesvinculados: {},
            // Ultimo listado del modal "Vincular pesajes": permite redibujarlo (p. ej. tras
            // desvincular) sin volver al servidor.
            pesajesVinculablesItems: [],
            loadingPersonaModal: false,
            loadingNoCargados: false,
            loadingComprasPesaje: false,
            loadingPesajesVinculables: false,
            loadingPorcentajes: false,
            generandoAjuste: false,
            balanzaDisponible: false,
            balanzaFaltanteDetectada: false,
            balanzaDesactivadaManual: false,
            balanzaPolling: null,
            balanzaClientStarted: false,
            balanzaUltimaLectura: null,
            focusAgregarPendiente: false,
            // Escritorio: orden de carga (columna #, indice real + 1); celular: "creado" (su selector solo tiene opciones de creado).
            sortKey: (window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches) ? 'creado' : 'orden',
            // En el celular arranca en "ultimos primero": lo recien cargado queda arriba, cerca del formulario (2026-10-27, mismo
            // criterio que Movimientos; en desktop sigue el orden de carga). El orden guardado no depende de esto: los hidden
            // Lineas[i] salen de state.lineas (ver rebuildHiddenInputs).
            sortDirection: (window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches) ? 'desc' : 'asc',
            searchText: '',
            // Corregir una linea (2026-11-19, linea-editor.js): { index, valor, error } mientras el panel esta abierto; null si no.
            // filasCambiadas = indices que acaban de cambiar (destello hasta el proximo repintado).
            editor: null,
            filasCambiadas: [],
            // Indices de las lineas recien agregadas (destello de alta, linea-editor.css): se vacia en el repintado que las muestra.
            filasNuevas: [],
            // Borrador en servidor (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/
            // Embutidos"): instancia de BorradorGenerico.crear() cuando esta habilitado, o null
            // cuando no (ahi se sigue con localStorage/CapturaRespaldo de siempre).
            borradorGenerico: null,
            // Si hay algo para resguardar (vigilarCambios); null sin borrador en servidor.
            vigia: null,
            // Aviso de "ya abierto en otra pestaña" (documento-abierto.js): se arma en StockUI.init, null si el script no esta.
            documento: null
        };
    }

    function getState($form) {
        return $form.data('__stockState');
    }

    function setState($form, state) {
        $form.data('__stockState', state);
    }

    // duracionMs opcional: los avisos largos (ej. cambio de signo al cambiar la accion) necesitan mas que los 2,2 s por defecto.
    // Si llega otro aviso antes de que venza el anterior, el temporizador viejo se cancela para no taparlo.
    function showFeedback($form, text, duracionMs) {
        var $feedback = $form.find('#stockFeedback');
        window.clearTimeout($feedback.data('timerFeedback'));
        $feedback.text(text).removeClass('d-none');
        $feedback.data('timerFeedback', window.setTimeout(function () {
            $feedback.addClass('d-none').text('');
        }, duracionMs || 2200));
    }

    function focusCantidadManual($form) {
        window.setTimeout(function () {
            var $input = $form.find('#txtCantKgs');
            if (!$input.prop('readonly')) {
                $input.focus().select();
            }
        }, 20);
    }

    // Cantidad con el foco SIEMPRE (2026-11-13, igual que Kgs. en Movimientos): con la balanza activa el campo es de solo lectura y focusCantidadManual no
    // lo enfoca, pero igual tiene que recibir el cursor para que Enter registre la linea (Codigo, Enter -> Cantidad, Enter -> registra).
    function enfocarCantidad($form) {
        window.setTimeout(function () {
            $form.find('#txtCantKgs').focus().select();
        }, 20);
    }

    function focusAgregarLinea($form) {
        window.setTimeout(function () {
            $form.find('#btnAgregarLineaStock').focus();
        }, 20);
    }

    //function focusCodigo($form) {
    //    window.setTimeout(function () {
    //        var $input = $form.find('#txtCodigoProducto');
    //        if (!$input.length) return;
    //        $input.focus();
    //        var input = $input.get(0);
    //        if (input && typeof input.setSelectionRange === 'function') {
    //            var end = ($input.val() || '').toString().length;
    //            input.setSelectionRange(end, end);
    //        }
    //    }, 20);
    //}


    function supportsSelection(input) {
        if (!input) return false;
        // algunos navegadores exponen setSelectionRange pero no lo permiten en type="number"
        return typeof input.setSelectionRange === 'function' && input.type !== 'number';
    }

    // Foco a Codigo con 20 ms de demora. El temporizador queda en el estado del formulario para que una busqueda nueva lo cancele
    // (cancelarFocoCodigo): suelto, si llegaba tarde devolvia el cursor a Codigo cuando el Enter ya lo habia llevado a Cantidad (2026-11-25).
    function focusCodigo($form) {
        var state = getState($form);
        cancelarFocoCodigo($form);
        var timer = window.setTimeout(function () {
            if (state) state.focoCodigoTimer = null;
            var $input = $form.find('#txtCodigoProducto');
            if (!$input.length) return;
            $input.focus();
            var input = $input.get(0);
            if (supportsSelection(input)) {
                var end = ($input.val() || '').toString().length;
                try {
                    input.setSelectionRange(end, end);
                } catch (e) {
                    // protegemos contra navegadores/implementaciones inesperadas
                }
            }
        }, 20);
        if (state) state.focoCodigoTimer = timer;
    }

    // Descarta un foco a Codigo que todavia no se ejecuto.
    function cancelarFocoCodigo($form) {
        var state = getState($form);
        if (!state) return;
        window.clearTimeout(state.focoCodigoTimer);
        state.focoCodigoTimer = null;
    }


    // Alto de Observaciones segun los renglones que ocupa el texto en pantalla (cuenta los que bajan solos por el ancho).
    // Al cargar o modificar crece con el texto. En modo ver: texto + 1 renglon, con tope de 5; si el texto pasa de 5, scrollea adentro.
    // Va con !important porque la hoja de escritorio fija altos con !important. Los minimos estan en stock-editar-resaltado.css.
    var OBSERVACIONES_MAX_RENGLONES_VER = 5;
    function autoResizeObservaciones($form) {
        var campo = $form.find('#Observaciones')[0];
        if (!campo || !campo.offsetWidth) return; // oculto: no se puede medir

        var estilo = window.getComputedStyle(campo);
        var altoRenglon = parseFloat(estilo.lineHeight) || (parseFloat(estilo.fontSize) * 1.5);
        var relleno = parseFloat(estilo.paddingTop) + parseFloat(estilo.paddingBottom);
        var bordes = parseFloat(estilo.borderTopWidth) + parseFloat(estilo.borderBottomWidth);

        // Se achica a cero para que scrollHeight mida solo el texto.
        campo.style.setProperty('min-height', '0', 'important');
        campo.style.setProperty('height', '0', 'important');
        var renglonesTexto = campo.value ? Math.max(1, Math.round((campo.scrollHeight - relleno) / altoRenglon)) : 0;
        campo.style.removeProperty('min-height');

        var modoVer = $form.hasClass('edit-readonly-active');
        var renglones = Math.max(1, renglonesTexto);
        if (modoVer && renglonesTexto > 0) {
            renglones = Math.min(renglonesTexto + 1, OBSERVACIONES_MAX_RENGLONES_VER);
        }

        campo.style.setProperty('height', Math.ceil(renglones * altoRenglon + relleno + bordes) + 'px', 'important');
        campo.style.setProperty('overflow-y', modoVer && renglonesTexto > OBSERVACIONES_MAX_RENGLONES_VER ? 'auto' : 'hidden', 'important');
    }

    function showWarning($form, text) {
        var $warning = $form.find('#stockWarning');
        $warning.text(text).removeClass('d-none');
        window.setTimeout(function () {
            $warning.addClass('d-none').text('');
        }, 1600);
    }

    function clearWarning($form) {
        $form.find('#stockWarning').addClass('d-none').text('');
    }

    function showNoCargadosWarning($form, text) {
        var $warning = $('#stockNoCargadosWarning');
        $warning.text(text).removeClass('d-none');
    }

    function clearNoCargadosWarning() {
        $('#stockNoCargadosWarning').addClass('d-none').text('');
    }

    function getNoCargadosModal() {
        return $('#modalProductosNoCargadosStock');
    }

    function getPorcentajesModal() {
        return $('#modalPorcentajesPesajeStock');
    }

    function getComprasPesajeModal() {
        return $('#modalSeleccionCompraPesajeStock');
    }

    function getVincularPesajesModal() {
        return $('#modalVincularPesajesStock');
    }

    function showPorcentajeWarning(text) {
        $('#stockPorcentajeWarning').text(text).removeClass('d-none');
    }

    function clearPorcentajeWarning() {
        $('#stockPorcentajeWarning').addClass('d-none').text('');
    }

    function showComprasPesajeWarning(text) {
        $('#stockComprasPesajeWarning').text(text).removeClass('d-none');
    }

    function clearComprasPesajeWarning() {
        $('#stockComprasPesajeWarning').addClass('d-none').text('');
    }

    function showVincularPesajesWarning(text) {
        $('#stockVincularPesajesWarning').text(text).removeClass('d-none');
    }

    function clearVincularPesajesWarning() {
        $('#stockVincularPesajesWarning').addClass('d-none').text('');
    }

    function getNoCargadosSeleccionados() {
        var seleccionados = getNoCargadosModal().data('selectedNoCargados');
        return seleccionados && typeof seleccionados === 'object' ? seleccionados : {};
    }

    function setNoCargadosSeleccionados(seleccionados) {
        getNoCargadosModal().data('selectedNoCargados', seleccionados || {});
    }

    function syncSeleccionNoCargadosDesdeTabla() {
        var seleccionados = getNoCargadosSeleccionados();
        getNoCargadosModal().find('.js-no-cargado-check').each(function () {
            var itemId = parseInt($(this).data('id'), 10) || 0;
            if (itemId <= 0) return;

            if ($(this).is(':checked')) {
                seleccionados[itemId] = true;
            } else {
                delete seleccionados[itemId];
            }
        });
        setNoCargadosSeleccionados(seleccionados);
    }

    function showNoCargadosInfo(text) {
        $('#stockNoCargadosInfo').text(text).removeClass('d-none');
    }

    function clearNoCargadosInfo() {
        $('#stockNoCargadosInfo').addClass('d-none').text('');
    }

    function syncCantidadReadonly($form) {
        var state = getState($form);
        var hayProducto = !!$.trim($form.find('#txtProductoId').val() || '');
        var soloLecturaVista = $form.hasClass('edit-readonly-active');
        var soloLecturaBalanza = !!(state && state.balanzaDisponible && $form.find('#chkBalanzaLinea').is(':checked') && (!hayProducto || esPesableActual($form)));
        var soloLectura = soloLecturaVista || soloLecturaBalanza;
        $form.find('#txtCantKgs').prop('readonly', soloLectura);
    }

    function esAccionVisible($button) {
        return !!($button && $button.length && !$button.prop('disabled') && !$button.hasClass('d-none'));
    }

    function getPrimaryActionButton($form) {
        var $modify = $form.find('#btnHabilitarEdicionStock');
        var $save = $form.find('#btnGuardarStock');

        if (esAccionVisible($modify)) return $modify;
        if (esAccionVisible($save)) return $save;
        return $();
    }

    function syncPrimaryAction($form) {
        if (!$form || !$form.length) return;

        var esEdicion = (parseInt($form.find('#IdCompra').val(), 10) || 0) > 0;
        if (!esEdicion) return;

        var $modify = $form.find('#btnHabilitarEdicionStock');
        var $save = $form.find('#btnGuardarStock');
        if (!$modify.length || !$save.length) return;

        var readOnly = $form.hasClass('edit-readonly-active');

        $modify.removeAttr('accesskey');
        $save.removeAttr('accesskey');

        if (readOnly) {
            $modify
                .html('<i class="fas fa-edit mr-1"></i> Modificar')
                .toggleClass('d-none', false)
                .attr('title', 'Modificar (Alt+Enter)');

            $save
                .toggleClass('d-none', true)
                .attr('title', 'Guardar stock (Alt+Enter)');
            return;
        }

        $modify.toggleClass('d-none', true);
        $save
            .toggleClass('d-none', false)
            .attr('title', 'Guardar stock (Alt+Enter)');
    }

    function normalizeLinea(linea) {
        return {
            index: linea.Index || linea.index || 0,
            idCorte: linea.IdCorte || linea.idCorte || 0,
            codigo: linea.Codigo || linea.codigo || '',
            producto: linea.Producto || linea.producto || linea.CorteNombre || linea.corteNombre || '',
            cantKgs: toNumber(linea.CantKgs || linea.cantKgs),
            balanza: linea.Balanza === true || linea.balanza === true,
            taraGramos: Number(linea.TaraGramos || linea.taraGramos) || 0,
            taraAdvertida: linea.taraAdvertida === true, // solo en pantalla: no se guarda
            creadoTexto: linea.CreadoTexto || linea.creadoTexto || '',
            pesable: linea.Pesable === true || linea.pesable === true,
            noContado: linea.NoContado === true || linea.noContado === true,
            idPesajeVinculado: linea.IdPesajeVinculado || linea.idPesajeVinculado || 0,
            pesajeVinculadoTexto: linea.PesajeVinculadoTexto || linea.pesajeVinculadoTexto || '',
            // Ajuste que salió de un control de stock (control-stock.js): solo se muestran.
            cantCalculada: linea.CantCalculada !== undefined ? linea.CantCalculada : (linea.cantCalculada !== undefined ? linea.cantCalculada : null),
            constanciaTexto: linea.ConstanciaTexto || linea.constanciaTexto || ''
        };
    }

    function setProveedor($form, persona) {
        $form.find('#IdProveedor').val(persona && persona.id ? persona.id : 0);
        $form.find('#razonSocial').val(persona && persona.razon ? persona.razon : '');
        $form.find('#lblProveedorCuit').text(persona && persona.cuit ? ('CUIT: ' + persona.cuit) : 'Sin proveedor seleccionado');
        syncProveedorIndefinido($form);
    }

    // Proveedor sin elegir (vacio o el "Indefinido" de los parametros): el campo se pinta en ambar. Es solo visual, no valida nada.
    function syncProveedorIndefinido($form) {
        var state = getState($form);
        var idProveedor = parseInt($form.find('#IdProveedor').val(), 10) || 0;
        var idIndefinido = parseInt(state && state.config && state.config.proveedorIndefinidoId, 10) || 0;
        $form.find('#bloquePesajeStock').toggleClass('stock-proveedor-indefinido', idProveedor <= 0 || idProveedor === idIndefinido);
    }

    function clearCompraVinculadaPesaje($form) {
        // Pesaje unificado en un Cierre Stock (2026-11-26): cambiar el proveedor no le saca el vinculo al cierre; eso se hace
        // solo desunificandolo desde el cierre.
        var state = getState($form);
        if (state && state.config && state.config.pesajeUnificadoEnCierre) return;
        $form.find('#IdPesajeAjustado').val('');
        $form.find('#stockCompraVinculadaId').text('');
        $form.find('#stockCompraVinculadaProveedor').text('-');
        $form.find('#stockCompraVinculadaFecha').text('-');
        $form.find('#stockCompraVinculadaEstado').addClass('d-none').text('');
        $form.find('#stockCompraVinculadaDatos').removeClass('d-none');
        $form.find('#stockCompraVinculadaBox').addClass('d-none');
    }

    function setCompraVinculadaPesaje($form, compra) {
        var idCompra = compra && compra.idCompra ? parseInt(compra.idCompra, 10) || 0 : 0;
        if (idCompra <= 0) {
            clearCompraVinculadaPesaje($form);
            return;
        }

        $form.find('#IdPesajeAjustado').val(idCompra);
        $form.find('#stockCompraVinculadaId').text('#' + idCompra);
        $form.find('#stockCompraVinculadaProveedor').text(compra.proveedor || '-');
        $form.find('#stockCompraVinculadaFecha').text(compra.fechaCompra || '-');

        var estado = $.trim(compra.estado || '');
        if (estado) {
            $form.find('#stockCompraVinculadaEstado').removeClass('d-none').text(estado);
            $form.find('#stockCompraVinculadaDatos').addClass('d-none');
        } else {
            $form.find('#stockCompraVinculadaEstado').addClass('d-none').text('');
            $form.find('#stockCompraVinculadaDatos').removeClass('d-none');
        }

        $form.find('#stockCompraVinculadaBox').removeClass('d-none');
    }

    function setProductoActual($form, producto) {
        var state = getState($form);
        if (state && state.tara) state.tara.descartar();
        $form.find('#txtProductoId').val(producto && producto.id ? producto.id : '');
        $form.find('#txtCodigoProducto').val(producto && producto.codigo ? producto.codigo : '');
        $form.find('#txtProductoNombre').val(producto && producto.nombre ? producto.nombre : '');
        $form.find('#txtProductoPesable').val(producto && producto.pesable ? 'true' : 'false');
        $form.find('#txtProductoTipo').val(producto && producto.tipo ? producto.tipo : '');
        $form.find('#txtProductoPromedio').val(producto && producto.promedio ? producto.promedio : '');
        actualizarEtiquetaCantidad($form);
    }

    function clearProductoInputs($form, preserveCode) {
        var state = getState($form);
        var codigo = preserveCode ? ($form.find('#txtCodigoProducto').val() || '') : '';
        if (state && state.tara) state.tara.descartar();
        $form.find('#txtProductoId').val('');
        $form.find('#txtCodigoProducto').val(codigo);
        $form.find('#txtProductoNombre').val('');
        $form.find('#txtProductoPesable').val('');
        $form.find('#txtProductoTipo').val('');
        $form.find('#txtProductoPromedio').val('');
        if (state && state.balanzaDisponible && $form.find('#chkBalanzaLinea').is(':checked') && !state.balanzaDesactivadaManual) {
            mostrarPesoVigente($form);
            if (window.CarnisysBalanza) {
                window.CarnisysBalanza.activar();
            }
        } else {
            $form.find('#txtCantKgs').val('');
        }
        actualizarEtiquetaCantidad($form);
        syncCantidadReadonly($form);
    }

    function esPesableActual($form) {
        return String($form.find('#txtProductoPesable').val() || '').toLowerCase() === 'true';
    }

    function actualizarEtiquetaCantidad($form) {
        $form.find('#lblCantidadStock').text('Cantidad');
        syncCantidadReadonly($form);
    }

    function getTipoCompraLabel(tipoCompra) {
        switch (String(tipoCompra || '').toLowerCase()) {
            case 'ingreso stock': return 'Ingreso';
            case 'egreso stock': return 'Egreso';
            case 'cierre stock': return 'Cierre';
            case 'ajuste stock': return 'Ajuste';
            case 'pesaje cortes': return 'Pesaje';
            default: return tipoCompra || '';
        }
    }

    function actualizarContextoNoCargados($form) {
        var sucursal = $form.find('#IdSucursal option:selected').text() || '';
        var fechaRaw = $form.find('#FechaCompra').val() || '';
        var fecha = fechaRaw;

        if (fechaRaw) {
            var dt = new Date(fechaRaw);
            if (!isNaN(dt.getTime())) {
                var dd = String(dt.getDate()).padStart(2, '0');
                var mm = String(dt.getMonth() + 1).padStart(2, '0');
                var yyyy = dt.getFullYear();
                var hh = String(dt.getHours()).padStart(2, '0');
                var mi = String(dt.getMinutes()).padStart(2, '0');
                fecha = dd + '/' + mm + '/' + yyyy + ' ' + hh + ':' + mi;
            }
        }

        $('#lblSucursalNoCargadosContexto').text($.trim(sucursal));
        $('#lblFechaNoCargadosContexto').text($.trim(fecha));
    }

    // Texto de ayuda bajo "Cantidad": la regla de signo de cada accion (misma en la vista, Editar.cshtml).
    function getAyudaCantidad(tipoCompra) {
        switch (String(tipoCompra || '').toLowerCase()) {
            case 'egreso stock': return 'En Egreso las cantidades se guardan en negativo (se convierten solas).';
            case 'ajuste stock': return 'En Ajuste puede ingresar valores positivos o negativos.';
            case 'control stock': return 'Guardar el control no cambia el stock. Si de un producto no queda nada, cargue 0.';
            default: return '';
        }
    }

    // Al cambiar la accion con "Cambiar" (2026-10-27): Egreso -> todas las lineas cargadas a negativas; una accion que no admite
    // negativos (Ingreso, Cierre, Pesaje) -> todas a positivas; Ajuste -> sin cambios (admite ambos signos). Las lineas que se
    // carguen despues siguen la regla de siempre (ver validarLinea). Las de cantidad 0 no se tocan.
    // Devuelve { cantidad: lineas modificadas, sentido: 'negativas' | 'positivas' | '' }. El servidor ya normaliza Egreso a
    // negativo al guardar (StockController); no valida negativos en las demas acciones (deuda, ver docs/DECISIONS.md).
    function aplicarSignoALineas($form, tipoCompra) {
        var state = getState($form);
        var tipo = String(tipoCompra || '').toLowerCase();
        var aNegativo = tipo === 'egreso stock';
        var aPositivo = tipo !== 'egreso stock' && tipo !== 'ajuste stock';
        var cantidad = 0;

        if (!aNegativo && !aPositivo) return { cantidad: 0, sentido: '' };

        $.each(state.lineas, function (_, linea) {
            var valor = toNumber(linea.cantKgs);
            if (!valor) return;
            var nuevo = aNegativo ? -Math.abs(valor) : Math.abs(valor);
            if (nuevo !== valor) {
                linea.cantKgs = nuevo;
                cantidad++;
            }
        });

        return { cantidad: cantidad, sentido: aNegativo ? 'negativas' : 'positivas' };
    }

    // Aviso al cambiar de accion: dice como quedaron las lineas cargadas y como se cargaran las proximas.
    function avisarCambioSignoCantidad($form, tipoCompra, resultado) {
        var etiqueta = getTipoCompraLabel(tipoCompra);
        var tipo = String(tipoCompra || '').toLowerCase();
        var texto;

        if (tipo === 'ajuste stock') {
            texto = 'Acción cambiada a ' + etiqueta + ': puede cargar cantidades positivas o negativas. Las líneas ya cargadas no se modificaron.';
        } else if (tipo === 'egreso stock') {
            texto = resultado.cantidad > 0
                ? 'Acción cambiada a ' + etiqueta + ': ' + resultado.cantidad + (resultado.cantidad === 1 ? ' línea cargada pasó' : ' líneas cargadas pasaron') + ' a negativas, y las que cargue también.'
                : 'Acción cambiada a ' + etiqueta + ': las cantidades se cargan en negativo.';
        } else {
            texto = resultado.cantidad > 0
                ? 'Acción cambiada a ' + etiqueta + ': ' + resultado.cantidad + (resultado.cantidad === 1 ? ' línea cargada pasó' : ' líneas cargadas pasaron') + ' a positivas, y las que cargue también.'
                : 'Acción cambiada a ' + etiqueta + ': las cantidades se cargan en positivo.';
        }

        showFeedback($form, texto, 8000);
    }

    // «Solo productos» (checkbox #GuardarSinPesaje, campo GuardarSinPesaje del servidor): pesaje que no es de cortes de media res.
    // Oculta Proveedor, Cant.Medias, Kgs.Medias y los botones de vincular (todos dentro de #bloquePesajeStock) y Ver Porc(%).
    function esSoloProductos($form) {
        return stateEsPesaje($form) && $form.find('#GuardarSinPesaje').is(':checked');
    }

    function syncSoloProductosUi($form) {
        var esPesaje = stateEsPesaje($form);
        var soloProductos = esSoloProductos($form);
        $form.find('#wrapGuardarSinPesaje').toggleClass('d-none', !esPesaje);
        $form.find('#bloquePesajeStock').toggleClass('d-none', !esPesaje || soloProductos);
        $form.find('#btnVerPorcentajePesaje').toggleClass('d-none', !esPesaje || soloProductos);
    }

    // Con una compra o pesajes vinculados los botones de vincular quedarian ocultos y el vinculo fuera de vista:
    // el interruptor no se deja activar (el servidor valida lo mismo en ValidarModelo).
    // Un pesaje unificado en un Cierre Stock (config.pesajeUnificadoEnCierre) es justamente el conteo de un sector: ese
    // vinculo no impide «Solo productos» (2026-11-26).
    function tieneVinculosPesaje($form) {
        var state = getState($form);
        var idCompraVinculada = (state.config && state.config.pesajeUnificadoEnCierre) ? 0 : (parseInt($form.find('#IdPesajeAjustado').val(), 10) || 0);
        return idCompraVinculada > 0 || getPesajesVinculados($form).length > 0;
    }

    function syncTipoCompraUi($form) {
        var state = getState($form);
        var tipoCompra = $form.find('#TipoCompra').val() || '';
        var esPesaje = String(tipoCompra).toLowerCase() === 'pesaje cortes';
        var esEgreso = String(tipoCompra).toLowerCase() === 'egreso stock';
        var permiteCantidadNegativa = esEgreso || String(tipoCompra).toLowerCase() === 'ajuste stock';
        var esControl = String(tipoCompra).toLowerCase() === 'control stock';

        state.config.tipoCompra = tipoCompra;
        state.config.esPesaje = esPesaje;
        state.config.esEgreso = esEgreso;
        state.config.permiteCantidadNegativa = permiteCantidadNegativa;
        state.config.esControl = esControl; // admite cero: se controlo y no habia

        // Habilita/deshabilita el signo "-" en el input (ver regla global .solo-decimal en
        // _LayoutBase.cshtml) cuando se cambia la Accion sin recargar la pagina.
        $form.find('#txtCantKgs').attr('data-permite-negativo', permiteCantidadNegativa ? 'true' : 'false');

        $form.find('#TipoCompraVisual').val(tipoCompra);
        $form.find('#stockAccionActual').text(esControl ? 'Control de stock' : tipoCompra);
        $form.find('#stockAccionIcono').toggleClass('fa-balance-scale', esPesaje).toggleClass('fa-clipboard-check', esControl).toggleClass('fa-tag', !esPesaje && !esControl);
        // «Solo productos» solo existe en Pesaje: al cambiar a otra accion se apaga.
        if (!esPesaje) {
            $form.find('#GuardarSinPesaje').prop('checked', false);
        }
        $form.find('#wrapBtnSeleccionarCompraPesaje').toggleClass('d-none', !esPesaje);
        $form.find('#wrapBtnVincularPesaje').toggleClass('d-none', !esPesaje);
        syncSoloProductosUi($form);
        $form.find('#btnProductosNoCargados').toggleClass('d-none', String(tipoCompra).toLowerCase() !== 'cierre stock');
        $form.find('#btnUnificarPesajesCierre').toggleClass('d-none', String(tipoCompra).toLowerCase() !== 'cierre stock');
        actualizarContextoNoCargados($form);
        $form.find('#txtAyudaCantidad').text(getAyudaCantidad(tipoCompra));

        if (String(tipoCompra).toLowerCase() !== 'cierre stock') {
            $('#modalProductosNoCargadosStock').modal('hide');
        }

        if (!esPesaje) {
            getPorcentajesModal().modal('hide');
            if (String(tipoCompra).toLowerCase() !== 'cierre stock') getVincularPesajesModal().modal('hide');
            actualizarEstadoAjustePesaje($form, '');
        } else {
            actualizarEstadoAjustePesaje($form, $.trim($('#stockEstadoAjusteTexto').text() || ''));
        }

        if (!esPesaje) {
            setProveedor($form, {
                id: state.config.proveedorDefaultId || 0,
                razon: state.config.proveedorDefaultNombre || '',
                cuit: state.config.proveedorDefaultCuit || ''
            });
            $form.find('#CantMedias').val('');
            $form.find('#KgsMedias').val('');
        }

        // Un control y un ajuste que salio de un control tienen columnas propias: al cambiar de accion se redibuja la tabla.
        if (window.ControlStock && window.ControlStock.cambioDeColumnas($form)) renderLineas($form);
        else recalculate($form);
        scheduleDraft($form);
    }

    function actualizarEstadoAjustePesaje($form, estado) {
        var texto = $.trim(estado || '');
        var actualizado = texto.toLowerCase() === 'actualizado';
        var $badge = $form.find('#stockEstadoAjusteBadge');
        var $badgeTexto = $form.find('#stockEstadoAjusteTexto');
        var $estadoModal = $('#lblEstadoAjusteModalStock');

        if (!stateEsPesaje($form) || !texto) {
            $badge.addClass('d-none');
        } else {
            $badge.removeClass('d-none')
                .toggleClass('badge-success', actualizado)
                .toggleClass('badge-warning', !actualizado);
        }

        $badgeTexto.text(texto);
        $estadoModal.text(texto || '-')
            .toggleClass('text-success', actualizado)
            .toggleClass('text-danger', !actualizado);
    }

    function stateEsPesaje($form) {
        var state = getState($form);
        return !!(state && state.config && state.config.esPesaje);
    }

    function esCelular() {
        return !!(window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches);
    }

    function recalculate($form) {
        var state = getState($form);
        var totalKg = 0;

        $.each(state.lineas, function (_, linea) {
            totalKg += toNumber(linea.cantKgs);
        });

        $form.find('#totalItems').text(state.lineas.length);
        $form.find('#totalKg').text(formatNumber(totalKg, 3));
        if (window.ControlStock) window.ControlStock.sincronizar($form);

        // En «Solo productos» no hay Kgs.Medias: no se autocompleta con el total de las lineas.
        if (state.config.esPesaje && !esSoloProductos($form)) {
            var kgsMediasActual = $.trim($form.find('#KgsMedias').val() || '');
            if (!kgsMediasActual) {
                $form.find('#KgsMedias').val(formatNumber(totalKg, 2));
            }
        }
    }

    // Guardado en camino (ver "Un solo guardado a la vez" en bindEvents): deshabilita Guardar con "Guardando…" hasta que
    // el navegador cambie de pagina. liberarGuardandoStock lo deja como estaba (volver atras desde la cache).
    function marcarGuardandoStock($form) {
        var state = getState($form);
        state.guardandoStock = true;
        var $save = $form.find('#btnGuardarStock');
        if (!$save.length) return;
        if ($save.data('textoOriginal') === undefined) $save.data('textoOriginal', $save.html());
        $save.prop('disabled', true).html('<i class="fas fa-spinner fa-spin mr-1"></i> Guardando…');
    }

    function liberarGuardandoStock($form) {
        var state = getState($form);
        state.guardandoStock = false;
        var $save = $form.find('#btnGuardarStock');
        if (!$save.length) return;
        if ($save.data('textoOriginal') !== undefined) $save.html($save.data('textoOriginal'));
        $save.prop('disabled', false);
    }

    function rebuildHiddenInputs($form) {
        var state = getState($form);
        var $container = $form.find('#lineasHiddenContainer');
        var html = '';

        $.each(state.lineas, function (index, linea) {
            var cantKgsValue = formatNumberForPost(linea.cantKgs);
            html += '<input type="hidden" name="Lineas[' + index + '].Index" value="' + escapeHtml(index + 1) + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].IdCorte" value="' + escapeHtml(linea.idCorte || 0) + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].Codigo" value="' + escapeHtml(linea.codigo || '') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].Producto" value="' + escapeHtml(linea.producto || '') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].CantKgs" value="' + cantKgsValue + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].Balanza" value="' + (linea.balanza ? 'true' : 'false') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].TaraGramos" value="' + (linea.taraGramos || 0) + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].CreadoTexto" value="' + escapeHtml(linea.creadoTexto || '') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].Pesable" value="' + (linea.pesable ? 'true' : 'false') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].IdPesajeVinculado" value="' + escapeHtml(linea.idPesajeVinculado || 0) + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].PesajeVinculadoTexto" value="' + escapeHtml(linea.pesajeVinculadoTexto || '') + '"/>';
            html += '<input type="hidden" name="Lineas[' + index + '].NoContado" value="' + (linea.noContado ? 'true' : 'false') + '"/>';
        });

        $container.html(html);
        rebuildPesajesVinculadosInputs($form);
        renderPesajesVinculadosInfo($form);
    }

    // Devuelve TODOS los pesajes vinculados a este registro: los que ya estaban (cargados por el
    // servidor en state.config.pesajesVinculadosExistentes, ver StockController.CrearViewModelEdicion)
    // MAS los que se agregan en esta misma sesion de edicion (con id/texto propios, via las lineas
    // que trae cada pesaje recien vinculado). Es clave incluir los existentes aca: SincronizarPesajesVinculados
    // desvincula todo lo que NO este en esta lista al guardar -- si solo mirara las lineas de la sesion
    // actual (que arrancan vacias en cada carga de pagina, ver linea 1490 de StockController.cs),
    // cualquier guardado no relacionado desvinculaba en silencio los pesajes ya vinculados de antes
    // (bug real encontrado en vivo el 2026-08-13, ver docs/DECISIONS.md).
    function getPesajesVinculados($form) {
        var state = getState($form);
        var map = {};
        var items = [];

        // Los desvinculados en esta edicion se omiten: al no viajar en PesajesVinculadosIds, el
        // servidor les saca el vinculo al guardar (SincronizarPesajesVinculados).
        var desvinculados = state.pesajesDesvinculados || {};

        $.each((state.config && state.config.pesajesVinculadosExistentes) || [], function (_, id) {
            var idPesaje = parseInt(id, 10) || 0;
            if (idPesaje <= 0 || map[idPesaje] || desvinculados[idPesaje]) return;

            map[idPesaje] = true;
            items.push({ id: idPesaje, texto: '' });
        });

        $.each(state.lineas || [], function (_, linea) {
            var idPesaje = parseInt(linea.idPesajeVinculado, 10) || 0;
            if (idPesaje <= 0 || map[idPesaje] || desvinculados[idPesaje]) return;

            map[idPesaje] = true;
            items.push({
                id: idPesaje,
                texto: $.trim(linea.pesajeVinculadoTexto || '')
            });
        });

        items.sort(function (a, b) { return a.id - b.id; });
        return items;
    }

    function rebuildPesajesVinculadosInputs($form) {
        var $container = $form.find('#pesajesVinculadosHiddenContainer');
        var html = '';

        $.each(getPesajesVinculados($form), function (index, item) {
            html += '<input type="hidden" name="PesajesVinculadosIds[' + index + ']" value="' + escapeHtml(item.id) + '"/>';
        });

        $container.html(html);
    }

    // Etiqueta "#N" de un pesaje vinculado (tabla de lineas y cartel de arriba): al pasar el mouse muestra un resumen y al tocarla abre su
    // detalle. data-edit-readonly-ignore: tambien funciona en modo ver.
    function htmlPesajeVinculado(idPesaje) {
        var id = escapeHtml(idPesaje);
        return '<button type="button" class="stock-pesaje-link js-ver-pesaje-vinculado" data-id-pesaje="' + id + '" data-edit-readonly-ignore="true" data-sin-foco'
            + ' aria-label="Ver el pesaje vinculado #' + id + '"><i class="fas fa-link" aria-hidden="true"></i>#' + id + '</button>';
    }

    function ocultarResumenPesajeVinculado() {
        $('#stockPesajeResumen').remove();
    }

    // Resumen flotante junto a la etiqueta: numero, fecha, proveedor, cantidad de lineas y kilos. Los datos se piden una vez por pesaje
    // (cache de cargarDetalleCompraPesaje). Si el mouse ya se fue cuando llega la respuesta, no se dibuja nada.
    function mostrarResumenPesajeVinculado($form, boton) {
        var MARGEN_PX = 8;
        var idPesaje = parseInt($(boton).data('id-pesaje'), 10) || 0;
        ocultarResumenPesajeVinculado();
        if (idPesaje <= 0) return;

        var $resumen = $('<div class="stock-pesaje-resumen" id="stockPesajeResumen" role="tooltip"></div>').appendTo(document.body);

        function pintar(contenidoHtml) {
            if (!$.contains(document.documentElement, $resumen[0])) return;
            $resumen.html('<strong>Pesaje #' + escapeHtml(idPesaje) + '</strong><br>' + contenidoHtml);
            // Debajo de la etiqueta; si no entra, arriba. Nunca se sale por los costados.
            var caja = boton.getBoundingClientRect();
            var alto = $resumen.outerHeight();
            var ancho = $resumen.outerWidth();
            var arriba = caja.bottom + 4 + alto > window.innerHeight ? caja.top - alto - 4 : caja.bottom + 4;
            $resumen.css({
                top: Math.max(MARGEN_PX, arriba) + 'px',
                left: Math.max(MARGEN_PX, Math.min(caja.left, window.innerWidth - ancho - MARGEN_PX)) + 'px'
            });
        }

        pintar('<span class="text-muted">Cargando...</span>');
        cargarDetalleCompraPesaje($form, idPesaje, function (item) {
            var cantidadLineas = (item.lineas || []).length;
            pintar(escapeHtml(item.fechaCompra || '-') + (item.proveedor ? ' &middot; ' + escapeHtml(item.proveedor) : '')
                + '<br>' + cantidadLineas + (cantidadLineas === 1 ? ' l&iacute;nea' : ' l&iacute;neas') + ' &middot; ' + formatNumber(item.totalKg, 3) + ' kg'
                + '<br><span class="text-muted">Clic para ver el detalle</span>');
        }, function (mensaje) {
            pintar('<span class="text-danger">' + escapeHtml(mensaje) + '</span>');
        });
    }

    // Ventana con el detalle completo del pesaje: reutiliza Stock/Detalle, el mismo que se despliega en el listado de Stock.
    function abrirPesajeVinculado($form, idPesaje) {
        var state = getState($form);
        var url = state && state.config.urls && state.config.urls.detalle;
        idPesaje = parseInt(idPesaje, 10) || 0;
        ocultarResumenPesajeVinculado();
        if (!url || idPesaje <= 0) return;

        var $modal = $('#modalPesajeVinculadoStock');
        var $cuerpo = $modal.find('.modal-body');
        $modal.data('idPesaje', idPesaje);
        $modal.find('.js-pesaje-vinculado-id').text('#' + idPesaje);
        $cuerpo.html('<div class="text-muted">Cargando detalle...</div>');
        $modal.modal('show');

        // Si mientras carga se abrio otro pesaje, la respuesta vieja se descarta.
        $.ajax({ url: url, method: 'GET', cache: false, data: { idCompra: idPesaje } }).done(function (html) {
            if ($modal.data('idPesaje') === idPesaje) $cuerpo.html(html);
        }).fail(function () {
            if ($modal.data('idPesaje') === idPesaje) $cuerpo.html('<div class="text-danger">No se pudo cargar el detalle del pesaje.</div>');
        });
    }

    function renderPesajesVinculadosInfo($form) {
        var $info = $form.find('#stockPesajesVinculadosInfo');
        var items = getPesajesVinculados($form);

        if (!items.length) {
            $info.addClass('d-none').text('');
            return;
        }

        var html = esModoCierre($form) ? 'Pesajes unificados en este cierre: ' : 'Pesajes vinculados en esta edici&oacute;n: ';
        $.each(items, function (index, item) {
            if (index > 0) html += ' | ';
            html += htmlPesajeVinculado(item.id);
            if (item.texto) {
                html += ' <span class="text-muted">(' + escapeHtml(item.texto) + ')</span>';
            }
        });

        $info.html(html).removeClass('d-none');
    }

    function getSortValueLinea(linea, sortKey) {
        switch (sortKey) {
            case 'producto':
                return String(linea.producto || '').toLowerCase();
            case 'codigo':
                return String(linea.codigo || '').toLowerCase();
            case 'cantidad':
                return toNumber(linea.cantKgs);
            case 'balanza':
                return linea.balanza ? 1 : 0;
            case 'creado':
            default:
                var fecha = parseCreadoTexto(linea.creadoTexto);
                return fecha ? fecha.getTime() : null;
        }
    }

    // Ordena una copia de state.lineas sin mutar el array original (a diferencia de la vieja sortLineasByCreado),
    // para que el índice real de cada línea (indiceOriginal) se preserve aunque cambie el orden visual.
    function getLineasOrdenadas($form) {
        var state = getState($form);
        return state.lineas
            .map(function (linea, index) {
                return { linea: linea, indiceOriginal: index };
            })
            .sort(function (a, b) {
                // "orden" = posicion en state.lineas (orden de carga); las demas claves salen de la linea.
                var left = state.sortKey === 'orden' ? a.indiceOriginal : getSortValueLinea(a.linea, state.sortKey);
                var right = state.sortKey === 'orden' ? b.indiceOriginal : getSortValueLinea(b.linea, state.sortKey);
                var result;

                if (left === null && right === null) {
                    result = 0;
                } else if (left === null) {
                    result = -1;
                } else if (right === null) {
                    result = 1;
                } else if (typeof left === 'string' || typeof right === 'string') {
                    result = String(left).localeCompare(String(right), 'es', { numeric: true, sensitivity: 'base' });
                } else {
                    result = left === right ? 0 : (left > right ? 1 : -1);
                }

                if (result === 0) {
                    result = a.indiceOriginal - b.indiceOriginal;
                }

                return state.sortDirection === 'desc' ? result * -1 : result;
            });
    }

    function lineaMatchesBusqueda(linea, searchText) {
        if (!searchText) return true;
        var needle = searchText.toLowerCase();
        return String(linea.producto || '').toLowerCase().indexOf(needle) !== -1
            || String(linea.codigo || '').toLowerCase().indexOf(needle) !== -1;
    }

    function getLineasVisibles($form) {
        var state = getState($form);
        var needle = $.trim(state.searchText || '').toLowerCase();
        return getLineasOrdenadas($form).filter(function (item) {
            return lineaMatchesBusqueda(item.linea, needle);
        });
    }

    function syncSortHeadersStock($form) {
        var state = getState($form);
        var $headers = $form.find('#tablaLineasStock thead [data-sort-key]');
        $headers.css('cursor', 'pointer');
        $headers.removeClass('stock-sort-active stock-sort-asc stock-sort-desc');

        $headers.each(function () {
            var $el = $(this);
            var label = ($el.data('base-label') || $el.text() || '').trim();
            var key = String($el.data('sort-key') || '');

            if (!$el.data('base-label')) {
                $el.data('base-label', label);
            }

            if (key === state.sortKey) {
                $el.text(label + (state.sortDirection === 'desc' ? ' ↓' : ' ↑'));
                $el.addClass('stock-sort-active ' + (state.sortDirection === 'desc' ? 'stock-sort-desc' : 'stock-sort-asc'));
                $el.attr('title', 'Ordenado por ' + label + ' (' + (state.sortDirection === 'desc' ? 'descendente' : 'ascendente') + ')');
            } else {
                $el.text(label);
                $el.attr('title', 'Ordenar por ' + label);
            }
        });

        // Selector "Ordenar" del celular (#ordenLineasStock, solo < 768px): refleja el orden actual. Si el orden vigente no es
        // una de sus opciones (ej. cantidad ascendente elegido en desktop) queda en blanco.
        var $orden = $form.find('#ordenLineasStock');
        if ($orden.length) {
            var valorOrden = state.sortKey + ':' + state.sortDirection;
            $orden.val($orden.find('option[value="' + valorOrden + '"]').length ? valorOrden : '');
        }
    }

    // Hora de carga de una linea para la lista del celular (port de Helpers/HoraLineaDetalle.cs): si se cargo el mismo dia
    // que el registro (#FechaCompra) solo la hora; si fue otro dia, fecha y hora (con anio solo si tambien cambia) y otroDia
    // = true para resaltarla. texto vacio si creadoTexto no se puede leer.
    function formatearHoraLinea($form, creadoTexto) {
        var creado = parseCreadoTexto(creadoTexto);
        if (!creado) return { texto: '', otroDia: false };

        function dos(n) { return (n < 10 ? '0' : '') + n; }
        var hora = dos(creado.getHours()) + ':' + dos(creado.getMinutes());

        // #FechaCompra es un datetime-local ("yyyy-MM-ddTHH:mm"); si no se puede leer se muestra solo la hora.
        var partes = /^(\d{4})-(\d{2})-(\d{2})/.exec(String($form.find('#FechaCompra').val() || ''));
        if (!partes) return { texto: hora, otroDia: false };

        var anioRegistro = parseInt(partes[1], 10);
        var mismoDia = creado.getFullYear() === anioRegistro
            && creado.getMonth() + 1 === parseInt(partes[2], 10)
            && creado.getDate() === parseInt(partes[3], 10);
        if (mismoDia) return { texto: hora, otroDia: false };

        var fecha = dos(creado.getDate()) + '/' + dos(creado.getMonth() + 1);
        if (creado.getFullYear() !== anioRegistro) fecha += '/' + String(creado.getFullYear()).slice(-2);
        return { texto: fecha + ' ' + hora, otroDia: true };
    }

    // Columna Creado de la tabla: "dd/MM HH:mm", con el año (dos digitos) solo si no es el del registro. La fecha completa va de tooltip.
    // Si el texto no se puede leer se devuelve tal cual.
    function formatearCreadoCorto($form, creadoTexto) {
        var creado = parseCreadoTexto(creadoTexto);
        if (!creado) return creadoTexto || '-';

        function dos(n) { return (n < 10 ? '0' : '') + n; }
        var anioRegistro = parseInt(String($form.find('#FechaCompra').val() || '').slice(0, 4), 10) || new Date().getFullYear();
        var anio = creado.getFullYear();
        return dos(creado.getDate()) + '/' + dos(creado.getMonth() + 1) + (anio !== anioRegistro ? '/' + String(anio).slice(-2) : '')
            + ' ' + dos(creado.getHours()) + ':' + dos(creado.getMinutes());
    }

    function renderLineas($form) {
        var state = getState($form);
        var $tbody = $form.find('#tablaLineasStock tbody');
        var html = '';
        // Destello de alta: se toma y se vacia de entrada, asi no se arrastra al proximo repintado aunque este termine antes (tabla vacia / sin resultados).
        var filasNuevas = state.filasNuevas;
        state.filasNuevas = [];
        ocultarResumenPesajeVinculado(); // la etiqueta que lo mostraba se vuelve a dibujar
        // Celdas propias de un control de stock o de su ajuste (control-stock.js); vacias en el resto.
        var columnas = window.ControlStock ? window.ControlStock.columnas($form) : { cantidad: 0, antesDeKilos: function () { return ''; }, despuesDeBalanza: function () { return ''; } };
        var totalColumnas = 7 + columnas.cantidad;

        // El detalle se vuelve a dibujar completo en cada cambio para mantener sincronizados grilla, totales e inputs hidden.
        if (!$tbody.length) return;

        if (!state.lineas.length) {
            $tbody.html('<tr class="js-empty-row"><td colspan="' + totalColumnas + '" class="text-center text-muted">Todavía no hay líneas cargadas.</td></tr>');
            recalculate($form);
            rebuildHiddenInputs($form);
            syncSortHeadersStock($form);
            return;
        }

        var visibles = getLineasVisibles($form);

        if (!visibles.length) {
            $tbody.html('<tr class="js-empty-row"><td colspan="' + totalColumnas + '" class="text-center text-muted">Sin resultados para la búsqueda.</td></tr>');
            recalculate($form);
            rebuildHiddenInputs($form);
            syncSortHeadersStock($form);
            return;
        }

        $.each(visibles, function (_, item) {
            var linea = item.linea;
            // Etiquetas de la linea, al lado del nombre del producto (antes iban en Creado y pisaban la columna Accion).
            var etiquetas = (linea.noContado ? '<span class="badge badge-warning">No contado</span>' : '')
                + (linea.idPesajeVinculado > 0 ? htmlPesajeVinculado(linea.idPesajeVinculado) : '');

            // Clases cc-*: en el celular la tabla es una lista (tabla-cards-lista-edicion, wwwroot/Content/css/tabla-cards.css);
            // cc-solo-card / cc-solo-tabla eligen que version de cada dato se ve en cada vista. En desktop no cambia nada.
            var hora = formatearHoraLinea($form, linea.creadoTexto);
            var textoBalanza = linea.balanza ? 'Pesado en balanza' : 'Sin balanza';
            if (linea.taraAdvertida) textoBalanza += ', agregado pese al aviso de tara';
            var taraHtml = window.CarnisysTaraCarga ? window.CarnisysTaraCarga.htmlLinea(linea.taraGramos) : '';

            // Corregir una linea (linea-editor.js). Las lineas de un pesaje vinculado o "No contado" no se corrigen desde aca: cambiar sus
            // kilos descuadraria el pesaje del que vienen. El lapiz sale apagado con la explicacion; en modo vista lo oculta el CSS.
            var lineaBloqueada = !!linea.noContado || linea.idPesajeVinculado > 0;
            var estaEditando = !!(state.editor && state.editor.index === item.indiceOriginal);
            var clasesFila = (estaEditando ? ' linea-fila-sel' : '')
                + (state.filasCambiadas.indexOf(item.indiceOriginal) >= 0 ? ' linea-fila-cambiada' : '')
                + (filasNuevas.indexOf(item.indiceOriginal) >= 0 ? ' linea-fila-nueva' : '');
            var botonLapiz = lineaBloqueada
                ? '<button type="button" class="btn btn-sm btn-outline-secondary js-edit-linea" disabled title="' + (linea.noContado ? 'Línea «No contado»: no se corrige desde acá' : 'Línea de un pesaje vinculado: no se corrige desde acá') + '" aria-label="Corregir cantidad no disponible"><i class="fas fa-pen"></i></button>'
                : '<button type="button" class="btn btn-sm btn-outline-primary js-edit-linea" data-index="' + item.indiceOriginal + '" title="Corregir cantidad" aria-label="Corregir cantidad"><i class="fas fa-pen"></i></button>';

            html += '<tr data-index="' + item.indiceOriginal + '"' + (clasesFila ? ' class="' + $.trim(clasesFila) + '"' : '') + '>'
                + '<td class="text-center font-weight-bold cc-solo-tabla">' + (item.indiceOriginal + 1) + '</td>'
                // Codigo (2026-11-13): columna propia tambien en escritorio (antes solo en la tarjeta del celular, y en escritorio iba debajo del nombre).
                // "Cód. " solo en la tarjeta del celular; en la tabla va el numero solo.
                + '<td class="cc-l-cod"><span class="cc-solo-card">Cód. </span>' + escapeHtml(linea.codigo || '') + '</td>'
                + '<td class="cc-l-prod"><div class="stock-prod"><strong>' + escapeHtml(linea.producto || '') + '</strong>'
                + (etiquetas ? ' <span>' + etiquetas + '</span>' : '') + '</div></td>'
                + columnas.antesDeKilos(linea)
                // Tara: en la tabla va en la columna Bal; en la tarjeta del celular sigue junto a los kilos.
                + '<td class="text-right cc-l-kg">' + formatNumber(linea.cantKgs, 3) + (taraHtml ? '<span class="cc-solo-card">' + taraHtml + '</span>' : '') + '</td>'
                + '<td class="text-center cc-l-bal cc-l-ultimo"><span class="cc-solo-tabla">'
                + (linea.balanza ? '<span class="stock-bal' + (linea.taraAdvertida ? ' tara-advertida' : '') + '" title="' + textoBalanza + '"><i class="fas fa-balance-scale" role="img" aria-label="' + textoBalanza + '"></i>' + taraHtml + '</span>' : '')
                + '</span>'
                + '<i class="cc-solo-card fas fa-balance-scale ' + (linea.taraAdvertida ? 'tara-advertida' : (linea.balanza ? 'text-primary' : 'cc-ico-off')) + '" role="img" aria-label="' + textoBalanza + '" title="' + textoBalanza + '"></i></td>'
                + columnas.despuesDeBalanza(linea)
                + '<td class="cc-l-hora' + (hora.otroDia ? ' cc-l-hora-otro-dia' : '') + (hora.texto === '' ? ' cc-vacio' : '') + '">'
                + '<span class="cc-solo-tabla" title="' + escapeHtml(linea.creadoTexto || '') + '">' + escapeHtml(formatearCreadoCorto($form, linea.creadoTexto)) + '</span>'
                + '<span class="cc-solo-card" title="' + (hora.otroDia ? 'Cargada otro día que el registro' : 'Hora de carga') + '"><i class="far fa-clock"></i>' + escapeHtml(hora.texto) + '</span></td>'
                + '<td class="text-center cc-l-acc linea-col-acciones">' + botonLapiz + '<button type="button" class="btn btn-sm btn-outline-danger" data-action="remove-line" data-index="' + item.indiceOriginal + '" title="Quitar línea" aria-label="Quitar línea"><i class="fas fa-trash"></i></button></td>'
                + '</tr>';

            // Panel "Corregir linea" justo debajo de la fila que se esta corrigiendo.
            if (estaEditando) {
                html += window.LineaEditor.htmlFila({
                    titulo: 'Corregir línea ' + (item.indiceOriginal + 1) + ' · ' + (linea.producto || ''),
                    campos: [{ id: 'edtLineaKg', label: state.config.esEgreso ? 'Kilos (egreso)' : 'Kilos', valor: state.editor.valor }],
                    error: state.editor.error,
                    avisos: textosAvisoEditor(state, linea),
                    colspan: totalColumnas
                });
            }
        });
        state.filasCambiadas = [];

        $tbody.html(html);
        // En celular no se acerca la fila nueva con scroll (2026-11-25): con el teclado abierto la pagina saltaba hacia la lista y el foco que vuelve
        // a Codigo la subia de nuevo. La lista queda justo debajo del cuadro de carga y arranca con "ultimos primero", asi que la fila nueva se ve sin
        // mover la pagina. El destello sigue.
        if (filasNuevas.length && window.LineaEditor && !esCelular()) window.LineaEditor.mostrarFilaNueva($tbody);
        recalculate($form);
        rebuildHiddenInputs($form);
        syncSortHeadersStock($form);
    }

    // Orden del modal de acumulados (independiente del de la tabla principal). Arranca por codigo y se reinicia cada vez que se abre.
    var acumuladosOrden = { sortKey: 'codigo', sortDirection: 'asc' };

    // Columna "Veces" y detalle por carga del modal (helper acumulados-detalle.js). Se crea en bindEvents, cuando ya hay $form para redibujar.
    var acumuladosDetalle = null;

    // Agrupa las lineas por producto sumando cantidad. "orden" = posicion de la primera carga de ese producto (columna #); se cuenta
    // aparte porque Object.keys reordena las claves numericas por valor y no conserva el orden de insercion.
    // "veces" = en cuantos items esta el producto y "cargas" = cada una, con su # de la tabla principal (indice + 1).
    function buildAcumulados($form) {
        var state = getState($form);
        var map = {};
        var siguienteOrden = 1;

        $.each(state.lineas, function (indice, linea) {
            var key = String(linea.idCorte || linea.codigo || '');
            if (!map[key]) {
                map[key] = {
                    clave: key,
                    orden: siguienteOrden++,
                    codigo: linea.codigo || '',
                    producto: linea.producto || '',
                    cantidad: 0,
                    veces: 0,
                    cargas: []
                };
            }
            map[key].cantidad += toNumber(linea.cantKgs);
            map[key].veces++;
            map[key].cargas.push({ item: indice + 1, cantidad: toNumber(linea.cantKgs) });
        });

        var clave = acumuladosOrden.sortKey;
        var factor = acumuladosOrden.sortDirection === 'desc' ? -1 : 1;
        return Object.keys(map).map(function (key) { return map[key]; }).sort(function (a, b) {
            var valorA = clave === 'producto' ? String(a.producto).toLowerCase() : (clave === 'codigo' ? String(a.codigo) : a[clave]);
            var valorB = clave === 'producto' ? String(b.producto).toLowerCase() : (clave === 'codigo' ? String(b.codigo) : b[clave]);
            var resultado = window.OrdenTabla.comparar(valorA, valorB);
            return (resultado === 0 ? a.orden - b.orden : resultado) * factor;
        });
    }

    function renderAcumulados($form) {
        var items = buildAcumulados($form);
        var html = '';
        // Repetidos = productos cargados en mas de un item; "Solo repetidos" muestra unicamente esos.
        var repetidos = $.grep(items, function (item) { return item.veces > 1; });
        var visibles = acumuladosDetalle.soloRepetidos() ? repetidos : items;

        window.OrdenTabla.sincronizarEncabezados($('#tablaAcumuladosStock thead th[data-sort-key]'), acumuladosOrden);
        acumuladosDetalle.pintarResumen(items.length, (getState($form).lineas || []).length, repetidos.length);

        if (!visibles.length) {
            html = '<tr class="js-empty-row"><td colspan="5" class="text-center text-muted">'
                + acumuladosDetalle.textoVacio('No hay productos cargados.') + '</td></tr>';
        } else {
            $.each(visibles, function (_, item) {
                // Columna del detalle desplegable: cada carga y, al pie, el total (igual a la fila acumulada).
                var columnasDetalle = [
                    { titulo: 'Cantidad', valor: function (carga) { return formatNumber(carga.cantidad, 3); }, total: formatNumber(item.cantidad, 3) }
                ];
                html += '<tr' + acumuladosDetalle.atributosFila(item.clave, item.veces) + '>'
                    + '<td class="text-center font-weight-bold d-none d-md-table-cell">' + item.orden + '</td>'
                    + '<td>' + escapeHtml(item.codigo) + '</td>'
                    + '<td>' + escapeHtml(item.producto) + '</td>'
                    + '<td class="text-right">' + formatNumber(item.cantidad, 3) + '</td>'
                    + '<td class="text-center text-nowrap">' + acumuladosDetalle.vecesHtml(item.veces) + '</td>'
                    + '</tr>'
                    + acumuladosDetalle.filaDetalle(item.clave, item.producto, item.veces, item.cargas, columnasDetalle, 5);
            });
        }

        $('#tbodyAcumuladosStock').html(html);
    }

    function renderTablaPorcentajes($table, tabla, emptyText) {
        var $thead = $table.find('thead');
        var $tbody = $table.find('tbody');
        var columnas = tabla && $.isArray(tabla.columnas) ? tabla.columnas : [];
        var filas = tabla && $.isArray(tabla.filas) ? tabla.filas : [];
        var visibles = $.grep(columnas, function (col) { return !col.oculta; });
        var headHtml = '';
        var bodyHtml = '';

        if (!visibles.length) {
            $thead.html('');
            $tbody.html('<tr><td class="text-center text-muted py-3">' + escapeHtml(emptyText || 'Sin datos.') + '</td></tr>');
            return;
        }

        headHtml += '<tr>';
        $.each(columnas, function (_, col) {
            if (col.oculta) return;
            headHtml += '<th' + (col.alineacionDerecha ? ' class="text-right"' : '') + '>' + escapeHtml(col.nombre || '') + '</th>';
        });
        headHtml += '</tr>';

        if (!filas.length) {
            bodyHtml = '<tr><td colspan="' + visibles.length + '" class="text-center text-muted py-3">' + escapeHtml(emptyText || 'Sin datos.') + '</td></tr>';
        } else {
            $.each(filas, function (_, fila) {
                bodyHtml += '<tr>';
                $.each(columnas, function (colIndex, col) {
                    if (col.oculta) return;
                    var valor = $.isArray(fila) ? (fila[colIndex] || '') : '';
                    bodyHtml += '<td' + (col.alineacionDerecha ? ' class="text-right"' : '') + '>' + escapeHtml(valor) + '</td>';
                });
                bodyHtml += '</tr>';
            });
        }

        $thead.html(headHtml);
        $tbody.html(bodyHtml);
    }

    function loadPorcentajesPesaje($form) {
        var state = getState($form);
        if (!state.config.urls || !state.config.urls.verPorcentajesPesaje || state.loadingPorcentajes) return;

        state.loadingPorcentajes = true;
        clearPorcentajeWarning();
        renderTablaPorcentajes($('#tablaPromMediasStock'), null, 'Cargando...');
        renderTablaPorcentajes($('#tablaPorcCortesStock'), null, 'Cargando...');

        $.ajax({
            url: state.config.urls.verPorcentajesPesaje,
            method: 'POST',
            data: {
                idCompra: parseInt($form.find('#IdCompra').val(), 10) || 0
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true) {
                showPorcentajeWarning((resp && resp.mensaje) || 'No se pudo obtener el análisis del pesaje.');
                renderTablaPorcentajes($('#tablaPromMediasStock'), null, 'Sin datos.');
                renderTablaPorcentajes($('#tablaPorcCortesStock'), null, 'Sin datos.');
                return;
            }

            actualizarEstadoAjustePesaje($form, resp.estado || '');
            $('#btnGenerarAjustePesajeStock').prop('disabled', resp.puedeGenerarAjuste !== true);
            renderTablaPorcentajes($('#tablaPromMediasStock'), resp.promMedias, 'Sin datos de promedios.');
            renderTablaPorcentajes($('#tablaPorcCortesStock'), resp.porcCortes, 'Sin datos de porcentajes.');
        }).fail(function () {
            showPorcentajeWarning('No se pudo obtener el análisis del pesaje.');
            renderTablaPorcentajes($('#tablaPromMediasStock'), null, 'Sin datos.');
            renderTablaPorcentajes($('#tablaPorcCortesStock'), null, 'Sin datos.');
        }).always(function () {
            state.loadingPorcentajes = false;
        });
    }

    function renderComprasPesaje(items) {
        var html = '';

        if (!items || !items.length) {
            html = '<tr><td colspan="6" class="text-center text-muted py-4">No hay compras disponibles para seleccionar.</td></tr>';
        } else {
            $.each(items, function (index, item) {
                var detailId = 'compraPesajeDetalle_' + escapeHtml(item.idCompra) + '_' + index;
                var proveedor = item.proveedor || '-';
                var detalleHtml = '';

                if (item.lineas && item.lineas.length) {
                    detalleHtml += '<div class="table-responsive">';
                    detalleHtml += '<table class="table table-sm table-bordered mb-0">';
                    detalleHtml += '<thead class="thead-light"><tr><th>Producto/Corte</th><th class="text-right" style="width:120px;">Cantidad</th><th class="text-right" style="width:120px;">Kilos</th></tr></thead><tbody>';
                    $.each(item.lineas, function (_, linea) {
                        detalleHtml += '<tr>'
                            + '<td>' + escapeHtml(linea.producto || '-') + '</td>'
                            + '<td class="text-right">' + escapeHtml(linea.cantidad || '-') + '</td>'
                            + '<td class="text-right">' + escapeHtml(linea.kilos || '-') + '</td>'
                            + '</tr>';
                    });
                    detalleHtml += '</tbody></table></div>';
                } else {
                    detalleHtml = '<div class="text-muted">No hay líneas para mostrar.</div>';
                }

                html += '<tr>'
                    + '<td>' + escapeHtml(item.fechaCompra || '-') + '</td>'
                    + '<td><div class="font-weight-bold">' + escapeHtml(proveedor) + '</div>'
                    + (item.tipoCompra ? '<div class="small text-muted">' + escapeHtml(item.tipoCompra) + '</div>' : '')
                    + '</td>'
                    + '<td class="text-right font-weight-bold">' + formatNumber(item.kgsMedias || item.totalKg || 0, 3) + '</td>'
                    + '<td class="text-right font-weight-bold">' + escapeHtml(item.cantMedias || 0) + '</td>'
                    + '<td class="text-center"><button type="button" class="btn btn-sm btn-outline-info" data-toggle="collapse" data-target="#' + detailId + '" aria-expanded="false" aria-controls="' + detailId + '"><i class="fas fa-list mr-1"></i>Detalle</button></td>'
                    + '<td class="text-center"><button type="button" class="btn btn-sm btn-primary" data-action="select-compra-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '" data-id-proveedor="' + escapeHtml(item.idProveedor) + '" data-proveedor="' + escapeHtml(item.proveedor || '') + '" data-proveedor-cuit="' + escapeHtml(item.proveedorCuit || '') + '" data-cant-medias="' + escapeHtml(item.cantMedias || 0) + '" data-kgs-medias="' + escapeHtml(item.kgsMedias || item.totalKg || 0) + '">Seleccionar</button></td>'
                    + '</tr>';
                html += '<tr class="bg-light">'
                    + '<td colspan="6" class="p-0">'
                    + '<div id="' + detailId + '" class="collapse">'
                    + '<div class="p-3">' + detalleHtml + '</div>'
                    + '</div>'
                    + '</td>'
                    + '</tr>';
            });
        }

        $('#tbodyComprasPesajeStock').html(html);
    }

    function cargarComprasPesaje($form) {
        var state = getState($form);
        if (!state.config.urls || !state.config.urls.ultimasComprasPesaje || state.loadingComprasPesaje) return;
        // Se busca sola al cambiar una fecha: con Hasta anterior a Desde no busca (el aviso lo pone rango-fechas.js).
        if (window.RangoFechas && window.RangoFechas.invalido('#txtFechaHastaComprasPesaje')) return;

        state.loadingComprasPesaje = true;
        clearComprasPesajeWarning();
        $('#lblSucursalComprasPesajeStock').text($form.find('#IdSucursal option:selected').text() || '-');
        $('#tbodyComprasPesajeStock').html('<tr><td colspan="6" class="text-center text-muted py-4">Cargando...</td></tr>');

        $.ajax({
            url: state.config.urls.ultimasComprasPesaje,
            method: 'GET',
            cache: false,
            data: {
                idSucursal: parseInt($form.find('#IdSucursal').val(), 10) || 0,
                soloComprasPesaje: true,
                proveedor: $.trim($('#txtFiltroProveedorComprasPesaje').val() || ''),
                fechaDesde: $('#txtFechaDesdeComprasPesaje').val() || '',
                fechaHasta: $('#txtFechaHastaComprasPesaje').val() || ''
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true) {
                showComprasPesajeWarning((resp && resp.mensaje) || 'No se pudieron cargar las compras.');
                renderComprasPesaje([]);
                return;
            }

            renderComprasPesaje(resp.items || []);
        }).fail(function () {
            showComprasPesajeWarning('No se pudieron cargar las compras.');
            renderComprasPesaje([]);
        }).always(function () {
            state.loadingComprasPesaje = false;
        });
    }

    function resetFiltrosComprasPesaje() {
        var today = new Date();
        var desde = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 7);
        $('#txtFiltroProveedorComprasPesaje').val('');
        $('#txtFechaDesdeComprasPesaje').val(formatDateInputValue(desde));
        $('#txtFechaHastaComprasPesaje').val(formatDateInputValue(today));
    }

    function scheduleCargaComprasPesaje($form) {
        var state = getState($form);
        window.clearTimeout(state.filtrosComprasPesajeTimer);
        state.filtrosComprasPesajeTimer = window.setTimeout(function () {
            cargarComprasPesaje($form);
        }, 250);
    }

    function seleccionarCompraPesaje($form, $button) {
        if (!$button || !$button.length) return;

        setProveedor($form, {
            id: $button.data('id-proveedor') || 0,
            razon: $button.data('proveedor') || '',
            cuit: $button.data('proveedor-cuit') || ''
        });

        $form.find('#CantMedias').val($button.data('cant-medias') || '');
        $form.find('#KgsMedias').val(formatNumber($button.data('kgs-medias') || 0, 2));
        clearWarning($form);
        scheduleDraft($form);
        getComprasPesajeModal().modal('hide');
        showFeedback($form, 'Compra seleccionada correctamente.');
    }

    function renderComprasPesaje(items) {
        var html = '';

        if (!items || !items.length) {
            html = '<tr><td colspan="6" class="text-center text-muted py-4">No hay compras disponibles para seleccionar.</td></tr>';
        } else {
            $.each(items, function (index, item) {
                var detailId = 'compraPesajeDetalle_' + escapeHtml(item.idCompra) + '_' + index;
                var proveedor = item.proveedor || '-';

                html += '<tr>'
                    + '<td>' + escapeHtml(item.fechaCompra || '-') + '</td>'
                    + '<td><div class="font-weight-bold">' + escapeHtml(proveedor) + '</div>'
                    + (item.tipoCompra ? '<div class="small text-muted">' + escapeHtml(item.tipoCompra) + '</div>' : '')
                    + '</td>'
                    + '<td class="text-right font-weight-bold">' + formatNumber(item.kgsMedias || item.totalKg || 0, 3) + '</td>'
                    + '<td class="text-right font-weight-bold">' + escapeHtml(item.cantMedias || 0) + '</td>'
                    + '<td class="text-center"><button type="button" class="btn btn-sm btn-outline-info" data-action="toggle-detalle-compra-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '" data-target="#' + detailId + '" aria-expanded="false" aria-controls="' + detailId + '"><i class="fas fa-list mr-1"></i>Detalle</button></td>'
                    + '<td class="text-center"><button type="button" class="btn btn-sm btn-primary" data-action="select-compra-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '" data-id-proveedor="' + escapeHtml(item.idProveedor || 0) + '" data-proveedor="' + escapeHtml(item.proveedor || '') + '">Vincular</button></td>'
                    + '</tr>';
                html += '<tr class="bg-light">'
                    + '<td colspan="6" class="p-0">'
                    + '<div id="' + detailId + '" class="collapse">'
                    + '<div class="p-3"><div class="text-muted">Presione Detalle para cargar las lineas de la compra.</div></div>'
                    + '</div>'
                    + '</td>'
                    + '</tr>';
            });
        }

        $('#tbodyComprasPesajeStock').html(html);
    }

    function buildCompraPesajeDetalleHtml(item) {
        var detalleHtml = '';
        if (item && item.lineas && item.lineas.length) {
            detalleHtml += '<div class="table-responsive">';
            detalleHtml += '<table class="table table-sm table-bordered mb-0">';
            detalleHtml += '<thead class="thead-light"><tr><th>Producto/Corte</th><th class="text-right" style="width:120px;">Cantidad</th><th class="text-right" style="width:120px;">Kilos</th></tr></thead><tbody>';
            $.each(item.lineas, function (_, linea) {
                detalleHtml += '<tr>'
                    + '<td>' + escapeHtml(linea.producto || '-') + '</td>'
                    + '<td class="text-right">' + escapeHtml(linea.cantidad || '-') + '</td>'
                    + '<td class="text-right">' + escapeHtml(linea.kilos || '-') + '</td>'
                    + '</tr>';
            });
            detalleHtml += '</tbody></table></div>';
            return detalleHtml;
        }

        return '<div class="text-muted">No hay lineas para mostrar.</div>';
    }

    function cargarDetalleCompraPesaje($form, idCompra, onSuccess, onError) {
        var state = getState($form);
        if (!state || !state.config.urls || !state.config.urls.detalleCompraPesaje) {
            if ($.isFunction(onError)) onError('No se pudo cargar el detalle de la compra.');
            return;
        }

        idCompra = parseInt(idCompra, 10) || 0;
        if (idCompra <= 0) {
            if ($.isFunction(onError)) onError('Seleccione una compra valida.');
            return;
        }

        if (state.comprasPesajeDetalle[idCompra]) {
            if ($.isFunction(onSuccess)) onSuccess(state.comprasPesajeDetalle[idCompra]);
            return;
        }

        if (state.loadingDetalleCompraPesaje[idCompra]) {
            return;
        }

        state.loadingDetalleCompraPesaje[idCompra] = true;

        $.ajax({
            url: state.config.urls.detalleCompraPesaje,
            method: 'GET',
            cache: false,
            data: {
                idCompra: idCompra
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true || !resp.item) {
                if ($.isFunction(onError)) onError((resp && resp.mensaje) || 'No se pudo cargar el detalle de la compra.');
                return;
            }

            state.comprasPesajeDetalle[idCompra] = resp.item;
            if ($.isFunction(onSuccess)) onSuccess(resp.item);
        }).fail(function () {
            if ($.isFunction(onError)) onError('No se pudo cargar el detalle de la compra.');
        }).always(function () {
            state.loadingDetalleCompraPesaje[idCompra] = false;
        });
    }

    function toggleDetalleCompraPesaje($form, $button) {
        if (!$button || !$button.length) return;

        var idCompra = parseInt($button.data('id-compra'), 10) || 0;
        var target = $button.data('target');
        var $collapse = target ? $(target) : $();
        if (!$collapse.length) return;

        if ($collapse.hasClass('show')) {
            $collapse.collapse('hide');
            return;
        }

        var $body = $collapse.find('.p-3').first();
        $body.html('<div class="text-muted">Cargando detalle...</div>');

        cargarDetalleCompraPesaje($form, idCompra, function (item) {
            $body.html(buildCompraPesajeDetalleHtml(item));
            $collapse.collapse('show');
        }, function (mensaje) {
            $body.html('<div class="text-danger">' + escapeHtml(mensaje || 'No se pudo cargar el detalle de la compra.') + '</div>');
            $collapse.collapse('show');
        });
    }

    function seleccionarCompraPesaje($form, $button) {
        if (!$button || !$button.length) return;

        var idCompra = parseInt($button.data('id-compra'), 10) || 0;
        if (idCompra <= 0) {
            showComprasPesajeWarning('Seleccione una compra valida.');
            return;
        }

        $button.prop('disabled', true);
        clearComprasPesajeWarning();

        setProveedor($form, {
            id: $button.data('id-proveedor') || 0,
            razon: $button.data('proveedor') || '',
            cuit: ''
        });

        cargarDetalleCompraPesaje($form, idCompra, function (item) {
            setProveedor($form, {
                id: item.idProveedor || $button.data('id-proveedor') || 0,
                razon: item.proveedor || $button.data('proveedor') || '',
                cuit: item.proveedorCuit || ''
            });

            setCompraVinculadaPesaje($form, {
                idCompra: item.idCompra || idCompra,
                fechaCompra: item.fechaCompra || '',
                proveedor: item.proveedor || '',
                estado: ''
            });
            $form.find('#CantMedias').val(item.cantMedias || '');
            $form.find('#KgsMedias').val(formatNumber(item.kgsMedias || item.totalKg || 0, 2));
            clearWarning($form);
            scheduleDraft($form);
            getComprasPesajeModal().modal('hide');
            showFeedback($form, 'Compra vinculada correctamente.');
            $button.prop('disabled', false);
        }, function (mensaje) {
            showComprasPesajeWarning(mensaje || 'No se pudo seleccionar la compra.');
            $button.prop('disabled', false);
        });
    }

    // El registro es un Cierre Stock: el modal "Vincular pesajes" trabaja en modo "Unificar pesajes" (2026-11-26).
    // Las funciones de vincular/desvincular son las mismas; cambian los textos y el servidor marca los no unificables.
    function esModoCierre($form) {
        var state = getState($form);
        var tipo = (state && state.config && state.config.tipoCompra) || $form.find('#TipoCompra').val() || '';
        return String(tipo).toLowerCase() === 'cierre stock';
    }

    // Deja el modal en modo pesaje (Vincular pesajes) o cierre (Unificar pesajes): titulo y texto de ayuda.
    function prepararModalVincularPesajes($form, modoCierre) {
        $('#tituloModalVincularPesajesStock').text(modoCierre ? 'Unificar pesajes en este cierre' : 'Vincular pesajes');
        $('#ayudaModalVincularPesajesStock').html(modoCierre
            ? 'Elegí el pesaje de cada sector: sus productos se copian a este cierre, que es el único que cuenta para el stock. Uno ya unificado se puede desunificar desde la columna Acci&oacute;n. Todo se aplica al guardar.'
            : 'Un pesaje ya vinculado se puede desvincular desde la columna Acci&oacute;n: se quitan sus productos de este pesaje y se aplica al guardar.');
    }

    function mostrarExitoVinculacion($form, mensaje) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: 'success',
                title: esModoCierre($form) ? 'Pesaje unificado en el cierre' : 'Pesaje vinculado correctamente',
                text: mensaje || (esModoCierre($form) ? 'Se aplica al presionar Guardar.' : ''),
                timer: 1800,
                showConfirmButton: false
            });
            return;
        }

        showFeedback($form, 'Pesaje vinculado correctamente.');
    }

    function mostrarResultadoAjustePesaje(esExito, mensaje, onClose) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: esExito ? 'success' : 'error',
                title: esExito ? 'Ajuste generado correctamente' : 'No se pudo generar el ajuste',
                text: mensaje || ''
            }).then(function () {
                if (typeof onClose === 'function') onClose();
            });
            return;
        }

        if (typeof onClose === 'function') {
            window.setTimeout(function () {
                onClose();
            }, 200);
        }
    }

    function formatDateInputValue(date) {
        if (!date || Object.prototype.toString.call(date) !== '[object Date]' || isNaN(date.getTime())) {
            return '';
        }

        var yyyy = date.getFullYear();
        var mm = String(date.getMonth() + 1).padStart(2, '0');
        var dd = String(date.getDate()).padStart(2, '0');
        return yyyy + '-' + mm + '-' + dd;
    }

    function parseCreadoTexto(value) {
        var text = $.trim(value || '');
        if (!text) return null;

        var match = /^(\d{1,2})\/(\d{1,2})\/(\d{4})\s+(\d{1,2}):(\d{2})$/.exec(text);
        if (!match) return null;

        var day = parseInt(match[1], 10);
        var month = parseInt(match[2], 10) - 1;
        var year = parseInt(match[3], 10);
        var hour = parseInt(match[4], 10);
        var minute = parseInt(match[5], 10);
        var date = new Date(year, month, day, hour, minute, 0, 0);

        return isNaN(date.getTime()) ? null : date;
    }

    function resetFiltrosPesajesVinculables() {
        var today = new Date();
        var desde = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 7);
        $('#txtFiltroProveedorVincularPesajes').val('');
        $('#txtFechaDesdeVincularPesajes').val(formatDateInputValue(desde));
        $('#txtFechaHastaVincularPesajes').val(formatDateInputValue(today));
    }

    function yaEstaVinculadoEnEdicion($form, idPesaje) {
        idPesaje = parseInt(idPesaje, 10) || 0;
        if (idPesaje <= 0) return false;

        var items = getPesajesVinculados($form);
        for (var i = 0; i < items.length; i++) {
            if ((parseInt(items[i].id, 10) || 0) === idPesaje) {
                return true;
            }
        }

        return false;
    }

    function renderPesajesVinculables($form, items) {
        var html = '';

        // Se guarda el listado para poder redibujar el modal sin ir al servidor (ver desvincularPesaje).
        getState($form).pesajesVinculablesItems = items || [];

        if (!items || !items.length) {
            html = '<tr><td colspan="8" class="text-center text-muted py-4">No hay pesajes disponibles para ' + (esModoCierre($form) ? 'unificar' : 'vincular') + '.</td></tr>';
        } else {
            $.each(items, function (index, item) {
                var detailId = 'pesajeVinculableDetalle_' + escapeHtml(item.idCompra) + '_' + index;
                var proveedor = item.proveedor || '-';
                var yaVinculado = yaEstaVinculadoEnEdicion($form, item.idCompra);
                var esActual = item.esActual === true;
                // Un pesaje ya vinculado a este se puede desvincular (quita sus lineas de este pesaje
                // y le saca el vinculo, previa confirmacion); el pesaje actual no tiene accion.
                var puedeDesvincular = !esActual && yaVinculado;
                // El servidor manda motivoNoDisponible para los pesajes que no se pueden elegir (2026-11-26): en un cierre, los
                // de medias, con ajuste, ya vinculados a otro...; en un pesaje, los unificados en un cierre. Salen deshabilitados.
                var modoCierre = esModoCierre($form);
                var motivo = (!puedeDesvincular && item.motivoNoDisponible) ? String(item.motivoNoDisponible) : '';
                var textoBoton = esActual ? 'Pesaje actual' : (motivo ? 'No disponible' : (modoCierre ? 'Unificar' : 'Vincular'));
                var disabled = esActual || !!motivo;
                var botonAccionHtml = puedeDesvincular
                    ? '<button type="button" class="btn btn-sm btn-outline-danger" data-action="desvincular-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '"><i class="fas fa-unlink mr-1"></i>' + (modoCierre ? 'Desunificar' : 'Desvincular') + '</button>'
                    : '<button type="button" class="btn btn-sm ' + (disabled ? 'btn-outline-secondary' : 'btn-info') + '" data-action="vincular-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '"' + (disabled ? ' disabled="disabled"' : '') + (motivo ? ' title="' + escapeHtml(motivo) + '"' : '') + '>' + textoBoton + '</button>'
                        + (motivo ? '<div class="small text-muted mt-1">' + escapeHtml(motivo) + '</div>' : '');

                html += '<tr>'
                    + '<td>' + escapeHtml(item.idCompra || 0) + '</td>'
                    + '<td>' + escapeHtml(item.fechaCompra || '-') + '</td>'
                    + '<td><div class="font-weight-bold">' + escapeHtml(proveedor) + '</div>'
                    + (item.tipoCompra ? '<div class="small text-muted">' + escapeHtml(item.tipoCompra) + '</div>' : '')
                    + '</td>'
                    + '<td class="text-right font-weight-bold">' + escapeHtml(item.cantMedias || 0) + '</td>'
                    + '<td class="text-right font-weight-bold">' + formatNumber(item.kgsMedias || item.totalKg || 0, 3) + '</td>'
                    + '<td>' + escapeHtml(item.sucursal || '-') + '</td>'
                    + '<td class="text-center"><button type="button" class="btn btn-sm btn-outline-info" data-action="toggle-detalle-vincular-pesaje" data-id-compra="' + escapeHtml(item.idCompra) + '" data-target="#' + detailId + '" aria-expanded="false" aria-controls="' + detailId + '"><i class="fas fa-list mr-1"></i>Detalle</button></td>'
                    + '<td class="text-center">' + botonAccionHtml + '</td>'
                    + '</tr>';
                html += '<tr class="bg-light">'
                    + '<td colspan="8" class="p-0">'
                    + '<div id="' + detailId + '" class="collapse">'
                    + '<div class="p-3"><div class="text-muted">Presione Detalle para cargar las líneas del pesaje.</div></div>'
                    + '</div>'
                    + '</td>'
                    + '</tr>';
            });
        }

        $('#tbodyVincularPesajesStock').html(html);
    }

    function cargarPesajesVinculables($form) {
        var state = getState($form);
        if (!state.config.urls || !state.config.urls.ultimosPesajesVinculables || state.loadingPesajesVinculables) return;
        // Se busca sola al cambiar una fecha: con Hasta anterior a Desde no busca (el aviso lo pone rango-fechas.js).
        if (window.RangoFechas && window.RangoFechas.invalido('#txtFechaHastaVincularPesajes')) return;

        state.loadingPesajesVinculables = true;
        clearVincularPesajesWarning();
        $('#lblSucursalVincularPesajesStock').text($form.find('#IdSucursal option:selected').text() || '-');
        $('#tbodyVincularPesajesStock').html('<tr><td colspan="8" class="text-center text-muted py-4">Cargando...</td></tr>');

        $.ajax({
            url: state.config.urls.ultimosPesajesVinculables,
            method: 'GET',
            cache: false,
            data: {
                idSucursal: parseInt($form.find('#IdSucursal').val(), 10) || 0,
                idCompraActual: parseInt($form.find('#IdCompra').val(), 10) || 0,
                soloPesajes: true,
                paraCierre: esModoCierre($form),
                proveedor: $.trim($('#txtFiltroProveedorVincularPesajes').val() || ''),
                fechaDesde: $('#txtFechaDesdeVincularPesajes').val() || '',
                fechaHasta: $('#txtFechaHastaVincularPesajes').val() || ''
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true) {
                showVincularPesajesWarning((resp && resp.mensaje) || 'No se pudieron cargar los pesajes.');
                renderPesajesVinculables($form, []);
                return;
            }

            renderPesajesVinculables($form, resp.items || []);
        }).fail(function () {
            showVincularPesajesWarning('No se pudieron cargar los pesajes.');
            renderPesajesVinculables($form, []);
        }).always(function () {
            state.loadingPesajesVinculables = false;
        });
    }

    function scheduleCargaPesajesVinculables($form) {
        var state = getState($form);
        window.clearTimeout(state.filtrosPesajesTimer);
        state.filtrosPesajesTimer = window.setTimeout(function () {
            cargarPesajesVinculables($form);
        }, 250);
    }

    function vincularPesaje($form, $button) {
        if (!$button || !$button.length) return;

        var idCompra = parseInt($button.data('id-compra'), 10) || 0;
        if (idCompra <= 0) {
            showVincularPesajesWarning('Seleccione un pesaje válido.');
            return;
        }

        if (yaEstaVinculadoEnEdicion($form, idCompra)) {
            showVincularPesajesWarning('Ese pesaje ya fue vinculado en esta edición.');
            return;
        }

        $button.prop('disabled', true);
        clearVincularPesajesWarning();

        cargarDetalleCompraPesaje($form, idCompra, function (item) {
            var state = getState($form);
            var lineasAgregadas = 0;
            var textoPesaje = (item.fechaCompra || '-') + ' | ' + (item.proveedor || '-');

            $.each(item.lineas || [], function (_, linea) {
                var idCorte = parseInt(linea.idCorte, 10) || 0;
                if (idCorte <= 0) return;

                state.lineas.push(normalizeLinea({
                    idCorte: idCorte,
                    codigo: linea.codigo || '',
                    producto: linea.producto || '',
                    cantKgs: toNumber(linea.kilos),
                    balanza: false,
                    creadoTexto: fechaHoraActualTexto(),
                    pesable: linea.pesable === true,
                    noContado: false,
                    idPesajeVinculado: idCompra,
                    pesajeVinculadoTexto: textoPesaje
                }));
                lineasAgregadas++;
            });

            if (!lineasAgregadas) {
                showVincularPesajesWarning('El pesaje seleccionado no tiene líneas de cortes para vincular.');
                $button.prop('disabled', false);
                return;
            }

            // Si se desvinculo antes en esta misma edicion, al volver a vincularlo deja de estar
            // "desvinculado" (si no, getPesajesVinculados lo seguiria omitiendo).
            delete state.pesajesDesvinculados[idCompra];

            renderLineas($form);
            scheduleDraft($form);
            getVincularPesajesModal().modal('hide');
            mostrarExitoVinculacion($form, '');
            $button.prop('disabled', false);
        }, function (mensaje) {
            showVincularPesajesWarning(mensaje || 'No se pudo vincular el pesaje.');
            $button.prop('disabled', false);
        });
    }

    // Tolerancia al comparar kilos entre una linea de este pesaje y una del pesaje vinculado:
    // vincularPesaje copia los kilos desde un texto con 3 decimales (DetalleCompraPesaje) y el
    // servidor los guarda como float, asi que menos de medio gramo de diferencia es el mismo valor.
    var TOLERANCIA_KILOS_VINCULO = 0.0005;

    // Busca en `lineas` la primera linea NO consumida con el mismo producto y kilos que una linea del
    // pesaje vinculado. `etiquetadas` = true busca solo entre las que traen el id de ese pesaje
    // (vinculadas en esta sesion); false, solo entre las sin etiqueta (las que ya estaban guardadas:
    // el origen de la linea no se persiste, ver docs/DECISIONS.md 2026-08-13). Devuelve el indice o -1.
    function buscarLineaCoincidente(lineas, consumidas, idPesaje, idCorte, kilos, etiquetadas) {
        for (var i = 0; i < lineas.length; i++) {
            if (consumidas[i]) continue;

            var linea = lineas[i];
            if ((parseInt(linea.idCorte, 10) || 0) !== idCorte) continue;

            var etiqueta = parseInt(linea.idPesajeVinculado, 10) || 0;
            if (etiquetadas ? etiqueta !== idPesaje : etiqueta !== 0) continue;

            if (Math.abs(toNumber(linea.cantKgs) - kilos) > TOLERANCIA_KILOS_VINCULO) continue;

            return i;
        }

        return -1;
    }

    // Calcula que lineas de `state.lineas` vinieron del pesaje vinculado `idPesaje`, sin modificar nada.
    // `detalle` es el item de DetalleCompraPesaje (las lineas ACTUALES de ese pesaje). Cada linea del
    // pesaje vinculado se empareja 1 a 1 con una linea de este pesaje (mismo producto y kilos),
    // priorizando las etiquetadas con su id; las etiquetadas que sobren tambien cuentan (son
    // inequivocamente suyas). Nunca toma lineas etiquetadas con OTRO pesaje.
    // Devuelve { indices, kilosTotal, esperadas, encontradas }: `esperadas` = lineas del pesaje
    // vinculado que se copiaron al vincular (con producto), `encontradas` = cuantas se hallaron aca.
    // Limite conocido: si el pesaje vinculado se edito despues de vincularlo, sus lineas nuevas no
    // coinciden y quedan sin encontrar (el dialogo de confirmacion lo avisa).
    function calcularLineasDePesajeVinculado(state, idPesaje, detalle) {
        var lineas = state.lineas || [];
        var consumidas = {};
        var indices = [];
        var kilosTotal = 0;
        var esperadas = 0;
        var encontradas = 0;

        function consumir(indice) {
            consumidas[indice] = true;
            indices.push(indice);
            kilosTotal += toNumber(lineas[indice].cantKgs);
        }

        $.each((detalle && detalle.lineas) || [], function (_, lineaPesaje) {
            var idCorte = parseInt(lineaPesaje.idCorte, 10) || 0;
            if (idCorte <= 0) return; // igual que vincularPesaje: las lineas sin producto nunca se copiaron

            esperadas++;
            var kilos = toNumber(lineaPesaje.kilos);
            var indice = buscarLineaCoincidente(lineas, consumidas, idPesaje, idCorte, kilos, true);
            if (indice < 0) indice = buscarLineaCoincidente(lineas, consumidas, idPesaje, idCorte, kilos, false);
            if (indice < 0) return;

            encontradas++;
            consumir(indice);
        });

        $.each(lineas, function (indice, linea) {
            if (!consumidas[indice] && (parseInt(linea.idPesajeVinculado, 10) || 0) === idPesaje) {
                consumir(indice);
            }
        });

        return { indices: indices, kilosTotal: kilosTotal, esperadas: esperadas, encontradas: encontradas };
    }

    // Pide confirmacion antes de desvincular: SweetAlert si esta cargado, si no window.confirm
    // (mismo criterio que reposicion-puntos.js). Llama a onConfirm o a onCancel segun la respuesta.
    // modoCierre: se abrio desde "Unificar pesajes" de un Cierre Stock (2026-11-26); solo cambian los textos.
    function confirmarDesvinculacion(idPesaje, calculo, onConfirm, onCancel, modoCierre) {
        var esteRegistro = modoCierre ? 'este cierre' : 'este pesaje';
        var verbo = modoCierre ? 'Desunificar' : 'Desvincular';
        var cantidadQuitar = calculo.indices.length;
        var faltantes = calculo.esperadas - calculo.encontradas;
        var kilosTexto = formatNumber(calculo.kilosTotal, 3);

        var detalleQuitar = cantidadQuitar > 0
            ? 'Se quitarán ' + cantidadQuitar + (cantidadQuitar === 1 ? ' línea' : ' líneas') + ' (' + kilosTexto + ' kg) de ' + esteRegistro + ' y se le sacará el vínculo al pesaje #' + idPesaje + '.'
            : 'No se encontraron líneas de ' + esteRegistro + ' para quitar; solo se le sacará el vínculo al pesaje #' + idPesaje + '.';
        var detalleFaltantes = (faltantes > 0 && cantidadQuitar > 0)
            ? 'No se encontraron en ' + esteRegistro + ' ' + faltantes + ' de las ' + calculo.esperadas + ' líneas del pesaje #' + idPesaje + ' (se modificaron o ya se quitaron): esas no se tocan.'
            : '';
        var detalleGuardar = 'Los cambios se aplican al presionar Guardar.';

        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: 'warning',
                title: '¿' + verbo + ' el pesaje #' + idPesaje + '?',
                html: escapeHtml(detalleQuitar)
                    + (detalleFaltantes ? '<br><br><span class="text-danger">' + escapeHtml(detalleFaltantes) + '</span>' : '')
                    + '<br><br>' + escapeHtml(detalleGuardar),
                showCancelButton: true,
                confirmButtonText: verbo,
                cancelButtonText: 'Cancelar',
                focusCancel: true
            }).then(function (resultado) {
                if (resultado.isConfirmed) {
                    onConfirm();
                } else {
                    onCancel();
                }
            });
            return;
        }

        var pregunta = detalleQuitar + (detalleFaltantes ? '\n\n' + detalleFaltantes : '') + '\n\n' + detalleGuardar + '\n\n¿' + verbo + '?';
        if (window.confirm(pregunta)) {
            onConfirm();
        } else {
            onCancel();
        }
    }

    // Aplica en la pantalla (sin tocar la base: eso pasa al Guardar) la desvinculacion ya confirmada:
    // quita las lineas del pesaje vinculado y lo marca como desvinculado para que no viaje en
    // PesajesVinculadosIds (SincronizarPesajesVinculados le pone idpesajeajustado = NULL).
    function aplicarDesvinculacion($form, idPesaje, calculo) {
        var state = getState($form);

        // Se quitan de atras para adelante para que los indices pendientes no se corran.
        var indicesDesc = calculo.indices.slice().sort(function (a, b) { return b - a; });
        $.each(indicesDesc, function (_, indice) {
            state.lineas.splice(indice, 1);
        });

        state.pesajesDesvinculados[idPesaje] = true;

        renderLineas($form);
        renderPesajesVinculables($form, state.pesajesVinculablesItems);
        capturarRespaldo('Stock', $form);
        scheduleDraft($form);
    }

    function mostrarExitoDesvinculacion($form, cantidadQuitada) {
        var mensaje = 'Se quitaron ' + cantidadQuitada + (cantidadQuitada === 1 ? ' línea' : ' líneas') + '. Presione Guardar para aplicar los cambios.';

        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: 'success',
                title: 'Pesaje desvinculado',
                text: mensaje,
                timer: 2500,
                showConfirmButton: false
            });
            return;
        }

        showFeedback($form, 'Pesaje desvinculado. ' + mensaje);
    }

    // Boton "Desvincular" del modal "Vincular pesajes": trae las lineas actuales del pesaje
    // vinculado, calcula cuales de este pesaje vinieron de el, pide confirmacion y recien ahi aplica.
    function desvincularPesaje($form, $button) {
        if (!$button || !$button.length) return;

        var idCompra = parseInt($button.data('id-compra'), 10) || 0;
        if (idCompra <= 0) {
            showVincularPesajesWarning('Seleccione un pesaje válido.');
            return;
        }

        $button.prop('disabled', true);
        clearVincularPesajesWarning();

        cargarDetalleCompraPesaje($form, idCompra, function (detalle) {
            var calculo = calcularLineasDePesajeVinculado(getState($form), idCompra, detalle);

            confirmarDesvinculacion(idCompra, calculo, function () {
                aplicarDesvinculacion($form, idCompra, calculo);
                mostrarExitoDesvinculacion($form, calculo.indices.length);
            }, function () {
                $button.prop('disabled', false);
            }, esModoCierre($form));
        }, function (mensaje) {
            showVincularPesajesWarning(mensaje || 'No se pudo desvincular el pesaje.');
            $button.prop('disabled', false);
        });
    }

    function generarAjustePesaje($form) {
        var state = getState($form);
        if (!state.config.urls || !state.config.urls.generarAjustePesaje || state.generandoAjuste) return;

        state.generandoAjuste = true;
        clearPorcentajeWarning();
        $('#btnGenerarAjustePesajeStock').prop('disabled', true);

        $.ajax({
            url: state.config.urls.generarAjustePesaje,
            method: 'POST',
            data: {
                __RequestVerificationToken: $form.find('input[name="__RequestVerificationToken"]').val(),
                idCompra: parseInt($form.find('#IdCompra').val(), 10) || 0
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true) {
                var mensajeError = (resp && resp.mensaje) || 'No se pudo generar el ajuste.';
                showPorcentajeWarning(mensajeError);
                mostrarResultadoAjustePesaje(false, mensajeError);
                return;
            }

            actualizarEstadoAjustePesaje($form, resp.estado || 'Actualizado');
            getPorcentajesModal().modal('hide');
            showFeedback($form, resp.mensaje || 'El Ajuste de Stock se realizó correctamente.');
            mostrarResultadoAjustePesaje(true, resp.mensaje || 'El Ajuste de Stock se realizó correctamente.', function () {
                window.location.reload();
            });
        }).fail(function () {
            showPorcentajeWarning('No se pudo generar el ajuste.');
            mostrarResultadoAjustePesaje(false, 'No se pudo generar el ajuste.');
        }).always(function () {
            state.generandoAjuste = false;
            if ($.trim($('#lblEstadoAjusteModalStock').text() || '').toLowerCase() !== 'actualizado') {
                $('#btnGenerarAjustePesajeStock').prop('disabled', false);
            }
        });
    }

    function getCodigosCargados($form) {
        var state = getState($form);
        var codigos = [];
        $.each(state.lineas, function (_, linea) {
            var codigo = parseInt(linea.codigo, 10);
            if (!isNaN(codigo) && codigo > 0) {
                codigos.push(codigo);
            }
        });
        return codigos;
    }

    function getNoCargadosFiltrados($form) {
        var state = getState($form);
        var $modal = getNoCargadosModal();
        var filtro = String($modal.find('#filtroStockNoCargados').val() || 'todos').toLowerCase();
        var texto = String($modal.find('#txtBuscarNoCargadosStock').val() || '').toLowerCase().trim();

        return $.grep(state.noCargados || [], function (item) {
            var stock = toNumber(item.stockActual);
            if (filtro === 'con-stock' && stock === 0) return false;
            if (filtro === 'sin-stock' && stock !== 0) return false;

            if (!texto) return true;

            return String(item.codigo || '').toLowerCase().indexOf(texto) >= 0
                || String(item.producto || '').toLowerCase().indexOf(texto) >= 0;
        });
    }

    function renderNoCargados($form) {
        syncSeleccionNoCargadosDesdeTabla();

        var items = getNoCargadosFiltrados($form);
        var $modal = getNoCargadosModal();
        var $tbody = $modal.find('#tablaNoCargadosStock tbody');
        var seleccionados = getNoCargadosSeleccionados();
        var html = '';

        if (!items.length) {
            html = '<tr><td colspan="4" class="text-center text-muted py-4">No hay productos pendientes para mostrar.</td></tr>';
        } else {
            $.each(items, function (_, item) {
                var itemId = parseInt(item.idCorte, 10) || 0;
                var checked = !!seleccionados[itemId];
                html += '<tr>'
                    + '<td class="text-center"><input type="checkbox" class="js-no-cargado-check" data-id="' + escapeHtml(item.idCorte) + '"' + (checked ? ' checked="checked"' : '') + ' /></td>'
                    + '<td>' + escapeHtml(item.codigo) + '</td>'
                    + '<td>' + escapeHtml(item.producto) + '</td>'
                    + '<td class="text-right">' + formatNumber(item.stockActual, 3) + '</td>'
                    + '</tr>';
            });
        }

        $tbody.html(html);
        actualizarContadoresNoCargados($form);
    }

    function actualizarContadoresNoCargados($form) {
        syncSeleccionNoCargadosDesdeTabla();

        var state = getState($form);
        var $modal = getNoCargadosModal();
        var items = getNoCargadosFiltrados($form);
        var seleccionadosMap = getNoCargadosSeleccionados();
        var seleccionados = 0;

        $.each(state.noCargados || [], function (_, item) {
            var itemId = parseInt(item.idCorte, 10) || 0;
            if (itemId > 0 && seleccionadosMap[itemId]) {
                seleccionados++;
            }
        });

        $modal.find('#lblPendientesNoCargados').text(items.length + ' productos');
        $modal.find('#lblSeleccionadosNoCargados').text(seleccionados);

        var visibles = $modal.find('.js-no-cargado-check').length;
        var seleccionVisibles = $modal.find('.js-no-cargado-check:checked').length;
        var parcial = seleccionVisibles > 0 && seleccionVisibles < visibles;
        $modal.find('#chkSeleccionarTodosNoCargados')
            .prop('checked', visibles > 0 && visibles === seleccionVisibles)
            .prop('indeterminate', parcial);

        if (parcial) {
            showNoCargadosInfo('Hay una selección parcial. Si lo desea, puede seleccionar o deseleccionar todos.');
        } else {
            clearNoCargadosInfo();
        }
    }

    function cargarProductosNoCargados($form) {
        var state = getState($form);
        if (!state.config.urls || !state.config.urls.productosNoCargadosCierre || state.loadingNoCargados) return;

        state.loadingNoCargados = true;
        clearNoCargadosWarning();
        clearNoCargadosInfo();
        actualizarContextoNoCargados($form);
        getNoCargadosModal().find('#tablaNoCargadosStock tbody').html('<tr><td colspan="4" class="text-center text-muted py-4">Cargando...</td></tr>');

        $.ajax({
            url: state.config.urls.productosNoCargadosCierre,
            method: 'POST',
            traditional: true,
            data: {
                idSucursal: $form.find('#IdSucursal').val(),
                fechaCompra: $form.find('#FechaCompra').val(),
                idCompra: parseInt($form.find('#IdCompra').val(), 10) || 0,
                codigosCargados: getCodigosCargados($form)
            }
        }).done(function (resp) {
            if (!resp || resp.ok !== true) {
                showWarning($form, (resp && resp.mensaje) || 'No se pudieron cargar los productos pendientes.');
                showNoCargadosWarning($form, (resp && resp.mensaje) || 'No se pudieron cargar los productos pendientes.');
                state.noCargados = [];
                renderNoCargados($form);
                return;
            }

            state.noCargados = $.map(resp.items || [], function (item) {
                return {
                    idCorte: item.idCorte,
                    codigo: item.codigo,
                    producto: item.producto,
                    stockActual: toNumber(item.stockActual)
                };
            });
            var seleccionadosPrevios = getNoCargadosSeleccionados();
            var seleccionadosVigentes = {};
            $.each(state.noCargados, function (_, item) {
                var itemId = parseInt(item.idCorte, 10) || 0;
                if (seleccionadosPrevios[itemId]) {
                    seleccionadosVigentes[itemId] = true;
                }
            });
            setNoCargadosSeleccionados(seleccionadosVigentes);
            if (!state.noCargados.length) {
                showNoCargadosWarning($form, 'No hay productos pendientes para esta sucursal y fecha.');
            } else {
                clearNoCargadosWarning();
                clearNoCargadosInfo();
            }
            renderNoCargados($form);
        }).fail(function () {
            showWarning($form, 'No se pudieron cargar los productos pendientes.');
            showNoCargadosWarning($form, 'No se pudieron cargar los productos pendientes.');
            state.noCargados = [];
            renderNoCargados($form);
        }).always(function () {
            state.loadingNoCargados = false;
        });
    }

    function getSeleccionadosNoCargados($form) {
        var state = getState($form);
        var seleccionados = getNoCargadosSeleccionados();
        return $.grep(state.noCargados || [], function (item) {
            return !!seleccionados[parseInt(item.idCorte, 10) || 0];
        });
    }

    function agregarProductosNoCargados($form, usarStockActual) {
        var state = getState($form);
        var seleccionados = getSeleccionadosNoCargados($form);
        if (!seleccionados.length) {
            showWarning($form, 'Seleccione al menos un producto.');
            return;
        }
        if (seleccionados.length >= 80 && !window.confirm('Vas a agregar ' + seleccionados.length + ' productos, ¿confirmar?')) {
            return;
        }

        var agregados = 0;
        var codigosActuales = getCodigosCargados($form);

        $.each(seleccionados, function (_, item) {
            if (codigosActuales.indexOf(parseInt(item.codigo, 10) || 0) >= 0) {
                return;
            }

            state.lineas.push({
                idCorte: item.idCorte,
                codigo: item.codigo,
                producto: item.producto,
                cantKgs: usarStockActual ? toNumber(item.stockActual) : -0.0006,
                balanza: false,
                creadoTexto: fechaHoraActualTexto(),
                pesable: false,
                noContado: true
            });
            codigosActuales.push(parseInt(item.codigo, 10) || 0);
            agregados++;
        });

        if (!agregados) {
            showWarning($form, 'No se agregaron productos nuevos.');
            return;
        }

        state.noCargados = $.grep(state.noCargados || [], function (item) {
            return codigosActuales.indexOf(parseInt(item.codigo, 10) || 0) < 0;
        });
        var seleccionadosActuales = getNoCargadosSeleccionados();
        $.each(seleccionados, function (_, item) {
            delete seleccionadosActuales[parseInt(item.idCorte, 10) || 0];
        });
        setNoCargadosSeleccionados(seleccionadosActuales);

        renderLineas($form);
        renderNoCargados($form);
        scheduleDraft($form);

        // Pedido real (2026-09-15): el modal "Productos no cargados" quedaba sin ningun aviso
        // visible tras agregar (el mensaje de showFeedback se pierde detras del modal, que sigue
        // abierto) -- mismo criterio ya usado en este archivo para otros exitos puntuales
        // (mostrarExitoVinculacion): SweetAlert si esta cargado, si no el feedback inline de
        // siempre como respaldo.
        var mensajeAgregados = 'Se agregaron ' + agregados + ' productos';
        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire({
                icon: 'success',
                title: mensajeAgregados,
                timer: 1800,
                showConfirmButton: false
            });
        } else {
            showFeedback($form, mensajeAgregados);
        }
    }

    // Clave del borrador local. Un Nuevo (clave terminada en "_0", sin id todavia) usa una clave POR PESTAÑA para que dos Nuevo abiertos
    // no se pisen (documento-abierto.js); una compra existente conserva su clave por id.
    function getDraftKey($form) {
        var base = $form.find('#DraftKey').val();
        var state = getState($form);
        if (base && state && state.documento && /_0$/.test(base)) return state.documento.claveBorradorLocal(base);
        return base;
    }

    function readDraft($form) {
        var key = getDraftKey($form);
        if (!key || !window.localStorage) return null;
        try {
            var raw = window.localStorage.getItem(key);
            return raw ? JSON.parse(raw) : null;
        } catch (err) {
            return null;
        }
    }

    function buildDraft($form) {
        var state = getState($form);
        return {
            // Registro y version sobre los que se armo (ver avisarBorradorDeVersionAnterior).
            idCompra: $form.find('#IdCompra').val(),
            versionEdicion: $form.find('#VersionEdicion').val(),
            idSucursal: $form.find('#IdSucursal').val(),
            fechaCompra: $form.find('#FechaCompra').val(),
            observaciones: $form.find('#Observaciones').val(),
            idProveedor: $form.find('#IdProveedor').val(),
            idPesajeAjustado: $form.find('#IdPesajeAjustado').val(),
            proveedorNombre: $form.find('#razonSocial').val(),
            proveedorCuit: ($form.find('#lblProveedorCuit').text() || '').replace(/^CUIT:\s*/i, ''),
            compraVinculadaFecha: $form.find('#stockCompraVinculadaFecha').text() || '',
            compraVinculadaProveedor: $form.find('#stockCompraVinculadaProveedor').text() || '',
            compraVinculadaEstado: $form.find('#stockCompraVinculadaEstado').text() || '',
            cantMedias: $form.find('#CantMedias').val(),
            kgsMedias: $form.find('#KgsMedias').val(),
            soloProductos: $form.find('#GuardarSinPesaje').is(':checked'),
            currentLine: {
                id: $form.find('#txtProductoId').val(),
                codigo: $form.find('#txtCodigoProducto').val(),
                nombre: $form.find('#txtProductoNombre').val(),
                pesable: $form.find('#txtProductoPesable').val(),
                tipo: $form.find('#txtProductoTipo').val(),
                promedio: $form.find('#txtProductoPromedio').val(),
                cantidad: $form.find('#txtCantKgs').val(),
                balanza: $form.find('#chkBalanzaLinea').is(':checked')
            },
            lineas: state.lineas,
            // Ids de pesajes desvinculados en esta edicion: sin esto, al restaurar el borrador las
            // lineas ya estarian quitadas pero el pesaje volveria a figurar vinculado.
            pesajesDesvinculados: $.map(state.pesajesDesvinculados || {}, function (_, id) { return parseInt(id, 10) || null; })
        };
    }

    // Lo que cuenta como trabajo sin guardar (vigilarCambios, borrador-generico.js). Queda afuera la linea a medio cargar: la balanza la
    // cambia sola.
    function contenidoCargado($form) {
        var draft = buildDraft($form);
        delete draft.currentLine;
        delete draft.versionEdicion;   // la maneja la pantalla, no el usuario
        draft.tipoCompra = $form.find('#TipoCompra').val() || '';
        draft.lineas = $.map(draft.lineas || [], function (l) {
            return l ? [[l.idCorte, l.cantKgs, l.balanza, l.taraGramos, l.noContado, l.idPesajeVinculado]] : null;
        });
        return draft;
    }

    function crearVigiaCambios($form) {
        return window.BorradorGenerico.vigilarCambios({
            registroGuardado: function () { return (parseInt($form.find('#IdCompra').val(), 10) || 0) > 0; },
            enLectura: function () { return $form.hasClass('edit-readonly-active'); },
            contenido: function () { return contenidoCargado($form); }
        });
    }

    function saveDraft($form) {
        var key = getDraftKey($form);
        if (!key || !window.localStorage) return;
        var copiaLocal = getState($form).copiaLocal;
        if (copiaLocal && copiaLocal.conservarAnterior(key)) return;
        try {
            // guardadoEn: documento-abierto.js lo usa para elegir el borrador mas reciente que dejo una pestaña cerrada.
            var texto = JSON.stringify($.extend({}, buildDraft($form), { guardadoEn: Date.now() }));
            window.localStorage.setItem(key, texto);
            if (copiaLocal) copiaLocal.guardada(key, texto);
        } catch (err) {
            console.warn('No se pudo guardar la copia local del stock', err);
            if (copiaLocal) copiaLocal.fallo();
        }
    }

    // Respaldo por captura de pantalla (ver captura-respaldo.js): se omite cuando el borrador en
    // servidor esta habilitado, es un reemplazo mejor del mismo caso de uso (ver docs/DECISIONS.md
    // "Borradores de Compras/Stock/Movimientos/Embutidos").
    function capturarRespaldo(etiqueta, $form) {
        var state = getState($form);
        if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) return;
        window.CapturaRespaldo && window.CapturaRespaldo.capturar(etiqueta);
    }

    function scheduleDraft($form) {
        var state = getState($form);

        // Con el borrador en servidor habilitado, ese es el unico resguardo: no se escribe en
        // localStorage (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/Embutidos").
        if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
            state.borradorGenerico.programarGuardado();
            return;
        }

        window.clearTimeout(state.draftTimer);
        state.draftTimer = window.setTimeout(function () {
            saveDraft($form);
        }, 250);
    }

    function clearDraft($form) {
        var key = getDraftKey($form);
        if (!key || !window.localStorage) return;
        window.localStorage.removeItem(key);
        $form.closest('.stock-page').find('#stockDraftBanner').addClass('d-none');
    }

    // Borrador de un registro que otro guardo despues: recuperarlo y guardar reemplaza esos cambios, asi que se avisa y queda a la
    // vista. Es la salida para no volver a cargar todo cuando el guardado se rechaza por edicion simultanea.
    function avisarBorradorDeVersionAnterior($form, draft) {
        $form.find('.aviso-version-anterior').remove();
        var id = parseInt($form.find('#IdCompra').val(), 10) || 0;
        if (id <= 0 || parseInt(draft.idCompra, 10) !== id || !draft.versionEdicion) return;
        if (draft.versionEdicion === $form.find('#VersionEdicion').val()) return;
        $('<div class="alert alert-warning py-2 aviso-version-anterior" role="alert"></div>')
            .text('Este registro se modificó después de que se armó lo que recuperaste. Si guardás, reemplazás esos cambios. Para verlos, abrí el registro en otra pestaña.')
            .prependTo($form);
    }

    function applyDraft($form, draft) {
        var state = getState($form);
        if (!draft) return;
        avisarBorradorDeVersionAnterior($form, draft);
        if (state.vigia) state.vigia.marcarRecuperado();

        if ($form.find('#IdSucursal').length) $form.find('#IdSucursal').val(draft.idSucursal || $form.find('#IdSucursal').val());
        if (draft.fechaCompra) $form.find('#FechaCompra').val(draft.fechaCompra);
        if (draft.observaciones !== undefined) $form.find('#Observaciones').val(draft.observaciones);
        autoResizeObservaciones($form);

        if (state.config.esPesaje) {
            setProveedor($form, {
                id: draft.idProveedor || 0,
                razon: draft.proveedorNombre || '',
                cuit: draft.proveedorCuit || ''
            });
            setCompraVinculadaPesaje($form, {
                idCompra: draft.idPesajeAjustado || 0,
                fechaCompra: draft.compraVinculadaFecha || '',
                proveedor: draft.compraVinculadaProveedor || '',
                estado: draft.compraVinculadaEstado || ''
            });
            $form.find('#CantMedias').val(draft.cantMedias || '');
            $form.find('#KgsMedias').val(draft.kgsMedias || '');
            $form.find('#GuardarSinPesaje').prop('checked', draft.soloProductos === true);
            syncSoloProductosUi($form);
        }

        if (draft.currentLine) {
            setProductoActual($form, {
                id: draft.currentLine.id || '',
                codigo: draft.currentLine.codigo || '',
                nombre: draft.currentLine.nombre || '',
                pesable: String(draft.currentLine.pesable || '').toLowerCase() === 'true',
                tipo: draft.currentLine.tipo || '',
                promedio: draft.currentLine.promedio || ''
            });
            $form.find('#txtCantKgs').val(draft.currentLine.cantidad || '');
            $form.find('#chkBalanzaLinea').prop('checked', draft.currentLine.balanza === true);
        }

        state.lineas = $.isArray(draft.lineas) ? $.map(draft.lineas, function (linea) { return normalizeLinea(linea); }) : [];

        // Los borradores anteriores a "Desvincular pesajes" no traen el campo: se asume ninguno.
        state.pesajesDesvinculados = {};
        $.each($.isArray(draft.pesajesDesvinculados) ? draft.pesajesDesvinculados : [], function (_, id) {
            var idPesaje = parseInt(id, 10) || 0;
            if (idPesaje > 0) state.pesajesDesvinculados[idPesaje] = true;
        });

        renderLineas($form);
        scheduleDraft($form);   // vuelve a guardar y confirma la copia: el aviso de corte la muestra al dia
    }

    function hideDraftBanner($form) {
        $form.closest('.stock-page').find('#stockDraftBanner').addClass('d-none');
    }

    function showDraftBanner($form) {
        $form.closest('.stock-page').find('#stockDraftBanner').removeClass('d-none');
    }

    function setBalanzaDisponible($form, disponible) {
        var state = getState($form);
        state.balanzaDisponible = !!disponible;
        if (disponible) {
            state.balanzaFaltanteDetectada = false;
        } else {
            state.balanzaFaltanteDetectada = true;
        }
        syncCantidadReadonly($form);
    }

    function normalizarBalanzaPayload(data) {
        if (window.CarnisysBalanzaUtils && typeof window.CarnisysBalanzaUtils.normalize === 'function') {
            return window.CarnisysBalanzaUtils.normalize(data);
        }

        return {
            ok: !!(data && data.ok),
            conectada: !!(data && data.conectada),
            peso: 0,
            pesoTexto: '0.000',
            pesoDisplay: '0.000',
            inestable: false,
            raw: data || null
        };
    }

    function renderBalanzaStatus($form, payload) {
        if (window.CarnisysBalanzaUtils && typeof window.CarnisysBalanzaUtils.renderStatus === 'function') {
            window.CarnisysBalanzaUtils.renderStatus('#estadoBalanzaStock', '#barraBalanzaStock', payload);
        }
    }

    function syncBalanzaStatusVisibility($form) {
        $form.find('#balanzaStatusWrapStock').toggle(!!$form.find('#chkBalanzaLinea').is(':checked'));
    }

    function balanzaConectadaDesdePayload(data) {
        return normalizarBalanzaPayload(data).conectada === true;
    }

    function extraerPeso(data) {
        return normalizarBalanzaPayload(data).peso || 0;
    }

    // Corte automatico: la balanza se cae con la lectura activa. Se pasa a manual (desactivarBalanzaManual vacia Cantidad) y se avisa.
    // Exige 2 chequeos consecutivos sin conexion para no cortar por un solo poll fallido del agente local.
    function registrarChequeoBalanza($form, conectada) {
        var state = getState($form);
        // El aviso de corte solo aparece si en algun momento desde que se abrio la pantalla hubo lectura de la balanza (huboConexion no se reinicia); el check puede venir tildado de entrada sin balanza.
        if (conectada) {
            state.chequeosSinConexion = 0;
            state.huboConexion = true;
            return;
        }
        if (!$form.find('#chkBalanzaLinea').is(':checked') || state.balanzaDesactivadaManual) {
            state.chequeosSinConexion = 0;
            return;
        }
        if (!state.huboConexion) return;
        state.chequeosSinConexion = (state.chequeosSinConexion || 0) + 1;
        if (state.chequeosSinConexion < 2) {
            return;
        }

        desactivarBalanzaManual($form);
        showWarning($form, 'Se perdió la conexión con la balanza. Cargue la cantidad a mano o vuelva a activarla con *.');
        focusCantidadManual($form);
    }

    function aplicarLecturaBalanza($form, payload) {
        var state = getState($form);
        var normalized = normalizarBalanzaPayload(payload);
        state.balanzaUltimaLectura = normalized;
        setBalanzaDisponible($form, normalized.conectada === true);
        renderBalanzaStatus($form, payload);
        registrarChequeoBalanza($form, normalized.conectada === true);
        // El detector ve todas las lecturas, tambien sin producto o con uno no pesable: la tara se suele poner antes.
        // 2026-12-11: con la balanza conectada la tara se detecta y se muestra siempre, use o no la balanza para los kilos.
        if (state.tara) state.tara.lectura(normalized);

        var hayProducto = !!$.trim($form.find('#txtProductoId').val() || '');
        if (!$form.find('#chkBalanzaLinea').is(':checked') || state.balanzaDesactivadaManual || (hayProducto && !esPesableActual($form))) {
            return;
        }

        // Con la balanza activa Cantidad muestra SOLO la lectura vigente: si la balanza no responde, el agente se traba o la lectura
        // tiene error, el ultimo peso deja de verse al vencer (CarnisysBalanza.lecturaVigente) en vez de quedar pegado (2026-11-20).
        mostrarPesoVigente($form);
        if (!normalized.conectada) {
            return;
        }
        if (state.focusAgregarPendiente) {
            state.focusAgregarPendiente = false;
            // Antes el foco iba al boton "+"; ahora queda en Cantidad (de solo lectura con la balanza) y Enter registra la linea.
            enfocarCantidad($form);
        }
    }

    // Pone en Cantidad el peso de la lectura vigente de la balanza, o lo vacia si no hay ninguna.
    function mostrarPesoVigente($form) {
        var vigente = window.CarnisysBalanza ? window.CarnisysBalanza.lecturaVigente() : null;
        $form.find('#txtCantKgs').val(vigente ? (vigente.pesoDisplay || vigente.pesoTexto || formatNumber(vigente.peso, 3)) : '');
    }

    // La linea actual se pesa en balanza: tilde activo (no desactivado a mano) y producto pesable.
    function usaBalanzaLineaActual($form) {
        var state = getState($form);
        return !!(window.CarnisysBalanza && $form.find('#chkBalanzaLinea').is(':checked') && !(state && state.balanzaDesactivadaManual) && esPesableActual($form));
    }

    function aplicarStatusBalanza($form, payload) {
        var normalized = normalizarBalanzaPayload(payload);
        setBalanzaDisponible($form, normalized.conectada === true);
        renderBalanzaStatus($form, payload);
        registrarChequeoBalanza($form, normalized.conectada === true);
    }

    function ensureBalanzaClient($form) {
        var state = getState($form);
        if (state.balanzaClientStarted || !window.CarnisysBalanza) {
            return;
        }

        state.balanzaClientStarted = true;
        window.CarnisysBalanza.start({
            baseUrl: 'http://127.0.0.1:5100',
            pantalla: 'stock',
            statusIntervalMs: 3000,
            pesoIntervalMs: 250,
            onStatus: function (data) {
                aplicarStatusBalanza($form, data);
            },
            onPeso: function (data) {
                aplicarLecturaBalanza($form, data);
            },
            onPesoFondo: function (data) {
                var st = getState($form);
                if (st.tara) st.tara.lecturaFondo(data);
            },
            onError: function () {
                setBalanzaDisponible($form, false);
                renderBalanzaStatus($form, null);
                // Sin registrarChequeoBalanza aca: cuando falla el /status el cliente llama a onStatus Y a onError, y se contaria doble (el corte exigiria 1 solo chequeo).
            }
        });
    }

    function verificarBalanza($form, callback) {
        if (!window.CarnisysBalanza) {
            setBalanzaDisponible($form, false);
            renderBalanzaStatus($form, null);
            if (typeof callback === 'function') callback(false, null);
            return;
        }

        ensureBalanzaClient($form);
        window.CarnisysBalanza.leerAhora().then(function (data) {
            var disponible = balanzaConectadaDesdePayload(data);
            aplicarLecturaBalanza($form, data);
            if (typeof callback === 'function') callback(disponible, data);
        }).catch(function () {
            setBalanzaDisponible($form, false);
            renderBalanzaStatus($form, null);
            if (typeof callback === 'function') callback(false, null);
        });
    }

    function verificarBalanzaInicial($form) {
        verificarBalanza($form, function (disponible) {
            var state = getState($form);
            if (!disponible) {
                state.balanzaDesactivadaManual = true;
                $form.find('#chkBalanzaLinea').prop('checked', false);
                syncCantidadReadonly($form);
            } else if ($form.find('#chkBalanzaLinea').is(':checked') && !state.balanzaDesactivadaManual && window.CarnisysBalanza) {
                // El tilde viene marcado de entrada: lectura continua desde que abre la pantalla (antes recien al elegir producto), 2026-11-20.
                window.CarnisysBalanza.activar();
            }
        });
    }

    function detenerLecturaBalanza($form) {
        if (window.CarnisysBalanza) {
            window.CarnisysBalanza.desactivar();
        }
        syncCantidadReadonly($form);
    }

    // vaciarSiNoHay: lo pide el * / tilde (accion del operador): sin balanza la Cantidad queda vacia, para que un valor tipeado a mano
    // no se guarde por error con un Enter distraido. Al elegir un producto (silencioso) no se toca.
    function iniciarLecturaBalanza($form, silencioso, allowFocusManual, vaciarSiNoHay) {
        var state = getState($form);
        detenerLecturaBalanza($form);

        verificarBalanza($form, function (disponible, data) {
            if (!disponible) {
                $form.find('#chkBalanzaLinea').prop('checked', false);
                if (vaciarSiNoHay) {
                    $form.find('#txtCantKgs').val('');
                }
                syncCantidadReadonly($form);
                if (!silencioso) {
                    // En celular no se avisa (2026-11-25): el icono de la balanza ya queda apagado.
                    if (!esCelular()) showWarning($form, 'No existe balanza conectada.');
                }
                if (allowFocusManual) {
                    focusCantidadManual($form);
                }
                return;
            }

            clearWarning($form);
            $form.find('#chkBalanzaLinea').prop('checked', true);
            syncCantidadReadonly($form);
            if (window.CarnisysBalanza) {
                window.CarnisysBalanza.activar();
            }
            aplicarLecturaBalanza($form, data);
            if (allowFocusManual) enfocarCantidad($form);
        });
    }

    function activarBalanzaManual($form) {
        var state = getState($form);
        state.balanzaDesactivadaManual = false;
        iniciarLecturaBalanza($form, false, true, true);
        scheduleDraft($form);
    }

    function desactivarBalanzaManual($form) {
        var state = getState($form);
        state.balanzaDesactivadaManual = true;
        // La tara se sigue viendo: la lectura de fondo (onPesoFondo) la mantiene al dia.
        $form.find('#chkBalanzaLinea').prop('checked', false);
        // Al dejar de leer la balanza Cantidad se vacia (no queda el ultimo peso leido para guardar por error).
        $form.find('#txtCantKgs').val('');
        detenerLecturaBalanza($form);
        clearWarning($form);
        syncCantidadReadonly($form);
        scheduleDraft($form);
    }

    function syncBalanzaConProducto($form, allowFocusManual) {
        var state = getState($form);
        var pesable = esPesableActual($form);

        if (!pesable) {
            state.focusAgregarPendiente = false;
            $form.find('#txtCantKgs').val('');
            syncCantidadReadonly($form);
            if (allowFocusManual) {
                focusCantidadManual($form);
            }
            return;
        }

        if (state.balanzaDesactivadaManual) {
            state.focusAgregarPendiente = false;
            $form.find('#chkBalanzaLinea').prop('checked', false);
            syncCantidadReadonly($form);
            if (allowFocusManual) {
                focusCantidadManual($form);
            }
            return;
        }

        state.focusAgregarPendiente = !!allowFocusManual;
        iniciarLecturaBalanza($form, true, !!allowFocusManual);
        if (state.tara) state.tara.avisarAlPesar(String($form.find('#txtProductoId').val() || ''));
    }

    // Busca el producto del campo Codigo. focusCantidad = true con Enter: si se encuentra, el foco pasa a Cantidad (o lo decide la balanza).
    // focusCantidad = false es la busqueda automatica mientras se tipea (debounce del 'input'): NO mueve el foco. Antes llamaba a focusCodigo y,
    // si el Enter ya habia lanzado otra busqueda que volvia rapido y ponia el foco en Cantidad, ese foco demorado lo devolvia a Codigo
    // (2026-11-25, docs/07-operacion-y-soporte/incidencias-frecuentes.md).
    function loadProductByCode($form, codigo, focusCantidad) {
        var state = getState($form);
        // Una busqueda nueva manda sobre cualquier foco a Codigo que hubiera quedado pendiente.
        cancelarFocoCodigo($form);
        state.productoRequestSeq += 1;
        var requestSeq = state.productoRequestSeq;

        $.getJSON(state.config.urls.buscarCortePorCodigo, { codigo: codigo })
            .done(function (res) {
                if (requestSeq !== state.productoRequestSeq) {
                    return;
                }

                if (!res || res.ok !== true) {
                    clearProductoInputs($form, true);
                    $form.find('#txtProductoNombre').val('No existe o sin coincidencia');
                    return;
                }

                setProductoActual($form, res);
                syncBalanzaConProducto($form, !!focusCantidad);
                if (focusCantidad && !esPesableActual($form)) {
                    $form.find('#txtCantKgs').focus().select();
                }
            })
            .fail(function () {
                if (requestSeq !== state.productoRequestSeq) {
                    return;
                }
                clearProductoInputs($form, true);
                // La consulta fallo (corte o error): el codigo puede estar bien.
                $form.find('#txtProductoNombre').val('No se pudo buscar');
            });
    }

    function loadProductsModal($form, filtro) {
        var state = getState($form);
        var $modal = $(state.config.modalProductoSelector);
        var $tbody = $modal.find('.js-buscar-producto-tbody');
        $tbody.html('<tr><td colspan="4" class="text-center text-muted">Cargando...</td></tr>');

        $.getJSON(state.config.urls.buscarCorte, { q: filtro || '' })
            .done(function (items) {
                if (!$.isArray(items) || !items.length) {
                    $tbody.html('<tr><td colspan="4" class="text-center text-muted">Sin resultados.</td></tr>');
                    return;
                }

                var html = '';
                $.each(items, function (index, item) {
                    var numTexto = (index < 9) ? String(index + 1) : '–';
                    html += '<tr class="js-buscar-producto-row"'
                        + ' data-id="' + escapeHtml(item.id) + '"'
                        + ' data-codigo="' + escapeHtml(item.codigo) + '"'
                        + ' data-nombre="' + escapeHtml(item.nombre) + '"'
                        + ' data-pesable="' + (item.pesable ? 'true' : 'false') + '"'
                        + ' data-tipo="' + escapeHtml(item.tipo || '') + '"'
                        + ' data-promedio="' + escapeHtml(item.promedio || 0) + '">'
                        + '<td class="col-numero-cell d-none d-md-table-cell">' + numTexto + '</td>'
                        + '<td>' + escapeHtml(item.codigo) + '</td>'
                        + '<td>' + escapeHtml(item.nombre) + '</td>'
                        + '<td class="text-right text-muted">' + (item.pesable ? 'Pesable' : 'Unidad') + '</td>'
                        + '</tr>';
                });

                $tbody.html(html);
            })
            .fail(function () {
                $tbody.html('<tr><td colspan="4" class="text-center text-danger">No se pudo cargar el listado.</td></tr>');
            });
    }

    function selectProductFromModal($form, $row) {
        if (!$row || !$row.length) return;

        setProductoActual($form, {
            id: $row.data('id'),
            codigo: $row.data('codigo'),
            nombre: $row.data('nombre'),
            pesable: String($row.data('pesable')) === 'true',
            tipo: $row.data('tipo'),
            promedio: $row.data('promedio')
        });

        syncBalanzaConProducto($form, true);
        var state = getState($form);
        $(state.config.modalProductoSelector).modal('hide');
        if (!esPesableActual($form)) {
            $form.find('#txtCantKgs').focus().select();
        }
    }

    function cargarProveedores($form, filtro) {
        var state = getState($form);
        $.get(state.config.urls.personaListar, { filtro: filtro || '' })
            .done(function (items) {
                var html = '';
                $.each(items || [], function (index, item) {
                    var numTexto = (index < 9) ? String(index + 1) : '–';
                    html += '<tr class="fila-persona" data-id="' + item.idPersona + '" data-razon="' + escapeHtml(item.razonSocial) + '" data-cuit="' + escapeHtml(item.cuit || '') + '">'
                        + '<td class="col-numero-cell d-none d-md-table-cell">' + numTexto + '</td>'
                        + '<td>' + escapeHtml(item.cuit || '') + '</td>'
                        + '<td>' + escapeHtml(item.razonSocial || '') + '</td>'
                        + '<td>' + escapeHtml(item.identificacion || '') + '</td>'
                        + '</tr>';
                });
                $('#tablaPersonas').html(html);
                $('#tablaPersonas tr.fila-persona:first').addClass('is-selected');
            });
    }

    function mostrarProveedorModal($form) {
        window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
        $('#modalBuscarPersona').modal('show');
        $('#filtroPersona').val('');
        cargarProveedores($form, '');
        window.setTimeout(function () {
            $('#filtroPersona').focus().select();
        }, 80);
    }

    function abrirProveedorModal($form) {
        var state = getState($form);
        if ($('#modalBuscarPersona').length) {
            mostrarProveedorModal($form);
            return;
        }

        if (state.loadingPersonaModal) return;
        state.loadingPersonaModal = true;
        window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');

        $.get(state.config.urls.personaBuscarModal)
            .done(function (html) {
                $('#contenedorModalPersonaStock').html(html);
                mostrarProveedorModal($form);
            })
            .fail(function () {
                window.ModalRequestLoading && window.ModalRequestLoading.hide();
                showWarning($form, 'No se pudo cargar el buscador de proveedores.');
            })
            .always(function () {
                state.loadingPersonaModal = false;
            });
    }

    function fechaHoraActualTexto() {
        var ahora = new Date();
        var dd = String(ahora.getDate()).padStart(2, '0');
        var mm = String(ahora.getMonth() + 1).padStart(2, '0');
        var yyyy = ahora.getFullYear();
        var hh = String(ahora.getHours()).padStart(2, '0');
        var mi = String(ahora.getMinutes()).padStart(2, '0');
        return dd + '/' + mm + '/' + yyyy + ' ' + hh + ':' + mi;
    }

    // ---- Corregir una linea (2026-11-19, linea-editor.js) ----
    // Lapiz de la fila -> panel debajo con la cantidad. Aplicar cambia solo la linea en memoria (el registro se guarda recien con Guardar).
    // Mismas reglas de signo que al agregar (validarLinea): egreso siempre negativo (se escribe en positivo), ajuste con signo y distinto
    // de cero, el resto mayor a cero. Una linea pesada en balanza y corregida a mano deja de figurar como pesada en balanza.
    // Las lineas de un pesaje vinculado o "No contado" no se corrigen (el lapiz sale apagado).

    // Valor que se muestra en el panel: en egreso el valor absoluto (se guarda negativo).
    function valorInicialEditor(state, linea) {
        var cantidad = toNumber(linea.cantKgs);
        return formatNumber(state.config.esEgreso ? Math.abs(cantidad) : cantidad, 3);
    }

    function textosAvisoEditor(state, linea) {
        var avisos = ['El cambio queda en el registro recién al tocar <b>Guardar</b>.'];
        if (linea.balanza) avisos.push('Esta línea se pesó en balanza: al corregirla a mano deja de figurar como pesada en balanza.');
        if (state.config.esPesaje) avisos.push('En un pesaje, <b>Kgs.Medias</b> no se recalcula solo: revisalo si cambia el total.');
        return avisos;
    }

    // El guardado de stock no es AJAX: antes de enviar se pregunta si el permiso alcanza para esa fecha. Si no, se abre
    // el modal de clave / autorizacion sin perder lo cargado (autorizacion-registro.js). Si la pregunta falla se envia
    // igual: el servidor es quien decide.
    // fechaConfirmada: la que ya se acepto en el aviso de fecha lejana (yyyy-MM-dd).
    function verificarPermisoYEnviar($form, verificarUrl, enviar, yaAutorizado, fechaConfirmada) {
        if (!verificarUrl || !window.AutorizacionRegistro) {
            enviar();
            return;
        }

        var datos = $form.serialize() + (fechaConfirmada ? '&FechaConfirmada=' + encodeURIComponent(fechaConfirmada) : '');
        $.ajax({ url: verificarUrl, type: 'POST', data: datos }).done(function (resp) {
            // Fecha a un mes o mas de hoy (fecha-sospechosa-confirm.js).
            if (window.FechaSospechosaConfirm && window.FechaSospechosaConfirm.manejar(resp, function (fecha) {
                verificarPermisoYEnviar($form, verificarUrl, enviar, yaAutorizado, fecha);
            }, function () {
                $form.find('#FechaCompra').trigger('focus');
            })) {
                return;
            }

            if (yaAutorizado || !window.AutorizacionRegistro.ofreceAutorizacion(resp)) {
                if (resp && resp.ok === false && !yaAutorizado) {
                    showFeedback($form, resp.mensaje || 'No tiene permisos para guardar este movimiento.', 6000);
                    return;
                }
                enviar();
                return;
            }

            window.AutorizacionRegistro.resolver(resp).then(function (autorizado) {
                if (autorizado) enviar();
            });
        }).fail(enviar);
    }

    // Devuelve { ok, valor } con el valor a guardar (con el signo que corresponde) o { ok:false, error }.
    function validarCantidadCorregida(state, texto) {
        var parsed = parseNumber(texto);
        if (!parsed.ok) return { ok: false, error: 'Ingresá una cantidad válida.' };
        var valor = parsed.value;

        if (state.config.esEgreso) {
            if (valor === 0) return { ok: false, error: 'Ingresá una cantidad distinta de cero.' };
            return { ok: true, valor: -Math.abs(valor) };
        }
        if (state.config.permiteCantidadNegativa) {
            if (valor === 0) return { ok: false, error: 'Ingresá una cantidad distinta de cero.' };
            return { ok: true, valor: valor };
        }
        if (state.config.esControl && valor === 0) return { ok: true, valor: 0 };
        if (valor <= 0) return { ok: false, error: 'Ingresá una cantidad mayor a cero.' };
        return { ok: true, valor: valor };
    }

    function cerrarEditorLinea($form) {
        var state = getState($form);
        if (!state.editor) return;
        state.editor = null;
        renderLineas($form);
        focusCodigo($form);
    }

    function aplicarEditorLinea($form) {
        var state = getState($form);
        if (!state.editor) return;
        var linea = state.lineas[state.editor.index];
        if (!linea) { state.editor = null; renderLineas($form); return; }

        var resultado = validarCantidadCorregida(state, state.editor.valor);
        if (!resultado.ok) {
            state.editor.error = resultado.error;
            window.LineaEditor.mostrarError(resultado.error);
            window.LineaEditor.enfocar('edtLineaKg');
            return;
        }

        // Sin cambios: solo se cierra el panel (no ensucia el registro ni destella).
        if (resultado.valor !== toNumber(linea.cantKgs)) {
            linea.cantKgs = resultado.valor;
            linea.balanza = false;
            linea.taraGramos = 0;       // kilos corregidos a mano: la tara de la pesada ya no corresponde
            linea.taraAdvertida = false;
            linea.constanciaTexto = ''; // la vuelve a escribir el servidor al guardar
            state.filasCambiadas = [state.editor.index];
            capturarRespaldo('Stock', $form);
            scheduleDraft($form);
        }
        state.editor = null;
        renderLineas($form);
        focusCodigo($form);
    }

    function validarLinea($form) {
        var state = getState($form);
        var idCorte =parseInt($form.find('#txtProductoId').val(), 10) || 0;

        if (idCorte <= 0) {
            showWarning($form, 'Seleccione un producto válido.');
            $form.find('#txtCodigoProducto').focus().select();
            return null;
        }

        if (usaBalanzaLineaActual($form)) {
            // Con la balanza activa el peso sale de la lectura vigente (no de lo que quedo en el campo): sin lectura fresca,
            // con peso inestable o en cero no se agrega (docs/DECISIONS.md "Balanza: lectura vigente", 2026-11-20).
            var chequeo = window.CarnisysBalanza.validarParaAgregar();
            if (!chequeo.ok) {
                mostrarPesoVigente($form);
                showWarning($form, chequeo.mensaje);
                enfocarCantidad($form);
                return null;
            }
            $form.find('#txtCantKgs').val(chequeo.lectura.pesoTexto || formatNumber(chequeo.lectura.peso, 3));
        }

        var cantidadTexto = $.trim($form.find('#txtCantKgs').val() || '');
        var parsedCantidad = parseNumber(cantidadTexto);
        var cantidad = parsedCantidad.value;

        if (cantidadTexto === '') {
            showWarning($form, 'Ingrese la cantidad.');
            $form.find('#txtCantKgs').focus().select();
            return null;
        }

        if (!parsedCantidad.ok) {
            showWarning($form, 'Ingrese una cantidad válida.');
            $form.find('#txtCantKgs').focus().select();
            return null;
        }

        if (state.config.esEgreso) {
            if (cantidad === 0) {
                showWarning($form, 'Ingrese una cantidad distinta de cero.');
                $form.find('#txtCantKgs').focus().select();
                return null;
            }
            if (cantidad > 0) {
                cantidad = cantidad * -1;
            }
        } else if (state.config.permiteCantidadNegativa) {
            if (cantidad === 0) {
                showWarning($form, 'Ingrese una cantidad distinta de cero.');
                $form.find('#txtCantKgs').focus().select();
                return null;
            }
        } else if (!(state.config.esControl && cantidad === 0)) {
            if (cantidad <= 0) {
                showWarning($form, 'Ingrese una cantidad mayor a cero.');
                $form.find('#txtCantKgs').focus().select();
                return null;
            }
        }

        clearWarning($form);
        return {
            idCorte: idCorte,
            codigo: $form.find('#txtCodigoProducto').val(),
            producto: $form.find('#txtProductoNombre').val(),
            cantKgs: cantidad,
            balanza: $form.find('#chkBalanzaLinea').is(':checked') && esPesableActual($form),
            creadoTexto: fechaHoraActualTexto(),
            pesable: esPesableActual($form),
            noContado: false,
            idPesajeVinculado: 0,
            pesajeVinculadoTexto: ''
        };
    }

    function addLinea($form) {
        var state = getState($form);
        var linea = validarLinea($form);
        if (!linea) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            return;
        }
        if (state.tara) {
            if (!state.tara.antesDeAgregar(usaBalanzaLineaActual($form))) return;
            var marca = state.tara.registrar(linea.balanza);
            linea.taraGramos = marca.taraGramos;
            linea.taraAdvertida = marca.advertida;
        }

        state.lineas.push(linea);
        // Destello de la fila recien agregada (indice real = ultimo; no depende del orden en pantalla).
        state.filasNuevas = [state.lineas.length - 1];
        renderLineas($form);
        scheduleDraft($form);
        // El pitido de exito (abajo) reemplaza al alert de "Agregado correctamente" -- ya no se
        // muestra en exito, solo queda el feedback sonoro. Los warnings/errores si se siguen viendo.
        window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
        capturarRespaldo('Stock', $form);
        clearProductoInputs($form);
        $form.find('#txtCodigoProducto').focus();
    }

    function bindEvents($form) {
        var state = getState($form);
        var $modalNoCargados = getNoCargadosModal();
        var $modalPorcentajes = getPorcentajesModal();
        var $modalComprasPesaje = getComprasPesajeModal();
        var $modalVincularPesajes = getVincularPesajesModal();

        // Los handlers se registran por delegación sobre el form/modal para que sigan funcionando si la vista se carga dinámicamente.
        $form.off('.stock');
        $(document).off('.stock');
        $modalNoCargados.off('.stockModal');
        $modalPorcentajes.off('.stockPorcentaje');
        $modalComprasPesaje.off('.stockCompras');
        $modalVincularPesajes.off('.stockVincular');

        // ===== Un solo guardado a la vez (2026-11-26, ver docs/DECISIONS.md "Guardado unico") =====
        // Esta pantalla es un POST tradicional: sin esto, cada clic en Guardar o cada Enter mandaba otro POST y el servidor
        // creaba otro registro (paso en SM con un Egreso Stock). El servidor tambien frena el repetido (EvitarGuardadoDoble);
        // esto evita mandarlo. Va PRIMERO: corta cualquier submit mientras el anterior sigue en camino.
        $form.on('submit.stock', function (e) {
            if (!state.guardandoStock) return;
            e.preventDefault();
            e.stopImmediatePropagation();
        });

        // La marca se pone recien cuando el submit va a salir de verdad: este handler esta en document, asi corre despues de
        // TODOS los del form (confirmacion de medias en cero, producto pendiente, modo vista de edit-readonly.js). Si alguno lo
        // freno, no se marca y la pantalla sigue usable. La cuenta de produccion sale por form.submit() nativo (sin evento) y
        // se marca alla, justo antes.
        $(document).on('submit.stock', '#' + ($form.attr('id') || 'formStock'), function (e) {
            if (e.isDefaultPrevented()) return;
            marcarGuardandoStock($form);
        });

        // Volver atras desde la cache del navegador deja la pagina tal cual quedo (con la marca puesta): se libera.
        $(window).off('pageshow.stockGuardado').on('pageshow.stockGuardado', function (evt) {
            if (evt.originalEvent && evt.originalEvent.persisted) liberarGuardandoStock($form);
        });

        // Kgs.Medias usa punto decimal: la coma tipeada es el mismo separador (punto de gramos).
        $form.on('input.stock', '#KgsMedias', function () {
            if (this.value.indexOf(',') >= 0) {
                this.value = this.value.replace(',', '.');
            }
        });

        $form.on('input.stock change.stock', '#IdSucursal, #FechaCompra, #Observaciones, #CantMedias, #KgsMedias', function () {
            actualizarContextoNoCargados($form);
            scheduleDraft($form);
        });

        // Interruptor «Solo productos»: al prenderlo el proveedor vuelve al por defecto ("Indefinido" en un pesaje nuevo, el guardado
        // en uno existente) y se vacian medias y kilos; el servidor guarda 0/0 (AplicarGuardarSinPesaje). Con vinculos no se activa.
        $form.on('change.stock', '#GuardarSinPesaje', function () {
            var $interruptor = $(this);

            if ($interruptor.is(':checked') && tieneVinculosPesaje($form)) {
                $interruptor.prop('checked', false);
                var aviso = 'Este pesaje tiene una compra o pesajes vinculados. Desvincúlelos antes de activar «Solo productos».';
                if (window.Swal && typeof window.Swal.fire === 'function') {
                    window.Swal.fire({ icon: 'warning', title: 'No se puede activar «Solo productos»', text: aviso });
                } else {
                    showFeedback($form, aviso, 6000);
                }
                return;
            }

            if ($interruptor.is(':checked')) {
                setProveedor($form, {
                    id: state.config.proveedorDefaultId || 0,
                    razon: state.config.proveedorDefaultNombre || '',
                    cuit: state.config.proveedorDefaultCuit || ''
                });
                $form.find('#CantMedias').val('');
                $form.find('#KgsMedias').val('');
            }

            $form.find('#wrapGuardarSinPesaje').removeClass('stock-solo-productos-resaltado');
            syncSoloProductosUi($form);
            recalculate($form);
            actualizarContextoNoCargados($form);
            scheduleDraft($form);
        });

        // Pesaje con Cant.Medias y/o Kgs.Medias sin cargar (2026-11-19): el usuario puede no saber todavia cuantos kilos pesaron las
        // medias. Antes de guardar se le avisa que quedaran en cero y, si confirma, se marca #ConfirmaMediasEnCero (el servidor lo
        // revalida en ValidarModelo y guarda 0). Va ANTES de los otros submit.stock (stopImmediatePropagation corta los siguientes,
        // asi no se marca "guardado" ni se pide el usuario de produccion hasta que se confirme). Con «Solo productos» no aplica.
        function valorMediasEsCero(raw) {
            var texto = $.trim(raw || '').replace(',', '.');
            var numero = parseFloat(texto);
            return isNaN(numero) || numero <= 0;
        }

        $form.on('input.stock change.stock', '#CantMedias, #KgsMedias, #GuardarSinPesaje', function () {
            // Si cambia algo despues de confirmar, la confirmacion ya no vale: se vuelve a preguntar al guardar.
            $form.find('#ConfirmaMediasEnCero').val('False');
        });

        $form.on('submit.stock', function (e) {
            var $confirma = $form.find('#ConfirmaMediasEnCero');
            if (!stateEsPesaje($form) || esSoloProductos($form)) {
                $confirma.val('False');
                return;
            }

            var faltaCant = valorMediasEsCero($form.find('#CantMedias').val());
            var faltaKgs = valorMediasEsCero($form.find('#KgsMedias').val());
            if (!faltaCant && !faltaKgs) {
                $confirma.val('False');
                return;
            }

            if (String($confirma.val()).toLowerCase() === 'true') return; // ya confirmado: sigue el guardado normal

            e.preventDefault();
            e.stopImmediatePropagation();

            var faltantes = faltaCant && faltaKgs ? 'la cantidad de medias y los kilos de medias'
                : (faltaCant ? 'la cantidad de medias' : 'los kilos de medias');
            var texto = 'No cargaste ' + faltantes + '. Se va a guardar en cero. Podés completarlo después editando el pesaje.';
            var confirmar = function () {
                $confirma.val('True');
                $form.trigger('submit'); // vuelve a pasar por todos los handlers, ahora con la confirmacion puesta
            };

            if (window.Swal && typeof window.Swal.fire === 'function') {
                window.Swal.fire({
                    icon: 'warning',
                    title: 'Guardar en cero',
                    text: texto,
                    showCancelButton: true,
                    confirmButtonText: 'Guardar en cero',
                    cancelButtonText: 'Volver'
                }).then(function (resultado) {
                    if (resultado && resultado.isConfirmed) confirmar();
                });
            } else if (window.confirm(texto + '\n\n¿Guardar en cero?')) {
                confirmar();
            }
        });

        // Usuario de produccion (sala de piso): antes de guardar (submit nativo del form),
        // se elige de un modal quien es el empleado real -- ver
        // Web/Scripts/app/seleccion-usuario-produccion.js. Para cualquier otro usuario, el
        // form se manda directo (sin cambios de comportamiento). form.submit() nativo (no
        // $form.trigger('submit')) no vuelve a disparar este mismo handler, asi que no hace
        // falta ningun guard contra loop infinito.
        $form.on('submit.stock', function (e) {
            // Un codigo escrito en el buscador que no se agrego a la tabla se perderia al guardar:
            // se corta TODO el submit (stopImmediatePropagation evita que el handler siguiente
            // arme los hidden inputs) y se obliga a agregarlo o borrarlo.
            if (window.ProductoPendienteGuard && window.ProductoPendienteGuard.bloqueaGuardado({
                codigoSelector: '#txtCodigoProducto',
                destino: 'el movimiento de stock'
            })) {
                e.preventDefault();
                e.stopImmediatePropagation();
                return;
            }

            // En modo ver lo frena edit-readonly.js: aca no se intercepta, o el envio nativo de abajo lo saltearia.
            if ($form.hasClass('edit-readonly-active')) return;

            var esProduccion = !!(window.SeleccionUsuarioProduccion && window.EsUsuarioProduccion);
            var verificarUrl = $form.attr('data-verificar-permiso-url');
            if (!esProduccion && !verificarUrl) return;

            e.preventDefault();
            if (window.AutorizacionRegistro && window.AutorizacionRegistro.enCurso()) return;

            // form.submit() nativo no pasa por los handlers: la marca de "guardando" se pone aca (y si ya habia un
            // guardado en camino, no se manda otro).
            var enviar = function () {
                if (state.guardandoStock) return;
                marcarGuardandoStock($form);
                if (window.AutorizacionRegistro) window.AutorizacionRegistro.enviando();
                // Si pedir la clave tardo, edit-page-guard.js ya reactivo el aviso de "salir sin guardar": se libera.
                var guardia = $form.data('editPageGuardApi');
                if (guardia && typeof guardia.allowNavigation === 'function') guardia.allowNavigation();
                $form.get(0).submit();
            };
            // Primero los demas handlers de submit (arman las lineas ocultas) y despues se pregunta el permiso.
            var verificarYEnviar = function () {
                window.setTimeout(function () { verificarPermisoYEnviar($form, verificarUrl, enviar); }, 0);
            };

            if (esProduccion) {
                window.SeleccionUsuarioProduccion.conSeleccionDeUsuario($form, verificarYEnviar,
                    { titulo: '¿Quién está haciendo esta carga de stock?' });
            } else {
                verificarYEnviar();
            }
        });

        $form.on('click.stock', '#btnHabilitarTipoCompra', function () {
            var $select = $form.find('#TipoCompraVisual');
            $select.prop('disabled', false).focus();
        });

        $form.on('change.stock', '#TipoCompraVisual', function () {
            var tipoAnterior = $form.find('#TipoCompra').val() || '';
            var tipoNuevo = $(this).val() || '';
            $form.find('#TipoCompra').val(tipoNuevo);
            syncTipoCompraUi($form);
            $(this).prop('disabled', true);

            // Solo si la accion realmente cambio: ajusta el signo de las lineas ya cargadas y avisa (ver aplicarSignoALineas).
            if (String(tipoAnterior).toLowerCase() !== String(tipoNuevo).toLowerCase()) {
                // La accion separa los Nuevo entre si: se re-registra en la accion nueva y avisa si ya hay otro de esa accion abierto.
                if (state.documento) state.documento.cambiarGrupo(grupoDeAccion($form));
                var resultado = aplicarSignoALineas($form, tipoNuevo);
                if (resultado.cantidad > 0) {
                    renderLineas($form);
                    capturarRespaldo('Stock', $form);
                    scheduleDraft($form);
                }
                avisarCambioSignoCantidad($form, tipoNuevo, resultado);
            }
        });

        $form.on('blur.stock', '#TipoCompraVisual', function () {
            $(this).prop('disabled', true);
        });

        $form.on('input.stock', '#Observaciones', function () {
            autoResizeObservaciones($form);
        });

        // El alto depende del ancho del campo y de la letra ya cargada: se vuelve a medir cuando cambian.
        $(window).off('resize.stockObservaciones').on('resize.stockObservaciones', function () { autoResizeObservaciones($form); });
        if (document.fonts && document.fonts.ready) {
            document.fonts.ready.then(function () { autoResizeObservaciones($form); });
        }

        // Pesaje vinculado: resumen con el mouse o el foco del teclado (en pantallas tactiles no: ahi se abre directo la ventana) y detalle al tocar.
        $form.on('mouseenter.stock focusin.stock', '.js-ver-pesaje-vinculado', function () {
            if (window.matchMedia && !window.matchMedia('(hover: hover)').matches) return;
            mostrarResumenPesajeVinculado($form, this);
        });
        $form.on('mouseleave.stock focusout.stock', '.js-ver-pesaje-vinculado', ocultarResumenPesajeVinculado);
        $form.on('click.stock', '.js-ver-pesaje-vinculado', function () {
            abrirPesajeVinculado($form, $(this).data('id-pesaje'));
        });
        // Al desplazar la tabla la etiqueta se mueve y el resumen quedaria suelto (scroll no burbujea: se escucha en captura).
        document.addEventListener('scroll', ocultarResumenPesajeVinculado, true);

        $form.on('click.stock', '#btnBuscarProducto', function () {
            loadProductsModal($form, '');
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $(state.config.modalProductoSelector).modal('show');
        });

        $form.on('click.stock', '#btnBuscarProveedor', function () {
            abrirProveedorModal($form);
        });

        $form.on('click.stock', '#btnLimpiarProveedor', function () {
            setProveedor($form, {
                id: state.config.proveedorDefaultId || 0,
                razon: state.config.proveedorDefaultNombre || '',
                cuit: state.config.proveedorDefaultCuit || ''
            });
            clearCompraVinculadaPesaje($form);
            scheduleDraft($form);
        });

        // Veces / detalle por carga / "Solo repetidos" del modal de acumulados (el modal esta fuera del form: el helper delega en document).
        acumuladosDetalle = window.AcumuladosDetalle.crear({
            modal: '#modalAcumuladosStock',
            tabla: '#tablaAcumuladosStock',
            alCambiar: function () { renderAcumulados($form); }
        });

        // Clic en un encabezado del modal de acumulados: ordena (el modal esta fuera del form, por eso delegado en document).
        $(document).on('click.stockAcumulados', '#tablaAcumuladosStock thead th[data-sort-key]', function () {
            var clave = String($(this).data('sort-key') || '');
            if (!clave) return;
            window.OrdenTabla.alternar(acumuladosOrden, clave);
            renderAcumulados($form);
        });

        $form.on('click.stock', '#btnVerAcumulados', function () {
            acumuladosOrden.sortKey = 'codigo';
            acumuladosOrden.sortDirection = 'asc';
            acumuladosDetalle.reiniciar();
            renderAcumulados($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $('#modalAcumuladosStock').modal('show');
        });

        $form.on('click.stock', '#btnSeleccionarCompraPesaje', function () {
            resetFiltrosComprasPesaje();
            cargarComprasPesaje($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $modalComprasPesaje.modal('show');
        });

        $form.on('click.stock', '#btnVincularPesajes', function () {
            prepararModalVincularPesajes($form, false);
            resetFiltrosPesajesVinculables();
            cargarPesajesVinculables($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $modalVincularPesajes.modal('show');
        });

        // Unificar pesajes (2026-11-26): mismo modal y mismas funciones que Vincular pesajes, en modo cierre.
        $form.on('click.stock', '#btnUnificarPesajesCierre', function () {
            prepararModalVincularPesajes($form, true);
            resetFiltrosPesajesVinculables();
            cargarPesajesVinculables($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $modalVincularPesajes.modal('show');
        });

        $form.on('click.stock', '#btnVerPorcentajePesaje', function () {
            var idCompra = parseInt($form.find('#IdCompra').val(), 10) || 0;
            var cantMedias = $.trim($form.find('#CantMedias').val() || '');
            var kgsMedias = $.trim($form.find('#KgsMedias').val() || '');

            if (idCompra <= 0 || !cantMedias || !kgsMedias) {
                showWarning($form, 'Ingrese KgsMedias y CantMedias, presione Guardar y vuelva a intentarlo.');
                return;
            }

            clearPorcentajeWarning();
            loadPorcentajesPesaje($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $modalPorcentajes.modal('show');
        });

        $form.on('click.stock', '#btnProductosNoCargados', function () {
            cargarProductosNoCargados($form);
            window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
            $('#modalProductosNoCargadosStock').modal('show');
        });

        $modalPorcentajes.on('click.stockPorcentaje', '#btnGenerarAjustePesajeStock', function () {
            generarAjustePesaje($form);
        });

        $modalComprasPesaje.on('click.stockCompras', '[data-action="select-compra-pesaje"]', function () {
            seleccionarCompraPesaje($form, $(this));
        });

        $modalComprasPesaje.on('click.stockCompras', '[data-action="toggle-detalle-compra-pesaje"]', function () {
            toggleDetalleCompraPesaje($form, $(this));
        });

        $modalComprasPesaje.on('shown.bs.modal.stockCompras', function () {
            $(this).find('#txtFiltroProveedorComprasPesaje').focus().select();
        });

        $modalComprasPesaje.on('input.stockCompras change.stockCompras', '#txtFiltroProveedorComprasPesaje, #txtFechaDesdeComprasPesaje, #txtFechaHastaComprasPesaje', function () {
            scheduleCargaComprasPesaje($form);
        });

        $modalComprasPesaje.on('click.stockCompras', '#btnLimpiarFiltrosComprasPesaje', function () {
            resetFiltrosComprasPesaje();
            cargarComprasPesaje($form);
        });

        $modalVincularPesajes.on('click.stockVincular', '[data-action="toggle-detalle-vincular-pesaje"]', function () {
            toggleDetalleCompraPesaje($form, $(this));
        });

        $modalVincularPesajes.on('click.stockVincular', '[data-action="vincular-pesaje"]', function () {
            vincularPesaje($form, $(this));
        });

        $modalVincularPesajes.on('click.stockVincular', '[data-action="desvincular-pesaje"]', function () {
            desvincularPesaje($form, $(this));
        });

        $modalVincularPesajes.on('shown.bs.modal.stockVincular', function () {
            $(this).find('#txtFiltroProveedorVincularPesajes').focus().select();
        });

        $modalVincularPesajes.on('input.stockVincular change.stockVincular', '#txtFiltroProveedorVincularPesajes, #txtFechaDesdeVincularPesajes, #txtFechaHastaVincularPesajes', function () {
            scheduleCargaPesajesVinculables($form);
        });

        $modalVincularPesajes.on('click.stockVincular', '#btnLimpiarFiltrosVincularPesajes', function () {
            resetFiltrosPesajesVinculables();
            cargarPesajesVinculables($form);
        });

        $modalNoCargados.on('input.stockModal change.stockModal', '#txtBuscarNoCargadosStock, #filtroStockNoCargados', function () {
            renderNoCargados($form);
        });

        $modalNoCargados.on('change.stockModal', '#chkSeleccionarTodosNoCargados', function () {
            var checked = $(this).is(':checked');
            var seleccionados = getNoCargadosSeleccionados();
            $.each(getNoCargadosFiltrados($form), function (_, item) {
                var itemId = parseInt(item.idCorte, 10) || 0;
                if (itemId <= 0) return;
                if (checked) {
                    seleccionados[itemId] = true;
                } else {
                    delete seleccionados[itemId];
                }
            });
            setNoCargadosSeleccionados(seleccionados);
            $modalNoCargados.find('.js-no-cargado-check').prop('checked', checked);
            actualizarContadoresNoCargados($form);
        });

        $modalNoCargados.on('change.stockModal', '.js-no-cargado-check', function () {
            var itemId = parseInt($(this).data('id'), 10) || 0;
            var seleccionados = getNoCargadosSeleccionados();
            if (itemId > 0) {
                if ($(this).is(':checked')) {
                    seleccionados[itemId] = true;
                } else {
                    delete seleccionados[itemId];
                }
            }
            setNoCargadosSeleccionados(seleccionados);
            actualizarContadoresNoCargados($form);
        });

        $modalNoCargados.on('dblclick.stockModal', '#tablaNoCargadosStock tbody tr', function () {
            var $check = $(this).find('.js-no-cargado-check');
            if (!$check.length) return;
            $check.prop('checked', !$check.is(':checked')).trigger('change');
        });

        $modalNoCargados.on('shown.bs.modal.stockModal', function () {
            $(this).find('#txtBuscarNoCargadosStock').focus().select();
        });

        $modalNoCargados.on('click.stockModal', '#btnAgregarNoCargadosStockActual', function () {
            agregarProductosNoCargados($form, true);
        });

        $modalNoCargados.on('click.stockModal', '#btnAgregarNoCargadosSinStock', function () {
            agregarProductosNoCargados($form, false);
        });

        $form.on('input.stock', '#txtCodigoProducto', function () {
            var codigo = $.trim($form.find('#txtCodigoProducto').val() || '');
            window.clearTimeout(state.productoTimer);
            if (!codigo) {
                state.productoRequestSeq += 1;
                clearProductoInputs($form, true);
                return;
            }

            state.productoTimer = window.setTimeout(function () {
                loadProductByCode($form, codigo, false);
            }, 250);
        });

        $form.on('keydown.stock', '#txtCodigoProducto', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            var codigo = $.trim($form.find('#txtCodigoProducto').val() || '');
            if (!codigo) return;
            window.clearTimeout(state.productoTimer);
            loadProductByCode($form, codigo, true);
        });

        $form.on('keydown.stock', '#txtCantKgs', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            addLinea($form);
        });

        $form.on('click.stock', '#btnAgregarLineaStock', function () {
            addLinea($form);
        });

        $form.on('click.stock', '[data-action="remove-line"]', function () {
            var index = parseInt($(this).data('index'), 10);
            if (isNaN(index)) return;
            // Modo vista: no se quita nada (el CSS tambien oculta el tacho; al ordenar la tabla se repinta y el boton nace habilitado).
            if ($form.hasClass('edit-readonly-active')) return;
            // Quitar una linea corre los indices de las siguientes: el panel de corregir se cierra.
            state.editor = null;
            state.lineas.splice(index, 1);
            renderLineas($form);
            capturarRespaldo('Stock', $form);
            scheduleDraft($form);
        });

        // Abre el panel "Corregir linea" de la linea con ese indice en state.lineas. Lo usan el lapiz de cada fila y el de la franja del ultimo
        // producto (celular). Modo vista: hay que apretar Modificar primero (el CSS tambien oculta el lapiz).
        function abrirEditorLinea(index) {
            if ($form.hasClass('edit-readonly-active')) return;
            var linea = isNaN(index) ? null : state.lineas[index];
            if (!linea || linea.noContado || linea.idPesajeVinculado > 0) return;
            state.editor = { index: index, valor: valorInicialEditor(state, linea), error: '' };
            renderLineas($form);
            window.LineaEditor.enfocar('edtLineaKg');
        }

        $form.on('click.stock', '.js-edit-linea', function () {
            abrirEditorLinea(parseInt($(this).attr('data-index'), 10));
        });

        // Celular (<768 px, pedido 2026-12-04): para que el cuadro "Agregar producto" ocupe lo minimo las etiquetas Codigo / Producto / Cantidad se
        // ocultan por CSS (quedan para lectores de pantalla) y su texto pasa a placeholder. Solo se pone en celular y solo si el campo no trae uno
        // propio; se saca al cruzar a tablet/escritorio (rotar el telefono, cambiar el ancho de la ventana) para no duplicar la etiqueta visible. En
        // escritorio >= 1200 px los placeholders los pone pantalla-trabajo.js por su cuenta (no se tocan: llevan otra marca).
        var PLACEHOLDERS_CELULAR = { txtCodigoProducto: 'Código', txtProductoNombre: 'Producto', txtCantKgs: 'Cantidad' };
        var mqPlaceholdersCelular = window.matchMedia ? window.matchMedia('(max-width: 767.98px)') : null;

        function syncPlaceholdersCelular() {
            var esCelularAhora = !!(mqPlaceholdersCelular && mqPlaceholdersCelular.matches);
            $.each(PLACEHOLDERS_CELULAR, function (id, texto) {
                var campo = document.getElementById(id);
                if (!campo) return;
                if (esCelularAhora) {
                    if (!campo.getAttribute('placeholder')) {
                        campo.setAttribute('placeholder', texto);
                        campo.setAttribute('data-ph-celular', '1');
                    }
                } else if (campo.getAttribute('data-ph-celular')) {
                    campo.removeAttribute('placeholder');
                    campo.removeAttribute('data-ph-celular');
                }
            });
        }

        syncPlaceholdersCelular();
        if (mqPlaceholdersCelular) {
            if (mqPlaceholdersCelular.addEventListener) mqPlaceholdersCelular.addEventListener('change', syncPlaceholdersCelular);
            else if (mqPlaceholdersCelular.addListener) mqPlaceholdersCelular.addListener(syncPlaceholdersCelular);
        }

        window.LineaEditor.enlazar({
            onAplicar: function () { aplicarEditorLinea($form); },
            onCancelar: function () { cerrarEditorLinea($form); },
            onInput: function (idCampo, valor) {
                if (!state.editor) return;
                state.editor.valor = valor;
                state.editor.error = '';
                window.LineaEditor.mostrarError('');
            }
        });

        $form.on('click.stock', '.js-stock-sort, #tablaLineasStock thead th[data-sort-key]', function (e) {
            e.preventDefault();
            var key = String($(this).data('sort-key') || '');
            if (!key) return;
            if (state.sortKey === key) {
                state.sortDirection = state.sortDirection === 'asc' ? 'desc' : 'asc';
            } else {
                state.sortKey = key;
                state.sortDirection = 'asc';
            }
            renderLineas($form);
        });

        // Celular: sin encabezados para tocar, el orden se elige con el selector (valor "clave:direccion").
        $form.on('change.stock', '#ordenLineasStock', function () {
            var partes = String($(this).val() || '').split(':');
            if (!partes[0]) return;
            state.sortKey = partes[0];
            state.sortDirection = partes[1] === 'desc' ? 'desc' : 'asc';
            renderLineas($form);
        });

        $form.on('click.stock', '#btnToggleBusquedaLineasStock', function () {
            var $btn = $(this);
            var $input = $form.find('#filtroLineasStock');
            var mostrar = $input.hasClass('d-none');
            $input.toggleClass('d-none', !mostrar);
            $btn.attr('aria-expanded', mostrar ? 'true' : 'false');

            if (mostrar) {
                $input.focus();
            } else {
                $input.val('');
                state.searchText = '';
                renderLineas($form);
            }
        });

        $form.on('input.stock', '#filtroLineasStock', function () {
            state.searchText = $(this).val() || '';
            renderLineas($form);
        });

        $form.on('change.stock', '#chkBalanzaLinea', function () {
            if ($(this).is(':checked')) {
                activarBalanzaManual($form);
            } else {
                desactivarBalanzaManual($form);
            }
            syncBalanzaStatusVisibility($form);
            syncCantidadReadonly($form);
            // Tocar el icono de la balanza deja el cursor en Cantidad (igual que la tecla *).
            enfocarCantidad($form);
        });

        $form.on('submit.stock', function () {
            // Ventana independiente (2026-11-13): el aviso de guardado sale en el listado (otra pagina); la marca le dice a ventana-trabajo.js que
            // cierre la ventana cuando ese aviso se cierre.
            if (window.VentanaTrabajo) window.VentanaTrabajo.marcarGuardado();
            detenerLecturaBalanza($form);
            rebuildHiddenInputs($form);
            var kgsMedias = $form.find('#KgsMedias');
            if (kgsMedias.length) {
                var kgsMediasRaw = $.trim(kgsMedias.val() || '');
                if (kgsMediasRaw) {
                    kgsMedias.val(formatNumberForPost(kgsMediasRaw));
                }
            }

            // Sin AJAX en esta pantalla (POST tradicional + RedirectToAction): el clientId del
            // borrador viaja en el propio POST para que StockController.Guardar lo marque
            // FINALIZADA del lado del servidor (ver docs/DECISIONS.md "Borradores de
            // Compras/Stock/Movimientos/Embutidos", MarcarBorradorGenericoFinalizado).
            if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                $form.find('#BorradorGenericoClientId').val(state.borradorGenerico.getClientId() || '');
            }
        });

        $form.closest('.stock-page').on('click.stock', '[data-action="restore-draft"]', function () {
            var draft = readDraft($form);
            if (!draft) return;
            applyDraft($form, draft);
            hideDraftBanner($form);
        });

        $form.closest('.stock-page').on('click.stock', '[data-action="clear-draft"]', function () {
            if (!window.confirm('Se eliminará el borrador local de este movimiento. ¿Continuar?')) return;
            clearDraft($form);
        });

        // Fuera de <form> (barra de arriba, junto a "Volver"): igual que restore-draft/clear-draft de
        // arriba, se delega desde .stock-page en vez de $form, que solo ve clics de sus descendientes.
        $form.closest('.stock-page').on('click.stock', '#btnVerBorradoresStock', function () {
            state.borradorGenerico && state.borradorGenerico.abrirModalBorradores();
        });

        $(document)
            .on('input.stock', state.config.modalProductoSelector + ' .js-buscar-producto-input', function () {
                loadProductsModal($form, $(this).val() || '');
            })
            .on('click.stock', state.config.modalProductoSelector + ' .js-buscar-producto-row', function () {
                $(state.config.modalProductoSelector).find('.js-buscar-producto-row').removeClass('is-selected');
                $(this).addClass('is-selected');
            })
            .on('dblclick.stock', state.config.modalProductoSelector + ' .js-buscar-producto-row', function () {
                selectProductFromModal($form, $(this));
            })
            .on('keydown.stock', state.config.modalProductoSelector + ' .js-buscar-producto-input', function (e) {
                if (e.key === 'Enter') {
                    e.preventDefault();
                    var $modal = $(state.config.modalProductoSelector);
                    var $target = $modal.find('.js-buscar-producto-row.is-selected').first();
                    if (!$target.length) $target = $modal.find('.js-buscar-producto-row').first();
                    selectProductFromModal($form, $target);
                    return;
                }

                var digit = altDigitFromEvent(e);
                if (digit != null) {
                    e.preventDefault();
                    armarSupresionCaracterAlt();
                    var $modalDigit = $(state.config.modalProductoSelector);
                    var $rowDigit = $modalDigit.find('.js-buscar-producto-row').eq(digit - 1);
                    if ($rowDigit.length) selectProductFromModal($form, $rowDigit);
                }
            })
            .on('input.stock', '#filtroPersona', function () {
                cargarProveedores($form, $(this).val() || '');
            })
            .on('click.stock', '#tablaPersonas tr.fila-persona', function () {
                $('#tablaPersonas tr.fila-persona').removeClass('is-selected');
                $(this).addClass('is-selected');
            })
            .on('dblclick.stock', '#tablaPersonas tr.fila-persona', function () {
                setProveedor($form, {
                    id: $(this).data('id'),
                    razon: $(this).data('razon'),
                    cuit: $(this).data('cuit')
                });
                clearCompraVinculadaPesaje($form);
                $('#modalBuscarPersona').modal('hide');
                scheduleDraft($form);
            })
            .on('keydown.stock', '#filtroPersona', function (e) {
                var $target;

                if (e.key === 'Enter') {
                    e.preventDefault();
                    $target = $('#tablaPersonas tr.fila-persona.is-selected').first();
                    if (!$target.length) $target = $('#tablaPersonas tr.fila-persona:first');
                } else {
                    var digit = altDigitFromEvent(e);
                    if (digit == null) return;
                    e.preventDefault();
                    armarSupresionCaracterAlt();
                    $target = $('#tablaPersonas tr.fila-persona').eq(digit - 1);
                }

                if (!$target.length) return;
                setProveedor($form, {
                    id: $target.data('id'),
                    razon: $target.data('razon'),
                    cuit: $target.data('cuit')
                });
                clearCompraVinculadaPesaje($form);
                $('#modalBuscarPersona').modal('hide');
                scheduleDraft($form);
            });

        $(document).on('keydown.stock', function (e) {
            var tag = e.target && e.target.tagName ? e.target.tagName.toLowerCase() : '';
            var key = String(e.key || '').toLowerCase();
            // Dentro del panel de corregir una linea los atajos de la pantalla (ej. * de la balanza) no aplican: se escribe un numero.
            if ($(e.target).closest('.linea-editor').length) return;

            if (e.key === 'F10' && tag !== 'textarea') {
                e.preventDefault();
                loadProductsModal($form, '');
                $(state.config.modalProductoSelector).modal('show');
                return;
            }

            if (state.config.esPesaje && !esSoloProductos($form) && e.key === 'F9' && tag !== 'textarea') {
                e.preventDefault();
                abrirProveedorModal($form);
                return;
            }

            if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat && key === 'enter') {
                // Antes: $(e.target).closest('.modal') -- solo protegia si el evento se originaba
                // DENTRO de un modal. No cubria el caso real (el foco quedo en un input de esta
                // pantalla, fuera de cualquier modal, con el modal igual abierto encima) -- mismo
                // bug que se encontro y corrigio en POS/Movimientos/Elaborados/Compras el mismo dia.
                if ($(".modal.show").length) return;
                if (window.Swal && typeof window.Swal.isVisible === 'function' && window.Swal.isVisible()) return;

                var $primaryAction = getPrimaryActionButton($form);
                if (!$primaryAction.length || $primaryAction.prop('disabled')) return;

                e.preventDefault();
                $primaryAction.trigger('click');
                return;
            }

            if (e.key === '*' && tag !== 'textarea') {
                e.preventDefault();
                // 2026-11-13: la tecla * activa o desactiva la balanza y el foco va SIEMPRE a Cantidad (activar lo hace al terminar de verificar).
                if ($form.find('#chkBalanzaLinea').is(':checked')) {
                    desactivarBalanzaManual($form);
                    enfocarCantidad($form);
                } else {
                    activarBalanzaManual($form);
                }
            }
        });
    }

    // Arma la instancia de borrador en servidor (ver borrador-generico.js) a partir del config que
    // inyecta la vista. null si esta deshabilitado (SQL Server / feature apagado): ahi
    // scheduleDraft/capturarRespaldo siguen con localStorage/CapturaRespaldo de siempre.
    function crearBorradorGenerico($form, cfgBorrador) {
        if (!cfgBorrador || cfgBorrador.habilitado !== true) return null;

        return window.BorradorGenerico.crear({
            modulo: cfgBorrador.modulo,
            habilitado: true,
            latidoSegundos: cfgBorrador.latidoSegundos,
            urls: cfgBorrador.urls,
            obtenerIdSucursal: function () { return parseInt($form.find('#IdSucursal').val(), 10) || cfgBorrador.idSucursal || 0; },
            obtenerIdRegistro: function () { return cfgBorrador.idRegistro || null; },
            obtenerIdOperador: function () { return cfgBorrador.idOperador || 0; },
            obtenerNombreOperador: function () { return cfgBorrador.nombreOperador || ''; },
            obtenerSnapshot: function () { return buildDraft($form); },
            hayCambios: function () { return getState($form).vigia.hayCambios(); },
            obtenerContenido: function () { return getState($form).vigia.contenido(); },
            // Borrador de un movimiento ya guardado: se carga sobre ese movimiento.
            urlRegistro: function (id) { return getState($form).config.urls.editar + '?id=' + id; },
            obtenerCantLineas: function () { return (getState($form).lineas || []).filter(function (l) { return !!l; }).length; },
            obtenerResumen: function () {
                var state = getState($form);
                var proveedor = ($form.find('#razonSocial').val() || '').trim();
                var lineas = (state.lineas || []).filter(function (l) { return !!l; }).length;
                var partes = [];
                if (proveedor) partes.push(proveedor);
                partes.push(lineas + (lineas === 1 ? ' línea' : ' líneas'));
                return partes.join(' — ');
            },
            hayFormularioCargado: function () { return (getState($form).lineas || []).some(function (l) { return !!l; }); },
            finalizando: function () { return false; },
            aplicarPayload: function (payload) { applyDraft($form, payload); },
            renderizarLineas: function (payload) {
                var lineas = (payload && payload.lineas) || [];
                return lineas.filter(function (l) { return !!l; }).map(function (l) {
                    return { codigo: l.codigo, producto: l.producto, cantidad: formatNumber(l.cantKgs) + ' kg' };
                });
            }
        });
    }

    // ---- Aviso de "ya abierto en otra pestaña" (documento-abierto.js, ver docs/DECISIONS.md 2026-11-12 g) ----
    // Paquete de trabajo = {draft, clientId}: lo que viaja de una pestaña a otra al "traer" un Nuevo o una modificacion.
    function obtenerPaquete($form) {
        var state = getState($form);
        var conServidor = state.borradorGenerico && state.borradorGenerico.estaHabilitado();
        return { draft: buildDraft($form), clientId: conServidor ? state.borradorGenerico.getClientId() : null };
    }

    // Aplica un paquete recibido: toma el clientId del borrador en servidor (asi las dos pestañas no generan dos borradores) y carga el
    // formulario. applyDraft vuelve a programar el guardado del borrador con el clientId adoptado.
    function aplicarPaquete($form, paquete) {
        var state = getState($form);
        if (!paquete || !paquete.draft) throw new Error('El paquete de trabajo no trae borrador.');
        if (paquete.clientId && state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
            state.borradorGenerico.adoptarClientId(paquete.clientId);
        }
        applyDraft($form, paquete.draft);
        hideDraftBanner($form);
    }

    // Esta pestaña entrego su trabajo a otra: se frena todo lo que guarda y se deja salir sin el aviso del navegador.
    function alCederTrabajo($form) {
        var state = getState($form);
        window.clearTimeout(state.draftTimer);
        if (state.borradorGenerico) {
            state.borradorGenerico.soltar();   // sin avisar al servidor: la otra pestaña retomo el mismo borrador
        } else {
            // Con borrador local la otra pestaña ya lo guardo en SU clave: el de esta quedaria como un borrador viejo que ofrecer.
            try { window.localStorage.removeItem(getDraftKey($form)); } catch (err) { console.warn('No se pudo limpiar el borrador local al ceder el trabajo', err); }
        }
        var api = $form.data('editPageGuardApi');
        if (api && typeof api.allowNavigation === 'function') api.allowNavigation();
        if (typeof window.desactivarProteccionSalida === 'function') window.desactivarProteccionSalida();
        else window.__protegerSalida = false;
    }

    // La accion (Ingreso, Egreso, Cierre...) separa los Nuevo: uno de «Egreso Stock» no avisa por otro de «Cierre Stock».
    function grupoDeAccion($form) {
        return String(getState($form).config.tipoCompra || '').toLowerCase();
    }

    function crearDocumentoAbierto($form, config) {
        var cfgDoc = config.documentoAbierto;
        if (!cfgDoc || !window.DocumentoAbierto) return null;
        return window.DocumentoAbierto.crear({
            modulo: 'STOCK',
            idUsuario: cfgDoc.idUsuario,
            grupo: grupoDeAccion($form),
            etiquetaGrupo: function () { return getState($form).config.tipoCompra || ''; },
            urls: cfgDoc.urls,
            // «Otro nuevo»: la accion se puede cambiar en pantalla sin tocar la URL, asi que se arma con la accion de ahora (no la del servidor).
            urlNuevo: function () {
                var base = (cfgDoc.urls && cfgDoc.urls.nuevo) || '';
                var tipo = getState($form).config.tipoCompra || '';
                if (!base || !tipo) return base;
                try {
                    var url = new URL(base, window.location.origin);
                    url.searchParams.set('tipoCompra', tipo);
                    return url.pathname + url.search + url.hash;
                } catch (err) {
                    console.warn('No se pudo armar la URL de «Otro stock nuevo» con la accion actual', err);
                    return base;
                }
            },
            textos: { singular: 'movimiento de stock', plural: 'movimientos de stock', rotuloGrupo: 'con la acción «{grupo}»' },
            resumen: function () {
                var lineas = (getState($form).lineas || []).filter(function (l) { return !!l; });
                // Vista previa para el cartel de "ya abierto" (documento-abierto.js): primeros productos con su cantidad.
                var previa = window.DocumentoAbierto.vistaPrevia(lineas, function (l) {
                    return (l.producto || l.codigo || '?') + ' ' + window.DocumentoAbierto.formatoKg(l.cantKgs) + ' kg';
                });
                return {
                    cantLineas: lineas.length,
                    etiqueta: $.trim($form.find('#IdSucursal option:selected').text() || ''),
                    vistaPrevia: previa.vistaPrevia,
                    masItems: previa.masItems
                };
            },
            obtenerPaquete: function () { return obtenerPaquete($form); },
            aplicarPaquete: function (paquete) { aplicarPaquete($form, paquete); },
            alCeder: function () { alCederTrabajo($form); }
        });
    }

    window.StockUI = window.StockUI || {
        // Borrador de un movimiento guardado que se eligio en «Stock sin guardar» (ver borrador-generico.js): iniciar al terminar de armar
        // la pantalla, recuperar al habilitarse la edicion.
        iniciarBorradorPedido: function (formSelector) {
            var $form = $(formSelector || '#formStock');
            var state = $form.length ? getState($form) : null;
            if (state && state.borradorGenerico) state.borradorGenerico.iniciarPedido($form.find('#btnHabilitarEdicionStock').get(0));
        },
        recuperarBorradorPedido: function ($form) {
            var state = getState($form);
            // Diferido: edit-readonly.js marca el formulario como limpio al terminar de habilitarlo, y lo recuperado es trabajo sin guardar.
            if (state && state.borradorGenerico) window.setTimeout(state.borradorGenerico.recuperarPedido, 0);
        },

        // "Modificar" de una compra ya guardada: antes de pasar a edicion se chequea que otra pestaña no la este modificando.
        // `habilitar` es la funcion de edit-readonly.js que pasa a edicion; si no se llama, queda en solo lectura.
        antesDeModificar: function ($form, habilitar) {
            var state = getState($form);
            var idCompra = parseInt($form.find('#IdCompra').val(), 10) || 0;
            if (state && state.vigia) state.vigia.fotografiar();
            if (!state || !state.documento || idCompra <= 0) {
                habilitar();
                return;
            }
            state.documento.tomarEdicion(idCompra).then(function (puede) {
                if (puede) habilitar();
            });
        },

        init: function (config) {
            var $form = $(config && config.formSelector ? config.formSelector : '#formStock');
            if (!$form.length) return;

            var state = buildState(config || {});
            state.lineas = $.isArray(config.initialLines) ? $.map(config.initialLines, function (linea) { return normalizeLinea(linea); }) : [];
            state.borradorGenerico = crearBorradorGenerico($form, config.borradorGenerico);
            state.vigia = state.borradorGenerico ? crearVigiaCambios($form) : null;
            // Sin borrador en servidor la copia es la de esta PC: se registra para poder verificarla si se corta la conexion.
            state.copiaLocal = state.borradorGenerico || !window.BorradorGenerico ? null : window.BorradorGenerico.crearCopiaLocal({
                modulo: 'STOCK',
                cantLineas: function () { return (state.lineas || []).filter(function (l) { return !!l; }).length; },
                ultimo: function () { var l = (state.lineas || []).filter(function (x) { return !!x; }).pop(); return l ? (l.producto || '') : ''; },
                registroGuardado: function () { return (parseInt($form.find('#IdCompra').val(), 10) || 0) > 0; }
            });
            setState($form, state);
            state.redibujarLineas = function () { renderLineas($form); }; // control-stock.js, al habilitar u ocultar la diferencia
            // Taras de balanza (app/tara-carga.js): aviso, advertencia antes de agregar y tara de cada linea pesada.
            state.tara = window.CarnisysTaraCarga
                ? window.CarnisysTaraCarga.create({ campo: '#txtCantKgs', carga: 'de la carga', onConfirmar: function () { addLinea($form); } })
                : null;
            renderLineas($form);
            bindEvents($form);
            syncTipoCompraUi($form);
            syncProveedorIndefinido($form);

            renderBalanzaStatus($form, null);
            syncBalanzaStatusVisibility($form);
            verificarBalanzaInicial($form);
            syncCantidadReadonly($form);
            autoResizeObservaciones($form);
            actualizarEstadoAjustePesaje($form, $.trim($('#stockEstadoAjusteTexto').text() || ''));
            syncPrimaryAction($form);

            if (state.vigia) state.vigia.fotografiar();
            if (state.borradorGenerico) {
                state.borradorGenerico.actualizarBadgeInicial();
            }

            // Un Nuevo (sin id) se registra y avisa si hay otro de la misma accion abierto en otra pestaña (traer / cargar aparte /
            // volver). El cartel de "restaurar borrador local" espera a esa respuesta: primero se adopta el borrador que dejo una pestaña
            // ya cerrada. La edicion de una compra guardada se chequea al tocar "Modificar" (antesDeModificar).
            state.documento = crearDocumentoAbierto($form, config);
            var esNuevo = (parseInt($form.find('#IdCompra').val(), 10) || 0) <= 0;
            var anuncio = (state.documento && esNuevo) ? state.documento.anunciarNuevo() : Promise.resolve({ accion: 'seguir' });
            anuncio.then(function (resultado) {
                if (resultado.accion === 'listado' || resultado.accion === 'traido') return;
                if (state.borradorGenerico) return;
                if (state.documento && esNuevo) state.documento.adoptarBorradorHuerfano($form.find('#DraftKey').val());
                if (readDraft($form)) showDraftBanner($form);
            });

            $form.find('#txtCodigoProducto').focus();
        }
    };

    window.StockUI.syncPrimaryAction = syncPrimaryAction;
    window.StockUI.autoResizeObservaciones = autoResizeObservaciones;
})(window, window.jQuery);
