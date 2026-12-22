// Asistente de Nuevo movimiento: al abrir la pantalla pregunta origen y destino («Estás en ... / Vas a enviar mercadería a ...») y los deja
// puestos en los select #IdSucursalOrigen / #IdSucursalDestino de siempre, que se siguen pudiendo cambiar ahi. Se muestra una sola vez.
// Las reglas estan separadas de la pantalla para poder probarlas (WebCore.Tests/js/movimiento-asistente.test.js).
// Depende de: jQuery + modal de Bootstrap y Views/Movimientos/_AsistenteMovimiento.cshtml. Lo abre movimientos.js (initEdit).
(function (window) {
    'use strict';

    // ---- Reglas (sin pantalla). Los ids son texto, como el value de un <option>; '' = sin elegir. ----

    // Con exactamente dos sucursales el destino es siempre «la otra».
    function laOtra(ids, id) {
        if (ids.length !== 2 || ids.indexOf(id) < 0) return '';
        return ids[0] === id ? ids[1] : ids[0];
    }

    // Lo que se ve al abrir. `actual` = lo que ya traen los select de la pantalla. Con 3 o mas sucursales el destino va siempre sin elegir.
    function estadoInicial(ids, actual) {
        var origen = ids.indexOf(actual.origen) >= 0 ? actual.origen : '';
        return { origen: origen, destino: laOtra(ids, origen) };
    }

    // Cambio el origen: con dos sucursales se invierte el destino; con mas, el destino se vacia solo si quedo igual al origen nuevo.
    function cambiarOrigen(ids, estado, origen) {
        if (ids.length === 2) return { origen: origen, destino: laOtra(ids, origen) };
        return { origen: origen, destino: estado.destino === origen ? '' : estado.destino };
    }

    // Cambio el destino: con dos sucursales se invierte el origen; con mas, el origen no se toca.
    function cambiarDestino(ids, estado, destino) {
        if (ids.length === 2) return { origen: laOtra(ids, destino), destino: destino };
        return { origen: estado.origen, destino: destino };
    }

    // Destinos que se ofrecen: con dos, las dos (elegir la de origen invierte); con mas, todas menos la de origen.
    function destinosPosibles(ids, origen) {
        if (ids.length === 2) return ids.slice();
        return ids.filter(function (id) { return id !== origen; });
    }

    // null si se puede confirmar; si no, que campo falta y el texto para mostrar.
    function validar(estado) {
        if (!estado.origen) return { campo: 'origen', texto: 'Elegí en qué sucursal estás.' };
        if (!estado.destino) return { campo: 'destino', texto: 'Elegí a qué sucursal vas a enviar la mercadería.' };
        if (estado.origen === estado.destino) return { campo: 'destino', texto: 'El destino tiene que ser otra sucursal.' };
        return null;
    }

    // ---- Pantalla ----

    // Sucursales que ofrece un select de la pantalla (sin el «Seleccione...», que vale 0).
    function leerSucursales($select) {
        return $select.find('option').map(function () {
            return { id: String(this.value), nombre: this.text };
        }).get().filter(function (s) { return parseInt(s.id, 10) > 0; });
    }

    // Vuelve a armar un select del asistente. El renglon «Elegí la sucursal…» esta solo mientras no haya nada elegido.
    function llenar($select, sucursales, ids, elegido) {
        $select.empty();
        if (!elegido) $select.append(new window.Option('Elegí la sucursal…', '', true, true));
        sucursales.forEach(function (s) {
            if (ids.indexOf(s.id) >= 0) $select.append(new window.Option(s.nombre, s.id, false, s.id === elegido));
        });
        $select.val(elegido);
    }

    // Abre el asistente. opciones.alCerrar se llama siempre al terminar (confirme o cierre con la X): la pantalla lleva el cursor a Codigo.
    // Devuelve false, sin mostrar nada, si no corresponde (la vista no trae el modal, o hay menos de dos sucursales).
    function abrir(opciones) {
        var $ = window.jQuery;
        var $modal = $('#modalAsistenteMovimiento');
        var $origenPantalla = $('#IdSucursalOrigen');
        var $destinoPantalla = $('#IdSucursalDestino');
        if (!$modal.length || !$origenPantalla.length || !$destinoPantalla.length) return false;

        var sucursales = leerSucursales($origenPantalla);
        var ids = sucursales.map(function (s) { return s.id; });
        if (ids.length < 2) return false;

        var $origen = $('#asistenteOrigen');
        var $destino = $('#asistenteDestino');
        var $error = $('#asistenteError');
        var $confirmar = $('#btnAsistenteConfirmar');
        var estado = estadoInicial(ids, { origen: String($origenPantalla.val() || '') });

        function pintar() {
            llenar($origen, sucursales, ids, estado.origen);
            llenar($destino, sucursales, destinosPosibles(ids, estado.origen), estado.destino);
            $error.text('');
        }

        // Pasa lo elegido a un select de la pantalla. El 'change' es el mismo que dispara el usuario: el panel Stock destino se entera solo.
        function pasarAPantalla($select, id) {
            if (String($select.val()) !== id) $select.val(id).trigger('change');
        }

        $origen.on('change', function () { estado = cambiarOrigen(ids, estado, this.value); pintar(); });
        $destino.on('change', function () { estado = cambiarDestino(ids, estado, this.value); pintar(); });

        $confirmar.on('click', function () {
            var falta = validar(estado);
            if (falta) {
                $error.text(falta.texto);
                (falta.campo === 'origen' ? $origen : $destino).trigger('focus');
                return;
            }
            pasarAPantalla($origenPantalla, estado.origen);
            pasarAPantalla($destinoPantalla, estado.destino);
            $modal.modal('hide');
        });

        // Los atajos de la pantalla (F10, *, +) escuchan en document y no miran si hay un modal: desde el asistente no tienen que llegar.
        $modal.on('keydown', function (e) { e.stopPropagation(); });

        // El cursor arranca en lo que falta elegir; si ya esta todo, en el boton (Enter confirma).
        $modal.one('shown.bs.modal', function () {
            var falta = validar(estado);
            (!falta ? $confirmar : (falta.campo === 'origen' ? $origen : $destino)).trigger('focus');
        });
        $modal.one('hidden.bs.modal', function () {
            if (opciones && typeof opciones.alCerrar === 'function') opciones.alCerrar();
        });

        pintar();
        $modal.modal('show');
        return true;
    }

    window.MovimientoAsistente = {
        abrir: abrir,
        reglas: {
            estadoInicial: estadoInicial,
            cambiarOrigen: cambiarOrigen,
            cambiarDestino: cambiarDestino,
            destinosPosibles: destinosPosibles,
            validar: validar
        }
    };
})(window);
