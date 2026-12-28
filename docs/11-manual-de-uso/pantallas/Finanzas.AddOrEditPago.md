---
pantalla: Finanzas.AddOrEditPago
titulo: Pago / Cobro
rol: usuario
modulo: Finanzas
orden: 1
permiso: fuera del POS, Cuentas corrientes en "Ver y modificar" (días y alcance de ese permiso). En el POS, POS - Ctas.Ctes Persona: el propio de hoy posterior a la apertura de tu caja. El administrador no tiene límites
revisada: 2026-12-27
---
## Para qué sirve
Registrar un **pago** (entregás dinero a una persona) o un **cobro** (recibís dinero de una persona) y dejar el movimiento en su cuenta corriente. Se abre desde la cuenta corriente de la persona (**Agregar Pago / Cobro**), desde el listado de Pagos o desde el POS.

## Cómo se usa
1. Elegí la operación: **Realizar un pago** (tecla **1**) o **Recibir un cobro** (tecla **2**). Hasta elegir, el resto del formulario está bloqueado.
2. Completá fecha, N° de recibo, forma de pago e importe. La sucursal viene por defecto la del usuario.
3. Tocá **Guardar** (Alt+Enter). Al guardar se abre una ventana para el comprobante (ver abajo).
4. Para **dejar la cuenta en cero**, en vez de los pasos 1 y 2 para la operación y el importe, activá el interruptor **Saldar cuenta** (ver abajo).
5. Un pago ya guardado se abre en **solo lectura** (fuera del POS): tocá **Modificar** para editarlo. **Volver**, si abriste el pago desde otra pantalla (por ejemplo el [Tablero diario](ayuda:pantalla/Home.Index)), te devuelve a esa pantalla (2026-12-27).

## Saldar cuenta
- Solo al cargar un pago o cobro **nuevo**. El interruptor está debajo de las tarjetas de operación y dice qué va a hacer: *Saldar cuenta — cobrar $ X* o *pagar $ X*.
- Al activarlo elige solo la operación según el saldo de la persona: **saldo negativo (la persona debe) = Cobro**; **saldo positivo (a favor de la persona) = Pago**. El **Importe** queda con el valor del saldo, y la operación y el importe quedan **bloqueados** (los atajos 1 y 2 y el botón de billetes tampoco los cambian). Fecha, recibo, forma de pago y observaciones se completan igual que siempre.
- Para pagar o cobrar **solo una parte**, dejá el interruptor apagado y cargá el importe a mano. Al apagarlo se desbloquea y el importe vuelve a 0.
- Aparece **deshabilitado** si la cuenta no tiene saldo (cero) y **no se puede usar con formas de pago con cheques** (el importe sale de los cheques); si lo tenías activo y cambiás a una forma con cheques, se apaga solo.
- No se ofrece en una cuenta corriente reservada que el usuario no puede ver (no se revela el saldo).
- Al guardar, el sistema **vuelve a calcular el saldo real**: si cambió desde que abriste la pantalla (por ejemplo otra caja registró una venta), el pago o cobro se guarda por el saldo actual y puede diferir de lo que viste. Si en el medio la cuenta quedó en cero, rechaza el guardado.

## Contador de billetes y conteo
- El botón de billetes junto al **Importe** (Alt+B) abre el contador. Al aceptar, el **total pasa al Importe** y el detalle del conteo (cuántos billetes de cada valor y las monedas) se guarda en el campo **Conteo de billetes**.
- **Conteo de billetes** es de **solo lectura**: no se escribe a mano, solo lo llena el contador, y **no se mezcla con Observaciones**. Cada vez que aceptás el contador el conteo se **reemplaza** por el nuevo (si el total es 0 queda vacío).
- **Limpiar contador** deja el conteo vacío (no toca el importe). Solo aparece cuando hay un conteo cargado; con el conteo vacío el campo se compacta a un renglón y el botón se oculta, para no ocupar altura.
- El botón de billetes se oculta si la forma de pago incluye cheques.
- Cancelar o cerrar el contador sin aceptar no cambia nada.

## Al guardar: comprobante
Se muestra una ventana con cinco opciones (teclas **1** a **5**; sin WhatsApp son cuatro):
1. **Cerrar sin imprimir.**
2. **Imprimir ticket térmico:** el ancho (**58 mm** u **80 mm**) se elige con los botones de al lado y se recuerda para la próxima vez.
3. **Generar PDF:** se abre el recibo en otra pestaña.
4. **Enviar por mail:** abre un formulario con el email de la persona (si lo tiene cargado), asunto y mensaje; el recibo se adjunta en PDF. **Cancelar** vuelve a las opciones.
5. **Enviar por WhatsApp** (desde el 2026-12-27): ver abajo.

