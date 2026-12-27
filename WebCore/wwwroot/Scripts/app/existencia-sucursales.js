// Existencia por sucursales: toda la logica del navegador de la pantalla (Views/Stock/ExistenciaPorSucursales.cshtml).
//  - Busqueda por AJAX y autoactualizacion (arranca encendida; se posterga si el servidor esta ocupado; al agotar las vueltas
//    pregunta si seguir).
//  - Orden por encabezado, filtros de la barra (texto, Estado) y filtros avanzados de seleccion multiple.
//  - Columna Estado, edicion del punto de stock sin salir de la pantalla y exportacion.
//  - Anchos de Cod., Producto, Stock y Estado elegidos por el usuario arrastrando el borde del encabezado (logica pura en existencia-anchos.js).
//  - Formato recordado en cada PC: tamaño de letra, columna Estado y orden (logica pura en existencia-formato.js).
//  - "Ingresar pedido" (Scripts/app/existencia-pedido.js) se engancha por window.ExistenciaPantalla y por eventos jQuery sobre
//    #existenciaPage: existencia:tablaCargada, existencia:filtrado, existencia:puntoCambiado y existencia:periodoCambiado ({ origen }).
// Lee su configuracion de window.ExistenciaConfig (la deja la vista). La tabla la dibuja _TablaExistenciaPorSucursales.cshtml
// y se reemplaza entera en cada Buscar: por eso los handlers de la tabla van delegados sobre #contenedorTablaExistenciaSucursales.
// Reglas y porques: docs/DECISIONS.md 2026-10-19 y docs/11-manual-de-uso/pantallas/Stock.ExistenciaPorSucursales.md.
(function ($) {
    'use strict';

    var cfg = window.ExistenciaConfig || {};

    var $page = $('#existenciaPage');
    var $form = $('#formExistenciaSucursales');
    var $contenedor = $('#contenedorTablaExistenciaSucursales');
    var $fechaHasta = $('#filtroFechaHastaExistencia');
    var $texto = $('#filtroTextoExistencia');
    var $claseEstado = $('#filtroClaseEstadoExistencia');
    var $btnBuscar = $('#btnBuscarExistencia');
    var $btnBuscarTexto = $btnBuscar.find('.btn-buscar-texto');
    var $panelAvanzados = $('#panelFiltrosAvanzadosExistencia');
    var $btnAvanzados = $('#btnFiltrosAvanzadosExistencia');
    var $badgeAvanzados = $('#badgeFiltrosExistencia');
    var $resumenFiltros = $('#resumenFiltrosExistencia');   // linea con los filtros avanzados aplicados (panel cerrado)
    var $periodo = $('#filtroPeriodoDesdeExistencia');
    var $periodoHasta = $('#filtroPeriodoHastaExistencia');   // fecha hasta del periodo (opcional): no confundir con $fechaHasta (stock a la fecha)
    var $grupoHasta = $('#grupoPeriodoHastaExistencia');
    var $btnAgregarHasta = $('#btnAgregarHastaExistencia');
    var $chkMovimiento = $('#chkConMovimientoExistencia');
    var $movMinimo = $('#filtroMovimientoMinimoExistencia');
    var $movMedida = $('#filtroMovimientoMedidaExistencia');
    var $switchAuto = $('#switchAutoActualizarExistencia');
    var $switchEstado = $('#switchEstadoStockExistencia');
    var $switchExpandir = $('#switchExpandirExistencia');
    var $switchEditarPunto = $('#switchEditarPuntoExistencia');
    var $lblUltima = $('#lblUltimaActualizacionExistencia');
    var $lblPendiente = $('#lblAvisoPendienteExistencia');
    var $lblEstado = $('#lblEstadoConsultaExistencia');
    var $lblAuto = $('#lblAutoActualizarExistencia');
    var $lblAutoChip = $('#lblAutoChipExistencia');
    var $lblFechaMinima = $('#lblFechaMinimaExistencia');
    var $lblPie = $('#lblPieExistencia');
    var $chkSucursales = $('.chk-sucursal-existencia');
    var $chkTodasSucursales = $('#chkSucursalTodasExistencia');
    var $lblSucursales = $('#lblSucursalesExistencia');
    var $btnOpciones = $('#btnMasOpcionesExistencia');         // barra plegable: despliega los controles "ex-sec"
    var $badgeOpciones = $('#badgeOpcionesExistencia');
    var $lblResumenCompacto = $('#lblResumenCompactoExistencia');   // pie de una linea de la barra plegable

    // Modo movimiento (panel de stock del destino): atajos cortos, por defecto 7 dias y su propia clave (no pisa la de la pantalla normal).
    var MODO_MOV = !!cfg.modoMovimiento;
    var DIAS_PERIODO_DEFECTO = MODO_MOV ? 7 : 30;
    var CLAVE_DIAS_PERIODO = MODO_MOV ? 'existenciaPeriodoDiasMov' : 'existenciaPeriodoDias';
    // Los dias de los atajos salen de los botones de la vista (una sola lista): ver iniciarPeriodo.
    var DIAS_PERIODO_ATAJOS = [];
    // La ventana independiente (compacta) abre con un tercio del ancho de la pantalla.
    var ANCHO_VENTANA_FRACCION = 1 / 3;

    var consultaAplicada = null;       // foto de los filtros de la ultima busqueda (para el aviso "hay filtros sin aplicar")
    var ultimaConsulta = null;         // querystring de la ultima busqueda exitosa (lo usa la exportacion)
    var orden = { clave: 'cod', dir: 1 };
    var sincronizandoScrollDetalle = false;
    var ultimoToqueDetalle = { target: '', time: 0 };

    // Autoactualizacion
    var intervaloAutoMinutos = cfg.intervaloAutoMinutos || 15;
    var maxAutoActualizaciones = cfg.maxAutoActualizaciones || 6;
    var autoActualizacionesEjecutadas = 0;
    var autoActualizacionTimer = null;
    var autoActualizacionCountdownTimer = null;
    var autoActualizacionProximaEjecucion = null;
    var inicialTimer = null;
    var disparoAutomatico = false;     // la proxima busqueda es automatica (manda auto=true al servidor)
    var disparoCuentaVuelta = false;   // ... y ademas cuenta como una de las vueltas del ciclo
    var editorPuntoAbierto = false;    // mientras se edita un punto de stock la autoactualizacion espera
    var pedidoActivo = false;          // "Ingresar pedido" encendido: la autoactualizacion se pausa (reemplazar la tabla mataria el foco)

    // ---------- Utilidades ----------

    var fmt3 = new Intl.NumberFormat('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    var fmt0 = new Intl.NumberFormat('es-AR', { maximumFractionDigits: 0 });

    function leerLS(clave, porDefecto) {
        try {
            var v = window.localStorage.getItem(clave);
            return v === null ? porDefecto : v;
        } catch (e) {
            return porDefecto; // almacenamiento bloqueado (ventana privada, politicas): la pantalla funciona igual
        }
    }

    function guardarLS(clave, valor) {
        try { window.localStorage.setItem(clave, valor); } catch (e) { /* sin almacenamiento: no se recuerda, no es un error */ }
    }

    function dos(n) { return ('0' + n).slice(-2); }

    function isoFecha(d) { return d.getFullYear() + '-' + dos(d.getMonth() + 1) + '-' + dos(d.getDate()); }

    function horaCorta(d) { return dos(d.getHours()) + ':' + dos(d.getMinutes()); }

    function ahoraLocalInput() {
        var ahora = new Date();
        var local = new Date(ahora.getTime() - (ahora.getTimezoneOffset() * 60000));
        return local.toISOString().slice(0, 16);
    }

    function avisar(titulo, texto, icono) {
        if (window.Swal && typeof window.Swal.fire === 'function') {
            window.Swal.fire(titulo, texto, icono || 'info');
        } else {
            window.alert(titulo + ': ' + texto);
        }
    }

    // ---------- Estado de una celda (espejo de Negocio.ExistenciaEstado: si cambia la regla, cambiarla en los dos) ----------

    function calcularEstado(stock, punto) {
        var est = { stock: stock, punto: punto, faltante: 0, rango: 0, codigo: '' };
        if (stock < 0) {
            est.rango = 0; est.codigo = 'NEGATIVO';
        } else if (punto > 0 && stock <= punto) {
            est.rango = 1;
            if (stock === punto) { est.codigo = 'EN_PUNTO'; } else { est.codigo = 'FALTA'; est.faltante = punto - stock; }
        } else if (punto > 0) {
            est.rango = 2; est.codigo = 'OK';
        } else {
            est.rango = 3; est.codigo = stock === 0 ? 'SIN_STOCK' : 'SIN_PUNTO';
        }
        est.clave = est.rango * 1000000 + (stock - punto);
        est.claseFiltro = est.rango <= 1 ? 'falta' : (est.rango === 2 ? 'bien' : '');
        return est;
    }

    function textoEstado(est) {
        switch (est.codigo) {
            case 'NEGATIVO': return 'Negativo';
            case 'FALTA': return 'Falta ' + fmt3.format(est.faltante);
            case 'EN_PUNTO': return 'En el punto';
            case 'OK': return 'OK';
            case 'SIN_STOCK': return 'Sin stock';
            default: return 'Sin punto';
        }
    }

    function claseEstado(est) {
        switch (est.codigo) {
            case 'NEGATIVO': return 'ex-est-neg';
            case 'FALTA': return 'ex-est-falta';
            case 'EN_PUNTO': return 'ex-est-punto';
            case 'OK': return 'ex-est-ok';
            default: return 'ex-est-sin';
        }
    }

    function claseStock(est) {
        switch (est.codigo) {
            case 'NEGATIVO': return 'text-danger font-weight-bold';
            case 'FALTA':
            case 'EN_PUNTO': return 'text-warning font-weight-bold';
            case 'SIN_STOCK': return 'text-muted';
            default: return '';
        }
    }

    // ---------- Sucursales ----------

    function obtenerIdsSucursalesTildadas() {
        return $chkSucursales.filter(':checked').map(function () { return this.value; }).get();
    }

    // Texto del boton: "Todas", el nombre si hay una sola, o "N sucursales".
    function actualizarTextoSucursales() {
        var tildadas = $chkSucursales.filter(':checked');
        var texto;
        if (tildadas.length === $chkSucursales.length) texto = 'Todas';
        else if (tildadas.length === 1) texto = tildadas.first().data('nombre');
        else texto = tildadas.length + ' sucursales';
        $lblSucursales.text(texto);
        $('#btnSucursalesExistencia').attr('title', tildadas.map(function () { return $(this).data('nombre'); }).get().join(', '));
    }

    // Mantiene el checkbox "Todas" coherente con los individuales y evita dejar 0 tildadas.
    function sincronizarSucursales(origen) {
        if (origen === 'todas') {
            $chkSucursales.prop('checked', true);
            $chkTodasSucursales.prop('checked', true);
        } else if ($chkSucursales.filter(':checked').length === 0) {
            $(origen).prop('checked', true); // intento de destildar la ultima: se revierte
        }
        $chkTodasSucursales.prop('checked', $chkSucursales.filter(':checked').length === $chkSucursales.length);
        actualizarTextoSucursales();
    }

    // El calculo parte del ultimo cierre de stock de cada sucursal: no tiene sentido pedir una fecha anterior (daria un
    // resultado incorrecto, ver docs/DECISIONS.md). Informa "Calculo desde ..." segun las sucursales tildadas.
    function actualizarFechaMinimaExistencia() {
        $.ajax({
            url: cfg.fechaMinimaUrl,
            type: 'GET',
            traditional: true, // idsSucursales=1&idsSucursales=3 (sin corchetes) para int[]
            data: { idsSucursales: obtenerIdsSucursalesTildadas() }
        }).done(function (resp) {
            if (!resp || !resp.ok) return;
            $fechaHasta.attr('min', resp.fechaMinima || '');
            if (resp.fechaMinima) {
                var fechaCorta = resp.fechaMinima.split('T')[0].split('-').reverse().join('/');
                var detalle = (resp.detalle || []).map(function (d) { return d.Sucursal + ': ' + d.fecha; }).join(' · ');
                $lblFechaMinima.text('Cálculo desde ' + fechaCorta).attr('title', detalle);
            } else {
                $lblFechaMinima.text('Sin cierre de stock registrado').attr('title', '');
            }
        });
    }

    // ---------- Filtros avanzados (Tipos / Proveedores / Marcas, periodo y movimiento) ----------

    function valoresMarcados(clave) {
        return $('.ex-ms[data-ms="' + clave + '"] .ex-ms-chk:checked').map(function () { return this.value; }).get();
    }

    function actualizarResumenMs($ms) {
        var $marcados = $ms.find('.ex-ms-chk:checked');
        var n = $marcados.length;
        var texto = n === 0 ? 'Todos' : (n === 1 ? $marcados.first().data('nombre') : n + ' ' + $ms.data('plural'));
        $ms.find('.ex-ms-resumen').text(texto).attr('title', $marcados.map(function () { return $(this).data('nombre'); }).get().join(', '));
        $ms.find('.ex-ms-todos').prop('checked', n === 0);
    }

    // Cantidad de grupos de filtros avanzados activos: se muestra en el boton "Filtros" para que no se olviden con el panel cerrado.
    function contarFiltrosAvanzadosActivos() {
        var n = 0;
        if (valoresMarcados('tipos').length) n++;
        if (valoresMarcados('proveedores').length) n++;
        if (valoresMarcados('marcas').length) n++;
        if ($chkMovimiento.is(':checked')) n++;
        return n;
    }

    function actualizarBadgeAvanzados() {
        var n = contarFiltrosAvanzadosActivos();
        $badgeAvanzados.text(n).toggleClass('d-none', n === 0);
        $btnAvanzados.toggleClass('btn-outline-secondary', n === 0).toggleClass('btn-outline-primary', n > 0);
        actualizarBadgeOpciones();
    }

    function marcarAtajoPeriodo(dias) {
        $('.ex-periodo-dias').removeClass('active').filter('[data-dias="' + dias + '"]').addClass('active');
    }

    // La fecha "hasta" esta agregada (el campo esta visible y habilitado).
    function hayFechaHasta() {
        return !$grupoHasta.hasClass('d-none');
    }

    // Fecha de referencia de los atajos "N d": la fecha hasta si hay una valida; si no, hoy. Con hasta, "30 d" = los 30 dias que
    // terminan en esa fecha (desde = hasta - 30); sin hasta, desde = hoy - 30 (como siempre).
    function fechaReferenciaPeriodo() {
        var iso = hayFechaHasta() ? $periodoHasta.val() : '';
        var m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || '');
        var d = m ? new Date(parseInt(m[1], 10), parseInt(m[2], 10) - 1, parseInt(m[3], 10)) : new Date();
        d.setHours(0, 0, 0, 0);
        return d;
    }

    function fechaDesdeDias(dias) {
        var d = fechaReferenciaPeriodo();
        d.setDate(d.getDate() - dias);
        return isoFecha(d);
    }

    // Ninguno de los dos campos admite fechas futuras. Que el hasta no sea anterior al desde lo controla rango-fechas.js: con un minimo fijo el
    // navegador frenaria la busqueda con su propio cartel. El servidor valida igual (Negocio.ExistenciaPeriodo).
    function actualizarLimitesPeriodo() {
        var hoy = isoFecha(new Date());
        $periodo.attr('max', hoy);
        $periodoHasta.attr('max', hoy);
    }

    // origen: 'atajo' (un click en 1 d, 7 d...) o 'fecha' (fecha escrita a mano, agregar / quitar la fecha hasta). El modo movimiento aplica
    // los atajos al instante y deja las fechas a mano pendientes hasta que el usuario las confirma (existencia-movimiento.js).
    function avisarPeriodoCambiado(origen) {
        actualizarLimitesPeriodo();
        actualizarPendiente();
        $page.trigger('existencia:periodoCambiado', [{ origen: origen || 'fecha' }]);
    }

    function aplicarPeriodoDias(dias) {
        $periodo.val(fechaDesdeDias(dias));
        guardarLS(CLAVE_DIAS_PERIODO, String(dias));
        marcarAtajoPeriodo(dias);
        avisarPeriodoCambiado('atajo');
    }

    // Agrega o quita la fecha hasta. Al agregarla arranca en hoy (equivale a no tenerla hasta que se cambie); al quitarla se vuelve a
    // contar hasta ahora. Si hay un atajo activo, el desde se recalcula contra la nueva referencia para conservar los N dias.
    function mostrarFechaHasta(mostrar) {
        $grupoHasta.toggleClass('d-none', !mostrar);
        $btnAgregarHasta.toggleClass('d-none', mostrar);
        $periodoHasta.prop('disabled', !mostrar).val(mostrar ? isoFecha(new Date()) : '');

        var dias = diasDelAtajoActivo();
        if (dias !== null) $periodo.val(fechaDesdeDias(dias));
        avisarPeriodoCambiado();
        if (mostrar) $periodoHasta.trigger('focus');
    }

    function diasDelAtajoActivo() {
        var $activo = $('.ex-periodo-dias.active');
        return $activo.length ? parseInt($activo.attr('data-dias'), 10) : null;
    }

    function iniciarPeriodo() {
        DIAS_PERIODO_ATAJOS = $('.ex-periodo-dias').map(function () { return parseInt($(this).attr('data-dias'), 10); }).get();
        // Un valor recordado que ya no es un atajo (ej. 90 o 180, que se quitaron) vuelve al valor por defecto.
        var dias = parseInt(leerLS(CLAVE_DIAS_PERIODO, String(DIAS_PERIODO_DEFECTO)), 10);
        if (DIAS_PERIODO_ATAJOS.indexOf(dias) < 0) dias = DIAS_PERIODO_DEFECTO;
        $periodo.val(fechaDesdeDias(dias));
        marcarAtajoPeriodo(dias);
        actualizarLimitesPeriodo();
    }

    function actualizarControlesMovimiento() {
        var activo = $chkMovimiento.is(':checked') && !$chkMovimiento.prop('disabled');
        $movMinimo.prop('disabled', !activo);
        $movMedida.prop('disabled', !activo);
    }

    // ---------- Consulta aplicada / pendiente ----------

    function obtenerEstadoConsulta() {
        var conMovimiento = $chkMovimiento.is(':checked');
        return {
            texto: ($texto.val() || '').trim(),
            idsSucursales: obtenerIdsSucursalesTildadas(),
            tipos: valoresMarcados('tipos'),
            idsProveedores: valoresMarcados('proveedores'),
            idsMarcas: valoresMarcados('marcas'),
            conMovimiento: conMovimiento,
            movimientoMinimo: conMovimiento ? $movMinimo.val() : '',
            movimientoMedida: conMovimiento ? $movMedida.val() : '',
            periodoDesde: conMovimiento ? $periodo.val() : '',
            periodoHasta: conMovimiento && hayFechaHasta() ? ($periodoHasta.val() || '') : ''
        };
    }

    // Hay cambios en los controles que todavia no se aplicaron con Buscar (lo que se ve es la ultima busqueda).
    function hayFiltrosSinAplicar() {
        return !!consultaAplicada && JSON.stringify(consultaAplicada) !== JSON.stringify(obtenerEstadoConsulta());
    }

    function actualizarPendiente() {
        var pendiente = hayFiltrosSinAplicar();
        $lblPendiente.toggleClass('d-none', !pendiente);
        // La misma marca en el resumen de filtros (solo se ve si el resumen esta a la vista).
        $resumenFiltros.find('.ex-rf-pendiente').toggleClass('d-none', !pendiente);
    }

    // ---------- Resumen de los filtros avanzados aplicados ----------
    // Una linea bajo la barra con los filtros avanzados (Tipos, Proveedores, Marcas y "Con movimiento", los que quedan escondidos tras el boton
    // "Filtros") de la ULTIMA busqueda, para saber por que faltan productos cuando el panel esta cerrado. Sucursales, texto y Estado no se repiten:
    // siempre estan a la vista en la barra. Cada chip se edita con un click (abre el panel en ese control) y se quita con la x (quita ese filtro y
    // busca de nuevo); "Limpiar" quita todos. Los textos se arman con .text(): los nombres no se interpretan como HTML.

    var RESUMEN_MAX_NOMBRES = 2;      // nombres que se listan en el chip; el resto va como "+N" (y completo en el tooltip)
    var CLAVES_FILTROS_AVANZADOS = ['tipos', 'proveedores', 'marcas', 'movimiento'];

    // Nombre visible de una opcion tildada (los tipos viajan por nombre; proveedores y marcas, por id).
    function nombreDeOpcion(clave, valor) {
        var $chk = $('.ex-ms[data-ms="' + clave + '"] .ex-ms-chk').filter(function () { return this.value === String(valor); }).first();
        return $chk.length ? String($chk.attr('data-nombre') || valor) : String(valor);
    }

    function resumirNombres(nombres) {
        var corto = nombres.slice(0, RESUMEN_MAX_NOMBRES).join(', ');
        return nombres.length > RESUMEN_MAX_NOMBRES ? corto + ' +' + (nombres.length - RESUMEN_MAX_NOMBRES) : corto;
    }

    // 'aaaa-mm-dd' -> 'dd/mm' (o 'dd/mm/aaaa'); '' si no es una fecha valida.
    function fechaDelPeriodo(iso, conAnio) {
        var m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso || '');
        return m ? m[3] + '/' + m[2] + (conAnio ? '/' + m[1] : '') : '';
    }

    // Chips de una consulta (la foto de obtenerEstadoConsulta): [{ clave, texto, titulo }], en el orden del panel.
    function armarResumenFiltros(c) {
        var items = [];
        [['tipos', 'Tipo', c.tipos], ['proveedores', 'Proveedor', c.idsProveedores], ['marcas', 'Marca', c.idsMarcas]].forEach(function (par) {
            var valores = par[2] || [];
            if (!valores.length) return;
            var nombres = valores.map(function (v) { return nombreDeOpcion(par[0], v); });
            items.push({ clave: par[0], texto: par[1] + ': ' + resumirNombres(nombres), titulo: par[1] + ': ' + nombres.join(', ') });
        });

        if (c.conMovimiento) {
            var medida = c.movimientoMedida === 'dias' ? 'días con venta' : 'salidas';
            var numero = Number(String(c.movimientoMinimo).replace(',', '.'));
            var minimo = isFinite(numero) && numero > 0 ? numero.toLocaleString('es-AR', { maximumFractionDigits: 3 }) : String(c.movimientoMinimo || '');
            var corto = c.periodoHasta ? fechaDelPeriodo(c.periodoDesde, false) + ' al ' + fechaDelPeriodo(c.periodoHasta, false) : 'desde ' + fechaDelPeriodo(c.periodoDesde, false);
            var completo = c.periodoHasta ? fechaDelPeriodo(c.periodoDesde, true) + ' al ' + fechaDelPeriodo(c.periodoHasta, true) : 'desde ' + fechaDelPeriodo(c.periodoDesde, true) + ' hasta ahora';
            items.push({
                clave: 'movimiento',
                texto: 'Movimiento ≥ ' + minimo + ' ' + medida + ' · ' + corto,
                titulo: 'Con movimiento: al menos ' + minimo + ' ' + medida + ' ' + completo
            });
        }
        return items;
    }

    function renderResumenFiltros() {
        var items = consultaAplicada ? armarResumenFiltros(consultaAplicada) : [];
        // Con el panel abierto los controles ya se ven: el resumen sobra.
        var visible = items.length > 0 && $panelAvanzados.hasClass('d-none');
        var $lista = $resumenFiltros.find('.ex-rf-lista').empty();
        $resumenFiltros.toggleClass('d-none', !visible);

        if (visible) {
            items.forEach(function (it) {
                var $chip = $('<span class="ex-rf-chip"></span>').attr('data-clave', it.clave);
                $('<button type="button" class="ex-rf-texto"></button>').text(it.texto).attr('title', it.titulo + ' · tocá para editarlo').appendTo($chip);
                $('<button type="button" class="ex-rf-quitar"></button>').html('&times;').attr('aria-label', 'Quitar el filtro ' + it.texto)
                    .attr('title', 'Quitar este filtro y volver a buscar').appendTo($chip);
                $chip.appendTo($lista);
            });
            $resumenFiltros.find('.ex-rf-pendiente').toggleClass('d-none', !hayFiltrosSinAplicar());
        }
        // El resumen suma o resta una linea: la tabla recalcula su alto.
        window.setTimeout(ajustarAltoTabla, 0);
    }

    // Deja un filtro avanzado "sin filtrar" en los controles (no busca: lo hace quien llama).
    function limpiarFiltroAvanzado(clave) {
        if (clave === 'movimiento') {
            $chkMovimiento.prop('checked', false);
            actualizarControlesMovimiento();
        } else {
            var $ms = $('.ex-ms[data-ms="' + clave + '"]');
            $ms.find('.ex-ms-chk').prop('checked', false);
            actualizarResumenMs($ms);
        }
        actualizarBadgeAvanzados();
    }

    // Abre el panel y deja el cursor en el control de ese filtro.
    function abrirFiltroAvanzado(clave) {
        alternarPanelAvanzados(true);
        var $foco = clave === 'movimiento' ? $movMinimo : $('.ex-ms[data-ms="' + clave + '"] .ui-multiselect-toggle');
        $foco.first().trigger('focus');
    }

    // ---------- Orden ----------

    // Claves: cod, nom, st / et (total), s<id> / e<id> / p<id> (stock, estado, A pedir de una sucursal), tp / imp (Total pedido e
    // Importe estimado: los mantiene existencia-pedido.js en data-tp / data-imp / data-p-<id> de cada fila).
    function valorOrden(fila, clave) {
        if (clave === 'cod') return Number(fila.getAttribute('data-cod')) || 0;
        if (clave === 'nom') return (fila.getAttribute('data-nom') || '').toLowerCase();
        var atributo = clave === 'st' ? 'data-s-t'
            : clave === 'et' ? 'data-e-t'
                : clave === 'tp' ? 'data-tp'
                    : clave === 'imp' ? 'data-imp'
                        : (clave.charAt(0) === 's' ? 'data-s-' : clave.charAt(0) === 'p' ? 'data-p-' : clave.charAt(0) === 'g' ? 'data-g-' : 'data-e-') + clave.slice(1);
        return Number(fila.getAttribute(atributo)) || 0;
    }

    // Primera direccion al tocar un encabezado: stock y cantidades pedidas, primero el mayor; codigo, producto y estado, primero el menor
    // (estado = primero los faltantes).
    function direccionInicialOrden(clave) {
        if (clave === 'tp' || clave === 'imp') return -1;
        var c = clave.charAt(0);
        return ((c === 's' || c === 'p' || c === 'g') && clave !== 'nom') ? -1 : 1;
    }

    // Reordena las filas de producto llevandose juntas su fila de detalle. Estable: ante empate queda el orden del servidor (codigo).
    function ordenarTabla() {
        var tbody = $contenedor.find('tbody')[0];
        if (!tbody) return;

        // La columna del orden puede no estar en esta tabla (orden recordado de una sucursal que ahora no se muestra, o Total con una sola
        // sucursal): se ordena por codigo. Lo guardado no se toca.
        if (!$contenedor.find('th.ex-sortable[data-sort-key="' + orden.clave + '"]').length) orden = { clave: 'cod', dir: 1 };

        var filas = [].slice.call(tbody.querySelectorAll('tr.existencia-producto-row'));
        var esTexto = orden.clave === 'nom';
        var coll = new Intl.Collator('es', { sensitivity: 'base', numeric: true });
        var pares = filas.map(function (fila, i) {
            return { fila: fila, detalle: fila.nextElementSibling, clave: valorOrden(fila, orden.clave), i: i };
        });

        pares.sort(function (a, b) {
            var c = esTexto ? coll.compare(a.clave, b.clave) : (a.clave < b.clave ? -1 : (a.clave > b.clave ? 1 : 0));
            return c === 0 ? a.i - b.i : c * orden.dir;
        });

        var fragmento = document.createDocumentFragment();
        pares.forEach(function (par) {
            fragmento.appendChild(par.fila);
            if (par.detalle) fragmento.appendChild(par.detalle);
        });
        tbody.appendChild(fragmento);

        $contenedor.find('th.ex-sortable').removeClass('ex-orden-asc ex-orden-desc')
            .filter('[data-sort-key="' + orden.clave + '"]').addClass(orden.dir > 0 ? 'ex-orden-asc' : 'ex-orden-desc');
    }

    function nombreOrden() {
        var titulo = $contenedor.find('th.ex-sortable[data-sort-key="' + orden.clave + '"]').first().attr('title') || '';
        return titulo.replace(/^Ordenar por /, '') || orden.clave;
    }

    // ---------- Filtros visuales (instantaneos, sobre lo ya cargado) ----------

    function aplicarExpandidoGlobal() {
        var expandir = $switchExpandir.is(':checked');
        $contenedor.find('.existencia-detalle-row').each(function () {
            var $fila = $(this);
            var visiblePadre = !$fila.prev('.existencia-producto-row').hasClass('d-none');
            $fila.toggleClass('d-none', !(expandir && visiblePadre));
        });
        $contenedor.find('.btn-toggle-existencia i').toggleClass('fa-minus-square', expandir).toggleClass('fa-plus-square', !expandir);
    }

    function aplicarFiltrosVisuales() {
        var texto = ($texto.val() || '').trim().toUpperCase();
        var clase = $claseEstado.val() || 'todos';

        $contenedor.find('.existencia-producto-row').each(function () {
            var $row = $(this);
            var textoRow = ($row.attr('data-texto') || '').toUpperCase();
            var clases = ' ' + ($row.attr('data-clases') || '') + ' ';
            var coincideTexto = !texto || textoRow.indexOf(texto) >= 0;
            var coincideEstado = clase === 'todos'
                || (clase === 'sinpto' ? $row.attr('data-sinpto') === '1' : clases.indexOf(' ' + clase + ' ') >= 0);
            var visible = coincideTexto && coincideEstado;
            var target = $row.attr('data-detail-target');

            $row.toggleClass('d-none', !visible);
            if (!visible && target) $(target).addClass('d-none');
        });

        aplicarExpandidoGlobal();
        actualizarPie();
        $page.trigger('existencia:filtrado'); // las filas visibles cambiaron (resumen y "aceptar sugerencias" del pedido)
    }

    // La columna Estado se oculta/muestra con el interruptor; los encabezados de grupo ajustan su colspan (Stock + Estado + A pedir:
    // cada una cuenta solo si esta visible; "A pedir" aparece con "Ingresar pedido" encendido).
    function aplicarEstadoStockExistencia() {
        var mostrar = $switchEstado.is(':checked');
        $contenedor.find('.ex-col-estado').toggleClass('d-none', !mostrar);
        $contenedor.find('th.ex-grupo[data-id-sucursal]').attr('colspan', 1 + (mostrar ? 1 : 0) + (pedidoActivo ? 1 : 0) + (MODO_MOV ? 1 : 0));
        $contenedor.find('th.ex-grupo-total').attr('colspan', mostrar ? 2 : 1);
    }

    function actualizarPie() {
        var total = $contenedor.find('.existencia-producto-row').length;
        if (!total) {
            $lblPie.text('');
            return;
        }
        var visibles = $contenedor.find('.existencia-producto-row:not(.d-none)').length;
        $lblPie.text(visibles + (visibles !== total ? ' de ' + total : '') + ' productos · Orden: ' + nombreOrden() + (orden.dir > 0 ? ' ↑' : ' ↓'));
    }

    // La tabla scrollea por dentro (encabezado y las dos primeras columnas quedan fijos): se le da el alto que queda en la ventana.
    function ajustarAltoTabla() {
        var $tf = $contenedor.find('.tabla-full');
        if (!$tf.length) return;

        if ($page.hasClass('ex-plegable')) {
            observarTabla($tf);
            ajustarAltoTablaAlPie($tf[0]);
        } else {
            var arriba = $tf[0].getBoundingClientRect().top + (window.pageYOffset || 0);
            var abajoPie = $page.hasClass('existencia-compacto') ? ($('.ex-estado-linea').outerHeight(true) || 0) : 0;
            $tf.css('max-height', Math.max(260, window.innerHeight - arriba - abajoPie - 14) + 'px');
        }

        // "Producto" queda fijo justo a la derecha de "Cod.", cuyo ancho depende del codigo mas largo.
        var $tabla = $tf.find('table.tabla-existencia-sucursales');
        var anchoCod = $tabla.find('thead th.ex-col-cod').first().outerWidth();
        if ($tabla.length && anchoCod) $tabla[0].style.setProperty('--ex-cod-w', anchoCod + 'px');

        // La 2.a fila del encabezado se pega justo debajo de la 1.a. Se mide la fila (no una celda: "Cod." y "Producto" ocupan
        // las dos filas con rowspan y su alto es el de las dos juntas).
        var alto1 = $tf.find('thead tr:first-child')[0].offsetHeight || 0;
        $tf.find('thead tr:nth-child(2) th').css('top', alto1 + 'px');
    }

    // Barra plegable (celular y ventana independiente): la tabla llega hasta el pie de estado y el pie de la pagina queda justo al borde de la
    // ventana, sin hueco debajo ni scroll de pagina. Se MIDE en vez de calcular: se quita el tope, se ve cuanto se pasa el documento de la
    // ventana (pie de pagina, margenes y alto del estado ya estan incluidos) y se recorta la tabla en esa cantidad. Con pocas filas no se pasa
    // y la tabla queda de su alto natural. Se conserva el desplazamiento de la tabla y de la pagina (quitar el tope los resetearia).
    var ALTO_MIN_TABLA_PX = 180;
    var observadorAlto = null;   // ResizeObserver que vuelve a calcular el alto (se crea mas abajo, junto al resize de la ventana)
    var tablaObservada = null;

    // Sin tope (pocas filas) la tabla crece sola al filtrar, expandir detalles o actualizarse: se observa la <table> misma (no el contenedor
    // que se acota, asi que fijar el tope no la hace cambiar de tamano ni dispara el calculo de nuevo). La tabla se reemplaza entera en cada
    // Buscar, por eso se vuelve a enganchar la nueva.
    function observarTabla($tf) {
        if (!observadorAlto) return;
        var tabla = $tf.find('table.tabla-existencia-sucursales')[0];
        if (!tabla || tabla === tablaObservada) return;
        if (tablaObservada) observadorAlto.unobserve(tablaObservada);
        observadorAlto.observe(tabla);
        tablaObservada = tabla;
    }

    function ajustarAltoTablaAlPie(tf) {
        var scrollTabla = tf.scrollTop;
        var scrollPagina = window.pageYOffset || 0;
        tf.style.maxHeight = 'none';
        var sobrante = document.documentElement.scrollHeight - window.innerHeight;
        // Se redondea para abajo: con la letra agrandada el alto tiene decimales y offsetHeight (que redondea) dejaba 1 px de scroll de pagina.
        if (sobrante > 0) tf.style.maxHeight = Math.max(ALTO_MIN_TABLA_PX, Math.floor(tf.getBoundingClientRect().height) - sobrante) + 'px';
        tf.scrollTop = scrollTabla;
        if ((window.pageYOffset || 0) !== scrollPagina) window.scrollTo(0, scrollPagina);
    }

    // ---------- Ventana independiente: proponer ensancharla ----------
    // Al armar un pedido aparecen columnas (A pedir, Total pedido, precios) que en una ventana angosta quedan fuera de vista. Solo en la
    // ventana independiente (abierta con window.open): ahi el script puede cambiarle el tamano; en una pestana normal no hace nada.

    var ensancharRechazado = false;   // el usuario dijo "No, gracias": no se vuelve a preguntar mientras la pantalla siga abierta
    var ensancharPreguntando = false;
    var MARGEN_ENSANCHE_PX = 24;      // se suma a lo que falta (barras de desplazamiento y bordes de la ventana)
    var ESPERA_MEDIR_VENTANA_MS = 400;// el navegador aplica el cambio de tamano un instante despues del resizeTo

    // Pixeles de la tabla que quedan fuera de la ventana (lo que hay que desplazar hacia el costado para verla toda).
    function pxFueraDeVista() {
        var tf = $contenedor.find('.tabla-full')[0];
        return tf ? Math.max(0, tf.scrollWidth - tf.clientWidth) : 0;
    }

    function anchoDisponiblePantalla() {
        return (window.screen && (window.screen.availWidth || window.screen.width)) || 0;
    }

    // Ensancha la ventana lo que falta (tope: el ancho de la pantalla) y, si al ensancharla se saldria por la derecha, la corre a la izquierda.
    function ensancharVentana(faltan) {
        var disponible = anchoDisponiblePantalla();
        var origen = (window.screen && window.screen.availLeft) || 0;
        var anchoAntes = window.outerWidth;
        var objetivo = anchoAntes + faltan + MARGEN_ENSANCHE_PX;
        var nuevo = disponible > 0 ? Math.min(objetivo, disponible) : objetivo;
        var izquierda = window.screenX || 0;
        if (disponible > 0 && izquierda + nuevo > origen + disponible) izquierda = Math.max(origen, origen + disponible - nuevo);

        try {
            window.resizeTo(nuevo, window.outerHeight);
            window.moveTo(izquierda, window.screenY || 0);
        } catch (e) {
            console.error('No se pudo ensanchar la ventana', e);
        }

        window.setTimeout(function () {
            ajustarAltoTabla();
            var quedan = pxFueraDeVista();
            if (quedan <= 2) return;
            if (window.outerWidth <= anchoAntes) {
                avisar('No se pudo ensanchar sola', 'Ensanchá la ventana arrastrando el borde: faltan unos ' + Math.ceil(quedan) + ' px para ver todas las columnas.', 'info');
            } else {
                avisar('La ventana ya ocupa todo el ancho', 'Aun así no entran todas las columnas: el resto se ve desplazando la tabla hacia el costado (Cód. y Producto quedan fijos).', 'info');
            }
        }, ESPERA_MEDIR_VENTANA_MS);
    }

    // Si hay columnas fuera de vista, pregunta si ensanchar la ventana. Lo llama el pedido al encenderse (cuando ya cargaron las sugerencias, que
    // son lo que define el ancho de "A pedir") y al encender "Ver precios".
    function proponerEnsancharVentana() {
        if (!cfg.popup || ensancharRechazado || ensancharPreguntando) return;
        var faltan = pxFueraDeVista();
        if (faltan <= 2) return;
        if (!(window.Swal && typeof window.Swal.fire === 'function')) return;

        ensancharPreguntando = true;
        window.Swal.fire({
            icon: 'question',
            title: 'Ensanchar la ventana',
            html: 'Hay columnas que quedan <b>fuera de la ventana</b> (faltan unos ' + Math.ceil(faltan) + ' px de ancho). ¿La ensancho para que se vean todas?',
            showCancelButton: true,
            confirmButtonText: 'Sí, ensanchar',
            cancelButtonText: 'No, gracias'
        }).then(function (resultado) {
            ensancharPreguntando = false;
            if (resultado.isConfirmed) ensancharVentana(faltan);
            else ensancharRechazado = true;
        });
    }

    function vincularScrollDetalles() {
        $contenedor.find('.existencia-detalle-scroll-sync')
            .off('scroll.syncDetalle')
            .on('scroll.syncDetalle', function () {
                if (sincronizandoScrollDetalle) return;
                sincronizandoScrollDetalle = true;
                var scrollLeft = this.scrollLeft;
                $contenedor.find('.existencia-detalle-scroll-sync').not(this).each(function () { this.scrollLeft = scrollLeft; });
                sincronizandoScrollDetalle = false;
            });
    }

    function toggleDetalleExistencia(target) {
        var $detalle = target ? $(target) : $();
        if (!$detalle.length) return;
        var expandido = !$detalle.hasClass('d-none');
        $detalle.toggleClass('d-none', expandido);
        $('.btn-toggle-existencia[data-target="' + target + '"]').find('i')
            .toggleClass('fa-plus-square', expandido).toggleClass('fa-minus-square', !expandido);
    }

    // Todo lo que hay que reaplicar cuando la tabla se reemplaza o cambia algo que la afecta.
    function refrescarVistaTabla() {
        aplicarEstadoStockExistencia();
        ordenarTabla();
        aplicarFiltrosVisuales();
        vincularScrollDetalles();
        ajustarAltoTabla();
        aplicarMarcas(); // las filas marcadas (Ctrl/Alt + clic) se conservan por id de producto al reemplazarse la tabla
        $page.trigger('existencia:tablaCargada'); // el pedido vuelve a poner las cantidades cargadas en la tabla nueva
    }

    // ---------- Autoactualizacion ----------

    function setBuscando(buscando) {
        $btnBuscar.prop('disabled', buscando);
        $btnBuscarTexto.text(buscando ? 'Buscando...' : 'Buscar');
    }

    function limpiarTimerAutoActualizacion() {
        if (autoActualizacionTimer) { window.clearTimeout(autoActualizacionTimer); autoActualizacionTimer = null; }
        if (autoActualizacionCountdownTimer) { window.clearInterval(autoActualizacionCountdownTimer); autoActualizacionCountdownTimer = null; }
        autoActualizacionProximaEjecucion = null;
    }

    function actualizarTextoAutoActualizacion() {
        if (!$switchAuto.is(':checked')) {
            $lblAuto.removeClass('text-success text-warning').addClass('text-muted')
                .text('Autoactualización apagada. Cuando está encendida, actualiza cada ' + intervaloAutoMinutos + ' minutos, hasta ' + maxAutoActualizaciones + ' veces.');
            $lblAutoChip.text('');
            return;
        }

        // Con un pedido en curso el reloj se detiene: actualizar reemplazaria la tabla y se perderia el foco de lo que se esta tipeando.
        if (pedidoActivo) {
            $lblAuto.removeClass('text-success text-muted').addClass('text-warning')
                .text('Autoactualización en pausa mientras se ingresa un pedido. Se reanuda al apagar «Ingresar pedido».');
            $lblAutoChip.text('pausa');
            return;
        }

        var restantes = Math.max(0, maxAutoActualizaciones - autoActualizacionesEjecutadas);
        if (!autoActualizacionProximaEjecucion) {
            $lblAuto.removeClass('text-muted text-warning').addClass('text-success')
                .text('Autoactualización activa. Restan ' + restantes + ' ejecuciones.');
            $lblAutoChip.text('');
            return;
        }

        var totalSegundos = Math.ceil(Math.max(0, autoActualizacionProximaEjecucion - Date.now()) / 1000);
        var cuenta = Math.floor(totalSegundos / 60) + ':' + dos(totalSegundos % 60);
        $lblAuto.removeClass('text-muted text-warning').addClass('text-success')
            .text('Autoactualización activa. Próxima en ' + cuenta + '. Restan ' + restantes + ' ejecuciones.');
        $lblAutoChip.text(cuenta);
    }

    // Se agotaron las vueltas: se apaga y se pregunta (con un cartel que obliga a elegir) si se quiere seguir actualizando.
    function preguntarSeguirActualizando() {
        limpiarTimerAutoActualizacion();
        autoActualizacionesEjecutadas = 0;
        $switchAuto.prop('checked', false);
        actualizarTextoAutoActualizacion();
        $lblEstado.text('La actualización automática se detuvo. Elegí si querés seguir.');

        if (!(window.Swal && typeof window.Swal.fire === 'function')) {
            return;
        }

        window.Swal.fire({
            icon: 'question',
            title: '¿Seguir actualizando el stock?',
            text: 'Se completaron las ' + maxAutoActualizaciones + ' actualizaciones automáticas. Si seguís, el stock se actualiza ahora y vuelve a actualizarse cada '
                + intervaloAutoMinutos + ' minutos (otras ' + maxAutoActualizaciones + ' veces).',
            showCancelButton: true,
            confirmButtonText: 'Sí, seguir actualizando',
            cancelButtonText: 'No, dejar apagada',
            allowOutsideClick: false
        }).then(function (r) {
            if (r.isConfirmed) {
                $switchAuto.prop('checked', true);
                autoActualizacionesEjecutadas = 0;
                disparoAutomatico = true;
                disparoCuentaVuelta = false;
                $form.trigger('submit');
            } else {
                $lblEstado.text('Autoactualización apagada. Podés volver a encenderla con el botón Auto.');
            }
        });
    }

    // Programa la proxima busqueda automatica. retardoMs: por defecto el intervalo completo; tras "servidor ocupado" el reintento.
    // cuentaVuelta=false: esa busqueda no gasta una de las vueltas del ciclo (reintento de la 1.a busqueda).
    function programarProximaAutoActualizacion(retardoMs, cuentaVuelta) {
        limpiarTimerAutoActualizacion();

        if (!$switchAuto.is(':checked')) {
            actualizarTextoAutoActualizacion();
            return;
        }

        // Pedido en curso: no se programa nada; al apagarlo establecerPedidoActivo(false) vuelve a programar.
        if (pedidoActivo) {
            actualizarTextoAutoActualizacion();
            return;
        }

        if (autoActualizacionesEjecutadas >= maxAutoActualizaciones) {
            preguntarSeguirActualizando();
            return;
        }

        var espera = retardoMs || (intervaloAutoMinutos * 60 * 1000);
        var cuenta = cuentaVuelta !== false;
        autoActualizacionProximaEjecucion = Date.now() + espera;
        autoActualizacionTimer = window.setTimeout(function () {
            autoActualizacionTimer = null;
            if (!$switchAuto.is(':checked')) { actualizarTextoAutoActualizacion(); return; }
            // Con un editor de punto de stock abierto no se pisa la tabla: espera un rato.
            if (editorPuntoAbierto) { programarProximaAutoActualizacion(15000, cuenta); return; }
            // Un pedido en curso pausa la autoactualizacion (el temporizador ya se limpio al encenderlo; esto cubre la carrera).
            if (pedidoActivo) { actualizarTextoAutoActualizacion(); return; }
            disparoAutomatico = true;
            disparoCuentaVuelta = cuenta;
            $form.trigger('submit');
        }, espera);

        autoActualizacionCountdownTimer = window.setInterval(actualizarTextoAutoActualizacion, 1000);
        actualizarTextoAutoActualizacion();
    }

    function cancelarBusquedaInicial() {
        if (inicialTimer) { window.clearTimeout(inicialTimer); inicialTimer = null; }
    }

    // Al abrir la pantalla: autoactualizacion encendida y primera busqueda sola, con una espera al azar para que las pantallas
    // abiertas a la vez (apertura del turno) no lleguen todas juntas al servidor.
    function iniciarAutoActualizacion() {
        $switchAuto.prop('checked', true);
        var maxMs = (cfg.jitterInicialMaxSegundos || 0) * 1000;
        var espera = maxMs > 0 ? Math.floor(Math.random() * (maxMs + 1)) : 0;
        $lblEstado.text(espera > 0 ? 'Consultando el stock en unos segundos…' : 'Consultando stock...');
        actualizarTextoAutoActualizacion();
        inicialTimer = window.setTimeout(function () {
            inicialTimer = null;
            disparoAutomatico = true;
            disparoCuentaVuelta = false;
            $form.trigger('submit');
        }, espera);
    }

    // ---------- Busqueda ----------

    $form.on('submit', function (e) {
        e.preventDefault();
        cancelarBusquedaInicial();

        var esAutomatica = disparoAutomatico;
        var cuentaVuelta = disparoCuentaVuelta;
        disparoAutomatico = false;
        disparoCuentaVuelta = false;
        var reintento = null;

        // Periodo con el hasta anterior al desde (rango-fechas.js): no busca. La automatica lo deja para la proxima vuelta, sin mover el foco.
        if (window.RangoFechas && window.RangoFechas.invalido($periodoHasta)) {
            if (esAutomatica) {
                $lblEstado.text('Revisá la fecha hasta del período: el stock no se actualizó.');
                if ($switchAuto.is(':checked')) programarProximaAutoActualizacion(null, cuentaVuelta);
            } else {
                window.RangoFechas.frenar($periodoHasta);
            }
            return;
        }

        // Fecha hasta siempre se recalcula al momento exacto de la busqueda (manual o autoactualizada).
        $fechaHasta.val(ahoraLocalInput());
        setBuscando(true);
        $lblEstado.text('Consultando stock...');

        var datos = $form.serialize() + (esAutomatica ? '&auto=true' : '');

        $.ajax({ url: cfg.buscarUrl, type: 'GET', data: datos }).done(function (html) {
            // Una busqueda AUTOMATICA que ya estaba en vuelo cuando se encendio "Ingresar pedido" no pisa la tabla (se perderia el
            // foco de lo que se esta tipeando). Solo si ya habia una tabla: la primera busqueda del arranque siempre se muestra.
            if (esAutomatica && pedidoActivo && consultaAplicada) {
                $lblEstado.text('Actualización omitida: hay un pedido en curso.');
                return;
            }
            $contenedor.html(html);
            ultimaConsulta = datos;
            consultaAplicada = obtenerEstadoConsulta();
            $lblUltima.text(new Date().toLocaleString('es-AR'));
            actualizarPendiente();
            renderResumenFiltros();
            refrescarVistaTabla();
            if (esAutomatica && cuentaVuelta) {
                autoActualizacionesEjecutadas += 1;
                $lblEstado.text('Consulta actualizada. Autoactualización ' + autoActualizacionesEjecutadas + ' de ' + maxAutoActualizaciones + '.');
            } else {
                $lblEstado.text('Consulta actualizada.');
            }
        }).fail(function (xhr) {
            if (xhr.status === 503 && esAutomatica) {
                // Servidor ocupado: no se pisa la tabla que ya se ve, no se gasta una vuelta y se reintenta mas tarde.
                var seg = (xhr.responseJSON && xhr.responseJSON.reintentoSegundos) || cfg.reintentoCargaSegundos || 120;
                reintento = { ms: seg * 1000, cuentaVuelta: cuentaVuelta };
                $lblEstado.text('Servidor ocupado, reintento a las ' + horaCorta(new Date(Date.now() + seg * 1000)) + '.');
                return;
            }
            $contenedor.html('<div class="alert alert-danger m-3 mb-0">No se pudo consultar la existencia por sucursales.</div>');
            $lblEstado.text('Ocurrió un error al consultar stock.');
        }).always(function () {
            setBuscando(false);
            if (!$switchAuto.is(':checked')) {
                actualizarTextoAutoActualizacion();
                return;
            }
            if (reintento) {
                programarProximaAutoActualizacion(reintento.ms, reintento.cuentaVuelta);
            } else if (esAutomatica && cuentaVuelta && autoActualizacionesEjecutadas >= maxAutoActualizaciones) {
                preguntarSeguirActualizando();
            } else {
                programarProximaAutoActualizacion();
            }
        });
    });

    // ---------- Punto de stock: editor flotante ----------

    function cerrarEditorPunto() {
        $('.ex-pop-pto').remove();
        editorPuntoAbierto = false;
        $(document).off('mousedown.exPunto keydown.exPunto');
    }

    // Recalcula la celda Estado (y el color del stock) de una sucursal con el punto nuevo.
    function actualizarCeldaEstado($td, punto) {
        var stock = parseFloat($td.attr('data-stock'));
        var est = calcularEstado(stock, punto);
        $td.attr('data-punto', punto);
        $td.find('.js-ex-estado-texto').attr('class', 'ex-est js-ex-estado-texto ' + claseEstado(est)).text(textoEstado(est));
        $td.find('.js-ex-pto').text(punto > 0 ? 'pto ' + fmt0.format(punto) : '');
        $td.prev('td').removeClass('text-danger text-warning text-muted font-weight-bold').addClass(claseStock(est));
    }

    // Recalcula lo que depende del punto en toda la fila: claves de orden, clases del filtro y el Estado del Total.
    function recalcularFila($tr) {
        var clases = {};
        var sinPunto = false;
        var sumaPuntos = 0;

        $tr.find('td.ex-col-estado[data-id-sucursal]').each(function () {
            var $td = $(this);
            var est = calcularEstado(parseFloat($td.attr('data-stock')), parseFloat($td.attr('data-punto')));
            $tr.attr('data-e-' + $td.attr('data-id-sucursal'), est.clave);
            if (est.claseFiltro) clases[est.claseFiltro] = true;
            if (est.punto <= 0) sinPunto = true;
            sumaPuntos += est.punto;
        });

        $tr.attr('data-clases', Object.keys(clases).join(' ')).attr('data-sinpto', sinPunto ? '1' : '0');

        var $total = $tr.find('td.ex-estado-total');
        if ($total.length) {
            var estTotal = calcularEstado(parseFloat($tr.attr('data-s-t')), sumaPuntos);
            $tr.attr('data-e-t', estTotal.clave);
            $total.find('.js-ex-estado-texto').attr('class', 'ex-est js-ex-estado-texto ' + claseEstado(estTotal)).text(textoEstado(estTotal));
            $total.find('.js-ex-pto').text(sumaPuntos > 0 ? 'pto ' + fmt0.format(sumaPuntos) : '');
        }
    }

    function abrirEditorPunto($btn) {
        cerrarEditorPunto();

        var $td = $btn.closest('td');
        var $tr = $td.closest('tr');
        var idCorte = parseInt($td.attr('data-id-corte'), 10);
        var idSucursal = parseInt($td.attr('data-id-sucursal'), 10);
        var puntoActual = parseFloat($td.attr('data-punto')) || 0;

        var $pop = $(
            '<div class="ex-pop-pto" role="dialog" aria-label="Editar punto de stock">' +
            '<div class="ex-pop-titulo">Punto de stock</div><div class="ex-pop-sub"></div>' +
            '<div class="ex-pop-fila"><input type="number" class="form-control form-control-sm" min="0" step="1" inputmode="numeric" />' +
            '<button type="button" class="btn btn-primary btn-sm ex-pop-guardar">Guardar</button>' +
            '<button type="button" class="btn btn-outline-secondary btn-sm ex-pop-cancelar" title="Cerrar">&times;</button></div>' +
            '<div class="ex-pop-error" role="alert"></div></div>');
        $pop.find('.ex-pop-sub').text($btn.data('nombre') + ' · ' + $btn.data('sucursal'));
        var $input = $pop.find('input').val(Math.round(puntoActual));
        $('body').append($pop);

        // Posicion: debajo del lapiz, sin salirse de la ventana.
        var r = $btn[0].getBoundingClientRect();
        var ancho = $pop.outerWidth(), alto = $pop.outerHeight();
        var izquierda = Math.max(8, Math.min(r.left, window.innerWidth - ancho - 8));
        var arriba = r.bottom + 6 + alto > window.innerHeight ? Math.max(8, r.top - alto - 6) : r.bottom + 6;
        $pop.css({ left: izquierda + 'px', top: arriba + 'px' });

        editorPuntoAbierto = true;
        $input.trigger('focus').trigger('select');

        function guardar() {
            var valor = parseInt($input.val(), 10);
            if (!Number.isFinite(valor) || valor < 0 || String(valor) !== String($input.val()).trim()) {
                $pop.find('.ex-pop-error').text('El punto de stock debe ser un número entero mayor o igual a 0.');
                return;
            }

            $pop.find('.ex-pop-guardar').prop('disabled', true);
            var datos = { __RequestVerificationToken: $('input[name="__RequestVerificationToken"]').first().val(), idCorte: idCorte };
            datos['valores[0].IdSucursal'] = idSucursal;
            datos['valores[0].PuntoStock'] = valor;

            $.ajax({ url: cfg.guardarPuntoUrl, type: 'POST', data: datos }).done(function (resp) {
                if (resp && resp.error) {
                    $pop.find('.ex-pop-error').text(resp.error);
                    $pop.find('.ex-pop-guardar').prop('disabled', false);
                    return;
                }
                actualizarCeldaEstado($td, valor);
                recalcularFila($tr);
                cerrarEditorPunto();
                ordenarTabla();
                aplicarFiltrosVisuales();
                $page.trigger('existencia:puntoCambiado', [$tr.attr('data-id-corte'), idSucursal]); // las sugerencias del pedido dependen del punto
            }).fail(function () {
                $pop.find('.ex-pop-error').text('No se pudo guardar el punto de stock. Intentá de nuevo.');
                $pop.find('.ex-pop-guardar').prop('disabled', false);
            });
        }

        $pop.on('click', '.ex-pop-guardar', guardar);
        $pop.on('click', '.ex-pop-cancelar', cerrarEditorPunto);
        $input.on('keydown', function (e) {
            if (e.key === 'Enter') { e.preventDefault(); guardar(); }
        });
        $(document).on('keydown.exPunto', function (e) { if (e.key === 'Escape') cerrarEditorPunto(); });
        $(document).on('mousedown.exPunto', function (e) {
            if (!$(e.target).closest('.ex-pop-pto, .ex-btn-pto').length) cerrarEditorPunto();
        });
    }

    // ---------- Exportar (Excel / PDF): lo que se ve, con el filtro y el orden actuales ----------

    function exportar(formato) {
        if (!ultimaConsulta) {
            avisar('Sin datos', 'Primero hacé una búsqueda para poder exportar.', 'info');
            return;
        }

        var ids = $contenedor.find('.existencia-producto-row:not(.d-none)').map(function () { return $(this).attr('data-id-corte'); }).get();
        if (!ids.length) {
            avisar('Sin productos', 'No hay productos para exportar con los filtros actuales.', 'info');
            return;
        }

        var cuerpo = new URLSearchParams(ultimaConsulta);
        cuerpo.set('formato', formato);
        cuerpo.set('idsCorte', ids.join(','));
        cuerpo.set('mostrarEstado', $switchEstado.is(':checked') ? 'true' : 'false');
        cuerpo.set('__RequestVerificationToken', $('input[name="__RequestVerificationToken"]').first().val() || '');
        cuerpo.delete('auto');

        var $botones = $('#btnExcelExistencia, #btnPdfExistencia').prop('disabled', true);
        window.fetch(cfg.exportarUrl, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded;charset=UTF-8' },
            body: cuerpo.toString()
        }).then(function (resp) {
            if (!resp.ok) {
                return resp.text().then(function (t) { throw new Error(t || ('Error ' + resp.status)); });
            }
            var disposicion = resp.headers.get('Content-Disposition') || '';
            var m = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposicion);
            var nombre = m ? decodeURIComponent(m[1]) : ('existencia-por-sucursales.' + (formato === 'pdf' ? 'pdf' : 'xlsx'));
            return resp.blob().then(function (blob) { return { blob: blob, nombre: nombre }; });
        }).then(function (archivo) {
            var url = window.URL.createObjectURL(archivo.blob);
            var a = document.createElement('a');
            a.href = url;
            a.download = archivo.nombre;
            document.body.appendChild(a);
            a.click();
            document.body.removeChild(a);
            window.setTimeout(function () { window.URL.revokeObjectURL(url); }, 4000);
        }).catch(function (err) {
            avisar('No se pudo exportar', (err && err.message ? err.message : 'Intentá de nuevo.').slice(0, 300), 'error');
        }).finally(function () {
            $botones.prop('disabled', false);
        });
    }

    // ---------- Barra plegable (celular y ventana independiente) ----------
    // La vista pone la clase ex-plegable antes de pintar (script inline de la vista); aca se mantiene al cambiar el tamano de la ventana.
    // Plegada, la barra muestra solo Sucursales, Producto y Buscar; el boton de opciones despliega el resto (controles "ex-sec") y los
    // filtros avanzados. No se recuerda entre visitas: siempre arranca plegada.

    var mqCelular = window.matchMedia ? window.matchMedia('(max-width: 767.98px)') : null;

    function esPlegable() {
        return !!cfg.popup || !!(mqCelular && mqCelular.matches);
    }

    // Cantidad de opciones activas que quedan escondidas con la barra plegada, para que no se pierdan de vista: se muestra en el boton.
    function actualizarBadgeOpciones() {
        var n = 0;
        if (pedidoActivo) n++;
        if ($claseEstado.val() !== 'todos') n++;
        if (contarFiltrosAvanzadosActivos() > 0) n++;
        if ($switchEditarPunto.is(':checked')) n++;
        $badgeOpciones.text(n).toggleClass('d-none', n === 0 || $page.hasClass('ex-barra-abierta'));
    }

    function alternarBarra(abrir) {
        $page.toggleClass('ex-barra-abierta', abrir);
        $btnOpciones.attr('aria-expanded', abrir ? 'true' : 'false').toggleClass('active', abrir);
        actualizarBadgeOpciones();
        ajustarAltoTabla();
    }

    // Al pasar de celular a escritorio (o al revés) se enciende/apaga el modo; saliendo de el la barra vuelve a mostrarse completa.
    function aplicarModoPlegable() {
        var plegable = esPlegable();
        $page.toggleClass('ex-plegable', plegable);
        if (plegable) {
            actualizarBadgeOpciones();
            ajustarAltoTabla();
        } else {
            alternarBarra(false);
        }
    }

    // Pie de una linea: "07:13 · Auto 12:53 · 55 productos". Se rearma cada vez que cambia alguno de los textos que lo componen (la vista
    // oculta los items originales con la barra plegable). Los mensajes de rutina de la consulta se esconden; consultando y errores quedan.
    var MENSAJE_RUTINA = /^(Consulta actualizada|Autoactualización (activada|desactivada|apagada))/;

    function actualizarResumenCompacto() {
        var partes = [];
        var hora = /\d{1,2}:\d{2}/.exec($lblUltima.text());
        if (hora) partes.push(hora[0]);
        var auto = $lblAutoChip.text();
        if ($switchAuto.is(':checked') && auto) partes.push('Auto ' + auto);
        var cantidad = $lblPie.text().split(' · ')[0];
        if (cantidad) partes.push(cantidad);

        $lblResumenCompacto.text(partes.join(' · ')).attr('title', [$lblAuto.text(), $lblFechaMinima.text()].filter(Boolean).join(' · '));
        $lblEstado.toggleClass('ex-estado-rutina', MENSAJE_RUTINA.test($lblEstado.text()));
    }

    // Ventana independiente: hasta el 2026-11-20 avisaba antes de cerrarla o recargarla con el cartel del navegador «¿Deseas abandonar el sitio?»
    // (pedido 2026-11-02). Se quito (pedido del usuario, ver docs/DECISIONS.md 2026-11-20 j) y no se volvio a poner cuando el cartel volvio a las
    // demas ventanas independientes (2026-11-24 h): ese cartel ahora sale solo con cambios sin guardar (__protegerSalida, _Layout.cshtml) y Existencia
    // no tiene cambios propios que se pierdan al cerrar. salidaPermitida y permitirSalida() quedan por compatibilidad con existencia-movimiento.js.
    var salidaPermitida = false;

    // ---------- Eventos ----------

    $btnOpciones.on('click', function () { alternarBarra(!$page.hasClass('ex-barra-abierta')); });

    if (mqCelular) {
        if (mqCelular.addEventListener) mqCelular.addEventListener('change', aplicarModoPlegable);
        else if (mqCelular.addListener) mqCelular.addListener(aplicarModoPlegable); // navegadores viejos
    }

    $('#btnAbrirVentanaExistencia').on('click', function () {
        // La ventana nace compacta y de un tercio de la pantalla: con Cod. y Producto de ancho fijo, la tabla entra sin desplazar.
        window.abrirVentanaIndependiente(cfg.ventanaUrl, cfg.ventanaNombre, { anchoFraccionPantalla: ANCHO_VENTANA_FRACCION });
    });
    $('#btnExcelExistencia').on('click', function () { exportar('xlsx'); });
    $('#btnPdfExistencia').on('click', function () { exportar('pdf'); });

    function alternarPanelAvanzados(abrir) {
        // Con la barra plegada el panel de filtros queda escondido: abrirlo (ej. el "Cambiar" del pedido) despliega la barra tambien.
        if (abrir && esPlegable() && !$page.hasClass('ex-barra-abierta')) alternarBarra(true);
        $panelAvanzados.toggleClass('d-none', !abrir);
        $btnAvanzados.attr('aria-expanded', abrir ? 'true' : 'false');
        renderResumenFiltros(); // abierto el panel el resumen se oculta; cerrado vuelve a aparecer (y recalcula el alto de la tabla)
    }

    $btnAvanzados.on('click', function () { alternarPanelAvanzados($panelAvanzados.hasClass('d-none')); });

    // Resumen de filtros: un click en el chip lo edita, la x lo quita y busca de nuevo, "Limpiar" quita todos los avanzados y busca.
    $resumenFiltros.on('click', '.ex-rf-texto', function () { abrirFiltroAvanzado($(this).closest('.ex-rf-chip').attr('data-clave')); });
    $resumenFiltros.on('click', '.ex-rf-quitar', function () {
        limpiarFiltroAvanzado($(this).closest('.ex-rf-chip').attr('data-clave'));
        $form.trigger('submit'); // busqueda manual
    });
    $resumenFiltros.on('click', '.ex-rf-limpiar', function () {
        CLAVES_FILTROS_AVANZADOS.forEach(limpiarFiltroAvanzado);
        $form.trigger('submit'); // busqueda manual
    });

    // Sucursales: el menu no se cierra al tildar.
    $('#menuSucursalesExistencia').on('click', function (e) { e.stopPropagation(); });
    $chkSucursales.on('change', function () {
        sincronizarSucursales(this);
        actualizarPendiente();
        actualizarFechaMinimaExistencia();
    });
    $chkTodasSucursales.on('change', function () {
        sincronizarSucursales('todas');
        actualizarPendiente();
        actualizarFechaMinimaExistencia();
    });

    // Tipos / Proveedores / Marcas: sin nada tildado = sin filtro ("Todos").
    $('.ex-ms-menu').on('click', function (e) { e.stopPropagation(); });
    $('.ex-ms').on('change', '.ex-ms-chk', function () {
        actualizarResumenMs($(this).closest('.ex-ms'));
        actualizarBadgeAvanzados();
        actualizarPendiente();
    });
    $('.ex-ms').on('change', '.ex-ms-todos', function () {
        var $ms = $(this).closest('.ex-ms');
        $ms.find('.ex-ms-chk').prop('checked', false); // "Todos" = sin filtro; destildarlo a mano no tiene efecto (se vuelve a tildar)
        actualizarResumenMs($ms);
        actualizarBadgeAvanzados();
        actualizarPendiente();
    });
    $('.ex-ms').on('input', '.ex-ms-buscar', function () {
        var q = ($(this).val() || '').trim().toLowerCase();
        $(this).closest('.ex-ms').find('.ex-ms-item').each(function () {
            $(this).toggleClass('d-none', q.length > 0 && ($(this).attr('data-texto') || '').indexOf(q) < 0);
        });
    });

    $('.ex-periodo-dias').on('click', function () { aplicarPeriodoDias(parseInt($(this).attr('data-dias'), 10)); });
    $periodo.on('change input', function () {
        $('.ex-periodo-dias').removeClass('active'); // fecha tipeada a mano: ningun atajo coincide
        avisarPeriodoCambiado();
    });
    $btnAgregarHasta.on('click', function () { mostrarFechaHasta(true); });
    $('#btnQuitarHastaExistencia').on('click', function () { mostrarFechaHasta(false); });
    // Al cambiar la fecha hasta con un atajo activo, el periodo conserva sus N dias (el desde se corre con el hasta).
    $periodoHasta.on('change input', function () {
        var dias = diasDelAtajoActivo();
        if (dias !== null) $periodo.val(fechaDesdeDias(dias));
        avisarPeriodoCambiado();
    });
    $chkMovimiento.on('change', function () {
        actualizarControlesMovimiento();
        actualizarBadgeAvanzados();
        actualizarPendiente();
    });
    $movMinimo.add($movMedida).on('input change', actualizarPendiente);

    // Filtros visuales de la barra.
    $texto.on('input', function () { actualizarPendiente(); aplicarFiltrosVisuales(); });
    $claseEstado.on('change', function () { aplicarFiltrosVisuales(); actualizarBadgeOpciones(); });

    $switchEstado.on('change', function () {
        formato.mostrarEstado = this.checked;
        guardarFormato();
        aplicarEstadoStockExistencia();
        ajustarAltoTabla();
    });
    $switchExpandir.on('change', aplicarExpandidoGlobal);

    // "Editar puntos" (solo existe en el HTML con permiso): muestra u oculta los lapices del punto de stock. Arranca apagado y no se
    // recuerda, para que un punto no se modifique sin querer. Al apagarlo se cierra el editor si estaba abierto.
    $switchEditarPunto.on('change', function () {
        var encendido = $(this).is(':checked');
        $page.toggleClass('ex-editar-pto', encendido);
        if (!encendido) cerrarEditorPunto();
        actualizarBadgeOpciones();
    });

    $switchAuto.on('change', function () {
        cancelarBusquedaInicial();
        if ($(this).is(':checked')) {
            autoActualizacionesEjecutadas = 0;
            $lblEstado.text('Autoactualización activada. Se actualizará cada ' + intervaloAutoMinutos + ' minutos hasta ' + maxAutoActualizaciones + ' veces.');
            programarProximaAutoActualizacion();
        } else {
            limpiarTimerAutoActualizacion();
            autoActualizacionesEjecutadas = 0;
            actualizarTextoAutoActualizacion();
            if (consultaAplicada) $lblEstado.text('Autoactualización desactivada.');
        }
    });

    // ---------- Anchos de columna elegidos por el usuario (docs/DECISIONS.md 2026-11-20) ----------
    // Se arrastra la manija .ex-rs-grip del borde derecho del encabezado (Cod., Producto, Stock, Estado). Los anchos quedan como variables
    // --exu-* sobre #existenciaPage y no sobre la tabla, porque la tabla se reemplaza entera en cada Buscar. Se recuerdan por navegador
    // (localStorage), una clave por modo: el panel del movimiento y la ventana independiente son mas angostos que la pantalla normal.
    var Anchos = window.ExistenciaAnchos;
    var MODO_ANCHOS = MODO_MOV ? 'movimiento' : ($page.hasClass('ex-popup') ? 'popup' : 'normal');
    var anchosUsuario = Anchos ? Anchos.leer(leerLS(Anchos.claveAlmacen(MODO_ANCHOS), '')) : {};
    // Formato recordado en esta PC (letra, columna Estado y orden): una clave por modo, igual que los anchos.
    var Formato = window.ExistenciaFormato;
    var formato = Formato.leer(leerLS(Formato.claveAlmacen(MODO_ANCHOS), ''));
    var $ctlRestablecerAnchos = $('#ctlRestablecerAnchosExistencia');
    // Soltar el mouse despues de arrastrar dispara un click sobre el encabezado: en este lapso ese click no ordena la columna.
    var ESPERA_CLICK_TRAS_ARRASTRE_MS = 300;
    var finArrastreAncho = 0;

    // Pasa los anchos elegidos a la pagina (variables CSS y clases exu-*-on, que dejan partir en renglones las celdas de Stock / Estado)
    // y muestra el boton "Anchos" solo si hay alguno cambiado.
    function aplicarAnchos() {
        if (!Anchos || !$page.length) return;
        Object.keys(Anchos.COLUMNAS).forEach(function (columna) {
            var px = anchosUsuario[columna];
            if (px) {
                // El ancho elegido esta en px de pantalla; adentro de la tabla el zoom de la letra lo multiplicaria.
                $page[0].style.setProperty('--exu-' + columna, (px / escalaLetra()) + 'px');
            } else {
                $page[0].style.removeProperty('--exu-' + columna);
            }
        });
        $page.toggleClass('exu-stock-on', !!anchosUsuario.stock).toggleClass('exu-estado-on', !!anchosUsuario.estado);
        $ctlRestablecerAnchos.toggleClass('d-none', $.isEmptyObject(anchosUsuario));
    }

    function escalaLetra() { return formato.letra / 100; }

    function guardarFormato() {
        guardarLS(Formato.claveAlmacen(MODO_ANCHOS), Formato.serializar(formato));
    }

    // Pasa el tamaño de letra a la tabla. Los anchos elegidos a mano se recalculan para que midan lo mismo en pantalla.
    function aplicarLetra() {
        if (!$page.length) return;
        $page[0].style.setProperty('--ex-letra', String(escalaLetra()));
        $('#btnLetraNormalExistencia').text(formato.letra + '%');
        $('#btnLetraMenosExistencia').prop('disabled', Formato.tamanoVecino(formato.letra, -1) === formato.letra);
        $('#btnLetraMasExistencia').prop('disabled', Formato.tamanoVecino(formato.letra, 1) === formato.letra);
        aplicarAnchos();
    }

    function cambiarLetra(tamano) {
        formato.letra = tamano;
        aplicarLetra();
        guardarFormato();
        ajustarAltoTabla();
    }

    function guardarAnchos() {
        var clave = Anchos.claveAlmacen(MODO_ANCHOS);
        var texto = Anchos.serializar(anchosUsuario);
        if (texto !== null) {
            guardarLS(clave, texto);
            return;
        }
        try { window.localStorage.removeItem(clave); } catch (e) { /* sin almacenamiento: no habia nada que borrar, no es un error */ }
    }

    // Ancho actual en px de lo que la variable controla, que siempre es un ancho de CONTENIDO (sin padding ni bordes de la celda): el bloque
    // interno de Cod. / Producto, o el contenido del th de Stock / Estado (su ::before toma ese ancho, ver la vista). Es el punto de
    // partida del arrastre.
    function medirAnchoColumna(columna, th) {
        if (columna === 'stock' || columna === 'estado') {
            var cs = window.getComputedStyle(th);
            // El rectangulo viene en px de pantalla y los margenes calculados sin el zoom de la letra: se los lleva a la misma medida.
            return th.getBoundingClientRect().width - escalaLetra() * (parseFloat(cs.paddingLeft) + parseFloat(cs.paddingRight)
                + parseFloat(cs.borderLeftWidth) + parseFloat(cs.borderRightWidth));
        }
        var interno = $(th).closest('table').find(columna === 'cod' ? 'tbody .ex-cod-txt' : 'tbody .existencia-producto-desc')[0];
        return interno ? interno.getBoundingClientRect().width : 0;
    }

    // Recalcula la posicion de las columnas fijas (Producto queda pegado a Cod.) a lo sumo una vez por cuadro mientras se arrastra.
    var ajusteAnchoPendiente = false;
    function programarAjusteAnchos() {
        if (ajusteAnchoPendiente) return;
        ajusteAnchoPendiente = true;
        window.requestAnimationFrame(function () { ajusteAnchoPendiente = false; ajustarAltoTabla(); });
    }

    function restablecerAnchos(columna) {
        if (columna) {
            delete anchosUsuario[columna];
        } else {
            anchosUsuario = {};
        }
        aplicarAnchos();
        guardarAnchos();
        ajustarAltoTabla();
    }

    $contenedor.on('pointerdown', '.ex-rs-grip', function (e) {
        var ev = e.originalEvent;
        if (!Anchos || ev.button !== 0) return;
        var columna = this.getAttribute('data-rs');
        if (!Anchos.esColumna(columna)) return;
        var px0 = medirAnchoColumna(columna, $(this).closest('th')[0]);
        if (!px0) return;
        e.preventDefault();     // sin seleccion de texto mientras se arrastra
        e.stopPropagation();

        var grip = this;
        var x0 = ev.clientX;
        var movio = false;
        $(grip).addClass('ex-rs-activo');
        $('body').addClass('ex-rs-arrastrando');

        // Se escucha en el documento (no solo en la manija): el mouse sale de la manija apenas empieza a arrastrar.
        function mover(evMov) {
            var px = Anchos.anchoArrastrado(columna, px0, evMov.clientX - x0);
            if (px === null || px === anchosUsuario[columna]) return;
            movio = true;
            anchosUsuario[columna] = px;
            aplicarAnchos();
            programarAjusteAnchos();
        }
        function soltar() {
            document.removeEventListener('pointermove', mover);
            document.removeEventListener('pointerup', soltar);
            document.removeEventListener('pointercancel', soltar);
            $(grip).removeClass('ex-rs-activo');
            $('body').removeClass('ex-rs-arrastrando');
            if (!movio) return;
            finArrastreAncho = Date.now();
            guardarAnchos();
            ajustarAltoTabla();
        }
        document.addEventListener('pointermove', mover);
        document.addEventListener('pointerup', soltar);
        document.addEventListener('pointercancel', soltar);
    });

    // Un click sobre la manija no ordena la columna; el doble click la vuelve a su ancho por defecto.
    $contenedor.on('click', '.ex-rs-grip', function (e) { e.stopPropagation(); });
    $contenedor.on('dblclick', '.ex-rs-grip', function (e) {
        e.stopPropagation();
        restablecerAnchos(this.getAttribute('data-rs'));
    });
    $('#btnRestablecerAnchosExistencia').on('click', function () { restablecerAnchos(null); });
    $('#btnLetraMenosExistencia').on('click', function () { cambiarLetra(Formato.tamanoVecino(formato.letra, -1)); });
    $('#btnLetraMasExistencia').on('click', function () { cambiarLetra(Formato.tamanoVecino(formato.letra, 1)); });
    $('#btnLetraNormalExistencia').on('click', function () { cambiarLetra(Formato.TAMANO_NORMAL); });

    // Formato guardado: se aplica antes de la primera busqueda (letra y anchos, columna Estado y orden).
    aplicarLetra();
    $switchEstado.prop('checked', formato.mostrarEstado);
    orden = { clave: formato.orden.clave, dir: formato.orden.dir };

    // Tabla (delegado: se reemplaza entera en cada busqueda).
    $contenedor.on('click', 'th.ex-sortable', function () {
        if (Date.now() - finArrastreAncho < ESPERA_CLICK_TRAS_ARRASTRE_MS) return; // es el click de soltar un arrastre de ancho
        var clave = $(this).attr('data-sort-key');
        if (!clave) return;
        if (orden.clave === clave) {
            orden.dir = -orden.dir;
        } else {
            orden.clave = clave;
            orden.dir = direccionInicialOrden(clave);
        }
        if (Formato.esOrdenRecordable(orden)) {
            formato.orden = { clave: orden.clave, dir: orden.dir };
            guardarFormato();
        }
        ordenarTabla();
        actualizarPie();
    });

    $contenedor.on('click', '.btn-toggle-existencia', function (e) {
        e.stopPropagation();
        toggleDetalleExistencia($(this).attr('data-target'));
    });

    $contenedor.on('click', '.ex-btn-pto', function (e) {
        e.stopPropagation();
        abrirEditorPunto($(this));
    });

    $contenedor.on('dblclick', '.existencia-producto-row', function (e) {
        // Modo movimiento: el doble click elige el producto para el movimiento (existencia-movimiento.js), no abre el detalle (queda el boton +).
        if (MODO_MOV) return;
        // Los inputs "A pedir" y sus pistas no expanden el detalle (doble click = seleccionar el texto de la cantidad).
        if ($(e.target).closest('.btn-toggle-existencia, .ex-btn-pto, .ex-pedir-cell').length) return;
        toggleDetalleExistencia($(this).attr('data-detail-target'));
    });

    $contenedor.on('touchend', '.existencia-producto-row', function (e) {
        if ($(e.target).closest('.btn-toggle-existencia, .ex-btn-pto, .ex-pedir-cell').length) return;
        var ahora = Date.now();
        var target = $(this).attr('data-detail-target') || '';
        var esDobleToque = ultimoToqueDetalle.target === target && (ahora - ultimoToqueDetalle.time) <= 350;
        ultimoToqueDetalle = { target: target, time: ahora };
        if (!esDobleToque) return;
        e.preventDefault();
        toggleDetalleExistencia(target);
        ultimoToqueDetalle = { target: '', time: 0 };
    });

    // ---------- Filas marcadas (Ctrl o Alt + clic; 2026-12-19, docs/DECISIONS.md) ----------
    // Marca solo visual para seguir productos a ojo: Ctrl/Alt + clic en una fila la marca o la desmarca (varias a la vez); un clic sin
    // Ctrl ni Alt en cualquier fila desmarca todas, igual que el chip «● N marcadas ×» del pie. Los clics sobre controles (casilla A pedir,
    // pistas, lapiz, +, sugerido) hacen lo suyo y no tocan las marcas. Las marcas se guardan por id de producto y no en el DOM porque la
    // tabla se reemplaza entera en cada Buscar y en la autoactualizacion: refrescarVistaTabla las vuelve a poner. Duran mientras la
    // pantalla esta abierta (no se recuerdan entre visitas) y no cambian filtros, orden, pedido ni exportaciones. Colores en la vista.
    var marcadas = {}; // data-id-corte -> true
    var SELECTOR_CONTROLES_FILA = 'input, select, textarea, button, a, label, .ex-pista, .ex-chip-punto, .ex-sug-num, .ex-rs-grip';
    var $ctlMarcadas = $('#ctlMarcadasExistencia');
    var $lblMarcadas = $('#lblMarcadasExistencia');

    function hayMarcadas() {
        for (var id in marcadas) {
            if (Object.prototype.hasOwnProperty.call(marcadas, id)) return true;
        }
        return false;
    }

    // Pone o saca la clase en las filas de la tabla actual y actualiza el chip del pie, que cuenta las marcadas que estan en la tabla
    // (aunque un filtro de la barra las oculte). Una marcada que ya no vino en la busqueda sigue guardada y reaparece si vuelve.
    function aplicarMarcas() {
        var cantidad = 0;
        $contenedor.find('tr.existencia-producto-row').each(function () {
            var marcada = marcadas[this.getAttribute('data-id-corte')] === true;
            this.classList.toggle('ex-marcada', marcada);
            if (marcada) cantidad++;
        });
        $lblMarcadas.text(cantidad);
        $ctlMarcadas.toggleClass('d-none', cantidad === 0);
    }

    function desmarcarTodas() {
        marcadas = {};
        aplicarMarcas();
    }

    $contenedor.on('click', 'tr.existencia-producto-row', function (e) {
        if ($(e.target).closest(SELECTOR_CONTROLES_FILA).length) return;
        if (e.ctrlKey || e.altKey) {
            var id = this.getAttribute('data-id-corte');
            if (!id) return;
            e.preventDefault();
            if (marcadas[id]) delete marcadas[id]; else marcadas[id] = true;
            aplicarMarcas();
        } else if (hayMarcadas()) {
            desmarcarTodas();
        }
    });

    $('#btnDesmarcarExistencia').on('click', desmarcarTodas);

    // Globo de ayuda: lo abre el "?" del encabezado (la tabla se reemplaza, por eso el handler va delegado) y se ubica debajo de el con
    // position: fixed, encima de la tabla. Se cierra con la ×, Esc, un clic afuera o si se desplaza algo (quedaria desubicado).
    var $popMarcas = $('#popAyudaMarcasExistencia');

    function cerrarAyudaMarcas() {
        if ($popMarcas.prop('hidden')) return;
        $popMarcas.prop('hidden', true);
        $contenedor.find('.ex-btn-ayuda-marcas').attr('aria-expanded', 'false');
        $(document).off('.exAyudaMarcas');
        $(window).off('.exAyudaMarcas');
        // El desplazamiento de la tabla no burbujea: se escucha en captura.
        document.removeEventListener('scroll', cerrarAyudaMarcas, true);
    }

    function abrirAyudaMarcas(boton) {
        $popMarcas.prop('hidden', false);
        $(boton).attr('aria-expanded', 'true');
        var r = boton.getBoundingClientRect();
        var ancho = $popMarcas.outerWidth();
        var izquierda = Math.max(8, Math.min(r.right - ancho, window.innerWidth - ancho - 8));
        $popMarcas.css({ top: (r.bottom + 6) + 'px', left: izquierda + 'px' });

        // mousedown (no click): el click que lo abrio ya paso y no lo cierra.
        $(document).on('mousedown.exAyudaMarcas', function (e) {
            if (!$(e.target).closest('#popAyudaMarcasExistencia, .ex-btn-ayuda-marcas').length) cerrarAyudaMarcas();
        });
        $(document).on('keydown.exAyudaMarcas', function (e) { if (e.key === 'Escape') cerrarAyudaMarcas(); });
        $(window).on('resize.exAyudaMarcas', cerrarAyudaMarcas);
        document.addEventListener('scroll', cerrarAyudaMarcas, true);
    }

    $contenedor.on('click', '.ex-btn-ayuda-marcas', function (e) {
        e.stopPropagation();
        if ($popMarcas.prop('hidden')) abrirAyudaMarcas(this); else cerrarAyudaMarcas();
    });
    // La × y "Más en la ayuda" (que abre el panel de ayuda por ayuda.js) cierran el globo.
    $popMarcas.on('click', '.ex-pop-marcas-cerrar, [data-ayuda-abrir]', cerrarAyudaMarcas);

    $(window).on('resize', ajustarAltoTabla);

    // El alto de la tabla depende de lo que hay arriba y abajo (barra, pedido, filtros aplicados, pie de estado) y esos bloques cambian solos
    // (la barra se pliega, aparece el aviso de filtros, el estado ocupa otra linea): se recalcula cuando alguno cambia de tamano. Ninguno de
    // los observados contiene a la tabla, asi que achicarla no dispara de nuevo el calculo.
    if (window.ResizeObserver) {
        var recalculoPendiente = false;
        observadorAlto = new ResizeObserver(function () {
            if (recalculoPendiente) return;
            recalculoPendiente = true;
            window.requestAnimationFrame(function () { recalculoPendiente = false; ajustarAltoTabla(); });
        });
        $('.ex-barra-wrap, .ex-estado-linea').each(function () { observadorAlto.observe(this); });
        ajustarAltoTabla(); // engancha la tabla que ya esta en pantalla (si la hay)
    }

    // Pie de una linea de la barra plegable: se rearma cuando cambia cualquiera de los textos que lo componen.
    if (window.MutationObserver) {
        var observadorResumen = new MutationObserver(actualizarResumenCompacto);
        [$lblUltima, $lblAutoChip, $lblPie, $lblEstado].forEach(function ($el) {
            if ($el.length) observadorResumen.observe($el[0], { childList: true, characterData: true, subtree: true });
        });
    }
    actualizarResumenCompacto();
    actualizarBadgeOpciones();

    // ---------- API para "Ingresar pedido" (existencia-pedido.js) ----------

    // Enciende/apaga el modo pedido: marca la pagina (muestra las columnas A pedir), pausa la autoactualizacion mientras este
    // encendido y la reanuda al apagarlo (si el interruptor Auto sigue tildado).
    function establecerPedidoActivo(activo) {
        pedidoActivo = !!activo;
        $page.toggleClass('existencia-pedido-on', pedidoActivo);
        actualizarBadgeOpciones();
        if (pedidoActivo) {
            cancelarBusquedaInicial();
            limpiarTimerAutoActualizacion();
            actualizarTextoAutoActualizacion();
        } else if ($switchAuto.is(':checked')) {
            programarProximaAutoActualizacion();
        } else {
            actualizarTextoAutoActualizacion();
        }
        aplicarEstadoStockExistencia();
        ajustarAltoTabla();
    }

    // Abre el panel de Filtros avanzados y deja el cursor en "Periodo desde" (la leyenda del pedido tiene un "Cambiar").
    function irAlPeriodo() {
        alternarPanelAvanzados(true);
        $periodo.trigger('focus');
        if ($periodo[0] && $periodo[0].scrollIntoView) $periodo[0].scrollIntoView({ block: 'nearest' });
    }

    // Deja la barra y los filtros avanzados como estaban en una consulta guardada (foto de obtenerEstadoConsulta) y busca de nuevo.
    // Lo usa el pedido al cargar un borrador. No toca "Periodo desde": la sugerencia se recalcula con el periodo actual.
    function restaurarConsulta(c) {
        c = c || {};
        var idsSuc = (c.idsSucursales || []).map(String);
        if (idsSuc.length) {
            $chkSucursales.each(function () { this.checked = idsSuc.indexOf(this.value) >= 0; });
            if ($chkSucursales.filter(':checked').length === 0) $chkSucursales.prop('checked', true); // ninguna reconocida: todas
            $chkTodasSucursales.prop('checked', $chkSucursales.filter(':checked').length === $chkSucursales.length);
            actualizarTextoSucursales();
            actualizarFechaMinimaExistencia();
        }

        [['tipos', c.tipos], ['proveedores', c.idsProveedores], ['marcas', c.idsMarcas]].forEach(function (par) {
            var valores = (par[1] || []).map(String);
            var $ms = $('.ex-ms[data-ms="' + par[0] + '"]');
            $ms.find('.ex-ms-chk').each(function () { this.checked = valores.indexOf(this.value) >= 0; });
            actualizarResumenMs($ms);
        });

        $texto.val(c.texto || '');
        if (c.conMovimiento && !$chkMovimiento.prop('disabled')) {
            $chkMovimiento.prop('checked', true);
            if (c.movimientoMinimo) $movMinimo.val(c.movimientoMinimo);
            if (c.movimientoMedida) $movMedida.val(c.movimientoMedida);
        } else {
            $chkMovimiento.prop('checked', false);
        }
        actualizarControlesMovimiento();
        actualizarBadgeAvanzados();
        $form.trigger('submit'); // busqueda manual: el stock que se ve sale fresco
    }

    window.ExistenciaPantalla = {
        establecerPedidoActivo: establecerPedidoActivo,
        restaurarConsulta: restaurarConsulta,
        irAlPeriodo: irAlPeriodo,
        ordenar: ordenarTabla,
        // Si la tabla esta ordenada por `clave` (ej. 'imp', una columna que se acaba de ocultar) vuelve al orden por codigo.
        restablecerOrdenSi: function (clave) {
            if (orden.clave !== clave) return;
            orden = { clave: 'cod', dir: 1 };
            ordenarTabla();
            actualizarPie();
        },
        reaplicarFiltros: aplicarFiltrosVisuales,
        ajustarAlto: ajustarAltoTabla,
        // El aviso de cierre de la ventana independiente no debe saltar cuando la pantalla se recarga a proposito (ej. cambio de sucursal destino).
        permitirSalida: function () { salidaPermitida = true; },
        proponerEnsancharVentana: proponerEnsancharVentana,
        hayTabla: function () { return consultaAplicada !== null; },
        periodoDesde: function () { return $periodo.val() || ''; },
        // '' = sin fecha hasta (se cuenta hasta ahora).
        periodoHasta: function () { return hayFechaHasta() ? ($periodoHasta.val() || '') : ''; },
        diasPeriodoActual: diasDelAtajoActivo,
        idsSucursalesTildadas: obtenerIdsSucursalesTildadas,
        consultaAplicada: function () { return consultaAplicada ? JSON.parse(JSON.stringify(consultaAplicada)) : null; },
        avisar: avisar
    };

    // ---------- Arranque ----------

    iniciarPeriodo();
    actualizarControlesMovimiento();
    $('.ex-ms').each(function () { actualizarResumenMs($(this)); });
    actualizarBadgeAvanzados();
    actualizarTextoSucursales();
    refrescarVistaTabla();
    iniciarAutoActualizacion();
})(window.jQuery);
