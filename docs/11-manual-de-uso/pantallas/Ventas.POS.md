---
pantalla: Ventas.POS
titulo: Punto de venta (POS) — saldo del cliente y ticket
rol: usuario
modulo: Ventas
orden: 0
permiso: al menos uno de los cuatro permisos "POS - …"; para modificar una venta desde el menú Ventas alcanza Ventas en "Ver y modificar" (ver "Permisos del POS")
revisada: 2026-12-31
---
## Para qué sirve
Registrar ventas en el mostrador. **Esta ayuda cubre solo lo que se agregó el 2026-10-19: el saldo de cuenta corriente del cliente y su opción en el ticket, y la opción de no imprimir el nombre de la empresa en el ticket no fiscal; y, desde el 2026-10-20, qué muestra **Mis ventas** (F6); y, desde el 2026-10-21, cobrar el saldo del cliente junto con la venta («El cliente paga ahora»). y, desde el 2026-10-29, el filtro «Persona» del modal Expendios; y, desde el 2026-11-02, el tema gris del POS; y, desde el 2026-11-03, el aviso «Tu sesión se cerró» del POS bloqueado; y, desde el 2026-11-09, la ventana «Venta completada», los atajos, la ventana «Línea de venta» (cantidad, eliminar, bonificar) y los videos tutoriales; y, desde el 2026-11-10, el aviso «Peso inestable» debajo de Cantidad; y, desde el 2026-11-11, qué pasa si te cierran la caja con el POS abierto, el tema gris más oscuro y el botón de brillo de pantalla; y, desde el 2026-11-13, el botón de tamaño de letra del carrito; y, desde el 2026-11-26, vender sin conexión; y, desde el 2026-12-03, la fecha al modificar una venta; y, desde el 2026-12-07, el aviso de tara de la balanza.** El resto del POS (formas de pago, apertura de caja, borradores) está pendiente de documentar.

## Sucursal siempre a la vista (desde el 2026-12-30)
- Arriba a la izquierda, en grande, está la **sucursal** en la que estás vendiendo. Acá no se cambia: tocala y **Salir** te lleva al panel, donde la cambiás y volvés a entrar. Con una venta en curso, el navegador pregunta antes.
- **Franja ámbar:** aparece si la sucursal de tu usuario se cambió desde otra pestaña o PC. No vas a poder guardar hasta tocar **Volver a (sucursal)**; lo que tenías cargado sigue ahí.
- En el cartel «Autorizate» se lee **«Vas a vender en (sucursal)»**, con **No es esta: ir a Inicio y cambiarla** (no aparece en la app instalada).
- **Ir a Inicio** y **No es esta** cierran la ventana y traen al frente el panel. Si no hay un panel abierto, Inicio se abre en esa misma ventana, siempre con el menú.
- Ver [Sucursal actual](ayuda:concepto/sucursal-actual). Sin conexión, la pantalla de venta todavía no muestra la sucursal.

## Saldo del cliente
Al elegir un cliente (lupa o **F9**), debajo de su nombre aparece **Saldo:**
- En **rojo** y con **(debe)** si el cliente te debe. Ej.: `Saldo: $ 5.000,00 (debe)`.
- En **verde** y con **(a favor)** si tiene plata a favor en su cuenta corriente.

**No aparece** cuando:
- el cliente es **Consumidor Final** o **no tiene movimientos** en su cuenta corriente;
- el saldo es **chico**: hasta el monto de la configuración [Saldo mínimo a informar](ayuda:referencia/configuraciones) (viene en **$100**; vale para deudas y para saldos a favor). Por encima de ese monto se muestra el saldo exacto, sin redondear;
- el cliente tiene la **cuenta corriente reservada** y tu usuario no tiene el permiso **Ver cuentas corrientes reservadas** (los administradores y quienes lo tienen sí lo ven).

El saldo se consulta al elegir el cliente. Si después cobrás su deuda desde el POS (**F2**) sin cambiar de cliente, el renglón no se refresca hasta que lo elijas de nuevo.

## Renglones del carrito
Cada producto agregado muestra, debajo de su nombre, **cantidad x precio** y, a la derecha, el **subtotal**, en formato argentino: punto de miles y coma decimal. Ej.: `2,000 x $ 9.900,00` y `$ 19.800,00` (desde 2026-10-27; antes se veía `2.000 x $ 9900.00`). La cantidad lleva siempre 3 decimales.
- Es solo cómo se muestra: los campos de la ventana de la línea (precio, subtotal) no cambiaron.
- Desde el 2026-12-20, en el **celular** (pantalla de menos de 576 px de ancho) la barra azul de arriba va en **dos filas**: arriba la marca completa («Punto de venta», el comercio y la sucursal) con el usuario a la derecha, y abajo **Cargas** a la izquierda y ayuda, tema, brillo y tamaño de letra a la derecha (la campana de ventas sin guardar y «Compra en curso», si aparecen, van en esa misma fila; si no entran, bajan a otra). Los menús de la campana y de Cargas se abren al ancho de la barra. En tablet y en la computadora la barra sigue en una sola fila.
- Desde el 2026-11-12, el **código** del producto va en una etiqueta chica pegada al nombre: `#1 Cabeza [cód 2]` (antes `#1 Cabeza (cod: 2)`). El `#1` es el número de línea y se ve apagado. Si el nombre es muy largo se corta con «…», pero la etiqueta del código siempre se ve. Lo mismo vale en Punto de Expendio. También desde el 2026-11-12, «cantidad x precio» y el total de cada línea se ven en un negro más fuerte (en el tema oscuro, en un blanco más fuerte) y la negrita del nombre es un poco más chica. Además, el nombre del producto se ve en **semi-negrita** (menos pesado que la negrita) en el carrito, y en el panel de la derecha, cuando buscás por código, es **más grande** para que sea lo primero que se lee.

## Campos Código y Cantidad, foco y Subtotal
Desde el 2026-11-12, en el POS y en Punto de Expendio:
- **Código** tiene la misma letra que **Cantidad** (mismo tamaño y negrita), en cualquier tamaño de pantalla. En Punto de Expendio la caja de Cantidad es más alta porque llena su tarjeta; la letra es igual.
- El campo que tiene el cursor (**Código** o **Cantidad**) se marca con un **contorno verde grueso** y el campo se aclara un poco, así se ve de lejos dónde se va a escribir. En el tema gris el verde es más luminoso (con un resplandor suave) y el campo se aclara a un gris verdoso; ahí, **Cantidad** en reposo tiene el mismo gris que **Código**, no un casi blanco, con un **borde oscuro más grueso** para que no se pierda. La etiqueta «Cantidad» también se pinta de verde mientras el cursor está ahí. El verde se usa solo para esto.
- Cuando la cantidad **viene de la balanza** (el campo queda bloqueado mostrando el peso), aparece el **dibujo de una balanza** dentro de Cantidad, a la izquierda. Al pasar a cantidad manual (tecla `*`) desaparece. PENDIENTE: se probó simulando el estado, no con una balanza real conectada.
- En **Cantidad** el separador decimal es siempre el **punto**: si se escribe una coma (por ejemplo con el teclado numérico) se cambia sola por punto, solo se acepta **un** punto (el segundo se ignora) y no entran letras ni otros signos. El teclado en pantalla ya funcionaba así. Desde el 2026-11-14. No cambia la ventana «Línea de venta», que sigue mostrando la cantidad con coma. Igual en el POS de los puntos de expendio. PENDIENTE: no se probó con una balanza real; el peso que llega de la balanza se muestra como siempre.
- **Subtotal** se ve más grande, en negrita y en una fila con borde oscuro (no verde). En el celular se agranda solo el valor.
- Debajo del **Total**, los textos «N ítems activos» y «X kgs | Y unidad» se ven más oscuros y en semi-negrita (en el tema oscuro, más claros) y con la letra un punto más grande, para leerse mejor.

## Total en vivo y producto sin agregar (desde 2026-11-18)
Aplica al POS de Ventas y a Punto de Expendio.
- **Total en vivo:** apenas hay un producto reconocido y una cantidad válida, el **Total** del carrito suma también el **Subtotal** de ese producto, antes de apretar **Agregar a la venta**, y se mueve mientras se tipea la cantidad o llega el peso de la balanza. Ej.: carrito `$ 18.334,00` + Subtotal `$ 9.836,89` → el Total muestra `$ 28.170,89`. Junto a «Total» aparece una etiqueta amarilla «con producto sin agregar» (siempre ocupa su lugar y solo se desvanece, así el Total no sube ni baja). Si se borra el código o la cantidad, el Total vuelve a mostrar solo el carrito.
- **«Total c/saldo»** (solo Ventas) usa ese mismo total en vivo.
- **Es solo lo que se ve:** lo que se cobra y se guarda es únicamente lo que está agregado al carrito.
- **Finalizar bloqueado con un código sin agregar:** si el campo **Código** tiene algo escrito (producto buscado y sin agregar), **Finalizar** avisa «El campo Código tiene un valor sin agregar…» y no avanza; el cursor vuelve al campo. Hay que **agregar** el producto o **borrar** el código. Vale también con la tecla de atajo de Finalizar. **Cancelar Venta** no se bloquea. La **Cantidad** sola no cuenta (la balanza la completa aunque no haya producto).
- PENDIENTE: no se probó con una balanza real conectada ni en la app instalada.

### Ventas sin guardar (corte de luz, navegador cerrado)
Verificado en el código el 2026-11-10 (`pos-borrador.js`, `VentasController.Borradores.cs`):
- Mientras hay productos en el carrito, el POS guarda la venta en el navegador y en el sistema; abajo dice **«Venta resguardada»** con la hora.
- **Misma computadora:** al volver a entrar al POS, la venta aparece sola en el carrito.
- **Otra computadora, o el navegador no la tiene:** la **campana** de arriba muestra tus ventas sin guardar (con **Cargar al carrito**), y **F1 → Ver ventas sin guardar** lista las de **toda la sucursal**: usuario, inicio, última señal, estado, cliente y total, con **Ver ítems**, **Cargar al carrito** y **Descartar**.
- **Estado:** «En uso» si tuvo señal en los últimos **5 minutos**; si es tuya se puede cargar igual confirmando «Figura en uso» → **Cargar igual** (típico de un corte de luz). «Interrumpida» se carga directo; si la pestaña se cerró normalmente, queda interrumpida enseguida.
- Al cargarla avisa «Revisá los precios antes de finalizar: son los de cuando se armó la venta». Para cargar otra, el carrito tiene que estar vacío.
- **Ventas hechas sin conexión y sin terminar (desde 2026-12-25):** aparecen en la misma lista con la marca **«sin conexión»**, con las horas de esa PC. Ver «Vender sin conexión».
- **Descartar** pide un motivo, queda registrado y se avisa al administrador. Las ventas de **otro usuario** (cargar o descartar) piden la autorización de un supervisor.
- Si se abre la caja con ventas sin guardar propias, la apertura avisa que se recuperan desde F1.

