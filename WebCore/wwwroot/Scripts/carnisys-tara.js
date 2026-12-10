// Reglas de tara de balanza (2026-12-09, reemplaza el "cruce sin cero" del 2026-12-07; ver docs/DECISIONS.md "Taras de balanza").
// Modulo puro, sin DOM ni red: recibe las lecturas de la balanza (peso NETO del visor) y las lineas pesadas, deduce la tara
// guardada en la balanza y dice si el producto que se quiere registrar merece una advertencia. Lo usa el POS (Ventas y
// Expendios) via pos-balanza.js; esta pensado para sumarlo despues a Movimientos, Stock, Elaborados y Compras.
// Tests: WebCore.Tests/js/carnisys-tara.test.js (incluye la captura real de la Systel de San Lorenzo).
//
// La balanza NO informa la tara (captura real 2026-12-08: el cero con y sin tara es la misma trama). Se deduce:
//  - Tarar: un peso quieto W (dos lecturas estables iguales) que pasa DIRECTO a cero en una lectura. La tara guardada pasa a
//    ser la anterior + W (si ya habia tara, como en el flujo habitual: la bolsa con el producto 1 adentro se vuelve a tarar).
//  - Borrar la tara: un salto de una sola lectura igual a la tara guardada (-A -> 0 con el plato vacio, o x -> x + A).
//
// Reglas (ventana unica `ventanaMs`, por defecto 60 s; todo se evalua contra la tara guardada, nunca contra la lectura en vivo):
//  1. Una tara sirve para UN producto: al registrarlo queda consumida; el siguiente advierte (TARA_CONSUMIDA).
//  2. Registrar pasada la ventana desde el ultimo evento de reloj advierte (TARA_VENCIDA).
//  3. Eventos de reloj: (a) cambia la tara; (b) movimiento de la bolsa: la lectura pasa a negativo (con o sin quedarse en cero)
//     y vuelve a positivo, si estuvo afuera menos que la ventana. Ambos dejan la tara sin consumir.
//  4. Misma tara que la ya consumida, sin evento de reloj dentro de la ventana desde el consumo: advierte (TARA_REPETIDA).
//  5. Venta nueva con la balanza tarada: el primer producto advierte (TARA_VENTA_ANTERIOR), salvo que se cambie la tara.
//  6. Cero, negativos y fluctuaciones por si solos no disparan nada.
// Limites: una tara hecha con el POS cerrado no se ve; una bolsa por debajo de `taraMinimaKg` tampoco.
(function (window) {
    'use strict';

    var DEFAULTS = {
        taraMinimaKg: 0.005,        // la Systel pesa de a 5 g: un paso ya cuenta como tara (bolsas livianas)
        ceroKg: 0.005,              // |peso| menor a esto es "cero"
        toleranciaKg: 0.004,        // para comparar pesos entre si (meseta, salto igual a la tara, misma tara)
        maxHuecoMs: 2000,           // si entre dos lecturas paso mas que esto no se puede decir que hubo un "salto"
        ventanaMs: 60000,           // ventana unica de las reglas de tiempo (BalanzaTara:VentanaTaraSegundos)
        minutosTaraRecordada: 15,   // cuanto vale la tara guardada en sessionStorage al recargar el POS
        storage: null,              // { getItem, setItem, removeItem } para sobrevivir a la recarga (sessionStorage)
        storageKey: 'carnisys-tara',
        ahora: null,                // reloj monotonico (ms); por defecto performance.now()
        ahoraEpoch: null            // reloj de pared (ms) solo para la vigencia de lo guardado; por defecto Date.now()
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
        var relojEpoch = typeof cfg.ahoraEpoch === 'function' ? cfg.ahoraEpoch : function () { return Date.now(); };

        // Ultimas dos lecturas (para detectar saltos y mesetas).
        var previa = null;
        var antePrevia = null;
        // Estado de la tara guardada (por venta).
        var valor = 0;                 // valorTaraGuardado (kg); 0 = sin tara
        var tEvento = null;            // instanteUltimoEvento (cambio de tara o vuelta a positivo tras mover la bolsa)
        var consumida = false;         // taraConsumida
        var ultimaConsumida = null;    // ultimaTaraConsumida (kg)
        var tConsumo = null;           // cuando se consumio
        var heredada = false;          // la tara viene de la venta anterior (regla 5)
        var negativoDesde = null;      // inicio de la excursion por debajo de la base (bolsa levantada)

        function esCero(peso) { return Math.abs(peso) < cfg.ceroKg; }
        function esPositivo(peso) { return peso >= cfg.ceroKg; }
        function esNegativo(peso) { return peso <= -cfg.ceroKg; }
        function mismoPeso(a, b) { return Math.abs(a - b) <= cfg.toleranciaKg; }

        // Guarda el estado en la pestana para que una recarga ("Nueva venta", F5) no olvide la tara puesta.
        function persistir() {
            if (!cfg.storage) return;
            try {
                if (valor > 0) {
                    cfg.storage.setItem(cfg.storageKey, JSON.stringify({ v: valor, u: ultimaConsumida, e: relojEpoch() }));
                } else {
                    cfg.storage.removeItem(cfg.storageKey);
                }
            } catch (e) {
                // Almacenamiento lleno o bloqueado: se sigue sin memoria entre recargas (solo se pierde la regla 5 tras recargar).
            }
        }

        // Al cargar: si quedo una tara vigente de antes de la recarga, se toma como heredada de la venta anterior.
        function restaurar() {
            if (!cfg.storage) return;
            var guardado = null;
            try {
                guardado = JSON.parse(cfg.storage.getItem(cfg.storageKey) || 'null');
            } catch (e) {
                guardado = null;
            }
            if (!guardado || !(Number(guardado.v) > 0)) return;
            var edadMs = relojEpoch() - Number(guardado.e);
            if (!(edadMs >= 0 && edadMs <= cfg.minutosTaraRecordada * 60000)) {
                persistirVacio();
                return;
            }
            valor = redondear3(guardado.v);
            ultimaConsumida = guardado.u != null ? Number(guardado.u) : null;
            tEvento = reloj();
            heredada = true;
        }

        function persistirVacio() {
            try { cfg.storage.removeItem(cfg.storageKey); } catch (e) { /* sin almacenamiento: nada que borrar */ }
        }

        // Evento 3a: cambio del valor de la tara (tara nueva, tara sobre tara o tara borrada).
        function cambiarTara(t, nuevoValor) {
            valor = redondear3(Math.max(0, nuevoValor));
            tEvento = t;
            consumida = false;
            heredada = false;
            negativoDesde = null;
            persistir();
        }

        // Recibe una lectura VALIDA de la balanza (peso neto en kg, puede ser negativo) y actualiza el estado.
        // Devuelve { evento: 'TARA' | 'TARA_BORRADA' | 'MOVIMIENTO' | null } para que la pantalla descarte una confirmacion
        // pendiente y refresque el aviso informativo.
        function registrarLectura(lectura) {
            var t = reloj();
            var peso = Number(lectura && lectura.peso);
            if (!isFinite(peso)) return { evento: null };
            var inestable = !!(lectura && lectura.inestable);
            var evento = null;
            var continua = previa && (t - previa.t) <= cfg.maxHuecoMs;

            // 1) Tara borrada: salto de una sola lectura, desde un peso quieto (meseta de 2 lecturas), igual a la tara guardada.
            //    La meseta evita que una lectura suelta de ruido (-5 g -> 0 con una bolsa de 5 g) parezca una tara borrada.
            if (valor > 0 && continua && !previa.inestable && peso > previa.peso && mismoPeso(peso - previa.peso, valor)
                && !esCero(previa.peso) && antePrevia && (previa.t - antePrevia.t) <= cfg.maxHuecoMs
                && mismoPeso(antePrevia.peso, previa.peso)) {
                cambiarTara(t, 0);
                evento = 'TARA_BORRADA';
            }

            // 2) Tara: un peso estable (meseta de 2 lecturas iguales) que pasa directo a cero. Un descenso de a poco no es tara.
            if (!evento && continua && esCero(peso) && previa.peso >= cfg.taraMinimaKg && !previa.inestable && antePrevia
                && (previa.t - antePrevia.t) <= cfg.maxHuecoMs && mismoPeso(antePrevia.peso, previa.peso)) {
                cambiarTara(t, valor + previa.peso);
                evento = 'TARA';
            }

            // 3) Movimiento de la bolsa tarada: baja de la base (negativo, se estacione o no en cero) y vuelve a positivo.
            if (!evento && valor > 0) {
                if (esNegativo(peso)) {
                    if (negativoDesde === null) negativoDesde = t;
                } else if (esPositivo(peso) && negativoDesde !== null) {
                    // Si la bolsa estuvo afuera mas que la ventana no reinicia: el proximo producto advierte por tiempo.
                    if (t - negativoDesde <= cfg.ventanaMs) {
                        tEvento = t;
                        consumida = false;
                        evento = 'MOVIMIENTO';
                    }
                    negativoDesde = null;
                }
            }

            antePrevia = previa;
            previa = { t: t, peso: peso, inestable: inestable };
            return { evento: evento };
        }

        // Se llama ANTES de agregar una linea pesada en balanza. Devuelve { advertir, regla, taraKg, segundos }.
        // Prioridad: venta anterior > consumida > repetida > vencida.
        function evaluarRegistro() {
            if (!(valor > 0)) return { advertir: false, regla: '', taraKg: 0, segundos: 0 };
            var t = reloj();
            var segundos = tEvento === null ? 0 : Math.max(0, Math.round((t - tEvento) / 1000));
            var resultado = { advertir: true, regla: '', taraKg: valor, segundos: segundos };
            var eventoTrasConsumo = tConsumo !== null && tEvento !== null && tEvento > tConsumo && (tEvento - tConsumo) <= cfg.ventanaMs;

            if (heredada) {
                resultado.regla = 'TARA_VENTA_ANTERIOR';
            } else if (consumida) {
                resultado.regla = 'TARA_CONSUMIDA';
            } else if (ultimaConsumida !== null && mismoPeso(valor, ultimaConsumida) && !eventoTrasConsumo) {
                resultado.regla = 'TARA_REPETIDA';
            } else if (tEvento === null || t - tEvento > cfg.ventanaMs) {
                resultado.regla = 'TARA_VENCIDA';
            } else {
                resultado.advertir = false;
            }
            return resultado;
        }

        // Se agrego una linea pesada en balanza: consume la tara. Devuelve { taraKg } (la tara con la que se peso, 0 = sin tara).
        function registrarLinea() {
            if (!(valor > 0)) return { taraKg: 0 };
            consumida = true;
            ultimaConsumida = valor;
            tConsumo = reloj();
            heredada = false;
            persistir();
            return { taraKg: valor };
        }

        // Empieza una venta nueva: si la balanza sigue tarada, esa tara no vale para el primer producto (regla 5).
        function nuevaVenta() {
            heredada = valor > 0;
        }

        function estado() {
            return { taraKg: valor, heredada: heredada, consumida: consumida };
        }

        restaurar();

        return {
            registrarLectura: registrarLectura,
            evaluarRegistro: evaluarRegistro,
            registrarLinea: registrarLinea,
            nuevaVenta: nuevaVenta,
            estado: estado,
            config: function () { return cfg; }
        };
    }

    window.CarnisysTara = { create: create };
})(window);
