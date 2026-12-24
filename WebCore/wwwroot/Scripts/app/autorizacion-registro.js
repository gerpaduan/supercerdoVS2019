// Modal de "no tiene permiso" de Elaborados, Stock, Movimientos y Compras (2026-12-12, ver docs/DECISIONS.md "Autorizacion
// de otro usuario al guardar"). Sin perder lo cargado: 1) con la cuenta de produccion, la persona elegida pone su clave;
// 2) si no le alcanza, la pone otro usuario con permiso. Depende de seleccion-usuario.js, del parcial
// _ModalSeleccionUsuario y de window.AutorizacionRegistroConfig (lo arma Shared/_AutorizacionRegistro.cshtml).
// Este archivo solo pide las claves; quien decide si vale es siempre el servidor (AutorizacionRegistroController).
(function (window, $) {
    'use strict';
    if (!window) return;

    var enCurso = false;
    // Lo autorizado en esta pantalla y todavia no guardado: al salir se revoca.
    var porRevocar = null;
    var enviandoFormulario = false;

    function config() {
        return window.AutorizacionRegistroConfig || {};
    }

    // El JSON de rechazo que ofrece autorizar. Funcion pura (la prueba WebCore.Tests/js/autorizacion-registro.test.js).
    function ofreceAutorizacion(resp) {
        return !!(resp && resp.requiereAutorizacion === true && (resp.paso === 'clave' || resp.paso === 'autorizante'));
    }

    function datosDelPedido(resp) {
        return { modulo: resp.modulo, accion: resp.accion, idRegistro: resp.idRegistro || 0 };
    }

    // Abre el selector. Devuelve una promesa con el usuario validado, o null si se cancelo. Se cumple recien cuando el
    // modal termino de cerrarse: Bootstrap ignora una apertura mientras dura la transicion (paso 1 -> paso 2).
    function abrirSelector(opciones) {
        return new Promise(function (resolve) {
            var terminado = false;
            function terminar(valor) {
                if (terminado) return;
                terminado = true;
                resolve(valor);
            }

            // El aviso de "ya se cerro" se engancha ANTES de abrir: el modal se marca oculto al empezar a cerrarse.
            var cerrado = !$ ? Promise.resolve() : new Promise(function (listo) {
                $('#modalSeleccionUsuario').one('hidden.bs.modal', function () { window.setTimeout(listo, 0); });
            });

            var usuarios = opciones.usuarios || [];
            // Con una sola persona posible (paso 1) queda elegida y el cursor va a la clave.
            if ($ && usuarios.length === 1) {
                $('#modalSeleccionUsuario').one('shown.bs.modal', function () {
                    window.setTimeout(function () {
                        $('#listaSeleccionUsuario .seleccion-usuario-item').first().trigger('click');
                    }, 0);
                });
            }

            window.SeleccionUsuario.abrir({
                titulo: opciones.titulo,
                aviso: opciones.aviso,
                usuarios: usuarios,
                requierePassword: true,
                validarUrl: opciones.validarUrl,
                datosExtra: opciones.datosExtra,
                alCancelar: function () { terminar(null); }
            }).then(function (usuario) {
                cerrado.then(function () { terminar(usuario); });
            });
        });
    }

    function pedirAutorizante(aviso, usuarios, datos) {
        return abrirSelector({
            titulo: 'Autorizar con otro usuario',
            aviso: aviso || '',
            usuarios: usuarios,
            validarUrl: config().urlAutorizar,
            datosExtra: datos
        }).then(function (usuario) { return !!usuario; });
    }

    function pedir(resp) {
        var datos = datosDelPedido(resp);
        if (resp.paso !== 'clave') return pedirAutorizante(resp.aviso, resp.usuarios, datos);

        return abrirSelector({
            titulo: 'Ingresá tu clave',
            aviso: '',
            usuarios: [resp.operador],
            validarUrl: config().urlClave,
            datosExtra: datos
        }).then(function (usuario) {
            if (!usuario) return false;
            var paso = usuario.respuesta || {};
            return paso.alcanza ? true : pedirAutorizante(paso.aviso, paso.usuarios, datos);
        });
    }

    // resp: la respuesta de un guardado rechazado. Promesa con true si ya se puede reintentar, false si no corresponde
    // ofrecer nada o se cancelo (en ese caso la pantalla queda como estaba). Nunca se rechaza.
    function resolver(resp) {
        if (!ofreceAutorizacion(resp) || !window.SeleccionUsuario || !config().urlAutorizar || enCurso) {
            return Promise.resolve(false);
        }

        enCurso = true;
        return pedir(resp).then(function (autorizado) {
            enCurso = false;
            if (autorizado) porRevocar = datosDelPedido(resp);
            return autorizado;
        }, function () {
            enCurso = false;
            return false;
        });
    }

    // Boton "Modificar" de un registro guardado (edit-readonly.js): si hace falta autorizacion, se pide antes de habilitar.
    function antesDeModificar(continuar) {
        var pendiente = config().edicion;
        if (!pendiente) {
            continuar();
            return;
        }

        resolver(pendiente).then(function (autorizado) {
            if (!autorizado) return;
            config().edicion = null;
            continuar();
        });
    }

    // Las pantallas que envian el formulario sin AJAX avisan antes: esa salida no es un abandono.
    function enviando() {
        enviandoFormulario = true;
    }

    function revocar() {
        if (!porRevocar || enviandoFormulario || !config().urlRevocar || !navigator.sendBeacon) return;
        var datos = new URLSearchParams();
        datos.set('modulo', porRevocar.modulo);
        datos.set('idRegistro', String(porRevocar.idRegistro));
        porRevocar = null;
        navigator.sendBeacon(config().urlRevocar, datos);
    }

    // La pantalla se volvio a abrir con algo ya autorizado (ej. el servidor marco un error al guardar): al salir se revoca igual.
    function yaAutorizado(modulo, idRegistro) {
        porRevocar = { modulo: modulo, idRegistro: idRegistro || 0 };
    }

    if (window.addEventListener) window.addEventListener('pagehide', revocar);

    window.AutorizacionRegistro = {
        resolver: resolver,
        antesDeModificar: antesDeModificar,
        enviando: enviando,
        yaAutorizado: yaAutorizado,
        revocar: revocar,
        ofreceAutorizacion: ofreceAutorizacion,
        enCurso: function () { return enCurso; }
    };
})(typeof window !== 'undefined' ? window : null, typeof window !== 'undefined' ? window.jQuery : null);
