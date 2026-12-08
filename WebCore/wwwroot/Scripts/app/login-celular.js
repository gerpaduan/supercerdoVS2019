/* Login desde el celular (2026-12-08, pedido del usuario; ver docs/DECISIONS.md "Login desde el celular: huella automatica y
   ultimo usuario"). Tres cosas, SOLO cuando el navegador es un celular (en PCs y tablets, que suelen ser compartidas, nada cambia):
   1. Avisa al servidor (campo oculto RecordarUsuario) que recuerde el usuario despues de un ingreso correcto. La proxima vez el login
      muestra ese usuario y pide solo la clave; "Cambiar usuario" vuelve al campo de texto (ver LoginController.ArmarVistaLogin).
   2. Si el servidor marco la huella como automatica (data-huella-automatica: este navegador ya la uso y no se viene de un "Cerrar
      sesion" elegido), la pide sola al abrir la pantalla, sin tocar el boton (passkey.js). Si se cancela queda el formulario normal.
   3. "Cambiar usuario" del modo usuario recordado. Ese modo solo aparece si hay usuario recordado, que solo se guarda desde celulares.
   Se carga despues de passkey.js: los dos arrancan en DOMContentLoaded y este necesita el ingreso con huella ya armado. */
(function (window, document) {
    'use strict';

    // Lado corto de la pantalla (px CSS) por debajo del cual el equipo cuenta como celular: los telefonos estan entre ~320 y ~480,
    // las tablets arrancan en ~600 (iPad mini: 744).
    var LADO_CORTO_MAXIMO_CELULAR = 600;

    // true si el navegador corre en un celular: pantalla tactil sin mouse ni trackpad y pantalla chica. Una tablet (pantalla
    // grande) o una PC con pantalla tactil (tiene mouse) dan false.
    function esCelular(win) {
        var mm = win.matchMedia;
        if (typeof mm !== 'function') return false;
        var tactilSinMouse = mm.call(win, '(pointer: coarse)').matches && !mm.call(win, '(any-pointer: fine)').matches;
        var pantalla = win.screen || {};
        var ladoCorto = Math.min(pantalla.width || 0, pantalla.height || 0);
        return tactilSinMouse && ladoCorto > 0 && ladoCorto < LADO_CORTO_MAXIMO_CELULAR;
    }

    window.LoginCelular = { esCelular: esCelular };

    // "Cambiar usuario": se oculta el usuario recordado y se habilita el campo de texto. El oculto con el usuario recordado se
    // deshabilita para que el POST mande lo tipeado. La cookie no se borra: el proximo ingreso correcto la reemplaza.
    function prepararCambiarUsuario() {
        var boton = document.getElementById('btnCambiarUsuario');
        var recordado = document.getElementById('campoUsuarioRecordado');
        var campoTexto = document.getElementById('campoUsuarioTexto');
        var valorRecordado = document.getElementById('UsuarioRecordadoValor');
        if (!boton || !recordado || !campoTexto || !valorRecordado) return;
        var texto = campoTexto.querySelector('input');
        if (!texto) return;

        boton.addEventListener('click', function () {
            recordado.hidden = true;
            campoTexto.hidden = false;
            valorRecordado.disabled = true;
            texto.disabled = false;
            texto.value = '';
            texto.focus();
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        prepararCambiarUsuario();

        var celular = esCelular(window);
        var recordar = document.getElementById('RecordarUsuario');
        if (recordar) recordar.value = celular ? 'true' : 'false';
        if (!celular) return;

        var huella = document.getElementById('passkeyLogin');
        if (huella && huella.getAttribute('data-huella-automatica') === 'true' && window.CarniSysPasskey
            && typeof window.CarniSysPasskey.ingresarAutomatico === 'function') {
            window.CarniSysPasskey.ingresarAutomatico();
        }
    });
})(window, document);
