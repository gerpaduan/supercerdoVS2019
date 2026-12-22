// "Últimos cargados" en los listados (2026-12-22, ver docs/DECISIONS.md y Views/Shared/_UltimosCargadosBotones.cshtml).
// Al cambiar de vista se lleva los filtros elegidos; en "Últimos cargados" apaga Desde y Hasta y agrega recientes=true al
// formulario, para que Buscar y los filtros que se envían solos se queden en la misma vista.
(function (root) {
    'use strict';

    // pares: [nombre, valor] del formulario. Los vacíos no viajan.
    function armarUrl(ruta, pares, recientes) {
        var params = new URLSearchParams();
        pares.forEach(function (par) {
            if (par[0] === 'recientes' || typeof par[1] !== 'string' || par[1] === '') return;
            params.append(par[0], par[1]);
        });
        if (recientes) params.set('recientes', 'true');
        var filtros = params.toString();
        return filtros ? ruta + '?' + filtros : ruta;
    }

    if (typeof module !== 'undefined' && module.exports) module.exports = { armarUrl: armarUrl };
    if (!root || !root.document) return;

    var document = root.document;
    var botones = document.querySelector('[data-uc-form]');
    var form = botones && document.querySelector(botones.getAttribute('data-uc-form'));
    if (!form) return;

    botones.addEventListener('click', function (evento) {
        var enlace = evento.target.closest('a[data-uc-recientes]');
        // Con Ctrl o el botón del medio se abre en otra pestaña: sigue el enlace, ya con los filtros puestos.
        if (!enlace) return;
        enlace.href = armarUrl(root.location.pathname, Array.from(new FormData(form).entries()), enlace.getAttribute('data-uc-recientes') === '1');
        if (!evento.ctrlKey && !evento.metaKey && !evento.shiftKey && root.ModalRequestLoading && root.ModalRequestLoading.trackNavigation) {
            root.ModalRequestLoading.trackNavigation('Cargando solicitud...');
        }
    });

    if (document.currentScript.getAttribute('data-uc-activo') !== '1') return;

    var campo = document.createElement('input');
    campo.type = 'hidden';
    campo.name = 'recientes';
    campo.value = 'true';
    form.appendChild(campo);

    form.querySelectorAll('[name="fechaDesde"], [name="fechaHasta"], [name="desde"], [name="hasta"]').forEach(function (fecha) {
        var grupo = fecha.closest('.form-group') || fecha;
        grupo.classList.add('uc-fecha-apagada');
        grupo.querySelectorAll('input, select, button').forEach(function (control) { control.tabIndex = -1; });
    });
})(typeof window !== 'undefined' ? window : null);
