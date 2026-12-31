---
pantalla: Cajas.CajasAbiertas
titulo: Cajas abiertas y cierre de caja
rol: admin
modulo: Caja
orden: 2
permiso: Caja.CerrarCaja (cerrar cajas y ver el historial; sin el permiso se pide usuario y clave de quien lo tiene, valen 5 minutos) / Caja.CierresDeCaja (modificar un cierre ya hecho)
revisada: 2026-12-31
---
## Para qué sirve
Ver las **cajas que están abiertas** (una por cajero), **cerrarlas** y consultar el **historial de cierres**. Quien cierra la caja es el encargado: confirma el efectivo que entrega el cajero y el sistema calcula la diferencia.

## Filtros
- En la **computadora** (pantalla de 1200 px o más) **Sucursal**, **Fecha desde** y **Vendedor** (con su botón **Buscar**) van en **una sola fila**, y debajo el texto de estado (*Resultados actualizados.*). En una **ventana angosta con mouse** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %), desde el 2026-12-07, también van **compactos** en un renglón, con la etiqueta chica arriba de cada campo, y el texto de estado no se muestra: lo de arriba de las cajas pasa de unos 145 a unos 65 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular y la tablet se ven uno debajo del otro, como antes.
- Los campos y el botón **Buscar** de este bloque tienen el mismo tamaño compacto que el resto de las pantallas (antes se veían más grandes por un error de estilo que impedía aplicar el tamaño compacto).
- El buscador de **Vendedor** filtra mientras escribís; **Buscar** vuelve a consultar.

## Cómo se usa
1. Elegí sucursal y buscá al cajero si hace falta.
2. En la caja del cajero tocá **Cerrar**. Se abre **Cerrar Caja** con la caja inicial, las ventas y los egresos hasta ese momento.
3. Cargá **Caja Cierre** (el efectivo que hay en la caja) e **Importe Retirado**. Se calculan solos la **Diferencia** (verde hasta ±100, amarillo hasta ±300, rojo más allá) y **Queda en Caja**.
   **Los dos campos tienen que tener un número** (si no se retiró nada, poné `0` en Importe Retirado). Si alguno está vacío o no es un número, **Cerrar Caja** no guarda: avisa cuál es y deja el cursor ahí. El servidor lo controla también.
   Podés escribirlos con o sin punto de miles: `50000`, `50.000` y `50.000,00` son lo mismo. Los decimales van con coma.
4. Con el botón de flechas junto a **Fecha Cierre** (**Actualizar importes**) se vuelven a traer ventas, egresos y la fecha hasta ahora.
5. **Cerrar Caja** confirma. Si el cajero tiene ventas sin finalizar, el sistema avisa y hay que confirmar.
   Para salir sin cerrar la caja: **Cancelar**, la **X** o la tecla **Esc**. Un clic fuera de la ventana no la cierra, así no se pierde lo cargado.

## Si no tenés el permiso de cerrar caja (autorización temporal)
- Al tocar **Ventas**, **Actividad**, **Cerrar** o **Cambiar sucursal** se pide **usuario y clave** de alguien que sí tiene el permiso. La autorización **vale 5 minutos** desde que la clave es correcta (no se renueva sola con lo que hagas).
- Mientras está vigente aparece, en el encabezado de **Cajas abiertas**, **Autorizado por [nombre]**, el **tiempo que queda** (verde; rojo en el último minuto) y dos botones:
  - **Extender**: vuelve a pedir usuario y clave; si son correctos, el tiempo **arranca de nuevo en 5 minutos** (a nombre de quien puso la clave). Si cancelás, la autorización actual sigue su curso.
  - **Finalizar**: termina la autorización **ahora**; la próxima acción vuelve a pedir usuario y clave. Si el sistema no puede terminarla avisa y el contador sigue.
- Al llegar a 0:00 el contador desaparece solo. Si salís de la pantalla o la recargás, la autorización también se termina.
- Si ponés usuario y clave **correctos** pero esa persona **no tiene el permiso** de cerrar caja, el selector lo dice: *"[Nombre] no tiene permiso para cerrar caja. Elegí a un usuario que lo tenga."* (cuenta como un intento fallido). Con usuario o clave equivocados sigue diciendo *"Usuario o contraseña incorrectos."*
- Quien tiene el permiso de cerrar caja no ve el contador (no necesita autorización).

