/*
 * Reportes: filas marcadas (2026-12-21, docs/DECISIONS.md).
 * Ctrl o Alt + clic en una fila de Stock Actual / Cierre Stock / Stock Retroactivo o de Ventas por Producto la marca (o la desmarca) en
 * violeta; se pueden marcar varias. Un clic sin Ctrl ni Alt en cualquier fila, o un clic en el chip del encabezado, desmarca todas.
 * La marca es solo visual (clase "reporte-marcada" en el <tr>): no toca filtros, orden, totales ni el Excel. Como son clases de las filas,
 * siguen al producto cuando reportes.js ordena o filtra en vivo; Buscar recarga la pagina y las pierde. Los colores y el globo de ayuda
 * estan en Views/Reportes/Index.cshtml; el chip y el "?" en Views/Reportes/_MarcasControles.cshtml. Depende de jQuery.
 */
(function ($) {
    if (!$) {
        return;
    }

    $(function () {
        var SELECTOR_TABLAS = '#tablaReporteStockActual, #tablaReporteVentasProducto';
        var SELECTOR_FILAS = '#tablaReporteStockActual tr.reporte-stock-row, #tablaReporteVentasProducto tr.reporte-ventas-row';
        // Controles que hay dentro de una fila (ver mas, mostrar grafico, "¿Con que se vendio?", casillas): hacen lo suyo y no tocan las marcas.
        var SELECTOR_CONTROLES = 'input, select, textarea, button, a, label, canvas';
        // Stock abre el detalle con doble clic: el clic solo espera un instante para no desmarcar a mitad de un doble clic.
        var ESPERA_DOBLE_CLIC_MS = 300;
        var CLASE_MARCADA = 'reporte-marcada';

        if (!$(SELECTOR_TABLAS).length) {
            return;
        }

        var esperaDesmarcar = null;
        var $globo = $('#popAyudaMarcasReporte');

        function cancelarEspera() {
            if (esperaDesmarcar !== null) {
                window.clearTimeout(esperaDesmarcar);
                esperaDesmarcar = null;
            }
        }

        // Actualiza el chip de la barra de arriba (hay uno solo por pantalla): cuenta las filas marcadas de la tabla (aunque un filtro en vivo las oculte).
        function actualizarChip() {
            var cantidad = $(SELECTOR_TABLAS).find('tr.' + CLASE_MARCADA).length;
            var texto = cantidad + (cantidad === 1 ? ' marcada' : ' marcadas');
            $('#rpChipMarcas')
                .toggleClass('d-none', cantidad === 0)
                .attr('aria-label', texto + '. Clic para desmarcar todas.')
                .find('.rp-mc-texto').text(texto);
        }

        function hayMarcadas() {
            return $(SELECTOR_TABLAS).find('tr.' + CLASE_MARCADA).length > 0;
        }

        function desmarcarTodas() {
            cancelarEspera();
            $(SELECTOR_TABLAS).find('tr.' + CLASE_MARCADA).removeClass(CLASE_MARCADA);
            actualizarChip();
        }

        $(document).on('click', SELECTOR_FILAS, function (e) {
            if ($(e.target).closest(SELECTOR_CONTROLES).length) {
                return;
            }

            if (e.ctrlKey || e.altKey) {
                cancelarEspera();
                e.preventDefault();
                $(this).toggleClass(CLASE_MARCADA);
                actualizarChip();
                return;
            }

            if (!hayMarcadas()) {
                return;
            }

            // Ventas por Producto no tiene doble clic: desmarca de inmediato.
            if (!this.classList.contains('reporte-stock-row')) {
                desmarcarTodas();
                return;
            }

            // Stock: el 2.o clic de un doble clic (detail >= 2) cancela la espera y no desmarca; el doble clic abre el detalle.
            cancelarEspera();
            if (e.detail > 1) {
                return;
            }
            esperaDesmarcar = window.setTimeout(desmarcarTodas, ESPERA_DOBLE_CLIC_MS);
        });

        $(document).on('dblclick', '#tablaReporteStockActual tr.reporte-stock-row', cancelarEspera);

        // El chip (en la barra de arriba de la tabla) es un <span role="button">: se activa con clic, Enter o espacio.
        $(document).on('click', '#rpChipMarcas', desmarcarTodas);
        $(document).on('keydown', '#rpChipMarcas', function (e) {
            if (e.key === 'Enter' || e.key === ' ') {
                e.preventDefault();
                desmarcarTodas();
            }
        });

        // ---------- Globo de ayuda ----------
        // Lo abre el "?" del encabezado y se ubica debajo de el con position: fixed, encima de la tabla. Se cierra con la x, Esc, un clic
        // afuera, al redimensionar o si algo se desplaza (quedaria desubicado).
        function cerrarAyuda() {
            if (!$globo.length || $globo.prop('hidden')) {
                return;
            }
            $globo.prop('hidden', true);
            $('.rp-btn-ayuda-marcas').attr('aria-expanded', 'false');
            $(document).off('.rpAyudaMarcas');
            $(window).off('.rpAyudaMarcas');
            // El desplazamiento de la tabla no burbujea: se escucha en captura.
            document.removeEventListener('scroll', cerrarAyuda, true);
        }

        function abrirAyuda(boton) {
            $globo.prop('hidden', false);
            $(boton).attr('aria-expanded', 'true');
            var r = boton.getBoundingClientRect();
            var ancho = $globo.outerWidth();
            var izquierda = Math.max(8, Math.min(r.right - ancho, window.innerWidth - ancho - 8));
            $globo.css({ top: (r.bottom + 6) + 'px', left: izquierda + 'px' });

            // mousedown (no click): el click que lo abrio ya paso y no lo cierra.
            $(document).on('mousedown.rpAyudaMarcas', function (e) {
                if (!$(e.target).closest('#popAyudaMarcasReporte, .rp-btn-ayuda-marcas').length) {
                    cerrarAyuda();
                }
            });
            $(document).on('keydown.rpAyudaMarcas', function (e) {
                if (e.key === 'Escape') {
                    cerrarAyuda();
                }
            });
            $(window).on('resize.rpAyudaMarcas', cerrarAyuda);
            document.addEventListener('scroll', cerrarAyuda, true);
        }

        $(document).on('click', '.rp-btn-ayuda-marcas', function (e) {
            e.preventDefault();
            e.stopPropagation();
            if (!$globo.length) {
                return;
            }
            if ($globo.prop('hidden')) {
                abrirAyuda(this);
            } else {
                cerrarAyuda();
            }
        });

        // La x y "Mas en la ayuda" (que abre el panel de ayuda por ayuda.js) cierran el globo.
        $globo.on('click', '.rp-pop-marcas-cerrar, [data-ayuda-abrir]', cerrarAyuda);
    });
})(window.jQuery);
