// Balance Economico (Reportes): calcula y dibuja el resultado a partir del JSON de Views/Reportes/_BalanceEconomico.cshtml.
// Sumar o no la cuenta corriente se resuelve aca, sin volver al servidor. "calcular" y "variacion" son puras (tests en
// WebCore.Tests/js/reporte-balance.test.js). Se carga antes que reportes.js, que activa los anchos de la tabla ya dibujada.
(function (global) {
    'use strict';

    var MAXIMO_BARRAS_GASTOS = 8;

    function sumar(renglones) {
        return (renglones || []).reduce(function (total, r) { return total + r.total; }, 0);
    }

    // Totales de un periodo. "base" es lo que se toma como ventas: contado, o contado + cuenta corriente.
    function calcular(periodo, sumarCuentaCorriente) {
        var compras = sumar(periodo.compras);
        var gastos = sumar(periodo.gastos);
        var total = periodo.contado + periodo.cuentaCorriente;
        var base = sumarCuentaCorriente ? total : periodo.contado;
        return {
            contado: periodo.contado,
            efectivo: periodo.efectivo,
            electronico: sumar(periodo.electronico),
            cuentaCorriente: periodo.cuentaCorriente,
            total: total,
            base: base,
            compras: compras,
            gastos: gastos,
            balance: base - compras - gastos
        };
    }

    // Cambio porcentual contra el periodo comparado; null si no se puede calcular (no habia nada con que comparar).
    function variacion(actual, anterior) {
        if (Math.round(actual) === Math.round(anterior)) return 0;
        return anterior ? (actual - anterior) / Math.abs(anterior) * 100 : null;
    }

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = { calcular: calcular, variacion: variacion };
        return;
    }

    var nodoDatos = document.getElementById('balanceEconomicoDatos');
    if (!nodoDatos) return;
    var datos = JSON.parse(nodoDatos.textContent);
    var abiertos = {};

    function el(id) { return document.getElementById(id); }
    function esc(texto) {
        return String(texto).replace(/[&<>"']/g, function (c) { return '&#' + c.charCodeAt(0) + ';'; });
    }
    function numero(valor, decimales) {
        return valor.toLocaleString('es-AR', { minimumFractionDigits: decimales || 0, maximumFractionDigits: decimales || 0 });
    }
    function pesos(valor) {
        var redondo = Math.round(valor);
        return (redondo < 0 ? '−$\u00a0' : '$\u00a0') + numero(Math.abs(redondo));
    }
    function porcentaje(parte, base) {
        return base > 0 ? numero(parte / base * 100, 1) + ' %' : '';
    }

    // "alza": 1 = subir es bueno, -1 = subir es malo, 0 = ni una cosa ni la otra (sin color).
    function cambio(actual, anterior, alza) {
        var v = variacion(actual, anterior);
        if (v === null) return '—';
        if (v === 0) return 'igual';
        var clase = !alza ? '' : (v * alza > 0 ? 'be-bien' : 'be-mal');
        return '<span class="' + clase + '">' + (v > 0 ? '▲' : '▼') + ' ' + numero(Math.abs(v), 1) + ' %</span>';
    }

    // Valor de un renglon de detalle en otro periodo (0 si ese periodo no lo tiene).
    function buscar(renglones, nombre) {
        var hallado = renglones.filter(function (r) { return r.nombre.toLowerCase() === nombre.toLowerCase(); })[0];
        return hallado ? hallado.total : 0;
    }

    // Nombres de un detalle en cualquiera de los periodos: lo que hubo antes y ahora no, tambien se muestra.
    function nombresDe(clave) {
        var nombres = [];
        datos.periodos.forEach(function (p) {
            p[clave].forEach(function (r) {
                if (!nombres.some(function (n) { return n.toLowerCase() === r.nombre.toLowerCase(); })) nombres.push(r.nombre);
            });
        });
        return nombres;
    }

    function dibujarResultado(sumarCc, calculos) {
        var c = calculos[0];
        var anterior = calculos[1];
        el('beResultadoTitulo').textContent = c.balance < 0 ? 'Lo que faltó en el período' : 'Lo que quedó en el período';
        el('beResultado').textContent = pesos(c.balance);
        el('beResultado').classList.toggle('be-mal', c.balance < 0);

        if (anterior) {
            var dif = c.balance - anterior.balance;
            el('beResultadoDif').innerHTML = '<span class="' + (dif >= 0 ? 'be-bien' : 'be-mal') + '">' + (dif >= 0 ? '▲ ' : '▼ ') +
                pesos(Math.abs(dif)) + '</span> contra ' + esc(datos.periodos[1].rango) + ' (' + pesos(anterior.balance) + ')';
        }

        // Barra "de cada $100": si se gasto mas de lo vendido no hay parte que quede, y se dice cuanto falto.
        var titulo = '<h2>De cada $100 vendidos' + (sumarCc ? '' : ' al contado') + '</h2>';
        if (c.base <= 0) {
            el('beCien').innerHTML = titulo + '<p class="be-sub">No hubo ventas en este período.</p>';
            return;
        }
        var partes = [
            { nombre: 'Compras', valor: c.compras, color: 'compras' },
            { nombre: 'Gastos', valor: c.gastos, color: 'gastos' }
        ];
        if (c.balance > 0) partes.push({ nombre: 'Queda', valor: c.balance, color: 'queda' });
        var suma = partes.reduce(function (t, p) { return t + Math.max(0, p.valor); }, 0);
        el('beCien').innerHTML = titulo + '<div class="be-cien">' + partes.filter(function (p) { return p.valor > 0; }).map(function (p) {
            // El importe solo se escribe si entra en su tramo; igual esta en la leyenda y en la tabla.
            var texto = p.valor / suma >= 0.08 ? '$' + numero(p.valor / c.base * 100) : '';
            return '<div class="' + (p.color === 'queda' ? 'be-q' : '') + '" title="' + p.nombre + ': ' + pesos(p.valor) +
                '" style="flex:' + (p.valor / suma * 100) + ' 0 0;background:var(--be-' + p.color + ')">' + texto + '</div>';
        }).join('') + '</div><div class="be-ley">' + partes.map(function (p) {
            return '<span><i style="background:var(--be-' + p.color + ')"></i>' + p.nombre + ' ' + pesos(p.valor) + '</span>';
        }).join('') + (c.balance < 0 ? '<span class="be-mal">Faltan ' + pesos(-c.balance) + '</span>' : '') + '</div>';
    }

    // En el encabezado el rango va con el año en dos cifras: la tabla tiene que dejarle lugar al concepto.
    function rangoCorto(rango) { return rango.replace(/\/\d\d(\d\d)(?!\d)/g, '/$1'); }

    function dibujarEncabezado() {
        el('beEncabezado').innerHTML = '<tr><th data-rs="concepto">Concepto</th>' +
            datos.periodos.map(function (p, i) {
                var titulo = i === 0 ? 'Este período' : datos.comparativoAutomatico ? 'Anterior' : 'Comparado';
                return '<th data-rs="periodo" class="be-c-periodo' + (i ? ' be-solo-ancho' : '') + '">' + titulo + '<small>' + esc(rangoCorto(p.rango)) + '</small></th>' +
                    (i ? '' : '<th data-rs="porcentaje" class="be-c-porcentaje be-solo-ancho">% de ventas</th>');
            }).join('') + (datos.periodos.length > 1 ? '<th data-rs="cambio" class="be-c-cambio">Cambio</th>' : '') + '</tr>';
    }

    function dibujarTabla(sumarCc, calculos) {
        // "valor" recibe el indice del periodo; "resta" muestra el signo menos adelante.
        function fila(clase, titulo, valor, alza, resta) {
            var valores = datos.periodos.map(function (p, i) { return valor(i); });
            return '<tr class="' + clase + '"><td>' + titulo + '</td>' + valores.map(function (v, i) {
                return '<td class="be-c-periodo' + (i ? ' be-solo-ancho' : '') + '">' + pesos(resta && Math.round(v) ? -v : v) + '</td>' +
                    (i ? '' : '<td class="be-c-porcentaje be-solo-ancho">' + (clase.indexOf('be-fuera') >= 0 ? '' : porcentaje(v, calculos[0].base)) + '</td>');
            }).join('') + (valores.length > 1 ? '<td class="be-c-cambio">' + cambio(valores[0], valores[1], alza) + '</td>' : '') + '</tr>';
        }
        function de(clave) { return function (i) { return calculos[i][clave]; }; }
        function titulo(clave, texto) {
            if (!nombresDe(clave).length) return texto;
            return '<button type="button" class="be-abrir" data-detalle="' + clave + '" aria-expanded="' + !!abiertos[clave] + '">' + texto + '</button>';
        }
        function detalle(clave, clase, alza, resta) {
            if (!abiertos[clave]) return '';
            return nombresDe(clave).map(function (nombre) {
                return fila(clase, esc(nombre), function (i) { return buscar(datos.periodos[i][clave], nombre); }, alza, resta);
            }).join('');
        }

        var nivel = sumarCc ? 'be-n3' : 'be-n2';
        var filas = fila('be-g', sumarCc ? 'Ventas totales' : 'Ventas contado', de('base'), 1);
        if (sumarCc) filas += fila('be-n2', 'Contado', de('contado'), 1);
        filas += fila(nivel, 'Efectivo', de('efectivo'), 0);
        filas += fila(nivel, titulo('electronico', 'Pago electrónico'), de('electronico'), 0) + detalle('electronico', sumarCc ? 'be-n4' : 'be-n3', 0);
        if (datos.periodos.some(function (p) { return p.sinForma.cantidad > 0; }))
            filas += fila(nivel, 'Sin forma de pago', function (i) { return datos.periodos[i].sinForma.total; }, 0);
        if (sumarCc) filas += fila('be-n2', 'Cuenta corriente', de('cuentaCorriente'), 0);
        filas += fila('be-g', titulo('compras', 'Compras'), de('compras'), -1, true) + detalle('compras', 'be-n3', -1, true);
        filas += fila('be-g', titulo('gastos', 'Gastos'), de('gastos'), -1, true) + detalle('gastos', 'be-n3', -1, true);
        filas += fila('be-res', 'Balance económico', de('balance'), 1);
        if (!sumarCc) {
            filas += fila('be-n2 be-fuera', 'Cuenta corriente <span class="be-nota">(no suma al balance)</span>', de('cuentaCorriente'), 0);
            filas += fila('be-n2 be-fuera', 'Total vendido, con cuenta corriente', de('total'), 0);
        }
        el('beFilas').innerHTML = filas;
    }

    // Control del periodo principal: el contado tiene que ser efectivo + pago electronico.
    function dibujarControl() {
        var s = datos.periodos[0].sinForma;
        var control = el('beControl');
        control.classList.toggle('be-aviso', s.cantidad > 0);
        if (!s.cantidad) {
            control.textContent = '✓ Efectivo + pago electrónico coincide con ventas contado: todas tienen forma de pago.';
            return;
        }
        control.innerHTML = '<strong>⚠ ' + numero(s.cantidad) + (s.cantidad === 1 ? ' venta' : ' ventas') + ' sin forma de pago</strong>, por ' + pesos(s.total) +
            (s.cantidad === 1 ? '. Está' : '. Están') + ' en ventas contado, pero no en efectivo ni en pago electrónico.' +
            '<ul>' + s.ventas.map(function (v) {
                return '<li><a href="' + esc(datos.urlVenta + '?id=' + encodeURIComponent(v.nombre)) + '" target="_blank" rel="noopener">Venta ' + esc(v.nombre) + '</a> ' + pesos(v.total) + '</li>';
            }).join('') + (s.cantidad > s.ventas.length ? '<li>y ' + numero(s.cantidad - s.ventas.length) + ' más</li>' : '') + '</ul>';
    }

    function dibujarSemanas(sumarCc) {
        var ALTO = 140, MARGEN = 24;
        var n = datos.semanas.length;
        el('beSemanasTitulo').textContent = 'Balance de las últimas ' + (n > 1 ? n + ' semanas' : 'semanas');
        if (!n) {
            el('beSemanasSub').textContent = 'Tus días permitidos no alcanzan para mostrar una semana completa.';
            el('beSemanas').style.display = 'none';
            return;
        }
        var valores = datos.semanas.map(function (s) { return s.contado + (sumarCc ? s.cuentaCorriente : 0); });
        var maximo = Math.max.apply(null, valores.concat(0));
        var minimo = Math.min.apply(null, valores.concat(0));
        var enMillones = Math.max(maximo, -minimo) >= 1e6;
        var escala = maximo > minimo ? ALTO / (maximo - minimo) : 0;
        var cero = MARGEN + maximo * escala;
        el('beSemanasSub').textContent = (enMillones ? 'En millones de pesos' : 'En miles de pesos') + ', de a 7 días hasta el ' + datos.semanas[n - 1].hasta;
        el('beSemanas').innerHTML = datos.semanas.map(function (s, i) {
            var v = valores[i], alto = Math.abs(v) * escala, arriba = v >= 0 ? cero - alto : cero;
            var texto = 'Del ' + s.etiqueta + ' al ' + s.hasta + ': ' + pesos(v);
            return '<div class="be-semana' + (i === n - 1 ? ' be-ultima' : '') + '" tabindex="0" role="img" title="' + texto + '" aria-label="' + texto + '">' +
                '<i style="top:' + arriba + 'px;height:' + alto + 'px;border-radius:' + (v >= 0 ? '4px 4px 0 0' : '0 0 4px 4px') + '"></i>' +
                '<span style="top:' + (v >= 0 ? arriba - 20 : arriba + alto + 3) + 'px">' + (v < 0 ? '−' : '') + numero(Math.abs(v) / (enMillones ? 1e6 : 1e3), enMillones ? 1 : 0) + '</span></div>';
        }).join('') + '<div class="be-cero" style="top:' + cero + 'px"></div>';
        el('beSemanasEjes').innerHTML = datos.semanas.map(function (s) { return '<span>' + s.etiqueta + '</span>'; }).join('');
    }

    function dibujarGastos() {
        var gastos = datos.periodos[0].gastos;
        el('beGastosSub').textContent = gastos.length ? pesos(sumar(gastos)) + ' en total' : 'Sin gastos en este período.';
        // Muchas categorias: las mas grandes y el resto junto (el detalle completo esta en la tabla).
        var visibles = gastos.length > MAXIMO_BARRAS_GASTOS ? gastos.slice(0, MAXIMO_BARRAS_GASTOS - 1) : gastos;
        var resto = gastos.slice(visibles.length);
        if (resto.length) visibles = visibles.concat({ nombre: 'Otras ' + resto.length, total: sumar(resto) });
        var maximo = Math.max.apply(null, visibles.map(function (g) { return g.total; }).concat(1));
        el('beGastos').innerHTML = visibles.map(function (g) {
            return '<div class="be-barra"><span>' + esc(g.nombre) + '</span><div><i style="width:' + Math.max(0, g.total / maximo * 100) + '%"></i></div><b>' + pesos(g.total) + '</b></div>';
        }).join('');
    }

    function dibujarMovimiento(calculos) {
        // "valor" recibe el periodo y sus totales.
        function dato(nombre, valor, formato, alza) {
            var v = datos.periodos.map(function (p, i) { return valor(p, calculos[i]); });
            return '<div><span>' + nombre + '</span><b>' + formato(v[0]) + '</b><span>' + (v.length > 1 ? cambio(v[0], v[1], alza) : '') + '</span></div>';
        }
        function kg(v) { return numero(v) + ' kg'; }
        el('beMovimiento').innerHTML =
            dato('Tickets', function (p) { return p.tickets; }, function (v) { return numero(v); }, 1) +
            dato('Ticket promedio', function (p, c) { return p.tickets ? c.total / p.tickets : 0; }, pesos, 1) +
            dato('Cantidad vendida', function (p) { return p.kilos; }, function (v) { return numero(v); }, 1) +
            dato('Kilos de pesables', function (p) { return p.kilosPesables; }, kg, 1);
        el('beCobros').innerHTML =
            dato('Cobros a clientes', function (p) { return p.cobros; }, pesos, 0) +
            dato('Pagos a proveedores', function (p) { return p.pagos; }, pesos, 0) +
            '<div><span>Diferencia</span><b>' + pesos(datos.periodos[0].cobros - datos.periodos[0].pagos) + '</b></div>';
    }

    function dibujar() {
        var sumarCc = el('beSumarCuentaCorriente').checked;
        var calculos = datos.periodos.map(function (p) { return calcular(p, sumarCc); });
        dibujarResultado(sumarCc, calculos);
        dibujarTabla(sumarCc, calculos);
        dibujarSemanas(sumarCc);
        dibujarMovimiento(calculos);
    }

    // El switch de los filtros queda oculto pero viaja al volver a buscar o abrir en ventana: se mantiene igual.
    // Se busca cada vez porque los filtros se recargan al cambiar el tipo de reporte.
    function sincronizarFiltro() {
        var filtro = el('incluirVentasCuentaCorrienteBalance');
        if (filtro) filtro.checked = el('beSumarCuentaCorriente').checked;
    }

    el('beRango').textContent = datos.periodos[0].rango;
    if (datos.periodos[1]) el('beComparado').textContent = ' comparado con ' + datos.periodos[1].rango;
    el('beSumarCuentaCorriente').checked = datos.incluirCuentaCorriente;
    el('beSumarCuentaCorriente').addEventListener('change', function () { sincronizarFiltro(); dibujar(); });
    el('beFilas').addEventListener('click', function (ev) {
        var boton = ev.target.closest('.be-abrir');
        if (!boton) return;
        var clave = boton.getAttribute('data-detalle');
        abiertos[clave] = !abiertos[clave];
        dibujar();
        el('beFilas').querySelector('[data-detalle="' + clave + '"]').focus();
    });
    document.querySelector('.reportes-page').classList.add('be-con-resultado');

    dibujarEncabezado();
    dibujarControl();
    dibujarGastos();
    dibujar();
})(typeof window !== 'undefined' ? window : globalThis);