## Importe que cargó el cajero (conteo de cierre)
- El cajero puede contar su caja desde el POS (**Mis actividades → Mi cierre**, con el contador de billetes). Ese importe **no cierra la caja**: es una referencia para el encargado.
- Al abrir **Cerrar Caja**, si el cajero ya lo cargó, aparece bajo **Caja Cierre** como **Declarado por el cajero** (con fecha y hora) y el importe **entra solo en Caja Cierre**. **Usar** lo vuelve a poner; **ver billetes** muestra el detalle del contador.
- Si el cajero **todavía no cargó** su cierre aparece la etiqueta **El cajero no cargó su cierre** y Caja Cierre queda vacío para que lo cargues vos.
- **Actualizar importes** también trae lo que el cajero haya cargado o corregido mientras tenías el modal abierto. Pisa **Caja Cierre** solo si **vos no lo escribiste a mano**; si ya lo escribiste, queda tu valor y se avisa que es distinto al del cajero (el del cajero se ofrece con **Usar**).
- **Aviso si el cajero lo cambia con el modal abierto:** mientras tenés **Cerrar Caja** abierto, el sistema revisa cada 10 segundos si el cajero cargó o modificó su cierre. Si lo hizo, aparece un aviso amarillo (*"El cajero modificó su cierre de caja mientras tenías este modal abierto"*, con el importe nuevo y la hora) y el botón de **Actualizar importes** se resalta. Tocalo para traer el importe nuevo. Si la caja la cerró otro usuario mientras tanto, el aviso lo dice.
- Esta función solo está en las empresas con base Postgres; en las demás no se ve nada.

## Historial de cierres
- En la **computadora** la tabla tiene **9 columnas** en vez de 15: los datos relacionados comparten celda, uno arriba del otro (el de abajo en gris): **Cajero** (quién inició / quién cerró), **Horario** (inicio / cierre), **Caja inicial** / caja ini sig, **Ventas** / egresos de caja, **Caja cierre** / retirado, **Diferencia**, **Origen del cierre** / avisos y **Acciones**.
- La tabla está en un **marco con scroll propio** (alto máximo de unos tres cuartos de la pantalla): las barras de desplazamiento quedan siempre a la vista, el **encabezado queda fijo** al bajar y **Id** y **Acciones** quedan pegadas a los costados si la pantalla es angosta y hay que desplazarse de costado.
- Muestra cada cierre con sus importes y quién lo cerró. El origen del cierre (segunda línea de la última columna de datos, junto a los avisos) indica quién cargó el importe de **Caja cierre**:
  - **Ingresado por el cajero**: coincide con lo que contó el cajero.
  - **Modificado por el encargado**: el cajero declaró otro importe y el encargado cerró con uno distinto (al pasar el mouse se ve lo que declaró el cajero y el detalle de billetes).
  - **Cargado por el encargado**: el cajero no cargó su cierre.
- **Modificar** (solo con permiso de cierres de caja) abre el cierre ya hecho; ahí también se ve el origen del importe.
- Desde el 2026-12-26, en **Modificar** también se pueden corregir la **Caja Inicial** y la **Apertura** (fecha y hora). Al **cerrar** una caja abierta esos dos campos siguen de solo lectura.
  - **Caja Inicial:** la **Diferencia** se recalcula al escribir. No puede quedar vacía (si abrió sin efectivo, poné `0`).
  - **Apertura:** al cambiarla se vuelven a sumar las **Ventas** y los **Egresos** desde esa hora hasta el cierre, y aparece *«Ventas y egresos recalculados con esta apertura»*. Nada se guarda hasta tocar **Actualizar datos**.
  - Si la hora nueva es **más tarde**, lo que quedó antes de la apertura **deja de contar en esta caja**.
  - No deja poner una apertura igual o posterior al cierre, ni una que se superponga con otra caja del mismo cajero en esa sucursal: avisa cuál es y a qué hora cerró.
  - **Queda registrado** quién los cambió, cuándo y qué decían antes: al volver a abrir **Modificar** aparece, arriba, *«Se corrigió la caja inicial o la apertura de este cierre»* y en **ver detalle** el antes y el después. Solo en empresas con base Postgres. Los cambios de los otros importes (Caja Cierre, Importe Retirado) y de la observación no se registran.
