(function (window, $) {
    "use strict";
    var tiposFiltroState = {
        buscar: "",
        origen: "todos",
        gasto: "todos"
    };
    var fechasAplicadasState = null;
    // Cargar en Lote: { fecha } que deja el guardado en lote para el formulario siguiente (lo toma consumirLote()).
    var loteSiguiente = null;

    function urls() {
        return window.EgresosCajaUrls || {};
    }

    function permisos() {
        return window.EgresosCajaPermisos || {};
    }

    function mostrarPermisoPopup(mensaje) {
        var texto = mensaje || "No tiene permisos para realizar esta accion.";

        if (window.Swal && typeof window.Swal.fire === "function") {
            window.Swal.fire({
                icon: "warning",
                title: "Sin permiso",
                text: texto,
                confirmButtonText: "Aceptar"
            });
            return;
        }

        window.alert(texto);
    }

    function renderConScripts(html, destino) {
        var $destino = $(destino);
        var $tmp = $("<div>").html(html);
        var scripts = [];

        $tmp.find("script").each(function () {
            scripts.push(this.text || this.textContent || this.innerHTML || "");
            $(this).remove();
        });

        $destino.html($tmp.html());

        scripts.forEach(function (code) {
            if ($.trim(code)) {
                $.globalEval(code);
            }
        });
    }

    function mostrarError($box, mensaje) {
        $box.removeClass("d-none").text(mensaje || "No se pudo completar la operacion.");
    }

    function confirmarSalidaCambios(callback) {
        if (window.Swal && typeof window.Swal.fire === "function") {
            window.Swal.fire({
                icon: "warning",
                title: "Salir sin guardar",
                text: "Puede perder todos los datos ingresados. Desea salir?",
                showCancelButton: true,
                confirmButtonText: "Si, salir",
                cancelButtonText: "Cancelar",
                reverseButtons: true,
                // Salida segura (swal-single-confirm.js): foco en cancelar con borde visible, flechas entre los botones y Enter solo activa el que tiene el foco.
                customClass: { popup: "swal-salir-seguro" }
            }).then(function (r) {
                if (r && r.isConfirmed && typeof callback === "function") {
                    callback();
                }
            });
            return;
        }

        if (window.confirm("Puede perder todos los datos ingresados. Desea salir?") && typeof callback === "function") {
            callback();
        }
    }

    function formActivo() {
        return $("#formEgresoCaja, #formComisionesElectronicas").length > 0;
    }

    function formActual() {
        var $form = $("#formComisionesElectronicas");
        if ($form.length) return $form;
        return $("#formEgresoCaja");
    }

    function formDirty() {
        var $form = formActual();
        if (!$form.length || $form.data("permitir-salida") === true) return false;
        return $form.serialize() !== $form.data("estado-inicial");
    }

    function prepararProteccionSalida(selector) {
        var $form = $(selector);
        $form.data("estado-inicial", $form.serialize());
        $form.data("permitir-salida", false);
    }

    function setTituloModal(texto) {
        $("#modalEgresoCajaTitulo").text(texto || "Nuevo Egreso de Caja");
    }

    function setTituloTiposModal(texto) {
        $("#modalTiposEgresoCajaTitulo").text(texto || "Tipos Egresos");
    }

    function estaEnPos() {
        return $("#modalFinanzasPOS").hasClass("show") || (urls().nuevo || "").toLowerCase().indexOf("desdepos=true") >= 0;
    }

    function idCierreActividadActual() {
        var $form = $("#formEgresoCaja");
        var desdeForm = parseInt($form.data("id-cierre"), 10);
        if (!isNaN(desdeForm) && desdeForm > 0) return desdeForm;

        if (window.CajasAbiertas) {
            var desdeModal = parseInt(window.CajasAbiertas.idCierreActividadActual, 10);
            if (!isNaN(desdeModal) && desdeModal > 0) return desdeModal;
        }

        return 0;
    }

    function urlConParametro(url, nombre, valor) {
        if (!url) return url;
        var separador = url.indexOf("?") >= 0 ? "&" : "?";
        return url + separador + encodeURIComponent(nombre) + "=" + encodeURIComponent(valor);
    }

    function aplicarVistaCompleta() {
        var $switch = $("#switchVistaCompletaEgresos");
        if (!$switch.length) return;

        var activa = $switch.prop("checked");
        localStorage.setItem("vistaCompletaEgresosCaja", activa ? "1" : "0");

        var $contenedor = $("#misActividadesContenido");
        var $detalles = $contenedor.length
            ? $contenedor.find(".egreso-detalle-collapse")
            : $(".egreso-detalle-collapse");

        $detalles.each(function () {
            if (activa) {
                $(this).collapse("show");
            } else {
                $(this).collapse("hide");
            }
        });
    }

    function initVistaCompleta() {
        var $switch = $("#switchVistaCompletaEgresos");
        if (!$switch.length) return;

        var activa = localStorage.getItem("vistaCompletaEgresosCaja") === "1";
        $switch.prop("checked", activa);
        setTimeout(aplicarVistaCompleta, 50);
    }

    function setBuscandoEgresos(buscando, mensaje) {
        var $btn = $("#btnBuscarEgresosCaja");
        var $texto = $btn.find(".btn-buscar-texto");
        var $estado = $("#estadoBusquedaEgresos");

        if ($btn.length) {
            $btn.prop("disabled", buscando);
        }

        if ($texto.length) {
            $texto.text(buscando ? " Cargando..." : " Buscar");
        }

        if ($estado.length) {
            $estado.text(mensaje || (buscando ? "Actualizando búsqueda..." : "Resultados actualizados."));
        }
    }

    function renderLoadingTablaEgresos() {
        $("#tablaEgresosCaja").html('<div class="p-4 text-center text-muted">Cargando resultados...</div>');
    }

    function leerFechasActuales() {
        return {
            fechaDesde: $("#filtroDesdeEgreso").val() || "",
            fechaHasta: $("#filtroHastaEgreso").val() || ""
        };
    }

    function asegurarFechasAplicadas() {
        if (!fechasAplicadasState) {
            fechasAplicadasState = leerFechasActuales();
        }
    }

    function hayCambioFechasPendiente() {
        asegurarFechasAplicadas();
        var actuales = leerFechasActuales();
        return actuales.fechaDesde !== fechasAplicadasState.fechaDesde
            || actuales.fechaHasta !== fechasAplicadasState.fechaHasta;
    }

    var TEXTO_FECHAS_PENDIENTES = "Cambió la fecha: presioná Buscar para actualizar.";

    function actualizarAvisoCambioFechas() {
        var $mensaje = $("#mensajeCambioFechasEgresos");
        if (!$mensaje.length) return;

        var pendiente = hayCambioFechasPendiente();
        $mensaje.toggleClass("d-none", !pendiente);

        // Escritorio (>= 1200 px) y escritorio angosto (< 1200 px con mouse, ver .fc-angosto en _FiltrosCompactosStyles): la alerta de arriba
        // esta oculta (.fc-alerta); el aviso es Buscar en ambar + el texto de estado de la barra.
        // En celular y tablet se queda la alerta sola (no se duplica el mensaje).
        if (!window.matchMedia
            || !(window.matchMedia("(min-width: 1200px)").matches
                || window.matchMedia("(max-width: 1199.98px) and (hover: hover) and (pointer: fine)").matches)) return;

        var $btn = $("#btnBuscarEgresosCaja");
        var $estado = $("#estadoBusquedaEgresos");
        $btn.toggleClass("btn-warning", pendiente).toggleClass("btn-primary", !pendiente);
        $estado.toggleClass("fc-estado-pendiente", pendiente);

        if (pendiente) {
            $estado.text(TEXTO_FECHAS_PENDIENTES);
        } else if ($estado.text() === TEXTO_FECHAS_PENDIENTES) {
            $estado.text("Resultados actualizados.");
        }
    }

    function construirDataFiltros(opciones) {
        var usarFechasActuales = !opciones || opciones.usarFechasActuales !== false;
        asegurarFechasAplicadas();

        var data = $("#formFiltrosEgresos").serializeArray();
        var fechas = usarFechasActuales ? leerFechasActuales() : fechasAplicadasState;
        var filtrado = [];

        $.each(data, function (_, item) {
            if (!item) return;
            if (item.name === "fechaDesde" || item.name === "fechaHasta") return;
            filtrado.push(item);
        });

        filtrado.push({ name: "fechaDesde", value: fechas.fechaDesde || "" });
        filtrado.push({ name: "fechaHasta", value: fechas.fechaHasta || "" });
        filtrado.push({ name: "ajax", value: "true" });

        return filtrado;
    }

    function filtrar(opciones) {
        var cfg = urls();
        if (!cfg.listar) return;

        // Con Hasta anterior a Desde a medio corregir (rango-fechas.js), un refresco usa las fechas ya aplicadas. Buscar ya quedo frenado antes.
        if (window.RangoFechas && window.RangoFechas.invalido("#formFiltrosEgresos")) {
            opciones = $.extend({}, opciones, { usarFechasActuales: false });
        }
        var data = construirDataFiltros(opciones);

        if (!opciones || opciones.usarFechasActuales !== false) {
            fechasAplicadasState = leerFechasActuales();
        }

        setBuscandoEgresos(true);
        // sinCargando: tras marcar atendido se refresca en el lugar (vaciar la tabla mandaba la pantalla arriba de todo).
        if (!opciones || !opciones.sinCargando) renderLoadingTablaEgresos();

        $.ajax({
            url: cfg.listar,
            type: "GET",
            data: $.param(data),
            cache: false,
            // Sin esto, el modal global "Cargando solicitud..." (modal-request-loading.js)
            // puede pisar el cartel de "guardado correctamente" que se muestra justo
            // despues de refrescar (ambos usan SweetAlert2, que no los apila -- el ultimo
            // que se llama gana).
            silentLoading: true
        }).done(function (html) {
            $("#tablaEgresosCaja").html(html);
            aplicarVistaCompleta();
            actualizarAvisoCambioFechas();
            aplicarFiltroGastoEgresos();
        }).fail(function (xhr) {
            if (xhr && xhr.status === 403) {
                mostrarPermisoPopup((xhr.responseText || xhr.statusText || "").replace(/<[^>]+>/g, "").trim());
                // Operador de produccion cuya autorizacion vencio (sesion del servidor): la tabla quedo en "Cargando...";
                // recargar lleva de nuevo a la pantalla de login en vez de dejarla trabada.
                if (permisos().soloLectura === true) {
                    window.setTimeout(function () { window.location.reload(); }, 2500);
                }
                return;
            }

            if (window.Swal) {
                Swal.fire("Error", "No se pudieron cargar los egresos.", "error");
            }

            $("#estadoBusquedaEgresos").text("Ocurrió un error al actualizar la búsqueda.");
        }).always(function () {
            var mensaje = $("#estadoBusquedaEgresos").text();
            setBuscandoEgresos(false, mensaje === "Actualizando búsqueda..." ? "Resultados actualizados." : mensaje);
        });
    }

    // opciones.volverAlPos: se reenvia a POSEgresos.cargarEnModal para conservar "F7 vuelve al POS" al recargar el formulario (Cargar en Lote).
    function abrirFormulario(id, opciones) {
        var cfg = urls();
        if (!cfg.nuevo) return;

        var esEdicion = id && parseInt(id, 10) > 0;
        var urlFormulario = esEdicion ? urlConParametro(cfg.nuevo, "id", id) : cfg.nuevo;
        var idCierreActual = idCierreActividadActual();

        if (idCierreActual > 0) {
            urlFormulario = urlConParametro(urlFormulario, "idCierre", idCierreActual);
        }

        if (estaEnPos() && window.POSEgresos && typeof window.POSEgresos.cargarEnModal === "function") {
            window.POSEgresos.cargarEnModal(urlFormulario, esEdicion ? "Modificar Egreso de Caja" : "Nuevo Egreso de Caja", true, opciones);
            return;
        }

        setTituloModal(esEdicion ? "Modificar Egreso de Caja" : "Nuevo Egreso de Caja");
        $("#contenedorEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');
        $("#modalEgresoCaja").modal("show");

        $.ajax({
            url: urlFormulario,
            type: "GET",
            cache: false
        }).done(function (html) {
            renderConScripts(html, "#contenedorEgresoCaja");
        }).fail(function (xhr) {
            var mensaje = (xhr && (xhr.statusText || xhr.responseText)) || "No se pudo cargar el formulario.";
            if (xhr && xhr.status === 403) {
                mensaje = (xhr.responseText || xhr.statusText || "").replace(/<[^>]+>/g, "").trim() || "No tiene permisos para realizar esta accion.";
                $("#modalEgresoCaja").modal("hide");
                mostrarPermisoPopup(mensaje);
                return;
            }
            $("#contenedorEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje).html() + '</div>');
        });
    }

    function abrirNuevo() {
        abrirFormulario(0);
    }

    function abrirCalculoComisiones() {
        var cfg = urls();
        if (!cfg.comisionesFormulario) return;

        var data = {
            fechaDesde: $("#filtroDesdeEgreso").val() || "",
            fechaHasta: $("#filtroHastaEgreso").val() || "",
            idSucursal: $("#filtroSucursalEgreso").val() || 0
        };

        setTituloModal("Calcular comisiones electrónicas");
        $("#contenedorEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');
        $("#modalEgresoCaja").modal("show");

        $.ajax({
            url: cfg.comisionesFormulario,
            type: "GET",
            data: data,
            cache: false
        }).done(function (html) {
            renderConScripts(html, "#contenedorEgresoCaja");
        }).fail(function (xhr) {
            var mensaje = (xhr && (xhr.statusText || xhr.responseText)) || "No se pudo cargar el cálculo de comisiones.";
            if (xhr && xhr.status === 403) {
                mensaje = (xhr.responseText || xhr.statusText || "").replace(/<[^>]+>/g, "").trim() || "No tiene permisos para realizar esta accion.";
                $("#modalEgresoCaja").modal("hide");
                mostrarPermisoPopup(mensaje);
                return;
            }

            $("#contenedorEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje).html() + '</div>');
        });
    }

    function abrirModificar(id) {
        abrirFormulario(id);
    }

    function abrirPago(url, titulo) {
        if (!url) return;

        if (estaEnPos() && window.POSFinanzas && typeof window.POSFinanzas.cargarPago === "function") {
            window.POSFinanzas.cargarPago(url, titulo || "Pago / Cobro");
            return;
        }

        if ($("#modalEgresoCaja").length) {
            setTituloModal(titulo || "Pago / Cobro");
            $("#contenedorEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');
            $("#modalEgresoCaja").modal("show");

            $.ajax({
                url: url,
                type: "GET",
                cache: false
            }).done(function (html) {
                renderConScripts(html, "#contenedorEgresoCaja");
            }).fail(function (xhr) {
                var mensaje = (xhr && (xhr.statusText || xhr.responseText)) || "No se pudo cargar el pago.";
                $("#contenedorEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje).html() + '</div>');
            });
            return;
        }

        window.location.href = url;
    }

    function abrirCompra(url, titulo, idCompra) {
        var id = parseInt(idCompra, 10) || 0;

        if (estaEnPos() && window.POSCompras && typeof window.POSCompras.abrirModificar === "function" && id > 0) {
            window.POSCompras.abrirModificar(id);
            return;
        }

        if (!url) return;

        if (estaEnPos() && window.POSFinanzas && typeof window.POSFinanzas.cargar === "function") {
            window.POSFinanzas.cargar(url, titulo || "Modificar compra");
            return;
        }

        if ($("#modalEgresoCaja").length) {
            setTituloModal(titulo || "Modificar compra");
            $("#contenedorEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');
            $("#modalEgresoCaja").modal("show");

            $.ajax({
                url: url,
                type: "GET",
                cache: false
            }).done(function (html) {
                renderConScripts(html, "#contenedorEgresoCaja");
            }).fail(function (xhr) {
                var mensaje = (xhr && (xhr.statusText || xhr.responseText)) || "No se pudo cargar la compra.";
                $("#contenedorEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje).html() + '</div>');
            });
            return;
        }

        window.location.href = url;
    }

    function tokenTipos() {
        return $("#formTokenTiposEgresoCaja input[name='__RequestVerificationToken']").val()
            || $("#formTipoEgresoCaja input[name='__RequestVerificationToken']").val()
            || $("input[name='__RequestVerificationToken']").first().val();
    }

    function syncTiposFiltroStateDesdeUI() {
        tiposFiltroState.buscar = ($("#buscarTipoEgresoCaja").val() || "").toString();
        tiposFiltroState.origen = ($("#filtroOrigenTipoEgreso").val() || "todos").toString();
        tiposFiltroState.gasto = ($("#filtroGastoTipoEgreso").val() || "todos").toString();
    }

    function aplicarTiposFiltroStateAUI() {
        $("#buscarTipoEgresoCaja").val(tiposFiltroState.buscar || "");
        $("#filtroOrigenTipoEgreso").val(tiposFiltroState.origen || "todos");
        $("#filtroGastoTipoEgreso").val(tiposFiltroState.gasto || "todos");
    }

    function aplicarFiltrosTiposEgreso() {
        syncTiposFiltroStateDesdeUI();

        var buscar = (tiposFiltroState.buscar || "").toLowerCase().trim();
        var origen = tiposFiltroState.origen || "todos";
        var gasto = tiposFiltroState.gasto || "todos";
        var visibles = 0;

        $("#tablaTiposEgresoCaja .tipo-egreso-row").each(function () {
            var $row = $(this);
            var nombre = ($row.data("nombre") || "").toString().toLowerCase();
            var reservado = String($row.attr("data-reservado")).toLowerCase() === "true";
            var esGasto = String($row.attr("data-es-gasto")).toLowerCase() === "true";
            var visible = true;

            if (buscar && nombre.indexOf(buscar) < 0 && String($row.data("id")).indexOf(buscar) < 0) {
                visible = false;
            }

            if (visible && origen === "propios" && reservado) {
                visible = false;
            }

            if (visible && origen === "sistema" && !reservado) {
                visible = false;
            }

            if (visible && gasto === "gastos" && !esGasto) {
                visible = false;
            }

            if (visible && gasto === "no-gastos" && esGasto) {
                visible = false;
            }

            $row.toggle(visible);
            if (visible) {
                visibles += 1;
            }
        });

        var $tbody = $("#tablaTiposEgresoCaja tbody");
        $tbody.find(".tipos-egreso-empty-filter").remove();

        if (visibles === 0 && $("#tablaTiposEgresoCaja .tipo-egreso-row").length > 0) {
            $tbody.append('<tr class="tipos-egreso-empty-filter"><td colspan="6" class="text-center text-muted py-4">No hay tipos de egreso para el filtro seleccionado.</td></tr>');
        }
    }

    // Filtro Gasto/No-gasto de /Cajas/EgresosCaja -- 100% en vivo (cliente), sin ida al
    // servidor: compara el data-esgasto que ya trae cada fila/tarjeta (ver EsGasto en
    // _EgresosCajaTabla.cshtml) contra el valor elegido en #filtroGastoEgreso. Se llama al
    // iniciar la pagina y despues de cada refresh de #tablaEgresosCaja (filtrar().done), para
    // que el filtro elegido se mantenga aplicado sobre los resultados nuevos.
    function aplicarFiltroGastoEgresos() {
        var filtro = $("#filtroGastoEgreso").val() || "todos";

        $("#tablaEgresosCaja .egreso-row, #tablaEgresosCaja .egreso-card").each(function () {
            var $fila = $(this);
            var esGasto = $fila.attr("data-esgasto") === "1";
            var visible = filtro === "todos" || (filtro === "gastos" && esGasto) || (filtro === "no-gastos" && !esGasto);

            $fila.toggleClass("d-none", !visible);

            if ($fila.hasClass("egreso-row")) {
                $fila.next(".egreso-detalle-row").toggleClass("d-none", !visible);
            }
        });
    }

    function refrescarComboTiposIndex() {
        var cfg = urls();
        var $combo = $("#filtroTipoEgreso");
        if (!cfg.tiposOpciones || !$combo.length) return;

        var seleccionado = ($combo.val() || "0").toString();

        $.ajax({
            url: cfg.tiposOpciones,
            type: "GET",
            cache: false,
            dataType: "json",
            silentLoading: true
        }).done(function (resp) {
            if (!resp || !resp.ok || !$.isArray(resp.items)) return;

            $combo.empty();
            $combo.append('<option value="0">Todos</option>');

            $.each(resp.items, function (_, item) {
                var id = item && item.id != null ? String(item.id) : "";
                var nombre = item && item.nombre != null ? String(item.nombre) : "";
                if (!id) return;

                var $opt = $("<option>").val(id).text(nombre);
                if (id === seleccionado) {
                    $opt.prop("selected", true);
                }
                $combo.append($opt);
            });

            if ($combo.find("option:selected").length === 0) {
                $combo.val("0");
            }
        });
    }

    function cargarTipos(buscar) {
        var cfg = urls();
        var perms = permisos();
        if (!cfg.tipos) return;

        if (perms.puedeVerTipos === false) {
            mostrarPermisoPopup("No tiene permisos para ver tipos de egreso.");
            return;
        }

        setTituloTiposModal("Tipos Egresos");
        $("#contenedorTiposEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');
        $("#modalTiposEgresoCaja").modal("show");

        $.ajax({
            url: cfg.tipos,
            type: "GET",
            data: { buscar: buscar || "" },
            cache: false,
            silentLoading: true
        }).done(function (html) {
            renderConScripts(html, "#contenedorTiposEgresoCaja");
            aplicarTiposFiltroStateAUI();
            aplicarFiltrosTiposEgreso();
        }).fail(function (xhr) {
            var mensaje = (xhr && (xhr.responseText || xhr.statusText)) || "No se pudieron cargar los tipos de egreso.";
            if (xhr && xhr.status === 403) {
                $("#modalTiposEgresoCaja").modal("hide");
                mostrarPermisoPopup(mensaje.replace(/<[^>]+>/g, "").trim());
                return;
            }

            $("#contenedorTiposEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje).html() + '</div>');
        });
    }

    function abrirTipos() {
        cargarTipos("");
    }

    function abrirFormularioTipo(id) {
        var cfg = urls();
        var perms = permisos();
        if (!cfg.tipoFormulario) return;

        if (perms.puedeEditarTipos === false) {
            mostrarPermisoPopup("No tiene permisos para administrar tipos de egreso.");
            return;
        }

        setTituloTiposModal(id && parseInt(id, 10) > 0 ? "Editar Tipo Egreso" : "Nuevo Tipo Egreso");
        $("#contenedorTiposEgresoCaja").html('<div class="p-4 text-center text-muted">Cargando...</div>');

        $.ajax({
            url: cfg.tipoFormulario,
            type: "GET",
            data: { id: id || 0 },
            cache: false
        }).done(function (html) {
            renderConScripts(html, "#contenedorTiposEgresoCaja");
        }).fail(function (xhr) {
            var mensaje = (xhr && (xhr.responseText || xhr.statusText)) || "No se pudo cargar el tipo de egreso.";
            $("#contenedorTiposEgresoCaja").html('<div class="alert alert-danger m-3">' + $("<div>").text(mensaje.replace(/<[^>]+>/g, "").trim()).html() + '</div>');
        });
    }

    function bindTipoForm(selector) {
        $(document)
            .off("submit.tiposEgresoForm", selector)
            .on("submit.tiposEgresoForm", selector, function (e) {
                e.preventDefault();

                var cfg = urls();
                var $form = $(this);
                var $error = $form.find("#tipoEgresoCajaError");

                $error.addClass("d-none").text("");

                $.ajax({
                    url: cfg.tipoGuardar,
                    type: "POST",
                    data: $form.serialize(),
                    dataType: "json"
                }).done(function (resp) {
                    if (!resp || !resp.ok) {
                        mostrarError($error, resp && resp.mensaje);
                        return;
                    }

                    refrescarComboTiposIndex();
                    cargarTipos(tiposFiltroState.buscar || "");
                    if (window.SaveSuccessAlert) {
                        window.SaveSuccessAlert.show(resp.mensaje || "El tipo de egreso se guardó correctamente.");
                    }
                }).fail(function () {
                    mostrarError($error, "No se pudo guardar el tipo de egreso.");
                });
            });
    }

    function eliminarTipo(id, nombre) {
        var cfg = urls();
        var perms = permisos();
        if (!cfg.tipoEliminar) return;

        if (perms.usuarioAdmin === false) {
            mostrarPermisoPopup("Debe tener permiso de Administrador para eliminar un Tipo Egreso.");
            return;
        }

        var ejecutar = function () {
            $.ajax({
                url: cfg.tipoEliminar,
                type: "POST",
                dataType: "json",
                data: {
                    __RequestVerificationToken: tokenTipos(),
                    id: id
                }
            }).done(function (resp) {
                if (!resp || !resp.ok) {
                    if (window.Swal) {
                        Swal.fire("Atención", resp && resp.mensaje ? resp.mensaje : "No se pudo eliminar el tipo de egreso.", "warning");
                    }
                    return;
                }

                refrescarComboTiposIndex();
                cargarTipos(tiposFiltroState.buscar || "");
                if (window.Swal) {
                    Swal.fire("Eliminado", resp.mensaje || "El tipo de egreso se eliminó correctamente.", "success");
                }
            }).fail(function () {
                if (window.Swal) {
                    Swal.fire("Error", "No se pudo eliminar el tipo de egreso.", "error");
                }
            });
        };

        if (window.Swal && typeof window.Swal.fire === "function") {
            window.Swal.fire({
                icon: "question",
                title: "Eliminar Tipo Egreso",
                text: "¿Está seguro que desea eliminar el tipo egreso: " + (nombre || "").toUpperCase() + "?",
                showCancelButton: true,
                confirmButtonText: "Eliminar",
                cancelButtonText: "Cancelar"
            }).then(function (r) {
                if (r && r.isConfirmed) ejecutar();
            });
            return;
        }

        if (window.confirm("¿Está seguro que desea eliminar el tipo egreso: " + (nombre || "").toUpperCase() + "?")) {
            ejecutar();
        }
    }

    function bindForm(selector) {
        $(document)
            .off("submit.egresoCaja", selector)
            .on("submit.egresoCaja", selector, function (e) {
                e.preventDefault();

                var cfg = urls();
                var $form = $(this);
                var $error = $form.find("#egresoCajaError");
                var desdePos = String($form.data("desde-pos")).toLowerCase() === "true";
                var $btnGuardar = $form.find("#btnGuardarEgresoCaja");
                // Abierto con F7 desde el POS: al terminar el comprobante se vuelve directo al POS, sin abrir Mis actividades
                // (2026-11-11, ver docs/DECISIONS.md). Se lee ahora: POSEgresos.volverAlPos cambia con cada carga de modal.
                var volverAlPos = desdePos && !!window.POSEgresos && window.POSEgresos.volverAlPos === true;

                // Candado anti doble envio (2026-11-07, ver docs/DECISIONS.md): un doble clic / Enter / Alt+Enter mientras el
                // POST sigue en curso creaba el egreso DOS veces (el servidor no distingue un reintento de un alta nueva).
                // Tampoco se guarda de nuevo mientras el modal del comprobante (Imprimir) sigue abierto sobre este formulario.
                if ($form.data("enviando") === true || $("#modalPostComprobante").hasClass("show")) return;

                $error.addClass("d-none").text("");
                var idCierreActual = idCierreActividadActual();

                // Pedido real (2026-09-15, ver docs/DECISIONS.md): #egresoMonto ahora usa
                // MoneyInputMask (puntos de miles + coma decimal en pantalla) -- $form.serialize()
                // mandaria ese valor formateado tal cual (ej. "1.500,50"), y el ParseFloat del
                // server solo reemplaza coma por punto sin sacar los puntos de miles, rompiendo el
                // parseo (float.TryParse fallaria con 2 puntos y guardaria 0). Se cambia el input a
                // su valor "de negocio" (sin puntos de miles) justo antes de serializar, y se
                // restaura el valor mostrado enseguida (serialize() es sincronico).
                var $monto = $form.find("#egresoMonto, [name='monto']").first();
                var montoMostrado = $monto.val();
                if ($monto.length && window.MoneyInputMask) {
                    $monto.val(window.MoneyInputMask.getRawValue($monto));
                }
                var datosEnvio = $form.serialize();
                if ($monto.length) {
                    $monto.val(montoMostrado);
                }

                // Envia el egreso; si el servidor avisa que cae en una caja YA CERRADA (2026-10-06, ver docs/DECISIONS.md)
                // se pide confirmacion y, si se acepta, se reenvia el mismo formulario con confirmarCajaCerrada=true.
                // Libera el candado: solo cuando el guardado NO se concreto (error o aviso cancelado), para poder reintentar.
                function liberarEnvio() {
                    $form.data("enviando", false);
                    $btnGuardar.prop("disabled", false);
                }

                function enviarEgreso(datos) {
                $form.data("enviando", true);
                $btnGuardar.prop("disabled", true);

                $.ajax({
                    url: cfg.guardar,
                    type: "POST",
                    data: datos,
                    dataType: "json"
                }).done(function (resp) {
                    // Con el aviso de caja cerrada el candado sigue tomado (el aviso es modal); si se cancela se libera.
                    if (window.CajaCerradaConfirm && window.CajaCerradaConfirm.manejar(resp, function () {
                        // Sobre datos y no sobre datosEnvio: conserva lo ya confirmado, si no los dos avisos se repetirian.
                        enviarEgreso(datos + "&confirmarCajaCerrada=true");
                    }, { onCancelar: liberarEnvio })) {
                        return;
                    }

                    // Fecha a un mes o mas de hoy (fecha-sospechosa-confirm.js).
                    if (window.FechaSospechosaConfirm && window.FechaSospechosaConfirm.manejar(resp, function (fecha) {
                        enviarEgreso(datos + "&fechaConfirmada=" + encodeURIComponent(fecha));
                    }, function () {
                        liberarEnvio();
                        $form.find("[name='fecha']").trigger("focus");
                    })) {
                        return;
                    }

                    if (!resp || !resp.ok) {
                        liberarEnvio();
                        if (resp && resp.mensaje && resp.mensaje.toLowerCase().indexOf("permiso") >= 0) {
                            mostrarPermisoPopup(resp.mensaje);
                        }
                        mostrarError($error, resp && resp.mensaje);
                        return;
                    }

                    // Guardado OK: el candado queda tomado (Guardar deshabilitado) y el formulario se enlaza al egreso recien
                    // creado: si algo lo reenviara, actualizaria este egreso en vez de crear otro (mismo resguardo que Movimientos).
                    if (resp.id) {
                        $form.find("input[type='hidden'][name='id']").val(resp.id);
                    }
                    $form.data("permitir-salida", true);

                    // Pedido real (2026-09-15, ver docs/DECISIONS.md): SweetAlert de exito de 2
                    // segundos, cerrable antes con Enter/Escape -- mismo patron ya establecido en
                    // el proyecto (elaborados-carga.js/elaborados-rapido.js). "window.SaveSuccessAlert"
                    // (lo que habia antes) nunca existio en ningun archivo -- era un no-op.
                    // showConfirmButton:true (no false) es necesario para que
                    // swal-single-confirm.js (patch global de Swal.fire) le agregue el
                    // atajo de Enter/Escape -- un toast con showConfirmButton:false queda afuera de
                    // ese patch a proposito (ver isSingleConfirmAlert).
                    // Lo que sigue al guardado (volver al listado de la caja / cerrar el modal y refrescar).
                    // Cargar en Lote (2026-11-03, ver docs/DECISIONS.md): con el interruptor prendido no se ofrece el
                    // comprobante ni se cierra el modal; se recuerda la fecha y se recarga un egreso nuevo en el mismo modal.
                    var enLote = $form.find("#egresoCargarLote").is(":checked");
                    if (enLote) {
                        loteSiguiente = { fecha: $form.find("[name='fecha']").val() || "" };

                        if (window.Swal && typeof window.Swal.fire === "function") {
                            window.Swal.fire({
                                toast: true,
                                position: "top-end",
                                icon: "success",
                                title: "Egreso guardado",
                                showConfirmButton: false,
                                timer: 1500,
                                returnFocus: false
                            });
                        }

                        // Refresca el listado de fondo (solo existe en la pantalla de egresos).
                        if ($("#tablaEgresosCaja").length) {
                            filtrar();
                        }

                        abrirFormulario(0, { volverAlPos: volverAlPos });
                        return;
                    }

                    function continuarTrasGuardar() {
                        // F7: queda el POS listo para la proxima venta. permitir-salida ya esta en true (no salta el confirm de cambios).
                        if (volverAlPos) {
                            $("#modalFinanzasPOS").modal("hide");
                            return;
                        }

                        if (desdePos &&window.POSEgresos && typeof window.POSEgresos.abrirMis === "function") {
                            window.POSEgresos.abrirMis();
                            return;
                        }

                        if (idCierreActual > 0 && window.CajasAbiertas && typeof window.CajasAbiertas.abrirActividades === "function") {
                            $("#modalEgresoCaja").modal("hide");
                            window.CajasAbiertas.abrirActividades(idCierreActual);
                            return;
                        }

                        $("#modalEgresoCaja").modal("hide");
                        filtrar();
                    }

                    // Tras guardar se ofrece el comprobante (cerrar sin imprimir / ticket 58-80 / PDF / mail) en vez del
                    // aviso de 2 s: continuarTrasGuardar corre recien cuando la persona termina de elegir
                    // (2026-10-05, ver docs/DECISIONS.md). Sin el modal cargado queda el aviso de antes.
                    if (window.PostComprobanteModal && resp.id) {
                        window.PostComprobanteModal.open({
                            titulo: "Egreso guardado",
                            mensaje: (resp.mensaje || "El egreso de caja se guardó correctamente.") + " ¿Qué querés hacer con el comprobante?",
                            ticketUrl: resp.ticketUrl,
                            ticketPayloadUrl: resp.ticketPayloadUrl,
                            pdfUrl: resp.pdfUrl,
                            emailDatosUrl: resp.emailDatosUrl,
                            emailEnviarUrl: resp.emailEnviarUrl,
                            emailIdCampo: "idEgreso",
                            id: resp.id,
                            onClose: continuarTrasGuardar
                        });
                        return;
                    }

                    if (window.Swal && typeof window.Swal.fire === "function") {
                        window.Swal.fire({
                            icon: "success",
                            title: "Egreso guardado correctamente",
                            text: resp.mensaje || "",
                            timer: 2000,
                            timerProgressBar: true,
                            showConfirmButton: true,
                            confirmButtonText: "OK",
                            allowOutsideClick: false,
                            returnFocus: false
                        });
                    }

                    continuarTrasGuardar();
                }).fail(function () {
                    liberarEnvio();
                    mostrarError($error, "No se pudo guardar el egreso de caja.");
                });
                }

                enviarEgreso(datosEnvio);
            });

        prepararProteccionSalida(selector);
    }

    function parseNumeroDecimal(valor) {
        if (valor == null) return 0;

        var texto = String(valor).trim().replace(/\$/g, "").replace(/\s+/g, "");
        if (!texto) return 0;

        var ultimaComa = texto.lastIndexOf(",");
        var ultimoPunto = texto.lastIndexOf(".");
        if (ultimaComa >= 0 && ultimoPunto >= 0) {
            if (ultimaComa > ultimoPunto) {
                texto = texto.replace(/\./g, "").replace(",", ".");
            } else {
                texto = texto.replace(/,/g, "");
            }
        } else {
            texto = texto.replace(",", ".");
        }

        var numero = parseFloat(texto);
        return isNaN(numero) ? 0 : numero;
    }

    function formatNumeroAr(valor) {
        var numero = parseNumeroDecimal(valor);
        return numero.toLocaleString("es-AR", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatPorcentajeAr(valor) {
        var numero = parseNumeroDecimal(valor);
        return numero.toLocaleString("es-AR", { minimumFractionDigits: 0, maximumFractionDigits: 2 });
    }

    function recalcularComisiones($form) {
        var totalGeneral = 0;

        $form.find("#tablaComisionesElectronicas tbody tr").each(function () {
            var $row = $(this);
            var totalCobrado = parseNumeroDecimal($row.find(".js-total-cobrado").data("valor"));
            var porcentaje = parseNumeroDecimal($row.find(".js-comision-porcentaje").val());
            var importe = Math.round((totalCobrado * porcentaje) * 100) / 10000;

            totalGeneral += importe;
            $row.find(".js-importe-comision")
                .data("valor", importe)
                .text("$" + formatNumeroAr(importe));
        });

        totalGeneral = Math.round(totalGeneral * 100) / 100;
        $form.find("#totalComisionesElectronicas")
            .data("valor", totalGeneral)
            .text("$" + formatNumeroAr(totalGeneral));
    }

    function actualizarTotalesComisiones($form, items) {
        if (!$.isArray(items)) return;

        $.each(items, function (_, item) {
            var codigo = item && item.codigo ? String(item.codigo) : "";
            if (!codigo) return;

            var totalCobrado = parseNumeroDecimal(item.totalCobrado);
            var $row = $form.find('#tablaComisionesElectronicas tbody tr[data-codigo="' + codigo + '"]');
            if (!$row.length) return;

            $row.find(".js-total-cobrado")
                .data("valor", totalCobrado)
                .text("$" + formatNumeroAr(totalCobrado));
        });

        recalcularComisiones($form);
    }

    function refrescarResumenComisiones($form) {
        var cfg = urls();
        if (!cfg.comisionesResumen) return;
        // Se llama sola al cambiar una fecha: no calcula, pero tampoco mueve el foco (el aviso lo pone rango-fechas.js).
        if (window.RangoFechas && window.RangoFechas.invalido($form)) return;

        var fechaDesde = $form.find('[name="fechaDesde"]').val() || "";
        var fechaHasta = $form.find('[name="fechaHasta"]').val() || "";
        var idSucursal = $form.find('[name="idSucursal"]').val() || 0;
        var $error = $form.find("#comisionesElectronicasError");

        $error.addClass("d-none").text("");

        $.ajax({
            url: cfg.comisionesResumen,
            type: "GET",
            dataType: "json",
            cache: false,
            data: {
                fechaDesde: fechaDesde,
                fechaHasta: fechaHasta,
                idSucursal: idSucursal
            }
        }).done(function (resp) {
            if (!resp || !resp.ok) {
                mostrarError($error, resp && resp.mensaje);
                return;
            }

            actualizarTotalesComisiones($form, resp.items);
            prepararProteccionSalida("#formComisionesElectronicas");
        }).fail(function () {
            mostrarError($error, "No se pudieron recalcular las comisiones.");
        });
    }

    function bindComisionesForm(selector) {
        $(document)
            .off("submit.comisionesElectronicas", selector)
            .on("submit.comisionesElectronicas", selector, function (e) {
                e.preventDefault();

                var cfg = urls();
                var $form = $(this);
                var $error = $form.find("#comisionesElectronicasError");
                var desdePos = String($form.data("desde-pos")).toLowerCase() === "true";
                var $btnGuardar = $form.find("button[type='submit']");

                // Mismo candado anti doble envio que el egreso comun (2026-11-07): un segundo submit con el POST en curso
                // crearia los egresos de comisiones por duplicado.
                if ($form.data("enviando") === true) return;

                $error.addClass("d-none").text("");
                var idCierreActual = idCierreActividadActual();
                recalcularComisiones($form);

                $form.data("enviando", true);
                $btnGuardar.prop("disabled", true);

                $.ajax({
                    url: cfg.comisionesGuardar,
                    type: "POST",
                    data: $form.serialize(),
                    dataType: "json"
                }).done(function (resp) {
                    if (!resp || !resp.ok) {
                        // No se guardo: se libera el candado para poder corregir y reintentar.
                        $form.data("enviando", false);
                        $btnGuardar.prop("disabled", false);
                        if (resp && resp.mensaje && resp.mensaje.toLowerCase().indexOf("permiso") >= 0) {
                            mostrarPermisoPopup(resp.mensaje);
                        }
                        mostrarError($error, resp && resp.mensaje);
                        return;
                    }

                    $form.data("permitir-salida", true);

                    // Pedido real (2026-09-15, ver docs/DECISIONS.md): SweetAlert de exito de 2
                    // segundos, cerrable antes con Enter/Escape -- mismo patron ya establecido en
                    // el proyecto (elaborados-carga.js/elaborados-rapido.js). "window.SaveSuccessAlert"
                    // (lo que habia antes) nunca existio en ningun archivo -- era un no-op.
                    // showConfirmButton:true (no false) es necesario para que
                    // swal-single-confirm.js (patch global de Swal.fire) le agregue el
                    // atajo de Enter/Escape -- un toast con showConfirmButton:false queda afuera de
                    // ese patch a proposito (ver isSingleConfirmAlert).
                    if (window.Swal && typeof window.Swal.fire === "function") {
                        window.Swal.fire({
                            icon: "success",
                            title: "Egreso guardado correctamente",
                            text: resp.mensaje || "",
                            timer: 2000,
                            timerProgressBar: true,
                            showConfirmButton: true,
                            confirmButtonText: "OK",
                            allowOutsideClick: false,
                            returnFocus: false
                        });
                    }

                    if (desdePos && window.POSEgresos && typeof window.POSEgresos.abrirMis === "function") {
                        window.POSEgresos.abrirMis();
                        return;
                    }

                    if (idCierreActual > 0 && window.CajasAbiertas && typeof window.CajasAbiertas.abrirActividades === "function") {
                        $("#modalEgresoCaja").modal("hide");
                        window.CajasAbiertas.abrirActividades(idCierreActual);
                        return;
                    }

                    $("#modalEgresoCaja").modal("hide");
                    filtrar();
                }).fail(function () {
                    $form.data("enviando", false);
                    $btnGuardar.prop("disabled", false);
                    mostrarError($error, "No se pudo guardar el egreso por comisiones.");
                });
            })
            .off("input.comisionesPorcentaje", selector + " .js-comision-porcentaje")
            .on("input.comisionesPorcentaje", selector + " .js-comision-porcentaje", function () {
                recalcularComisiones($(selector));
            })
            .off("click.comisionesAplicarTodas", "#btnAplicarComisionGlobal")
            .on("click.comisionesAplicarTodas", "#btnAplicarComisionGlobal", function () {
                var $form = $(selector);
                var valor = $form.find(".js-comision-porcentaje-global").val() || "";
                $form.find(".js-comision-porcentaje").val(valor);
                recalcularComisiones($form);
            })
            .off("click.comisionesRecalcular", "#btnRecalcularComisiones")
            .on("click.comisionesRecalcular", "#btnRecalcularComisiones", function () {
                if (window.RangoFechas && window.RangoFechas.frenar(selector)) return;
                refrescarResumenComisiones($(selector));
            })
            .off("change.comisionesFechas", selector + ' [name="fechaDesde"], ' + selector + ' [name="fechaHasta"]')
            .on("change.comisionesFechas", selector + ' [name="fechaDesde"], ' + selector + ' [name="fechaHasta"]', function () {
                refrescarResumenComisiones($(selector));
            })
            .off("change.comisionesSucursal", selector + ' [name="idSucursal"]')
            .on("change.comisionesSucursal", selector + ' [name="idSucursal"]', function () {
                refrescarResumenComisiones($(selector));
            })
            .off("blur.comisionesFormato", selector + " .js-comision-porcentaje-global, " + selector + " .js-comision-porcentaje")
            .on("blur.comisionesFormato", selector + " .js-comision-porcentaje-global, " + selector + " .js-comision-porcentaje", function () {
                var valor = $(this).val();
                if ($.trim(valor) === "") return;
                $(this).val(formatPorcentajeAr(valor));
            });

        recalcularComisiones($(selector));
        prepararProteccionSalida(selector);
    }

    function bindGeneral() {
        $(document)
            .off("submit.egresosFiltro", "#formFiltrosEgresos")
            .on("submit.egresosFiltro", "#formFiltrosEgresos", function (e) {
                e.preventDefault();
                filtrar({ usarFechasActuales: true });
            })
            .off("change.egresosFiltroVivo", "#filtroSucursalEgreso, #filtroUsuarioEgreso, #filtroTipoEgreso, #filtroAtencionEgreso")
            .on("change.egresosFiltroVivo", "#filtroSucursalEgreso, #filtroUsuarioEgreso, #filtroTipoEgreso, #filtroAtencionEgreso", function () {
                filtrar({ usarFechasActuales: false });
            })
            .off("change.egresosFiltroGastoVivo", "#filtroGastoEgreso")
            .on("change.egresosFiltroGastoVivo", "#filtroGastoEgreso", function () {
                aplicarFiltroGastoEgresos();
            })
            .off("change.egresosFechas", "#filtroDesdeEgreso, #filtroHastaEgreso")
            .on("change.egresosFechas", "#filtroDesdeEgreso, #filtroHastaEgreso", function () {
                actualizarAvisoCambioFechas();
            })
            .off("input.egresosDescripcion", "#filtroDescripcionEgreso")
            .on("input.egresosDescripcion", "#filtroDescripcionEgreso", function () {
                filtrar({ usarFechasActuales: false });
            })
            .off("keydown.egresosFiltro", "#filtroDescripcionEgreso")
            .on("keydown.egresosFiltro", "#filtroDescripcionEgreso", function (e) {
                if (e.key === "Enter") {
                    e.preventDefault();
                    filtrar({ usarFechasActuales: false });
                }
            })
            .off("click.egresosNuevo", "#btnNuevoEgresoCaja")
            .on("click.egresosNuevo", "#btnNuevoEgresoCaja", function () {
                abrirNuevo();
            })
            .off("keydown.egresosNuevoAtajo")
            .on("keydown.egresosNuevoAtajo", function (e) {
                if (!(e.altKey && !e.ctrlKey && !e.metaKey && !e.shiftKey && !e.repeat && String(e.key || "").toLowerCase() === "enter")) return;
                // este JS tambien se carga embebido en otras pantallas (ej. POS), donde el boton no existe
                var $btnNuevo = $("#btnNuevoEgresoCaja");
                if (!$btnNuevo.length || !$btnNuevo.is(":visible") || $btnNuevo.prop("disabled")) return;
                e.preventDefault();
                $btnNuevo.trigger("click");
            })
            .off("dblclick.egresosDetalle", "tr.egreso-row")
            .on("dblclick.egresosDetalle", "tr.egreso-row", function (e) {
                if ($(e.target).closest("a, button, .egr-c-atencion").length) return;
                $(this).find(".btn-detalle-egreso").trigger("click");
            })
            .off("click.egresosComisiones", "#btnCalcularComisionesElectronicas")
            .on("click.egresosComisiones", "#btnCalcularComisionesElectronicas", function () {
                abrirCalculoComisiones();
            })
            .off("click.tiposEgresoAbrir", "#btnTiposEgresoCaja")
            .on("click.tiposEgresoAbrir", "#btnTiposEgresoCaja", function () {
                abrirTipos();
            })
            .off("click.egresosModificar", ".btn-modificar-egreso")
            .on("click.egresosModificar", ".btn-modificar-egreso", function () {
                var tipoModificacion = ($(this).data("tipo-modificacion") || "").toString().toLowerCase();
                var url = $(this).data("url");

                if (tipoModificacion === "pago" && url) {
                    abrirPago(url, "Modificar Pago / Cobro");
                    return;
                }

                if (tipoModificacion === "compra" && url) {
                    abrirCompra(url, "Modificar compra", $(this).data("id-compra"));
                    return;
                }

                abrirModificar($(this).data("id"));
            })
            // Imprimir un egreso ya guardado: abre el mismo modal que al guardar (cerrar / ticket 58-80 / PDF / mail).
            // Las URLs vienen en data-* del boton (las arma el servidor con Url.Action en _EgresosCajaTabla).
            .off("click.egresosImprimir", ".btn-imprimir-egreso")
            .on("click.egresosImprimir", ".btn-imprimir-egreso", function () {
                var $btn = $(this);
                if (!window.PostComprobanteModal) return;

                window.PostComprobanteModal.open({
                    titulo: "Egreso de caja N° " + $btn.data("id"),
                    mensaje: "¿Qué querés hacer con el comprobante?",
                    ticketUrl: $btn.data("ticket-url"),
                    ticketPayloadUrl: $btn.data("ticket-payload-url"),
                    pdfUrl: $btn.data("pdf-url"),
                    emailDatosUrl: $btn.data("email-datos-url"),
                    emailEnviarUrl: $btn.data("email-enviar-url"),
                    emailIdCampo: "idEgreso",
                    id: $btn.data("id")
                });
            })
            .off("change.egresosVistaCompleta", "#switchVistaCompletaEgresos")
            .on("change.egresosVistaCompleta", "#switchVistaCompletaEgresos", function () {
                aplicarVistaCompleta();
            })
            .off("click.egresosVolver", "#btnVolverMisEgresos")
            .on("click.egresosVolver", "#btnVolverMisEgresos", function (e) {
                e.preventDefault();
                if (window.POSEgresos && typeof window.POSEgresos.abrirMis === "function") {
                    if (formDirty()) {
                        confirmarSalidaCambios(function () {
                            formActual().data("permitir-salida", true);
                            window.POSEgresos.abrirMis();
                        });
                    } else {
                        window.POSEgresos.abrirMis();
                    }
                }
            })
            .off("submit.tiposEgresoFiltro", "#formFiltroTiposEgresoCaja")
            .on("submit.tiposEgresoFiltro", "#formFiltroTiposEgresoCaja", function (e) {
                e.preventDefault();
                aplicarFiltrosTiposEgreso();
            })
            .off("input.tiposEgresoBuscar", "#buscarTipoEgresoCaja")
            .on("input.tiposEgresoBuscar", "#buscarTipoEgresoCaja", function () {
                aplicarFiltrosTiposEgreso();
            })
            .off("change.tiposEgresoFiltros", "#filtroOrigenTipoEgreso, #filtroGastoTipoEgreso")
            .on("change.tiposEgresoFiltros", "#filtroOrigenTipoEgreso, #filtroGastoTipoEgreso", function () {
                aplicarFiltrosTiposEgreso();
            })
            .off("click.tiposEgresoNuevo", "#btnNuevoTipoEgresoCaja")
            .on("click.tiposEgresoNuevo", "#btnNuevoTipoEgresoCaja", function () {
                abrirFormularioTipo(0);
            })
            .off("click.tiposEgresoEditar", ".btn-editar-tipo-egreso")
            .on("click.tiposEgresoEditar", ".btn-editar-tipo-egreso", function () {
                abrirFormularioTipo($(this).data("id"));
            })
            .off("dblclick.tiposEgresoFila", ".tipo-egreso-row")
            .on("dblclick.tiposEgresoFila", ".tipo-egreso-row", function () {
                if (String($(this).attr("data-puede-editar")).toLowerCase() !== "true" || String($(this).attr("data-reservado")).toLowerCase() === "true") return;
                abrirFormularioTipo($(this).data("id"));
            })
            .off("click.tiposEgresoVolver", "#btnVolverTiposEgresoCaja")
            .on("click.tiposEgresoVolver", "#btnVolverTiposEgresoCaja", function () {
                cargarTipos(tiposFiltroState.buscar || "");
            })
            .off("click.tiposEgresoEliminar", ".btn-eliminar-tipo-egreso")
            .on("click.tiposEgresoEliminar", ".btn-eliminar-tipo-egreso", function () {
                eliminarTipo($(this).data("id"), $(this).data("nombre"));
            });

        initVistaCompleta();
        asegurarFechasAplicadas();
        actualizarAvisoCambioFechas();
    }

    $(document)
        .off("hide.bs.modal.egresoCaja", "#modalEgresoCaja, #modalFinanzasPOS")
        .on("hide.bs.modal.egresoCaja", "#modalEgresoCaja, #modalFinanzasPOS", function (e) {
            if (!formActivo() || !formDirty()) return;

            e.preventDefault();
            confirmarSalidaCambios(function () {
                formActual().data("permitir-salida", true);
                $(e.target).modal("hide");
            });
        });

    // Limpia el estado de lote pendiente si el modal se cierra (p. ej. fallo la recarga del formulario).
    $(document)
        .off("hidden.bs.modal.egresoCajaLote", "#modalEgresoCaja, #modalFinanzasPOS")
        .on("hidden.bs.modal.egresoCajaLote", "#modalEgresoCaja, #modalFinanzasPOS", function () {
            loteSiguiente = null;
        });

    // Entrega UNA vez el estado de "Cargar en Lote" al formulario recien cargado ({ fecha } o null).
    function consumirLote() {
        var pendiente = loteSiguiente;
        loteSiguiente = null;
        return pendiente;
    }

    window.EgresosCaja = {
        consumirLote: consumirLote,
        filtrar: filtrar,
        abrirNuevo: abrirNuevo,
        abrirModificar: abrirModificar,
        abrirCalculoComisiones: abrirCalculoComisiones,
        abrirTipos: abrirTipos,
        bindTipoForm: bindTipoForm,
        aplicarFiltrosTiposEgreso: aplicarFiltrosTiposEgreso,
        aplicarFiltroGastoEgresos: aplicarFiltroGastoEgresos,
        refrescarComboTiposIndex: refrescarComboTiposIndex,
        bindForm: bindForm,
        bindComisionesForm: bindComisionesForm,
        renderConScripts: renderConScripts,
        aplicarVistaCompleta: aplicarVistaCompleta,
        mostrarPermisoPopup: mostrarPermisoPopup,
        formDirty: formDirty,
        confirmarSalidaCambios: confirmarSalidaCambios,
        permitirSalida: function () {
            formActual().data("permitir-salida", true);
        }
    };

    $(function () {
        bindGeneral();
        aplicarFiltroGastoEgresos();
    });
})(window, window.jQuery);
