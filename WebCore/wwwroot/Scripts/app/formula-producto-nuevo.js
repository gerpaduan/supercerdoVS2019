// Alta del producto ELABORADO sin salir de Elaborados/EditarFormula (2026-12-21, ver docs/DECISIONS.md).
// Maneja la pregunta "El código N no existe. ¿Crear el producto?" y el recuadro "Nuevo producto". Guarda con el mismo
// endpoint que el alta rápida del POS (Productos/GuardarRapidoPOS), que valida permiso, datos y código repetido.
// Depende de jQuery. La vista solo renderiza el HTML (y llama a init) si el usuario puede crear productos.
(function (window) {
    'use strict';

    // Misma clave que el alta rápida del POS: recuerda en esta PC el último IVA usado.
    var CLAVE_ULTIMO_IVA = 'posAltaRapidaUltimoIva';
    // Igual que el [StringLength(50)] de CorteUpsertVM.CorteDesc.
    var MAX_NOMBRE = 50;

    // Precio escrito por el usuario -> número, o NaN. Punto y coma son decimales (igual que el resto de esta
    // pantalla) y no hay separador de miles: "1.234,50" se rechaza en vez de adivinar.
    function leerPrecio(texto) {
        var limpio = String(texto === null || texto === undefined ? '' : texto).trim();
        return /^\d+([.,]\d{1,2})?$/.test(limpio) ? parseFloat(limpio.replace(',', '.')) : NaN;
    }

    // Valida lo cargado en el recuadro. Devuelve { campo, mensaje } del primer error, o null si está todo bien.
    function validar(datos) {
        var codigo = String(datos.codigo || '').trim();
        if (!/^\d+$/.test(codigo) || !(Number(codigo) > 0) || !Number.isSafeInteger(Number(codigo)))
            return { campo: 'codigo', mensaje: 'Ingresá un código válido (solo números, mayor a 0).' };

        var nombre = String(datos.nombre || '').trim();
        if (!nombre) return { campo: 'nombre', mensaje: 'Ingresá el nombre del producto.' };
        if (nombre.length > MAX_NOMBRE) return { campo: 'nombre', mensaje: 'El nombre puede tener hasta ' + MAX_NOMBRE + ' caracteres.' };

        var precio = leerPrecio(datos.precio);
        if (!(precio > 0)) return { campo: 'precio', mensaje: 'Ingresá un precio válido, sin separador de miles (ej. 4200 o 4200,50).' };

        if (!(parseInt(datos.idAlicuotaIva, 10) > 0)) return { campo: 'iva', mensaje: 'Elegí el IVA del producto.' };
        return null;
    }

    // Engancha los eventos. opciones:
    //   urlGuardar, urlAlicuotas, urlCodigoLibre: endpoints de ProductosController.
    //   token(): token antiforgery del formulario.
    //   alCrear(codigo): se llama con el producto ya guardado, para elegirlo como elaborado.
    //   alCancelar(): se llama al responder "No" o cancelar.
    // Devuelve { preguntar(codigo), cerrar(), bloqueaGuardado() }.
    function init(opciones) {
        var $ = window.jQuery;
        var $pregunta = $('#formulaProductoPregunta');
        var $alta = $('#formulaProductoAlta');
        var $error = $('#formulaProductoError');
        var campos = {
            codigo: $('#formulaProductoCodigo'),
            nombre: $('#formulaProductoNombre'),
            precio: $('#formulaProductoPrecio'),
            iva: $('#formulaProductoIva'),
            unidad: $('#formulaProductoUnidad')
        };
        var codigoPreguntado = '';
        var guardando = false;

        function cerrar() {
            $pregunta.addClass('d-none');
            $alta.addClass('d-none');
            $error.addClass('d-none').text('');
        }

        function mostrarError(mensaje, campo) {
            if (campo && campos[campo]) campos[campo].trigger('focus');
            $error.text(mensaje).removeClass('d-none');
        }

        function cancelar() {
            if (guardando) return;
            cerrar();
            opciones.alCancelar();
        }

        // Llena el combo de IVA una sola vez (la lista es de la empresa y no cambia mientras se carga la fórmula).
        function cargarAlicuotas() {
            if (campos.iva.children().length) return;
            $.get(opciones.urlAlicuotas).done(function (resp) {
                if (!resp || !resp.ok || campos.iva.children().length) return;
                (resp.alicuotas || []).forEach(function (a) {
                    campos.iva.append($('<option>').val(a.value).text(a.text));
                });

                var ultimo = null;
                try { ultimo = window.localStorage.getItem(CLAVE_ULTIMO_IVA); } catch (e) { /* sin almacenamiento local: se pide elegir */ }
                var recordado = !!ultimo && campos.iva.find('option').filter(function () { return this.value === ultimo; }).length > 0;
                // Sin un IVA recordado se obliga a elegir: preseleccionar el primero dejaría un IVA equivocado sin que se note.
                if (!recordado) campos.iva.prepend($('<option>').val('').text('Elegir...'));
                campos.iva.val(recordado ? ultimo : '');
            }).fail(function () {
                mostrarError('No se pudo cargar la lista de IVA. Cancelá y volvé a intentar.');
            });
        }

        function abrir(codigo) {
            cerrar();
            campos.codigo.val(codigo || '');
            campos.nombre.val('');
            campos.precio.val('');
            campos.unidad.val('false');
            $alta.removeClass('d-none');
            cargarAlicuotas();
            campos.nombre.trigger('focus');
        }

        function guardar() {
            if (guardando) return;
            var datos = {
                codigo: campos.codigo.val(),
                nombre: campos.nombre.val(),
                precio: campos.precio.val(),
                idAlicuotaIva: campos.iva.val()
            };
            var error = validar(datos);
            if (error) {
                mostrarError(error.mensaje, error.campo);
                return;
            }

            var codigo = String(Number(String(datos.codigo).trim()));
            guardando = true;
            $error.addClass('d-none').text('');
            $('#btnFormulaProductoGuardar, #btnFormulaProductoCancelar').prop('disabled', true);

            $.ajax({
                url: opciones.urlGuardar,
                type: 'POST',
                dataType: 'json',
                data: {
                    Codigo: codigo,
                    CorteDesc: String(datos.nombre).trim(),
                    PrecioKg: String(leerPrecio(datos.precio)),
                    IdAlicuotaIva: datos.idAlicuotaIva,
                    Pesable: campos.unidad.val(),
                    __RequestVerificationToken: opciones.token()
                }
            }).done(function (resp) {
                if (!resp || !resp.ok) {
                    mostrarError((resp && resp.error) || 'No se pudo guardar el producto.');
                    return;
                }
                try { window.localStorage.setItem(CLAVE_ULTIMO_IVA, String(datos.idAlicuotaIva)); } catch (e) { /* sin almacenamiento local: solo no se recuerda el IVA */ }
                cerrar();
                opciones.alCrear(codigo);
            }).fail(function () {
                // Sin respuesta no se sabe si llegó a guardarse: si se guardó, al reintentar avisa que el código ya existe.
                mostrarError('No se pudo contactar al servidor. Volvé a intentar.');
            }).always(function () {
                guardando = false;
                $('#btnFormulaProductoGuardar, #btnFormulaProductoCancelar').prop('disabled', false);
            });
        }

        $('#btnFormulaProductoSi').on('click', function () { abrir(codigoPreguntado); });
        $('#btnFormulaProductoNo, #btnFormulaProductoCancelar').on('click', cancelar);
        $('#btnFormulaProductoGuardar').on('click', guardar);

        // "+ Nuevo": abre el recuadro ya y completa el código libre cuando responde (sin pisar lo que se haya escrito).
        $('#btnNuevoElaboradoFormula').on('click', function () {
            abrir('');
            $.get(opciones.urlCodigoLibre).done(function (resp) {
                if (resp && resp.ok && !campos.codigo.val()) campos.codigo.val(resp.codigo);
            }).fail(function () {
                mostrarError('No se pudo sugerir un código libre. Escribilo a mano.', 'codigo');
            });
        });

        // El recuadro vive dentro del <form> de la fórmula: Enter guarda el PRODUCTO (sin esto enviaría la fórmula).
        // En los botones, Enter sigue siendo un clic. Alt+Enter (guardar fórmula) lo toma antes edit-page-guard.js y lo
        // frena bloqueaGuardado().
        $alta.on('keydown', function (e) {
            if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); cancelar(); return; }
            if (e.key !== 'Enter') return;
            e.stopPropagation();
            if (e.target && e.target.tagName === 'BUTTON') return;
            e.preventDefault();
            guardar();
        });
        // Solo 'input': 'change' también se dispara al sacar el foco y borraría un error recién mostrado.
        $alta.on('input', function () { $error.addClass('d-none').text(''); });

        return {
            preguntar: function (codigo) {
                cerrar();
                codigoPreguntado = String(codigo);
                $('#formulaProductoPreguntaCodigo').text(codigoPreguntado);
                $pregunta.removeClass('d-none');
                $('#btnFormulaProductoSi').trigger('focus');
            },
            cerrar: cerrar,
            // true si hay un producto a medio crear: el llamador corta el guardado de la fórmula.
            bloqueaGuardado: function () {
                if ($pregunta.hasClass('d-none') && $alta.hasClass('d-none')) return false;
                var mensaje = 'Hay un producto elaborado sin terminar de crear. Guardalo o cancelalo antes de guardar la fórmula.';
                if (window.Swal) window.Swal.fire('Elaborado', mensaje, 'warning'); else window.alert(mensaje);
                return true;
            }
        };
    }

    window.FormulaProductoNuevo = { init: init, validar: validar, leerPrecio: leerPrecio };
})(window);
