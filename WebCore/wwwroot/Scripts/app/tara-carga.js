// Aviso de tara en las pantallas de carga: Movimientos, Stock, Elaborados > Carga e Ingreso rapido (2026-12-10, ver
// docs/DECISIONS.md "Taras de balanza"). Une el detector compartido (Scripts/carnisys-tara.js, mismas reglas que el POS) con
// la pantalla: etiqueta ambar con la tara, advertencia flotante con «Registrar igual» (o barra espaciadora) cuando el producto
// rompe una regla, y la tara con que se peso cada linea. El POS pinta lo suyo en pos-balanza.js.
// Tests: WebCore.Tests/js/tara-carga.test.js (la logica corre sin DOM: la vista se puede inyectar).
//
// Uso en una pantalla:
//   var tara = CarnisysTaraCarga.create({ campo: '#txtCantKgs', carga: 'del movimiento', onConfirmar: agregar });
//   tara.lectura(lecturaNormalizada)      en cada lectura de la balanza
//   tara.antesDeAgregar(usaBalanza)       al final de la validacion; false = hay advertencia, no agregar
//   tara.registrar(usaBalanza)            al agregar la linea -> { taraGramos, advertida }
//   tara.descartar()                      cambio de producto
//   tara.pausar()                         se apago o se corto la balanza (esconde la etiqueta hasta la proxima lectura;
//                                         lectura() lo llama solo con mas de silencioMaxMs sin peso)
//   tara.quitarTara()                     la balanza no tiene tara (tocar la etiqueta o «No hay tara»; 2026-12-11)
//   tara.lecturaFondo(payload)            onPesoFondo del cliente de balanza: la tara se ve aunque la pantalla no lea los kilos
(function (window) {
    'use strict';

    // La tara es la de la balanza de la PC: la comparten estas pantallas, el POS y Expendios, en cualquier pestana (2026-12-11).
    var STORAGE_KEY = (window.CarnisysTara && window.CarnisysTara.CLAVE_COMPARTIDA) || 'carnisys-tara-balanza';
    var ANCHO_ADVERTENCIA_PX = 352;
    var MARGEN_PX = 8;

    // Kilos con 3 decimales al estilo argentino (1,040).
    function formatKg(valor) {
        return (Number(valor) || 0).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
    }

    // Texto chico junto a los kilos de la linea; '' si se peso sin tara. taraGramos es entero (asi viaja al servidor).
    function htmlLinea(taraGramos) {
        var gramos = Number(taraGramos) || 0;
        return gramos > 0 ? '<span class="tara-linea">tara ' + formatKg(gramos / 1000) + '</span>' : '';
    }

    function textoAdvertencia(adv, carga, ventanaSegundos) {
        var kg = formatKg(adv.taraKg);
        if (adv.regla === 'TARA_VENTA_ANTERIOR') return 'Primer producto ' + carga + ' y la balanza tiene una tara de ' + kg + ' kg.';
        if (adv.regla === 'TARA_VENCIDA') return 'Pasaron más de ' + ventanaSegundos + ' s desde que se taró (' + kg + ' kg).';
        return 'La tara de ' + kg + ' kg ya se usó en el producto anterior. Volvé a tarar.';
    }

    function pitar(nombre) {
        if (window.BusquedaFeedback && typeof window.BusquedaFeedback[nombre] === 'function') window.BusquedaFeedback[nombre]();
    }

    // ------------------------------------------------------------------------------------------------------------------
    // Vista sobre el DOM. cfg.campo = selector del input de kilos. Etiquetas: .js-tara-chip; texto bajo el campo: .js-tara-info.
    // ------------------------------------------------------------------------------------------------------------------
    function crearVista(cfg, confirmar, quitar) {
        var documento = window.document;
        var pintado = null;
        var tarjeta = null;

        function campo() { return documento.querySelector(cfg.campo); }

        // La advertencia flota debajo del campo (no mueve nada): se acomoda para no salirse del contenedor en pantalla angosta.
        function ubicar() {
            var input = campo();
            if (!tarjeta || !input) return;
            var host = input.parentElement;
            var limite = documento.body;
            var rLimite = limite.getBoundingClientRect();
            var rCampo = input.getBoundingClientRect();
            var rHost = host.getBoundingClientRect();
            var ancho = Math.min(ANCHO_ADVERTENCIA_PX, rLimite.width - MARGEN_PX * 2);
            var izquierda = Math.min(rCampo.left, rLimite.right - MARGEN_PX - ancho);
            izquierda = Math.max(izquierda, rLimite.left + MARGEN_PX);
            tarjeta.style.width = ancho + 'px';
            tarjeta.style.left = (izquierda - rHost.left) + 'px';
            tarjeta.style.top = (rCampo.bottom - rHost.top + 2) + 'px';
        }

        function quitarTarjeta() {
            if (tarjeta && tarjeta.parentElement) tarjeta.parentElement.removeChild(tarjeta);
            tarjeta = null;
            var input = campo();
            if (input) input.classList.remove('tara-campo-adv');
        }

        function crearTarjeta(texto) {
            var input = campo();
            if (!input) return;
            var host = input.parentElement;
            host.classList.add('tara-host');
            input.classList.add('tara-campo-adv');

            tarjeta = documento.createElement('div');
            tarjeta.className = 'tara-adv';
            tarjeta.setAttribute('role', 'alert');
            var icono = documento.createElement('i');
            icono.className = 'fas fa-exclamation-triangle';
            icono.setAttribute('aria-hidden', 'true');
            var detalle = documento.createElement('span');
            detalle.className = 'tara-adv-detalle';
            detalle.textContent = 'Si estás seguro, presioná la barra espaciadora o tocá Registrar igual.';
            var boton = documento.createElement('button');
            boton.type = 'button';
            boton.className = 'btn btn-sm btn-warning';
            boton.textContent = 'Registrar igual';
            boton.addEventListener('click', function (e) {
                e.preventDefault();
                confirmar('BOTON');
            });
            // «No hay tara» (2026-12-11): la balanza no tiene tara y el sistema no vio que se quito.
            var botonQuitar = documento.createElement('button');
            botonQuitar.type = 'button';
            botonQuitar.className = 'btn btn-sm btn-outline-secondary tara-adv-quitar';
            botonQuitar.textContent = 'No hay tara';
            botonQuitar.addEventListener('click', function (e) {
                e.preventDefault();
                quitar();
            });
            tarjeta.appendChild(icono);
            tarjeta.appendChild(documento.createTextNode(' ' + texto));
            tarjeta.appendChild(detalle);
            tarjeta.appendChild(boton);
            tarjeta.appendChild(botonQuitar);
            host.appendChild(tarjeta);
            ubicar();
        }

        // Barra espaciadora = «Registrar igual», con el foco en cualquier lado que no sea un campo donde se escribe.
        documento.addEventListener('keydown', function (e) {
            if (!tarjeta || !(e.key === ' ' || e.code === 'Space')) return;
            if (documento.querySelector('.modal.show, .swal2-container')) return;
            var destino = e.target;
            var escribe = destino && destino !== campo() && (destino.isContentEditable || destino.tagName === 'TEXTAREA'
                || (destino.tagName === 'INPUT' && !/^(checkbox|radio|button)$/.test(destino.type)));
            if (escribe) return;
            e.preventDefault();
            e.stopPropagation();
            confirmar('ESPACIO');
        }, true);
        window.addEventListener('resize', ubicar);
        // Tocar la etiqueta o el texto de la tara la borra a mano (2026-12-11).
        documento.addEventListener('click', function (e) {
            var destino = e.target && e.target.closest ? e.target.closest('.js-tara-chip, .js-tara-info') : null;
            if (!destino || destino.classList.contains('d-none')) return;
            e.preventDefault();
            quitar();
        });

        return {
            // estado = { taraKg, aproximada, advertencia }. Se llama en cada lectura (250 ms): solo toca el DOM si algo cambio.
            pintar: function (estado) {
                var clave = estado.taraKg + '|' + estado.aproximada + '|' + estado.advertencia;
                if (clave === pintado) return;
                pintado = clave;

                var hayTara = estado.taraKg > 0;
                var kg = formatKg(estado.taraKg);
                // Tara aproximada (error de la balanza al tarar, 2026-12-12): el texto dice que es "al menos" ese valor.
                var texto = window.CarnisysTara && window.CarnisysTara.textoTara
                    ? window.CarnisysTara.textoTara(estado, kg) : 'La balanza tiene una tara de ' + kg + ' kg';
                var titulo = hayTara ? texto.replace(/\.$/, '') + '. Tocar si la balanza no tiene tara.' : '';
                var cruz = ' <span class="tara-quitar" aria-hidden="true">&times;</span>';
                Array.prototype.forEach.call(documento.querySelectorAll('.js-tara-chip'), function (chip) {
                    chip.classList.toggle('d-none', !hayTara);
                    chip.title = titulo;
                    chip.setAttribute('role', 'button');
                    chip.innerHTML = hayTara ? '<i class="fas fa-balance-scale" aria-hidden="true"></i> Tara ' + (estado.aproximada ? '&ge; ' : '') + kg + ' kg' + cruz : '';
                });
                Array.prototype.forEach.call(documento.querySelectorAll('.js-tara-info'), function (info) {
                    info.classList.toggle('d-none', !hayTara);
                    info.title = titulo;
                    info.setAttribute('role', 'button');
                    info.innerHTML = hayTara ? '<i class="fas fa-balance-scale" aria-hidden="true"></i> ' + texto + cruz : '';
                });

                quitarTarjeta();
                if (estado.advertencia) crearTarjeta(estado.advertencia);
            },
            sacudir: function () {
                if (!tarjeta) return;
                tarjeta.classList.remove('tara-adv-parpadeo');
                void tarjeta.offsetWidth; // fuerza el reflow para reiniciar la animacion
                tarjeta.classList.add('tara-adv-parpadeo');
            }
        };
    }

    // opciones: { campo, carga ('del movimiento' | 'de la carga'), onConfirmar(via),
    //             config (por defecto window.CarnisysTaraConfig), vista y detector (solo tests) }
    function create(opciones) {
        var cfg = opciones || {};
        var config = cfg.config || window.CarnisysTaraConfig || {};
        var ventanaSegundos = Number(config.ventanaTaraSegundos) || 60;
        var carga = cfg.carga || 'de la carga';
        var detector = cfg.detector || null;
        if (!detector && window.CarnisysTara && config.avisoHabilitado !== false) {
            var almacen = null;
            try { almacen = window.localStorage || null; } catch (e) { almacen = null; } // bloqueado: sin memoria al recargar
            detector = window.CarnisysTara.create({
                taraMinimaKg: config.taraMinimaKg,
                ventanaMs: ventanaSegundos * 1000,
                minutosTaraRecordada: config.minutosTaraRecordada,
                storage: almacen,
                storageKey: STORAGE_KEY
            });
        }

        var advertencia = null;   // regla que freno el ultimo intento de agregar
        var confirmada = false;   // el usuario eligio registrar igual
        var pitadoPara = null;    // producto para el que ya sono el pitido de tara
        var pausada = false;      // sin balanza no se muestra una tara que puede haber cambiado
        var vista = detector ? (cfg.vista || crearVista(cfg, confirmar, quitarTara)) : null;

        function pintar() {
            if (!detector) return;
            vista.pintar({
                taraKg: pausada ? 0 : detector.estado().taraKg,
                aproximada: pausada ? null : detector.estado().aproximada,
                advertencia: advertencia ? textoAdvertencia(advertencia, carga, ventanaSegundos) : ''
            });
        }

        function descartar() {
            advertencia = null;
            confirmada = false;
            pintar();
        }

        function pausar() {
            pausada = true;
            descartar();
        }

        // Borrar la tara a mano (etiqueta, texto o «No hay tara» de la advertencia): queda en 0 y se cierra la advertencia.
        function quitarTara() {
            if (!detector) return false;
            var resultado = detector.quitarTara();
            descartar();
            var input = vista && cfg.campo && window.document ? window.document.querySelector(cfg.campo) : null;
            if (input && typeof input.focus === 'function') input.focus();
            return !!resultado.evento;
        }

        function confirmar(via) {
            if (!advertencia) return false;
            confirmada = true;
            if (typeof cfg.onConfirmar === 'function') cfg.onConfirmar(via || 'ESPACIO');
            return true;
        }

        // Cada lectura valida pasa por el detector. Tarar de nuevo, borrar la tara o mover la bolsa borran la advertencia.
        function lectura(datos) {
            if (!detector || !datos) return;
            // Lecturas intermedias del agente 2.2+ (la trama corta del peso estable antes del 0 de la TARA, 2026-12-12).
            var intermedias = detector.registrarRecientes(datos);
            if (intermedias.evento) {
                advertencia = null;
                confirmada = false;
            }
            // Sin peso (vencida, "Sin respuesta", trama rara): la Systel no responde mientras aplica la TARA. Se marca para la
            // regla 2c y la etiqueta sigue a la vista; recien con mas de silencioMaxMs sin peso se toma como balanza cortada.
            if (window.CarnisysTara.sinPeso(datos)) {
                var silencio = detector.marcarSilencio(datos.error, datos.secuencia, undefined, datos.codigo);
                if (silencio.msSinPeso > detector.config().silencioMaxMs) pausar();
                else if (intermedias.evento) pintar();
                return;
            }
            pausada = false;
            var resultado = detector.registrarLectura({ peso: datos.peso, inestable: datos.inestable === true, secuencia: datos.secuencia });
            if (resultado.evento) {
                advertencia = null;
                confirmada = false;
            }
            pintar();
        }

        // Lectura de fondo (onPesoFondo de carnisys.balanza.js, 2026-12-11): la balanza se sigue leyendo para la tara aunque la
        // pantalla no la use para los kilos (sin producto, tilde apagado). Recibe la respuesta cruda del agente.
        function lecturaFondo(payload) {
            if (!payload || !window.CarnisysBalanzaUtils) return;
            lectura(window.CarnisysBalanzaUtils.normalize(payload));
        }

        // Otra pantalla o pestana de la PC cambio la tara (localStorage): se toma y se cierra la advertencia.
        if (detector && typeof window.addEventListener === 'function') {
            window.addEventListener('storage', function (e) {
                if (e.key !== STORAGE_KEY) return;
                var resultado = detector.sincronizar();
                if (!resultado.evento && !resultado.aviso) return;
                if (resultado.evento) {
                    advertencia = null;
                    confirmada = false;
                }
                pintar();
            });
        }

        // Ultimo chequeo antes de agregar. usaBalanza = los kilos de la linea salen de la balanza.
        function antesDeAgregar(usaBalanza) {
            if (!detector || !usaBalanza) return true;
            if (advertencia && confirmada) return true;
            var evaluacion = detector.evaluarRegistro();
            if (!evaluacion.advertir) {
                descartar();
                return true;
            }
            var yaEstaba = !!advertencia;
            advertencia = evaluacion;
            pitar('beepError');
            pintar();
            if (yaEstaba) vista.sacudir();
            return false;
        }

        // La linea quedo agregada: consume la tara y devuelve con cuanta se peso (0 = sin tara).
        function registrar(usaBalanza) {
            if (!detector || !usaBalanza) {
                descartar();
                return { taraGramos: 0, advertida: false };
            }
            var marca = detector.registrarLinea();
            var advertida = !!(advertencia && confirmada);
            pitadoPara = null;
            descartar();
            return { taraGramos: Math.round(marca.taraKg * 1000), advertida: advertida };
        }

        // Pitido distinto de los demas cuando se va a pesar un producto con la balanza tarada (una vez por producto).
        function avisarAlPesar(claveProducto) {
            if (!detector || !claveProducto || claveProducto === pitadoPara || !(detector.estado().taraKg > 0)) return;
            pitadoPara = claveProducto;
            pitar('beepTara');
        }

        // Empieza otra carga: el proximo producto pesado vuelve a ser el primero.
        function nuevaCarga() {
            if (detector) detector.nuevaVenta();
            pitadoPara = null;
            descartar();
        }

        pintar();

        return {
            lectura: lectura,
            lecturaFondo: lecturaFondo,
            antesDeAgregar: antesDeAgregar,
            registrar: registrar,
            confirmar: confirmar,
            quitarTara: quitarTara,
            descartar: descartar,
            pausar: pausar,
            nuevaCarga: nuevaCarga,
            avisarAlPesar: avisarAlPesar,
            tieneAdvertencia: function () { return !!advertencia; }
        };
    }

    window.CarnisysTaraCarga = { create: create, htmlLinea: htmlLinea, formatKg: formatKg };
})(window);
