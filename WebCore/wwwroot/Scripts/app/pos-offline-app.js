/*
 * POS sin conexion: logica de la pagina pos-offline.html (2026-11-26). Flujo:
 *   datos guardados y vigentes? -> quien vende (contraseña o PIN) -> caja (la que informo el servidor, o apertura sin conexion)
 *   -> venta (codigo / F10 / balanza, Consumidor Final, sin descuentos) -> cobro (todas las formas menos Cta Cte)
 *   -> la venta va a la cola (IndexedDB) y se pregunta si se imprime el ticket. Cuando vuelve la conexion se suben solas (PosOfflineSync).
 * Teclado (2026-11-27, igual que el POS normal): Codigo + Enter -> Cantidad (peso de la balanza o unidades) + Enter ->
 * agrega y vuelve a Codigo; Fin -> "Cobrar con" con 1 Efectivo, 2 Debito, 3 Credito, 4 Cta. Cte. (se ve pero no se puede
 * usar), 5 QR, 6 Transferencia, 7 o + Pago mixto; Enter registra; Esc vuelve a Codigo.
 * Quien vende: si en esta pestaña venia operando un usuario con sesion (relevo que deja pos-offline-online.js en
 * sessionStorage), sigue ese mismo; en una pestaña nueva, con el navegador recien abierto o despues de "Salir" se pide.
 * La venta en curso del POS normal llega como 'traspaso' (ver pos-offline-traspaso.js) y conserva su clientId.
 * 2026-12-01: "Quitar" deja la linea anulada y tachada (no la borra) y viaja en la venta para que quede el registro
 * (pos-offline-carrito.js); "Cancelar venta" anula todo y guarda la venta en cero; comentario de la venta (F3, 200
 * caracteres como el POS normal); al volver la conexion, vuelve solo al POS normal si no hay nada en curso (cuenta de 5 s).
 * 2026-12-25: la venta en curso tambien queda como "borrador" en la PC (pos-offline-borrador.js) con la
 * bitacora de lo que se cargo y quito; si se abandona (cierra la ventana, sale, cambia el vendedor, se queda sin senal) se
 * sube al servidor como "venta sin cerrar" al volver la red. Al reabrir con una venta sin terminar se obliga a elegir
 * Continuar o Cancelar venta.
 * Nada de esto toca el servidor mientras no hay conexion. Detalle: docs/03-modulos/ventas-y-pos.md "POS sin conexion".
 */
