(function () {
    function showAlert(icon, title, text) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            Swal.fire({ icon: icon, title: title, text: text });
        } else {
            alert(text);
        }
    }

    function permitirSalidaSinAdvertencia() {
        var guardApi = $('#formIngresoRapidoElaborado').data('editPageGuardApi');
        if (guardApi && typeof guardApi.allowNavigation === 'function') {
            guardApi.allowNavigation();
        }
        if (typeof window.desactivarProteccionSalida === 'function') {
            window.desactivarProteccionSalida();
        } else {
            window.__protegerSalida = false;
        }
    }

    function showSuccessAndRedirect(message, redirectUrl, esDesarme) {
        var destination = redirectUrl || '/Elaborados';
        permitirSalidaSinAdvertencia();

        // Carga abierta dentro del POS (2026-11-18): al cerrar el aviso se le avisa al POS (VentanaTrabajo.cerrarVentana) en lugar de ir al listado.
        // Fuera del POS devuelve false y queda el flujo de siempre (ir al listado).
        var irADestino = function () {
            var irAlListado = function () { window.location.href = destination; };
            if (window.VentanaTrabajo && window.VentanaTrabajo.cerrarVentana(irAlListado)) return;
            irAlListado();
        };

        if (window.Swal && typeof window.Swal.fire === 'function') {
            Swal.fire({
                icon: 'success',
                title: esDesarme ? 'Desarme guardado correctamente' : 'Ingreso rápido guardado correctamente',
                text: message || 'El movimiento se guardó correctamente.',
                timer: 2000,
                timerProgressBar: true,
                showConfirmButton: true,
                confirmButtonText: 'OK',
                allowOutsideClick: false,
                returnFocus: false
            }).then(irADestino);
            return;
        }

        window.setTimeout(irADestino, 2000);
    }

    function parseDecimal(value) {
        if (value === null || value === undefined) return { ok: false, value: 0 };
        var text = String(value).trim();
        if (!text) return { ok: false, value: 0 };

        text = text.replace(/\s/g, '');
        var lastComma = text.lastIndexOf(',');
        var lastDot = text.lastIndexOf('.');
        var decimalSep = '';

        if (lastComma >= 0 && lastDot >= 0) decimalSep = lastComma > lastDot ? ',' : '.';
        else if (lastComma >= 0) decimalSep = ',';
        else if (lastDot >= 0) decimalSep = '.';

        var decimalIndex = decimalSep ? text.lastIndexOf(decimalSep) : -1;
        var normalized = '';

        for (var i = 0; i < text.length; i++) {
            var ch = text.charAt(i);
            if (ch >= '0' && ch <= '9') normalized += ch;
            else if ((ch === ',' || ch === '.') && i === decimalIndex) normalized += '.';
            else if (ch === '-' && normalized.length === 0) normalized += ch;
        }

        if (!normalized || normalized === '-' || normalized === '.' || normalized === '-.') {
            return { ok: false, value: 0 };
        }

        var n = parseFloat(normalized);
        return { ok: !isNaN(n), value: isNaN(n) ? 0 : n };
    }

    function toFloat(value) {
        return parseDecimal(value).value;
    }

    function formatKg(value) {
        return toFloat(value).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    }

    function autoResizeTextarea($textarea) {
        if (!$textarea || !$textarea.length) return;
        $textarea.css('height', 'auto');
        $textarea.css('height', $textarea.get(0).scrollHeight + 'px');
    }

    function formatDinero(value) {
        return toFloat(value).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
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
            raw: data || null
        };
    }

    function balanzaConectadaDesdePayload(data) {
        return normalizarBalanzaPayload(data).conectada === true;
    }

    // Quita tildes y pasa a minusculas para que "chicharron" encuentre "Chicharrón".
    function normalizarTexto(value) {
        return String(value || '').normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase();
    }

    // Marca con <mark> la primera coincidencia de `termino` dentro de `texto`. Devuelve nodos DOM (no HTML) para
    // no inyectar el nombre del producto como marcado. `termino` ya viene normalizado; como normalizar no cambia
    // el largo de la cadena para letras con tilde precompuestas, los indices valen sobre el texto original.
    function resaltarEn(elemento, texto, termino) {
        var $el = $(elemento);
        var idx = termino ? normalizarTexto(texto).indexOf(termino) : -1;
        if (idx < 0) {
            $el.text(texto);
            return;
        }
        $el.empty()
            .append(document.createTextNode(texto.substring(0, idx)))
            .append($('<mark>').text(texto.substring(idx, idx + termino.length)))
            .append(document.createTextNode(texto.substring(idx + termino.length)));
    }

    function initLista() {
        var $page = $('[data-elaborados-page="ingreso-rapido-lista"]');
        if (!$page.length) return;

        var $rows = $('#grillaIngresoRapido .js-rapido-row');
        var $filtro = $('#filtroRapidoTexto');
        var $sinResultados = $('#sinResultadosRapidos');
        var $contador = $('#contadorRapidos');
        var $grilla = $('#grillaIngresoRapido');
        var visibles = [];   // tarjetas que cumplen el filtro, en orden de pantalla
        var activo = 0;      // indice (dentro de `visibles`) de la tarjeta resaltada: es la que abre Enter

        function pintarActivo() {
            $rows.removeClass('rapido-activa');
            if (visibles.length) {
                var $actual = $(visibles[activo]).addClass('rapido-activa');
                // Mantener a la vista la tarjeta resaltada cuando se navega con flechas por una lista larga.
                if ($actual[0] && $actual[0].scrollIntoView) $actual[0].scrollIntoView({ block: 'nearest' });
            }
        }

        function aplicarFiltro() {
            var bruto = ($filtro.val() || '').trim();
            var texto = normalizarTexto(bruto);
            visibles = [];

            $rows.each(function () {
                var $row = $(this);
                var codigo = String($row.data('codigo') || '');
                var producto = String($row.data('producto') || '');
                var visible = !texto || normalizarTexto(codigo).indexOf(texto) >= 0 || normalizarTexto(producto).indexOf(texto) >= 0;

                $row.toggleClass('d-none', !visible);
                if (visible) {
                    visibles.push(this);
                    resaltarEn($row.find('.js-rapido-nombre'), producto, texto);
                    resaltarEn($row.find('.js-rapido-cod'), codigo, texto);
                }
            });

            activo = 0; // al cambiar el filtro el resaltado vuelve al primero: Enter abre siempre "el primero"
            $sinResultados.toggleClass('d-none', visibles.length > 0);
            $('#sinResultadosRapidosTexto').text(bruto);
            $contador.text(visibles.length + ' de ' + $rows.length);
            pintarActivo();
        }

        // Cantidad de columnas reales de la grilla (cambia con el ancho): las flechas arriba/abajo saltan una fila.
        function columnasGrilla() {
            var plantilla = window.getComputedStyle($grilla[0]).gridTemplateColumns || '';
            return Math.max(1, plantilla.split(' ').filter(Boolean).length);
        }

        function abrirActivo() {
            if (!visibles.length) return;
            var href = $(visibles[activo]).attr('href');
            if (href) window.location.href = href;
        }

        $filtro.on('input', aplicarFiltro);
        $filtro.on('keydown', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                abrirActivo();
            } else if (e.key === 'Escape') {
                e.preventDefault();
                $filtro.val('');
                aplicarFiltro();
            } else if (e.key === 'ArrowRight' || e.key === 'ArrowLeft' || e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                if (!visibles.length) return;
                e.preventDefault();
                var paso = e.key === 'ArrowRight' ? 1 : e.key === 'ArrowLeft' ? -1 : (e.key === 'ArrowDown' ? columnasGrilla() : -columnasGrilla());
                activo = Math.max(0, Math.min(visibles.length - 1, activo + paso));
                pintarActivo();
            }
        });
        // Enter sobre una tarjeta enfocada con Tab ya lo resuelve el navegador (es un enlace). Al pasar el mouse
        // por una tarjeta el resaltado la sigue, para que no haya dos tarjetas "marcadas" a la vez.
        $rows.on('mouseenter', function () {
            var pos = visibles.indexOf(this);
            if (pos >= 0 && pos !== activo) {
                activo = pos;
                pintarActivo();
            }
        });
        aplicarFiltro();
        window.setTimeout(function () { $filtro.trigger('focus'); }, 40);

        var successAlert = document.getElementById('elaboradosSuccessAlert');
        if (successAlert) {
            window.setTimeout(function () {
                $(successAlert).alert('close');
            }, 3200);
        }
    }

    function initEdicion() {
        var $page = $('[data-elaborados-page="ingreso-rapido-edicion"]');
        if (!$page.length) return;

        var config = window.elaboradosIngresoRapidoConfig || {};
        var state = {
            formula: $.isArray(config.initialFormula) ? config.initialFormula.slice() : [],
            // Formula secreta (2026-10-04): formulaSecreta = el elaborado tiene formula secreta;
            // formulaOculta = ahora mismo no se muestra (hasta el re-login). Con formulaOculta la formula
            // NO esta en state.formula: el servidor la calcula y la descuenta al guardar.
            formulaSecreta: config.formulaSecreta === true,
            formulaOculta: config.formulaOculta === true,
            guardando: false,
            balanzaDisponible: false,
            balanzaClientStarted: false,
            balanzaUltimaLectura: null,
            balanzaDesactivadaManual: false,
            // Borrador en servidor (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/
            // Embutidos"): esta pantalla nunca tuvo resguardo local (ni localStorage ni
            // CapturaRespaldo) -- se cubre solo con el borrador en servidor, sin sumar local nuevo
            // (decision explicita: el pedido es reemplazar lo local existente por Postgres en las
            // otras 4 pantallas, no agregar local donde nunca lo hubo). null si esta deshabilitado:
            // en SQL Server esta pantalla sigue sin ningun resguardo, igual que hoy.
            borradorGenerico: null,
            // Costeo (efimero, solo Usuario.Admin, ver docs del pedido 2026-09-21): cache de
            // precio de compra/venta por idCorte.
            costoCache: {},
            costoFetching: {},
            precioVentaSugerido: 0,
            // Interruptor de costeo (pedido 2026-09-22): apagado por defecto, el Admin lo activa
            // a proposito antes de ver precios/costos.
            mostrarCosteo: false
        };
        state.borradorGenerico = crearBorradorGenerico(config.borradorGenerico);
        // Si hay algo para resguardar (vigilarCambios, borrador-generico.js); null sin borrador en servidor.
        state.vigia = state.borradorGenerico ? crearVigiaCambios() : null;

        var $form = $('#formIngresoRapidoElaborado');
        var $cantidad = $('#CantidadRapida');
        var $tabla = $('#tablaFormulaRapida tbody');
        var $total = $('#lblTotalFormulaRapida');
        var $balanza = $('#chkBalanzaRapido');
        // Taras de balanza (app/tara-carga.js): aviso y advertencia antes de guardar. Esta pantalla no pesa lineas (las de la
        // formula se calculan), asi que no queda tara guardada.
        var tara = window.CarnisysTaraCarga
            ? window.CarnisysTaraCarga.create({ campo: '#CantidadRapida', carga: 'de la carga', onConfirmar: function () { $form.trigger('submit'); } })
            : null;
        var $alertaBalanza = $('#alertaBalanzaRapido');
        var $receta = $('#RecetaRapido');

        function esAccionVisible($button) {
            return !!($button && $button.length && !$button.prop('disabled') && !$button.hasClass('d-none'));
        }

        function getPrimaryActionButton() {
            var $modify = $('#btnHabilitarEdicionIngresoRapido');
            var $save = $('#btnGuardarIngresoRapido');

            if (esAccionVisible($modify)) return $modify;
            if (esAccionVisible($save)) return $save;
            return $();
        }

        function syncPrimaryAction() {
            var esEdicion = (parseInt($form.find('input[name="IdEmbutido"]').val(), 10) || 0) > 0;
            if (!esEdicion) return;

            var $modify = $('#btnHabilitarEdicionIngresoRapido');
            var $save = $('#btnGuardarIngresoRapido');
            if (!$modify.length || !$save.length) return;

            var readOnly = $form.hasClass('edit-readonly-active');

            if (readOnly) {
                $modify
                    .html('<i class="fas fa-edit mr-1"></i> Modificar')
                    .toggleClass('d-none', false)
                    .attr('title', 'Modificar (Alt+Enter)');

                $save
                    .toggleClass('d-none', true)
                    .attr('title', 'Guardar elaborado (Alt+Enter)');
                return;
            }

            $modify.toggleClass('d-none', true);
            $save
                .toggleClass('d-none', false)
                .attr('title', 'Guardar elaborado (Alt+Enter)');
        }

        function esPesable() {
            return config.esPesable === true || config.esPesable === 'true';
        }

        function syncCantidadReadonly() {
            $cantidad.prop('readonly', !!(esPesable() && $balanza.is(':checked') && state.balanzaDisponible && !state.balanzaDesactivadaManual) || !!config.esAnulado);
        }

        function renderBalanzaStatus(payload) {
            if (window.CarnisysBalanzaUtils && typeof window.CarnisysBalanzaUtils.renderStatus === 'function') {
                window.CarnisysBalanzaUtils.renderStatus('#estadoBalanzaRapido', '#barraBalanzaRapido', payload);
            }
        }

        function syncBalanzaStatusVisibility() {
            $('#balanzaStatusWrapRapido').toggle(!!$balanza.is(':checked'));
        }

        // Corte automatico: la balanza se cae con la lectura activa. Se destilda (el 'change' pasa a manual y vacia Cantidad) y se avisa.
        // Exige 2 chequeos consecutivos sin conexion para no cortar por un solo poll fallido del agente local.
        var chequeosSinConexion = 0;
        var huboConexion = false;
        function registrarChequeoBalanza(conectada) {
            // El aviso de corte solo aparece si en algun momento desde que se abrio la pantalla hubo lectura de la balanza (huboConexion no se reinicia); el check puede venir tildado de entrada sin balanza.
            if (conectada) {
                chequeosSinConexion = 0;
                huboConexion = true;
                return;
            }
            if (!$balanza.is(':checked') || state.balanzaDesactivadaManual) {
                chequeosSinConexion = 0;
                return;
            }
            if (!huboConexion) return;
            chequeosSinConexion += 1;
            if (chequeosSinConexion < 2) return;

            $balanza.prop('checked', false).trigger('change');
            $alertaBalanza.removeClass('d-none').text('Se perdió la conexión con la balanza. Cargue la cantidad a mano o vuelva a activarla con *.');
            $cantidad.focus().select();
        }

        // Deja Cantidad vacia y recalcula la formula / guarda el borrador (lo usan el * sin balanza y el desactivar).
        function vaciarCantidad() {
            $cantidad.val('');
            recalcularFormula();
            state.borradorGenerico && state.borradorGenerico.programarGuardado();
        }

        function aplicarLecturaBalanza(payload) {
            var normalized = normalizarBalanzaPayload(payload);
            state.balanzaDisponible = normalized.conectada === true;
            state.balanzaUltimaLectura = normalized;
            renderBalanzaStatus(payload);
            syncCantidadReadonly();
            registrarChequeoBalanza(normalized.conectada === true);
            // 2026-12-11: con la balanza conectada la tara se detecta y se muestra siempre, use o no la balanza para los kilos.
            if (tara) {
                tara.lectura(normalized);
                if (usaBalanza()) tara.avisarAlPesar(String(config.idCorte || ''));
            }

            if (!esPesable() || !$balanza.is(':checked') || state.balanzaDesactivadaManual) {
                return;
            }

            if (normalized.conectada) $alertaBalanza.addClass('d-none').text('');
            mostrarPesoVigente();
        }

        // Con la balanza activa Cantidad muestra SOLO la lectura vigente (CarnisysBalanza.lecturaVigente): si la balanza no responde,
        // el agente se traba o la lectura tiene error, el ultimo peso deja de verse al vencer en vez de quedar pegado (2026-11-20).
        // Solo recalcula y guarda borrador si el valor cambio (antes se hacia en cada poll de 250 ms).
        function mostrarPesoVigente() {
            var vigente = window.CarnisysBalanza ? window.CarnisysBalanza.lecturaVigente() : null;
            var texto = vigente ? (vigente.pesoDisplay || vigente.pesoTexto || formatKg(vigente.peso)) : '';
            if ($cantidad.val() === texto) return;
            $cantidad.val(texto);
            recalcularFormula();
            state.borradorGenerico && state.borradorGenerico.programarGuardado();
        }

        // La cantidad sale de la balanza: elaborado pesable y tilde activo (no desactivado a mano).
        function usaBalanza() {
            return !!(window.CarnisysBalanza && esPesable() && $balanza.is(':checked') && !state.balanzaDesactivadaManual);
        }

        // Con la balanza activa exige lectura vigente, estable y > 0, y deja en Cantidad exactamente ese peso. Devuelve el mensaje de
        // error o '' (docs/DECISIONS.md "Balanza: lectura vigente", 2026-11-20).
        function validarPesoBalanza() {
            if (!usaBalanza()) return '';
            var chequeo = window.CarnisysBalanza.validarParaAgregar();
            if (!chequeo.ok) {
                mostrarPesoVigente();
                return chequeo.mensaje;
            }
            $cantidad.val(chequeo.lectura.pesoTexto || formatKg(chequeo.lectura.peso));
            recalcularFormula();
            return '';
        }

        function aplicarStatusBalanza(payload) {
            var normalized = normalizarBalanzaPayload(payload);
            state.balanzaDisponible = normalized.conectada === true;
            renderBalanzaStatus(payload);
            syncCantidadReadonly();
            registrarChequeoBalanza(normalized.conectada === true);
        }

        // Costeo (solo Usuario.Admin): busca (y cachea por idCorte) el precio de compra mas
        // reciente y el precio de venta actual del ingrediente, y lo aplica a toda linea de ese
        // producto que el usuario no haya editado a mano. Mismo mecanismo que Formula/Carga.
        function asegurarCostoIngrediente(idCorte) {
            if (!config.esAdmin || !idCorte || !config.obtenerPrecioCompraUrl) return;
            if (state.costoCache[idCorte]) {
                aplicarCostoCacheALineas(idCorte);
                return;
            }
            if (state.costoFetching[idCorte]) return;
            state.costoFetching[idCorte] = true;

            $.get(config.obtenerPrecioCompraUrl, { idCorte: idCorte }).done(function (resp) {
                var encontrado = !!(resp && resp.encontrado);
                state.costoCache[idCorte] = {
                    precioCompra: encontrado ? toFloat(resp.precioCompra) : 0,
                    precioVenta: resp ? toFloat(resp.precioVenta) : 0,
                    sinReferencia: !encontrado
                };
                delete state.costoFetching[idCorte];
                aplicarCostoCacheALineas(idCorte);
                renderFormula();
            });
        }

        function aplicarCostoCacheALineas(idCorte) {
            var datos = state.costoCache[idCorte];
            if (!datos) return;

            state.formula.forEach(function (l) {
                if (parseInt(l.IdCorte, 10) !== idCorte || l.CostoManual) return;
                l.FuenteCosto = l.FuenteCosto || 'compra';
                l.PrecioCompra = datos.precioCompra;
                l.PrecioVenta = datos.precioVenta;
                l.SinReferenciaCompra = datos.sinReferencia;
                l.PrecioCosto = l.FuenteCosto === 'venta' ? datos.precioVenta : datos.precioCompra;
            });
        }

        function renderCostoCeldaProduccion(linea, index) {
            var fuente = linea.FuenteCosto || 'compra';
            var costoLinea = toFloat(linea.PrecioCosto) * Math.abs(toFloat(linea.Kgs));
            var soloLectura = !!config.esAnulado;

            var html = '<td class="text-right produccion-costo-cell' + (state.mostrarCosteo ? '' : ' d-none') + '">';
            html += '<div class="btn-group btn-group-toggle btn-block mb-1" role="group">';
            html += '<button type="button" class="btn btn-sm ' + (fuente === 'compra' ? 'btn-primary' : 'btn-outline-secondary') + ' js-fuente-costo-produccion" data-index="' + index + '" data-fuente="compra"' + (soloLectura ? ' disabled' : '') + '>Compra</button>';
            html += '<button type="button" class="btn btn-sm ' + (fuente === 'venta' ? 'btn-primary' : 'btn-outline-secondary') + ' js-fuente-costo-produccion" data-index="' + index + '" data-fuente="venta"' + (soloLectura ? ' disabled' : '') + '>Venta</button>';
            html += '</div>';
            html += '<div class="input-group input-group-sm justify-content-end mb-1">';
            html += '<div class="input-group-prepend"><span class="input-group-text">$</span></div>';
            html += '<input type="text" class="form-control form-control-sm text-right js-precio-costo-produccion solo-decimal" style="max-width:100px" inputmode="decimal" data-index="' + index + '" value="' + (linea.PrecioCosto ? formatDinero(linea.PrecioCosto) : '') + '"' + (soloLectura ? ' readonly' : '') + ' />';
            html += '</div>';
            if (fuente === 'compra' && linea.SinReferenciaCompra) {
                html += '<span class="badge badge-warning d-block">Sin referencia</span>';
            } else {
                html += '<small class="text-muted d-block">$ ' + formatDinero(costoLinea) + '</small>';
            }
            html += '</td>';
            return html;
        }

        // Costo total = suma de costos de linea (en Kgs reales, en valor absoluto para que el
        // desarme -- Kgs negativos -- de un costo informativo igual que la carga normal, sin
        // cambiar de signo). Costo unitario = costo total / cantidad a elaborar (abs).
        function recalcularCosteoProduccion() {
            if (!config.esAdmin) return;

            var costoTotal = 0;
            state.formula.forEach(function (l) { costoTotal += toFloat(l.PrecioCosto) * Math.abs(toFloat(l.Kgs)); });

            var cantidadTotal = Math.abs(toFloat($cantidad.val()));
            var costoUnitario = cantidadTotal > 0 ? (costoTotal / cantidadTotal) : 0;
            var margen = toFloat($('#txtMargenRapido').val());
            var sugerido = costoUnitario > 0 ? costoUnitario * (1 + margen / 100) : 0;
            state.precioVentaSugerido = sugerido;

            var precioActual = toFloat(config.precioActualElaborado);
            $('#lblCostoTotalRapido').text('$ ' + formatDinero(costoTotal));
            $('#lblCostoUnitarioRapido').text('$ ' + formatDinero(costoUnitario));
            $('#lblPrecioActualRapido').text('$ ' + formatDinero(precioActual));
            $('#lblPrecioVentaSugeridoRapido').text('$ ' + formatDinero(sugerido));

            var diferencia = sugerido - precioActual;
            var diferenciaPct = precioActual > 0 ? (diferencia / precioActual * 100) : 0;
            var $diferencia = $('#lblDiferenciaPrecioRapido');
            $diferencia.text((diferencia >= 0 ? '+' : '') + '$ ' + formatDinero(diferencia) + ' (' + (diferencia >= 0 ? '+' : '') + formatDinero(diferenciaPct) + '%)');
            $diferencia.toggleClass('text-success', diferencia >= 0).toggleClass('text-danger', diferencia < 0);

            var idElaborado = parseInt($form.find('input[name="IdElaborado"]').val(), 10) || 0;
            var puedeAplicar = costoTotal > 0 && sugerido > 0 && idElaborado > 0 && !config.esAnulado;
            $('#btnAplicarPrecioRapido').prop('disabled', !puedeAplicar);
        }

        function renderFormula() {
            var html = '';
            var total = 0;

            if (state.formulaOculta) {
                // Formula secreta oculta: no se pinta ninguna fila (ni mensaje de "sin formula").
                html = '';
            } else if (!state.formula.length) {
                html = '<tr><td colspan="' + (config.esAdmin ? 4 : 3) + '" class="text-center text-muted">El elaborado no tiene fórmula cargada.</td></tr>';
            } else {
                state.formula.forEach(function (item, index) {
                    total += toFloat(item.Kgs);
                    if (config.esAdmin) asegurarCostoIngrediente(parseInt(item.IdCorte, 10) || 0);
                    html += '<tr>'
                        + '<td>' + item.Producto + '<input type="hidden" name="Formula[' + index + '].IdCorte" value="' + (item.IdCorte || 0) + '" /><input type="hidden" name="Formula[' + index + '].Codigo" value="' + (item.Codigo || 0) + '" /><input type="hidden" name="Formula[' + index + '].Producto" value="' + $('<div>').text(item.Producto || '').html() + '" /><input type="hidden" name="Formula[' + index + '].Porcentaje" value="' + toFloat(item.Porcentaje).toString().replace('.', ',') + '" /><input type="hidden" name="Formula[' + index + '].AgregarAuto" value="' + (item.AgregarAuto ? 'true' : 'false') + '" /><input type="hidden" name="Formula[' + index + '].Kgs" value="' + toFloat(item.Kgs).toString().replace('.', ',') + '" /></td>'
                        + '<td class="text-right">' + formatKg(item.Porcentaje) + '</td>'
                        + '<td class="text-right">' + formatKg(item.Kgs) + '</td>'
                        + (config.esAdmin ? renderCostoCeldaProduccion(item, index) : '')
                        + '</tr>';
                });
            }

            $tabla.html(html);
            $total.text(formatKg(total));
            recalcularCosteoProduccion();
        }

        function recalcularFormula() {
            var parsed = parseDecimal($cantidad.val());
            var cantidad = parsed.ok ? Math.abs(parsed.value) : 0;
            if (config.esDesarme) cantidad *= -1;

            state.formula = state.formula.map(function (item) {
                var copy = $.extend({}, item);
                copy.Kgs = Math.round((0.01 * cantidad * toFloat(copy.Porcentaje)) * 1000) / 1000;
                return copy;
            });

            renderFormula();
        }

        function verificarBalanza(callback) {
            if (!window.CarnisysBalanza) {
                state.balanzaDisponible = false;
                renderBalanzaStatus(null);
                syncCantidadReadonly();
                if (typeof callback === 'function') callback(false);
                return;
            }

            if (!state.balanzaClientStarted) {
                state.balanzaClientStarted = true;
                window.CarnisysBalanza.start({
                    baseUrl: 'http://127.0.0.1:5100',
                    pantalla: 'elaborados',
                    statusIntervalMs: 3000,
                    pesoIntervalMs: 250,
                    onStatus: function (data) {
                        aplicarStatusBalanza(data);
                    },
                    onPeso: function (data) {
                        aplicarLecturaBalanza(data);
                    },
                    onPesoFondo: function (data) {
                        if (tara) tara.lecturaFondo(data);
                    },
                    onError: function () {
                        state.balanzaDisponible = false;
                        renderBalanzaStatus(null);
                        syncCantidadReadonly();
                        // Sin registrarChequeoBalanza aca: cuando falla el /status el cliente llama a onStatus Y a onError, y se contaria doble (el corte exigiria 1 solo chequeo).
                    }
                });
            }

            window.CarnisysBalanza.leerAhora().then(function (data) {
                state.balanzaDisponible = balanzaConectadaDesdePayload(data);
                aplicarLecturaBalanza(data);
                if (typeof callback === 'function') callback(state.balanzaDisponible, data);
            }).catch(function () {
                state.balanzaDisponible = false;
                renderBalanzaStatus(null);
                syncCantidadReadonly();
                if (typeof callback === 'function') callback(false);
            });
        }

        function verificarBalanzaInicial() {
            if (!esPesable()) {
                state.balanzaDesactivadaManual = true;
                $balanza.prop('checked', false);
                // Cantidad no se toca: en un registro guardado es el dato que se vino a ver o corregir (en uno nuevo ya viene vacia).
                syncCantidadReadonly();
                window.setTimeout(function () {
                    $cantidad.focus().select();
                }, 30);
                return;
            }

            // Registro guardado: arranca con la balanza apagada (2026-12-24). Prendida, el peso del momento reemplazaba la cantidad guardada
            // y corregir otro dato la cambiaba sin querer. Se prende con * o el interruptor. La balanza se consulta igual, para la tara.
            if (idEmbutidoActual() > 0) {
                state.balanzaDesactivadaManual = true;
                $balanza.prop('checked', false);
                verificarBalanza();
                return;
            }

            verificarBalanza(function (disponible) {
                if (!disponible) {
                    $balanza.prop('checked', false);
                    $alertaBalanza.removeClass('d-none').text('No se detectó balanza activa. La carga seguirá manual.');
                } else {
                    $alertaBalanza.addClass('d-none').text('');
                    // El tilde viene marcado de entrada: sin activar() el cliente no pide /peso y Cantidad quedaba congelada con la
                    // lectura de cuando se abrio la pantalla hasta tocar * (2026-11-20).
                    if ($balanza.is(':checked') && !state.balanzaDesactivadaManual && window.CarnisysBalanza) {
                        window.CarnisysBalanza.activar();
                    }
                }
                syncCantidadReadonly();
            });
        }

        function intentarLeerBalanza() {
            if (!esPesable()) {
                $balanza.prop('checked', false);
                state.balanzaDesactivadaManual = true;
                $cantidad.val('');
                syncCantidadReadonly();
                window.setTimeout(function () {
                    $cantidad.focus().select();
                }, 30);
                return;
            }

            verificarBalanza(function (disponible, data) {
                if (!disponible) {
                    $balanza.prop('checked', false);
                    // Cantidad queda vacia: si habia un valor tipeado a mano, un Enter distraido lo guardaria.
                    vaciarCantidad();
                    $alertaBalanza.removeClass('d-none').text('No hay balanza conectada.');
                    return;
                }

                state.balanzaDesactivadaManual = false;
                if (window.CarnisysBalanza) {
                    window.CarnisysBalanza.activar();
                }
                aplicarLecturaBalanza(data);
            });
        }

        function validar() {
            if (config.esAnulado) return 'El elaborado fue anulado y no puede ser modificado.';
            if ($('#IdSucursalRapido').val() === '0') return 'Debe seleccionar una sucursal.';
            var errorBalanza = validarPesoBalanza();
            if (errorBalanza) return errorBalanza;
            var parsed = parseDecimal($cantidad.val());
            if (!parsed.ok || parsed.value <= 0) return 'Debe ingresar una cantidad mayor a cero.';
            // Con formula secreta oculta el cliente no la conoce: la valida el servidor al guardar
            // ("El elaborado no tiene fórmula cargada.").
            if (!state.formulaOculta && !state.formula.length) return 'El elaborado no tiene fórmula cargada.';
            return '';
        }

        function idEmbutidoActual() {
            return parseInt($form.find('input[name="IdEmbutido"]').val(), 10) || 0;
        }

        function buildDraft() {
            var parsed = parseDecimal($cantidad.val());
            return {
                idSucursal: $('#IdSucursalRapido').val(),
                fechaEmbutido: $('#FechaEmbutidoRapido').val(),
                cantidad: parsed.ok ? parsed.value : 0,
                pesoBalanza: $balanza.is(':checked'),
                // Formula secreta: el borrador (que se guarda en el servidor) nunca lleva la formula;
                // al recuperarlo se vuelve a calcular. idElaborado permite al servidor identificar el
                // producto si hace falta filtrar el borrador.
                formula: state.formulaSecreta ? [] : state.formula,
                idElaborado: config.idCorte || 0
            };
        }

        // Lo que cuenta como trabajo sin guardar (vigilarCambios, borrador-generico.js). De la formula solo los costos tocados a mano: los
        // kilos salen de la cantidad.
        function crearVigiaCambios() {
            return window.BorradorGenerico.vigilarCambios({
                registroGuardado: function () { return idEmbutidoActual() > 0; },
                enLectura: function () { return $form.hasClass('edit-readonly-active'); },
                contenido: function () {
                    var contenido = buildDraft();
                    contenido.formula = $.map(state.formula || [], function (l) {
                        return l && l.CostoManual ? [[l.IdCorte, l.FuenteCosto, toFloat(l.PrecioCosto)]] : null;
                    });
                    return contenido;
                }
            });
        }

        function aplicarDraft(payload) {
            if (!payload) return;
            if (state.vigia) state.vigia.marcarRecuperado();
            if (payload.idSucursal) $('#IdSucursalRapido').val(payload.idSucursal);
            if (payload.fechaEmbutido) $('#FechaEmbutidoRapido').val(payload.fechaEmbutido);
            $cantidad.val(payload.cantidad > 0 ? formatKg(payload.cantidad) : '');
            // En un registro guardado la balanza queda apagada (ver verificarBalanzaInicial): vale la cantidad recuperada.
            $balanza.prop('checked', payload.pesoBalanza === true && idEmbutidoActual() <= 0);
            syncBalanzaStatusVisibility();
            syncCantidadReadonly();
            recalcularFormula();
        }

        // Arma la instancia de borrador en servidor (ver borrador-generico.js) a partir del config
        // que inyecta la vista. null si esta deshabilitado (queda sin ningun resguardo, igual que hoy).
        function crearBorradorGenerico(cfgBorrador) {
            if (!cfgBorrador || cfgBorrador.habilitado !== true) return null;

            return window.BorradorGenerico.crear({
                modulo: cfgBorrador.modulo,
                habilitado: true,
                latidoSegundos: cfgBorrador.latidoSegundos,
                urls: cfgBorrador.urls,
                obtenerIdSucursal: function () { return parseInt($('#IdSucursalRapido').val(), 10) || cfgBorrador.idSucursal || 0; },
                obtenerIdRegistro: function () { return idEmbutidoActual() || cfgBorrador.idRegistro || null; },
                obtenerIdOperador: function () { return cfgBorrador.idOperador || 0; },
                obtenerNombreOperador: function () { return cfgBorrador.nombreOperador || ''; },
                obtenerSnapshot: buildDraft,
                hayCambios: function () { return state.vigia.hayCambios(); },
                obtenerContenido: function () { return state.vigia.contenido(); },
                obtenerCantLineas: function () {
                    var parsed = parseDecimal($cantidad.val());
                    // Con formula secreta oculta no hay lineas en el cliente: cuenta como 1 para que el
                    // borrador igual se considere "con contenido".
                    return parsed.ok && parsed.value > 0 ? (state.formulaOculta || state.formulaSecreta ? 1 : state.formula.length) : 0;
                },
                obtenerResumen: function () {
                    var parsed = parseDecimal($cantidad.val());
                    var partes = [];
                    if (cfgBorrador.elaboradoNombre) partes.push(cfgBorrador.elaboradoNombre);
                    partes.push((parsed.ok ? formatKg(parsed.value) : '0') + ' kgs');
                    return partes.join(' — ');
                },
                hayFormularioCargado: function () { var parsed = parseDecimal($cantidad.val()); return parsed.ok && parsed.value > 0; },
                finalizando: function () { return state.guardando === true; },
                aplicarPayload: function (payload) { aplicarDraft(payload); },
                renderizarLineas: function (payload) {
                    var formula = (payload && payload.formula) || [];
                    return formula.filter(function (l) { return !!l; }).map(function (l) {
                        return { codigo: l.Codigo, producto: l.Producto, cantidad: formatKg(l.Kgs) + ' kg' };
                    });
                }
            });
        }

        // El punto tipeado (teclado fisico o teclado en pantalla) es SIEMPRE el separador decimal, no el de miles
        // (pedido 2026-11-14): el servidor bindea "Cantidad" con cultura es-AR, donde "5.325" se leeria como 5325.
        // Se cambia a coma en el momento (misma longitud: el cursor no se mueve). El guard SoloDecimalGuard,
        // que corre despues, sigue evitando un segundo separador.
        $cantidad.on('input', function () {
            if (this.value.indexOf('.') < 0) return;
            var pos = this.selectionStart;
            this.value = this.value.replace(/\./g, ',');
            if (typeof pos === 'number' && typeof this.setSelectionRange === 'function') {
                try { this.setSelectionRange(pos, pos); } catch (ex) { /* sin soporte de seleccion */ }
            }
        });
        $cantidad.on('input', recalcularFormula);
        $cantidad.on('input change', function () {
            state.borradorGenerico && state.borradorGenerico.programarGuardado();
        });
        $('#IdSucursalRapido, #FechaEmbutidoRapido').on('input change', function () {
            state.borradorGenerico && state.borradorGenerico.programarGuardado();
        });
        $cantidad.on('keydown', function (e) {
            if (config.esAnulado) return;
            if (e.key === 'Enter') {
                e.preventDefault();
                $form.trigger('submit');
            }
        });

        // Costeo: toggle Compra/Venta y precio editable por linea de la formula.
        $(document).on('click', '.js-fuente-costo-produccion', function () {
            if (config.esAnulado) return;
            var index = parseInt($(this).attr('data-index'), 10);
            var fuente = $(this).attr('data-fuente');
            if (isNaN(index) || !state.formula[index]) return;
            state.formula[index].FuenteCosto = fuente;
            state.formula[index].PrecioCosto = fuente === 'venta' ? state.formula[index].PrecioVenta : state.formula[index].PrecioCompra;
            state.formula[index].CostoManual = true;
            renderFormula();
        });

        $(document).on('change', '.js-precio-costo-produccion', function () {
            var index = parseInt($(this).attr('data-index'), 10);
            if (isNaN(index) || !state.formula[index]) return;
            state.formula[index].PrecioCosto = toFloat($(this).val());
            state.formula[index].CostoManual = true;
            if (state.formula[index].FuenteCosto === 'compra') state.formula[index].SinReferenciaCompra = false;
            renderFormula();
        });

        $('#txtMargenRapido').on('change input', recalcularCosteoProduccion);

        // Interruptor de costeo (pedido 2026-09-22): apagado por defecto.
        $('#chkMostrarCosteoRapido').on('change', function () {
            state.mostrarCosteo = $(this).is(':checked');
            $('#colCostoRapido').toggleClass('d-none', !state.mostrarCosteo);
            $('#bloqueCosteoRapido').toggleClass('d-none', !state.mostrarCosteo);
            renderFormula();
        });

        $('#btnAplicarPrecioRapido').on('click', function () {
            var idElaborado = parseInt($form.find('input[name="IdElaborado"]').val(), 10) || 0;
            var sugerido = state.precioVentaSugerido || 0;
            if (!idElaborado || sugerido <= 0 || !config.editPrecioCorteUrl) return;

            var precioRaw = sugerido.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

            function ejecutarActualizacionPrecio() {
                $.ajax({
                    url: config.editPrecioCorteUrl,
                    type: 'POST',
                    data: {
                        __RequestVerificationToken: $form.find('input[name="__RequestVerificationToken"]').val(),
                        IdCorte: idElaborado,
                        PrecioKg: precioRaw
                    }
                }).done(function (resp) {
                    if (resp && resp.error) { showAlert('error', 'Precio', resp.error); return; }
                    config.precioActualElaborado = toFloat(resp && resp.precio ? resp.precio : sugerido);
                    recalcularCosteoProduccion();
                    if (window.Swal) {
                        Swal.fire({ icon: 'success', title: 'Precio actualizado', text: 'Nuevo precio: ' + ((resp && resp.precioFormateado) || precioRaw), timer: 2000, showConfirmButton: false });
                    }
                }).fail(function () {
                    showAlert('error', 'Precio', 'No se pudo actualizar el precio.');
                });
            }

            // Confirmacion previa (pedido 2026-09-22): evitar aplicar un precio por error.
            var mensajeConfirmacion = 'Se va a actualizar el precio de venta del producto a $ ' + precioRaw + '. ¿Confirmar?';
            if (window.Swal) {
                Swal.fire({
                    icon: 'question',
                    title: 'Actualizar precio',
                    text: mensajeConfirmacion,
                    showCancelButton: true,
                    confirmButtonText: 'Sí, actualizar',
                    cancelButtonText: 'Cancelar'
                }).then(function (result) {
                    if (result.isConfirmed) ejecutarActualizacionPrecio();
                });
            } else if (window.confirm(mensajeConfirmacion)) {
                ejecutarActualizacionPrecio();
            }
        });

        $balanza.on('change', function () {
            if (config.esAnulado) return;
            if ($balanza.is(':checked')) {
                state.balanzaDesactivadaManual = false;
                intentarLeerBalanza();
            } else {
                state.balanzaDesactivadaManual = true;
                if (window.CarnisysBalanza) {
                    window.CarnisysBalanza.desactivar();
                }
                // La tara se sigue viendo: la lectura de fondo (onPesoFondo) la mantiene al dia.
                $alertaBalanza.addClass('d-none').text('');
                // Al dejar de leer la balanza Cantidad se vacia siempre (no queda el ultimo peso leido para guardar por error).
                vaciarCantidad();
                if (!esPesable()) {
                    window.setTimeout(function () {
                        $cantidad.focus().select();
                    }, 30);
                }
            }
            syncBalanzaStatusVisibility();
            syncCantidadReadonly();
        });

        // "Modificar elaborado": abre este registro en Carga para cambiar el codigo del elaborado o sus ingredientes.
        // ADVERTENCIA OBLIGATORIA antes de seguir (pedido 2026-12-02). Hechos verificados en pantalla: Carga calcula la formula SOLO a partir
        // de los ingredientes MANUALES de su lista; los ingredientes "Auto" no se listan (se recalculan solos al guardar), asi que un ingreso
        // rapido de formula toda Auto se abre con la lista vacia (0 kg) y no se puede guardar hasta cargar un manual. Al cambiar el codigo,
        // la formula del producto nuevo se calcula sobre lo que haya en la lista y los ingredientes cargados del elaborado anterior NO se
        // borran solos: el usuario debe eliminarlos a mano, o el elaborado queda mal. (docs/DECISIONS.md 2026-12-02, opcion 1.)
        // El foco arranca en "Cancelar" y no se cierra con un clic afuera: hay que elegir.
        $(document).on('click', '.js-modificar-elaborado-completo', function (e) {
            var url = $(this).attr('href');
            if (!url) return;
            e.preventDefault();

            var irACarga = function () { window.location.href = url; };

            if (window.Swal && typeof window.Swal.fire === 'function') {
                Swal.fire({
                    icon: 'warning',
                    title: 'Atención: la lista de ingredientes puede venir vacía',
                    html: '<div style="text-align:left">'
                        + '<p>En <b>Modificar elaborado</b> la fórmula se calcula <b>solo a partir de los ingredientes manuales que aparecen en la lista</b>. '
                        + 'Los ingredientes <i>Auto</i> de la fórmula no se muestran: se recalculan solos al guardar.</p>'
                        + '<p>En un ingreso rápido la lista puede venir <b>vacía (0 kg)</b> aunque el registro tenga kilos. '
                        + 'Para guardar tenés que <b>cargar a mano los ingredientes base</b>.</p>'
                        + '<p class="text-danger"><b>Si cambiás el código del elaborado:</b> la fórmula del producto nuevo se calcula sobre lo que haya en esa lista, '
                        + 'y los ingredientes cargados del elaborado anterior <b>no se borran solos</b>. '
                        + '<b>Eliminá a mano</b> los que no correspondan antes de guardar, o el elaborado puede quedar muy mal.</p>'
                        + '<p class="mb-0">Al guardar se anula este registro y se crea uno nuevo.</p>'
                        + '</div>',
                    showCancelButton: true,
                    confirmButtonText: 'Entiendo, continuar',
                    cancelButtonText: 'Cancelar',
                    focusCancel: true,
                    allowOutsideClick: false,
                    allowEscapeKey: true,
                    // Modo seguro de swal-single-confirm.js: foco en «Cancelar» con borde visible, flechas para cambiar de botón y Enter solo activa el
                    // botón que tiene el foco. Sin esto el envoltorio global deja el foco en «Entiendo, continuar» y Enter confirma: un Enter distraído
                    // saltearía la advertencia.
                    customClass: { popup: 'swal-salir-seguro' }
                }).then(function (result) {
                    if (result.isConfirmed) irACarga();
                });
            } else if (window.confirm('ATENCIÓN: en Modificar elaborado la fórmula se calcula solo a partir de los ingredientes manuales de la lista; los Auto no se muestran y la lista puede venir vacía (hay que cargar la base a mano). '
                + 'Si cambiás el código, los ingredientes cargados del elaborado anterior NO se borran solos: eliminá a mano los que no correspondan antes de guardar o el elaborado puede quedar muy mal. ¿Continuar?')) {
                irACarga();
            }
        });

        $('#btnAnularIngresoRapido').on('click', function () {
            if (!config.puedeAnular) return;

            var ejecutar = function () {
                $.ajax({
                    url: config.anularUrl,
                    type: 'POST',
                    data: {
                        __RequestVerificationToken: $form.find('input[name="__RequestVerificationToken"]').val(),
                        idEmbutido: parseInt($form.find('input[name="IdEmbutido"]').val(), 10) || 0,
                        // Persona elegida en la cuenta de produccion: el server suma su permiso por fecha (ElevacionRegistroHelper).
                        idUsuarioCreador: parseInt(window.IdUsuarioCreadorPreseleccionado, 10) || 0
                    }
                }).done(function (resp) {
                    if (!resp || !resp.ok) {
                        if (window.AutorizacionRegistro && window.AutorizacionRegistro.ofreceAutorizacion(resp)) {
                            window.AutorizacionRegistro.resolver(resp).then(function (autorizado) { if (autorizado) ejecutar(); });
                            return;
                        }
                        showAlert('error', config.esDesarme ? 'Desarme' : 'Ingreso rápido', (resp && resp.mensaje) || 'No se pudo anular el elaborado.');
                        return;
                    }

                    window.location.href = config.urlVolver || resp.redirectUrl || config.redirectUrl || '/Elaborados';
                }).fail(function (xhr) {
                    var mensaje = 'No se pudo anular el elaborado.';
                    if (xhr && xhr.responseJSON && xhr.responseJSON.mensaje) mensaje = xhr.responseJSON.mensaje;
                    showAlert('error', config.esDesarme ? 'Desarme' : 'Ingreso rápido', mensaje);
                });
            };

            if (window.Swal && typeof window.Swal.fire === 'function') {
                Swal.fire({
                    icon: 'warning',
                    title: 'Anular elaborado',
                    text: '¿Está seguro que desea anular el elaborado?',
                    showCancelButton: true,
                    confirmButtonText: 'Sí, anular',
                    cancelButtonText: 'Cancelar'
                }).then(function (result) {
                    if (result.isConfirmed) ejecutar();
                });
            } else if (window.confirm('¿Está seguro que desea anular el elaborado?')) {
                ejecutar();
            }
        });

        $(document).on('keydown.elaboradosRapidos', function (e) {
            if (config.esAnulado) return;
            var key = String(e.key || '').toLowerCase();

            if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat && key === 'enter') {
                // Con un modal abierto, el backdrop bloquea el mouse pero no el teclado -- sin
                // este chequeo el atajo dispara el boton primario de esta pantalla detras del modal.
                if ($(".modal.show").length) return;
                var $primaryAction = getPrimaryActionButton();
                if ($primaryAction.length && !$primaryAction.prop('disabled')) {
                    e.preventDefault();
                    $primaryAction.trigger('click');
                    return;
                }
            }

            if (e.key === '*') {
                // En modo vista no hay interruptor a la vista: prenderla cambiaria la cantidad guardada sin que se note.
                if ($form.hasClass('edit-readonly-active')) return;
                e.preventDefault();
                $balanza.prop('checked', !$balanza.is(':checked')).trigger('change');
            }
        });

        $form.on('submit', function (e) {
            e.preventDefault();
            if (state.guardando) return;
            if (window.AutorizacionRegistro && window.AutorizacionRegistro.enCurso()) return;

            var error = validar();
            if (error) {
                showAlert('warning', config.esDesarme ? 'Desarme' : 'Ingreso rápido', error);
                return;
            }
            if (tara && !tara.antesDeAgregar(usaBalanza())) return;

            var fechaConfirmada = '';   // la que ya se acepto en el aviso de fecha lejana (fecha-sospechosa-confirm.js)
            function guardarIngresoRapidoReal() {
                // Entre validar() y aca puede pasar tiempo (modal de usuario de produccion) y la balanza sigue escribiendo Cantidad:
                // se vuelve a validar el peso justo antes de enviarlo.
                var errorBalanza = validarPesoBalanza();
                if (errorBalanza) {
                    showAlert('warning', 'Balanza', errorBalanza);
                    return;
                }
                state.guardando = true;
                // Red de seguridad: el valor que llega por otra via (ej. la balanza escribe "5.325" por JS, sin evento
                // input) se envia como decimal con coma y sin separador de miles, que es lo que el binder es-AR espera.
                var cantidadAEnviar = parseDecimal($cantidad.val());
                if (cantidadAEnviar.ok) $cantidad.val(String(cantidadAEnviar.value).replace('.', ','));
                $.ajax({
                    url: $form.attr('action'),
                    type: 'POST',
                    data: $form.serialize() + (fechaConfirmada ? '&FechaConfirmada=' + encodeURIComponent(fechaConfirmada) : '')
                }).done(function (resp) {
                    if (!resp || !resp.ok) {
                        state.guardando = false;
                        // Fecha a un mes o mas de hoy: se pregunta y, si la aceptan, se guarda lo mismo.
                        if (window.FechaSospechosaConfirm && window.FechaSospechosaConfirm.manejar(resp, function (fecha) {
                            fechaConfirmada = fecha;
                            guardarIngresoRapidoReal();
                        }, function () { $('#FechaEmbutidoRapido').trigger('focus'); })) {
                            return;
                        }
                        // Sin permiso para esa fecha: se pide la clave / autorizacion y se vuelve a guardar lo mismo.
                        if (window.AutorizacionRegistro && window.AutorizacionRegistro.ofreceAutorizacion(resp)) {
                            window.AutorizacionRegistro.resolver(resp).then(function (autorizado) { if (autorizado) guardarIngresoRapidoReal(); });
                            return;
                        }
                        showAlert('error', config.esDesarme ? 'Desarme' : 'Ingreso rápido', (resp && resp.mensaje) || 'No se pudo guardar el movimiento.');
                        return;
                    }
                    // Guardado bien: state.guardando queda en true hasta irse de la pantalla (o cerrarse la ventana del POS).
                    // Antes se liberaba aca y un Enter entre el aviso y la navegacion volvia a guardar lo mismo (ver
                    // docs/DECISIONS.md "Guardado unico", 2026-11-26).

                    if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                        state.borradorGenerico.marcarFinalizado(resp.idEmbutido);
                    }
                    showSuccessAndRedirect(resp.mensaje, config.urlVolver || resp.redirectUrl || config.redirectUrl || '/Elaborados', config.esDesarme);
                }).fail(function (xhr) {
                    state.guardando = false;
                    var mensaje = 'No se pudo guardar el movimiento.';
                    if (xhr && xhr.responseJSON && xhr.responseJSON.mensaje) mensaje = xhr.responseJSON.mensaje;
                    showAlert('error', config.esDesarme ? 'Desarme' : 'Ingreso rápido', mensaje);
                });
            }

            // Usuario de produccion (sala de piso): antes de guardar, se elige de un modal
            // quien es el empleado real -- ver Web/Scripts/app/seleccion-usuario-produccion.js.
            if (window.SeleccionUsuarioProduccion) {
                window.SeleccionUsuarioProduccion.conSeleccionDeUsuario($form, guardarIngresoRapidoReal, {
                    titulo: '¿Quién está haciendo esta carga?'
                });
            } else {
                guardarIngresoRapidoReal();
            }
        });

        // ===== Formula secreta: "Ver fórmula" (re-login) y "Ocultar" =====
        var formulaCfg = { autorizarUrl: (config.formulaUrls || {}).autorizar, ocultarUrl: (config.formulaUrls || {}).ocultar };

        // Muestra u oculta los bloques de formula/receta/costeo segun state.formulaOculta.
        function aplicarVisibilidadFormula() {
            var oculta = state.formulaOculta;
            $('#bloqueFormulaRapida').toggleClass('d-none', oculta);
            $('#wrapRecetaRapida').toggleClass('d-none', oculta);
            $('#panelFormulaSecretaRapida').toggleClass('d-none', !oculta);
            $('#btnOcultarFormulaRapida').toggleClass('d-none', !(state.formulaSecreta && !oculta));
        }

        // Despues del re-login: pide la formula al servidor (ahora si la devuelve) y la dibuja.
        function cargarFormulaVisible() {
            return $.get((config.formulaUrls || {}).obtener, { idCorte: config.idCorte }).then(function (resp) {
                // Si el servidor sigue devolviendo secreta sin lineas, la elevacion no quedo registrada.
                if (!resp || !resp.ok || (resp.secreta === true && !(resp.formula || []).length)) {
                    showAlert('error', 'Fórmula', (resp && resp.mensaje) || 'No se pudo obtener la fórmula.');
                    return;
                }

                state.formula = $.isArray(resp.formula) ? resp.formula.slice() : [];
                state.formulaOculta = false;
                $receta.val(resp.receta || '');
                aplicarVisibilidadFormula();
                recalcularFormula();
                autoResizeTextarea($receta);
            });
        }

        $('#btnVerFormulaRapida').on('click', function () {
            if (!window.FormulaSecreta) return;
            window.FormulaSecreta.ver(formulaCfg, { idCorte: config.idCorte }).then(function (autorizado) {
                if (autorizado) cargarFormulaVisible();
            });
        });

        $('#btnOcultarFormulaRapida').on('click', function () {
            if (!window.FormulaSecreta) return;
            window.FormulaSecreta.ocultar(formulaCfg, config.idCorte).then(function () {
                // Se vacia la formula del cliente (y el costeo derivado) ANTES de marcarla oculta, para que
                // renderFormula() recalcule los totales en cero y no quede nada en el DOM.
                state.formula = [];
                state.formulaOculta = true;
                $receta.val('');
                renderFormula();
                aplicarVisibilidadFormula();
            });
        });

        if (state.formulaSecreta && window.FormulaSecreta) {
            window.FormulaSecreta.ocultarAlSalir(formulaCfg);
        }

        autoResizeTextarea($receta);
        renderFormula();
        recalcularFormula();
        renderBalanzaStatus(null);
        verificarBalanzaInicial();
        syncBalanzaStatusVisibility();
        syncCantidadReadonly();
        if (state.vigia) state.vigia.fotografiar();
        if (state.borradorGenerico) {
            state.borradorGenerico.actualizarBadgeInicial();
        }

        $page.on('click.elaboradosDraft', '#btnVerBorradoresElaborados', function () {
            state.borradorGenerico && state.borradorGenerico.abrirModalBorradores();
        });

        // ---- Aviso de "ya abierto en otra pestaña" (documento-abierto.js, ver docs/DECISIONS.md 2026-11-12 g) ----
        // Paquete de trabajo = {draft, clientId}: lo que viaja de una pestaña a otra al "traer" un Nuevo o una modificacion.
        function obtenerPaquete() {
            var conServidor = state.borradorGenerico && state.borradorGenerico.estaHabilitado();
            return { draft: buildDraft(), clientId: conServidor ? state.borradorGenerico.getClientId() : null };
        }

        // Aplica un paquete recibido: toma el clientId del borrador en servidor y carga el formulario. aplicarDraft no programa el
        // guardado del borrador: se programa aca para que el borrador del servidor quede con los datos recibidos.
        function aplicarPaquete(paquete) {
            if (!paquete || !paquete.draft) throw new Error('El paquete de trabajo no trae borrador.');
            if (paquete.clientId && state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                state.borradorGenerico.adoptarClientId(paquete.clientId);
            }
            aplicarDraft(paquete.draft);
            state.borradorGenerico && state.borradorGenerico.programarGuardado();
        }

        // Esta pestaña entrego su trabajo a otra: se frena el borrador y se deja salir sin el aviso del navegador.
        function alCederTrabajo() {
            if (state.borradorGenerico) state.borradorGenerico.soltar();   // sin avisar al servidor: la otra pestaña retomo el mismo borrador
            permitirSalidaSinAdvertencia();
        }

        var documento = null;
        if (config.documentoAbierto && window.DocumentoAbierto) {
            var nombreElaborado = (config.borradorGenerico && config.borradorGenerico.elaboradoNombre) || 'Elaborado';
            // modoLista: el aviso lista TODOS los elaborados abiertos con "Traer este"; solo se puede traer el del mismo elaborado y modo.
            documento = window.DocumentoAbierto.crear({
                modulo: 'EMBUTIDO_RAPIDO',
                idUsuario: config.documentoAbierto.idUsuario,
                grupo: '',
                modoLista: true,
                urls: config.documentoAbierto.urls,
                textos: { singular: config.esDesarme ? 'desarme' : 'ingreso rápido', plural: config.esDesarme ? 'desarmes' : 'ingresos rápidos' },
                compatibilidad: function () { return (config.idCorte || 0) + ':' + (config.esDesarme ? 'desarme' : 'ingreso'); },
                resumen: function () {
                    var parsed = parseDecimal($cantidad.val());
                    var cantidad = parsed.ok && parsed.value > 0;
                    return {
                        cantLineas: cantidad ? 1 : 0,
                        etiqueta: nombreElaborado + (config.esDesarme ? ' (desarme)' : ''),
                        detalle: cantidad ? formatKg(parsed.value) + ' kg' : 'sin cantidad'
                    };
                },
                obtenerPaquete: obtenerPaquete,
                aplicarPaquete: aplicarPaquete,
                alCeder: alCederTrabajo
            });
            // Un Nuevo se registra y avisa; la edicion de uno guardado se chequea al tocar "Modificar" (antesDeModificar).
            if (idEmbutidoActual() <= 0 && !config.esAnulado) documento.anunciarNuevo();
        }

        window.ElaboradosRapido = window.ElaboradosRapido || {};
        window.ElaboradosRapido.syncPrimaryAction = syncPrimaryAction;
        // "Modificar" de uno ya guardado: antes de pasar a edicion se chequea que otra pestaña no lo este modificando.
        // `habilitar` es la funcion de edit-readonly.js que pasa a edicion; si no se llama, queda en solo lectura.
        window.ElaboradosRapido.antesDeModificar = function (habilitar) {
            var idEmbutido = idEmbutidoActual();
            if (state.vigia) state.vigia.fotografiar();
            if (!documento || idEmbutido <= 0) {
                habilitar();
                return;
            }
            documento.tomarEdicion(idEmbutido).then(function (puede) {
                if (puede) habilitar();
            });
        };
        syncPrimaryAction();

        // Foco inicial (2026-11-13, pedido del usuario): al abrir un Ingreso rapido / Desarme NUEVO el cursor queda en "Cantidad a elaborar" (el elaborado ya
        // viene elegido de la pantalla anterior). Se reintenta unos segundos porque otros scripts (borradores, aviso de documento abierto, chequeo de la
        // balanza) le sacaban el foco despues de cargar; con la balanza activa el campo es de solo lectura pero igual recibe el cursor (Enter guarda).
        // Deja de insistir si el usuario ya toco algo, si hay un cartel / modal abierto o si es un registro existente o anulado.
        if (idEmbutidoActual() <= 0 && !config.esAnulado && $cantidad.length) {
            var usuarioTocoAlgo = false;
            ['mousedown', 'keydown', 'touchstart'].forEach(function (evento) {
                document.addEventListener(evento, function () { usuarioTocoAlgo = true; }, true);
            });
            [0, 150, 400, 800, 1500, 2500].forEach(function (ms) {
                window.setTimeout(function () {
                    if (usuarioTocoAlgo || $cantidad.prop('disabled') || !$cantidad.is(':visible')) return;
                    if (document.querySelector('.modal.show, .swal2-container')) return;
                    if (document.activeElement !== $cantidad[0]) $cantidad.focus().select();
                }, ms);
            });
        }
    }

    $(function () {
        initLista();
        initEdicion();
    });
})();
