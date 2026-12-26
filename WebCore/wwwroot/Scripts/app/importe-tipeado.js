// Lee un importe escrito a mano en formato argentino, donde el punto puede ser de miles: "50.000" son cincuenta mil, no 50.
// Lo usa el modal de cierre de caja (CajasAbiertas.cshtml). Sin dependencias. No usar con numeros que manda el servidor
// ("48.375" con punto decimal): esos no los escribio una persona.
(function (window) {
    'use strict';

    // Saca lo que no puede ser parte de un importe (letras, $, espacios). No mueve ni cambia puntos y comas: el que escribe ve
    // lo que escribio, y leer() decide que significa.
    function limpiar(texto) {
        var v = String(texto == null ? '' : texto).replace(/[^\d,.\-]/g, '');
        return (v.charAt(0) === '-' ? '-' : '') + v.replace(/-/g, '');
    }

    // Numero que representa el texto, o NaN si esta vacio o no se entiende (ej. "1.50.000").
    //  - Con coma: la coma es el decimal y los puntos son de miles ("50.000,50", "50000,5").
    //  - Sin coma, puntos cada 3 cifras: son de miles ("50.000", "1.250.000").
    //  - Sin coma, un solo punto en otro lugar: es el decimal ("1234.5", "0.500"), como escribe el teclado numerico.
    function leer(texto) {
        var v = limpiar(texto);
        var signo = v.charAt(0) === '-' ? -1 : 1;
        if (signo < 0) v = v.substring(1);
        if (!/\d/.test(v)) return NaN;

        if (/^(\d*|[1-9]\d{0,2}(\.\d{3})+),\d*$/.test(v)) return signo * Number(v.replace(/\./g, '').replace(',', '.'));
        if (/^[1-9]\d{0,2}(\.\d{3})+$/.test(v)) return signo * Number(v.replace(/\./g, ''));
        if (/^\d*\.?\d*$/.test(v)) return signo * Number(v);
        return NaN;
    }

    window.ImporteTipeado = { limpiar: limpiar, leer: leer };
})(window);