El comprobante dice **Recibo de pago** o **Recibo de cobro** según la operación. En un **pago** la persona figura como quien **recibió** el dinero; en un **cobro**, como quien lo **entregó**. Las observaciones salen primero y, a continuación, el conteo de billetes si lo hay.

## Recibo de un pago ya guardado (desde el 2026-12-27)
Al abrir un pago o cobro guardado, el botón **Recibo** despliega: **Imprimir ticket** (con el ancho **58** u **80**, el mismo que se recuerda al guardar), **Ver PDF**, **Enviar por email** y **Enviar por WhatsApp**. Antes PDF y email eran botones sueltos y el ticket no estaba. **Esc** cierra el menú sin salir del pago.

**Enviar por WhatsApp** manda un mensaje con un link para bajar el recibo en PDF; **falta que toques enviar**. Los pasos y el número son los de [Detalle de venta](ayuda:pantalla/Ventas.DetalleVenta).
- El mensaje dice el número de recibo, el importe y la fecha, no el saldo. El recibo en PDF sí trae el saldo, igual que el del mail.
- El link vence a los 30 días y muestra el recibo **como estaba al enviarlo**: si modificás o eliminás el pago, anulá ese link. Los enviados se ven, y se anulan, en la misma ventana.
- Un pago **eliminado** no se puede enviar por WhatsApp. Tampoco aparece si el sistema usa SQL Server. PENDIENTE: no probado con un envío real.

## Campos
- **Sucursal, Fecha, N° Recibo, Forma de pago, Importe, Observaciones.** Con *Efectivo + Cheques* se carga además el efectivo y los cheques.
- **Importe:** se ve siempre en formato argentino: los puntos de miles se ponen solos y tanto la tecla **.** como la **,** escriben la coma de los centavos (por ejemplo, tipeás 1234.50 y queda 1.234,50). Funciona igual dentro y fuera del POS. El campo **Efectivo** del pago *Efectivo + Cheques* se comporta igual, y el Importe suma ese efectivo con los cheques sin perder los centavos.
- **Conteo de billetes** (solo lectura), descripto arriba; se ve al lado de Observaciones y ajusta su alto al contenido.
- **Sucursal:** dentro del POS no se elige: es siempre la de la caja del cajero y se muestra como texto bajo el nombre de la persona. Fuera del POS sí se puede elegir.
- **Cuenta de Producción en el POS:** si el formulario muestra *«La autorización del vendedor venció. Recargá el POS e ingresá de nuevo con tu usuario.»*, el servidor ya no recuerda quién es el operador de esa pestaña (se reinició el servidor, pasaron 20 minutos sin actividad o se recargó el POS). Tocá **Cambiar operario** (o recargá) y autorizate de nuevo con tu usuario y contraseña. Si en cambio dice *«Debe tener una caja abierta…»*, el operador es el correcto pero no tiene caja abierta en la sucursal.

