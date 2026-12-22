/* Lectura en voz alta de una tabla de items (2026-12-22): nombra producto y cantidad, fila por fila y en el orden que se ve, para
   cotejar lo cargado con el remito en papel. Usa la voz del navegador (speechSynthesis): sin servicio externo ni librerias.
   Pieza comun: la pantalla pasa sus items con LecturaVoz.crear({...}); hoy la usa Compras (compras.js). Decision en docs/DECISIONS.md. */
(function (window) {
    'use strict';

    if (!window || window.LecturaVoz) return;

    var CLAVE_PREFERENCIAS = 'carnisys-lectura-voz';
    // Valores medidos con la voz de Windows (2026-12-22), que avanza a saltos: 0,8 dura igual que 1, y 2,5 igual que 2.
    var VELOCIDADES = [
        { valor: 0.6, texto: 'Lenta' },
        { valor: 1, texto: 'Normal' },
        { valor: 1.6, texto: 'Rápida' },
        { valor: 2, texto: 'Muy rápida' },
        { valor: 3, texto: 'Máxima' }
    ];
    // Silencio entre items a velocidad normal (se acorta con la velocidad): da tiempo a pasar al renglon siguiente del papel.
    var PAUSA_ENTRE_ITEMS_MS = 350;
    // Chrome descarta un speak() pegado a un cancel(): se espera un instante.
    var ESPERA_TRAS_CANCELAR_MS = 60;
    // Si en este tiempo la voz no arranco, se avisa en vez de quedar mudo sin explicacion.
    var LIMITE_INICIO_MS = 6000;

    // ---------- Texto que se dice (funciones puras, con tests en WebCore.Tests/js/lectura-voz.test.js) ----------

    // 1234.5 -> "1234 coma 5"; 12.05 -> "12 coma cero 5". Dos decimales, los mismos que muestra la tabla. Se escribe "coma" y no "," porque
    // cada voz interpreta distinto los puntos y las comas de un numero.
    function numeroHablado(valor) {
        var numero = Number(valor);
        if (!isFinite(numero)) return '';
        var partes = Math.abs(numero).toFixed(2).split('.');
        var decimales = partes[1].replace(/0+$/, '');
        var signo = numero < 0 && Number(partes.join('.')) !== 0 ? 'menos ' : '';
        if (!decimales) return signo + partes[0];
        return signo + partes[0] + ' coma ' + decimales.replace(/^0/, 'cero ');
    }

    // Nombre de producto como se dice: en minusculas (algunas voces deletrean las mayusculas) y con las abreviaturas de medida desarrolladas.
    // Solo se desarrollan las inequivocas: "un" o "g" sueltas pueden ser otra cosa y quedan como estan.
    function productoHablado(nombre) {
        return String(nombre == null ? '' : nombre)
            .toLowerCase()
            .replace(/(\d)[.,](\d)/g, '$1 coma $2')
            .replace(/(\d)\s*(kgs?|grs?|lts?|ml|cc)(?![a-záéíóúñ])\.?/g, '$1 $2')
            .replace(/(^|\s)x\s*(?=\d)/g, '$1por ')
            .replace(/(^|\s)c\/\s*/g, '$1con ')
            .replace(/(^|\s)s\/\s*/g, '$1sin ')
            .replace(/(^|\s)kgs?(?=\s|$)/g, '$1kilos')
            .replace(/(^|\s)grs?(?=\s|$)/g, '$1gramos')
            .replace(/(^|\s)lts?(?=\s|$)/g, '$1litros')
            .replace(/(^|\s)ml(?=\s|$)/g, '$1mililitros')
            .replace(/(^|\s)cc(?=\s|$)/g, '$1centímetros cúbicos')
            .replace(/\s+/g, ' ')
            .trim();
    }

    // Frase de un item { producto, cantidad }. Con nombrarProducto en false dice solo la cantidad.
    function fraseItem(item, nombrarProducto) {
        var cantidad = numeroHablado(item.cantidad);
        var producto = nombrarProducto ? productoHablado(item.producto) : '';
        return producto ? producto + ', ' + cantidad : cantidad;
    }

    function fraseFinal(cantidadItems) {
        return 'Fin. ' + cantidadItems + (cantidadItems === 1 ? ' ítem' : ' ítems');
    }

    // Mejor voz en español: primero las instaladas en el equipo (las otras mandan el texto a un servidor del navegador) y, entre ellas, la
    // argentina, despues la latina y despues cualquier español. null si no hay ninguna.
    function elegirVoz(voces) {
        var preferidas = ['es-ar', 'es-419', 'es-mx', 'es-us'];
        var puntaje = function (voz) {
            var idioma = String(voz.lang || '').toLowerCase().replace('_', '-');
            var posicion = preferidas.indexOf(idioma);
            return (voz.localService ? 100 : 0) + (posicion < 0 ? 0 : preferidas.length - posicion);
        };
        var elegida = null;
        Array.prototype.forEach.call(voces || [], function (voz) {
            if (!/^es([-_]|$)/i.test(voz.lang || '')) return;
            if (!elegida || puntaje(voz) > puntaje(elegida)) elegida = voz;
        });
        return elegida;
    }

    // Donde seguir si la tabla cambio durante la lectura (se corrigio, agrego o quito una linea): el mismo item si sigue estando; si no, la
    // misma posicion.
    function ubicar(items, clave, posicion) {
        for (var i = 0; i < items.length; i++) {
            if (items[i].clave === clave) return i;
        }
        return Math.min(posicion, items.length);
    }

    // Preferencias de este navegador. Lo que falte o sea invalido queda en el valor por defecto (nombrar el producto, velocidad normal).
    function normalizarPreferencias(texto) {
        var leidas = null;
        try {
            leidas = JSON.parse(texto);
        } catch (e) {
            leidas = null; // guardado roto: se transforma en los valores por defecto
        }
        var velocidadValida = !!leidas && VELOCIDADES.some(function (v) { return v.valor === leidas.velocidad; });
        return {
            nombrarProducto: !(leidas && leidas.nombrarProducto === false),
            velocidad: velocidadValida ? leidas.velocidad : 1
        };
    }

    // ---------- Preferencias ----------

    function leerPreferencias() {
        try {
            return normalizarPreferencias(window.localStorage.getItem(CLAVE_PREFERENCIAS));
        } catch (e) {
            console.warn('[lectura-voz] No se pudieron leer las preferencias', e);
            return normalizarPreferencias(null);
        }
    }

    function guardarPreferencias(preferencias) {
        try {
            window.localStorage.setItem(CLAVE_PREFERENCIAS, JSON.stringify(preferencias));
        } catch (e) {
            console.warn('[lectura-voz] No se pudieron guardar las preferencias', e);
        }
    }

    // ---------- Lector ----------

    function htmlBarra() {
        var boton = function (accion, icono, titulo) {
            return '<button type="button" class="btn btn-sm btn-outline-primary" data-lectura="' + accion + '" title="' + titulo + '" aria-label="' + titulo
                + '" data-sin-foco tabindex="-1" data-edit-readonly-ignore="true"><i class="fas ' + icono + '" aria-hidden="true"></i></button>';
        };
        return boton('anterior', 'fa-step-backward', 'Ítem anterior')
            + boton('pausa', 'fa-pause', 'Pausar')
            + boton('repetir', 'fa-redo', 'Repetir este ítem')
            + boton('siguiente', 'fa-step-forward', 'Ítem siguiente')
            + '<span class="lectura-voz-estado" aria-hidden="true"></span>'
            + '<label class="lectura-voz-opcion"><input type="checkbox" data-lectura-opcion="producto" data-edit-readonly-ignore="true" /> Nombrar producto</label>'
            + '<label class="lectura-voz-opcion">Velocidad <select class="custom-select custom-select-sm" data-lectura-opcion="velocidad" data-edit-readonly-ignore="true">'
            + VELOCIDADES.map(function (v) { return '<option value="' + v.valor + '">' + v.texto + '</option>'; }).join('')
            + '</select></label>'
            + boton('cerrar', 'fa-times', 'Terminar la lectura');
    }

    /* Crea el lector de una tabla. Opciones:
       - tabla: elemento que se lee; si deja de verse (se cierra o minimiza su ventana) la lectura termina sola.
       - barra: elemento vacio y oculto (hidden) donde se arman los controles.
       - obtenerItems(): items en el orden que se ve: [{ clave, producto, cantidad }]. clave identifica al item aunque cambie de lugar.
       - filaDeItem(item): <tr> del item, para resaltarlo.
       - avisar(mensaje): muestra un aviso al usuario.
       Devuelve { iniciar, terminar, refrescar }. */
    function crear(opciones) {
        var barra = opciones.barra;
        var voz = window.speechSynthesis;
        var preferencias = leerPreferencias();
        // turno: cada frase nueva lo incrementa; los eventos de una frase cancelada llegan tarde y se ignoran por no coincidir.
        var estado = { abierta: false, pausada: false, posicion: 0, clave: null, turno: 0, relojes: [], frase: null };

        barra.innerHTML = htmlBarra();
        var estadoTexto = barra.querySelector('.lectura-voz-estado');
        var casillaProducto = barra.querySelector('[data-lectura-opcion="producto"]');
        var selectorVelocidad = barra.querySelector('[data-lectura-opcion="velocidad"]');
        var botonPausa = barra.querySelector('[data-lectura="pausa"]');
        casillaProducto.checked = preferencias.nombrarProducto;
        selectorVelocidad.value = String(preferencias.velocidad);

        function esperar(accion, ms) {
            estado.relojes.push(window.setTimeout(accion, ms));
        }

        function callar() {
            estado.turno++;
            estado.relojes.forEach(function (reloj) { window.clearTimeout(reloj); });
            estado.relojes = [];
            if (voz) voz.cancel();
        }

        function quitarResaltado() {
            Array.prototype.forEach.call(opciones.tabla.querySelectorAll('.lectura-voz-actual'), function (fila) {
                fila.classList.remove('lectura-voz-actual');
            });
        }

        function resaltar(item, acercar) {
            quitarResaltado();
            var fila = item && opciones.filaDeItem(item);
            if (!fila) return;
            fila.classList.add('lectura-voz-actual');
            // 'center' y no 'nearest': deja a la vista los items de alrededor y no queda tapado por el encabezado fijo.
            if (acercar) fila.scrollIntoView({ block: 'center' });
        }

        function pintarPausa() {
            var titulo = estado.pausada ? 'Seguir' : 'Pausar';
            botonPausa.title = titulo;
            botonPausa.setAttribute('aria-label', titulo);
            botonPausa.innerHTML = '<i class="fas ' + (estado.pausada ? 'fa-play' : 'fa-pause') + '" aria-hidden="true"></i>';
        }

        function terminar() {
            if (!estado.abierta) return;
            callar();
            estado.abierta = false;
            estado.pausada = false;
            barra.hidden = true;
            quitarResaltado();
        }

        function fallar(mensaje) {
            terminar();
            opciones.avisar(mensaje);
        }

        // Dice una frase y al terminar llama a alTerminar. Las pausas se hacen cortando y repitiendo el item: pause() no anda en Android.
        function decir(texto, alTerminar) {
            callar();
            var turno = estado.turno;
            var vigente = function () { return estado.abierta && estado.turno === turno; };
            var arranco = false;
            var frase = new window.SpeechSynthesisUtterance(texto);
            var vozElegida = elegirVoz(voz.getVoices());
            frase.lang = vozElegida ? vozElegida.lang : 'es-AR';
            if (vozElegida) frase.voice = vozElegida;
            frase.rate = preferencias.velocidad;
            frase.onstart = function () { arranco = true; };
            frase.onend = function () { if (vigente()) alTerminar(); };
            frase.onerror = function (e) {
                if (!vigente()) return;
                console.warn('[lectura-voz] Error de la voz del navegador', e.error);
                fallar('No se pudo leer en voz alta. Revisá el sonido y que el equipo tenga instalada una voz en español.');
            };
            estado.frase = frase; // referencia viva: sin ella Chrome puede descartar la frase y no avisar que termino
            esperar(function () { if (vigente()) voz.speak(frase); }, ESPERA_TRAS_CANCELAR_MS);
            esperar(function () {
                if (vigente() && !arranco) fallar('La voz del navegador no respondió. Probá de nuevo o usá Chrome o Edge.');
            }, LIMITE_INICIO_MS);
        }

        // Lee el item de una posicion y encadena el siguiente. Pide los items cada vez: asi dice lo que hay ahora en la tabla.
        function leerPosicion(posicion) {
            // Ventana cerrada o minimizada con la lectura en curso: no seguir hablando de algo que no se ve.
            if (!opciones.tabla.isConnected || !opciones.tabla.getClientRects().length) {
                terminar();
                return;
            }
            var items = opciones.obtenerItems();
            if (!items.length) {
                terminar();
                return;
            }
            estado.pausada = false;
            pintarPausa();
            if (posicion >= items.length) {
                quitarResaltado();
                estadoTexto.textContent = 'Fin';
                decir(fraseFinal(items.length), terminar);
                return;
            }
            var item = items[Math.max(0, posicion)];
            estado.posicion = Math.max(0, posicion);
            estado.clave = item.clave;
            estadoTexto.textContent = (estado.posicion + 1) + ' de ' + items.length;
            resaltar(item, true);
            decir(fraseItem(item, preferencias.nombrarProducto), function () {
                esperar(function () { leerPosicion(posicionActual() + 1); }, PAUSA_ENTRE_ITEMS_MS / preferencias.velocidad);
            });
        }

        function posicionActual() {
            var items = opciones.obtenerItems();
            var posicion = ubicar(items, estado.clave, estado.posicion);
            // Si el item actual ya no esta (lo quitaron), en su lugar quedo el siguiente: se resta uno para no saltearlo.
            return items[posicion] && items[posicion].clave === estado.clave ? posicion : posicion - 1;
        }

        function pausar() {
            callar();
            estado.pausada = true;
            pintarPausa();
        }

        function iniciar() {
            if (!voz || typeof window.SpeechSynthesisUtterance !== 'function') {
                opciones.avisar('Este navegador no puede leer en voz alta. Usá Chrome o Edge.');
                return;
            }
            if (!opciones.obtenerItems().length) {
                opciones.avisar('Todavía no hay ítems para leer.');
                return;
            }
            estado.abierta = true;
            barra.hidden = false;
            leerPosicion(0);
        }

        // La pantalla la llama al redibujar la tabla: las filas son otras y hay que volver a marcar la actual.
        function refrescar() {
            if (!estado.abierta) return;
            var items = opciones.obtenerItems();
            if (!items.length) {
                terminar();
                return;
            }
            var actual = items.filter(function (item) { return item.clave === estado.clave; })[0];
            resaltar(actual, false);
        }

        barra.addEventListener('click', function (e) {
            var boton = e.target.closest('[data-lectura]');
            if (!boton || !estado.abierta) return;
            switch (boton.getAttribute('data-lectura')) {
                case 'anterior': leerPosicion(Math.max(0, posicionActual() - 1)); break;
                case 'siguiente': leerPosicion(posicionActual() + 1); break;
                case 'repetir': leerPosicion(Math.max(0, posicionActual())); break;
                case 'pausa':
                    if (estado.pausada) leerPosicion(Math.max(0, posicionActual()));
                    else pausar();
                    break;
                case 'cerrar': terminar(); break;
            }
        });

        // Las opciones no son datos del registro: se corta el evento para que el formulario no lo tome como un cambio sin guardar.
        ['input', 'change'].forEach(function (nombre) {
            barra.addEventListener(nombre, function (e) {
                e.stopPropagation();
                if (nombre !== 'change') return;
                preferencias.nombrarProducto = casillaProducto.checked;
                preferencias.velocidad = Number(selectorVelocidad.value);
                guardarPreferencias(preferencias);
                // La velocidad de una frase no se puede cambiar mientras suena: se repite el item para que el cambio se note en el momento.
                if (e.target === selectorVelocidad && estado.abierta && !estado.pausada) leerPosicion(Math.max(0, posicionActual()));
            });
        });

        // Al salir de la pagina el navegador seguiria hablando.
        window.addEventListener('pagehide', terminar);

        // Las voces se cargan en segundo plano: pedirlas ahora hace que esten listas al tocar el parlante.
        if (voz) voz.getVoices();

        return { iniciar: iniciar, terminar: terminar, refrescar: refrescar };
    }

    window.LecturaVoz = {
        crear: crear,
        // Expuestas para los tests.
        numeroHablado: numeroHablado,
        productoHablado: productoHablado,
        fraseItem: fraseItem,
        fraseFinal: fraseFinal,
        elegirVoz: elegirVoz,
        ubicar: ubicar,
        normalizarPreferencias: normalizarPreferencias
    };
})(window);