### Corregir o bonificar un renglón (ventana «Línea de venta»)
Se abre tocando el renglón, o con **F4** para el último. Al pie muestra los atajos (verificados en el código el 2026-11-09):
- **C**: cantidad. Se escribe (o con los botones **−** y **+**) y **Enter** la aplica.
- **E**: eliminar. Pregunta «¿Eliminar el producto?»: **Enter** = Sí, **N** = No. La línea queda **tachada** (anulada), no suma al total y ya no se puede modificar.
- **B** o **/**: bonificar. Se escribe el **precio bonificado** y el % se calcula solo. Una segunda **/** tilda **Bonificar por porcentaje** (se escribe el %; negativo = **recargo**) y una tercera **/** tilda **Aplicar a todos los productos**: el mismo % para todo el carrito, que **reemplaza** las bonificaciones que ya tenían. **Enter** aplica. El renglón muestra `Bonif:12%` (o `Recargo:`).
- Si la línea ya tiene bonificación, la ventana se abre directo en el porcentaje (una sola **/** pasa a «Aplicar a todos»).
- **Descuento a toda la venta al cobrar**: en la forma de pago, **/** abre el «% descuento a todos los productos», **Enter** lo confirma y se ve el descuento aplicado y el total a cobrar. **Solo** si ningún producto tiene bonificación propia; si no, avisa «Bonificación conjunta no disponible». Cerrar la ventana de la forma de pago lo descarta.
- Sin el permiso *POS - Bonificacion*, bonificar pide la autorización de otro usuario (ver «Permisos del POS» más abajo).
- **Defecto conocido (2026-11-09):** si se aplica el descuento a toda la venta y se cierra la forma de pago sin cobrar, al volver a abrirla el total queda bien (sin el descuento), pero debajo sigue diciendo «(con descuento)».

## Saldo bajo el total del carrito
Debajo del **Total** del carrito, en letra más chica, aparece el saldo del cliente. **Rojo** si el cliente **debe**, **azul** si tiene **saldo a favor**. Qué dice depende de la forma de pago, porque la venta solo toca la cuenta del cliente si es a **cuenta corriente**:
- **Sin forma de pago elegida, o cualquier otra que no sea Cuenta corriente:** **Saldo actual (debe)** o **Saldo actual (a favor)**. No suma la venta: pagar en efectivo, tarjeta o QR no cambia su cuenta.
- **Forma de pago elegida = Cuenta corriente:** **Quedaría (debe)** o **Quedaría (a favor)**: el saldo que le queda al cliente con esta venta (ver el cuadro de abajo).

Se actualiza solo con cada cambio del carrito y al cambiar la forma de pago. Aparece **solo si hay productos en el carrito** y si el renglón **Saldo** corresponde: valen las mismas reglas de arriba (no se muestra con Consumidor Final, con saldo chico ni con una cuenta reservada si tu usuario no tiene el permiso).

Al **modificar una venta** a cuenta corriente del mismo cliente, el saldo que se usa es el de **antes** de esa venta (el renglón Saldo de arriba sigue mostrando el saldo actual), para no contarla dos veces.

## Al finalizar: el saldo que quedaría si elegís Cta. Cte.
En la ventana **Seleccione la Forma de Pago**, **un clic en un botón registra la venta**. Por eso, si el cliente tiene saldo para informar, **antes de tocar nada** aparece, justo debajo de los botones, un cuadro:

**Si elegís Cta. Cte. (4), el saldo queda:** el importe grande, con **DEBE** (rojo) o **A FAVOR** (azul), y abajo la cuenta: *saldo actual ± esta venta*.

| Situación | Cuadro |
|---|---|
| El cliente **debe** $ 146.293,73 y la venta es de $ 15.891,90 | **$ 162.185,63 DEBE** (rojo) — saldo actual $ 146.293,73 (debe) **+** esta venta $ 15.891,90 |
| Tiene **a favor** $ 57.300,00 y la venta es de $ 15.891,90 | **$ 41.408,10 A FAVOR** (azul) — saldo actual $ 57.300,00 (a favor) **−** esta venta $ 15.891,90 |
| Tiene **a favor** $ 300,00 y la venta es de $ 1.000,00 | **$ 700,00 DEBE** (rojo) — el saldo a favor no alcanza y queda debiendo la diferencia |

- Si aplicás un **descuento o recargo** con **/**, el cuadro se recalcula con el total nuevo.
- **No aparece** con Pago Mixto (Cta. Cte. no admite pago mixto), cuando el botón Cuenta corriente no se puede usar, con Consumidor Final, con saldo chico (por debajo del [Saldo mínimo a informar](ayuda:referencia/configuraciones)) ni con una cuenta reservada si tu usuario no tiene el permiso.
- Es solo un aviso: con cualquier otra forma de pago la cuenta del cliente no cambia.

## Cobrar el saldo al finalizar («El cliente paga ahora»)
Si con esta venta el cliente **quedaría debiendo** (el cuadro rojo de arriba), debajo del cuadro aparece el interruptor **El cliente paga ahora** (atajo **C**). Sirve para cobrar en el mismo momento, sin ir después a Cuentas corrientes (F2):
1. **Tildalo** (clic o tecla **C**). La venta va **sola a Cta. Cte.** y el botón **Cta. Cte.** queda **inhabilitado** (el cliente está pagando, no es un medio de cobro). El cuadro pasa a decir **«Con esta venta el cliente debe en total»** y el importe es lo que hay que cobrar para dejar la cuenta en cero.
2. Escribí el **importe que paga** (el cursor ya queda en el campo), o tildá **«Paga todo»** (viene destildado) para cobrar toda la deuda. Debajo se lee qué le queda a la cuenta: **«Le queda debiendo $ X»**, **«La cuenta queda en $ 0,00»** o **«Paga de más: le queda a favor $ X»**.
3. **Tocá la forma de pago con la que paga** (Efectivo, Débito, Crédito, QR o Transferencia, clic o teclas 1 a 6). **Un clic registra la venta y el cobro**: el cobro queda con esa forma de pago (Débito → cobro en Débito), con su recibo automático, y suma a la caja solo si es Efectivo.
   - Al tildarlo aparece un **aviso azul** que explica por qué: *la venta y el pago van a la cuenta corriente del cliente; la venta se suma a su deuda y lo que paga ahora se le descuenta*. Por eso Cta. Cte. no se puede elegir: el botón que toques solo indica con qué paga.
   - **Contar billetes**: el botón **$** a la izquierda del importe (o **Alt+B**) abre el contador de billetes. Al aceptar, el **total contado pasa al importe que paga** y debajo se resume lo contado (*«Billetes contados: 1 x $20.000 · 4 x $2.000 = $ 28.000,00»*). **Volver a contar** abre el contador en blanco; **Quitar** borra el detalle y deja el importe. Con «Paga todo» el botón $ queda inhabilitado.
   - El **detalle de billetes se guarda en el cobro** (y sale en su comprobante, como en un cobro de F2) **solo si paga en Efectivo, sin Pago Mixto, sin «Paga todo» y con el importe igual a lo contado**. Si cambiás el importe a mano después de contar, el resumen avisa *«El importe ya no coincide con lo contado»* y el detalle no se guarda; con otra forma de pago o con Pago Mixto el importe se mantiene pero el detalle no se guarda.
4. **Pago Mixto**: activalo antes o después del tilde. Se reparte el **importe que paga** (no el total de la venta) entre Efectivo y el otro medio, y se registran **dos cobros** (uno en Efectivo y otro en el otro medio).
5. **El modal se achica solo** (igual que con Pago Mixto o con el descuento): botones de forma de pago en una línea y, en escritorio, el cuadro del saldo y el del cobro lado a lado, para que «Total de la Venta» quede a la vista sin scrollear. Al destildar vuelve al tamaño normal.

