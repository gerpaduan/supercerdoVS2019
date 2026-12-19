/*
 * POS sin conexion: PDF de una venta armado en la propia PC (2026-12-19, pedido del usuario: "opcion 3, generar el PDF de esa
 * venta, como en el POS con conexion"). Sin conexion no hay idVenta ni servidor que lo genere (el POS normal usa
 * Ventas/Imprimir?documento=detalle), asi que se escribe un PDF minimo a mano: A4, texto en Courier (ancho fijo, las columnas
 * quedan alineadas sin medir fuentes), sin librerias ni imagenes. Las funciones puras (lineas, construir) corren en Node
 * (WebCore.Tests/js/pos-offline-pdf.test.js); abrir() es lo unico que toca el navegador.
 * Datos: los mismos que el ticket (PosOfflineTicket) mas vendedor y observaciones. Caracteres fuera de Latin-1 salen como "?".
 */
(function (root) {
    'use strict';

    // Hoja A4 en puntos y tipografia: Courier 10 pt = 6 pt por caracter.
    var ANCHO = 595, ALTO = 842, MARGEN = 40, TAMANO = 10, INTERLINEADO = 13;
    var COLUMNAS = Math.floor((ANCHO - 2 * MARGEN) / (TAMANO * 0.6));
    var LINEAS_POR_PAGINA = Math.floor((ALTO - 2 * MARGEN) / INTERLINEADO);
    // Columnas de la tabla de productos (suman COLUMNAS - 2 de separacion).
    var A_NOMBRE = 38, A_CANTIDAD = 12, A_PRECIO = 15, A_IMPORTE = 17;

    function truncar(texto, max) {
        texto = texto == null ? '' : String(texto);
        return texto.length > max ? texto.substring(0, max) : texto;
    }

    function derecha(texto, ancho) { texto = truncar(texto, ancho); return new Array(ancho - texto.length + 1).join(' ') + texto; }
    function izquierda(texto, ancho) { texto = truncar(texto, ancho); return texto + new Array(ancho - texto.length + 1).join(' '); }

    // Formato N2 de .NET en es-AR (igual que el ticket): miles con punto y decimales con coma.
    function n2(valor) { return Number(valor || 0).toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }); }
    function f3(valor) { return Number(valor || 0).toLocaleString('es-AR', { minimumFractionDigits: 3, maximumFractionDigits: 3, useGrouping: false }); }
    function dos(n) { return (n < 10 ? '0' : '') + n; }

    // Parte un texto largo en renglones de a lo sumo `ancho` caracteres (corta en espacios cuando puede).
    function envolver(texto, ancho) {
        var salida = [];
        String(texto || '').split(/\r?\n/).forEach(function (parrafo) {
            var actual = '';
            parrafo.split(/\s+/).filter(Boolean).forEach(function (palabra) {
                while (palabra.length > ancho) {
                    if (actual) { salida.push(actual); actual = ''; }
                    salida.push(palabra.substring(0, ancho));
                    palabra = palabra.substring(ancho);
                }
                if (!actual) actual = palabra;
                else if ((actual + ' ' + palabra).length <= ancho) actual += ' ' + palabra;
                else { salida.push(actual); actual = palabra; }
            });
            if (actual) salida.push(actual);
        });
        return salida;
    }

    // venta: { clientId, fecha, formaPago, efectivoMixto, lineas: [{nombre, cantKg, precioKg}], total, pagaCon, vuelto, vendedor,
    // observaciones }; encabezado: catalogo.ticket ({ negocio, slogan1..3, ocultarEncabezado }).
    // Devuelve los renglones del documento: { texto, negrita }.
    function lineas(venta, encabezado) {
        var r = [];
        var nuevo = function (texto, negrita) { r.push({ texto: texto, negrita: !!negrita }); };
        encabezado = encabezado || {};
        if (!encabezado.ocultarEncabezado) {
            if (encabezado.negocio) nuevo(truncar(encabezado.negocio, COLUMNAS), true);
            [encabezado.slogan1, encabezado.slogan2, encabezado.slogan3].forEach(function (s) {
                if (s && s !== '-') nuevo(truncar(s, COLUMNAS));
            });
            nuevo('');
        }
        var f = venta.fecha instanceof Date ? venta.fecha : new Date(venta.fecha);
        nuevo('DETALLE DE VENTA', true);
        nuevo('-No valido como Factura-');
        nuevo('');
        nuevo('Nro. T. OFF-' + String(venta.clientId || '').substring(0, 8).toUpperCase());
        nuevo('Fecha: ' + dos(f.getDate()) + '/' + dos(f.getMonth() + 1) + '/' + f.getFullYear() + '   Hora: ' + dos(f.getHours()) + ':' + dos(f.getMinutes()));
        nuevo('Cliente: Consumidor Final');
        if (venta.vendedor) nuevo(truncar('Vendedor: ' + venta.vendedor, COLUMNAS));
        nuevo('Forma de pago: ' + (venta.formaPago || '') + (venta.efectivoMixto > 0 ? ' (Efectivo ' + n2(venta.efectivoMixto) + ')' : ''));
        if (venta.observaciones) envolver('Observacion: ' + venta.observaciones, COLUMNAS).forEach(function (l) { nuevo(l); });
        nuevo('');
        nuevo(izquierda('Producto', A_NOMBRE) + derecha('Cantidad', A_CANTIDAD) + derecha('Precio', A_PRECIO) + derecha('Importe', A_IMPORTE), true);
        nuevo(new Array(A_NOMBRE + A_CANTIDAD + A_PRECIO + A_IMPORTE + 1).join('-'));
        (venta.lineas || []).forEach(function (l) {
            nuevo(izquierda((l.nombre || '').trim(), A_NOMBRE) + derecha(f3(l.cantKg), A_CANTIDAD)
                + derecha(n2(l.precioKg), A_PRECIO) + derecha(n2(l.cantKg * l.precioKg), A_IMPORTE));
        });
        nuevo(new Array(A_NOMBRE + A_CANTIDAD + A_PRECIO + A_IMPORTE + 1).join('-'));
        var ancho = A_NOMBRE + A_CANTIDAD + A_PRECIO + A_IMPORTE;
        nuevo(izquierda('TOTAL', ancho - A_IMPORTE) + derecha(n2(venta.total), A_IMPORTE), true);
        if (venta.pagaCon > 0) {
            nuevo(izquierda('Pago', ancho - A_IMPORTE) + derecha(n2(venta.pagaCon), A_IMPORTE));
            nuevo(izquierda('Vuelto', ancho - A_IMPORTE) + derecha(n2(venta.vuelto || 0), A_IMPORTE));
        }
        return r;
    }

    // Texto de un renglon como literal PDF: cada caracter es un byte (Latin-1 = WinAnsi para acentos y n con tilde); lo demas "?".
    function literal(texto) {
        var s = '';
        for (var i = 0; i < texto.length; i++) {
            var c = texto.charCodeAt(i);
            if (c > 255) c = 63;
            if (c === 40 || c === 41 || c === 92) s += '\\';
            s += String.fromCharCode(c);
        }
        return '(' + s + ')';
    }

    // Arma el PDF (Uint8Array). Objetos: 1 catalogo, 2 paginas, 3 Courier, 4 Courier-Bold y, por pagina, un par pagina/contenido.
    function construir(venta, encabezado) {
        var renglones = lineas(venta, encabezado);
        var paginas = [];
        for (var i = 0; i < renglones.length; i += LINEAS_POR_PAGINA) paginas.push(renglones.slice(i, i + LINEAS_POR_PAGINA));
        if (!paginas.length) paginas.push([]);

        var objetos = [];   // objetos[n-1] = cuerpo del objeto n
        var primeraPagina = 5;
        var kids = paginas.map(function (p, k) { return (primeraPagina + 2 * k) + ' 0 R'; }).join(' ');
        objetos.push('<< /Type /Catalog /Pages 2 0 R >>');
        objetos.push('<< /Type /Pages /Kids [' + kids + '] /Count ' + paginas.length + ' >>');
        objetos.push('<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>');
        objetos.push('<< /Type /Font /Subtype /Type1 /BaseFont /Courier-Bold /Encoding /WinAnsiEncoding >>');
        paginas.forEach(function (pagina, k) {
            var contenido = pagina.map(function (l, j) {
                var y = ALTO - MARGEN - TAMANO - j * INTERLINEADO;
                return 'BT /' + (l.negrita ? 'F2' : 'F1') + ' ' + TAMANO + ' Tf ' + MARGEN + ' ' + y + ' Td ' + literal(l.texto) + ' Tj ET';
            }).join('\n');
            var numContenido = primeraPagina + 2 * k + 1;
            objetos.push('<< /Type /Page /Parent 2 0 R /MediaBox [0 0 ' + ANCHO + ' ' + ALTO + '] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents ' + numContenido + ' 0 R >>');
            objetos.push('<< /Length ' + contenido.length + ' >>\nstream\n' + contenido + '\nendstream');
        });

        // Cada caracter del texto es un byte, asi que la posicion en el texto es el desplazamiento que pide la tabla xref.
        var texto = '%PDF-1.4\n';
        var posiciones = [];
        objetos.forEach(function (cuerpo, n) {
            posiciones.push(texto.length);
            texto += (n + 1) + ' 0 obj\n' + cuerpo + '\nendobj\n';
        });
        var inicioXref = texto.length;
        texto += 'xref\n0 ' + (objetos.length + 1) + '\n0000000000 65535 f \n';
        posiciones.forEach(function (p) { texto += ('0000000000' + p).slice(-10) + ' 00000 n \n'; });
        texto += 'trailer\n<< /Size ' + (objetos.length + 1) + ' /Root 1 0 R >>\nstartxref\n' + inicioXref + '\n%%EOF\n';

        var bytes = new Uint8Array(texto.length);
        for (var b = 0; b < texto.length; b++) bytes[b] = texto.charCodeAt(b) & 255;
        return bytes;
    }

    // Abre el PDF en otra pestaña (como el POS con conexion); si el navegador bloquea la ventana, lo descarga.
    function abrir(venta, encabezado) {
        var bytes = construir(venta, encabezado);
        var url = root.URL.createObjectURL(new root.Blob([bytes], { type: 'application/pdf' }));
        var ventana = root.open(url, '_blank');
        if (!ventana) {
            var a = root.document.createElement('a');
            a.href = url;
            a.download = 'venta-OFF-' + String(venta.clientId || '').substring(0, 8).toUpperCase() + '.pdf';
            root.document.body.appendChild(a);
            a.click();
            a.remove();
        }
        // El navegador ya leyo el archivo para entonces: se libera la memoria.
        root.setTimeout(function () { root.URL.revokeObjectURL(url); }, 60000);
        return Promise.resolve(true);
    }

    var api = { lineas: lineas, construir: construir, abrir: abrir };
    root.PosOfflinePdf = api;
    if (typeof module !== 'undefined' && module.exports) module.exports = api;
})(typeof window !== 'undefined' ? window : globalThis);
