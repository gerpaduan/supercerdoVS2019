(function () {
    // $foco (opcional): campo que recibe el foco al CERRAR el aviso. Swal, al cerrarse, devuelve el foco a lo que lo tenia antes (el boton
    // "+"), asi que un .focus() hecho mientras el aviso esta abierto se perdia (pedido 2026-11-04: volver al campo de kilos).
    function showAlert(icon, title, text, $foco) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            var aviso = Swal.fire({ icon: icon, title: title, text: text, returnFocus: !$foco });
            if ($foco && aviso && typeof aviso.then === 'function') {
                aviso.then(function () { $foco.trigger('focus').trigger('select'); });
            }
        } else {
            alert(text);
            if ($foco) $foco.trigger('focus').trigger('select');
        }
    }

    function permitirSalidaSinAdvertencia() {
        var guardApi = $('#formCargaElaborado').data('editPageGuardApi');
        if (guardApi && typeof guardApi.allowNavigation === 'function') {
            guardApi.allowNavigation();
        }
        if (typeof window.desactivarProteccionSalida === 'function') {
            window.desactivarProteccionSalida();
        } else {
            window.__protegerSalida = false;
        }
    }

    function showSuccessAndRedirect(message, redirectUrl) {
        var destination = redirectUrl || '/Elaborados';
        permitirSalidaSinAdvertencia();

        // Ventana independiente (2026-11-13): al cerrar el aviso la ventana se cierra sola; si el navegador no deja, va al listado como antes.
        var irADestino = function () {
            var irAlListado = function () { window.location.href = destination; };
            if (window.VentanaTrabajo && window.VentanaTrabajo.cerrarVentana(irAlListado)) return;
            irAlListado();
        };

        if (window.Swal && typeof window.Swal.fire === 'function') {
            Swal.fire({
                icon: 'success',
                title: 'Elaborado guardado correctamente',
                text: message || 'El elaborado se guardó correctamente.',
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

        var normalized = '';
        var decimalIndex = decimalSep ? text.lastIndexOf(decimalSep) : -1;

        for (var i = 0; i < text.length; i++) {
            var ch = text.charAt(i);
            if (ch >= '0' && ch <= '9') normalized += ch;
            else if (ch === '-' && normalized.length === 0) normalized += ch;
            else if ((ch === ',' || ch === '.') && i === decimalIndex) normalized += '.';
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

    function toInt(value) {
        var n = parseInt(value, 10);
        return isNaN(n) ? 0 : n;
    }

    function formatKg(value) {
        return toFloat(value).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    }

    function formatDecimalForPost(value) {
        var parsed = parseDecimal(value);
        if (!parsed.ok) return '';
        return String(parsed.value).replace('.', ',');
    }

    function autoResizeTextarea($textarea) {
        if (!$textarea || !$textarea.length) return;
        $textarea.css('height', 'auto');
        $textarea.css('height', $textarea.get(0).scrollHeight + 'px');
    }

    function formatDinero(value) {
        return toFloat(value).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function initCarga() {
        var $page = $('[data-elaborados-page="carga"]');
        if (!$page.length) return;

        var config = window.elaboradosCargaConfig || {};

        // Lo que dura el destello de una fila recien agregada (igual a la animacion linea-fila-nueva-destello de linea-editor.css).
        var DURACION_DESTELLO_ALTA_MS = 1400;

        var state = {
            lineas: $.isArray(config.initialLines) ? config.initialLines.slice() : [],
            formula: $.isArray(config.initialFormula) ? config.initialFormula.slice() : [],
            // Formula secreta (2026-10-04): formulaSecreta = el elaborado elegido tiene formula secreta;
            // formulaOculta = ahora no se muestra (hasta el re-login). Con formulaOculta la formula NO esta
            // en state.formula: el servidor agrega los ingredientes automaticos al guardar.
            formulaSecreta: config.formulaSecreta === true,
            formulaOculta: config.formulaOculta === true,
            formulaBeaconRegistrado: false,
            balanzaDisponible: false,
            balanzaDesactivadaManual: false,
            balanzaClientStarted: false,
            balanzaUltimaLectura: null,
            // Peso de la lectura de balanza validada al agregar (validarLineaActual); null si la linea no se pesa en balanza.
            pesoBalanzaValidado: null,
            ingredienteTimer: null,
            elaboradoTimer: null,
            ingredienteRequestSeq: 0,
            elaboradoRequestSeq: 0,
            draftTimer: null,
            guardando: false,
            // Corregir una linea (2026-11-19, linea-editor.js): { index, valor, error } mientras el panel esta abierto; null si no.
            // filasCambiadas = indices que acaban de cambiar (destello hasta el proximo repintado).
            editor: null,
            filasCambiadas: [],
            // Indices de las lineas recien agregadas (destello de alta, linea-editor.css): se vacia en el repintado que las muestra.
            filasNuevas: [],
            // { indice, momento } de la ultima alta: ver esFilaNueva (el destello sobrevive a repintados que llegan enseguida).
            ultimaAlta: null,
            // Costeo (efimero, solo Usuario.Admin, ver docs del pedido 2026-09-21): cache
            // compartida de precio de compra/venta por idCorte, para no repetir requests cuando
            // el mismo ingrediente aparece en la tabla manual y en la de formula.
            costoCache: {},
            costoFetching: {},
            precioVentaSugerido: 0,
            // Interruptor de costeo (pedido 2026-09-22): apagado por defecto, el Admin lo activa
            // a proposito antes de ver precios/costos.
            mostrarCosteo: false,
            // Orden y busqueda de las lineas manuales en la lista del celular (2026-10-27, mismo criterio que Movimientos/Stock).
            // 'orden' = orden de carga; en el celular arranca en "ultimos primero" (lo recien cargado queda arriba, cerca del
            // formulario). En desktop no hay selector y queda en orden de carga. El orden de GUARDADO no depende de esto: los
            // hidden Lineas[i] salen siempre de state.lineas (ver renderLineas).
            sortKey: 'orden',
            sortDirection: (window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches) ? 'desc' : 'asc',
            searchText: '',
            // Borrador en servidor (ver docs/DECISIONS.md "Borradores de Compras/Stock/Movimientos/
            // Embutidos"): se completa abajo (crearBorradorGenerico), null si esta deshabilitado
            // (ahi se sigue con localStorage/CapturaRespaldo de siempre).
            borradorGenerico: null
        };
        state.borradorGenerico = crearBorradorGenerico(config.borradorGenerico);
        // Si hay algo para resguardar (vigilarCambios, borrador-generico.js); null sin borrador en servidor.
        state.vigia = state.borradorGenerico ? crearVigiaCambios() : null;
        // Sin borrador en servidor la copia es la de esta PC: se registra para poder verificarla si se corta la conexion.
        state.copiaLocal = state.borradorGenerico || !window.BorradorGenerico ? null : window.BorradorGenerico.crearCopiaLocal({
            modulo: 'EMBUTIDO_CARGA',
            cantLineas: function () { return (state.lineas || []).length; },
            registroGuardado: function () { return toInt($('#IdEmbutido').val()) > 0; }
        });

        var $form = $('#formCargaElaborado');
        var $receta = $('#Receta');
        var $elaboradoId = $('#IdElaborado');
        var $elaboradoCodigo = $('#txtCodigoElaborado');
        var $elaboradoNombre = $('#txtElaboradoNombre');
        var $elaboradoTipo = $('#txtElaboradoTipo');
        var $elaboradoPromedio = $('#txtElaboradoPromedio');
        var $elaboradoWarning = $('#elaboradoWarning');
        var $ingredienteId = $('#txtIngredienteId');
        var $ingredienteCodigo = $('#txtCodigoIngrediente');
        var $ingredienteNombre = $('#txtIngredienteNombre');
        var $ingredientePesable = $('#txtIngredientePesable');
        var $ingredienteTipo = $('#txtIngredienteTipo');
        var $ingredientePromedio = $('#txtIngredientePromedio');
        var $ingredienteKg = $('#txtKgIngrediente');
        var $balanza = $('#chkBalanzaIngrediente');
        var $warning = $('#cargaWarning');
        // Taras de balanza (app/tara-carga.js): aviso, advertencia antes de agregar y tara de cada ingrediente pesado.
        var tara = window.CarnisysTaraCarga
            ? window.CarnisysTaraCarga.create({ campo: '#txtKgIngrediente', carga: 'de la carga', onConfirmar: function () { agregarLinea(); } })
            : null;

        function esAccionVisible($button) {
            return !!($button && $button.length && !$button.prop('disabled') && !$button.hasClass('d-none'));
        }

        function getPrimaryActionButton() {
            var $modify = $('#btnHabilitarEdicionElaborado');
            var $save = $('#btnGuardarElaborado');

            if (esAccionVisible($modify)) return $modify;
            if (esAccionVisible($save)) return $save;
            return $();
        }

        function syncPrimaryAction() {
            if (!config.esEdicion) return;

            var $modify = $('#btnHabilitarEdicionElaborado');
            var $save = $('#btnGuardarElaborado');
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

        function ingredienteEsPesable() {
            return String($ingredientePesable.val() || '').toLowerCase() === 'true';
        }

        function syncIngredienteReadonly() {
            var hayIngrediente = toInt($ingredienteId.val()) > 0;
            var soloLectura = !!($balanza.is(':checked') && state.balanzaDisponible && !state.balanzaDesactivadaManual && (!hayIngrediente || ingredienteEsPesable()));
            $ingredienteKg.prop('readonly', soloLectura || !!config.esAnulado);
        }

        // Aviso de "ya abierto en otra pestaña" (documento-abierto.js): se arma al final de initCarga.
        var documento = null;

        // Clave del borrador local. Un Nuevo (clave terminada en ":new") usa una clave POR PESTAÑA para que dos Nuevo abiertos no se
        // pisen; una edicion conserva su clave por id.
        function getDraftKey() {
            var base = config.draftKey || '';
            if (documento && /:new$/.test(base)) return documento.claveBorradorLocal(base);
            return base;
        }

        function readDraft() {
            var key = getDraftKey();
            if (!key || !window.localStorage) return null;
            try {
                var raw = window.localStorage.getItem(key);
                return raw ? JSON.parse(raw) : null;
            } catch (err) {
                return null;
            }
        }

        function hideDraftBanner() {
            $('#elaboradoCargaDraftBanner').addClass('d-none');
        }

        function showDraftBanner() {
            $('#elaboradoCargaDraftBanner').removeClass('d-none');
        }

        function clearDraft() {
            var key = getDraftKey();
            if (!key || !window.localStorage) return;
            window.localStorage.removeItem(key);
            hideDraftBanner();
        }

        function buildDraft() {
            return {
                idSucursal: $('#IdSucursal').val(),
                fechaEmbutido: $('#FechaEmbutido').val(),
                observaciones: $('#Observaciones').val(),
                // Formula secreta: ni la receta ni la formula se guardan en el borrador (localStorage o
                // servidor); al recuperarlo se vuelven a pedir con ObtenerFormula segun la elevacion vigente.
                formulaSecreta: state.formulaSecreta,
                elaborado: {
                    id: $elaboradoId.val(),
                    codigo: $elaboradoCodigo.val(),
                    nombre: $elaboradoNombre.val(),
                    tipo: $elaboradoTipo.val(),
                    promedio: $elaboradoPromedio.val(),
                    receta: state.formulaSecreta ? '' : $receta.val()
                },
                ingredienteActual: {
                    id: $ingredienteId.val(),
                    codigo: $ingredienteCodigo.val(),
                    nombre: $ingredienteNombre.val(),
                    tipo: $ingredienteTipo.val(),
                    promedio: $ingredientePromedio.val(),
                    cantKg: $ingredienteKg.val(),
                    pesoBalanza: $balanza.is(':checked')
                },
                lineas: state.lineas,
                formula: state.formulaSecreta ? [] : state.formula
            };
        }

        // Lo que cuenta como trabajo sin guardar (vigilarCambios, borrador-generico.js). Quedan afuera el ingrediente a medio cargar (lo cambia
        // la balanza) y lo que la pantalla calcula sola: los kilos de la formula y los costos que nadie toco a mano.
        function crearVigiaCambios() {
            function costosManuales(lista) {
                return $.map(lista || [], function (l) { return l && l.CostoManual ? [[toInt(l.IdCorte), l.FuenteCosto, toFloat(l.PrecioCosto)]] : null; });
            }
            return window.BorradorGenerico.vigilarCambios({
                registroGuardado: function () { return toInt($('#IdEmbutido').val()) > 0; },
                enLectura: function () { return $form.hasClass('edit-readonly-active'); },
                contenido: function () {
                    var contenido = buildDraft();
                    return [contenido.idSucursal, contenido.fechaEmbutido, contenido.observaciones, contenido.elaborado.id, contenido.elaborado.receta,
                        $.map(state.lineas || [], function (l) { return l ? [[toInt(l.IdCorte), toFloat(l.CantKg), l.PesoBalanza === true, toInt(l.TaraGramos)]] : null; }),
                        costosManuales(state.lineas), costosManuales(state.formula)];
                }
            });
        }

        function saveDraft() {
            var key = getDraftKey();
            if (!key || !window.localStorage || state.guardando) return;
            if (state.copiaLocal && state.copiaLocal.conservarAnterior(key)) return;
            try {
                // guardadoEn: documento-abierto.js lo usa para elegir el borrador mas reciente que dejo una pestaña cerrada.
                var texto = JSON.stringify($.extend({}, buildDraft(), { guardadoEn: Date.now() }));
                window.localStorage.setItem(key, texto);
                if (state.copiaLocal) state.copiaLocal.guardada(key, texto);
            } catch (err) {
                console.warn('No se pudo guardar la copia local del elaborado', err);
                if (state.copiaLocal) state.copiaLocal.fallo();
            }
        }

        // Respaldo por captura de pantalla (ver captura-respaldo.js): se omite cuando el borrador en
        // servidor esta habilitado, es un reemplazo mejor del mismo caso de uso (ver docs/DECISIONS.md
        // "Borradores de Compras/Stock/Movimientos/Embutidos").
        function capturarRespaldo(etiqueta) {
            if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) return;
            window.CapturaRespaldo && window.CapturaRespaldo.capturar(etiqueta);
        }

        function scheduleDraft() {
            if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                state.borradorGenerico.programarGuardado();
                return;
            }

            window.clearTimeout(state.draftTimer);
            state.draftTimer = window.setTimeout(function () {
                saveDraft();
            }, 250);
        }

        // Arma la instancia de borrador en servidor (ver borrador-generico.js) a partir del config
        // que inyecta la vista. null si esta deshabilitado. idRegistro viaja como el IdEmbutido
        // ORIGINAL que se esta reemplazando (editar = anular+recrear en este modulo, ver
        // docs/DECISIONS.md): el payload es siempre el mismo objeto de una alta nueva.
        function crearBorradorGenerico(cfgBorrador) {
            if (!cfgBorrador || cfgBorrador.habilitado !== true) return null;

            return window.BorradorGenerico.crear({
                modulo: cfgBorrador.modulo,
                habilitado: true,
                latidoSegundos: cfgBorrador.latidoSegundos,
                urls: cfgBorrador.urls,
                obtenerIdSucursal: function () { return toInt($('#IdSucursal').val()) || cfgBorrador.idSucursal || 0; },
                obtenerIdRegistro: function () { return cfgBorrador.idRegistro || null; },
                obtenerIdOperador: function () { return cfgBorrador.idOperador || 0; },
                obtenerNombreOperador: function () { return cfgBorrador.nombreOperador || ''; },
                obtenerSnapshot: buildDraft,
                hayCambios: function () { return state.vigia.hayCambios(); },
                obtenerContenido: function () { return state.vigia.contenido(); },
                obtenerCantLineas: function () { return (state.lineas || []).length; },
                obtenerResumen: function () {
                    var elaborado = ($elaboradoNombre.val() || '').trim();
                    var partes = [];
                    if (elaborado) partes.push(elaborado);
                    partes.push((state.lineas || []).length + ((state.lineas || []).length === 1 ? ' ingrediente' : ' ingredientes'));
                    return partes.join(' — ');
                },
                hayFormularioCargado: function () { return (state.lineas || []).length > 0; },
                finalizando: function () { return state.guardando === true; },
                aplicarPayload: function (payload) { applyDraft(payload); },
                renderizarLineas: function (payload) {
                    var manuales = (payload && payload.lineas) || [];
                    var formula = (payload && payload.formula) || [];
                    return manuales.concat(formula).filter(function (l) { return !!l; }).map(function (l) {
                        var kg = l.CantKg != null ? l.CantKg : l.Kgs;
                        return { codigo: l.Codigo, producto: l.Producto, cantidad: formatKg(kg) + ' kg' };
                    });
                }
            });
        }

        function applyDraft(draft) {
            if (!draft) return;
            if (state.vigia) state.vigia.marcarRecuperado();

            $('#IdSucursal').val(draft.idSucursal || $('#IdSucursal').val());
            $('#FechaEmbutido').val(draft.fechaEmbutido || $('#FechaEmbutido').val());
            $('#Observaciones').val(draft.observaciones || '');

            if (draft.elaborado) {
                $elaboradoId.val(draft.elaborado.id || '');
                $elaboradoCodigo.val(draft.elaborado.codigo || '');
                $elaboradoNombre.val(draft.elaborado.nombre || '');
                $elaboradoTipo.val(draft.elaborado.tipo || '');
                $elaboradoPromedio.val(draft.elaborado.promedio || '');
                $receta.val(draft.elaborado.receta || '');
            }

            if (draft.ingredienteActual) {
                $ingredienteId.val(draft.ingredienteActual.id || '');
                $ingredienteCodigo.val(draft.ingredienteActual.codigo || '');
                $ingredienteNombre.val(draft.ingredienteActual.nombre || '');
                $ingredienteTipo.val(draft.ingredienteActual.tipo || '');
                $ingredientePromedio.val(draft.ingredienteActual.promedio || '');
                $ingredienteKg.val(draft.ingredienteActual.cantKg || '');
                $balanza.prop('checked', draft.ingredienteActual.pesoBalanza === true);
            }

            state.lineas = $.isArray(draft.lineas) ? draft.lineas : [];
            state.formula = $.isArray(draft.formula) ? draft.formula : [];
            renderLineas();
            renderFormula();
            autoResizeTextarea($receta);

            // Formula secreta: el borrador no trae la formula; se pide de nuevo (el servidor decide si
            // sigue oculta o si hay una elevacion vigente) y recien ahi se pinta.
            if (draft.formulaSecreta === true && draft.elaborado && toInt(draft.elaborado.id) > 0) {
                state.formulaSecreta = true;
                state.formulaOculta = true;
                aplicarVisibilidadFormula();
                obtenerFormula(toInt(draft.elaborado.id));
            }
            scheduleDraft();
        }

        function clearWarning() {
            $warning.addClass('d-none').text('');
        }

        function focusIngredienteCodigo() {
            setTimeout(function () {
                $ingredienteCodigo.focus();
            }, 30);
        }

        function clearIngrediente() {
            $ingredienteId.val('');
            $ingredienteCodigo.val('');
            clearIngredienteSeleccion(false);
        }

        function clearIngredienteSeleccion(preserveCodigo) {
            if (tara) tara.descartar();
            var codigoActual = $ingredienteCodigo.val();
            $ingredienteNombre.val('');
            $ingredientePesable.val('');
            $ingredienteTipo.val('');
            $ingredientePromedio.val('');
            if (preserveCodigo) {
                $ingredienteCodigo.val(codigoActual);
            }
            if ($balanza.is(':checked') && state.balanzaDisponible && !state.balanzaDesactivadaManual) {
                mostrarPesoVigente();
            } else {
                $ingredienteKg.val('');
            }
            syncIngredienteReadonly();
        }

        function setIngrediente(producto) {
            $ingredienteId.val(producto.id || '');
            $ingredienteCodigo.val(producto.codigo || '');
            $ingredienteNombre.val(producto.nombre || '');
            $ingredientePesable.val(producto.pesable === true ? 'true' : 'false');
            $ingredienteTipo.val(producto.tipo || '');
            $ingredientePromedio.val(producto.promedio || 0);
            actualizarBalanzaSegunTipo();
            if (!ingredienteEsPesable()) {
                $ingredienteKg.val('');
            } else if ($balanza.is(':checked') && state.balanzaDisponible && !state.balanzaDesactivadaManual) {
                mostrarPesoVigente();
            }
            if (tara) {
                tara.descartar();
                if (usaBalanzaLineaActual()) tara.avisarAlPesar(String(producto.id || ''));
            }
            syncIngredienteReadonly();
        }

        function clearElaborado() {
            $elaboradoId.val('');
            if (!config.esEdicion) {
                $elaboradoCodigo.val('');
            }
            clearElaboradoSeleccion(config.esEdicion);
        }

        function clearElaboradoSeleccion(preserveCodigo) {
            var codigoActual = $elaboradoCodigo.val();
            $elaboradoNombre.val('');
            $elaboradoTipo.val('');
            $elaboradoPromedio.val('');
            $receta.val('');
            state.formula = [];
            state.formulaSecreta = false;
            state.formulaOculta = false;
            config.precioActualElaborado = 0;
            renderFormula();
            aplicarVisibilidadFormula();
            $elaboradoWarning.addClass('d-none').text('');
            autoResizeTextarea($receta);
            if (preserveCodigo) {
                $elaboradoCodigo.val(codigoActual);
            }
        }

        function setElaborado(producto) {
            $elaboradoId.val(producto.id || '');
            $elaboradoCodigo.val(producto.codigo || '');
            $elaboradoNombre.val(producto.nombre || '');
            $elaboradoTipo.val(producto.tipo || '');
            $elaboradoPromedio.val(producto.promedio || 0);

            if (producto.ingresoRapido === true) {
                // Elaborado de ingreso rapido elegido en Carga: la pantalla lo deja cargar con ingredientes a mano.
                $elaboradoWarning.removeClass('d-none').text('Este elaborado es de ingreso rápido (en Ingreso rápido se carga solo la cantidad y los ingredientes salen de la fórmula). Desde esta pantalla igual podés cargarlo con los ingredientes a mano.');
            } else {
                $elaboradoWarning.addClass('d-none').text('');
            }

            // Costeo (solo Admin): precio de venta actual del elaborado, para la comparacion
            // contra el precio sugerido -- viaja en la misma respuesta de busqueda del producto.
            config.precioActualElaborado = toFloat(producto.precioVenta);
            recalcularCosteoProduccion();

            obtenerFormula(producto.id);
        }

        function formatBool(v) {
            return v ? 'Si' : 'No';
        }

        // Costeo de produccion (solo Usuario.Admin): busca (y cachea por idCorte) el precio de
        // compra mas reciente y el precio de venta actual del ingrediente, y los aplica a toda
        // linea (manual o de formula) de ese producto que el usuario no haya editado a mano.
        function asegurarCostoIngrediente(idCorte) {
            if (!config.esAdmin || !idCorte || !config.obtenerPrecioCompraUrl) return;
            if (state.costoCache[idCorte]) {
                // Ya se pidio este idCorte antes (ej. aparece en la tabla manual y en la de
                // formula): aplica el valor cacheado a esta linea sin repetir el request.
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
                renderLineas();
                renderFormula();
            });
        }

        function aplicarCostoCacheALineas(idCorte) {
            var datos = state.costoCache[idCorte];
            if (!datos) return;

            [state.lineas, state.formula].forEach(function (arr) {
                arr.forEach(function (l) {
                    if (toInt(l.IdCorte) !== idCorte || l.CostoManual) return;
                    l.FuenteCosto = l.FuenteCosto || 'compra';
                    l.PrecioCompra = datos.precioCompra;
                    l.PrecioVenta = datos.precioVenta;
                    l.SinReferenciaCompra = datos.sinReferencia;
                    l.PrecioCosto = l.FuenteCosto === 'venta' ? datos.precioVenta : datos.precioCompra;
                });
            });
        }

        function renderCostoCeldaProduccion(linea, index, tabla) {
            var fuente = linea.FuenteCosto || 'compra';
            var kg = toFloat(tabla === 'manual' ? linea.CantKg : linea.Kgs);
            var costoLinea = toFloat(linea.PrecioCosto) * kg;
            var soloLectura = !!config.esAnulado;

            var html = '<td class="text-right produccion-costo-cell cc-ancho' + (state.mostrarCosteo ? '' : ' d-none') + '">';
            html += '<div class="btn-group btn-group-toggle btn-block mb-1" role="group">';
            html += '<button type="button" class="btn btn-sm ' + (fuente === 'compra' ? 'btn-primary' : 'btn-outline-secondary') + ' js-fuente-costo-produccion" data-tabla="' + tabla + '" data-index="' + index + '" data-fuente="compra"' + (soloLectura ? ' disabled' : '') + '>Compra</button>';
            html += '<button type="button" class="btn btn-sm ' + (fuente === 'venta' ? 'btn-primary' : 'btn-outline-secondary') + ' js-fuente-costo-produccion" data-tabla="' + tabla + '" data-index="' + index + '" data-fuente="venta"' + (soloLectura ? ' disabled' : '') + '>Venta</button>';
            html += '</div>';
            html += '<div class="input-group input-group-sm justify-content-end mb-1">';
            html += '<div class="input-group-prepend"><span class="input-group-text">$</span></div>';
            html += '<input type="text" class="form-control form-control-sm text-right js-precio-costo-produccion solo-decimal" style="max-width:100px" inputmode="decimal" data-tabla="' + tabla + '" data-index="' + index + '" value="' + (linea.PrecioCosto ? formatDinero(linea.PrecioCosto) : '') + '"' + (soloLectura ? ' readonly' : '') + ' />';
            html += '</div>';
            if (fuente === 'compra' && linea.SinReferenciaCompra) {
                html += '<span class="badge badge-warning d-block">Sin referencia</span>';
            } else {
                html += '<small class="text-muted d-block">$ ' + formatDinero(costoLinea) + '</small>';
            }
            html += '</td>';
            return html;
        }

        // Costo total de produccion = suma de los costos de linea de ambas tablas (manual + auto
        // de formula, en kg reales, sin pasar por porcentajes). Costo unitario = costo total /
        // total a producir (lblTotalProducir, ya calculado por renderLineas/renderFormula).
        function recalcularCosteoProduccion() {
            if (!config.esAdmin) return;

            var costoTotal = 0;
            state.lineas.forEach(function (l) { costoTotal += toFloat(l.PrecioCosto) * toFloat(l.CantKg); });
            state.formula.forEach(function (l) { costoTotal += toFloat(l.PrecioCosto) * toFloat(l.Kgs); });

            var totalProducir = toFloat($('#lblTotalProducir').text());
            var costoUnitario = totalProducir > 0 ? (costoTotal / totalProducir) : 0;
            var margen = toFloat($('#txtMargenCarga').val());
            var sugerido = costoUnitario > 0 ? costoUnitario * (1 + margen / 100) : 0;
            state.precioVentaSugerido = sugerido;

            var precioActual = toFloat(config.precioActualElaborado);
            $('#lblCostoTotalCarga').text('$ ' + formatDinero(costoTotal));
            $('#lblCostoUnitarioCarga').text('$ ' + formatDinero(costoUnitario));
            $('#lblPrecioActualCarga').text('$ ' + formatDinero(precioActual));
            $('#lblPrecioVentaSugeridoCarga').text('$ ' + formatDinero(sugerido));

            var diferencia = sugerido - precioActual;
            var diferenciaPct = precioActual > 0 ? (diferencia / precioActual * 100) : 0;
            var $diferencia = $('#lblDiferenciaPrecioCarga');
            $diferencia.text((diferencia >= 0 ? '+' : '') + '$ ' + formatDinero(diferencia) + ' (' + (diferencia >= 0 ? '+' : '') + formatDinero(diferenciaPct) + '%)');
            $diferencia.toggleClass('text-success', diferencia >= 0).toggleClass('text-danger', diferencia < 0);

            var idElaborado = toInt($elaboradoId.val());
            var puedeAplicar = costoTotal > 0 && sugerido > 0 && idElaborado > 0 && !config.esAnulado;
            $('#btnAplicarPrecioCarga').prop('disabled', !puedeAplicar);
        }

        function escapeHtml(valor) {
            return $('<div>').text(valor === null || valor === undefined ? '' : valor).html();
        }

        // Valor por el que se ordena cada linea manual en la lista (selector del celular).
        function valorOrdenLinea(linea, indice, clave) {
            switch (clave) {
                case 'producto': return String(linea.Producto || '').toLowerCase();
                case 'codigo': return String(linea.Codigo || '').toLowerCase();
                case 'cantKg': return toFloat(linea.CantKg);
                case 'balanza': return linea.PesoBalanza ? 1 : 0;
                case 'orden':
                default: return indice;
            }
        }

        // Copia de state.lineas con su indice real (indiceOriginal), ordenada y filtrada segun la lista del celular. No muta
        // state.lineas: el indice real es el que usan el tacho (data-index) y los hidden Lineas[i].
        function lineasVisibles() {
            var needle = $.trim(state.searchText || '').toLowerCase();
            return state.lineas
                .map(function (linea, index) { return { linea: linea, indiceOriginal: index }; })
                .filter(function (item) {
                    return !needle
                        || String(item.linea.Producto || '').toLowerCase().indexOf(needle) !== -1
                        || String(item.linea.Codigo || '').toLowerCase().indexOf(needle) !== -1;
                })
                .sort(function (a, b) {
                    var left = valorOrdenLinea(a.linea, a.indiceOriginal, state.sortKey);
                    var right = valorOrdenLinea(b.linea, b.indiceOriginal, state.sortKey);
                    var result = (typeof left === 'string' || typeof right === 'string')
                        ? String(left).localeCompare(String(right), 'es', { numeric: true, sensitivity: 'base' })
                        : (left === right ? 0 : (left > right ? 1 : -1));
                    if (result === 0) result = a.indiceOriginal - b.indiceOriginal;
                    return state.sortDirection === 'desc' ? result * -1 : result;
                });
        }

        // El selector "Ordenar" refleja el orden vigente (value "clave:direccion").
        function syncOrdenLineas() {
            var $orden = $('#ordenLineasElaborado');
            if (!$orden.length) return;
            var valor = state.sortKey + ':' + state.sortDirection;
            $orden.val($orden.find('option[value="' + valor + '"]').length ? valor : '');
        }

        // Flecha y resaltado en el encabezado de la tabla (escritorio); en celular no hay encabezados.
        function syncEncabezadosLineas() {
            window.OrdenTabla.sincronizarEncabezados($('#tablaLineasElaborado thead th[data-sort-key]'), state);
        }

        // Destello de alta: una fila es "nueva" en el repintado que sigue al alta y, ademas, durante lo que dura el destello. Esto ultimo
        // porque en Admin el costo del ingrediente llega por un request asincrono (asegurarCostoIngrediente) que repinta la tabla
        // enseguida; sin esta ventana ese repintado le sacaba la clase a la fila y cortaba el destello (verificado en el navegador 2026-11-24).
        function esFilaNueva(indice) {
            if (state.filasNuevas.indexOf(indice) >= 0) return true;
            return !!state.ultimaAlta && state.ultimaAlta.indice === indice && (Date.now() - state.ultimaAlta.momento) < DURACION_DESTELLO_ALTA_MS;
        }

        function renderLineas() {
            var html = '';
            var hidden = '';
            var totalManual = 0;

            // Total, costos y hidden inputs: siempre sobre state.lineas en orden de carga (el orden en pantalla no los afecta).
            state.lineas.forEach(function (linea, index) {
                totalManual += toFloat(linea.CantKg);
                if (config.esAdmin) asegurarCostoIngrediente(toInt(linea.IdCorte));

                hidden += '<input type="hidden" name="Lineas[' + index + '].IdCorte" value="' + (linea.IdCorte || 0) + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].Codigo" value="' + (linea.Codigo || 0) + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].Producto" value="' + $('<div>').text(linea.Producto || '').html() + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].TipoProducto" value="' + $('<div>').text(linea.TipoProducto || '').html() + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].CantKg" value="' + formatDecimalForPost(linea.CantKg) + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].PesoBalanza" value="' + (linea.PesoBalanza ? 'true' : 'false') + '" />';
                hidden += '<input type="hidden" name="Lineas[' + index + '].TaraGramos" value="' + toInt(linea.TaraGramos) + '" />';
            });

            // Filas visibles. Clases cc-*: en el celular la tabla es una lista (tabla-cards-lista-edicion, wwwroot/Content/css/tabla-cards.css);
            // cc-solo-card / cc-solo-tabla eligen que version de cada dato se ve en cada vista. En desktop no cambia nada.
            lineasVisibles().forEach(function (item) {
                var linea = item.linea;
                var textoBalanza = linea.PesoBalanza ? 'Pesado en balanza' : 'Sin balanza';
                var estaEditando = !!(state.editor && state.editor.index === item.indiceOriginal);
                var clasesFila = (estaEditando ? ' linea-fila-sel' : '')
                    + (state.filasCambiadas.indexOf(item.indiceOriginal) >= 0 ? ' linea-fila-cambiada' : '')
                    + (esFilaNueva(item.indiceOriginal) ? ' linea-fila-nueva' : '');
                // Lapiz (corregir kilos) junto al tacho; en modo vista lo oculta el CSS (linea-editor.css) y el clic se ignora.
                var botonLapiz = config.esAnulado ? '' : '<button type="button" class="btn btn-sm btn-outline-primary js-edit-linea" data-index="' + item.indiceOriginal + '" title="Corregir kilos" aria-label="Corregir kilos"><i class="fas fa-pen"></i></button>';
                // # = posicion en el orden de carga (indice real + 1); no cambia al ordenar la tabla.
                html += '<tr' + (clasesFila ? ' class="' + $.trim(clasesFila) + '"' : '') + '>'
                    + '<td class="text-center font-weight-bold cc-solo-tabla">' + (item.indiceOriginal + 1) + '</td>'
                    + '<td class="cc-solo-tabla">' + escapeHtml(linea.Codigo) + '</td>'
                    + '<td class="cc-l-cod cc-solo-card">Cód. ' + escapeHtml(linea.Codigo) + '</td>'
                    + '<td class="cc-l-prod"><strong class="cc-solo-card">' + escapeHtml(linea.Producto) + '</strong><span class="cc-solo-tabla">' + escapeHtml(linea.Producto) + '</span></td>'
                    + '<td class="text-right cc-l-kg">' + formatKg(linea.CantKg) + (window.CarnisysTaraCarga ? window.CarnisysTaraCarga.htmlLinea(linea.TaraGramos) : '') + '</td>'
                    + '<td class="text-center cc-l-bal cc-l-ultimo"><span class="cc-solo-tabla' + (linea.TaraAdvertida ? ' tara-advertida' : '') + '">' + formatBool(linea.PesoBalanza) + '</span>'
                    + '<i class="cc-solo-card fas fa-balance-scale ' + (linea.TaraAdvertida ? 'tara-advertida' : (linea.PesoBalanza ? 'text-primary' : 'cc-ico-off')) + '" role="img" aria-label="' + textoBalanza + '" title="' + textoBalanza + '"></i></td>'
                    + (config.esAdmin ? renderCostoCeldaProduccion(linea, item.indiceOriginal, 'manual') : '')
                    + '<td class="cc-l-acc linea-col-acciones">' + botonLapiz + '<button type="button" class="btn btn-sm btn-outline-danger js-remove-linea" data-index="' + item.indiceOriginal + '"' + (config.esAnulado ? ' disabled' : '') + ' title="Quitar línea" aria-label="Quitar línea"><i class="fas fa-trash"></i></button></td>'
                    + '</tr>';

                // Panel "Corregir linea" justo debajo de la fila que se esta corrigiendo.
                if (estaEditando) {
                    html += window.LineaEditor.htmlFila({
                        titulo: 'Corregir línea ' + (item.indiceOriginal + 1) + ' · ' + (linea.Producto || ''),
                        campos: [{ id: 'edtLineaKg', label: 'Kilos', valor: state.editor.valor }],
                        error: state.editor.error,
                        avisos: ['El cambio queda en el elaborado recién al tocar <b>Guardar</b>.'
                            + (linea.PesoBalanza ? ' Esta línea se pesó en balanza: al corregirla a mano deja de figurar como pesada en balanza.' : '')],
                        colspan: config.esAdmin ? 7 : 6
                    });
                }
            });
            state.filasCambiadas = [];
            // Si la fila nueva no quedo visible (la busqueda la oculta) no hay destello, y el aviso no se arrastra al proximo repintado.
            var hayFilaNueva = state.filasNuevas.length > 0;
            state.filasNuevas = [];

            if (!html) {
                var sinLineas = !state.lineas.length;
                html = '<tr class="js-empty-row"><td colspan="' + (config.esAdmin ? 7 : 6) + '" class="text-center text-muted">'
                    + (sinLineas ? 'Todavia no agregaste ingredientes manuales.' : 'Sin resultados.') + '</td></tr>';
            }

            $('#tablaLineasElaborado tbody').html(html);
            // En celular no se acerca la fila nueva con scroll (2026-11-25): con el teclado abierto la pagina saltaba hacia la lista y el foco
            // que vuelve a Codigo la subia de nuevo. La lista queda justo debajo del cuadro de carga y arranca con "ultimos primero", asi que
            // la fila nueva se ve sin mover la pagina. El destello sigue.
            var esCelular = !!(window.matchMedia && window.matchMedia('(max-width: 767.98px)').matches);
            if (hayFilaNueva && !esCelular && window.LineaEditor) window.LineaEditor.mostrarFilaNueva($('#tablaLineasElaborado tbody'));
            syncOrdenLineas();
            syncEncabezadosLineas();
            $('#lineasHiddenContainer').html(hidden);
            // Este reemplazo de DOM no dispara input/change -- sin este sync explicito,
            // edit-page-guard.js recien detecta la linea nueva en su polling de 700ms
            // (attachSyncTimer), dejando una ventana angosta donde __protegerSalida podria
            // seguir en false justo despues de agregar un ingrediente.
            window.EditPageGuard && window.EditPageGuard.sync();
            $('#lblTotalManual').text(formatKg(totalManual));
            // Resumen en la cabecera del sector "2 Ingredientes" (solo se ve en escritorio).
            $('#lblResumenIngredientes').text(state.lineas.length + (state.lineas.length === 1 ? ' ingrediente' : ' ingredientes') + ' · ' + formatKg(totalManual) + ' kg');
            recalcularFormula();
        }

        function renderFormula() {
            var html = '';
            var totalAuto = 0;
            if (state.formulaOculta) {
                // Formula secreta oculta: no se pinta ninguna fila (ni el mensaje de "sin formula").
                html = '';
            } else if (!state.formula.length) {
                html = '<tr><td colspan="' + (config.esAdmin ? 4 : 3) + '" class="text-center text-muted">El elaborado no tiene formula cargada.</td></tr>';
            } else {
                state.formula.forEach(function (item, index) {
                    if (item.AgregarAuto) {
                        totalAuto += toFloat(item.Kgs);
                    }
                    if (config.esAdmin) asegurarCostoIngrediente(toInt(item.IdCorte));
                    // Celular (lista): ingrediente + kilos arriba y debajo "Auto" (se agrega solo al guardar) o "Manual" (la columna "Auto" de desktop se oculta).
                    html += '<tr>'
                        + '<td class="cc-l-prod">' + item.Producto + '</td>'
                        + '<td class="text-right cc-l-kg">' + formatKg(item.Kgs) + '</td>'
                        // Escritorio: chip "Auto" (verde) o "Manual" (borde azul) en vez de Si/No, para distinguir de un vistazo que ingredientes se agregan solos.
                        + '<td class="text-center cc-solo-tabla"><span class="pt-chip ' + (item.AgregarAuto ? 'pt-chip-auto' : 'pt-chip-manual') + '">' + (item.AgregarAuto ? 'Auto' : 'Manual') + '</span></td>'
                        + '<td class="cc-l-cod cc-solo-card" title="' + (item.AgregarAuto ? 'Se agrega solo al guardar' : 'No se agrega solo') + '">' + (item.AgregarAuto ? 'Auto' : 'Manual') + '</td>'
                        + (config.esAdmin ? renderCostoCeldaProduccion(item, index, 'formula') : '')
                        + '</tr>';
                });
            }
            $('#tablaFormulaElaborado tbody').html(html);
            $('#lblTotalProducir').text(formatKg(toFloat($('#lblTotalManual').text()) + totalAuto));
            recalcularCosteoProduccion();
        }

        function recalcularFormula() {
            if (!state.formula.length) {
                renderFormula();
                return;
            }

            var autoCodes = {};
            state.formula.forEach(function (item) {
                if (item.AgregarAuto) autoCodes[String(item.Codigo)] = true;
            });

            var totalKgSinCond = 0;
            state.lineas.forEach(function (linea) {
                if (!autoCodes[String(linea.Codigo)]) {
                    totalKgSinCond += toFloat(linea.CantKg);
                }
            });

            state.formula = state.formula.map(function (item) {
                var copy = $.extend({}, item);
                copy.Kgs = Math.round((0.01 * totalKgSinCond * toFloat(copy.Porcentaje)) * 1000) / 1000;
                return copy;
            });

            renderFormula();
        }

        // Formula secreta: muestra u oculta receta, tabla de formula, "Total a producir" y costeo segun
        // state.formulaOculta, y el candado / panel "Ver fórmula" / boton "Ocultar" segun el estado.
        function aplicarVisibilidadFormula() {
            var oculta = state.formulaOculta;
            $('#bloqueRecetaCarga').toggleClass('d-none', oculta);
            $('#bloqueFormulaCarga').toggleClass('d-none', oculta);
            $('#filaTotalProducirCarga').toggleClass('d-none', oculta);
            $('#adminCosteoCargaWrap').toggleClass('d-none', oculta);
            $('#panelFormulaSecretaCarga').toggleClass('d-none', !oculta);
            $('#iconoFormulaSecretaCarga').toggleClass('d-none', !state.formulaSecreta);
            $('#btnOcultarFormulaCarga').toggleClass('d-none', !(state.formulaSecreta && !oculta));

            // El aviso de salir sin guardar / el servidor se encargan de revocar la elevacion al salir.
            if (state.formulaSecreta && !state.formulaBeaconRegistrado && window.FormulaSecreta) {
                state.formulaBeaconRegistrado = true;
                window.FormulaSecreta.ocultarAlSalir(formulaCfg());
            }
        }

        function formulaCfg() {
            var urls = config.formulaUrls || {};
            return { autorizarUrl: urls.autorizar, ocultarUrl: urls.ocultar };
        }

        function resetFormula() {
            state.formula = [];
            state.formulaSecreta = false;
            state.formulaOculta = false;
            $receta.val('');
            renderFormula();
            aplicarVisibilidadFormula();
            autoResizeTextarea($receta);
        }

        function obtenerFormula(idCorte) {
            if (!idCorte || !config.obtenerFormulaUrl) {
                resetFormula();
                return;
            }

            $.get(config.obtenerFormulaUrl, { idCorte: idCorte })
                .done(function (resp) {
                    if (!resp || !resp.ok) {
                        resetFormula();
                        return;
                    }

                    var lineas = $.isArray(resp.formula) ? resp.formula.slice() : [];
                    state.formulaSecreta = resp.secreta === true;
                    // Secreta y sin lineas = el servidor la esta ocultando (no hay elevacion vigente).
                    state.formulaOculta = state.formulaSecreta && lineas.length === 0;

                    $receta.val(state.formulaOculta ? '' : (resp.receta || ''));
                    state.formula = state.formulaOculta ? [] : lineas;
                    recalcularFormula();
                    aplicarVisibilidadFormula();
                    autoResizeTextarea($receta);
                })
                .fail(function () {
                    resetFormula();
                });
        }

        // "Ver fórmula": re-login de alguien con permiso y recien despues se pide la formula.
        $('#btnVerFormulaCarga').on('click', function () {
            var idCorte = toInt($elaboradoId.val());
            if (!idCorte || !window.FormulaSecreta) return;

            window.FormulaSecreta.ver(formulaCfg(), { idCorte: idCorte }).then(function (autorizado) {
                if (autorizado) obtenerFormula(idCorte);
            });
        });

        // "Ocultar": quita la elevacion en el servidor y vacia la formula del cliente (y el costeo
        // derivado, que se recalcula en cero) antes de marcarla oculta.
        $('#btnOcultarFormulaCarga').on('click', function () {
            var idCorte = toInt($elaboradoId.val());
            if (!window.FormulaSecreta) return;

            window.FormulaSecreta.ocultar(formulaCfg(), idCorte).then(function () {
                state.formula = [];
                state.formulaOculta = true;
                $receta.val('');
                renderFormula();
                aplicarVisibilidadFormula();
            });
        });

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

        function renderBalanzaStatus(payload) {
            if (window.CarnisysBalanzaUtils && typeof window.CarnisysBalanzaUtils.renderStatus === 'function') {
                window.CarnisysBalanzaUtils.renderStatus('#estadoBalanzaElaborado', '#barraBalanzaElaborado', payload);
            }
        }

        function syncBalanzaStatusVisibility() {
            $('#balanzaStatusWrapElaborado').toggle(!!$balanza.is(':checked'));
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
            showAlert('warning', 'Balanza', 'Se perdió la conexión con la balanza. Cargue la cantidad a mano o vuelva a activarla con *.', $ingredienteKg);
        }

        function aplicarLecturaBalanza(payload) {
            var normalized = normalizarBalanzaPayload(payload);
            state.balanzaDisponible = normalized.conectada === true;
            state.balanzaUltimaLectura = normalized;
            renderBalanzaStatus(payload);
            syncIngredienteReadonly();
            registrarChequeoBalanza(normalized.conectada === true);
            // El detector ve todas las lecturas, tambien sin ingrediente o con uno no pesable: la tara se suele poner antes.
            // 2026-12-11: con la balanza conectada la tara se detecta y se muestra siempre, use o no la balanza para los kilos.
            if (tara) tara.lectura(normalized);

            if (!$balanza.is(':checked') || state.balanzaDesactivadaManual) {
                return;
            }

            var hayIngrediente = toInt($ingredienteId.val()) > 0;
            if (hayIngrediente && !ingredienteEsPesable()) {
                return;
            }

            // Con la balanza activa Cantidad muestra SOLO la lectura vigente: si la balanza no responde, el agente se traba o la lectura
            // tiene error, el ultimo peso deja de verse al vencer (CarnisysBalanza.lecturaVigente) en vez de quedar pegado (2026-11-20).
            mostrarPesoVigente();
        }

        // Pone en Cantidad el peso de la lectura vigente de la balanza, o lo vacia si no hay ninguna.
        function mostrarPesoVigente() {
            var vigente = window.CarnisysBalanza ? window.CarnisysBalanza.lecturaVigente() : null;
            $ingredienteKg.val(vigente ? (vigente.pesoDisplay || vigente.pesoTexto || formatKg(vigente.peso)) : '');
        }

        function aplicarStatusBalanza(payload) {
            var normalized = normalizarBalanzaPayload(payload);
            state.balanzaDisponible = normalized.conectada === true;
            renderBalanzaStatus(payload);
            syncIngredienteReadonly();
            registrarChequeoBalanza(normalized.conectada === true);
        }

        function balanzaConectadaDesdePayload(data) {
            return normalizarBalanzaPayload(data).conectada === true;
        }

        function verificarBalanza(callback) {
            if (!window.CarnisysBalanza) {
                state.balanzaDisponible = false;
                renderBalanzaStatus(null);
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
                        syncIngredienteReadonly();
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
                syncIngredienteReadonly();
                if (typeof callback === 'function') callback(false);
            });
        }

        function verificarBalanzaInicial() {
            verificarBalanza(function (disponible) {
                if (!disponible) {
                    state.balanzaDesactivadaManual = true;
                    $balanza.prop('checked', false);
                } else if ($balanza.is(':checked') && !state.balanzaDesactivadaManual && window.CarnisysBalanza) {
                    // El tilde viene marcado de entrada: sin activar() el cliente no pide /peso y Cantidad quedaba congelada con la
                    // lectura de cuando se abrio la pantalla hasta tocar * (causa del peso viejo, 2026-11-20).
                    window.CarnisysBalanza.activar();
                }
                syncIngredienteReadonly();
            });
        }

        function actualizarBalanzaSegunTipo() {
            if (!ingredienteEsPesable()) {
                $ingredienteKg.val('');
            }
            syncIngredienteReadonly();
        }

        // Cantidad (kg) con el foco SIEMPRE (2026-11-13, igual que Kgs. en Movimientos): tambien con la balanza activa (campo de solo lectura),
        // para que Enter registre el ingrediente.
        function enfocarKg() {
            setTimeout(function () { $ingredienteKg.focus().select(); }, 20);
        }

        function intentarLeerBalanza() {
            verificarBalanza(function (disponible, data) {
                if (!disponible) {
                    $balanza.prop('checked', false);
                    // Cantidad queda vacia: si habia un valor tipeado a mano, un Enter distraido lo guardaria.
                    $ingredienteKg.val('');
                    syncIngredienteReadonly();
                    showAlert('warning', 'Balanza', 'No hay balanza conectada.');
                    enfocarKg();
                    return;
                }

                if (window.CarnisysBalanza) {
                    window.CarnisysBalanza.activar();
                }
                aplicarLecturaBalanza(data);
                enfocarKg();
            });
        }

        // Orden del modal de acumulados (independiente del de la tabla principal). Arranca por codigo y se reinicia cada vez que se abre.
        var acumuladosOrden = { sortKey: 'codigo', sortDirection: 'asc' };

        // Columna "Veces" y detalle por carga del modal (helper acumulados-detalle.js). Se redibuja al abrir/cerrar un detalle o filtrar.
        var acumuladosDetalle = window.AcumuladosDetalle.crear({
            modal: '#modalAcumuladosElaborado',
            tabla: '#tablaAcumuladosElaborado',
            alCambiar: function () { renderAcumulados(); }
        });

        // Agrupa las lineas por producto sumando kilos. "orden" = posicion de la primera carga de ese producto (columna #); se cuenta
        // aparte porque Object.keys reordena las claves numericas por valor y no conserva el orden de insercion.
        // "veces" = en cuantos items esta el producto y "cargas" = cada una, con su # de la tabla principal (indice + 1).
        function buildAcumulados() {
            var map = {};
            var siguienteOrden = 1;

            state.lineas.forEach(function (linea, indice) {
                var key = String(linea.IdCorte || linea.Codigo || '');
                if (!map[key]) {
                    map[key] = {
                        clave: key,
                        orden: siguienteOrden++,
                        codigo: linea.Codigo || '',
                        producto: linea.Producto || '',
                        cantidad: 0,
                        veces: 0,
                        cargas: []
                    };
                }
                map[key].cantidad += toFloat(linea.CantKg);
                map[key].veces++;
                map[key].cargas.push({ item: indice + 1, cantidad: toFloat(linea.CantKg) });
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

        function renderAcumulados() {
            var items = buildAcumulados();
            var html = '';
            // Repetidos = productos cargados en mas de un item; "Solo repetidos" muestra unicamente esos.
            var repetidos = items.filter(function (item) { return item.veces > 1; });
            var visibles = acumuladosDetalle.soloRepetidos() ? repetidos : items;

            window.OrdenTabla.sincronizarEncabezados($('#tablaAcumuladosElaborado thead th[data-sort-key]'), acumuladosOrden);
            acumuladosDetalle.pintarResumen(items.length, state.lineas.length, repetidos.length);

            if (!visibles.length) {
                html = '<tr class="js-empty-row"><td colspan="5" class="text-center text-muted">'
                    + acumuladosDetalle.textoVacio('No hay productos cargados.') + '</td></tr>';
            } else {
                visibles.forEach(function (item) {
                    // Columna del detalle desplegable: cada carga y, al pie, el total (igual a la fila acumulada).
                    var columnasDetalle = [
                        { titulo: 'Cantidad', valor: function (carga) { return formatKg(carga.cantidad); }, total: formatKg(item.cantidad) }
                    ];
                    // Celular (tarjeta): "Veces" va junto al codigo; en la tabla de escritorio tiene su propia columna (cc-solo-tabla).
                    html += '<tr' + acumuladosDetalle.atributosFila(item.clave, item.veces) + '>'
                        + '<td class="text-center font-weight-bold cc-solo-tabla">' + item.orden + '</td>'
                        + '<td class="cc-solo-tabla">' + escapeHtml(item.codigo) + '</td>'
                        + '<td class="cc-l-cod cc-solo-card">Cód. ' + escapeHtml(item.codigo) + ' &nbsp;' + acumuladosDetalle.vecesHtml(item.veces) + '</td>'
                        + '<td class="cc-l-prod">' + escapeHtml(item.producto) + '</td>'
                        + '<td class="text-right cc-l-kg">' + formatKg(item.cantidad) + '</td>'
                        + '<td class="text-center text-nowrap cc-solo-tabla">' + acumuladosDetalle.vecesHtml(item.veces) + '</td>'
                        + '</tr>'
                        + acumuladosDetalle.filaDetalle(item.clave, item.producto, item.veces, item.cargas, columnasDetalle, 6);
                });
            }

            $('#tbodyAcumuladosElaborado').html(html);
        }

        function validarLineaActual() {
            state.pesoBalanzaValidado = null;
            var parsedKg = parseDecimal($ingredienteKg.val());
            if (toInt($ingredienteId.val()) <= 0) {
                showAlert('warning', 'Ingrediente', 'Selecciona un ingrediente valido.');
                focusIngredienteCodigo();
                return false;
            }
            if (usaBalanzaLineaActual()) {
                // Con la balanza activa el peso sale de la lectura vigente (no de lo que quedo en el campo): sin lectura fresca,
                // con peso inestable o en cero no se agrega (docs/DECISIONS.md "Balanza: lectura vigente", 2026-11-20).
                var chequeo = window.CarnisysBalanza.validarParaAgregar();
                if (!chequeo.ok) {
                    mostrarPesoVigente();
                    showAlert('warning', 'Balanza', chequeo.mensaje, $ingredienteKg);
                    return false;
                }
                $ingredienteKg.val(chequeo.lectura.pesoDisplay || chequeo.lectura.pesoTexto || formatKg(chequeo.lectura.peso));
                // agregarLinea guarda exactamente este peso (el mismo que se acaba de mostrar).
                state.pesoBalanzaValidado = chequeo.lectura.peso;
                return true;
            }
            if (($ingredienteKg.val() || '').trim() === '' || !parsedKg.ok || parsedKg.value <= 0) {
                showAlert('warning', 'Ingrediente', 'Ingresa una cantidad de kilos mayor a cero.', $ingredienteKg);
                return false;
            }
            return true;
        }

        // La linea actual se pesa en balanza: tilde activo (no desactivado a mano) e ingrediente pesable.
        function usaBalanzaLineaActual() {
            return !!(window.CarnisysBalanza && $balanza.is(':checked') && !state.balanzaDesactivadaManual && ingredienteEsPesable());
        }

        function agregarLinea() {
            clearWarning();
            if (!validarLineaActual()) {
                window.BusquedaFeedback && window.BusquedaFeedback.beepError();
                return;
            }

            var usaBalanza = usaBalanzaLineaActual();
            if (tara && !tara.antesDeAgregar(usaBalanza)) return;

            var linea = {
                IdCorte: toInt($ingredienteId.val()),
                Codigo: toInt($ingredienteCodigo.val()),
                Producto: $ingredienteNombre.val(),
                TipoProducto: $ingredienteTipo.val(),
                CantKg: state.pesoBalanzaValidado != null ? state.pesoBalanzaValidado : toFloat($ingredienteKg.val()),
                PesoBalanza: $balanza.is(':checked'),
                FuenteCosto: 'compra',
                PrecioCosto: 0,
                PrecioCompra: 0,
                PrecioVenta: 0,
                SinReferenciaCompra: true
            };
            if (tara) {
                var marca = tara.registrar(usaBalanza);
                linea.TaraGramos = marca.taraGramos;
                linea.TaraAdvertida = marca.advertida; // solo en pantalla: no se guarda
            }

            state.lineas.push(linea);
            // Destello de la fila recien agregada (indice real = ultimo; no depende del orden en pantalla).
            state.filasNuevas = [state.lineas.length - 1];
            state.ultimaAlta = { indice: state.lineas.length - 1, momento: Date.now() };
            renderLineas();
            clearIngrediente();
            // El pitido de exito (abajo) reemplaza al alert de "Agregado correctamente" -- ya no se
            // muestra en exito, solo queda el feedback sonoro. Los warnings/errores si se siguen viendo.
            window.BusquedaFeedback && window.BusquedaFeedback.beepExito();
            capturarRespaldo('Elaborado');
            scheduleDraft();
            focusIngredienteCodigo();
        }

        function buscarPorCodigo($codigo, callback) {
            var codigo = toInt($codigo.val());
            if (!codigo || !config.buscarProductoPorCodigoUrl) return;
            var esElaborado = $codigo.is($elaboradoCodigo);
            if (esElaborado) {
                state.elaboradoRequestSeq += 1;
            } else {
                state.ingredienteRequestSeq += 1;
            }

            var requestSeq = esElaborado ? state.elaboradoRequestSeq : state.ingredienteRequestSeq;

            $.get(config.buscarProductoPorCodigoUrl, { codigo: codigo })
                .done(function (resp) {
                    if (requestSeq !== (esElaborado ? state.elaboradoRequestSeq : state.ingredienteRequestSeq)) return;
                    if (resp && resp.ok) {
                        if (esElaborado) setElaborado(resp);
                        else setIngrediente(resp);

                        if (typeof callback === 'function') callback(true, resp);
                    } else {
                        if (esElaborado) {
                            clearElaboradoSeleccion(true);
                            $elaboradoNombre.val('No existe o sin coincidencia');
                            $elaboradoCodigo.val(codigo);
                        } else {
                            clearIngredienteSeleccion(true);
                            $ingredienteNombre.val('No existe o sin coincidencia');
                            $ingredienteCodigo.val(codigo);
                        }
                        if (typeof callback === 'function') callback(false);
                    }
                })
                .fail(function () {
                    if (requestSeq !== (esElaborado ? state.elaboradoRequestSeq : state.ingredienteRequestSeq)) return;
                    if (esElaborado) {
                        // La consulta fallo (corte o error): el codigo puede estar bien.
                        clearElaboradoSeleccion(true);
                        $elaboradoNombre.val('No se pudo buscar');
                    } else {
                        clearIngredienteSeleccion(true);
                        $ingredienteNombre.val('No se pudo buscar');
                    }
                    if (typeof callback === 'function') callback(false);
                });
        }

        function openModalElaborado() {
            window.abrirBuscarProductoModal({
                modalSelector: '#modalBuscarElaborado',
                mostrarPrecio: false,
                onSelect: function (producto) {
                    $elaboradoCodigo.val(producto.codigo || '');
                    buscarPorCodigo($elaboradoCodigo, function (ok) {
                        if (ok) focusIngredienteCodigo();
                    });
                }
            });
        }

        function openModalIngrediente() {
            window.abrirBuscarProductoModal({
                modalSelector: '#modalBuscarIngrediente',
                mostrarPrecio: false,
                onSelect: function (producto) {
                    $ingredienteCodigo.val(producto.codigo || '');
                    buscarPorCodigo($ingredienteCodigo, function (ok) {
                        if (ok) $ingredienteKg.focus().select();
                    });
                }
            });
        }

        function validarFormulario() {
            if (config.esEdicion && !config.permiteGuardarEdicion) return 'La modificación del elaborado existente todavía no está habilitada en Web.';
            if (toInt($('#IdSucursal').val()) <= 0) return 'Debe seleccionar una sucursal.';
            if (toInt($elaboradoId.val()) <= 0) return 'Debe seleccionar el elaborado.';
            if (!state.lineas.length) return 'Debe agregar al menos un ingrediente manual.';
            return '';
        }

        $(document).on('click', '.js-remove-linea', function () {
            if (config.esAnulado) return;
            // Modo vista (2026-11-19): las lineas se dibujan despues de que edit-readonly.js bloquea el formulario, asi que el tacho
            // quedaba activo y permitia quitar ingredientes sin haber tocado Modificar. El CSS tambien lo oculta (_Styles.cshtml).
            if ($form.hasClass('edit-readonly-active')) return;
            var index = toInt($(this).data('index'));
            // Quitar una linea corre los indices de las siguientes: el panel de corregir se cierra.
            state.editor = null;
            state.lineas.splice(index, 1);
            renderLineas();
            capturarRespaldo('Elaborado');
            scheduleDraft();
        });

        // ---- Corregir una linea (2026-11-19) ----
        // Lapiz de la fila -> panel debajo con los kilos. Aplicar cambia solo la linea en memoria (el registro se guarda recien con Guardar).
        // Una linea pesada en balanza y corregida a mano deja de figurar como pesada en balanza. Mismas reglas que al agregar: kilos > 0.
        function cerrarEditorLinea() {
            if (!state.editor) return;
            state.editor = null;
            renderLineas();
            focusIngredienteCodigo();
        }

        function aplicarEditorLinea() {
            if (!state.editor) return;
            var linea = state.lineas[state.editor.index];
            if (!linea) { state.editor = null; renderLineas(); return; }

            var kilos = parseDecimal(state.editor.valor);
            if (!kilos.ok || kilos.value <= 0) {
                state.editor.error = 'Ingresá una cantidad de kilos mayor a cero.';
                window.LineaEditor.mostrarError(state.editor.error);
                window.LineaEditor.enfocar('edtLineaKg');
                return;
            }

            // Sin cambios: solo se cierra el panel (no ensucia el registro ni destella).
            if (kilos.value !== toFloat(linea.CantKg)) {
                linea.CantKg = kilos.value;
                linea.PesoBalanza = false;
                linea.TaraGramos = 0;          // kilos corregidos a mano: la tara de la pesada ya no corresponde
                linea.TaraAdvertida = false;
                state.filasCambiadas = [state.editor.index];
                capturarRespaldo('Elaborado');
                scheduleDraft();
            }
            state.editor = null;
            renderLineas();
            focusIngredienteCodigo();
        }

        // Abre el panel "Corregir linea" de la linea con ese indice REAL en state.lineas. Lo usan el lapiz de cada fila y el de la franja
        // del ultimo ingrediente (celular).
        function abrirEditorLinea(index) {
            if (config.esAnulado) return;
            // Modo vista: hay que apretar Modificar primero (el CSS tambien oculta el lapiz).
            if ($form.hasClass('edit-readonly-active')) return;
            var linea = state.lineas[index];
            if (!linea) return;
            state.editor = { index: index, valor: formatKg(linea.CantKg), error: '' };
            renderLineas();
            window.LineaEditor.enfocar('edtLineaKg');
        }

        $(document).on('click', '.js-edit-linea', function () {
            abrirEditorLinea(toInt($(this).data('index')));
        });

        // Celular (<768 px, pedido 2026-12-04): para que el cuadro de Ingredientes ocupe lo minimo las etiquetas Codigo / Ingrediente / Cantidad
        // se ocultan por CSS (quedan para lectores de pantalla) y su texto pasa a placeholder. Solo se pone en celular y solo si el campo no trae
        // uno propio; se saca al cruzar a tablet/escritorio (rotar el telefono, cambiar el ancho de la ventana) para no duplicar la etiqueta
        // visible. En escritorio >= 1200 px los placeholders los pone pantalla-trabajo.js por su cuenta (no se tocan: llevan otra marca).
        var PLACEHOLDERS_CELULAR = { txtCodigoIngrediente: 'Código', txtIngredienteNombre: 'Ingrediente', txtKgIngrediente: 'Cantidad (kg)' };
        var mqPlaceholdersCelular = window.matchMedia ? window.matchMedia('(max-width: 767.98px)') : null;

        function syncPlaceholdersCelular() {
            var esCelular = !!(mqPlaceholdersCelular && mqPlaceholdersCelular.matches);
            Object.keys(PLACEHOLDERS_CELULAR).forEach(function (id) {
                var campo = document.getElementById(id);
                if (!campo) return;
                if (esCelular) {
                    if (!campo.getAttribute('placeholder')) {
                        campo.setAttribute('placeholder', PLACEHOLDERS_CELULAR[id]);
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
            onAplicar: aplicarEditorLinea,
            onCancelar: cerrarEditorLinea,
            onInput: function (idCampo, valor) {
                if (!state.editor) return;
                state.editor.valor = valor;
                state.editor.error = '';
                window.LineaEditor.mostrarError('');
            }
        });

        // Costeo: toggle Compra/Venta y precio editable por linea, en cualquiera de las dos
        // tablas (manual o formula automatica) -- data-tabla indica el array a modificar.
        function arrayCosteoPorTabla(tabla) {
            return tabla === 'manual' ? state.lineas : state.formula;
        }

        $(document).on('click', '.js-fuente-costo-produccion', function () {
            if (config.esAnulado) return;
            var tabla = $(this).attr('data-tabla');
            var index = toInt($(this).attr('data-index'));
            var fuente = $(this).attr('data-fuente');
            var arr = arrayCosteoPorTabla(tabla);
            if (!arr[index]) return;
            arr[index].FuenteCosto = fuente;
            arr[index].PrecioCosto = fuente === 'venta' ? arr[index].PrecioVenta : arr[index].PrecioCompra;
            arr[index].CostoManual = true;
            renderLineas();
        });

        $(document).on('change', '.js-precio-costo-produccion', function () {
            var tabla = $(this).attr('data-tabla');
            var index = toInt($(this).attr('data-index'));
            var arr = arrayCosteoPorTabla(tabla);
            if (!arr[index]) return;
            arr[index].PrecioCosto = toFloat($(this).val());
            arr[index].CostoManual = true;
            if (arr[index].FuenteCosto === 'compra') arr[index].SinReferenciaCompra = false;
            renderLineas();
        });

        $('#txtMargenCarga').on('change input', recalcularCosteoProduccion);

        // Interruptor de costeo (pedido 2026-09-22): apagado por defecto. Controla ambas columnas
        // Costo (manual y formula) y el panel de la derecha.
        $('#chkMostrarCosteoCarga').on('change', function () {
            state.mostrarCosteo = $(this).is(':checked');
            $('#colCostoManualCarga, #colCostoFormulaCarga').toggleClass('d-none', !state.mostrarCosteo);
            $('#bloqueCosteoCarga').toggleClass('d-none', !state.mostrarCosteo);
            renderLineas();
        });

        $('#btnAplicarPrecioCarga').on('click', function () {
            var idElaborado = toInt($elaboradoId.val());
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

        $('#btnBuscarElaborado').on('click', function (e) {
            if (config.esAnulado) return;
            e.preventDefault();
            openModalElaborado();
        });

        $('#btnBuscarIngrediente').on('click', function (e) {
            if (config.esAnulado) return;
            e.preventDefault();
            openModalIngrediente();
        });

        $('#btnAgregarIngrediente').on('click', function () {
            if (config.esAnulado) return;
            agregarLinea();
        });

        // Clic en un encabezado del modal: ordena los acumulados (el modal esta fuera del form, por eso delegado en document).
        $(document).on('click', '#tablaAcumuladosElaborado thead th[data-sort-key]', function () {
            var clave = String($(this).data('sort-key') || '');
            if (!clave) return;
            window.OrdenTabla.alternar(acumuladosOrden, clave);
            renderAcumulados();
        });

        $('#btnVerAcumuladosElaborado').on('click', function () {
            acumuladosOrden.sortKey = 'codigo';
            acumuladosOrden.sortDirection = 'asc';
            acumuladosDetalle.reiniciar();
            renderAcumulados();
            $('#modalAcumuladosElaborado').modal('show');
        });

        $('#btnAnularElaborado').on('click', function () {
            if (!config.puedeAnular) return;

            var ejecutar = function () {
                $.ajax({
                    url: config.anularUrl,
                    type: 'POST',
                    data: {
                        __RequestVerificationToken: $form.find('input[name="__RequestVerificationToken"]').val(),
                        idEmbutido: toInt($('#IdEmbutido').val()),
                        // Persona elegida en la cuenta de produccion: el server suma su permiso por fecha (ElevacionRegistroHelper).
                        idUsuarioCreador: parseInt(window.IdUsuarioCreadorPreseleccionado, 10) || 0
                    }
                }).done(function (resp) {
                    if (!resp || !resp.ok) {
                        if (window.AutorizacionRegistro && window.AutorizacionRegistro.ofreceAutorizacion(resp)) {
                            window.AutorizacionRegistro.resolver(resp).then(function (autorizado) { if (autorizado) ejecutar(); });
                            return;
                        }
                        showAlert('error', 'Elaborado', (resp && resp.mensaje) || 'No se pudo anular el elaborado.');
                        return;
                    }
                    clearDraft();
                    window.location.href = config.urlVolver || resp.redirectUrl || config.redirectUrl || '/Elaborados';
                }).fail(function (xhr) {
                    var mensaje = 'No se pudo anular el elaborado.';
                    if (xhr && xhr.responseJSON && xhr.responseJSON.mensaje) mensaje = xhr.responseJSON.mensaje;
                    showAlert('error', 'Elaborado', mensaje);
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

        $elaboradoCodigo.on('keydown', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                window.clearTimeout(state.elaboradoTimer);
                buscarPorCodigo($elaboradoCodigo, function (ok) {
                    if (ok) focusIngredienteCodigo();
                });
            } else if (e.key === 'F9') {
                e.preventDefault();
                openModalElaborado();
            }
        });

        $ingredienteCodigo.on('keydown', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                window.clearTimeout(state.ingredienteTimer);
                buscarPorCodigo($ingredienteCodigo, function (ok) {
                    if (ok) $ingredienteKg.focus().select();
                });
            } else if (e.key === 'F10') {
                e.preventDefault();
                openModalIngrediente();
            }
        });

        $ingredienteKg.on('keydown', function (e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                agregarLinea();
            }
        });

        $elaboradoCodigo.on('input', function () {
            window.clearTimeout(state.elaboradoTimer);

            var raw = ($elaboradoCodigo.val() || '').trim();
            if (!raw) {
                clearElaborado();
                return;
            }

            if (!/^\d+$/.test(raw)) {
                clearElaborado();
                $elaboradoCodigo.val(raw.replace(/\D/g, ''));
                return;
            }

            state.elaboradoTimer = setTimeout(function () {
                buscarPorCodigo($elaboradoCodigo);
            }, 250);
        });

        $ingredienteCodigo.on('input', function () {
            window.clearTimeout(state.ingredienteTimer);

            var raw = ($ingredienteCodigo.val() || '').trim();
            if (!raw) {
                clearIngrediente();
                return;
            }

            if (!/^\d+$/.test(raw)) {
                clearIngrediente();
                $ingredienteCodigo.val(raw.replace(/\D/g, ''));
                return;
            }

            state.ingredienteTimer = setTimeout(function () {
                buscarPorCodigo($ingredienteCodigo);
            }, 250);
        });

        $balanza.on('change', function () {
            if (config.esAnulado) return;
            if ($balanza.is(':checked')) {
                state.balanzaDesactivadaManual = false;
                actualizarBalanzaSegunTipo();
                if ($balanza.is(':checked')) intentarLeerBalanza();
            } else {
                state.balanzaDesactivadaManual = true;
                if (window.CarnisysBalanza) {
                    window.CarnisysBalanza.desactivar();
                }
                // La tara se sigue viendo: la lectura de fondo (onPesoFondo) la mantiene al dia.
                // Al dejar de leer la balanza Cantidad se vacia (no queda el ultimo peso leido para guardar por error).
                $ingredienteKg.val('');
            }
            syncBalanzaStatusVisibility();
            syncIngredienteReadonly();
            // Tocar el icono de la balanza deja el cursor en Cantidad (igual que la tecla *).
            enfocarKg();
        });

        $(document).on('keydown.elaboradosCarga', function (e) {
            if (config.esAnulado) return;
            var tag = e.target && e.target.tagName ? e.target.tagName.toLowerCase() : '';
            var key = String(e.key || '').toLowerCase();
            if (tag === 'textarea') return;
            // Dentro del panel de corregir una linea los atajos de la pantalla (ej. * de la balanza) no aplican: se escribe un numero.
            if ($(e.target).closest('.linea-editor').length) return;

            if (e.key === 'F9') {
                e.preventDefault();
                openModalElaborado();
                return;
            }

            if (e.key === 'F10') {
                e.preventDefault();
                openModalIngrediente();
                return;
            }

            if (e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat && key === 'enter') {
                // Con un modal abierto, el backdrop bloquea el mouse pero no el teclado -- sin
                // este chequeo el atajo dispara el boton primario de esta pantalla detras del modal.
                if ($(".modal.show").length) return;
                var $primaryAction = getPrimaryActionButton();
                if (!$primaryAction.length || $primaryAction.prop('disabled')) return;

                e.preventDefault();
                $primaryAction.trigger('click');
                return;
            }

            if (e.key === '*') {
                e.preventDefault();
                // 2026-11-13: antes, al desactivar solo se destildaba (sin 'change': el campo seguia de solo lectura). Ahora ambos casos pasan por
                // 'change' (que sincroniza el solo-lectura y deja el cursor en Cantidad).
                $balanza.prop('checked', !$balanza.is(':checked')).trigger('change');
            }
        });

        // Escritorio: clic en el encabezado ordena la tabla (mismo estado que el selector del celular).
        $form.on('click', '#tablaLineasElaborado thead th[data-sort-key]', function () {
            var clave = String($(this).data('sort-key') || '');
            if (!clave) return;
            window.OrdenTabla.alternar(state, clave);
            renderLineas();
        });

        // Celular: sin encabezados para tocar, el orden de las lineas se elige con el selector (valor "clave:direccion").
        $form.on('change', '#ordenLineasElaborado', function () {
            var partes = String($(this).val() || '').split(':');
            if (!partes[0]) return;
            state.sortKey = partes[0];
            state.sortDirection = partes[1] === 'desc' ? 'desc' : 'asc';
            renderLineas();
        });

        $form.on('click', '#btnToggleBusquedaLineasElaborado', function () {
            var $btn = $(this);
            var $input = $('#filtroLineasElaborado');
            var mostrar = $input.hasClass('d-none');
            $input.toggleClass('d-none', !mostrar);
            $btn.attr('aria-expanded', mostrar ? 'true' : 'false');

            if (mostrar) {
                $input.focus();
            } else {
                $input.val('');
                state.searchText = '';
                renderLineas();
            }
        });

        $form.on('input', '#filtroLineasElaborado', function () {
            state.searchText = $(this).val() || '';
            renderLineas();
        });

        $form.on('input change', 'input, select, textarea', function () {
            // Buscar y ordenar la lista no cambian los datos: no disparan el borrador.
            if ($(this).is('#filtroLineasElaborado, #ordenLineasElaborado')) return;
            scheduleDraft();
            if ($(this).is('#Receta')) autoResizeTextarea($receta);
        });

        $form.on('submit', function (e) {
            e.preventDefault();
            if (state.guardando) return;
            if (window.AutorizacionRegistro && window.AutorizacionRegistro.enCurso()) return;

            // Codigo de ingrediente escrito en el buscador sin agregar a la tabla: no se guarda
            // hasta agregarlo o borrarlo.
            if (window.ProductoPendienteGuard && window.ProductoPendienteGuard.bloqueaGuardado({
                codigoSelector: '#txtCodigoIngrediente',
                destino: 'el elaborado'
            })) {
                return;
            }

            clearWarning();
            var error = validarFormulario();
            if (error) {
                showAlert('warning', 'Elaborado', error);
                return;
            }

            var fechaConfirmada = '';   // la que ya se acepto en el aviso de fecha lejana (fecha-sospechosa-confirm.js)
            function guardarElaboradoReal() {
                state.guardando = true;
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
                            guardarElaboradoReal();
                        }, function () { $('#FechaEmbutido').trigger('focus'); })) {
                            return;
                        }
                        // Sin permiso para esa fecha: se pide la clave / autorizacion y se vuelve a guardar lo mismo.
                        if (window.AutorizacionRegistro && window.AutorizacionRegistro.ofreceAutorizacion(resp)) {
                            window.AutorizacionRegistro.resolver(resp).then(function (autorizado) { if (autorizado) guardarElaboradoReal(); });
                            return;
                        }
                        showAlert('error', 'Elaborado', (resp && resp.mensaje) || 'No se pudo guardar el elaborado.');
                        return;
                    }
                    // Guardado bien: state.guardando queda en true hasta irse de la pantalla. Antes se liberaba aca y un
                    // Enter entre el aviso y la navegacion volvia a guardar el mismo elaborado (ver docs/DECISIONS.md
                    // "Guardado unico", 2026-11-26).

                    if (state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                        state.borradorGenerico.marcarFinalizado(resp.idEmbutido);
                    } else {
                        clearDraft();
                    }
                    showSuccessAndRedirect(resp.mensaje, config.urlVolver || resp.redirectUrl || config.redirectUrl || '/Elaborados');
                }).fail(function (xhr) {
                    state.guardando = false;
                    var mensaje = 'No se pudo guardar el elaborado.';
                    if (xhr && xhr.responseJSON && xhr.responseJSON.mensaje) mensaje = xhr.responseJSON.mensaje;
                    showAlert('error', 'Elaborado', mensaje);
                });
            }

            // Usuario de produccion (sala de piso): antes de guardar, se elige de un modal
            // quien es el empleado real -- ver Web/Scripts/app/seleccion-usuario-produccion.js.
            if (window.SeleccionUsuarioProduccion) {
                window.SeleccionUsuarioProduccion.conSeleccionDeUsuario($form, guardarElaboradoReal, {
                    titulo: '¿Quién está cargando este elaborado?'
                });
            } else {
                guardarElaboradoReal();
            }
        });

        renderLineas();
        renderFormula();
        aplicarVisibilidadFormula();
        autoResizeTextarea($receta);
        if (toInt($elaboradoId.val()) > 0 && $.trim($receta.val())) {
            $elaboradoWarning.addClass('d-none').text('');
        }
        renderBalanzaStatus(null);
        verificarBalanzaInicial();
        syncBalanzaStatusVisibility();
        syncIngredienteReadonly();
        syncPrimaryAction();
        if (state.vigia) state.vigia.fotografiar();
        if (state.borradorGenerico) {
            state.borradorGenerico.actualizarBadgeInicial();
        }

        // ---- Aviso de "ya abierto en otra pestaña" (documento-abierto.js, ver docs/DECISIONS.md 2026-11-12 g) ----
        // Paquete de trabajo = {draft, clientId}: lo que viaja de una pestaña a otra al "traer" un Nuevo o una modificacion.
        function obtenerPaquete() {
            var conServidor = state.borradorGenerico && state.borradorGenerico.estaHabilitado();
            return { draft: buildDraft(), clientId: conServidor ? state.borradorGenerico.getClientId() : null };
        }

        // Aplica un paquete recibido: toma el clientId del borrador en servidor (asi las dos pestañas no generan dos borradores) y carga el
        // formulario. applyDraft vuelve a programar el guardado del borrador con el clientId adoptado.
        function aplicarPaquete(paquete) {
            if (!paquete || !paquete.draft) throw new Error('El paquete de trabajo no trae borrador.');
            if (paquete.clientId && state.borradorGenerico && state.borradorGenerico.estaHabilitado()) {
                state.borradorGenerico.adoptarClientId(paquete.clientId);
            }
            applyDraft(paquete.draft);
            hideDraftBanner();
        }

        // Esta pestaña entrego su trabajo a otra: se frena todo lo que guarda y se deja salir sin el aviso del navegador.
        function alCederTrabajo() {
            window.clearTimeout(state.draftTimer);
            if (state.borradorGenerico) {
                state.borradorGenerico.soltar();   // sin avisar al servidor: la otra pestaña retomo el mismo borrador
            } else {
                // Con borrador local la otra pestaña ya lo guardo en SU clave: el de esta quedaria como un borrador viejo que ofrecer.
                try { window.localStorage.removeItem(getDraftKey()); } catch (err) { console.warn('No se pudo limpiar el borrador local al ceder el trabajo', err); }
            }
            var api = $form.data('editPageGuardApi');
            if (api && typeof api.allowNavigation === 'function') api.allowNavigation();
            if (typeof window.desactivarProteccionSalida === 'function') window.desactivarProteccionSalida();
            else window.__protegerSalida = false;
        }

        // modoLista: el aviso lista TODOS los elaborados abiertos (nombre, nuevo/edicion, ingredientes) con "Traer este" por fila.
        if (config.documentoAbierto && window.DocumentoAbierto) {
            documento = window.DocumentoAbierto.crear({
                modulo: 'EMBUTIDO_CARGA',
                idUsuario: config.documentoAbierto.idUsuario,
                grupo: '',
                modoLista: true,
                urls: config.documentoAbierto.urls,
                textos: { singular: 'elaborado', plural: 'elaborados' },
                resumen: function () {
                    // Vista previa para el cartel de "ya abierto" (documento-abierto.js): primeros ingredientes con su cantidad.
                    var previa = window.DocumentoAbierto.vistaPrevia(state.lineas || [], function (l) {
                        return (l.Producto || l.Codigo || '?') + ' ' + window.DocumentoAbierto.formatoKg(l.CantKg) + ' kg';
                    });
                    return {
                        cantLineas: (state.lineas || []).length,
                        etiqueta: ($elaboradoNombre.val() || '').trim(),
                        vistaPrevia: previa.vistaPrevia,
                        masItems: previa.masItems
                    };
                },
                obtenerPaquete: obtenerPaquete,
                aplicarPaquete: aplicarPaquete,
                alCeder: alCederTrabajo
            });
        }

        // Un Nuevo se registra y avisa si hay otros abiertos en otras pestañas (traer / cargar aparte / volver). La edicion de un
        // elaborado guardado se chequea al tocar "Modificar" (antesDeModificar). El cartel de "restaurar borrador local" espera a esa
        // respuesta: primero se adopta el borrador que dejo una pestaña ya cerrada.
        var esNuevoActivo = !config.esEdicion && !config.esAnulado;
        var anuncio = (documento && esNuevoActivo) ? documento.anunciarNuevo() : Promise.resolve({ accion: 'seguir' });
        anuncio.then(function (resultado) {
            if (resultado.accion === 'listado' || resultado.accion === 'traido') return;
            if (state.borradorGenerico) return;
            if (documento && esNuevoActivo) documento.adoptarBorradorHuerfano(config.draftKey);
            if (readDraft()) showDraftBanner();
        });

        $page.on('click.elaboradosDraft', '[data-action="restore-draft"]', function () {
            var draft = readDraft();
            if (!draft) return;
            applyDraft(draft);
            hideDraftBanner();
        });

        $page.on('click.elaboradosDraft', '[data-action="clear-draft"]', function () {
            if (!confirm('Se eliminara el borrador local de este elaborado. ¿Continuar?')) return;
            clearDraft();
        });

        $page.on('click.elaboradosDraft', '#btnVerBorradoresElaborados', function () {
            state.borradorGenerico && state.borradorGenerico.abrirModalBorradores();
        });
        window.ElaboradosCarga = window.ElaboradosCarga || {};
        window.ElaboradosCarga.syncPrimaryAction = syncPrimaryAction;
        // "Modificar" de un elaborado ya guardado: antes de pasar a edicion se chequea que otra pestaña no lo este modificando
        // (documento-abierto.js). `habilitar` es la funcion de edit-readonly.js que pasa a edicion; si no se llama, queda en solo lectura.
        window.ElaboradosCarga.antesDeModificar = function (habilitar) {
            var idEmbutido = toInt($('#IdEmbutido').val());
            if (state.vigia) state.vigia.fotografiar();
            if (!documento || idEmbutido <= 0) {
                habilitar();
                return;
            }
            documento.tomarEdicion(idEmbutido).then(function (puede) {
                if (puede) habilitar();
            });
        };
    }

    $(function () {
        initCarga();
    });
})();
