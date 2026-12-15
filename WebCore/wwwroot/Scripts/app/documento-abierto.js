// Aviso de "documento ya abierto en otra pestaña" (2026-11-12, ver docs/DECISIONS.md "Documento abierto en otra pestaña").
// Problema: en la misma PC se puede abrir el mismo movimiento (o varios "Nuevo") en dos pestañas/ventanas y pisarse al guardar.
// Una pagina web NO puede traer al frente otra pestaña de forma confiable, asi que en vez de "saltar a la otra" este modulo avisa y deja
// PASAR EL TRABAJO a la pestaña actual, cargar uno nuevo aparte o volver al listado. Desde 2026-11-21 («Seguir con ese acá» / «Empezar uno
// nuevo») la otra pantalla se CIERRA SOLA al pasar el trabajo (panel, ventana o, si es una pestaña normal, vuelve al listado; ver
// cerrarEstaPantalla) y un Nuevo vacio se cierra sin preguntar (separarAbiertos).
//
// Como funciona (solo este navegador; sin servidor):
//  - BroadcastChannel: cada pestaña con un Nuevo o una edicion activa contesta "estoy" cuando otra pregunta "quien". Asi se sabe cuantas
//    hay, cuantas lineas tienen y (en modo lista) como se llaman. El traspaso del trabajo tambien viaja por este canal.
//  - Web Locks (navigator.locks): cada Nuevo/edicion toma un lock con nombre. Sirve para detectar pestañas SUSPENDIDAS por el navegador que
//    no contestan el canal pero siguen "abiertas". Si navigator.locks no existe (contexto no seguro) se trabaja solo con el canal.
//  - Desempate: solo cuentan las pestañas ANTERIORES (marca de tiempo menor; a igualdad, id menor), asi dos pestañas que abren a la vez
//    no se avisan mutuamente en un bucle: la mas nueva es la que avisa.
//  - Grupo: separa los NUEVO entre si (p.ej. la accion de Stock: un Nuevo de «Egreso» no avisa por uno de «Cierre»). Un registro existente
//    se identifica por su id y no depende del grupo. cfg.modoLista: el aviso lista todos los abiertos con «Traer este» por fila (Elaborados).
// Uso: var doc = DocumentoAbierto.crear({...}); doc.anunciarNuevo() / doc.tomarEdicion(id) / doc.convertirAEdicion(id) / doc.cambiarGrupo(g) / doc.liberar().
//  - Cartel (2026-11-19): una fila por cada abierto con que es, donde esta (pestaña / ventana / app instalada / dentro del POS), desde cuando y
//    que items tiene, mas "Traer este", "Señalar" (esa pestaña titila) y "Cerrar" (solo un Nuevo vacio; la otra pestaña lo vuelve a comprobar).
//  - ?desdeVentana=1 (lo pone "Abrir en ventana"): la ventana nueva no avisa de la pestaña de origen, que se esta yendo.
//  - ?traspasoDoc=<clave> (2026-11-20, Pantalla dividida): DocumentoAbierto.prepararTraspaso() deja el paquete de un Nuevo en localStorage
//    para que la pantalla siga con lo cargado en otro documento (panel, ventana independiente o pantalla normal); anunciarNuevo() lo aplica.
//  - «Otro nuevo» (2026-12-15, boton de la barra de pantalla-trabajo.js): DocumentoAbierto.pedirOtroNuevo() muestra el aviso «Vas a abrir otro ... nuevo»
//    y devuelve la URL de un Nuevo vacio con ?otroNuevo=1; la pagina que llega con esa marca NO avisa, NO trae lo de la otra ni la cierra (la marca se
//    consume igual que desdeVentana). Asi se pueden tener varios Nuevo a la vez a pedido del usuario, sin tocar el aviso de siempre.
// Depende de: SweetAlert (window.Swal). Todo texto de otras pestañas se pinta con textContent, nunca con innerHTML.
(function (window, document) {
    'use strict';

    var NOMBRE_CANAL = 'carnisys-documento-abierto-v1';
    var PREFIJO_LOCK = 'carnisys-doc-';
    var CLAVE_SESSION = 'carnisys-doc-instancia-v1';
    var ESPERA_DESCUBRIR_MS = 300;   // cuanto se espera a que las otras pestañas contesten "estoy"
    var ESPERA_TRABAJO_MS = 3000;    // cuanto se espera el trabajo de la otra pestaña tras pedirlo
    var ESPERA_ACUSE_MS = 5000;      // cuanto espera la pestaña que entrega el "recibido" antes de quedarse con su trabajo
    var ESPERA_LOCK_MS = 3000;       // cuanto se espera a que la pestaña que cedio suelte su lock
    var PREFIJO_FRAME_POS = 'carnisys-trabajo-pos-';   // nombre del <iframe> de las cargas del POS (pos-trabajos.js, crearIframe)
    var PARAM_OTRO_NUEVO = 'otroNuevo';   // marca que lleva la URL de un Nuevo abierto a pedido con «Otro nuevo»
    var PREFIJO_FRAME_PANEL = 'carnisys-trabajo-panel-';   // <iframe> de un panel de la Pantalla dividida (pantalla-dividida.js)
    var DURACION_SENAL_MS = 10000;   // cuanto titila una pestaña "señalada" desde el cartel de otra
    var MAX_ITEMS_VISTA_PREVIA = 3;  // items que se muestran por documento abierto en el cartel (el resto va como "y N más")
    // Traspaso por URL (2026-11-20, Pantalla dividida): la pagina que se va deja su paquete en localStorage y la que llega lo aplica.
    var PREFIJO_TRASPASO = 'carnisys-traspaso-doc-';
    var PARAM_TRASPASO = 'traspasoDoc';
    var VIGENCIA_TRASPASO_MS = 10 * 60 * 1000;   // una clave sin usar (la pagina de destino nunca abrio) se descarta a los 10 minutos
    var GRACIA_SIN_RESPONDER_MS = 1500;  // cuanto se insiste con un lock sin respuesta antes de avisar "una pestaña que no responde"
    var PASO_GRACIA_MS = 300;            // pausa entre cada reintento de esa insistencia

    function nuevoId() {
        if (window.crypto && typeof window.crypto.randomUUID === 'function') return window.crypto.randomUUID();
        return 'i' + Date.now().toString(36) + Math.random().toString(36).slice(2, 10);
    }

    // Id que sobrevive al F5 de la misma pestaña (sessionStorage): sirve para la clave del borrador local de cada Nuevo.
    // Ojo: "Duplicar pestaña" copia el sessionStorage, por eso crear() lo regenera si otra pestaña viva ya lo usa.
    function leerClaveInstancia() {
        try {
            var v = window.sessionStorage.getItem(CLAVE_SESSION);
            if (!v) {
                v = nuevoId();
                window.sessionStorage.setItem(CLAVE_SESSION, v);
            }
            return v;
        } catch (err) {
            console.warn('[DocumentoAbierto] sessionStorage no disponible, la clave del borrador no sobrevive al F5', err);
            return nuevoId();
        }
    }

    function guardarClaveInstancia(valor) {
        try { window.sessionStorage.setItem(CLAVE_SESSION, valor); } catch (err) { console.warn('[DocumentoAbierto] no se pudo guardar la clave de instancia', err); }
    }

    function textoLineas(n) {
        return (n || 0) + ((n || 0) === 1 ? ' línea' : ' líneas');
    }

    function dosDigitos(n) {
        return (n < 10 ? '0' : '') + n;
    }

    // "desde las 10:42 (hace 25 min)"; si no es de hoy suma la fecha. `ms` = marca de tiempo de cuando se abrio la pagina.
    function textoApertura(ms) {
        var d = new Date(ms);
        var ahora = new Date();
        var hora = dosDigitos(d.getHours()) + ':' + dosDigitos(d.getMinutes());
        if (d.toDateString() !== ahora.toDateString()) hora += ' del ' + dosDigitos(d.getDate()) + '/' + dosDigitos(d.getMonth() + 1);
        var min = Math.max(0, Math.round((ahora.getTime() - ms) / 60000));
        var hace;
        if (min < 1) hace = 'recién';
        else if (min < 60) hace = 'hace ' + min + ' min';
        else hace = 'hace ' + Math.floor(min / 60) + ' h' + (min % 60 ? ' ' + (min % 60) + ' min' : '');
        return 'desde las ' + hora + ' (' + hace + ')';
    }

    // Kilos con coma decimal y hasta 3 decimales, para los textos de la vista previa de cada pantalla.
    function formatoKg(n) {
        var v = Number(n);
        if (!isFinite(v)) return '';
        return v.toLocaleString('es-AR', { maximumFractionDigits: 3 });
    }

    // Helper para el resumen() de cada pantalla: arma {vistaPrevia, masItems} con los primeros items (aTexto(item) -> "Producto 4 kg").
    function vistaPrevia(items, aTexto) {
        var lista = (items || []).filter(Boolean);
        return {
            vistaPrevia: lista.slice(0, MAX_ITEMS_VISTA_PREVIA).map(function (i) { return aTexto(i); }),
            masItems: Math.max(0, lista.length - MAX_ITEMS_VISTA_PREVIA)
        };
    }

    // Marca ?desdeVentana=1 que pone "Abrir en ventana" (pantalla-trabajo.js), o ?otroNuevo=1 que pone «Otro nuevo» (2026-12-15): en los dos casos
    // el usuario ya decidio abrir esta pantalla, asi que no se avisa de las otras. Se lee una sola vez y se saca de la URL: asi un F5 de la
    // ventana vuelve a avisar como siempre.
    function consumirMarcaDesdeVentana() {
        try {
            var url = new URL(window.location.href);
            var traeMarca = url.searchParams.get('desdeVentana') === '1' || url.searchParams.get(PARAM_OTRO_NUEVO) === '1';
            if (!traeMarca) return false;
            url.searchParams.delete('desdeVentana');
            url.searchParams.delete(PARAM_OTRO_NUEVO);
            window.history.replaceState(window.history.state, '', url.pathname + url.search + url.hash);
            return true;
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo leer la marca desdeVentana', err);
            return false;
        }
    }

    // ---- Traspaso por URL (2026-11-20, docs/DECISIONS.md "Pantalla dividida: seguir con lo cargado") ----
    // Pasar de la pantalla normal a la pantalla dividida (o al reves, o de un panel a una ventana independiente) RECARGA la pantalla en otro
    // documento: la pagina de origen ya no existe cuando la nueva arranca, asi que el canal de "Traer este" no sirve. En su lugar la de origen
    // deja su paquete (el mismo de "Traer este": borrador + clientId del borrador en servidor) en una clave temporal de localStorage y la URL de
    // destino lleva ?traspasoDoc=<clave>; la nueva pantalla lo aplica en anunciarNuevo() sin avisar de la de origen, que se esta yendo.
    var instancias = [];   // una entrada por DocumentoAbierto.crear de esta pagina: {prepararTraspaso}

    function limpiarTraspasosViejos() {
        try {
            var ahora = Date.now();
            for (var i = window.localStorage.length - 1; i >= 0; i--) {
                var k = window.localStorage.key(i);
                if (!k || k.indexOf(PREFIJO_TRASPASO) !== 0) continue;
                var creado = parseInt(k.substring(PREFIJO_TRASPASO.length).split('-')[0], 10);
                if (!creado || ahora - creado > VIGENCIA_TRASPASO_MS) window.localStorage.removeItem(k);
            }
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudieron limpiar traspasos viejos', err);
        }
    }

    // Lee (una sola vez) el traspaso que trae la URL: lo saca de la URL y de localStorage. null si no hay, vencio o esta roto.
    function consumirTraspasoUrl() {
        var clave = '';
        try {
            var url = new URL(window.location.href);
            clave = url.searchParams.get(PARAM_TRASPASO) || '';
            if (!clave) return null;
            url.searchParams.delete(PARAM_TRASPASO);
            window.history.replaceState(window.history.state, '', url.pathname + url.search + url.hash);
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo leer el traspaso de la URL', err);
            return null;
        }
        if (clave.indexOf(PREFIJO_TRASPASO) !== 0) return null;
        var crudo = null;
        try {
            crudo = window.localStorage.getItem(clave);
            window.localStorage.removeItem(clave);   // se usa una sola vez: recargar no vuelve a pisar lo que se cargue despues
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo leer el traspaso guardado', err);
            return null;
        }
        var creado = parseInt(clave.substring(PREFIJO_TRASPASO.length).split('-')[0], 10);
        if (!crudo || !creado || Date.now() - creado > VIGENCIA_TRASPASO_MS) return null;
        try {
            var datos = JSON.parse(crudo);
            return datos && datos.v === 1 && datos.paquete ? datos : null;
        } catch (err) {
            console.warn('[DocumentoAbierto] el traspaso guardado esta roto', err);
            return null;
        }
    }

    // Agrega la marca REEMPLAZANDO cualquier marca vieja que traiga la url (una marca ya usada haria que el destino lea la equivocada).
    // url relativa al sitio ("/Elaborados/Carga?x=1") -> devuelve relativa.
    function urlConTraspaso(url, clave) {
        try {
            var destino = new URL(url, window.location.origin);
            destino.searchParams.delete(PARAM_TRASPASO);
            destino.searchParams.set(PARAM_TRASPASO, clave);
            return destino.pathname + destino.search + destino.hash;
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo armar la url del traspaso', err);
            return url + (url.indexOf('?') >= 0 ? '&' : '?') + PARAM_TRASPASO + '=' + encodeURIComponent(clave);
        }
    }

    // API de pagina: deja lo cargado del Nuevo activo listo para seguir en otro documento. Devuelve null si no hay un Nuevo que sepa
    // pasar su trabajo (ahi el que llama mantiene el aviso «Salir sin guardar»), o {clave, urlCon(url), ceder(), descartar()}:
    // urlCon agrega la marca a la URL de destino; ceder() suelta esta pagina (deja de guardar borrador y de proteger la salida) y se llama
    // justo antes de irse; descartar() borra la clave si al final no se va.
    function prepararTraspaso() {
        for (var i = 0; i < instancias.length; i++) {
            var r = instancias[i].prepararTraspaso();
            if (r) return r;
        }
        return null;
    }

    // «Foto» de lo cargado (2026-11-21, capa 2 de la proteccion contra F5, docs/DECISIONS.md): como prepararTraspaso() pero SIN guardar nada ni soltar
    // la pagina: devuelve {modulo, idUsuario, grupo, paquete} del Nuevo activo, o null (no hay un Nuevo que sepa armar su paquete, o es una edicion).
    // La pantalla dividida la pide cada pocos segundos a cada panel para poder devolverle lo cargado si la pagina se recarga.
    function instantanea() {
        for (var i = 0; i < instancias.length; i++) {
            var r = instancias[i].instantanea ? instancias[i].instantanea() : null;
            if (r) return r;
        }
        return null;
    }

    // «Otro nuevo» (2026-12-15): agrega la marca ?otroNuevo=1 a la URL del Nuevo (relativa al sitio -> devuelve relativa).
    function urlConMarcaOtroNuevo(url) {
        try {
            var destino = new URL(url, window.location.origin);
            destino.searchParams.set(PARAM_OTRO_NUEVO, '1');
            return destino.pathname + destino.search + destino.hash;
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo armar la url de «Otro nuevo»', err);
            return url + (url.indexOf('?') >= 0 ? '&' : '?') + PARAM_OTRO_NUEVO + '=1';
        }
    }

    // Texto del aviso de «Otro nuevo». Funcion pura (con tests). d = {singular, cantLineas, etiqueta, enVentana}.
    function textosOtroNuevo(d) {
        var donde = d.enVentana ? 'en otra ventana independiente' : 'en una pestaña aparte';
        var quien = d.etiqueta ? d.etiqueta + ', ' : '';
        var actual = d.cantLineas > 0
            ? 'Este (' + quien + textoLineas(d.cantLineas) + ') sigue abierto acá con lo que cargaste.'
            : 'Este sigue abierto acá.';
        return {
            titulo: 'Vas a abrir otro ' + d.singular + ' nuevo',
            mensajes: [
                'Se abre ' + donde + ', vacío. ' + actual,
                'Son dos cargas distintas: guardá cada una por separado.'
            ]
        };
    }

    // API de pagina para el boton «Otro nuevo» de la barra (pantalla-trabajo.js). Muestra el aviso y resuelve {url, enVentana} si el usuario
    // elige «Abrir otro»; null si cancela o si esta pantalla no es un Nuevo activo que sepa abrir otro (edicion, ya cedido, sin url).
    // El que llama abre la pestaña/ventana: ahi viven el tamaño y el nombre de las ventanas.
    function pedirOtroNuevo() {
        var datos = null;
        for (var i = 0; i < instancias.length && !datos; i++) {
            datos = instancias[i].datosOtroNuevo ? instancias[i].datosOtroNuevo() : null;
        }
        if (!datos) return Promise.resolve(null);
        if (!window.Swal || typeof window.Swal.fire !== 'function') {
            console.warn('[DocumentoAbierto] SweetAlert no disponible, no se puede avisar de «Otro nuevo»');
            return Promise.resolve(null);
        }
        var enVentana = document.documentElement.classList.contains('modo-ventana') && (window.name || '').indexOf(PREFIJO_FRAME_PANEL) !== 0;
        var textos = textosOtroNuevo({ singular: datos.singular, cantLineas: datos.cantLineas, etiqueta: datos.etiqueta, enVentana: enVentana });
        var contenido = document.createElement('div');
        contenido.style.cssText = 'text-align:left;font-size:0.9rem;';
        textos.mensajes.forEach(function (texto) {
            var p = document.createElement('p');
            p.textContent = texto;   // la etiqueta sale de campos de la pantalla: siempre textContent
            contenido.appendChild(p);
        });
        return window.Swal.fire({
            icon: 'warning',
            title: textos.titulo,
            html: contenido,
            showCancelButton: true,
            confirmButtonText: 'Abrir otro',
            cancelButtonText: 'Cancelar'
            // Sin focusCancel: swal-single-confirm.js (regla global del sistema, 2026-09-10) hace que Enter confirme todo aviso con boton OK
            // sin importar donde este el foco, asi que no serviria para que Enter no abra.
        }).then(function (r) {
            return r.isConfirmed ? { url: urlConMarcaOtroNuevo(datos.url), enVentana: enVentana } : null;
        });
    }

    // Convierte una foto (ver instantanea) en un traspaso listo para cargar: guarda su paquete bajo una clave NUEVA (vigencia de 10 minutos desde ahora) y
    // devuelve {clave, urlCon(url), descartar()}; la pantalla que cargue esa url con la marca lo aplica una sola vez, como cualquier traspaso. null si no se pudo.
    function crearTraspasoDeFoto(foto) {
        if (!foto || !foto.modulo || foto.paquete === null || foto.paquete === undefined) return null;
        return guardarTraspaso(String(foto.modulo), String(foto.idUsuario || 0), String(foto.grupo || ''), foto.paquete, function () { /* no hay pagina que soltar */ });
    }

    // Guarda el paquete en localStorage y devuelve {clave, urlCon, ceder, descartar} (null si no se pudo guardar). Lo usan los Nuevo de
    // crear() y los formularios simples de registrarTraspasoFormulario(). cederFn se llama justo antes de irse.
    function guardarTraspaso(modulo, idUsuario, grupo, paquete, cederFn) {
        limpiarTraspasosViejos();
        var clave = PREFIJO_TRASPASO + Date.now() + '-' + Math.random().toString(36).slice(2, 8);
        try {
            window.localStorage.setItem(clave, JSON.stringify({ v: 1, modulo: modulo, idUsuario: idUsuario, grupo: grupo, paquete: paquete }));
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo guardar el traspaso (localStorage)', err);
            return null;
        }
        return {
            clave: clave,
            urlCon: function (url) { return urlConTraspaso(url, clave); },
            ceder: cederFn,
            descartar: function () {
                try { window.localStorage.removeItem(clave); } catch (err) { console.warn('[DocumentoAbierto] no se pudo descartar el traspaso', err); }
            }
        };
    }

    // ---- Traspaso de FORMULARIOS simples (2026-11-21, Personas) ----
    // Pantallas de alta sin DocumentoAbierto (sin borrador en servidor, sin aviso de otra pestaña) cuyo estado es solo el valor de sus campos.
    // cfg: {modulo, idUsuario, formSelector, esAlta(), excluir:[nombres de campo que NO viajan]}. Viaja el valor de cada campo con name
    // (texto, numero, email, textarea, select, checkbox, radio); NO viajan hidden, password, file ni el token antiforgery (el token es de cada
    // carga de pagina y una clave no debe quedar en localStorage). Al llegar con ?traspasoDoc= se vuelven a poner y se dispara input/change para
    // que cada pantalla recalcule lo suyo. Solo altas: una edicion se vuelve a cargar del servidor con su id y no se pisa.
    var TIPOS_QUE_NO_VIAJAN = { hidden: 1, password: 1, file: 1, submit: 1, button: 1, reset: 1, image: 1 };

    function camposDelFormulario(form, excluir) {
        var lista = [];
        for (var i = 0; i < form.elements.length; i++) {
            var el = form.elements[i];
            var nombre = el.name;
            if (!nombre || nombre === '__RequestVerificationToken' || excluir.indexOf(nombre) !== -1) continue;
            var tipo = (el.type || '').toLowerCase();
            if (TIPOS_QUE_NO_VIAJAN[tipo] || el.tagName === 'FIELDSET' || el.tagName === 'BUTTON') continue;
            lista.push(el);
        }
        return lista;
    }

    // Aviso de «ya tenés un ... nuevo abierto» (2026-11-21, docs/DECISIONS.md): de los documentos abiertos en otras pestañas, paneles o
    // ventanas separa los Nuevo VACIOS que se pueden cerrar solos (sin lineas, que soportan acciones —version nueva de este script— y que no
    // son una carga del POS, que se maneja desde su barra) del resto, que se muestra en el aviso. Funcion pura (con tests).
    function separarAbiertos(abiertos) {
        var cerrables = [];
        var resto = [];
        (abiertos || []).forEach(function (m) {
            if (m && m.tipo === 'nuevo' && !(m.cantLineas > 0) && !!m.lugar && !m.enPos) cerrables.push(m);
            else resto.push(m);
        });
        return { cerrables: cerrables, resto: resto };
    }

    // Registro generico (2026-11-21, Compras): una pantalla de alta con estado propio registra sus propios ganchos.
    // cfg: {modulo, idUsuario, esAlta(), obtenerPaquete() -> objeto serializable, aplicarPaquete(paquete) -> cuantos cambios hizo (o undefined: se
    // avisa igual), alCeder() (opcional: soltar borradores/guardas justo antes de irse)}. Mismo viaje y mismas reglas que el de formularios.
    function registrarTraspaso(cfg) {
        var modulo = String(cfg.modulo || '');
        var idUsuario = String(cfg.idUsuario || 0);
        if (!modulo || typeof cfg.obtenerPaquete !== 'function' || typeof cfg.aplicarPaquete !== 'function') return;

        // Paquete de lo cargado, o null si es una edicion (no viaja: se vuelve a cargar del servidor) o no se pudo armar.
        function armarPaquete() {
            if (typeof cfg.esAlta === 'function' && !cfg.esAlta()) return null;
            var paquete;
            try {
                paquete = JSON.parse(JSON.stringify(cfg.obtenerPaquete()));
            } catch (err) {
                console.error('[DocumentoAbierto] no se pudo armar el paquete para el traspaso', err);
                return null;
            }
            return paquete === undefined ? null : paquete;
        }

        instancias.push({
            instantanea: function () {
                var paquete = armarPaquete();
                return paquete === null ? null : { modulo: modulo, idUsuario: idUsuario, grupo: '', paquete: paquete };
            },
            prepararTraspaso: function () {
                var paquete = armarPaquete();
                if (paquete === null) return null;
                return guardarTraspaso(modulo, idUsuario, '', paquete, function () {
                    try {
                        if (typeof cfg.alCeder === 'function') cfg.alCeder();
                    } catch (err) {
                        console.error('[DocumentoAbierto] fallo alCeder() del traspaso', err);
                    }
                });
            }
        });

        // Llegada: si la URL trae una marca valida de ESTE modulo y usuario, se aplica el paquete.
        var traspaso = consumirTraspasoUrl();
        if (!traspaso) return;
        if (traspaso.modulo !== modulo || String(traspaso.idUsuario) !== idUsuario) {
            console.warn('[DocumentoAbierto] el traspaso recibido es de otra pantalla o de otro usuario: se ignora');
            return;
        }
        try {
            var cambios = cfg.aplicarPaquete(traspaso.paquete);
            if (cambios !== 0 && window.Swal && typeof window.Swal.fire === 'function') {
                window.Swal.fire({ toast: true, position: 'top', icon: 'success', title: 'Seguís con lo que tenías cargado.', showConfirmButton: false, timer: 3000 });
            }
        } catch (err) {
            console.error('[DocumentoAbierto] no se pudo aplicar lo que llegó con el traspaso', err);
        }
    }

    function registrarTraspasoFormulario(cfg) {
        var excluir = cfg.excluir || [];
        var form = document.querySelector(cfg.formSelector);
        if (!form) return;

        function obtenerPaquete() {
            return camposDelFormulario(form, excluir).map(function (el, pos) {
                var tipo = (el.type || '').toLowerCase();
                return { nombre: el.name, pos: pos, tipo: tipo, valor: el.value, marcado: (tipo === 'checkbox' || tipo === 'radio') ? el.checked : null, deshabilitado: el.disabled };
            });
        }

        // Pone cada valor en el campo del mismo name y posicion; ignora lo que ya no existe. Devuelve cuantos campos cambio.
        function aplicarPaquete(paquete) {
            var campos = camposDelFormulario(form, excluir);
            var cambiados = 0;
            (paquete || []).forEach(function (guardado) {
                var el = campos[guardado.pos];
                if (!el || el.name !== guardado.nombre || el.disabled || el.readOnly) return;   // campo bloqueado en esta carga: no se pisa
                var tipo = (el.type || '').toLowerCase();
                var cambia = false;
                if (tipo === 'checkbox' || tipo === 'radio') {
                    if (el.checked !== !!guardado.marcado) { el.checked = !!guardado.marcado; cambia = true; }
                } else if (el.value !== String(guardado.valor)) {
                    el.value = String(guardado.valor);
                    cambia = true;
                }
                if (!cambia) return;
                cambiados++;
                el.dispatchEvent(new Event('input', { bubbles: true }));
                el.dispatchEvent(new Event('change', { bubbles: true }));
            });
            return cambiados;
        }

        registrarTraspaso({
            modulo: cfg.modulo, idUsuario: cfg.idUsuario, esAlta: cfg.esAlta,
            obtenerPaquete: obtenerPaquete, aplicarPaquete: aplicarPaquete
            // sin alCeder: un formulario simple no tiene borrador ni lock que soltar
        });
    }

    function crear(cfg) {
        var modulo = String(cfg.modulo || '');
        var idUsuario = String(cfg.idUsuario || 0);
        var grupo = String(cfg.grupo || '');
        var textos = cfg.textos || {};
        var singular = textos.singular || 'documento';
        var plural = textos.plural || (singular + 's');
        var urls = cfg.urls || {};

        var instanceId = nuevoId();          // identifica ESTA carga de pagina en los mensajes
        var claveInstancia = leerClaveInstancia();
        var estado = null;                   // {tipo:'nuevo'|'edicion', idRegistro, ts} mientras esta pestaña tiene un documento activo
        var liberadores = {};                // nombre de lock -> funcion que lo suelta
        var vivos = [];                      // claveInstancia de las pestañas vivas vistas en el ultimo descubrimiento
        var cedido = false;
        var abiertoEn = Date.now();          // cuando se cargo esta pagina: el cartel de otra pestaña muestra "desde las HH:MM"
        var temporizadorSenal = null;        // mientras esta pestaña titila por un "Señalar" de otra
        var escuchaCerrado = null;
        var escuchaEstoy = null;
        var escuchaTrabajo = null;
        var escuchaAcuse = null;
        var canal = null;

        try {
            if (window.BroadcastChannel) canal = new window.BroadcastChannel(NOMBRE_CANAL);
        } catch (err) {
            console.warn('[DocumentoAbierto] no se pudo abrir el BroadcastChannel', err);
        }
        if (!canal) console.warn('[DocumentoAbierto] sin BroadcastChannel: sin aviso de pestañas duplicadas');

        // ---- nombres de lock ----
        // El grupo (p.ej. la accion de Stock) solo separa los NUEVO: un registro existente se identifica por su id, sin importar el grupo.
        function prefijoLock() {
            return PREFIJO_LOCK + [modulo, idUsuario].map(encodeURIComponent).join('-') + '-';
        }
        function prefijoNuevo() { return prefijoLock() + 'g' + encodeURIComponent(grupo) + '-nuevo-'; }
        function nombreNuevo(id) { return prefijoNuevo() + id; }
        function nombreEdicion(idRegistro) { return prefijoLock() + 'edicion-' + idRegistro; }

        // Toma un lock y lo mantiene hasta soltarlo. esperar=false: si ya esta tomado responde false enseguida; esperar=true: espera
        // hasta ESPERA_LOCK_MS (la pestaña que cedio todavia lo esta soltando). Sin navigator.locks resuelve true (se trabaja sin lock).
        function tomarLock(nombre, esperar) {
            if (!window.navigator.locks) return Promise.resolve(true);
            return new Promise(function (resolve) {
                var opciones = { mode: 'exclusive' };
                var temporizador = null;
                if (esperar && window.AbortController) {
                    var control = new window.AbortController();
                    opciones.signal = control.signal;
                    temporizador = window.setTimeout(function () { control.abort(); }, ESPERA_LOCK_MS);
                } else {
                    opciones.ifAvailable = true;
                }
                var pedido = window.navigator.locks.request(nombre, opciones, function (lock) {
                    if (temporizador) window.clearTimeout(temporizador);
                    if (!lock) { resolve(false); return null; }
                    resolve(true);
                    // La promesa devuelta mantiene el lock; se resuelve al liberar.
                    return new Promise(function (soltar) { liberadores[nombre] = soltar; });
                });
                if (pedido && typeof pedido.catch === 'function') {
                    pedido.catch(function (err) {
                        if (temporizador) window.clearTimeout(temporizador);
                        if (!(err && err.name === 'AbortError')) console.warn('[DocumentoAbierto] fallo el lock', nombre, err);
                        resolve(false);
                    });
                }
            });
        }

        function soltarLock(nombre) {
            var soltar = liberadores[nombre];
            if (!soltar) return;
            delete liberadores[nombre];
            try { soltar(); } catch (err) { console.warn('[DocumentoAbierto] no se pudo soltar el lock', nombre, err); }
        }

        function soltarTodosLosLocks() {
            Object.keys(liberadores).forEach(soltarLock);
        }

        // Salida de la pagina (2026-11-19): se sueltan los locks sin esperar a que el navegador destruya la pestaña. Antes dependia de eso, y si
        // tardaba (o la pagina quedaba congelada en el cache de "atras/adelante") otra pestaña veia un lock sin dueño que contesta y avisaba
        // "una pestaña que no responde". `estado` se conserva: si el navegador RESTAURA la pagina del cache (pageshow persisted) se retoman.
        window.addEventListener('pagehide', function () {
            if (estado) soltarTodosLosLocks();
        });

        window.addEventListener('pageshow', function (ev) {
            if (!ev || !ev.persisted || !estado || cedido) return;
            var nombre = estado.tipo === 'edicion' ? nombreEdicion(estado.idRegistro) : nombreNuevo(instanceId);
            tomarLock(nombre, false).then(function (ok) {
                if (!ok) console.warn('[DocumentoAbierto] no se pudo retomar el lock al volver a la pagina', nombre);
            });
        });

        // Reintenta (hasta GRACIA_SIN_RESPONDER_MS) mientras haya locks de otras pestañas sin respuesta: en cada paso vuelve a mirar los locks y a
        // preguntar "quien". Un lock que se suelta (la otra pestaña se estaba yendo) o una pestaña lenta que por fin contesta ya no cuentan.
        // `contar(respuestas, ajenos)` devuelve cuantos locks siguen sin explicar. Resuelve { respuestas, ajenos } con lo ultimo visto.
        function reverificarSinResponder(contar, respuestas, ajenos) {
            var inicio = Date.now();
            function paso(resp, aj) {
                if (!contar(resp, aj) || Date.now() - inicio >= GRACIA_SIN_RESPONDER_MS) return Promise.resolve({ respuestas: resp, ajenos: aj });
                return new Promise(function (listo) { window.setTimeout(listo, PASO_GRACIA_MS); })
                    .then(function () { return locksAjenos(); })
                    .then(function (aj2) {
                        return descubrir().then(function (resp2) { return paso(resp2, aj2); });
                    });
            }
            return paso(respuestas, ajenos);
        }

        // Nombres de lock de este modulo/usuario/grupo tomados por OTRAS pestañas (los propios estan en `liberadores`).
        function locksAjenos() {
            if (!window.navigator.locks || typeof window.navigator.locks.query !== 'function') return Promise.resolve([]);
            return window.navigator.locks.query().then(function (r) {
                var prefijo = prefijoLock();
                return ((r && r.held) || []).map(function (h) { return h.name; }).filter(function (n) {
                    return typeof n === 'string' && n.indexOf(prefijo) === 0 && !liberadores[n];
                });
            }).catch(function (err) {
                console.warn('[DocumentoAbierto] no se pudo consultar los locks', err);
                return [];
            });
        }

        // ---- mensajes ----
        // Una pestaña con un Nuevo solo contesta a las de su mismo grupo; una con una edicion contesta a todas (se identifica por id).
        function debeContestar(m) {
            if (m.mod !== modulo || m.user !== idUsuario) return false;
            return estado.tipo === 'edicion' || m.grupo === grupo;
        }

        function resumenPropio() {
            try {
                return cfg.resumen ? (cfg.resumen() || {}) : {};
            } catch (err) {
                console.warn('[DocumentoAbierto] fallo resumen()', err);
                return {};
            }
        }

        function enviar(mensaje) {
            if (!canal) return;
            try {
                canal.postMessage(mensaje);
            } catch (err) {
                console.warn('[DocumentoAbierto] no se pudo enviar', mensaje && mensaje.t, err);
            }
        }

        if (canal) {
            canal.onmessage = function (ev) {
                var m = ev && ev.data;
                if (!m || typeof m !== 'object') return;
                if (m.t === 'quien') {
                    if (m.de === instanceId || !estado || !debeContestar(m)) return;
                    var r = resumenPropio();
                    var lugar = detectarLugar();
                    enviar({
                        t: 'estoy', a: m.de, de: instanceId, tipo: estado.tipo, idRegistro: estado.idRegistro, ts: estado.ts,
                        clave: claveInstancia, cantLineas: r.cantLineas || 0, etiqueta: r.etiqueta || '', detalle: r.detalle || '',
                        vistaPrevia: (r.vistaPrevia || []).slice(0, MAX_ITEMS_VISTA_PREVIA).map(String), masItems: r.masItems || 0,
                        abiertoEn: abiertoEn, lugar: lugar.texto, enPos: lugar.enPos, minimizada: lugar.minimizada,
                        compat: cfg.compatibilidad ? String(cfg.compatibilidad()) : ''
                    });
                } else if (m.t === 'estoy') {
                    if (m.a === instanceId && escuchaEstoy) escuchaEstoy(m);
                } else if (m.t === 'pedir') {
                    if (m.a === instanceId) atenderPedido(m);
                } else if (m.t === 'trabajo') {
                    if (m.a === instanceId && escuchaTrabajo) escuchaTrabajo(m);
                } else if (m.t === 'recibido') {
                    if (m.a === instanceId && escuchaAcuse) escuchaAcuse(m);
                } else if (m.t === 'senalar') {
                    if (m.a === instanceId) senalarEstaPestana();
                } else if (m.t === 'cerrar') {
                    if (m.a === instanceId) atenderCierre(m);
                } else if (m.t === 'cerrado') {
                    if (m.a === instanceId && escuchaCerrado) escuchaCerrado(m);
                }
            };
        }

        // Pregunta "quien" y junta las respuestas durante ESPERA_DESCUBRIR_MS.
        function descubrir() {
            return new Promise(function (resolve) {
                var respuestas = [];
                if (!canal) { resolve(respuestas); return; }
                escuchaEstoy = function (m) { respuestas.push(m); };
                enviar({ t: 'quien', de: instanceId, mod: modulo, user: idUsuario, grupo: grupo });
                window.setTimeout(function () {
                    escuchaEstoy = null;
                    vivos = respuestas.map(function (m) { return m.clave; });
                    // "Duplicar pestaña" copia el sessionStorage: si otra pestaña viva ya usa mi clave de instancia, se regenera.
                    if (vivos.indexOf(claveInstancia) !== -1) {
                        claveInstancia = nuevoId();
                        guardarClaveInstancia(claveInstancia);
                    }
                    resolve(respuestas);
                }, ESPERA_DESCUBRIR_MS);
            });
        }

        // cfg.compatibilidad() (opcional): solo se puede traer el trabajo de una pestaña con la misma "compatibilidad" (p.ej. el mismo
        // elaborado y modo en Ingreso rapido: no tiene sentido pasar la cantidad de un elaborado a otro).
        function puedeTraer(m) {
            return !cfg.compatibilidad || m.compat === String(cfg.compatibilidad());
        }

        function esAnterior(m) {
            if (!estado) return false;
            return m.ts < estado.ts || (m.ts === estado.ts && m.de < instanceId);
        }

        // ---- traspaso del trabajo ----
        // Lado B (pestaña actual): pide el trabajo a la pestaña `idOtra`. Resuelve el paquete o null si no contesto a tiempo.
        function pedirTrabajo(idOtra) {
            return new Promise(function (resolve) {
                var temporizador = window.setTimeout(function () { escuchaTrabajo = null; resolve(null); }, ESPERA_TRABAJO_MS);
                escuchaTrabajo = function (m) {
                    if (m.de !== idOtra) return;
                    window.clearTimeout(temporizador);
                    escuchaTrabajo = null;
                    resolve(m.paquete || {});
                };
                enviar({ t: 'pedir', a: idOtra, de: instanceId });
            });
        }

        // Lado A (la que entrega): manda su paquete y cede SOLO cuando B confirma que lo aplico; si B no contesta, A se queda con su
        // trabajo (en el peor caso queda duplicado, nunca perdido).
        function atenderPedido(m) {
            if (cedido || !estado) return;
            var paquete;
            try {
                paquete = JSON.parse(JSON.stringify(cfg.obtenerPaquete()));
            } catch (err) {
                console.error('[DocumentoAbierto] no se pudo armar el paquete para pasar el trabajo', err);
                return;
            }
            var solicitante = m.de;
            var temporizador = window.setTimeout(function () {
                escuchaAcuse = null;
                console.warn('[DocumentoAbierto] la otra pestaña no confirmo el traspaso: esta pestaña se queda con su trabajo');
            }, ESPERA_ACUSE_MS);
            escuchaAcuse = function (r) {
                if (r.de !== solicitante) return;
                window.clearTimeout(temporizador);
                escuchaAcuse = null;
                ceder();
            };
            enviar({ t: 'trabajo', a: solicitante, de: instanceId, paquete: paquete });
        }

        // sinCartel: la pagina se va enseguida (traspaso por URL), no hace falta taparla con el cartel de "pasó a otra pestaña".
        function ceder(sinCartel) {
            cedido = true;
            soltarTodosLosLocks();
            estado = null;
            try {
                if (cfg.alCeder) cfg.alCeder();
            } catch (err) {
                console.error('[DocumentoAbierto] fallo alCeder()', err);
            }
            if (!sinCartel) cerrarEstaPantalla();
        }

        // Esta pantalla entrego su trabajo a otra (2026-11-21): se cierra sola para que no queden ventanas sueltas. Segun donde vive:
        // carga del POS -> el cartel de siempre (el POS maneja sus cargas); panel de la pantalla dividida -> se cierra el panel; ventana
        // independiente o app instalada -> window.close(); pestaña normal -> el navegador no deja cerrarla por script: va al listado.
        function cerrarEstaPantalla() {
            var nombre = window.name || '';
            if (nombre.indexOf(PREFIJO_FRAME_POS) === 0) { mostrarCartelCedido(); return; }
            if (nombre.indexOf(PREFIJO_FRAME_PANEL) === 0) {
                try {
                    var padre = window.parent;
                    if (padre && padre.PantallaDividida && typeof padre.PantallaDividida.cerrarPanelDeVentana === 'function' &&
                        padre.PantallaDividida.cerrarPanelDeVentana(window)) return;
                } catch (err) {
                    console.warn('[DocumentoAbierto] no se pudo cerrar el panel desde la pantalla dividida', err);
                }
                irAlListado();
                return;
            }
            if (document.documentElement.classList.contains('modo-ventana')) {
                window.close();
                // Si el navegador no la dejo cerrar la pagina sigue viva: se la manda al listado.
                window.setTimeout(irAlListado, 300);
                return;
            }
            irAlListado();
        }

        // Traspaso por URL de ESTA instancia (ver prepararTraspaso de pagina): solo un Nuevo activo que sabe armar y aplicar su paquete.
        // Paquete de lo cargado del Nuevo activo, o null (no es un Nuevo activo que sepa armar y aplicar su paquete, o fallo).
        function paqueteDelNuevo() {
            if (cedido || !estado || estado.tipo !== 'nuevo' || typeof cfg.obtenerPaquete !== 'function' || typeof cfg.aplicarPaquete !== 'function') return null;
            try {
                return JSON.parse(JSON.stringify(cfg.obtenerPaquete()));
            } catch (err) {
                console.error('[DocumentoAbierto] no se pudo armar el paquete para el traspaso', err);
                return null;
            }
        }
        function prepararTraspasoPropio() {
            var paquete = paqueteDelNuevo();
            if (paquete === null || paquete === undefined) return null;
            return guardarTraspaso(modulo, idUsuario, grupo, paquete, function () { ceder(true); });
        }
        function instantaneaPropia() {
            var paquete = paqueteDelNuevo();
            return paquete === null || paquete === undefined ? null : { modulo: modulo, idUsuario: idUsuario, grupo: grupo, paquete: paquete };
        }
        // Datos para «Otro nuevo» (ver pedirOtroNuevo): solo un Nuevo activo. cfg.urlNuevo() (opcional) arma la URL con el estado actual de la pantalla
        // (Stock: la accion elegida, que se cambia sin tocar la URL); si no esta, urls.nuevo.
        function datosOtroNuevoPropio() {
            if (cedido || !estado || estado.tipo !== 'nuevo') return null;
            var url = typeof cfg.urlNuevo === 'function' ? cfg.urlNuevo() : urls.nuevo;
            if (!url) return null;
            var r = resumenPropio();
            return { url: url, singular: singular, cantLineas: r.cantLineas || 0, etiqueta: r.etiqueta || '' };
        }
        instancias.push({ prepararTraspaso: prepararTraspasoPropio, instantanea: instantaneaPropia, datosOtroNuevo: datosOtroNuevoPropio });

        // Aplica el traspaso que llego por la URL (ya leido). true si se aplico.
        function aplicarTraspasoRecibido(traspaso) {
            if (!traspaso) return false;
            // El grupo NO se compara: en Stock la accion se cambia en pantalla sin tocar la URL, y el paquete ya trae la accion elegida.
            if (traspaso.modulo !== modulo || String(traspaso.idUsuario) !== idUsuario) {
                console.warn('[DocumentoAbierto] el traspaso recibido es de otra pantalla o de otro usuario: se ignora');
                return false;
            }
            try {
                cfg.aplicarPaquete(traspaso.paquete);
            } catch (err) {
                console.error('[DocumentoAbierto] no se pudo aplicar lo que llegó con el traspaso', err);
                return false;
            }
            if (window.Swal && typeof window.Swal.fire === 'function') {
                window.Swal.fire({ toast: true, position: 'top', icon: 'success', title: 'Seguís con lo que tenías cargado.', showConfirmButton: false, timer: 3000 });
            }
            return true;
        }

        function mostrarCartelCedido() {
            var capa = document.createElement('div');
            capa.setAttribute('role', 'alertdialog');
            capa.style.cssText = 'position:fixed;inset:0;z-index:20000;display:flex;align-items:center;justify-content:center;padding:1rem;' +
                'background:var(--bs-body-bg,#fff);color:var(--bs-body-color,#212529);';
            var caja = document.createElement('div');
            caja.style.cssText = 'max-width:30rem;text-align:center;font-size:0.95rem;';
            var titulo = document.createElement('h5');
            titulo.textContent = 'Lo que tenías cargado pasó a otra pestaña';
            var texto = document.createElement('p');
            texto.textContent = 'Seguí trabajando en la otra pestaña o ventana. Esta ya no guarda nada.';
            var boton = document.createElement('button');
            boton.type = 'button';
            boton.className = 'btn btn-primary btn-sm';
            boton.textContent = 'Ir al listado';
            boton.addEventListener('click', function () { irAlListado(); });
            caja.appendChild(titulo);
            caja.appendChild(texto);
            caja.appendChild(boton);
            capa.appendChild(caja);
            document.body.appendChild(capa);
        }

        function irAlListado() {
            if (urls.listado) window.location.href = urls.listado;
        }

        // ---- lugar y acciones sobre otra pestaña ----
        // Donde vive ESTA pagina, en palabras del usuario, para que el cartel de la otra pestaña le diga donde buscarla. Una carga del POS
        // (menu Cargas) vive en un <iframe> cuyo nombre empieza con PREFIJO_FRAME_POS (pos-trabajos.js) y, minimizada, no se ve en ninguna pestaña.
        function detectarLugar() {
            var oculta = document.visibilityState === 'hidden';
            if ((window.name || '').indexOf(PREFIJO_FRAME_POS) === 0) {
                var marco = null;
                try { marco = window.frameElement; } catch (err) { marco = null; }   // sin acceso al marco: se asume minimizada
                var visible = !!(marco && marco.closest && marco.closest('.modal.show') && !marco.classList.contains('d-none'));
                return { texto: 'dentro del POS (menú Cargas)' + (visible ? '' : ', minimizada'), enPos: true, minimizada: !visible };
            }
            // Panel de la Pantalla dividida (2026-11-20): el aviso de otra pestaña debe decirle al usuario que mire sus paneles, no una pestaña.
            if ((window.name || '').indexOf(PREFIJO_FRAME_PANEL) === 0) {
                return { texto: 'un panel de la Pantalla dividida' + (oculta ? ' (en segundo plano)' : ''), enPos: false, minimizada: oculta };
            }
            var texto = 'pestaña del navegador';
            if (document.documentElement.classList.contains('modo-ventana')) {
                var instalada = !!(window.matchMedia && window.matchMedia('(display-mode: standalone)').matches) || window.navigator.standalone === true;
                texto = instalada ? 'app instalada' : 'ventana independiente';
            }
            return { texto: texto + (oculta ? ' (en segundo plano)' : ''), enPos: false, minimizada: oculta };
        }

        // "Señalar" del cartel de otra pestaña: hace titilar el titulo de esta (y muestra una cinta si se la mira) para encontrarla en la barra
        // de pestañas o de tareas. Se apaga sola a los DURACION_SENAL_MS o al tocar la cinta.
        function senalarEstaPestana() {
            if (temporizadorSenal) return;
            var tituloOriginal = document.title;
            var tituloAlterno = '▶ ACÁ · ' + tituloOriginal;
            var alterno = false;
            var cinta = document.createElement('div');
            cinta.setAttribute('role', 'status');
            cinta.style.cssText = 'position:fixed;top:0;left:0;right:0;z-index:20001;padding:.4rem .75rem;text-align:center;font-weight:600;' +
                'background:#ffc107;color:#212529;cursor:pointer;';
            cinta.textContent = 'Esta es la pantalla que te señaló el aviso de la otra pestaña. (Tocá acá para ocultar este cartel)';
            if (document.body) document.body.appendChild(cinta);
            var intervalo = window.setInterval(function () {
                alterno = !alterno;
                document.title = alterno ? tituloAlterno : tituloOriginal;
            }, 700);
            function terminar() {
                window.clearInterval(intervalo);
                window.clearTimeout(temporizadorSenal);
                temporizadorSenal = null;
                document.title = tituloOriginal;
                if (cinta.parentNode) cinta.parentNode.removeChild(cinta);
            }
            cinta.addEventListener('click', terminar);
            temporizadorSenal = window.setTimeout(terminar, DURACION_SENAL_MS);
        }

        // Lado B: pide a la pestaña `idOtra` que se cierre (vuelva al listado). Resuelve {ok} o null si no contesto a tiempo.
        function pedirCierre(idOtra) {
            return new Promise(function (resolve) {
                var temporizador = window.setTimeout(function () { escuchaCerrado = null; resolve(null); }, ESPERA_TRABAJO_MS);
                escuchaCerrado = function (m) {
                    if (m.de !== idOtra) return;
                    window.clearTimeout(temporizador);
                    escuchaCerrado = null;
                    resolve({ ok: !!m.ok });
                };
                enviar({ t: 'cerrar', a: idOtra, de: instanceId });
            });
        }

        // Lado A: otra pestaña pidio cerrar esta. Solo se acepta si es un Nuevo SIN lineas (se vuelve a comprobar aca, el cartel pudo
        // quedar viejo) y no es una carga del POS. Contesta primero y recien despues navega, para que el mensaje alcance a salir.
        function atenderCierre(m) {
            var puede = !!estado && estado.tipo === 'nuevo' && !cedido && (window.name || '').indexOf(PREFIJO_FRAME_POS) !== 0 &&
                (resumenPropio().cantLineas || 0) === 0;
            enviar({ t: 'cerrado', a: m.de, de: instanceId, ok: puede });
            if (!puede) return;
            cedido = true;
            soltarTodosLosLocks();
            estado = null;
            try {
                if (cfg.alCeder) cfg.alCeder();   // frena borradores y deja salir sin el aviso de "cambios sin guardar"
            } catch (err) {
                console.error('[DocumentoAbierto] fallo alCeder() al cerrar por pedido de otra pestaña', err);
            }
            window.setTimeout(cerrarEstaPantalla, 150);
        }

        // ---- avisos ----
        // Devuelve {accion:'traer', id}|{accion:'aparte'}|{accion:'listado'}|{accion:'cerrado'}.
        // o: {titulo, mensajes[], filas[{id, texto, sub, items, ayuda, acciones[{texto, titulo, clase, alClick(ctx)}]}], idTraer, textoTraer,
        //     textoAparte, permiteCerrar}. ctx = {nota(texto), ocupado(bool), quitarFila()}: si se quitan todas las filas, el cartel se cierra
        // como "cargar aparte" (ya no queda nada abierto que avisar).
        function preguntar(o) {
            return new Promise(function (resolve) {
                if (!window.Swal) {
                    console.warn('[DocumentoAbierto] SweetAlert no disponible, no se puede avisar');
                    resolve({ accion: 'cerrado' });
                    return;
                }
                var contenido = document.createElement('div');
                contenido.style.cssText = 'text-align:left;font-size:0.9rem;';
                (o.mensajes || []).forEach(function (texto) {
                    var p = document.createElement('p');
                    p.textContent = texto;
                    contenido.appendChild(p);
                });
                var elegido = null;
                var filasRestantes = (o.filas || []).length;

                function lineaDeTexto(caja, texto, estilo) {
                    if (!texto) return;
                    var linea = document.createElement('div');
                    linea.style.cssText = estilo;
                    linea.textContent = texto;
                    caja.appendChild(linea);
                }

                (o.filas || []).forEach(function (fila) {
                    var caja = document.createElement('div');
                    caja.style.cssText = 'border:1px solid var(--bs-border-color,#dee2e6);border-radius:.4rem;padding:.4rem .6rem;margin:.4rem 0;';
                    lineaDeTexto(caja, fila.texto, 'font-weight:600;');
                    lineaDeTexto(caja, fila.sub, 'font-size:.85em;opacity:.85;');
                    // Detalle de lo cargado (2026-11-19): mas grande y en negrita, sobre un fondo tenue con borde de color, para que se lea de un vistazo.
                    // Fondo azul translucido (no un color fijo ni --bs-tertiary-bg: en modo oscuro quedaba claro con texto claro) y color de texto heredado.
                    lineaDeTexto(caja, fila.items, 'font-size:1rem;font-weight:600;line-height:1.35;margin:.35rem 0;padding:.4rem .6rem;' +
                        'background:rgba(13,110,253,.13);border-left:4px solid #0d6efd;border-radius:.3rem;');
                    lineaDeTexto(caja, fila.ayuda, 'font-size:.85em;font-style:italic;');
                    var nota = document.createElement('div');
                    nota.style.cssText = 'font-size:.85em;color:var(--bs-primary,#0d6efd);';
                    caja.appendChild(nota);

                    var botones = document.createElement('div');
                    botones.style.cssText = 'display:flex;flex-wrap:wrap;gap:.4rem;margin-top:.3rem;';
                    var nuevoBoton = function (texto, clase) {
                        var boton = document.createElement('button');
                        boton.type = 'button';
                        boton.className = 'btn btn-sm ' + clase;
                        boton.textContent = texto;
                        botones.appendChild(boton);
                        return boton;
                    };
                    if (fila.id) {
                        nuevoBoton('Seguir con este acá', 'btn-primary').addEventListener('click', function () {
                            elegido = { accion: 'traer', id: fila.id };
                            window.Swal.close();
                        });
                    }
                    var ctx = {
                        nota: function (texto) { nota.textContent = texto || ''; },
                        ocupado: function (valor) {
                            Array.prototype.forEach.call(botones.querySelectorAll('button'), function (b) { b.disabled = !!valor; });
                        },
                        quitarFila: function () {
                            if (caja.parentNode) caja.parentNode.removeChild(caja);
                            filasRestantes--;
                            if (filasRestantes <= 0) {
                                elegido = { accion: 'aparte' };
                                window.Swal.close();
                            }
                        }
                    };
                    (fila.acciones || []).forEach(function (accion) {
                        var boton = nuevoBoton(accion.texto, accion.clase || 'btn-outline-secondary');
                        if (accion.titulo) boton.title = accion.titulo;
                        boton.addEventListener('click', function () { accion.alClick(ctx); });
                    });
                    if (botones.childNodes.length) caja.appendChild(botones);
                    contenido.appendChild(caja);
                });
                window.Swal.fire({
                    icon: 'warning',
                    title: o.titulo,
                    html: contenido,
                    width: (o.filas || []).length ? '42rem' : undefined,
                    showConfirmButton: !!o.idTraer,
                    confirmButtonText: o.textoTraer || 'Seguir con ese acá',
                    showDenyButton: true,
                    denyButtonText: o.textoAparte,
                    denyButtonColor: '#198754',   // el rojo por defecto de "deny" sugiere algo peligroso y "cargar aparte" no lo es
                    showCancelButton: true,
                    cancelButtonText: 'Volver al listado',
                    allowOutsideClick: !!o.permiteCerrar,
                    allowEscapeKey: !!o.permiteCerrar
                }).then(function (r) {
                    if (elegido) resolve(elegido);
                    else if (r.isConfirmed) resolve({ accion: 'traer', id: o.idTraer });
                    else if (r.isDenied) resolve({ accion: 'aparte' });
                    else if (r.dismiss === window.Swal.DismissReason.cancel) resolve({ accion: 'listado' });
                    else resolve({ accion: 'cerrado' });
                });
            });
        }

        function avisoSimple(titulo, texto) {
            if (!window.Swal) return Promise.resolve();
            return window.Swal.fire({ icon: 'info', title: titulo, text: texto });
        }

        // Pide el trabajo a la pestaña `idOtra`, lo aplica y confirma. Resuelve true si pasó.
        function traerDe(idOtra) {
            return pedirTrabajo(idOtra).then(function (paquete) {
                if (!paquete) return false;
                try {
                    cfg.aplicarPaquete(paquete);
                } catch (err) {
                    console.error('[DocumentoAbierto] no se pudo aplicar el trabajo recibido', err);
                    return false;
                }
                enviar({ t: 'recibido', a: idOtra, de: instanceId });
                return true;
            });
        }

        // ---- API: Nuevo ----
        // opciones.sinAviso: solo se registra (p.ej. llega desde "Abrir en ventana", donde la otra pestaña ya se esta yendo).
        // Resuelve {accion:'seguir'|'traido'|'listado'}.
        function anunciarNuevo(opciones) {
            opciones = opciones || {};
            cedido = false;
            estado = { tipo: 'nuevo', idRegistro: 0, ts: Date.now() };
            // "Abrir en ventana" marca la URL de la ventana nueva (pantalla-trabajo.js): la pestaña de origen se esta yendo, no corresponde
            // avisar de ella. Igual se descubren las pestañas vivas (para no adoptar el borrador local de una que sigue abierta).
            var vieneDeVentana = consumirMarcaDesdeVentana();
            // Traspaso por URL (pantalla dividida / ventana independiente): la pagina de origen ya se fue; se aplica lo que dejo y no se avisa.
            var traspaso = typeof cfg.aplicarPaquete === 'function' ? consumirTraspasoUrl() : null;
            return tomarLock(nombreNuevo(instanceId), false).then(function () {
                if (aplicarTraspasoRecibido(traspaso)) return { accion: 'traido' };
                if (opciones.sinAviso) return { accion: 'seguir' };
                return locksAjenos().then(function (ajenos) {
                    return descubrir().then(function (respuestas) {
                        if (vieneDeVentana) return { accion: 'seguir' };
                        // Un lock sin respuesta se reverifica unos instantes antes de avisar (puede ser una pestaña que se esta yendo o lenta).
                        return reverificarSinResponder(function (resp, aj) { return locksNuevoSinResponder(resp, aj).length; }, respuestas, ajenos)
                            .then(function (r) { return evaluarNuevo(r.respuestas, r.ajenos); });
                    });
                });
            });
        }

        // Texto del grupo para los titulos (p.ej. " con la acción «Egreso Stock»"); vacio si la pantalla no lo informa.
        function sufijoGrupo() {
            if (!textos.rotuloGrupo) return '';
            // etiquetaGrupo() da el nombre con sus mayusculas originales (el grupo se compara en minusculas).
            return ' ' + textos.rotuloGrupo.replace('{grupo}', cfg.etiquetaGrupo ? cfg.etiquetaGrupo() : grupo);
        }

        // Una fila del cartel por cada documento abierto en otra pestaña/ventana: que es, donde esta, desde cuando y que tiene cargado,
        // con "Traer este" / "Señalar" / "Cerrar" segun corresponda. Los textos vienen de otra pestaña: se pintan con textContent.
        function filaDeAbierto(m) {
            var esNuevoOtra = m.tipo === 'nuevo';
            var soportaAcciones = !!m.lugar;   // una pestaña con la version vieja de este script no entiende "senalar" ni "cerrar"
            var vacio = !(m.cantLineas > 0);

            var partes = [esNuevoOtra ? 'Nuevo' : 'Edición #' + m.idRegistro];
            if (m.etiqueta) partes.push(m.etiqueta);
            partes.push(m.detalle || (vacio ? 'vacío' : textoLineas(m.cantLineas) + (m.cantLineas === 1 ? ' cargada' : ' cargadas')));

            var items = (m.vistaPrevia || []).join(' · ');
            if (items && m.masItems > 0) items += ' · y ' + m.masItems + ' más';

            var acciones = [];
            // 2026-11-21: un Nuevo con carga se resuelve con «Seguir con este acá» (trae lo cargado y la otra pantalla se cierra sola), sin
            // «Señalar» ni «Cerrar». «Señalar» queda solo para las EDICIONES abiertas (modoLista de Elaborados): no se pueden traer y es la unica
            // forma de encontrarlas. Una carga dentro del POS no tiene pestaña que titilar: se vuelve a ella desde la barra del POS.
            if (soportaAcciones && !m.enPos && !esNuevoOtra) {
                acciones.push({
                    texto: 'Señalar',
                    titulo: 'Hace titilar el título de esa pestaña o ventana para que la encuentres',
                    clase: 'btn-outline-secondary',
                    alClick: function (ctx) {
                        enviar({ t: 'senalar', a: m.de, de: instanceId });
                        ctx.nota('Señalada: mirá la barra de pestañas o la de tareas, titila unos segundos.');
                    }
                });
            }

            return {
                // "Traer este": solo un Nuevo con algo cargado y compatible (una edicion tiene su propio id y no cabe en un formulario nuevo).
                id: esNuevoOtra && !vacio && puedeTraer(m) ? m.de : null,
                texto: partes.join(' · '),
                sub: [m.lugar || 'otra pestaña o ventana', m.abiertoEn ? textoApertura(m.abiertoEn) : ''].filter(Boolean).join(' · '),
                items: items,
                ayuda: m.enPos ? 'Para volver a ella: botón amarillo «… en curso» de la barra del POS (menú Cargas).' : '',
                acciones: acciones
            };
        }

        // Locks de Nuevo que ninguna respuesta explica = pestañas suspendidas que no contestan el canal.
        function locksNuevoSinResponder(respuestas, ajenos) {
            return ajenos.filter(function (nombre) {
                var pref = prefijoNuevo();
                if (nombre.indexOf(pref) !== 0) return false;
                var id = nombre.substring(pref.length);
                return !respuestas.some(function (m) { return m.de === id; });
            });
        }

        function evaluarNuevo(respuestas, ajenos) {
            // En modoLista (Elaborados) tambien se listan las ediciones abiertas, para que se vea TODO lo que hay abierto.
            var anteriores = respuestas.filter(function (m) { return (cfg.modoLista || m.tipo === 'nuevo') && esAnterior(m); });
            var sinResponder = locksNuevoSinResponder(respuestas, ajenos);
            if (!anteriores.length && !sinResponder.length) return Promise.resolve({ accion: 'seguir' });
            // Diagnostico (2026-11-19): si el cartel vuelve a salir sin que haya otra pestaña, esto dice que lock lo causo.
            if (sinResponder.length) console.warn('[DocumentoAbierto] lock(s) de otra pestaña sin respuesta tras ' + GRACIA_SIN_RESPONDER_MS + ' ms:', sinResponder);

            // 2026-11-21: un Nuevo VACIO abierto en otro lado se cierra solo, sin preguntar (de uno en uno: pedirCierre usa un solo "escucha").
            // Los que no contestan o ya tienen algo cargado siguen en el aviso.
            var partes = separarAbiertos(anteriores);
            var cerrados = 0;
            var sigueAbierto = [];
            var cadena = Promise.resolve();
            partes.cerrables.forEach(function (m) {
                cadena = cadena.then(function () {
                    return pedirCierre(m.de).then(function (r) {
                        if (r && r.ok) cerrados++;
                        else sigueAbierto.push(m);
                    });
                });
            });
            return cadena.then(function () {
                if (cerrados > 0 && window.Swal && typeof window.Swal.fire === 'function') {
                    window.Swal.fire({
                        toast: true, position: 'top', icon: 'info', showConfirmButton: false, timer: 3500,
                        title: cerrados === 1 ? 'Cerré el ' + singular + ' nuevo vacío que tenías abierto.' : 'Cerré ' + cerrados + ' ' + plural + ' nuevos vacíos que tenías abiertos.'
                    });
                }
                return avisarNuevosAbiertos(partes.resto.concat(sigueAbierto), sinResponder);
            });
        }

        // El aviso en si: 2 opciones claras (2026-11-21). «Seguir con ese acá» trae lo cargado y la otra pantalla se cierra sola; «Empezar uno nuevo»
        // deja la otra como esta. Resuelve igual que anunciarNuevo.
        function avisarNuevosAbiertos(anteriores, sinResponder) {
            var total = anteriores.length + sinResponder.length;
            if (!total) return Promise.resolve({ accion: 'seguir' });
            var titulo = (total === 1 ? 'Ya tenés un ' + singular + ' nuevo abierto' : 'Tenés ' + total + ' ' + plural + ' nuevos abiertos') + sufijoGrupo();
            var filas = anteriores.map(filaDeAbierto);
            sinResponder.forEach(function () {
                filas.push({
                    texto: 'Una pestaña que no responde',
                    sub: 'Puede estar suspendida por el navegador: no se puede traer su trabajo, buscala entre tus pestañas.',
                    acciones: []
                });
            });

            // Con UNA sola fila traible, «Seguir con ese acá» es el boton principal del aviso y la fila no lo repite; con varias, cada fila tiene el suyo.
            var traibles = filas.filter(function (f) { return !!f.id; });
            var idTraer = null;
            if (traibles.length === 1) {
                idTraer = traibles[0].id;
                traibles[0].id = null;
            }
            var mensajes = [(total === 1 ? 'Está abierto' : 'Están abiertos') + ' en otra pestaña, otra ventana o dentro del POS. Abajo ves dónde, desde cuándo y qué tiene cargado.'];
            mensajes.push(traibles.length
                ? '«Seguir con ' + (traibles.length === 1 ? 'ese' : 'uno de esos') + ' acá» trae lo cargado y la otra pantalla se cierra sola. «Empezar uno nuevo» deja todo como está.'
                : '«Empezar uno nuevo» deja todo como está, o volvé al listado.');

            return preguntar({
                titulo: titulo, mensajes: mensajes, filas: filas, idTraer: idTraer, textoAparte: 'Empezar uno nuevo'
            }).then(function (r) {
                if (r.accion === 'listado') { irAlListado(); return { accion: 'listado' }; }
                if (r.accion === 'traer') {
                    return traerDe(r.id).then(function (ok) {
                        if (ok) return { accion: 'traido' };
                        return avisoSimple('No se pudo traer', 'La otra pestaña no respondió. Podés seguir con un nuevo aparte.').then(function () { return { accion: 'seguir' }; });
                    });
                }
                return { accion: 'seguir' };
            });
        }

        // ---- API: edicion de un registro existente ----
        // Se llama al tocar "Modificar". Resuelve true si esta pestaña puede editar (libre, o trajo la edicion de la otra).
        function tomarEdicion(idRegistro) {
            cedido = false;
            estado = { tipo: 'edicion', idRegistro: idRegistro, ts: Date.now() };
            // Lock de ESTE registro tomado por otra pestaña que no contesta el canal.
            function edicionSinResponder(resp, aj) {
                return aj.indexOf(nombreEdicion(idRegistro)) !== -1 &&
                    !resp.some(function (m) { return m.tipo === 'edicion' && m.idRegistro === idRegistro; });
            }
            return locksAjenos().then(function (ajenos) {
                return descubrir().then(function (respuestasIniciales) {
                    // Se reverifica unos instantes antes de dar el lock por colgado (puede ser una pestaña que se esta yendo o lenta).
                    return reverificarSinResponder(function (resp, aj) { return edicionSinResponder(resp, aj) ? 1 : 0; }, respuestasIniciales, ajenos)
                        .then(function (r) { return { respuestas: r.respuestas, ajenos: r.ajenos }; });
                }).then(function (visto) {
                    var respuestas = visto.respuestas;
                    ajenos = visto.ajenos;
                    var anteriores = respuestas.filter(function (m) { return m.tipo === 'edicion' && m.idRegistro === idRegistro && esAnterior(m); });
                    var hayLockSinResponder = edicionSinResponder(respuestas, ajenos);
                    if (!anteriores.length && !hayLockSinResponder) {
                        return tomarLock(nombreEdicion(idRegistro), false).then(function (ok) {
                            if (ok) return true;
                            return conflictoEdicion([], true);   // otra pestaña lo tomo justo en el medio
                        });
                    }
                    return conflictoEdicion(anteriores, hayLockSinResponder);
                });
            }).then(function (puede) {
                if (!puede) { soltarTodosLosLocks(); estado = null; }
                return puede;
            });
        }

        function conflictoEdicion(anteriores) {
            var otra = anteriores[0] || null;
            var mensajes = [];
            if (otra) {
                mensajes.push('Otra pestaña o ventana lo tiene abierto para modificar (' + textoLineas(otra.cantLineas) + (otra.lugar ? ', ' + otra.lugar : '') + (otra.abiertoEn ? ', ' + textoApertura(otra.abiertoEn) : '') + ').');
                mensajes.push('Si lo modificás en las dos, la última que guarde pisa a la otra. Podés traer esa modificación a esta pestaña, cargar uno nuevo aparte o volver al listado.');
            } else {
                mensajes.push('Este ' + singular + ' está abierto para modificar en una pestaña que no responde (puede estar suspendida por el navegador). Buscala entre tus pestañas.');
                mensajes.push('Desde acá podés cargar uno nuevo aparte o volver al listado.');
            }
            return preguntar({
                titulo: 'Este ' + singular + ' ya se está modificando',
                mensajes: mensajes,
                idTraer: otra ? otra.de : null,
                textoTraer: 'Traer la modificación a esta pestaña',
                textoAparte: 'Cargar uno nuevo aparte',
                permiteCerrar: true
            }).then(function (r) {
                if (r.accion === 'listado') { irAlListado(); return false; }
                if (r.accion === 'aparte') {
                    if (urls.nuevo) window.location.href = urls.nuevo;
                    return false;
                }
                if (r.accion === 'traer') {
                    return traerDe(r.id).then(function (ok) {
                        if (!ok) {
                            return avisoSimple('No se pudo traer', 'La otra pestaña no respondió.').then(function () { return false; });
                        }
                        // La pestaña que cedio suelta su lock al recibir el "recibido": se espera para tomarlo.
                        return tomarLock(nombreEdicion(estado.idRegistro), true).then(function (tomado) {
                            if (!tomado) console.warn('[DocumentoAbierto] no se pudo tomar el lock tras el traspaso; se sigue sin lock');
                            return true;
                        });
                    });
                }
                return false;   // cerro el aviso: la pestaña queda en solo lectura
            });
        }

        // Un Nuevo que se guardo pasa a ser la edicion de ese id (p.ej. "Imprimir" y quedarse en la pantalla).
        function convertirAEdicion(idRegistro) {
            if (!estado) return Promise.resolve(false);
            soltarTodosLosLocks();
            estado = { tipo: 'edicion', idRegistro: idRegistro, ts: estado.ts };
            return tomarLock(nombreEdicion(idRegistro), false);
        }

        function liberar() {
            soltarTodosLosLocks();
            estado = null;
        }

        // El grupo de un Nuevo ya registrado cambio (p.ej. se cambio la accion de Stock): se re-registra en el grupo nuevo y se vuelve a
        // chequear si ya hay otros Nuevo de ese grupo. Resuelve igual que anunciarNuevo. Si no es un Nuevo (o no cambio) no hace nada.
        function cambiarGrupo(nuevoGrupo) {
            nuevoGrupo = String(nuevoGrupo || '');
            if (nuevoGrupo === grupo || !estado || estado.tipo !== 'nuevo') {
                grupo = nuevoGrupo;
                return Promise.resolve({ accion: 'seguir' });
            }
            soltarTodosLosLocks();
            grupo = nuevoGrupo;
            return anunciarNuevo();
        }

        // ---- borrador local por pestaña ----
        // Clave del borrador local de ESTA pestaña: dos Nuevo abiertos ya no comparten (ni se pisan) la misma clave.
        function claveBorradorLocal(base) {
            return base + '_' + claveInstancia;
        }

        // Pasa a la clave de esta pestaña el borrador local mas reciente que dejo una pestaña que ya no existe (o el de la version vieja
        // sin sufijo). Devuelve true si habia uno. Los drafts guardan `guardadoEn` (ms) para elegir el mas reciente.
        function adoptarBorradorHuerfano(base) {
            try {
                var propia = claveBorradorLocal(base);
                var mejor = null;
                var mejorTs = -1;
                for (var i = 0; i < window.localStorage.length; i++) {
                    var k = window.localStorage.key(i);
                    if (!k || k === propia) continue;
                    if (k !== base && k.indexOf(base + '_') !== 0) continue;
                    var sufijo = k === base ? '' : k.substring(base.length + 1);
                    if (sufijo && (sufijo === claveInstancia || vivos.indexOf(sufijo) !== -1)) continue;   // de una pestaña viva
                    var ts = 0;
                    try { ts = (JSON.parse(window.localStorage.getItem(k)) || {}).guardadoEn || 0; } catch (err) { ts = 0; }
                    if (ts > mejorTs) { mejorTs = ts; mejor = k; }
                }
                if (!mejor) return false;
                window.localStorage.setItem(propia, window.localStorage.getItem(mejor));
                window.localStorage.removeItem(mejor);
                return true;
            } catch (err) {
                console.warn('[DocumentoAbierto] no se pudo adoptar el borrador huerfano', err);
                return false;
            }
        }

        return {
            anunciarNuevo: anunciarNuevo,
            tomarEdicion: tomarEdicion,
            convertirAEdicion: convertirAEdicion,
            liberar: liberar,
            cambiarGrupo: cambiarGrupo,
            claveBorradorLocal: claveBorradorLocal,
            adoptarBorradorHuerfano: adoptarBorradorHuerfano,
            instanceId: function () { return instanceId; }
        };
    }

    window.DocumentoAbierto = { crear: crear, vistaPrevia: vistaPrevia, formatoKg: formatoKg, prepararTraspaso: prepararTraspaso, instantanea: instantanea, crearTraspasoDeFoto: crearTraspasoDeFoto, registrarTraspasoFormulario: registrarTraspasoFormulario, registrarTraspaso: registrarTraspaso, pedirOtroNuevo: pedirOtroNuevo, _separarAbiertos: separarAbiertos, _textosOtroNuevo: textosOtroNuevo, _urlConMarcaOtroNuevo: urlConMarcaOtroNuevo };
})(window, document);
