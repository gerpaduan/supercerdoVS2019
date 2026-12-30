/* Sucursal del panel: la pastilla de la barra (lista desplegable, 2026-12-30) y el modal que se abre solo al ingresar (#modalSucursales, 2026-09-07).
   Las dos cambian la sucursal del USUARIO (Login/CambiarSucursal, vale para todas sus pestañas y PC) y despues recargan la pantalla: antes el nombre
   cambiaba y los datos seguian siendo de la sucursal anterior. Si hay algo cargado sin guardar, primero se avisa.
   Si la sucursal cambio desde otra pestaña o PC, la pastilla muestra la verdadera y se ofrece actualizar la pantalla (no se recarga sola).
   Config: window.SucursalPanelConfig {idSucursal, urlCambiar, urlEstado} (la arma _Layout.cshtml). Depende de jQuery, SweetAlert2 y sucursal-estado.js.
   Decision: docs/DECISIONS.md (2026-12-30, «Sucursal siempre a la vista»). */
(function (window, $) {
    'use strict';

    var cfg = window.SucursalPanelConfig;
    if (!cfg) return;

    // Nombre de la sucursal recien elegida: sobrevive a la recarga para mostrar «Ahora estás en X».
    var CLAVE_AVISO = 'carnisys-sucursal-recien-elegida';
    var TOAST_MS = 2500;
    // Sucursal de los datos que muestra esta pagina (0 = usuario sin sucursal) y la que tiene ahora el usuario: difieren si la cambio en otro lado.
    var idPagina = Number(cfg.idSucursal) || 0;
    var idActual = idPagina;
    var cambiando = false;
    var avisoAbierto = false;   // el cartel «Ahora estás en …» de un cambio hecho en otro lado

    function nombreActual() {
        return $('#lblSucursalActual').text().trim();
    }

    function toast(icono, texto) {
        if (!window.Swal) return;
        window.Swal.fire({ toast: true, position: 'top-end', icon: icono, title: texto, showConfirmButton: false, timer: TOAST_MS, timerProgressBar: true });
    }

    // Ventanas con algo cargado sin guardar: esta pagina y las pantallas que tenga adentro (paneles de la pantalla dividida, modales con iframe).
    function ventanasSinGuardar() {
        var ventanas = [window];
        Array.prototype.forEach.call(document.querySelectorAll('iframe'), function (marco) {
            if (marco.contentWindow) ventanas.push(marco.contentWindow);
        });
        return ventanas.filter(function (ventana) {
            try { return ventana.__protegerSalida === true; } catch (e) { return false; /* otro origen: no es una pantalla de CarniSys */ }
        });
    }

    // Vuelve a pedir la pantalla. No se usa reload(): si la pagina salio de un formulario enviado, el navegador preguntaria si reenviarlo.
    function recargar() {
        ventanasSinGuardar().forEach(function (ventana) { ventana.__protegerSalida = false; });
        // La pantalla dividida guarda lo cargado en sus paneles para devolverlo al recargar: aca el usuario eligio perderlo.
        if (window.PantallaDividida && typeof window.PantallaDividida.descartarCargas === 'function') window.PantallaDividida.descartarCargas();
        window.location.replace(window.location.pathname + window.location.search);
    }

    function cambiar(id, nombre) {
        if (cambiando) return;
        cambiando = true;
        $.post(cfg.urlCambiar, { idSucursal: id }).done(function (resp) {
            if (!resp || !resp.ok) {
                cambiando = false;
                window.Swal.fire({ icon: 'error', title: 'No se pudo cambiar la sucursal', text: (resp && resp.msg) || 'Probá de nuevo.' });
                return;
            }
            try { window.sessionStorage.setItem(CLAVE_AVISO, resp.sucursalNombre || nombre); } catch (e) { console.warn('[sucursal] sin sessionStorage: se cambia sin el aviso final', e); }
            window.SucursalEstado.anunciarCambio();
            recargar();
        }).fail(function () {
            cambiando = false;
            window.Swal.fire({ icon: 'error', title: 'No se pudo cambiar la sucursal', text: 'Revisá la conexión y probá de nuevo.' });
        });
    }

    // Cambio pedido por el usuario. Con algo sin guardar pregunta antes; el foco queda en «Seguir en …».
    function pedirCambio(id, nombre) {
        if (!ventanasSinGuardar().length) {
            cambiar(id, nombre);
            return;
        }
        var actual = nombreActual();
        window.Swal.fire({
            icon: 'warning',
            title: 'Tenés una carga sin guardar',
            text: 'Si cambiás a ' + nombre + ', la pantalla se recarga y se pierde lo que cargaste en ' + actual + '.',
            showCancelButton: true,
            confirmButtonText: 'Cambiar igual',
            cancelButtonText: 'Seguir en ' + actual,
            reverseButtons: true,
            focusCancel: true,
            customClass: { popup: 'swal-salir-seguro' }
        }).then(function (r) { if (r.isConfirmed) cambiar(id, nombre); });
    }

    // ---- Lista de la barra ----
    $(document).on('click', '.js-elegir-sucursal', function () {
        var id = Number($(this).attr('data-id'));
        if (id !== idActual) pedirCambio(id, $(this).attr('data-nombre'));
        else if (idActual !== idPagina) actualizarPantalla();
        // si no, «Estás acá»: solo se cierra la lista
    });

    // ---- Modal que se abre al ingresar ----
    $(document).on('click', '.btnSucursal', function () {
        var id = Number($(this).attr('data-id'));
        var nombre = $(this).attr('data-nombre');
        $('#modalSucursales').modal('hide');
        if (id === idActual) toast('info', 'Seguís en ' + nombre + '.');
        else pedirCambio(id, nombre);
    });

    $(document).on('click', '#lnkContinuarSucursalActual', function (e) {
        e.preventDefault();
        $('#modalSucursales').modal('hide');
        toast('info', 'Seguís en ' + nombreActual() + '.');
    });

    // ---- Despues de recargar ----
    $(function () {
        var nombre = null;
        try {
            nombre = window.sessionStorage.getItem(CLAVE_AVISO);
            window.sessionStorage.removeItem(CLAVE_AVISO);
        } catch (e) { console.warn('[sucursal] sin sessionStorage', e); }
        if (nombre) toast('success', 'Ahora estás en ' + nombre + '.');
    });

    // ---- La cambiaron desde otra pestaña o PC ----
    // La pastilla pasa a decir la verdadera (es donde se guardaria lo que se cargue) y se ofrece actualizar: los datos a la vista son de la anterior.
    function actualizarPantalla() {
        if (ventanasSinGuardar().length && typeof window.confirmarSalidaSinGuardar === 'function') window.confirmarSalidaSinGuardar(recargar);
        else recargar();
    }

    function alRecibirEstado(estado) {
        if (cambiando || estado.id === idActual) return;
        if (window.Swal.isVisible() && !avisoAbierto) return;   // hay otro cartel abierto: se vuelve a mirar en la proxima consulta
        idActual = estado.id;
        $('#lblSucursalActual').text(estado.nombre || 'Sin sucursal');
        $('.js-elegir-sucursal').each(function () { $(this).toggleClass('es-actual', Number($(this).attr('data-id')) === idActual); });
        if (avisoAbierto) window.Swal.close();
        if (idActual === idPagina) return;   // volvio a la de esta pantalla: los datos a la vista son los correctos
        avisoAbierto = true;
        window.Swal.fire({
            toast: true,
            position: 'top-end',
            icon: 'warning',
            title: 'Ahora estás en ' + estado.nombre,
            text: 'La sucursal se cambió desde otra pestaña o PC. Actualizá para ver sus datos.',
            confirmButtonText: 'Actualizar',
            showCancelButton: true,
            cancelButtonText: 'Después'
        }).then(function (r) {
            avisoAbierto = false;
            if (r.isConfirmed) actualizarPantalla();
        });
    }

    window.SucursalEstado.vigilar({ urlEstado: cfg.urlEstado, segundos: 0, alRecibir: alRecibirEstado });
})(window, window.jQuery);
