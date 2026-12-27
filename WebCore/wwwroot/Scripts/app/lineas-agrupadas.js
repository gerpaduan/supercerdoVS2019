/* Pantallas "Lineas" de Ventas, Compras, Stock y Movimientos (2026-12-21: de a 100, ver docs/DECISIONS.md "Lineas de a 100").
   El servidor filtra, ordena y totaliza TODO el periodo (Services/LineasListado.cs) y manda un tramo de tarjetas; este script junta
   los filtros en vivo, los pide con listado-por-tramos.js y dibuja: totales, "Ver detalles" y la tabla "Ver solo lineas". */
(function () {
    // Pausa al escribir antes de volver a consultar.
    var ESPERA_FILTRO_MS = 350;

    function toggleAvisoFiltrosPendientes(show) {
        var alerta = document.getElementById('alertaFiltrosPendientes');
        if (!alerta) return;
        alerta.classList.toggle('d-none', !show);
    }

    function bindFiltrosPendientes(page) {
        var recarga = page.querySelectorAll('.js-filtro-recarga');
        Array.prototype.forEach.call(recarga, function (input) {
            input.addEventListener('change', function () {
                toggleAvisoFiltrosPendientes(true);
            });
        });

        var form = page.querySelector('.js-form-filtros-lineas');
        if (form) {
            form.addEventListener('submit', function () {
                toggleAvisoFiltrosPendientes(false);
            });
        }
    }

    // raiz: la pagina entera, o una tarjeta recien llegada.
    function syncDetalles(page, raiz) {
        var expandir = false;
        var toggle = page.querySelector('.js-toggle-detalles-general');
        if (toggle) expandir = !!toggle.checked;

        Array.prototype.forEach.call((raiz || page).querySelectorAll('.linea-registro-extra'), function (item) {
            item.classList.toggle('d-none', !expandir);
        });
    }

    // Filtros en vivo -> parametros de la accion Lineas (los mismos nombres que usan PDF y Excel). Cada campo: { clave, valor, ids,
    // casilla, marcada }. Con seleccion exacta (filtro-picker.js) viajan los IDs y no el texto, que es solo un resumen; las casillas
    // (formas de pago) van juntas, separadas por coma. Funcion pura, con test.
    function armarFiltros(campos) {
        var filtros = {};
        campos.forEach(function (campo) {
            if (campo.casilla) {
                var nombre = campo.clave === 'formaPago' ? 'formasPago' : campo.clave;
                if (!campo.marcada) filtros[nombre] = filtros[nombre] || '';
                else filtros[nombre] = (filtros[nombre] ? filtros[nombre] + ',' : '') + campo.valor;
                return;
            }
            if (campo.ids !== undefined) {
                filtros['ids' + campo.clave.charAt(0).toUpperCase() + campo.clave.slice(1)] = campo.ids;
            }
            filtros[campo.clave] = campo.ids ? '' : (campo.valor || '').trim();
        });
        return filtros;
    }

    // inicial = true: lo que traia la pagina (lo que ya aplico el servidor), aunque el navegador haya restaurado otro valor al volver.
    function leerFiltros(page, inicial) {
        return armarFiltros(Array.prototype.map.call(page.querySelectorAll('[data-live-filter]'), function (input) {
            var valor = input.value;
            if (inicial && input.tagName === 'SELECT') {
                var elegida = Array.prototype.filter.call(input.options, function (opcion) { return opcion.defaultSelected; })[0] || input.options[0];
                valor = elegida ? elegida.value : '';
            } else if (inicial && input.type !== 'checkbox') {
                valor = input.defaultValue;
            }
            return {
                clave: input.getAttribute('data-live-filter'),
                valor: valor,
                ids: input.hasAttribute('data-filtro-picker') ? (input.dataset.ids || '') : undefined,
                casilla: input.type === 'checkbox',
                marcada: inicial ? input.defaultChecked : input.checked
            };
        }));
    }

    function formatNumber(value, decimals) {
        return Number(value || 0).toLocaleString('es-AR', {
            minimumFractionDigits: decimals,
            maximumFractionDigits: decimals
        });
    }

    function formatCurrency(value) {
        return Number(value || 0).toLocaleString('es-AR', {
            style: 'currency',
            currency: 'ARS'
        });
    }

    // Totales de todo lo filtrado: los calcula el servidor y llegan en el pie del listado (data-totales).
    function mostrarTotales(page) {
        var pie = page.querySelector('[data-tramo-pie]');
        var totales = JSON.parse((pie && pie.getAttribute('data-totales')) || '{}');
        // "Solo lo anulado" (Ventas) informa los totales en positivo y con otros titulos.
        var soloAnulado = aplicados.anulaciones === 'solo';

        page.classList.toggle('vl-solo-anulado', soloAnulado);
        Array.prototype.forEach.call(page.querySelectorAll('[data-texto-solo]'), function (titulo) {
            titulo.textContent = titulo.getAttribute(soloAnulado ? 'data-texto-solo' : 'data-texto-normal');
        });

        var map = {
            totalRegistros: totales.registros || 0,
            totalLineas: totales.lineas || 0,
            totalKg: formatNumber(totales.kg, 3),
            totalImporte: formatCurrency(totales.importe),
            totalUnidades: formatNumber(totales.unidades, 0)
        };

        Object.keys(map).forEach(function (key) {
            var el = document.getElementById(key);
            if (el) el.textContent = map[key];
        });
    }

    // Filas intercaladas: marca una de cada dos filas.
    // El color lo pone cada pantalla; hoy solo Lineas de venta tiene estilo para "lc-alterna".
    function marcarFilasAlternas(filas) {
        Array.prototype.forEach.call(filas, function (fila, i) { fila.classList.toggle('lc-alterna', i % 2 === 1); });
    }

    // Clase CSS de una columna de la vista plana: "campo:Forma de pago" -> "lc-forma-de-pago", "total" -> "lc-total".
    function claseColumna(col) {
        return 'lc-' + String(col.etiquetaCampo || col.clave).toLowerCase().replace(/[^a-z0-9]+/g, '-');
    }

    // Nombres de las sucursales en el orden del combo de la pantalla. Se leen UNA sola vez: buscar en la pagina por cada fila
    // congelaba el navegador con miles de lineas.
    var nombresSucursales = null;

    function indiceSucursal(page, nombre) {
        if (!nombresSucursales) {
            nombresSucursales = Array.prototype.filter.call(page.querySelectorAll('select[name="idSucursal"] option'), function (opcion) { return opcion.value !== '-1'; })
                .map(function (opcion) { return opcion.textContent.trim(); });
        }
        return Math.max(0, nombresSucursales.indexOf(nombre)) % 4;
    }

    // Resaltados de la vista plana de VENTAS: fecha con la hora destacada, sucursal con su color y cantidad recuadrada. El color de la
    // sucursal sale de su posicion en el combo de la pantalla (mismo criterio que Lineas.cshtml en la vista agrupada).
    function decorarCeldaVentas(page, col, texto, row) {
        if (col.clave === 'producto') {
            var anulacion = row.getAttribute('data-anulacion');
            // Las marcas pueden bajar de renglon: en un solo renglon la tabla ya no entraba a lo ancho.
            return '<span class="js-producto-nombre">' + escaparHtml(texto) + '</span>'
                + (anulacion ? ' <span class="vl-marca">' + (anulacion === 'contra' ? 'Anulación' : 'Anulada') + '</span>' : '')
                + (row.getAttribute('data-cancelada') === '1' ? ' <span class="vl-marca vl-marca-cancelada">Venta cancelada</span>' : '');
        }
        var tipoDescuento = row.getAttribute('data-descuento');
        if (col.clave === 'descuento' && tipoDescuento) {
            return '<span class="vl-dr vl-dr-' + escaparHtml(tipoDescuento) + '">' + escaparHtml(texto) + '</span>';
        }
        if (col.clave === 'fecha') {
            var partes = /^(\d{2}\/\d{2}\/\d{4}) (\d{2}:\d{2})$/.exec(texto);
            if (partes) return '<span class="vl-fecha">' + partes[1] + ' <span class="vl-hora">' + partes[2] + '</span></span>';
        }
        if (col.etiquetaCampo === 'Sucursal' && texto && texto !== '-') {
            return '<span class="vl-suc vl-suc-' + indiceSucursal(page, texto) + '">' + escaparHtml(texto) + '</span>';
        }
        if (col.clave === 'peso' && texto) {
            return '<i class="fas fa-balance-scale vl-peso vl-peso-' + escaparHtml(row.getAttribute('data-peso')) + '" aria-hidden="true"></i>' + escaparHtml(texto);
        }
        // Tara registrada pese al aviso del POS (o "posible", del aviso viejo): resaltada con los colores de la vista agrupada.
        var tara = row.getAttribute('data-tara');
        if (col.clave === 'tara' && (tara === 'confirmada' || tara === 'posible')) {
            // "0,010 advertida": la marca va debajo de los kg; en un renglon la tabla no entraba a lo ancho.
            var partesTara = texto.split(' ');
            return escaparHtml(partesTara[0]) + ' <span class="vl-marca vl-marca-tara-' + tara + '">' + escaparHtml(partesTara[1]) + '</span>';
        }
        if (col.clave === 'kg') return '<span class="vl-cant">' + escaparHtml(texto) + '</span>';
        return escaparHtml(texto);
    }

    // ---------------------------------------------------------------------------------------------
    // Vista "Ver solo lineas" (Compras, Ventas, Movimientos y Stock): tabla plana con una fila por linea, ordenable.
    // Solo se activa si la pantalla tiene el boton #btnVistaSoloLineas. Compras y Ventas comparten columnas
    // (cantidad, precio, total); Movimientos (data-clave-vista="movimientos", 2026-11-11) tiene las suyas: cantidad, unidades,
    // balanza y observacion de la linea; Stock (data-clave-vista="stock", 2026-12-07) tambien: cantidad, signo y observacion.
    // El servidor ordena todas las lineas y manda cada una como una tarjeta de UNA linea; aca se arma la fila con esa tarjeta. Las
    // tarjetas no se ocultan (los exports las consultan), se oculta su contenedor .js-vista-agrupada.
    // ---------------------------------------------------------------------------------------------
    var vistaPlana = null;
    // Filtros con los que se pidio lo que se ve.
    var aplicados = {};

    function escaparHtml(value) {
        return (value === null || value === undefined ? '' : String(value))
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');
    }

    // Pares etiqueta/valor de la cabecera de una tarjeta (los que muestra "Ver detalles").
    function leerCamposCabecera(card) {
        var campos = [];
        Array.prototype.forEach.call(card.querySelectorAll('.linea-registro-extra > div'), function (col) {
            var etiqueta = col.children[0];
            var valor = col.children[1];
            if (!etiqueta || !valor) return;
            campos.push({ etiqueta: etiqueta.textContent.trim(), valor: valor.textContent.trim() });
        });
        return campos;
    }

    // Pantalla de Movimientos: no tiene "Creado" ni precios; la linea trae unidades, balanza y observacion. La observacion del
    // movimiento (cabecera) se deja afuera para no ensanchar la tabla: se ve en "Ver registro".
    function definirColumnasVistaPlanaMovimientos(camposCabecera) {
        var columnas = [{ clave: 'fecha', texto: 'Fecha', tipo: 'fecha', primerOrden: 'desc' }];

        camposCabecera.forEach(function (campo) {
            var etiqueta = campo.etiqueta.toLowerCase();
            if (etiqueta === 'fecha' || etiqueta === 'observaciones') return;
            columnas.push({ clave: 'campo:' + campo.etiqueta, texto: campo.etiqueta, tipo: 'texto', etiquetaCampo: campo.etiqueta });
        });

        columnas.push({ clave: 'codigo', texto: 'Código', tipo: 'codigo' });
        columnas.push({ clave: 'producto', texto: 'Producto', tipo: 'texto' });
        columnas.push({ clave: 'kg', texto: 'Cantidad / kg', tipo: 'num', derecha: true });
        columnas.push({ clave: 'unidades', texto: 'Total unidades', tipo: 'num', derecha: true });
        columnas.push({ clave: 'balanza', texto: 'Balanza', tipo: 'texto' });
        columnas.push({ clave: 'observacion', texto: 'Observación línea', tipo: 'texto' });
        columnas.push({ clave: 'acciones', texto: '', tipo: 'acciones' });
        return columnas;
    }

    // Pantalla de Stock > Lineas (2026-12-07): sin precios ni "Creado"; la linea trae cantidad, signo (+/-/=) y observacion
    // ("Peso balanza" o "-"). La cabecera aporta tipo de operacion, sucursal y usuario; su observacion queda afuera, como en
    // Movimientos, para no ensanchar la tabla (se ve en "Ver registro").
    function definirColumnasVistaPlanaStock(camposCabecera) {
        var columnas = [{ clave: 'fecha', texto: 'Fecha', tipo: 'fecha', primerOrden: 'desc' }];

        camposCabecera.forEach(function (campo) {
            var etiqueta = campo.etiqueta.toLowerCase();
            if (etiqueta === 'fecha' || etiqueta === 'observacion') return;
            columnas.push({ clave: 'campo:' + campo.etiqueta, texto: campo.etiqueta, tipo: 'texto', etiquetaCampo: campo.etiqueta });
        });

        columnas.push({ clave: 'codigo', texto: 'Código', tipo: 'codigo' });
        columnas.push({ clave: 'producto', texto: 'Producto', tipo: 'texto' });
        columnas.push({ clave: 'kg', texto: 'Cantidad / kg', tipo: 'num', derecha: true });
        columnas.push({ clave: 'signo', texto: 'Signo', tipo: 'texto' });
        columnas.push({ clave: 'observacion', texto: 'Observación línea', tipo: 'texto' });
        columnas.push({ clave: 'acciones', texto: '', tipo: 'acciones' });
        return columnas;
    }

    function definirColumnasVistaPlana(camposCabecera) {
        if (vistaPlana && vistaPlana.modo === 'movimientos') return definirColumnasVistaPlanaMovimientos(camposCabecera);
        if (vistaPlana && vistaPlana.modo === 'stock') return definirColumnasVistaPlanaStock(camposCabecera);

        // En Ventas "Creado" va a la derecha de "Total línea" (2026-11-26); en Compras sigue al lado de "Fecha".
        var esVentas = !!vistaPlana && vistaPlana.modo === 'ventas';
        var columnaCreado = { clave: 'creado', texto: 'Creado', tipo: 'fecha', primerOrden: 'desc' };
        var columnas = [{ clave: 'fecha', texto: esVentas ? 'Fecha y hora' : 'Fecha', tipo: 'fecha', primerOrden: 'desc' }];
        if (!esVentas) columnas.push(columnaCreado);

        // Datos de la cabecera de la compra/venta (proveedor, sucursal, cliente, vendedor...), por etiqueta: asi la misma
        // logica sirve para Compras y Ventas. "Fecha" ya es la primera columna.
        camposCabecera.forEach(function (campo) {
            if (campo.etiqueta.toLowerCase() === 'fecha') return;
            columnas.push({ clave: 'campo:' + campo.etiqueta, texto: campo.etiqueta, tipo: 'texto', etiquetaCampo: campo.etiqueta });
        });

        columnas.push({ clave: 'codigo', texto: 'Código', tipo: 'codigo' });
        columnas.push({ clave: 'producto', texto: 'Producto', tipo: 'texto' });
        columnas.push({ clave: 'kg', texto: 'Cantidad / kg', tipo: 'num', derecha: true });
        if (esVentas && vistaPlana.conPeso) columnas.push({ clave: 'peso', texto: 'Peso', tipo: 'texto' });
        if (esVentas && vistaPlana.conTara) columnas.push({ clave: 'tara', texto: 'Tara', tipo: 'texto' });
        columnas.push({ clave: 'precio', texto: 'Precio', tipo: 'num', derecha: true });
        if (esVentas) columnas.push({ clave: 'descuento', texto: 'Desc./Rec.', tipo: 'texto' });
        columnas.push({ clave: 'total', texto: 'Total línea', tipo: 'num', derecha: true });
        if (esVentas) columnas.push(columnaCreado);
        columnas.push({ clave: 'acciones', texto: '', tipo: 'acciones' });
        return columnas;
    }

    // Agrega las filas de las tarjetas recien llegadas. Las columnas salen de los datos de cabecera; si aparece uno nuevo (el titular
    // solo viene en algunas compras) se rearma la tabla entera.
    function agregarFilasPlanas(page, nuevas, reinicio) {
        var cuerpo = page.querySelector('.js-vista-plana .js-plana-cuerpo');
        var cards = nuevas;
        var campos = reinicio ? [] : vistaPlana.campos;
        var cantidadCampos = campos.length;
        nuevas.forEach(function (card) {
            leerCamposCabecera(card).forEach(function (campo) {
                if (!campos.some(function (c) { return c.etiqueta === campo.etiqueta; })) campos.push({ etiqueta: campo.etiqueta });
            });
        });
        if (reinicio || campos.length !== cantidadCampos) {
            cards = page.querySelectorAll('.js-registro-card');
            cuerpo.textContent = '';
        }
        vistaPlana.campos = campos;
        vistaPlana.columnas = definirColumnasVistaPlana(campos);

        var columnas = vistaPlana.columnas;
        var html = [];

        Array.prototype.forEach.call(cards, function (card) {
            var porEtiqueta = {};
            leerCamposCabecera(card).forEach(function (campo) { porEtiqueta[campo.etiqueta] = campo.valor; });

            var creadoTexto = card.getAttribute('data-creado-texto') || '-';
            var enlace = card.querySelector('.linea-resumen-tools a.btn');
            var href = enlace ? enlace.getAttribute('href') : '';

            Array.prototype.forEach.call(card.querySelectorAll('.js-linea-row'), function (row) {
                var celdas = row.children;
                var textos;

                if (vistaPlana.modo === 'movimientos') {
                    // Celdas de la linea de un movimiento: codigo, producto, cantidad / kg, total unidades, balanza, observacion.
                    textos = {
                        fecha: porEtiqueta['Fecha'] || '',
                        codigo: celdas[0] ? celdas[0].textContent.trim() : '',
                        producto: celdas[1] ? celdas[1].textContent.trim() : '',
                        kg: celdas[2] ? celdas[2].textContent.trim() : '',
                        unidades: celdas[3] ? celdas[3].textContent.trim() : '',
                        balanza: celdas[4] ? celdas[4].textContent.trim() : '',
                        observacion: celdas[5] ? celdas[5].textContent.trim() : ''
                    };
                } else if (vistaPlana.modo === 'stock') {
                    // Celdas de la linea de stock: codigo, producto, cantidad / kg, tipo / signo, observacion.
                    textos = {
                        fecha: porEtiqueta['Fecha'] || '',
                        codigo: celdas[0] ? celdas[0].textContent.trim() : '',
                        producto: celdas[1] ? celdas[1].textContent.trim() : '',
                        kg: celdas[2] ? celdas[2].textContent.trim() : '',
                        signo: celdas[3] ? celdas[3].textContent.trim() : '',
                        observacion: celdas[4] ? celdas[4].textContent.trim() : ''
                    };
                } else {
                    textos = {
                        fecha: porEtiqueta['Fecha'] || '',
                        creado: creadoTexto,
                        codigo: celdas[0] ? celdas[0].textContent.trim() : '',
                        // En Ventas la celda de producto trae ademas las marcas: el nombre va en su propio span.
                        producto: celdas[1] ? (celdas[1].querySelector('.js-producto-nombre') || celdas[1]).textContent.trim() : '',
                        descuento: row.getAttribute('data-descuento-texto') || '-',
                        peso: row.getAttribute('data-peso-texto') || '',
                        tara: row.getAttribute('data-tara-texto') || '',
                        kg: celdas[2] ? celdas[2].textContent.trim() : '',
                        precio: celdas[3] ? celdas[3].textContent.trim() : '',
                        total: celdas[4] ? celdas[4].textContent.trim() : ''
                    };

                }

                var celdasHtml = columnas.map(function (col) {
                    if (col.tipo === 'acciones') {
                        return '<td class="text-nowrap">' + (href
                            ? '<a class="btn btn-sm btn-outline-primary" href="' + escaparHtml(href) + '" data-volver title="Ver registro" aria-label="Ver registro"><i class="fas fa-eye"></i></a>'
                            : '') + '</td>';
                    }

                    var texto;
                    if (col.etiquetaCampo) texto = porEtiqueta[col.etiquetaCampo] || '';
                    else texto = textos[col.clave];

                    var clases = [];
                    if (col.derecha) clases.push('text-right');
                    // Solo "Fecha" va en una linea; "Creado" (con segundos) puede partirse para que la tabla entre en pantalla.
                    if (col.clave === 'fecha') clases.push('js-plana-nowrap');
                    clases.push(claseColumna(col));
                    var contenido = vistaPlana.modo === 'ventas' ? decorarCeldaVentas(page, col, texto, row) : escaparHtml(texto);
                    return '<td class="' + clases.join(' ') + '">' + contenido + '</td>';
                });

                // La fila plana hereda las marcas de anulacion de su linea (fondo y tachado).
                var clasesFila = ['anulada', 'contra', 'original-anulada'].filter(function (c) { return row.classList.contains(c); }).join(' ');
                html.push('<tr' + (clasesFila ? ' class="' + clasesFila + '"' : '') + '>' + celdasHtml.join('') + '</tr>');
            });
        });

        cuerpo.insertAdjacentHTML('beforeend', html.join(''));
        marcarFilasAlternas(cuerpo.children);
        dibujarEncabezado(page);
    }

    // Titulos de la tabla, con la flecha en la columna por la que esta ordenada.
    function dibujarEncabezado(page) {
        var encabezado = page.querySelector('.js-vista-plana .js-plana-encabezado');
        var criterio = vistaPlana.orden;
        encabezado.innerHTML = vistaPlana.columnas.map(function (col) {
            if (col.tipo === 'acciones') return '<th></th>';
            var activa = col.clave === criterio.clave;
            // La clase "lc-<columna>" (la misma que llevan sus celdas) permite ocultar la columna (columnas-visibles.js).
            return '<th class="js-plana-ordenable ' + claseColumna(col) + (col.derecha ? ' text-right' : '') + '" data-clave="' + escaparHtml(col.clave)
                + (activa ? '" aria-sort="' + (criterio.dir === 'asc' ? 'ascending' : 'descending') : '')
                // <wbr> tras la "/" deja partir "Nro/comprobante" en dos renglones (si no es la columna mas ancha de la tabla).
                + '" title="Ordenar por ' + escaparHtml(col.texto) + '">' + escaparHtml(col.texto).replace(/\//g, '/<wbr>') + '<span class="js-plana-flecha">'
                + (activa ? (criterio.dir === 'asc' ? '▲' : '▼') : '') + '</span></th>';
        }).join('');

    }

    // Primer clic en una columna ordena ascendente (fechas: la mas reciente primero); otro clic invierte. Ordena el servidor, sobre
    // todas las lineas y no solo las que ya se cargaron.
    function engancharOrden(page) {
        page.querySelector('.js-vista-plana .js-plana-encabezado').addEventListener('click', function (event) {
            var th = event.target.closest ? event.target.closest('th.js-plana-ordenable') : null;
            if (!th) return;

            var clave = th.getAttribute('data-clave');
            var col = vistaPlana.columnas.filter(function (c) { return c.clave === clave; })[0];
            if (!col) return;

            if (vistaPlana.orden.clave === clave) {
                vistaPlana.orden.dir = vistaPlana.orden.dir === 'asc' ? 'desc' : 'asc';
            } else {
                vistaPlana.orden = { clave: clave, dir: col.primerOrden || 'asc' };
            }
            consultar(page);
        });
    }

    // Filtros en vivo + vista y orden: lo que viaja al servidor.
    function parametros(filtros) {
        var pedido = Object.assign({}, filtros);
        var plana = !!vistaPlana && vistaPlana.activa;
        pedido.vista = plana ? 'lineas' : '';
        pedido.orden = plana ? vistaPlana.orden.clave : '';
        pedido.dir = plana ? vistaPlana.orden.dir : '';
        return pedido;
    }

    // Deja los filtros en vivo en la direccion, sin recargar: con F5 o al volver de un registro el servidor los aplica de entrada.
    function actualizarDireccion(filtros) {
        var url = new URL(window.location.href);
        var enDireccion = Object.assign({}, filtros, { vista: vistaPlana && vistaPlana.activa ? 'lineas' : '' });
        Object.keys(enDireccion).forEach(function (clave) {
            if (enDireccion[clave]) url.searchParams.set(clave, enDireccion[clave]);
            else url.searchParams.delete(clave);
        });
        // Filtros con los que se llego desde el listado y que estos reemplazan: si quedaran, "Todos" o el proveedor vacio no se respetarian.
        if ('tipoOperacion' in filtros) url.searchParams.delete('tipoCompra');
        if ('proveedor' in filtros) url.searchParams.delete('texto');
        window.history.replaceState(window.history.state, '', url);
    }

    // Vuelve a pedir el listado desde el principio con lo que hay en pantalla; lo dibuja mostrar() cuando llega.
    function consultar(page) {
        window.clearTimeout(consultaPendiente);
        aplicados = leerFiltros(page);
        actualizarDireccion(aplicados);
        var plana = page.querySelector('.js-vista-plana');
        if (plana) plana.style.opacity = '.5';
        window.ListadoPorTramos.recargar(parametros(aplicados)).then(function () {
            if (plana) plana.style.opacity = '';
        });
    }
    var consultaPendiente = 0;

    // Dibuja lo recien llegado: tarjetas nuevas ya puestas en la lista por listado-por-tramos.js (o las que traia la pagina).
    function mostrar(page, nuevas, reinicio) {
        nuevas = nuevas.filter(function (nodo) { return nodo.classList.contains('js-registro-card'); });
        nuevas.forEach(function (card) {
            syncDetalles(page, card);
            marcarFilasAlternas(card.querySelectorAll('.js-linea-row'));
            // Barra de desplazamiento flotante de las tablas anchas: se engancha sola nada mas que al abrir la pagina.
            if (window.TableScrollSync) window.TableScrollSync.refresh(card);
        });
        if (reinicio) {
            mostrarTotales(page);
            if (vistaPlana) aplicarModoVista(page, vistaPlana.boton, vistaPlana.activa);
        }
        if (vistaPlana && vistaPlana.activa) agregarFilasPlanas(page, nuevas, reinicio);
    }

    function mostrarVacio(page, selector) {
        ['.js-lineas-empty-server', '.js-lineas-empty-client'].forEach(function (cada) {
            var mensaje = page.querySelector(cada);
            if (mensaje) mensaje.classList.toggle('d-none', cada !== selector);
        });
    }

    function claveAlmacenamientoVista(boton) {
        return 'lineasVistaSoloLineas_' + (boton.getAttribute('data-clave-vista') || 'general');
    }

    function aplicarModoVista(page, boton, activa) {
        var agrupada = page.querySelector('.js-vista-agrupada');
        var plana = page.querySelector('.js-vista-plana');
        if (agrupada) agrupada.classList.toggle('d-none', activa);
        if (plana) plana.classList.toggle('d-none', !activa);

        // "Ver detalles" solo tiene sentido en la vista agrupada.
        var switchDetalles = page.querySelector('.js-detalles-switch-wrap');
        if (switchDetalles) switchDetalles.classList.toggle('d-none', activa);

        // Controles propios de la vista plana (ej. "Columnas" en Ventas).
        Array.prototype.forEach.call(page.querySelectorAll('.js-solo-vista-plana'), function (item) {
            item.classList.toggle('d-none', !activa);
        });

        var texto = boton.querySelector('.js-vista-texto');
        var rotulo = boton.getAttribute(activa ? 'data-texto-agrupada' : 'data-texto-plana');
        if (texto) texto.textContent = rotulo;
        // Tooltip con el mismo rotulo: en Stock, en escritorio angosto, el boton queda solo con el icono.
        if (rotulo) boton.title = rotulo;
        var icono = boton.querySelector('i');
        if (icono) {
            icono.classList.toggle('fa-list', !activa);
            icono.classList.toggle('fa-layer-group', activa);
        }
        boton.setAttribute('aria-pressed', activa ? 'true' : 'false');
    }

    function iniciarVistaPlana(page) {
        var boton = page.querySelector('#btnVistaSoloLineas');
        if (!boton) return;

        vistaPlana = {
            boton: boton, activa: false, campos: [], columnas: [],
            // "movimientos" tiene columnas propias (ver definirColumnasVistaPlanaMovimientos); Compras y Ventas usan las de siempre.
            modo: boton.getAttribute('data-clave-vista') || '',
            // Solo Ventas, y si el servidor tiene el dato.
            conPeso: page.getAttribute('data-columna-peso') === '1',
            conTara: page.getAttribute('data-columna-tara') === '1',
            orden: { clave: 'fecha', dir: 'desc' }
        };

        engancharOrden(page);

        // "Buscar" recarga la pagina: con la vista en el formulario, el servidor ya la manda armada.
        var form = page.querySelector('.js-form-filtros-lineas');
        var campoVista = document.createElement('input');
        campoVista.type = 'hidden';
        campoVista.name = 'vista';
        if (form) form.appendChild(campoVista);

        boton.addEventListener('click', function () {
            var activa = !vistaPlana.activa;
            vistaPlana.activa = activa;
            campoVista.value = activa ? 'lineas' : '';
            consultar(page);
            try {
                window.localStorage.setItem(claveAlmacenamientoVista(boton), activa ? '1' : '0');
            } catch (e) {
                // Solo es una comodidad (sin storage la proxima busqueda vuelve a la vista agrupada); no se loguea.
            }
        });

        // Se recuerda el modo elegido para no volver siempre a las tarjetas.
        var guardado = '0';
        try {
            guardado = window.localStorage.getItem(claveAlmacenamientoVista(boton)) || '0';
        } catch (e) {
            // localStorage no disponible (modo privado, datos bloqueados): arranca en la vista agrupada.
        }
        vistaPlana.activa = guardado === '1';
        campoVista.value = vistaPlana.activa ? 'lineas' : '';
    }

    // Funcion pura con test (WebCore.Tests/js/lineas-agrupadas.test.js). En Node no hay pagina: se exporta y no se engancha nada.
    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { armarFiltros: armarFiltros };
    }
    if (typeof document === 'undefined') return;

    document.addEventListener('DOMContentLoaded', function () {
        var page = document.querySelector('[data-lineas-agrupadas-page]');
        if (!page) return;

        bindFiltrosPendientes(page);

        // Al escribir se espera una pausa; casillas y listas consultan enseguida. Si nada cambio (p. ej. una tecla de flecha) no se pide.
        Array.prototype.forEach.call(page.querySelectorAll('.js-filtro-vivo'), function (input) {
            var alInstante = input.type === 'checkbox' || input.tagName === 'SELECT';
            input.addEventListener(input.type === 'checkbox' ? 'change' : 'input', function () {
                window.clearTimeout(consultaPendiente);
                consultaPendiente = window.setTimeout(function () {
                    if (JSON.stringify(leerFiltros(page)) !== JSON.stringify(aplicados)) consultar(page);
                }, alInstante ? 0 : ESPERA_FILTRO_MS);
            });
        });

        var toggle = page.querySelector('.js-toggle-detalles-general');
        if (toggle) {
            toggle.addEventListener('change', function () {
                syncDetalles(page);
            });
        }

        document.addEventListener('listado-tramos:cambio', function (evento) {
            mostrar(page, evento.detail.filas, evento.detail.reinicio);
            if (evento.detail.reinicio) mostrarVacio(page, evento.detail.total > 0 ? '' : '.js-lineas-empty-client');
        });

        iniciarVistaPlana(page);
        aplicados = leerFiltros(page, true);
        var vistaServidor = new URLSearchParams(window.location.search).get('vista') === 'lineas';
        var vistaElegida = !!vistaPlana && vistaPlana.activa;
        if (vistaServidor !== vistaElegida || JSON.stringify(leerFiltros(page)) !== JSON.stringify(aplicados)) {
            // La vista recordada o lo que restauro el navegador al volver no es lo que mando el servidor: se pide de nuevo.
            consultar(page);
        } else {
            window.ListadoPorTramos.usar(parametros(aplicados));
            mostrar(page, Array.prototype.slice.call(page.querySelectorAll('.js-registro-card')), true);
        }
    });
})();