- Si el encargado escribió exactamente el mismo importe que declaró el cajero, figura como **Ingresado por el cajero**.

## Observación del cierre
Desde el 2026-12-26, al cerrar una caja o al **Modificar** un cierre se puede dejar un comentario (por ejemplo, por qué falta plata).
- Prendé **Agregar observación**, debajo de *Importe Retirado*: aparece el cuadro de texto, de hasta **500 caracteres**. Apagado no ocupa lugar.
- Si el cierre ya tiene una observación, al modificarlo el interruptor aparece prendido con el texto. Si lo **apagás y guardás, la observación se borra**.
- En el **Historial**, los cierres con observación tienen el botón **Observación**: al tocarlo se despliega el texto debajo.
- Si se **reabre** la caja, la observación se quita junto con el resto del cierre (queda guardada en el registro de la reapertura).
- Solo en empresas con base Postgres: en Servidor SM y San Lorenzo el interruptor no aparece.

## Cambios en una caja después de cerrarla (aviso)
- Si después de cerrar una caja se **cargó o modificó** algo que cae dentro de ella (una venta, una compra del POS, un pago o cobro del POS, un egreso de caja), el sistema deja un **aviso en el cierre**: el cierre guardado (ventas, egresos y diferencia) puede quedar desactualizado.
- En el **Historial** la columna **Avisos** muestra **Modificada (N)** en rojo (al pasar el mouse se ve la última vez) y **Reabierta (N)** si la caja se reabrió.
- Al tocar **Modificar** en ese cierre aparece, arriba, el aviso con el resumen (por ejemplo "2 ventas, 1 pago") y **ver detalle**: quién lo hizo, cuándo y cómo cambió (monto o forma de pago antes → después).
- Quien hace el cambio ve antes una advertencia (*"Esta caja ya fue cerrada… el cierre va a quedar inconsistente"*) y tiene que confirmar. Si el cambio no toca montos (por ejemplo solo observaciones) se guarda igual y queda registrado.

## Venta con la fecha cambiada (aviso en la caja abierta)
Desde el 2026-12-03, al modificar una venta desde el POS se le puede cambiar la fecha a antes de que se abriera la caja (el administrador sin límite; un usuario con *POS - Ultimas Ventas*, hasta sus **Días editar**). Una venta cuenta en la caja donde cae su fecha, así que esa venta **sale** de la caja abierta (o **entra**, si se la trae a una fecha posterior a la apertura).
- Al abrir **Cerrar Caja** de esa caja aparece, arriba (en el mismo recuadro rojo de los avisos), **«A una venta se le cambió la fecha y salió de esta caja o entró en ella: el total de ventas ya lo refleja.»** (con más de uno: «Hubo N cambios de fecha de ventas…»; cuenta cambios, no ventas: la misma venta puede salir y volver).
- En **ver detalle**, una línea por cambio: cuándo, quién (el administrador también), la venta y las dos fechas, por ejemplo *«03/12/2026 10:20 – Juan: cambió la fecha de la venta #123: fecha 03/12/2026 09:40 → 25/11/2026 18:00, sale de esta caja (abierta el 03/12/2026 08:00)»*.
- No cuenta como **Modificada (N)** en el Historial: se registró con la caja abierta, no después de cerrarla.
- Si el cambio deja la venta dentro de la misma caja, no hay aviso. Si la lleva a una caja **ya cerrada**, esa caja muestra su aviso de siempre.
- **Solo en las empresas con base Postgres (VPS):** en Servidor SM y San Lorenzo (SQL Server) este aviso no se registra.
- Probado en la pantalla el 2026-12-03 (copia local): una venta llevada al 01/11 y vuelta a hoy dejó los dos avisos («sale» y «entra») en el modal **Cerrar Caja**, con el total de ventas correcto; guardar la venta sin cambiar la fecha no dejó aviso.