**Cuándo no aparece el interruptor:** cliente sin deuda tras la venta (sin saldo, saldo chico, saldo a favor que alcanza), Consumidor Final, cuenta reservada sin permiso, **sin caja abierta** (el cobro se asienta en la caja), al **modificar una venta** o cambiar solo la forma de pago. Si estando tildado cambia el total (por ejemplo, un descuento con **/**) y ya no queda deuda, se destilda solo.
- **Factura**: si el cobro es con una forma de pago que la empresa eligió para facturar (por defecto Débito, Crédito, QR y Transferencia; ver más abajo) se abre la factura, igual que en una venta con ese medio.
- **«La venta se registró, pero el cobro no»**: la venta quedó en Cta. Cte. y no se pudo guardar el cobro (error del sistema). Cobralo desde **F2 → Cuenta corriente → Agregar Pago/Cobro**.
- Si el importe no es válido (vacío, mixto que no suma, forma no permitida) el sistema avisa **antes de guardar** y no registra nada.

## Después de la venta: saldo del cliente
En el aviso **Venta completada**, debajo del total, aparece **Saldo del cliente (debe)** o **Saldo del cliente (a favor)** (rojo o azul): cómo **quedó** su cuenta ahora. Si la venta fue a cuenta corriente ya la incluye («Incluye esta venta, que quedó en cuenta corriente»); si se pagó de otra forma es el mismo saldo de antes («Esta venta no es a Cta. Cte.: no cambia su saldo»). Mismas reglas de arriba para cuándo no aparece.

Si hubo **cobro junto con la venta**, la nota dice «Incluye esta venta … y el cobro de $ X» y, si la cuenta quedó en cero, el renglón dice **«Saldo del cliente (saldado)»**.

El **ticket** sigue su propia regla: suma la venta al saldo **solo si es a cuenta corriente** (ver abajo).

## Sumar el saldo al ticket
Después de registrar la venta, al tocar **Ticket** (atajo **2**):
1. Si el cliente tiene un saldo que corresponde informar, el sistema pregunta si se incluye en el ticket y dice cuánto debe o tiene a favor: **«¿Sumar el saldo al ticket?»** si la venta fue a **cuenta corriente**, **«¿Mostrar el saldo en el ticket?»** si se pagó de otra forma.
2. **Sí:** el ticket imprime, debajo del total de la venta (y de Pago/Vuelto si los hay), el renglón `Saldo anterior (debe)` o `Saldo anterior (a favor)` (en tickets de 58 mm, `Saldo ant.`): lo que el cliente tenía **antes** de esta venta. **Solo si la venta fue a cuenta corriente** se agrega además `TOTAL c/saldo`: el total de la venta más lo que debía (si tenía a favor, se resta; si supera la venta se rotula `A favor`). Si la venta se pagó de otra forma, **no se suma**: el ticket muestra solo el saldo anterior.
3. **No** (o cerrar el aviso): el ticket sale como siempre, sin saldo.

**Con cobro junto con la venta** («El cliente paga ahora») el ticket se imprime **sin preguntar** y sigue después de `TOTAL c/saldo` con un renglón `Su pago <forma>` por cada cobro (dos en pago mixto), un separador y, en negrita, **`Saldo actual (debe|a favor)`**: lo que queda en la cuenta del cliente (`Saldo actual 0,00` si quedó saldada). El post-venta no sobrevive a recargar la pantalla: si se recarga antes de imprimir, el ticket de esa venta ya no incluye el pago.

En una venta a cuenta corriente `TOTAL c/saldo` coincide con lo que el cliente debe después de ella. Sin saldo para informar (Consumidor Final, saldo chico, cuenta reservada) no se pregunta nada y el ticket se imprime directo. Si falla la consulta del saldo, el ticket sale igual, sin saldo.

## Nombre de la empresa en el ticket
El ticket **no fiscal** (el que dice **X** / «No valido como Factura») imprime arriba el nombre de la empresa y sus slogans (los de [Mi Empresa](ayuda:pantalla/Empresa.Index)). Para que **no** salgan, un administrador tilda **ocultarEncabezadoTicketNoFiscal** en la pantalla **Parámetros** (`/Parametros`) y guarda. Destildado (o sin cargar) el ticket sale como siempre.
- Vale para todas las impresiones del ticket de venta: post-venta, reimpresión desde el historial y modal del comprobante, en 58 y 80 mm.
- El ticket **facturado** (con CAE) no cambia: siempre imprime el nombre, los slogans y los datos fiscales.
- No cambia los PDF ni los demás tickets (recibos de pago o cobro, apertura y cierre de caja).

## Mis actividades (F6)
Muestra los movimientos de caja del vendedor (egresos, pagos electrónicos y cuenta corriente) de la caja abierta. Arriba dice quién es, la sucursal y cuántos movimientos hay.
- **Filtros:** **Todos**, **Egresos de caja**, **Pagos electrónicos** y **Cta Cte** (el elegido queda resaltado). A la derecha: **Mis ventas**, **Nuevo egreso** y, si corresponde, **Mi cierre**.
- **Total egresos de caja:** la tarjeta con el total **la ven solo los administradores**.
- **Tabla:** fecha y hora en dos renglones, el **Tipo** con un color según la categoría, **Ver detalle** para desplegar la fila, y los iconos de imprimir y modificar. La columna **Sucursal** no aparece si todos los movimientos son de la sucursal del encabezado.
- **Modificar un egreso (desde 2026-11-10):** cualquier vendedor, **sea o no administrador**, ve el lápiz **Modificar** en los egresos de caja **que cargó él**, de **su caja abierta** y de la **sucursal activa**. Con la cuenta de producción vale para el operador autorizado. No aparece en **Pagos electrónicos** ni en **Cta Cte** (se cambian desde su módulo); las compras propias siguen como se explica en *Compras propias desde Mis actividades*. Si alguien intenta abrir el egreso de otro vendedor, el sistema avisa «Solo podés modificar egresos de caja que cargaste vos.». **Cada modificación queda registrada** (antes → después) y el encargado la ve al cerrar la caja (ver [Cajas.CajasAbiertas](ayuda:pantalla/Cajas.CajasAbiertas)).
- **Fila desplegada (desde 2026-11-10):** un panel chico pegado a la fila (la fila queda resaltada y la flecha se da vuelta) con el **Detalle** (o «Sin detalle cargado»), el **Conteo de billetes** si se usó el contador, **Modificado por … · fecha** solo si se modificó, y el **N° de egreso**. No repite lo que ya muestra la fila (Creado por, Creado) ni la sucursal del encabezado, y no muestra campos vacíos.
- En el celular el modal se ve como antes (listado de tarjetas).
- Probado en el navegador con sesión real el 2026-11-10 (base local, usuario administrador): Modificar en el egreso propio, la fila desplegada en claro y oscuro, y el rechazo al abrir el egreso de otro vendedor. **PENDIENTE:** probarlo con un usuario no administrador (en el POS pasa por la misma regla que el administrador) y con la cuenta de producción.

### Mi cierre de caja (conteo del cajero)
Verificado en el código y grabado el 2026-11-10 (`Cajas/_MiCierreCaja.cshtml`):
- **Mi cierre** (en Mis actividades) abre «Mi cierre de caja»: **Efectivo contado en caja**, a mano o con el **contador de billetes** (botón del billete), que deja el detalle en **Conteo de billetes**; después **Guardar mi cierre**. Un clic fuera de la ventana no la cierra; para salir sin guardar usá la **X** o **Esc**.
- Al guardar: «Se guardó correctamente el conteo de tu cierre de caja.» y el comprobante: **1** cerrar sin imprimir, **2** ticket (58 u 80 mm), **3** PDF, **4** mail.
- **No cierra la caja ni es un egreso**: no saca plata de la caja. El encargado lo ve al cerrar la caja (Cajas → Cajas abiertas).
- Mientras la caja siga abierta se puede corregir: el botón pasa a **Actualizar mi cierre** y la ventana avisa «Modo actualizar» con el importe y la fecha anteriores. Si se cambia el importe a mano y no coincide con el conteo de billetes, avisa que el conteo se borra y pide un segundo clic.

## Mis ventas (F6)
**F6** abre **Mis actividades**; ahí el botón **Mis ventas** lista las ventas del vendedor **desde que abrió su caja** (la caja abierta en este momento), agrupadas por día, con buscador por cliente y filtro por forma de pago. A la izquierda de los filtros se ve **cuántas ventas** y el **total** de lo que muestra la lista (cambian al filtrar). Cada venta ocupa dos renglones: comprobante, forma de pago y cliente; y caja e idVenta. Tocar una venta la **despliega** en el lugar (un renglón por artículo y, en el pie, **Modificar venta** y **Cambiar forma de pago** si corresponden, **Abrir detalle** y el **total** con la cantidad de artículos) sin salir de la lista; **Abrir detalle** abre el [detalle completo](ayuda:pantalla/Ventas.DetalleVenta) en el mismo modal, donde también está **Factura / Imprimir**. Pueden quedar varias ventas desplegadas a la vez.
- Con la cuenta compartida de **producción** son las ventas del **empleado que se autorizó** en esa pestaña («Autorizate para operar» o «Cambiar operario»), no las de la cuenta compartida. Si cambiás de operario, Mis ventas muestra las del nuevo. Al confirmar la clave en «Cambiar operario» aparece 1 segundo un cartel «Cambiando de operario — Pasando a <nombre>…» y la pantalla se recarga (también en el POS de Puntos de Expendio; no aparece en «Autorizate para operar»).
- En el panel desplegado y en el detalle de una venta de **tu caja abierta** (en esta sucursal) aparecen **Modificar venta** y **Cambiar Forma de Pago**, también con la cuenta de producción (los usa el empleado autorizado; no hace falta volver a autorizarse). **Modificar venta** además requiere el permiso de modificar ventas. Con la cuenta de producción, al guardar o con **Salir edición** volvés al POS con el mismo empleado autorizado.
- Las **ventas que hiciste vos** a una persona con **cuenta corriente reservada** se ven y se operan como las de cualquier cliente (desde 2026-12-12): desplegar, **Abrir detalle**, **Factura / Imprimir** (ticket, PDF, email, factura electrónica), **Modificar venta** y **Cambiar forma de pago**, con las mismas reglas de permisos y de caja de arriba. Las ventas de otro vendedor a esa persona siguen ocultas, y el **saldo** de su cuenta no se muestra ni se imprime.
- **Abrir detalle** (en el panel desplegado) muestra la venta completa y el botón **Factura / Imprimir**: ticket (58 u 80 mm), PDF, email o factura electrónica de esa venta. Desde el panel no se imprime.
- **Factura electrónica desde el detalle:** si la cerrás sin facturar (Cancelar o la X), volvés a «Acciones sobre este comprobante». Si la registrás, aparece el aviso «Factura registrada correctamente» y el detalle se vuelve a cargar con la factura asociada. No aparece «Venta completada» (eso es solo al cobrar una venta) y el POS no se recarga.
- **Modificar venta** abre el POS en modo edición: arriba del total dice **«Modificando venta #…»**, los productos que ya estaban mantienen su precio original, el botón verde dice **Guardar cambios** y **Cancelar Venta** pasa a **Salir edición** (vuelve sin cambiar nada). Al cobrar, la forma de pago muestra **«Forma de pago actual»** y **Enter** la mantiene. Al guardar aparece **«Venta actualizada»** y se vuelve al POS (verificado 2026-11-09).
- **Cambiar forma de pago** abre el POS con **«Cambiando forma de pago #…»** y los productos bloqueados: **Fin** y se elige la nueva forma (por ejemplo **4**, cuenta corriente, si la venta tiene cliente).
## Permisos del POS (cuenta de producción y usuario propio)
Los permisos **POS - …** (Usuarios > Permisos) deciden quién entra al POS y qué puede hacer. Rige el operador autorizado en la pestaña (con la cuenta de producción) o el usuario logueado; el administrador no tiene límites.
- **Entrar:** alcanza con tener **activo al menos uno** de los cuatro: *POS - Ctas.Ctes Persona*, *POS - Bonificacion*, *POS - Ultimas Ventas* o *POS - Ultimas 5 Ventas Cliente*. Activo = **Días ver** o **Días editar** en 0 o más (−1 es sin permiso). Con ninguno no se entra: con la cuenta de producción el modal dice **«(Nombre) no tiene permisos de POS. Elegí a un usuario que los tenga.»** (la contraseña es correcta) y con un usuario propio aparece Acceso denegado. Con la contraseña mal el mensaje es **«Usuario o contraseña incorrectos.»**. Los dos cuentan como intento fallido para el bloqueo temporal.
- **El menú es aparte (2026-12-22):** los permisos *Ventas*, *Cuentas corrientes* y *Puntos de expendio* no dan acceso al POS. Una venta abierta para modificar desde el menú **Ventas** usa el permiso *Ventas*, no estos.
- **Presupuestos en F8:** se ven de **cualquier cliente**, también de cuenta corriente **reservada**, y con cualquiera de los cuatro permisos. De un cliente reservado, sin el permiso *Ver cuentas corrientes reservadas*, la solapa Compras dice «No tenés permiso para ver las compras de este cliente.» y el saldo sigue oculto. También aparecen los presupuestos cargados **escribiendo** al cliente (sin elegirlo de la lista) si lo escrito es igual a su identificación.
- **Bonificación:** solo con *POS - Bonificacion*. Sin el permiso los botones de bonificar y el **%** de toda la venta avisan «No tiene permiso para bonificar (POS - Bonificación).» y el servidor rechaza una venta con bonificaciones o recargos. **Excepción (2026-12-23):** el precio de un **presupuesto vigente** del cliente elegido se aplica sin permiso ni autorización. Cargá primero el producto, abrí **F8**, tocá copiar en la fila del presupuesto y elegí **«Sí, cambiar»**. No vale para otro precio, otro cliente, consumidor final ni un presupuesto caducado, reemplazado o que todavía no rige. Al modificar una venta que ya tenía bonificación se respeta la que tenía.
- **Cuenta corriente (F2), cargar y modificar pagos y cobros:** con *POS - Ctas.Ctes Persona*. **Puede ver** abre las cuentas corrientes y sus movimientos hasta **Días ver** días atrás (más viejo se recorta y avisa). Sin el permiso aparece «No tenés permiso para ver cuentas corrientes (POS - Ctas.Ctes Persona).» Cargar un pago o cobro suelto pide **Puede editar**. Uno ya guardado lo modifica o elimina el cajero solo si **lo cargó él**, con **fecha de hoy** y **posterior a la apertura de su caja** (desde 2026-12-12; ver [Pago / Cobro](Finanzas.AddOrEditPago.md)). El cobro «El cliente paga ahora» de la venta no depende de este permiso.
- **Últimas ventas (F6 > Mis ventas) y Modificar venta:** con *POS - Ultimas Ventas*. **Puede ver** lista tus ventas desde el inicio de tu caja; sin el permiso dice «No tenés permiso para ver tus últimas ventas (POS - Últimas Ventas).». **Puede editar** permite **Modificar venta**, solo en ventas **de tu caja abierta** (desde su inicio) y dentro de **Días editar**. **Cambiar la fecha de la venta** (desde 2026-12-03): hasta **Días editar** días atrás, **aunque quede antes de la apertura de tu caja**, y nunca a futuro; ejemplo: hoy 03/12 con 10 días de permiso, la podés llevar hasta el 23/11. Si la fecha nueva la saca de la caja abierta (o la mete), el encargado lo ve en **Cajas Abiertas** (ver «Fecha de la venta al modificarla» más abajo). **Cambiar Forma de Pago** de una venta de tu caja abierta no pide el permiso. Sin caja abierta solo el administrador modifica ventas.
- Hay que dar el permiso de edición en Usuarios > Permisos; la columna **Detalle** de cada permiso explica qué opciones marcar.

### Fecha de la venta al modificarla (desde 2026-12-03)
- Al entrar con **Modificar venta**, el recuadro de fecha de arriba muestra **la fecha y hora de la venta** (no la hora actual). Esa es la fecha que se guarda si no la tocás.
- Para cambiarla, hacé clic en el recuadro y elegí la fecha nueva. El calendario ya marca hasta dónde podés ir:
  - **Administrador** (o si te autorizó un administrador): cualquier fecha hasta ahora.
  - **Usuario con *POS - Ultimas Ventas*:** hasta los **Días editar** de su permiso (si te autorizó otro usuario, los días de ese usuario). No importa cuándo abriste la caja.
  - Nunca una fecha posterior a ahora.
- Si escribís una fecha fuera de ese rango, al salir del campo vuelve a la última fecha válida (al principio, la de la venta) y aparece el aviso **«Fecha fuera de rango»** con el rango permitido. Antes volvía a la hora actual y la venta quedaba con la fecha de hoy.
- Si la fecha nueva **saca la venta de la caja abierta** de quien la vendió (queda antes de que abriera la caja) o la **mete** en ella, el sistema lo registra en esa caja: el encargado lo ve en **Cajas Abiertas** al abrir **Cerrar Caja** (quién, la venta y las dos fechas). Pasa también cuando lo hace el administrador. El total de ventas de la caja ya cuenta la venta donde cae su fecha nueva.
- Si la venta cae en una caja **ya cerrada**, sigue pidiendo confirmar como siempre.
- **Solo en las empresas con base Postgres (VPS):** en Servidor SM y San Lorenzo (SQL Server) la regla de fecha es la misma, pero el registro en la caja **no queda**.
- **Venta nueva:** sin cambios (la fecha se puede llevar hacia atrás dentro de los días del parámetro de la empresa y no antes de la apertura de la caja).
- Probado en la pantalla el 2026-12-03 con un **administrador** (copia local): el recuadro muestra la fecha de la venta al reabrirla; una fecha futura vuelve a la de la venta con el aviso; el 01/11 (más atrás que los 7 días del parámetro) se guarda; guardar sin tocar la fecha no cambia nada. PENDIENTE: el usuario **con permiso** (no administrador) solo está probado con tests automáticos: en esta PC un usuario no administrador no puede iniciar sesión (pide dispositivo autorizado).

### Autorizar con otro usuario (permiso provisorio)
Si al operador **le falta** el permiso de una acción, en el mismo aviso se abre **«Autorizar con otro usuario»**: otro usuario que **sí** tiene ese permiso elige su nombre y escribe **su** contraseña, y el operador puede hacer esa acción hasta que se cierre la ventana donde la usa. Si el operador ya tiene el permiso, no aparece nada de esto.
- **Dónde aparece:** *Bonificar* (el botón y el «%» de toda la venta), *Cuenta corriente* (F2) y *cargar o modificar un pago o cobro*, *Mis ventas* y *Modificar venta* (en el detalle de una venta aparece **«Modificar venta (requiere autorización)»**). Si se cancela, queda el aviso con el botón **Autorizar con otro usuario**.
- **Cuánto dura:** *Bonificar*, hasta **terminar la venta** (al finalizarla o cancelarla, o al cerrar el POS). *Cuenta corriente / pagos / Mis ventas*, hasta **cerrar esa ventana**; el pago, además, hasta guardarlo. *Modificar venta*, hasta **guardar** la venta o **Salir edición**. Cambiar de operario o cerrar el POS termina todas. Si el aviso de cierre no llega, vence sola a los 30 minutos (`Security:AutorizacionPosMinutos`).
- **Qué se evalúa:** el permiso y los **días de quien autoriza**, pero la venta o el pago tiene que seguir siendo de la **caja abierta del operador** y no anterior a su inicio. Si autoriza un **administrador** no hay límite de caja ni de días. La autorización vale para **esa venta** (o ese pago) y solo en esa pestaña del POS.
- **Mensajes:** «(Nombre) tampoco tiene permiso para esta acción. Elegí a un usuario que lo tenga.» si quien autoriza no tiene el permiso; «Tiene que autorizar otro usuario, no el mismo operador.»; y, para una venta o pago fuera de la caja del operador, que quien autoriza no puede autorizarla (salvo administrador). Los errores cuentan como intento fallido para el bloqueo temporal.
- **Registro:** cada autorización queda guardada (quién autorizó, a quién, qué acción, sobre qué venta o pago, cuándo empezó y cuándo terminó) y aparece en **Actividades** (administradores) como **Autorización POS**.
- **«La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.»**: con la cuenta de producción, la autorización del empleado se perdió (por ejemplo, por mucho tiempo sin usar el POS). Recargá la página y volvé a autorizarte.
- **«No hay una caja abierta para consultar ventas.»**: el vendedor no tiene una caja abierta ahora (por ejemplo, entró con «venta rápida sin apertura de caja» o un encargado ya le cerró la caja). Es correcto: Mis ventas solo muestra la caja abierta. Las ventas anteriores se ven en el listado de **Ventas**.

## Compras propias desde Mis actividades (F6)
En **F6 → Mis actividades**, las compras que registraste **desde que abriste tu caja** (la abierta ahora, en tu sucursal) tienen el botón **Modificar**. Abre la compra en el mismo modal y ahí podés **modificarla** (botón **Modificar**, cambiás lo que haga falta y **Guardar compra**) o **eliminarla** (botón rojo **Eliminar**).
- **No hace falta el permiso «Modificar compra»** para tus propias compras de la caja abierta. Las de otra persona, las de una caja ya cerrada y las de otra sucursal siguen pidiéndolo (sin el permiso la compra no se abre y el sistema avisa «No tiene permisos para operar compras.»). Eliminar pide siempre motivo y usuario y contraseña, igual que en la pantalla completa (ver [Compras.Editar](ayuda:pantalla/Compras.Editar)).
- Al eliminar desde el POS se vuelve a **Mis actividades** (no se pierde la venta en curso). La compra queda con una fila nueva **ELIMINADO: …** (con el importe en negativo si salió plata de la caja; en $ 0,00 si era en cuenta corriente) y la fila original pasa a «Compra eliminada» sin botón de modificar.
- Con la cuenta compartida de producción el sistema compara con el operador que se autorizó para Compras.
- **PENDIENTE de probar con un usuario sin el permiso «Modificar compra»:** en la base de prueba el permiso de crear compras y el de modificarlas vienen juntos, y el login de usuarios que no son admin exige un dispositivo autorizado; lo probado fue con un administrador.

## Modal Expendios: filtro «Persona»
En el modal **Expendios** (AvPag), el campo **Persona (cliente del expendio)** busca por razón social, CUIT o identificación (desde 2 letras). Al elegir una persona de la lista se muestran **solo sus expendios**: los que se guardaron con ese cliente fijo y también los que tienen en **Identificación cliente** el mismo texto que la identificación de la persona (no importan mayúsculas, acentos ni espacios de los bordes).
- Al elegirla, **Fecha desde** pasa a hace 6 meses (si ya escribiste una fecha a mano se respeta). La **✕** (o Backspace) quita la persona y vuelve a la búsqueda de siempre.
- Si una persona no trae nada: la **identificación** de la persona debe ser igual a la «Identificación cliente» del expendio (no se compara la razón social, porque personas distintas pueden compartirla).
- Probado en el navegador con login el 2026-11-10 (video de Expendios): al elegir la persona, **Fecha desde** pasó a 6 meses atrás y apareció su presupuesto de 2 días antes.

### Cobrar expendios (AvPag)
Verificado en el código y grabado el 2026-11-10 (`ventas-expendios-pos.js`): **AvPag** abre **Expendios** con los de hoy en estado **Pendientes** y el cursor en **Búsqueda** (número de expendio, identificación del cliente o número de remito; filtra mientras escribís). **Enter** carga el primero que coincide; **Cargar** en la fila hace lo mismo. Lo cargado pasa al carrito con **Exp.Nro** en cada producto y deja de figurar en «Pendientes». **Cargar todos los expendios mostrados** carga los visibles juntos (pide confirmar) y **Quitar expendios cargados** saca los de esta venta. Al cobrar, el expendio queda asignado a la venta.

## Tema de colores: claro, gris u oscuro
El botón de la barra de arriba (a la izquierda de tu nombre) cambia el tema del POS y de Punto de Expendio, en este orden: **claro → gris → oscuro → claro**. El icono muestra el **próximo** tema (medio círculo = pasar a gris, luna = pasar a oscuro, sol = volver a claro).
- El **gris** sirve cuando el fondo claro cansa la vista o no deja ver las líneas que separan los bloques, por ejemplo en un monitor que queda más abajo que tus ojos. Desde el 2026-11-11 es un **gris medio**, bastante más oscuro que antes. El fondo, los bloques, los botones de la barra, el buscador y las **teclas del teclado numérico** son grises, con bordes oscuros que separan cada uno. Los botones **CF** y **Agregar** también son grises (Agregar en verde apagado cuando se puede usar). La única casilla clara es la de **Cantidad**, donde se escribe. Las teclas se oscurecen al apretarlas.
- Se recuerda **en cada computadora y navegador** (no por usuario): al volver a entrar queda el último que elegiste ahí.
- Desde el 2026-11-11, los **cuadros emergentes** (Forma de pago, Buscar producto, Expendios, Comentario, avisos y confirmaciones, Nuevo egreso, etc.) y el **panel de ayuda** también se ven en gris. Las casillas donde se escribe son de un gris apenas más claro, con borde oscuro (en la pantalla principal, desde el 2026-11-12, Cantidad tiene el mismo gris que el campo Código), y los botones y avisos de color (verde de cobrar, rojo, amarillo) no cambian.
- Fuera del POS, el tema gris se ve como el claro; si tocás el botón de tema de otra pantalla estando en gris, pasa a oscuro.
- PENDIENTE de revisar en el monitor real del local; lo probado fue el aspecto en el navegador de desarrollo.

## Brillo de pantalla
El botón con la **lamparita**, a la izquierda del botón de tema, oscurece toda la pantalla del POS y de Punto de Expendio. Cada vez que lo tocás baja un escalón: **100 % → 90 % → 80 % → 70 % → 100 %**. Cuando el brillo está por debajo de 100, la lamparita muestra el porcentaje en un recuadro amarillo.
- Sirve con los tres temas (claro, gris u oscuro) y oscurece también los cuadros emergentes. Los botones se siguen tocando igual.
- Se recuerda **en cada computadora y navegador**, igual que el tema.
- El ticket y cualquier impresión salen siempre con el brillo normal.
- Si el monitor también tiene botón de brillo, conviene probar primero bajándolo ahí. Si queda por debajo de la vista, inclinarlo hacia arriba, hacia el cajero, también ayuda.

## Tamaño de letra del carrito
El botón **«Aa» con flecha vertical** (ícono de altura de texto), a la derecha de la lamparita del brillo, agranda la letra de cada línea del carrito: **nombre del producto, «cantidad x precio» y total de la línea**. Cada vez que lo tocás sube un escalón: **normal → +1 → +2 → +3 → normal** (en píxeles). Cuando está agrandado, el botón muestra el nivel en un recuadro amarillo (+1, +2 o +3).
- Se recuerda **en cada computadora y navegador**, igual que el tema y el brillo; no sigue al usuario si cambia de equipo.
- No cambia el código de la línea ni el «#N», ni el total grande del pie.
- Con letra más grande entran menos líneas a la vista y hay que desplazar el carrito antes.
- PENDIENTE: no se probó en el monitor real del local; el tamaño normal que se toma como base sale de la hoja de estilos, no se midió en pantalla.

## POS bloqueado: «Tu sesión se cerró»
- Si el POS se bloqueó por inactividad y, mientras tanto, **se cerró la sesión del sistema** (venció, se cerró desde otra pestaña o se inició sesión con otro usuario en el mismo navegador), al tocar **Desbloquear** el POS **no valida la contraseña** y muestra **«Tu sesión se cerró»** en lugar del formulario. Antes mostraba «Contraseña incorrecta.» aunque la clave estuviera bien.
- El botón **Volver a iniciar sesión** recarga el POS: si la sesión no existe pide el login y vuelve al mismo POS; si hay otra sesión abierta carga el POS de ese usuario.
- Una contraseña realmente mal sigue mostrando «Contraseña incorrecta.»; sin red o con el servidor caído sigue el aviso «No se pudo validar la contraseña. Revisá la conexión…».
- PENDIENTE: no se verificó si la venta en curso se recupera después de volver a iniciar sesión.

## Si te cierran la caja con el POS abierto
Si el encargado cierra tu caja desde otra computadora, el POS lo detecta solo (revisa cada **15 segundos**, y también al volver a la ventana) y **corta la venta**:
- Aparece el cartel **«La caja fue cerrada»**, que no se puede cerrar con Esc ni tocando afuera, y el teclado y el lector de códigos quedan frenados. Si estabas cobrando y justo se cerró, el cobro **no se registra** y aparece el mismo cartel.
- La venta en curso **queda resguardada**. Con **Entendido** el POS se recarga y te pide **abrir la caja de nuevo**.
- Al abrir la caja nueva, la venta **vuelve sola al carrito** en esa misma computadora. Si no aparece, está en **F1 → Ver ventas sin guardar**.
- **Cambio de turno:** si otro cajero abre su caja, en **F1 → Ver ventas sin guardar** ve tu venta con la marca **«caja cerrada»** y la puede **cargar al carrito sin pedir supervisor** (queda registrado quién la tomó). Descartarla sí pide supervisor. Si la tomó otro, tu POS limpia su copia para no registrarla dos veces.
- **Nadie puede registrar ventas con la caja cerrada**, tampoco un administrador: solo se puede vender sin caja si en el modal de apertura se tildó a propósito «continuar sin caja abierta» (usuarios con permiso de modificar ventas).
- PENDIENTE: no se verificó en pantalla con un usuario real; el tiempo de revisión se cambia en la configuración del servidor `PosCajaVigilante:Segundos` (ver [configuraciones](ayuda:referencia/configuraciones)).

## Factura que se abre sola al cobrar (débito, crédito, QR, transferencia)
Verificado en el código y grabado el 2026-11-10 (`POS.cshtml` `facturaElectronicaRequeridaPorFormaPagoPOS`, `factura-electronica.js`): si la empresa tiene certificado de AFIP, las formas de pago que el administrador tildó en el parámetro **Formas de pago que abren la factura al cobrar** (pantalla [Parámetros](ayuda:pantalla/Parametros.Index)) abren la **factura electrónica** de la venta apenas se cobra. **Sin cargar, rige lo de siempre: Débito, Crédito, QR y Transferencia** (no Efectivo). Se puede tildar también **Efectivo** (para facturar todo) o dejar **ninguna** (nada se abre solo). Cuenta corriente sin cobro nunca abre la factura; en un **pago mixto** se abre si alguna de las dos partes está tildada (la parte que no es efectivo, o el efectivo si está tildado). *Rediseño 2026-11-10, no probado en el POS real: PENDIENTE verificar con una venta de cada forma de pago.* **Alt+R** (o **Registrar factura**) la emite y vuelve a «Venta completada» con «Factura registrada correctamente» y su número. **Cerrar venta sin facturar** (o **Supr**, con el foco fuera de un campo) pide confirmar, deja la venta registrada sin factura y pasa a una venta nueva; se puede facturar después desde Mis ventas → Abrir detalle → Factura / Imprimir. Con las formas de pago no tildadas (por defecto efectivo y cuenta corriente) la factura se hace con el **5** de «Venta completada».

## Cobrar con el Point de Mercado Pago (desde 2026-12-15)
Solo si la sucursal tiene **Points habilitados** (configurados en [Lectores Point](ayuda:pantalla/MercadoPago.Index)). Sin Points, el POS funciona exactamente igual que antes.

1. Elegí **Débito**, **Crédito** o **QR** y confirmá como siempre. En vez de guardar la venta, se abre **Cobro con Point**: el monto ya viaja solo al aparato (si la PC tiene un Point elegido; si no, elegilo en la lista y tocá **Enviar al Point**).
2. El cliente paga en el Point. Cuando Mercado Pago lo aprueba, la venta se registra sola y el POS sigue como siempre (factura si la forma de pago la abre, o «Venta completada»). En la factura viene elegido el **titular dueño del Point**; se puede cambiar.
3. Si el pago se rechaza, se cancela o pasan 15 minutos sin pagar, volvés a la ventana de formas de pago **con el carrito intacto**.

Botones de la ventana:
- **Verificar cobro**: pregunta a Mercado Pago cómo está el cobro (por ejemplo, si se cortó internet).
- **Cancelar**: cancela el cobro en el Point (si el cliente ya está pagando, puede no poder cancelarse).
- **Volver**: vuelve a las formas de pago sin cobrar (aparece mientras no hay un cobro en curso).
- **Ingresé el cobro manualmente**: si el Point no responde y cobraste tipeando el monto en el aparato. Guarda la venta como siempre y deja registrado el cobro (el número de operación es opcional, pero con él la conciliación es exacta).

Mientras espera, debajo se lee *¿No ves el monto en el aparato «nombre»? Tocá Cancelar*: sirve para cuando se llevaron el Point sin cambiarle la sucursal en CarniSys. Si el aparato ya había tomado el cobro, la cancelación puede quedar pendiente hasta que se confirme en el Point; vence sola a los 15 minutos. Si el Point ya no está disponible en la sucursal (lo cambiaron de sucursal o lo desactivaron), al enviar se avisa y se saca de la lista sin recargar; si no queda ninguno, terminá con el cobro manual o volvé y elegí otra forma de pago (desde ahí el POS guarda la venta como siempre, sin Point).

Otros avisos: *Hay un cobro pendiente en este Point* (dice de qué cajero es y hace cuánto se mandó; si es de un compañero que está cobrando, no lo canceles: esperá y volvé a enviar. Si lo cancelás y el cliente de la otra caja ya había pagado, no se cancela: su venta queda registrada en la caja que lo mandó y el tuyo sale igual); *El Point no tomó el cobro* (está apagado o sin internet: usá otro Point o el cobro manual); *la cuenta de Mercado Pago necesita reconectarse* (avisá al administrador). Si cerrás el POS mientras se cobra, la venta se registra igual al aprobarse y, al volver a abrir el POS, pasa a facturación. No van al Point: el **pago mixto**, el **cobro del saldo**, la **modificación** de una venta ni «solo forma de pago»: siguen como siempre. El Point de cada PC se configura en [Dispositivos seguros](ayuda:pantalla/DispositivosSeguros.Index); el elegido en el POS vale hasta cerrar sesión. PENDIENTE: no probado con un Point real.

## Después de cobrar: la ventana «Venta completada»
Al cobrar aparece **Venta completada** con seis opciones. Cada una tiene su **tecla** (el número del botón) y funciona solo mientras el foco no esté en un campo de texto:

| Tecla | Botón | Qué hace |
|---|---|---|
| **1** | Nueva venta | Cierra la ventana y deja el POS listo para la próxima venta, sin comprobante. |
| **2** | Imprimir ticket | Imprime el ticket térmico (58 u 80 mm, con **cambiar** debajo del botón) y pasa solo a una venta nueva. |
| **3** | Factura electrónica | Abre la factura electrónica de esa venta; con **Registrar factura** (o **Alt+R**) se emite y vuelve a esta ventana con el aviso «Factura registrada correctamente» y su número, para imprimirla o mandarla por email. |
| **4** | Imprimir PDF | Abre el comprobante en PDF (hoja común) y pasa solo a una venta nueva. |
| **5** | Enviar por email | Abre el envío: email destino, asunto y mensaje (los dos últimos ya vienen completos). Al enviar, pasa a una venta nueva; si cancelás, vuelve a **Venta completada**. |
| **6** | Enviar por WhatsApp | (Desde el 2026-12-27.) Abre la ventana con el celular del cliente y el mensaje con el link. Al terminar pasa a una venta nueva; si cancelás, vuelve a **Venta completada**. Cómo funciona: [Detalle de venta](ayuda:pantalla/Ventas.DetalleVenta). No aparece si el sistema usa SQL Server. |

**El orden cambió el 2026-12-27:** la factura era el 5 y ahora es el **3**; el PDF pasó del 3 al **4** y el email del 4 al **5**. Si apretás 3 buscando el PDF, se abre la factura, pero no se emite hasta registrarla: cerrala y seguís en **Venta completada**. En el **punto de venta sin conexión** el **3** sigue siendo el PDF.

**Con una compra o una carga minimizada (desde 2026-11-25):** si arriba hay un botón amarillo «Compra en curso» o «<carga> en curso» (por ejemplo «Nuevo elaborado en curso»), pasar a la venta nueva **no recarga la pantalla**: la venta queda en blanco (Consumidor Final, sin productos ni comentario, fecha y hora de ahora, sin forma de pago elegida) y la compra o la carga **siguen ahí con lo que tenían**; se retoman con su botón amarillo. Vale para todas las opciones y también para **Cancelar Venta**. Sin nada en curso, el POS se recarga como siempre. En un **POS duplicado** con algo en curso, la pestaña ya no se cierra sola al terminar la venta (cerrarla perdería lo cargado). PENDIENTE: probado en el navegador con ventas simuladas (sin registrar ventas reales), no con un cobro real ni con Cancelar Venta.

En la factura electrónica, **Alt+R** registra la factura (Enter dentro de sus campos no la registra, a propósito, para no emitirla sin querer).

## Peso inestable de la balanza
Con un producto pesable y la balanza conectada, si se aprieta **Enter** (o **Agregar**) mientras el peso todavía se mueve, el producto **no se agrega** y aparece debajo de **Cantidad**, en amarillo, «Peso inestable, espere y presione Enter»; el recuadro de Cantidad se marca en amarillo y **el cursor queda en Cantidad**. No se abre ninguna ventana. Cuando la balanza se queda quieta el aviso se borra solo: se vuelve a apretar **Enter** y el producto se agrega. Desde el 2026-11-10 (antes salía una ventana que había que cerrar). Igual en el POS de los puntos de expendio.

## Tara de la balanza: aviso al vendedor (desde 2026-12-07, reglas nuevas desde 2026-12-09)
Igual en el POS de Ventas y en el de los puntos de expendio, con la balanza conectada y en modo balanza.

**La regla:** una tara sirve para **un solo producto**, y dentro de **60 segundos** (configurable) desde que se taró o se movió la bolsa. El POS no ve la tara en la balanza: la deduce porque, al tarar, el peso pasa **directo a cero**.

**Cómo la reconoce (desde 2026-12-10):** si el visor pasa **de golpe** de un peso positivo a 0, se puso la tara; si pasa de golpe de un negativo a 0, se quitó. Desde 2026-12-11 lo reconoce aunque la balanza marque un instante «inestable» al apretar la tecla, y aunque aprietes TARA con el peso todavía en movimiento: la balanza la aplica apenas se estabiliza y pasa directo a 0. Sirve igual al apoyar la bolsa (tara puesta) y al levantarla, mientras baja a negativo (tara quitada). Con el agente de balanza 2.2.0 (desde 2026-12-12; se actualiza en [Utilidades](ayuda:pantalla/Home.Utilidades)) el valor sale exacto aunque aprietes TARA lejos del peso final.

**Error de la balanza al tarar (desde 2026-12-12):** a veces la balanza muestra un error (código **E3**) justo al aplicar la tara y no manda el peso. La tara queda puesta igual, pero el sistema no sabe cuánto: debajo de **Cantidad** se lee «La balanza dio error E3 al tarar: la tara es de al menos 3,850 kg. Levantá la bolsa para corregirla.» y en el pie «Tara de al menos 3,850 kg (error E3)». Al levantar la bolsa el número se corrige solo y el aviso se va.

**Si el valor no coincide con la balanza:** vaciá el plato. La balanza muestra su tara en negativo (por ejemplo −1,040): si es **mayor** que la que mostraba el POS, el POS toma ese valor (desde 2026-12-10). Si es **menor**, no la baja (desde 2026-12-11: levantar una de dos bolsas taradas marca lo mismo): tocá **No hay tara** con el plato vacío y el POS toma el negativo. Los renglones ya cargados conservan la tara con la que se registraron.

- **Aviso informativo (no frena):** con la balanza tarada, debajo de Cantidad aparece «La balanza tiene una tara de 0,010 kg», en **ámbar** igual que la advertencia (desde 2026-12-10; antes gris) pero sin negrita ni botón, y al elegir un producto pesable suena un pitido corto. No frena nada. Abajo, junto al estado de la balanza, se lee «Tara 0,010 kg».
- **Aviso ámbar (frena):** al apretar **Enter** (o **Agregar**) el producto **no se agrega**, suena el pitido de error y el aviso parpadea, en estos casos:
  - «La tara de X kg ya se usó en el producto anterior. Volvé a tarar.»: se pesó un producto con esa tara y se quiere pesar otro encima **sin volver a tarar**. También si, pasado más de un minuto desde ese producto, se vuelve a tarar y queda la misma tara que ya se usó.
  - «Pasaron más de 60 s desde que se taró (X kg).»: la tara quedó puesta más de un minuto sin que se moviera la bolsa.
  - «Primer producto de la venta y la balanza tiene una tara de X kg.» (desde 2026-12-10): es el **primer producto pesado** de la venta y la balanza está tarada. Avisa **siempre**, aunque hayas tarado la bolsa recién. Los productos que no se pesan (por unidad o con el peso escrito a mano) no cuentan.
- **Para registrar igual:** si estás seguro, presioná la **barra espaciadora** o tocá el botón **Registrar igual** del aviso (sirve en pantallas táctiles o si el teclado no responde). Queda registrado para el administrador cómo se confirmó.
- **Con la balanza conectada la tara se sigue viendo siempre** (desde 2026-12-11): aunque el código esté vacío, la cantidad esté en manual (`*`) o el producto sea por unidad. Abajo, junto al estado de la balanza, sigue «Tara X kg».
- **El aviso se borra solo** si volvés a tarar, levantás y apoyás la bolsa, o elegís otro producto.
- **«No hay tara» (desde 2026-12-11):** el aviso informativo y la advertencia traen el botón **No hay tara**. Tocalo si la balanza ya no tiene tara y el POS la sigue mostrando (por ejemplo, si la quitaste con la cantidad en manual con `*`): la tara queda en 0 y la advertencia se cierra (el administrador la sigue viendo en Actividades como descartada).
- **En una venta con bolsa:** tarar, pesar el producto 1 (avisa por ser el primero: Espacio o **Registrar igual**), **volver a tarar** con el producto 1 adentro y pesar el producto 2, que ya no avisa. Levantar la bolsa y volver a apoyarla dentro del minuto también reinicia el reloj.
- **La tara queda en cada renglón:** en el carrito, junto a la cantidad, se ve «tara 0,010». El dibujo de balanza en cada renglón pesable es **verde** si el peso se leyó de la balanza, **gris apagado** si se escribió a mano o vino de un código de balanza, y **ámbar** si se registró igual pese a un aviso.
- El pitido solo suena después de haber tocado una tecla o hecho clic en la pantalla (regla del navegador) y su volumen depende de los parlantes y del volumen de Windows.
- **Tara que el POS no vio poner** (desde 2026-12-11): si la balanza se taró con el POS cerrado, o el POS no llegó a ver el momento de tarar, la tara aparece **al levantar la bolsa**: el visor marca la tara en negativo y el POS la toma. Mientras la bolsa siga arriba (visor en 0) no se puede saber.
- **Una sola tara para toda la PC** (desde 2026-12-11): la tara que ve el POS es la misma que ven Expendios, Movimientos, Stock, Elaborados y el POS sin conexión, en cualquier pestaña.
- **Si la tara no aparece cuando debería:** con el POS abierto, **Ctrl+Alt+T** descarga un archivo de texto con las últimas lecturas de la balanza (no cambia nada). Pasáselo a soporte.
- Una bandeja muy liviana (menos de 5 gramos) tampoco cuenta como tara.
- El POS **sin conexión** solo muestra la etiqueta «Tara 1,040 kg ×» en el recuadro de la balanza: no advierte ni guarda la tara. Tocar la etiqueta la borra (desde 2026-12-11).
- Las advertencias quedan para el administrador en **Actividades** (filtro «Solo taras de balanza»; no va a la campanita). Configuración: [Tara de la balanza](ayuda:referencia/configuraciones). Detalle técnico: `docs/DECISIONS.md` (2026-12-09).
- Verificado el 2026-12-09 en la pantalla real con una balanza simulada. PENDIENTE: probarlo con una balanza Systel real.

## Historial de pesadas (desde 2026-12-26)
Con el agente de balanza 2.4.0, cada pesada queda registrada y unida a su renglón de la venta, con o sin conexión. En el POS no cambia nada. El administrador las ve en [Pesadas de la balanza](ayuda:pantalla/Pesadas.Index).

## Apertura de caja: datos que se muestran (2026-11-12)
- **Ventana «Apertura de Caja»** (aparece al entrar al POS sin caja abierta): muestra **Usuario operador**, **Sucursal**, **Fecha y hora** y el campo **Caja inicial** para cargar el monto. El operador es quien queda como responsable de la caja (con la cuenta de producción, el operador elegido, no la cuenta compartida).
- **Ventana «Caja abierta»** (después de tocar **Abrir Caja**): repite como resumen **Usuario operador**, **Sucursal**, **Fecha y hora** y **Caja inicial**, y ofrece imprimir el ticket de apertura.

## Videos tutoriales del punto de venta
Atajos que muestran los videos (verificados en el código el 2026-11-09):
- **Código y Enter**: el cursor pasa a la cantidad. Con una **balanza** conectada, el peso entra solo; con el **lector de código de barras**, un producto con código EAN se agrega solo con cantidad 1. **Enter** sobre la cantidad agrega el producto.
- **Inicio**: el cursor vuelve al código. **F1**: ayuda con todos los atajos. **F2**: cuentas corrientes. **F3**: contador de billetes. **F4**: editar la última línea. **F5**: nueva compra. **F6**: Mis actividades. **F7**: egreso de caja. **F8**: historial de precios del cliente (con un cliente elegido). **F9**: buscar cliente. **F10**: buscar producto. **AvPag**: expendios. **`*`**: activa o desactiva la balanza. (F3, F5, AvPag y `*` verificados en `_ModalAyudaPOS.cshtml` el 2026-12-07.)
- **Fin**: igual que **Finalizar y cobrar** (no funciona con otra ventana abierta encima).
- En la forma de pago: **1** a **6** eligen la forma (efectivo, débito, crédito, Cta. Cte., QR, transferencia), **+** activa o desactiva el pago mixto, **/** abre el descuento o recargo al total, **C** tilda «El cliente paga ahora». Con pago mixto, **Fin** confirma.
- En pagos y cobros de cuenta corriente: **Alt+Enter** guarda. En el egreso de caja: **Alt+B** abre el contador de billetes.

Son de ejemplo: datos ficticios, la balanza, el lector y la impresora están simulados, el email no se envía y las facturas se emitieron en el modo prueba de AFIP (homologación). Debajo de la imagen va el subtítulo y la tecla que se aprieta.

### Todas las acciones del punto de venta, en resumen
Recorrido rápido (2:34, rehecho el 2026-12-07) con una frase por acción: abrir la caja (y la venta rápida sin abrirla); la barra de arriba (Cargas, campana, colores, brillo, letra del carrito, Duplicar POS, Inicio); cargar con código y Enter, con balanza y con lector, y buscar con F10; cliente (F9, CF, F8); corregir un renglón (F4); los atajos de F1 (F2, F3, F5, F6, F7, AvPag); Comentario y Cancelar venta; cobrar con Fin y el número de la forma de pago (pago mixto con +, descuento con /); y **Venta completada** con el ticket. El detalle de cada tema está en los videos de abajo.

PENDIENTE: este video dice los números de antes del 2026-12-27 en **Venta completada**; valen los de la tabla de arriba.

![Video: todas las acciones del punto de venta, en resumen](media:Ventas.POS/tutorial-venta.mp4)

### Vender a un cliente con cuenta corriente
Buscar el cliente (F9) y volver a consumidor final (CF), su saldo, el historial de precios y los presupuestos (F8), cobrar parte de la deuda con la venta («El cliente paga ahora») y el ticket con el saldo.

![Video: venta a un cliente con cuenta corriente y cobro de su saldo](media:Ventas.POS/tutorial-cliente.mp4)

### Cuentas corrientes desde el POS (F2) y Mis actividades (F6)
Buscar el cliente, ver sus movimientos, registrar un cobro y un pago, y cómo quedan en la caja.

![Video: cuentas corrientes, pagos y cobros desde el punto de venta](media:Ventas.POS/tutorial-ctacte.mp4)

### Salir del POS con una venta en curso
Desde el 2026-11-20, **Inicio** ya no saca al POS de su pantalla: abre **Inicio en otra pestaña** (si ya la tenías abierta, la trae al frente) y el POS queda como estaba, con la venta en curso. Para volver, tocá la pestaña del POS o, desde Inicio, **Punto de Venta**: te lleva al POS que ya está abierto, **sin abrir otro** (ver «Un solo POS por usuario» abajo).
Lo que sigue avisando **«Hay una venta en curso»** es intentar **cerrar** o **recargar** el POS (Ctrl+R, cerrar la pestaña; **F5 ya no recarga**: es el atajo de «Nueva compra», desde 2026-11-24) o ir a otra pantalla desde dentro del POS: si presionás **Cancelar Venta**, la venta **se guarda como cancelada** (todos los productos anulados, total $ 0,00, en efectivo); no se descartan los datos como parecía. Para conservarla como venta, cobrala antes de salir. (Corregido 2026-12-01 contra el código: `guardarVentaAnuladaDirectamente`.)

### Un solo POS por usuario (desde 2026-11-20)
- Por usuario y sucursal hay **un POS original** (más su duplicado, ver **Duplicar POS**). Si ya está abierto y tocás **Punto de Venta** en el menú (o clic derecho › **Abrir ventana de la app**), se **trae al frente** el que ya estaba, sin recargarlo ni perder lo cargado. Dos POS originales solo pueden convivir si son de usuarios distintos. **Desde 2026-11-25, en una PC con mouse, el clic izquierdo común sobre «Punto de Venta» del menú abre siempre la ventana independiente** (ya no reemplaza la pestaña actual); con Ctrl, Mayús o Alt se deja el comportamiento del navegador.
- Con la **cuenta compartida de producción** es uno por computadora; para cambiar de operario se usa **Cambiar operario**.
- Si el POS está abierto en otra pestaña que el navegador no deja alcanzar desde acá (por ejemplo, la abriste escribiendo la dirección en otra pestaña), aparece **«El punto de venta ya está abierto»**: buscalo en la barra de pestañas, o elegí **No lo encuentro, abrir de nuevo**.
- No cambia **al modificar una venta** (el botón sigue diciendo **Volver**) ni en la **app instalada** del POS (sigue diciendo **Cerrar**).
- PENDIENTE: probado solo por lectura de código y compilación; falta verlo en Chrome real con varias pestañas.

### Forma de pago en Mis ventas y venta vinculada en Mis actividades
En **Mis ventas** (F6), la tarjeta de una venta mixta ahora dice, por ejemplo, **Transferencia | Efectivo**, y al desplegarla aparece el bloque **Forma de pago** con cuánto fue en efectivo y cuánto en el otro medio. En **Mis actividades**, las filas **Pago Electronico** muestran **Venta #…**, que abre el detalle de la venta sin salir del POS (la flecha de volver regresa a Mis actividades; desde 2026-12-31). En ellas y en las de **Cta Cte**, al desplegar la fila aparece la venta vinculada con sus productos y el botón **Abrir detalle** (ver [Cajas.EgresosCaja](ayuda:pantalla/Cajas.EgresosCaja)). (Verificado contra el código 2026-11-14; PENDIENTE probarlo en pantalla.)

### Duplicar POS con la cuenta de producción
Si entrás con la cuenta compartida de producción y ya te autorizaste como operario, al tocar **Duplicar POS** el duplicado se abre directo con **el mismo operario**, sin volver a pedir la identificación (también en el POS de Puntos de Expendio). Si en el POS original la autorización ya venció, el duplicado sí pide autorizarse. Con **Cambiar operario** en el duplicado cambiás solo el operario del duplicado; el original conserva el suyo. Las autorizaciones provisorias de otro usuario no se pasan al duplicado. (Verificado contra el código 2026-11-14; PENDIENTE probarlo en pantalla.)

**En la app instalada (corregido 2026-11-20):** ahí el original y el duplicado comparten la misma ventana y se pasa de uno a otro con **Ir al duplicado** / **Ir al original**. Antes, en cada cambio, el POS al que volvías pedía otra vez la identificación del operario. Ahora cada uno conserva su operario mientras siga abierto. Cuando terminás la venta en el duplicado y volvés solo al original, el duplicado se descarta y suelta su operario: el próximo duplicado vuelve a heredarlo del original. (Probado en un WebCore local con una cuenta de producción de prueba, simulando la app instalada; PENDIENTE probarlo en la app instalada real.)

### Egreso de caja (F7)
Tipo, descripción, contador de billetes y detalle. Al guardar aparece el comprobante (cerrar sin imprimir, ticket, PDF o mail) y, al terminar, **el POS queda listo para la próxima venta**: con F7 no se abre Mis actividades (sí se abre si el egreso se carga con el botón **Nuevo egreso** desde Mis actividades).

![Video: registrar un egreso de caja con el contador de billetes](media:Ventas.POS/tutorial-egreso.mp4)

### Corregir y bonificar los productos del carrito
Cambiar la cantidad (C), eliminar una línea (F4 y E), el descuento a toda la venta al cobrar (/), bonificar por precio (B) y por porcentaje (/ /), y aplicar el mismo porcentaje a todos los productos.

![Video: cantidad, eliminar y bonificaciones de los renglones del carrito](media:Ventas.POS/tutorial-lineas.mp4)

### Mis ventas: revisar, reimprimir y corregir una venta
Mis ventas (F6), el panel desplegado, el detalle con **Factura / Imprimir** (reimprimir el ticket), **Modificar venta** (cambiar una cantidad y guardar manteniendo la forma de pago con Enter) y **Cambiar forma de pago** (de efectivo a cuenta corriente), con las reglas de quién puede modificar.

![Video: Mis ventas, reimprimir, modificar una venta y cambiar su forma de pago](media:Ventas.POS/tutorial-misventas.mp4)

### Recuperar una venta sin guardar
Qué pasa si se corta la luz o se cierra el navegador antes de cobrar: la venta vuelve sola en la misma computadora; si no, se recupera desde la campana o desde F1 → **Ver ventas sin guardar**.

![Video: recuperar una venta que quedó sin guardar](media:Ventas.POS/tutorial-borradores.mp4)

### Mi cierre de caja (F6)
El conteo de cierre del cajero: F6 → Mi cierre, el contador de billetes, guardar e imprimir el ticket del conteo, y cómo corregirlo («Actualizar mi cierre»).

![Video: cargar el cierre de caja con el contador de billetes](media:Ventas.POS/tutorial-cierre.mp4)

### Cobrar los expendios de Punto de Expendio (AvPag)
AvPag, buscar por número y Enter, Cargar en la fila, el filtro Persona para un presupuesto de días atrás, Cargar todos y Quitar expendios, y el cobro.

![Video: cobrar en la caja los expendios de Punto de Expendio](media:Ventas.POS/tutorial-expendios.mp4)

### Factura con débito, crédito, QR o transferencia
La factura electrónica que se abre sola al cobrar con débito: registrarla con Alt+R, la opción de cerrar sin facturar y el ticket de la factura.

PENDIENTE: este video dice los números de antes del 2026-12-27 en **Venta completada**; valen los de la tabla de arriba.

![Video: la factura electrónica que se abre al cobrar con débito](media:Ventas.POS/tutorial-factura.mp4)

### Vender sin conexión
La PC lista para vender sin conexión, el corte de internet con la banda roja, **Seguir vendiendo sin conexión** con la venta en curso, cargar y cobrar en efectivo, el ticket, la lista de ventas pendientes de subir y la vuelta sola al POS normal cuando vuelve internet. Más detalle en la sección «Vender sin conexión», más abajo.

![Video: vender sin conexión y volver al punto de venta normal](media:Ventas.POS/tutorial-sinconexion.mp4)

### Cargas desde el POS
El menú Cargas, un ingreso de stock dentro del POS, Minimizar y el botón amarillo «en curso», Guardar, la lista «Cargado desde que abriste la caja», ver el registro en solo lectura con Modificar, el aviso amarillo de cantidad repetida y Descartar. Más detalle en la sección «Cargas desde el POS», más abajo.

![Video: cargas de stock, movimientos y elaborados desde el punto de venta](media:Ventas.POS/tutorial-cargas.mp4)

### Compra a un proveedor (F5)
F5 abre la compra en su propia ventana, el proveedor con F9, el número de remito, Cuenta corriente, los productos con Enter, el total, Minimizar y el botón amarillo «Compra en curso», una compra a la vez, Guardar compra, la compra en Mis actividades (F6) con Modificar y Descartar.

![Video: cargar una compra a un proveedor desde el punto de venta](media:Ventas.POS/tutorial-compra.mp4)

Voz: Piper, voz «daniela» (es_AR) de rhasspy/piper-voices, entrenada con el corpus OpenSLR 61 (licencia CC BY-SA 4.0).

## Notas
- Solo el ticket del post-venta ofrece el saldo. La **reimpresión desde el historial**, el **PDF** y el **email** no lo incluyen.
- El ticket facturado (con CAE) también lo admite: el saldo va después del total fiscal y antes de los datos fiscales.
- PENDIENTE: el resto de la pantalla (carrito, forma de pago, caja, borradores) no se documentó en esta revisión.

## Como aplicación instalada (desde 2026-11-17)
- Se instala desde **Configuración → Utilidades → Aplicaciones con ícono propio**, marcando **Punto de venta** (ver [Utilidades](ayuda:pantalla/Home.Utilidades)). Queda con el nombre **Punto de venta**, su propio ícono y su propia ventana.
- Abre directo en el POS, sin ir por Inicio. Los enlaces a otras secciones del sistema no funcionan en esta ventana: muestran «No disponible en esta ventana».
- El botón **Cerrar** (arriba, en la app instalada) y cancelar la apertura de caja **cierran la ventana** en lugar de ir a Inicio. Si hay una venta en curso, el navegador pregunta antes de cerrar. Ver una venta o cobrar siguen funcionando dentro de la ventana.
- **Elección de operador (cuenta de producción, desde 2026-11-21):** el cartel «Autorizate para operar este Punto de Venta» **no se puede cerrar**: no tiene X ni «Cancelar», y si se cerrara por algún motivo se vuelve a abrir solo. Así la pantalla nunca queda en blanco ni hace falta F5. Para salir, cerrá la ventana con la X de arriba a la derecha; también está el enlace **Ir a Inicio** abajo a la izquierda (ver «Sucursal siempre a la vista»). «Cambiar operario» sigue con su «Cancelar».
- **Orden de la lista de operadores (desde 2026-12-08):** arriba aparecen los últimos que se autorizaron en esta PC, el más reciente primero; el resto, alfabético. Ver [los últimos de esta PC aparecen primero](ayuda:concepto/elegir-usuario-ultimos-primero).
- **Sin menú solo en las apps de Utilidades:** únicamente las apps instaladas desde **Utilidades** abren sin menú lateral. Si usás la app general **CarniSys** (o una pestaña del navegador) y entrás a esta pantalla, el **menú se ve** y los enlaces funcionan; la ventana de **Abrir en ventana** sí va sin menú. Si instalaste esta app antes del 2026-11-17, **desinstalala y reinstalala desde Utilidades** para que tome esta regla (Stock, Movimientos y Elaborados ya la traían).
- **Cerrar sesión y volver a ingresar (desde 2026-11-21):** si cerrás sesión dentro de la app (o se cierra por inactividad), al volver a ingresar en esa misma ventana entrás de nuevo al **POS**, no a Inicio. Con la cuenta de producción aparece directo la elección de operador.
- PENDIENTE: no se probó la instalación real en producción ni el uso de **Duplicar POS** dentro de la app instalada.

## Compra en curso (F5, desde 2026-11-17)
La compra del POS no se cierra por accidente: se **minimiza** y el botón amarillo **Compra en curso** (arriba, junto a la campana) la recupera. Solo se puede cargar una compra a la vez. Terminar una venta con la compra minimizada ya no la pierde (ver «Después de cobrar»). Detalle en [Compras.Editar](ayuda:pantalla/Compras.Editar). Hay un video de ejemplo más arriba, en «Videos tutoriales».
- **El proveedor no toca la venta (corregido el 2026-12-08):** elegir el proveedor con **F9** dentro de la compra ya no cambia el cliente de la venta en curso. Antes, la venta quedaba a nombre del proveedor: si cobraste una venta justo después de cargar una compra, revisá a nombre de quién quedó.

## Cargas desde el POS (desde 2026-11-18)
El botón **Cargas** de la barra de arriba (junto a la campana) abre, **sin salir de la caja**, una carga de Stock (**ingreso, egreso, pesaje de cortes, ajuste**), de **Movimientos** o de **Elaborados** (**nuevo elaborado, ingreso rápido**). Cada una es la pantalla de siempre, dentro de una ventana del POS, sin el menú lateral. Solo aparece con el POS operativo (caja abierta u «operar sin caja») y no al modificar una venta. Hay un video de ejemplo más arriba, en «Videos tutoriales».
- **No se cierra por accidente:** tocar afuera o Esc no hace nada. Se **Minimiza** (queda un botón amarillo «<carga> en curso» en la barra, que la trae de vuelta con lo cargado) o se **Descarta** (con confirmación; se pierde lo cargado).
- **Vender mientras tanto:** con una carga minimizada podés cobrar ventas; al pasar a la venta nueva la carga sigue abierta (desde 2026-11-25, ver «Después de cobrar»).
- **Una de cada tipo a la vez.** Se pueden tener, por ejemplo, un ingreso de stock y un movimiento abiertos a la vez, cada uno con su botón. Tocar un tipo ya en curso vuelve a él.
- **Al guardar** la ventana se cierra sola, aparece un aviso («Movimiento guardado») y la lista se actualiza.
- **Cargado desde que abriste la caja:** abajo del menú se lista lo que **vos** cargaste desde la apertura de tu caja (hora, tipo y resumen: «3 productos · 48,500 kg»). Tocar una fila (o el **ojo**) abre **ese registro** en la misma ventana, en **solo lectura**, con el botón **Modificar** de su pantalla (igual que desde el listado del módulo). Cada tipo tiene su ícono de color. Con «operar sin caja» no hay apertura: dice **«Cargado hoy»**. Se ve también lo cargado fuera del POS. Sirve para verificar que no cargaste dos veces lo mismo.
- **Aviso de posible duplicado (cambió 2026-11-19):** arriba de la pantalla aparece una franja amarilla («Ya cargaste un ingreso de stock **con la misma cantidad** a las 10:42…») **solo cuando lo que estás cargando tiene los mismos kilos que una carga del mismo tipo de esa lista**. Antes salía apenas abrías un tipo que ya figuraba, aunque cargaras otra cosa, y confundía. Se actualiza solo mientras cargás (cada segundo): aparece si la cantidad llega a coincidir y se va si cambia. Compara la suma de kilos de las líneas (en los elaborados, el total de la fórmula o de lo a producir); no compara el producto. Avisa, no bloquea.
- **Sin permiso:** si el usuario de la caja no tiene el permiso de esa pantalla, se ofrece **«Autorizar con otro usuario»**: otro usuario que sí lo tenga pone su usuario y clave y la carga se abre. Vale solo para ese tipo, para una carga **nueva** y hasta guardarla o descartarla (queda registrado en la auditoría de autorizaciones). El **ajuste de stock** lo puede autorizar solo un **administrador**.
- La carga queda a nombre de quien opera la caja (con la cuenta de producción, el operador elegido en el POS).
- Con SQL Server (no es la base oficial) el menú funciona pero **no muestra la lista** de lo cargado.
- PENDIENTE: no se probó con balanza real, con el bloqueo por inactividad activado ni con una caja abierta (solo «operar sin caja»), ni el paso de autorizar con otro usuario en el navegador.

### Modificar lo cargado, botón «Inicio» y aviso al salir (desde 2026-11-19)
- **Modificar:** en «Cargado desde que abriste la caja», tocá la fila o el **ojo**: se abre ese registro (ingreso, egreso, pesaje, movimiento, elaborado…) dentro del POS, en solo lectura, y con **Modificar** lo cambiás y guardás. Se puede hacer aunque tu usuario no tenga el permiso de modificar de ese módulo, **siempre que lo hayas cargado vos desde que abriste tu caja** (o hoy, con «operar sin caja»). **Eliminar** y el **ajuste de stock** no entran en esto (el ajuste es solo de administradores). Un registro abierto es una carga más: se minimiza, queda su botón «… en curso» y se descarta sin borrar el registro.
- **Botón de salida:** se llama **Inicio** (ícono de casa) y abre la pantalla de Inicio **en otra pestaña**, sin cerrar el POS (desde 2026-11-20). En la **app instalada del POS** dice **Cerrar** y cierra la ventana. Al modificar una venta dice **Volver**.
- **Aviso al salir:** si tenés cargas abiertas o una compra sin guardar, antes de salir avisa nombrándolas («Tenés sin guardar: Movimiento #1008777, Compra. Si salís se pierden.») con **Salir igual** / **Seguir en el POS**. Una venta en curso sigue pidiendo **Cancelar Venta**.

## Balanza y la tecla * (2026-11-19)
- **Sin balanza conectada, `*` deja el campo de cantidad vacío.** Si ya habías tipeado un valor a mano (por ejemplo 1,5) y apretás `*` para leer la balanza, aparece el aviso de que no hay balanza y la cantidad queda **vacía**: así un Enter distraído no guarda el valor viejo.
- **Al desactivar la balanza** (`*` otra vez o destildar el icono) mientras se estaba leyendo, la cantidad también se **vacía**.
- **Si la balanza se desconecta sola** con la lectura activa (y solo si en algún momento desde que se abrió la pantalla se había leído la balanza), la pantalla pasa a carga manual, vacía la cantidad y avisa «Se perdió la conexión con la balanza…». Espera dos chequeos seguidos sin conexión (aprox. 1 s) para no cortar por una falla momentánea.
- Detalle técnico y motivo: `docs/DECISIONS.md` (2026-11-19, tecla * de la balanza). Verificado solo por lectura de código; PENDIENTE probarlo con una balanza real.

## Peso siempre actualizado de la balanza (2026-11-20)
- El POS ya leía la balanza todo el tiempo desde que se abre; lo que cambia es qué pasa cuando la balanza **deja de mandar pesos nuevos** (abajo).
- **Cantidad muestra solo un peso fresco.** Si la balanza deja de mandar pesos nuevos (agente de balanza trabado o que no responde, cable flojo), en aprox. 1,5 s el campo **se vacía** y el estado de la balanza dice *«Lectura congelada (sin peso nuevo)»* o *«Agente no detectado»*; enseguida se pasa a carga manual con el aviso *«Se perdió la conexión con la balanza…»*. Nunca queda a la vista un peso viejo.
- **Enter (o Agregar) con la balanza activa** agrega la cantidad que muestra el campo, que con la balanza activa es siempre la última lectura fresca. **No agrega** y avisa si: no hay lectura fresca (*«Esperando lectura de la balanza…»*), el peso está **inestable** (*«Peso inestable, espere y presione Enter»*, debajo de Cantidad) o la balanza marca cero.
- En el POS el peso inestable ya se rechazaba (ver «Peso inestable de la balanza»); lo nuevo es que sin lectura fresca tampoco agrega (antes, si el agente no respondía, aceptaba lo que hubiera en Cantidad).
- Si vuelve a pasar que el peso no se actualiza, ver `docs/07-operacion-y-soporte/incidencias-frecuentes.md` (2026-11-20). Detalle técnico: `docs/DECISIONS.md` (2026-11-20, «Balanza: lectura vigente»).
- Verificado el 2026-11-20 en la pantalla real con un agente de balanza simulado (peso que cambia, lectura congelada, agente colgado, peso inestable). PENDIENTE: probarlo con una balanza real.

## Leer el código con la cámara (2026-11-20)
El recuadro de la cámara es más alto (120 px) y muestra el **centro** de la imagen, que es lo que se lee; el celular además aplica un zoom moderado si lo permite. **No cambia** la pausa: el mismo código no se vuelve a cargar antes de 2 s, y el alta rápida de un producto nuevo solo se ofrece con la segunda lectura igual. Detalle y consejos: concepto «Leer códigos de barra con la cámara del celular» (`conceptos/lectura-codigo-barra-camara.md`).

### Código que no existe (desde 2026-11-26)
1. Con la primera lectura la pantalla solo avisa que no lo encontró.
2. Si la cámara sigue apuntando al **mismo** código (unos 2 s, hasta que lo lee otra vez), pregunta **«¿Desea darlo de alta?»**. Dos lecturas de códigos distintos no lo preguntan.
3. Mientras está la pregunta, o el formulario de alta, la cámara **no cambia el código**: se ignora todo lo que lea.
4. Para soltarlo: **No** (o **Cancelar** en el formulario), **Limpiar** debajo de la cámara (equivale a «No» y además vacía el código) o completar el alta con **Sí**.
5. Después de «No», ese mismo código no se vuelve a preguntar durante 5 s.

Escribiendo con el teclado o leyendo con la pistola, cargar otro código con la pregunta a la vista cuenta como «No» (sin cambios).

**Desde 2026-12-22, el alta solo se ofrece si el código es un número entero** (solo dígitos). Con punto, coma, letras o signos (ej. `1.5`) la pantalla solo avisa que no lo encontró.

- **Aviso «Salir sin guardar» (desde 2026-11-20):** el foco arranca en «No, quedarme» con borde marcado; Enter solo activa el botón con foco y las flechas pasan a «Sí, salir». Ver [aviso «Salir sin guardar»](ayuda:concepto/aviso-salir-sin-guardar).

## Desplazarse en el celular (2026-11-26)
En el celular, deslizá el dedo hacia arriba o hacia abajo para ver el resto de la pantalla. Deslizar hacia abajo estando al principio no recarga el punto de venta. PENDIENTE: probarlo en un celular real.

## Vender sin conexión (desde 2026-11-26; reglas actuales desde 2026-11-27)
Si se corta internet (o el servidor no responde), el punto de venta sigue vendiendo y las ventas se cargan solas cuando vuelve la conexión. Está habilitado en todas las sucursales. Hay un video de ejemplo más arriba, en «Videos tutoriales».

**Antes del corte (con internet):**
- Alcanza con que **alguien inicie sesión** en la PC (en cualquier pantalla): quedan guardados productos, precios y usuarios de la empresa. No hace falta que la PC sea un dispositivo autorizado.
- El permiso dura **15 días** desde la última vez que se usó el sistema con sesión en esa PC; cada inicio de sesión lo renueva.
- Los **administradores** solo pueden entrar sin conexión en las PC donde ellos mismos iniciaron sesión.
- En el POS, panel derecho debajo de «Conexión balanza», se ve si la PC está lista y de cuándo son los precios. Se actualizan solos cada pocos minutos mientras haya una pantalla abierta.

**Cuando se corta:**
- Aparece una banda roja **SIN CONEXIÓN** (con el logo de CARNISYS a la izquierda) con la causa probable. Tocá **Seguir vendiendo sin conexión**. Si la PC se prende sin internet, abrir el POS (por su dirección o su ícono) ya muestra el modo sin conexión. Desde 2026-12-25, si no hay conexión al abrir **cualquier pantalla que no sea el POS** (Inicio, Login, Stock, Compras… por ejemplo desde la **app CarniSys instalada**, o una dirección guardada), no te manda directo a una pantalla de venta: muestra, con el logo de CARNISYS, **«No se pudo conectar con el servidor»**, reintenta sola cada 3 s, dice la causa probable (la PC sin red, sin internet o el servidor sin responder; la de «sin internet» requiere `PosOffline:UrlChequeoInternet`) y ofrece **Reintentar ahora** y **Vender sin conexión** (se destaca a los 20 s). Apenas vuelve la conexión, abre sola lo que ibas a abrir. Es la misma pantalla en cualquier dirección de la app. **Si ya estás en cualquier otra pantalla** (no el POS) y se corta, no te saca de ahí: aparece una banda roja arriba con la causa y los botones **Reintentar ahora** y **Recargar la página** (recargar con el corte vigente pide confirmación, porque se pierde lo no guardado; la banda comprueba la conexión cada 2 s y se pone verde apenas vuelve), **se frena el guardado** (para no perder lo que escribiste) y cuando vuelve avisa «Volvió la conexión. Ya podés guardar». Guardados que se hacen sin recargar la página (en segundo plano) no se frenan: si falla uno, esa pantalla muestra su propio error.
- **La venta que estabas armando pasa con vos** (desde 2026-11-27): los productos, cantidades y pesos siguen en la pantalla sin conexión. Si tenía algo que sin conexión no existe (un cliente que no es Consumidor Final, descuentos, precios del cliente, Cta. Cte. o productos sin precio guardado en la PC) avisa antes con el total nuevo y elegís **Pasarla igual** o **Empezar de cero**. Si al tocar **Finalizar** el servidor no responde, el error trae el botón **Seguir sin conexión con esta venta**. Si en realidad esa venta ya se había guardado, al subirla no se duplica, **siempre que no le agregues ni quites productos**; si la cambiás se carga como una venta nueva: revisá en Mis ventas que la anterior no haya quedado cargada también.
- **Quién vende:** si estabas operando en esa misma ventana, **seguís vos** sin volver a ingresar. En una ventana nueva, con el navegador recién abierto o después de **Salir**, tocá tu nombre e ingresá tu **contraseña** (o tu PIN). Cinco errores bloquean a ese usuario 5 minutos en esa PC. Los nombres aparecen con los últimos que entraron en esa PC primero, el mismo orden que en el POS con conexión (desde 2026-12-08; ver [los últimos de esta PC aparecen primero](ayuda:concepto/elegir-usuario-ultimos-primero)).
- **Precios viejos:** si tienen más de un día aparece un aviso rojo arriba. Se puede vender igual.
- **Caja:** si la PC sabe que tenés la caja abierta, se sigue con esa. Si no, **Abrir caja sin conexión** con el monto inicial; si ya tenías una abierta en el sistema, al subir se usa esa.
- **Vender con el teclado, igual que el POS normal:** Código + **Enter** pasa a Cantidad. Si es pesable y la balanza está activa, Cantidad muestra el peso y no se escribe (con peso inestable no agrega); si es por unidad, se escribe la cantidad (arranca en 1). **Enter** agrega y vuelve a Código. Un código escaneado o una etiqueta de balanza se agregan directo. **Buscar (F10)** por nombre. Solo **Consumidor Final**, sin descuentos.
- **Comentario de la venta (desde 2026-12-01):** botón **Comentario (F3)** junto a Buscar. Se escribe hasta 200 caracteres (**Ctrl+Enter** guarda, **Esc** cierra sin guardar) y queda debajo de la tabla. Se guarda con la venta y se ve en Mis ventas al subirla; en la lista de ventas sin conexión la fila lleva un 💬 con el texto.
- **Quitar un producto:** pregunta «¿Eliminar el producto?» (**Enter** = Sí, **N** = No). La línea **queda tachada** y marcada «Anulada»: no suma al total y queda registrada en la venta (al subir se ve la línea y su anulación, igual que en el POS normal). Si todos los productos están anulados no se puede cobrar.
- **Balanza:** con ***** o tocando su recuadro se desactiva y los pesables se cargan a mano; otra vez ***** la vuelve a leer. Si la balanza no responde, el recuadro dice «Balanza no conectada» y se carga a mano.
- **Subtotal y total en vivo:** mientras escribís la cantidad (o se mueve la balanza) se ve el **Subtotal** del producto, y el **total de la venta ya lo suma** («incluye … todavía sin agregar»), así sabés cuánto le sale al cliente.
- **No se cobra con algo en Código:** si apretás **Fin** con un producto leído sin agregar o un código a medio escribir, aparece un aviso rojo «No se puede finalizar la venta…»; **Enter** lo agrega o **Esc** lo borra, y el aviso pasa a verde «Ahora sí podés finalizar la venta».
- **Cobrar:** **Fin** lleva a «Cobrar con»: **1** Efectivo, **2** Débito, **3** Crédito, **4** Cta. Cte. (se ve pero no se puede usar), **5** QR, **6** Transferencia, **7** o **+** Pago mixto. La elegida queda resaltada. Efectivo pide «Paga con» y muestra el vuelto; pago mixto, la parte en efectivo y con qué va el resto. **Enter** registra la venta y **Esc** vuelve a Código. Confirmá el cobro con el posnet o el celular antes de registrar.
- Al registrar la venta (ya queda guardada en la PC) aparece el aviso **Venta registrada** y **pregunta si se imprime el ticket** (desde 2026-12-19; antes salía solo): **2 Imprimir ticket** (también **Enter**, que es el foco por defecto), **3 PDF** (abre en otra pestaña el comprobante de la venta, armado en la PC porque sin conexión todavía no tiene número del sistema; si el navegador bloquea la pestaña, lo descarga) o **1 No imprimir** (también **Esc**; el clic fuera del aviso no decide). Después vuelve solo a Código para seguir vendiendo. El ticket es un **X** como el de siempre, con número `OFF-…` (desde 2026-11-28 sin las leyendas «VENTA SIN CONEXION» ni «Se carga al volver la conexion»). Si se elige **No imprimir**, el comprobante se saca después desde la lista de abajo (botones **Imprimir** y **PDF** de cada venta). **No hay factura sin conexión**: las que la pedían quedan *para facturar* y se facturan desde Mis ventas.
- Abajo, **Ventas sin conexión en esta PC**: todas, de la más reciente a la más antigua, con su estado (*Pendiente de subir*, *Subida* o *Revisar*). Las ya subidas quedan 7 días. Cada venta cobrada tiene los botones **Imprimir** (el ticket, otra vez) y **PDF** (desde 2026-12-19); las aperturas de caja, las ventas canceladas y las hechas antes de esa fecha no los tienen. Impresión: con el **agente de impresión** de CarniSys funcionando en la PC y una impresora elegida, el ticket sale **directo, sin vista previa** (igual que en el POS con conexión); si el agente no está instalado, no está corriendo o falla, se abre la **vista previa del navegador**. **Descargar respaldo** baja un archivo con las que faltan subir. **Cancelar venta** (antes «Vaciar venta») anula todos los productos y guarda la venta con total $ 0,00; no imprime ticket y avisa «Venta cancelada registrada».

**Si una venta sin conexión queda sin terminar (desde 2026-12-25):**
- Al volver a entrar aparece **Venta sin terminar**, con la hora, la cantidad de productos y el total. Hay que elegir **Continuar** o **Cancelar venta** (se guarda anulada, en $ 0,00); hasta elegir no se puede empezar otra.
- Si nadie la termina, o entra otro vendedor en esa PC, cuando vuelve internet **se registra sola**: queda en **F1 → Ver ventas sin guardar** con la marca «sin conexión», y ya no en la pantalla sin conexión de esa PC. Desde ahí se puede cargar al carrito y cobrar, o descartar.
- El **administrador** recibe en la campana «Venta sin conexión sin terminar». El detalle muestra los productos, los anulados y lo que pasó en la PC, con su hora.
- Si se quitaron **todos** los productos y se abandonó la venta, el administrador recibe en la campana «Venta sin conexión con todo quitado», con cuántos productos eran y por cuánta plata. No aparece en **Ver ventas sin guardar**, porque no hay nada para cobrar. En el POS normal, una venta vaciada no avisa.
- No queda registro de la venta si se borran los datos del navegador antes de que vuelva internet, ni en los servidores con SQL Server.

**Si se borran los datos del navegador (desde 2026-12-26, solo con base Postgres):** las ventas sin subir se pierden, pero el **administrador** se entera por la campana:
- **«Una PC perdió los datos del POS»:** es la misma PC. Dice cuándo se la vio por última vez, cuándo volvió y quién la usaba.
- **«PC nueva en el POS, y otra que no volvió»:** apareció una PC o navegador nuevo y otro que se usaba lleva un día sin aparecer. Puede ser un simple cambio de PC. Si la otra vuelve, el aviso se cierra solo.
- El sistema no sabe qué se vendió en ese rato: hay que controlarlo con el arqueo. El cierre de caja muestra el tiempo sin conexión (ver [Cajas abiertas](Cajas.CajasAbiertas.md)).
- Para que reconozca la PC aunque se borre todo, tiene que estar autorizada con el agente de impresión.

**Si venció el permiso o la fecha de la PC está mal:** la pantalla no deja vender y lo explica. Con internet, iniciando sesión se reactiva. Las ventas pendientes **no se borran**.

**Cuando vuelve la conexión:**
- No te saca de la venta: terminá de cobrarla sin conexión (se sube a los pocos segundos). Con una venta a medio cargar, **Volver al POS normal** pide terminarla o cancelarla antes.
- **Aviso al cerrar (desde 2026-12-25):** si cerrás la ventana o recargás con una venta en curso (aunque solo tenga líneas anuladas) o con una ventana abierta, el navegador pregunta antes de cerrar, igual que el POS normal. Con la venta vacía cierra sin preguntar; la venta en curso queda guardada en la PC.
- **Vuelve sola (desde 2026-12-01):** si no hay una venta en curso, ningún aviso abierto y nada escrito, la barra de arriba dice «Volviendo al POS normal en 5 s…». **Quedarme** (o cualquier tecla) lo cancela. Con una venta en curso espera a que la termines o canceles. Si el POS normal tarda en cargar y vuelve a caer en esta pantalla, no repite solo durante un minuto: tocá **Volver al POS normal**.
- También podés tocar **Volver al POS normal** e iniciá sesión si te lo pide. Sube primero las aperturas de caja y después las ventas. **Las puede subir cualquier usuario de la sucursal**; cada venta queda a nombre de quien vendió, con su fecha y hora.
- Si quien vendió ya no está habilitado (dado de baja, bloqueado o sin permiso), la venta **entra igual** y se avisa al administrador.
- Si una venta llega con su caja ya cerrada, entra en esa caja marcada **llegó tarde**. Si el precio cobrado no es el de lista, queda marcada. Lo que no se puede grabar (por ejemplo, un producto que ya no existe, o ventas de más de 20 días) queda en la PC como **REVISAR**.
- Al cerrar la caja se avisa cuántas ventas fueron sin conexión. Ver [Cajas abiertas](Cajas.CajasAbiertas.md).

**PC usada por más de una empresa:** la PC guarda los usuarios de la **última empresa y sucursal** que inició sesión con internet; sin conexión el ingreso muestra solo esos.

PENDIENTE: probado en una copia local, no en un corte de internet real ni en un celular; el comentario, las anulaciones, Cancelar venta y la vuelta automática se probaron en una copia local con Postgres (2026-12-01) y la grabación también en SQL Server local, no en un SM/SL real ni con balanza o impresora reales; en Servidor SM y San Lorenzo no funciona hasta tener un certificado HTTPS válido. Mis ventas todavía no marca las ventas hechas sin conexión. El paso de la venta en curso desde el POS normal (banda de corte y error de Finalizar) se probó de punta a punta en una copia local con el servidor detenido (2026-11-27).

## En el celular
- **Ventana Expendios, hora de las fechas (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Es la ventana **Expendios**; los filtros avanzados se abren solos para mostrar el aviso.
