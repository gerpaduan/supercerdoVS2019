(function (window, $) {
    'use strict';

    function createPOSCart(options) {
        const POSState = options.POSState;
        const soloFormaPago = options.soloFormaPago === true;
        const eliminarFisicoLineasPendientes = options.eliminarFisicoLineasPendientes === true;
        // let (2026-11-03): con la autorizacion de otro usuario pasa a true hasta terminar la venta (ver
        // pedirAutorizacionBonificar y window.POSBonificarAutorizado).
        let puedeBonificar = options.puedeBonificar !== false;
        const mensajeSinPermisoBonificar = options.mensajeSinPermisoBonificar || "No tiene permisos para bonificar.";
        // Opcional: funcion que abre el pedido de autorizacion de otro usuario y devuelve una promesa con true/false. Sin
        // ella (Puntos de Expendio) queda solo el aviso de siempre.
        const pedirAutorizacionBonificar = typeof options.pedirAutorizacionBonificar === "function"
            ? options.pedirAutorizacionBonificar
            : null;

        // Sin el permiso: en vez de solo avisar, ofrece la autorizacion de otro usuario y, si la dan, repite el click.
        function sinPermisoBonificar(botonSelector) {
            if (!pedirAutorizacionBonificar) {
                showMessage("warning", "Bonificación", mensajeSinPermisoBonificar);
                return;
            }

            pedirAutorizacionBonificar().then(function (autorizado) {
                if (!autorizado) return;
                puedeBonificar = true;
                $(botonSelector).trigger("click");
            });
        }
        const deshabilitarAvisoSalida = options.deshabilitarAvisoSalida === true;

        function fnum(v) {
            return parseFloat(
                String(v ?? "")
                    .replace(/\$/g, "")
                    .trim()
                    .replace(",", ".")
            ) || 0.0;
        }

        function toFloatAR(v) {
            let s = String(v ?? "").trim();
            s = s.replace(/[^0-9,.\-]/g, "");

            const hasComma = s.includes(",");
            const hasDot = s.includes(".");

            if (hasComma && hasDot) {
                s = s.replace(/\./g, "").replace(",", ".");
            } else if (hasComma) {
                s = s.replace(",", ".");
            }

            const n = parseFloat(s);
            return isNaN(n) ? 0.0 : n;
        }

        // Importe en formato argentino ("$ 9.900,00") SOLO PARA MOSTRAR. Los textos guardados en cada linea
        // (linea.precio / subtotal / cant, "$ 9900.00") NO se pasan a este formato: fnum, parseNumeroPOS
        // (forma-pago.js), toFloatAR (pos-state.js) y parseMoney los vuelven a leer como numero, y con punto de
        // miles darian mal el importe (ej. fnum("$ 9.900,00") = 9.9). Recibe numero o texto con punto decimal.
        function fmtMoneda(v) {
            return "$ " + toFloatAR(v).toLocaleString("es-AR", {
                minimumFractionDigits: 2,
                maximumFractionDigits: 2
            });
        }

        function focusElementLater(selector) {
            if (!selector) return;

            setTimeout(function () {
                var $element = $(selector).filter(":visible").first();
                if (!$element.length) return;

                $element.trigger("focus");

                var element = $element.get(0);
                if (element && typeof element.select === "function") {
                    try { element.select(); } catch { }
                }
            }, 0);
        }

        function inferFocusTarget(title, text) {
            var safeTitle = String(title || "").toLowerCase();
            var safeText = String(text || "").toLowerCase();
            var modalLineaAbierto = $("#modalLineaVenta").hasClass("show");

            if (safeTitle.indexOf("cantidad inv") >= 0) {
                return modalLineaAbierto ? "#modalCantidad" : "#inputCantidad";
            }

            if (safeTitle.indexOf("precio inv") >= 0) {
                return modalLineaAbierto ? "#txtPrecioKg" : "#inputCodigo";
            }

            if (safeText.indexOf("precio es 0") >= 0) {
                return "#inputCodigo";
            }

            return "";
        }

        function showMessage(icon, title, text, afterClose) {
            var inferredSelector = inferFocusTarget(title, text);
            var closeHandler = typeof afterClose === "function"
                ? afterClose
                : function () {
                    if (inferredSelector) {
                        focusElementLater(inferredSelector);
                    }
                };

            if (window.Swal) {
                Swal.fire({ icon: icon, title: title, text: text }).then(function () {
                    if (typeof closeHandler === "function") {
                        closeHandler();
                    }
                });
                return;
            }

            alert(text || title);
            if (typeof closeHandler === "function") {
                closeHandler();
            }
        }

        const CANT_DECIMALES = 3;
        const CANT_MINIMA = 0.010;
        let hayVentaEnCurso = false;
        let omitirAvisoSalidaPOS = false;

        function roundCant(n) {
            const p = Math.pow(10, CANT_DECIMALES);
            return Math.round(n * p) / p;
        }

        function parseCant(v) {
            let s = String(v ?? "").trim();
            s = s.replace(/[^0-9.,]/g, "");
            if (s === "") return NaN;

            const m = s.match(/[.,]/);
            if (m) {
                const i = s.indexOf(m[0]);
                const intPart = s.slice(0, i).replace(/[.,]/g, "");
                const decPart = s.slice(i + 1).replace(/[.,]/g, "");
                s = intPart + "." + decPart;
            } else {
                s = s.replace(/[.,]/g, "");
            }

            const n = parseFloat(s);
            return isFinite(n) ? n : NaN;
        }

        function fmtCant(n) {
            n = roundCant(n);
            return n.toFixed(CANT_DECIMALES).replace(".", ",");
        }

        // Calcula el subtotal del producto actualmente seleccionado antes de
        // agregarlo al carrito.
        function calculateSubtotal() {
            // Resalta #inputCantidad con un color mas oscuro mientras tiene contenido
            // cargado (mismo criterio que prodNombre/prodPrecio via .pos-campo-cargado).
            // Se resuelve aca porque calculateSubtotal ya es el punto de paso comun
            // tanto del tipeo real (input nativo) como de los sets programaticos
            // (EAN, "cantidadXcodigo"), que no siempre disparan el evento 'input'.
            const rawCantidad = ($("#inputCantidad").val() || "").toString().trim();
            $("#inputCantidad").toggleClass("pos-campo-cargado", rawCantidad.length > 0);

            const precioActual = options.getPrecioActual();
            let cant = parseCant($("#inputCantidad").val());

            if (isNaN(cant) || cant <= 0 || precioActual <= 0) {
                $("#prodSubtotal").text("$ 0,00");
                $("#btnAgregarProducto").prop("disabled", true);
                // El total en vivo incluye este subtotal (ver getSubtotalPendiente): se refresca en cada salida.
                recalculateTotal();
                return;
            }

            const subtotal = cant * precioActual;
            $("#prodSubtotal").text(
                "$ " + subtotal.toLocaleString("es-AR", {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2
                })
            );
            $("#btnAgregarProducto").prop("disabled", false);
            recalculateTotal();
        }

        // Subtotal del producto que esta en pantalla y todavia NO se agrego al carrito (precio x cantidad,
        // el mismo importe que muestra #prodSubtotal). 0 si no hay producto reconocido o cantidad/precio
        // validos. Se suma al total SOLO para mostrarlo en vivo: el cobro y lo que se guarda salen de
        // POSState.getTotal() (solo lo agregado) y Finalizar queda bloqueado mientras haya un pendiente.
        function getSubtotalPendiente() {
            if (!options.getProductoSeleccionado()) return 0;
            const cant = parseCant($("#inputCantidad").val());
            const precio = options.getPrecioActual();
            if (isNaN(cant) || cant <= 0 || !(precio > 0)) return 0;
            const subtotal = cant * precio;
            return Number.isFinite(subtotal) ? subtotal : 0;
        }

        // Total que se ve en pantalla: lo agregado al carrito + el producto en edicion sin agregar.
        function getTotalEnPantalla() {
            return POSState.getTotal() + getSubtotalPendiente();
        }

        // Recalcula el total mostrado: carrito (POSState es la fuente unica de verdad) + subtotal pendiente.
        function recalculateTotal() {
            const pendiente = getSubtotalPendiente();
            const total = POSState.getTotal() + pendiente;
            // Aviso discreto: ese total incluye algo que todavia no esta en la venta. Solo cambia la opacidad (el
            // elemento siempre ocupa su lugar junto a "Total"), asi la altura de la zona del total no se mueve.
            $("#posTotalPendienteAviso").toggleClass("pos-total-pendiente--on", pendiente > 0);
            $("#lblSubtotal").text(
                "$ " + total.toLocaleString("es-AR", {
                    minimumFractionDigits: 2,
                    maximumFractionDigits: 2
                })
            );
            // "Total c/saldo" del POS de Ventas (2026-10-19): la pagina lo define; el POS de Expendio no.
            if (typeof window.actualizarTotalConSaldo === "function") {
                window.actualizarTotalConSaldo(total);
            }
            updateCartSummary();
        }

        function updateCartSummary() {
            const lineas = POSState.getLineas();
            const cargadas = lineas.filter(function (linea) { return !!linea; }).length;
            const activas = lineas.filter(function (linea) { return linea && !linea.anulado; }).length;
            const anuladas = lineas.filter(function (linea) { return linea && linea.anulado; }).length;
            const $resumenItems = $("#posVentaItemsResumen");
            const $resumen = $("#posVentaResumen");
            const $cancelar = $("#btnCancelarItem");

            if ($resumenItems.length) {
                $resumenItems.text(!activas && !anuladas ? "" : (activas + (activas === 1 ? " ítem activo" : " ítems activos") +
                    (!eliminarFisicoLineasPendientes && anuladas ? " | " + anuladas + (anuladas === 1 ? " anulado" : " anulados") : "")));
            }

            if ($resumen.length) {
                // Suma de cantidades del carrito, separando lo que se vende
                // por peso (kgs) de lo que se vende por unidad, para que el
                // cajero vea de un vistazo cuanto va a pesar/entregar sin
                // tener que abrir cada linea.
                let sumaKg = 0;
                let sumaUnidades = 0;
                lineas.forEach(function (linea) {
                    if (!linea || linea.anulado) return;
                    const cant = parseCant(linea.cant);
                    if (!isFinite(cant)) return;
                    if (linea.pesable) {
                        sumaKg += cant;
                    } else {
                        sumaUnidades += cant;
                    }
                });

                const partes = [];
                if (sumaKg > 0) partes.push(fmtCant(sumaKg) + " kgs");
                if (sumaUnidades > 0) {
                    const unidadesRedondeadas = Math.round(sumaUnidades);
                    partes.push(unidadesRedondeadas + (unidadesRedondeadas === 1 ? " unidad" : " unidades"));
                }

                $resumen.text(partes.length ? partes.join(" | ") : "Sin productos");
            }

            if ($cancelar.length) {
                $cancelar
                    .prop("disabled", cargadas === 0)
                    .toggleClass("btn-outline-danger", cargadas > 0)
                    .toggleClass("btn-outline-secondary", cargadas === 0);
            }
            syncUIBonificacionTodos();
        }

        function requiereFormaPagoAntesDeAgregar() {
            if (soloFormaPago) return false;
            if (window.esEdicionVenta === true) return false;
            // El cajero ya cerro el modal inicial con Escape: trabaja a precio de lista y la forma
            // de pago se elige al cobrar (forma-pago.js recalcula el carrito ahi).
            if (window.POSPrecioListaAceptado?.() === true) return false;
            return POSState.getRequierePreseleccionFormaPago && POSState.getRequierePreseleccionFormaPago();
        }

        function asegurarFormaPagoAntesDeAgregar() {
            if (!requiereFormaPagoAntesDeAgregar()) return true;

            const formaPago = POSState.getFormaPagoPreseleccionada ? POSState.getFormaPagoPreseleccionada() : null;
            if (formaPago && formaPago.tipo) return true;

            if (typeof window.abrirModalFormaPagoPreseleccion === 'function') {
                window.abrirModalFormaPagoPreseleccion();
            }

            return false;
        }

        // Compatibilidad con scripts viejos como forma-pago.js
        window.obtenerTotalVenta = function obtenerTotalVenta() {
            return POSState.getTotal();
        };

        function addProduct() {
            // Mismo motivo que el guard de handleEnter() en pos-product.js: con un modal abierto
            // (ej. Compras) el backdrop bloquea el mouse pero no el teclado, y esta funcion es
            // alcanzable tanto por Enter fisico como por el teclado virtual en pantalla.
            if ($(".modal.show").length) return;
            if (soloFormaPago) return;
            if (!asegurarFormaPagoAntesDeAgregar()) return;
            const productoSeleccionado = options.getProductoSeleccionado();

            if (!productoSeleccionado) {
                options.focusCodigo();
                return;
            }

            let cantidad = parseCant($("#inputCantidad").val());
            if (isNaN(cantidad) || cantidad < CANT_MINIMA) {
                showMessage("warning", "Cantidad inválida", "La cantidad mínima es 0,010 kg.");
                return;
            }

            if (typeof options.beforeAddProduct === 'function') {
                const validation = options.beforeAddProduct(productoSeleccionado, cantidad);
                if (validation && validation.ok === false) {
                    // inline: el aviso ya quedo junto a Cantidad (ej. peso inestable); sin modal, el cursor
                    // queda en Cantidad para que el cajero reintente con Enter cuando estabilice.
                    if (validation.inline === true) {
                        $("#inputCantidad").trigger("focus");
                        return;
                    }
                    showMessage("warning", "No se puede agregar", validation.message || "La línea no cumple las validaciones requeridas.");
                    return;
                }
            }

            const formaPagoPreseleccionada = POSState.getFormaPagoPreseleccionada ? POSState.getFormaPagoPreseleccionada() : null;
            const precioBase = Number(productoSeleccionado.precioOriginal || productoSeleccionado.precioKg || 0);
            const precioLinea = typeof options.getPrecioParaAgregar === 'function'
                ? options.getPrecioParaAgregar(productoSeleccionado)
                : (formaPagoPreseleccionada && window.POSFormaPagoPrecios
                    ? window.POSFormaPagoPrecios.calcularPrecioFormaPago(precioBase, formaPagoPreseleccionada.tipo)
                    : productoSeleccionado.precioKg);
            const precioSeguro = Number.isFinite(precioLinea) ? precioLinea : productoSeleccionado.precioKg;
            const subtotal = cantidad * precioSeguro;
            if (!Number.isFinite(subtotal) || subtotal <= 0) {
                showMessage("warning", "No se puede agregar", "El producto no tiene precio cargado o el precio es 0.");
                options.focusCodigo();
                return;
            }

            const linea = {
                index: POSState.nextIndex(),
                idCorte: productoSeleccionado.id || productoSeleccionado.idCorte || 0,
                producto: productoSeleccionado.nombre,
                descripcion: productoSeleccionado.nombre,
                codigo: productoSeleccionado.codigo,
                cant: cantidad.toFixed(3),
                precio: `$ ${precioSeguro.toFixed(2)}`,
                precioOriginal: `$ ${precioBase.toFixed(2)}`,
                subtotal: `$ ${(subtotal).toFixed(2)}`,
                bonificacion: 0,
                anulado: false,
                indexAnulado: -1,
                // Peso leido de la balanza (no tipeado): lo decide pos-balanza.js con la lectura vigente (2026-12-07, ver
                // docs/DECISIONS.md "Taras de balanza"). Sin esa opcion queda el comportamiento anterior.
                balanza: typeof options.esCantidadDeBalanza === 'function'
                    ? options.esCantidadDeBalanza(productoSeleccionado, cantidad) === true
                    : !!productoSeleccionado.balanza,
                pesable: !!productoSeleccionado.pesable,
                esHistorica: false,
                formaPagoAplicada: formaPagoPreseleccionada ? formaPagoPreseleccionada.tipo : ''
            };

            // Historial de pesadas (2026-12-26): la linea se queda con el codigo de la pesada, para saber cuales se vendieron.
            if (linea.balanza && window.CarnisysBalanza && window.CarnisysBalanza.tomarPesada) {
                linea.idPesada = window.CarnisysBalanza.tomarPesada();
            }

            POSState.addLinea(linea);
            // Taras de balanza (2026-12-09): la linea pesada en balanza consume la tara del detector y guarda con que tara se
            // peso (viaja a lineaventa.tarakg / lineaexpendio.tarakg). taraAdvertida = se registro igual pese a una advertencia
            // (icono ambar). Va despues de addLinea para que el clientId de la venta ya contemple esta linea.
            if (typeof options.registrarLineaBalanza === 'function') {
                const marcaTara = options.registrarLineaBalanza(linea);
                if (marcaTara && marcaTara.taraKg > 0) {
                    linea.taraKg = marcaTara.taraKg;
                    linea.taraAdvertida = marcaTara.advertida === true;
                }
            }
            // Vigilancia de "producto sin agregar": agregar es el camino normal, cancela el pendiente.
            if (typeof options.onLineaAgregada === 'function') options.onLineaAgregada(linea);
            renderTable(POSState.getLineas());
            recalculateTotal();
            options.beep();
            navigator.vibrate?.(80);

            requestAnimationFrame(function () {
                scrollTableToEnd();
                setTimeout(options.scrollPantallaMobile, 50);
            });

            $("#inputCodigo").val("").focus();
            $("#inputCantidad").val("");
            $("#prodSubtotal").text("$ 0,00");

            updateSaleState();
            options.setProductoSeleccionado(null);
            options.showWaiting();
            // El recalculateTotal de arriba corrio con el producto todavia en pantalla (contaba su subtotal
            // como pendiente Y como linea agregada): se repite ya limpio para que no quede duplicado.
            recalculateTotal();
        }

        // Pinta el contenido visual del carrito.
        function renderTable(lineas) {
            const $tbody = $("#tablaItems");
            $tbody.empty();

            if (!lineas || lineas.length === 0) {
                $tbody.append(`
                    <tr id="filaVacia">
                        <td class="text-muted text-center py-3">
                            No hay productos agregados
                        </td>
                    </tr>
                `);
                updateCartSummary();
                return;
            }

            lineas.forEach(function (l, posicion) {
                const claseAnulada = l.anulado ? "fila-anulada" : "";
                const bonificacion = l.bonificacion == 0
                    ? ""
                    : (l.bonificacion > 0
                        ? " | Bonif:" + l.bonificacion + "%"
                        : " | Recargo:" + (l.bonificacion * -1) + "%");
                const detalleExpendio = (parseInt(l.idExpendio, 10) || 0) > 0
                    ? `<div class="text-muted small">&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;Exp.Nro: ${l.idExpendio}</div>`
                    : "";

                // Etiqueta "Cambio precio" (2026-09-06, pedido explicito del usuario -- ver
                // docs/DECISIONS.md): el precio con el que se creo la linea en Puntos de Expendio
                // quedo congelado en ese momento (esa pantalla no toma forma de pago, ver
                // docs/DECISIONS.md); si el precio de lista del producto cambio desde entonces
                // (VentasController.ObtenerExpendioPOS ya hace la comparacion contra el precio
                // actual real via join), se avisa aca para que el cajero lo note antes de cobrar.
                const cambioPrecioBadge = l.cambioPrecio
                    ? ` <span class="badge badge-warning" title="El precio de lista actual es ${fmtMoneda(Number(l.precioListaActual || 0))}, distinto al precio con que se cargó este ítem del expendio.">Cambio precio</span>`
                    : "";

                // El numero visible es la posicion actual en la lista (1-based), no
                // l.index (que es un contador que nunca se reutiliza). Asi, al eliminar
                // un item del medio, los siguientes se renumeran sin saltos. l.index se
                // sigue usando como data-id: es la clave estable para lookups/clicks
                // (findLineaByIndex, scrollLineVisible), no puede cambiar entre renders.
                // Cantidad e importes se muestran en formato argentino ("2,000 x $ 9.900,00", pedido 2026-10-27);
                // los valores guardados en la linea no cambian (ver fmtMoneda).
                const cantNum = parseCant(l.cant);
                const cantTexto = isFinite(cantNum) ? fmtCant(cantNum) : String(l.cant ?? "");
                // Etiqueta con el codigo, pegada al nombre (pedido 2026-11-12). Solo se dibuja si la linea trae codigo:
                // antes se imprimia "(cod: undefined)" cuando faltaba.
                const codigoLinea = (l.codigo === undefined || l.codigo === null) ? "" : String(l.codigo).trim();
                const etiquetaCodigo = codigoLinea ? `<span class="pos-linea-cod">cód ${codigoLinea}</span>` : "";
                // Origen del peso (2026-12-07, docs/DECISIONS.md "Taras de balanza"): solo en productos pesables. Verde = leido de
                // la balanza, gris = a mano; ambar = registrado igual pese a una advertencia de tara. Con tara se agrega el valor.
                const taraLinea = Number(l.taraKg) > 0 ? ` <span class="pos-linea-tara">tara ${fmtCant(Number(l.taraKg))}</span>` : "";
                const iconoPeso = l.pesable
                    ? (l.taraAdvertida
                        ? `<i class="fas fa-balance-scale pos-linea-peso pos-linea-peso-tara" role="img" aria-label="Registrado con advertencia de tara" title="Registrado igual pese a la advertencia de tara"></i> `
                        : (l.balanza
                            ? `<i class="fas fa-balance-scale pos-linea-peso pos-linea-peso-on" role="img" aria-label="Peso de balanza" title="Peso leído de la balanza"></i> `
                            : `<i class="fas fa-balance-scale pos-linea-peso pos-linea-peso-off" role="img" aria-label="Peso a mano" title="Peso cargado a mano"></i> `))
                    : "";
                $tbody.append(`
                    <tr data-id="${l.index}" class="fila-item ${claseAnulada}">
                        <td>
                            <div class="fw-bold pos-linea-nombre">
                                <span class="pos-linea-num">#${posicion + 1}</span><strong class="pos-linea-prod">${l.producto}</strong>${etiquetaCodigo}
                            </div>
                            ${detalleExpendio}
                            <div class="d-flex justify-content-between item-detalle">
                                <span>&nbsp;&nbsp;&nbsp;&nbsp;&nbsp;${iconoPeso}${cantTexto}${taraLinea} x ${fmtMoneda(l.precio)} ${bonificacion}${cambioPrecioBadge}</span>
                                <span class="fw-bold">${fmtMoneda(l.subtotal)}</span>
                            </div>
                        </td>
                    </tr>
                `);
            });

            $tbody.find("tr.fila-item").removeClass("fila-ultimo");
            $tbody.find("tr.fila-item:last").addClass("fila-ultimo");
            updateCartSummary();
        }

        function scrollTableToEnd() {
            const isDesktop = window.matchMedia("(min-width: 992px)").matches;
            const zonaTabla = document.querySelector(".carrito-col .zona-tabla");
            const tbody = document.getElementById("tablaItems");
            if (!tbody) return;

            const ultimaFila = tbody.querySelector("tr.fila-item:last-child");
            if (!ultimaFila) return;

            tbody.querySelectorAll("tr.fila-item").forEach(function (tr) {
                tr.classList.remove("fila-ultimo", "pos-last-added");
            });
            ultimaFila.classList.add("fila-ultimo", "pos-last-added");

            ultimaFila.tabIndex = -1;
            try { ultimaFila.focus({ preventScroll: true }); } catch { try { ultimaFila.focus(); } catch { } }

            const reduceMotion = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
            const behavior = reduceMotion ? "auto" : "smooth";

            if (isDesktop && zonaTabla) {
                zonaTabla.scrollTo({ top: zonaTabla.scrollHeight, behavior: behavior });
            } else {
                ultimaFila.scrollIntoView({ behavior: behavior, block: "start" });
            }

            setTimeout(function () {
                ultimaFila.classList.remove("pos-last-added");
            }, 900);

            options.focusCodigo();
        }

        function scrollLineVisible(idLinea) {
            const fila = document.querySelector(`#tablaItems tr.fila-item[data-id="${idLinea}"]`);
            if (!fila) return;

            const isDesktop = window.matchMedia("(min-width: 992px)").matches;
            const zonaTabla = document.querySelector(".carrito-col .zona-tabla");

            fila.tabIndex = -1;
            try { fila.focus({ preventScroll: true }); } catch { }

            if (isDesktop && zonaTabla) fila.scrollIntoView({ block: "nearest" });
            else fila.scrollIntoView({ behavior: "smooth", block: "start" });
        }

        function updateSaleState() {
            const lineas = POSState.getLineas();
            hayVentaEnCurso = lineas.some(function (linea) {
                return !!linea;
            });

            // Ventas en curso (ver docs/DECISIONS.md "Ventas en curso"): cada cambio del carrito se resguarda
            // en el navegador y, con debounce, en el servidor. No-op si POSDraft todavia no existe (se
            // define en POS.cshtml) o si la funcion esta apagada.
            window.POSDraft?.autosave?.();
        }

        window.desactivarAvisoSalidaPOS = function () {
            omitirAvisoSalidaPOS = true;
            hayVentaEnCurso = false;
        };

        window.activarAvisoSalidaPOS = function () {
            omitirAvisoSalidaPOS = false;
            updateSaleState();
        };

        window.addEventListener("beforeunload", function (e) {
            if (deshabilitarAvisoSalida) return;

            updateSaleState();

            // Ademas de la venta en curso, si hay algun modal del POS abierto
            // (Mis Ventas, Cta Cte, calculadora, factura, etc.) tambien se
            // avisa: recargar/cerrar la pestaña ahi puede perder lo que el
            // usuario esta viendo o cargando en ese modal.
            // La compra minimizada ("Compra en curso", #modalCompraPOS oculto) tampoco se pierde en silencio.
            // Igual las cargas minimizadas (Stock, Movimientos, Elaborados dentro del POS, 2026-11-18).
            // Con "Salir igual" ya confirmado en el aviso de #btnSalirPOS (pos-trabajos.js) no se vuelve a preguntar por esto.
            const hayModalAbierto = window.POSSalidaConfirmada !== true && (document.querySelector(".modal.show") !== null
                || (window.POSCompras?.hayCompraEnCurso?.() === true)
                || (window.POSTrabajos?.hayEnCurso?.() === true));

            if (omitirAvisoSalidaPOS || window.POSFinalizandoVenta || (!hayVentaEnCurso && !window.POSCancelacionEnCurso && !hayModalAbierto)) return;

            window.POSDraft?.save?.();
            e.preventDefault();
            e.returnValue = (hayVentaEnCurso || window.POSCancelacionEnCurso)
                ? 'Debe presionar "Cancelar Venta".'
                : 'Hay una ventana abierta en el POS.';
        });

        function precioLineaAplicadoNum() {
            let p = fnum(window.lineaSeleccionada?.precio);
            if (p > 0) return p;

            p = fnum(window.lineaSeleccionada?.precioOriginal ?? 0);
            if (p > 0) return p;

            return fnum($("#modalPrecio").val());
        }

        function previewSubtotalDesdeCantidad() {
            if (!window.lineaSeleccionada) return;

            const raw = String($("#modalCantidad").val() ?? "").trim();
            if (raw === "") {
                $("#modalSubtotal").val("");
                return;
            }

            const cant = parseCant(raw);
            if (!isFinite(cant) || cant < 0) {
                $("#modalSubtotal").val("");
                return;
            }

            if ($("#bloqueBonificar").is(":visible")) {
                if ($("#chkPorcentaje").is(":checked")) syncDesdePorcentaje();
                else syncDesdePrecio();
                return;
            }

            const subtotal = precioLineaAplicadoNum() * cant;
            $("#modalSubtotal").val(subtotal.toFixed(2));
        }

        function setModoBonificacion(porcentajeMode) {
            $("#chkPorcentaje").prop("checked", porcentajeMode);
            $("#txtPorcentaje").prop("readonly", !porcentajeMode);
            $("#txtPrecioKg").prop("readonly", porcentajeMode);

            if (porcentajeMode) {
                $("#lblTipoPorcentaje").text("% bonificación (- para recargo)");
                requestAnimationFrame(function () { $("#txtPorcentaje").focus().select(); });
                syncDesdePorcentaje();
            } else {
                $("#lblTipoPorcentaje").text("% bonificación");
                requestAnimationFrame(function () { $("#txtPrecioKg").focus().select(); });
                syncDesdePrecio();
            }
            syncUIBonificacionTodos();
        }

        function syncUIBonificacionTodos() {
            const porcentajeMode = $("#chkPorcentaje").is(":checked");
            const aplicarTodos = porcentajeMode && $("#chkBonificarTodos").is(":checked");

            $("#bloqueAplicarBonificacionTodos").toggleClass("d-none", !porcentajeMode);
            $("#msgRecargoBonificacion").toggleClass("d-none", !porcentajeMode);
            $("#chkBonificarTodos").prop("disabled", !porcentajeMode);

            if (!porcentajeMode) {
                $("#chkBonificarTodos").prop("checked", false);
            }

            $("#msgBonificarTodos").toggleClass("d-none", !aplicarTodos);
            $("#modalProducto").toggleClass("d-none", aplicarTodos);
            $("#bloqueDatosLineaBonificacion").toggleClass("d-none", aplicarTodos);
            $("#bloquePrecioBonificado").toggleClass("d-none", aplicarTodos);

            actualizarHintAtajosLinea();
        }

        // Guia de atajos al pie del modal "Linea de venta" (2026-09-06, pedido explicito del
        // usuario -- ver docs/DECISIONS.md): va cambiando el texto a medida que el usuario
        // avanza por la cascada de "/" (ver el atajo global B//C/E y los bindings de
        // #txtPrecioKg/#txtPorcentaje mas abajo), para que cada paso sea obvio sin tener que
        // adivinar. Se llama desde syncUIBonificacionTodos(), que ya corre en todos los puntos
        // donde el estado de la bonificacion cambia (abrir el bloque, tildar "por porcentaje",
        // tildar "aplicar a todos", y al cargar la linea en loadLineModal).
        function actualizarHintAtajosLinea() {
            const $hint = $("#posLineaAtajosHint");
            if (!$hint.length) return;

            if ($("#bloqueBonificar").is(":hidden")) {
                $hint.html('Atajos: <strong>B</strong> ó <strong>/</strong> bonificar &middot; <strong>C</strong> cantidad &middot; <strong>E</strong> eliminar');
                return;
            }

            if (!$("#chkPorcentaje").is(":checked")) {
                $hint.html('<i class="fas fa-arrow-down mr-1"></i>Presioná <strong>/</strong> para bonificar por porcentaje');
                return;
            }

            if (!$("#chkBonificarTodos").is(":checked")) {
                $hint.html('<i class="fas fa-arrow-down mr-1"></i>Presioná <strong>/</strong> para aplicar a todos los ítems del carrito');
                return;
            }

            $hint.html('<i class="fas fa-check mr-1"></i>Presioná <strong>Enter</strong> para aplicar la bonificación');
        }

        function aplicarBonificacionALinea(linea, cantidad, precioNuevo, porcentaje) {
            if (!linea) return false;

            const cant = roundCant(parseCant(cantidad));
            const precio = fnum(precioNuevo);
            const pct = fnum(porcentaje);

            if (!isFinite(cant) || cant < CANT_MINIMA) return false;
            if (!precio || precio <= 0) return false;

            linea.cant = cant;
            linea.precio = `$ ${precio.toFixed(2)}`;
            linea.subtotal = `$ ${(precio * cant).toFixed(2)}`;
            linea.bonificacion = pct;
            return true;
        }

        function aplicarBonificacionPorcentajeALinea(linea, porcentaje) {
            if (!linea) return false;

            const precioLista = fnum(linea.precioOriginal ?? linea.precio);
            const cant = parseCant(linea.cant);
            const pct = fnum(porcentaje);

            if (!precioLista || !isFinite(cant) || cant < CANT_MINIMA) return false;

            const precioNuevo = precioLista * (1 - (pct / 100.0));
            return aplicarBonificacionALinea(linea, cant, precioNuevo, pct);
        }

        function aplicarBonificacionPorcentajeATodoElCarrito(porcentaje) {
            const lineas = (POSState.getLineas() || []).filter(function (linea) {
                return linea && !linea.anulado;
            });

            if (!lineas.length) {
                showMessage("warning", "Bonificación", "No hay productos en el carrito.");
                return false;
            }

            let aplicadas = 0;
            lineas.forEach(function (linea) {
                if (aplicarBonificacionPorcentajeALinea(linea, porcentaje)) {
                    aplicadas++;
                }
            });

            if (!aplicadas) {
                showMessage("warning", "Bonificación", "No se pudo aplicar la bonificación a los productos del carrito.");
                return false;
            }

            return true;
        }

        function syncDesdePrecio() {
            if (!window.lineaSeleccionada) return;

            const precioLista = fnum($("#modalPrecio").data("precio"));
            const precioNuevo = fnum($("#txtPrecioKg").val());
            const cant = parseCant($("#modalCantidad").val());

            if (!precioLista || !precioNuevo || !isFinite(cant) || cant <= 0) {
                $("#txtPorcentaje").val("");
                $("#modalSubtotal").val("");
                return;
            }

            let pct = (1 - (precioNuevo / precioLista)) * 100.0;
            pct = Math.round(pct * 100) / 100.0;

            $("#txtPorcentaje").val(pct);

            if (pct > 0) $("#lblTipoPorcentaje").text("% bonificación");
            else if (pct < 0) $("#lblTipoPorcentaje").text("% recargo");
            else $("#lblTipoPorcentaje").text("%");

            $("#modalSubtotal").val((precioNuevo * cant).toFixed(2));
        }

        function syncDesdePorcentaje() {
            if (!window.lineaSeleccionada) return;

            const precioLista = fnum($("#modalPrecio").data("precio"));
            const pct = fnum($("#txtPorcentaje").val());
            const cant = parseCant($("#modalCantidad").val());

            if (!precioLista || !isFinite(cant) || cant <= 0) {
                $("#txtPrecioKg").val("");
                $("#modalSubtotal").val("");
                return;
            }

            const precioNuevo = precioLista * (1 - (pct / 100.0));
            const subtotal = precioNuevo * cant;

            $("#txtPrecioKg").val(precioNuevo.toFixed(2));
            $("#modalSubtotal").val(subtotal.toFixed(2));

            if (pct > 0) $("#lblTipoPorcentaje").text("% bonificación");
            else if (pct < 0) $("#lblTipoPorcentaje").text("% recargo");
            else $("#lblTipoPorcentaje").text("%");
        }

        function loadLineModal(linea) {
            if (soloFormaPago) return;
            // Mismo numero visible que la fila del carrito (posicion actual en la
            // lista), no linea.index -- ver el comentario en renderTable().
            const posicionLinea = POSState.getLineas().findIndex(function (l) { return l && l.index === linea.index; });
            const numeroVisible = posicionLinea >= 0 ? posicionLinea + 1 : linea.index;
            $("#modalProducto").val(`#${numeroVisible} ${linea.producto}`);

            const cantNum = parseCant(linea.cant);
            $("#modalCantidad").val(isFinite(cantNum) ? fmtCant(cantNum) : String(linea.cant ?? ""));

            const precioListaNum = fnum(linea.precioOriginal ?? linea.precio);
            $("#modalPrecio").val(String(linea.precioOriginal ?? linea.precio).replace("$", "").trim());
            $("#modalPrecio").data("precio", precioListaNum);

            $("#modalSubtotal").val(String(linea.subtotal).replace("$", "").trim());

            const bonif = fnum(linea.bonificacion);
            let texto = "Total";
            if (bonif !== 0) texto += bonif > 0 ? ` | Desc:${bonif}%` : ` | Recargo:${Math.abs(bonif)}%`;
            $("#lblTotalModalLineaVenta").text(texto);

            // Aviso de inconsistencia precio-de-lista vs precio-bonificado guardado (2026-09-07,
            // pedido explicito del usuario -- ver docs/DECISIONS.md): si el precio de lista
            // cambio despues de cargar esta linea (ej. al editar una venta ya guardada), el %
            // guardado aplicado sobre el precio de lista de HOY ya no reproduce el precio unitario
            // que quedo en el carrito -- se avisa, sin bloquear nada (el usuario decide si tocarla).
            const precioActualNum = fnum(linea.precio);
            const $alertaInconsistencia = $("#alertaPrecioListaInconsistente");
            if (bonif !== 0 && precioListaNum > 0) {
                const precioEsperado = precioListaNum * (1 - (bonif / 100));
                const difiere = Math.abs(precioEsperado - precioActualNum) > 0.5;
                if (difiere) {
                    $("#precioListaVigenteTexto").text(fmtMoneda(precioListaNum));
                    $alertaInconsistencia.removeClass("d-none");
                } else {
                    $alertaInconsistencia.addClass("d-none");
                }
            } else {
                $alertaInconsistencia.addClass("d-none");
            }

            $("#txtPrecioKg").val(String(linea.precio ?? "").replace("$", "").trim());
            $("#txtPorcentaje").val(linea.bonificacion ?? 0);

            $("#chkPorcentaje").prop("checked", false);
            $("#chkBonificarTodos").prop("checked", false);
            $("#chkBonificarTodos").prop("disabled", true);
            $("#txtPorcentaje").prop("readonly", true);
            $("#txtPrecioKg").prop("readonly", false);

            $("#bloqueCantidad").hide();
            $("#modalCantidad").prop("readonly", true);
            $("#btnCantMenos").addClass("d-none");
            $("#btnCantMas").addClass("d-none");

            if (bonif !== 0) {
                $("#bloqueBonificar").show();
                $("#btnMostrarCantidad").removeClass("d-none");
                $("#btnEliminarItem").removeClass("d-none");
                $("#btnMostrarBonificar").addClass("d-none");
                setModoBonificacion(true);
            } else {
                $("#bloqueBonificar").hide();
                setModoBonificacion(false);
            }

            syncUIBonificacionTodos();

            $("#modalLineaVenta").modal("show");
        }

        function setupLineModal() {
            if (window.__posLineaVentaModalInit) return;
            window.__posLineaVentaModalInit = true;

            if (typeof window.lineaSeleccionada === "undefined") window.lineaSeleccionada = null;

            $(document).on("click", "#tablaItems tr.fila-item", function () {
                if (soloFormaPago) return;
                $("#btnEliminarItem").removeClass("d-none");
                $("#btnMostrarBonificar").removeClass("d-none");
                $("#btnMostrarCantidad").removeClass("d-none");

                const index = parseInt($(this).data("id"), 10);
                window.lineaSeleccionada = POSState.findLineaByIndex(index);
                if (!window.lineaSeleccionada) return;
                if (window.lineaSeleccionada.anulado) {
                    if (window.Swal) {
                        // El boton "OK" ya queda enfocado por default de
                        // SweetAlert2 (Enter lo dispara). Al cerrarse, el
                        // foco se devuelve a codigo para seguir vendiendo
                        // sin pasos extra.
                        Swal.fire({
                            icon: "info",
                            title: "Línea anulada",
                            text: "Esta línea ya fue anulada y no se puede modificar."
                        }).then(function () {
                            options.focusCodigo();
                        });
                    }
                    window.lineaSeleccionada = null;
                    return;
                }

                loadLineModal(window.lineaSeleccionada);
            });

            window.cargarModalLineaVenta = loadLineModal;

            $("#btnMostrarBonificar").off("click").on("click", function () {
                if (soloFormaPago) return;
                if (!window.lineaSeleccionada) return;
                if (!puedeBonificar) {
                    sinPermisoBonificar("#btnMostrarBonificar");
                    return;
                }
                $("#bloqueBonificar").slideDown(120);
                $("#btnMostrarBonificar").addClass("d-none");
                $("#btnMostrarCantidad").removeClass("d-none");
                $("#btnEliminarItem").removeClass("d-none");
                setModoBonificacion(false);
            });

            $("#chkPorcentaje").off("change").on("change", function () {
                setModoBonificacion($(this).is(":checked"));
            });

            $("#chkBonificarTodos").off("change").on("change", function () {
                if ($(this).is(":checked")) {
                    $("#chkPorcentaje").prop("checked", true);
                    $("#txtPorcentaje").prop("readonly", false);
                    $("#txtPrecioKg").prop("readonly", true);
                }

                syncUIBonificacionTodos();
                if ($(this).is(":checked")) {
                    requestAnimationFrame(function () { $("#txtPorcentaje").focus().select(); });
                }
            });

            $("#txtPrecioKg").off("input").on("input", function () {
                if ($("#chkPorcentaje").is(":checked")) return;
                syncDesdePrecio();
            });

            $("#txtPorcentaje").off("input").on("input", function () {
                if (!$("#chkPorcentaje").is(":checked")) return;
                syncDesdePorcentaje();
            });

            // Enter sobre el precio bonificado o el porcentaje dispara
            // "Aplicar bonificación", igual que si el usuario clickeara el
            // boton a mano.
            $("#txtPrecioKg, #txtPorcentaje")
                .off("keydown.aplicarBonif")
                .on("keydown.aplicarBonif", function (e) {
                    if (e.key !== "Enter") return;
                    e.preventDefault();
                    $("#btnAplicarBonificacion").trigger("click");
                });

            // Atajo "/" en cascada (2026-09-06, pedido explicito del usuario -- ver
            // docs/DECISIONS.md): agiliza la bonificacion sin soltar el teclado. El primer "/"
            // (con el bloque de bonificar cerrado) equivale a "B" -- lo maneja el handler
            // global de abajo, que ya ignora el atajo si el foco esta en un input, y en este
            // paso el foco todavia no esta en #txtPrecioKg. Estos 2 bindings cubren los 2
            // pasos siguientes, que SI ocurren con el foco dentro de un input (por eso el
            // handler global no les sirve): con foco en el precio bonificado, tilda "Bonificar
            // por porcentaje" (el propio setModoBonificacion mueve el foco a %); con foco en el
            // porcentaje, tilda "Aplicar a todos los productos". Cada paso previene el "/"
            // literal (no tiene sentido en un campo numerico de este formulario).
            $("#txtPrecioKg")
                .off("keydown.atajoBarraBonif")
                .on("keydown.atajoBarraBonif", function (e) {
                    if (e.key !== "/") return;
                    e.preventDefault();
                    if ($("#chkPorcentaje").is(":checked")) return;
                    $("#chkPorcentaje").prop("checked", true).trigger("change");
                });

            $("#txtPorcentaje")
                .off("keydown.atajoBarraBonif")
                .on("keydown.atajoBarraBonif", function (e) {
                    if (e.key !== "/") return;
                    e.preventDefault();
                    if ($("#chkBonificarTodos").is(":checked")) return;
                    $("#chkBonificarTodos").prop("checked", true).trigger("change");
                });

            $("#btnAplicarBonificacion").off("click").on("click", function () {
                if (soloFormaPago) return;
                if (!window.lineaSeleccionada) return;
                if (!puedeBonificar) {
                    sinPermisoBonificar("#btnAplicarBonificacion");
                    return;
                }

                if ($("#chkPorcentaje").is(":checked") && $("#chkBonificarTodos").is(":checked")) {
                    const porcentaje = fnum($("#txtPorcentaje").val());
                    if (!aplicarBonificacionPorcentajeATodoElCarrito(porcentaje)) {
                        return;
                    }

                    renderTable(POSState.getLineas());
                    recalculateTotal();
                    updateSaleState();

                    $("#modalLineaVenta").modal("hide");
                    requestAnimationFrame(function () {
                        if (window.lineaSeleccionada) scrollLineVisible(window.lineaSeleccionada.index);
                    });
                    return;
                }

                const precioNuevo = fnum($("#txtPrecioKg").val());
                if (!precioNuevo || precioNuevo <= 0) {
                    showMessage("warning", "Precio inválido", "Ingrese un precio mayor a 0.");
                    return;
                }

                const cant = parseCant($("#modalCantidad").val());
                if (!isFinite(cant)) {
                    showMessage("warning", "Cantidad inválida", "Ingrese una cantidad válida.");
                    return;
                }
                if (cant < CANT_MINIMA) {
                    showMessage("warning", "Cantidad inválida", "La cantidad mínima es 0,010 kg.");
                    return;
                }

                window.lineaSeleccionada.cant = roundCant(cant);
                window.lineaSeleccionada.precio = `$ ${precioNuevo.toFixed(2)}`;
                window.lineaSeleccionada.subtotal = `$ ${(precioNuevo * cant).toFixed(2)}`;
                window.lineaSeleccionada.bonificacion = fnum($("#txtPorcentaje").val());

                renderTable(POSState.getLineas());
                recalculateTotal();

                $("#modalLineaVenta").modal("hide");
                requestAnimationFrame(function () { scrollLineVisible(window.lineaSeleccionada.index); });
            });
            $("#btnEliminarItem").off("click").on("click", function () {
                if (soloFormaPago) return;
                if (!window.lineaSeleccionada) return;
                const linea = window.lineaSeleccionada;

                // "Enter" no confirma solo pese a que SweetAlert2 enfoca el
                // boton "Si" por default: el modal Bootstrap de fondo
                // (#modalLineaVenta) tiene su propio focus-trap que le roba
                // el foco al boton de SweetAlert2 apenas se abre (Bootstrap
                // fuerza el foco de vuelta al modal en cualquier "focusin"
                // fuera de el), asi que el Enter nativo nunca le llega al
                // boton. Por eso "Enter"/"N" se resuelven a mano llamando
                // directo a la API (Swal.clickConfirm/clickCancel) en vez de
                // depender del foco. Se escuchan en fase de captura (3er
                // parametro "true"): SweetAlert2 ya tiene su propio listener
                // de "keydown" en el document (fase de burbuja) que intercepta
                // el Enter y corta la propagacion aunque su propio intento de
                // confirmar falle por el robo de foco -- si este listener
                // fuera tambien de burbuja, nunca llegaria a ejecutarse.
                function onKeydownConfirmarConEnter(e) {
                    if (e.key !== "Enter") return;
                    e.preventDefault();
                    Swal.clickConfirm();
                }
                function onKeydownCancelarConN(e) {
                    if (e.key.toLowerCase() !== "n") return;
                    e.preventDefault();
                    Swal.clickCancel();
                }

                Swal.fire({
                    icon: "warning",
                    title: "¿Eliminar el producto?",
                    showCancelButton: true,
                    confirmButtonText: "Sí",
                    cancelButtonText: "No",
                    didOpen: function () {
                        document.addEventListener("keydown", onKeydownConfirmarConEnter, true);
                        document.addEventListener("keydown", onKeydownCancelarConN, true);
                    },
                    willClose: function () {
                        document.removeEventListener("keydown", onKeydownConfirmarConEnter, true);
                        document.removeEventListener("keydown", onKeydownCancelarConN, true);
                    }
                }).then(function (result) {
                    if (!result.isConfirmed) return;

                    if (eliminarFisicoLineasPendientes) {
                        POSState.removeLinea(linea.index);
                    } else {
                        POSState.anularLinea(linea.index);
                    }
                    window.POSExpendiosCurrent?.syncAssignedFromCart?.();
                    renderTable(POSState.getLineas());
                    recalculateTotal();
                    updateSaleState();

                    $("#modalLineaVenta").modal("hide");
                    if (!eliminarFisicoLineasPendientes) {
                        requestAnimationFrame(function () { scrollLineVisible(linea.index); });
                    }

                    $("#inputCodigo").val("").focus();
                });
            });

            $("#btnMostrarCantidad").off("click").on("click", function () {
                if (soloFormaPago) return;
                if (!window.lineaSeleccionada) return;

                $("#bloqueCantidad").slideDown(120);
                $("#btnMostrarCantidad").addClass("d-none");
                $("#btnEliminarItem").removeClass("d-none");

                $("#modalCantidad").prop("readonly", false);
                $("#btnCantMenos").removeClass("d-none");
                $("#btnCantMas").removeClass("d-none");

                requestAnimationFrame(function () { $("#modalCantidad").focus().select(); });
                previewSubtotalDesdeCantidad();
            });

            $("#modalCantidad")
                .off("keydown.cant")
                .on("keydown.cant", function (e) {
                    if ($(this).prop("readonly")) return;

                    const k = e.key;

                    if (k === "Enter") {
                        e.preventDefault();
                        $("#btnAplicarCantidad").trigger("click");
                        return;
                    }

                    const ctrl = e.ctrlKey || e.metaKey;
                    const allow = ["Backspace", "Delete", "ArrowLeft", "ArrowRight", "Home", "End", "Tab"];

                    if (allow.includes(k)) return;
                    if (ctrl && ["a", "c", "v", "x"].includes(k.toLowerCase())) return;
                    if (/^[0-9]$/.test(k)) return;
                    if (k === "," || k === ".") return;

                    e.preventDefault();
                })
                .off("input.cant")
                .on("input.cant", function () {
                    if ($(this).prop("readonly")) return;
                    previewSubtotalDesdeCantidad();
                });

            $("#btnCantMas").off("click").on("click", function () {
                if (soloFormaPago) return;
                const actual = parseCant($("#modalCantidad").val());
                const base = isFinite(actual) ? actual : 0;
                $("#modalCantidad").val(fmtCant(roundCant(base + 1)));
                previewSubtotalDesdeCantidad();
            });

            $("#btnCantMenos").off("click").on("click", function () {
                if (soloFormaPago) return;
                const actual = parseCant($("#modalCantidad").val());
                const base = isFinite(actual) ? actual : 0;
                $("#modalCantidad").val(fmtCant(Math.max(0, roundCant(base - 1))));
                previewSubtotalDesdeCantidad();
            });

            $("#btnAplicarCantidad").off("click").on("click", function () {
                if (soloFormaPago) return;
                if (!window.lineaSeleccionada) return;

                const cant = parseCant($("#modalCantidad").val());
                if (!isFinite(cant)) {
                    showMessage("warning", "Cantidad inválida", "Ingrese un número válido.");
                    return;
                }
                if (cant < CANT_MINIMA) {
                    showMessage("warning", "Cantidad inválida", "La cantidad mínima es 0,010 kg.");
                    return;
                }

                const cantOk = roundCant(cant);
                window.lineaSeleccionada.cant = cantOk;
                window.lineaSeleccionada.subtotal = `$ ${(precioLineaAplicadoNum() * cantOk).toFixed(2)}`;

                $("#modalCantidad").val(fmtCant(cantOk));

                renderTable(POSState.getLineas());
                recalculateTotal();

                $("#modalLineaVenta").modal("hide");
                requestAnimationFrame(function () { scrollLineVisible(window.lineaSeleccionada.index); });
            });

            $("#modalLineaVenta").on("hidden.bs.modal", function () {
                $("#btnEliminarItem").removeClass("d-none");
                $("#btnMostrarBonificar").removeClass("d-none");
                $("#btnMostrarCantidad").removeClass("d-none");

                $("#bloqueBonificar").hide();
                $("#chkPorcentaje").prop("checked", false);
                $("#txtPorcentaje").prop("readonly", true);
                $("#txtPrecioKg").prop("readonly", false);

                $("#bloqueCantidad").hide();
                $("#modalCantidad").prop("readonly", true);
                $("#btnCantMenos").addClass("d-none");
                $("#btnCantMas").addClass("d-none");

                window.lineaSeleccionada = null;

                // Al cerrar el modal de linea el cajero sigue escaneando: el foco vuelve siempre a
                // #inputCodigo, salvo que otro modal (ej. pago) ya se haya abierto encima.
                setTimeout(function () {
                    if ($(".modal.show").length) return;
                    if (window.Swal && Swal.isVisible && Swal.isVisible()) return;
                    var inputCodigo = document.getElementById("inputCodigo");
                    if (!inputCodigo) return;
                    inputCodigo.focus();
                    try { inputCodigo.select(); } catch (e) { /* select no aplica a todos los tipos de input */ }
                }, 50);
            });

            // Atajos B/Bonificar, C/Cantidad, E/Eliminar mientras el modal
            // "Linea de venta" esta abierto. Se ignoran si el usuario esta
            // escribiendo en un input (para no pisar tipeo normal) o si hay
            // un SweetAlert encima (ese tiene sus propios atajos, ver
            // btnEliminarItem y el aviso de linea anulada).
            //
            // "/" es un atajo equivalente a "B" para este primer paso (ver docs/DECISIONS.md,
            // 2026-09-06) -- los pasos 2 y 3 de la cascada (tildar "por porcentaje" y "aplicar a
            // todos") se manejan aparte, en los bindings de #txtPrecioKg/#txtPorcentaje de mas
            // arriba, porque esos SI ocurren con el foco dentro de un input.
            document.addEventListener("keydown", function (e) {
                if (!$("#modalLineaVenta").hasClass("show")) return;
                if (window.Swal && Swal.isVisible && Swal.isVisible()) return;

                const tag = (document.activeElement && document.activeElement.tagName) || "";
                if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return;

                const key = e.key.toLowerCase();

                if ((key === "b" || key === "/") && $("#bloqueBonificar").is(":hidden")) {
                    e.preventDefault();
                    $("#btnMostrarBonificar").trigger("click");
                    return;
                }

                if (key === "c" && $("#bloqueCantidad").is(":hidden")) {
                    e.preventDefault();
                    $("#btnMostrarCantidad").trigger("click");
                    return;
                }

                if (key === "e") {
                    e.preventDefault();
                    $("#btnEliminarItem").trigger("click");
                }
            });
        }

        function bindDomEvents() {
            if (soloFormaPago) return;
            $("#inputCantidad").on("input", calculateSubtotal);

            $("#inputCodigo").on("keydown", function (e) {
                if (e.key === "Enter") {
                    e.preventDefault();
                    clearTimeout(options.getTypingTimer());
                    options.setEnterDesdeTecladoVirtual(false);
                    options.handleEnter();
                }
            });

            $("#inputCantidad").on("keydown", function (e) {
                if (e.key === "Enter") {
                    e.preventDefault();
                    addProduct();
                }
            });

            $("#btnAgregarProducto").on("click", function () {
                addProduct();
            });
        }

        const api = {
            init: function () {
                bindDomEvents();
                setupLineModal();
            },
            calculateSubtotal: calculateSubtotal,
            recalculateTotal: recalculateTotal,
            addProduct: addProduct,
            renderTable: renderTable,
            updateSaleState: updateSaleState,
            updateCartSummary: updateCartSummary
        };

        // Total visible (carrito + producto sin agregar): lo usa "Total c/saldo" del POS de Ventas.
        window.POSTotalEnPantalla = getTotalEnPantalla;
        window.calcularSubtotal = calculateSubtotal;
        window.recalcularTotal = recalculateTotal;
        window.agregarProducto = addProduct;
        window.renderTablaProductos = renderTable;
        window.actualizarEstadoVentaEnCurso = updateSaleState;
        // Bonificacion por % a todos los productos del carrito (2026-09-06, pedido explicito del
        // usuario -- ver docs/DECISIONS.md), reusada tal cual desde forma-pago.js para que el
        // descuento/recargo global del modal de forma de pago se aplique EXACTAMENTE igual que si
        // se hubiese hecho a mano desde el modal "Linea de venta" con "Bonificar por porcentaje" +
        // "Aplicar a todos los productos" -- mismo calculo, una sola implementacion.
        window.aplicarBonificacionPorcentajeATodoElCarrito = aplicarBonificacionPorcentajeATodoElCarrito;

        return api;
    }

    window.POSCart = {
        create: createPOSCart
    };
})(window, window.jQuery);
