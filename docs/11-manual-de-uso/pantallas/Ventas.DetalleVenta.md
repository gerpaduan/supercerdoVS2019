---
pantalla: Ventas.DetalleVenta
titulo: Detalle de venta
rol: usuario
modulo: Ventas
orden: 4
permiso: ver la venta pide que sea propia, o Venta.VerVentas (Ventas), o Caja.CerrarCaja / Caja.CierresDeCaja, o cuentas corrientes si la venta figura en una (solo Postgres; en SQL Server no se controla); a los usuarios de producción les pide elegir el operador de Ventas antes de entrar (no en el modal de Mis ventas); las acciones Modificar venta y Cambiar forma de pago aparecen solo si corresponden (ver abajo).
revisada: 2026-12-28
---
## Para qué sirve
Ver **una venta completa**: a quién, cuándo, con qué forma de pago, cada artículo y el total, y desde ahí **facturar o imprimir**, **modificarla** o **cambiarle la forma de pago**. También se ve dentro de otras pantallas: **Mis ventas** (modal del POS y de Cajas Abiertas) y, debajo de la factura, en el [detalle de la factura](ayuda:pantalla/Ventas.Facturas).

## Cómo se llega
- Desde [Ventas](ayuda:pantalla/Ventas.Index): tocá la venta para **desplegarla** y después **Abrir detalle**. **Volver** (la flecha de arriba) te devuelve al listado con las mismas ventas desplegadas y en el mismo lugar.
- Desde el [Tablero diario](ayuda:pantalla/Home.Index) o la [cuenta corriente](ayuda:pantalla/Finanzas.CtaCtePersona) de una persona (2026-12-27): **Volver** te devuelve a esa pantalla, no al listado de Ventas. En pantallas anchas el botón lo dice (*Volver al tablero*, *Volver a la cuenta corriente*). Si modificás la venta, al salir de la edición volvés al detalle y desde ahí al mismo origen.
- Desde **Mis ventas**: tocá la venta y **Abrir detalle**; se abre en el mismo modal.

## Quién la puede ver (desde el 2026-12-23)
- **Tus ventas**: siempre.
- **Las de otros**: hace falta el permiso **Ventas**, uno de caja (**Cerrar caja** o **Cierres de caja**) o, si la venta figura en una cuenta corriente, el de cuentas corrientes (del menú o del POS), dentro de los días que permita.
- Sin ninguno, aunque se escriba la dirección con el número de la venta, aparece «No tenés permiso para ver esta venta». Lo mismo vale para su ticket, PDF, email, WhatsApp y factura.

## Qué muestra
- **Encabezado**: flecha de volver, **Venta #número** y la fecha y hora.
- **Cliente**, **Comprobante** y **Forma de pago** (si se cobró combinando efectivo con otro medio aparece, por ejemplo, «Debito | Efectivo»).
- **Desglose de la forma de pago** (desde el 2026-11-14): debajo de esos datos hay un bloque **Forma de pago** con el medio y su importe. Si la venta fue **mixta** lleva la etiqueta **Pago mixto**, una barra proporcional y una línea por cada medio (por ejemplo, Transferencia $ 26.500,75 y Efectivo $ 1.000,25) con el **Total cobrado**. En cuenta corriente muestra «Cuenta corriente · a <cliente>». El mismo bloque aparece al desplegar la tarjeta de la venta en **Mis ventas**, **Ventas** y **Cajas abiertas**. (Verificado contra el código 2026-11-14; PENDIENTE probarlo en pantalla.)
- **Factura asociada: sí** y el link a la **nota de crédito**, si la venta las tiene.
- **Comentario** de la venta, si lo tiene.
- **Artículos**: cada uno con número, nombre y código, **cantidad × precio** y el **subtotal** a la derecha. Si tiene bonificación o recargo aparece como una marca (**Bonif. 27,07%** / **Recargo x%**) junto a la cuenta. Abajo, el **Total**.
- **Origen del peso** (desde 2026-12-07): en los productos pesables, junto a la cantidad, un dibujo de balanza **verde** si el peso se leyó de la balanza o **gris apagado** si se escribió a mano. Solo en ventas desde la fecha configurada como inicio de la marca (ver [Configuraciones](ayuda:referencia/configuraciones)); las ventas anteriores no lo muestran porque ese dato no era confiable. Lo mismo se ve en el detalle desplegado de [Ventas](ayuda:pantalla/Ventas.Index). Desde el 2026-12-09, si la línea se pesó con la balanza tarada, al lado de la cantidad se lee «tara 0,010» (la tara que tenía la balanza). Las advertencias de tara se ven en [Líneas de venta](ayuda:pantalla/Ventas.Lineas) y en **Actividades**.

