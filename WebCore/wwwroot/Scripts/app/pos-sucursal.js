/* Sucursal en el punto de venta y el punto de expendio (2026-12-30). Ahi se VE pero no se cambia: la venta queda atada a la sucursal con la que se abrio.
   1) Boton «Salir del punto de venta» del globo que se abre al tocar el nombre de la sucursal (cierra esta ventana y muestra Inicio).
   2) Franja de aviso cuando la sucursal del usuario cambio desde otra pestaña o PC (pasa con cuentas compartidas): el servidor va a rechazar el guardado
      (VentasController.FinalizarVenta y PuntosExpendioController.FinalizarPOS), asi que se avisa antes. «Volver a X» la repone sin tocar el carrito.
   Config: window.PosSucursalConfig (la arma _LayoutPOS.cshtml). Depende de sucursal-estado.js y pos-ventana-unica.js.
   Decision: docs/DECISIONS.md (2026-12-30, «Sucursal siempre a la vista»). */
(function (window, document) {
    'use strict';

    var cfg = window.PosSucursalConfig;
    if (!cfg) return;

    // ---- 1) Salir desde el globo ----
    var botonSalir = document.getElementById('btnSalirDesdeSucursal');
    function salir() { window.POSVentanaUnica.salirAInicio(cfg.urlInicio); }

    // El punto de venta ya pregunta solo al cerrarse con una venta en curso (pos-cart.js); el expendio tiene ese cartel apagado a proposito
    // (deshabilitarAvisoSalida en punto-expendio-pos.js), asi que se pregunta aca antes de perder lo cargado.
    function hayExpendioSinGuardar() {
        return !!cfg.preguntarAlSalir && !!window.POSState && window.POSState.getLineas().some(function (linea) { return linea && !linea.anulado; });
    }

    if (botonSalir) {
        botonSalir.addEventListener('click', function () {
            if (!hayExpendioSinGuardar()) { salir(); return; }
            window.Swal.fire({
                icon: 'warning',
                title: 'Tenés un expendio sin guardar',
                text: 'Si salís se pierde lo que cargaste.',
                showCancelButton: true,
                confirmButtonText: 'Salir igual',
                cancelButtonText: 'Seguir acá',
                reverseButtons: true,
                focusCancel: true,
                customClass: { popup: 'swal-salir-seguro' }
            }).then(function (r) { if (r.isConfirmed) salir(); });
        });
    }

    // ---- 2) Aviso de sucursal cambiada ----
    var aviso = document.getElementById('posAvisoSucursal');
    var texto = document.getElementById('posAvisoSucursalTexto');
    var botonVolver = document.getElementById('btnVolverSucursalPOS');
    if (!aviso || !texto || !botonVolver || !window.SucursalEstado || !(cfg.idSucursal > 0)) return;

    function alRecibirEstado(estado) {
        var cambiada = estado.id !== cfg.idSucursal;
        if (cambiada) texto.textContent = cfg.avisoCambio.replace('{actual}', estado.nombre || 'otra sucursal');
        aviso.hidden = !cambiada;
    }

    function avisarError() {
        window.Swal.fire({ icon: 'error', title: 'No se pudo volver a ' + cfg.nombre, text: 'Revisá la conexión y probá de nuevo.' });
    }

    botonVolver.addEventListener('click', function () {
        botonVolver.disabled = true;
        window.fetch(cfg.urlCambiar, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8', 'X-Requested-With': 'XMLHttpRequest' },
            body: 'idSucursal=' + encodeURIComponent(cfg.idSucursal)
        }).then(function (r) {
            return r.ok ? r.json() : null;
        }).then(function (resp) {
            if (!resp || resp.ok !== true) { avisarError(); return; }
            aviso.hidden = true;
            window.SucursalEstado.anunciarCambio();
        }).catch(function (e) {
            console.warn('[pos-sucursal] no se pudo volver a la sucursal del POS', e);
            avisarError();
        }).then(function () { botonVolver.disabled = false; });
    });

    window.SucursalEstado.vigilar({
        urlEstado: cfg.urlEstado,
        segundos: cfg.segundos,
        // Mismo criterio que pos-caja-vigilante.js: nada mientras se esta guardando.
        puedeConsultar: function () { return window.POSFinalizandoVenta !== true; },
        alRecibir: alRecibirEstado
    });
})(window, document);
