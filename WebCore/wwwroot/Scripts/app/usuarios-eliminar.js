// Dialogo "Eliminar usuario" del listado y de la ficha (docs/DECISIONS.md, 2026-12-30). Al abrirlo pregunta al servidor que tiene el
// usuario a su nombre y muestra lo que corresponde. El servidor vuelve a validar todo al eliminar. Marcado: Views/Usuarios/_EliminarUsuario.cshtml.
(function () {
    'use strict';

    // Que decir y que botones ofrecer segun lo que respondio Usuarios/RevisarEliminar. Sin DOM, para poder probarlo.
    // parrafos: textos; caja: { titulo, filas: [[texto, cantidad]], textos, ojo }; botones: 'cancelar' | 'entendido' | 'eliminar' | 'desactivar'.
    function armar(nombre, r) {
        if (r.estado === 'puede') {
            return {
                titulo: '¿Eliminar a ' + nombre + '?',
                parrafos: ['No tiene registros a su nombre. Se borran su usuario, sus permisos y sus formas de ingreso (contraseña, PIN y huella).'],
                caja: r.accesos > 0 ? { textos: ['Tiene ' + numero(r.accesos) + (r.accesos === 1 ? ' registro' : ' registros') + ' en la auditoría de accesos. Ese historial se conserva.'] } : null,
                final: 'Esta acción no se puede deshacer.', finalFuerte: true,
                botones: ['cancelar', 'eliminar']
            };
        }
        if (r.estado === 'registros') {
            return {
                titulo: 'No se puede eliminar a ' + nombre,
                parrafos: ['Tiene registros en el sistema, y tienen que conservar quién los hizo.'],
                caja: { titulo: 'Registros a su nombre', filas: r.registros.map(function (x) { return [x.texto, numero(x.cantidad)]; }) },
                final: r.activo
                    ? 'Si ya no trabaja acá, podés desactivarlo: no va a poder ingresar y sus registros quedan como están.'
                    : 'Ya está inactivo: no puede ingresar al sistema.',
                botones: r.activo ? ['cancelar', 'desactivar'] : ['entendido']
            };
        }
        if (r.estado === 'pendientes') {
            var hayVenta = r.pendientes.some(function (p) { return p.venta; });
            var hayCarga = r.pendientes.some(function (p) { return !p.venta; });
            var donde = hayVenta && hayCarga ? 'el punto de venta y la pantalla donde se cargó' : hayVenta ? 'el punto de venta' : 'la pantalla donde se cargó';
            return {
                titulo: 'Todavía no se puede eliminar a ' + nombre,
                parrafos: [],
                caja: { ojo: true, textos: r.pendientes.map(function (p) { return 'Tiene ' + p.texto + '.'; }) },
                final: 'Hay que recuperar o descartar lo que quedó sin guardar, desde ' + donde + ', y volver a intentarlo.',
                botones: ['entendido']
            };
        }
        return { titulo: 'No se puede eliminar a ' + nombre, parrafos: [r.motivo || 'No se pudo revisar el usuario.'], caja: null, final: '', botones: ['entendido'] };
    }

    function numero(n) { return String(n).replace(/\B(?=(\d{3})+(?!\d))/g, '.'); }

    if (typeof module !== 'undefined' && module.exports) { module.exports = { armar: armar }; return; }

    var dialogo = document.getElementById('usrDlgEliminar');
    if (!dialogo) return;
    var titulo = document.getElementById('usrDlgTitulo');
    var cuerpo = document.getElementById('usrDlgCuerpo');
    var pie = document.getElementById('usrDlgPie');
    var avatar = document.getElementById('usrDlgAvatar');
    var pedido = 0; // cada apertura descarta la respuesta de la anterior

    // Siempre por textContent: los nombres los escriben las personas.
    function elemento(tipo, clase, texto) {
        var e = document.createElement(tipo);
        if (clase) e.className = clase;
        if (texto !== undefined) e.textContent = texto;
        return e;
    }

    function enviar(idForm, idUsuario) {
        var form = document.getElementById(idForm);
        form.querySelector('[name=id]').value = idUsuario;
        pie.querySelectorAll('button').forEach(function (b) { b.disabled = true; });
        form.submit();
    }

    function mostrar(contenido, idUsuario) {
        var definicion = {
            cancelar: ['Cancelar', '', function () { dialogo.close(); }],
            entendido: ['Entendido', 'usr-btn-primary', function () { dialogo.close(); }],
            eliminar: ['Eliminar usuario', 'usr-btn-borrar', function () { enviar('usrFormEliminar', idUsuario); }],
            desactivar: ['Desactivar usuario', 'usr-btn-primary', function () { enviar('usrFormDesactivar', idUsuario); }]
        };
        titulo.textContent = contenido.titulo;
        cuerpo.textContent = '';
        contenido.parrafos.forEach(function (t) { cuerpo.appendChild(elemento('p', '', t)); });
        if (contenido.caja) {
            var caja = elemento('div', 'caja' + (contenido.caja.ojo ? ' ojo' : ''));
            if (contenido.caja.titulo) caja.appendChild(elemento('b', '', contenido.caja.titulo));
            (contenido.caja.textos || []).forEach(function (t) { caja.appendChild(elemento('div', '', t)); });
            if (contenido.caja.filas) {
                var lista = elemento('ul');
                contenido.caja.filas.forEach(function (f) {
                    var fila = elemento('li');
                    fila.appendChild(elemento('span', '', f[0]));
                    fila.appendChild(elemento('b', '', f[1]));
                    lista.appendChild(fila);
                });
                caja.appendChild(lista);
            }
            cuerpo.appendChild(caja);
        }
        if (contenido.final) cuerpo.appendChild(elemento('p', contenido.finalFuerte ? 'fuerte' : '', contenido.final));

        pie.textContent = '';
        contenido.botones.forEach(function (clave) {
            var d = definicion[clave];
            var boton = elemento('button', 'usr-btn ' + d[1], d[0]);
            boton.type = 'button';
            boton.addEventListener('click', d[2]);
            pie.appendChild(boton);
        });
        // El foco arranca en la salida segura (Cancelar o Entendido), nunca en eliminar.
        if (pie.firstChild) pie.firstChild.focus();
    }

    function abrir(boton) {
        var id = boton.getAttribute('data-eliminar-usuario');
        var nombre = boton.getAttribute('data-nombre');
        var esteNumero = ++pedido;
        avatar.textContent = boton.getAttribute('data-iniciales');
        avatar.style.background = boton.getAttribute('data-color');
        mostrar({ titulo: 'Eliminar a ' + nombre, parrafos: ['Revisando si tiene registros a su nombre…'], botones: ['cancelar'] }, id);
        dialogo.showModal();

        fetch(dialogo.getAttribute('data-url-revisar') + '?id=' + encodeURIComponent(id), { credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (respuesta) {
                if (!respuesta.ok) throw new Error('HTTP ' + respuesta.status);
                return respuesta.json();
            })
            .then(function (r) { return armar(nombre, r); })
            .catch(function (error) {
                console.error('Usuarios/RevisarEliminar', error);
                return { titulo: 'No se pudo revisar', parrafos: ['No se pudo comprobar si ' + nombre + ' tiene registros. No se eliminó nada. Volvé a intentarlo.'], caja: null, final: '', botones: ['entendido'] };
            })
            .then(function (contenido) {
                if (esteNumero === pedido && dialogo.open) mostrar(contenido, id);
            });
    }

    document.addEventListener('click', function (e) {
        var boton = e.target.closest('[data-eliminar-usuario]');
        if (!boton || boton.disabled) return;
        var menu = boton.closest('.usr-menu');
        if (menu) menu.classList.remove('on');
        abrir(boton);
    });
})();
