/* Control de «Desde / Hasta» en los filtros (2026-12-27): no deja buscar con una fecha hasta anterior a la fecha desde. Marca el campo Hasta, dice
   por que y ofrece corregirlo con un toque; nunca cambia una fecha por su cuenta. Lo cargan los tres layouts (estilos: Content/css/rango-fechas.css).
   Opt-in: se marca el campo HASTA (fecha, fecha y hora, o una lista de cierres con la fecha como valor) con
     data-rango-desde="<selector del campo Desde>"  (obligatorio; si junta varios, vale el que se ve)
     data-rango-estricto        Hasta tiene que ser posterior: tampoco vale igual.
     data-rango-dia-entero      un Hasta a las 00:00 vale por todo el dia (asi lo toma el servidor de esa pantalla).
     data-rango-hora / data-rango-desde-hora="<selector>"   cuando la hora va en un campo aparte (Productos).
   Un formulario que se envia queda frenado solo (los campos con name). Las pantallas que buscan por AJAX llaman a RangoFechas.frenar(contenedor)
   antes de buscar. El servidor controla lo mismo (Helpers/RangoFechas.cs). Funciones puras con test: WebCore.Tests/js/rango-fechas.test.js. */
(function (root) {
    'use strict';

    var ANIO_MINIMO = 1900; // mientras se escribe el año a mano el navegador informa 0002, 0020, 0202...
    var FIN_DEL_DIA = '23:59';

    function dosDigitos(numero) { return String(numero).padStart(2, '0'); }

    // 'yyyy-MM-dd[THH:mm[:ss]]' -> { fecha, hora: 'HH:mm', segundos: 'ss' }; null si esta vacio o incompleto.
    function partir(valor) {
        var m = /^(\d{4,6}-\d{2}-\d{2})(?:T(\d{2}:\d{2})(?::(\d{2})(?:\.\d+)?)?)?$/.exec(String(valor || ''));
        return m ? { fecha: m[1], hora: m[2] || '00:00', segundos: m[3] || '00' } : null;
    }

    // Texto comparable: el año va a 6 digitos porque el campo admite mas de 4.
    function clave(p) { return p.fecha.padStart(12, '0') + 'T' + p.hora + ':' + p.segundos; }

    function anioDe(p) { return Number(p.fecha.split('-')[0]); }

    function diaSiguiente(fecha) {
        var p = fecha.split('-').map(Number);
        var dia = new Date(Date.UTC(p[0], p[1] - 1, p[2] + 1));
        return dia.getUTCFullYear() + '-' + dosDigitos(dia.getUTCMonth() + 1) + '-' + dosDigitos(dia.getUTCDate());
    }

    function fechaCorta(fecha, conAnio) {
        var p = fecha.split('-');
        return p[2] + '/' + p[1] + (conAnio ? '/' + p[0] : '');
    }

    // Fecha hasta que se ofrece: el mismo dia de Desde (completo si hay hora) o, si no alcanza, el siguiente. '' si no entra en el maximo del campo.
    function sugerir(desde, opciones) {
        var conHora = !!opciones.conHora;
        function armar(fecha) { return conHora ? fecha + 'T' + FIN_DEL_DIA + (opciones.segundos ? ':59' : '') : fecha; }
        function sirve(valor) {
            var c = clave(partir(valor)), d = clave(desde);
            return opciones.estricto ? c > d : c >= d;
        }
        var sugerido = armar(desde.fecha);
        if (!sirve(sugerido)) sugerido = armar(diaSiguiente(desde.fecha));
        var maximo = partir(opciones.max);
        if (maximo && clave(partir(sugerido)) > clave(maximo)) sugerido = sirve(opciones.max) ? opciones.max : '';
        return sugerido;
    }

    // Compara el par. Devuelve null si esta bien (o si falta alguna de las dos) y, si no, { texto, sugerido, textoBoton }.
    // opciones: conHora, estricto, diaEntero, segundos (el campo admite segundos), max, escribiendo (ignora años a medio escribir).
    function evaluar(valorDesde, valorHasta, opciones) {
        opciones = opciones || {};
        var desde = partir(valorDesde), hasta = partir(valorHasta);
        if (!desde || !hasta) return null;
        if (opciones.escribiendo && (anioDe(desde) < ANIO_MINIMO || anioDe(hasta) < ANIO_MINIMO)) return null;

        var efectivo = opciones.diaEntero && hasta.hora === '00:00' && hasta.segundos === '00'
            ? { fecha: hasta.fecha, hora: FIN_DEL_DIA, segundos: '59' } : hasta;
        var bien = opciones.estricto ? clave(efectivo) > clave(desde) : clave(efectivo) >= clave(desde);
        if (bien) return null;

        var mismoDia = desde.fecha === hasta.fecha;
        // Con la misma hora y minuto, la diferencia esta en los segundos: se muestran.
        var hora = desde.hora + (desde.hora === hasta.hora && desde.segundos !== '00' ? ':' + desde.segundos : '');
        var dia = fechaCorta(desde.fecha, anioDe(desde) !== anioDe(hasta));
        var texto = opciones.estricto
            ? 'Tiene que ser posterior a Desde (' + dia + (opciones.conHora ? ' ' + hora : '') + ').'
            : mismoDia ? 'La hora es anterior a Desde (' + hora + ').'
                : 'Es anterior a Desde (' + dia + (opciones.conHora ? ' ' + hora : '') + ').';

        var sugerido = sugerir(desde, opciones), partes = partir(sugerido);
        return {
            texto: texto,
            sugerido: sugerido,
            textoBoton: partes ? 'Usar ' + fechaCorta(partes.fecha, anioDe(desde) !== anioDe(hasta)) + (opciones.conHora ? ' ' + partes.hora : '') : ''
        };
    }

    if (typeof module !== 'undefined' && module.exports) module.exports = { evaluar: evaluar };
    if (!root || !root.document || root.RangoFechas) return;
    var documento = root.document;

    var SELECTOR = '[data-rango-desde]';
    var DEMORA_ESCRIBIENDO = 400; // al escribir «15» el campo pasa por «1»: se espera a que termine antes de marcar
    var contador = 0;

    // ---- Lectura de cada par ----
    // Campo indicado por un atributo: primero en el mismo formulario o ventana (hay pantallas con ids repetidos entre parciales).
    function relacionado(hasta, atributo) {
        var selector = hasta.getAttribute(atributo);
        if (!selector) return null;
        var contenedor = hasta.closest('form, .modal');
        var campos = contenedor ? contenedor.querySelectorAll(selector) : [];
        if (!campos.length) campos = documento.querySelectorAll(selector);
        return Array.prototype.filter.call(campos, function (campo) { return !escondido(campo); })[0] || null;
    }

    // La pantalla lo escondio a el (Reportes y Analisis de faltante con cierres). Un panel plegado alrededor no cuenta: su valor igual filtra.
    function escondido(campo) {
        var grupo = campo.closest('.input-group');
        return campo.classList.contains('d-none') || !!(grupo && grupo.classList.contains('d-none'));
    }

    // El par no filtra: campo apagado, oculto, o la vista «Últimos cargados», que no usa las fechas.
    function noAplica(hasta, desde) {
        return hasta.disabled || hasta.readOnly || desde.disabled || !!hasta.closest('.uc-fecha-apagada') || escondido(hasta);
    }

    function componer(campo, hora) {
        if (!hora) return campo.value;
        return campo.value ? campo.value + 'T' + (hora.value || '00:00') : '';
    }

    function revisar(hasta, escribiendo) {
        var desde = relacionado(hasta, 'data-rango-desde');
        if (!desde || noAplica(hasta, desde)) return null;
        var hora = relacionado(hasta, 'data-rango-hora'), esLista = hasta.tagName === 'SELECT';
        var problema = evaluar(componer(desde, relacionado(hasta, 'data-rango-desde-hora')), componer(hasta, hora), {
            conHora: !!hora || esLista || hasta.type === 'datetime-local',
            estricto: hasta.hasAttribute('data-rango-estricto'),
            diaEntero: hasta.hasAttribute('data-rango-dia-entero'),
            segundos: (hora || hasta).step === '1',
            max: hasta.max,
            escribiendo: escribiendo
        });
        // En una lista de cierres se elige entre los que hay: no se ofrece una fecha.
        if (problema && esLista) problema.textoBoton = '';
        return problema;
    }

    // ---- Aviso ----
    function grupoDe(hasta) {
        return hasta.closest('.rango-campo') || hasta.closest('.form-group, [class*="col-"]') || hasta.parentNode;
    }

    function crearAviso(hasta) {
        var aviso = documento.createElement('div');
        aviso.className = 'rango-aviso';
        aviso.id = 'rangoAviso' + (++contador);
        aviso.setAttribute('role', 'status');
        aviso.hidden = true;
        var texto = documento.createElement('span');
        var boton = documento.createElement('button');
        boton.type = 'button';
        boton.setAttribute('data-edit-readonly-ignore', 'true');
        boton.addEventListener('click', function () { corregir(hasta, boton.getAttribute('data-valor')); });
        aviso.appendChild(texto);
        aviso.appendChild(boton);
        var grupo = grupoDe(hasta);
        grupo.classList.add('rango-grupo');
        grupo.appendChild(aviso);
        hasta.rangoAviso = { caja: aviso, texto: texto, boton: boton, grupo: grupo };
        return hasta.rangoAviso;
    }

    function mostrar(hasta, problema) {
        var aviso = hasta.rangoAviso;
        if (!aviso && !problema) return;
        aviso = aviso || crearAviso(hasta);
        // Solo se escribe si cambio: se reevalua despues de cada toque y el lector de pantalla lo repetiria.
        var texto = problema ? problema.texto : '';
        if (aviso.texto.textContent !== texto) aviso.texto.textContent = texto;
        var textoBoton = problema ? problema.textoBoton : '';
        if (aviso.boton.textContent !== textoBoton) aviso.boton.textContent = textoBoton;
        aviso.boton.hidden = !textoBoton;
        aviso.boton.setAttribute('data-valor', problema ? problema.sugerido : '');
        aviso.caja.hidden = !problema;
        // El grupo puede tener dos campos Hasta (fecha libre y cierre, uno a la vez): manda el que tenga el aviso a la vista.
        aviso.grupo.classList.toggle('rango-mal', !!aviso.grupo.querySelector('.rango-aviso:not([hidden])'));
        if (problema) {
            hasta.setAttribute('aria-invalid', 'true');
            hasta.setAttribute('aria-describedby', aviso.caja.id);
        } else if (hasta.hasAttribute('aria-invalid')) {
            hasta.removeAttribute('aria-invalid');
            hasta.removeAttribute('aria-describedby');
        }
    }

    function escribir(campo, valor) {
        campo.value = valor;
        campo.dispatchEvent(new Event('input', { bubbles: true }));
        campo.dispatchEvent(new Event('change', { bubbles: true }));
    }

    // Boton «Usar …»: escribe la fecha como si la hubiera puesto el usuario. No busca: eso lo sigue decidiendo el.
    function corregir(hasta, valor) {
        var hora = relacionado(hasta, 'data-rango-hora');
        if (hora) {
            var partes = valor.split('T');
            hora.value = partes[1];
            escribir(hasta, partes[0]);
            escribir(hora, partes[1]);
        } else {
            escribir(hasta, valor);
        }
        actualizar();
        hasta.focus();
    }

    function lista(contenedor) {
        var raiz = typeof contenedor === 'string' ? documento.querySelector(contenedor) : contenedor || documento;
        if (!raiz) return [];
        if (raiz.jquery) raiz = raiz[0];
        if (raiz && raiz.matches && raiz.matches(SELECTOR)) return [raiz];
        return raiz ? Array.prototype.slice.call(raiz.querySelectorAll(SELECTOR)) : [];
    }

    function actualizar(escribiendo) {
        lista().forEach(function (hasta) { mostrar(hasta, revisar(hasta, escribiendo === true)); });
    }

    // Hay un par al reves en el contenedor (selector, elemento o jQuery). Solo pregunta: no marca ni mueve el foco.
    function invalido(contenedor) {
        return lista(contenedor).some(function (hasta) { return !!revisar(hasta); });
    }

    // Para llamar antes de buscar: si hay un par al reves lo marca, lo sacude, lleva el foco a Hasta y devuelve true (no hay que buscar).
    function frenarCampos(campos) {
        var malos = campos.filter(function (hasta) {
            var problema = revisar(hasta);
            mostrar(hasta, problema);
            return !!problema;
        });
        if (!malos.length) return false;
        var grupo = malos[0].rangoAviso.grupo;
        grupo.classList.remove('rango-sacudir');
        void grupo.offsetWidth; // reinicia la animacion si toca Buscar dos veces
        grupo.classList.add('rango-sacudir');
        malos[0].focus();
        return true;
    }

    function frenar(contenedor) { return frenarCampos(lista(contenedor)); }

    root.RangoFechas = { frenar: frenar, invalido: invalido, actualizar: actualizar };

    // En window y en captura: corre antes que los manejadores de la pantalla (cartel de carga, boton «Cargando...»). Solo frena por campos que
    // viajan en el envio (con name): los filtros de una ventana metida en un formulario de carga no traban el guardado.
    root.addEventListener('submit', function (e) {
        var campos = lista(e.target).filter(function (hasta) { return !!hasta.name; });
        if (!frenarCampos(campos)) return;
        e.preventDefault();
        e.stopImmediatePropagation();
    }, true);

    // ---- Dias anteriores a Desde en gris en el calendario ----
    // El minimo se pone al tocar el campo y se saca al elegir, salir o escribir: si quedara puesto, el navegador frenaria el envio con su propio
    // cartel. Un campo con minimo propio (Existencia por sucursales) se respeta.
    function ponerMinimo(e) {
        if (!e.target.closest) return;
        var grupo = e.target.closest('.hcel');
        var hasta = grupo ? grupo.previousElementSibling : e.target;
        if (!hasta || !hasta.matches(SELECTOR) || hasta.tagName === 'SELECT' || hasta.min) return;
        var desde = relacionado(hasta, 'data-rango-desde');
        var partes = desde && !noAplica(hasta, desde) ? partir(desde.value) : null;
        if (!partes || anioDe(partes) < ANIO_MINIMO) return;
        hasta.min = hasta.type === 'date' ? partes.fecha : partes.fecha + 'T00:00';
        hasta.rangoMinimo = true;
    }

    function sacarMinimos() {
        lista().forEach(function (hasta) {
            if (!hasta.rangoMinimo) return;
            hasta.removeAttribute('min');
            hasta.rangoMinimo = false;
        });
    }

    documento.addEventListener('pointerdown', function (e) { sacarMinimos(); ponerMinimo(e); }, true);
    ['change', 'focusout', 'keydown'].forEach(function (tipo) { documento.addEventListener(tipo, sacarMinimos, true); });

    // ---- Cuando se revisa ----
    var espera = null;
    function revisarEnUnRato(demora, escribiendo) {
        root.clearTimeout(espera);
        espera = root.setTimeout(function () { actualizar(escribiendo); }, demora);
    }
    ['input', 'change'].forEach(function (tipo) {
        documento.addEventListener(tipo, function () { revisarEnUnRato(DEMORA_ESCRIBIENDO, true); }, true);
    });
    // Un toque puede cambiar las fechas sin avisar (atajos de periodo, «Limpiar», ventanas que se abren con valores).
    ['focusout', 'click'].forEach(function (tipo) {
        documento.addEventListener(tipo, function () { revisarEnUnRato(0, false); }, true);
    });
    // Al volver con «atras» el navegador repone los valores.
    root.addEventListener('pageshow', function () { actualizar(); });
    if (documento.readyState === 'loading') documento.addEventListener('DOMContentLoaded', function () { actualizar(); });
    else actualizar();
})(typeof window !== 'undefined' ? window : null);
