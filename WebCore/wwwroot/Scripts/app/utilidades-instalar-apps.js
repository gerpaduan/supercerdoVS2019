/* Utilidades > «Aplicaciones con ícono propio»: instala Punto de venta, Movimientos, Elaborados, Stock, etc. como apps aparte (2026-12-31).
   Usa navigator.install({ manifest }) (Web Install API, Chrome y Edge 158 o mas nuevos, solo computadora): el navegador instala la app cuya ficha
   (wwwroot/manifest-*.json) se le pasa, AUNQUE la app general CarniSys ya este instalada y se la pida desde adentro de ella. El camino anterior
   (beforeinstallprompt en una ventana chica) no servia en ese caso: Chrome no lo ofrece dentro del scope de una app instalada.
   El navegador exige un clic y una confirmacion POR app, por eso el asistente las recorre de a una en vez de instalar todo junto.
   Expone window.CarnisysInstalarApps (lo usa tambien agentes-preparar-pc.js). Decision: docs/DECISIONS.md (2026-12-31). */
(function (window, document) {
    'use strict';

    var tarjeta = document.getElementById('instalarApps');
    if (!tarjeta) return; // apps apagadas en la configuracion (Pwa:MiniAppsInstalables=false)

    // ---------- Instalacion de una app ----------

    // Por que este navegador no puede instalar, o null si puede.
    function motivoNoDisponible() {
        if (!window.isSecureContext) {
            return 'Para instalar, entrá por la dirección de internet del sistema (la que empieza con https), no por la IP.';
        }
        if (typeof window.navigator.install !== 'function') {
            return 'Para instalar necesitás una computadora con Chrome o Edge versión 158 o más nueva. Para actualizar Chrome: menú ⋮ → Ayuda → Información de Google Chrome.';
        }
        return null;
    }

    // true si el usuario bloqueo el permiso de instalar. Chrome lo informa igual que una cancelacion (AbortError, probado en la 159): hay que preguntarlo.
    function permisoBloqueado() {
        if (!window.navigator.permissions) return Promise.resolve(false);
        return window.navigator.permissions.query({ name: 'web-app-installation' })
            .then(function (permiso) { return permiso.state === 'denied'; }, function () { return false; }); // navegador que no conoce ese permiso
    }

    // Traduce el error del navegador a un resultado para el usuario.
    function resultadoDeError(error, nombre, bloqueado) {
        var tipo = error && error.name;
        if (tipo === 'AbortError' && !bloqueado) {
            // Tambien llega aca quien ya la tenia instalada: el navegador ofrece abrirla y al cancelar no dice (a proposito) que ya estaba.
            return { estado: 'cancelada', texto: 'No se completó. Si el cartel decía «Abrir con», ' + nombre + ' ya estaba instalada: omitila. Si no, probá otra vez y confirmá.' };
        }
        if (window.console) window.console.warn('[instalar-apps] no se pudo instalar ' + nombre, error);
        if (bloqueado || tipo === 'NotAllowedError' || tipo === 'SecurityError') {
            return { estado: 'bloqueada', texto: 'El navegador tiene bloqueado instalar aplicaciones desde CarniSys. Tocá el ícono a la izquierda de la dirección (o el menú ⋮ de la ventana) → permisos del sitio → permití instalar aplicaciones, y probá otra vez.' };
        }
        return { estado: 'error', texto: 'El navegador no pudo instalar ' + nombre + '. Comprobá la conexión y que hayas entrado por la dirección de internet del sistema, y probá otra vez.' };
    }

    // Pide instalar una app. TIENE que llamarse directo desde el clic del usuario (sin esperas antes): el navegador lo exige.
    // Devuelve una promesa que nunca falla: { estado: 'instalada' | 'cancelada' | 'bloqueada' | 'error' | 'no-disponible', texto }.
    // Si la app ya estaba instalada, el navegador ofrece abrirla y tambien cuenta como 'instalada'.
    function instalar(clave) {
        var fila = filaDe(clave);
        if (!fila) return Promise.resolve({ estado: 'error', texto: 'No se encontró la aplicación.' });
        var nombre = fila.getAttribute('data-nombre');
        var motivo = motivoNoDisponible();
        if (motivo) return Promise.resolve({ estado: 'no-disponible', texto: motivo });

        var pedido;
        try {
            pedido = window.navigator.install({ manifest: new URL(fila.getAttribute('data-manifest'), window.location.href).href });
        } catch (error) {
            pedido = Promise.reject(error);
        }
        return pedido.then(function () {
            marcarFila(clave, 'Instalada', true);
            olvidarAnchoInicial(clave);
            return { estado: 'instalada', texto: '' };
        }, function (error) {
            return permisoBloqueado().then(function (bloqueado) { return resultadoDeError(error, nombre, bloqueado); });
        });
    }

    // Recien instalada, la app se abre a la mitad de la pantalla aunque antes ya se hubiera usado en esta PC (app-independiente.js guarda, por direccion
    // de arranque, que ya se abrio una vez). La direccion empieza con la carpeta de la app, que es su clave.
    function olvidarAnchoInicial(clave) {
        var carpeta = new URL(clave, new URL(filaDe(clave).getAttribute('data-manifest'), window.location.href)).pathname.toLowerCase();
        try {
            Object.keys(window.localStorage).forEach(function (k) {
                if (k.indexOf('carnisys-app-ancho-inicial-' + carpeta) === 0) window.localStorage.removeItem(k);
            });
        } catch (e) { /* sin almacenamiento no hay nada que olvidar */ }
    }

    // ---------- Lista de apps ----------

    function filas() { return Array.prototype.slice.call(tarjeta.querySelectorAll('[data-app]')); }
    function filaDe(clave) { return filas().filter(function (f) { return f.getAttribute('data-app') === clave; })[0] || null; }
    function casilla(fila) { return fila.querySelector('input[type="checkbox"]'); }

    function marcarFila(clave, texto, lista) {
        var estado = filaDe(clave).querySelector('.instalar-apps-estado');
        estado.textContent = texto;
        estado.classList.toggle('text-success', !!lista);
    }

    window.CarnisysInstalarApps = { disponible: function () { return !motivoNoDisponible(); }, instalar: instalar };

    var barra = document.getElementById('instalarAppsBarra');
    var aviso = document.getElementById('instalarAppsAviso');
    var motivo = motivoNoDisponible();
    if (motivo) {
        // Este navegador no puede: se explica que hace falta y no se muestran botones que no andarian.
        barra.style.display = 'none';
        filas().forEach(function (f) { casilla(f).disabled = true; });
        aviso.textContent = motivo;
        return;
    }

    // ---------- Asistente: una app por vez ----------

    var panel = document.getElementById('instalarAppsAsistente');
    var paso = document.getElementById('instalarAppsPaso');
    var titulo = document.getElementById('instalarAppsTitulo');
    var texto = document.getElementById('instalarAppsTexto');
    var btnInstalar = document.getElementById('btnInstalarAppActual');
    var btnOmitir = document.getElementById('btnOmitirApp');

    var elegidas = [];
    var posicion = 0;
    var instaladas = 0;
    var turno = 0; // cambia al avanzar o reiniciar: un resultado que llega tarde (ej. despues de Omitir) no mueve el asistente

    function mostrarPaso() {
        turno++;
        var termino = posicion >= elegidas.length;
        btnInstalar.style.display = btnOmitir.style.display = termino ? 'none' : '';
        btnInstalar.disabled = false;
        if (termino) {
            paso.textContent = 'Terminado';
            titulo.textContent = instaladas + ' de ' + elegidas.length + (elegidas.length === 1 ? ' instalada' : ' instaladas');
            texto.textContent = instaladas
                ? 'Se abren desde su ícono en el escritorio o el menú Inicio. Para dejarlas en la barra de tareas: clic derecho sobre el ícono → «Anclar a la barra de tareas».'
                : 'No se instaló ninguna. Podés volver a intentarlo cuando quieras.';
            return;
        }
        var nombre = filaDe(elegidas[posicion]).getAttribute('data-nombre');
        paso.textContent = 'Aplicación ' + (posicion + 1) + ' de ' + elegidas.length;
        titulo.textContent = nombre;
        texto.textContent = posicion === 0
            ? 'Tocá «Instalar» y confirmá en el cartel del navegador. La primera vez pide además permiso para instalar aplicaciones: tocá «Permitir».'
            : 'Tocá «Instalar» y confirmá en el cartel del navegador.';
        btnInstalar.textContent = 'Instalar ' + nombre;
    }

    function siguiente() {
        posicion++;
        mostrarPaso();
    }

    btnInstalar.addEventListener('click', function () {
        var clave = elegidas[posicion];
        var miTurno = turno;
        var pedido = instalar(clave); // primero el pedido: tiene que salir del clic
        btnInstalar.disabled = true;
        texto.textContent = 'Confirmá en el cartel del navegador…';
        pedido.then(function (r) {
            if (miTurno !== turno) return;
            if (r.estado === 'instalada') {
                instaladas++;
                siguiente();
                return;
            }
            btnInstalar.disabled = false;
            texto.textContent = r.texto;
        });
    });

    btnOmitir.addEventListener('click', function () {
        marcarFila(elegidas[posicion], 'Omitida');
        siguiente();
    });

    document.getElementById('btnInstalarAppsTodas').addEventListener('click', function () {
        filas().forEach(function (f) { casilla(f).checked = true; });
        aviso.textContent = '';
    });

    document.getElementById('btnInstalarAppsElegidas').addEventListener('click', function () {
        elegidas = filas().filter(function (f) { return casilla(f).checked; }).map(function (f) { return f.getAttribute('data-app'); });
        filas().forEach(function (f) { marcarFila(f.getAttribute('data-app'), casilla(f).checked ? 'Pendiente' : ''); });
        aviso.textContent = elegidas.length ? '' : 'Marcá al menos una aplicación.';
        panel.style.display = elegidas.length ? '' : 'none';
        if (!elegidas.length) return;
        posicion = 0;
        instaladas = 0;
        mostrarPaso();
        btnInstalar.focus();
    });
})(window, document);