## Reglas y efectos
- El pago genera su asiento en la cuenta corriente y, desde el POS, el egreso de caja correspondiente. El conteo de billetes se copia también a ese egreso.
- **Al modificar un pago o cobro que tiene egreso de caja** (el que se hizo desde el POS) y cambiar el importe, la forma de pago, la fecha o la sucursal, la caja registra un movimiento **ANULACION** (el egreso original con signo contrario) y un egreso nuevo con el valor actual, los dos en la caja original. Si solo cambiás observaciones o el conteo, se actualiza el mismo egreso. Vale tanto si lo abrís desde la cuenta corriente en el POS como desde Finanzas. Los pagos cargados desde Finanzas (sin egreso) no mueven caja.
- Los pagos guardados **antes** de este cambio conservan el texto del conteo dentro de Observaciones; no se migra.
- El ticket se imprime directo si el agente de impresión está instalado; si no, se abre el diálogo de impresión del navegador.
- **Pago de una caja ya cerrada:** si el pago o cobro se hizo desde el POS y su egreso de caja está en una caja que **ya fue cerrada**, al modificarlo (importe, forma de pago, fecha, sucursal o persona) o **eliminarlo** aparece el aviso *"Esta caja ya fue cerrada"* con el detalle y hay que confirmar. Esa caja queda marcada con un aviso de que se modificaron datos (ver [Cajas abiertas](ayuda:pantalla/Cajas.CajasAbiertas)). Al eliminar, el egreso opuesto se registra con la fecha de hoy en la caja actual de quien elimina, no en la caja original. Los pagos cargados desde Finanzas (sin egreso de caja) no entran en ningún cierre y no avisan.
- **Desde el POS** cargar un pago o cobro pide el permiso de edición de **POS - Ctas.Ctes Persona** del operador («No tenés permiso para cargar ni modificar pagos o cobros (POS - Ctas.Ctes Persona).»). El administrador no tiene estos límites. Si falta el permiso de edición, aparece **Autorizar con otro usuario** (al guardar, o en el botón del aviso) y, con la autorización, se sigue hasta guardar el pago o cerrar la ventana. Ver [POS](Ventas.POS.md).
- **Quién puede modificar o eliminar un pago o cobro ya guardado** (desde 2026-12-12), sea la persona de cuenta reservada o no:
  - **Cajero:** solo los que **cargó él**, con **fecha de hoy** y **posterior a la apertura de su caja actual**. La fecha nueva también tiene que cumplirlo. Con la cuenta de producción vale para el empleado autorizado. No pide otro permiso.
  - **Encargado:** con **Cuentas corrientes → Ver y modificar**, hasta los días de *Modifica hasta* (0 = solo hoy); con *Solo los suyos*, únicamente los que cargó él.
  - **Administrador:** cualquiera.
  - Si no puede, el pago se abre en solo lectura, sin **Modificar** ni **Eliminar**, con el aviso «Solo podés modificar o eliminar los pagos y cobros que cargaste vos, con fecha de hoy y posterior a la apertura de tu caja actual.».
- **Eliminar** pide un motivo, genera el asiento opuesto en la cuenta corriente y queda visible como ELIMINADO. **Cambiar la persona** exige además *Cuentas corrientes → Ver y modificar*.
- **PENDIENTE:** impresión física en la térmica y envío real de mail no verificados.

Ver también: [mapa de configuraciones](ayuda:referencia/configuraciones)

## Titular del pago (desde 2026-11-09; solo bases Postgres)
- Si la empresa tiene **2 o más titulares**, en un **pago a proveedor** aparece **Pagado a nombre de** (por defecto el titular principal). Sirve para la cuenta corriente del proveedor: se puede filtrar por titular y controlar lo pagado contra lo facturado (ver [Cuenta corriente de una persona](ayuda:pantalla/Finanzas.CtaCtePersona)).
- En un **cobro** el campo no aparece y no se guarda titular. Un titular deshabilitado solo se ve si es el del pago que se está mirando.
- El listado de pagos y cobros (Finanzas > Pagos) suma el filtro **Titular** y una columna con el titular de cada pago. Ver [Pagos y cobros](ayuda:pantalla/Finanzas.Pagos).

- **Aviso «Salir sin guardar» (desde 2026-11-20):** el foco arranca en «No, quedarme» con borde marcado; Enter solo activa el botón con foco y las flechas pasan a «Sí, salir». Ver [aviso «Salir sin guardar»](ayuda:concepto/aviso-salir-sin-guardar).

## Doble clic o Enter repetido al guardar (2026-11-26)
Un doble clic en **Guardar**, varios **Enter** / **Alt + Enter** o un reintento con **los mismos datos** (por ejemplo, después de que se cortó la conexión) guardan **una sola vez**: no se crea otro registro. Si cambiás algo y volvés a guardar, sí se guarda. Ver [Un doble clic en Guardar no guarda dos veces](ayuda:concepto/guardado-unico).

## Aviso «Revisá la fecha» (desde 2026-12-22)
Si al guardar la fecha está a **un mes o más** de hoy, para atrás o para adelante, aparece *«Pusiste 22/12/2025 y hoy es 22/12/2026. ¿Es correcto?»*. **Corregir fecha** (también Enter o Esc) vuelve al campo Fecha sin guardar; **Guardar igual** guarda con esa fecha. Al modificar un pago o cobro solo avisa si cambiaste el día.

## Buscar cheques (desde 2026-12-21)
La lista y la búsqueda de cheques piden el permiso de **cargar pagos**. Desde el POS vale el del operador de esa pestaña, o la autorización de otro usuario para ese pago. Desde el 2026-12-22, fuera del POS alcanza con **Cuentas corrientes**; el permiso *Cheques* ya no se usa.

## En el celular
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».
