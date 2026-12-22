/* Fecha que propone "Agregar periodo" en Reportes (2026-12-22, ver docs/DECISIONS.md). Lo usa reportes.js; va en un
   archivo aparte para poder probarlo (WebCore.Tests/js/reportes-periodos.test.js). */
(function (root) {
    'use strict';

    var MS_POR_DIA = 24 * 60 * 60 * 1000;

    // inicio: comienzo del periodo ya elegido (el principal o el ultimo comparativo). duracionMs: de desde a hasta.
    // Devuelve el inicio del periodo anterior: misma hora, retrocediendo los dias enteros justos para que termine antes
    // de `inicio`. El minuto final entra en el reporte, por eso terminar a la misma hora en que empieza el otro ya se pisa.
    // Sin fecha o sin duracion valida devuelve null.
    function inicioAnterior(inicio, duracionMs) {
        if (!inicio || isNaN(inicio.getTime()) || !(duracionMs > 0)) return null;

        var dias = Math.floor(duracionMs / MS_POR_DIA) + 1;
        var anterior = new Date(inicio.getTime());
        anterior.setDate(anterior.getDate() - dias);
        return anterior;
    }

    var api = { inicioAnterior: inicioAnterior };
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
    if (root) root.ReportesPeriodos = api;
})(typeof window !== 'undefined' ? window : null);
