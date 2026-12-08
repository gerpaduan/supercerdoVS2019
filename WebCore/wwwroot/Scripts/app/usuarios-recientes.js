// Ranking de los últimos usuarios elegidos en esta PC (2026-12-08, pedido del usuario; ver docs/DECISIONS.md).
// Con la cuenta compartida de producción cada persona busca su nombre en una lista; quien más usa el sistema podía quedar
// al fondo y tenía que desplazarse. Las listas que lo usan muestran arriba a los últimos que confirmaron (el más reciente
// primero) y el resto en el orden que traían. Un solo ranking por PC, compartido por todas esas listas:
//   - la ventana de elegir usuario (seleccion-usuario.js): POS, «¿Quién está haciendo esto?» de Movimientos/Stock/Elaborados,
//     Marcar mi jornada y las autorizaciones con clave;
//   - el usuario que autoriza al eliminar un registro con la cuenta de producción (eliminar-registro.js);
//   - el POS sin conexión (pos-offline-app.js).
// Se guarda en el localStorage del navegador (= esa PC, mismo origen para todas las pantallas): solo ids de usuario, nunca claves.
// Sin dependencias. Lo cargan los parciales _ModalSeleccionUsuario.cshtml y _EliminarRegistro.cshtml y pos-offline.html.
// Tests: WebCore.Tests/js/usuarios-recientes.test.js.
(function (window) {
    'use strict';

    var CLAVE = 'carnisys-seleccion-usuario-recientes';
    // Tope de ids recordados: alcanza para el personal de un local y evita que crezca sin límite.
    var MAX = 30;

    // Id como entero positivo, o null si no lo es (los ids vienen del servidor como número y del DOM como texto).
    function idValido(id) {
        if (id === null || id === undefined) return null;
        var n = parseInt(id, 10);
        return n > 0 && String(n) === String(id).trim() ? n : null;
    }

    // Pura: devuelve los usuarios con los recientes primero (en el orden de idsRecientes) y el resto en su orden original.
    // usuarios: array de objetos con .id. No modifica el array recibido.
    function ordenar(usuarios, idsRecientes) {
        var posicion = {};
        (idsRecientes || []).forEach(function (id, i) {
            var n = idValido(id);
            if (n !== null && !Object.prototype.hasOwnProperty.call(posicion, n)) posicion[n] = i;
        });

        // Orden estable explícito (índice original como desempate): no depende del sort del navegador.
        return (usuarios || [])
            .map(function (u, i) {
                var n = u ? idValido(u.id) : null;
                var rango = n !== null && Object.prototype.hasOwnProperty.call(posicion, n) ? posicion[n] : -1;
                return { usuario: u, rango: rango, indice: i };
            })
            .sort(function (a, b) {
                var aReciente = a.rango >= 0, bReciente = b.rango >= 0;
                if (aReciente !== bReciente) return aReciente ? -1 : 1;
                if (aReciente && a.rango !== b.rango) return a.rango - b.rango;
                return a.indice - b.indice;
            })
            .map(function (x) { return x.usuario; });
    }

    // Pura: pone id al frente de la lista (sin duplicarlo), descarta datos basura y la corta en MAX. Con id inválido solo limpia.
    function agregar(idsRecientes, id) {
        var n = idValido(id);
        var vistos = {};
        var previos = (idsRecientes || []).map(idValido).filter(function (x) {
            if (x === null || x === n || vistos[x]) return false;
            vistos[x] = true;
            return true;
        });
        return (n === null ? previos : [n].concat(previos)).slice(0, MAX);
    }

    // Lee los ids guardados; ante cualquier dato roto o localStorage no disponible (modo privado, bloqueado por el
    // navegador) devuelve [] y las listas quedan en su orden de siempre.
    function leer() {
        try {
            if (!window.localStorage) return [];
            var crudo = window.localStorage.getItem(CLAVE);
            if (!crudo) return [];
            var ids = JSON.parse(crudo);
            return Array.isArray(ids) ? agregar(ids, null) : [];
        } catch (e) {
            console.warn('No se pudieron leer los últimos usuarios elegidos en esta PC', e);
            return [];
        }
    }

    // Anota al usuario como el último elegido. Llamarlo solo con la elección confirmada (clave validada, si se pidió).
    function registrar(id) {
        if (idValido(id) === null) return;
        try {
            if (!window.localStorage) return;
            window.localStorage.setItem(CLAVE, JSON.stringify(agregar(leer(), id)));
        } catch (e) {
            // No impide seguir: solo se pierde el orden por últimos elegidos.
            console.warn('No se pudo guardar el último usuario elegido en esta PC', e);
        }
    }

    // Atajo para las listas: ordena con lo guardado en esta PC.
    function ordenarConGuardados(usuarios) {
        return ordenar(usuarios, leer());
    }

    window.UsuariosRecientes = {
        ordenar: ordenar,
        agregar: agregar,
        leer: leer,
        registrar: registrar,
        ordenarConGuardados: ordenarConGuardados
    };
})(window);
