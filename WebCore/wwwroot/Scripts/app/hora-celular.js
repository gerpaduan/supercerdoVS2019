/* Selector de hora para filtros y cargas (2026-12-25): en < 768 px, cada <input type="datetime-local"> o <input type="time"> marcado con
   data-hora-celular se muestra como fecha + boton de hora, y el boton abre una sola ventana con las horas y los minutos juntos.
   Con data-hora-celular="siempre" se muestra asi en cualquier ancho (filtros de Elaborados).
   El campo original sigue siendo el que vale (id, name, envio y scripts de la pantalla): aca solo se lo lee, se lo escribe y se avisa con
   input/change/blur. Se incluye con Shared/_HoraCelular.cshtml; un formulario que llega por AJAX llama a HoraCelular.iniciar().
   Sin dependencias; las funciones puras tienen test (WebCore.Tests/js/hora-celular.test.js). */
(function (root) {
    'use strict';

    var SIN_HORA = '--:--';
    var PASO_MINUTOS = 5;
    var ANCHO_CELULAR = '(max-width: 767.98px)';

    function dosDigitos(numero) { return String(numero).padStart(2, '0'); }

    // 'yyyy-MM-ddTHH:mm[:ss]' o 'HH:mm[:ss]' -> { fecha, hora, minuto, segundos }. hora y minuto son null si no hay hora; segundos conserva ':ss'.
    function partir(valor) {
        var m = /^(?:(\d{4,}-\d{2}-\d{2})(?:T|$))?(?:(\d{2}):(\d{2})(:\d{2}(?:\.\d+)?)?)?$/.exec(String(valor || ''));
        if (!m) return { fecha: '', hora: null, minuto: null, segundos: '' };
        return { fecha: m[1] || '', hora: m[2] ? Number(m[2]) : null, minuto: m[3] ? Number(m[3]) : null, segundos: m[4] || '' };
    }

    // Arma el valor del campo. Los segundos que traia se conservan: un «Hasta» 23:59:59 pasa a 14:30:59 y sigue incluyendo ese minuto entero.
    function armar(partes, conFecha) {
        var hora = dosDigitos(partes.hora) + ':' + dosDigitos(partes.minuto) + (partes.segundos || '');
        return conFecha ? partes.fecha + 'T' + hora : hora;
    }

    function textoHora(partes) {
        return partes.hora === null ? SIN_HORA : dosDigitos(partes.hora) + ':' + dosDigitos(partes.minuto);
    }

    // -1 / +1 giran dentro de la misma hora (de 59 pasa a 00): nunca cambian la hora elegida.
    function moverMinuto(minuto, paso) { return (minuto + paso + 60) % 60; }

    // Hora con la que arranca un campo vacio: el fin del dia si es un «hasta», el comienzo si no.
    function horaInicial(esHasta) { return esHasta ? { hora: 23, minuto: 59 } : { hora: 0, minuto: 0 }; }

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { partir: partir, armar: armar, textoHora: textoHora, moverMinuto: moverMinuto, horaInicial: horaInicial };
    }
    if (!root || !root.document || root.HoraCelular) return;
    var documento = root.document;

    function fechaIso(dia) { return dia.getFullYear() + '-' + dosDigitos(dia.getMonth() + 1) + '-' + dosDigitos(dia.getDate()); }

    // ---- Ventana (una sola para toda la pagina; se arma la primera vez que se abre) ----
    var ventana = null;

    function crearVentana() {
        var capa = documento.createElement('div');
        capa.className = 'hcel-capa';
        capa.hidden = true;
        // Contenido fijo, sin datos de la pantalla: el titulo se pone despues con textContent.
        capa.innerHTML =
            '<div class="hcel-ventana" role="dialog" aria-modal="true" aria-labelledby="hcelTitulo">' +
            '<div class="hcel-cabecera"><span id="hcelTitulo" class="hcel-titulo"></span>' +
            '<span class="hcel-elegida" aria-live="polite" aria-atomic="true"></span>' +
            '<button type="button" class="hcel-cerrar" aria-label="Cerrar sin cambiar la hora"><i class="fas fa-times" aria-hidden="true"></i></button></div>' +
            '<div class="hcel-atajos"><button type="button" data-atajo="00:00">00:00</button><button type="button" data-atajo="ahora">Ahora</button>' +
            '<button type="button" data-atajo="23:59">23:59</button><button type="button" data-atajo="quitar">Sin hora</button></div>' +
            '<div class="hcel-rotulo">Hora</div><div class="hcel-grilla hcel-horas" role="group" aria-label="Hora"></div>' +
            '<div class="hcel-rotulo hcel-rotulo-minutos"><span>Minutos</span><span>' +
            '<button type="button" data-paso="-1" aria-label="Un minuto menos">&minus;1</button>' +
            '<button type="button" data-paso="1" aria-label="Un minuto más">+1</button></span></div>' +
            '<div class="hcel-grilla hcel-minutos" role="group" aria-label="Minutos"></div>' +
            '<button type="button" class="hcel-listo">Listo</button></div>';

        var v = {
            capa: capa, titulo: capa.querySelector('.hcel-titulo'), elegida: capa.querySelector('.hcel-elegida'),
            quitar: capa.querySelector('[data-atajo="quitar"]'), horas: capa.querySelector('.hcel-horas'), minutos: capa.querySelector('.hcel-minutos'),
            hora: 0, minuto: 0, alAceptar: null, origen: null
        };

        function llenar(grilla, cantidad, paso, campo) {
            for (var i = 0; i < cantidad; i++) {
                var boton = documento.createElement('button');
                boton.type = 'button';
                boton.textContent = dosDigitos(i * paso);
                boton.setAttribute('data-valor', i * paso);
                grilla.appendChild(boton);
            }
            grilla.addEventListener('click', function (e) {
                var elegido = e.target.closest('[data-valor]');
                if (!elegido) return;
                v[campo] = Number(elegido.getAttribute('data-valor'));
                pintar();
            });
        }

        function pintar() {
            v.elegida.textContent = dosDigitos(v.hora) + ':' + dosDigitos(v.minuto);
            [[v.horas, v.hora], [v.minutos, v.minuto]].forEach(function (par) {
                Array.prototype.forEach.call(par[0].children, function (boton) {
                    var activo = Number(boton.getAttribute('data-valor')) === par[1];
                    boton.classList.toggle('hcel-activo', activo);
                    boton.setAttribute('aria-pressed', activo ? 'true' : 'false');
                });
            });
        }

        function cerrar() {
            capa.hidden = true;
            v.alAceptar = null;
            if (v.origen) v.origen.focus();
        }

        function aceptar() {
            var avisar = v.alAceptar, hora = v.hora, minuto = v.minuto;
            cerrar();
            if (avisar) avisar(hora, minuto);
        }

        llenar(v.horas, 24, 1, 'hora');
        llenar(v.minutos, 60 / PASO_MINUTOS, PASO_MINUTOS, 'minuto');

        capa.addEventListener('click', function (e) {
            // La ventana puede vivir dentro de un modal: el toque no tiene que llegarle.
            e.stopPropagation();
            if (e.target === capa || e.target.closest('.hcel-cerrar')) { cerrar(); return; }
            if (e.target.closest('.hcel-listo')) { aceptar(); return; }
            var paso = e.target.closest('[data-paso]');
            if (paso) { v.minuto = moverMinuto(v.minuto, Number(paso.getAttribute('data-paso'))); pintar(); return; }
            var atajo = e.target.closest('[data-atajo]');
            if (!atajo) return;
            if (atajo === v.quitar) { v.hora = null; v.minuto = null; aceptar(); return; }
            var partes = partir(atajo.getAttribute('data-atajo'));
            var ahora = new Date();
            v.hora = partes.hora === null ? ahora.getHours() : partes.hora;
            v.minuto = partes.minuto === null ? ahora.getMinutes() : partes.minuto;
            aceptar();
        });

        capa.addEventListener('keydown', function (e) {
            // Los atajos de teclado de la pantalla (Enter, Escape, F2...) no corren mientras se elige la hora.
            e.stopPropagation();
            if (e.key === 'Escape') { e.preventDefault(); cerrar(); return; }
            if (e.key !== 'Tab') return;
            // Tab da la vuelta dentro de la ventana.
            var botones = capa.querySelectorAll('button:not([hidden])');
            var primero = botones[0], ultimo = botones[botones.length - 1];
            if (e.shiftKey && documento.activeElement === primero) { e.preventDefault(); ultimo.focus(); }
            else if (!e.shiftKey && documento.activeElement === ultimo) { e.preventDefault(); primero.focus(); }
        });

        // puedeQuitar: ofrece «Sin hora», que avisa con hora null (campos de hora sola que pueden quedar vacios).
        v.abrir = function (origen, titulo, hora, minuto, puedeQuitar, alAceptar) {
            // Un modal de Bootstrap devuelve el foco a lo suyo: si el campo esta en uno, la ventana va adentro.
            var contenedor = origen.closest('.modal') || documento.body;
            if (capa.parentNode !== contenedor) contenedor.appendChild(capa);
            v.origen = origen;
            v.titulo.textContent = titulo;
            v.quitar.hidden = !puedeQuitar;
            v.hora = hora;
            v.minuto = minuto;
            v.alAceptar = alAceptar;
            pintar();
            capa.hidden = false;
            capa.querySelector('.hcel-horas .hcel-activo').focus();
        };
        return v;
    }

    // ---- Campo: fecha + boton de hora al lado del original ----
    function etiquetaDe(campo) {
        var etiqueta = campo.getAttribute('aria-label');
        if (!etiqueta) {
            var grupo = campo.closest('.form-group, [class*="col-"]');
            var label = (campo.id && documento.querySelector('label[for="' + campo.id + '"]')) || (grupo && grupo.querySelector('label'));
            etiqueta = label ? label.textContent : '';
        }
        return etiqueta.trim() || 'Hora';
    }

    function preparar(campo) {
        if (campo.hcelListo) return;
        campo.hcelListo = true;

        var conFecha = campo.type === 'datetime-local';
        var esHasta = /hasta/i.test(campo.name + ' ' + campo.id);
        var etiqueta = etiquetaDe(campo);
        var siempre = campo.getAttribute('data-hora-celular') === 'siempre';
        var enCelular = root.matchMedia(ANCHO_CELULAR);
        // Hora que tenia el campo cuando la fecha quedo a medio escribir (el navegador la informa vacia): vuelve al completarla.
        var horaPendiente = null;

        var grupo = documento.createElement('div');
        grupo.className = 'hcel' + (conFecha ? '' : ' hcel-solo-hora');
        var fecha = null;
        if (conFecha) {
            fecha = documento.createElement('input');
            fecha.type = 'date';
            fecha.className = 'form-control hcel-fecha';
            fecha.setAttribute('aria-label', etiqueta + ': fecha');
            grupo.appendChild(fecha);
        }
        var boton = documento.createElement('button');
        boton.type = 'button';
        boton.className = 'form-control hcel-hora';
        boton.setAttribute('aria-haspopup', 'dialog');
        boton.innerHTML = '<i class="far fa-clock" aria-hidden="true"></i><span></span>';
        var textoBoton = boton.querySelector('span');
        grupo.appendChild(boton);
        // Mismo tamaño que el campo que reemplaza.
        if (campo.classList.contains('form-control-sm')) {
            boton.classList.add('form-control-sm');
            if (fecha) fecha.classList.add('form-control-sm');
        }
        campo.classList.add('hcel-original');
        campo.parentNode.insertBefore(grupo, campo.nextSibling);

        // Muestra el selector o el campo original segun el ancho.
        function acomodar() {
            var activa = siempre || enCelular.matches;
            campo.classList.toggle('hcel-activa', activa);
            grupo.classList.toggle('hcel-activa', activa);
        }
        enCelular.addEventListener('change', acomodar);
        acomodar();

        // Las pantallas llevan el foco al campo por codigo: con el original oculto, va al que se ve.
        var enfocarOriginal = campo.focus;
        campo.focus = function (opciones) {
            if (campo.classList.contains('hcel-activa')) (fecha || boton).focus(opciones);
            else enfocarOriginal.call(campo, opciones);
        };

        // Copia al selector lo que tenga el campo: valor, limites y estado.
        function refrescar() {
            var partes = partir(campo.value);
            if (partes.hora === null && horaPendiente) partes = { fecha: '', hora: horaPendiente.hora, minuto: horaPendiente.minuto };
            textoBoton.textContent = textoHora(partes);
            boton.setAttribute('aria-label', etiqueta + ': hora ' + (partes.hora === null ? 'sin elegir' : textoHora(partes)));
            boton.disabled = campo.disabled || campo.readOnly;
            if (!fecha) return;
            if (fecha.value !== partes.fecha) fecha.value = partes.fecha;
            fecha.disabled = campo.disabled;
            fecha.readOnly = campo.readOnly;
            fecha.required = campo.required;
            fecha.min = partir(campo.min).fecha;
            fecha.max = partir(campo.max).fecha;
        }

        // Escribe el campo y avisa como si lo hubiera cambiado el usuario. El blur es para las pantallas que validan al salir del campo
        // (fecha de una venta que se modifica en el POS): el original esta oculto y nunca pierde el foco.
        function escribir(valor) {
            campo.value = valor;
            campo.dispatchEvent(new Event('input', { bubbles: true }));
            campo.dispatchEvent(new Event('change', { bubbles: true }));
            if (valor) campo.dispatchEvent(new Event('blur'));
        }

        if (fecha) {
            // El aviso sale del campo original: si ademas burbujeara el de esta fecha, la pantalla lo recibiria dos veces.
            fecha.addEventListener('input', function (e) { e.stopPropagation(); });
            fecha.addEventListener('change', function (e) {
                e.stopPropagation();
                var partes = partir(campo.value);
                if (!fecha.value) {
                    var recordar = partes.hora === null ? horaPendiente : partes;
                    escribir('');
                    horaPendiente = recordar;
                    refrescar();
                    return;
                }
                var base = partes.hora !== null ? partes : horaPendiente || horaInicial(esHasta);
                escribir(armar({ fecha: fecha.value, hora: base.hora, minuto: base.minuto, segundos: base.segundos }, true));
            });
        }

        boton.addEventListener('click', function () {
            var partes = partir(campo.value);
            var inicial = partes.hora !== null ? partes : horaPendiente || horaInicial(esHasta);
            ventana = ventana || crearVentana();
            ventana.abrir(boton, etiqueta, inicial.hora, inicial.minuto, !conFecha && !campo.required, function (hora, minuto) {
                if (hora === null) { escribir(''); return; }
                // Se elige la hora sin haber puesto fecha: vale para hoy.
                var actual = partir(campo.value);
                escribir(armar({ fecha: actual.fecha || fechaIso(new Date()), hora: hora, minuto: minuto, segundos: actual.segundos }, conFecha));
            });
        });

        // Las pantallas escriben el campo por codigo (limpiar filtros, «Ahora», valores recordados) y eso no dispara eventos: se intercepta la
        // escritura de este campo para que el selector no quede mostrando otra hora.
        var nativo = Object.getOwnPropertyDescriptor(root.HTMLInputElement.prototype, 'value');
        Object.defineProperty(campo, 'value', {
            configurable: true,
            get: function () { return nativo.get.call(campo); },
            set: function (valor) { nativo.set.call(campo, valor); horaPendiente = null; refrescar(); }
        });
        campo.addEventListener('input', refrescar);
        campo.addEventListener('change', refrescar);
        new root.MutationObserver(refrescar)
            .observe(campo, { attributes: true, attributeFilter: ['disabled', 'readonly', 'required', 'min', 'max', 'value'] });
        // Al volver con «atras» el navegador repone los valores sin avisar.
        root.addEventListener('pageshow', refrescar);
        refrescar();
    }

    function iniciar() {
        Array.prototype.forEach.call(documento.querySelectorAll('input[data-hora-celular]'), preparar);
    }

    root.HoraCelular = { iniciar: iniciar };
    if (documento.readyState === 'loading') documento.addEventListener('DOMContentLoaded', iniciar);
    else iniciar();
})(typeof window !== 'undefined' ? window : null);
