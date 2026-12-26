/*
 * POS sin conexion, lado CON CONEXION (2026-11-27). Se carga desde Views/Shared/_PosOffline.cshtml en cualquier
 * pantalla con sesion iniciada (diseños _Layout y _LayoutPOS):
 *  - registra el service worker (sw-pos.js) que despues muestra la pagina offline si el servidor no responde;
 *  - PREPARA la PC (catalogo y usuarios; renueva su vigencia) apenas alguien inicia sesion, al cambiar de sucursal y
 *    cada PosOffline:MinutosRefrescoCatalogo mientras haya una pantalla abierta;
 *  - sube la cola de operaciones hechas sin conexion (al abrir y cada vez que vuelve la red);
 *  - en el POS ademas muestra el indicador (#posOfflineEstado, dentro del panel de la balanza) y, si se corta la red, la
 *    banda con "Seguir vendiendo sin conexión" (no saca al cajero solo).
 *  - deja en sessionStorage el RELEVO (quien opera en esta pestaña): la pagina sin conexion sigue con ese usuario sin
 *    pedirlo (2026-11-27). Es de la pestaña: una ventana nueva o el navegador recien abierto lo vuelven a pedir.
 *  - al pasar a sin conexion con una venta en curso, la lleva (pos-offline-traspaso.js) con su mismo clientId y limpia el
 *    carrito del POS normal; si algo cambia (cliente, descuentos, Cta. Cte., productos sin precio guardado) pregunta antes.
 *    window.PosOfflineOnline.pasarASinConexion() lo usa tambien forma-pago.js cuando Finalizar no llega al servidor.
 *  - avisa cada PosOffline:MinutosContacto que esta PC sigue ahi y, en el POS, anota los ratos sin conexion (2026-12-26,
 *    pos-offline-cortes.js): el servidor nota si la PC perdio sus datos y el cierre de caja muestra el tiempo sin conexion.
 * Sin HTTPS valido (contexto no seguro) no hace nada: el navegador no permite trabajar sin conexion y no se guardan claves.
 */
