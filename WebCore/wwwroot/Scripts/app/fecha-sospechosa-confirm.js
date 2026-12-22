// Aviso cuando la fecha que se esta guardando esta a un mes o mas de hoy (probable error de tipeo en el año o el mes;
// 2026-12-21, ver docs/DECISIONS.md). El servidor decide (Negocio/FechaSospechosa.cs) y responde
//   { ok:false, requiereConfirmacion:true, tipoConfirmacion:'fechaSospechosa', fecha:'yyyy-MM-dd', mensaje }
// (WebCore/Helpers/FechaSospechosaRespuesta.cs). La pantalla llama a FechaSospechosaConfirm.manejar(resp, reenviar, corregir)
// ANTES de tratar la respuesta como error: con "Guardar igual" se llama a reenviar(fecha) y la pantalla vuelve a mandar el
// formulario con FechaConfirmada = fecha. Con "Corregir fecha" o Escape no se guarda nada y se llama a corregir().
(function (window) {
    'use strict';

    function esConfirmacion(resp) {
        return !!(resp && resp.requiereConfirmacion && resp.tipoConfirmacion === 'fechaSospechosa');
    }

    // Devuelve true si `resp` era este aviso; false si la pantalla debe seguir con su manejo normal.
    function manejar(resp, reenviar, corregir) {
        if (!esConfirmacion(resp)) return false;

        window.Swal.fire({
            icon: 'warning',
            title: 'Revisá la fecha',
            text: resp.mensaje,
            // "Guardar igual" es el boton de denegar y no el de cancelar: asi Escape y Enter nunca guardan la fecha dudosa.
            confirmButtonText: 'Corregir fecha',
            showDenyButton: true,
            denyButtonText: 'Guardar igual',
            denyButtonColor: '#6c757d',
            // El foco lo pone corregir() en el campo de fecha.
            returnFocus: false
        }).then(function (r) {
            if (r && r.isDenied) reenviar(resp.fecha);
            else if (typeof corregir === 'function') corregir();
        });

        return true;
    }

    var api = { manejar: manejar, esConfirmacion: esConfirmacion };
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
    window.FechaSospechosaConfirm = api;
})(typeof window !== 'undefined' ? window : globalThis);