## Acciones (abajo, dentro de la tarjeta)
- **Factura / Imprimir**: abre el comprobante para imprimir el ticket, mandarlo por email o por WhatsApp, o facturar.
- **Enviar por WhatsApp** (desde el 2026-12-27): ver abajo.
- **Modificar venta**: solo aparece si corresponde. Abre la venta en el POS para editarla. Si el detalle está en un panel de la [pantalla dividida](PantallaDividida.Index.md), el POS se abre en una **ventana aparte**, el detalle queda en el panel y se actualiza solo al guardar (la ventana se cierra sola).
- **Cambiar forma de pago**: solo aparece si corresponde. Abre el POS en modo «solo forma de pago».
- **Eliminar** (solo administradores, desde su propia sesión, y solo en el detalle que se abre desde Ventas, no en Mis ventas): para una venta **cargada por error o de prueba**. Muestra lo que tiene, pide el motivo y tu contraseña. Si tiene factura electrónica o está en cuenta corriente, explica que no se elimina y se anula como siempre. Ver [Eliminar ventas](ayuda:pantalla/Ventas.Index).
- Con un usuario común, **Modificar venta** y **Cambiar forma de pago** se ofrecen para ventas de **su caja abierta actual** (misma sucursal y dentro del horario de esa caja); Modificar además pide el permiso de última venta. Quien tiene permiso administrativo sobre la venta las ve siempre. PENDIENTE: no se verificó en esta revisión cuál es el permiso administrativo exacto.
- **Desde el menú Ventas (2026-12-22):** con el permiso **Ventas → Ver y modificar** se modifica **cualquier** venta y su forma de pago, de cualquier vendedor, sucursal y fecha. Si es de una caja ya cerrada pide la confirmación de siempre y queda el aviso en el cierre. Para agregar una bonificación hace falta además *POS - Bonificar precios*. Con la cuenta de producción cuenta la persona identificada en Ventas.
- Con la cuenta compartida de **producción**, desde Mis ventas del POS, se evalúan con el empleado autorizado en esa pestaña.
- Las **ventas que hiciste vos** a una persona con **cuenta corriente reservada** se ven y se operan como las de cualquier cliente (desde 2026-12-12): desplegar, **Abrir detalle**, **Factura / Imprimir** (ticket, PDF, email, factura electrónica), **Modificar venta** y **Cambiar forma de pago**, con las mismas reglas de permisos y de caja de arriba. Las ventas de otro vendedor a esa persona siguen ocultas, y el **saldo** de su cuenta no se muestra ni se imprime. Con la cuenta de producción y dos o más empleados autorizados en el mismo navegador, las ventas de cualquiera de ellos se abren.

## Enviar por WhatsApp (desde el 2026-12-27)
Le manda al cliente un mensaje con un **link para bajar el comprobante en PDF**. Es gratis: sale desde tu WhatsApp. También está en el POS, en **Venta completada** (tecla **6**).
1. Tocá **Enviar por WhatsApp**. Si el cliente tiene celular en su ficha, ya viene puesto; si no, escribilo **con código de área**. Podés escribirlo **todo seguido** (3415550134) o con espacios, guiones, 0, 15 o +54: es lo mismo, y abajo del campo ves a qué número se abre el chat. Solo números argentinos.
2. Si el número es distinto al de la ficha, podés tildar **Guardar este número en la ficha**. Con Consumidor Final no se ofrece.
3. El mensaje se puede cambiar, pero **el link tiene que quedar**.
4. **Abrir WhatsApp** abre el chat con el mensaje escrito. **Falta que toques enviar**: CarniSys no puede saber si lo hiciste.

- **Sin factura electrónica** también se puede: va el comprobante común y la ventana avisa que no es válido como factura. Si hay **nota de crédito**, o la factura agrupa los productos, se elige cuál mandar.
- **El link vence a los 30 días.** Muestra el comercio, el número, la fecha, el total y **Descargar PDF**. Cualquiera que tenga el link lo puede bajar.
- **Si después modificás la venta**, el link sigue mostrando el comprobante como estaba: mandá uno nuevo.
- **Links enviados por WhatsApp** (en esta pantalla, si hubo alguno): a qué número, cuándo, quién, hasta cuándo sirve y cuántas veces se descargó. **Anular link** lo corta en el acto; el cliente ve «Este link ya no está disponible».
- Si aparece «Entraste al sistema por la dirección de la red del local», el cliente no va a poder abrir el link: avisá a quien administra el servidor.
- El botón no aparece si el sistema usa SQL Server. PENDIENTE: no probado con un envío real.

## En el celular y en pantallas chicas
Los datos del cliente, el comprobante y la forma de pago se ordenan en una cuadrícula, cada artículo ocupa dos renglones con el subtotal siempre a la derecha, y los botones de acción quedan **uno debajo del otro a todo el ancho** (en pantallas grandes, en fila).

## Notas
- Esta pantalla no se despliega en el listado: en las tarjetas de [Ventas](ayuda:pantalla/Ventas.Index) solo se ve una versión de lectura. **Factura / Imprimir** se hace únicamente desde acá.
