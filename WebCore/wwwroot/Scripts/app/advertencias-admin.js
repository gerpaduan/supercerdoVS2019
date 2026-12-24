// Campana de notificaciones del admin + detalle/revision de advertencias (ventas en curso interrumpidas y
// "productos pesados sin agregar"). Solo se carga con Postgres, para el admin y para quien puede modificar
// presupuestos (que solo recibe los presupuestos por vencer o vencidos; aca se extienden o se descartan). Ver _Layout.cshtml y
// docs/DECISIONS.md "Ventas en curso: borrador en servidor y advertencias del POS").
//
// Depende de window.AdvertenciasAdminConfig (URLs) y de Bootstrap 5 (dropdown/modal). Usa delegacion de
// eventos porque el detalle se inserta con innerHTML (los scripts de un parcial cargado asi no corren).
// Todo texto que viene del servidor se pinta con textContent (nunca innerHTML) para no abrir XSS.
(function (window, document) {
    'use strict';

    var cfg = window.AdvertenciasAdminConfig;
    if (!cfg) return;

    function token() {
        var input = document.querySelector('#advertenciasAntiForgery input[name="__RequestVerificationToken"]')
            || document.querySelector('input[name="__RequestVerificationToken"]');
        return input ? input.value : '';
    }

    function postJson(url, body) {
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token() },
            body: JSON.stringify(body || {})
        }).then(function (r) { return r.json(); });
    }

    // "Atender" recibe el id como formulario (int id), no como JSON.
    function postFormulario(url, campos) {
        var datos = new URLSearchParams();
        Object.keys(campos).forEach(function (k) { datos.append(k, String(campos[k])); });
        datos.append('__RequestVerificationToken', token());
        return fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
            body: datos.toString()
        }).then(function (r) { return r.json(); });
    }

    // ------------------------------------------------------------------------------------------
    // Campana
    // ------------------------------------------------------------------------------------------

    // Avisos visibles por grupo antes de "Ver mas". Los de "Para decidir" se muestran todos: son los que esperan respuesta.
    var VISIBLES_POR_GRUPO = 3;
    var gruposDesplegados = {};
    var ultimoPintado = '';
    var ultimosDatos = null;

    // Crea un elemento con clase y texto (siempre textContent: ver cabecera).
    function crear(etiqueta, clase, texto) {
        var el = document.createElement(etiqueta);
        if (clase) el.className = clase;
        if (texto) el.textContent = texto;
        return el;
    }

    function crearIcono(clase) {
        // Solo un nombre de icono: el valor va a className.
        var el = crear('i', 'fas ' + (/^fa-[a-z-]+$/.test(clase || '') ? clase : 'fa-bell'));
        el.setAttribute('aria-hidden', 'true');
        return el;
    }

    function crearAviso(n) {
        var fila = crear('div', 'campana-aviso');
        var enlace = crear('a', 'campana-aviso-enlace js-abrir-detalle-advertencia');
        enlace.href = '#';
        enlace.setAttribute('data-url', n.detalleUrl || '');
        enlace.title = n.fecha || '';

        var circulo = crear('span', 'campana-icono');
        circulo.appendChild(crearIcono(n.icono));
        enlace.appendChild(circulo);

        var cuerpo = crear('span', 'campana-cuerpo');
        var cabecera = crear('span', 'campana-aviso-cabecera');
        cabecera.appendChild(crear('span', 'campana-aviso-titulo', n.titulo));
        if (n.fechaCorta) cabecera.appendChild(crear('span', 'campana-aviso-fecha', n.fechaCorta));
        cuerpo.appendChild(cabecera);
        cuerpo.appendChild(crear('span', 'campana-aviso-mensaje', n.mensaje));
        enlace.appendChild(cuerpo);
        fila.appendChild(enlace);

        // Los botones van fuera del enlace: un control dentro de otro no se puede usar con teclado.
        if (n.esPresupuesto) {
            var acciones = crear('div', 'campana-acciones');
            var extender = crear('button', 'btn btn-sm btn-success js-abrir-detalle-advertencia', 'Extender');
            extender.type = 'button';
            extender.setAttribute('data-url', n.detalleUrl || '');
            var descartar = crear('button', 'btn btn-sm btn-outline-secondary js-descartar-presupuesto', 'Descartar');
            descartar.type = 'button';
            descartar.setAttribute('data-id', n.id);
            descartar.setAttribute('data-titulo', n.titulo || '');
            acciones.appendChild(extender);
            acciones.appendChild(descartar);
            fila.appendChild(acciones);
        }
        return fila;
    }

    function crearGrupo(g) {
        var items = g.items || [];
        var seccion = crear('section', 'campana-grupo campana-' + g.clave);
        var titulo = crear('div', 'campana-grupo-titulo');
        titulo.appendChild(crearIcono(g.icono));
        titulo.appendChild(crear('span', '', g.titulo));
        titulo.appendChild(crear('span', 'campana-grupo-total', String(g.total)));
        seccion.appendChild(titulo);

        var todos = g.clave === 'decidir' || gruposDesplegados[g.clave];
        var visibles = todos ? items : items.slice(0, VISIBLES_POR_GRUPO);
        visibles.forEach(function (n) { seccion.appendChild(crearAviso(n)); });

        if (visibles.length < items.length) {
            var mas = crear('button', 'campana-ver-mas js-campana-ver-mas', 'Ver ' + (g.total - visibles.length) + ' más');
            mas.type = 'button';
            mas.setAttribute('data-grupo', g.clave);
            seccion.appendChild(mas);
        } else if (g.total > items.length) {
            seccion.appendChild(crear('div', 'campana-tope', 'Se muestran los ' + items.length + ' más recientes de ' + g.total + '.'));
        }
        return seccion;
    }

    function pintarCampana(data) {
        var contador = document.getElementById('campanaContador');
        var lista = document.getElementById('campanaLista');
        if (!contador || !lista) return;

        // Se consulta cada minuto: si no cambio nada no se redibuja, para no mover la lista ni quitar el foco.
        var firma = JSON.stringify([data, gruposDesplegados]);
        if (firma === ultimoPintado) return;
        ultimoPintado = firma;
        ultimosDatos = data;

        var pendientes = (data && data.pendientes) || 0;
        contador.textContent = pendientes > 99 ? '99+' : String(pendientes);
        contador.classList.toggle('d-none', pendientes === 0);
        var total = document.getElementById('campanaTotal');
        if (total) {
            total.textContent = contador.textContent + (pendientes === 1 ? ' pendiente' : ' pendientes');
            total.classList.toggle('d-none', pendientes === 0);
        }

        var desplazamiento = lista.scrollTop;
        lista.textContent = '';
        var grupos = (data && data.grupos) || [];
        if (!grupos.length) {
            lista.appendChild(crear('div', 'px-3 py-2 text-muted small', 'No hay notificaciones pendientes.'));
            return;
        }
        grupos.forEach(function (g) { lista.appendChild(crearGrupo(g)); });
        lista.scrollTop = desplazamiento;
    }

    // El desplegable no se cierra con los clics de adentro ("Ver mas"): se cierra a mano al abrir un detalle.
    function cerrarCampana() {
        var boton = document.getElementById('campanaNotificaciones');
        var desplegable = boton && window.bootstrap.Dropdown.getInstance(boton);
        if (desplegable) desplegable.hide();
    }

    // "Descartar" desde la lista: no se puede deshacer desde la pantalla, por eso se confirma.
    function descartarPresupuesto(boton) {
        var id = boton.getAttribute('data-id');
        cerrarCampana();
        window.Swal.fire({
            icon: 'question',
            title: '¿Descartar el aviso?',
            text: boton.getAttribute('data-titulo') + ': no te va a aparecer más, aunque después se extienda. A los demás usuarios les sigue apareciendo.',
            showCancelButton: true,
            confirmButtonText: 'Descartar',
            cancelButtonText: 'Cancelar'
        }).then(function (r) {
            if (!r.isConfirmed) return;
            postFormulario(cfg.descartarPresupuestoUrl, { id: id }).then(function (resp) {
                actualizarCampana();
                if (!resp || !resp.ok) window.Swal.fire('No se pudo guardar', (resp && resp.msg) || 'Probá de nuevo.', 'error');
            }).catch(function () {
                window.Swal.fire('No se pudo guardar', 'Probá de nuevo.', 'error');
            });
        });
    }

    function actualizarCampana() {
        if (!cfg.resumenUrl) return Promise.resolve();
        return fetch(cfg.resumenUrl, { credentials: 'same-origin', cache: 'no-store' })
            .then(function (r) { return r.ok ? r.json() : null; })
            .then(function (data) { if (data && data.ok) pintarCampana(data); })
            .catch(function () { /* la campana es informativa: si falla la consulta se reintenta en el proximo ciclo */ });
    }

    // ------------------------------------------------------------------------------------------
    // Detalle en modal
    // ------------------------------------------------------------------------------------------

    function abrirDetalle(url) {
        var modalEl = document.getElementById('modalAdvertenciaDetalle');
        var body = document.getElementById('modalAdvertenciaDetalleBody');
        if (!modalEl || !body || !url) return;

        body.textContent = 'Cargando...';
        var modal = window.bootstrap.Modal.getOrCreateInstance(modalEl);
        modal.show();

        fetch(url, { credentials: 'same-origin', cache: 'no-store' })
            .then(function (r) {
                if (!r.ok) throw new Error('HTTP ' + r.status);
                return r.text();
            })
            .then(function (html) { body.innerHTML = html; })
            .catch(function () { body.textContent = 'No se pudo cargar el detalle.'; });
    }
    window.abrirDetalleAdvertencia = abrirDetalle;

    function cerrarDetalle() {
        var modalEl = document.getElementById('modalAdvertenciaDetalle');
        if (!modalEl) return;
        var modal = window.bootstrap.Modal.getInstance(modalEl);
        if (modal) modal.hide();
    }

    // ------------------------------------------------------------------------------------------
    // Presupuesto por vencer o vencido: elegir dias y extender, o descartar el aviso
    // ------------------------------------------------------------------------------------------

    // Dias escritos si son un entero entre 1 y el maximo; 0 si no.
    function diasExtension(panel) {
        var texto = panel.querySelector('.js-dias-extension-valor').value.trim();
        var dias = /^\d+$/.test(texto) ? parseInt(texto, 10) : 0;
        return dias <= parseInt(panel.getAttribute('data-max'), 10) ? dias : 0;
    }

    // Muestra la fecha resultante (informativa: la que vale la calcula el servidor). Se suma en UTC para no correr un dia.
    function pintarNuevaCaducidad(panel) {
        var dias = diasExtension(panel);
        var texto = 'Entre 1 y ' + panel.getAttribute('data-max') + ' días';
        if (dias) {
            var fecha = new Date(panel.getAttribute('data-desde') + 'T00:00:00Z');
            fecha.setUTCDate(fecha.getUTCDate() + dias);
            texto = 'Válido hasta el ' + fecha.toISOString().slice(0, 10).split('-').reverse().join('/');
        }
        panel.querySelector('.js-nueva-caducidad').textContent = texto;
    }

    function decidirPresupuesto(boton) {
        var panel = boton.closest('.js-presupuesto-vencido');
        var error = panel.querySelector('.js-presupuesto-error');
        var campos = { id: panel.getAttribute('data-id') };
        error.textContent = '';

        if (boton.hasAttribute('data-extender')) {
            campos.dias = diasExtension(panel);
            if (!campos.dias) {
                error.textContent = 'Los días deben estar entre 1 y ' + panel.getAttribute('data-max') + '.';
                return;
            }
        }

        var botones = panel.querySelectorAll('.js-decidir-presupuesto');
        function habilitar(si) { botones.forEach(function (b) { b.disabled = !si; }); }
        habilitar(false);
        postFormulario(boton.getAttribute('data-url'), campos).then(function (resp) {
            actualizarCampana();
            if (resp && resp.ok) { cerrarDetalle(); return; }
            error.textContent = (resp && resp.msg) || 'No se pudo guardar.';
            habilitar(true);
        }).catch(function () {
            error.textContent = 'No se pudo guardar. Probá de nuevo.';
            habilitar(true);
        });
    }

    document.addEventListener('input', function (e) {
        if (e.target.matches('.js-dias-extension-valor')) pintarNuevaCaducidad(e.target.closest('.js-presupuesto-vencido'));
    });

    // ------------------------------------------------------------------------------------------
    // Eventos
    // ------------------------------------------------------------------------------------------

    document.addEventListener('click', function (e) {
        var abrir = e.target.closest('.js-abrir-detalle-advertencia');
        if (abrir) {
            e.preventDefault();
            cerrarCampana();
            abrirDetalle(abrir.getAttribute('data-url'));
            return;
        }

        var verMas = e.target.closest('.js-campana-ver-mas');
        if (verMas) {
            gruposDesplegados[verMas.getAttribute('data-grupo')] = true;
            pintarCampana(ultimosDatos);
            return;
        }

        var descartar = e.target.closest('.js-descartar-presupuesto');
        if (descartar) {
            descartarPresupuesto(descartar);
            return;
        }

        var opcionDias = e.target.closest('.js-dias-extension');
        if (opcionDias) {
            var panelDias = opcionDias.closest('.js-presupuesto-vencido');
            panelDias.querySelector('.js-dias-extension-valor').value = opcionDias.getAttribute('data-dias');
            pintarNuevaCaducidad(panelDias);
            return;
        }

        var decidir = e.target.closest('.js-decidir-presupuesto');
        if (decidir) {
            decidirPresupuesto(decidir);
            return;
        }

        var revisar = e.target.closest('.js-revisar-producto');
        if (revisar) {
            e.preventDefault();
            var fila = revisar.closest('tr[data-advertencia-id]');
            if (!fila) return;

            var valor = fila.querySelector('.js-revision-valor');
            var comentario = fila.querySelector('.js-revision-comentario');
            revisar.disabled = true;

            // El boton puede traer su propia URL (taras de balanza: RevisarTaraBalanza); si no, la de "producto sin agregar".
            postJson(revisar.getAttribute('data-url') || cfg.revisarUrl, {
                id: parseInt(fila.getAttribute('data-advertencia-id'), 10),
                revision: valor ? valor.value : '',
                comentario: comentario ? comentario.value : ''
            }).then(function (resp) {
                revisar.disabled = false;
                var estado = fila.querySelector('.js-revision-estado');
                if (!estado) return;
                estado.textContent = '';

                if (!resp || !resp.ok) {
                    var error = document.createElement('span');
                    error.className = 'text-danger';
                    error.textContent = (resp && resp.msg) || 'No se pudo guardar.';
                    estado.appendChild(error);
                    return;
                }

                var badge = document.createElement('span');
                var sospechosa = valor && valor.value === 'SOSPECHOSA';
                badge.className = 'badge ' + (sospechosa ? 'bg-danger' : 'bg-success');
                badge.textContent = sospechosa ? 'Sospechosa' : 'Justificada';
                estado.appendChild(badge);
                estado.appendChild(document.createTextNode(' guardada por ' + (resp.revisor || '')));
            }).catch(function () {
                revisar.disabled = false;
            });
            return;
        }

        var atender = e.target.closest('.js-atender-notificacion');
        if (atender) {
            e.preventDefault();
            atender.disabled = true;
            postFormulario(cfg.atenderUrl, { id: parseInt(atender.getAttribute('data-id'), 10) })
                .then(function () {
                    cerrarDetalle();
                    actualizarCampana();
                })
                .catch(function () { atender.disabled = false; });
        }
    });

    // ------------------------------------------------------------------------------------------
    // Polling (solo con la pestana visible)
    // ------------------------------------------------------------------------------------------

    document.addEventListener('visibilitychange', function () {
        if (document.visibilityState === 'visible') actualizarCampana();
    });

    setInterval(function () {
        if (document.visibilityState === 'visible') actualizarCampana();
    }, cfg.intervaloMs || 60000);

    actualizarCampana();
})(window, document);
