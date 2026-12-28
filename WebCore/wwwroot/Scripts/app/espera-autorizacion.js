/* Pantalla "Solicitud enviada" del login (2026-12-28, ver docs/DECISIONS.md): mientras esta abierta pregunta cada pocos segundos si
   el administrador ya resolvio el pedido (LoginController.EstadoAutorizacionDispositivo). Cuando lo resolvio recarga la pagina, y es
   el servidor el que muestra "Ya podes ingresar" o que lo rechazaron. No inicia sesion ni guarda nada.
   Usa: <p id="esperaAutorizacion" data-estado-url="..."> (Views/Login/DispositivoNoAutorizado.cshtml). */
(function (window, document) {
    'use strict';

    var SEGUNDOS_ENTRE_CONSULTAS = 5;
    var TEXTO_ESPERANDO = 'Si dejás abierta esta pantalla, te avisamos acá cuando esté aprobada.';
    // El pedido del login dura 30 minutos (VerificacionDispositivoStore.VidaPedido); la solicitud al administrador no vence.
    var TEXTO_VENCIDA = 'Esta pantalla ya no se actualiza sola, pero tu solicitud sigue en pie. Cuando tu administrador la apruebe, volvé al login e ingresá.';

    document.addEventListener('DOMContentLoaded', function () {
        var aviso = document.getElementById('esperaAutorizacion');
        if (!aviso) return;

        var url = aviso.getAttribute('data-estado-url');
        var terminado = false;
        var consultando = false;
        var temporizador = null;

        aviso.textContent = TEXTO_ESPERANDO;

        function programar() {
            window.clearTimeout(temporizador);
            if (!terminado) temporizador = window.setTimeout(consultar, SEGUNDOS_ENTRE_CONSULTAS * 1000);
        }

        function consultar() {
            if (terminado || consultando) return;
            consultando = true;
            window.fetch(url, { credentials: 'same-origin', cache: 'no-store' })
                .then(function (respuesta) {
                    if (!respuesta.ok) throw new Error('HTTP ' + respuesta.status);
                    return respuesta.json();
                })
                .then(function (datos) {
                    if (datos.estado === 'resuelta') {
                        terminado = true;
                        window.location.reload();
                    } else if (datos.estado === 'vencida') {
                        terminado = true;
                        aviso.textContent = TEXTO_VENCIDA;
                    }
                })
                .catch(function (error) {
                    // Sin conexion o servidor reiniciando: se vuelve a probar en la proxima vuelta.
                    console.warn('No se pudo consultar si autorizaron este dispositivo', error);
                })
                .then(function () {
                    consultando = false;
                    programar();
                });
        }

        // El navegador frena los temporizadores de una pestaña de fondo (y el celular, los de una app minimizada): al volver a
        // mirarla se consulta en el momento.
        document.addEventListener('visibilitychange', function () {
            if (!document.hidden) consultar();
        });

        programar();
    });
})(window, document);
