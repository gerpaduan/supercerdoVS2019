/*
 * POS sin conexion: subida de la cola y actualizacion del catalogo (2026-11-26). Lo usan el POS normal (al abrir y cada
 * vez que vuelve la conexion) y la pagina sin conexion (cuando detecta que volvio la red).
 * Reglas:
 *  - Se sube de a una operacion, en orden: primero las aperturas de caja y despues las ventas, para que cada venta caiga
 *    dentro de su caja por fecha.
 *  - Cualquier usuario con sesion sube las de todos los vendedores de la sucursal en la que esta trabajando; las de otra
 *    sucursal se saltean y esperan.
 *  - ok -> se quita de la cola. rechazada -> queda marcada para revisar (nunca se borra sola).
 *    Error de red o del servidor -> se corta y se reintenta despues.
 *  - Antes de las ventas se suben los borradores abandonados (ventas sin conexion armadas y no terminadas, 2026-12-25): asi
 *    una venta que llego despues puede cerrar su borrador. No cuentan como operacion pendiente.
 *  - Sin sesion (la cookie vencio) el servidor redirige al login: se informa sinSesion y no se toca la cola.
 *  - Una sola subida a la vez entre pestanas (navigator.locks).
 *  - contactar (2026-12-26): "sigo aca" con el codigo de instalacion y los ratos sin conexion. Va aparte de la subida: si
 *    falla no afecta a las ventas.
 *  - Actualizar el catalogo con sesion renueva la vigencia de la PC (ver pos-offline-vigencia.js).
 */
