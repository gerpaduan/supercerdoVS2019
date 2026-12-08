// Detector de taras de balanza (2026-12-07, ver docs/DECISIONS.md "Taras de balanza"). Modulo puro, sin DOM ni red: recibe
// las lecturas de la balanza (peso NETO que muestra el visor) y las lineas pesadas, y deduce cuando se taro y cuando se vendio
// con una tara puesta. Lo usa el POS (Ventas y Expendios) via pos-balanza.js; esta pensado para sumarlo despues a Movimientos,
// Stock, Elaborados y Compras. Tests: WebCore.Tests/js/carnisys-tara.test.js.
//
// Como se comporta la balanza (dato del usuario, a confirmar con tramas reales en la "Fase 0"):
//  - Al TARAR el peso pasa DIRECTO a cero (de una lectura a la siguiente, sin valores intermedios).
//  - Al RETIRAR o cambiar un producto el peso DESCIENDE de a poco desde el ultimo valor.
//  - Con una tara puesta, si se retira lo tarado el visor marca NEGATIVO (-tara con el plato vacio).
//  - Error principal: estando en negativo se apoya un producto y el peso cruza a positivo SIN quedarse un rato en cero
//    -> ese producto se esta pesando con la tara descontada ("cruce sin cero"). Para cerrar la tara la balanza tiene que
//    quedarse en cero `pausaCeroMs` seguidos (se repuso lo tarado o se borro la tara).
//
// Limites: solo ve lo que el navegador alcanza a leer (cada ~250 ms y solo con la balanza activa en la pantalla); recargar la
// pagina borra el historial. Una tara con bandeja que queda arriba no deja rastro (el peso neto es correcto).
(function (window) {
    'use strict';

    var DEFAULTS = {
        taraMinimaKg: 0.020,        // por debajo es ruido de la balanza (o una bolsa): no cuenta como tara ni como negativo
        ceroKg: 0.005,              // |peso| menor a esto es "cero"
        pausaCeroMs: 500,           // cero sostenido que cierra la tara (confirmado por el usuario)
        toleranciaKg: 0.010,        // para comparar pesos entre si (meseta, salto igual a la tara)
        maxHuecoMs: 2000,           // si entre dos lecturas paso mas que esto no se puede decir que hubo un "salto"
        minutosHistorial: 15,       // cuanto se recuerda de taras y lineas
        minutosRetroactivos: 10,    // si no se vio la tara, cuanto hacia atras se miran las lineas al aparecer el negativo
        ahora: null,                // reloj (ms, monotonico); por defecto performance.now()
        onEvento: null              // fn(evento) al cerrarse un episodio con algo que revisar
    };

    function relojPorDefecto() {
        return window.performance && typeof window.performance.now === 'function' ? window.performance.now() : Date.now();
    }

    function redondear3(valor) {
        return Math.round(Number(valor) * 1000) / 1000;
    }

    function create(opciones) {
        var cfg = {};
        Object.keys(DEFAULTS).forEach(function (clave) {
            cfg[clave] = opciones && opciones[clave] != null ? opciones[clave] : DEFAULTS[clave];
        });
        var reloj = typeof cfg.ahora === 'function' ? cfg.ahora : relojPorDefecto;

        // Ultimas dos lecturas (para detectar saltos y mesetas).
        var previa = null;
        var antePrevia = null;
        // Inicio de la racha actual de lecturas en cero (null = no estamos en cero).
        var ceroDesde = null;
        // Taras observadas: { t, kg } (salto de un peso estable a cero).
        var taras = [];
        // Lineas pesadas en balanza: { t, codigo, kg, precio, clientId, ref, reportada }.
        var lineas = [];
        // Episodio de tara activa (abre con un negativo, cierra con cero sostenido o con la tara borrada).
        var episodio = null;
        var secuenciaEpisodio = 0;

        function esCero(peso) { return Math.abs(peso) < cfg.ceroKg; }
        function esNegativo(peso) { return peso <= -cfg.taraMinimaKg; }
        function esPositivo(peso) { return peso >= cfg.taraMinimaKg; }

        function podar(t) {
            var limite = t - cfg.minutosHistorial * 60000;
            taras = taras.filter(function (x) { return x.t >= limite; });
            lineas = lineas.filter(function (x) { return x.t >= limite || (episodio && x.episodio === episodio.id); });
        }

        // Tara de referencia del episodio: la ultima tara vista antes del primer negativo que alcanza para explicarlo. Si el
        // vendedor corto el negativo antes de llegar a la tara real (ej. -0,565 con tara 1,000), la tara real sale de aca.
        function taraDeReferencia(ep) {
            for (var i = taras.length - 1; i >= 0; i--) {
                var tara = taras[i];
                if (tara.t <= ep.tNegativo && tara.kg >= ep.negativoMaxKg - cfg.toleranciaKg) return tara;
            }
            return null;
        }

        function taraEstimadaKg(ep) {
            var ref = taraDeReferencia(ep);
            return ref ? Math.max(ref.kg, ep.negativoMaxKg) : ep.negativoMaxKg;
        }

        function abrirEpisodio(t, peso) {
            secuenciaEpisodio += 1;
            episodio = {
                id: secuenciaEpisodio,
                tNegativo: t,
                negativoMaxKg: -peso,
                cruces: 0,
                tUltimoCruce: null,
                cruceActivo: false,
                ultimoSigno: 'neg',
                taraBorrada: false,
                confirmadas: []
            };
        }

        // Arma el evento del episodio (si hay algo que revisar) y lo entrega. tFin = cuando la tara dejo de estar activa.
        function cerrarEpisodio(tFin, motivo) {
            var ep = episodio;
            episodio = null;
            if (!ep) return null;

            var ref = taraDeReferencia(ep);
            var taraKg = taraEstimadaKg(ep);
            // Lineas anteriores al negativo pesadas con la tara ya puesta (punto 4: se cambiaba un producto por otro sin dejar
            // el plato vacio y el negativo aparecio recien al final). Desde la tara vista o, si no se vio, una ventana de minutos.
            var desde = ref ? ref.t : ep.tNegativo - cfg.minutosRetroactivos * 60000;
            var posibles = lineas.filter(function (l) {
                return !l.reportada && l.episodio == null && l.t >= desde && l.t < ep.tNegativo;
            });
            posibles.forEach(function (l) { l.reportada = true; });

            var cortadaAntes = ref ? (ep.negativoMaxKg < ref.kg - cfg.toleranciaKg) : false;
            var hayQueRevisar = ep.confirmadas.length > 0 || posibles.length > 0 || ep.cruces > 0 || (ep.taraBorrada && cortadaAntes);
            if (!hayQueRevisar) return null;

            var tipo = ep.cruces > 0 || ep.confirmadas.length > 0
                ? 'CRUCE_SIN_CERO'
                : (posibles.length > 0 ? 'VENTA_PREVIA_A_NEGATIVO' : 'TARA_QUITADA_EN_NEGATIVO');

            function aLinea(l, estado) {
                return { estado: estado, t: l.t, codigo: l.codigo, kg: l.kg, precio: l.precio, clientId: l.clientId, ref: l.ref };
            }

            var evento = {
                id: ep.id,
                tipo: tipo,
                motivoCierre: motivo,
                taraKg: redondear3(taraKg),
                taraObservada: !!ref,
                tTara: ref ? ref.t : null,
                negativoMaxKg: redondear3(ep.negativoMaxKg),
                cortadaAntesDeLaTara: cortadaAntes,
                taraBorradaEnNegativo: ep.taraBorrada,
                tNegativo: ep.tNegativo,
                tFin: tFin,
                cruces: ep.cruces,
                tPrimerCruce: ep.tPrimerCruce || null,
                lineas: ep.confirmadas.map(function (l) { return aLinea(l, 'CONFIRMADA'); })
                    .concat(posibles.map(function (l) { return aLinea(l, 'POSIBLE'); }))
            };

            if (typeof cfg.onEvento === 'function') {
                try { cfg.onEvento(evento); } catch (e) { /* el detector nunca debe romper la pantalla */ }
            }
            return evento;
        }

        // Recibe una lectura VALIDA de la balanza (peso neto en kg, puede ser negativo) y actualiza el estado.
        // Devuelve { cruceNuevo } = true justo cuando el peso cruzo de negativo a positivo sin pausa en cero (para el pitido).
        function registrarLectura(lectura) {
            var t = reloj();
            var peso = Number(lectura && lectura.peso);
            if (!isFinite(peso)) return { cruceNuevo: false };
            var inestable = !!(lectura && lectura.inestable);
            var actual = { t: t, peso: peso, inestable: inestable };
            var resultado = { cruceNuevo: false };

            var continua = previa && (t - previa.t) <= cfg.maxHuecoMs;

            // 1) Tara: un peso estable (meseta de 2 lecturas iguales) que pasa directo a cero. Un descenso de a poco no es tara.
            if (continua && esCero(peso) && previa && esPositivo(previa.peso) && !previa.inestable && antePrevia
                && Math.abs(antePrevia.peso - previa.peso) <= cfg.toleranciaKg && (previa.t - antePrevia.t) <= cfg.maxHuecoMs) {
                taras.push({ t: t, kg: redondear3(previa.peso) });
            }

            // 2) Tara borrada a mitad del negativo: salto en una sola lectura de un negativo a ~cero/positivo igual a la tara.
            if (episodio && continua && previa && esNegativo(previa.peso)) {
                var ref = taraDeReferencia(episodio);
                var salto = peso - previa.peso;
                if (ref && Math.abs(salto - ref.kg) <= cfg.toleranciaKg) {
                    episodio.taraBorrada = true;
                    cerrarEpisodio(t, 'TARA_BORRADA');
                }
            }

            // 3) Negativo: abre (o alimenta) el episodio de tara activa. Cuenta aunque la lectura sea inestable.
            if (esNegativo(peso)) {
                if (!episodio) abrirEpisodio(t, peso);
                episodio.negativoMaxKg = Math.max(episodio.negativoMaxKg, -peso);
                episodio.ultimoSigno = 'neg';
            } else if (episodio && esPositivo(peso) && episodio.ultimoSigno === 'neg') {
                // 4) Cruce de negativo a positivo sin haber quedado en cero la pausa (si la hubiera, el episodio ya estaria cerrado).
                episodio.ultimoSigno = 'pos';
                episodio.cruces += 1;
                episodio.cruceActivo = true;
                episodio.tUltimoCruce = t;
                if (!episodio.tPrimerCruce) episodio.tPrimerCruce = t;
                resultado.cruceNuevo = true;
            }

            // 5) Cero sostenido: cierra la tara.
            if (esCero(peso)) {
                if (ceroDesde === null) ceroDesde = t;
                if (episodio && t - ceroDesde >= cfg.pausaCeroMs) cerrarEpisodio(ceroDesde, 'CERO');
            } else {
                ceroDesde = null;
            }

            antePrevia = previa;
            previa = actual;
            podar(t);
            return resultado;
        }

        // Se agrego una linea cuyo peso salio de la balanza. Devuelve { estado: 'CONFIRMADA' | '', taraKg } para marcarla.
        function registrarLinea(linea) {
            var t = reloj();
            var registro = {
                t: t,
                codigo: linea && linea.codigo != null ? String(linea.codigo) : '',
                kg: Number(linea && linea.kg) || 0,
                precio: Number(linea && linea.precio) || 0,
                clientId: linea && linea.clientId ? String(linea.clientId) : null,
                ref: linea ? linea.ref : null,
                reportada: false,
                episodio: null
            };

            // Con tara activa y el peso positivo (cruzo desde el negativo): se esta vendiendo con la tara descontada.
            if (episodio && episodio.ultimoSigno === 'pos') {
                registro.episodio = episodio.id;
                registro.reportada = true;
                episodio.confirmadas.push(registro);
                lineas.push(registro);
                return { estado: 'CONFIRMADA', taraKg: redondear3(taraEstimadaKg(episodio)) };
            }

            lineas.push(registro);
            return { estado: '', taraKg: 0 };
        }

        // Estado para la pantalla: si hay una tara activa (negativo visto y sin cero sostenido), si el peso cruzo a positivo
        // sin pasar por cero (aviso fuerte) y la tara estimada.
        function estado() {
            if (!episodio) {
                return { taraActiva: false, enNegativo: false, cruceSinCero: false, taraKg: 0, taraObservada: false, negativoMaxKg: 0 };
            }
            return {
                taraActiva: true,
                enNegativo: !!(previa && esNegativo(previa.peso)),
                cruceSinCero: episodio.cruceActivo === true,
                taraKg: redondear3(taraEstimadaKg(episodio)),
                taraObservada: !!taraDeReferencia(episodio),
                negativoMaxKg: redondear3(episodio.negativoMaxKg)
            };
        }

        // Cierra el episodio abierto (si lo hay) y entrega su evento: al cerrar la pantalla, para no perder lo registrado.
        function cerrarPendiente(motivo) {
            if (!episodio) return null;
            return cerrarEpisodio(reloj(), motivo || 'SALIDA');
        }

        return {
            registrarLectura: registrarLectura,
            registrarLinea: registrarLinea,
            estado: estado,
            cerrarPendiente: cerrarPendiente,
            config: function () { return cfg; }
        };
    }

    window.CarnisysTara = { create: create };
})(window);
