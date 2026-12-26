// Port literal de Web/Scripts/app/pos-balanza.js (batch 4, ver
// docs/10-migracion-aspnet-core/PLAN-POS-UI.md). Sin cambios de logica -- depende de
// Scripts/carnisys.balanza.js (tambien portado sin cambios), degrada solo a modo manual si el
// agente local (http://127.0.0.1:5100) no responde.
// 2026-11-10: con peso inestable ya no hay modal: el aviso va debajo de Cantidad (#avisoCantidadPOS,
// presente en Ventas/POS y PuntosExpendio/POS) y el cursor queda en Cantidad para reintentar con Enter.
// 2026-11-20: Cantidad en modo balanza muestra y valida SOLO la lectura vigente (CarnisysBalanza.lecturaVigente): una lectura
// congelada, con error o sin respuesta del agente deja de verse al vencer (docs/DECISIONS.md "Balanza: lectura vigente").
// 2026-12-09: reglas de tara (docs/DECISIONS.md "Taras de balanza", reemplaza el cruce sin cero del 2026-12-07). Alimenta el
// detector compartido Scripts/carnisys-tara.js con cada lectura y, debajo de Cantidad:
//  - con la balanza tarada muestra un aviso informativo «La balanza tiene una tara de X kg» y, al elegir un producto pesable
//    (Enter en el codigo), suena el pitido de tara (BusquedaFeedback.beepTara);
//  - si el producto rompe una regla (primer producto de la venta con tara, tara usada, repetida o vencida), Enter NO
//    registra: aviso ambar y pitido de error; se registra igual con la barra espaciadora o el boton «Registrar igual». Tarar de nuevo o mover la bolsa
//    borra el aviso. Cada advertencia resuelta (confirmada o descartada) va al registro del admin (pos-tara-registro.js).
//  - 2026-12-11: los dos avisos traen el boton «No hay tara» para borrarla a mano si el sistema no vio que se quito.
//  - 2026-12-11: con la lectura apagada (manual, producto por unidad) la balanza se sigue leyendo para la tara
//    (onPesoFondo de carnisys.balanza.js); la tara se ve con la balanza conectada aunque el producto sea por unidad.
(function (window, $) {
    'use strict';

    function createPOSBalanza(options) {
        var state = {
            modoCantidad: 'Manual',
            productoActual: null,
            lecturaSuspendida: false,
            ultimaLectura: null,
            agenteDisponible: false,
            agenteDetectado: false,
            balanzaConectada: false,
            avisoAgenteMostrado: false,
            avisoInestable: '',                 // texto del aviso de peso inestable (lo prende el Enter, lo apaga estabilizar)
            advertenciaTara: null,              // regla de tara que freno el ultimo Enter: { regla, taraKg, segundos, t }
            confirmacionTara: '',               // 'ESPACIO' | 'BOTON': el vendedor eligio registrar igual
            avisoPintado: null                  // ultimo aviso dibujado (evita rehacer el DOM en cada lectura de 250 ms)
        };

        // La tara guardada sobrevive a la recarga del POS ("Nueva venta", F5). Si el navegador bloquea el almacenamiento se
        // sigue sin memoria (solo se pierde la tara guardada tras recargar).
        // 2026-12-11: localStorage con la clave comun de la balanza (CarnisysTara.CLAVE_COMPARTIDA): la tara es de la balanza de
        // la PC, asi que la ven igual Ventas, Expendios y las pantallas de carga, en cualquier pestana.
        function almacenamientoPestana() {
            try { return window.localStorage || null; } catch (e) { return null; }
        }

        // Detector de taras (Scripts/carnisys-tara.js). Sin el script o con el aviso apagado por config, el POS sigue como antes.
        var taraCfg = options.tara || {};
        var ventanaTaraSegundos = Number(taraCfg.ventanaTaraSegundos) || 60;
        var detectorTara = (window.CarnisysTara && taraCfg.avisoHabilitado !== false)
            ? window.CarnisysTara.create({
                taraMinimaKg: taraCfg.taraMinimaKg,
                ventanaMs: ventanaTaraSegundos * 1000,
                minutosTaraRecordada: taraCfg.minutosTaraRecordada,
                storage: almacenamientoPestana(),
                storageKey: window.CarnisysTara.CLAVE_COMPARTIDA
            })
            : null;

        // Otra pantalla o pestana de la PC cambio la tara: se toma y se repintan el aviso y el pie.
        if (detectorTara) {
            window.addEventListener('storage', function (e) {
                if (e.key !== window.CarnisysTara.CLAVE_COMPARTIDA) return;
                var resultado = detectorTara.sincronizar();
                if (!resultado.evento && !resultado.aviso) return;
                if (resultado.evento && state.advertenciaTara) resolverAdvertencia('DESCARTADA');
                pintarAvisoCantidad();
                if (state.balanzaConectada) options.showNotice(textoPieTara());
            });
        }
        var onAdvertenciaTara = typeof taraCfg.onAdvertencia === 'function' ? taraCfg.onAdvertencia : null;

        var mensajes = {
            sinAgente: 'No se detectó el agente local de balanza. Puede continuar con carga manual.',
            desconectada: 'Balanza desconectada',
            perdida: 'Se perdió la conexión con la balanza. Cargue la cantidad a mano o vuelva a activarla con *.',
            inestable: 'Peso inestable, espere y presione Enter',
            pesoCero: 'No se puede registrar un peso menor o igual a cero.',
            taraConfirmar: 'Si estás seguro, presioná la barra espaciadora o tocá Registrar igual.'
        };

        // Payload del agente normalizado (marca 'vencida' y la trata como no conectada). Sin el cliente, se usa tal cual.
        function normalizar(data) {
            if (!data) return null;
            return window.CarnisysBalanzaUtils && typeof window.CarnisysBalanzaUtils.normalize === 'function'
                ? window.CarnisysBalanzaUtils.normalize(data)
                : data;
        }

        function lecturaVigente() {
            return window.CarnisysBalanza && typeof window.CarnisysBalanza.lecturaVigente === 'function'
                ? window.CarnisysBalanza.lecturaVigente()
                : null;
        }

        function esPesable(producto) {
            return !!(producto && producto.pesable === true);
        }

        function parseCantidad(value) {
            var text = String(value == null ? '' : value).trim();
            if (!text) return NaN;

            text = text.replace(/[^0-9,.\-]/g, '');
            if (!text) return NaN;

            var firstSep = text.search(/[.,]/);
            if (firstSep >= 0) {
                var intPart = text.slice(0, firstSep).replace(/[.,]/g, '');
                var decPart = text.slice(firstSep + 1).replace(/[.,]/g, '');
                text = intPart + '.' + decPart;
            } else {
                text = text.replace(/[.,]/g, '');
            }

            var number = parseFloat(text);
            return isNaN(number) ? NaN : number;
        }

        function setEstado(text, percent, css) {
            $('#estadoBalanza').text(text || 'Desconocida');
            $('#barraBalanza')
                .removeClass('bg-success bg-warning bg-danger bg-secondary')
                .addClass(css || 'bg-secondary')
                .css('width', (percent || 0) + '%');
        }

        // Kilos con 3 decimales al estilo argentino (1,000). El signo menos tipografico para que se lea bien.
        function formatKg(valor) {
            var numero = Math.abs(Number(valor) || 0).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 });
            return (Number(valor) < 0 ? '\u2212' : '') + numero;
        }

        function estadoTara() {
            return detectorTara ? detectorTara.estado() : null;
        }

        function pitar(nombre) {
            if (window.BusquedaFeedback && typeof window.BusquedaFeedback[nombre] === 'function') {
                window.BusquedaFeedback[nombre]();
            }
        }

        // Texto de la advertencia segun la regla que rompio el producto (ver carnisys-tara.js evaluarRegistro).
        function textoAdvertencia(adv) {
            var kg = formatKg(adv.taraKg);
            if (adv.regla === 'TARA_VENTA_ANTERIOR') return 'Primer producto de la venta y la balanza tiene una tara de ' + kg + ' kg.';
            if (adv.regla === 'TARA_VENCIDA') return 'Pasaron más de ' + ventanaTaraSegundos + ' s desde que se taró (' + kg + ' kg).';
            return 'La tara de ' + kg + ' kg ya se usó en el producto anterior. Volvé a tarar.';
        }

        // Arma el aviso debajo de Cantidad segun prioridad: advertencia de tara (ambar, con boton) > peso inestable >
        // informacion de la tara guardada (tambien ambar, sin boton; no frena).
        function calcularAviso() {
            if (state.advertenciaTara) {
                return { clase: 'advertencia', texto: textoAdvertencia(state.advertenciaTara), detalle: mensajes.taraConfirmar };
            }
            if (state.avisoInestable) {
                return { clase: 'inestable', texto: state.avisoInestable, detalle: '' };
            }
            var tara = estadoTara();
            if (tara && tara.taraKg > 0) {
                return { clase: 'info', texto: window.CarnisysTara.textoTara(tara, formatKg(tara.taraKg)), detalle: '' };
            }
            return null;
        }

        // Dibuja el aviso de Cantidad (o lo borra). Devuelve false si la vista no tiene el contenedor, para que el
        // llamador caiga al modal de siempre.
        function pintarAvisoCantidad() {
            var $aviso = $('#avisoCantidadPOS');
            if (!$aviso.length) {
                return false;
            }

            var aviso = calcularAviso();
            var clave = aviso ? aviso.clase + '|' + aviso.texto + '|' + aviso.detalle : '';
            if (clave === state.avisoPintado) return true;
            state.avisoPintado = clave;

            $aviso.empty();
            if (aviso) {
                var icono = aviso.clase === 'info' ? 'fa-balance-scale' : 'fa-exclamation-triangle';
                $aviso.append($('<i class="fas ' + icono + '" aria-hidden="true"></i>'), document.createTextNode(' ' + aviso.texto));
                if (aviso.detalle) {
                    $aviso.append($('<span class="pos-aviso-tara-detalle"></span>').text(aviso.detalle));
                }
                if (aviso.clase === 'advertencia') {
                    // Para pantallas tactiles o teclados sin barra espaciadora a mano: hace lo mismo que Espacio.
                    $aviso.append($('<button type="button" class="btn btn-sm btn-warning pos-aviso-tara-registrar">Registrar igual</button>'));
                }
                if (aviso.clase === 'advertencia' || aviso.clase === 'info') {
                    // Borrar la tara a mano (2026-12-11): si el sistema no vio que la balanza la quito (ver quitarTaraManual).
                    $aviso.append($('<button type="button" tabindex="-1" class="btn btn-sm btn-outline-secondary pos-aviso-tara-quitar" title="Tocar si la balanza no tiene tara">No hay tara</button>'));
                }
            }
            var esAdvertencia = !!(aviso && aviso.clase === 'advertencia');
            var esInfo = !!(aviso && aviso.clase === 'info');
            $aviso.toggleClass('pos-aviso-tara', esAdvertencia).toggleClass('pos-aviso-tara-info', esInfo);
            $aviso.closest('.pos-product-metric-cantidad')
                .toggleClass('pos-cantidad-inestable', !!aviso && !esInfo)
                .toggleClass('pos-cantidad-tara', esAdvertencia);
            return true;
        }

        // Enter con la advertencia ya puesta: vuelve a sonar y el aviso parpadea (no registra).
        function sacudirAviso() {
            var $aviso = $('#avisoCantidadPOS');
            $aviso.removeClass('pos-aviso-tara-parpadeo');
            if ($aviso[0]) void $aviso[0].offsetWidth; // fuerza el reflow para reiniciar la animacion
            $aviso.addClass('pos-aviso-tara-parpadeo');
        }

        // Muestra (msg) o borra ('') el aviso de peso inestable debajo de Cantidad (convive con el de tara).
        function setAvisoCantidad(msg) {
            state.avisoInestable = String(msg || '');
            return pintarAvisoCantidad();
        }

        // Pie de la balanza: con una tara guardada se agrega para que el cajero la vea aunque no haya producto.
        function textoPieTara() {
            var tara = estadoTara();
            if (!(tara && tara.taraKg > 0)) return '';
            // Tara aproximada (error de la balanza al tarar): "al menos" ese valor.
            return tara.aproximada ? 'Tara de al menos ' + formatKg(tara.taraKg) + ' kg (error ' + tara.aproximada + ')' : 'Tara ' + formatKg(tara.taraKg) + ' kg';
        }

        // Entrega al registro del admin una advertencia resuelta. motivo: CONFIRMADA (con la linea) | DESCARTADA | CIERRE_PESTANA.
        function resolverAdvertencia(motivo, linea) {
            var adv = state.advertenciaTara;
            state.advertenciaTara = null;
            var confirmacion = state.confirmacionTara;
            state.confirmacionTara = '';
            if (!adv) return null;
            var evento = {
                regla: adv.regla,
                motivo: motivo,
                confirmacion: motivo === 'CONFIRMADA' ? (confirmacion || 'ESPACIO') : '',
                taraKg: adv.taraKg,
                segundosDesdeEvento: adv.segundos,
                t: adv.t,
                linea: linea || null
            };
            if (onAdvertenciaTara) {
                try { onAdvertenciaTara(evento); } catch (e) { /* el registro nunca debe romper la pantalla */ }
            }
            return evento;
        }

        // Cada respuesta del agente pasa por el detector: primero las lecturas intermedias (agente 2.2+, 2026-12-12), despues la
        // actual. Una lectura sin peso (la Systel calla mientras aplica la TARA) solo marca el silencio (regla 2c). Tarar de
        // nuevo, borrar la tara o mover la bolsa descartan la advertencia pendiente: es justo lo que se le pidio al vendedor.
        function alimentarDetectorTara(data) {
            if (!detectorTara || !data) return;
            var antes = detectorTara.estado().taraKg;
            var intermedias = detectorTara.registrarRecientes(data);
            var resultado = { evento: null };
            if (window.CarnisysTara.sinPeso(data)) {
                detectorTara.marcarSilencio(data.error, data.secuencia, undefined, data.codigo);
            } else {
                resultado = detectorTara.registrarLectura({ peso: data.peso, inestable: data.inestable === true, secuencia: data.secuencia });
            }
            if ((resultado.evento || intermedias.evento) && state.advertenciaTara) resolverAdvertencia('DESCARTADA');
            // La lectura misma prueba que la balanza responde: tras un silencio (estado todavia "congelada") el pie se repinta ya.
            if (antes !== detectorTara.estado().taraKg && (state.balanzaConectada || data.conectada === true)) {
                options.showNotice(textoPieTara());
            }
        }

        // Venta nueva: si la balanza esta tarada, el primer producto pesado advierte (regla 5 de carnisys-tara.js).
        function nuevaVentaTara() {
            if (state.advertenciaTara) resolverAdvertencia('DESCARTADA');
            if (detectorTara) detectorTara.nuevaVenta();
            pintarAvisoCantidad();
        }

        // Espacio o boton «Registrar igual»: marca la confirmacion y reintenta el agregado como si fuera Enter.
        function confirmarTara(via) {
            if (!state.advertenciaTara) return false;
            state.confirmacionTara = via;
            $('#inputCantidad').trigger($.Event('keydown', { key: 'Enter' }));
            return true;
        }

        // Archivo de texto con las ultimas lecturas (ms, peso, e/i, tara guardada, evento); ver carnisys-tara.js diagnostico().
        function descargarDiagnosticoTara() {
            var encabezado = 'Diagnostico de tara ' + new Date().toISOString() + ' | modo ' + state.modoCantidad
                + ' | balanza ' + (state.balanzaConectada ? 'conectada' : 'no conectada')
                + ' | lectura ' + (window.CarnisysBalanza && window.CarnisysBalanza.estaActiva() ? 'activa' : 'de fondo')
                + ' | tara ' + formatKg(detectorTara.estado().taraKg) + ' kg\nms\tpeso\te/i\ttara\tevento\n';
            var archivo = new Blob([encabezado + detectorTara.diagnostico() + '\n'], { type: 'text/plain;charset=utf-8' });
            var enlace = document.createElement('a');
            enlace.href = URL.createObjectURL(archivo);
            enlace.download = 'tara-balanza-' + Date.now() + '.txt';
            document.body.appendChild(enlace);
            enlace.click();
            document.body.removeChild(enlace);
            setTimeout(function () { URL.revokeObjectURL(enlace.href); }, 1000);
        }

        // Boton «No hay tara» (2026-12-11): el vendedor avisa que la balanza no tiene tara (la quito con la pantalla sin
        // leer la balanza, o el detector no lo reconocio). La tara queda en 0, la advertencia pendiente se cierra como
        // DESCARTADA (el admin la sigue viendo en Actividades) y se repintan el aviso y el pie.
        function quitarTaraManual() {
            if (!detectorTara) return false;
            var resultado = detectorTara.quitarTara();
            if (state.advertenciaTara) resolverAdvertencia('DESCARTADA');
            pintarAvisoCantidad();
            if (state.balanzaConectada) options.showNotice(textoPieTara());
            $('#inputCantidad').trigger('focus');
            return !!resultado.evento;
        }

        // Marca el bloque de Cantidad cuando el valor viene de la balanza: el CSS muestra ahi el icono de balanza
        // (.pos-cantidad-icono-balanza). No se usa [readonly] como indicador porque pos-keyboard.js tambien lo
        // pone en pantallas tactiles.
        function marcarCantidadDeBalanza(activa) {
            $('.pos-product-metric-cantidad').toggleClass('pos-cantidad-balanza', !!activa);
        }

        function setInputManual(enabled) {
            marcarCantidadDeBalanza(false);
            $('#inputCantidad')
                .prop('disabled', !enabled)
                .prop('readonly', false);
        }

        function setInputBalanza() {
            marcarCantidadDeBalanza(true);
            $('#inputCantidad')
                .prop('disabled', false)
                .prop('readonly', true);
        }

        function mostrarUltimaLectura() {
            if (state.lecturaSuspendida) {
                return;
            }

            var vigente = lecturaVigente();
            if (!vigente) {
                // En modo balanza sin lectura vigente Cantidad queda vacia: nunca un peso viejo listo para Enter.
                if (state.modoCantidad === 'Balanza') $('#inputCantidad').val('');
                return;
            }

            setInputBalanza();
            $('#inputCantidad').val(vigente.pesoDisplay || vigente.pesoTexto || '');
        }

        function refreshSubtotalAndButton() {
            options.calculateSubtotal();

            if (!esPesable(state.productoActual)) {
                return;
            }

            if (state.modoCantidad !== 'Balanza') {
                return;
            }

            var vigente = lecturaVigente();
            if (!vigente) {
                $('#btnAgregarProducto').prop('disabled', true);
                return;
            }

            var invalid = vigente.inestable === true || Number(vigente.peso || 0) <= 0;
            if (invalid) {
                $('#btnAgregarProducto').prop('disabled', true);
            }
        }

        // Muestra en Cantidad la lectura vigente (el parametro solo indica que hubo una lectura; el peso sale de lecturaVigente).
        function aplicarLectura(data) {
            if (!data || state.lecturaSuspendida) {
                return;
            }

            var vigente = lecturaVigente();
            if (!vigente) {
                if (state.modoCantidad === 'Balanza') {
                    $('#inputCantidad').val('');
                    refreshSubtotalAndButton();
                }
                return;
            }

            state.ultimaLectura = vigente;
            setInputBalanza();
            $('#inputCantidad').val(vigente.pesoDisplay || vigente.pesoTexto || '');
            refreshSubtotalAndButton();
        }

        function activarModoManual(focusCantidad, suspenderLectura) {
            state.modoCantidad = 'Manual';
            if (suspenderLectura === true) {
                state.lecturaSuspendida = true;
            }
            if (window.CarnisysBalanza) {
                window.CarnisysBalanza.desactivar();
            }

            setInputManual(true);
            if (focusCantidad !== false) {
                options.focusCantidad();
            }
        }

        function activarModoBalanza(focusCodigo) {
            state.lecturaSuspendida = false;
            state.modoCantidad = 'Balanza';

            if (window.CarnisysBalanza) {
                window.CarnisysBalanza.activar();
                window.CarnisysBalanza.leerAhora().catch(function () { });
            }

            mostrarUltimaLectura();

            if (focusCodigo === true) {
                options.focusCodigo();
            }
        }

        function intentarModoBalanza() {
            if (!esPesable(state.productoActual)) {
                activarModoManual(false, false);
                return;
            }

            if (!window.CarnisysBalanza || !state.agenteDetectado) {
                activarModoManual(false, false);
                if (!state.avisoAgenteMostrado) {
                    options.showNotice(mensajes.sinAgente);
                    state.avisoAgenteMostrado = true;
                }
                return;
            }

            if (!state.balanzaConectada) {
                activarModoManual(false, false);
                options.showNotice(mensajes.desconectada);
                return;
            }

            state.lecturaSuspendida = false;
            state.modoCantidad = 'Balanza';
            setInputBalanza();
            window.CarnisysBalanza.activar();
            if (state.ultimaLectura) {
                aplicarLectura(state.ultimaLectura);
            } else {
                $('#inputCantidad').val('');
            }
        }

        function onProductoChanged(producto) {
            state.productoActual = producto || null;
            // Cambiar de producto descarta la advertencia de tara pendiente (el proximo Enter se vuelve a evaluar).
            if (state.advertenciaTara) resolverAdvertencia('DESCARTADA');
            setAvisoCantidad('');
            state.ultimaLectura = window.CarnisysBalanza ? normalizar(window.CarnisysBalanza.ultimo()) : null;

            if (!producto) {
                state.lecturaSuspendida = false;
                options.showNotice(textoPieTara());
                state.modoCantidad = 'Manual';

                if (state.balanzaConectada) {
                    if (window.CarnisysBalanza) {
                        window.CarnisysBalanza.activar();
                    }
                    mostrarUltimaLectura();
                    return;
                }

                marcarCantidadDeBalanza(false);
                $('#inputCantidad').val('').prop('disabled', true).prop('readonly', false);
                return;
            }

            if (!esPesable(producto)) {
                // Producto por unidad: el pie sigue mostrando la tara de la balanza (2026-12-11; antes se borraba).
                options.showNotice(textoPieTara());
                $('#inputCantidad').val('');
                setInputManual(true);
                return;
            }

            if (!state.lecturaSuspendida && state.balanzaConectada) {
                mostrarUltimaLectura();
            }
        }

        function onProductoConfirmed(producto) {
            state.productoActual = producto || null;

            if (!producto) {
                return;
            }

            if (!esPesable(producto)) {
                $('#inputCantidad').val('');
                state.modoCantidad = 'Manual';
                state.lecturaSuspendida = true;
                setInputManual(true);
                return;
            }

            state.lecturaSuspendida = false;
            intentarModoBalanza();

            // Enter en el codigo con la balanza tarada: pitido de tara (distinto de los demas) para que el vendedor note que
            // va a pesar con tara. No frena nada; el aviso informativo queda debajo de Cantidad.
            var tara = estadoTara();
            if (tara && tara.taraKg > 0) pitar('beepTara');
        }

        // Corte automatico: la balanza se cae con la lectura activa (sin que el operador haga nada). Se pasa a manual,
        // se vacia Cantidad (que no quede un peso viejo que un Enter pueda guardar) y se avisa. Exige 2 chequeos
        // consecutivos sin conexion para no cortar por un solo poll fallido del agente local.
        var chequeosSinConexion = 0;
        var huboConexion = false; // el aviso de corte solo sale si desde que se abrio la pantalla hubo lectura de la balanza
        function registrarChequeoDesconectado() {
            // Solo cuenta con la lectura activa: en manual el contador no acumula (si no, al activarla cortaria de inmediato).
            if (state.modoCantidad !== 'Balanza') {
                chequeosSinConexion = 0;
                return;
            }
            if (!huboConexion) return;
            chequeosSinConexion += 1;
            if (chequeosSinConexion < 2) {
                return;
            }

            var cantidadTieneFoco = document.activeElement && document.activeElement.id === 'inputCantidad';
            $('#inputCantidad').val('');
            activarModoManual(cantidadTieneFoco, true);
            options.calculateSubtotal();
            options.showNotice(mensajes.perdida);
        }

        function onStatus(data) {
            var normalizado = normalizar(data);
            state.agenteDetectado = !!(data && data.ok);
            state.agenteDisponible = !!(data && data.ok);
            state.balanzaConectada = !!(normalizado && normalizado.conectada);

            if (!data || data.ok !== true) {
                setEstado('Agente no detectado', 10, 'bg-danger');
                registrarChequeoDesconectado();
                return;
            }

            // El agente responde pero su ultima lectura no se renueva (hilo de lectura trabado): no hay peso real.
            if (normalizado && normalizado.vencida) {
                setEstado('Lectura congelada (sin peso nuevo)', 20, 'bg-danger');
                mostrarUltimaLectura();
                registrarChequeoDesconectado();
                return;
            }

            if (state.balanzaConectada) {
                chequeosSinConexion = 0;
                huboConexion = true;
                options.showNotice(textoPieTara());
                setEstado('Conectada (' + (data.puerto || data.port || '') + ')', 100, 'bg-success');
                if (!state.lecturaSuspendida && !state.productoActual) {
                    activarModoBalanza(false);
                }
                if (!state.lecturaSuspendida) {
                    mostrarUltimaLectura();
                }
                return;
            }

            setEstado('Balanza desconectada', 35, 'bg-warning');
            registrarChequeoDesconectado();
        }

        function onPeso(payload) {
            if (!payload) {
                return;
            }

            var data = normalizar(payload);
            state.ultimaLectura = data;
            state.balanzaConectada = !!data.conectada;

            if (data.conectada !== true) {
                // La balanza no respondio peso (aplica la TARA): el detector lo usa para la regla 2c.
                alimentarDetectorTara(data);
                if (data.vencida) {
                    setEstado('Lectura congelada (sin peso nuevo)', 20, 'bg-danger');
                } else {
                    setEstado('Balanza desconectada', 35, 'bg-warning');
                }
                setAvisoCantidad('');
                // Al vencer la ultima lectura valida, Cantidad (modo balanza) queda vacia en vez de conservar el peso viejo.
                mostrarUltimaLectura();
                refreshSubtotalAndButton();
                registrarChequeoDesconectado();
                return;
            }

            chequeosSinConexion = 0;
            huboConexion = true;
            alimentarDetectorTara(data);
            if (data.inestable) {
                setEstado('Peso inestable', 70, 'bg-warning');
            } else {
                setEstado('Conectada', 100, 'bg-success');
                // El aviso solo se prende al apretar Enter (validarAntesDeAgregar); se apaga solo al estabilizar.
                state.avisoInestable = '';
            }
            // Redibuja el aviso (inestable y tara); si no cambio nada no toca el DOM.
            pintarAvisoCantidad();

            aplicarLectura(data);
        }

        // Lectura de fondo (2026-12-11): con la lectura apagada (cantidad en manual, producto por unidad) la balanza se sigue
        // leyendo SOLO para la tara: alimenta el detector y repinta el aviso y el pie. No toca Cantidad, el estado de la
        // balanza ni el corte automatico.
        function onPesoFondo(payload) {
            if (!payload || (window.CarnisysBalanza && window.CarnisysBalanza.estaActiva())) return;
            var data = normalizar(payload);
            if (!data) return;
            alimentarDetectorTara(data);
            pintarAvisoCantidad();
        }

        function validarAntesDeAgregar(productoSeleccionado, cantidad) {
            if (!esPesable(productoSeleccionado)) {
                return { ok: true };
            }

            if (state.modoCantidad === 'Manual') {
                if (!(cantidad > 0)) {
                    return { ok: false, message: mensajes.pesoCero };
                }

                return { ok: true };
            }

            // Modo balanza: hace falta una lectura vigente, estable y > 0. Antes, sin agente o sin lectura se aceptaba lo que hubiera
            // en Cantidad (podia ser el peso viejo). Sin el cliente de balanza (script ausente) queda la regla manual.
            if (!window.CarnisysBalanza || typeof window.CarnisysBalanza.validarParaAgregar !== 'function') {
                return cantidad > 0 ? { ok: true } : { ok: false, message: mensajes.pesoCero };
            }

            var chequeo = window.CarnisysBalanza.validarParaAgregar();
            if (chequeo.motivo === 'sinLectura') {
                mostrarUltimaLectura();
                return { ok: false, message: chequeo.mensaje };
            }

            if (chequeo.motivo === 'pesoCero') {
                return { ok: false, message: mensajes.pesoCero };
            }

            if (chequeo.motivo === 'inestable') {
                // inline: pos-cart no abre modal y deja el foco en Cantidad para reintentar con Enter.
                // Sin #avisoCantidadPOS en la vista, se mantiene el modal de antes.
                return setAvisoCantidad(mensajes.inestable)
                    ? { ok: false, inline: true, message: mensajes.inestable }
                    : { ok: false, message: mensajes.inestable };
            }

            setAvisoCantidad('');

            // Reglas de tara (solo con la cantidad leida de la balanza y el aviso en la vista). Con la advertencia puesta, Enter
            // no registra: suena el error y el aviso parpadea. Espacio o «Registrar igual» marcan confirmacionTara y reintentan.
            if (detectorTara && $('#avisoCantidadPOS').length && esCantidadDeBalanza(productoSeleccionado, cantidad)) {
                if (state.advertenciaTara && state.confirmacionTara) {
                    return { ok: true };
                }
                var evaluacion = detectorTara.evaluarRegistro();
                if (evaluacion.advertir) {
                    var yaEstaba = !!state.advertenciaTara;
                    state.advertenciaTara = {
                        regla: evaluacion.regla,
                        taraKg: evaluacion.taraKg,
                        segundos: evaluacion.segundos,
                        t: yaEstaba ? state.advertenciaTara.t : Date.now()
                    };
                    pitar('beepError');
                    pintarAvisoCantidad();
                    if (yaEstaba) sacudirAviso();
                    return { ok: false, inline: true, message: textoAdvertencia(state.advertenciaTara) };
                }
                // La regla dejo de aplicar (ej. se volvio a tarar sin que el detector lo viera como evento): se descarta.
                if (state.advertenciaTara) resolverAdvertencia('DESCARTADA');
            }
            return { ok: true };
        }

        // pos-cart avisa cada linea agregada. Si el peso salio de la balanza consume la tara en el detector y devuelve
        // { taraKg, advertida }: la tara con la que se peso (se guarda en la linea) y si se registro pese a una advertencia
        // (icono ambar). Una advertencia confirmada va al registro del admin con la linea.
        function registrarLineaBalanza(linea, clientId) {
            if (!detectorTara || !linea || linea.balanza !== true) {
                if (state.advertenciaTara) resolverAdvertencia('DESCARTADA');
                return { taraKg: 0, advertida: false };
            }
            var marca = detectorTara.registrarLinea();
            var advertida = !!(state.advertenciaTara && state.confirmacionTara);
            if (advertida) {
                resolverAdvertencia('CONFIRMADA', {
                    codigo: linea.codigo,
                    kg: Number(linea.cant),
                    clientId: clientId || null
                });
            }
            pintarAvisoCantidad();
            return { taraKg: marca.taraKg, advertida: advertida };
        }

        // Al cerrar la pantalla: entrega la advertencia pendiente (si la hay) para no perderla. Devuelve el evento o null.
        function cerrarTaraPendiente(motivo) {
            return state.advertenciaTara ? resolverAdvertencia(motivo || 'CIERRE_PESTANA') : null;
        }

        // La cantidad que se va a agregar salio de la balanza (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"): producto
        // pesable, modo balanza y el valor coincide con la lectura vigente. Tipeada a mano, de un codigo de balanza o sin lectura
        // -> false. Es lo que se guarda en lineaventa.pesobalanza / lineaexpendio.pesobalanza (icono verde/gris).
        function esCantidadDeBalanza(producto, cantidad) {
            if (!esPesable(producto) || state.modoCantidad !== 'Balanza') return false;
            var vigente = lecturaVigente();
            if (!vigente || !(Number(vigente.peso) > 0)) return false;
            return Math.abs(Number(vigente.peso) - Number(cantidad)) < 0.0005;
        }

        function bindKeyboardShortcut() {
            // Registrar igual con la advertencia de tara puesta: barra espaciadora en Cantidad o el boton del aviso.
            $(document).on('keydown.pos-balanza-tara', '#inputCantidad', function (e) {
                if ((e.key === ' ' || e.code === 'Space') && state.advertenciaTara) {
                    e.preventDefault();
                    confirmarTara('ESPACIO');
                }
            });
            $(document).on('click.pos-balanza-tara', '.pos-aviso-tara-registrar', function (e) {
                e.preventDefault();
                confirmarTara('BOTON');
            });
            // Ctrl+Alt+T (2026-12-11): descarga las ultimas lecturas de la balanza y la tara que dedujo el POS, para revisar
            // una balanza que no se comporta como la Systel de la captura. Solo lectura: no cambia nada.
            $(document).on('keydown.pos-balanza-tara-diag', function (e) {
                if (!e.ctrlKey || !e.altKey || String(e.key).toLowerCase() !== 't' || !detectorTara) return;
                e.preventDefault();
                descargarDiagnosticoTara();
            });
            // El mousedown no saca el foco de Cantidad (el vendedor sigue con Enter despues de tocar «No hay tara»).
            $(document).on('mousedown.pos-balanza-tara', '.pos-aviso-tara-quitar', function (e) {
                e.preventDefault();
            });
            $(document).on('click.pos-balanza-tara', '.pos-aviso-tara-quitar', function (e) {
                e.preventDefault();
                quitarTaraManual();
            });

            $(document).on('keydown.pos-balanza', function (e) {
                if (e.key !== '*' && e.code !== 'NumpadMultiply') {
                    return;
                }

                if ($('.modal.show').length) {
                    return;
                }

                e.preventDefault();
                alternarDesdeAsterisco(e.target && e.target.id ? e.target.id : '');
            });
        }

        function alternarDesdeAsterisco(inputId) {
            var origen = String(inputId || '');

            if (state.modoCantidad === 'Balanza') {
                $('#inputCantidad').val('');
                activarModoManual(origen !== 'inputCodigo', true);
                return;
            }

            if (!state.balanzaConectada) {
                // Sin balanza el * deja Cantidad vacia: si habia un valor tipeado a mano, un Enter distraido lo guardaria.
                $('#inputCantidad').val('');
                activarModoManual(origen !== 'inputCodigo', true);
                options.calculateSubtotal();
                return;
            }

            activarModoBalanza(origen === 'inputCantidad');
        }

        return {
            init: function () {
                setEstado('Desconocida', 0, 'bg-secondary');
                bindKeyboardShortcut();

                if (window.CarnisysBalanza) {
                    window.CarnisysBalanza.start({
                        baseUrl: options.baseUrl,
                        statusIntervalMs: options.statusIntervalMs,
                        pesoIntervalMs: options.pesoIntervalMs,
                        // Historial de pesadas (2026-12-26): en que pantalla se pesa y con que producto elegido.
                        pantalla: options.pantallaPesadas || 'ventas',
                        producto: function () { return esPesable(state.productoActual) ? state.productoActual.codigo : null; },
                        onStatus: onStatus,
                        onPeso: onPeso,
                        onPesoFondo: onPesoFondo,
                        onError: function () {
                            if (!state.agenteDetectado) {
                                setEstado('Agente no detectado', 10, 'bg-danger');
                            }
                        }
                    });
                    window.CarnisysBalanza.leerAhora().catch(function () { });
                }
            },
            onProductoChanged: onProductoChanged,
            onProductoConfirmed: onProductoConfirmed,
            beforeAddProduct: validarAntesDeAgregar,
            esCantidadDeBalanza: esCantidadDeBalanza,
            registrarLineaBalanza: registrarLineaBalanza,
            cerrarTaraPendiente: cerrarTaraPendiente,
            nuevaVentaTara: nuevaVentaTara,
            estadoTara: estadoTara,
            activarModoManual: activarModoManual,
            alternarDesdeAsterisco: alternarDesdeAsterisco,
            getModoCantidad: function () { return state.modoCantidad; },
            getUltimaLectura: function () { return state.ultimaLectura; }
        };
    }

    window.POSBalanza = {
        create: createPOSBalanza
    };
})(window, window.jQuery);