(function (root) {
    'use strict';

    var Db = function () { return root.PosOfflineDb; };
    var Red = function () { return root.PosOfflineRed; };
    var Vig = function () { return root.PosOfflineVigencia; };
    var CANDADO_SUBIDA = 'pos-offline-subida';
    var subiendo = false;

    // GET JSON. Distingue "no hay sesion" (redireccion al login / HTML) de error de red.
    function getJson(url) {
        return root.fetch(url, { credentials: 'same-origin', cache: 'no-store', headers: { 'X-Requested-With': 'XMLHttpRequest' } })
            .then(function (r) {
                var tipo = r.headers.get('content-type') || '';
                if (r.redirected || tipo.indexOf('json') < 0) return { sinSesion: true };
                if (!r.ok) return { errorHttp: r.status };
                return r.json();
            });
    }

    function postJson(url, cuerpo, token) {
        return root.fetch(url, {
            method: 'POST',
            credentials: 'same-origin',
            cache: 'no-store',
            headers: { 'Content-Type': 'application/json', 'RequestVerificationToken': token || '', 'X-Requested-With': 'XMLHttpRequest' },
            body: JSON.stringify(cuerpo)
        }).then(function (r) {
            var tipo = r.headers.get('content-type') || '';
            if (r.redirected || tipo.indexOf('json') < 0) return { sinSesion: true };
            return r.json().then(function (j) { if (!r.ok) j.errorHttp = r.status; return j; });
        });
    }

    // Baja el catalogo si cambio y renueva la vigencia. Resuelve { ok, cambio, catalogo } o { ok:false, respuesta }.
    function actualizarCatalogo() {
        var base = Red().base();
        return Db().leer('catalogo').then(function (actual) {
            var version = actual && actual.version ? actual.version : '';
            return getJson(base + 'Ventas/CatalogoOffline?version=' + encodeURIComponent(version)).then(function (r) {
                if (!r || r.sinSesion || r.deshabilitado || r.errorHttp || r.ok === false) return { ok: false, respuesta: r };
                var momento = new Date();
                var ahora = momento.toISOString();
                var cambio = !(r.sinCambios && actual);
                var catalogo = actual;
                if (cambio) {
                    r.usuarios = Vig().combinarUsuarios(actual, r);
                    r.bajado = ahora;
                    catalogo = r;
                }
                catalogo.revisado = ahora;
                // El reloj visto vuelve a empezar desde esta conexion (destraba una PC que tenia la fecha adelantada).
                return Db().guardar('catalogo', catalogo)
                    .then(function () { return Db().guardar('ultimoVisto', momento.getTime()); })
                    .then(function () { return { ok: true, cambio: cambio, catalogo: catalogo }; });
            });
        });
    }

    // Guarda el estado de caja que informa el servidor para el operador (lo usa la pagina offline al entrar con PIN).
    // Tambien guarda la configuracion (timeouts, URL de chequeo de internet) para que la pagina offline la tenga sin red.
    function recordarCaja(estado) {
        if (!estado) return Promise.resolve();
        var guardarConfig = estado.config ? Db().guardar('configOffline', estado.config) : Promise.resolve();
        if (!estado.operador) return guardarConfig;
        return guardarConfig.then(function () { return Db().leer('cajas'); }).then(function (cajas) {
            cajas = cajas || {};
            cajas[claveCaja(estado.sucursal && estado.sucursal.id, estado.operador.id)] = estado.caja
                ? { abierta: true, idCierre: estado.caja.id, fechaInicio: estado.caja.fechaInicio, offline: false, informado: new Date().toISOString() }
                : { abierta: false, informado: new Date().toISOString() };
            return Db().guardar('cajas', cajas);
        });
    }

    // La caja guardada en la PC es por sucursal y vendedor.
    function claveCaja(idSucursal, idVendedor) {
        return (idSucursal || 0) + ':' + idVendedor;
    }

    function marcar(item, cambios) {
        Object.keys(cambios).forEach(function (k) { item[k] = cambios[k]; });
        return Db().actualizarItem(item);
    }

    // Trae del servidor la configuracion y la caja del operador y las guarda (la pagina offline las usa sin red).
    function recordarEstado(posInstanceId) {
        return getJson(Red().base() + 'Ventas/EstadoPosOffline?posInstanceId=' + encodeURIComponent(posInstanceId || ''))
            .then(function (estado) {
                if (!estado || estado.ok !== true) return null;
                return recordarCaja(estado).then(function () { return estado; });
            });
    }

    // Sube la cola. opciones.posInstanceId: pestana del POS (cuenta de produccion). Resuelve un resumen:
    // { subidas, rechazadas, pendientes, deOtraSucursal, corte (motivo si se corto), avisos: [...], sinSesion, deshabilitado,
    //   enCurso (otra pestana la esta subiendo) }.
    function subirCola(opciones) {
        if (subiendo) return Promise.resolve({ enCurso: true });
        subiendo = true;
        var locks = root.navigator && root.navigator.locks;
        var tarea = locks && locks.request
            ? locks.request(CANDADO_SUBIDA, { ifAvailable: true }, function (candado) {
                return candado ? subirSinCandado(opciones || {}) : { enCurso: true };
            })
            : subirSinCandado(opciones || {});
        return Promise.resolve(tarea)
            .then(function (r) { subiendo = false; return r; }, function (e) { subiendo = false; throw e; });
    }

    // Sube los borradores abandonados (ver pos-offline-borrador.js puedeSubir). Nunca frena las ventas:
    // si uno falla se deja para la proxima vuelta y se sigue con la cola. Un borrador solo se quita de la PC cuando el servidor lo guardo
    // (o confirmo que ya no hace falta); si la PC lo volvio a tocar mientras subia, se conserva.
    function subirBorradores(base, estado, opciones, resumen) {
        var Borrador = root.PosOfflineBorrador;
        if (!Borrador) return Promise.resolve();
        var idSucursal = estado.sucursal ? estado.sucursal.id : 0;
        return Db().borradores().then(function (todos) {
            var ahora = Date.now();
            // Cierre de pagina marcado en localStorage: se anota en la bitacora y se puede subir ya (sin esperar los 90 s).
            todos = todos.map(function (b) { return Borrador.conCierre(b, Borrador.leerCierre(root.localStorage, b.clientId)); });
            var lista = todos.filter(function (b) { return Borrador.puedeSubir(b, ahora, opciones.borradorVivo || ''); })
                .sort(function (a, b) { return a.orden - b.orden; });

            function siguiente(i) {
                if (i >= lista.length) return Promise.resolve();
                var item = lista[i];
                if (item.idSucursal !== idSucursal) return siguiente(i + 1);
                var cuerpo = Object.assign({}, item.pedido, { posInstanceId: opciones.posInstanceId || '' });
                return postJson(base + 'Ventas/SincronizarBorradorOffline', cuerpo, estado.token).then(function (r) {
                    if (r && r.ok && r.cerrado && item.traspasoCambiado) {
                        // El servidor ya habia guardado la venta traida del POS normal, sin lo que se cambio despues: va con otro codigo.
                        var nuevo = Borrador.conCodigoNuevo(item, nuevoCodigo());
                        return Db().guardarBorrador(nuevo).then(function () { return quitarSiNoCambio(item, true); })
                            .then(function () { lista[i] = nuevo; return siguiente(i); });
                    }
                    if (r && r.ok) {
                        // cerrado: el servidor ya la tenia vendida o descartada, no es una venta que se registre ahora.
                        resumen.borradoresSubidos = (resumen.borradoresSubidos || 0) + (r.deshabilitado || r.cerrado ? 0 : 1);
                        return quitarSiNoCambio(item, !r.deshabilitado).then(function () { return siguiente(i + 1); });
                    }
                    if (r && r.rechazada) {
                        // No se reintenta (el servidor no lo acepta tal cual); queda guardado en la PC con el motivo.
                        item.rechazada = r.msg || 'Rechazado por el servidor.';
                        return Db().guardarBorrador(item).then(function () { return siguiente(i + 1); });
                    }
                    if (r && r.otraSucursal) return siguiente(i + 1);
                    // Este borrador fallo en el servidor: queda para la proxima vuelta, sin frenar a los demas ni a las ventas.
                    console.warn('POS sin conexión: el servidor no pudo guardar una venta sin terminar', r);
                    return siguiente(i + 1);
                });
            }
            return siguiente(0);
        }).catch(function (e) {
            // Ni un corte de red ni un problema del almacenamiento local con los borradores puede frenar la subida de las ventas.
            console.warn('POS sin conexión: no se pudieron subir las ventas sin terminar', e);
        });
    }

    function nuevoCodigo() { return root.crypto.randomUUID(); }

    // Quita el borrador subido salvo que la PC lo haya modificado mientras se subia (otra pestana retomo el carrito).
    // enServidor: la venta ya vive en el servidor ("Ver ventas sin cerrar"), asi que tambien se quita el carrito guardado en la
    // PC: si quedara en los dos lados se podria cobrar dos veces. Con la funcion apagada (SQL Server) el carrito local queda.
    function quitarSiNoCambio(item, enServidor) {
        return Db().leerBorrador(item.clientId).then(function (actual) {
            if (actual && actual.ultimaSenal !== item.ultimaSenal) return null;
            return Db().quitarBorrador(item.clientId).then(function () {
                root.PosOfflineBorrador.borrarCierre(root.localStorage, item.clientId);
                if (!enServidor) return null;
                return Db().leer('carrito').then(function (c) {
                    return c && c.idBorrador === item.clientId ? Db().borrar('carrito') : null;
                });
            });
        });
    }

    function subirSinCandado(opciones) {
        var base = Red().base();
        var resumen = { subidas: 0, rechazadas: 0, pendientes: 0, deOtraSucursal: 0, avisos: [], corte: null };

        return getJson(base + 'Ventas/EstadoPosOffline?posInstanceId=' + encodeURIComponent(opciones.posInstanceId || ''))
            .then(function (estado) {
                if (!estado || estado.sinSesion) { resumen.sinSesion = true; return resumen; }
                if (estado.deshabilitado) { resumen.deshabilitado = true; return resumen; }
                if (estado.errorHttp || estado.ok === false) { resumen.corte = 'error'; return resumen; }

                return recordarCaja(estado).then(function () { return subirBorradores(base, estado, opciones, resumen); }).then(function () {
                    return Db().cola();
                }).then(function (cola) {
                    var pendientes = cola.filter(function (i) { return i.estado === 'pendiente'; });
                    // Aperturas primero (orden de alta dentro de cada tipo).
                    pendientes.sort(function (a, b) {
                        if (a.tipo !== b.tipo) return a.tipo === 'caja' ? -1 : 1;
                        return a.orden - b.orden;
                    });
                    var idSucursal = estado.sucursal ? estado.sucursal.id : 0;

                    function siguiente(i) {
                        if (i >= pendientes.length) return Promise.resolve(resumen);
                        var item = pendientes[i];
                        if (item.idSucursal !== idSucursal) {
                            resumen.deOtraSucursal++;
                            return siguiente(i + 1);
                        }
                        var url = base + (item.tipo === 'caja' ? 'Ventas/SincronizarAperturaCajaOffline' : 'Ventas/SincronizarVentaOffline');
                        var cuerpo = Object.assign({}, item.pedido, { posInstanceId: opciones.posInstanceId || '' });
                        return postJson(url, cuerpo, estado.token).then(function (r) {
                            if (r && r.ok) {
                                resumen.subidas++;
                                if (r.llegoTarde) resumen.avisos.push('Venta del ' + item.fechaTexto + ': llegó con la caja ya cerrada.');
                                if (r.sinCaja) resumen.avisos.push('Venta del ' + item.fechaTexto + ': no cayó en ninguna caja.');
                                if (r.pendienteFacturar) resumen.avisos.push('Venta del ' + item.fechaTexto + ' (' + (item.pedido.formaPago || '') + '): queda para facturar.');
                                if (r.vendedorNoHabilitado) resumen.avisos.push('Operación del ' + item.fechaTexto + ' de ' + (item.nombreVendedor || 'un vendedor') + ': ese usuario ya no está habilitado; se avisó al administrador.');
                                return Db().quitarItem(item.clientId).then(function () { return siguiente(i + 1); });
                            }
                            if (r && r.rechazada) {
                                resumen.rechazadas++;
                                return marcar(item, { estado: 'rechazada', motivo: r.msg || 'Rechazada por el servidor.' })
                                    .then(function () { return siguiente(i + 1); });
                            }
                            if (r && r.otraSucursal) {
                                resumen.deOtraSucursal++;
                                return siguiente(i + 1);
                            }
                            // Sin sesion o fallo del servidor: se corta y se reintenta despues.
                            resumen.corte = r && r.sinSesion ? 'sinSesion' : 'error';
                            if (r && r.msg) resumen.avisos.push(r.msg);
                            return resumen;
                        }, function () {
                            resumen.corte = 'red';
                            return resumen;
                        });
                    }
                    return siguiente(0);
                });
            })
            .then(function (r) {
                return Db().cola().then(function (cola) {
                    r.pendientes = cola.filter(function (i) { return i.estado === 'pendiente'; }).length;
                    r.rechazadasTotal = cola.filter(function (i) { return i.estado === 'rechazada'; }).length;
                    if (r.subidas > 0) return Db().guardar('ultimaSubida', { fecha: new Date().toISOString(), subidas: r.subidas, avisos: r.avisos }).then(function () { return r; });
                    return r;
                });
            })
            .catch(function (e) {
                resumen.corte = 'red';
                resumen.error = e && e.message;
                return resumen;
            });
    }

    // Le avisa al servidor que esta PC sigue ahi y le manda los ratos sin conexion terminados. Asi el servidor nota si la PC
    // perdio sus datos y el cierre de caja muestra el tiempo sin conexion (Negocio.PosInstalacion en el servidor).
    // opciones: config (minutosContacto; 0 o ausente = la funcion no rige), esPos, idVendedor (quien opera el POS, 0 si no se
    // sabe), login (sin dato: no se compara), posInstanceId. Resuelve true si informo, false si no tocaba o no se pudo.
    function contactar(opciones) {
        var minutos = Number(opciones.config && opciones.config.minutosContacto) || 0;
        if (!(minutos > 0)) return Promise.resolve(false);
        var Cortes = root.PosOfflineCortes;
        var inicio = Date.now();
        return Promise.all([Db().leer('contacto'), Db().cortes()]).then(function (v) {
            var previo = v[0];
            var cortes = v[1];
            var toca = !previo || Math.abs(inicio - previo.fecha) >= minutos * 60000
                || (opciones.login !== undefined && previo.login !== opciones.login)
                || cortes.some(function (c) { return c.cerrado && c.hasta >= previo.fecha; });
            if (!toca) return false;
            return Db().instalacion(opciones.esPos).then(function (instalacion) {
                return getJson(Red().base() + 'Ventas/EstadoPosOffline?posInstanceId=' + encodeURIComponent(opciones.posInstanceId || '')).then(function (estado) {
                    if (!estado || estado.ok !== true) return false;
                    var lista = Cortes.paraSubir(cortes, estado.sucursal ? estado.sucursal.id : 0);
                    var hora = root.PosOfflineBorrador.horaLocalIso;
                    return postJson(Red().base() + 'Ventas/ContactoPosOffline', {
                        installId: instalacion.id,
                        usadaEnPos: !!instalacion.usadaEnPos,
                        idVendedor: opciones.idVendedor || 0,
                        cortes: lista.map(function (c) {
                            return { idCorte: c.id, idVendedor: c.idVendedor || 0, idSucursal: c.idSucursal, desde: hora(c.desde), hasta: hora(c.hasta), causa: c.causa || '' };
                        })
                    }, estado.token).then(function (r) {
                        if (!r || (r.ok !== true && !r.deshabilitado)) return false;
                        // Se borran de la PC los que el servidor confirmo y los que ya son demasiado viejos.
                        var quitar = (r.cortes || []).concat(Cortes.vencidos(cortes, inicio).map(function (c) { return c.id; }));
                        return Promise.all(quitar.map(Db().quitarCorte)).then(function () {
                            return Db().guardar('contacto', { fecha: inicio, login: opciones.login !== undefined ? opciones.login : (previo && previo.login) });
                        }).then(function () { return true; });
                    });
                });
            });
        }).catch(function (e) {
            console.warn('POS sin conexión: no se pudo informar el estado de esta PC', e);
            return false;
        });
    }

    root.PosOfflineSync = {
        contactar: contactar,
        actualizarCatalogo: actualizarCatalogo,
        subirCola: subirCola,
        recordarEstado: recordarEstado,
        claveCaja: claveCaja
    };
})(typeof window !== 'undefined' ? window : globalThis);
