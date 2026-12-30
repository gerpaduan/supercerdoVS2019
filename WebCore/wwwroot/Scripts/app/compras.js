(function (window, $) {
    'use strict';

    if (!window || !$) return;

    function toNumber(value) {
        if (value === null || value === undefined || value === '') return 0;
        var text = String(value).replace(/\s/g, '');
        if (text.indexOf(',') >= 0 && text.indexOf('.') >= 0) {
            text = text.replace(/\./g, '').replace(',', '.');
        } else if (text.indexOf(',') >= 0) {
            text = text.replace(',', '.');
        }
        var num = parseFloat(text);
        return isNaN(num) ? 0 : num;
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
    // proyecto, mismo criterio que form-hotkeys.js/persona-buscar.js).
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

    function formatNumber(value) {
        return toNumber(value).toFixed(2);
    }

    // Formato argentino SOLO PARA MOSTRAR: punto de miles y coma decimal (1.234,50). Se arma a mano y no con
    // toLocaleString('es-AR') para no depender del motor ni de los idiomas instalados (probado en Chrome: es-AR
    // agrupa, pero es-ES no agrupa los miles de 4 cifras: "1234,50").
    // No usar en los campos que se editan ni en valores que despues se leen con toNumber/parseInputNumber
    // (esos usan formatNumber, que deja "1234.50": con "1.234" toNumber leeria 1,234).
    function formatNumberAr(value) {
        var fijo = Math.abs(toNumber(value)).toFixed(2); // "1234.50"
        var partes = fijo.split('.');
        var enteros = partes[0].replace(/\B(?=(\d{3})+(?!\d))/g, '.');
        // El signo solo si el numero no se redondea a cero (evita "-0,00").
        var negativo = toNumber(value) < 0 && fijo !== '0.00';
        return (negativo ? '-' : '') + enteros + ',' + partes[1];
    }

    function formatDecimalForPost(value) {
        return String(toNumber(value)).replace('.', ',');
    }

    function parseInputNumber($input) {
        var raw = $.trim(($input && $input.length ? $input.val() : '') || '');
        if (raw === '') return { empty: true, valid: false, value: 0 };

        var normalized = raw.replace(/\s/g, '');
        if (normalized.indexOf(',') >= 0 && normalized.indexOf('.') >= 0) {
            normalized = normalized.replace(/\./g, '').replace(',', '.');
        } else if (normalized.indexOf(',') >= 0) {
            normalized = normalized.replace(',', '.');
        }

        var value = parseFloat(normalized);
        return {
            empty: false,
            valid: !isNaN(value),
            value: isNaN(value) ? 0 : value
        };
    }

    function buildState(config) {
        return {
            config: config || {},
            lineas: [],
            // Orden de la tabla de lineas: arranca en el orden de carga (# ascendente, tambien en celular); el usuario lo invierte
            // con el encabezado "#" o el selector del celular. Ver valorOrdenLineaCompra y docs/DECISIONS.md (2026-12-30).
            sortKey: 'orden',
            sortDirection: 'asc',
            // Editor de una linea ya cargada (precio y cantidad, ver "Corregir una linea" mas abajo): null = cerrado, o
            // { index, fase: 'editar'|'sugerir', cant, precio, error, nuevaCant, nuevoPrecio, iguales, marcados, enfocar }.
            editor: null,
            // Indices (reales) de las lineas recien cambiadas: renderLineas les pone .compra-fila-cambiada una vez y lo limpia.
            filasCambiadas: null,
            // Indices (reales) de las lineas recien agregadas (alta manual o por escaner): renderLineas les pone .compra-fila-nueva
            // (pulso verde + franja, ver compras-editar.css) una vez y lo limpia. Mismo criterio que Elaborados/Movimientos (2026-12-03).
            filasNuevas: null,
            // Lectura en voz alta de las lineas (lectura-voz.js); la crea initLecturaVoz.
            lecturaVoz: null,
            saving: false,
            personaTimer: null,
            productoTimer: null,
            draftTimer: null,
            loadingPersonaModal: false,
            // Borrador en servidor (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/
            // Embutidos"): instancia de BorradorGenerico.crear() cuando esta habilitado (Postgres), o
            // null cuando no (SQL Server / feature apagado) -- ahi se sigue con localStorage/
            // CapturaRespaldo de siempre, sin cambios.
            borradorGenerico: null,
            // Si hay algo para resguardar (vigilarCambios, borrador-generico.js); null sin borrador en servidor.
            vigia: null
        };
    }

    function getState($form) {
        return $form.data('__comprasState');
    }

    function setState($form, state) {
        $form.data('__comprasState', state);
    }

    function tipoActual($form) {
        return String($form.find('#TipoCompra').val() || '');
    }

    function esMediaRes($form) {
        return tipoActual($form).toLowerCase() === 'media res';
    }

    function permiteMediaRes($form) {
        var state = getState($form);
        return !!(state && state.config && state.config.permiteMediaRes);
    }

    function setProveedor($form, persona) {
        $form.find('#idPersona').val(persona && persona.id ? persona.id : 0);
        $form.find('#razonSocial').val(persona && persona.razon ? persona.razon : '');
        $form.find('#lblProveedorCuit').text(persona && persona.cuit ? ('CUIT: ' + persona.cuit) : 'Sin proveedor seleccionado');
    }

    var nativeAlert = window.alert ? window.alert.bind(window) : function () { };

    function focusField($field) {
        if (!$field || !$field.length) return;

        window.setTimeout(function () {
            $field.trigger('focus');
            if (typeof $field.select === 'function') {
                $field.select();
            }
        }, 0);
    }

    function showValidationMessage(message, $field) {
        if (window.Swal) {
            Swal.fire({
                icon: 'warning',
                title: 'Validacion',
                text: message || 'Revise los datos ingresados.'
            }).then(function () {
                focusField($field);
            });
            return;
        }

        nativeAlert(message || 'Revise los datos ingresados.');
        focusField($field);
    }

    function resolveValidationField(message) {
        var text = String(message || '').toLowerCase();
        var $form = $('#formCompra');
        if (!$form.length) return $();

        if (text.indexOf('producto') >= 0 && text.indexOf('val') >= 0) {
            return $form.find('#txtCodigoProducto');
        }
        if (text.indexOf('cantidad mayor a cero') >= 0) {
            return $form.find('#txtCantKgs');
        }
        if (text.indexOf('kilos mayores a cero') >= 0) {
            return $form.find('#txtKgMedia');
        }
        if (text.indexOf('margen no puede ser negativo') >= 0) {
            return $form.find('#txtMargen');
        }
        if (text.indexOf('precio mayor a cero') >= 0) {
            var $activo = $(document.activeElement);
            if ($activo.is('#txtPrecioMedia, #txtKgMedia, #btnAgregarLineaMediaRes')) {
                return $form.find('#txtPrecioMedia');
            }
            return $form.find('#txtPrecioKg');
        }

        return $();
    }

    function alert(message) {
        nativeAlert(message);
        focusField(resolveValidationField(message));
    }

    function getDescRecargoValue($form) {
        if (!$form.find('#chkAplicarDescRecargo').is(':checked')) return 0;
        return toNumber($form.find('#txtDescRecargo').val());
    }

    function getIvaValue($form) {
        if (!$form.find('#chkAplicarIva').is(':checked')) return 0;
        return toNumber($form.find('#txtIvaCompra').val());
    }

    // #txtPrecioKg usa MoneyInputMask y muestra "1.234,50": se lee el valor "crudo" (sin puntos de
    // miles), porque toNumber("1.234") interpretaria ese punto como decimal (1,234 en vez de 1234).
    function getPrecioKgRaw($form) {
        var $input = $form.find('#txtPrecioKg');
        if (!$input.length) return '';
        return window.MoneyInputMask ? window.MoneyInputMask.getRawValue($input) : ($input.val() || '');
    }

    // Todo cambio programatico del precio dispara 'input': el mask resincroniza su estado interno
    // (si no, la proxima tecla se sumaria al valor viejo) y se recalculan subtotal/margen.
    function setPrecioKg($form, value) {
        $form.find('#txtPrecioKg').val(value).trigger('input');
    }

    function getBasePrice($form) {
        return toNumber(getPrecioKgRaw($form));
    }

    function getCurrentProductPrice($form) {
        return toNumber($form.find('#txtPrecioActualProducto').val());
    }

    function setCurrentProductPrice($form, price) {
        var formatted = toNumber(price) > 0 ? formatNumber(price) : '';
        $form.find('#txtPrecioActualProducto').val(formatted); // oculto: se lee con toNumber, queda "1234.50"
        $form.find('#lblPrecioActualProducto').text(toNumber(price) > 0 ? formatNumberAr(price) : '-'); // solo pantalla
    }

    function updatePrecioVentaWarning($form) {
        var showWarning = false;
        var enabled = $form.find('#chkAplicarPrecioVentaMargen').is(':checked');
        var currentPrice = getCurrentProductPrice($form);
        var precioVenta = parseInputNumber($form.find('#txtPrecioVenta'));

        if (enabled && currentPrice > 0 && precioVenta.valid && precioVenta.value > 0 && precioVenta.value < currentPrice) {
            showWarning = true;
        }

        $form.find('#lblAdvertenciaPrecioVenta').toggle(showWarning);
    }

    function getAdjustedUnitPrice($form) {
        var price = getBasePrice($form);
        var descRecargo = getDescRecargoValue($form);
        var iva = getIvaValue($form);

        if ($form.find('#chkAplicarDescRecargo').is(':checked')) {
            price = price * (1 + (descRecargo / 100));
        }

        if ($form.find('#chkAplicarIva').is(':checked')) {
            price = price * (1 + (iva / 100));
        }

        return price;
    }

    function getCurrentSubtotal($form) {
        return toNumber($form.find('#txtCantKgs').val()) * getAdjustedUnitPrice($form);
    }

    function resolvePrecioVentaUpdate($form) {
        var enabled = $form.find('#chkAplicarPrecioVentaMargen').is(':checked');
        var byMargin = $form.find('#optMargen').is(':checked');
        var precioVenta = parseInputNumber($form.find('#txtPrecioVenta'));
        var margen = parseInputNumber($form.find('#txtMargen'));
        var actualizar = false;

        if (enabled) {
            if (byMargin) {
                actualizar = margen.valid && margen.value > 0 && precioVenta.valid && precioVenta.value > 0;
            } else {
                actualizar = precioVenta.valid && precioVenta.value > 0;
            }
        }

        return {
            precioVenta: precioVenta.valid ? precioVenta.value : 0,
            actualizar: actualizar
        };
    }

    function isContinuousProductMode($form) {
        return $form.find('#chkCargaContinuaProducto').is(':checked');
    }

    function isContinuousMediaMode($form) {
        return $form.find('#chkCargaContinuaMedia').is(':checked');
    }

    function esAccionVisible($button) {
        return !!($button && $button.length && !$button.prop('disabled') && !$button.hasClass('d-none'));
    }

    function getPrimaryActionButton($form) {
        var $modify = $form.find('#btnHabilitarEdicionCompra');
        var $save = $form.find('#btnGuardarCompra');

        if (esAccionVisible($modify)) return $modify;
        if (esAccionVisible($save)) return $save;
        return $();
    }

    function syncPrimaryAction($form) {
        if (!$form || !$form.length) return;

        var esEdicion = !!$.trim($form.find('#IdCompra').val() || '');
        if (!esEdicion) return;

        var $modify = $form.find('#btnHabilitarEdicionCompra');
        var $save = $form.find('#btnGuardarCompra');
        if (!$modify.length || !$save.length) return;

        var readOnly = $form.hasClass('edit-readonly-active');

        if (readOnly) {
            // El bloque "Agregar producto/media" se esconde en modo ver (franja, ver compras-editar.css): si un campo suyo tenia el foco
            // (el Codigo, que se enfoca al cargar) se lo suelta para que no quede el cursor en un campo que ya no se ve. Tambien se cierra
            // el panel de correccion de una linea.
            var activo = document.activeElement;
            if (activo && $form[0].contains(activo) && $(activo).closest('.compra-linea-panel').length) {
                activo.blur();
            }
            var estadoVer = getState($form);
            if (estadoVer && estadoVer.editor) {
                estadoVer.editor = null;
                renderLineas($form);
            }

            $modify
                .html('<i class="fas fa-edit mr-1"></i> Modificar')
                .toggleClass('d-none', false)
                .attr('title', 'Modificar (Alt+Enter)');

            $save
                .toggleClass('d-none', true)
                .attr('title', 'Guardar compra (Alt+Enter)');
            return;
        }

        $modify.toggleClass('d-none', true);
        $save
            .toggleClass('d-none', false)
            .attr('title', 'Guardar compra (Alt+Enter)');
    }

    function setCantMedias($form, value) {
        var text = value === null || value === undefined ? '' : String(value);
        $form.find('#CantMedias').val(text);
        $form.find('.js-cant-medias-visible').val(text);
    }

    function getCantMedias($form) {
        return $.trim($form.find('#CantMedias').val() || '');
    }

    function syncContinuousProductState($form) {
        var enabled = isContinuousProductMode($form);
        var productName = $.trim($form.find('#txtProductoNombre').val() || '');
        var priceText = $.trim(getPrecioKgRaw($form));

        $form.find('#panelCargaContinuaProducto').toggle(enabled);
        $form.find('#lblProductoContinuo').text(productName || '-');
        $form.find('#lblPrecioContinuo').text(priceText && toNumber(priceText) > 0 ? formatNumberAr(priceText) : '-');
    }

    function syncContinuousMediaState($form) {
        var enabled = isContinuousMediaMode($form);
        var priceText = $.trim($form.find('#txtPrecioMedia').val() || '');

        $form.find('#panelCargaContinuaMedia').toggle(enabled);
        $form.find('#lblPrecioMediaContinuo').text(priceText ? formatNumberAr(priceText) : '-');
    }

    function updateSubtotalPreview($form) {
        // Solo lectura (readonly): nadie lo vuelve a leer, se muestra en formato argentino.
        $form.find('#txtSubtotalLinea').val(formatNumberAr(getCurrentSubtotal($form)));
    }

    function syncPrecioVentaMargen($form, source) {
        var enabled = $form.find('#chkAplicarPrecioVentaMargen').is(':checked');
        var $panel = $form.find('#panelPrecioVentaMargen');
        var byMargin = $form.find('#optMargen').is(':checked');
        var adjustedPrice = getAdjustedUnitPrice($form);

        $panel.toggle(enabled);
        $form.find('#txtMargen').prop('readonly', !enabled || !byMargin);
        $form.find('#txtPrecioVenta').prop('readonly', !enabled || byMargin);

        if (!enabled) {
            $form.find('#txtMargen').val('');
            $form.find('#txtPrecioVenta').val('');
            updatePrecioVentaWarning($form);
            return;
        }

        if (adjustedPrice <= 0) {
            if (byMargin) {
                $form.find('#txtPrecioVenta').val('');
            } else {
                $form.find('#txtMargen').val('');
            }
            updatePrecioVentaWarning($form);
            return;
        }

        if (byMargin) {
            var margen = parseInputNumber($form.find('#txtMargen'));
            var nuevoPrecioVenta = margen.valid ? adjustedPrice * (1 + (margen.value / 100)) : NaN;
            if (margen.valid && margen.value > 0 && isFinite(nuevoPrecioVenta) && nuevoPrecioVenta > 0) {
                $form.find('#txtPrecioVenta').val(formatNumber(nuevoPrecioVenta));
            } else {
                $form.find('#txtPrecioVenta').val('');
            }
        } else {
            var precioVenta = parseInputNumber($form.find('#txtPrecioVenta'));
            var margenCalculado = precioVenta.valid ? (((precioVenta.value / adjustedPrice) - 1) * 100) : NaN;
            if (precioVenta.valid && precioVenta.value > 0 && isFinite(margenCalculado)) {
                $form.find('#txtMargen').val(formatNumber(margenCalculado));
            } else {
                $form.find('#txtMargen').val('');
            }
        }

        updatePrecioVentaWarning($form);
    }

    function syncPriceHelpers($form, source) {
        $form.find('#panelDescRecargo').toggle($form.find('#chkAplicarDescRecargo').is(':checked'));
        $form.find('#panelIva').toggle($form.find('#chkAplicarIva').is(':checked'));
        updateSubtotalPreview($form);
        syncPrecioVentaMargen($form, source);
        syncContinuousProductState($form);
        updateResumenAjustes($form);
    }

    function clearProductoInputs($form, preserveCode) {
        var codigo = preserveCode ? ($form.find('#txtCodigoProducto').val() || '') : '';
        $form.find('#txtProductoId').val('');
        $form.find('#txtPrecioActualProducto').val('');
        $form.find('#txtCodigoProducto').val(codigo);
        $form.find('#txtProductoNombre').val('');
        $form.find('#lblPrecioActualProducto').text('-');
        $form.find('#txtCantKgs').val('');
        setPrecioKg($form, '');
        $form.find('#txtSubtotalLinea').val('');
        $form.find('#txtPrecioVenta').val('');
        syncPriceHelpers($form, 'reset');
    }

    function clearProductoCantidadOnly($form) {
        $form.find('#txtCantKgs').val('');
        $form.find('#txtSubtotalLinea').val('');
        syncPriceHelpers($form, 'change');
    }

    function clearMediaResInputs($form) {
        $form.find('#txtNroTropa').val('');
        $form.find('#txtKgMedia').val('');
        $form.find('#txtPrecioMedia').val('');
        syncContinuousMediaState($form);
    }

    function clearMediaResCantidadOnly($form) {
        $form.find('#txtKgMedia').val('');
    }

    function setProductoActual($form, producto) {
        $form.find('#txtProductoId').val(producto && producto.id ? producto.id : '');
        $form.find('#txtCodigoProducto').val(producto && producto.codigo ? producto.codigo : '');
        $form.find('#txtProductoNombre').val(producto && producto.nombre ? producto.nombre : '');
        setCurrentProductPrice($form, producto && producto.precio !== undefined && producto.precio !== null ? producto.precio : 0);
        setPrecioKg($form, '');
        syncPriceHelpers($form, 'producto');
    }

    function recalculate($form) {
        var state = getState($form);
        var totalKg = 0;
        var totalImporte = 0;

        $.each(state.lineas, function (_, linea) {
            if (linea.tipoLinea === 'MediaRes') {
                totalKg += toNumber(linea.kgMedia);
                totalImporte += toNumber(linea.kgMedia) * toNumber(linea.precioMedia);
            } else {
                totalKg += toNumber(linea.cantKgs);
                totalImporte += toNumber(linea.totalLinea || (linea.cantKgs * linea.precioKg));
            }
        });

        $form.find('#totalItems').text(state.lineas.length);
        $form.find('#totalKg').text(formatNumberAr(totalKg));
        $form.find('#totalImporte').text(formatNumberAr(totalImporte));

        if (permiteMediaRes($form) && esMediaRes($form)) {
            $form.find('#KgsMedias').val(formatNumber(totalKg));
        } else {
            $form.find('#KgsMedias').val('0');
        }
    }

    // Valor por el que se ordena una linea segun la columna elegida (state.sortKey). "orden" = posicion de carga (la columna #).
    // Las medias reses no tienen codigo ni nombre propio: se ordenan como "Media" y con codigo vacio.
    function valorOrdenLineaCompra(linea, indice, clave) {
        var esMedia = linea.tipoLinea === 'MediaRes';
        switch (clave) {
            case 'detalle': return esMedia ? 'media' : String(linea.corteNombre || '').toLowerCase();
            case 'codigo': return esMedia ? '' : String(linea.codigo || '');
            case 'cantidad': return toNumber(esMedia ? linea.kgMedia : linea.cantKgs);
            case 'orden':
            default: return indice;
        }
    }

    // Indices REALES de state.lineas en el orden en que se muestran. No se reordena state.lineas: el indice real es el que usan
    // el tacho (data-index), el numero de la columna # y los hidden Lineas[i] (el orden guardado es siempre el de carga).
    function indicesLineasOrdenadas(state) {
        var factor = state.sortDirection === 'desc' ? -1 : 1;
        return state.lineas
            .map(function (linea, indice) { return indice; })
            .sort(function (a, b) {
                var resultado = window.OrdenTabla.comparar(
                    valorOrdenLineaCompra(state.lineas[a], a, state.sortKey),
                    valorOrdenLineaCompra(state.lineas[b], b, state.sortKey));
                return (resultado === 0 ? a - b : resultado) * factor;
            });
    }

    function renderLineas($form) {
        var state = getState($form);
        var $tbody = $form.find('#tablaLineasCompra tbody');
        var html = '';
        var indicesOrdenados = indicesLineasOrdenadas(state);

        // Flecha del encabezado (escritorio) y selector del celular: este solo ofrece "ultimos/primeros primero" por #.
        window.OrdenTabla.sincronizarEncabezados($form.find('#tablaLineasCompra thead [data-sort-key]'), state);
        $form.find('#ordenLineasCompra').val(state.sortKey === 'orden' ? state.sortDirection : '');

        // El editor apunta a un indice real: si la linea ya no existe (se vaciaron las lineas, se cambio el tipo de compra,
        // se recupero un borrador), se cierra en vez de editar otra linea.
        if (state.editor && !state.lineas[state.editor.index]) {
            state.editor = null;
        }

        if (!state.lineas.length) {
            if (state.lecturaVoz) state.lecturaVoz.terminar();
            $tbody.html('<tr class="js-empty-row"><td colspan="8" class="text-center text-muted">Todavía no hay líneas cargadas.</td></tr>');
            recalculate($form);
            return;
        }

        // Cada fila sirve para las dos vistas (tabla-cards-lista-edicion, ver tabla-cards.css):
        // - desktop: 8 columnas (#, detalle, cantidad, precio, TOTAL, p. venta, margen, quitar); P. venta y Margen van
        //   despues del total y con la marca .compra-col-venta porque no forman parte de la compra (actualizan el
        //   precio de venta). Las celdas .cc-solo-card no se ven. El orden en el DOM no importa en celular: la
        //   tarjeta ubica cada celda por su clase (.cc-l-*), no por posicion.
        // - celular: renglon de arriba "N · producto" (.cc-l-prod) y total (.cc-l-kg); abajo codigo/tropa con
        //   cantidad × precio (.cc-l-cod); si la linea tiene ajustes, un tercer renglon con ellos (.cc-l-extra);
        //   quitar a la derecha (.cc-l-acc).
        //   Las columnas sueltas (#, cantidad, precio, p. venta, margen) se ocultan con .cc-vacio / .cc-solo-tabla.
        // Acciones de la linea: lapiz (corregir precio y cantidad, ver "Corregir una linea") y tacho (quitar).
        // El lapiz se oculta por CSS cuando la compra esta en modo "ver" (form.edit-readonly-active).
        var botonQuitar = function (index) {
            return '<td class="text-right cc-l-acc compra-col-acciones">'
                + '<button type="button" class="btn btn-sm btn-outline-primary compra-editar-linea" data-action="edit-line" data-index="' + index + '" title="Corregir precio o cantidad" aria-label="Corregir precio o cantidad"><i class="fas fa-pen"></i></button>'
                + '<button type="button" class="btn btn-sm btn-outline-danger" data-action="remove-line" data-index="' + index + '" title="Quitar línea" aria-label="Quitar línea"><i class="fas fa-trash"></i></button></td>';
        };
        // Apertura de la fila: marca la que se esta corrigiendo (.compra-fila-sel) y las que acaban de cambiar.
        var abrirFila = function (index) {
            var clases = [];
            if (state.editor && state.editor.index === index) clases.push('compra-fila-sel');
            if (state.filasCambiadas && state.filasCambiadas.indexOf(index) >= 0) clases.push('compra-fila-cambiada');
            if (state.filasNuevas && state.filasNuevas.indexOf(index) >= 0) clases.push('compra-fila-nueva');
            return '<tr data-index="' + index + '"' + (clases.length ? ' class="' + clases.join(' ') + '"' : '') + '>';
        };
        var numeroCard = function (numeroLinea) {
            return '<span class="cc-solo-card compra-card-numero">' + numeroLinea + ' · </span>';
        };

        for (var posicion = 0; posicion < indicesOrdenados.length; posicion++) {
            var index = indicesOrdenados[posicion];
            var linea = state.lineas[index];
            var numeroLinea = index + 1;
            if (linea.tipoLinea === 'MediaRes') {
                var totalMedia = toNumber(linea.kgMedia) * toNumber(linea.precioMedia);
                var tropa = String(linea.nroTropa || '').trim();
                html += abrirFila(index)
                    + '<td class="text-center font-weight-bold cc-vacio">' + numeroLinea + '</td>'
                    + '<td class="cc-l-prod compra-detalle-cell">' + numeroCard(numeroLinea) + '<strong>Media</strong></td>'
                    + '<td class="text-right cc-solo-tabla">' + formatNumberAr(linea.kgMedia) + '</td>'
                    + '<td class="text-right cc-solo-tabla">' + formatNumberAr(linea.precioMedia) + '</td>'
                    + '<td class="text-right cc-l-kg compra-col-total">' + formatNumberAr(totalMedia) + '</td>'
                    + '<td class="text-right cc-solo-tabla compra-col-venta compra-col-venta-inicio">-</td>'
                    + '<td class="text-right cc-solo-tabla compra-col-venta">-</td>'
                    + '<td class="cc-l-cod cc-solo-card">' + (tropa ? 'Tropa ' + escapeHtml(tropa) + ' · ' : '')
                    + formatNumberAr(linea.kgMedia) + ' × ' + formatNumberAr(linea.precioMedia) + '</td>'
                    + botonQuitar(index)
                    + '</tr>';
            } else {
                var totalCorte = toNumber(linea.totalLinea || (linea.cantKgs * linea.precioKg));
                var extras = describirAjustesLinea(linea);
                html += abrirFila(index)
                    + '<td class="text-center font-weight-bold cc-vacio">' + numeroLinea + '</td>'
                    // Detalle en UN renglon: nombre + codigo al lado (el CSS lo recorta con "..." si no entra).
                    + '<td class="cc-l-prod compra-detalle-cell">' + numeroCard(numeroLinea) + '<strong>' + escapeHtml(linea.corteNombre || '') + '</strong>'
                    + '<small class="text-muted cc-solo-tabla">Cód. ' + escapeHtml(linea.codigo || '') + '</small></td>'
                    + '<td class="text-right cc-solo-tabla">' + formatNumberAr(linea.cantKgs) + '</td>'
                    + '<td class="text-right cc-solo-tabla">' + formatNumberAr(linea.precioKg) + '</td>'
                    + '<td class="text-right cc-l-kg compra-col-total">' + formatNumberAr(totalCorte) + '</td>'
                    + '<td class="text-right cc-solo-tabla compra-col-venta compra-col-venta-inicio">' + (toNumber(linea.precioVenta) > 0 ? formatNumberAr(linea.precioVenta) : '-') + '</td>'
                    + '<td class="text-right cc-solo-tabla compra-col-venta">' + (toNumber(linea.margen) !== 0 ? formatNumberAr(linea.margen) : '-') + '</td>'
                    + '<td class="cc-l-cod cc-solo-card">Cód. ' + escapeHtml(linea.codigo || '') + ' · '
                    + formatNumberAr(linea.cantKgs) + ' × ' + formatNumberAr(linea.precioKg) + '</td>'
                    + '<td class="cc-l-extra cc-solo-card' + (extras ? '' : ' cc-vacio') + '">' + escapeHtml(extras) + '</td>'
                    + botonQuitar(index)
                    + '</tr>';
            }

            // El panel de correccion va justo debajo de la fila que se esta corrigiendo.
            if (state.editor && state.editor.index === index) {
                html += htmlEditorLinea(state, linea);
            }
        }

        $tbody.html(html);
        state.filasCambiadas = null;
        // La marca de alta se consume en este repintado: ordenar, recuperar un borrador o repintar por otro motivo no destella nada.
        var hayFilaNueva = !!(state.filasNuevas && state.filasNuevas.length);
        state.filasNuevas = null;
        // Si la fila nueva quedo fuera de pantalla (lista larga) se acerca lo justo para que se vea el destello. En celular no
        // (mismo criterio que Elaborados, 2026-11-25): con el teclado abierto la pagina saltaba, y el foco vuelve al campo de carga.
        if (hayFilaNueva && !(window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches)) {
            var filaNueva = $tbody.find('tr.compra-fila-nueva')[0];
            // setTimeout 0: deja que el foco vuelva antes al campo de carga, para que no pise este scroll.
            if (filaNueva && typeof filaNueva.scrollIntoView === 'function') {
                window.setTimeout(function () { filaNueva.scrollIntoView({ block: 'nearest' }); }, 0);
            }
        }
        if (state.editor) prepararEditorLinea($form);
        if (state.lecturaVoz) state.lecturaVoz.refrescar();
        recalculate($form);
    }

    // Parlante de la lista: lee producto y cantidad de arriba hacia abajo, en el orden que se ve, para cotejar con el remito en papel
    // (lectura-voz.js). De una media res se dicen los kilos. Solo lee: no cambia la compra.
    function initLecturaVoz($form) {
        var state = getState($form);
        var barra = $form.find('#barraLecturaCompra')[0];
        var tabla = $form.find('#tablaLineasCompra')[0];
        if (!barra || !tabla || !window.LecturaVoz) return;

        state.lecturaVoz = window.LecturaVoz.crear({
            barra: barra,
            tabla: tabla,
            obtenerItems: function () {
                return indicesLineasOrdenadas(state).map(function (indice) {
                    var linea = state.lineas[indice];
                    var esMedia = linea.tipoLinea === 'MediaRes';
                    return {
                        clave: linea,
                        indice: indice,
                        producto: esMedia ? 'Media' : linea.corteNombre,
                        cantidad: toNumber(esMedia ? linea.kgMedia : linea.cantKgs)
                    };
                });
            },
            filaDeItem: function (item) { return tabla.querySelector('tbody tr[data-index="' + item.indice + '"]'); },
            avisar: function (mensaje) { window.Swal.fire({ icon: 'info', title: 'Lectura en voz alta', text: mensaje }); }
        });

        $form.on('click.compras', '[data-action="leer-lineas"]', function () { state.lecturaVoz.iniciar(); });
    }

    // Porcentaje corto para los resumenes del celular: "21" en vez de "21,00", "-5,50" queda igual.
    function formatPorcentajeCorto(value) {
        return formatNumberAr(value).replace(/,00$/, '');
    }

    // Texto con los ajustes guardados en una linea de producto, para la tarjeta del celular
    // (ej. "Desc. -5% · IVA 21% · P.v. 180,00 · 30%"). Vacio si la linea no tiene ninguno.
    function describirAjustesLinea(linea) {
        var partes = [];
        var descRecargo = toNumber(linea.descRecargo);
        if (descRecargo !== 0) {
            partes.push((descRecargo < 0 ? 'Desc. ' : 'Rec. ') + formatPorcentajeCorto(descRecargo) + '%');
        }
        if (toNumber(linea.ivaCompra) > 0) {
            partes.push('IVA ' + formatPorcentajeCorto(linea.ivaCompra) + '%');
        }
        if (toNumber(linea.precioVenta) > 0) {
            partes.push('P.v. ' + formatNumberAr(linea.precioVenta));
        }
        if (toNumber(linea.margen) !== 0) {
            partes.push(formatPorcentajeCorto(linea.margen) + '%');
        }
        return partes.join(' · ');
    }

    // Resumen de los ajustes encendidos al lado del boton "Ajustes" del celular (#lblResumenAjustesCompra), para que
    // con el panel plegado se vea que hay uno activo. Lee los switches y campos de la linea en carga, no las lineas.
    function updateResumenAjustes($form) {
        var $resumen = $form.find('#lblResumenAjustesCompra');
        if (!$resumen.length) return;

        var partes = [];
        if ($form.find('#chkAplicarDescRecargo').is(':checked')) {
            var descRecargo = toNumber($form.find('#txtDescRecargo').val());
            partes.push(descRecargo === 0 ? 'Desc./Rec.' : (descRecargo < 0 ? 'Desc. ' : 'Rec. ') + formatPorcentajeCorto(descRecargo) + '%');
        }
        if ($form.find('#chkAplicarIva').is(':checked')) {
            partes.push('IVA ' + formatPorcentajeCorto($form.find('#txtIvaCompra').val()) + '%');
        }
        if ($form.find('#chkAplicarPrecioVentaMargen').is(':checked')) {
            partes.push('Margen');
        }

        $resumen.html($.map(partes, function (parte) {
            return '<span class="compra-ajustes-chip">' + escapeHtml(parte) + '</span>';
        }).join(''));
    }

    function rebuildHiddenInputs($form) {
        var state = getState($form);
        var $container = $form.find('#lineasHiddenContainer');
        var html = '';

        $.each(state.lineas, function (index, linea) {
            html += '<input type="hidden" name="Lineas[' + index + '].TipoLinea" value="' + escapeHtml(linea.tipoLinea) + '"/>';
            if (linea.tipoLinea === 'MediaRes') {
                html += '<input type="hidden" name="Lineas[' + index + '].NroTropa" value="' + escapeHtml(linea.nroTropa || '') + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].KgMedia" value="' + escapeHtml(formatDecimalForPost(linea.kgMedia)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].PrecioMedia" value="' + escapeHtml(formatDecimalForPost(linea.precioMedia)) + '"/>';
            } else {
                html += '<input type="hidden" name="Lineas[' + index + '].IdCorte" value="' + escapeHtml(linea.idCorte || 0) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].Codigo" value="' + escapeHtml(linea.codigo || '') + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].CorteNombre" value="' + escapeHtml(linea.corteNombre || '') + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].CantKgs" value="' + escapeHtml(formatDecimalForPost(linea.cantKgs)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].PrecioKg" value="' + escapeHtml(formatDecimalForPost(linea.precioKg)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].PrecioVenta" value="' + escapeHtml(formatDecimalForPost(linea.precioVenta)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].ActualizarPrecioVenta" value="' + (linea.actualizarPrecioVenta ? 'true' : 'false') + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].Margen" value="' + escapeHtml(formatDecimalForPost(linea.margen)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].DescRecargo" value="' + escapeHtml(formatDecimalForPost(linea.descRecargo)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].IvaCompra" value="' + escapeHtml(formatDecimalForPost(linea.ivaCompra)) + '"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].Balanza" value="false"/>';
                html += '<input type="hidden" name="Lineas[' + index + '].TotalLinea" value="' + escapeHtml(formatDecimalForPost(linea.totalLinea)) + '"/>';
            }
        });

        $container.html(html);
    }

    function readDraft($form) {
        var key = $form.find('#DraftKey').val();
        if (!key || !window.localStorage) return null;
        try {
            var raw = window.localStorage.getItem(key);
            return raw ? JSON.parse(raw) : null;
        } catch (err) {
            return null;
        }
    }

    function clearDraft($form) {
        var key = $form.find('#DraftKey').val();
        if (!key || !window.localStorage) return;
        window.localStorage.removeItem(key);
        $form.closest('.compra-page').find('#compraDraftBanner').addClass('d-none');
    }

    function buildDraft($form) {
        var state = getState($form);
        return {
            // Registro y version sobre los que se armo (ver avisarBorradorDeVersionAnterior).
            idCompra: $form.find('#IdCompra').val(),
            versionEdicion: $form.find('#VersionEdicion').val(),
            tipoCompra: $form.find('#TipoCompra').val(),
            idSucursal: $form.find('#IdSucursal').val(),
            fechaCompra: $form.find('#FechaCompra').val(),
            idProveedor: $form.find('#idPersona').val(),
            proveedorNombre: $form.find('#razonSocial').val(),
            proveedorCuit: ($form.find('#lblProveedorCuit').text() || '').replace(/^CUIT:\s*/i, ''),
            enCtaCte: $form.find('#EnCtaCte').is(':checked'),
            nroRemito: $form.find('#NroRemito').val(),
            observaciones: $form.find('#Observaciones').val(),
            cantMedias: getCantMedias($form),
            lineas: state.lineas
        };
    }

    function saveDraft($form) {
        var state = getState($form);
        var key = $form.find('#DraftKey').val();
        if (!key || !window.localStorage || state.saving) return;
        if (state.copiaLocal && state.copiaLocal.conservarAnterior(key)) return;
        try {
            var texto = JSON.stringify(buildDraft($form));
            window.localStorage.setItem(key, texto);
            if (state.copiaLocal) state.copiaLocal.guardada(key, texto);
        } catch (err) {
            console.warn('No se pudo guardar la copia local de la compra', err);
            if (state.copiaLocal) state.copiaLocal.fallo();
        }
    }

    function scheduleDraft($form) {
        var state = getState($form);

        // Con el borrador en servidor habilitado, ese es el unico resguardo (ver §3 de
        // docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/Embutidos"): no se escribe en
        // localStorage. Sin el (SQL Server o feature apagado), sigue exactamente el comportamiento de
        // siempre.
        if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
            state.borradorGenerico.programarGuardado();
            return;
        }

        window.clearTimeout(state.draftTimer);
        state.draftTimer = window.setTimeout(function () {
            saveDraft($form);
        }, 250);
    }

    // Respaldo por captura de pantalla (ver captura-respaldo.js): se omite cuando el borrador en
    // servidor esta habilitado, es un reemplazo mejor del mismo caso de uso (ver docs/DECISIONS.md).
    function capturarRespaldo(etiqueta, $form) {
        var state = getState($form);
        if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) return;
        window.CapturaRespaldo && window.CapturaRespaldo.capturar(etiqueta);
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

    // Lo que cuenta como trabajo sin guardar (vigilarCambios, borrador-generico.js).
    function crearVigiaCambios($form) {
        return window.BorradorGenerico.vigilarCambios({
            registroGuardado: function () { return getState($form).config.esEdicion === true; },
            enLectura: function () { return $form.hasClass('edit-readonly-active'); },
            contenido: function () {
                var contenido = buildDraft($form);
                // Cargar un comprobante cambia la version de la compra (comprobantes-compra.js): no es trabajo sin guardar.
                delete contenido.versionEdicion;
                contenido.lineas = $.map(contenido.lineas || [], function (l) {
                    return l ? [[l.tipoLinea, l.idCorte, l.cantKgs, l.precioKg, l.precioVenta, l.actualizarPrecioVenta, l.margen, l.descRecargo,
                        l.ivaCompra, l.nroTropa, l.kgMedia, l.precioMedia]] : null;
                });
                return contenido;
            }
        });
    }

    function applyDraft($form, draft) {
        var state = getState($form);
        if (!draft) return;
        if (state.vigia) state.vigia.marcarRecuperado();
        avisarBorradorDeVersionAnterior($form, draft);

        if (permiteMediaRes($form) && draft.tipoCompra && !(state.config.desdePos && state.config.esEdicion !== true)) {
            $form.find('#TipoCompra').val(draft.tipoCompra);
        }

        if ($form.find('#IdSucursal').is('select')) {
            $form.find('#IdSucursal').val(draft.idSucursal || $form.find('#IdSucursal').val());
        }

        $form.find('#FechaCompra').val(draft.fechaCompra || $form.find('#FechaCompra').val());
        setProveedor($form, {
            id: draft.idProveedor || 0,
            razon: draft.proveedorNombre || '',
            cuit: draft.proveedorCuit || ''
        });
        $form.find('#EnCtaCte').prop('checked', draft.enCtaCte === true);
        $form.find('#NroRemito').val(draft.nroRemito || '');
        $form.find('#Observaciones').val(draft.observaciones || '');
        setCantMedias($form, draft.cantMedias || '');

        state.editor = null;
        state.lineas = $.isArray(draft.lineas) ? draft.lineas : [];
        syncTipoPanels($form);
        renderLineas($form);
        rebuildHiddenInputs($form);
        scheduleDraft($form);
    }

    function syncTipoPanels($form) {
        var mediaRes = permiteMediaRes($form) && esMediaRes($form);
        $form.find('#panelLineaMediaRes').toggle(mediaRes);
        $form.find('#panelLineaCorte').toggle(!mediaRes);
        $form.find('.js-mediares-only').toggle(mediaRes);
        setCantMedias($form, getCantMedias($form));
        recalculate($form);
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

    // Apilado de #modalBuscarPersona/#modalBuscarProducto/alta de producto sobre #modalFinanzasPOS (Compra embebida en POS):
    // lo resuelve de forma global modal-stack.js al mostrarse cada modal (z-index = el del modal abierto mas alto + 10,
    // backdrop propio, saneo). Antes habia aca elevarZIndexSobreModalAbierto, que IGUALABA el z-index (empate) y marcaba
    // "el ultimo backdrop sin modal-stack" (2026-10-06, ver docs/DECISIONS.md).
    // Item 3b (2026-09-12, ver docs/DECISIONS.md): el z-index solo no alcanzo -- #modalFinanzasPOS
    // (el modal de fondo, siempre presente cuando la Compra esta embebida en POS) tiene su propio
    // FocusTrap de Bootstrap 5 (bootstrap.bundle.js, clase FocusTrap) que reafirma el foco DENTRO
    // de si mismo via un listener nativo propio -- le disputa el foco tanto a la apertura del
    // modal anidado (probable causa de "hace falta 2 intentos") como al foco explicito que
    // seleccionarProductoDesdeModal pone en #txtCantKgs despues de cerrar. Mismo mecanismo ya
    // probado en swal-single-confirm.js (Bootstrap-modal-vs-SweetAlert2), aca aplicado a
    // Bootstrap-modal-vs-Bootstrap-modal. Se desactiva lo antes posible (show.bs.modal, antes de
    // que el modal anidado termine de abrirse) y se reactiva lo mas tarde posible (hidden.bs.modal,
    // despues de que termino la transicion de cierre) -- a proposito NO en hide.bs.modal (que
    // dispara sincronico, casi al mismo tiempo que el .focus() explicito de
    // seleccionarProductoDesdeModal): reactivar tan temprano le ganaria la carrera a ese .focus()
    // y volveria a robarle el foco antes de que el usuario lo note.
    // Compra dentro de un modal: POS venta (desdePos) o Cta. Cte. de proveedor (modoModal). En ambos
    // casos los buscadores se apilan sobre el modal contenedor (hostModalSelector).
    function esEmbebido(state) {
        return !!(state.config.desdePos || state.config.modoModal);
    }

    function getHostModalSelector(state) {
        return state.config.hostModalSelector || '#modalFinanzasPOS';
    }

    function gestionarFocusTrapModalAbierto($modal, hostModalSelector) {
        if (!$modal || !$modal.length || !window.bootstrap || !window.bootstrap.Modal) return;

        var elFondo = document.querySelector(hostModalSelector || '#modalFinanzasPOS');
        if (!elFondo) return;

        $modal.off('show.bs.modal.focusTrapFix hidden.bs.modal.focusTrapFix')
            .on('show.bs.modal.focusTrapFix', function () {
                var instanciaFondo = window.bootstrap.Modal.getInstance(elFondo);
                if (instanciaFondo && instanciaFondo._focustrap && typeof instanciaFondo._focustrap.deactivate === 'function') {
                    instanciaFondo._focustrap.deactivate();
                }
            })
            .on('hidden.bs.modal.focusTrapFix', function () {
                var instanciaFondo = window.bootstrap.Modal.getInstance(elFondo);
                if (!instanciaFondo || !instanciaFondo._focustrap || typeof instanciaFondo._focustrap.activate !== 'function') return;

                // Bug real reportado 2026-09-12 (ver docs/DECISIONS.md "Batch 3b"): FocusTrap.activate()
                // de Bootstrap (autofocus:true por defecto) fuerza el foco a elFondo
                // (#modalFinanzasPOS) sin importar donde estuviera antes -- si seleccionarProductoDesdeModal
                // ya puso el foco a proposito en #txtCantKgs (dentro de elFondo) antes de que este
                // handler corra, activate() se lo robaba de vuelta al contenedor del modal. Se
                // restaura explicitamente ese foco previo si seguia siendo valido (dentro de
                // elFondo) despues de reactivar el trap.
                var focoPrevio = document.activeElement;
                instanciaFondo._focustrap.activate();
                if (focoPrevio && focoPrevio !== document.body && elFondo.contains(focoPrevio) && document.activeElement !== focoPrevio) {
                    focoPrevio.focus();
                }
            });
    }

    function mostrarProveedorModal($form) {
        var state = getState($form);
        window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');

        // Marca el origen de esta apertura para que persona-buscar.js (que puede
        // estar cargado en la misma pagina cuando la compra esta embebida dentro
        // de POS venta) sepa que la creacion de personas no aplica aca.
        if (esEmbebido(state)) {
            $('#modalBuscarPersona').data('origen-persona-buscar', 'compra-embebida');
            gestionarFocusTrapModalAbierto($('#modalBuscarPersona'), getHostModalSelector(state));
        } else {
            $('#modalBuscarPersona').removeData('origen-persona-buscar');
        }

        $('#modalBuscarPersona').modal('show');
        $('#filtroPersona').val('');
        cargarProveedores($form, '');
    }

    function abrirCrearProveedorModal($form) {
        var $modalBuscar = $('#modalBuscarPersona');
        $modalBuscar.data('suprimir-foco-codigo', true);

        $modalBuscar.one('hidden.bs.modal', function () {
            $modalBuscar.removeData('suprimir-foco-codigo');
            var state = getState($form);
            $('#modalPersonaCrearCompra').modal('show');
            $('#modalPersonaCrearCompraBody').html('<div class="text-center text-muted py-4">Cargando...</div>');
            $.get(state.config.urls.personaCrear)
                .done(function (html) { $('#modalPersonaCrearCompraBody').html(html); })
                .fail(function () {
                    $('#modalPersonaCrearCompraBody').html('<div class="alert alert-danger mb-0">No se pudo abrir el formulario de alta.</div>');
                });
        });

        $modalBuscar.modal('hide');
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
                $('#contenedorModalPersonaCompra').html(html);

                // Item 3a (2026-09-12, ver docs/DECISIONS.md): el modal recien inyectado queda
                // como DESCENDIENTE del DOM de #modalFinanzasPOS (dentro del formulario de
                // Compra), no como un sibling real a nivel body -- estructuralmente distinto de
                // los demas casos donde el z-index a mano ya funciona bien (posPagoStack/
                // cajasStack/traerModalFacturaAlFrente, todos siblings). Re-parentarlo a body lo
                // vuelve un sibling real -- mismo criterio que esos 3 casos, y de paso corta
                // cualquier cascada de Escape hacia #modalFinanzasPOS (ya no es su descendiente).
                if (esEmbebido(state)) {
                    $('#modalBuscarPersona').appendTo(document.body);
                }

                mostrarProveedorModal($form);
            })
            .fail(function () {
                window.ModalRequestLoading && window.ModalRequestLoading.hide();
                alert('No se pudo cargar el buscador de proveedores.');
            })
            .always(function () {
                state.loadingPersonaModal = false;
            });
    }

    function cargarProductosModal($form, filtro) {
        var state = getState($form);
        var $modal = $(state.config.modalProductoSelector);
        var apiUrl = $modal.data('api-url');
        if (!$modal.length || !apiUrl) return;

        $.get(apiUrl, { q: filtro || '' })
            .done(function (items) {
                var mostrarPrecio = String($modal.data('mostrar-precio') || 'true').toLowerCase() === 'true';
                var html = '';
                $.each(items || [], function (index, item) {
                    var numTexto = (index < 9) ? String(index + 1) : '–';
                    html += '<tr class="js-buscar-producto-row" data-id="' + item.id + '" data-codigo="' + escapeHtml(item.codigo) + '" data-nombre="' + escapeHtml(item.nombre) + '" data-precio="' + escapeHtml(item.precio) + '">'
                        + '<td class="col-numero-cell d-none d-md-table-cell">' + numTexto + '</td>'
                        + '<td>' + escapeHtml(item.codigo) + '</td>'
                        + '<td>' + escapeHtml(item.nombre) + '</td>'
                        + '<td class="text-right js-col-precio-cell"' + (mostrarPrecio ? '' : ' style="display:none;"') + '>' + formatNumber(item.precio) + '</td>'
                        + '</tr>';
                });
                $modal.find('.js-col-precio-header, .js-col-precio-cell').toggle(mostrarPrecio);
                $modal.find('.js-buscar-producto-tbody').html(html);
                $modal.find('.js-buscar-producto-row:first').addClass('is-selected');
            });
    }

    function seleccionarProductoDesdeModal($form, $row) {
        if (!$row || !$row.length) return;
        setProductoActual($form, {
            id: $row.data('id'),
            codigo: $row.data('codigo'),
            nombre: $row.data('nombre'),
            precio: $row.data('precio')
        });
        $(getState($form).config.modalProductoSelector).modal('hide');
        $form.find('#txtCantKgs').focus();
    }

    function abrirProductoModal($form) {
        var state = getState($form);
        var $modal = $(state.config.modalProductoSelector);
        if (!$modal.length) {
            alert('No está disponible la búsqueda de productos.');
            return;
        }

        window.ModalRequestLoading && window.ModalRequestLoading.show('Cargando solicitud...');
        if (esEmbebido(state)) {
            // Bug real reportado 2026-09-12 (ver docs/DECISIONS.md "Batch 3b"): a diferencia de
            // #modalBuscarPersona (autocurado, se re-parenta al inyectarse), #modalBuscarProducto
            // es un sibling real desde el arranque de la pagina -- pero declarado ANTES que
            // #modalFinanzasPOS en el DOM (Ventas/POS.cshtml). (la elevacion de z-index de entonces, hoy en modal-stack.js) solo
            // IGUALA el z-index al de #modalFinanzasPOS (mismo valor, no mayor) -- con z-index
            // empatado, Bootstrap/el navegador desempata por orden en el DOM, y gana el que esta
            // DESPUES (#modalFinanzasPOS). Re-parentarlo a body (como ultimo hijo) antes de
            // mostrarlo lo pone despues en el DOM -- mismo truco que ya funciona para
            // #modalPagoPOS (declarado despues de #modalFinanzasPOS de entrada, ver
            // Ventas/POS.cshtml) y para #modalBuscarPersona autocurado.
            if ($modal[0].parentNode !== document.body) {
                $modal.appendTo(document.body);
            }
            gestionarFocusTrapModalAbierto($modal, getHostModalSelector(state));

            // Bug real reportado 2026-09-12 (ver docs/DECISIONS.md "Batch 3b"): #modalBuscarProducto
            // es compartido con el buscador de producto del POS principal (pos-product.js,
            // bindSearchModalFocus) -- ese modulo SIEMPRE devuelve el foco a #inputCodigo del POS
            // al cerrarse el modal (correcto para el flujo de venta principal). Con Compras
            // embebida, el foco debe quedar en #txtCantKgs del formulario de Compra, no en el
            // input de codigo de la venta de fondo. Mismo criterio ya usado para
            // #modalBuscarPersona/origen-persona-buscar (persona-buscar.js).
            $modal.data('origen-producto-buscar', 'compra-embebida');
        } else {
            $modal.removeData('origen-producto-buscar');
        }
        $modal.modal('show');
        $modal.find('.js-buscar-producto-input').val('');
        cargarProductosModal($form, '');
    }

    function buscarProductoPorCodigo($form, codigo, enfocarCantidad) {
        var state = getState($form);
        if (!codigo) {
            clearProductoInputs($form);
            return;
        }

        $.get(state.config.urls.buscarCortePorCodigo, { codigo: codigo })
            .done(function (res) {
                if (!res || res.ok !== true) {
                    clearProductoInputs($form, true);
                    // Solo con Enter/lector (enfocarCantidad): la busqueda por tipeo se dispara en cada
                    // tecla y no debe ofrecer el alta a mitad de camino.
                    if (enfocarCantidad) {
                        ofrecerAltaProducto($form, codigo);
                    }
                    return;
                }
                setProductoActual($form, res);
                if (enfocarCantidad) {
                    $form.find('#txtCantKgs').focus();
                }
            })
            .fail(function () {
                clearProductoInputs($form, true);
            });
    }

    // ---- Alta completa de producto desde Compras --------------------------------------------
    // El alta es la vista real Productos/AddOrEdit dentro de un iframe (embed=true): cualquier campo
    // nuevo del alta de productos aparece aca sin duplicar codigo. Al guardar, esa vista avisa con
    // postMessage y la compra agrega la linea con el producto recien creado.
    var ALTA_PRODUCTO_MODAL_ID = 'modalAltaProductoCompra';
    var ALTA_PRODUCTO_MENSAJE = 'producto-guardado';

    function esCodigoEan(codigo) {
        return typeof window.esEANValido === 'function' && window.esEANValido(codigo);
    }

    function ofrecerAltaProducto($form, codigo) {
        var state = getState($form);
        if (!state.config.urls.altaProducto || !esCodigoEan(codigo) || state.altaProductoPendiente) return;

        state.altaProductoPendiente = true;
        window.BusquedaFeedback && window.BusquedaFeedback.beepError();

        function terminar(confirmado) {
            state.altaProductoPendiente = false;
            if (confirmado) {
                abrirAltaProductoModal($form, codigo);
            } else {
                $form.find('#txtCodigoProducto').focus().select();
            }
        }

        if (window.Swal) {
            Swal.fire({
                icon: 'question',
                title: 'Producto inexistente',
                text: 'El código ' + codigo + ' no existe. ¿Querés darlo de alta ahora?',
                showCancelButton: true,
                confirmButtonText: 'Crear producto',
                cancelButtonText: 'Cancelar'
            }).then(function (result) { terminar(!!result.isConfirmed); });
            return;
        }

        terminar(window.confirm('El código ' + codigo + ' no existe. ¿Querés darlo de alta ahora?'));
    }

    function asegurarAltaProductoModal() {
        var $modal = $('#' + ALTA_PRODUCTO_MODAL_ID);
        if ($modal.length) return $modal;

        $modal = $(
            '<div class="modal fade" id="' + ALTA_PRODUCTO_MODAL_ID + '" tabindex="-1" role="dialog" aria-hidden="true" data-backdrop="static" data-keyboard="false">'
            + '<div class="modal-dialog modal-xl modal-dialog-scrollable" role="document"><div class="modal-content">'
            + '<div class="modal-header bg-light"><h5 class="modal-title">Nuevo producto</h5>'
            + '<button type="button" class="close" data-dismiss="modal" aria-label="Cerrar"><span aria-hidden="true">&times;</span></button></div>'
            + '<div class="modal-body p-0"><iframe id="frmAltaProductoCompra" title="Alta de producto" style="width:100%;height:78vh;border:0;"></iframe></div>'
            + '</div></div></div>'
        );
        $modal.appendTo(document.body);
        // Al cerrar se vacia el iframe (libera el formulario) y el foco vuelve al campo Codigo.
        $modal.on('hidden.bs.modal', function () {
            $modal.find('iframe').attr('src', 'about:blank');
            // Si tras guardar la busqueda ya llevo el foco a Cantidad, no se lo saca.
            var activo = document.activeElement;
            if (!activo || activo === document.body || activo.tagName === 'IFRAME') {
                $('#formCompra').find('#txtCodigoProducto').focus().select();
            }
        });
        return $modal;
    }

    function abrirAltaProductoModal($form, codigo) {
        var state = getState($form);
        var $modal = asegurarAltaProductoModal();
        var url = state.config.urls.altaProducto + '?embed=true&codigo=' + encodeURIComponent(codigo);

        if (esEmbebido(state)) {
            // Mismo apilado que los buscadores: por encima del modal contenedor y sin robarle el foco.
            $modal.appendTo(document.body);
            gestionarFocusTrapModalAbierto($modal, getHostModalSelector(state));
        }

        $modal.find('iframe').attr('src', url);
        $modal.modal('show');
    }

    // Un solo listener global (compras.js puede inicializarse varias veces, ej. modal de POS).
    function bindMensajeAltaProducto() {
        if (window.__comprasAltaProductoHandler) {
            window.removeEventListener('message', window.__comprasAltaProductoHandler);
        }

        window.__comprasAltaProductoHandler = function (event) {
            if (event.origin !== window.location.origin) return;
            var data = event.data;
            if (!data) return;

            // "Volver" dentro del alta embebida: solo se cierra el modal.
            if (data.tipo === 'producto-cancelado') {
                $('#' + ALTA_PRODUCTO_MODAL_ID).modal('hide');
                return;
            }

            if (data.tipo !== ALTA_PRODUCTO_MENSAJE || !data.codigo) return;

            var $form = $('#formCompra');
            if (!$form.length) return;

            $('#' + ALTA_PRODUCTO_MODAL_ID).modal('hide');
            $form.find('#txtCodigoProducto').val(data.codigo);
            buscarProductoPorCodigo($form, String(data.codigo), true);
        };
        window.addEventListener('message', window.__comprasAltaProductoHandler);
    }

    // ---- Lector de codigo de barra por camara ------------------------------------------------
    // Mismo mecanismo que Movimientos/Stock: BarcodeCodeInput valida EAN y llama a onCodigoAceptado; aca se
    // escribe el codigo y se simula el Enter que ya usa la busqueda manual (no se duplica esa logica).
    function initScanner($form) {
        var $boton = $form.find('#btnCompraScanner');
        if (!window.BarcodeCodeInput || !$boton.length || $boton.data('scannerAttached')) return;
        $boton.data('scannerAttached', true);

        window.BarcodeCodeInput.attach({
            videoSelector: '#compraVideoScanner',
            containerSelector: '#compraScannerContainer',
            buttonSelector: '#btnCompraScanner',
            closeButtonSelector: '#btnCompraCerrarScanner',
            clearButtonSelector: '#btnCompraLimpiarScanner',
            flashButtonSelector: '#btnCompraFlash',
            msgSelector: '#compraScannerMsg',
            beepSelector: '#compraBeep',
            codigoInputSelector: '#txtCodigoProducto',
            // Se cargan varios productos seguidos: la camara queda abierta para la proxima lectura.
            cerrarAlLeer: false,
            onCodigoAceptado: function (codigo) {
                var el = document.getElementById('txtCodigoProducto');
                if (!el) return;
                window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
                el.value = codigo;
                el.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }));
            }
        });
    }

    function initPrecioMask($form) {
        var $precio = $form.find('#txtPrecioKg');
        if (!window.MoneyInputMask || !$precio.length || $precio.data('moneyMaskAttached')) return;
        $precio.data('moneyMaskAttached', true);
        window.MoneyInputMask.attach($precio);
    }

    function addLineaCorte($form) {
        var state = getState($form);
        var adjustedPrice = getAdjustedUnitPrice($form);
        var precioVentaData = resolvePrecioVentaUpdate($form);
        var margen = toNumber($form.find('#txtMargen').val());
        var linea = {
            tipoLinea: 'Corte',
            idCorte: parseInt($form.find('#txtProductoId').val(), 10) || 0,
            codigo: $form.find('#txtCodigoProducto').val(),
            corteNombre: $form.find('#txtProductoNombre').val(),
            cantKgs: toNumber($form.find('#txtCantKgs').val()),
            precioKg: adjustedPrice,
            precioVenta: precioVentaData.precioVenta,
            actualizarPrecioVenta: precioVentaData.actualizar,
            margen: margen,
            descRecargo: getDescRecargoValue($form),
            ivaCompra: getIvaValue($form),
            balanza: false,
            totalLinea: getCurrentSubtotal($form)
        };

        if (!linea.idCorte || !linea.corteNombre) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('Seleccione un producto válido.');
            return;
        }
        if (linea.cantKgs <= 0) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('Ingrese una cantidad mayor a cero.');
            return;
        }
        if (adjustedPrice <= 0) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('Ingrese un precio mayor a cero.');
            return;
        }
        if (linea.margen < 0) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('El margen no puede ser negativo.');
            return;
        }

        state.lineas.push(linea);
        state.filasNuevas = [state.lineas.length - 1];
        renderLineas($form);
        rebuildHiddenInputs($form);
        // El pitido de exito (abajo) reemplaza al alert de "Agregado correctamente" -- ya no se
        // muestra en exito, solo queda el feedback sonoro. Los warnings/errores si se siguen viendo.
        window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
        capturarRespaldo('Compra', $form);
        scheduleDraft($form);
        if (isContinuousProductMode($form)) {
            clearProductoCantidadOnly($form);
            $form.find('#txtCantKgs').focus().select();
        } else {
            clearProductoInputs($form);
            $form.find('#txtCodigoProducto').focus();
        }
    }

    // ---- Corregir una linea ya cargada (precio y cantidad) ----
    // Pedido 2026-11-14: antes la unica salida ante un precio o cantidad equivocados era quitar la linea con el tacho y cargarla de
    // nuevo. El lapiz (o tocar la fila) abre un panel debajo de la linea con Cantidad y Precio; al cambiar el PRECIO, si hay otras lineas
    // iguales se sugiere aplicarlo tambien a ellas. Es solo estado del navegador (state.lineas): igual que quitar/agregar, recien impacta
    // al guardar la compra, y el servidor rehace todas las lineas con lo que se manda (ver docs/DECISIONS.md, 2026-11-14).
    // Sirve igual para productos y para medias reses (estas solo existen si permiteMediaRes).

    function esMediaLinea(linea) {
        return !!linea && linea.tipoLinea === 'MediaRes';
    }

    function cantidadDeLinea(linea) {
        return esMediaLinea(linea) ? toNumber(linea.kgMedia) : toNumber(linea.cantKgs);
    }

    function precioDeLinea(linea) {
        return esMediaLinea(linea) ? toNumber(linea.precioMedia) : toNumber(linea.precioKg);
    }

    function mismoImporte(a, b) {
        return Math.abs(toNumber(a) - toNumber(b)) < 0.005;
    }

    // Otras lineas "iguales" a la del indice: producto = mismo producto (idCorte); media res = otra media con el mismo precio
    // (las medias no tienen identidad propia). mismoPrecio marca las que traen el mismo precio viejo: son las que se pre-marcan,
    // porque lo mas probable es que sea el mismo error (otro precio puede ser legitimo).
    function lineasIgualesA(state, index) {
        var base = state.lineas[index];
        var iguales = [];
        if (!base) return iguales;

        $.each(state.lineas, function (i, linea) {
            if (i === index || !linea || esMediaLinea(linea) !== esMediaLinea(base)) return;
            var mismoPrecio = mismoImporte(precioDeLinea(linea), precioDeLinea(base));
            if (esMediaLinea(base)) {
                if (mismoPrecio) iguales.push({ index: i, mismoPrecio: true });
            } else if (Number(linea.idCorte) === Number(base.idCorte)) {
                iguales.push({ index: i, mismoPrecio: mismoPrecio });
            }
        });
        return iguales;
    }

    function tieneAjustesDePrecio(linea) {
        return !esMediaLinea(linea) && (toNumber(linea.descRecargo) !== 0 || toNumber(linea.ivaCompra) > 0);
    }

    // Con un precio de venta cargado, el margen se recalcula y el P. venta se mantiene (el usuario lo eligio; no se cambia el precio de
    // venta de un producto sin que lo decida). Si el precio nuevo supera al P. venta el margen quedaria negativo, que esta pantalla no
    // admite al cargar una linea: se avisa y no se aplica. Devuelve el texto del problema o ''.
    function problemaMargenLinea(linea, precioNuevo) {
        if (esMediaLinea(linea)) return '';
        var precioVenta = toNumber(linea.precioVenta);
        if (precioVenta > 0 && precioNuevo > precioVenta) {
            return 'Con ese precio el margen de «' + (linea.corteNombre || 'la línea') + '» quedaría negativo (P. venta ' + formatNumberAr(precioVenta) + '). Quitá la línea y cargala de nuevo con el precio de venta que corresponda.';
        }
        return '';
    }

    // Aplica a la linea la cantidad (null = no se toca) y el precio nuevos. En productos el precio escrito es el FINAL (el de la columna
    // Precio), por eso Desc./Recargo e IVA pasan a 0: si quedaran, el precio ya no coincidiria con "base + ajustes".
    function aplicarValoresLinea(linea, cantidad, precio) {
        if (esMediaLinea(linea)) {
            if (cantidad !== null) linea.kgMedia = cantidad;
            linea.precioMedia = precio;
            return;
        }
        if (cantidad !== null) linea.cantKgs = cantidad;
        linea.precioKg = precio;
        linea.descRecargo = 0;
        linea.ivaCompra = 0;
        linea.totalLinea = toNumber(linea.cantKgs) * precio;
        if (toNumber(linea.precioVenta) > 0) {
            linea.margen = Math.round(((toNumber(linea.precioVenta) / precio) - 1) * 10000) / 100;
        }
    }

    function textoLineaEditor(linea, index) {
        return 'Línea ' + (index + 1) + ' · ' + (esMediaLinea(linea) ? 'Media' : (linea.corteNombre || ''));
    }

    // HTML del panel (una fila con un solo td que ocupa todo el ancho; en celular .cc-fila-detalle la deja como bloque).
    function htmlEditorLinea(state, linea) {
        var editor = state.editor;
        var media = esMediaLinea(linea);
        var html = '<tr class="cc-fila-detalle compra-fila-editor"><td colspan="8"><div class="compra-editor" data-fase="' + editor.fase + '">';
        html += '<div class="compra-editor-head"><strong>Corregir línea ' + (editor.index + 1) + ' · ' + escapeHtml(media ? 'Media' : (linea.corteNombre || '')) + '</strong>'
            + '<span class="text-muted">Enter aplica · Esc cancela</span></div>';

        if (editor.fase === 'sugerir') {
            var cambioCantidad = !mismoImporte(editor.nuevaCant, cantidadDeLinea(linea));
            html += '<div class="compra-editor-sug">'
                + '<div class="mb-1">Precio ' + (media ? 'de la media' : 'de <b>' + escapeHtml(linea.corteNombre || '') + '</b>') + ': <b>' + formatNumberAr(precioDeLinea(linea)) + '</b> → <b>' + formatNumberAr(editor.nuevoPrecio) + '</b>'
                + (cambioCantidad ? ' · ' + (media ? 'Kg' : 'Cantidad') + ': <b>' + formatNumberAr(cantidadDeLinea(linea)) + '</b> → <b>' + formatNumberAr(editor.nuevaCant) + '</b> (solo esta línea)' : '') + '</div>'
                + '<div class="mb-1">' + (media
                    ? 'Hay ' + editor.iguales.length + ' ' + (editor.iguales.length === 1 ? 'media más' : 'medias más') + ' con el mismo precio. ¿Cambiar también su precio?'
                    : 'Hay ' + editor.iguales.length + ' ' + (editor.iguales.length === 1 ? 'línea más' : 'líneas más') + ' de este producto. ¿Cambiar también su precio?') + '</div>';
            $.each(editor.iguales, function (_, igual) {
                var otra = state.lineas[igual.index];
                if (!otra) return;
                html += '<label class="compra-editor-sug-fila"><input type="checkbox" data-sug-index="' + igual.index + '"' + (editor.marcados[igual.index] ? ' checked' : '') + ' />'
                    + '<span>' + escapeHtml(textoLineaEditor(otra, igual.index)) + ' · ' + formatNumberAr(cantidadDeLinea(otra)) + ' × ' + formatNumberAr(precioDeLinea(otra)) + '</span>'
                    + '<span class="text-muted ml-auto">' + (igual.mismoPrecio ? 'mismo precio' : 'otro precio') + (tieneAjustesDePrecio(otra) ? ' · se quitan Desc./IVA' : '') + '</span></label>';
            });
            html += '</div>';
        } else {
            html += '<div class="compra-editor-campos">'
                + '<div><label for="edtLineaCant">' + (media ? 'Kg media' : 'Cantidad') + '</label>'
                + '<input type="text" id="edtLineaCant" class="form-control form-control-sm" inputmode="decimal" autocomplete="off" value="' + escapeHtml(editor.cant) + '" /></div>'
                + '<div><label for="edtLineaPrecio">Precio</label>'
                + '<input type="text" id="edtLineaPrecio" class="form-control form-control-sm" inputmode="decimal" autocomplete="off" value="' + escapeHtml(editor.precio) + '" /></div>'
                + '<div class="compra-editor-total"><small>Total de la línea</small><b id="edtLineaTotal">-</b></div>'
                + '</div>';
        }

        html += '<div class="compra-editor-error text-danger" id="edtLineaError" role="alert">' + escapeHtml(editor.error || '') + '</div>';

        // Avisos de que implica el cambio (la compra no se toca hasta guardarla).
        var avisos = ['Los cambios quedan en la compra recién al tocar <b>Guardar compra</b>.'];
        if (state.config.esEdicion) {
            avisos.push('Al guardar se recalculan el total y la cuenta corriente del proveedor. '
                + (state.config.desdePos
                    ? 'El egreso de caja de la compra se actualiza con el nuevo importe (si esa caja ya está cerrada se te va a pedir confirmar).'
                    : 'El egreso de caja de la compra no se modifica desde esta pantalla.'));
        }
        if (!media && linea.actualizarPrecioVenta && toNumber(linea.precioVenta) > 0) {
            avisos.push('Esta línea actualiza el precio de venta del producto a <b>' + formatNumberAr(linea.precioVenta) + '</b> al guardar; el margen se recalcula con el precio nuevo.');
        }
        if (tieneAjustesDePrecio(linea)) {
            avisos.push('Esta línea tiene Desc./Recargo o IVA: el precio que escribas es el final y esos ajustes se quitan.');
        }
        html += '<div class="compra-editor-avisos">';
        $.each(avisos, function (_, aviso) {
            html += '<div><i class="fas fa-info-circle" aria-hidden="true"></i><span>' + aviso + '</span></div>';
        });
        html += '</div>';

        html += '<div class="compra-editor-botones">'
            + '<button type="button" class="btn btn-sm btn-outline-secondary" data-action="editor-cancelar">Cancelar</button>';
        if (editor.fase === 'sugerir') {
            html += '<button type="button" class="btn btn-sm btn-outline-secondary" data-action="editor-solo-esta">Solo esta</button>'
                + '<button type="button" class="btn btn-sm btn-primary" data-action="editor-aplicar-marcadas">Aplicar a las marcadas</button>';
        } else {
            html += '<button type="button" class="btn btn-sm btn-primary" data-action="editor-aplicar">Aplicar</button>';
        }
        html += '</div></div></td></tr>';
        return html;
    }

    // Despues de pintar el panel: mascara de importe en el precio, total en vivo y foco (Precio al abrir, ya que es lo habitual).
    function prepararEditorLinea($form) {
        var state = getState($form);
        var editor = state.editor;
        if (!editor) return;

        var $precio = $form.find('#edtLineaPrecio');
        if ($precio.length && window.MoneyInputMask) {
            window.MoneyInputMask.attach($precio);
        }
        actualizarTotalEditor($form);

        if (editor.enfocar) {
            var $objetivo = editor.fase === 'sugerir'
                ? $form.find('[data-action="editor-aplicar-marcadas"]')
                : (editor.enfocar === 'cant' ? $form.find('#edtLineaCant') : $precio);
            editor.enfocar = null;
            focusField($objetivo);
        }
    }

    function leerCamposEditor($form) {
        var $precio = $form.find('#edtLineaPrecio');
        var precioTexto = window.MoneyInputMask ? window.MoneyInputMask.getRawValue($precio) : ($precio.val() || '');
        return { cantidad: toNumber($form.find('#edtLineaCant').val()), precio: toNumber(precioTexto) };
    }

    function actualizarTotalEditor($form) {
        var $total = $form.find('#edtLineaTotal');
        if (!$total.length) return;
        var campos = leerCamposEditor($form);
        $total.text(formatNumberAr(campos.cantidad * campos.precio));
    }

    function abrirEditorLinea($form, index, campoInicial) {
        var state = getState($form);
        var linea = state.lineas[index];
        // En modo "ver" una compra guardada no se toca: hay que apretar Modificar primero.
        if (!linea || $form.hasClass('edit-readonly-active')) return;

        state.editor = {
            index: index,
            fase: 'editar',
            cant: formatNumberAr(cantidadDeLinea(linea)),
            precio: formatNumberAr(precioDeLinea(linea)),
            error: '',
            nuevaCant: 0,
            nuevoPrecio: 0,
            iguales: [],
            marcados: {},
            enfocar: campoInicial || 'precio'
        };
        renderLineas($form);
    }

    function cerrarEditorLinea($form) {
        var state = getState($form);
        if (!state.editor) return;
        state.editor = null;
        renderLineas($form);
    }

    function mostrarErrorEditor($form, mensaje, $campo) {
        var state = getState($form);
        if (state.editor) state.editor.error = mensaje;
        $form.find('#edtLineaError').text(mensaje);
        window.BusquedaFeedback && window.BusquedaFeedback.beepError();
        focusField($campo);
    }

    // Paso 1 ("Aplicar"): valida lo escrito; si cambio el precio y hay lineas iguales pasa a la sugerencia, si no aplica directo.
    function aplicarEditorLinea($form) {
        var state = getState($form);
        var editor = state.editor;
        var linea = editor && state.lineas[editor.index];
        if (!linea) return;

        var media = esMediaLinea(linea);
        var campos = leerCamposEditor($form);
        if (campos.cantidad <= 0) {
            mostrarErrorEditor($form, media ? 'Ingresá kilos mayores a cero.' : 'Ingresá una cantidad mayor a cero.', $form.find('#edtLineaCant'));
            return;
        }
        if (campos.precio <= 0) {
            mostrarErrorEditor($form, 'Ingresá un precio mayor a cero.', $form.find('#edtLineaPrecio'));
            return;
        }

        var cambioPrecio = !mismoImporte(campos.precio, precioDeLinea(linea));
        var cambioCantidad = !mismoImporte(campos.cantidad, cantidadDeLinea(linea));
        if (!cambioPrecio && !cambioCantidad) {
            cerrarEditorLinea($form);
            return;
        }

        var problema = problemaMargenLinea(linea, campos.precio);
        if (problema) {
            mostrarErrorEditor($form, problema, $form.find('#edtLineaPrecio'));
            return;
        }

        editor.nuevaCant = campos.cantidad;
        editor.nuevoPrecio = campos.precio;
        editor.error = '';

        var iguales = cambioPrecio ? lineasIgualesA(state, editor.index) : [];
        if (!iguales.length) {
            confirmarCambioLinea($form, []);
            return;
        }

        editor.fase = 'sugerir';
        editor.iguales = iguales;
        editor.marcados = {};
        $.each(iguales, function (_, igual) { editor.marcados[igual.index] = igual.mismoPrecio; });
        editor.enfocar = 'sugerir';
        renderLineas($form);
    }

    // Paso final: escribe en state.lineas (la elegida con cantidad y precio; las marcadas solo el precio) y repinta como al agregar/quitar.
    function confirmarCambioLinea($form, indicesExtra) {
        var state = getState($form);
        var editor = state.editor;
        var linea = editor && state.lineas[editor.index];
        if (!linea) return;

        // Antes de tocar nada: si el precio nuevo deja negativo el margen de alguna marcada, no se aplica a ninguna.
        for (var i = 0; i < indicesExtra.length; i++) {
            var problema = problemaMargenLinea(state.lineas[indicesExtra[i]], editor.nuevoPrecio);
            if (problema) {
                editor.error = problema;
                $form.find('#edtLineaError').text(problema);
                window.BusquedaFeedback && window.BusquedaFeedback.beepError();
                return;
            }
        }

        aplicarValoresLinea(linea, editor.nuevaCant, editor.nuevoPrecio);
        $.each(indicesExtra, function (_, indice) {
            aplicarValoresLinea(state.lineas[indice], null, editor.nuevoPrecio);
        });

        state.filasCambiadas = [editor.index].concat(indicesExtra);
        state.editor = null;
        renderLineas($form);
        rebuildHiddenInputs($form);
        window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
        capturarRespaldo('Compra', $form);
        scheduleDraft($form);
    }

    function addLineaMediaRes($form) {
        var state = getState($form);
        var linea = {
            tipoLinea: 'MediaRes',
            nroTropa: '',
            kgMedia: toNumber($form.find('#txtKgMedia').val()),
            precioMedia: toNumber($form.find('#txtPrecioMedia').val())
        };

        if (linea.kgMedia <= 0) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('Ingrese kilos mayores a cero.');
            return;
        }
        if (linea.precioMedia <= 0) {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            alert('Ingrese un precio mayor a cero.');
            return;
        }

        state.lineas.push(linea);
        state.filasNuevas = [state.lineas.length - 1];
        renderLineas($form);
        rebuildHiddenInputs($form);
        // El pitido de exito (abajo) reemplaza al alert de "Agregado correctamente" -- ya no se
        // muestra en exito, solo queda el feedback sonoro. Los warnings/errores si se siguen viendo.
        window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
        capturarRespaldo('Compra', $form);
        scheduleDraft($form);
        if (isContinuousMediaMode($form)) {
            clearMediaResCantidadOnly($form);
            syncContinuousMediaState($form);
            $form.find('#txtKgMedia').focus().select();
        } else {
            clearMediaResInputs($form);
            $form.find('#txtKgMedia').focus();
        }
    }

    function focusNextAfterPrice($form) {
        if ($form.find('#chkAplicarDescRecargo').is(':checked')) {
            $form.find('#txtDescRecargo').focus().select();
            return;
        }
        if ($form.find('#chkAplicarIva').is(':checked')) {
            $form.find('#txtIvaCompra').focus().select();
            return;
        }
        if ($form.find('#chkAplicarPrecioVentaMargen').is(':checked')) {
            if ($form.find('#optMargen').is(':checked')) {
                $form.find('#txtMargen').focus().select();
            } else {
                $form.find('#txtPrecioVenta').focus().select();
            }
            return;
        }
        if (isContinuousProductMode($form)) {
            $form.find('#txtCantKgs').focus().select();
            return;
        }
        $form.find('#btnAgregarLineaCorte').focus();
    }

    function focusNextAfterIva($form) {
        if ($form.find('#chkAplicarPrecioVentaMargen').is(':checked')) {
            if ($form.find('#optMargen').is(':checked')) {
                $form.find('#txtMargen').focus().select();
            } else {
                $form.find('#txtPrecioVenta').focus().select();
            }
            return;
        }
        if (isContinuousProductMode($form)) {
            $form.find('#txtCantKgs').focus().select();
            return;
        }
        $form.find('#btnAgregarLineaCorte').focus();
    }

    function submitForm($form) {
        var state = getState($form);
        var $btn = $form.find('#btnGuardarCompra');
        // Doble guarda independiente: state.saving (logico) + disabled real del boton en el DOM.
        // Si por lo que sea uno de los dos quedo desincronizado (ej. el server tardo, el usuario
        // reabrio el formulario), el otro sigue bloqueando -- reportado en produccion: guardar
        // rapido dos o mas veces duplicaba la compra y su movimiento de cta.cte. El servidor
        // tiene ademas su propio lock (ver ComprasController.Guardar) como garantia final.
        if (state.saving || $btn.prop('disabled')) return;
        if (window.AutorizacionRegistro && window.AutorizacionRegistro.enCurso()) return;

        // Un codigo tipeado/escaneado que no se agrego como linea se pierde al guardar (o se guarda
        // la compra sin ese producto sin que el usuario lo note): se exige dejar el campo vacio.
        var $codigoPendiente = $form.find('#txtCodigoProducto');
        if ($codigoPendiente.is(':visible') && $.trim($codigoPendiente.val() || '') !== '') {
            window.BusquedaFeedback && window.BusquedaFeedback.beepError();
            showValidationMessage('El campo Código tiene un valor sin agregar. Agregá el producto a la compra o borrá el código; tiene que estar vacío para finalizar la compra.', $codigoPendiente);
            return;
        }

        rebuildHiddenInputs($form);
        state.saving = true;
        $btn.prop('disabled', true);

        // Si el egreso de caja de la compra esta en una caja YA CERRADA el servidor pide confirmar (2026-10-06, ver
        // docs/DECISIONS.md "Cambios en cajas cerradas y reapertura") y se reenvia el mismo formulario con
        // ConfirmarCajaCerrada=true (el servidor ya libero el lock anti doble-submit).
        var datosCompra = $form.serialize();
        function enviarCompra(datos) {
        $.ajax({
            url: $form.attr('action'),
            type: 'POST',
            data: datos,
            success: function (res) {
                if (window.CajaCerradaConfirm && window.CajaCerradaConfirm.manejar(res, function () {
                    state.saving = true;
                    $btn.prop('disabled', true);
                    // Sobre `datos` y no sobre datosCompra: conserva lo ya confirmado (la fecha), si no los dos avisos se repetirian.
                    enviarCompra(datos + '&ConfirmarCajaCerrada=true');
                })) {
                    return;
                }

                // Fecha a un mes o mas de hoy (fecha-sospechosa-confirm.js).
                if (window.FechaSospechosaConfirm && window.FechaSospechosaConfirm.manejar(res, function (fecha) {
                    state.saving = true;
                    $btn.prop('disabled', true);
                    enviarCompra(datos + '&FechaConfirmada=' + encodeURIComponent(fecha));
                }, function () {
                    $form.find('#FechaCompra').trigger('focus');
                })) {
                    return;
                }

                if (!res || res.ok !== true) {
                    // Sin permiso para esa fecha: autoriza otro usuario y se reenvia el mismo formulario.
                    if (window.AutorizacionRegistro && window.AutorizacionRegistro.ofreceAutorizacion(res)) {
                        window.AutorizacionRegistro.resolver(res).then(function (autorizado) {
                            if (!autorizado) return;
                            state.saving = true;
                            $btn.prop('disabled', true);
                            enviarCompra(datos);
                        });
                        return;
                    }
                    alert(res && res.mensaje ? res.mensaje : 'No se pudo guardar la compra.');
                    return;
                }

                if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                    state.borradorGenerico.marcarFinalizado(res.idCompra);
                } else {
                    clearDraft($form);
                }

                // Bug real (quinta ronda de pedidos, 2026-09-10, ver docs/DECISIONS.md "Batch 8:
                // advertencia de salir sin guardar despues de guardar una compra"): EditPageGuard
                // (edit-page-guard.js) fija allowExit=true en el submit del form, pero arranca un
                // timer de 1500ms que lo revierte solo si nadie lo cancela explicitamente. El Swal
                // de exito de abajo tiene timer:1800ms -- 300ms MAS que el del guard -- asi que
                // para cuando el .then() navega, la proteccion ya se habia reactivado y el usuario
                // veia "salir sin guardar" pese a haber guardado. Mismo patron ya usado en
                // modal-postmovimiento.js (permitirSalidaSinAdvertencia): cancelar el timer del
                // guard de forma persistente apenas se confirma el guardado, antes de cualquier
                // demora de UX.
                var guardApi = $form.data('editPageGuardApi');
                if (guardApi && typeof guardApi.allowNavigation === 'function') {
                    guardApi.allowNavigation();
                }

                if (esEmbebido(state)) {
                    // En modo modal el aviso lo muestra la Cta. Cte. despues de recargarse (una recarga de
                    // pagina se llevaria por delante este Swal).
                    if (window.Swal && !state.config.modoModal) {
                        Swal.fire({ icon: 'success', title: 'Compra registrada', text: res.mensaje || 'La compra se guardó correctamente.', timer: 1800, timerProgressBar: true, showConfirmButton: false });
                    }
                    // La compra ya esta guardada: se corta el latido del borrador (sin esto seguiria subiendo un borrador nuevo
                    // de lo ya guardado mientras el formulario siga vivo en el DOM) y el POS deja de darla por "en curso".
                    if (state.borradorGenerico) state.borradorGenerico.soltar();
                    if (state.config.desdePos && window.POSCompras && typeof window.POSCompras.marcarGuardada === 'function') {
                        window.POSCompras.marcarGuardada();
                    }
                    $(getHostModalSelector(state)).modal('hide');
                    // Evento nativo (no de jQuery): la Cta. Cte. lo escucha para recargarse con los filtros vigentes.
                    if (state.config.modoModal) {
                        document.dispatchEvent(new CustomEvent('compra:guardada', { detail: { idCompra: res.idCompra } }));
                    }
                    return;
                }

                if (res.redirectUrl) {
                    // Ya guardada: el latido no tiene que subir un borrador nuevo mientras se ve el cartel de abajo.
                    if (state.borradorGenerico) state.borradorGenerico.soltar();
                    // Cartel breve antes de navegar: sin esto, el usuario solo ve un redirect
                    // instantaneo a Compras/Index y no hay confirmacion clara de que se guardo.
                    if (window.Swal) {
                        Swal.fire({ icon: 'success', title: 'Compra guardada', text: res.mensaje || 'La compra se guardó correctamente.', timer: 1800, timerProgressBar: true, showConfirmButton: false })
                            .then(function () {
                                window.location.href = res.redirectUrl;
                            });
                    } else {
                        window.location.href = res.redirectUrl;
                    }
                    return;
                }

                if (window.Swal) {
                    Swal.fire({ icon: 'success', title: 'Compra guardada', text: res.mensaje || 'La compra se guardó correctamente.', timer: 1800, timerProgressBar: true, showConfirmButton: false });
                } else {
                    alert(res.mensaje || 'La compra se guardó correctamente.');
                }
            },
            error: function () {
                alert('No se pudo guardar la compra.');
            },
            complete: function () {
                state.saving = false;
                $btn.prop('disabled', false);
            }
        });
        }

        enviarCompra(datosCompra);
    }

    function bindEvents($form) {
        var state = getState($form);
        var $page = $form.closest('.compra-page');

        $form.off('.compras');
        $page.off('.compras');

        var modalProductoSelector = state.config.modalProductoSelector || '#modalBuscarProducto';

        $form.on('change.compras', '#TipoCompra', function () {
            syncTipoPanels($form);
            state.editor = null;
            state.lineas = [];
            renderLineas($form);
            rebuildHiddenInputs($form);
            scheduleDraft($form);
        });

        $form.on('input.compras change.compras', '.js-cant-medias-visible', function () {
            setCantMedias($form, $(this).val());
            scheduleDraft($form);
        });

        $form.on('input.compras change.compras', '#txtCantKgs, #txtPrecioKg, #txtDescRecargo, #txtIvaCompra, #txtMargen, #txtPrecioVenta, #chkAplicarDescRecargo, #chkAplicarIva, #chkAplicarPrecioVentaMargen, #optMargen, #optPrecioVenta', function () {
            syncPriceHelpers($form, this.id === 'txtPrecioVenta' || this.id === 'txtMargen' ? 'manual' : 'change');
        });

        $form.on('input.compras change.compras', '#txtPrecioMedia, #chkCargaContinuaMedia', function () {
            syncContinuousMediaState($form);
        });

        $form.on('change.compras', '#chkCargaContinuaProducto', function () {
            syncContinuousProductState($form);
        });

        $form.on('click.compras', '#btnBuscarProveedor', function () {
            abrirProveedorModal($form);
        });

        $form.on('click.compras', '#btnLimpiarProveedor', function () {
            setProveedor($form, null);
            scheduleDraft($form);
        });

        $(document)
            .off('shown.bs.modal.comprasPersona', '#modalBuscarPersona')
            .on('shown.bs.modal.comprasPersona', '#modalBuscarPersona', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                $('#filtroPersona').focus().select();
            });

        $(document)
            .off('hidden.bs.modal.comprasPersona', '#modalBuscarPersona')
            .on('hidden.bs.modal.comprasPersona', '#modalBuscarPersona', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                if ($(this).data('suprimir-foco-codigo')) return;
                $form.find('#NroRemito').focus().select();
            });

        $(document)
            .off('click.comprasPersonaNueva', '#btnNuevaPersonaDesdeBuscar')
            .on('click.comprasPersonaNueva', '#btnNuevaPersonaDesdeBuscar', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                if (esEmbebido(state)) return; // deshabilitado: compra embebida dentro de un modal (POS venta / Cta. Cte.)
                abrirCrearProveedorModal($form);
            });

        $(document)
            .off('submit.comprasPersonaNueva', '#formPersonaModal')
            .on('submit.comprasPersonaNueva', '#formPersonaModal', function (e) {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                e.preventDefault();
                var $formPersona = $(this);
                var $btn = $('#btnGuardarPersonaModal');
                $btn.prop('disabled', true);

                $.ajax({
                    url: state.config.urls.personaGuardarCrear,
                    type: 'POST',
                    data: $formPersona.serialize(),
                    success: function (resp) {
                        if (!resp || !resp.success) {
                            $('#personaModalError').removeClass('d-none').text((resp && resp.message) || 'No se pudo guardar la persona.');
                            $btn.prop('disabled', false);
                            return;
                        }
                        $('#modalPersonaCrearCompra').modal('hide');
                        setProveedor($form, { id: resp.idPersona, razon: resp.razonSocial, cuit: resp.cuit });
                        scheduleDraft($form);

                        var nombre = resp.razonSocial || 'La persona';
                        if (window.Swal && typeof window.Swal.fire === 'function') {
                            window.Swal.fire({
                                icon: 'success',
                                title: 'Persona agregada',
                                text: nombre + ' se creó correctamente y quedó como proveedor de la compra.',
                                timer: 2200,
                                timerProgressBar: true,
                                showConfirmButton: true,
                                confirmButtonText: 'OK'
                            }).then(function () {
                                $form.find('#NroRemito').focus().select();
                            });
                        } else {
                            $form.find('#NroRemito').focus().select();
                        }
                    },
                    error: function () {
                        $('#personaModalError').removeClass('d-none').text('No se pudo guardar la persona.');
                        $btn.prop('disabled', false);
                    }
                });
            });

        $(document)
            .off('input.comprasPersona', '#filtroPersona')
            .on('input.comprasPersona', '#filtroPersona', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                window.clearTimeout(state.personaTimer);
                state.personaTimer = window.setTimeout(function () {
                    cargarProveedores($form, $('#filtroPersona').val());
                }, 200);
            });

        $(document)
            .off('click.comprasPersona', '#tablaPersonas tr.fila-persona')
            .on('click.comprasPersona', '#tablaPersonas tr.fila-persona', function () {
                $('#tablaPersonas tr.fila-persona').removeClass('is-selected');
                $(this).addClass('is-selected');
            });

        $(document)
            .off('dblclick.comprasPersona', '#tablaPersonas tr.fila-persona')
            .on('dblclick.comprasPersona', '#tablaPersonas tr.fila-persona', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                var $row = $(this);
                setProveedor($form, {
                    id: $row.data('id'),
                    razon: $row.data('razon'),
                    cuit: $row.data('cuit')
                });
                $('#modalBuscarPersona').modal('hide');
                scheduleDraft($form);
            });

        $(document)
            .off('keydown.comprasPersona', '#filtroPersona')
            .on('keydown.comprasPersona', '#filtroPersona', function (e) {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                if (e.key === 'Enter') {
                    e.preventDefault();
                    var $target = $('#tablaPersonas tr.fila-persona.is-selected').first();
                    if (!$target.length) $target = $('#tablaPersonas tr.fila-persona').first();
                    if ($target.length) $target.trigger('dblclick');
                    return;
                }

                var digit = altDigitFromEvent(e);
                if (digit != null) {
                    e.preventDefault();
                    armarSupresionCaracterAlt();
                    var $rowDigit = $('#tablaPersonas tr.fila-persona').eq(digit - 1);
                    if ($rowDigit.length) $rowDigit.trigger('dblclick');
                }
            });

        $(document)
            .off('shown.bs.modal.comprasProducto', modalProductoSelector)
            .on('shown.bs.modal.comprasProducto', modalProductoSelector, function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                $(this).find('.js-buscar-producto-input').focus().select();
            });

        $form.on('click.compras', '#btnBuscarProducto', function () {
            abrirProductoModal($form);
        });

        $form.on('input.compras', '#txtCodigoProducto', function () {
            var codigo = $.trim($form.find('#txtCodigoProducto').val() || '');
            window.clearTimeout(state.productoTimer);
            if (!codigo) {
                clearProductoInputs($form);
                return;
            }
            state.productoTimer = window.setTimeout(function () {
                buscarProductoPorCodigo($form, codigo, false);
            }, 250);
        });

        $form.on('keydown.compras', '#txtCodigoProducto', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            var codigo = $.trim($form.find('#txtCodigoProducto').val() || '');
            if (!codigo) return;
            buscarProductoPorCodigo($form, codigo, true);
        });

        $form.on('keydown.compras', '#txtCantKgs', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            if (isContinuousProductMode($form)) {
                addLineaCorte($form);
                return;
            }
            $form.find('#txtPrecioKg').focus().select();
        });

        $form.on('keydown.compras', '#txtPrecioKg', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            focusNextAfterPrice($form);
        });

        $form.on('keydown.compras', '#txtDescRecargo', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            if ($form.find('#chkAplicarIva').is(':checked')) {
                $form.find('#txtIvaCompra').focus().select();
                return;
            }
            if ($form.find('#chkAplicarPrecioVentaMargen').is(':checked')) {
                if ($form.find('#optMargen').is(':checked')) {
                    $form.find('#txtMargen').focus().select();
                } else {
                    $form.find('#txtPrecioVenta').focus().select();
                }
                return;
            }
            $form.find('#btnAgregarLineaCorte').focus();
        });

        $form.on('keydown.compras', '#txtIvaCompra', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            focusNextAfterIva($form);
        });

        $form.on('keydown.compras', '#txtMargen, #txtPrecioVenta', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            $form.find('#btnAgregarLineaCorte').focus();
        });

        $form.on('keydown.compras', '#txtKgMedia', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            if (isContinuousMediaMode($form)) {
                addLineaMediaRes($form);
                return;
            }
            $form.find('#txtPrecioMedia').focus().select();
        });

        $form.on('keydown.compras', '#txtPrecioMedia', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            if (isContinuousMediaMode($form)) {
                $form.find('#txtKgMedia').focus().select();
                return;
            }
            $form.find('#btnAgregarLineaMediaRes').focus();
        });

        $(document)
            .off('input.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-input')
            .on('input.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-input', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                var filtro = $(this).val() || '';
                window.clearTimeout(state.productoTimer);
                state.productoTimer = window.setTimeout(function () {
                    cargarProductosModal($form, filtro);
                }, 200);
            });

        $(document)
            .off('click.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-row')
            .on('click.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-row', function () {
                $(state.config.modalProductoSelector).find('.js-buscar-producto-row').removeClass('is-selected');
                $(this).addClass('is-selected');
            });

        $(document)
            .off('dblclick.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-row')
            .on('dblclick.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-row', function () {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                seleccionarProductoDesdeModal($form, $(this));
            });

        $(document)
            .off('keydown.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-input')
            .on('keydown.comprasProductoModal', state.config.modalProductoSelector + ' .js-buscar-producto-input', function (e) {
                if (!$form.is(':visible')) return; // compra minimizada: los buscadores compartidos con el POS son del POS
                if (e.key === 'Enter') {
                    e.preventDefault();
                    var $modal = $(state.config.modalProductoSelector);
                    var $target = $modal.find('.js-buscar-producto-row.is-selected').first();
                    if (!$target.length) $target = $modal.find('.js-buscar-producto-row').first();
                    seleccionarProductoDesdeModal($form, $target);
                    return;
                }

                var digit = altDigitFromEvent(e);
                if (digit != null) {
                    e.preventDefault();
                    armarSupresionCaracterAlt();
                    var $modalDigit = $(state.config.modalProductoSelector);
                    var $rowDigit = $modalDigit.find('.js-buscar-producto-row').eq(digit - 1);
                    if ($rowDigit.length) seleccionarProductoDesdeModal($form, $rowDigit);
                }
            });

        $form.on('click.compras', '#btnAgregarLineaCorte', function () {
            addLineaCorte($form);
        });

        $form.on('keydown.compras', '#btnAgregarLineaCorte', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            addLineaCorte($form);
        });

        $form.on('click.compras', '#btnAgregarLineaMediaRes', function () {
            addLineaMediaRes($form);
        });

        $form.on('keydown.compras', '#btnAgregarLineaMediaRes', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            addLineaMediaRes($form);
        });

        // Corregir una linea (ver "Corregir una linea ya cargada"): lapiz de la fila, o tocar la fila misma.
        $form.on('click.compras', '[data-action="edit-line"]', function (e) {
            e.stopPropagation();
            var index = parseInt($(this).data('index'), 10);
            if (isNaN(index)) return;
            abrirEditorLinea($form, index);
        });

        $form.on('click.compras', '#tablaLineasCompra tbody tr[data-index]', function (e) {
            // Los botones de la fila (lapiz, tacho) tienen su propio handler.
            if ($(e.target).closest('button, a, input, label').length) return;
            var index = parseInt($(this).data('index'), 10);
            if (isNaN(index) || (state.editor && state.editor.index === index)) return;
            abrirEditorLinea($form, index);
        });

        $form.on('click.compras', '[data-action="editor-cancelar"]', function () {
            cerrarEditorLinea($form);
        });

        $form.on('click.compras', '[data-action="editor-aplicar"]', function () {
            aplicarEditorLinea($form);
        });

        $form.on('click.compras', '[data-action="editor-solo-esta"]', function () {
            confirmarCambioLinea($form, []);
        });

        $form.on('click.compras', '[data-action="editor-aplicar-marcadas"]', function () {
            var marcadas = [];
            $form.find('.compra-editor [data-sug-index]:checked').each(function () {
                marcadas.push(parseInt($(this).attr('data-sug-index'), 10));
            });
            confirmarCambioLinea($form, marcadas);
        });

        // El panel recuerda lo escrito (si se repinta, ej. al ordenar) y muestra el total de la linea en vivo.
        $form.on('input.compras', '#edtLineaCant, #edtLineaPrecio', function () {
            if (state.editor) {
                state.editor.cant = $form.find('#edtLineaCant').val();
                state.editor.precio = $form.find('#edtLineaPrecio').val();
                state.editor.error = '';
            }
            $form.find('#edtLineaError').text('');
            actualizarTotalEditor($form);
        });

        $form.on('change.compras', '.compra-editor [data-sug-index]', function () {
            if (state.editor) state.editor.marcados[$(this).attr('data-sug-index')] = this.checked;
        });

        // Enter aplica y Esc cierra. El Enter se corta aca: dentro del form dispararia el envio (guardar la compra).
        $form.on('keydown.compras', '.compra-editor', function (e) {
            if (e.key === 'Escape') {
                e.preventDefault();
                e.stopPropagation();
                cerrarEditorLinea($form);
                return;
            }
            if (e.key !== 'Enter' || e.altKey || e.ctrlKey) return;
            if ($(e.target).is('button')) return;
            e.preventDefault();
            e.stopPropagation();
            if (state.editor && state.editor.fase === 'sugerir') {
                $form.find('[data-action="editor-aplicar-marcadas"]').trigger('click');
            } else {
                aplicarEditorLinea($form);
            }
        });

        $form.on('click.compras', '[data-action="remove-line"]', function () {
            var index = parseInt($(this).data('index'), 10);
            if (isNaN(index)) return;
            // Quitar una linea corre los indices de las siguientes: el panel abierto se cierra.
            state.editor = null;
            state.lineas.splice(index, 1);
            renderLineas($form);
            rebuildHiddenInputs($form);
            capturarRespaldo('Compra', $form);
            scheduleDraft($form);
        });

        // Clic en un encabezado (#, Detalle, Codigo, Cantidad): ordena; otro clic en el mismo invierte.
        $form.on('click.compras', '#tablaLineasCompra thead [data-sort-key]', function (e) {
            e.preventDefault();
            var clave = String($(this).data('sort-key') || '');
            if (!clave) return;
            window.OrdenTabla.alternar(state, clave);
            // Otro orden = otra lectura: seguir desde el medio repetiria o saltearia lineas.
            if (state.lecturaVoz) state.lecturaVoz.terminar();
            renderLineas($form);
        });

        // Selector de orden del celular (#ordenLineasCompra): mismo estado que el encabezado "#" de desktop.
        $form.on('change.compras', '#ordenLineasCompra', function () {
            state.sortKey = 'orden';
            state.sortDirection = $(this).val() === 'asc' ? 'asc' : 'desc';
            if (state.lecturaVoz) state.lecturaVoz.terminar();
            renderLineas($form);
        });

        // Boton "Ajustes" del celular: abre/cierra las cajas de Desc./Recargo, IVA y Margen (solo se ocultan por CSS
        // en < 768px). Arranca cerrado y no se cierra solo al agregar, para cargar varias lineas con el mismo ajuste.
        $form.on('click.compras', '#btnToggleAjustesCompra', function () {
            var $grid = $form.find('#compraAjustesGrid');
            var abierto = !$grid.hasClass('compra-ajustes-abierto');
            $grid.toggleClass('compra-ajustes-abierto', abierto);
            $(this).attr('aria-expanded', abierto ? 'true' : 'false');
        });

        $form.on('submit.compras', function (e) {
            e.preventDefault();
            submitForm($form);
        });

        $form.on('input.compras change.compras', 'input, select, textarea', function () {
            scheduleDraft($form);
        });

        $form.on('click.compras', '#btnLimpiarBorrador', function () {
            if (!confirm('Se eliminará el borrador local de esta compra. ¿Continuar?')) return;
            clearDraft($form);
        });

        $form.on('click.compras', '#btnVerBorradoresCompras', function () {
            var state = getState($form);
            state.borradorGenerico && state.borradorGenerico.abrirModalBorradores();
        });

        $page.on('click.compras', '[data-action="restore-draft"]', function () {
            var draft = readDraft($form);
            if (!draft) return;
            applyDraft($form, draft);
            $page.find('#compraDraftBanner').addClass('d-none');
        });

        $page.on('click.compras', '[data-action="clear-draft"]', function () {
            clearDraft($form);
        });

        $(document)
            .off('keydown.comprasHotkeys')
            .on('keydown.comprasHotkeys', function (e) {
                if (!$form.length || !$form.is(':visible')) return;
                if (e.key === 'F9') {
                    e.preventDefault();
                    e.stopPropagation();
                    abrirProveedorModal($form);
                    return;
                }
                if (e.key === 'F10') {
                    e.preventDefault();
                    e.stopPropagation();
                    abrirProductoModal($form);
                    return;
                }

                if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat && String(e.key || '').toLowerCase() === 'enter') {
                    // Con un modal abierto, el backdrop bloquea el mouse pero no el teclado -- sin
                    // este chequeo el atajo dispara el boton primario de esta pantalla detras del modal.
                    if ($(".modal.show").length) return;
                    var $primaryAction = getPrimaryActionButton($form);
                    if (!$primaryAction.length || !$primaryAction.is(':visible') || $primaryAction.prop('disabled')) return;

                    e.preventDefault();
                    e.stopPropagation();
                    $primaryAction.trigger('click');
                    return;
                }

                if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && String(e.key || '').toLowerCase() === 'c') {
                    var $cancel = $form.find('#btnCancelarCompra');
                    if (!$cancel.length || !$cancel.is(':visible')) return;

                    e.preventDefault();
                    e.stopPropagation();
                    $cancel[0].click();
                }
            });
    }

    function normalizeLinea(linea) {
        return {
            tipoLinea: linea.TipoLinea || linea.tipoLinea || (linea.EsMediaRes ? 'MediaRes' : 'Corte'),
            idCorte: linea.IdCorte || linea.idCorte || 0,
            codigo: linea.Codigo || linea.codigo || '',
            corteNombre: linea.CorteNombre || linea.corteNombre || '',
            cantKgs: linea.CantKgs || linea.cantKgs || 0,
            precioKg: linea.PrecioKg || linea.precioKg || 0,
            precioVenta: linea.PrecioVenta || linea.precioVenta || 0,
            actualizarPrecioVenta: linea.ActualizarPrecioVenta === true || linea.actualizarPrecioVenta === true,
            margen: linea.Margen || linea.margen || 0,
            descRecargo: linea.DescRecargo || linea.descRecargo || 0,
            ivaCompra: linea.IvaCompra || linea.ivaCompra || 0,
            balanza: false,
            nroTropa: linea.NroTropa || linea.nroTropa || '',
            kgMedia: linea.KgMedia || linea.kgMedia || 0,
            precioMedia: linea.PrecioMedia || linea.precioMedia || 0,
            totalLinea: linea.TotalLinea || linea.totalLinea || ((linea.CantKgs || linea.cantKgs || 0) * (linea.PrecioKg || linea.precioKg || 0))
        };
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
            // Borrador de una compra ya guardada: se carga sobre esa compra. Embebida (POS, cuenta corriente) no se navega.
            urlRegistro: function (id) {
                var config = getState($form).config;
                return config.desdePos || config.modoModal ? null : config.urls.editarLayout + '?id=' + id;
            },
            obtenerCantLineas: function () { return (getState($form).lineas || []).filter(function (l) { return !!l; }).length; },
            obtenerResumen: function () {
                var state = getState($form);
                var proveedor = ($form.find('#razonSocial').val() || '').trim();
                var total = 0;
                (state.lineas || []).forEach(function (l) { if (l) total += toNumber(l.totalLinea); });
                var lineas = (state.lineas || []).filter(function (l) { return !!l; }).length;
                var partes = [];
                if (proveedor) partes.push(proveedor);
                partes.push(lineas + (lineas === 1 ? ' línea' : ' líneas'));
                if (total > 0) partes.push('$ ' + formatNumber(total));
                return partes.join(' — ');
            },
            hayFormularioCargado: function () { return (getState($form).lineas || []).some(function (l) { return !!l; }); },
            finalizando: function () { return getState($form).saving === true; },
            aplicarPayload: function (payload, clientId, idRegistro) { applyDraft($form, payload); },
            renderizarLineas: function (payload) {
                var lineas = (payload && payload.lineas) || [];
                return lineas.filter(function (l) { return !!l; }).map(function (l) {
                    var cant = toNumber(l.cantKgs) > 0 ? toNumber(l.cantKgs) : toNumber(l.kgMedia);
                    return { codigo: l.codigo, producto: l.corteNombre, cantidad: formatNumber(cant) + ' kg' };
                });
            }
        });
    }

    function initState($form, config) {
        var state = buildState(config);
        state.lineas = $.isArray(config.initialLines) ? $.map(config.initialLines, function (linea) { return normalizeLinea(linea); }) : [];
        setState($form, state);
        state.borradorGenerico = crearBorradorGenerico($form, config.borradorGenerico);
        state.vigia = state.borradorGenerico ? crearVigiaCambios($form) : null;
        // Sin borrador en servidor la copia es la de esta PC: se registra para poder verificarla si se corta la conexion.
        state.copiaLocal = state.borradorGenerico || !window.BorradorGenerico ? null : window.BorradorGenerico.crearCopiaLocal({
            modulo: 'COMPRA',
            cantLineas: function () { return (state.lineas || []).filter(function (l) { return !!l; }).length; },
            ultimo: function () { var l = (state.lineas || []).filter(function (x) { return !!x; }).pop(); return l ? (l.corteNombre || '') : ''; },
            registroGuardado: function () { return state.config.esEdicion === true; }
        });
        syncTipoPanels($form);
        syncPriceHelpers($form, 'init');
        syncContinuousProductState($form);
        syncContinuousMediaState($form);
        renderLineas($form);
        rebuildHiddenInputs($form);
        syncPrimaryAction($form);

        if (state.borradorGenerico) {
            state.borradorGenerico.actualizarBadgeInicial();
        } else {
            var draft = readDraft($form);
            if (draft) {
                $form.closest('.compra-page').find('#compraDraftBanner').removeClass('d-none');
            }
        }
    }

    window.ComprasUI = window.ComprasUI || {
        init: function (config) {
            var $form = $(config && config.formSelector ? config.formSelector : '#formCompra');
            if (!$form.length) return;

            // Cta. Cte. (origen=modal): el buscador de producto de una apertura anterior quedo re-parentado
            // en <body> y su id se repetiria con el de esta carga -- se descarta antes de inicializar.
            if (config && config.modoModal) {
                $('body > #modalBuscarProductoCompra').remove();
            }

            initState($form, config || {});
            initPrecioMask($form);
            bindEvents($form);
            initLecturaVoz($form);
            initScanner($form);
            bindMensajeAltaProducto();
            var vigia = getState($form).vigia;
            if (vigia) vigia.fotografiar();
        }
    };

    window.ComprasUI.syncPrimaryAction = syncPrimaryAction;

    // Borrador de una compra guardada que se eligio en «Compras sin guardar» (ver borrador-generico.js): iniciar al terminar de armar la
    // pantalla, recuperar al habilitarse la edicion.
    window.ComprasUI.iniciarBorradorPedido = function (formSelector) {
        var $form = $(formSelector || '#formCompra');
        var state = $form.length ? getState($form) : null;
        if (state && state.borradorGenerico) state.borradorGenerico.iniciarPedido($form.find('#btnHabilitarEdicionCompra').get(0));
    };
    window.ComprasUI.recuperarBorradorPedido = function ($form) {
        var state = getState($form);
        // Diferido: edit-readonly.js marca el formulario como limpio al terminar de habilitarlo, y lo recuperado es trabajo sin guardar.
        if (state && state.borradorGenerico) window.setTimeout(state.borradorGenerico.recuperarPedido, 0);
    };

    // Pantalla dividida / ventana independiente (2026-11-21, docs/DECISIONS.md "Pantalla dividida: «Dividir pantalla» deja un panel vacío..."):
    // una compra NUEVA a medio cargar viaja a otro documento sin el cartel «Salir sin guardar». Reusa buildDraft/applyDraft (el mismo borrador de
    // siempre) y el clientId del borrador en servidor, asi hay UN solo borrador a traves del viaje (igual que Movimientos/Stock/Elaborados).
    // Se llama DESPUES de EditPageGuard.init: asi lo aplicado cuenta como cambio sin guardar en la pantalla de destino. Solo pantalla completa
    // (el modal del POS y el de Cta. Cte. no pasan por aca). Una compra existente no viaja: se recarga del servidor.
    window.ComprasUI.registrarTraspaso = function (formSelector, idUsuario) {
        var $form = $(formSelector || '#formCompra');
        if (!$form.length || !window.DocumentoAbierto || typeof window.DocumentoAbierto.registrarTraspaso !== 'function') return;
        var state = getState($form);
        if (!state) return;

        window.DocumentoAbierto.registrarTraspaso({
            modulo: 'compras-editar',
            idUsuario: idUsuario,
            esAlta: function () { return !state.config.esEdicion; },
            obtenerPaquete: function () {
                var conServidor = state.borradorGenerico && state.borradorGenerico.estaHabilitado();
                return { draft: buildDraft($form), clientId: conServidor ? state.borradorGenerico.getClientId() : null };
            },
            aplicarPaquete: function (paquete) {
                if (!paquete || !paquete.draft) throw new Error('El paquete de la compra no trae borrador.');
                // Se toma el clientId del borrador en servidor: la pagina de origen se va y no deben quedar dos borradores.
                if (paquete.clientId && state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                    state.borradorGenerico.adoptarClientId(paquete.clientId);
                }
                applyDraft($form, paquete.draft);
                $form.closest('.compra-page').find('#compraDraftBanner').addClass('d-none');
            },
            // Esta pagina entrego su trabajo: se frena todo lo que guarda y se deja salir sin el aviso del navegador.
            alCeder: function () {
                window.clearTimeout(state.draftTimer);
                if (state.borradorGenerico) {
                    state.borradorGenerico.soltar();   // sin avisar al servidor: la pagina de destino retoma el mismo borrador
                } else {
                    clearDraft($form);   // el borrador local ya lo guarda la de destino en su clave: este quedaria como uno viejo que ofrecer
                }
                var api = $form.data('editPageGuardApi');
                if (api && typeof api.allowNavigation === 'function') api.allowNavigation();
                if (typeof window.desactivarProteccionSalida === 'function') window.desactivarProteccionSalida();
                else window.__protegerSalida = false;
            }
        });
    };

    // Descarte explicito de la compra en curso del POS ("Descartar" de #modalCompraPOS): corta el latido/guardado del borrador y borra el
    // respaldo local, sin guardar nada. No toca el borrador del servidor: queda con el ciclo normal (sin latido pasa a "interrumpido").
    // TODO(claude): definir si descartar desde el POS debe cerrar tambien el borrador en el servidor (hoy descartar pide motivo y avisa al
    // administrador, ver BorradoresGenericoController.DescartarBorrador, y trabaja por id de borrador, no por clientId).
    window.ComprasUI.liberar = function (formSelector) {
        var $form = $(formSelector || '#formCompra');
        if (!$form.length) return;
        var state = getState($form);
        if (state && state.borradorGenerico) state.borradorGenerico.soltar();
        clearDraft($form);
    };
})(window, window.jQuery);