(function (window, document) {
    'use strict';

    var Db = window.PosOfflineDb;
    var Red = window.PosOfflineRed;
    var Sync = window.PosOfflineSync;
    var datos = document.getElementById('posOfflineDatos');
    if (!datos || !Db || !Red || !Sync) return;

    var SEGUNDOS_CHEQUEO_RED = 30;
    // Mientras hay corte se mira mas seguido, para avisar y liberar el guardado apenas vuelve.
    // 2 s (2026-12-25): el ping es un archivo estatico chico; con 5 s la banda tardaba en irse cuando volvia la conexion.
    var SEGUNDOS_CHEQUEO_CORTE = 2;
    var MINUTOS_REFRESCO_DEFAULT = 10;
    // Cada cuanto se mira si ya toca volver a preparar la PC.
    var SEGUNDOS_REVISION = 60;

    var indicador = document.getElementById('posOfflineEstado');
    var avisoCorte = document.getElementById('posOfflineCorte');
    if (!window.isSecureContext || !('serviceWorker' in navigator) || !window.indexedDB) {
        if (indicador) indicador.hidden = true;
        return;
    }

    // Identifica el inicio de sesion (usuario, sucursal y momento): si cambia, hay que preparar la PC enseguida.
    var login = datos.getAttribute('data-login') || '';
    var posInstanceId = datos.getAttribute('data-pos-instance') || '';
    var config = { minutosRefrescoCatalogo: MINUTOS_REFRESCO_DEFAULT, segundosTimeoutPing: 4, urlChequeoInternet: '' };
    var preparado = false;
    var enPanel = false;

    function setEstado(texto, clase) {
        if (!indicador) return;
        indicador.querySelector('[data-texto]').textContent = texto;
        indicador.title = texto;
        indicador.className = 'pos-offline-estado ' + (clase || '') + (enPanel ? ' en-panel' : '');
    }

    // Mueve el indicador y el resultado al panel de la balanza (lugar propio, sin tapar el POS).
    function ubicarEnPanel() {
        var panel = document.querySelector('.pos-balanza-card');
        if (!panel || !indicador) return;
        enPanel = true;
        panel.appendChild(indicador);
        indicador.classList.add('en-panel');
        var resultado = document.getElementById('posOfflineResultado');
        if (resultado) { panel.appendChild(resultado); resultado.classList.add('en-panel'); }
    }

    function irOffline() {
        window.location.href = Red.base() + 'Ventas/POS?modo=offline';
    }

    // ---------------------------------------------------------------- relevo del usuario

    var CLAVE_RELEVO = 'carnisys-pos-offline-relevo';

    // Quien opera: en el POS, el vendedor del POS (con la cuenta compartida de produccion es otro que el de la sesion);
    // en el resto, el usuario de la sesion. data-login = "idUsuario|idSucursal|momento del login".
    function operadorActual() {
        var partes = login.split('|');
        var idUsuario = Number(partes[0]) || 0;
        var idSucursal = Number(partes[1]) || 0;
        if (window.POSDraft && typeof window.POSDraft.snapshot === 'function') {
            var snap = window.POSDraft.snapshot();
            if (Number(snap.idUsuarioPOS) > 0) idUsuario = Number(snap.idUsuarioPOS);
            if (Number(snap.idSucursalPOS) > 0) idSucursal = Number(snap.idSucursalPOS);
        }
        return { idUsuario: idUsuario, idSucursal: idSucursal };
    }

    function escribirRelevo() {
        var operador = operadorActual();
        if (!(operador.idUsuario > 0)) return;
        try {
            window.sessionStorage.setItem(CLAVE_RELEVO, JSON.stringify({ idUsuario: operador.idUsuario, idSucursal: operador.idSucursal, login: login, visto: Date.now() }));
        } catch (e) {
            console.warn('POS sin conexión: no se pudo guardar quién opera en esta pestaña', e);
        }
    }

    // ---------------------------------------------------------------- venta en curso -> sin conexion

    function lineasActivasPos() {
        var lineas = (window.POSState && window.POSState.getLineas && window.POSState.getLineas()) || [];
        return lineas.filter(function (l) { return !!l && !(l.anulado === true || l.anulado === 1 || l.anulado === '1' || l.anulado === 'true'); });
    }

    function dinero(n) {
        return '$ ' + Number(n || 0).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    // Deja el POS normal sin la venta (ya va a la pagina sin conexion) y sin el aviso de "venta en curso" al salir.
    // Primero se vacian las lineas en memoria: si no, al irse de la pagina el POS vuelve a guardar el carrito (con un
    // clientId NUEVO, porque clear() lo reinicia) y al volver se ofreceria como otra venta (visto en la prueba 2026-11-27).
    function soltarVentaPos() {
        window.PosNavegandoInternoPOS = true;
        if (typeof window.desactivarAvisoSalidaPOS === 'function') window.desactivarAvisoSalidaPOS();
        if (window.POSState && typeof window.POSState.setLineas === 'function') window.POSState.setLineas([]);
        if (window.POSDraft && typeof window.POSDraft.clear === 'function') window.POSDraft.clear();
    }

    // Pregunta con SweetAlert (la del POS normal ya cargada); sin la libreria, el dialogo del navegador.
    // Resuelve 'pasar' | 'cero' | 'cancelar'.
    function preguntarTraspaso(conversion) {
        var sinLineas = conversion.cantActivas === 0;
        var titulo = sinLineas ? 'La venta no se puede pasar' : 'Antes de pasar la venta';
        var puntos = conversion.avisos.slice();
        if (!sinLineas) puntos.push('Total en efectivo sin conexión: ' + dinero(conversion.totalEfectivo) + '.');
        if (!window.Swal) {
            if (sinLineas) return Promise.resolve(window.confirm(titulo + '\n' + puntos.join('\n') + '\n¿Empezar de cero sin conexión?') ? 'cero' : 'cancelar');
            return Promise.resolve(window.confirm(titulo + '\n' + puntos.join('\n') + '\n¿Pasarla igual?') ? 'pasar' : 'cancelar');
        }
        var lista = document.createElement('ul');
        lista.style.textAlign = 'left';
        puntos.forEach(function (p) { var li = document.createElement('li'); li.textContent = p; lista.appendChild(li); });
        return window.Swal.fire({
            icon: 'warning',
            title: titulo,
            html: lista,
            showConfirmButton: !sinLineas,
            confirmButtonText: 'Pasarla igual',
            showDenyButton: true,
            denyButtonText: 'Empezar de cero',
            showCancelButton: true,
            cancelButtonText: 'Cancelar'
        }).then(function (r) { return r.isConfirmed ? 'pasar' : (r.isDenied ? 'cero' : 'cancelar'); });
    }

    // Pasa a la pagina sin conexion. Con una venta en curso en el POS, la lleva (mismo clientId: si en realidad ya se
    // habia guardado, el servidor no la duplica al subirla). Si no hay datos sin conexion guardados, solo navega.
    function pasarASinConexion() {
        escribirRelevo();
        var activas = lineasActivasPos();
        if (!activas.length || !window.POSDraft || !window.PosOfflineTraspaso) { irOffline(); return Promise.resolve(); }
        var snap = window.POSDraft.snapshot();
        return Db.leer('catalogo').then(function (catalogo) {
            if (!catalogo) { irOffline(); return; }
            var conversion = window.PosOfflineTraspaso.convertir(snap, catalogo);
            var decision = conversion.avisos.length || !conversion.cantActivas ? preguntarTraspaso(conversion) : Promise.resolve('pasar');
            return decision.then(function (d) {
                if (d === 'cancelar') return;
                if (d === 'cero') { soltarVentaPos(); irOffline(); return; }
                var traspaso = {
                    clientId: conversion.clientId,
                    idUsuario: Number(snap.idUsuarioPOS) || 0,
                    idSucursal: Number(snap.idSucursalPOS) || 0,
                    lineas: conversion.lineas,
                    observaciones: conversion.observaciones || '',
                    creado: Date.now()
                };
                // Primero queda guardada en la PC; recien despues se limpia el POS normal.
                return Db.guardar('traspaso', traspaso).then(function () { soltarVentaPos(); irOffline(); });
            });
        }).catch(function (e) {
            console.warn('POS sin conexión: no se pudo pasar la venta en curso', e);
            if (window.Swal) window.Swal.fire({ icon: 'error', title: 'No se pudo pasar la venta', text: e.message });
        });
    }

    function registrarServiceWorker() {
        return navigator.serviceWorker.register(datos.getAttribute('data-sw-url'), { scope: datos.getAttribute('data-sw-scope') })
            .then(function (registro) { return quitarRegistrosViejos(registro).then(function () { return registro; }); });
    }

    // Hasta 2026-11-30 el service worker se registraba con scope Ventas/POS. Al pasar a toda la app, ese registro viejo se
    // da de baja: si no, dos service workers (el viejo y el nuevo) se disputarian el POS.
    function quitarRegistrosViejos(nuevo) {
        return navigator.serviceWorker.getRegistrations().then(function (registros) {
            registros.forEach(function (r) {
                var worker = r.active || r.waiting || r.installing;
                var esDelPos = worker && String(worker.scriptURL || '').indexOf('sw-pos.js') >= 0;
                if (esDelPos && r.scope !== nuevo.scope) r.unregister();
            });
        }).catch(function (e) { console.warn('POS sin conexión: no se pudo quitar el registro viejo del service worker', e); });
    }

    function mostrarPreparacion(catalogo) {
        var texto = 'Sin conexión: esta PC todavía no está preparada.';
        var clase = 'pendiente';
        preparado = false;
        if (catalogo && catalogo.revisado) {
            if (!catalogo.usuarios || catalogo.usuarios.length === 0) {
                texto = 'Sin conexión: no hay usuarios guardados en esta PC.';
            } else {
                var cuando = new Date(catalogo.revisado).toLocaleString('es-AR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
                texto = 'Listo para vender sin conexión (precios del ' + cuando + ').';
                clase = 'listo';
                preparado = true;
            }
        }
        setEstado(texto, clase);
    }

    function aplicarConfig() {
        return Db.leer('configOffline').then(function (c) { if (c) config = Object.assign(config, c); });
    }

    function mostrarResultado(partes) {
        var cont = document.getElementById('posOfflineResultado');
        if (!cont) {
            // Fuera del POS: aviso discreto que se puede cerrar con un clic.
            cont = document.createElement('div');
            cont.id = 'posOfflineResultado';
            cont.setAttribute('role', 'status');
            cont.style.cssText = 'position:fixed;right:12px;bottom:12px;z-index:1060;max-width:360px;font-size:.78rem;' +
                'background:#fff8e1;color:#212529;border:1px solid #ffe08a;border-radius:6px;padding:8px 10px;cursor:pointer;';
            cont.title = 'Tocá para cerrar';
            cont.addEventListener('click', function () { cont.remove(); });
            document.body.appendChild(cont);
        }
        cont.innerHTML = '';
        partes.forEach(function (p) {
            var div = document.createElement('div');
            div.textContent = p;
            cont.appendChild(div);
        });
        cont.hidden = false;
    }

    // Sube lo pendiente. Solo consulta al servidor si hay algo en la cola o algun borrador de venta sin terminar (2026-12-25).
    function subir() {
        var borradores = Db.borradores ? Db.borradores().catch(function () { return []; }) : Promise.resolve([]);
        return Promise.all([Db.cola(), borradores]).then(function (v) {
            var cola = v[0];
            var hayBorradores = v[1].some(function (b) { return !b.rechazada; });
            if (!hayBorradores && !cola.some(function (i) { return i.estado === 'pendiente'; })) return null;
            return Sync.subirCola({ posInstanceId: posInstanceId }).then(function (r) {
                if (!r || r.enCurso || r.deshabilitado) return r;
                var partes = [];
                if (r.subidas > 0) partes.push((r.subidas === 1 ? 'Se subió 1 operación hecha' : 'Se subieron ' + r.subidas + ' operaciones hechas') + ' sin conexión.');
                if (r.borradoresSubidos > 0) partes.push(r.borradoresSubidos === 1 ? 'Se registró 1 venta hecha sin conexión que no se terminó.' : 'Se registraron ' + r.borradoresSubidos + ' ventas hechas sin conexión que no se terminaron.');
                if (r.rechazadasTotal > 0) partes.push(r.rechazadasTotal + ' para revisar (ver en el modo sin conexión).');
                if (r.pendientes > 0) partes.push(r.pendientes + ' pendientes de subir' + (r.deOtraSucursal ? ' (de otra sucursal)' : '') + '.');
                (r.avisos || []).forEach(function (a) { partes.push(a); });
                if (partes.length) mostrarResultado(partes);
                return r;
            });
        });
    }

    // Baja catalogo y usuarios (renueva la vigencia) y recuerda para que inicio de sesion y cuando se hizo.
    function preparar() {
        return Sync.recordarEstado(posInstanceId)
            .then(aplicarConfig)
            .then(Sync.actualizarCatalogo)
            .then(function (r) {
                if (!r.ok) return r;
                mostrarPreparacion(r.catalogo);
                Db.pedirPersistencia();
                return Db.guardar('preparado', { login: login, fecha: Date.now() }).then(function () { return r; });
            });
    }

    // Prepara solo si cambio el inicio de sesion o paso el intervalo (compartido entre pestanas).
    function prepararSiToca() {
        return Db.leer('preparado').then(function (p) {
            var minutos = Math.max(1, config.minutosRefrescoCatalogo || MINUTOS_REFRESCO_DEFAULT);
            if (p && p.login === login && Date.now() - p.fecha < minutos * 60000) return null;
            return preparar();
        });
    }

    function ciclo() {
        escribirRelevo();
        return subir().then(prepararSiToca).catch(function (e) {
            console.warn('POS sin conexión: no se pudo preparar la PC', e);
        }).then(informarContacto);
    }

    // ---------------------------------------------------------------- "sigo aca" y tiempo sin conexion (2026-12-26)

    // El POS se reconoce por su aviso de corte (solo lo dibuja Ventas/POS). En otra pantalla un corte no es tiempo de venta.
    var esPos = !!avisoCorte;
    var anotador = !esPos || !window.PosOfflineCortes ? null : window.PosOfflineCortes.crearAnotador({
        db: Db,
        datos: function () { var o = operadorActual(); return { idVendedor: o.idUsuario, idSucursal: o.idSucursal }; },
        segundosMinimos: function () { return config.segundosMinimosCorte; }
    });

    function anotarConexion(r) {
        if (anotador && config.minutosContacto > 0) anotador.anotar(r.online, r.causa);
    }

    function informarContacto() {
        return (anotador ? anotador.listo() : Promise.resolve()).then(function () {
            return Sync.contactar({ config: config, esPos: esPos, idVendedor: esPos ? operadorActual().idUsuario : 0, login: login, posInstanceId: posInstanceId });
        });
    }

    // ---------------------------------------------------------------- corte en cualquier pantalla (2026-12-25)
    // Fuera del POS, si se corta la conexion NO se saca a nadie de la pantalla (se perderia lo que esta cargando): se muestra
    // una banda con la causa probable y se bloquea el envio de formularios (el navegador iria a su pagina de error y los
    // datos escritos se perderian) hasta que vuelva. Lo ya escrito queda en pantalla.
    var enCorte = false;
    var desdeCorte = 0;
    var bandaCorte = null;
    var temporizadorBanda = 0;

    var textoEstadoBanda = null;
    var textoTituloBanda = null;
    var textoDetalleBanda = null;
    var botonesBanda = null;
    var botonRecargar = null;
    var botonReintentar = null;

    // Arma la banda UNA vez (los textos se actualizan sin recrearla: si se rehiciera en cada chequeo, un clic en un boton
    // podia perderse justo cuando se redibujaba). Lleva los botones "Reintentar ahora" y "Recargar la página".
    function crearBandaCorte() {
        var b = document.createElement('div');
        b.id = 'posOfflineCorteGeneral';
        b.setAttribute('role', 'alert');
        b.style.cssText = 'position:fixed;top:0;left:0;right:0;z-index:2000;padding:8px 14px;font-size:.9rem;color:#fff;' +
            'background:#b02a37;display:flex;gap:6px 14px;align-items:center;flex-wrap:wrap;';

        var texto = document.createElement('div');
        texto.style.cssText = 'flex:1 1 360px;min-width:0;line-height:1.3;';
        textoTituloBanda = document.createElement('strong');
        textoDetalleBanda = document.createElement('span');
        textoEstadoBanda = document.createElement('span');
        textoEstadoBanda.style.cssText = 'display:block;opacity:.85;font-size:.8rem;margin-top:2px;';
        texto.appendChild(textoTituloBanda);
        texto.appendChild(document.createTextNode(' '));
        texto.appendChild(textoDetalleBanda);
        texto.appendChild(textoEstadoBanda);

        botonesBanda = document.createElement('div');
        botonesBanda.style.cssText = 'display:flex;gap:8px;flex:0 0 auto;';
        var reintentar = botonReintentar = crearBotonBanda('Reintentar ahora', true);
        reintentar.addEventListener('click', reintentarAhora);
        var recargar = botonRecargar = crearBotonBanda('Recargar la página', false);
        recargar.addEventListener('click', recargarPagina);
        botonesBanda.appendChild(reintentar);
        botonesBanda.appendChild(recargar);

        b.appendChild(texto);
        b.appendChild(botonesBanda);
        document.body.appendChild(b);
        return b;
    }

    function crearBotonBanda(texto, principal) {
        var boton = document.createElement('button');
        boton.type = 'button';
        boton.textContent = texto;
        boton.style.cssText = 'font:inherit;font-size:.85rem;padding:4px 12px;border-radius:6px;cursor:pointer;border:1px solid #fff;' +
            (principal ? 'background:#fff;color:#b02a37;font-weight:600;' : 'background:transparent;color:#fff;');
        return boton;
    }

    function horaCorte() {
        return new Date(desdeCorte).toLocaleTimeString('es-AR', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
    }

    // Copia de seguridad de lo que se esta cargando (borrador-generico.js: Movimientos, Stock, Compras, Elaborados, pedidos); null si la
    // pantalla no tiene nada cargado o no guarda copias.
    function copiaDeSeguridad() {
        return window.BorradorGenerico && window.BorradorGenerico.estadoCopia ? window.BorradorGenerico.estadoCopia() : null;
    }

    // Aviso tranquilo para quien esta cargando (2026-12-26, pedido del usuario): en vez del cartel rojo, dice hasta donde quedo guardada la
    // copia y desde donde se recupera. Verde agua = todo copiado; amarillo = falta algo. Sin "Recargar": sin conexion no lleva a nada.
    function pintarAvisoCopia(copia) {
        bandaCorte.style.background = copia.alDia ? '#d1ecf1' : '#fff3cd';
        bandaCorte.style.color = copia.alDia ? '#0c5460' : '#664d03';
        bandaCorte.style.borderBottom = '1px solid ' + (copia.alDia ? '#86cfda' : '#ffda6a');
        botonReintentar.style.color = bandaCorte.style.color;
        botonRecargar.style.display = 'none';
        textoTituloBanda.textContent = 'Sin conexión desde las ' + horaCorte() + ' —';
        textoDetalleBanda.textContent = window.BorradorGenerico.textoCopia(copia);
    }

    // Muestra la banda con el estado del chequeo: r = resultado del ultimo chequeo; comprobando = hay uno en curso.
    function mostrarBandaGeneral(r, comprobando) {
        if (avisoCorte || !document.body) return; // en el POS manda su propio aviso
        clearTimeout(temporizadorBanda);
        if (!r.online) {
            if (!bandaCorte) bandaCorte = crearBandaCorte();
            botonesBanda.style.display = 'flex';
            textoEstadoBanda.textContent = comprobando
                ? 'Comprobando la conexión…'
                : 'Se vuelve a comprobar cada ' + SEGUNDOS_CHEQUEO_CORTE + ' segundos, o tocá «Reintentar ahora».';
            var copia = copiaDeSeguridad();
            if (copia) { pintarAvisoCopia(copia); return; }
            bandaCorte.style.background = '#b02a37';
            bandaCorte.style.color = '#fff';
            bandaCorte.style.borderBottom = '';
            botonReintentar.style.color = '#b02a37';
            botonRecargar.style.display = '';
            textoTituloBanda.textContent = 'Sin conexión desde las ' + horaCorte() + ' —';
            textoDetalleBanda.textContent = Red.textoCausa(r.causa) +
                ' Lo que cargaste sigue en pantalla: no cierres ni recargues esta página y no guardes hasta que vuelva la conexión.';
        } else if (bandaCorte) {
            // Volvio: se avisa unos segundos y se saca.
            bandaCorte.style.background = '#198754';
            bandaCorte.style.color = '#fff';
            bandaCorte.style.borderBottom = '';
            botonesBanda.style.display = 'none';
            textoTituloBanda.textContent = 'Volvió la conexión.';
            textoDetalleBanda.textContent = copiaDeSeguridad() ? 'Podés seguir cargando y guardar.' : 'Ya podés guardar.';
            textoEstadoBanda.textContent = '';
            var banda = bandaCorte;
            temporizadorBanda = setTimeout(function () { banda.remove(); if (bandaCorte === banda) bandaCorte = null; }, 4000);
        }
    }

    // "Reintentar ahora": comprueba la conexion ya, sin esperar al proximo ciclo.
    function reintentarAhora() {
        if (bandaCorte && !avisoCorte) mostrarBandaGeneral({ online: false, causa: ultimaCausa }, true);
        return chequearRed();
    }

    // "Recargar la página": con el corte vigente se pierde lo cargado, asi que antes se pide confirmacion; si la conexion
    // ya volvio (la banda quedo de mas) se recarga directo.
    function recargarPagina() {
        function recargar() { window.location.reload(); }
        if (!enCorte) { recargar(); return; }
        var texto = 'Sigue sin conexión: si recargás ahora, lo que cargaste y no guardaste se pierde.';
        if (window.Swal) {
            window.Swal.fire({ icon: 'warning', title: '¿Recargar igual?', text: texto, showCancelButton: true, confirmButtonText: 'Recargar', cancelButtonText: 'Quedarme' })
                .then(function (res) { if (res.isConfirmed) recargar(); });
        } else if (window.confirm(texto)) {
            recargar();
        }
    }

    // Con el corte confirmado, un envio de formulario se frena y se avisa (sin perder lo escrito).
    function frenarEnvioSinConexion(ev) {
        if (!enCorte || avisoCorte) return;
        ev.preventDefault();
        ev.stopImmediatePropagation();
        var copia = copiaDeSeguridad();
        var texto = 'No hay conexión con el servidor: no se puede guardar ahora. '
            + (copia ? window.BorradorGenerico.textoCopia(copia) : 'Lo que cargaste sigue en pantalla; esperá a que vuelva la conexión y probá de nuevo.');
        if (window.Swal) window.Swal.fire({ icon: 'warning', title: 'Sin conexión', text: texto });
        else window.alert(texto);
    }

    // El resultado mas nuevo manda: si un chequeo viejo (por ejemplo uno colgado hasta su tiempo maximo) termina despues de uno
    // mas reciente, se descarta, para que un "sin conexion" atrasado no vuelva a prender la banda recien apagada.
    var secuenciaChequeo = 0;
    var ultimaAplicada = 0;
    var ultimaCausa = null;

    function chequearRed() {
        var numero = ++secuenciaChequeo;
        if (enCorte && bandaCorte && !avisoCorte) mostrarBandaGeneral({ online: false, causa: ultimaCausa }, true);
        return Red.chequear({ segundosTimeout: config.segundosTimeoutPing, urlChequeoInternet: config.urlChequeoInternet }).then(function (r) {
            if (numero < ultimaAplicada) return r;
            ultimaAplicada = numero;
            var volvio = enCorte && r.online;
            var empezo = !r.online && !enCorte;
            if (empezo) desdeCorte = Date.now();
            enCorte = !r.online;
            // Corte detectado fuera del ciclo (evento del navegador o un pedido fallido): el proximo chequeo estaba agendado a
            // SEGUNDOS_CHEQUEO_RED; se adelanta, si no la vuelta se notaba recien hasta 30 s despues.
            if (empezo) programarChequeo();
            ultimaCausa = r.causa;
            anotarConexion(r);
            if (avisoCorte) {
                avisoCorte.hidden = r.online;
                var causa = avisoCorte.querySelector('[data-causa]');
                if (causa) causa.textContent = Red.textoCausa(r.causa);
                var boton = avisoCorte.querySelector('[data-ir-offline]');
                if (boton) boton.hidden = !preparado;
            } else {
                mostrarBandaGeneral(r, false);
            }
            if (volvio) {
                // Lo que se cambio durante el corte se copia ya, sin esperar al proximo latido del borrador.
                if (window.BorradorGenerico && window.BorradorGenerico.copiarAhora) window.BorradorGenerico.copiarAhora();
                ciclo();
            }
            return r;
        });
    }

    // Un pedido a este sitio no llego al servidor (buscar un producto, guardar la copia): se comprueba ya, sin esperar hasta 30 s. No
    // cuentan los del agente de la balanza o de impresion (otra direccion) ni los que cancelo la propia pantalla. Uno a la vez.
    var comprobando = null;
    function comprobar() {
        if (enCorte || comprobando) return comprobando || Promise.resolve();
        comprobando = chequearRed().catch(function (e) { console.warn('POS sin conexión: falló el chequeo de red', e); })
            .then(function () { comprobando = null; });
        return comprobando;
    }

    function alFallarPedido(ev, xhr, opciones) {
        if (!xhr || xhr.status !== 0 || xhr.statusText === 'abort') return;
        if (new URL((opciones && opciones.url) || '', window.location.href).origin !== window.location.origin) return;
        comprobar();
    }

    // Chequeo de red: cada SEGUNDOS_CHEQUEO_RED con conexion; mientras esta cortada, cada SEGUNDOS_CHEQUEO_CORTE.
    // Hay un solo chequeo agendado a la vez: agendar de nuevo reemplaza al anterior.
    var temporizadorChequeo = 0;
    function programarChequeo() {
        clearTimeout(temporizadorChequeo);
        temporizadorChequeo = setTimeout(function () {
            chequearRed().catch(function (e) { console.warn('POS sin conexión: falló el chequeo de red', e); }).then(programarChequeo);
        }, (enCorte ? SEGUNDOS_CHEQUEO_CORTE : SEGUNDOS_CHEQUEO_RED) * 1000);
    }

    function iniciar() {
        ubicarEnPanel();
        [indicador, avisoCorte].forEach(function (el) {
            var boton = el && el.querySelector('[data-ir-offline]');
            if (boton) boton.addEventListener('click', pasarASinConexion);
        });
        escribirRelevo();
        // Las pantallas definen POSDraft (vendedor del POS) despues de este archivo: se vuelve a escribir al terminar de cargar.
        window.addEventListener('load', escribirRelevo);

        registrarServiceWorker().catch(function (e) {
            setEstado('Sin conexión no disponible: ' + e.message + '.', 'pendiente');
        });
        Db.leer('catalogo').then(mostrarPreparacion).catch(function (e) { setEstado('Sin conexión no disponible: ' + e.message, 'pendiente'); });

        aplicarConfig().then(ciclo);
        setInterval(ciclo, SEGUNDOS_REVISION * 1000);
        // El chequeo de red corre en toda pantalla con sesion: en el POS muestra su aviso; en el resto, la banda general.
        programarChequeo();
        window.addEventListener('offline', chequearRed);
        // Con el corte vigente, volver a la ventana o tocar la pagina comprueba ya (sin esperar al ciclo): la banda se va apenas hay red.
        document.addEventListener('visibilitychange', function () { if (enCorte && !document.hidden) chequearRed(); });
        window.addEventListener('focus', function () { if (enCorte) chequearRed(); });
        document.addEventListener('submit', frenarEnvioSinConexion, true);
        if (window.jQuery) window.jQuery(document).ajaxError(alFallarPedido);
        window.addEventListener('online', function () { chequearRed().then(function (r) { if (r.online) ciclo(); }); });
    }

    // Para forma-pago.js: "Seguir sin conexión con esta venta" cuando Finalizar no llega al servidor.
    window.PosOfflineOnline = {
        disponible: function () { return preparado; },
        // La usa borrador-generico.js cuando la copia no llega al servidor.
        comprobar: comprobar,
        pasarASinConexion: pasarASinConexion
    };

    iniciar();
})(window, document);
