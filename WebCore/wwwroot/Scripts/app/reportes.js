(function ($) {
    if (!$) {
        return;
    }

    function toNumber(value) {
        if (value === null || value === undefined || value === "") {
            return 0;
        }

        var text = String(value).trim();
        if (!text) {
            return 0;
        }

        text = text.replace(/[^0-9,.\-]/g, "");
        if (!text) {
            return 0;
        }

        var commaIndex = text.lastIndexOf(",");
        var dotIndex = text.lastIndexOf(".");
        if (commaIndex > -1 && dotIndex > -1) {
            if (commaIndex > dotIndex) {
                text = text.replace(/\./g, "").replace(",", ".");
            } else {
                text = text.replace(/,/g, "");
            }
        } else if (commaIndex > -1) {
            text = text.replace(/\./g, "").replace(",", ".");
        }

        var n = parseFloat(text);
        return isNaN(n) ? 0 : n;
    }

    function formatNumber(value, decimals) {
        return toNumber(value).toLocaleString("es-AR", {
            minimumFractionDigits: decimals,
            maximumFractionDigits: decimals
        });
    }

    function formatCurrency(value) {
        return toNumber(value).toLocaleString("es-AR", {
            style: "currency",
            currency: "ARS",
            minimumFractionDigits: 2,
            maximumFractionDigits: 2
        });
    }

    function nowLocalValue() {
        var now = new Date();
        var offset = now.getTimezoneOffset();
        var local = new Date(now.getTime() - (offset * 60000));
        return local.toISOString().slice(0, 16);
    }

    // Dia de hoy completo para los reportes de ventas (2026-12-07): 00:00 a 23:59. El servidor toma el 23:59 como
    // "hasta el ultimo instante de ese minuto" (RangoFechasReporte.HastaInclusivo), asi entra todo el dia.
    function todayRangeValues() {
        var hoy = nowLocalValue().slice(0, 10);
        return { desde: hoy + "T00:00", hasta: hoy + "T23:59" };
    }

    function parseLocalDate(value) {
        return value ? new Date(value) : null;
    }

    function formatDateDisplay(value) {
        var date = parseLocalDate(value);
        if (!date || isNaN(date.getTime())) {
            return "";
        }

        return date.toLocaleString("es-AR", {
            day: "2-digit",
            month: "2-digit",
            year: "numeric",
            hour: "2-digit",
            minute: "2-digit"
        });
    }

    function formatLocalDateTimeValue(date) {
        if (!date || isNaN(date.getTime())) {
            return "";
        }

        var year = date.getFullYear();
        var month = String(date.getMonth() + 1).padStart(2, "0");
        var day = String(date.getDate()).padStart(2, "0");
        var hour = String(date.getHours()).padStart(2, "0");
        var minute = String(date.getMinutes()).padStart(2, "0");
        return year + "-" + month + "-" + day + "T" + hour + ":" + minute;
    }

    function combineDateWithTime(dateValue, timeSource) {
        if (!dateValue || !timeSource) {
            return null;
        }

        var datePart = String(dateValue).slice(0, 10);
        var timePart = String(timeSource).slice(11, 16);
        if (!datePart || !timePart || timePart.length < 5) {
            return null;
        }

        return parseLocalDate(datePart + "T" + timePart);
    }

    $(function () {
        var $form = $("#formReportes");
        if (!$form.length) {
            return;
        }

        var config = window.reportesConfig || {};
        var cierres = config.cierres || [];
        var chartInstances = {};

        var $pendingCard = $("#cardAvisoPendienteReporte");
        var $tipoReporte = $("#tipoReporte");
        var $sucursal = $("#sucursalReporte");
        var $fechaDesdeDate = $("#fechaDesdeReporte");
        var $fechaHastaDate = $("#fechaHastaReporte");
        var $fechaDesdeCierre = $("#fechaDesdeCierreReporte");
        var $fechaHastaCierre = $("#fechaHastaCierreReporte");
        var $fechaHastaDateWrap = $("#fechaHastaDateWrap");
        var $btnAhora = $("#btnAhoraReporte");
        var $switchDetalles = $("#switchMostrarDetallesReporte");
        var $btnToggleBusquedaProducto = $("#btnToggleBusquedaProductoReporte");
        var $busquedaProducto = $("#busquedaProductoReporte");
        var $switchTotales = $("#switchMostrarTotalesReporte");
        // Cierre Stock: interruptor de las columnas St. inicial / Total Ingresos / Total Egresos (ocultas por defecto).
        var $switchMovCierre = $("#switchMostrarMovimientosCierre");
        var CLAVE_MOV_CIERRE = "reportes_cierre_mov_visibles";
        // Texto de estado de la barra de escritorio (#estadoBusquedaReportes): "Resultados actualizados." / aviso de filtros sin aplicar.
        var $estadoBusqueda = $("#estadoBusquedaReportes");
        var textoEstadoOk = $estadoBusqueda.text();
        var textoEstadoPendiente = "Cambiaste los filtros: tocá Buscar para actualizar.";
        var $totalesGrid = $(".reportes-totales-grid");
        var $lblTotalRegistrosCompacto = $("#lblTotalRegistrosCompacto");
        var $floatingZone = $("#reportesFloatingZone");
        var $stickyStack = $("#reportesStickyStack");
        var $stickyPlaceholder = $();
        var $tablaStock = $("#tablaReporteStockActual");
        var $rowsStock = $tablaStock.find(".reporte-stock-row");
        var stockSortState = {
            key: "",
            direction: "asc"
        };
        var $modalDetalleStock = $("#modalDetalleStockReporte");
        var $tablaVentas = $("#tablaReporteVentasProducto");
        var $rowsVentas = $tablaVentas.find(".reporte-ventas-row");
        var $tablaProyeccion = $("#tablaReporteProyeccionVentasStock");
        var $rowsProyeccion = $tablaProyeccion.find(".reporte-proyeccion-row");
        var proyeccionSortState = {
            key: "",
            index: -1,
            direction: "asc"
        };
        var $listaPeriodos = $("#listaPeriodosComparativos");
        var $agrupacionTemporal = $("#agrupacionTemporalReporte");
        // Selector de sucursales (casillas). #sucursalReporte (oculto) conserva el contrato de siempre: el id de la
        // sucursal si hay UNA sola tildada, "0" si son varias o todas. Los checkboxes son la seleccion real.
        var $chkSucursales = $(".chk-sucursal-reporte");
        var $chkTodasSucursales = $("#chkSucursalTodasReporte");
        var $lblSucursales = $("#lblSucursalesReporte");
        var $infoDesdePorSucursal = $("#infoDesdePorSucursal");
        var $infoHastaPorSucursal = $("#infoHastaPorSucursal");

        function reportType() {
            return $.trim($tipoReporte.val() || "");
        }

        function isStockReport() {
            var tipo = reportType();
            return tipo === "Stock Actual" || tipo === "Cierre Stock" || tipo === "Stock Retroactivo";
        }

        function isVentasProductoReport() {
            return reportType() === "Ventas por Producto";
        }

        function isProyeccionReport() {
            return reportType() === "Proyeccion Ventas vs Stock";
        }

        function isBalanceReport() {
            return reportType() === "Balance Economico";
        }

        // Reportes con rango libre de fechas sobre ventas (mismo grupo que EsReporteConRangoDeVentas del controller).
        function isSalesRangeReport() {
            return isVentasProductoReport() || isProyeccionReport() || isBalanceReport();
        }

        // Filtros sin aplicar: alerta amarilla (pantalla angosta) y, en escritorio (donde la alerta se oculta por CSS), el texto de
        // estado de la barra + Buscar en ambar. #btnBuscarReporte vive en el partial que se reemplaza por AJAX al cambiar el
        // tipo de reporte, por eso se busca cada vez (y refreshFiltrosSecundarios vuelve a llamar a esto tras el reemplazo).
        function showPending(show) {
            $pendingCard.toggleClass("d-none", !show);
            $("#btnBuscarReporte").toggleClass("btn-warning", !!show).toggleClass("btn-primary", !show);
            $estadoBusqueda
                .text(show ? textoEstadoPendiente : textoEstadoOk)
                .attr("title", show ? textoEstadoPendiente : "")
                .toggleClass("fc-estado-pendiente", !!show);
            // Linea de resumen de los filtros plegados (< 1200 px): mismo aviso, para que no parezca aplicado lo que no lo esta.
            $("#resumenFiltrosReporte .rfr-pendiente").toggleClass("d-none", !show);
        }

        // Ids de las sucursales tildadas (siempre al menos una, ver syncBranchSelection).
        function selectedBranchIds() {
            return $chkSucursales.filter(":checked").map(function () {
                return parseInt(this.value, 10);
            }).get();
        }

        // Stock con 2+ sucursales: cada una se calcula con SUS cierres (no hay una fecha desde/hasta unica).
        function isMultiBranchStock() {
            return isStockReport() && selectedBranchIds().length >= 2;
        }

        // Mantiene coherentes "Todas", los checkboxes, el texto del boton y el campo oculto. Siempre queda al menos
        // una sucursal tildada: si se intenta destildar la ultima, se revierte. origen: "todas" | el checkbox tocado | null.
        function syncBranchSelection(origen) {
            if (origen === "todas") {
                $chkSucursales.prop("checked", true);
            } else if (origen && !$chkSucursales.filter(":checked").length) {
                $(origen).prop("checked", true);
            }

            var ids = selectedBranchIds();
            $chkTodasSucursales.prop("checked", ids.length === $chkSucursales.length);
            $sucursal.val(ids.length === 1 ? String(ids[0]) : "0");

            var texto;
            if (ids.length === $chkSucursales.length) {
                texto = "Todas";
            } else if (ids.length === 1) {
                texto = $chkSucursales.filter(":checked").first().attr("data-nombre") || "1 sucursal";
            } else {
                texto = ids.length + " sucursales";
            }
            $lblSucursales.text(texto);
            // Tooltip con los nombres de las tildadas: el texto del boton puede quedar cortado ("N sucursales", nombres largos).
            $("#btnSucursalesReporte").attr("title", $chkSucursales.filter(":checked").map(function () {
                return $(this).attr("data-nombre");
            }).get().join(", "));
        }

        // Reportes de stock con varias sucursales: las fechas dejan de elegirse (cada sucursal usa sus cierres) y se
        // muestra un texto en su lugar. Stock Retroactivo conserva la fecha "hasta" editable; Stock Actual, "ahora".
        function applyMultiBranchDates(tipo) {
            var multi = isMultiBranchStock();
            $infoDesdePorSucursal.toggleClass("d-none", !multi);
            $infoHastaPorSucursal.toggleClass("d-none", !(multi && tipo === "Cierre Stock"));

            if (!multi) {
                return;
            }

            $fechaDesdeDate.addClass("d-none");
            $fechaDesdeCierre.addClass("d-none");

            if (tipo === "Cierre Stock") {
                $fechaHastaDateWrap.addClass("d-none");
                $fechaHastaCierre.addClass("d-none");
            }

            syncClosureNames();
        }

        // Agrupacion visual por producto (solo stock con varias sucursales): color alternado y una linea de corte
        // cuando cambia el producto. Se recalcula sobre las filas VISIBLES en el orden actual (despues de ordenar o
        // filtrar), porque ordenar por una columna numerica separa las filas de un mismo producto.
        function repaintStockGroups() {
            if (!config.usaCierresPorSucursal || !$rowsStock.length) {
                return;
            }

            var ultimoIdCorte = null;
            var alterno = true;
            $rowsStock.each(function () {
                var $row = $(this);
                $row.removeClass("grupo-stock-a grupo-stock-b corte-stock");

                if ($row.hasClass("d-none")) {
                    return;
                }

                var idCorte = $row.attr("data-idcorte");
                var productoNuevo = idCorte !== ultimoIdCorte;
                if (productoNuevo) {
                    alterno = !alterno;
                }

                $row.addClass(alterno ? "grupo-stock-b" : "grupo-stock-a");
                if (productoNuevo && ultimoIdCorte !== null) {
                    $row.addClass("corte-stock");
                }

                ultimoIdCorte = idCorte;
            });
        }

        function getFilteredClosures() {
            var sucursalId = parseInt($sucursal.val() || "0", 10);
            var list = $.grep(cierres, function (item) {
                return !sucursalId || item.idSucursal === sucursalId;
            });

            list.sort(function (a, b) {
                if (a.fechaIso === b.fechaIso) {
                    return (a.sucursal || "").localeCompare(b.sucursal || "");
                }
                return a.fechaIso < b.fechaIso ? 1 : -1;
            });

            return list;
        }

        function fillClosureSelect($select, selectedValue, addBranchName) {
            var list = getFilteredClosures();
            $select.empty();

            if (!list.length) {
                $select.append($("<option />", { value: "", text: "Sin cierres disponibles" }));
                return list;
            }

            $.each(list, function (_, item) {
                var text = item.texto;
                if (addBranchName && item.sucursal) {
                    text += " - " + item.sucursal;
                }

                $select.append($("<option />", {
                    value: item.fechaIso,
                    text: text
                }));
            });

            if (selectedValue && $select.find('option[value="' + selectedValue + '"]').length) {
                $select.val(selectedValue);
            }

            return list;
        }

        function syncClosureNames() {
            $fechaDesdeCierre.attr("name", $fechaDesdeCierre.hasClass("d-none") ? "" : "fechaDesde");
            $fechaHastaCierre.attr("name", $fechaHastaCierre.hasClass("d-none") ? "" : "fechaHasta");
            $fechaDesdeDate.attr("name", $fechaDesdeDate.hasClass("d-none") ? "" : "fechaDesde");
            $fechaHastaDate.attr("name", $fechaHastaDateWrap.hasClass("d-none") ? "" : "fechaHasta");
        }

        function applyDateMode(useClosureFrom, useClosureTo) {
            $fechaDesdeDate.toggleClass("d-none", useClosureFrom);
            $fechaDesdeCierre.toggleClass("d-none", !useClosureFrom);
            $fechaHastaDateWrap.toggleClass("d-none", useClosureTo);
            $fechaHastaCierre.toggleClass("d-none", !useClosureTo);
            syncClosureNames();
        }

        // Cierre Stock: muestra u oculta St. inicial / Total Ingresos / Total Egresos. La eleccion se recuerda en sessionStorage
        // (por pestania): Buscar recarga la pagina y sin esto el interruptor volveria a apagarse. El acceso al storage puede fallar
        // (navegacion privada, datos bloqueados): en ese caso solo se pierde el recuerdo, la pantalla funciona igual.
        function applyCierreMovMode(persistir) {
            if (!$switchMovCierre.length) {
                return;
            }

            var mostrar = $switchMovCierre.is(":checked");
            $tablaStock.toggleClass("reportes-cierre-mov-visibles", mostrar);

            if (persistir) {
                try {
                    window.sessionStorage.setItem(CLAVE_MOV_CIERRE, mostrar ? "1" : "0");
                } catch (e) {
                    console.warn("No se pudo recordar el interruptor de columnas de Cierre Stock.", e);
                }
            }

            // El ancho de la tabla cambia: se reposiciona el encabezado flotante.
            updateFloatingStack();
        }

        function restoreCierreMovMode() {
            if (!$switchMovCierre.length) {
                return;
            }

            try {
                $switchMovCierre.prop("checked", window.sessionStorage.getItem(CLAVE_MOV_CIERRE) === "1");
            } catch (e) {
                console.warn("No se pudo leer el interruptor de columnas de Cierre Stock.", e);
            }
        }

        function applyDetailsMode() {
            var showDetails = $switchDetalles.length && $switchDetalles.is(":checked");
            $(".reporte-detalle-col").toggleClass("d-none", !showDetails);
            $tablaStock.toggleClass("reportes-stock-detalles-activos", showDetails);
        }

        function applyReportMode(resetValues) {
            var tipo = reportType();
            var list = getFilteredClosures();
            var ultimo = list.length ? list[0].fechaIso : "";
            var anteultimo = list.length > 1 ? list[1].fechaIso : ultimo;
            var ahora = nowLocalValue();

            if (tipo === "Stock Actual") {
                applyDateMode(true, false);
                fillClosureSelect($fechaDesdeCierre, resetValues ? ultimo : ($fechaDesdeCierre.val() || config.fechaDesdeActual), parseInt($sucursal.val() || "0", 10) === 0);
                if (resetValues || !$fechaHastaDate.val()) {
                    $fechaHastaDate.val(ahora);
                }
                // Stock Actual siempre reporta "a este momento" -- fecha hasta queda de solo
                // lectura y se vuelve a forzar a la hora exacta en cada click de Buscar (ver
                // handler de submit), para que el usuario no pueda dejarla desactualizada sin querer.
                $fechaHastaDate.prop("readonly", true);
                $btnAhora.prop("disabled", true);
            } else if (tipo === "Cierre Stock") {
                applyDateMode(true, true);
                fillClosureSelect($fechaDesdeCierre, resetValues ? anteultimo : ($fechaDesdeCierre.val() || config.fechaDesdeActual), parseInt($sucursal.val() || "0", 10) === 0);
                fillClosureSelect($fechaHastaCierre, resetValues ? ultimo : ($fechaHastaCierre.val() || config.fechaHastaActual), parseInt($sucursal.val() || "0", 10) === 0);
                $fechaHastaDate.prop("readonly", false);
                $btnAhora.prop("disabled", false);
            } else if (tipo === "Stock Retroactivo") {
                applyDateMode(true, false);
                fillClosureSelect($fechaDesdeCierre, resetValues ? ultimo : ($fechaDesdeCierre.val() || config.fechaDesdeActual), parseInt($sucursal.val() || "0", 10) === 0);
                if (resetValues || !$fechaHastaDate.val()) {
                    $fechaHastaDate.val(ahora);
                }
                $fechaHastaDate.prop("readonly", false);
                $btnAhora.prop("disabled", false);
            } else {
                applyDateMode(false, false);
                $fechaHastaDate.prop("readonly", false);
                $btnAhora.prop("disabled", false);
            }

            applyMultiBranchDates(tipo);
        }

        function getMainDurationMs() {
            var desde = parseLocalDate($fechaDesdeDate.hasClass("d-none") ? $fechaDesdeCierre.val() : $fechaDesdeDate.val());
            var hasta = parseLocalDate($fechaHastaDateWrap.hasClass("d-none") ? $fechaHastaCierre.val() : $fechaHastaDate.val());
            if (!desde || !hasta || isNaN(desde.getTime()) || isNaN(hasta.getTime())) {
                return 0;
            }

            return Math.max(hasta.getTime() - desde.getTime(), 0);
        }

        function recalculatePeriodRow($row) {
            var duration = getMainDurationMs();
            var principalStartValue = $fechaDesdeDate.hasClass("d-none") ? $fechaDesdeCierre.val() : $fechaDesdeDate.val();
            var $fecha = $row.find(".periodo-comparativo-fecha");
            var $desde = $row.find(".periodo-comparativo-desde");
            var $hora = $row.find(".periodo-comparativo-hora");
            var $hasta = $row.find(".periodo-comparativo-hasta");
            var start = combineDateWithTime($fecha.val(), principalStartValue);

            if (!start || isNaN(start.getTime())) {
                $desde.val("");
                $hora.text("");
                $hasta.val("");
                return;
            }

            $desde.val(formatLocalDateTimeValue(start));
            $hora.text(formatLocalDateTimeValue(start).slice(11, 16));
            var end = new Date(start.getTime() + duration);
            $hasta.val(formatDateDisplay(formatLocalDateTimeValue(end)));
        }

        function recalculateAllPeriodRows() {
            $listaPeriodos.find(".reportes-periodo-comparativo").each(function () {
                recalculatePeriodRow($(this));
            });
        }

        function addPeriodRow(defaultFrom) {
            if (!$listaPeriodos.length) {
                return;
            }

            var defaultDate = defaultFrom ? String(defaultFrom).slice(0, 10) : "";
            var defaultDateTime = defaultFrom ? String(defaultFrom).slice(0, 16) : "";

            var html = [
                '<div class="reportes-periodo-comparativo card border-0 bg-light mb-2">',
                '  <div class="card-body py-2 px-3">',
                '    <div class="reportes-periodo-grid">',
                '      <div>',
                '        <label class="stock-filtro-label mb-1">Fecha comparativa</label>',
                '        <div class="input-group input-group-sm reportes-periodo-fecha-group">',
                '          <input type="date" class="form-control filtro-principal periodo-comparativo-fecha" value="' + defaultDate + '" />',
                '          <div class="input-group-append">',
                '            <span class="input-group-text periodo-comparativo-hora"></span>',
                '          </div>',
                '        </div>',
                '        <input type="hidden" name="periodoComparativoDesde" class="periodo-comparativo-desde" value="' + defaultDateTime + '" />',
                '      </div>',
                '      <div>',
                '        <label class="stock-filtro-label mb-1">Rango calculado</label>',
                '        <input type="text" class="form-control form-control-sm periodo-comparativo-hasta" readonly="readonly" />',
                '      </div>',
                '      <div class="reportes-periodo-accion">',
                '        <button type="button" class="btn btn-outline-danger btn-sm btn-quitar-periodo"><i class="fas fa-times"></i></button>',
                '      </div>',
                '    </div>',
                '  </div>',
                '</div>'
            ].join("");

            var $row = $(html);
            $listaPeriodos.append($row);
            recalculatePeriodRow($row);
        }

        function initializePeriodsFromConfig() {
            if (!$listaPeriodos.length || $listaPeriodos.children().length) {
                recalculateAllPeriodRows();
                return;
            }

            $.each(config.periodosComparativos || [], function (_, item) {
                addPeriodRow(item.fechaDesde);
            });
        }

        function getLastComparativeStart() {
            if (!$listaPeriodos.length) {
                return null;
            }

            var $lastRow = $listaPeriodos.find(".reportes-periodo-comparativo").last();
            if (!$lastRow.length) {
                return null;
            }

            var value = $lastRow.find(".periodo-comparativo-desde").val();
            var date = parseLocalDate(value);
            return date && !isNaN(date.getTime()) ? date : null;
        }

        function ensureStickyPlaceholder() {
            if (!$stickyStack.length) {
                return;
            }

            $stickyPlaceholder = $("#reportesStickyPlaceholder");
            if ($stickyPlaceholder.length) {
                return;
            }

            $stickyPlaceholder = $('<div id="reportesStickyPlaceholder" style="display:none;"></div>');
            $stickyStack.after($stickyPlaceholder);
        }

        function resetFloatingStack() {
            if (!$stickyStack.length) {
                return;
            }

            $stickyStack
                .removeClass("is-floating is-docked")
                .css({
                    position: "",
                    top: "",
                    left: "",
                    width: ""
                });

            if ($stickyPlaceholder.length) {
                $stickyPlaceholder.hide().height(0);
            }
        }

        function updateFloatingStack() {
            if (!$floatingZone.length || !$stickyStack.length) {
                return;
            }

            var $host = $floatingZone.find(".sync-scroll-host").first();
            if (!$host.length || !$host.is(":visible")) {
                resetFloatingStack();
                return;
            }

            ensureStickyPlaceholder();

            var zoneOffset = $floatingZone.offset();
            if (!zoneOffset) {
                resetFloatingStack();
                return;
            }

            var topOffset = 0;
            var scrollTop = $(window).scrollTop() || 0;
            var zoneTop = zoneOffset.top;
            var zoneHeight = $floatingZone.outerHeight() || 0;
            var zoneBottom = zoneTop + zoneHeight;
            var stackHeight = $stickyStack.outerHeight() || 0;
            var referenceOffset = $stickyPlaceholder.length && $stickyPlaceholder.is(":visible")
                ? $stickyPlaceholder.offset()
                : zoneOffset;
            var referenceWidth = $stickyPlaceholder.length && $stickyPlaceholder.is(":visible")
                ? ($stickyPlaceholder.outerWidth() || $floatingZone.outerWidth() || 0)
                : ($floatingZone.outerWidth() || 0);

            if (!zoneHeight || !stackHeight) {
                resetFloatingStack();
                return;
            }

            if (scrollTop + topOffset <= zoneTop) {
                resetFloatingStack();
                return;
            }

            $stickyPlaceholder.show().height(stackHeight);

            if (scrollTop + topOffset + stackHeight >= zoneBottom) {
                $stickyStack
                    .removeClass("is-floating")
                    .addClass("is-docked")
                    .css({
                        position: "absolute",
                        top: Math.max(zoneHeight - stackHeight, 0) + "px",
                        left: "0",
                        width: "100%"
                    });
                return;
            }

            $stickyStack
                .removeClass("is-docked")
                .addClass("is-floating")
                .css({
                    position: "fixed",
                    top: topOffset + "px",
                    left: referenceOffset.left + "px",
                    width: referenceWidth + "px"
                });
        }

        function updateVisibleTotalsStock() {
            if (!$rowsStock.length) {
                return;
            }

            var totalKg = 0;
            var totalFalto = 0;
            var totalVendidoDeMas = 0;
            var totalIngresos = 0;
            var totalEgresos = 0;
            var productos = {};
            var registros = 0;

            $rowsStock.each(function () {
                var $row = $(this);
                if ($row.hasClass("d-none")) {
                    return;
                }

                registros += 1;
                productos[$row.attr("data-idcorte")] = true;
                var stockActualFila = toNumber($row.attr("data-stockactual"));
                totalKg += stockActualFila;
                // Cierre Stock: el Faltante va con signo, asi que se separa en "falto" (positivo) y "vendido de mas"
                // (negativo) en lugar de netearlos. Mismo redondeo a 3 decimales que usa el servidor y la tabla.
                var faltanteFila = Math.round(stockActualFila * 1000) / 1000;
                if (faltanteFila > 0) {
                    totalFalto += faltanteFila;
                } else if (faltanteFila < 0) {
                    totalVendidoDeMas -= faltanteFila;
                }
                totalIngresos += toNumber($row.attr("data-totalingresos"));
                totalEgresos += toNumber($row.attr("data-totalegresos"));
            });

            // Cada tarjeta existe solo en su tipo de reporte (Cierre Stock vs el resto); jQuery ignora la que falta.
            $("#totalKgReporte").text(formatNumber(totalKg, 3));
            $("#totalFaltoReporte").text(formatNumber(totalFalto, 3));
            $("#totalVendidoDeMasReporte").text(formatNumber(totalVendidoDeMas, 3));
            $("#totalIngresosReporte").text(formatNumber(totalIngresos, 3));
            $("#totalEgresosReporte").text(formatNumber(totalEgresos, 3));
            $("#cantidadProductosReporte").text(Object.keys(productos).length);
            $("#cantidadRegistrosReporte").text(registros);
            $("#lblTotalRegistrosCompacto").text(registros + " registros visibles");
            $("#filaSinResultadosReporte").toggleClass("d-none", registros !== 0);
        }

        // Desempate del orden de stock: producto y, con varias sucursales, sucursal (data-sucursal solo existe en ese
        // modo; sin el atributo ambos valen "" y el resultado es el de siempre).
        function compareProductoSucursal($a, $b) {
            var porProducto = (($a.attr("data-producto") || "").toUpperCase())
                .localeCompare(($b.attr("data-producto") || "").toUpperCase());
            if (porProducto !== 0) {
                return porProducto;
            }

            return (($a.attr("data-sucursal") || "").toUpperCase())
                .localeCompare(($b.attr("data-sucursal") || "").toUpperCase());
        }

        function sortStockRows(sortKey, sortType) {
            if (!$tablaStock.length || !$rowsStock.length || !sortKey) {
                return;
            }

            if (stockSortState.key === sortKey) {
                stockSortState.direction = stockSortState.direction === "asc" ? "desc" : "asc";
            } else {
                stockSortState.key = sortKey;
                stockSortState.direction = "asc";
            }

            var direction = stockSortState.direction === "asc" ? 1 : -1;
            var rows = $rowsStock.get().sort(function (a, b) {
                var $a = $(a);
                var $b = $(b);
                var valueA = $a.attr("data-" + sortKey);
                var valueB = $b.attr("data-" + sortKey);

                if (sortType === "number") {
                    valueA = toNumber(valueA);
                    valueB = toNumber(valueB);

                    if (valueA === valueB) {
                        return compareProductoSucursal($a, $b) * direction;
                    }

                    return (valueA - valueB) * direction;
                }

                valueA = (valueA || "").toString().toUpperCase();
                valueB = (valueB || "").toString().toUpperCase();

                var compare = valueA.localeCompare(valueB);
                if (compare === 0) {
                    compare = compareProductoSucursal($a, $b);
                }

                return compare * direction;
            });

            var $tbody = $tablaStock.find("tbody");
            var $emptyRow = $("#filaSinResultadosReporte");
            var fragment = document.createDocumentFragment();

            $.each(rows, function (_, row) {
                fragment.appendChild(row);
            });

            if ($emptyRow.length) {
                $emptyRow.before(fragment);
            } else {
                $tbody.append(fragment);
            }

            $rowsStock = $tablaStock.find(".reporte-stock-row");
            $tablaStock.find(".reporte-sortable-col")
                .removeClass("is-sort-asc is-sort-desc")
                .attr("aria-sort", "none");
            $tablaStock.find('.reporte-sortable-col[data-sort-key="' + sortKey + '"]')
                .addClass(direction === 1 ? "is-sort-asc" : "is-sort-desc")
                .attr("aria-sort", direction === 1 ? "ascending" : "descending");

            applyLiveFilters();

            if (window.TableScrollSync && window.TableScrollSync.refresh) {
                window.TableScrollSync.refresh(document);
            }
        }

        function updateVisibleTotalsVentas() {
            if (!$rowsVentas.length) {
                return;
            }

            var totalKg = 0;
            var totalImporte = 0;
            var registros = 0;

            $rowsVentas.each(function () {
                var $row = $(this);
                if ($row.hasClass("d-none")) {
                    return;
                }

                registros += 1;
                var $cells = $row.children("td");
                if ($cells.length >= 3) {
                    for (var i = 1; i < $cells.length; i += 2) {
                        totalKg += toNumber($cells.eq(i).text());
                        if (i + 1 < $cells.length) {
                            totalImporte += toNumber($cells.eq(i + 1).text());
                        }
                    }
                }
            });

            $("#totalKgReporte").text(formatNumber(totalKg, 3));
            $("#totalIngresosReporte").text(totalImporte.toLocaleString("es-AR", {
                style: "currency",
                currency: "ARS",
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            }));
            $("#cantidadProductosReporte").text(registros);
            $("#cantidadRegistrosReporte").text(registros);
            $("#lblTotalRegistrosCompacto").text(registros + " registros visibles");
            $("#filaSinResultadosVentasReporte").toggleClass("d-none", registros !== 0);
        }

        function updateVisibleTotalsProyeccion() {
            if (!$rowsProyeccion.length) {
                return;
            }

            var totalStock = 0;
            var totalVentas = 0;
            var totalDiferencia = 0;
            var registros = 0;

            $rowsProyeccion.each(function () {
                var $row = $(this);
                if ($row.hasClass("d-none")) {
                    return;
                }

                registros += 1;
                totalStock += toNumber($row.attr("data-stockactual"));
                totalVentas += toNumber($row.attr("data-totalventas"));
                totalDiferencia += toNumber($row.attr("data-totaldiferencia"));
            });

            $("#totalKgReporte").text(formatNumber(totalStock, 3));
            $("#totalIngresosReporte").text(formatNumber(totalVentas, 3));
            $("#totalEgresosReporte").text(formatNumber(totalDiferencia, 3));
            $("#cantidadProductosReporte").text(registros);
            $("#cantidadRegistrosReporte").text(registros);
            $("#lblTotalRegistrosCompacto").text(registros + " registros visibles");
            $("#filaSinResultadosProyeccionReporte").toggleClass("d-none", registros !== 0);
        }

        function sortProyeccionRows(sortKey, sortType, sortIndex) {
            if (!$tablaProyeccion.length || !$rowsProyeccion.length || !sortKey) {
                return;
            }

            var normalizedIndex = parseInt(sortIndex, 10);
            if (isNaN(normalizedIndex)) {
                normalizedIndex = -1;
            }

            if (proyeccionSortState.key === sortKey && proyeccionSortState.index === normalizedIndex) {
                proyeccionSortState.direction = proyeccionSortState.direction === "asc" ? "desc" : "asc";
            } else {
                proyeccionSortState.key = sortKey;
                proyeccionSortState.index = normalizedIndex;
                proyeccionSortState.direction = "asc";
            }

            var direction = proyeccionSortState.direction === "asc" ? 1 : -1;
            var rows = $rowsProyeccion.get().sort(function (a, b) {
                var $a = $(a);
                var $b = $(b);
                var valueA;
                var valueB;

                if (sortKey === "producto") {
                    valueA = ($a.attr("data-producto") || "").toString().toUpperCase();
                    valueB = ($b.attr("data-producto") || "").toString().toUpperCase();
                    return valueA.localeCompare(valueB) * direction;
                }

                valueA = toNumber($a.children("td").eq(normalizedIndex).text());
                valueB = toNumber($b.children("td").eq(normalizedIndex).text());

                if (valueA === valueB) {
                    return (($a.attr("data-producto") || "").toUpperCase())
                        .localeCompare(($b.attr("data-producto") || "").toUpperCase()) * direction;
                }

                return (valueA - valueB) * direction;
            });

            var $tbody = $tablaProyeccion.find("tbody");
            var $emptyRow = $("#filaSinResultadosProyeccionReporte");
            var fragment = document.createDocumentFragment();

            $.each(rows, function (_, row) {
                fragment.appendChild(row);
            });

            if ($emptyRow.length) {
                $emptyRow.before(fragment);
            } else {
                $tbody.append(fragment);
            }

            $rowsProyeccion = $tablaProyeccion.find(".reporte-proyeccion-row");
            $tablaProyeccion.find('.reporte-sortable-col[data-sort-scope="proyeccion"]')
                .removeClass("is-sort-asc is-sort-desc")
                .attr("aria-sort", "none");

            var selector = sortKey === "producto"
                ? '.reporte-sortable-col[data-sort-scope="proyeccion"][data-sort-key="producto"]'
                : '.reporte-sortable-col[data-sort-scope="proyeccion"][data-sort-key="cell"][data-sort-index="' + normalizedIndex + '"]';

            $tablaProyeccion.find(selector)
                .addClass(direction === 1 ? "is-sort-asc" : "is-sort-desc")
                .attr("aria-sort", direction === 1 ? "ascending" : "descending");

            applyLiveFilters();

            if (window.TableScrollSync && window.TableScrollSync.refresh) {
                window.TableScrollSync.refresh(document);
            }
        }

        // Franjas alternadas (2026-11-25, docs/DECISIONS.md (e)): una de cada dos filas VISIBLES lleva "fila-franja" (el CSS le da el
        // fondo suave). Se calcula por JS y no con :nth-child porque las filas filtradas (d-none) siguen contando en :nth-child y
        // romperian la alternancia; se rehace despues de filtrar y de ordenar. Stock con varias sucursales NO lleva franjas por fila:
        // ya agrupa por producto con color alternado (repaintStockGroups).
        function repaintStripes($rows) {
            var impar = false;
            $rows.each(function () {
                var $row = $(this);
                $row.removeClass("fila-franja");

                if ($row.hasClass("d-none")) {
                    return;
                }

                impar = !impar;
                $row.toggleClass("fila-franja", !impar);
            });
        }

        function applyLiveFilters() {
            var text = ($.trim($("#busquedaProductoReporte").val() || "")).toUpperCase();
            var tipo = ($.trim($("#tipoProductoReporte").val() || "")).toUpperCase();
            var marcaId = $("#marcaReporte").val() || "0";
            var estado = ($.trim($("#estadoStockReporte").val() || "Todos")).toUpperCase();

            if ($rowsStock.length) {
                $rowsStock.each(function () {
                    var $row = $(this);
                    var search = ($row.attr("data-search") || "").toUpperCase();
                    var rowTipo = ($row.attr("data-tipo") || "").toUpperCase();
                    var rowMarca = $row.attr("data-marcaid") || "0";
                    var rowEstado = ($row.attr("data-estado") || "").toUpperCase();

                    var visible = (!text || search.indexOf(text) >= 0) &&
                        (!tipo || rowTipo === tipo) &&
                        (marcaId === "0" || rowMarca === marcaId) &&
                        (!estado || estado === "TODOS" || rowEstado === estado);

                    $row.toggleClass("d-none", !visible);
                });

                updateVisibleTotalsStock();
                repaintStockGroups();
                if (!config.usaCierresPorSucursal) {
                    repaintStripes($rowsStock);
                }
            }

            if ($rowsVentas.length) {
                $rowsVentas.each(function () {
                    var $row = $(this);
                    var search = ($row.attr("data-search") || "").toUpperCase();
                    var rowTipo = ($row.attr("data-tipo") || "").toUpperCase();
                    var rowMarca = $row.attr("data-marcaid") || "0";

                    var visible = (!text || search.indexOf(text) >= 0) &&
                        (!tipo || rowTipo === tipo) &&
                        (marcaId === "0" || rowMarca === marcaId);

                    $row.toggleClass("d-none", !visible);
                    $row.next(".reporte-ventas-grafico-row").toggleClass("d-none", true);
                });

                updateVisibleTotalsVentas();
                repaintStripes($rowsVentas);
            }

            if ($rowsProyeccion.length) {
                $rowsProyeccion.each(function () {
                    var $row = $(this);
                    var search = ($row.attr("data-search") || "").toUpperCase();
                    var rowTipo = ($row.attr("data-tipo") || "").toUpperCase();
                    var rowMarca = $row.attr("data-marcaid") || "0";

                    var visible = (!text || search.indexOf(text) >= 0) &&
                        (!tipo || rowTipo === tipo) &&
                        (marcaId === "0" || rowMarca === marcaId);

                    $row.toggleClass("d-none", !visible);
                });

                updateVisibleTotalsProyeccion();
                repaintStripes($rowsProyeccion);
            }
        }

        function serializeComparativePeriodsForGraph() {
            var result = [];
            $listaPeriodos.find(".periodo-comparativo-desde").each(function () {
                var value = $(this).val();
                if (value) {
                    result.push(value);
                }
            });
            return result;
        }

        var filtrosSecundariosSeq = 0;

        // $listaPeriodos apunta a un nodo del DOM que refreshFiltrosSecundarios()
        // reemplaza -- hay que volver a buscarlo despues de cada swap, si no
        // addPeriodRow/recalculateAllPeriodRows quedan operando sobre el nodo viejo.
        function refreshDynamicFilterRefs() {
            $listaPeriodos = $("#listaPeriodosComparativos");
        }

        function restorePeriodRows(values) {
            if (!$listaPeriodos.length || !values || !values.length) {
                return;
            }

            $.each(values, function (_, v) {
                addPeriodRow(v);
            });
        }

        // Refresca por AJAX el panel de filtros secundarios (Producto/TipoProducto/Marca/
        // EstadoStock/AgrupacionTemporal + switch Balance + Periodos comparativos) cuando
        // cambia el tipo de reporte, sin esperar a que el usuario apriete "Buscar". Pega a
        // ReportesController.FiltrosSecundarios, que reusa el mismo camino barato que Index
        // usa cuando buscar=false (sin correr las queries pesadas del reporte).
        function refreshFiltrosSecundarios() {
            var $wrap = $("#reportesFiltrosSecundariosWrap");
            if (!$wrap.length || !config.filtrosSecundariosUrl) {
                return;
            }

            var seq = ++filtrosSecundariosSeq;
            var periodosCapturados = serializeComparativePeriodsForGraph();

            $wrap.addClass("is-loading-filtros");

            $.ajax({
                url: config.filtrosSecundariosUrl,
                type: "GET",
                dataType: "html",
                silentLoading: true,
                traditional: true,
                data: {
                    tipoReporte: reportType(),
                    fechaDesde: $fechaDesdeDate.hasClass("d-none") ? $fechaDesdeCierre.val() : $fechaDesdeDate.val(),
                    fechaHasta: $fechaHastaDateWrap.hasClass("d-none") ? $fechaHastaCierre.val() : $fechaHastaDate.val(),
                    idSucursal: $sucursal.val() || "0",
                    idsSucursales: selectedBranchIds(),
                    busquedaProducto: $("#busquedaProductoReporte").val() || "",
                    tipoProducto: $("#tipoProductoReporte").val() || "",
                    marcaId: $("#marcaReporte").val() || "0",
                    agrupacionTemporal: $("#agrupacionTemporalReporte").val() || "hora",
                    estadoStock: $("#estadoStockReporte").val() || "Todos",
                    incluirVentasCuentaCorrienteBalance: $("#incluirVentasCuentaCorrienteBalance").is(":checked")
                }
            }).done(function (html) {
                if (seq !== filtrosSecundariosSeq) {
                    return;
                }

                $wrap.html(html);
                // El Buscar nuevo viene en azul: si habia filtros sin aplicar, vuelve a ambar.
                showPending(!$pendingCard.hasClass("d-none"));
                // El partial nuevo trae su propio boton "Ocultar filtros" (sin la clase que lo muestra).
                syncBotonPlegarFiltros();
                refreshDynamicFilterRefs();
                restorePeriodRows(periodosCapturados);
                recalculateAllPeriodRows();
                applyLiveFilters();
            }).fail(function () {
                if (seq !== filtrosSecundariosSeq) {
                    return;
                }

                console.error("No se pudo actualizar el panel de filtros de Reportes.");
            }).always(function () {
                if (seq === filtrosSecundariosSeq) {
                    $wrap.removeClass("is-loading-filtros");
                }
            });
        }

        function formatSignedNumber(value, decimals, suffix) {
            if (value === null || value === undefined || value === "") {
                return "-";
            }

            var n = toNumber(value);
            var sign = n > 0 ? "+" : "";
            return sign + formatNumber(n, decimals) + (suffix || "");
        }

        function openStockDetailModal($row) {
            if (!$modalDetalleStock.length || !$row || !$row.length) {
                return;
            }

            $("#modalDetalleStockReporteProducto").text($row.attr("data-producto") || "-");
            $("#modalDetalleStockReporteCodigo").text("Codigo: " + ($row.attr("data-codigo") || "-"));
            // Faltante firmado y con el mismo codigo de colores de la tabla. Solo en Cierre Stock: en Stock Actual /
            // Retroactivo el mismo dato es el stock disponible y un valor positivo NO significa que falto mercaderia.
            var esCierreStock = $tablaStock.find("thead .reporte-col-faltante").length > 0;
            var faltante = Math.round(toNumber($row.attr("data-stockactual")) * 1000) / 1000;
            var $faltanteKpi = $("#modalDetalleStockReporteFaltanteKpi");
            $faltanteKpi.removeClass("reporte-faltante-pos reporte-faltante-neg reporte-faltante-cero");
            $("#modalDetalleStockReporteStockCierreKpi").toggleClass("reporte-col-stockcierre", esCierreStock);
            if (esCierreStock) {
                $("#modalDetalleStockReporteStockActual").text(formatSignedNumber(faltante, 3));
                $faltanteKpi.addClass(faltante > 0 ? "reporte-faltante-pos" : faltante < 0 ? "reporte-faltante-neg" : "reporte-faltante-cero");
                $("#modalDetalleStockReporteFaltanteEtiqueta")
                    .text(faltante > 0 ? "Faltó mercadería" : faltante < 0 ? "Vendido de más" : "Coincide con el cierre");
            } else {
                $("#modalDetalleStockReporteStockActual").text(formatNumber(faltante, 3));
                $("#modalDetalleStockReporteFaltanteEtiqueta").text("");
            }
            $("#modalDetalleStockReportePuntoStock").text(formatNumber($row.attr("data-puntostock"), 3));
            $("#modalDetalleStockReporteEstado").text($row.children("td").last().text() || "-");
            $("#modalDetalleStockReporteStockInicial").text(formatNumber($row.attr("data-stockinicial"), 3));
            $("#modalDetalleStockReporteCompras").text(formatNumber($row.attr("data-compras"), 3));
            $("#modalDetalleStockReporteIngresoElaborado").text(formatNumber($row.attr("data-ingresoelaborado"), 3));
            $("#modalDetalleStockReporteIngresoStock").text(formatNumber($row.attr("data-ingresostock"), 3));
            $("#modalDetalleStockReporteIngresoMovimiento").text(formatNumber($row.attr("data-ingresomovimiento"), 3));
            $("#modalDetalleStockReporteAjusteStock").text(formatNumber($row.attr("data-ajustestock"), 3));
            $("#modalDetalleStockReporteTotalIngresos").text(formatNumber($row.attr("data-totalingresos"), 3));
            $("#modalDetalleStockReporteEgresoStock").text(formatNumber($row.attr("data-egresostock"), 3));
            $("#modalDetalleStockReporteEgresoMovimiento").text(formatNumber($row.attr("data-egresomovimiento"), 3));
            $("#modalDetalleStockReporteEgresoElaborado").text(formatNumber($row.attr("data-egresoelaborado"), 3));
            $("#modalDetalleStockReporteVentas").text(formatNumber($row.attr("data-ventas"), 3));
            $("#modalDetalleStockReporteTotalEgresos").text(formatNumber($row.attr("data-totalegresos"), 3));
            $("#modalDetalleStockReporteStockCierre").text(formatNumber($row.attr("data-stockcierre"), 3));

            $modalDetalleStock.modal("show");
        }

        function applyVentasMetricToChart(idCorte, metric) {
            var state = chartInstances[idCorte];
            if (!state || !state.lineChart || !state.response) {
                return;
            }

            var isImporte = metric === "importe";
            state.metric = isImporte ? "importe" : "kg";

            state.lineChart.data.datasets = $.map(state.response.series || [], function (serie) {
                return {
                    label: serie.titulo,
                    borderColor: serie.color,
                    backgroundColor: serie.color,
                    fill: false,
                    lineTension: 0,
                    data: $.map(serie.puntos || [], function (punto) {
                        return isImporte ? punto.importe : punto.kg;
                    }),
                    metaPuntos: serie.puntos || []
                };
            });

            state.lineChart.options.tooltips.callbacks.label = function (tooltipItem, data) {
                var dataset = (data.datasets || [])[tooltipItem.datasetIndex] || {};
                if (isImporte) {
                    return (dataset.label || "Periodo") + ": " + formatCurrency(tooltipItem.yLabel);
                }

                return (dataset.label || "Periodo") + ": " + formatNumber(tooltipItem.yLabel, 3) + " kg";
            };

            state.lineChart.options.scales.yAxes[0].ticks.callback = function (value) {
                return isImporte ? formatCurrency(value) : formatNumber(value, 3);
            };

            state.lineChart.update();
        }

        function renderVentasSummary(idCorte, response) {
            var $target = $("#resumenVentasProducto_" + idCorte);
            if (!$target.length || !response || !response.series) {
                return;
            }

            var promedioLabel = response.promedioLabel || "Promedio";
            var html = $.map(response.series, function (serie) {
                var mejor = serie.mejor || {};
                return [
                    '<div class="reporte-ventas-resumen-card' + (serie.esPrincipal ? ' is-principal' : '') + '">',
                    '  <div class="reporte-ventas-resumen-title" style="color:' + serie.color + ';">' + serie.titulo + '<small>' + (serie.rangoCorto || '') + '</small></div>',
                    '  <div class="reporte-ventas-resumen-line"><span>Total vendido</span><strong>' + formatNumber(serie.totalKg, 3) + ' kg</strong></div>',
                    '  <div class="reporte-ventas-resumen-line"><span>' + promedioLabel + '</span><strong>' + formatNumber(serie.promedioKg, 3) + ' kg</strong></div>',
                    '  <div class="reporte-ventas-resumen-line"><span>Mejor tramo</span><strong>' + (mejor.etiquetaRelativa || '-') + '</strong></div>',
                    '  <div class="small text-muted mb-2">' + (mejor.fechaReal || '-') + ' · ' + (mejor.kg !== undefined ? formatNumber(mejor.kg, 3) + ' kg' : '-') + '</div>',
                    '  <div class="reporte-ventas-resumen-line"><span>Diferencia vs principal</span><strong>' + formatSignedNumber(serie.diferenciaKg, 3, ' kg') + '</strong></div>',
                    '  <div class="reporte-ventas-resumen-line"><span>Diferencia %</span><strong>' + (serie.diferenciaPorcentual === null || serie.diferenciaPorcentual === undefined ? '-' : formatSignedNumber(serie.diferenciaPorcentual, 2, '%')) + '</strong></div>',
                    '</div>'
                ].join("");
            }).join("");

            $target.html(html);
        }

        function renderBalanceCharts() {
            if (!isBalanceReport() || typeof Chart === "undefined") {
                return;
            }

            var data = config.balanceCharts || {};
            var periodos = data.periodos || [];
            var gastos = data.gastos || [];
            if (!periodos.length) {
                return;
            }

            var labels = $.map(periodos, function (item) {
                return item.titulo;
            });

            function moneyTooltip(value) {
                return formatCurrency(value);
            }

            function kilosTooltip(value) {
                return formatNumber(value, 2) + " kg";
            }

            function cantidadTooltip(value) {
                return formatNumber(value, 0);
            }

            function renderBalanceLineChart(canvasId, datasetLabel, color, backgroundColor, valueKey, tooltipPrefix, valueFormatter) {
                var canvas = document.getElementById(canvasId);
                if (!canvas) {
                    return;
                }

                new Chart(canvas.getContext("2d"), {
                    type: "line",
                    data: {
                        labels: labels,
                        datasets: [{
                            label: datasetLabel,
                            borderColor: color,
                            backgroundColor: backgroundColor,
                            fill: true,
                            lineTension: 0,
                            data: $.map(periodos, function (x) { return x[valueKey]; })
                        }]
                    },
                    options: {
                        responsive: true,
                        maintainAspectRatio: false,
                        tooltips: {
                            callbacks: {
                                label: function (tooltipItem) {
                                    return tooltipPrefix + ": " + valueFormatter(tooltipItem.yLabel);
                                },
                                afterTitle: function (items) {
                                    var idx = items && items.length ? items[0].index : -1;
                                    return idx >= 0 && periodos[idx] ? periodos[idx].rango : "";
                                }
                            }
                        },
                        scales: {
                            yAxes: [{
                                ticks: {
                                    callback: function (value) { return valueFormatter(value); }
                                }
                            }]
                        }
                    }
                });
            }

            var canvasEconomico = document.getElementById("graficoBalanceEconomico");
            if (canvasEconomico) {
                new Chart(canvasEconomico.getContext("2d"), {
                    type: "bar",
                    data: {
                        labels: labels,
                        datasets: [
                            { label: "Ventas", backgroundColor: "#2563eb", data: $.map(periodos, function (x) { return x.ventas; }) },
                            { label: "Compras", backgroundColor: "#dc2626", data: $.map(periodos, function (x) { return x.compras; }) },
                            { label: "Gastos", backgroundColor: "#f59e0b", data: $.map(periodos, function (x) { return x.gastos; }) },
                            { label: "Balance", backgroundColor: "#16a34a", data: $.map(periodos, function (x) { return x.balance; }) }
                        ]
                    },
                    options: {
                        responsive: true,
                        maintainAspectRatio: false,
                        tooltips: {
                            callbacks: {
                                label: function (tooltipItem, chartData) {
                                    var ds = chartData.datasets[tooltipItem.datasetIndex] || {};
                                    return (ds.label || "") + ": " + moneyTooltip(tooltipItem.yLabel);
                                },
                                afterTitle: function (items) {
                                    var idx = items && items.length ? items[0].index : -1;
                                    return idx >= 0 && periodos[idx] ? periodos[idx].rango : "";
                                }
                            }
                        },
                        scales: {
                            yAxes: [{
                                ticks: {
                                    callback: function (value) { return moneyTooltip(value); }
                                }
                            }]
                        }
                    }
                });
            }

            renderBalanceLineChart("graficoBalanceLinea", "Balance economico", "#16a34a", "rgba(22,163,74,0.12)", "balance", "Balance", moneyTooltip);
            renderBalanceLineChart("graficoBalanceKilos", "Cantidades vendidas", "#2563eb", "rgba(37,99,235,0.12)", "kilosVendidos", "Kilos", kilosTooltip);
            renderBalanceLineChart("graficoBalanceCantidadVentas", "Cantidad Tickets", "#7c3aed", "rgba(124,58,237,0.12)", "cantidadVentas", "Tickets", cantidadTooltip);
            renderBalanceLineChart("graficoBalanceKilosPesables", "Cantidades vendidas de productos pesables", "#0f766e", "rgba(15,118,110,0.12)", "kilosVendidosPesables", "Kilos", kilosTooltip);

            var canvasLiquidez = document.getElementById("graficoBalanceLiquidez");
            if (canvasLiquidez) {
                new Chart(canvasLiquidez.getContext("2d"), {
                    type: "bar",
                    data: {
                        labels: labels,
                        datasets: [
                            { label: "Cobros", backgroundColor: "#0891b2", data: $.map(periodos, function (x) { return x.cobros; }) },
                            { label: "Pagos", backgroundColor: "#7c3aed", data: $.map(periodos, function (x) { return x.pagos; }) },
                            { label: "Diferencia", backgroundColor: "#334155", data: $.map(periodos, function (x) { return x.diferencia; }) }
                        ]
                    },
                    options: {
                        responsive: true,
                        maintainAspectRatio: false,
                        tooltips: {
                            callbacks: {
                                label: function (tooltipItem, chartData) {
                                    var ds = chartData.datasets[tooltipItem.datasetIndex] || {};
                                    return (ds.label || "") + ": " + moneyTooltip(tooltipItem.yLabel);
                                }
                            }
                        },
                        scales: {
                            yAxes: [{
                                ticks: {
                                    callback: function (value) { return moneyTooltip(value); }
                                }
                            }]
                        }
                    }
                });
            }

            var canvasGastos = document.getElementById("graficoBalanceGastos");
            if (canvasGastos) {
                new Chart(canvasGastos.getContext("2d"), {
                    type: "horizontalBar",
                    data: {
                        labels: $.map(gastos, function (x) { return x.categoria; }),
                        datasets: [{
                            label: "Gastos",
                            backgroundColor: ["#ef4444", "#f97316", "#eab308", "#14b8a6", "#6366f1", "#a855f7"],
                            data: $.map(gastos, function (x) { return x.total; })
                        }]
                    },
                    options: {
                        responsive: true,
                        maintainAspectRatio: false,
                        legend: { display: false },
                        tooltips: {
                            callbacks: {
                                label: function (tooltipItem) {
                                    return moneyTooltip(tooltipItem.xLabel);
                                }
                            }
                        },
                        scales: {
                            xAxes: [{
                                ticks: {
                                    callback: function (value) { return moneyTooltip(value); }
                                }
                            }]
                        }
                    }
                });
            }
        }

        function toggleVentasChart($button) {
            var idCorte = $button.attr("data-idcorte");
            var $dataRow = $button.closest("tr");
            var $chartRow = $dataRow.next(".reporte-ventas-grafico-row");
            var $summary = $("#resumenVentasProducto_" + idCorte);
            if (!$chartRow.length) {
                return;
            }

            // El texto vive en un <span> propio (no directo en el boton) para
            // que en mobile el CSS pueda ocultarlo y mostrar solo el icono
            // (.btn-toggle-grafico-icono) sin perder el texto para desktop.
            if (!$chartRow.hasClass("d-none")) {
                $chartRow.addClass("d-none");
                $button.removeClass("expandido").attr("title", "Mostrar grafico")
                    .find(".btn-toggle-grafico-texto").text("Mostrar grafico");
                return;
            }

            $chartRow.removeClass("d-none");
            $button.addClass("expandido").attr("title", "Ocultar grafico")
                .find(".btn-toggle-grafico-texto").text("Ocultar grafico");

            if (chartInstances[idCorte] && chartInstances[idCorte].lineChart) {
                return;
            }

            var canvas = document.getElementById("graficoVentasProducto_" + idCorte);
            if (!canvas || typeof Chart === "undefined") {
                $summary.html('<div class="alert alert-warning mb-0">No se pudo inicializar el grafico en esta pantalla.</div>');
                return;
            }

            $.ajax({
                url: config.ventasPorProductoSerieUrl || "/Reportes/VentasPorProductoSerie",
                type: "GET",
                dataType: "json",
                traditional: true,
                data: {
                    idCorte: idCorte,
                    fechaDesde: config.fechaDesdeActual,
                    fechaHasta: config.fechaHastaActual,
                    idSucursal: config.sucursalActual || "0",
                    idsSucursales: config.sucursalesIds || [],
                    tipoProducto: $("#tipoProductoReporte").val() || "",
                    marcaId: $("#marcaReporte").val() || "0",
                    agrupacionTemporal: config.agrupacionTemporalActual || "hora",
                    periodoComparativoDesde: serializeComparativePeriodsForGraph()
                }
            }).done(function (response) {
                if (!response || !response.ok) {
                    $summary.html('<div class="alert alert-warning mb-0">' + ((response && response.mensaje) || "No se pudo obtener la serie del producto.") + '</div>');
                    return;
                }

                renderVentasSummary(idCorte, response);

                var datasets = $.map(response.series || [], function (serie) {
                    return {
                        label: serie.titulo,
                        borderColor: serie.color,
                        backgroundColor: serie.color,
                        fill: false,
                        lineTension: 0,
                        data: $.map(serie.puntos || [], function (punto) { return punto.kg; }),
                        metaPuntos: serie.puntos || []
                    };
                });

                chartInstances[idCorte] = {
                    response: response,
                    lineChart: new Chart(canvas.getContext("2d"), {
                        type: "line",
                        data: {
                            labels: response.labels || [],
                            datasets: datasets
                        },
                        options: {
                            responsive: true,
                            maintainAspectRatio: false,
                            elements: {
                                point: {
                                    radius: 2
                                }
                            },
                            legend: {
                                display: true
                            },
                            tooltips: {
                                callbacks: {
                                    title: function (items, data) {
                                        if (!items || !items.length) {
                                            return "";
                                        }

                                        return (data.labels || [])[items[0].index] || "";
                                    },
                                    label: function (tooltipItem, data) {
                                        var dataset = (data.datasets || [])[tooltipItem.datasetIndex] || {};
                                        return (dataset.label || "Periodo") + ": " + formatNumber(tooltipItem.yLabel, 3) + " kg";
                                    },
                                    afterLabel: function (tooltipItem, data) {
                                        var dataset = (data.datasets || [])[tooltipItem.datasetIndex] || {};
                                        var meta = (dataset.metaPuntos || [])[tooltipItem.index] || {};
                                        return "Fecha real: " + (meta.fechaReal || "-");
                                    }
                                }
                            },
                            scales: {
                                yAxes: [{
                                    ticks: {
                                        beginAtZero: true,
                                        callback: function (value) { return formatNumber(value, 3); }
                                    }
                                }]
                            }
                        }
                    }),
                    agrupacionAplicada: response.agrupacionAplicada || "",
                    metric: "kg"
                };

                applyVentasMetricToChart(idCorte, "kg");
            }).fail(function () {
                $summary.html('<div class="alert alert-warning mb-0">No se pudo cargar el grafico del producto.</div>');
            });
        }

        $form.on("change input", ".filtro-principal", function () {
            showPending(true);
            recalculateAllPeriodRows();
        });

        // Si se pasa de un reporte de stock (fechas de cierre / "ahora") a uno de ventas, las fechas arrancan en el dia de hoy
        // completo, igual que al abrir ese reporte directo (2026-12-07). Entre reportes de ventas se conserva el rango elegido.
        var veniaDeReporteDeVentas = isSalesRangeReport();

        $tipoReporte.on("change", function () {
            applyReportMode(true);
            if (isSalesRangeReport() && !veniaDeReporteDeVentas) {
                var rangoHoy = todayRangeValues();
                $fechaDesdeDate.val(rangoHoy.desde);
                $fechaHastaDate.val(rangoHoy.hasta);
                recalculateAllPeriodRows();
            }
            veniaDeReporteDeVentas = isSalesRangeReport();
            refreshFiltrosSecundarios();
        });

        $sucursal.on("change", function () {
            applyReportMode(true);
        });

        // El menu del selector no se cierra al tildar (data-bs-auto-close="outside"); cada cambio actualiza el campo
        // oculto y dispara el mismo "change" que antes disparaba el desplegable (aplica el modo de fechas del reporte).
        $chkSucursales.on("change", function () {
            syncBranchSelection(this);
            $sucursal.trigger("change");
        });

        $chkTodasSucursales.on("change", function () {
            // "Todas" no se puede destildar (quedaria sin sucursales): tildarla marca todas, destildarla no hace nada.
            syncBranchSelection("todas");
            $sucursal.trigger("change");
        });

        $btnAhora.on("click", function () {
            $fechaHastaDate.val(nowLocalValue()).trigger("change");
        });

        $switchDetalles.on("change", function () {
            applyDetailsMode();
        });

        $switchMovCierre.on("change", function () {
            applyCierreMovMode(true);
        });

        // #panelFiltrosAvanzadosReporte vive dentro de _FiltrosSecundarios.cshtml, que se
        // reemplaza entero por AJAX al cambiar "Tipo de reporte" (refreshFiltrosSecundarios) --
        // por eso el binding es delegado (no un $(...) cacheado) y no necesita re-bindearse.
        $form.on("change", "#switchFiltrosAvanzadosReporte", function () {
            $("#panelFiltrosAvanzadosReporte").toggleClass("d-none", !$(this).is(":checked"));
        });

        $switchTotales.on("change", function () {
            var mostrar = $(this).is(":checked");
            $totalesGrid.toggleClass("d-none", !mostrar);
            $lblTotalRegistrosCompacto.toggleClass("d-none", mostrar);
        });

        $btnToggleBusquedaProducto.on("click", function () {
            var mostrar = $busquedaProducto.hasClass("d-none");
            $busquedaProducto.toggleClass("d-none", !mostrar);
            $(this).attr("aria-expanded", mostrar ? "true" : "false");

            if (mostrar) {
                $busquedaProducto.focus();
            } else {
                $busquedaProducto.val("");
                applyLiveFilters();
            }
        });

        // Delegado a document, no a $form: #busquedaProductoReporte vive arriba de la tabla de
        // resultados, fuera de <form id="formReportes"> -- una delegacion escopeada a $form nunca
        // recibe eventos de un elemento que no es su descendiente.
        $(document).on("change input keyup", ".filtro-vivo", function () {
            applyLiveFilters();
        });

        $form.on("click", "#btnAgregarPeriodoComparativo", function () {
            var duration = getMainDurationMs();
            var baseStart = getLastComparativeStart() || parseLocalDate($fechaDesdeDate.val());
            // Misma hora y sin pisarse con el periodo que ya esta (reportes-periodos.js).
            var defaultStart = window.ReportesPeriodos.inicioAnterior(baseStart, duration) || new Date();
            var iso = new Date(defaultStart.getTime() - (defaultStart.getTimezoneOffset() * 60000)).toISOString().slice(0, 16);
            addPeriodRow(iso);
            showPending(true);
        });

        $form.on("click", ".btn-quitar-periodo", function () {
            $(this).closest(".reportes-periodo-comparativo").remove();
            showPending(true);
        });

        $form.on("change", ".periodo-comparativo-fecha", function () {
            recalculatePeriodRow($(this).closest(".reportes-periodo-comparativo"));
            showPending(true);
        });

        $(document).on("click", ".btn-toggle-grafico-ventas", function () {
            toggleVentasChart($(this));
        });

        $(document).on("dblclick", "#tablaReporteStockActual .reporte-stock-row", function () {
            if (window.innerWidth < 768) {
                return;
            }

            openStockDetailModal($(this));
        });

        $(document).on("click", ".reporte-stock-producto-toggle", function (e) {
            e.preventDefault();
            e.stopPropagation();
            openStockDetailModal($(this).closest(".reporte-stock-row"));
        });

        $(document).on("click", "#tablaReporteStockActual .reporte-sortable-col", function (e) {
            e.preventDefault();
            sortStockRows($(this).attr("data-sort-key"), $(this).attr("data-sort-type"));
        });

        $(document).on("click", "#tablaReporteProyeccionVentasStock .reporte-sortable-col[data-sort-scope='proyeccion']", function () {
            sortProyeccionRows(
                $(this).attr("data-sort-key"),
                $(this).attr("data-sort-type"),
                $(this).attr("data-sort-index")
            );
        });

        $(document).on("click", ".btn-metrica-ventas", function () {
            var $button = $(this);
            var idCorte = $button.attr("data-idcorte");
            var metric = $button.attr("data-metrica") || "kg";
            var $group = $button.closest(".btn-group");

            $group.find(".btn-metrica-ventas").removeClass("active");
            $button.addClass("active");
            applyVentasMetricToChart(idCorte, metric);
        });

        $form.on("submit", function () {
            if (reportType() === "Stock Actual") {
                $fechaHastaDate.val(nowLocalValue());
            }

            showPending(false);
            $("#buscarReportes").val("true");
            $("#btnBuscarReporte, #btnBuscarResumenReporte").prop("disabled", true).find(".btn-buscar-texto").text("Cargando...");
        });

        // Boton "Abrir en ventana": abre esta misma pantalla en una ventana independiente (sin menus) con los
        // filtros que hay ahora en pantalla. Los parametros son los mismos que enviaria el formulario al tocar
        // Buscar: serializeArray solo toma los campos con "name", y syncClosureNames deja con name el campo de
        // fecha activo (fecha libre o cierre). El formulario de la ventana reenvia popup=true al buscar.
        $("#btnAbrirVentanaReportes").on("click", function () {
            var params = new URLSearchParams();
            $.each($form.serializeArray(), function (_, campo) {
                if (campo.name !== "buscar" && campo.name !== "popup") {
                    params.append(campo.name, campo.value);
                }
            });

            // Stock Actual siempre reporta "a este momento" (igual que el submit del formulario).
            if (reportType() === "Stock Actual") {
                params.set("fechaHasta", nowLocalValue());
            }

            // Solo se consulta de entrada si esta pantalla ya muestra un resultado: no se dispara una consulta
            // (a veces pesada, una por sucursal) que nadie pidio.
            params.set("buscar", config.consultaRealizada ? "true" : "false");
            params.set("popup", "true");

            window.abrirVentanaIndependiente($form.attr("action") + "?" + params.toString(), "reportes");
        });

        // Boton "Exportar a Excel" (reportes de stock): descarga el .xlsx con los filtros que hay en pantalla (mismos
        // parametros que Buscar) y, si el switch "Mostrar detalles" esta activo, con las columnas de ingresos y egresos
        // desglosados. Navega directo a la accion (GET): el archivo llega como descarga y la pantalla no se recarga.
        $("#btnExportarExcelReportes").on("click", function () {
            var params = new URLSearchParams();
            $.each($form.serializeArray(), function (_, campo) {
                if (campo.name !== "buscar" && campo.name !== "popup") {
                    params.append(campo.name, campo.value);
                }
            });

            // Stock Actual siempre reporta "a este momento" (igual que el submit del formulario).
            if (reportType() === "Stock Actual") {
                params.set("fechaHasta", nowLocalValue());
            }

            params.set("detalles", $("#switchMostrarDetallesReporte").is(":checked") ? "true" : "false");

            window.location.href = config.exportarStockExcelUrl + "?" + params.toString();
        });

        // ---- Filtros plegados (< 1200 px, pedido 2026-11-10) ----
        // La vista pone .reportes-filtros-plegados en .reportes-page antes de pintar si ya hubo una busqueda; el CSS solo la
        // respeta por debajo de 1200 px. Aca se arma el texto del resumen y se abre / pliega a pedido.
        var $paginaReportes = $(".reportes-page");
        var $resumenFiltros = $("#resumenFiltrosReporte");

        // "2026-10-19T07:35" (datetime-local) -> "19/10 07:35". El año se omite: el resumen tiene que entrar en un renglon.
        function formatFechaCortaResumen(value) {
            var date = parseLocalDate(value);
            if (!date || isNaN(date.getTime())) {
                return "-";
            }

            return String(date.getDate()).padStart(2, "0") + "/" + String(date.getMonth() + 1).padStart(2, "0") + " "
                + String(date.getHours()).padStart(2, "0") + ":" + String(date.getMinutes()).padStart(2, "0");
        }

        // Texto de una fecha del resumen segun el control que este visible: "cierre de cada sucursal" (stock con 2+ sucursales),
        // el texto del cierre elegido, o la fecha libre. Si no se ve ninguno de los dos primeros, se usa la fecha libre.
        function textoFechaResumen($fecha, $cierre, $infoPorSucursal) {
            if (!$infoPorSucursal.hasClass("d-none")) {
                return "cierre de cada sucursal"; // renderResumenFiltros compara contra este texto
            }

            if (!$cierre.hasClass("d-none")) {
                return $.trim($cierre.find("option:selected").text()) || "-";
            }

            return formatFechaCortaResumen($fecha.val());
        }

        // Arma la linea "Tipo · desde → hasta · sucursales [· filtros avanzados] [· periodos]" con lo que hay en los controles.
        // Los filtros avanzados son en vivo (ocultan filas de la tabla): si quedan detras del plegado hay que avisar que estan puestos.
        function renderResumenFiltros() {
            if (!$resumenFiltros.length) {
                return;
            }

            var tipo = reportType();
            var desde = textoFechaResumen($fechaDesdeDate, $fechaDesdeCierre, $infoDesdePorSucursal);
            // Stock Actual siempre reporta "a este momento" (el submit pisa la fecha hasta con la hora actual).
            var hasta = tipo === "Stock Actual"
                ? "ahora"
                : textoFechaResumen($fechaHastaDate, $fechaHastaCierre, $infoHastaPorSucursal);

            // Cierre Stock con 2+ sucursales: las dos puntas son "cierre de cada sucursal"; se dice una sola vez.
            var porSucursal = "cierre de cada sucursal";
            var rango = desde === porSucursal && hasta === porSucursal
                ? "del anteúltimo al último cierre de cada sucursal"
                : desde + " → " + hasta;
            var sucursales = $.trim($lblSucursales.text());
            var partes = [
                $.trim($tipoReporte.find("option:selected").text()) || tipo,
                rango,
                sucursales === "Todas" ? "Todas las sucursales" : sucursales
            ];

            var avanzadosActivos = $("#panelFiltrosAvanzadosReporte select.filtro-vivo").filter(function () {
                return this.selectedIndex > 0;
            }).length;
            if (avanzadosActivos > 0) {
                partes.push(avanzadosActivos === 1 ? "1 filtro avanzado" : avanzadosActivos + " filtros avanzados");
            }

            var periodos = $("#listaPeriodosComparativos .reportes-periodo-comparativo").length;
            if (periodos > 0) {
                partes.push(periodos === 1 ? "1 período comparativo" : periodos + " períodos comparativos");
            }

            var texto = partes.join(" · ");
            $resumenFiltros.find(".rfr-texto").text(texto);
            // El texto se corta con "..." en ventanas angostas: el tooltip lo muestra completo.
            $("#btnEditarFiltrosReporte").attr("title", texto + " — tocá para cambiar los filtros");
        }

        // Pliega (true) o abre (false) la tarjeta de filtros. Dispara resize para que la zona flotante recalcule su posicion.
        function setFiltrosPlegados(plegados) {
            if (plegados) {
                renderResumenFiltros();
            }

            $paginaReportes.toggleClass("reportes-filtros-plegados", !!plegados);
            $("#btnEditarFiltrosReporte").attr("aria-expanded", plegados ? "false" : "true");
            $(window).trigger("resize");
        }

        // "Ocultar filtros" solo tiene sentido si hay una busqueda a la que volver. El boton vive en el partial que se
        // reemplaza por AJAX: por eso esta funcion se vuelve a llamar despues de cada reemplazo (ver mas abajo).
        function syncBotonPlegarFiltros() {
            $("#btnPlegarFiltrosReporte").toggleClass("rfr-disponible", !!config.consultaRealizada);
        }

        // Columnas redimensionables (tabla-anchos.js; docs/DECISIONS.md 2026-11-24). Por tabla: clave de localStorage y, por tipo
        // de columna (data-rs del th), topes en px y "contenido": lo que no se puede cortar al angostar ("" = toda la celda,
        // un selector = esa parte, null = nada: Producto/Concepto se cortan con "..."). Solo se ve una tabla por vez, asi que
        // el boton "Anchos" de la barra restablece la que esta en pantalla.
        var ANCHOS_SIN_MANIJAS = "(max-width: 767.98px)"; // celular: rigen los anchos del CSS (misma media query que la vista)
        var NUMERO = { min: 48, max: 400, contenido: "" };
        var ANCHOS_TABLAS = {
            tablaReporteStockActual: {
                clave: "reportesAnchos.stock",
                columnas: {
                    producto: { min: 90, max: 700, contenido: null },
                    detalle: NUMERO, stockinicial: NUMERO, totalingresos: NUMERO, totalegresos: NUMERO,
                    stockcierre: NUMERO, stockactual: NUMERO, puntostock: NUMERO, estado: NUMERO,
                    // Faltante: solo el numero es intocable; unidades y etiqueta bajan de renglon (ver la vista).
                    faltante: { min: 48, max: 600, contenido: ".reporte-faltante-valor" }
                }
            },
            tablaReporteVentasProducto: {
                clave: "reportesAnchos.ventas",
                columnas: { producto: { min: 90, max: 700, contenido: null }, kg: NUMERO, importe: NUMERO }
            },
            tablaReporteProyeccionVentasStock: {
                clave: "reportesAnchos.proyeccion",
                columnas: {
                    producto: { min: 90, max: 700, contenido: null },
                    stockactual: NUMERO, ventas: NUMERO, dif: NUMERO, totalperiodo: NUMERO
                }
            },
            tablaReporteBalanceEconomico: {
                clave: "reportesAnchos.balance",
                columnas: { concepto: { min: 90, max: 700, contenido: null }, periodo: NUMERO }
            }
        };

        function activarAnchosColumnas() {
            if (!window.TablaAnchos) return;
            var boton = document.getElementById("btnRestablecerAnchosReportes");
            Object.keys(ANCHOS_TABLAS).forEach(function (id) {
                var tabla = document.getElementById(id);
                if (!tabla) return;
                var conf = ANCHOS_TABLAS[id];
                window.TablaAnchos.activar(tabla, { clave: conf.clave, columnas: conf.columnas, boton: boton, sinManijas: ANCHOS_SIN_MANIJAS });
            });
        }

        $(document).on("click", "#btnEditarFiltrosReporte", function () {
            setFiltrosPlegados(false);
        });

        $(document).on("click", "#btnPlegarFiltrosReporte", function () {
            setFiltrosPlegados(true);
        });

        syncBotonPlegarFiltros();
        syncBranchSelection(null);
        applyReportMode(false);
        applyDetailsMode();
        restoreCierreMovMode();
        applyCierreMovMode(false);
        initializePeriodsFromConfig();
        applyLiveFilters();
        // Despues de armar fechas/cierres, sucursales y periodos: el resumen refleja la busqueda recien cargada.
        renderResumenFiltros();
        renderBalanceCharts();
        activarAnchosColumnas();
        updateFloatingStack();

        $(window).on("scroll resize", function () {
            updateFloatingStack();
        });

        if (window.TableScrollSync && window.TableScrollSync.refresh) {
            window.TableScrollSync.refresh(document);
        }
    });
})(window.jQuery);
