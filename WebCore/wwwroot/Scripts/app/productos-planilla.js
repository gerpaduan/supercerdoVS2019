// Edicion de productos en planilla (Productos/Planilla): arma la hoja, marca lo que cambia y guarda todo junto.
// Los controles de aca avisan antes de mandar; los que valen son los del servidor (Negocio/ProductosPlanilla.cs).
// Las funciones sin pantalla quedan en window.ProductosPlanilla para probarlas (WebCore.Tests/js/productos-planilla.test.js).
(function () {
    'use strict';

    // t: texto, n: decimal, e: entero, s: combo, b: tilde, r: solo lectura. v: visible al entrar. dec: decimales admitidos.
    var COLUMNAS = [
        { k: 'codigo', h: 'Código', t: 'e', w: 112, v: true }, { k: 'nombre', h: 'Nombre', t: 't', w: 230, v: true },
        { k: 'precio', h: 'Precio', t: 'n', w: 115, v: true, dec: 2 }, { k: 'tipo', h: 'Tipo', t: 's', w: 135, v: true },
        { k: 'marca', h: 'Marca', t: 's', w: 145, v: true }, { k: 'iva', h: 'IVA', t: 's', w: 95, v: true },
        { k: 'pesable', h: 'Pesable', t: 'b', w: 75, v: true }, { k: 'habilitado', h: 'Habilitado', t: 'b', w: 85, v: true },
        { k: 'promedio', h: 'Promedio', t: 'n', w: 95, dec: 3 }, { k: 'punto', h: 'Punto de stock', t: 'e', w: 115 },
        { k: 'cierre', h: 'En cierre stock', t: 'b', w: 110 }, { k: 'indep', h: 'Stock propio', t: 'b', w: 105 },
        { k: 'rapido', h: 'Ingreso rápido elab.', t: 'b', w: 140 }, { k: 'maestro', h: 'Sale de (solo lectura)', t: 'r', w: 170 },
        { k: 'porc', h: '% (solo lectura)', t: 'r', w: 130 }, { k: 'desp', h: 'Desperdicio (solo lectura)', t: 'r', w: 170 }
    ];
    var MAXIMO_CIFRAS = 15;
    var formato = new Intl.NumberFormat('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 3, useGrouping: 'always' });

    // ---------- Numeros ----------

    // Punto y coma son los dos coma decimal (pedido del usuario). Solo si vienen los dos juntos, o uno repetido (1.234.567), el otro
    // es separador de miles.
    function normalizar(texto) {
        var s = String(texto).replace(/[$\s]/g, '');
        var punto = s.lastIndexOf('.'), coma = s.lastIndexOf(',');
        if (punto >= 0 && coma >= 0) s = punto > coma ? s.replace(/,/g, '') : s.replace(/\./g, '');
        else if ((s.match(/\./g) || []).length > 1) s = s.replace(/\./g, '');
        else if ((s.match(/,/g) || []).length > 1) s = s.replace(/,/g, '');
        return s.replace('.', ',');
    }

    // Texto con coma decimal -> numero; NaN si no es valido o tiene mas decimales.
    function numero(texto, decimales) {
        return /\d/.test(texto) && new RegExp('^\\d*(,\\d{0,' + decimales + '})?$').test(texto) ? parseFloat('0' + texto.replace(',', '.')) : NaN;
    }

    function mostrar(col, valor) {
        var n = col.t === 'n' ? numero(valor, col.dec) : NaN;
        return isNaN(n) ? valor : formato.format(n);
    }

    function iguales(col, a, b) {
        if (col.t === 'n' && !isNaN(numero(a, col.dec))) return numero(a, col.dec) === numero(b, col.dec);
        return a === b;
    }

    function cambiadas(actual, original) {
        return COLUMNAS.filter(function (c) { return c.t !== 'r' && !iguales(c, actual[c.k], original[c.k]); });
    }

    // Lo que viaja al guardar: solo los datos cambiados, con los numeros en punto decimal.
    function paraGuardar(actual, original) {
        var cambio = { id: original.id, version: original.version };
        cambiadas(actual, original).forEach(function (c) {
            cambio[c.k] = c.t === 'n' ? numero(actual[c.k], c.dec).toFixed(c.dec) : typeof actual[c.k] === 'string' ? actual[c.k].trim() : actual[c.k];
        });
        return cambio;
    }

    // Otra persona cambio el producto: quedan sus datos nuevos, menos en lo que este usuario habia tocado.
    function ponerAlDia(actual, original, nuevo) {
        var fila = Object.assign({}, nuevo);
        cambiadas(actual, original).forEach(function (c) { fila[c.k] = actual[c.k]; });
        return fila;
    }

    // Apagar "Stock propio" apaga tambien "En cierre stock": pasa a contarse en el maestro (Entidades/LugarDelStock.cs).
    function ajustarCierre(fila, clave) {
        if (clave === 'indep' && !fila.indep) fila.cierre = false;
    }

    // Errores de toda la hoja: Map 'id|columna' -> mensaje. reservados: codigo -> nombre de los productos que no se muestran.
    function validar(filas, reservados, largoNombre) {
        var errores = new Map(), porCodigo = new Map();
        filas.forEach(function (r) {
            var codigo = r.codigo.trim(), nombre = r.nombre.trim() || '(sin nombre)';
            function error(k, mensaje) { errores.set(r.id + '|' + k, mensaje); }
            if (!/^-?\d+$/.test(codigo)) error('codigo', nombre + ': el código tiene que ser un número entero.');
            else if (codigo.charAt(0) === '-' || /^0+$/.test(codigo)) error('codigo', nombre + ': el código no puede ser menor a 1.');
            else {
                codigo = codigo.replace(/^0+/, '');
                if (codigo.length > MAXIMO_CIFRAS) error('codigo', nombre + ': el código pasa las ' + MAXIMO_CIFRAS + ' cifras.');
                if (!porCodigo.has(codigo)) porCodigo.set(codigo, []);
                porCodigo.get(codigo).push(r);
            }
            if (!r.nombre.trim()) error('nombre', 'Código ' + codigo + ': falta el nombre.');
            else if (nombre.length > largoNombre) error('nombre', nombre + ': el nombre pasa las ' + largoNombre + ' letras.');
            if (!(numero(r.precio, 2) >= 0)) error('precio', nombre + ': el precio no es válido. El punto y la coma marcan decimales, hasta 2.');
            if (!(numero(r.promedio, 3) >= 0)) error('promedio', nombre + ': el promedio no es válido.');
            if (!/^\d{1,9}$/.test(r.punto.trim())) error('punto', nombre + ': el punto de stock no es válido.');
        });
        porCodigo.forEach(function (repetidos, codigo) {
            var interno = Object.prototype.hasOwnProperty.call(reservados, codigo) ? reservados[codigo] : null;
            if (repetidos.length < 2 && interno === null) return;
            repetidos.forEach(function (r) {
                var otros = repetidos.filter(function (x) { return x !== r; }).map(function (x) { return x.nombre; });
                if (interno !== null) otros.push(interno);
                errores.set(r.id + '|codigo', 'Código ' + codigo + ' repetido: ' + r.nombre + ' (también lo tiene ' + otros.join(', ') + ').');
            });
        });
        return errores;
    }

    window.ProductosPlanilla = {
        columnas: COLUMNAS, normalizar: normalizar, numero: numero, mostrar: mostrar, cambiadas: cambiadas, paraGuardar: paraGuardar,
        ponerAlDia: ponerAlDia, ajustarCierre: ajustarCierre, validar: validar
    };

    // ---------- Pantalla ----------

    var raiz = document.getElementById('planillaProductos');
    if (!raiz) return;

    var $ = function (id) { return document.getElementById(id); };
    var datos = JSON.parse($('datosPlanilla').textContent);
    var filas = $('planFilas'), marco = raiz.querySelector('.plan-marco'), dialogo = $('planDialogo');
    var porClave = new Map(COLUMNAS.map(function (c) { return [c.k, c]; }));
    var original = new Map(), actual = new Map(), tocados = new Set(), errores = new Map();
    var intentoGuardar = false, saliendo = false;

    function recibir(p) {
        p.precio = p.precio.replace('.', ',');
        p.promedio = p.promedio.replace('.', ',');
        return p;
    }

    var listas = {
        tipo: datos.tipos.map(function (t) { return [t, t]; }),
        marca: [['0', '(Sin marca)']].concat(datos.marcas.map(function (m) { return [String(m.id), m.texto]; })),
        iva: datos.alicuotas.map(function (a) { return [String(a.id), a.texto]; })
    };

    // Opciones de un combo para esa fila. Si el valor actual ya no esta en la lista (tipo o marca dados de baja) se agrega igual: si no,
    // el combo quedaria parado en otro valor sin que nadie lo haya tocado.
    function opciones(k, fila) {
        var lista = listas[k];
        if (lista.some(function (o) { return o[0] === fila[k]; })) return lista;
        var texto = k === 'marca' ? fila.marcaTexto : k === 'iva' ? fila.ivaTexto : fila.tipo;
        return [[fila[k], texto || '(Sin asignar)']].concat(lista);
    }

    function verValor(col, valor, fila) {
        if (col.t === 'b') return valor ? 'Sí' : 'No';
        if (col.t === 's') {
            var opcion = opciones(col.k, fila).find(function (o) { return o[0] === valor; });
            return opcion ? opcion[1] : valor;
        }
        return valor === '' ? '(vacío)' : mostrar(col, valor);
    }

    function crear(etiqueta, texto, clase) {
        var el = document.createElement(etiqueta);
        if (texto !== undefined) el.textContent = texto;
        if (clase) el.className = clase;
        return el;
    }

    var fijas = ['fija', 'fija2'];

    function armarCabecera() {
        var tr = crear('tr');
        COLUMNAS.forEach(function (c, i) {
            var th = crear('th', c.h, fijas[i]);
            th.dataset.c = c.k;
            th.style.minWidth = th.style.maxWidth = c.w + 'px';
            tr.append(th);
        });
        tr.append(crear('th'));
        $('planCabecera').replaceChildren(tr);
    }

    function armarFila(id) {
        var r = actual.get(id), tr = crear('tr');
        tr.dataset.id = id;
        COLUMNAS.forEach(function (c, i) {
            var td = crear('td', undefined, [fijas[i], c.t === 'b' && 'tilde', (c.t === 'n' || c.t === 'e') && 'num', c.t === 'r' && 'lectura'].filter(Boolean).join(' '));
            td.dataset.c = c.k;
            td.hidden = !c.v;
            if (c.t === 'r') td.textContent = r[c.k] || '-';
            else {
                var el = crear(c.t === 's' ? 'select' : 'input');
                if (c.t === 's') {
                    opciones(c.k, original.get(id)).forEach(function (o) { el.add(new Option(o[1], o[0])); });
                    el.value = r[c.k];
                } else if (c.t === 'b') {
                    el.type = 'checkbox';
                    el.checked = r[c.k];
                } else {
                    el.type = 'text';
                    el.value = mostrar(c, r[c.k]);
                    el.autocomplete = 'off';
                    if (c.t === 'n') el.inputMode = 'decimal';
                    if (c.t === 'e') el.inputMode = 'numeric';
                }
                el.setAttribute('aria-label', c.h + ' de ' + original.get(id).nombre);
                td.append(el);
            }
            tr.append(td);
        });
        var fin = crear('td'), deshacer = crear('button', 'Deshacer', 'deshacer');
        deshacer.type = 'button';
        deshacer.title = 'Volver esta fila a como estaba';
        fin.append(deshacer);
        tr.append(fin);
        return tr;
    }

    function filaDe(id) { return filas.querySelector('tr[data-id="' + id + '"]'); }

    function armarTodo() {
        var fragmento = document.createDocumentFragment();
        actual.forEach(function (_, id) { fragmento.append(armarFila(id)); });
        filas.replaceChildren(fragmento);
        pintarTodo();
        filtrar();
    }

    function pintarFila(tr) {
        var id = Number(tr.dataset.id), r = actual.get(id), o = original.get(id);
        var cambio = new Set(cambiadas(r, o).map(function (c) { return c.k; }));
        if (cambio.size) tocados.add(id); else tocados.delete(id);
        tr.classList.toggle('tocada', cambio.size > 0);
        COLUMNAS.forEach(function (c, i) {
            var td = tr.cells[i], error = errores.get(id + '|' + c.k);
            td.classList.toggle('cambio', cambio.has(c.k));
            td.classList.toggle('mal', !!error);
            td.title = error || (cambio.has(c.k) ? 'Antes: ' + verValor(c, o[c.k], o) : '');
        });
    }

    function pintarBotones() {
        var n = 0;
        tocados.forEach(function (id) { n += cambiadas(actual.get(id), original.get(id)).length; });
        $('planGuardar').disabled = $('planDescartar').disabled = !n;
        $('planGuardarTexto').textContent = n ? 'Guardar (' + n + ')' : 'Guardar';
    }

    function pintarErrores(titulo) {
        var caja = $('planErrores');
        caja.hidden = !errores.size;
        caja.replaceChildren(crear('b', titulo || 'No se guardó nada. Corregí esto y volvé a guardar:'));
        errores.forEach(function (mensaje, clave) {
            var b = crear('button', mensaje);
            b.type = 'button';
            b.addEventListener('click', function () { irA(clave); });
            caja.append(b);
        });
    }

    function revisar() { errores = validar(Array.from(actual.values()), datos.codigosReservados, datos.largoMaximoNombre); }

    function pintarTodo() {
        Array.from(filas.rows).forEach(pintarFila);
        pintarBotones();
        pintarErrores();
    }

    // Despues de un intento fallido se revisa toda la hoja en cada cambio: arreglar un codigo repetido despinta tambien al otro.
    function alCambiar(tr) {
        if (intentoGuardar) { revisar(); pintarTodo(); } else { pintarFila(tr); pintarBotones(); }
    }

    function filtrar() {
        var texto = $('planBuscar').value.trim().toLowerCase(), tipo = $('planTipo').value, solo = $('planSoloCambios').checked, vistos = 0;
        Array.from(filas.rows).forEach(function (tr) {
            var id = Number(tr.dataset.id), r = actual.get(id);
            var ok = (!texto || r.nombre.toLowerCase().includes(texto) || r.codigo.includes(texto)) && (!tipo || r.tipo === tipo) && (!solo || tocados.has(id));
            tr.hidden = !ok;
            if (ok) vistos++;
        });
        $('planContador').textContent = vistos + ' de ' + actual.size + ' productos';
    }

    function mostrarColumnas() {
        raiz.querySelectorAll('[data-c]').forEach(function (x) { x.hidden = !porClave.get(x.dataset.c).v; });
    }

    function armarMenuColumnas() {
        $('planColumnas').replaceChildren.apply($('planColumnas'), COLUMNAS.slice(2).map(function (c) {
            var label = crear('label'), tilde = crear('input');
            tilde.type = 'checkbox';
            tilde.checked = !!c.v;
            tilde.addEventListener('change', function () { c.v = tilde.checked; mostrarColumnas(); });
            label.append(tilde, c.h);
            return label;
        }));
    }

    // Lleva el cursor a una celda, sacando los filtros y mostrando la columna si hace falta.
    function irA(clave) {
        var partes = clave.split('|'), col = porClave.get(partes[1]), tr = filaDe(partes[0]);
        if (!tr) return;
        $('planBuscar').value = $('planTipo').value = '';
        $('planSoloCambios').checked = false;
        if (!col.v) { col.v = true; armarMenuColumnas(); }
        filtrar();
        mostrarColumnas();
        var el = tr.cells[COLUMNAS.indexOf(col)].firstChild;
        el.scrollIntoView({ block: 'center', inline: 'center' });
        el.focus();
    }

    // ---------- Edicion ----------

    function colDe(el) { return porClave.get(el.closest('td').dataset.c); }
    function datoDe(el) { return actual.get(Number(el.closest('tr').dataset.id)); }

    function anotar(el) {
        var c = colDe(el), r = datoDe(el);
        r[c.k] = c.t === 'b' ? el.checked : el.value;
        ajustarCierre(r, c.k);
        el.closest('tr').cells[COLUMNAS.indexOf(porClave.get('cierre'))].firstChild.checked = r.cierre;
    }

    // Un valor pegado desde otra planilla.
    function pegar(el, valor) {
        var c = colDe(el);
        valor = valor.trim();
        if (c.t === 'b') el.checked = /^(s[ií]|1|true|verdadero|x)$/i.test(valor);
        else if (c.t === 's') {
            var opcion = Array.from(el.options).find(function (o) { return o.text.trim().toLowerCase() === valor.toLowerCase(); });
            if (!opcion) return;
            el.value = opcion.value;
        } else if (c.t === 'n') {
            datoDe(el)[c.k] = normalizar(valor);
            el.value = mostrar(c, datoDe(el)[c.k]);
            return;
        } else el.value = valor;
        anotar(el);
    }

    filas.addEventListener('input', function (e) { anotar(e.target); alCambiar(e.target.closest('tr')); });

    // Al entrar a un importe se ve sin separador de miles; al salir vuelve a verse con miles y decimales.
    filas.addEventListener('focusin', function (e) {
        var el = e.target;
        if (el.type !== 'text') return;
        if (colDe(el).t === 'n') el.value = datoDe(el)[colDe(el).k];
        el.select();
    });
    filas.addEventListener('focusout', function (e) {
        var el = e.target;
        if (el.type !== 'text') return;
        if (colDe(el).t === 'n') el.value = mostrar(colDe(el), datoDe(el)[colDe(el).k]);
        $('planAyuda').textContent = '';
    });

    // Lo que no corresponde al campo no llega a escribirse.
    filas.addEventListener('beforeinput', function (e) {
        var el = e.target;
        if (el.type !== 'text' || e.data == null) return;
        var c = colDe(el);
        if (c.t === 't') return;
        var texto = c.t === 'n' ? (e.data.length > 1 ? normalizar(e.data) : e.data.replace('.', ',')) : e.data.trim();
        var queda = el.value.slice(0, el.selectionStart) + texto + el.value.slice(el.selectionEnd);
        var ok = c.t === 'n' ? new RegExp('^\\d*(,\\d{0,' + c.dec + '})?$').test(queda) : /^\d*$/.test(queda);
        $('planAyuda').textContent = ok ? '' : c.t === 'n' ? c.h + ': solo números, con hasta ' + c.dec + ' decimales.' : c.h + ': solo números enteros positivos.';
        if (!ok) e.preventDefault();
        else if (texto !== e.data) {
            e.preventDefault();
            el.setRangeText(texto, el.selectionStart, el.selectionEnd, 'end');
            el.dispatchEvent(new Event('input', { bubbles: true }));
        }
    });

    filas.addEventListener('click', function (e) {
        if (!e.target.classList.contains('deshacer')) return;
        var tr = e.target.closest('tr'), id = Number(tr.dataset.id);
        actual.set(id, Object.assign({}, original.get(id)));
        var nueva = armarFila(id);
        tr.replaceWith(nueva);
        alCambiar(nueva);
    });

    function visibles() { return Array.from(filas.rows).filter(function (tr) { return !tr.hidden; }); }

    // Enter baja, Mayus+Enter sube; en los campos de texto tambien las flechas.
    filas.addEventListener('keydown', function (e) {
        var el = e.target, td = el.closest('td');
        if (!td || el.tagName === 'BUTTON') return;
        var paso = e.key === 'Enter' ? (e.shiftKey ? -1 : 1) : el.type !== 'text' ? 0 : e.key === 'ArrowDown' ? 1 : e.key === 'ArrowUp' ? -1 : 0;
        if (!paso) return;
        e.preventDefault();
        var lista = visibles(), otra = lista[lista.indexOf(td.parentNode) + paso];
        if (otra) otra.cells[td.cellIndex].firstChild.focus();
    });

    // Pegar un rango copiado de Excel: se reparte desde la celda actual, sobre lo que se esta viendo.
    filas.addEventListener('paste', function (e) {
        var texto = e.clipboardData.getData('text').replace(/\r?\n$/, '');
        if (!/[\t\n]/.test(texto)) return;
        e.preventDefault();
        var td = e.target.closest('td'), lista = visibles(), desde = lista.indexOf(td.parentNode);
        texto.split(/\r?\n/).forEach(function (linea, i) {
            var tr = lista[desde + i];
            if (!tr) return;
            var celdas = Array.from(tr.cells).filter(function (c) { return !c.hidden && c.dataset.c; });
            var columna = celdas.findIndex(function (c) { return c.dataset.c === td.dataset.c; });
            linea.split('\t').forEach(function (valor, j) {
                var celda = celdas[columna + j];
                if (celda && !celda.classList.contains('lectura')) pegar(celda.firstChild, valor);
            });
            pintarFila(tr);
        });
        if (intentoGuardar) { revisar(); pintarTodo(); } else pintarBotones();
    });

    // ---------- Guardar, descartar y salir ----------

    // botones: [texto, accion, principal].
    function preguntar(titulo, contenido, botones) {
        $('planDialogoTitulo').textContent = titulo;
        dialogo.querySelector('.cuerpo').replaceChildren(typeof contenido === 'string' ? crear('p', contenido) : contenido);
        dialogo.querySelector('.pie').replaceChildren.apply(dialogo.querySelector('.pie'), botones.map(function (b) {
            var boton = crear('button', b[0], 'btn btn-sm ' + (b[2] ? 'btn-success' : 'btn-secondary'));
            boton.type = 'button';
            boton.addEventListener('click', function () { dialogo.close(); if (b[1]) b[1](); });
            return boton;
        }));
        dialogo.showModal();
    }

    function resumen() {
        var tabla = crear('table'), titulo = tabla.insertRow();
        ['Producto', 'Dato', 'Antes', 'Después'].forEach(function (t) { titulo.append(crear('th', t)); });
        tocados.forEach(function (id) {
            var o = original.get(id), r = actual.get(id);
            cambiadas(r, o).forEach(function (c) {
                var tr = tabla.insertRow();
                [o.nombre, c.h, verValor(c, o[c.k], o), verValor(c, r[c.k], o)].forEach(function (texto, i) { tr.append(crear('td', texto, i === 2 ? 'antes' : '')); });
            });
        });
        return tabla;
    }

    function cargar(productos) {
        productos.map(recibir).forEach(function (p) {
            original.set(p.id, p);
            actual.set(p.id, Object.assign({}, p));
        });
    }

    async function enviar() {
        var ids = Array.from(tocados);
        var cambios = ids.map(function (id) { return paraGuardar(actual.get(id), original.get(id)); });
        marco.inert = true;
        $('planGuardar').disabled = $('planDescartar').disabled = true;
        $('planGuardarTexto').textContent = 'Guardando...';
        var respuesta;
        try {
            var r = await fetch(raiz.dataset.urlGuardar, {
                method: 'POST', credentials: 'same-origin',
                body: new URLSearchParams({ cambiosJson: JSON.stringify(cambios), __RequestVerificationToken: raiz.querySelector('[name=__RequestVerificationToken]').value })
            });
            // Con la sesion vencida llega la pantalla de ingreso en lugar de la respuesta.
            if (!r.ok || !(r.headers.get('content-type') || '').includes('json')) throw new Error('Respuesta inesperada: ' + r.status);
            respuesta = await r.json();
        } catch (error) {
            console.error('No se pudo guardar la planilla de productos.', error);
            pintarBotones();
            preguntar('No se pudo confirmar el guardado', 'Puede haberse cortado la conexión o vencido la sesión. Tus cambios siguen en la pantalla: '
                + 'volvé a intentar. Si no anda, entrá de nuevo al sistema en otra pestaña y guardá desde acá.', [['Aceptar']]);
            return;
        } finally {
            marco.inert = false;
        }

        if (respuesta.ok) {
            intentoGuardar = false;
            errores.clear();
            tocados.clear();
            cargar(respuesta.productos);
            $('planSoloCambios').checked = false; // ya no queda ninguno cambiado: la hoja se veria vacia
            armarTodo();
            preguntar('Cambios guardados', ids.length === 1 ? 'Se actualizó 1 producto.' : 'Se actualizaron ' + ids.length + ' productos.', [['Aceptar']]);
            return;
        }
        if (respuesta.mensaje) {
            pintarBotones();
            preguntar('No se guardó nada', respuesta.mensaje, [['Aceptar']]);
            return;
        }

        errores = new Map(respuesta.errores.map(function (e) { return [e.id + '|' + e.campo, e.mensaje]; }));
        if (respuesta.conflicto) traerCambiosAjenos(respuesta);
        else {
            Array.from(filas.rows).forEach(pintarFila);
            pintarBotones();
            pintarErrores();
            irA(errores.keys().next().value);
        }
    }

    // Otra persona modifico productos de esta hoja: se traen sus datos y quedan marcados los cambios propios, para volver a guardar.
    function traerCambiosAjenos(respuesta) {
        var avisos = respuesta.errores.map(function (e) { return e.mensaje; });
        var recibidos = new Set(respuesta.productos.map(function (p) { return p.id; }));
        respuesta.productos.map(recibir).forEach(function (p) {
            actual.set(p.id, ponerAlDia(actual.get(p.id), original.get(p.id), p));
            original.set(p.id, p);
        });
        respuesta.errores.forEach(function (e) {
            if (!recibidos.has(e.id)) { actual.delete(e.id); original.delete(e.id); tocados.delete(e.id); }
        });
        errores.clear();
        intentoGuardar = false;
        armarTodo();
        var lista = crear('div');
        lista.append(crear('p', 'Ya traje los datos actuales. Tus cambios siguen marcados en amarillo: revisalos y volvé a guardar.'));
        avisos.forEach(function (a) { lista.append(crear('p', a)); });
        preguntar('No se guardó nada: otra persona modificó productos', lista, [['Revisar']]);
    }

    $('planGuardar').addEventListener('click', function () {
        intentoGuardar = true;
        revisar();
        pintarTodo();
        if (errores.size) { irA(errores.keys().next().value); return; }
        preguntar('Revisá los cambios antes de guardar', resumen(), [['Volver a la planilla'], ['Confirmar y guardar', enviar, true]]);
    });

    function descartar() {
        original.forEach(function (o, id) { actual.set(id, Object.assign({}, o)); });
        errores.clear();
        intentoGuardar = false;
        $('planSoloCambios').checked = false;
        armarTodo();
    }
    $('planDescartar').addEventListener('click', function () {
        preguntar('Descartar cambios', 'Todas las celdas vuelven a como estaban.', [['Seguir editando'], ['Descartar', descartar]]);
    });

    $('planVolver').addEventListener('click', function (e) {
        if (!tocados.size) return;
        e.preventDefault();
        preguntar('Hay cambios sin guardar', 'Si salís ahora se pierden.', [['Seguir editando'], ['Salir sin guardar', function () {
            saliendo = true;
            window.location.href = raiz.dataset.urlVolver;
        }]]);
    });
    window.addEventListener('beforeunload', function (e) { if (tocados.size && !saliendo) e.preventDefault(); });

    // ---------- Barra ----------

    $('planBuscar').addEventListener('input', filtrar);
    $('planTipo').addEventListener('change', filtrar);
    $('planSoloCambios').addEventListener('change', filtrar);

    function abrirColumnas(abrir) {
        $('planColumnas').hidden = !abrir;
        $('planBtnColumnas').setAttribute('aria-expanded', String(abrir));
    }
    $('planBtnColumnas').addEventListener('click', function () { abrirColumnas($('planColumnas').hidden); });
    document.addEventListener('click', function (e) { if (!e.target.closest('.plan-menu')) abrirColumnas(false); });

    cargar(datos.productos);
    Array.from(new Set(datos.tipos.concat(datos.productos.map(function (p) { return p.tipo; })))).forEach(function (t) {
        if (t) $('planTipo').add(new Option(t, t));
    });
    armarCabecera();
    armarMenuColumnas();
    armarTodo();
    mostrarColumnas();
})();
