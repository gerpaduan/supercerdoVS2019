// Reglas de tara de balanza (2026-12-09, reemplaza el "cruce sin cero" del 2026-12-07; ver docs/DECISIONS.md "Taras de balanza").
// Modulo puro, sin DOM ni red: recibe las lecturas de la balanza (peso NETO del visor) y las lineas pesadas, deduce la tara
// guardada en la balanza y dice si el producto que se quiere registrar merece una advertencia. Lo usa el POS (Ventas y
// Expendios) via pos-balanza.js; esta pensado para sumarlo despues a Movimientos, Stock, Elaborados y Compras.
// Tests: WebCore.Tests/js/carnisys-tara.test.js (incluye la captura real de la Systel de San Lorenzo).
//
// La balanza NO informa la tara (captura real 2026-12-08: el cero con y sin tara es la misma trama). Se deduce:
//  - Tarar: un peso quieto W (dos lecturas estables iguales) que pasa DIRECTO a un cero estable en una lectura. La tara
//    guardada pasa a ser la anterior + W (si ya habia tara, como en el flujo habitual: la bolsa con el producto 1 adentro
//    se vuelve a tarar).
//  - Borrar la tara (regla del usuario, 2026-12-10): un negativo quieto que pasa DIRECTO a un cero estable es que se quito
//    la tara, sea cual sea el negativo. Tambien un salto de una sola lectura igual a la tara guardada con producto arriba
//    (x -> x + A).
//  - Corregir la tara (2026-12-10): con el plato vacio la balanza muestra su tara en negativo. El negativo quieto mas hondo
//    desde la ultima lectura positiva o cero ES la tara y reemplaza al valor deducido (que podia venir sumado de mas).
//    Sacar o apoyar algo con la mano pasa por lecturas inestables; tarar o borrar no (captura real de la Systel).
//  - Borrar la tara con lecturas inestables en el medio (2026-12-11): al apretar la tecla la balanza puede marcar un instante
//    "inestable" (en el negativo o en el primer cero). Desde una meseta negativa, si todo lo que sigue vale ese negativo o
//    cero (estable o no) y llegan dos ceros seguidos con el ultimo estable, se quito la tara. Un valor intermedio (volver a
//    apoyar la bolsa) o un hueco en las lecturas lo cancela.
//  - Borrar la tara a mano (2026-12-11): quitarTara(), cuando el operador ve una tara que la balanza no tiene.
//  - TARA aplicada al estabilizar (2026-12-11, regla 2c): lectura lejos de cero (quieta o no, yendo hacia afuera de cero, con
//    o sin silencio de hasta 6 s) y despues 0 estable: desde positivo se puso la tara, desde negativo se quito. El silencio
//    cuenta solo si la pantalla consulto y la balanza no respondio peso (marcarSilencio; sinPeso() dice que respuesta es eso).
//  - Lecturas intermedias (2026-12-12, agente de balanza 2.2): registrarRecientes() pasa por las reglas las lecturas que el
//    agente leyo entre dos consultas de la pantalla (la trama corta del peso estable antes del 0 de la TARA), una sola vez.
//  - Tara aproximada (2026-12-12): si la balanza mando un codigo de error (E3) en lugar del peso estable, la tara queda con el
//    ultimo peso visto y estado().aproximada = codigo; textoTara() arma el aviso «al menos X kg» de todas las pantallas.
//  - El negativo del plato vacio solo sube la tara (2026-12-11): levantar una de dos bolsas taradas no la baja.
//  - Tara que no se vio poner (2026-12-11): sin tara guardada, un negativo quieto (dos lecturas iguales, desde 10 g) con el
//    plato vacio ES la tara de la balanza: se adopta (evento TARA). Cubre la tara puesta con la pantalla sin leer o con un
//    salto a cero que no cumplio la regla 2. Mientras la bolsa siga arriba (visor en 0) no se puede saber.
//  - Una sola tara por PC (2026-12-11): las pantallas guardan la tara en localStorage con la misma clave y sincronizar() la
//    toma cuando otra pantalla o pestana la cambia. diagnostico() devuelve las ultimas lecturas (para revisar una balanza).
//
// Reglas (ventana unica `ventanaMs`, por defecto 60 s; todo se evalua contra la tara guardada, nunca contra la lectura en vivo):
//  1. Una tara sirve para UN producto: al registrarlo queda consumida; el siguiente advierte (TARA_CONSUMIDA).
//  2. Registrar pasada la ventana desde el ultimo evento de reloj advierte (TARA_VENCIDA).
//  3. Eventos de reloj: (a) cambia la tara; (b) movimiento de la bolsa: la lectura pasa a negativo (con o sin quedarse en cero)
//     y vuelve a positivo, si estuvo afuera menos que la ventana. Ambos dejan la tara sin consumir.
//  4. Misma tara que la ya consumida, sin evento de reloj dentro de la ventana desde el consumo: advierte (TARA_REPETIDA).
//  5. Primer producto pesado de cada venta con la balanza tarada: advierte siempre, aunque se haya tarado recien en esa
//     venta (desde 2026-12-10; antes solo si la tara venia de la venta anterior). El codigo sigue siendo TARA_VENTA_ANTERIOR
//     porque la base lo restringe con un CHECK. Los productos que no salen de la balanza no cuentan.
//  6. Cero, negativos y fluctuaciones por si solos no disparan nada.
// Limites: una tara hecha con el POS cerrado no se ve; una bolsa por debajo de `taraMinimaKg` tampoco.
(function (window) {
    'use strict';

    var DEFAULTS = {
        taraMinimaKg: 0.005,        // la Systel pesa de a 5 g: un paso ya cuenta como tara (bolsas livianas)
        ceroKg: 0.005,              // |peso| menor a esto es "cero"
        negativoMinimoKg: 0.01,     // negativo desde el que corrige la tara: un solo paso de 5 g puede ser deriva
        toleranciaKg: 0.004,        // para comparar pesos entre si (meseta, salto igual a la tara, misma tara)
        toleranciaMesetaKg: 0.006,  // meseta negativa de la tara quitada con inestables: un paso de 5 g de la Systel + margen
        maxHuecoMs: 2000,           // si entre dos lecturas paso mas que esto no se puede decir que hubo un "salto"
        saltoTaraMinimoKg: 0.02,    // regla 2c: lectura previa a 20 g o mas de cero (4 pasos de 5 g: no es ruido)
        secuenciasRepetidaMax: 20,  // lecturas del agente 2.2+: una secuencia ya vista hasta 20 atras es repetida; mas, el agente se reinicio
        silencioMaxMs: 6000,        // regla 2c: la balanza no responde mientras aplica la TARA (1,6 a 2,5 s en la balanza; 4 s en SM con el agente)
        ventanaMs: 60000,           // ventana unica de las reglas de tiempo (BalanzaTara:VentanaTaraSegundos)
        minutosTaraRecordada: 15,   // cuanto vale la tara guardada al abrir o recargar una pantalla
        storage: null,              // { getItem, setItem, removeItem }: localStorage (compartida entre pantallas) o sessionStorage
        lecturasDiagnostico: 600,   // cuantas lecturas guarda diagnostico() (~2,5 min a 250 ms)
        storageKey: 'carnisys-tara',
        ahora: null,                // reloj monotonico (ms); por defecto performance.now()
        ahoraEpoch: null            // reloj de pared (ms) solo para la vigencia de lo guardado; por defecto Date.now()
    };

    // Clave unica de la tara en localStorage (2026-12-11): la usan el POS, Expendios, las pantallas de carga y el POS sin conexion.
    var CLAVE_COMPARTIDA = 'carnisys-tara-balanza';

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
        // Lecturas numeradas del agente 2.2+ (/peso?desde=, 2026-12-12): con "recientes" cada lectura llega una sola vez aunque
        // la pantalla la reciba en dos respuestas. Con un agente viejo (sin recientes) no se usa y todo queda como antes.
        var conRecientes = false;
        // Tara aproximada (2026-12-12, pedido del usuario): la Systel a veces manda un codigo de error ("E3") en lugar del peso
        // estable al aplicar una TARA apretada en movimiento. La balanza queda tarada pero el peso no viaja: la tara se guarda con
        // el ultimo peso visto (es "al menos" eso) y aproximada guarda el codigo para avisarlo. Se borra al cambiar la tara o al
        // levantar la bolsa (el negativo quieto da el valor real). codigoEnSilencio: codigo recibido desde la ultima lectura.
        var aproximada = null;
        var codigoEnSilencio = null;
        var ultimaSecuencia = null;
        // Estado de la tara guardada (por venta).
        var valor = 0;                 // valorTaraGuardado (kg); 0 = sin tara
        var tEvento = null;            // instanteUltimoEvento (cambio de tara o vuelta a positivo tras mover la bolsa)
        var consumida = false;         // taraConsumida
        var ultimaConsumida = null;    // ultimaTaraConsumida (kg)
        var tConsumo = null;           // cuando se consumio
        var primerPesado = true;       // la venta todavia no tiene ninguna linea pesada en la balanza (regla 5)
        var negativoDesde = null;      // inicio de la excursion por debajo de la base (bolsa levantada)
        var negativoHondo = 0;         // negativo quieto mas hondo (kg, en positivo) de la excursion en curso
        var candidatoNegativo = null;  // meseta negativa (kg, en positivo) desde la que se puede estar borrando la tara
        var cerosSeguidos = 0;         // ceros seguidos desde esa meseta
        var ultimoSilencio = null;     // ultima vez que la balanza respondio sin peso nuevo (marcarSilencio)

        function esCero(peso) { return Math.abs(peso) < cfg.ceroKg; }
        function esPositivo(peso) { return peso >= cfg.ceroKg; }
        function esNegativo(peso) { return peso <= -cfg.ceroKg; }
        function mismoPeso(a, b) { return Math.abs(a - b) <= cfg.toleranciaKg; }
        function mismaMeseta(a, b) { return Math.abs(a - b) <= cfg.toleranciaMesetaKg; }

        // Guarda el estado en la pestana para que una recarga ("Nueva venta", F5) no olvide la tara puesta.
        function persistir() {
            if (!cfg.storage) return;
            try {
                if (valor > 0) {
                    cfg.storage.setItem(cfg.storageKey, JSON.stringify({ v: valor, u: ultimaConsumida, e: relojEpoch(), a: aproximada }));
                } else {
                    cfg.storage.removeItem(cfg.storageKey);
                }
            } catch (e) {
                // Almacenamiento lleno o bloqueado: se sigue sin memoria entre recargas (solo se pierde la tara al recargar).
            }
        }

        // Al cargar: recupera la tara vigente de antes de la recarga (la pagina nueva arranca sin lineas pesadas: regla 5).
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
            aproximada = guardado.a ? String(guardado.a) : null;
            ultimaConsumida = guardado.u != null ? Number(guardado.u) : null;
            tEvento = reloj();
        }

        function persistirVacio() {
            try { cfg.storage.removeItem(cfg.storageKey); } catch (e) { /* sin almacenamiento: nada que borrar */ }
        }

        // Evento 3a: cambio del valor de la tara (tara nueva, tara sobre tara o tara borrada).
        function cambiarTara(t, nuevoValor) {
            valor = redondear3(Math.max(0, nuevoValor));
            aproximada = null;
            tEvento = t;
            consumida = false;
            negativoDesde = null;
            persistir();
        }

        // Recibe una lectura VALIDA de la balanza (peso neto en kg, puede ser negativo) y actualiza el estado.
        // Devuelve { evento: 'TARA' | 'TARA_BORRADA' | 'MOVIMIENTO' | null } para que la pantalla descarte una confirmacion
        // pendiente y refresque el aviso informativo.
        // Secuencia ya procesada (solo con el agente 2.2+). Una mucho menor que la ultima es un agente reiniciado: vale.
        function secuenciaVista(secuencia) {
            if (!conRecientes || typeof secuencia !== 'number' || ultimaSecuencia === null) return false;
            return secuencia <= ultimaSecuencia && ultimaSecuencia - secuencia < cfg.secuenciasRepetidaMax;
        }
        function anotarSecuencia(secuencia) {
            if (conRecientes && typeof secuencia === 'number') ultimaSecuencia = secuencia;
        }

        // lectura: { peso, inestable, secuencia? (numero del agente), t? (ms del reloj, para las lecturas intermedias) }.
        function registrarLectura(lectura) {
            if (lectura && secuenciaVista(lectura.secuencia)) return { evento: null, repetida: true };
            var t = lectura && typeof lectura.t === 'number' ? Math.max(lectura.t, previa ? previa.t : lectura.t) : reloj();
            var peso = Number(lectura && lectura.peso);
            if (!isFinite(peso)) return { evento: null };
            if (lectura) anotarSecuencia(lectura.secuencia);
            var inestable = !!(lectura && lectura.inestable);
            var evento = null;
            var continua = previa && (t - previa.t) <= cfg.maxHuecoMs;

            // 0) Plato vacio con tara: el negativo quieto mas hondo de la excursion es la tara real. Apoyar despues algo mas
            //    liviano (lectura menos negativa) no la baja. Desde 2026-12-11 (captura de SM) el negativo solo SUBE la tara o la
            //    ajusta un paso de 5 g: con dos bolsas taradas, levantar una sola marca lo mismo que una bolsa con el plato vacio
            //    y la bajaba. Una tara de mas se corrige con «No hay tara» y levantando la bolsa (regla 0b).
            if (valor > 0 && continua && !inestable && !previa.inestable && mismoPeso(previa.peso, peso)
                && -peso >= cfg.negativoMinimoKg && -peso > negativoHondo) {
                negativoHondo = -peso;
                if (!mismoPeso(valor, negativoHondo) && (negativoHondo > valor || mismaMeseta(valor, negativoHondo))) {
                    valor = redondear3(negativoHondo);
                    aproximada = null;
                    persistir();
                } else if (aproximada && negativoHondo >= valor - cfg.toleranciaKg) {
                    // Bolsa levantada con la tara aproximada: el negativo confirma el valor (el aviso se va).
                    aproximada = null;
                    persistir();
                }
            } else if (!(valor > 0) && continua && !inestable && !previa.inestable && mismoPeso(previa.peso, peso)
                && -peso >= cfg.negativoMinimoKg) {
                // 0b) Sin tara guardada y la balanza muestra un negativo quieto: tiene tara y no se vio ponerla. Se adopta.
                negativoHondo = -peso;
                cambiarTara(t, -peso);
                evento = 'TARA';
            }

            // 1) Tara borrada: salto de una sola lectura, desde un peso quieto (meseta de 2 lecturas), igual a la tara guardada.
            //    La meseta evita que una lectura suelta de ruido (-5 g -> 0 con una bolsa de 5 g) parezca una tara borrada.
            if (valor > 0 && continua && !inestable && !previa.inestable && peso > previa.peso && mismoPeso(peso - previa.peso, valor)
                && !esCero(previa.peso) && antePrevia && (previa.t - antePrevia.t) <= cfg.maxHuecoMs
                && mismoPeso(antePrevia.peso, previa.peso)) {
                cambiarTara(t, 0);
                evento = 'TARA_BORRADA';
            }

            // 2) Salto de golpe a cero (regla del usuario, 2026-12-10): un peso quieto (meseta de 2 lecturas iguales) que pasa
            //    directo a un cero estable. Desde POSITIVO se puso la tara (se suma a la que habia: la balanza tara todo lo que
            //    tiene arriba); desde NEGATIVO se quito la tara (queda en 0). Un descenso de a poco, o sacar el producto de golpe
            //    (el primer cero llega inestable), no es tara.
            if (!evento && continua && esCero(peso) && !inestable && !previa.inestable && antePrevia
                && (previa.t - antePrevia.t) <= cfg.maxHuecoMs && mismoPeso(antePrevia.peso, previa.peso)) {
                if (previa.peso >= cfg.taraMinimaKg) {
                    cambiarTara(t, valor + previa.peso);
                    evento = 'TARA';
                } else if (valor > 0 && -previa.peso >= cfg.negativoMinimoKg) {
                    cambiarTara(t, 0);
                    evento = 'TARA_BORRADA';
                }
            }

            // 2c) La Systel aplica la TARA al estabilizar (2026-12-11, capturas de Servidor SM y explicacion del usuario): si se
            //     aprieta TARA con el peso en movimiento, la guarda y, apenas estabiliza, el visor pasa DIRECTO a 0 estable, sin
            //     mostrar el peso quieto; mientras la aplica no responde (1,5 a 4 s sin lecturas validas). Firma: la lectura
            //     anterior esta lejos de cero (20 g o mas, quieta o no) y la siguiente es 0 estable. Apoyar la bolsa o sacar un
            //     producto pasa por valores cerca de cero (o un 0 inestable) antes del 0 estable, asi que no la cumple.
            //     Desde positivo: se puso la tara (se suma). Desde negativo: se quito (la tecla con el plato vacio la borra).
            //     Riesgo aceptado: un 0 estable justo despues de un silencio al sacar el producto da una tara falsa («No hay tara»).
            //     El hueco vale si es corto (maxHuecoMs) o si la balanza estuvo callada (marcarSilencio despues de la lectura
            //     anterior): un hueco sin consultas (pestana oculta, pantalla sin leer) no cuenta.
            var callada = previa && ultimoSilencio !== null && ultimoSilencio >= previa.t && (t - previa.t) <= cfg.silencioMaxMs;
            //     El 0 se acepta hasta ceroKg inclusive: la Systel a veces queda en 0,005 al aplicar la TARA (captura 2026-12-12).
            //     Solo si el peso iba hacia afuera de cero (subiendo en positivo, bajando en negativo) o quieto: si volvia hacia
            //     cero (sacar el producto, apoyar la bolsa) el peso final pudo ser 0 y no se sabe cuanto taro.
            var tendencia = antePrevia && (previa.t - antePrevia.t) <= cfg.maxHuecoMs ? previa.peso - antePrevia.peso : 0;
            if (!evento && previa && Math.abs(peso) <= cfg.ceroKg && !inestable && (continua || callada)) {
                if (previa.peso >= cfg.saltoTaraMinimoKg && tendencia >= -cfg.toleranciaKg) {
                    cambiarTara(t, valor + previa.peso);
                    evento = 'TARA';
                } else if (valor > 0 && -previa.peso >= cfg.saltoTaraMinimoKg && tendencia <= cfg.toleranciaKg) {
                    cambiarTara(t, 0);
                    evento = 'TARA_BORRADA';
                }
            }

            // 2b) Tara quitada con lecturas inestables en el medio (2026-12-11): lo que no ve la regla 2 porque al apretar la tecla
            //     la balanza marco un instante "inestable". Solo cuentan el negativo de la meseta y el cero; cualquier otro valor
            //     (la bolsa que se vuelve a apoyar pasa por intermedios) o un hueco en las lecturas cancela.
            if (!evento) {
                if (!continua) {
                    candidatoNegativo = null;
                    cerosSeguidos = 0;
                } else if (candidatoNegativo !== null && esCero(peso)) {
                    cerosSeguidos += 1;
                    if (valor > 0 && cerosSeguidos >= 2 && !inestable) {
                        cambiarTara(t, 0);
                        evento = 'TARA_BORRADA';
                    }
                } else if (candidatoNegativo !== null && mismaMeseta(peso, -candidatoNegativo)) {
                    cerosSeguidos = 0;
                } else {
                    candidatoNegativo = null;
                    cerosSeguidos = 0;
                }
                // Meseta negativa (dos lecturas iguales, al menos una quieta) con la tara puesta: empieza el candidato.
                if (!evento && valor > 0 && continua && -peso >= cfg.negativoMinimoKg && mismaMeseta(previa.peso, peso)
                    && (!inestable || !previa.inestable)) {
                    candidatoNegativo = -peso;
                    cerosSeguidos = 0;
                }
            }
            if (evento) {
                candidatoNegativo = null;
                cerosSeguidos = 0;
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

            // La excursion negativa termina recien con una lectura QUIETA en cero o positiva (un rebote al apoyar no cuenta).
            if (!inestable && !esNegativo(peso)) negativoHondo = 0;

            // TARA reconocida tras un codigo de error de la balanza (regla 2c sin el peso estable): tara aproximada.
            if (evento === 'TARA' && codigoEnSilencio && valor > 0) {
                aproximada = codigoEnSilencio;
                persistir();
            }
            codigoEnSilencio = null;

            antePrevia = previa;
            previa = { t: t, peso: peso, inestable: inestable };
            anotarDiagnostico(t, peso, inestable, evento);
            return { evento: evento };
        }

        // La pantalla consulto la balanza y el agente no devolvio peso ("Sin respuesta", trama rara o lectura vencida): la Systel
        // no responde mientras aplica la TARA. Solo marca el momento para la regla 2c; no cambia la tara.
        // detalle (opcional): que contesto el agente ("Sin respuesta de la balanza.", trama cruda...), para el diagnostico.
        // Devuelve { msSinPeso }: ms desde la ultima lectura con peso (Infinity si no hubo); mas de silencioMaxMs ya no es
        // una TARA sino una balanza apagada o desenchufada.
        // secuencia y t: como en registrarLectura (lecturas numeradas del agente 2.2+). codigo: codigo de error que informo la
        // balanza ("E3", agente 2.2+): si despues se reconoce una TARA, queda como tara aproximada.
        function marcarSilencio(detalle, secuencia, tLectura, codigo) {
            var t = typeof tLectura === 'number' ? Math.max(tLectura, previa ? previa.t : tLectura) : reloj();
            if (secuenciaVista(secuencia)) return { msSinPeso: previa ? t - previa.t : Infinity, repetida: true };
            anotarSecuencia(secuencia);
            if (codigo) codigoEnSilencio = String(codigo);
            if (ultimoSilencio === null || !previa || ultimoSilencio < previa.t) {
                var texto = String(detalle == null ? '' : detalle).replace(/[\t\r\n]+/g, ' ').slice(0, 80);
                anotarDiagnostico(t, NaN, false, 'SILENCIO' + (texto ? ' ' + texto : ''));
            }
            ultimoSilencio = t;
            return { msSinPeso: previa ? t - previa.t : Infinity };
        }

        // Lecturas intermedias de una respuesta del agente 2.2+ (datos.recientes de CarnisysBalanzaUtils.normalize), de la mas
        // vieja a la mas nueva, SIN la actual (la registra la pantalla como siempre, con datos.secuencia). Es lo que permite ver
        // la trama corta del peso estable que la Systel manda antes del 0 de la TARA. Cada una se ubica en el tiempo con su
        // antiguedad en el agente. Devuelve { evento } (el ultimo TARA/TARA_BORRADA/MOVIMIENTO que causaron, o null).
        // Sin recientes (agente viejo) no hace nada.
        function registrarRecientes(datos) {
            var lista = datos && datos.recientes;
            if (!Array.isArray(lista)) return { evento: null };
            conRecientes = true;
            var ahora = reloj();
            var edadActual = Math.max(0, Number(datos.edadMs) || 0);
            var evento = null;
            lista.forEach(function (item) {
                if (!item || typeof item.secuencia !== 'number') return;
                if (typeof datos.secuencia === 'number' && item.secuencia >= datos.secuencia) return;
                var t = ahora - Math.max(0, (Number(item.edadMs) || 0) - edadActual);
                if (item.sinPeso) {
                    marcarSilencio(item.error, item.secuencia, t, item.codigo);
                    return;
                }
                var resultado = registrarLectura({ peso: item.peso, inestable: item.inestable, secuencia: item.secuencia, t: t });
                if (resultado.evento) evento = resultado.evento;
            });
            return { evento: evento };
        }

        // Ultimas lecturas para revisar una balanza que no se comporta como la Systel de la captura (2026-12-11).
        var lecturas = [];
        function anotarDiagnostico(t, peso, inestable, evento) {
            lecturas.push({ t: Math.round(t), p: peso, i: inestable, ev: evento || '', v: valor });
            if (lecturas.length > cfg.lecturasDiagnostico) lecturas.shift();
        }

        // Texto con una lectura por linea: ms desde la primera, peso, e/i (estable/inestable), tara guardada y evento.
        function diagnostico() {
            if (!lecturas.length) return '';
            var t0 = lecturas[0].t;
            return lecturas.map(function (l) {
                return (l.t - t0) + '\t' + (isFinite(l.p) ? l.p.toFixed(3) : '-') + '\t' + (l.i ? 'i' : 'e') + '\t' + l.v.toFixed(3) + '\t' + l.ev;
            }).join('\n');
        }

        // Otra pantalla o pestana de la PC cambio la tara guardada (evento 'storage' de localStorage): se toma su valor.
        // Devuelve { evento: 'TARA' | 'TARA_BORRADA' | null }.
        function sincronizar() {
            if (!cfg.storage) return { evento: null };
            var guardado = null;
            try {
                guardado = JSON.parse(cfg.storage.getItem(cfg.storageKey) || 'null');
            } catch (e) {
                guardado = null;
            }
            var nuevo = guardado && Number(guardado.v) > 0 ? redondear3(guardado.v) : 0;
            var nuevaAproximada = nuevo > 0 && guardado.a ? String(guardado.a) : null;
            if (nuevo === valor && nuevaAproximada === aproximada) return { evento: null };
            if (nuevo === valor) {
                aproximada = nuevaAproximada;   // otra pantalla confirmo o marco el valor: solo cambia el aviso
                return { evento: null, aviso: true };
            }
            valor = nuevo;
            aproximada = nuevaAproximada;
            tEvento = reloj();
            consumida = false;
            negativoDesde = null;
            candidatoNegativo = null;
            cerosSeguidos = 0;
            return { evento: nuevo > 0 ? 'TARA' : 'TARA_BORRADA' };
        }

        // Se llama ANTES de agregar una linea pesada en balanza. Devuelve { advertir, regla, taraKg, segundos }.
        // Prioridad: primer producto de la venta > consumida > repetida > vencida.
        function evaluarRegistro() {
            if (!(valor > 0)) return { advertir: false, regla: '', taraKg: 0, segundos: 0 };
            var t = reloj();
            var segundos = tEvento === null ? 0 : Math.max(0, Math.round((t - tEvento) / 1000));
            var resultado = { advertir: true, regla: '', taraKg: valor, segundos: segundos };
            var eventoTrasConsumo = tConsumo !== null && tEvento !== null && tEvento > tConsumo && (tEvento - tConsumo) <= cfg.ventanaMs;

            if (primerPesado) {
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
            primerPesado = false;
            if (!(valor > 0)) return { taraKg: 0 };
            consumida = true;
            ultimaConsumida = valor;
            tConsumo = reloj();
            persistir();
            return { taraKg: valor };
        }

        // Empieza una venta nueva: el proximo producto pesado vuelve a ser el primero (regla 5).
        function nuevaVenta() {
            primerPesado = true;
        }

        // El operador avisa que la balanza no tiene tara (toco la etiqueta o el boton «No hay tara»): queda en 0 como si la
        // balanza la hubiera borrado. Devuelve { evento: 'TARA_BORRADA' } o { evento: null } si no habia tara.
        function quitarTara() {
            if (!(valor > 0)) return { evento: null };
            cambiarTara(reloj(), 0);
            candidatoNegativo = null;
            cerosSeguidos = 0;
            negativoHondo = 0;
            return { evento: 'TARA_BORRADA' };
        }

        function estado() {
            return { taraKg: valor, primerPesado: primerPesado, consumida: consumida, aproximada: aproximada };
        }

        restaurar();

        return {
            registrarLectura: registrarLectura,
            evaluarRegistro: evaluarRegistro,
            registrarLinea: registrarLinea,
            nuevaVenta: nuevaVenta,
            quitarTara: quitarTara,
            sincronizar: sincronizar,
            marcarSilencio: marcarSilencio,
            registrarRecientes: registrarRecientes,
            diagnostico: diagnostico,
            estado: estado,
            config: function () { return cfg; }
        };
    }

    // Texto del aviso de tara para todas las pantallas (kgTexto ya formateado por la pantalla, ej. "3,850"). Con la tara
    // aproximada (codigo de error de la balanza al tarar, 2026-12-12) avisa que es "al menos" ese valor y como corregirla.
    function textoTara(estado, kgTexto) {
        if (!estado || !(estado.taraKg > 0)) return '';
        if (estado.aproximada) {
            return 'La balanza dio error ' + estado.aproximada + ' al tarar: la tara es de al menos ' + kgTexto
                + ' kg. Levantá la bolsa para corregirla.';
        }
        return 'La balanza tiene una tara de ' + kgTexto + ' kg';
    }

    // Respuesta del agente (normalizada) que NO trae un peso para la tara: desconectada, vencida, sin numero, con ok:false o con
    // error. 2026-12-12: un error con la balanza conectada (codigo E3, "Lectura Systel incompleta") trae peso 0 y antes pasaba
    // como un 0 estable de verdad (podia dar una tara falsa). Una sola regla para el POS, las cargas y el POS sin conexion.
    function sinPeso(datos) {
        return !datos || datos.vencida === true || datos.conectada !== true || datos.tienePesoValido === false
            || datos.ok === false || !!datos.error;
    }

    window.CarnisysTara = { create: create, CLAVE_COMPARTIDA: CLAVE_COMPARTIDA, textoTara: textoTara, sinPeso: sinPeso };
})(window);
