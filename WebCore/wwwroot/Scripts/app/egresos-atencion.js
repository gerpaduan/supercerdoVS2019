// Listado de Egresos de Caja (/Cajas/EgresosCaja): "Marcar atendido" (modal), historial de cada egreso y boton Eliminar de la
// fila. El servidor decide quien puede (CajasController.Egresos); aca solo se arma el pedido. Depende de jQuery, Bootstrap
// (modal), egresos-caja.js (window.EgresosCaja.filtrar) y, para eliminar, eliminar-registro.js (solo administradores).
// Ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion".
(function (window, $) {
    "use strict";

    if (!$) return;

    // Egreso abierto en el modal y que hace el boton OK: marcar, quitar el atendido, cambiar la fecha o solo cerrar.
    var actual = null;
    var enviando = false;
    var DURACION_AVISO_MS = 2500;

    function urls() { return window.EgresosCajaUrls || {}; }

    function token() { return $('input[name="__RequestVerificationToken"]').first().val() || ""; }

    function dos(n) { return n < 10 ? "0" + n : String(n); }

    // Formato del campo datetime-local (hora de esta PC).
    function isoLocal(fecha) {
        return fecha.getFullYear() + "-" + dos(fecha.getMonth() + 1) + "-" + dos(fecha.getDate()) + "T" + dos(fecha.getHours()) + ":" + dos(fecha.getMinutes());
    }

    function textoCorto(fecha) {
        return dos(fecha.getDate()) + "/" + dos(fecha.getMonth() + 1) + " " + dos(fecha.getHours()) + ":" + dos(fecha.getMinutes());
    }

    // Texto del servidor siempre con .text(): nunca se interpreta como HTML.
    function renglon(etiqueta, valor) {
        return $("<div>").append($("<span class='text-muted'>").text(etiqueta + ": "), $("<strong>").text(valor));
    }

    function mostrarError(mensaje) {
        $("#atnError").removeClass("d-none").text(mensaje);
    }

    // Aviso que no tapa ni frena el listado (se pueden marcar varios seguidos). Se cierra solo, con la X o, en pantalla tactil,
    // tocandolo; con el mouse encima la cuenta se frena. Pedido con mockup aprobado: docs/DECISIONS.md (2026-12-27).
    function avisar(titulo, egreso) {
        if (!window.Swal || typeof window.Swal.fire !== "function") return;
        var tactil = window.matchMedia("(hover: none)").matches;
        var texto = $("<div class='atn-aviso-texto'>").append(
            // Espacio duro: que "$" y el numero no queden en renglones distintos.
            $("<div>").text(egreso.tipo + " · " + egreso.monto.replace(/ /g, "\u00a0")),
            $("<div class='text-muted small'>").text("Egreso del " + egreso.fecha));

        window.Swal.fire({
            toast: true,
            position: window.matchMedia("(max-width: 767.98px)").matches ? "top" : "top-end",
            icon: "success",
            title: titulo,
            html: texto[0],
            showConfirmButton: false,
            showCloseButton: true,
            closeButtonAriaLabel: "Cerrar",
            timer: DURACION_AVISO_MS,
            timerProgressBar: true,
            returnFocus: false,
            customClass: { container: "atn-aviso-contenedor", popup: "atn-aviso" },
            didOpen: function (aviso) {
                if (tactil) {
                    aviso.addEventListener("click", function () { window.Swal.close(); });
                } else {
                    aviso.addEventListener("mouseenter", window.Swal.stopTimer);
                    aviso.addEventListener("mouseleave", window.Swal.resumeTimer);
                }
            }
        });
    }

    // La observacion como la dejo la persona y como estaba al abrir: el servidor solo la guarda si cambio.
    function conObservacion(datos) {
        datos.observacion = $("#atnObservacion").val();
        datos.observacionVista = actual.observacion;
        return datos;
    }

    function refrescarListado() {
        if (window.EgresosCaja && typeof window.EgresosCaja.filtrar === "function") {
            window.EgresosCaja.filtrar({ usarFechasActuales: false, sinCargando: true });
        }
    }

    function abrirModal($boton) {
        var atendido = $boton.hasClass("egr-atendido");
        actual = {
            id: $boton.data("id"),
            atendido: atendido,
            puedeCambiar: String($boton.data("puede-cambiar")) === "1",
            fechaEgresoIso: String($boton.data("fecha-iso") || ""),
            atencionIso: String($boton.data("atencion-iso") || ""),
            quitando: false,
            // .attr y no .data: jQuery convertiria un detalle que parezca un numero o un JSON.
            tipo: $boton.attr("data-tipo") || "",
            monto: $boton.attr("data-monto") || "",
            fecha: $boton.attr("data-fecha") || "",
            observacion: ($boton.attr("data-observacion") || "").replace(/\r\n/g, "\n")
        };

        $("#atnTitulo").text(atendido ? "Atendido" : "Marcar atendido");
        $("#atnTipo").text($boton.data("tipo"));
        $("#atnFechaEgreso").text("Egreso del " + $boton.data("fecha"));
        $("#atnMonto").text($boton.data("monto"));

        var $info = $("#atnInfo").empty();
        if (atendido) {
            $info.append(renglon("Atendido por", $boton.data("atendido-por")), renglon("Atendido", $boton.data("atencion")), renglon("Marcado el", $boton.data("marcado")));
            if (!actual.puedeCambiar) {
                $info.append($("<div class='small text-muted mt-1'>").text("Solo " + $boton.data("atendido-por") + " o un administrador pueden cambiarlo."));
            }
        } else {
            $info.append(renglon("Atendido", "ahora (" + textoCorto(new Date()) + ")"), renglon("Por", $(".egresos-resumen").first().data("persona") || ""));
        }

        $("#atnCampoFecha").addClass("d-none");
        $("#atnFecha").val("");
        // La observacion (el Detalle del egreso) se edita al marcar y al quitar el atendido. Una que ya supera el maximo se puede corregir.
        var $observacion = $("#atnObservacion");
        $("#atnCampoObservacion").toggleClass("d-none", atendido);
        $observacion.attr("maxlength", Math.max(Number($observacion.data("maximo")), actual.observacion.length)).val(actual.observacion);
        $("#atnOk").text("OK").removeClass("btn-danger").addClass("btn-success");
        $("#atnCambiarFecha").toggleClass("d-none", atendido && !actual.puedeCambiar);
        $("#atnQuitar").toggleClass("d-none", !(atendido && actual.puedeCambiar));
        // Si no puede cambiar nada, OK solo cierra.
        $("#atnCancelar").toggleClass("d-none", atendido && !actual.puedeCambiar);
        $("#atnError").addClass("d-none").text("");
        $("#atnOk, #atnQuitar").prop("disabled", false);

        $("#modalAtencionEgreso").modal("show");
    }

    // "Quitar atendido" no quita en el acto: muestra la observacion para corregirla y el boton OK pasa a confirmar.
    function prepararQuitar() {
        if (!actual || !actual.atendido || !actual.puedeCambiar) return;
        actual.quitando = true;
        $("#atnTitulo").text("Quitar atendido");
        $("#atnCampoFecha, #atnCambiarFecha, #atnQuitar").addClass("d-none");
        $("#atnCampoObservacion").removeClass("d-none");
        $("#atnError").addClass("d-none").text("");
        $("#atnOk").text("Quitar atendido").removeClass("btn-success").addClass("btn-danger").trigger("focus");
    }

    // aviso: titulo del aviso de exito; sin el (cambio de fecha) solo se cierra la ventana.
    function enviar(url, datos, aviso) {
        if (enviando || !url) return;
        enviando = true;
        var egreso = actual;
        $("#atnOk, #atnQuitar").prop("disabled", true);
        $("#atnError").addClass("d-none");

        $.ajax({
            url: url,
            type: "POST",
            dataType: "json",
            data: datos,
            headers: { RequestVerificationToken: token() },
            silentLoading: true
        }).done(function (resp) {
            if (!resp || !resp.ok) {
                mostrarError((resp && resp.mensaje) || "No se pudo guardar.");
                // Pudo haber cambiado en otra PC: se muestra como esta ahora.
                refrescarListado();
                return;
            }
            $("#modalAtencionEgreso").modal("hide");
            refrescarListado();
            if (aviso) avisar(aviso, egreso);
        }).fail(function () {
            mostrarError("No se pudo conectar. Revisá si quedó marcado antes de reintentar.");
        }).always(function () {
            enviando = false;
            $("#atnOk, #atnQuitar").prop("disabled", false);
        });
    }

    function confirmar() {
        if (!actual) return;
        if (actual.quitando) {
            enviar(urls().quitarAtendido, conObservacion({ id: actual.id }), "Desmarcado como atendido");
            return;
        }
        var eligeFecha = !$("#atnCampoFecha").hasClass("d-none");
        var fecha = eligeFecha ? $("#atnFecha").val() : "";

        if (eligeFecha && !fecha) {
            mostrarError("Ingresá la fecha y hora de atención.");
            return;
        }

        if (!actual.atendido) {
            // Sin fecha elegida el servidor usa su propia hora ("ahora").
            var datos = conObservacion({ id: actual.id });
            if (fecha) datos.fecha = fecha;
            enviar(urls().marcarAtendido, datos, "Marcado como atendido");
        } else if (eligeFecha) {
            enviar(urls().cambiarFechaAtencion, { id: actual.id, fecha: fecha });
        } else {
            $("#modalAtencionEgreso").modal("hide");
        }
    }

    function cargarHistorial($boton) {
        var $lista = $boton.siblings(".egreso-historial-lista");
        if (!$lista.hasClass("d-none")) {
            $lista.addClass("d-none");
            return;
        }

        $lista.removeClass("d-none").empty().append($("<li class='text-muted'>").text("Cargando…"));
        $.ajax({ url: urls().historial, type: "GET", data: { id: $boton.data("id") }, cache: false, dataType: "json", silentLoading: true })
            .done(function (resp) {
                $lista.empty();
                if (!resp || !resp.ok) {
                    $lista.append($("<li class='text-danger'>").text((resp && resp.mensaje) || "No se pudo leer el historial."));
                    return;
                }
                if (!resp.lineas || !resp.lineas.length) {
                    $lista.append($("<li class='text-muted'>").text("Sin cambios registrados."));
                    return;
                }
                $.each(resp.lineas, function (_, linea) {
                    $lista.append($("<li>").text(linea.fecha + " · " + linea.texto));
                });
            })
            .fail(function () {
                $lista.empty().append($("<li class='text-danger'>").text("No se pudo leer el historial."));
            });
    }

    // Reusa el flujo de eliminar de Compras/Stock/Movimientos: se le indica que egreso y a donde volver, y se dispara su boton.
    function eliminar(idEgreso) {
        var nodo = document.getElementById("eliminarRegistroConfig");
        if (!nodo) return;

        var config = JSON.parse(nodo.getAttribute("data-config") || "{}");
        config.idRegistro = idEgreso;
        // Volver al listado con los mismos filtros (los cambios hechos sin recargar no estan en la direccion actual).
        config.urlRedireccion = (urls().listar || window.location.pathname) + "?" + $("#formFiltrosEgresos").serialize();
        nodo.setAttribute("data-config", JSON.stringify(config));

        $("#btnEliminarRegistro").trigger("click");
    }

    $(document)
        .off("click.egresosAtencion", ".egr-atencion")
        .on("click.egresosAtencion", ".egr-atencion", function () { abrirModal($(this)); })
        .off("click.egresosAtencionFecha", "#atnCambiarFecha")
        .on("click.egresosAtencionFecha", "#atnCambiarFecha", function () {
            $(this).addClass("d-none");
            $("#atnCampoFecha").removeClass("d-none");
            $("#atnFecha")
                .attr("min", actual ? actual.fechaEgresoIso : "")
                .attr("max", isoLocal(new Date()))
                .val(actual && actual.atencionIso ? actual.atencionIso : isoLocal(new Date()))
                .trigger("focus");
        })
        .off("click.egresosAtencionOk", "#atnOk")
        .on("click.egresosAtencionOk", "#atnOk", confirmar)
        .off("keydown.egresosAtencionFecha", "#atnFecha")
        .on("keydown.egresosAtencionFecha", "#atnFecha", function (e) {
            if (e.key === "Enter") {
                e.preventDefault();
                confirmar();
            }
        })
        .off("click.egresosAtencionQuitar", "#atnQuitar")
        .on("click.egresosAtencionQuitar", "#atnQuitar", prepararQuitar)
        // Enter confirma: el foco queda en OK apenas abre.
        .off("shown.bs.modal.egresosAtencion", "#modalAtencionEgreso")
        .on("shown.bs.modal.egresosAtencion", "#modalAtencionEgreso", function () { $("#atnOk").trigger("focus"); })
        .off("click.egresosHistorial", ".btn-historial-egreso")
        .on("click.egresosHistorial", ".btn-historial-egreso", function () { cargarHistorial($(this)); })
        .off("click.egresosEliminar", ".btn-eliminar-egreso")
        .on("click.egresosEliminar", ".btn-eliminar-egreso", function () { eliminar($(this).data("id")); });
})(window, window.jQuery);
