// Comportamiento de "¿Con qué código se vendió el faltante?" (AnalisisFaltante/Index): arma los selectores de cierres de la
// sucursal, alterna entre cierres y fechas libres, ajusta la unidad (kg / unidades) según el producto, pide el análisis por
// AJAX y abre/cierra el detalle de cada candidato. Las reglas NO están acá: el servidor calcula todo (Negocio.AnalisisFaltante)
// y devuelve el resultado ya armado (AnalisisFaltante/_Resultado). Depende de jQuery y de window.analisisFaltanteConfig.
// Ayuda: docs/11-manual-de-uso/pantallas/AnalisisFaltante.Index.md.
(function () {
    "use strict";

    var cfg = window.analisisFaltanteConfig || {};
    var $form = $("#formAnalisisFaltante");
    var $contenedor = $("#contenedorAnalisisFaltante");
    var $btn = $("#btnAnalizarFaltante");
    var $btnTexto = $btn.find(".btn-buscar-texto");
    var $sucursal = $("#afSucursal");
    var $desdeCierre = $("#afDesdeCierre"), $hastaCierre = $("#afHastaCierre");
    var $desdeLibre = $("#afDesdeLibre"), $hastaLibre = $("#afHastaLibre");
    var $fechasLibres = $("#afFechasLibres");
    var $producto = $("#afProducto");

    // ---- Cierres de la sucursal ----

    // Rearma los dos selectores con los cierres de la sucursal elegida: desde = anteúltimo, hasta = último (como Cierre Stock).
    function cargarCierres() {
        var idSucursal = String($sucursal.val());
        var cierres = (cfg.cierres || []).filter(function (c) { return String(c.s) === idSucursal; });
        $desdeCierre.empty();
        $hastaCierre.empty();
        cierres.forEach(function (c) {
            $desdeCierre.append($("<option>").val(c.v).text(c.t));
            $hastaCierre.append($("<option>").val(c.v).text(c.t));
        });
        if (cierres.length > 0) {
            $hastaCierre.val(cierres[0].v);
            $desdeCierre.val((cierres[1] || cierres[0]).v);
        }
    }

    function aplicarModoFechas() {
        var libres = $fechasLibres.is(":checked");
        $(".af-fecha-cierre").toggleClass("d-none", libres);
        $(".af-fecha-libre").toggleClass("d-none", !libres);
        $("label[for='afDesdeCierre']").text(libres ? "Desde" : "Desde (cierre)");
        $("label[for='afHastaCierre']").text(libres ? "Hasta" : "Hasta (cierre)");
        // Al pasar a fechas libres se arranca de los cierres elegidos, para no escribir todo de cero.
        if (libres) {
            if (!$desdeLibre.val() && $desdeCierre.val()) $desdeLibre.val(String($desdeCierre.val()).substring(0, 16));
            if (!$hastaLibre.val() && $hastaCierre.val()) $hastaLibre.val(String($hastaCierre.val()).substring(0, 16));
        }
    }

    // ---- Unidad del producto (kg o unidades) y pista del promedio por pieza ----

    function formatearKg(n) {
        return n.toLocaleString("es-AR", { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    }

    function aplicarUnidad() {
        var $op = $producto.find("option:selected");
        var pesable = String($op.data("pesable")) !== "false";
        var promedio = parseFloat($op.data("promedio")) || 0;
        var hayProducto = String($producto.val()) !== "0";

        $("#afCantidadEtiqueta").text(pesable ? "Kg que faltaron" : "Unidades que faltaron");
        $("#afGrupoMargenGramos").toggleClass("d-none", !pesable);
        $("#afGrupoMargenUnidades").toggleClass("d-none", pesable);
        $("#afCantidad").prop("disabled", !hayProducto);

        var pista = "";
        if (hayProducto && pesable) {
            if (promedio > 0) {
                var d = (cfg.desvioPorc || 25) / 100;
                pista = "Promedio por pieza: " + formatearKg(promedio) + " kg (± " + (cfg.desvioPorc || 25) + " % → "
                    + formatearKg(promedio * (1 - d)) + " a " + formatearKg(promedio * (1 + d)) + " kg por pieza).";
            } else {
                pista = "Este producto no tiene promedio por pieza cargado: no se marcan pesadas por peso de pieza.";
            }
        }
        $("#afPistaPromedio").text(pista);
    }

    // ---- Análisis ----

    function datosConsulta() {
        var libres = $fechasLibres.is(":checked");
        return {
            idSucursal: $sucursal.val(),
            desde: libres ? $desdeLibre.val() : $desdeCierre.val(),
            hasta: libres ? $hastaLibre.val() : $hastaCierre.val(),
            codigo: $producto.val(),
            kg: $("#afCantidad").val(),
            margenGramos: $("#afMargenGramos").val(),
            margenUnidades: $("#afMargenUnidades").val()
        };
    }

    function setBuscando(buscando) {
        $btn.prop("disabled", buscando || !cfg.disponible);
        $btnTexto.text(buscando ? "Analizando..." : "Analizar");
    }

    function analizar() {
        if (!cfg.disponible) return;
        // Hasta tiene que ser posterior a Desde (rango-fechas.js).
        if (window.RangoFechas && window.RangoFechas.frenar($form)) return;
        setBuscando(true);
        $.ajax({ url: cfg.buscarUrl, type: "GET", data: datosConsulta() })
            .done(function (html) {
                $contenedor.html(html);
            })
            .fail(function (xhr) {
                var mensaje = xhr && xhr.status === 403
                    ? "No tenés permiso para ver el stock."
                    : "No se pudo hacer el análisis. Probá de nuevo; si sigue fallando, avisá a soporte.";
                $contenedor.html($('<div class="alert alert-danger">').text(mensaje));
            })
            .always(function () {
                setBuscando(false);
            });
    }

    // Abre / cierra el detalle (líneas sospechosas) de un candidato.
    $contenedor.on("click", ".af-candidato", function (e) {
        if ($(e.target).closest("a").length) return;
        var $fila = $(this);
        var $detalle = $fila.next(".af-detalle");
        var abrir = $detalle.hasClass("d-none");
        $detalle.toggleClass("d-none", !abrir);
        $fila.toggleClass("af-abierto", abrir);
        $fila.attr("aria-expanded", abrir ? "true" : "false");
        $fila.find(".af-toggle i").toggleClass("fa-chevron-down", abrir).toggleClass("fa-chevron-right", !abrir);
    });
    $contenedor.on("keydown", ".af-candidato", function (e) {
        if (e.key === "Enter" || e.key === " ") { e.preventDefault(); $(this).trigger("click"); }
    });

    // Tocar un faltante del reparto lo analiza (producto y cantidad del balance).
    $contenedor.on("click", ".af-reparto-analizar", function (e) {
        e.preventDefault();
        var codigo = String($(this).data("codigo"));
        if ($producto.find("option[value='" + codigo + "']").length === 0) return;
        $producto.val(codigo);
        $("#afCantidad").val(String($(this).data("cantidad")));
        aplicarUnidad();
        analizar();
        window.scrollTo({ top: 0, behavior: "smooth" });
    });

    $form.on("submit", function (e) {
        e.preventDefault();
        analizar();
    });
    $sucursal.on("change", cargarCierres);
    $fechasLibres.on("change", aplicarModoFechas);
    $producto.on("change", aplicarUnidad);

    aplicarUnidad();
    if (cfg.analizarAlAbrir) analizar();
})();