(function (window, document) {
    'use strict';

    var Db = window.PosOfflineDb;
    var Red = window.PosOfflineRed;
    var Buscar = window.PosOfflineBuscar;
    var Pin = window.PosOfflinePin;
    var Sync = window.PosOfflineSync;
    var Ticket = window.PosOfflineTicket;
    var Vig = window.PosOfflineVigencia;
    var Carrito = window.PosOfflineCarrito;
    var Borrador = window.PosOfflineBorrador;

    // Sesion offline: vence a las 12 h, igual que la cookie del servidor.
    var HORAS_SESION = 12;
    // Cada cuanto se prueba si volvio la conexion (el ping es un archivo estatico chico).
    var SEGUNDOS_CHEQUEO_RED = 10;
    // Vuelta automatica al POS normal: cuenta regresiva y ventana en la que no se repite (si el POS normal tarda y cae
    // de nuevo aca, no se arma un ciclo). La marca va en sessionStorage de la pestaña.
    var SEGUNDOS_CUENTA_VUELTA = 5;
    var VENTANA_VUELTA_MS = 60000;
    var CLAVE_VUELTA = 'carnisys-pos-offline-vuelta';
    // Tope del comentario de la venta (el mismo del POS normal, pos-comment.js).
    var MAX_COMENTARIO = 200;
    // Con mas usuarios que esto aparece el buscador.
    var USUARIOS_PARA_BUSCADOR = 8;
    // Dias restantes a partir de los cuales se avisa que el permiso esta por vencer.
    var DIAS_AVISO_VENCIMIENTO = 3;
    // Sesion de esta pestaña y relevo del POS normal (sessionStorage: se borran solos al cerrar la pestaña). El relevo lo
    // escribe pos-offline-online.js; Views/Login/Index.cshtml borra los dos al cerrar sesion.
    var CLAVE_SESION = 'carnisys-pos-offline-sesion';
    var CLAVE_RELEVO = 'carnisys-pos-offline-relevo';
    // Historial de ventas sin conexion de esta PC (incluye las ya subidas): tope de filas y de dias.
    var MAX_HISTORIAL = 300;
    var DIAS_HISTORIAL = 7;
    // Mismos numeros que el POS normal (forma-pago.js obtenerAtajoFormaPago). Cta. Cte. se muestra para no cambiar la
    // costumbre del cajero, pero sin conexion no se puede usar.
    var FORMAS = [
        { clave: 'Efectivo', texto: 'Efectivo', tecla: '1' },
        { clave: 'Debito', texto: 'Débito', tecla: '2' },
        { clave: 'Credito', texto: 'Crédito', tecla: '3' },
        { clave: 'CtaCte', texto: 'Cta. Cte.', tecla: '4', noDisponible: true },
        { clave: 'Qr', texto: 'QR', tecla: '5' },
        { clave: 'Transferencia', texto: 'Transferencia', tecla: '6' },
        { clave: 'Mixto', texto: 'Pago mixto', tecla: '7', mixto: true }
    ];
    var TECLA_MIXTO_POS = '+';

    var estado = {
        catalogo: null,
        config: {},
        sesion: null,
        usuarioElegido: null,
        carrito: [],
        // clientId del carrito en curso: el de la venta traida del POS normal, o null (se crea al registrar).
        clientIdCarrito: null,
        // Comentario de la venta en curso (se guarda junto con el carrito).
        observaciones: '',
        // Borrador de la venta en curso (2026-12-25): codigo estable del carrito (no es el de la venta), hora de inicio en la PC y
        // bitacora de eventos. Se crean al cargar el primer producto y se borran al registrar la venta.
        idBorrador: null,
        inicioBorrador: 0,
        eventos: [],
        // true si la venta vino del POS normal y despues se le agrego o quito algo.
        traspasoCambiado: false,
        // true si el carrito se recupero al abrir la pagina (venta sin terminar de otra vez): obliga a elegir Continuar o Cancelar.
        carritoRecuperado: false,
        // Paso del teclado: 'codigo' | 'cantidad' | 'pago'.
        paso: 'codigo',
        // Producto leido que espera la cantidad: { resultado, codigo }.
        seleccion: null,
        // Forma elegida en "Cobrar con" (objeto de FORMAS) o null.
        forma: null,
        // Balanza: el cajero la desactiva con * o tocando el recuadro (carga a mano); arranca activa, como el POS normal.
        balanzaActiva: true,
        // Fin se freno porque habia algo en Codigo: al resolverlo se avisa "ahora si podes finalizar".
        bloqueoFin: false,
        recien: null,
        causa: null,
        online: false,
        ultimoVisto: 0,
        vigencia: null
    };

    // ---------------------------------------------------------------- sesion de la pestaña

    function leerJsonSesion(clave) {
        try {
            var t = window.sessionStorage.getItem(clave);
            return t ? JSON.parse(t) : null;
        } catch (e) {
            console.warn('POS sin conexión: no se pudo leer ' + clave, e);
            return null;
        }
    }

    function guardarSesion(s) {
        try { window.sessionStorage.setItem(CLAVE_SESION, JSON.stringify(s)); }
        catch (e) { console.warn('POS sin conexión: no se pudo guardar la sesión de la pestaña', e); }
    }

    function borrarSesion(conRelevo) {
        try {
            window.sessionStorage.removeItem(CLAVE_SESION);
            if (conRelevo) window.sessionStorage.removeItem(CLAVE_RELEVO);
        } catch (e) { console.warn('POS sin conexión: no se pudo borrar la sesión de la pestaña', e); }
    }

    function usuarioGuardado(id) {
        return (estado.catalogo.usuarios || []).filter(function (u) { return u.id === id; })[0] || null;
    }

    // Quien vende al abrir la pagina: la sesion de esta pestaña (F5) o el usuario que venia operando con conexion en ella.
    // Tiene que estar entre los usuarios guardados para vender sin conexion y, el relevo, ser de la misma sucursal.
    function sesionInicial() {
        var limite = HORAS_SESION * 3600 * 1000;
        var s = leerJsonSesion(CLAVE_SESION);
        if (s && Date.now() - s.inicio < limite && usuarioGuardado(s.idUsuario)) return s;
        var r = leerJsonSesion(CLAVE_RELEVO);
        var u = r && usuarioGuardado(Number(r.idUsuario));
        if (u && Number(r.idSucursal) === idSucursal() && Date.now() - Number(r.visto) < limite) {
            s = { idUsuario: u.id, nombre: u.nombre, admin: !!u.admin, inicio: Date.now(), viaRelevo: true };
            guardarSesion(s);
            return s;
        }
        return null;
    }

    function $(id) { return document.getElementById(id); }
    function mostrar(id, si) { $(id).hidden = !si; }

    function mensaje(id, texto, ok) {
        var el = $(id);
        el.textContent = texto || '';
        el.classList.toggle('text-success', !!ok);
        el.classList.toggle('text-danger', !ok);
    }

    function dinero(n) {
        return '$ ' + Number(n || 0).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    // Mismo redondeo que pos-forma-pago-precios.js (roundPrice).
    function redondear(n) { return Math.round((Number(n) + Number.EPSILON) * 100) / 100; }

    // Acepta "1.234,56", "1234,56" o "1234.56".
    function numero(texto) {
        var t = String(texto == null ? '' : texto).trim().replace(/[^0-9,.\-]/g, '');
        if (t.indexOf(',') >= 0 && t.indexOf('.') >= 0) t = t.replace(/\./g, '').replace(',', '.');
        else if (t.indexOf(',') >= 0) t = t.replace(',', '.');
        var n = parseFloat(t);
        return isFinite(n) ? n : NaN;
    }

    function uuid() {
        if (window.crypto && window.crypto.randomUUID) return window.crypto.randomUUID();
        var b = window.crypto.getRandomValues(new Uint8Array(16));
        b[6] = (b[6] & 0x0f) | 0x40; b[8] = (b[8] & 0x3f) | 0x80;
        var h = Array.prototype.map.call(b, function (x) { return ('0' + x.toString(16)).slice(-2); }).join('');
        return h.substr(0, 8) + '-' + h.substr(8, 4) + '-' + h.substr(12, 4) + '-' + h.substr(16, 4) + '-' + h.substr(20);
    }

    // Fecha local "yyyy-MM-ddTHH:mm:ss" sin zona: el servidor la toma como hora local (la de la venta).
    function fechaLocalIso(d) {
        function p(n) { return (n < 10 ? '0' : '') + n; }
        return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) + 'T' + p(d.getHours()) + ':' + p(d.getMinutes()) + ':' + p(d.getSeconds());
    }

    function fechaTexto(d) {
        return d.toLocaleString('es-AR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
    }

    function factor(forma) {
        var f = estado.catalogo && estado.catalogo.factores ? Number(estado.catalogo.factores[forma]) : 1;
        return isFinite(f) && f > 0 ? f : 1;
    }

    // Precio de una linea con la forma de pago: solo las de precio de lista llevan el factor (como el POS normal).
    function precioLinea(linea, forma) {
        return linea.origenPrecio === 'catalogo' ? redondear(linea.precioBase * factor(forma)) : linea.precioBase;
    }

    // Total de lo que se cobra: las lineas anuladas no suman.
    function totalCon(forma) {
        return Carrito.total(estado.carrito, function (l) { return precioLinea(l, forma); });
    }

    function hayLineasActivas() { return Carrito.activas(estado.carrito).length > 0; }

    // ---------------------------------------------------------------- franja y vistas

    function actualizarFranja() {
        var franja = $('franja');
        franja.classList.toggle('ok', estado.online);
        franja.querySelector('strong').textContent = estado.online ? 'VOLVIÓ LA CONEXIÓN' : 'SIN CONEXIÓN';
        $('textoCausa').textContent = estado.online ? 'Podés volver al POS normal: las ventas se suben solas.' : Red.textoCausa(estado.causa);
        mostrar('btnVolverPos', estado.online);
        $('textoVendedor').textContent = estado.sesion ? 'Vende: ' + estado.sesion.nombre : '';
        mostrar('btnSalir', !!estado.sesion);
        var vig = estado.vigencia;
        if (vig && vig.revisado) {
            var texto = 'Precios del ' + fechaTexto(new Date(vig.revisado));
            if (vig.vigente && vig.diasRestantes <= DIAS_AVISO_VENCIMIENTO) {
                texto += ' · el permiso sin conexión vence en ' + vig.diasRestantes + (vig.diasRestantes === 1 ? ' día' : ' días');
            }
            $('textoCatalogo').textContent = texto;
        }
        var viejos = !!(vig && vig.vigente && vig.preciosViejos);
        if (viejos) {
            $('avisoPrecios').textContent = 'ATENCIÓN: los precios son del ' + fechaTexto(new Date(vig.revisado)) + ' y pueden estar desactualizados.';
        }
        mostrar('avisoPrecios', viejos);
    }

    // Revisa la vigencia (15 dias, reloj) y recuerda la hora mas alta vista. Si vencio, borra las claves guardadas (la cola
    // se conserva). Devuelve true si se puede vender.
    function revisarVigencia() {
        var ahora = Date.now();
        estado.vigencia = Vig.evaluar(estado.catalogo, estado.ultimoVisto, ahora);
        if (estado.vigencia.motivo !== 'reloj' && ahora > estado.ultimoVisto) {
            estado.ultimoVisto = ahora;
            Db.guardar('ultimoVisto', ahora).catch(function (e) { console.warn('No se pudo guardar la hora vista', e); });
        }
        if (estado.vigencia.vigente) return true;

        if (estado.vigencia.motivo === 'vencida' && estado.catalogo.usuarios && estado.catalogo.usuarios.length) {
            estado.catalogo = Vig.sinClaves(estado.catalogo);
            estado.sesion = null;
            borrarSesion(true);
            Db.guardar('catalogo', estado.catalogo)
                .catch(function (e) { console.warn('No se pudieron borrar las claves vencidas', e); });
        }
        noPreparada(Vig.texto(estado.vigencia.motivo));
        return false;
    }

    // Vuelve a leer lo guardado (otra pestaña pudo actualizarlo al volver la conexion).
    function releerDatos() {
        return Promise.all([Db.leer('catalogo'), Db.leer('ultimoVisto'), Db.leer('configOffline')]).then(function (v) {
            estado.catalogo = v[0];
            estado.ultimoVisto = Number(v[1]) || 0;
            estado.config = v[2] || estado.config;
        });
    }

    function textoForma(clave) {
        var f = FORMAS.filter(function (x) { return x.clave === clave; })[0];
        return f ? f.texto : (clave || '');
    }

    // Historial de lo hecho sin conexion en esta PC (kv 'historial'): la cola solo guarda lo que falta subir, esto conserva
    // tambien lo ya subido para mostrar "todas las ventas sin conexion". Se poda por cantidad y antiguedad.
    // datosTicket (opcional, solo ventas cobradas): lo necesario para reimprimir el ticket desde la lista, aun despues de subida la
    // venta (la cola borra lo subido). Las anteriores a 2026-12-19 y las canceladas no lo tienen: sin boton Imprimir.
    function agregarHistorial(item, operacion, datosTicket) {
        return Db.leer('historial').then(function (lista) {
            var limite = Date.now() - DIAS_HISTORIAL * 24 * 3600 * 1000;
            lista = (Array.isArray(lista) ? lista : []).filter(function (h) { return h && h.fecha >= limite; });
            lista.push({
                clientId: item.clientId, tipo: item.tipo, fecha: item.orden || Date.now(), fechaTexto: item.fechaTexto,
                vendedor: item.nombreVendedor || '', operacion: operacion, total: item.tipo === 'caja' ? item.pedido.cajaInicio : item.total,
                observaciones: (item.pedido && item.pedido.observaciones) || '',
                ticket: datosTicket || null
            });
            return Db.guardar('historial', lista.slice(-MAX_HISTORIAL));
        }).catch(function (e) { console.warn('POS sin conexión: no se pudo guardar el historial', e); });
    }

    function filaHistorial(h, estadoCola) {
        var tr = document.createElement('tr');
        if (estado.recien && h.clientId === estado.recien) tr.className = 'recien';
        [h.fechaTexto, h.vendedor, h.operacion].forEach(function (t, j) {
            var td = document.createElement('td');
            td.textContent = t || '';
            // Con comentario: marca en la operacion y el texto al pasar el mouse.
            if (j === 2 && h.observaciones) {
                td.textContent = (t || '') + ' 💬';
                td.title = 'Comentario: ' + h.observaciones;
            }
            tr.appendChild(td);
        });
        var tdTotal = document.createElement('td');
        tdTotal.className = 'text-end';
        tdTotal.textContent = dinero(h.total);
        tr.appendChild(tdTotal);
        var tdEstado = document.createElement('td');
        var marca = document.createElement('span');
        if (estadoCola && estadoCola.estado === 'rechazada') {
            marca.className = 'estado-rechazada';
            marca.textContent = 'Revisar: ' + (estadoCola.motivo || '');
        } else if (estadoCola) {
            marca.className = 'estado-pendiente';
            marca.textContent = 'Pendiente de subir';
        } else {
            marca.className = 'estado-subida';
            marca.textContent = 'Subida';
        }
        tdEstado.appendChild(marca);
        tr.appendChild(tdEstado);
        // Imprimir y PDF: sacan de nuevo el comprobante de la venta (2026-12-19). Sin datos guardados (aperturas, canceladas y
        // ventas anteriores a este cambio): celda vacia.
        var tdComprobante = document.createElement('td');
        tdComprobante.className = 'text-nowrap';
        if (h.ticket) {
            [['ticket', 'Imprimir', 'Imprimir el ticket de esta venta'], ['pdf', 'PDF', 'Abrir el PDF de esta venta']].forEach(function (b) {
                var btn = document.createElement('button');
                btn.type = 'button';
                btn.className = 'btn btn-sm btn-outline-secondary py-0 me-1';
                btn.textContent = b[1];
                btn.title = b[2];
                btn.addEventListener('click', function () { reimprimirComprobante(b[0], h, btn); });
                tdComprobante.appendChild(btn);
            });
        }
        tr.appendChild(tdComprobante);
        return tr;
    }

    // Saca de nuevo el ticket o el PDF de una venta de la lista, con los mismos datos que al cobrar. La venta no se toca (ya
    // esta en la cola o subida). Al terminar el foco vuelve a Codigo si se esta vendiendo (la impresion se lo lleva).
    function reimprimirComprobante(modo, h, boton) {
        boton.disabled = true;
        return sacarComprobante(modo, Object.assign({ clientId: h.clientId }, h.ticket)).then(function () {
            boton.disabled = false;
            window.focus();
            if (!$('vistaVenta').hidden && estado.paso === 'codigo') $('inputCodigo').focus();
        });
    }

    function refrescarCola() {
        return Promise.all([Db.cola(), Db.leer('historial')]).then(function (v) {
            var cola = v[0];
            var historial = Array.isArray(v[1]) ? v[1] : [];
            var pendientes = cola.filter(function (i) { return i.estado === 'pendiente'; });
            $('textoPendientes').textContent = pendientes.length
                ? pendientes.length + (pendientes.length === 1 ? ' operación pendiente de subir' : ' operaciones pendientes de subir')
                : 'Nada pendiente de subir';

            // Filas: el historial, mas lo de la cola que no figure en el (operaciones anteriores a este cambio).
            var enCola = {};
            cola.forEach(function (i) { enCola[i.clientId] = i; });
            var filas = historial.slice();
            var vistos = {};
            filas.forEach(function (h) { vistos[h.clientId] = true; });
            cola.forEach(function (i) {
                if (vistos[i.clientId]) return;
                filas.push({
                    clientId: i.clientId, tipo: i.tipo, fecha: i.orden, fechaTexto: i.fechaTexto, vendedor: i.nombreVendedor,
                    operacion: i.tipo === 'caja' ? 'Apertura de caja' : textoForma(i.pedido.formaPago),
                    total: i.tipo === 'caja' ? i.pedido.cajaInicio : i.total
                });
            });
            filas.sort(function (a, b) { return (b.fecha || 0) - (a.fecha || 0); });

            mostrar('vistaCola', filas.length > 0);
            var lista = $('listaCola');
            lista.innerHTML = '';
            filas.forEach(function (h) { lista.appendChild(filaHistorial(h, enCola[h.clientId])); });
            return cola;
        });
    }

    function irA(vista) {
        ['vistaNoPreparada', 'vistaLogin', 'vistaCaja', 'vistaVenta'].forEach(function (v) { mostrar(v, v === vista); });
        actualizarFranja();
        if (vista === 'vistaVenta') { renderCarrito(); irACodigo(); window.setTimeout(avisarVentaRecuperada, 0); }
        if (vista === 'vistaCaja') $('inputCajaInicio').focus();
    }

    // ---------------------------------------------------------------- ingreso

    function renderUsuarios() {
        var alfabetico = (estado.catalogo.usuarios || []).slice().sort(function (a, b) { return a.nombre.localeCompare(b.nombre); });
        // Últimos que entraron en esta PC primero (usuarios-recientes.js, 2026-12-08; el mismo ranking que las pantallas con
        // conexión). Si el archivo faltara, queda el orden alfabético de siempre.
        var todos = window.UsuariosRecientes ? window.UsuariosRecientes.ordenarConGuardados(alfabetico) : alfabetico;
        var filtro = $('inputFiltroUsuario').value.trim().toLowerCase();
        var usuarios = todos.filter(function (u) {
            return !filtro || (u.nombre + ' ' + (u.usuario || '')).toLowerCase().indexOf(filtro) >= 0;
        });
        mostrar('inputFiltroUsuario', todos.length > USUARIOS_PARA_BUSCADOR);
        var cont = $('listaUsuarios');
        cont.innerHTML = '';
        if (todos.length === 0) {
            mensaje('mensajeLogin', 'No hay usuarios guardados en esta PC: alguien tiene que iniciar sesión con internet.');
            return;
        }
        usuarios.forEach(function (u) {
            var b = document.createElement('button');
            b.type = 'button';
            b.className = 'btn btn-outline-primary';
            b.textContent = u.nombre + (u.admin ? ' (admin)' : '');
            b.addEventListener('click', function () {
                estado.usuarioElegido = u;
                Array.prototype.forEach.call(cont.children, function (x) { x.classList.remove('activo'); });
                b.classList.add('activo');
                $('nombrePin').textContent = u.nombre;
                mostrar('formPin', true);
                $('inputPin').value = '';
                $('inputPin').focus();
                mensaje('mensajeLogin', '');
            });
            cont.appendChild(b);
        });
    }

    function entrar(evento) {
        evento.preventDefault();
        var u = estado.usuarioElegido;
        if (!u || !revisarVigencia()) return;
        Pin.verificar(u, $('inputPin').value, Db).then(function (r) {
            $('inputPin').value = '';
            if (!r.ok) { mensaje('mensajeLogin', r.mensaje); return; }
            estado.sesion = { idUsuario: u.id, nombre: u.nombre, admin: !!u.admin, inicio: Date.now() };
            guardarSesion(estado.sesion);
            // Entró con su clave o PIN: pasa a ser el último elegido en esta PC.
            if (window.UsuariosRecientes) window.UsuariosRecientes.registrar(u.id);
            return irSegunCaja();
        }).catch(function (e) { mensaje('mensajeLogin', e.message); });
    }

    // "Salir": tambien se descarta el relevo, asi un F5 no vuelve a entrar solo con el usuario anterior.
    function salir() {
        // Con una venta sin terminar, "Salir" la deja como borrador cerrado: se sube al servidor, no se pierde en silencio.
        if (estado.idBorrador && estado.carrito.length > 0) {
            anotar('salir', '');
            guardarCarrito(true);
        }
        estado.sesion = null;
        estado.carrito = [];
        estado.clientIdCarrito = null;
        estado.observaciones = '';
        estado.idBorrador = null;
        estado.inicioBorrador = 0;
        estado.eventos = [];
        estado.traspasoCambiado = false;
        estado.carritoRecuperado = false;
        borrarSesion(true);
        irA('vistaLogin');
        renderUsuarios();
    }

    // ---------------------------------------------------------------- caja

    function irSegunCaja() {
        return Promise.all([Db.leer('cajas'), recuperarCarrito()]).then(function (valores) {
            var cajas = valores[0];
            var caja = cajas && cajas[claveCaja()];
            return cargarTraspaso().then(function () {
                irA(caja && caja.abierta ? 'vistaVenta' : 'vistaCaja');
            });
        });
    }

    // Venta en curso traida del POS normal (la deja pos-offline-online.js al pasar a sin conexion). Se carga si es de este
    // vendedor y sucursal y no hay otra venta sin conexion a medio hacer; si la hay, espera a que se termine esa.
    function cargarTraspaso() {
        return Db.leer('traspaso').then(function (t) {
            if (!t || !estado.sesion) return;
            if (Date.now() - Number(t.creado) > HORAS_SESION * 3600 * 1000) return Db.borrar('traspaso');
            if (t.idUsuario !== estado.sesion.idUsuario || Number(t.idSucursal) !== idSucursal()) return;
            if (estado.carrito.length > 0) {
                mostrarAviso('Hay una venta traída del POS normal: se carga cuando termines o vacíes esta.');
                return;
            }
            estado.carrito = Array.isArray(t.lineas) ? t.lineas : [];
            estado.clientIdCarrito = t.clientId || null;
            // Mismo codigo que la venta en curso del POS normal: si el servidor ya la tenia, el borrador la actualiza en vez de duplicarla.
            estado.idBorrador = t.clientId || null;
            estado.inicioBorrador = Date.now();
            estado.eventos = [];
            estado.traspasoCambiado = false;
            anotar('traspaso', '');
            estado.observaciones = String(t.observaciones || '').substring(0, MAX_COMENTARIO);
            return Db.borrar('traspaso').then(function () {
                pintarComentario();
                guardarCarrito();
                mostrarAviso('Se trajo la venta en curso del POS normal. Revisá los productos antes de cobrar.');
            });
        }).catch(function (e) { console.warn('POS sin conexión: no se pudo leer la venta traída del POS normal', e); });
    }

    function idSucursal() {
        return estado.catalogo.sucursal ? estado.catalogo.sucursal.id : 0;
    }

    // La caja guardada es por sucursal y vendedor (la PC puede cambiar de sucursal).
    function claveCaja() {
        return Sync.claveCaja(idSucursal(), estado.sesion.idUsuario);
    }

    function abrirCaja(evento) {
        evento.preventDefault();
        if (!revisarVigencia()) return;
        var monto = numero($('inputCajaInicio').value);
        if (!(monto > 0)) { mensaje('mensajeCaja', 'Ingresá un monto mayor a 0.'); return; }
        var ahora = new Date();
        var clientId = uuid();
        var item = {
            clientId: clientId,
            tipo: 'caja',
            idVendedor: estado.sesion.idUsuario,
            nombreVendedor: estado.sesion.nombre,
            idSucursal: estado.catalogo.sucursal ? estado.catalogo.sucursal.id : 0,
            fechaTexto: fechaTexto(ahora),
            pedido: {
                clientId: clientId,
                idVendedor: estado.sesion.idUsuario,
                idSucursalPOS: estado.catalogo.sucursal ? estado.catalogo.sucursal.id : 0,
                fechaLocal: fechaLocalIso(ahora),
                cajaInicio: monto,
                causaCorte: estado.causa
            }
        };
        Db.encolar(item)
            .then(function () { return agregarHistorial(item, 'Apertura de caja'); })
            .then(function () { return Db.leer('cajas'); })
            .then(function (cajas) {
                cajas = cajas || {};
                cajas[claveCaja()] = { abierta: true, offline: true, fechaInicio: item.pedido.fechaLocal, informado: ahora.toISOString() };
                return Db.guardar('cajas', cajas);
            })
            .then(function () { $('inputCajaInicio').value = ''; return refrescarCola(); })
            .then(function () { irA('vistaVenta'); })
            .catch(function (e) { mensaje('mensajeCaja', 'No se pudo abrir la caja: ' + e.message); });
    }

    // ---------------------------------------------------------------- carrito

    function renderCarrito() {
        var cuerpo = $('cuerpoCarrito');
        cuerpo.innerHTML = '';
        estado.carrito.forEach(function (l, i) {
            var tr = document.createElement('tr');
            // Anulada con "Quitar": queda tachada, sin sumar y sin boton (no se puede deshacer, como en el POS normal).
            if (l.anulado) tr.className = 'fila-anulada';
            var precio = precioLinea(l, 'Efectivo');
            [l.nombre, l.cantKg.toLocaleString('es-AR', { maximumFractionDigits: 3 }), dinero(precio), dinero(precio * l.cantKg)].forEach(function (texto, j) {
                var td = document.createElement('td');
                td.textContent = texto;
                if (j > 0) td.className = 'text-end';
                tr.appendChild(td);
            });
            var tdQuitar = document.createElement('td');
            if (l.anulado) {
                tdQuitar.className = 'sin-tachar text-muted';
                tdQuitar.textContent = 'Anulada';
            } else {
                var b = document.createElement('button');
                b.type = 'button';
                b.className = 'btn btn-sm btn-outline-danger';
                b.textContent = 'Quitar';
                b.addEventListener('click', function () { quitarLinea(i); });
                tdQuitar.appendChild(b);
            }
            tr.appendChild(tdQuitar);
            cuerpo.appendChild(tr);
        });
        $('contadorAnuladas').textContent = Carrito.textoAnuladas(estado.carrito);
        actualizarMontos();
        mostrar('btnVaciar', estado.carrito.length > 0);
        if (estado.carrito.length === 0) estado.clientIdCarrito = null;
        renderBotonesPago();
        pintarComentario();
        guardarCarrito();
    }

    // "Quitar": pregunta como el POS normal (Enter = Si, N = No) y deja la linea ANULADA en vez de borrarla, asi queda el
    // registro de que el operador la cargo y la anulo. El servidor genera la linea en negativo que la compensa.
    function quitarLinea(indice) {
        var linea = estado.carrito[indice];
        if (!linea || linea.anulado) return;
        confirmar('¿Eliminar el producto?', linea.nombre, 'Sí', { cancelar: 'No', atajoNo: true }).then(function (si) {
            if (!si) { irACodigo(); return; }
            linea.anulado = true;
            cambioElCarrito();
            anotar('quitado', linea.nombre + ' ' + linea.cantKg);
            renderCarrito();
            irACodigo();
            evaluarVueltaSola();
        });
    }

    // "Cancelar venta": anula TODAS las lineas y guarda la venta en cero (queda el registro de lo cargado y anulado). Distinto
    // del POS normal solo en que alla se descarta; igual que alla, sale en Efectivo, sin pago mixto y sin ticket.
    function cancelarVenta() {
        if (!estado.carrito.length || estado.registrando) return;
        confirmar('¿Cancelar la venta?', 'Se guarda con todos los productos anulados y total ' + dinero(0) + '.', 'Sí, cancelar', { cancelar: 'No', atajoNo: true }).then(function (si) {
            if (!si) { irACodigo(); return; }
            anotar('cancelada', '');
            ejecutarCancelacion();
        });
    }

    // Anula todas las lineas y guarda la venta en cero (sin preguntar: la confirmacion ya la dio quien llama).
    function ejecutarCancelacion() {
        estado.carrito = Carrito.anularTodas(estado.carrito);
        // Cambio el contenido: si era una venta traida del POS normal ya guardada alla, esta lleva otro identificador.
        cambioElCarrito();
        renderCarrito();
        registrarVenta('Efectivo', false, 0, 0, { cancelada: true });
    }

    // ---------------------------------------------------------------- comentario de la venta (F3)

    function normalizarComentario(texto) {
        return String(texto == null ? '' : texto).replace(/\r\n/g, '\n').substring(0, MAX_COMENTARIO);
    }

    // Boton marcado (con un "1") y renglon debajo de la tabla cuando la venta tiene comentario.
    function pintarComentario() {
        var hay = estado.observaciones.trim().length > 0;
        $('btnComentario').classList.toggle('con-texto', hay);
        $('btnComentario').title = hay ? 'Editar el comentario de la venta' : 'Agregar comentario a la venta';
        var renglon = $('lineaComentario');
        renglon.hidden = !hay;
        renglon.textContent = hay ? 'Comentario: ' + estado.observaciones.trim() : '';
    }

    function comentarioAbierto() { return !$('capaComentario').hidden; }

    function abrirComentario() {
        if (hayDialogo() || $('vistaVenta').hidden) return;
        $('txtComentario').value = estado.observaciones;
        $('contadorComentario').textContent = String($('txtComentario').value.length);
        mostrar('capaComentario', true);
        var t = $('txtComentario');
        t.focus();
        t.selectionStart = t.selectionEnd = t.value.length;
    }

    // Cierra el cuadro y devuelve el foco a donde estaba el cajero (sin soltar el paso en que iba).
    function cerrarComentario() {
        mostrar('capaComentario', false);
        if (estado.paso === 'pago') $('tarjetaPago').focus();
        else if (estado.paso === 'cantidad' && !$('inputCantidad').disabled) $('inputCantidad').focus();
        else $('inputCodigo').focus();
    }

    function guardarComentario() {
        estado.observaciones = normalizarComentario($('txtComentario').value);
        pintarComentario();
        guardarCarrito();
        cerrarComentario();
    }

    // El carrito en curso se guarda en la PC en cada cambio: un corte de luz o una recarga no lo pierde (mismo criterio
    // que el borrador del POS normal). Se recupera solo para el mismo vendedor, con su clientId (venta traida del POS normal).
    // cerrado=true: se deja la venta sin terminar (cierre de la pagina o «Salir»); ver guardarBorradorEnPc.
    function guardarCarrito(cerrado) {
        if (!estado.sesion) return;
        asegurarBorrador();
        Db.guardar('carrito', {
            idVendedor: estado.sesion.idUsuario, lineas: estado.carrito, clientId: estado.clientIdCarrito, observaciones: estado.observaciones,
            idBorrador: estado.idBorrador, inicioBorrador: estado.inicioBorrador, eventos: estado.eventos,
            traspasoCambiado: estado.traspasoCambiado
        }).catch(function (e) { console.warn('No se pudo guardar el carrito sin conexión', e); });
        guardarBorradorEnPc(cerrado === true);
    }

    function recuperarCarrito() {
        return Db.leer('carrito').then(function (c) {
            var propio = c && estado.sesion && c.idVendedor === estado.sesion.idUsuario && Array.isArray(c.lineas);
            estado.carrito = propio ? c.lineas : [];
            estado.clientIdCarrito = propio && c.lineas.length ? (c.clientId || null) : null;
            estado.observaciones = propio && c.lineas.length ? normalizarComentario(c.observaciones) : '';
            var conVenta = propio && c.lineas.length > 0;
            estado.idBorrador = conVenta ? (c.idBorrador || null) : null;
            estado.inicioBorrador = conVenta ? (Number(c.inicioBorrador) || 0) : 0;
            estado.eventos = conVenta && Array.isArray(c.eventos) ? c.eventos : [];
            estado.traspasoCambiado = conVenta && c.traspasoCambiado === true;
            estado.carritoRecuperado = conVenta;
            // Cierre de la pagina anotado en pagehide (ver cerrarBorradorAlSalir): pasa a la bitacora con su hora real.
            var cierre = conVenta && estado.idBorrador && Borrador ? Borrador.leerCierre(window.localStorage, estado.idBorrador) : 0;
            if (cierre) {
                estado.eventos = Borrador.agregarEvento(estado.eventos, 'cierre', '', cierre);
                Borrador.borrarCierre(window.localStorage, estado.idBorrador);
            }
            if (conVenta) anotar('reabierta', '');
            // El carrito guardado era de otro vendedor: queda como borrador cerrado para que se suba al servidor, no se pierde.
            if (c && Array.isArray(c.lineas) && c.lineas.length && !propio && c.idBorrador) cerrarBorradorEnPc(c.idBorrador);
        }).catch(function () { estado.carrito = []; estado.clientIdCarrito = null; estado.observaciones = ''; estado.idBorrador = null; estado.eventos = []; estado.carritoRecuperado = false; });
    }

    // ---------------------------------------------------------------- borrador de la venta en curso (2026-12-25)

    // Anota un hecho en la bitacora del carrito (se guarda con el proximo guardarCarrito).
    function anotar(tipo, detalle) {
        if (!Borrador) return;
        estado.eventos = Borrador.agregarEvento(estado.eventos, tipo, detalle, Date.now());
    }

    // El carrito con productos siempre tiene su codigo de borrador; uno vacio no.
    function asegurarBorrador() {
        if (estado.carrito.length === 0) return;
        if (!estado.idBorrador) { estado.idBorrador = uuid(); estado.inicioBorrador = Date.now(); }
        if (!estado.inicioBorrador) estado.inicioBorrador = Date.now();
    }

    // Guarda en la PC lo que hay que subir si esta venta queda abandonada. cerrado=true: la pagina se cierra / se sale / cambia
    // el vendedor, se puede subir ya; si no, se renueva la senal (cada cambio y cada 15 s) y solo se sube si deja de llegar.
    function guardarBorradorEnPc(cerrado) {
        if (!Borrador || !estado.sesion || !estado.idBorrador || estado.carrito.length === 0 || !estado.catalogo) return Promise.resolve();
        var ahora = Date.now();
        var idSuc = idSucursal();
        var precio = function (l) { return precioLinea(l, 'Efectivo'); };
        var idCorte = function (codigo) { var pr = Buscar && Buscar.porCodigo ? Buscar.porCodigo(estado.catalogo, codigo) : null; return pr ? pr.id : 0; };
        var item = {
            clientId: estado.idBorrador,
            idSucursal: idSuc,
            idVendedor: estado.sesion.idUsuario,
            nombreVendedor: estado.sesion.nombre,
            orden: estado.inicioBorrador,
            ultimaSenal: ahora,
            cerrado: !!cerrado,
            traspasoCambiado: estado.traspasoCambiado,
            pedido: {
                clientId: estado.idBorrador,
                idVendedor: estado.sesion.idUsuario,
                idSucursalPOS: idSuc,
                payload: Borrador.armarPayload({
                    lineas: Borrador.armarLineas(estado.carrito, precio, idCorte),
                    idSucursal: idSuc,
                    idVendedor: estado.sesion.idUsuario,
                    idPersona: estado.catalogo.idConsumidorFinal,
                    observaciones: normalizarComentario(estado.observaciones).trim(),
                    inicioMs: estado.inicioBorrador,
                    ultimaSenalMs: ahora,
                    eventos: estado.eventos
                })
            }
        };
        return Db.guardarBorrador(item).catch(function (e) { console.warn('No se pudo guardar el borrador de la venta sin conexión', e); });
    }

    // Marca como cerrado un borrador guardado (por su codigo) para que se suba ya.
    function cerrarBorradorEnPc(idBorrador) {
        return Db.leerBorrador(idBorrador).then(function (b) {
            if (!b || b.cerrado) return null;
            b.cerrado = true;
            return Db.guardarBorrador(b);
        }).catch(function (e) { console.warn('No se pudo cerrar el borrador de la venta sin conexión', e); });
    }

    // La pagina se cierra, se recarga o se va a otro lado con una venta sin terminar: queda cerrada para subirse.
    function cerrarBorradorAlSalir() {
        if (!estado.idBorrador || estado.carrito.length === 0 || estado.registrando) return;
        if (Borrador) Borrador.marcarCierre(window.localStorage, estado.idBorrador, Date.now());
    }

    // Venta recuperada al abrir: el cajero elige Continuar o Cancelar venta (sin Esc ni clic afuera). Hasta elegir no se puede
    // empezar otra venta: el aviso tapa la pantalla.
    function avisarVentaRecuperada() {
        if (!estado.carritoRecuperado || estado.carrito.length === 0 || !Borrador) return;
        estado.carritoRecuperado = false;
        var texto = Borrador.textoVentaSinTerminar(estado.inicioBorrador || Date.now(), Carrito.activas(estado.carrito).length, dinero(totalCon('Efectivo')));
        confirmar('Venta sin terminar', texto + ' ¿La continuás o la cancelás?', 'Continuar', { cancelar: 'Cancelar venta', obligatorio: true }).then(function (continuar) {
            if (continuar) { anotar('continuada', ''); guardarCarrito(); irACodigo(); return; }
            anotar('cancelada', '');
            ejecutarCancelacion();
        });
    }

    // "Cobrar con": un boton por forma con su tecla y el total con esa forma. La elegida queda resaltada y mas grande.
    function renderBotonesPago() {
        var cont = $('botonesPago');
        cont.innerHTML = '';
        var hay = hayLineasActivas();
        cont.classList.toggle('con-eleccion', !!estado.forma);
        FORMAS.forEach(function (f) {
            var b = document.createElement('button');
            b.type = 'button';
            b.className = 'btn ' + (f.noDisponible ? 'btn-outline-secondary no-disponible' : 'btn-outline-primary')
                + (estado.forma === f ? ' elegida' : '');
            b.disabled = !hay && !f.noDisponible;
            if (f.noDisponible) { b.setAttribute('aria-disabled', 'true'); b.title = 'No disponible sin conexión'; }
            var tecla = document.createElement('span');
            tecla.className = 'tecla';
            tecla.textContent = f.tecla;
            b.appendChild(tecla);
            b.appendChild(document.createTextNode(f.texto));
            var small = document.createElement('small');
            small.textContent = f.noDisponible ? 'no disponible' : (hay && !f.mixto ? dinero(totalCon(f.clave)) : '');
            b.appendChild(small);
            b.addEventListener('click', function () { elegirForma(f); });
            cont.appendChild(b);
        });
    }

    // ---------------------------------------------------------------- codigo y cantidad

    function balanzaLista() { return !!(window.CarnisysBalanza && window.CarnisysBalanza.estaDisponible()); }

    // La cantidad de un pesable sale de la balanza solo si esta activa (no la desactivo el cajero) y responde.
    function balanzaLeyendo() { return estado.balanzaActiva && balanzaLista(); }

    function pesoActual() {
        var l = balanzaLista() && window.CarnisysBalanza.lecturaVigente ? window.CarnisysBalanza.lecturaVigente() : null;
        return l && l.peso > 0 ? Number(l.peso) : 0;
    }

    function textoKg(n) { return Number(n).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3 }); }

    // Taras de balanza (Scripts/carnisys-tara.js), sin conexion SOLO como aviso: no frena ni guarda la tara en la venta. La
    // configuracion la deja la app con conexion en localStorage (Views/Shared/_PosOffline.cshtml).
    function crearDetectorTara() {
        if (!window.CarnisysTara) return null;
        var cfg = {};
        try { cfg = JSON.parse(window.localStorage.getItem('carnisys-tara-config') || '{}') || {}; } catch (e) { cfg = {}; }
        if (cfg.avisoHabilitado === false) return null;
        var almacen = null;
        try { almacen = window.localStorage || null; } catch (e) { almacen = null; }
        return window.CarnisysTara.create({
            taraMinimaKg: cfg.taraMinimaKg, minutosTaraRecordada: cfg.minutosTaraRecordada,
            // La misma tara que el POS con conexion y las pantallas de carga de la PC (2026-12-11).
            storage: almacen, storageKey: window.CarnisysTara.CLAVE_COMPARTIDA || 'carnisys-tara-balanza'
        });
    }
    var detectorTara = crearDetectorTara();

    function alimentarDetectorTara(data) {
        if (!detectorTara || !window.CarnisysBalanzaUtils) return;
        var lectura = window.CarnisysBalanzaUtils.normalize(data);
        // Lecturas intermedias del agente 2.2+ (la trama corta del peso estable antes del 0 de la TARA, 2026-12-12).
        detectorTara.registrarRecientes(lectura);
        // Sin peso (la balanza aplica la TARA y no responde): se marca para la regla 2c.
        if (window.CarnisysTara.sinPeso(lectura)) {
            detectorTara.marcarSilencio(lectura.error, lectura.secuencia, undefined, lectura.codigo);
            return;
        }
        detectorTara.registrarLectura({ peso: lectura.peso, inestable: lectura.inestable === true, secuencia: lectura.secuencia });
    }

    // Etiqueta ambar dentro del recuadro de la balanza.
    function agregarAvisoTara() {
        var taraKg = detectorTara ? detectorTara.estado().taraKg : 0;
        if (!(taraKg > 0)) return;
        var chip = document.createElement('span');
        chip.className = 'tara-aviso';
        var aproximada = detectorTara.estado().aproximada;
        // Tara aproximada (error de la balanza al tarar, 2026-12-12): "al menos" ese valor; se corrige levantando la bolsa.
        chip.textContent = 'Tara ' + (aproximada ? '≥ ' : '') + textoKg(taraKg) + ' kg ×';
        chip.title = (aproximada ? window.CarnisysTara.textoTara(detectorTara.estado(), textoKg(taraKg)) + ' ' : '') + 'Tocar si la balanza no tiene tara';
        // Tocarla borra la tara a mano (2026-12-11). No llega al recuadro, que al tocarlo prende o apaga la balanza.
        chip.addEventListener('click', function (e) {
            e.preventDefault();
            e.stopPropagation();
            detectorTara.quitarTara();
            pintarBalanza();
        });
        $('balanzaDetalle').appendChild(document.createTextNode(' '));
        $('balanzaDetalle').appendChild(chip);
    }

    function pintarBalanza() {
        var caja = $('balanzaEstado');
        var leyendo = balanzaLeyendo();
        caja.className = 'balanza-estado ' + (leyendo ? 'on' : 'off');
        caja.setAttribute('aria-pressed', String(estado.balanzaActiva));
        var peso = leyendo ? pesoActual() : 0;
        if (!estado.balanzaActiva) {
            $('balanzaTitulo').textContent = 'Balanza desactivada';
            $('balanzaDetalle').textContent = 'carga a mano · * o tocar: leer la balanza';
        } else if (!leyendo) {
            $('balanzaTitulo').textContent = 'Balanza no conectada';
            $('balanzaDetalle').textContent = 'carga a mano';
        } else {
            $('balanzaTitulo').textContent = 'Balanza activa';
            $('balanzaDetalle').textContent = (peso > 0 ? textoKg(peso) + ' kg' : 'sin peso') + ' · * o tocar: cargar a mano';
            agregarAvisoTara();
        }
    }

    function esPesableEnPantalla() { return !!(estado.paso === 'cantidad' && estado.seleccion && estado.seleccion.resultado.pesable); }

    // Prepara Cantidad para el producto en pantalla. Pesable con balanza: muestra el peso y no se escribe. Pesable sin
    // balanza (desactivada o sin conexion): vacia para escribir los kg. Por unidad: siempre se escribe (arranca en 1).
    function prepararCantidad(vaciar) {
        var sel = estado.seleccion;
        if (!sel) return;
        var cant = $('inputCantidad');
        var r = sel.resultado;
        if (r.pesable) {
            $('labelCantidad').textContent = 'Cantidad (kg)';
            if (balanzaLeyendo()) {
                var peso = pesoActual();
                cant.value = peso > 0 ? textoKg(peso) : '';
                cant.readOnly = true;
                $('textoProducto').textContent = r.nombre + ' · ' + dinero(r.precioKg) + '/kg · toma el peso de la balanza; Enter agrega.';
            } else {
                if (vaciar || cant.readOnly) cant.value = '';
                cant.readOnly = false;
                $('textoProducto').textContent = r.nombre + ' · ' + dinero(r.precioKg) + '/kg · escribí los kg y Enter'
                    + (estado.balanzaActiva ? ' (la balanza no responde).' : '.');
            }
        } else {
            $('labelCantidad').textContent = 'Cantidad (unidades)';
            cant.readOnly = false;
            if (!cant.value) cant.value = '1';
            $('textoProducto').textContent = r.nombre + ' · ' + dinero(r.precioKg) + ' · escribí la cantidad y Enter.';
        }
    }

    // Cantidad que se agregaria con Enter: el peso de la balanza (pesable con balanza) o lo escrito.
    function cantidadEnPantalla() {
        if (!estado.seleccion) return 0;
        if (estado.seleccion.resultado.pesable && balanzaLeyendo()) return pesoActual();
        var n = numero($('inputCantidad').value);
        return n > 0 ? n : 0;
    }

    // Subtotal del producto en pantalla (precio en efectivo, como el carrito).
    function subtotalEnPantalla() {
        var sel = estado.seleccion;
        if (!sel) return 0;
        var precio = precioLinea({ precioBase: sel.resultado.precioKg, origenPrecio: sel.resultado.origenPrecio }, 'Efectivo');
        return redondear(precio * cantidadEnPantalla());
    }

    // Subtotal en vivo y total que ya lo suma (cuanto le saldria al cliente), con la fila del producto sin agregar.
    function actualizarMontos() {
        var sub = subtotalEnPantalla();
        $('textoSubtotal').textContent = dinero(sub);
        $('textoTotal').textContent = dinero(redondear(totalCon('Efectivo') + sub));
        $('textoTotalNota').textContent = sub > 0 ? 'incluye ' + estado.seleccion.resultado.nombre + ' (todavía sin agregar)' : '';
        var vieja = $('filaPendiente');
        if (vieja) vieja.remove();
        if (!(sub > 0)) return;
        var r = estado.seleccion.resultado;
        var tr = document.createElement('tr');
        tr.id = 'filaPendiente';
        tr.className = 'pendiente';
        var cant = cantidadEnPantalla();
        var precio = precioLinea({ precioBase: r.precioKg, origenPrecio: r.origenPrecio }, 'Efectivo');
        [r.nombre + ' (sin agregar)', cant.toLocaleString('es-AR', { maximumFractionDigits: 3 }), dinero(precio), dinero(sub), ''].forEach(function (texto, j) {
            var td = document.createElement('td');
            td.textContent = texto;
            if (j > 0) td.className = 'text-end';
            tr.appendChild(td);
        });
        $('cuerpoCarrito').appendChild(tr);
    }

    // * o tocar el recuadro: activa o desactiva la balanza. Con un pesable en pantalla, Cantidad pasa al peso o queda vacia
    // para escribir (igual que el POS normal: al desactivarla nunca queda un peso viejo para un Enter distraido).
    function alternarBalanza() {
        estado.balanzaActiva = !estado.balanzaActiva;
        if (estado.balanzaActiva && !balanzaLista()) mensaje('mensajeVenta', 'No hay balanza conectada: seguís cargando a mano.');
        else mensaje('mensajeVenta', '');
        pintarBalanza();
        if (esPesableEnPantalla()) {
            prepararCantidad(true);
            $('inputCantidad').focus();
            $('inputCantidad').select();
        } else if (estado.paso === 'codigo') {
            $('inputCodigo').focus();
        }
        actualizarMontos();
    }

    // ---------------------------------------------------------------- aviso de Fin bloqueado

    function mostrarAvisoFin(tipo, html) {
        var a = $('avisoFin');
        a.className = 'aviso-fin ' + tipo;
        void a.offsetWidth; // reinicia la sacudida si se vuelve a bloquear
        $('avisoFinIcono').textContent = tipo === 'listo' ? '✓' : '!';
        $('avisoFinTexto').innerHTML = html;
        a.hidden = false;
        $('inputCodigo').classList.toggle('campo-bloqueo', tipo === 'bloqueado');
    }

    function ocultarAvisoFin() {
        $('avisoFin').hidden = true;
        $('inputCodigo').classList.remove('campo-bloqueo');
        estado.bloqueoFin = false;
    }

    // Se resolvio lo que frenaba el cobro (se agrego el producto o se borro el codigo): el aviso pasa a verde.
    function avisarQueYaSePuede(motivo) {
        if (!estado.bloqueoFin) return;
        estado.bloqueoFin = false;
        mostrarAvisoFin('listo', '<b>' + escaparHtml(motivo) + '</b> Ahora sí podés finalizar la venta con <span class="tecla-ayuda">Fin</span>.');
    }

    function escaparHtml(s) {
        return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
    }

    // Vuelve al campo Codigo (paso inicial): suelta el producto en espera y la forma de pago elegida.
    function irACodigo() {
        estado.paso = 'codigo';
        estado.seleccion = null;
        estado.forma = null;
        var cant = $('inputCantidad');
        cant.value = '';
        cant.disabled = true;
        cant.readOnly = false;
        cant.classList.remove('campo-activo');
        $('labelCantidad').textContent = 'Cantidad';
        $('tarjetaPago').classList.remove('activa');
        limpiarCobro();
        renderBotonesPago();
        actualizarMontos();
        $('inputCodigo').focus();
    }

    // Cantidad para un codigo que se agrega directo, mismo criterio que pos-product.js: etiqueta de peso > codigo escaneado
    // (EAN valido: 1, aunque sea pesable, porque la etiqueta ya trae el precio).
    function cantidadDirecta(resultado, codigo) {
        if (resultado.cantidadSugerida) return Number(resultado.cantidadSugerida);
        if (Buscar.esEan13Valido(codigo) || Buscar.esEan8Valido(codigo)) return 1;
        return 0;
    }

    // Enter en Codigo: un codigo escaneado o una etiqueta de balanza se agregan directo; si no, pasa a Cantidad con el peso
    // de la balanza (pesable) o 1 (unitario) para confirmar con Enter.
    function leerCodigo(codigo) {
        codigo = String(codigo || '').trim();
        if (!codigo) return;
        var r = Buscar.buscarProducto(codigo, $('chkPrecioManual').checked, estado.catalogo);
        if (r.error || r.success === false) {
            mensaje('mensajeVenta', r.error || r.message);
            $('inputCodigo').select();
            return;
        }
        mensaje('mensajeVenta', '');
        var directa = cantidadDirecta(r, codigo);
        if (directa > 0) {
            if (agregarLinea(r, directa, false)) $('textoProducto').textContent = 'Agregado: ' + r.nombre + '.';
            return;
        }
        estado.paso = 'cantidad';
        estado.seleccion = { resultado: r, codigo: codigo };
        var cant = $('inputCantidad');
        cant.disabled = false;
        cant.value = '';
        cant.classList.add('campo-activo');
        prepararCantidad(true);
        actualizarMontos();
        cant.focus();
        cant.select();
    }

    // Cada lectura (o cambio de estado) de la balanza: recuadro, Cantidad de un pesable y subtotal al dia. Si la balanza
    // deja de responder con un pesable en pantalla, Cantidad pasa a escribirse a mano.
    function alLeerPeso() {
        pintarBalanza();
        if (esPesableEnPantalla()) {
            var cant = $('inputCantidad');
            var estabaLeyendo = cant.readOnly;
            prepararCantidad(false);
            if (estabaLeyendo && !cant.readOnly) { cant.value = ''; cant.focus(); }
        }
        actualizarMontos();
    }

    // Enter en Cantidad. Pesable sin tocar el campo: se exige el peso estable de la balanza (como el POS normal); con un
    // numero escrito a mano, manda lo escrito.
    function confirmarCantidad() {
        var sel = estado.seleccion;
        if (!sel) { irACodigo(); return; }
        var cant = $('inputCantidad');
        var valor;
        var deBalanza = false;
        if (sel.resultado.pesable && balanzaLeyendo()) {
            var v = window.CarnisysBalanza.validarParaAgregar();
            if (!v.ok) { mensaje('mensajeVenta', v.mensaje + ' O apretá * para cargarla a mano.'); cant.select(); return; }
            valor = Number(v.lectura.peso);
            deBalanza = true;
        } else {
            valor = numero(cant.value);
        }
        if (!(valor > 0)) { mensaje('mensajeVenta', 'Cantidad inválida.'); cant.select(); return; }
        if (agregarLinea(sel.resultado, valor, deBalanza)) $('textoProducto').textContent = 'Agregado: ' + sel.resultado.nombre + '. Seguí con otro código o Fin para cobrar.';
    }

    // Una venta traida del POS normal conserva su identificador mientras no se toque: si el servidor ya la habia guardado, al
    // subirla no se duplica. Si se agrega o quita algo ya es otra venta y lleva uno nuevo; con el viejo el servidor la tomaria
    // por la ya guardada y lo agregado se perderia sin aviso (2026-11-28).
    // El borrador conserva su codigo, pero anota que ya no es la misma venta (ver subirBorradores en pos-offline-sync.js).
    function cambioElCarrito() {
        if (estado.clientIdCarrito) estado.traspasoCambiado = true;
        estado.clientIdCarrito = null;
    }

    function agregarLinea(r, cantidad, deBalanza) {
        if (estado.carrito.length >= (estado.config.maxLineas || 300)) { mensaje('mensajeVenta', 'La venta llegó al máximo de líneas.'); return false; }
        estado.carrito.push({
            codigo: r.codigo,
            nombre: r.nombre,
            cantKg: redondearCantidad(cantidad),
            precioBase: r.precioKg,
            origenPrecio: r.origenPrecio,
            balanza: deBalanza,
            // Historial de pesadas (2026-12-26): la venta sube con el codigo de la pesada de cada linea.
            idPesada: deBalanza ? window.CarnisysBalanza.tomarPesada() : null
        });
        cambioElCarrito();
        anotar('agregado', r.nombre + ' ' + redondearCantidad(cantidad) + (deBalanza ? ' (balanza)' : ''));
        mensaje('mensajeVenta', '');
        $('inputCodigo').value = '';
        $('chkPrecioManual').checked = false;
        estado.seleccion = null;
        renderCarrito();
        irACodigo();
        avisarQueYaSePuede(r.nombre + ' agregado.');
        return true;
    }

    // Para el historial de pesadas: 'empresa.sucursal.usuario', o null antes de elegir vendedor.
    function quienPesa() {
        return estado.sesion && estado.catalogo && estado.catalogo.idEmpresa
            ? [estado.catalogo.idEmpresa, idSucursal(), estado.sesion.idUsuario].join('.') : null;
    }

    function redondearCantidad(n) { return Math.round(n * 1000) / 1000; }

    // ---------------------------------------------------------------- busqueda F10

    function abrirBusqueda() {
        mostrar('capaBuscar', true);
        $('inputBuscar').value = $('inputCodigo').value;
        renderBusqueda();
        $('inputBuscar').focus();
    }

    function renderBusqueda() {
        var lista = $('listaBuscar');
        lista.innerHTML = '';
        Buscar.buscarPorTexto($('inputBuscar').value, estado.catalogo, 100).forEach(function (p) {
            var b = document.createElement('button');
            b.type = 'button';
            var izq = document.createElement('span');
            izq.textContent = p.codigo + ' · ' + p.nombre;
            var der = document.createElement('span');
            der.textContent = dinero(p.precio);
            b.appendChild(izq);
            b.appendChild(der);
            b.addEventListener('click', function () {
                mostrar('capaBuscar', false);
                $('inputCodigo').value = String(p.codigo);
                leerCodigo(String(p.codigo));
            });
            lista.appendChild(b);
        });
    }

    // ---------------------------------------------------------------- cobro

    // Aviso o pregunta con SweetAlert (copia local, ver pos-offline.html); sin la libreria, el dialogo del navegador.
    // Marca propia de "aviso abierto": Swal.isVisible() sigue en true durante la animacion de cierre y bloqueaba los atajos
    // que el cajero apretaba enseguida (visto en la prueba del 2026-11-27).
    function conDialogo(promesa) {
        estado.dialogo = true;
        return promesa.then(function (r) { estado.dialogo = false; return r; }, function (e) { estado.dialogo = false; throw e; });
    }

    function avisar(icono, titulo, texto) {
        if (window.Swal) {
            return conDialogo(window.Swal.fire({
                icon: icono, title: titulo, text: texto, confirmButtonText: 'Aceptar', returnFocus: false,
                // Foco en Aceptar: Enter lo cierra y se sigue vendiendo sin tocar el mouse.
                focusConfirm: true, didOpen: enfocarAceptar
            }));
        }
        window.alert(titulo + (texto ? '\n' + texto : ''));
        return Promise.resolve();
    }

    // Aviso de "Venta registrada" que pregunta si se imprime el ticket (2026-12-19, pedido del usuario: antes salia solo).
    // Resuelve 'ticket', 'pdf' o 'no'. Atajos (pedido del usuario, 2026-12-19): 1 = No imprimir, 2 = Imprimir ticket, 3 = PDF
    // (el comprobante en PDF que el POS con conexion abre en otra pestaña); Enter (foco en "Imprimir ticket") imprime el
    // ticket; Esc no hace nada.
    // Sin clic afuera: un clic suelto no tiene que decidir por el cajero. Sin la libreria, el confirm del navegador.
    function preguntarTicket(titulo, texto) {
        if (window.Swal) {
            var atajos = function (e) {
                if (e.key !== '1' && e.key !== '2' && e.key !== '3') return;
                e.preventDefault();
                if (e.key === '1') window.Swal.clickCancel();
                else if (e.key === '2') window.Swal.clickConfirm();
                else window.Swal.clickDeny();
            };
            return conDialogo(window.Swal.fire({
                icon: 'success', title: titulo, text: texto, showCancelButton: true, showDenyButton: true,
                confirmButtonText: 'Imprimir ticket (2)', denyButtonText: 'PDF (3)', cancelButtonText: 'No imprimir (1)',
                // "PDF" usa el boton de rechazo de Swal (el tercero): se le saca el rojo de peligro.
                denyButtonColor: '#2b6cb0',
                focusConfirm: true, allowOutsideClick: false, returnFocus: false,
                didOpen: function () { enfocarAceptar(); document.addEventListener('keydown', atajos, true); },
                willClose: function () { document.removeEventListener('keydown', atajos, true); }
            })).then(function (r) { return r.isConfirmed ? 'ticket' : (r.isDenied ? 'pdf' : 'no'); });
        }
        return Promise.resolve(window.confirm(titulo + '\n' + texto + '\n\n¿Imprimir el ticket?') ? 'ticket' : 'no');
    }

    // Saca el comprobante de una venta: 'ticket' (agente de impresion o dialogo del navegador) o 'pdf' (otra pestaña).
    // Una falla solo se avisa: la venta ya esta guardada.
    function sacarComprobante(modo, venta) {
        var encabezado = estado.catalogo ? estado.catalogo.ticket : null;
        var hacer = modo === 'pdf' ? window.PosOfflinePdf.abrir : Ticket.imprimir;
        return Promise.resolve().then(function () { return hacer(venta, encabezado); })
            .catch(function (e) { console.warn('POS sin conexión: no se pudo sacar el ' + modo, e); });
    }

    // opciones: { cancelar: texto del boton de rechazo, atajoNo: la tecla N lo aprieta (como el "Eliminar el producto" del POS normal) }.
    function confirmar(titulo, texto, boton, opciones) {
        opciones = opciones || {};
        if (window.Swal) {
            var teclaNo = function (e) {
                if (String(e.key).toLowerCase() !== 'n') return;
                e.preventDefault();
                window.Swal.clickCancel();
            };
            return conDialogo(window.Swal.fire({
                icon: 'question', title: titulo, text: texto, showCancelButton: true, confirmButtonText: boton,
                cancelButtonText: opciones.cancelar || 'Cancelar', returnFocus: false,
                // obligatorio: hay que elegir una de las dos (Esc y clic afuera no cierran).
                allowEscapeKey: !opciones.obligatorio, allowOutsideClick: !opciones.obligatorio,
                didOpen: function () { if (opciones.atajoNo) document.addEventListener('keydown', teclaNo, true); },
                willClose: function () { document.removeEventListener('keydown', teclaNo, true); }
            })).then(function (r) { return r.isConfirmed; });
        }
        return Promise.resolve(window.confirm(titulo + '\n' + texto));
    }

    function hayDialogo() { return estado.dialogo === true; }

    // Devuelve el foco al boton Aceptar del aviso abierto (la impresion por el navegador se lo lleva al iframe del ticket).
    function enfocarAceptar() {
        if (!window.Swal || !window.Swal.isVisible()) return;
        var boton = window.Swal.getConfirmButton();
        if (!boton) return;
        window.focus();
        boton.focus();
    }

    // Fin: pasa a "Cobrar con" (sin productos, avisa y queda en Codigo).
    function irAPago() {
        // Con algo en Codigo (un producto leido sin agregar o un codigo a medio escribir) no se cobra: se perderia o quedaria
        // afuera sin que el cajero lo note.
        var codigoEscrito = $('inputCodigo').value.trim();
        if (codigoEscrito) {
            estado.bloqueoFin = true;
            var queHay = estado.seleccion
                ? '<b>' + escaparHtml(estado.seleccion.resultado.nombre) + '</b> está en pantalla sin agregar'
                : 'El código <b>' + escaparHtml(codigoEscrito) + '</b> no se agregó';
            mostrarAvisoFin('bloqueado', '<b>No se puede finalizar la venta.</b> ' + queHay
                + '. Apretá <span class="tecla-ayuda">Enter</span> para agregarlo o <span class="tecla-ayuda">Esc</span> para borrarlo.');
            if (estado.paso === 'cantidad') $('inputCantidad').focus(); else $('inputCodigo').select();
            return;
        }
        if (!hayLineasActivas()) {
            mensaje('mensajeVenta', estado.carrito.length
                ? 'Todos los productos están anulados: no hay nada para cobrar. Usá «Cancelar venta» para guardarla en cero.'
                : 'No hay productos para cobrar.');
            $('inputCodigo').focus();
            return;
        }
        ocultarAvisoFin();
        estado.paso = 'pago';
        estado.seleccion = null;
        estado.forma = null;
        var cant = $('inputCantidad');
        cant.value = '';
        cant.disabled = true;
        cant.classList.remove('campo-activo');
        limpiarCobro();
        $('textoCobro').textContent = 'Elegí cómo cobra: 1 a 7.';
        renderBotonesPago();
        var tarjeta = $('tarjetaPago');
        tarjeta.classList.add('activa');
        tarjeta.focus();
        tarjeta.scrollIntoView({ block: 'nearest' });
    }

    function limpiarCobro() {
        $('textoCobro').textContent = '';
        $('textoVuelto').textContent = '';
        $('inputEfectivo').value = '';
        mostrar('grupoPagaCon', false);
        mostrar('grupoMixto', false);
        mostrar('ayudaRegistrar', false);
        mensaje('mensajeCobro', '');
    }

    function llenarOtrasFormas() {
        var select = $('selectOtraForma');
        if (select.options.length) return;
        FORMAS.filter(function (f) { return !f.noDisponible && !f.mixto && f.clave !== 'Efectivo'; }).forEach(function (f) {
            var o = document.createElement('option');
            o.value = f.clave;
            o.textContent = f.texto;
            select.appendChild(o);
        });
    }

    // Elige la forma (tecla o clic). Efectivo pide "paga con" (vacio = justo); mixto, la parte en efectivo y con que va el
    // resto; las demas solo esperan Enter para registrar. Cta. Cte. no se puede usar sin conexion.
    function elegirForma(f) {
        if (!hayLineasActivas()) return;
        if (estado.paso !== 'pago') irAPago();
        if (estado.paso !== 'pago') return;
        if (f.noDisponible) {
            mensaje('mensajeCobro', 'Cuenta corriente no está disponible sin conexión.');
            return;
        }
        estado.forma = f;
        limpiarCobro();
        renderBotonesPago();
        if (f.mixto) {
            llenarOtrasFormas();
            $('labelEfectivo').textContent = 'efectivo';
            mostrar('grupoPagaCon', true);
            mostrar('grupoMixto', true);
        } else if (f.clave === 'Efectivo') {
            $('labelEfectivo').textContent = 'Paga con';
            $('inputEfectivo').placeholder = 'vacío = justo';
            mostrar('grupoPagaCon', true);
        }
        mostrar('ayudaRegistrar', true);
        actualizarCobro();
        if (f.mixto || f.clave === 'Efectivo') $('inputEfectivo').focus();
        else $('tarjetaPago').focus();
    }

    function formaDelCobro() {
        if (!estado.forma) return null;
        return estado.forma.mixto ? $('selectOtraForma').value : estado.forma.clave;
    }

    function actualizarCobro() {
        var f = estado.forma;
        if (!f) return;
        var total = totalCon(formaDelCobro());
        $('textoCobro').innerHTML = '';
        var b = document.createElement('b');
        b.textContent = f.texto + ' ' + dinero(total);
        $('textoCobro').appendChild(b);
        var efectivo = numero($('inputEfectivo').value);
        var texto = '';
        if (f.clave === 'Efectivo' && efectivo > 0) texto = efectivo >= total ? ' Vuelto: ' + dinero(efectivo - total) : ' Falta: ' + dinero(total - efectivo);
        if (f.mixto && efectivo > 0) texto = ' · con ' + $('selectOtraForma').selectedOptions[0].textContent + ': ' + dinero(Math.max(0, total - efectivo));
        $('textoVuelto').textContent = texto;
    }

    // Enter con una forma elegida: valida y registra.
    function confirmarCobro(evento) {
        if (evento) evento.preventDefault();
        var f = estado.forma;
        if (!f) { mensaje('mensajeCobro', 'Elegí la forma de pago (1 a 7).'); return; }
        var forma = formaDelCobro();
        var total = totalCon(forma);
        var efectivo = numero($('inputEfectivo').value);
        if (f.mixto) {
            if (!(efectivo > 0) || efectivo >= total) { mensaje('mensajeCobro', 'En pago mixto, la parte en efectivo tiene que ser mayor a 0 y menor al total.'); $('inputEfectivo').select(); return; }
            registrarVenta(forma, true, efectivo, 0);
        } else if (f.clave === 'Efectivo') {
            if (efectivo > 0 && efectivo < total) { mensaje('mensajeCobro', 'El pago es menor al total.'); $('inputEfectivo').select(); return; }
            registrarVenta('Efectivo', false, 0, efectivo > 0 ? efectivo : 0);
        } else {
            registrarVenta(forma, false, 0, 0);
        }
    }

    // Arma la venta, la deja en la cola (lo primero: si algo falla despues, la venta ya esta a salvo), avisa y pregunta si imprime.
    // Una venta traida del POS normal conserva su clientId: si en realidad ya se habia guardado, el servidor no la duplica.
    // opciones.cancelada: "Cancelar venta" (todas las lineas anuladas, total 0, sin ticket).
    // La venta lleva TODAS las lineas del carrito: las anuladas con estado 1, para que el servidor deje el registro.
    function registrarVenta(forma, esMixto, efectivoMixto, pagaCon, opciones) {
        // Un segundo Enter mientras se guarda no registra otra venta igual.
        if (estado.registrando) return;
        // El carrito no se pierde si el permiso vencio con la venta armada.
        if (!revisarVigencia()) return;
        var cancelada = !!(opciones && opciones.cancelada);
        var precioDeLinea = function (l) { return precioLinea(l, forma); };
        var lineasPedido = Carrito.armarLineasPedido(estado.carrito, precioDeLinea);
        var total = totalCon(forma);
        // Control: una venta cancelada tiene que sumar cero; si no, no se guarda (nunca una venta cobrada por error).
        if (cancelada && (total !== 0 || Carrito.totalDePedido(lineasPedido) !== 0)) {
            mensaje('mensajeVenta', 'No se pudo cancelar la venta: quedaron productos sin anular.');
            return;
        }
        estado.registrando = true;
        var ahora = new Date();
        var clientId = estado.clientIdCarrito || uuid();
        // Lo que se imprime en el ticket: solo lo que se cobra.
        var lineas = Carrito.activas(estado.carrito).map(function (l) {
            return { nombre: l.nombre, cantKg: l.cantKg, precioKg: precioLinea(l, forma) };
        });
        var cantAnuladas = Carrito.anuladas(estado.carrito).length;
        // Lo que necesitan el ticket y el PDF (tambien para reimprimir desde la lista). La cancelada no lleva: no hay comprobante.
        var datosTicket = cancelada ? null : {
            fecha: ahora.getTime(), formaPago: forma, efectivoMixto: esMixto ? efectivoMixto : 0,
            lineas: lineas, total: total, pagaCon: pagaCon, vuelto: pagaCon > 0 ? pagaCon - total : 0,
            vendedor: estado.sesion.nombre, observaciones: normalizarComentario(estado.observaciones).trim()
        };
        var operacion = cancelada ? 'Venta cancelada' : (esMixto ? 'Mixto (efectivo y ' + textoForma(forma) + ')' : textoForma(forma));
        var item = {
            clientId: clientId,
            tipo: 'venta',
            idVendedor: estado.sesion.idUsuario,
            nombreVendedor: estado.sesion.nombre,
            idSucursal: estado.catalogo.sucursal ? estado.catalogo.sucursal.id : 0,
            fechaTexto: fechaTexto(ahora),
            total: total,
            pedido: {
                clientId: clientId,
                idVendedor: estado.sesion.idUsuario,
                idSucursalPOS: estado.catalogo.sucursal ? estado.catalogo.sucursal.id : 0,
                idPersona: estado.catalogo.idConsumidorFinal,
                fechaLocal: fechaLocalIso(ahora),
                formaPago: forma,
                esPagoMixto: esMixto,
                efectivo: esMixto ? efectivoMixto : 0,
                observaciones: normalizarComentario(estado.observaciones).trim(),
                // Borrador que se pudo haber subido mientras se armaba: al registrarse la venta queda finalizado en el servidor.
                borradorId: estado.idBorrador || null,
                causaCorte: estado.causa,
                versionCatalogo: estado.catalogo.version,
                lineas: lineasPedido
            }
        };
        var borradorDeLaVenta = estado.idBorrador;
        Db.encolar(item).then(function () {
            estado.registrando = false;
            estado.carrito = [];
            estado.clientIdCarrito = null;
            estado.observaciones = '';
            // La venta ya esta a salvo en la cola (lleva borradorId): el borrador local sobra.
            estado.idBorrador = null;
            estado.inicioBorrador = 0;
            estado.eventos = [];
            estado.traspasoCambiado = false;
            estado.carritoRecuperado = false;
            if (borradorDeLaVenta) Db.quitarBorrador(borradorDeLaVenta).catch(function (e) { console.warn('No se pudo quitar el borrador local', e); });
            estado.recien = clientId;
            renderCarrito();
            irACodigo();
            $('textoProducto').textContent = '';
            agregarHistorial(item, operacion, datosTicket).then(refrescarCola);
            var detalle = cancelada
                ? cantAnuladas + (cantAnuladas === 1 ? ' producto anulado' : ' productos anulados') + ' · total ' + dinero(0) + '. Se sube sola cuando vuelva la conexión.'
                : operacion + ' · ' + dinero(total) + (pagaCon > total ? ' · vuelto ' + dinero(pagaCon - total) : '')
                    + (cantAnuladas ? ' · ' + cantAnuladas + (cantAnuladas === 1 ? ' línea anulada' : ' líneas anuladas') : '')
                    + '. Se sube sola cuando vuelva la conexión.';
            // Vuelve al cobro: foco en Codigo y, si habia otra venta traida del POS normal esperando, se carga ahora.
            var seguir = function () {
                window.focus();
                irACodigo();
                return cargarTraspaso().then(function () { renderCarrito(); evaluarVueltaSola(); });
            };
            // La venta cancelada no imprime ticket (no hay nada que cobrar): solo el aviso.
            if (cancelada) {
                avisar('success', 'Venta cancelada registrada', detalle).then(seguir);
                return;
            }
            // El ticket ya no sale solo: el cajero elige (1 no, 2 o Enter ticket, 3 PDF; Esc no). La venta ya esta a salvo en la
            // cola, asi que una falla de impresion no se informa como venta no guardada.
            preguntarTicket('Venta registrada', detalle).then(function (modo) {
                if (modo === 'no') return;
                return sacarComprobante(modo, Object.assign({ clientId: clientId }, datosTicket));
            }).then(seguir);
        }).catch(function (e) {
            // La venta NO quedo guardada: el carrito sigue en pantalla para reintentar.
            estado.registrando = false;
            mensaje('mensajeCobro', 'No se pudo guardar la venta en esta PC: ' + e.message);
        });
    }

    // ---------------------------------------------------------------- conexion y subida

    // Anota los ratos sin conexion (2026-12-26, ver pos-offline-cortes.js). Sigue el corte que empezo a anotar el POS normal.
    var anotador = !Db || !window.PosOfflineCortes ? null : window.PosOfflineCortes.crearAnotador({
        db: Db,
        datos: function () { return { idVendedor: vendedorActual(), idSucursal: estado.catalogo ? idSucursal() : 0 }; },
        segundosMinimos: function () { return estado.config.segundosMinimosCorte; }
    });

    function vendedorActual() { return estado.sesion ? estado.sesion.idUsuario : 0; }

    // Al volver la conexion informa el corte sin esperar a pasar al POS normal. Nunca frena la subida ni la vuelta.
    function informarContacto() {
        if (!anotador) return;
        anotador.listo().then(function () {
            return Sync.contactar({ config: estado.config, esPos: true, idVendedor: vendedorActual() });
        });
    }

    function chequearRed() {
        if (estado.sesion) revisarVigencia();
        return Red.chequear({ segundosTimeout: estado.config.segundosTimeoutPing, urlChequeoInternet: estado.config.urlChequeoInternet })
            .then(function (r) {
                estado.online = r.online;
                if (!r.online) {
                    estado.causa = r.causa;
                    // Se corto de nuevo: la proxima vez que vuelva, arranca otra cuenta.
                    estado.vueltaCancelada = false;
                    cancelarCuentaVuelta();
                }
                actualizarFranja();
                if (anotador && estado.config.minutosContacto > 0) anotador.anotar(r.online, r.causa);
                if (r.online) {
                    return subirEnSegundoPlano().then(function () {
                        informarContacto();
                        return evaluarVueltaSola();
                    });
                }
            });
    }

    // ---------------------------------------------------------------- vuelta automatica al POS normal

    // Marca (sessionStorage de la pestaña) de la ultima vez que volvio sola: evita el ciclo si el POS normal tarda en cargar.
    function ultimaVueltaSola() {
        try { return Number(window.sessionStorage.getItem(CLAVE_VUELTA)) || 0; }
        catch (e) { console.warn('POS sin conexión: no se pudo leer la marca de vuelta automática', e); return 0; }
    }

    function marcarVueltaSola() {
        try { window.sessionStorage.setItem(CLAVE_VUELTA, String(Date.now())); }
        catch (e) { console.warn('POS sin conexión: no se pudo guardar la marca de vuelta automática', e); }
    }

    // Hay algo escrito o un cuadro abierto: no se lo saca de la pantalla.
    function hayAlgoEscrito() {
        // Buscar y Comentario conservan su texto al cerrarse: solo cuentan mientras su cuadro esta abierto (abajo).
        var campos = ['inputCodigo', 'inputCantidad', 'inputPin', 'inputEfectivo', 'inputCajaInicio'];
        var conTexto = campos.some(function (id) { var el = $(id); return !!el && !el.disabled && String(el.value || '').trim() !== ''; });
        return conTexto || !$('capaBuscar').hidden || comentarioAbierto();
    }

    function contextoVuelta() {
        return {
            online: estado.online,
            ventaEnCurso: estado.carrito.length > 0,
            dialogo: hayDialogo() || estado.registrando === true,
            escribiendo: hayAlgoEscrito(),
            ultimaVueltaMs: ultimaVueltaSola(),
            ahoraMs: Date.now(),
            ventanaMs: VENTANA_VUELTA_MS
        };
    }

    function cancelarCuentaVuelta() {
        if (estado.cuentaVuelta) { window.clearInterval(estado.cuentaVuelta); estado.cuentaVuelta = null; }
        mostrar('textoVuelta', false);
        mostrar('btnQuedarme', false);
    }

    function pintarCuentaVuelta(restan) {
        var t = $('textoVuelta');
        t.textContent = 'Volviendo al POS normal en ' + restan + ' s…';
        mostrar('textoVuelta', true);
        mostrar('btnQuedarme', true);
    }

    // "Quedarme" o cualquier tecla/clic: se cancela la cuenta y no vuelve a empezar hasta el proximo corte.
    function quedarse() {
        estado.vueltaCancelada = true;
        cancelarCuentaVuelta();
        $('textoCausa').textContent = 'Podés volver al POS normal cuando quieras: las ventas se suben solas.';
    }

    function irAlPosNormal() {
        marcarVueltaSola();
        window.location.href = Red.base() + 'Ventas/POS';
    }

    // Con conexion y sin nada en curso, cuenta 5 s y vuelve al POS normal. Se llama al volver la conexion, al cerrar el
    // aviso de venta registrada y al quitar productos. Con una venta en curso explica que vuelve sola al terminarla.
    function evaluarVueltaSola() {
        if (!estado.online || estado.cuentaVuelta || estado.vueltaCancelada) return;
        var ctx = contextoVuelta();
        if (!Red.puedeVolverSolo(ctx)) {
            if (ctx.ventaEnCurso) {
                $('textoCausa').textContent = 'Podés volver al POS normal: las ventas se suben solas. Cuando termines o canceles la venta, volvés solo.';
            }
            return;
        }
        var restan = SEGUNDOS_CUENTA_VUELTA;
        pintarCuentaVuelta(restan);
        estado.cuentaVuelta = window.setInterval(function () {
            // Si en el medio apareció una venta, un aviso o algo escrito, se frena y se vuelve a evaluar despues.
            var c = contextoVuelta();
            c.ultimaVueltaMs = 0;
            if (!c.online || c.ventaEnCurso || c.dialogo || c.escribiendo) { cancelarCuentaVuelta(); return; }
            restan--;
            if (restan <= 0) { cancelarCuentaVuelta(); irAlPosNormal(); return; }
            pintarCuentaVuelta(restan);
        }, 1000);
    }

    // Con conexion, intenta subir la cola sin sacar al cajero de la venta. Si falta la sesion, lo indica.
    function subirEnSegundoPlano() {
        return Sync.subirCola({ borradorVivo: estado.idBorrador || '' }).then(function (r) {
            if (r.sinSesion) {
                mostrarAviso('Volvió la conexión. Tocá "Volver al POS normal" e iniciá sesión para subir las ventas.');
            } else if (r.subidas > 0 || r.rechazadas > 0) {
                mostrarAviso((r.subidas === 1 ? 'Se subió 1 operación' : 'Se subieron ' + r.subidas + ' operaciones') +
                    (r.rechazadas ? ', ' + r.rechazadas + ' para revisar' : '') + '.' +
                    (r.avisos.length ? ' ' + r.avisos.join(' ') : ''));
            } else if (r.deOtraSucursal > 0) {
                mostrarAviso('Hay ventas de otra sucursal: se suben cuando alguien trabaje en esa sucursal con internet.');
            }
            return refrescarCola();
        });
    }

    function mostrarAviso(texto) {
        var el = $('mensajeGeneral');
        el.textContent = texto;
        el.hidden = !texto;
    }

    function descargarRespaldo() {
        Db.cola().then(function (cola) {
            var blob = new Blob([JSON.stringify({ generado: new Date().toISOString(), cola: cola }, null, 2)], { type: 'application/json' });
            var a = document.createElement('a');
            var d = new Date();
            a.href = URL.createObjectURL(blob);
            a.download = 'ventas-sin-conexion-' + fechaLocalIso(d).replace(/[-:T]/g, '').substring(0, 12) + '.json';
            document.body.appendChild(a);
            a.click();
            setTimeout(function () { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
        });
    }

    // ---------------------------------------------------------------- teclado y arranque

    // Atajos globales de la venta (mismos que el POS normal). Codigo y Cantidad manejan su propio Enter; con un aviso de
    // SweetAlert abierto, el teclado es de el (Enter/Esc lo cierran).
    function teclas(e) {
        // Cualquier tecla durante la cuenta de vuelta automatica la cancela (el cajero esta usando la pantalla).
        if (estado.cuentaVuelta) quedarse();
        if (hayDialogo()) return;
        if (e.key === 'Escape') {
            // El cuadro del comentario se cierra solo (con Esc no se guarda lo escrito).
            if (comentarioAbierto()) { e.preventDefault(); cerrarComentario(); return; }
            var buscando = !$('capaBuscar').hidden;
            mostrar('capaBuscar', false);
            if (!$('vistaVenta').hidden) {
                e.preventDefault();
                // Esc tambien borra lo que habia en Codigo (con la busqueda abierta solo la cierra).
                if (!buscando) { $('inputCodigo').value = ''; mensaje('mensajeVenta', ''); }
                irACodigo();
                if (!buscando) avisarQueYaSePuede('Código borrado.');
            }
            return;
        }
        if ($('vistaVenta').hidden) return;
        // Con el cuadro del comentario abierto, el teclado es de el (Ctrl+Enter guarda: lo maneja el propio campo).
        if (comentarioAbierto()) return;
        if (e.key === 'F3') { e.preventDefault(); abrirComentario(); return; }
        if (e.key === 'F10') { e.preventDefault(); abrirBusqueda(); return; }
        if (!$('capaBuscar').hidden) return;

        var activo = document.activeElement || {};
        // * activa o desactiva la balanza desde cualquier lado de la venta (salvo escribiendo un importe).
        if (e.key === '*' && activo !== $('inputEfectivo')) { e.preventDefault(); alternarBalanza(); return; }
        if (e.key === 'End') {
            e.preventDefault();
            if (estado.paso === 'pago' && estado.forma) confirmarCobro();
            else irAPago();
            return;
        }
        if (estado.paso !== 'pago') return;

        // "Paga con" tiene su propio Enter (envio del formulario): aca no, para no registrar dos veces.
        var enImporte = activo === $('inputEfectivo');
        if (e.key === 'Enter') {
            if (enImporte) return;
            e.preventDefault();
            confirmarCobro();
            return;
        }
        if (enImporte || activo.tagName === 'SELECT') return;
        var tecla = e.key === TECLA_MIXTO_POS ? '7' : e.key;
        var forma = FORMAS.filter(function (f) { return f.tecla === tecla; })[0];
        if (forma) { e.preventDefault(); elegirForma(forma); }
    }

    // Con una venta en curso no se vuelve al POS normal: esa venta no pasa y quedaria olvidada en la PC.
    function volverAlPos() {
        if (estado.carrito.length > 0) {
            avisar('warning', 'Hay una venta en curso', 'Terminá de cobrar o vaciá esta venta antes de volver al POS normal.')
                .then(function () { if (estado.paso !== 'pago') irACodigo(); });
            return;
        }
        window.location.href = Red.base() + 'Ventas/POS';
    }

    // Cerrar la ventana o recargar con una venta en curso o una ventana abierta: el navegador pregunta antes (igual que el POS
    // normal, pos-cart.js). La venta en curso igual queda guardada en la PC, pero asi no se cierra sin querer. Las salidas
    // propias de esta pagina (volver al POS normal) ya se bloquean con venta en curso, asi que no pasan por este aviso.
    function avisarAlSalir(e) {
        var texto = Red.textoAvisoSalida({
            ventaEnCurso: estado.carrito.length > 0,
            dialogo: hayDialogo(),
            cuadroAbierto: !$('capaBuscar').hidden || comentarioAbierto(),
            registrando: estado.registrando === true
        });
        if (!texto) return;
        e.preventDefault();
        e.returnValue = texto;
    }

    function enlazar() {
        window.addEventListener('beforeunload', avisarAlSalir);
        // Venta sin terminar al cerrar la pagina: queda cerrada para subirse (pagehide corre tambien cuando beforeunload no avisa).
        window.addEventListener('pagehide', cerrarBorradorAlSalir);
        // Si el navegador la trae de vuelta tal cual estaba (boton Atras), no se habia cerrado.
        window.addEventListener('pageshow', function (e) { if (e.persisted && estado.idBorrador && Borrador) Borrador.borrarCierre(window.localStorage, estado.idBorrador); });
        // Mientras la pagina esta viva (tambien minimizada) y hay venta en curso, renueva la senal: asi otra pestana no la sube como abandonada.
        window.setInterval(function () { if (estado.sesion && estado.idBorrador && estado.carrito.length > 0) guardarBorradorEnPc(false); }, 15000);
        $('formPin').addEventListener('submit', entrar);
        $('inputFiltroUsuario').addEventListener('input', renderUsuarios);
        $('formCaja').addEventListener('submit', abrirCaja);
        // El formulario tiene dos campos de texto y ningun boton de envio: el navegador no lo envia con Enter (envio
        // implicito del HTML), asi que Enter se maneja a mano en cada campo.
        $('formCodigo').addEventListener('submit', function (e) { e.preventDefault(); });
        $('inputCodigo').addEventListener('keydown', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            leerCodigo($('inputCodigo').value);
        });
        $('inputCantidad').addEventListener('keydown', function (e) {
            if (e.key !== 'Enter') return;
            e.preventDefault();
            confirmarCantidad();
        });
        // Subtotal y total en vivo mientras se escribe la cantidad.
        $('inputCantidad').addEventListener('input', actualizarMontos);
        // Codigo borrado a mano (Retroceso/Supr): Fin vuelve a estar habilitado; el aviso verde se va al empezar otro codigo.
        $('inputCodigo').addEventListener('input', function () {
            if (!$('inputCodigo').value.trim()) { avisarQueYaSePuede('Código borrado.'); return; }
            if (!estado.bloqueoFin && !$('avisoFin').hidden) ocultarAvisoFin();
        });
        $('balanzaEstado').addEventListener('click', alternarBalanza);
        $('balanzaEstado').addEventListener('keydown', function (e) {
            if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); alternarBalanza(); }
        });
        $('btnBuscar').addEventListener('click', abrirBusqueda);
        $('btnVaciar').addEventListener('click', cancelarVenta);
        $('btnComentario').addEventListener('click', abrirComentario);
        $('btnGuardarComentario').addEventListener('click', guardarComentario);
        $('btnBorrarComentario').addEventListener('click', function () {
            $('txtComentario').value = '';
            $('contadorComentario').textContent = '0';
            $('txtComentario').focus();
        });
        $('txtComentario').addEventListener('input', function () { $('contadorComentario').textContent = String($('txtComentario').value.length); });
        $('txtComentario').addEventListener('keydown', function (e) {
            if ((e.ctrlKey || e.metaKey) && e.key === 'Enter') { e.preventDefault(); guardarComentario(); }
        });
        $('btnQuedarme').addEventListener('click', quedarse);
        $('inputBuscar').addEventListener('input', renderBusqueda);
        $('formCobro').addEventListener('submit', confirmarCobro);
        $('inputEfectivo').addEventListener('input', actualizarCobro);
        $('selectOtraForma').addEventListener('change', actualizarCobro);
        $('btnSalir').addEventListener('click', salir);
        $('btnProbar').addEventListener('click', function () { $('textoCausa').textContent = 'Comprobando…'; chequearRed(); });
        $('btnVolverPos').addEventListener('click', volverAlPos);
        $('btnRespaldo').addEventListener('click', descargarRespaldo);
        Array.prototype.forEach.call(document.querySelectorAll('[data-cerrar]'), function (b) {
            b.addEventListener('click', function () { mostrar('capaBuscar', false); irACodigo(); });
        });
        document.addEventListener('keydown', teclas);
        window.addEventListener('online', chequearRed);
        window.addEventListener('offline', function () { estado.online = false; estado.causa = 'sinred'; actualizarFranja(); });
    }

    function noPreparada(texto) {
        if (texto) $('textoNoPreparada').textContent = texto;
        irA('vistaNoPreparada');
    }

    function iniciar() {
        enlazar();
        if (!Db || !window.indexedDB) { noPreparada('Este navegador no permite guardar datos para trabajar sin conexión.'); return; }
        Db.pedirPersistencia();
        pintarBalanza();
        if (window.CarnisysBalanza) {
            window.CarnisysBalanza.start({
                onPeso: function (data) { alimentarDetectorTara(data); alLeerPeso(); },
                onStatus: alLeerPeso,
                pantalla: 'ventas-sin-conexion',
                quien: quienPesa,
                producto: function () { return estado.seleccion && estado.seleccion.resultado.pesable ? estado.seleccion.resultado.codigo : null; }
            });
            window.CarnisysBalanza.activar();
        }
        // Antes la sesion sin conexion quedaba 12 h en la PC (IndexedDB 'sesion'): ahora es de la pestaña. Se borra la vieja.
        Db.borrar('sesion').catch(function (e) { console.warn('POS sin conexión: no se pudo borrar la sesión anterior', e); });
        releerDatos()
            .then(function () {
                refrescarCola();
                if (!revisarVigencia()) return;
                var sesion = sesionInicial();
                if (sesion) {
                    estado.sesion = sesion;
                    if (sesion.viaRelevo) mostrarAviso('Sigue vendiendo ' + sesion.nombre + ', que estaba operando en esta ventana.');
                    return irSegunCaja();
                } else {
                    irA('vistaLogin');
                    renderUsuarios();
                }
            })
            .catch(function (e) { noPreparada('No se pudo leer lo guardado en esta PC: ' + e.message); })
            .then(function () {
                chequearRed();
                setInterval(chequearRed, SEGUNDOS_CHEQUEO_RED * 1000);
            });
    }

    iniciar();
})(window, document);