## El cajero modificó egresos (advertencia al cerrar)
Desde el 2026-11-10 el cajero puede modificar sus propios egresos de caja desde el POS (**Mis actividades**). Para que el encargado lo controle:
- Al abrir **Cerrar Caja**, si **el cajero** modificó algún egreso de esa caja aparece, arriba del formulario (donde salen los otros avisos), un recuadro amarillo: **«El cajero modificó N egresos de caja de esta caja.»** Revisá que no haya un error antes de cerrar.
- **ver detalle** despliega una línea por modificación: número, tipo y descripción del egreso, cuándo se cargó, cuándo y quién lo modificó, y **qué cambió antes → después** (monto, tipo, fecha, sucursal, descripción). Si un egreso se modificó dos veces, aparecen las dos. Si solo cambió el detalle o el conteo de billetes, lo dice así.
- Sale **siempre** que haya una modificación del cajero, sin importar cuánto tiempo pasó. Las correcciones que hizo **otro usuario** (por ejemplo un administrador) no la disparan.
- **Es solo una advertencia:** no impide cerrar. El botón de flechas (**Actualizar importes**) también la actualiza.
- Las modificaciones hechas **antes del 2026-11-10** no quedaron registradas y no aparecen. Las compras modificadas desde Compras no entran en este aviso.

## Ventas en curso al cerrar (¿espero o cierro?)
Al confirmar el cierre, si el cajero tiene una venta sin terminar aparece **«Hay ventas en curso»** (desde el 2026-11-11 con más datos para decidir):
- Por cada venta: cajero, total, cantidad de ítems, **cuándo la empezó** y su **última actividad** («hace 40 s»).
- **EN USO AHORA** (rojo): el cajero la está armando en este momento. Conviene **esperar** a que la termine; el botón dice **Esperar**.
- **Sin actividad** (gris): quedó abandonada (cerró el navegador, se cortó la luz…).
- **Cerrar igual:** queda registrado y se le avisa al administrador. El POS del cajero se corta solo (le avisa que la caja fue cerrada) y la venta queda **resguardada**: la retoma él al abrir caja de nuevo, o quien tome el turno desde **F1 → Ver ventas sin guardar** en el POS.
- Este aviso solo ve ventas **con productos cargados**. Si el cajero tiene el POS abierto y vacío, no sale; igual el POS se corta solo cuando le cierran la caja.

## Ventas hechas sin conexión (desde 2026-11-26)
Con el [POS sin conexión](Ventas.POS.md), al abrir **Cerrar Caja**:
- Un recuadro azul avisa cuántas ventas de esa caja **se hicieron sin conexión**, cuántas **llegaron con la caja ya cerrada**, cuántas **quedan para facturar** y si alguna tiene **precio distinto al de lista**. **ver detalle** lista cada una (número, hora de la venta y hora en que se subió). Es solo un aviso.
- El mismo recuadro azul dice (desde 2026-12-26) **cuánto tiempo estuvo sin conexión** el POS durante esa caja y **cuántas ventas entraron de ese rato**. Por ejemplo: «El POS estuvo sin conexión el 26/12 de 14:02 a 15:40 (1 h 38 min). Entraron 3 ventas de ese rato». Un rato largo sin ninguna venta, en un horario en que se vende, conviene preguntarlo.
- Si en ese tiempo **la PC perdió los datos guardados del POS** (alguien borró los datos del navegador), también lo dice, con el rato del que no hay información.
- No se cuentan los cortes de menos de un minuto ni el tiempo con la PC apagada o el POS cerrado. Es solo un aviso: no impide cerrar. Solo en empresas con base Postgres.
- Un recuadro rojo avisa si **en esta PC** quedan ventas de ese vendedor hechas sin conexión que **todavía no se subieron**. No deja cerrar hasta subirlas (iniciando sesión con internet en esa PC) o tildar **Cerrar igual**: esas ventas entran después en la caja por su fecha y quedan marcadas *llegó tarde*. Si el cierre se hace desde otra PC, este recuadro no puede saberlo.

