// Control de stock provisorio en Stock/Editar (acción «Control Stock») y constancia del ajuste que sale de él.
//  1) Grilla: mientras se carga, compara lo pesado con el stock teórico desde el último cierre (ControlStock/Verificar) y completa
//     «Tendría que haber» y «Diferencia», la franja de arriba y el resumen. No guarda nada.
//  2) Ventana «Generar ajuste» (solo administradores): elegir qué productos ajustar, corregir cantidades y confirmar.
// stock.js dibuja la tabla: llama a columnas() para las celdas propias y a sincronizar() cada vez que cambian las líneas. Se carga
// antes que stock.js. Reglas en Negocio/ControlStock.cs y docs/DECISIONS.md (2026-12-24 (c)).
(function (window, $) {
    'use strict';

    if (!window || !$) return;

    // Espera después del último cambio antes de pedir la comparación (al pesar varios seguidos se pide una sola vez).
    var ESPERA_MS = 350;
    // Desde cuántos minutos después de la fecha del control se avisa que hay productos cargados más tarde.
    var MINUTOS_CARGA_POSTERIOR = 15;

    var formato = new Intl.NumberFormat('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });

    // Comparación vigente. firma = datos con los que se pidió (para no repetir el pedido ni pintar una respuesta vieja).
    var comparacion = { firma: '', respuesta: null, error: '', timer: null };
    var modoDibujado = '';

    function numero(valor) { return formato.format(valor); }
    function conSigno(valor) { return (valor > 0 ? '+' : (valor < 0 ? '−' : '')) + numero(Math.abs(valor)); }
    function redondear(valor) { return Math.round(valor * 1000) / 1000; }
    function token() { return $('#formStock input[name="__RequestVerificationToken"]').val() || ''; }

    function esc(texto) {
        return String(texto === null || texto === undefined ? '' : texto)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    function chip(diferencia) {
        if (diferencia < 0) return '<span class="stock-control-chip es-falta">Falta ' + numero(-diferencia) + '</span>';
        if (diferencia > 0) return '<span class="stock-control-chip es-sobra">Sobra ' + numero(diferencia) + '</span>';
        return '<span class="stock-control-chip es-ok">Coincide</span>';
    }

    function enviarJson(url, datos) {
        return $.ajax({
            url: url, type: 'POST', contentType: 'application/json', data: JSON.stringify(datos),
            headers: { RequestVerificationToken: token() }
        });
    }

    function estadoDe($form) { return $form.data('__stockState'); }

    function esControl($form) { return String($form.find('#TipoCompra').val() || '').toLowerCase() === 'control stock'; }

    // Qué columnas propias lleva la tabla: 'control' (comparación), 'constancia' (ajuste que salió de un control) o '' (ninguna).
    function modo($form) {
        var config = (estadoDe($form) || {}).config || {};
        var control = config.control || {};
        if (esControl($form)) return control.puedeComparar ? 'control' : '';
        return control.esAjusteDeControl && String($form.find('#TipoCompra').val() || '').toLowerCase() === 'ajuste stock' ? 'constancia' : '';
    }

    // ===== 1) Grilla =====

    // Celdas que stock.js intercala en cada fila. Las de la comparación salen vacías y las completa pintarComparacion.
    function columnas($form) {
        var actual = modo($form);
        modoDibujado = actual;
        return {
            cantidad: actual ? 2 : 0,
            antesDeKilos: function (linea) {
                if (actual !== 'constancia') return '';
                var hay = linea.cantCalculada !== null && linea.cantCalculada !== undefined;
                return '<td class="text-right stock-td-calculado">' + (hay ? conSigno(linea.cantCalculada) : '<span class="text-muted">-</span>') + '</td>';
            },
            despuesDeBalanza: function (linea) {
                if (actual === 'control') return '<td class="stock-td-teorico"></td><td class="stock-td-diferencia"></td>';
                if (actual !== 'constancia') return '';
                var texto = linea.constanciaTexto || 'Se registra como cambio a mano al guardar';
                var aMano = texto.indexOf('Calculado') !== 0;
                return '<td class="stock-td-constancia' + (aMano ? ' es-a-mano' : '') + '">' + (aMano ? '<i class="fas fa-pen" aria-hidden="true"></i> ' : '') + esc(texto) + '</td>';
            }
        };
    }

    // Fecha de carga "dd/MM/yyyy HH:mm" como Date, o null.
    function fechaDeCarga(texto) {
        var m = /^(\d{1,2})\/(\d{1,2})\/(\d{4})\s+(\d{1,2}):(\d{2})/.exec(texto || '');
        return m ? new Date(+m[3], m[2] - 1, +m[1], +m[4], +m[5]) : null;
    }

    // Llamado por stock.js en cada cambio de las líneas o de la acción.
    function sincronizar($form) {
        var control = esControl($form);
        var actual = modo($form);
        var lineas = estadoDe($form).lineas;

        $form.find('.stock-th-control').toggleClass('d-none', actual !== 'control');
        $form.find('.stock-th-constancia').toggleClass('d-none', actual !== 'constancia');
        $form.find('#tablaLineasStock').toggleClass('stock-modo-control', actual === 'control').toggleClass('stock-modo-constancia', actual === 'constancia');
        // El encabezado lo reescribe stock.js a partir de base-label (le agrega la flecha del orden).
        $form.find('#tablaLineasStock th[data-sort-key="cantidad"]').data('base-label', control ? 'Pesado' : (actual === 'constancia' ? 'Ajustado' : 'Cantidad'));
        $form.find('#txtGuardarStock').text(control ? 'Guardar control' : 'Guardar stock');
        $form.find('#btnGenerarAjusteControl').toggleClass('d-none', !control).prop('disabled', lineas.length === 0);

        if (actual !== 'control') {
            window.clearTimeout(comparacion.timer);
            comparacion.firma = '';
            comparacion.respuesta = null;
            $form.find('#stockControlResumen').addClass('d-none').empty();
            var pedible = control && !!(estadoDe($form).config.control || {}).autorizacion && !!window.AutorizacionRegistro;
            $form.find('#stockControlBase').toggleClass('d-none', !control).removeClass('es-aviso')
                .html('Guardar el control no cambia el stock.' + (pedible
                    ? ' <button type="button" class="btn btn-sm btn-outline-primary" data-ver-diferencia data-edit-readonly-ignore="true" title="Lo habilita un usuario con permiso, con su clave"><i class="fas fa-lock mr-1" aria-hidden="true"></i>Ver diferencia</button>' : ''));
            return;
        }

        var pedido = {
            idControl: parseInt($form.find('#IdCompra').val(), 10) || 0,
            idSucursal: parseInt($form.find('#IdSucursal').val(), 10) || 0,
            hasta: $form.find('#FechaCompra').val() || '',
            lineas: lineas.map(function (l) { return { idCorte: l.idCorte, cantidad: redondear(Number(l.cantKgs) || 0) }; })
        };
        var firma = JSON.stringify(pedido);
        if (firma !== comparacion.firma) pedirComparacion($form, pedido, firma);
        pintarComparacion($form);
    }

    function pedirComparacion($form, pedido, firma) {
        window.clearTimeout(comparacion.timer);
        comparacion.firma = firma;
        comparacion.pendiente = false;
        comparacion.error = '';
        if (!pedido.lineas.length || !pedido.hasta || !pedido.idSucursal) {
            comparacion.respuesta = null;
            return;
        }

        comparacion.pendiente = true;
        comparacion.timer = window.setTimeout(function () {
            var terminar = function (respuesta, error) {
                if (comparacion.firma !== firma) return; // cambió algo mientras tanto: ya hay otro pedido en camino
                comparacion.pendiente = false;
                comparacion.respuesta = respuesta;
                comparacion.error = error;
                if (respuesta && respuesta.autorizadoPor) estadoDe($form).config.control.autorizadoPor = respuesta.autorizadoPor;
                pintarComparacion($form);
            };
            enviarJson(estadoDe($form).config.control.urlVerificar, pedido).done(function (r) {
                if (r && r.autorizacion) { if (comparacion.firma === firma) ocultarVista($form, r.autorizacion); return; }
                if (r && r.ok) terminar(r, '');
                else terminar(null, (r && r.mensaje) || 'No se pudo comparar con el stock.');
            }).fail(function () {
                terminar(null, 'No se pudo comparar con el stock: revisá la conexión. Lo que cargaste no se perdió.');
            });
        }, ESPERA_MS);
    }

    function pintarComparacion($form) {
        pintarFranja($form);
        pintarResumen($form);

        var respuesta = comparacion.respuesta;
        var lineas = estadoDe($form).lineas;
        $form.find('#tablaLineasStock').toggleClass('stock-control-calculando', !!comparacion.pendiente);

        // Se recorre en el orden que se ve: un producto pesado varias veces muestra la diferencia solo en su última fila.
        var $filas = $form.find('#tablaLineasStock tbody tr[data-index]');
        var ultimaFila = {}, cargas = {};
        $filas.each(function (i) {
            filasDe(respuesta, lineas[$(this).data('index')]).forEach(function (f) { ultimaFila[f.idCorte] = i; });
        });
        lineas.forEach(function (l) {
            filasDe(respuesta, l).forEach(function (f) { cargas[f.idCorte] = (cargas[f.idCorte] || 0) + 1; });
        });

        $filas.each(function (i) {
            var linea = lineas[$(this).data('index')];
            var $teorico = $(this).children('.stock-td-teorico').attr('colspan', 1).removeClass('es-texto');
            var $diferencia = $(this).children('.stock-td-diferencia').prop('hidden', false);
            var propias = filasDe(respuesta, linea);
            var visibles = propias.filter(function (f) { return ultimaFila[f.idCorte] === i; });

            if (visibles.length) {
                $teorico.html(visibles.map(function (f) { return '<div>' + numero(f.teorico) + '</div>'; }).join(''));
                $diferencia.html(visibles.map(function (f) { return '<div>' + chip(f.diferencia) + aclaracion(f, linea, cargas[f.idCorte]) + '</div>'; }).join(''));
                return;
            }

            var texto = propias.length ? 'Se suma con la carga de abajo'
                : (respuesta && respuesta.sinComparar.indexOf(linea.idCorte) >= 0 ? 'No lleva stock en esta sucursal' : (comparacion.pendiente ? '…' : '-'));
            $teorico.attr('colspan', 2).addClass('es-texto').text(texto);
            $diferencia.prop('hidden', true).empty();
        });
    }

    // Productos con stock en los que entra una línea pesada (casi siempre uno: él mismo).
    function filasDe(respuesta, linea) {
        return respuesta && linea ? respuesta.filas.filter(function (f) { return f.origenes.indexOf(linea.idCorte) >= 0; }) : [];
    }

    // Texto chico junto a la diferencia: total si se pesó en varias veces y en qué producto se compara si no es el mismo.
    function aclaracion(fila, linea, cargas) {
        var partes = [];
        if (fila.idCorte !== linea.idCorte) partes.push('se compara en ' + esc(fila.producto));
        if (cargas > 1 || fila.idCorte !== linea.idCorte) partes.push('pesado en total ' + numero(fila.pesado));
        return partes.length ? ' <span class="stock-control-nota">' + partes.join(', ') + '</span>' : '';
    }

    // ===== Vista habilitada por otro usuario (con su clave, autorizacion-registro.js) =====

    function habilitarVista($form) {
        var control = estadoDe($form).config.control;
        window.AutorizacionRegistro.resolver(control.autorizacion).then(function (autorizado) {
            if (!autorizado) return;
            control.puedeComparar = true;
            control.autorizadoPor = 'otro usuario'; // el nombre llega con la primera comparación
            estadoDe($form).redibujarLineas();
        });
    }

    // Deja la pantalla como la ve quien no tiene permiso. autorizacion: lo que hace falta para volver a pedirla.
    function ocultarVista($form, autorizacion) {
        var control = estadoDe($form).config.control;
        control.puedeComparar = false;
        control.autorizadoPor = null;
        control.autorizacion = autorizacion;
        estadoDe($form).redibujarLineas();
    }

    function pedirOcultar($form, $boton) {
        var control = estadoDe($form).config.control;
        var registro = window.AutorizacionRegistroConfig || {};
        $boton.prop('disabled', true);
        $.post(registro.urlRevocar, { modulo: 'Stock', idRegistro: parseInt($form.find('#IdCompra').val(), 10) || 0 }).then(function () {
            // Ya sin la vista habilitada, el servidor contesta con lo que hace falta para volver a pedirla.
            return enviarJson(control.urlVerificar, { idControl: parseInt($form.find('#IdCompra').val(), 10) || 0, hasta: $form.find('#FechaCompra').val() || undefined });
        }).then(function (r) { ocultarVista($form, (r && r.autorizacion) || null); }, function () {
            // Sin conexión no se pudo quitar en el servidor (vence sola), pero en pantalla se oculta igual.
            ocultarVista($form, null);
        });
    }

    function pintarFranja($form) {
        pintarTextoFranja($form);
        var por = estadoDe($form).config.control.autorizadoPor;
        if (!por) return;
        $form.find('#stockControlBase').append('<span class="stock-control-habilitada"><i class="fas fa-unlock" aria-hidden="true"></i> Diferencia habilitada por ' + esc(por)
            + ' <button type="button" class="btn btn-sm btn-outline-secondary" data-ocultar-diferencia data-edit-readonly-ignore="true">Ocultar</button></span>');
    }

    function pintarTextoFranja($form) {
        var $franja = $form.find('#stockControlBase').removeClass('d-none');
        $franja.toggleClass('es-aviso', !!comparacion.error);
        if (comparacion.error) { $franja.text(comparacion.error); return; }

        var r = comparacion.respuesta;
        if (!r) {
            $franja.text(comparacion.pendiente ? 'Comparando con el stock…'
                : 'Cargá los productos pesados: al lado de cada uno aparece cuánto tendría que haber. Guardar el control no cambia el stock.');
            return;
        }

        var html = '<b>Se compara desde el último cierre:</b> ' + esc(r.cierre) + ', más lo que entró y salió hasta el ' + esc(r.hasta) + '.';
        var ultima = estadoDe($form).lineas.reduce(function (max, l) {
            var f = fechaDeCarga(l.creadoTexto);
            return f && (!max || f > max) ? f : max;
        }, null);
        var fecha = fechaDeCarga(r.hasta);
        // Solo si es del mismo día: pasar hoy lo anotado ayer en papel es normal y no hay nada que avisar.
        if (ultima && fecha && ultima.toDateString() === fecha.toDateString() && ultima - fecha >= MINUTOS_CARGA_POSTERIOR * 60000) {
            html += ' <span class="stock-control-nota">Hay productos cargados hasta las ' + ('0' + ultima.getHours()).slice(-2) + ':' + ('0' + ultima.getMinutes()).slice(-2)
                + ': lo que se haya vendido en ese rato aparece como diferencia.</span>';
        }
        $franja.html(html);
    }

    function pintarResumen($form) {
        var r = comparacion.respuesta;
        var $resumen = $form.find('#stockControlResumen').toggleClass('d-none', !r);
        if (!r) { $resumen.empty(); return; }

        var falta = 0, sobra = 0, coinciden = 0;
        r.filas.forEach(function (f) {
            if (f.diferencia < 0) falta -= f.diferencia;
            else if (f.diferencia > 0) sobra += f.diferencia;
            else coinciden++;
        });
        var renglon = function (texto, clase, valor) { return '<div><span>' + texto + '</span><span class="stock-control-chip ' + clase + '">' + valor + '</span></div>'; };
        $resumen.html('<div><span>Productos controlados</span><strong>' + r.filas.length + '</strong></div>'
            + renglon('Faltó', 'es-falta', numero(redondear(falta))) + renglon('Sobró', 'es-sobra', numero(redondear(sobra))) + renglon('Coinciden', 'es-ok', coinciden));
    }

    // ===== 2) Ventana «Generar ajuste» =====

    function iniciarAjuste($form) {
        var $modal = $('#modalControlStock');
        var $boton = $('#btnGenerarAjusteControl');
        if (!$modal.length || !$boton.length) return;

        var config = estadoDe($form).config.control;
        var datos = null;      // respuesta de Diferencias
        var productos = [];    // con diferencia: { ...fila, ajuste, fuera }
        var editando = -1;
        var obsTocada = false; // si se escribieron a mano no se pisan con el resumen
        var enviando = false;

        // Un control sin guardar (o abierto para modificar) primero se guarda; el servidor vuelve a esta pantalla con la ventana abierta.
        // El valor se fija en el clic de Guardar para que un intento anterior que no llegó a enviarse no quede marcado.
        var guardarYAjustar = false;
        $('#btnGuardarStock').on('click.controlStock', function () {
            $form.find('#AbrirAjuste').val(guardarYAjustar ? 'true' : 'false');
            guardarYAjustar = false;
        });
        $boton.on('click', function () {
            if ($form.hasClass('edit-readonly-active')) { abrir(); return; }
            guardarYAjustar = true;
            $('#btnGuardarStock').trigger('click');
        });

        function idControl() { return parseInt($form.find('#IdCompra').val(), 10) || 0; }

        function mostrarError(texto) { $('#controlStockError').text(texto || '').toggleClass('d-none', !texto); }

        function abrir() {
            productos = [];
            datos = null;
            editando = -1;
            obsTocada = false;
            enviando = false;
            mostrarError('');
            $('#controlStockNumero').text('#' + idControl());
            $('#controlStockPeriodo').text('Calculando las diferencias…');
            pintar();
            $modal.modal('show');

            $.ajax({ url: config.urlDiferencias, data: { idControl: idControl() }, cache: false }).done(function (r) {
                if (!r || !r.ok) { $('#controlStockPeriodo').text(''); mostrarError((r && r.mensaje) || 'No se pudieron traer las diferencias.'); return; }
                if (!r.cierre) { $('#controlStockPeriodo').text(''); mostrarError('La sucursal no tiene un cierre de stock anterior al control: no hay contra qué comparar.'); return; }
                datos = r;
                productos = r.filas.filter(function (f) { return f.diferencia !== 0; })
                    .map(function (f) { return $.extend({}, f, { ajuste: f.diferencia, fuera: false }); })
                    .sort(function (a, b) { return Math.abs(b.diferencia) - Math.abs(a.diferencia); });
                $('#controlStockPeriodo').html('Fecha del ajuste: <b>' + esc(r.hasta) + '</b>, la misma del control. El stock cambia recién al confirmar.');
                pintar();
            }).fail(function () {
                $('#controlStockPeriodo').text('');
                mostrarError('No se pudieron traer las diferencias: revisá la conexión y volvé a abrir la ventana.');
            });
        }

        function incluidos() { return productos.filter(function (p) { return !p.fuera; }); }

        function armarResumen() {
            if (!datos) return '';
            var van = incluidos();
            var parte = function (signo, verbo) {
                var lista = van.filter(function (p) { return p.ajuste * signo > 0; });
                if (!lista.length) return '';
                var total = redondear(lista.reduce(function (n, p) { return n + Math.abs(p.ajuste); }, 0));
                return '\n' + verbo + ' ' + numero(total) + ' en total: ' + lista.map(function (p) { return p.producto + ' ' + numero(Math.abs(p.ajuste)); }).join(', ') + '.';
            };
            var texto = 'Control del ' + datos.hasta + ' contra el cierre del ' + datos.cierre + '.' + parte(-1, 'Faltó') + parte(1, 'Sobró');
            var aMano = van.filter(function (p) { return p.ajuste !== p.diferencia; });
            if (aMano.length) texto += '\nModificados a mano: ' + aMano.map(function (p) { return p.producto + ' (calculado ' + conSigno(p.diferencia) + ', ajustado ' + conSigno(p.ajuste) + ')'; }).join(', ') + '.';
            var fuera = productos.filter(function (p) { return p.fuera; });
            if (fuera.length) texto += '\nSin ajustar: ' + fuera.map(function (p) { return p.producto + ' (' + conSigno(p.diferencia) + ')'; }).join(', ') + '.';
            return texto;
        }

        function filaHtml(p, i) {
            var marca = p.ajuste !== p.diferencia
                ? ' <span class="stock-control-chip es-a-mano"><i class="fas fa-pen" aria-hidden="true"></i> Modificado a mano: el cálculo daba ' + conSigno(p.diferencia) + '</span>' : '';
            var acciones = p.fuera
                ? '<button type="button" class="btn btn-sm btn-outline-secondary" data-incluir="' + i + '">Volver a incluir</button>'
                : '<button type="button" class="btn btn-sm btn-outline-primary" data-editar="' + i + '" title="Modificar la cantidad" aria-label="Modificar ' + esc(p.producto) + '"><i class="fas fa-pen"></i></button>'
                    + '<button type="button" class="btn btn-sm btn-outline-danger" data-quitar="' + i + '" title="No ajustar este producto" aria-label="Quitar ' + esc(p.producto) + '"><i class="fas fa-trash"></i></button>';
            var html = '<tr class="' + (p.fuera ? 'es-fuera' : '') + '">'
                + '<td class="ca-cod">' + esc(p.codigo) + '</td>'
                + '<td class="ca-prod"><b>' + esc(p.producto) + '</b>' + marca + '</td>'
                + '<td class="ca-teo text-right" data-label="Tendría que haber">' + numero(p.teorico) + '</td>'
                + '<td class="ca-pes text-right" data-label="Pesado">' + numero(p.pesado) + '</td>'
                + '<td class="ca-dif">' + chip(p.diferencia) + '</td>'
                + '<td class="ca-aju text-right" data-label="Ajuste"><b>' + (p.fuera ? 'No se ajusta' : conSigno(p.ajuste)) + '</b></td>'
                + '<td class="ca-acc">' + acciones + '</td></tr>';
            if (editando === i) {
                html += '<tr class="ca-editor"><td colspan="7"><div class="ca-editor-caja">'
                    + '<label for="controlStockCantidad">Ajuste de ' + esc(p.producto) + ' (negativo si falta)</label>'
                    + '<button type="button" class="btn btn-sm btn-outline-secondary" data-signo title="Cambiar el signo" aria-label="Cambiar el signo">±</button>'
                    + '<input type="text" class="form-control form-control-sm text-right" id="controlStockCantidad" inputmode="decimal" autocomplete="off" value="' + String(p.ajuste).replace('.', ',') + '">'
                    + '<button type="button" class="btn btn-sm btn-primary" data-aplicar>Aplicar</button>'
                    + '<button type="button" class="btn btn-sm btn-outline-secondary" data-descartar>Cancelar</button>'
                    + '<span class="text-danger small" id="controlStockCantidadError" role="alert"></span></div></td></tr>';
            }
            return html;
        }

        function pintar() {
            var van = incluidos().length;
            var vacio = datos ? 'Todo lo pesado coincide con el stock: no hay nada para ajustar.' : '';
            $('#tablaControlStock tbody').html(productos.map(filaHtml).join('') || '<tr><td colspan="7" class="text-center text-muted py-3">' + vacio + '</td></tr>');
            $('#controlStockCuenta').text(productos.length ? 'Se ajustan ' + van + ' de ' + productos.length + ' productos.' : '');
            $('#controlStockObsEstado').text(obsTocada ? '(editadas a mano)' : '(resumen automático, se puede editar)');
            if (!obsTocada) $('#controlStockObs').val(productos.length ? armarResumen() : '');
            $('#btnConfirmarAjusteControl').prop('disabled', van === 0 || enviando || editando >= 0)
                .html(enviando ? '<i class="fas fa-spinner fa-spin mr-1"></i> Generando…' : 'Confirmar ajuste');
        }

        // Coma decimal; un punto sin coma también es decimal (así escribe el teclado numérico). null = no es un número.
        function leerCantidad() {
            var texto = $.trim($('#controlStockCantidad').val() || '').replace(/−/g, '-').replace(/\s/g, '');
            if (texto.indexOf(',') >= 0) texto = texto.replace(/\./g, '').replace(',', '.');
            return /^[+-]?\d*\.?\d+$|^[+-]?\d+\.$/.test(texto) ? redondear(Number(texto)) : null;
        }

        function aplicar() {
            var cantidad = leerCantidad();
            if (!cantidad) {
                $('#controlStockCantidadError').text(cantidad === 0 ? 'Si no querés ajustarlo, quitalo de la lista.' : 'Escribí una cantidad válida.');
                $('#controlStockCantidad').trigger('select');
                return;
            }
            productos[editando].ajuste = cantidad;
            editando = -1;
            pintar();
        }

        $modal.on('click', '[data-editar]', function () { editando = $(this).data('editar'); pintar(); $('#controlStockCantidad').trigger('focus').trigger('select'); });
        // Un producto quitado vuelve con lo calculado: así no reaparece con un cambio a mano que ya no se ve.
        $modal.on('click', '[data-quitar]', function () { var p = productos[$(this).data('quitar')]; p.fuera = true; p.ajuste = p.diferencia; editando = -1; pintar(); });
        $modal.on('click', '[data-incluir]', function () { productos[$(this).data('incluir')].fuera = false; editando = -1; pintar(); });
        $modal.on('click', '[data-descartar]', function () { editando = -1; pintar(); });
        $modal.on('click', '[data-aplicar]', aplicar);
        $modal.on('click', '[data-signo]', function () {
            var cantidad = leerCantidad();
            if (cantidad) $('#controlStockCantidad').val(String(-cantidad).replace('.', ',')).trigger('focus');
        });
        $modal.on('keydown', '#controlStockCantidad', function (e) {
            if (e.key === 'Enter') { e.preventDefault(); aplicar(); }
            else if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); editando = -1; pintar(); }
        });
        $('#controlStockObs').on('input', function () { obsTocada = true; $('#controlStockObsEstado').text('(editadas a mano)'); });
        $('#btnRearmarResumenControl').on('click', function () { obsTocada = false; pintar(); });

        $('#btnConfirmarAjusteControl').on('click', function () {
            if (enviando) return;
            enviando = true;
            mostrarError('');
            pintar();
            var terminarConError = function (texto) { enviando = false; pintar(); mostrarError(texto); };
            enviarJson(config.urlGenerarAjuste, {
                idControl: idControl(),
                observaciones: $('#controlStockObs').val(),
                items: incluidos().map(function (p) { return { idCorte: p.idCorte, calculado: p.diferencia, cantidad: p.ajuste }; })
            }).done(function (r) {
                if (!r || !r.ok) { terminarConError((r && r.mensaje) || 'No se pudo generar el ajuste.'); return; }
                window.location.assign(r.url + (r.url.indexOf('?') >= 0 ? '&' : '?') + 'returnUrl=' + encodeURIComponent(config.urlEste));
            }).fail(function () {
                terminarConError('No hubo respuesta del sistema. Antes de reintentar, fijate en el listado de Stock si el ajuste quedó generado.');
            });
        });

        if (config.abrirAjuste) abrir();
    }

    window.ControlStock = {
        columnas: columnas,
        sincronizar: sincronizar,
        cambioDeColumnas: function ($form) { return modo($form) !== modoDibujado; }
    };

    // La fecha y la sucursal cambian la comparación aunque no se toquen las líneas.
    $(document).on('change', '#formStock #IdSucursal, #formStock #FechaCompra', function () {
        var $form = $('#formStock');
        if (estadoDe($form)) sincronizar($form);
    });

    $(document).on('click', '#formStock [data-ver-diferencia]', function () { habilitarVista($('#formStock')); });
    $(document).on('click', '#formStock [data-ocultar-diferencia]', function () { pedirOcultar($('#formStock'), $(this)); });

    $(function () {
        var $form = $('#formStock');
        if (!$form.length || !estadoDe($form)) return;
        if ((estadoDe($form).config.control || {}).autorizadoPor && window.AutorizacionRegistro)
            window.AutorizacionRegistro.yaAutorizado('Stock', parseInt($form.find('#IdCompra').val(), 10) || 0);
        iniciarAjuste($form);
    });
})(window, window.jQuery);