## Reabrir la última caja de un usuario
- En el **Historial**, la última caja cerrada de cada usuario (en esa sucursal) tiene el botón **Reabrir** (solo con el permiso de modificar cierres de caja). **Solo se puede reabrir la última**: si el usuario ya abrió una caja nueva o tiene una abierta en esa sucursal, no se puede.
- Al tocarlo se muestra un resumen: hace cuánto se cerró, el **importe retirado** y lo que **queda en caja** del cierre que se deshace, y cuántas ventas, egresos y pagos de ese usuario hay **desde el cierre original** (al reabrir quedan dentro de la caja y se suman al próximo cierre). Hay que escribir el **motivo** (obligatorio).
- Al confirmar la caja vuelve a **Cajas abiertas** como cuando se abrió: se borran el cierre cargado (Caja Cierre, diferencia, importe retirado, queda en caja, totales) y **el conteo que había declarado el cajero**. Queda registrada la reapertura con todo lo que se deshizo.
- El vendedor puede **seguir vendiendo** al recargar el POS. Si el encargado ya retiró efectivo, al volver a cerrar la diferencia no lo tendrá en cuenta.
- Solo disponible en empresas con base Postgres.

## En el celular
- En pantallas angostas (celular) **Cajas abiertas** y el **Historial de cierres** se ven como **tarjetas**, una debajo de otra, en vez de tablas: no hace falta desplazarse de costado.
- Cada tarjeta de caja abierta tiene arriba al **vendedor**, después sucursal, inicio y caja inicial, y abajo los botones (**Ventas**, **Actividad**, **Cerrar** y, si hay varias sucursales, **Cambiar sucursal**).
- **Ventas** abre las ventas de esa caja en una ventana: tocá una venta para **desplegar** sus artículos y total a la izquierda y la forma de pago a la derecha (en dos columnas si hay lugar; y **Modificar venta** / **Cambiar forma de pago** si te corresponden); **Abrir detalle** abre el [detalle completo](ayuda:pantalla/Ventas.DetalleVenta) en la misma ventana.
- Cada tarjeta del historial dice **Caja #número** y muestra los mismos datos que las columnas de la tabla, de a dos por renglón. **Origen del cierre** y **Avisos** solo aparecen si tienen algo. Los botones (**Modificar**, **Reabrir**) quedan al pie.
- Si los botones no entran a lo ancho de la tarjeta (por ejemplo con el menú lateral abierto), los que sobran pasan al renglón de abajo. En la computadora la pantalla se ve igual que antes.

## Reglas y efectos
- El importe del cajero **no es un egreso**: no cambia el total de EgresosCaja ni la diferencia.
- El cajero puede corregir su conteo solo **mientras su caja siga abierta**; una vez cerrada queda como lo declaró.
- Si quien cierra **no tiene el permiso** y se pide usuario y clave de quien lo tiene, hay **5 intentos**: desde el 3.º el mensaje dice cuántos quedan y al 5.º se bloquea 5 minutos (cuenta regresiva en el selector). Ver [intentos de clave al autorizar](ayuda:concepto/intentos-de-clave-al-autorizar).
- **Actividades** de una caja abierta usa el mismo diseño que **Mis actividades** del POS (ver [Ventas.POS](ayuda:pantalla/Ventas.POS)): la tarjeta con el total la ven solo los administradores y la columna **Sucursal** aparece solo si hay movimientos de otra sucursal. En los **Pago Electronico**, **Venta #…** abre el detalle de la venta y la flecha de volver regresa a Actividades (desde 2026-12-31).
- **PENDIENTE:** documentar el cambio de sucursal de una caja y el botón Actividades de este modal.
- **PENDIENTE:** prueba manual en el navegador con sesión de este flujo (no verificado todavía).
- Diseño del Historial (9 columnas agrupadas, scroll propio, columnas fijas; 2026-11-04) verificado en el navegador con datos reales (1973 cierres) a 1366, 1024 y 820 px, en modo oscuro y en celular (375 px). **PENDIENTE:** el botón **Reabrir** y el aviso **Modificada** no se vieron en pantalla (no había cierres con esos datos a la vista).

Ver también: [Egresos de caja](ayuda:pantalla/Cajas.EgresosCaja), [mapa de configuraciones](ayuda:referencia/configuraciones)
