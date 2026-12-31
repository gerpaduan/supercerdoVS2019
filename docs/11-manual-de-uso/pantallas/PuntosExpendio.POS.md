---
pantalla: PuntosExpendio.POS
titulo: Punto de expendio (pantalla de trabajo y app instalada)
rol: usuario
modulo: Punto de Expendio
orden: 1
permiso: Venta.PuntosExpendio (Puntos de expendio, solo los sectores elegidos) o Venta.NuevaVenta (Ventas en "Ver y modificar", todos los sectores); no pide permiso POS ni apertura de caja
revisada: 2026-12-31
---
## Sucursal siempre a la vista (desde el 2026-12-30)
- Arriba a la izquierda, en grande, está la **sucursal** y el sector en los que estás trabajando. Acá no se cambia: tocala y **Salir** te lleva al panel, donde la cambiás y volvés a entrar. Si tenés un expendio sin guardar, pregunta antes.
- **Franja ámbar:** aparece si la sucursal de tu usuario se cambió desde otra pestaña o PC. No vas a poder guardar hasta tocar **Volver a (sucursal)**; lo que tenías cargado sigue ahí.
- En el cartel «Autorizate» se lee **«Vas a vender en (sucursal)»**, con **No es esta: ir a Inicio y cambiarla** (no aparece en la app instalada).
- **Ir a Inicio** y **No es esta** cierran la ventana y traen al frente el panel. Si no hay un panel abierto, Inicio se abre en esa misma ventana, siempre con el menú.
- Ver [Sucursal actual](ayuda:concepto/sucursal-actual). Sin conexión, la pantalla de venta todavía no muestra la sucursal.

## Permiso y sectores (desde el 2026-12-22)
- Hace falta el permiso **Puntos de expendio** (con los sectores marcados en la [ficha del usuario](ayuda:pantalla/Usuarios.Asistente)) o **Ventas → Ver y modificar** (todos los sectores).
- Solo aparecen **tus sectores** para elegir. Sin permiso, el aviso sale **al entrar**: «Acceso Denegado» con tu usuario o, en la cuenta de producción, al identificarte («(Nombre) no tiene permiso para usar los puntos de expendio»).

## Cambiar precios (desde el 2026-12-23)
- Cambiar el precio de un producto, con **Bonificar** o al agregarlo desde el **historial del cliente (F8)**, pide el permiso **Puntos de expendio** con la casilla **«Puede cambiar precios»** (vale solo acá) o **POS - Bonificar precios** (vale acá y en el POS).
- Sin ese permiso aparece **«Autorizar con otro usuario»**: quien lo tenga elige su nombre y pone su contraseña. Vale para todos los productos **hasta guardar o cancelar ese expendio**; el siguiente lo vuelve a pedir. Queda registrado quién autorizó.
- El precio de un **presupuesto vigente** del cliente elegido se agrega desde **F8** sin pedir permiso, tal como figura ahí. Si lo cambiás, o si el presupuesto está caducado, reemplazado o todavía no rige, pide autorización.
- El precio de lista, el de una etiqueta de balanza con precio y el de un código genérico no piden permiso.
- En sistemas con SQL Server sigue como antes (solo el aviso).

## Presupuesto por vencer o vencido: extenderlo o descartar el aviso (desde el 2026-12-23)
- Desde **3 días antes** de que termine la validez de un presupuesto (**Válido por (días)**), la **campana** de arriba avisa «Presupuesto de (cliente)» en el grupo **Para decidir**. Cada día muestra cuánto falta («faltan 3 días para que venza», «vence hoy») y después hace cuánto venció. Se ve en todo el sistema menos en esta pantalla de trabajo.
- Lo reciben los **administradores** (todas las sucursales) y quienes tienen **Ventas → Ver y modificar** o **Puntos de expendio** con el sector **PRESUPUESTO** (los de su sucursal). La cuenta de producción no lo recibe.
- Con **Extender** (o tocando el aviso) se elige **por cuántos días** (7, 15, 30, 90 o los que escribas, hasta 365), contados desde hoy (o desde el vencimiento, si todavía vale), y **Extender**. Los precios no cambian y el aviso se cierra para todos.
- **El aviso no se va solo:** si no lo vas a extender, tocá **Descartar** en la campana (pide confirmación) o **Descartar aviso** dentro del detalle. No te aparece más para ese presupuesto, aunque después se extienda, y no se puede deshacer. A los demás usuarios les sigue apareciendo.
- No avisa si ya se vendió, si ya estaba vencido hace más de 7 días cuando se activó la función, o si el cliente tiene otro presupuesto más nuevo con los mismos productos.
- En sistemas con SQL Server no está disponible.

## Para qué sirve
Pantalla de trabajo del **Punto de expendio**: se elige el sector y se cargan los expendios. **Esta ayuda cubre solo cómo usarlo como aplicación instalada (desde 2026-11-17).** El resto de la pantalla está PENDIENTE de documentar.

## Como aplicación instalada
- Se instala desde **Configuración → Utilidades → Aplicaciones con ícono propio**, marcando **Punto de expendio** (ver [Utilidades](ayuda:pantalla/Home.Utilidades)). Queda con el nombre **Punto de expendio**, su propio ícono y su propia ventana.
- **Desde 2026-11-25, en una PC con mouse, el clic izquierdo común sobre «Abrir punto de expendio» del menú lateral abre siempre una ventana independiente** (ya no reemplaza la pestaña actual); con Ctrl, Mayús o Alt se deja lo del navegador.
- Abre directo en esta pantalla, sin menú lateral. Los enlaces a otras secciones del sistema no funcionan en esta ventana: muestran «No disponible en esta ventana».
- El botón **Cerrar** (arriba; fuera de la app instalada se llama **Inicio** y va a Inicio) y **Cancelar** al elegir el sector **cierran la ventana** en lugar de ir a Inicio. Si hay un expendio a medio cargar, el navegador pregunta antes de cerrar.
- **Elección de operador (cuenta de producción, desde 2026-11-21):** el cartel «Autorizate para operar este Punto de Expendio» **no se puede cerrar**: no tiene X ni «Cancelar», y si se cerrara por algún motivo se vuelve a abrir solo (no queda la pantalla en blanco ni hace falta F5). Para salir, cerrá la ventana con la X; también está el enlace **Ir a Inicio** (ver «Sucursal siempre a la vista»). «Cambiar operario» sigue con su «Cancelar».
- **Orden de la lista de operadores (desde 2026-12-08):** arriba aparecen los últimos que se autorizaron en esta PC, el más reciente primero; el resto, alfabético. Ver [los últimos de esta PC aparecen primero](ayuda:concepto/elegir-usuario-ultimos-primero).
- Si se vence la sesión, la ventana pide usuario y clave y vuelve a esta pantalla. Lo mismo si **cerrás sesión** dentro de la app (o se cierra por inactividad): al volver a ingresar en esa ventana entrás de nuevo acá, no a Inicio (desde 2026-11-21). Con la cuenta de producción aparece la elección de operador y después la del sector.
- **Sin menú solo en las apps de Utilidades:** únicamente las apps instaladas desde **Utilidades** abren sin menú lateral. Si usás la app general **CarniSys** (o una pestaña del navegador) y entrás a esta pantalla, el **menú se ve** y los enlaces funcionan; la ventana de **Abrir en ventana** sí va sin menú. Si instalaste esta app antes del 2026-11-17, **desinstalala y reinstalala desde Utilidades** para que tome esta regla (Stock, Movimientos y Elaborados ya la traían).
- PENDIENTE: no se probó la instalación real en producción.

## Total en vivo y producto sin agregar (desde 2026-11-18)
Igual que en el POS de Ventas (ver [Punto de venta](ayuda:pantalla/Ventas.POS), sección «Total en vivo y producto sin agregar»):
- El **Total** suma el **Subtotal** del producto cargado antes de **Agregar a la venta** (con la etiqueta «con producto sin agregar» junto a «Total») y cambia en vivo con la cantidad; es solo visual, el expendio guarda lo agregado.
- **Finalizar** no avanza mientras el campo **Código** tenga algo escrito: avisa «El campo Código tiene un valor sin agregar…» y devuelve el cursor al campo. Hay que agregar el producto o borrar el código.

## Expendio guardado: qué hacer (WhatsApp desde el 2026-12-27)
Al finalizar, la ventana **Punto de expendio guardado** ofrece: **1** Nuevo expendio, **2** Imprimir ticket, **3** Ver / imprimir PDF, **4** Enviar por email y **5** Enviar por WhatsApp. En el sector **PRESUPUESTO** la **5** es *PDF lista de precios (sin cantidades)* y WhatsApp es la **6**. La misma ventana se abre al reimprimir desde **Mis expendios**.
- **WhatsApp:** abre el chat del cliente con un mensaje y un link para bajar el PDF; **falta que toques enviar**. Los pasos, el número y el vencimiento son los de [Detalle de venta](ayuda:pantalla/Ventas.DetalleVenta).
- Si elegiste un cliente con celular en su ficha, el número ya viene puesto. Si escribiste el nombre a mano, el mensaje saluda sin nombre y el número se escribe cada vez.
- **Presupuesto:** en **PDF a enviar** elegís completo o lista de precios. Con la lista de precios no se dice el total.
- **Cancelar** vuelve a las opciones. Los links ya enviados de ese expendio se ven, y se anulan, en la misma ventana.
- No aparece si el sistema usa SQL Server. PENDIENTE: no probado con un envío real.

## Balanza y la tecla * (2026-11-19)
- **Sin balanza conectada, `*` deja el campo de cantidad vacío.** Si ya habías tipeado un valor a mano (por ejemplo 1,5) y apretás `*` para leer la balanza, aparece el aviso de que no hay balanza y la cantidad queda **vacía**: así un Enter distraído no guarda el valor viejo.
- **Al desactivar la balanza** (`*` otra vez o destildar el icono) mientras se estaba leyendo, la cantidad también se **vacía**.
- **Si la balanza se desconecta sola** con la lectura activa (y solo si en algún momento desde que se abrió la pantalla se había leído la balanza), la pantalla pasa a carga manual, vacía la cantidad y avisa «Se perdió la conexión con la balanza…». Espera dos chequeos seguidos sin conexión (aprox. 1 s) para no cortar por una falla momentánea.
- Detalle técnico y motivo: `docs/DECISIONS.md` (2026-11-19, tecla * de la balanza). Verificado solo por lectura de código; PENDIENTE probarlo con una balanza real.

## Peso siempre actualizado de la balanza (2026-11-20)
- El POS ya leía la balanza todo el tiempo desde que se abre; lo que cambia es qué pasa cuando la balanza **deja de mandar pesos nuevos** (abajo).
- **Cantidad muestra solo un peso fresco.** Si la balanza deja de mandar pesos nuevos (agente de balanza trabado o que no responde, cable flojo), en aprox. 1,5 s el campo **se vacía** y el estado de la balanza dice *«Lectura congelada (sin peso nuevo)»* o *«Agente no detectado»*; enseguida se pasa a carga manual con el aviso *«Se perdió la conexión con la balanza…»*. Nunca queda a la vista un peso viejo.
- **Enter (o Agregar) con la balanza activa** agrega la cantidad que muestra el campo, que con la balanza activa es siempre la última lectura fresca. **No agrega** y avisa si: no hay lectura fresca (*«Esperando lectura de la balanza…»*), el peso está **inestable** (*«Peso inestable, espere y presione Enter»*, debajo de Cantidad) o la balanza marca cero.
- El peso inestable ya se rechazaba; lo nuevo es que sin lectura fresca tampoco agrega (antes, si el agente no respondía, aceptaba lo que hubiera en Cantidad).
- Si vuelve a pasar que el peso no se actualiza, ver `docs/07-operacion-y-soporte/incidencias-frecuentes.md` (2026-11-20). Detalle técnico: `docs/DECISIONS.md` (2026-11-20, «Balanza: lectura vigente»).
- Verificado el 2026-11-20 en el POS de ventas (mismo código de balanza, `pos-balanza.js`) con un agente simulado. PENDIENTE: probarlo en esta pantalla y con una balanza real.

## Tara de la balanza: aviso al vendedor (desde 2026-12-07, reglas nuevas desde 2026-12-09)
- Igual que en el POS de Ventas: una tara sirve para un solo producto y dentro de 60 segundos; aviso en **ámbar** que informa la tara sin frenar (hasta 2026-12-10 era gris); advertencia, también **ámbar**, que frena el Enter (desde 2026-12-10, siempre en el primer producto pesado de cada expendio con la balanza tarada) (se registra igual con la **barra espaciadora** o el botón **Registrar igual**); la tara se ve en cada renglón; desde 2026-12-11, el botón **No hay tara** del aviso la borra a mano, y con la balanza conectada la tara se sigue viendo aunque la cantidad esté en manual o el producto sea por unidad. Acá el aviso ámbar aparece como un cartel justo debajo de **Cantidad**, tapando **Subtotal** mientras dure. Ver [Punto de venta](ayuda:pantalla/Ventas.POS), sección «Tara de la balanza».
- **Desde 2026-12-11**, igual que en Ventas: con la balanza conectada la tara se ve siempre (código vacío, cantidad en manual o producto por unidad), es la misma en todas las pantallas de la PC, una tara no vista aparece al levantar la bolsa y **Ctrl+Alt+T** descarga las últimas lecturas para soporte.
- Las advertencias quedan en **Actividades** para el administrador (filtro «Solo taras de balanza»), por operador, sucursal y hora: todavía no se enlazan con el expendio guardado.
- Verificado el 2026-12-09 en la pantalla real con una balanza simulada. PENDIENTE: probarlo con una balanza Systel real.

## Leer el código con la cámara (2026-11-20)
El recuadro de la cámara es más alto (120 px) y muestra el **centro** de la imagen, que es lo que se lee; el celular además aplica un zoom moderado si lo permite. **No cambia** la pausa: el mismo código no se vuelve a cargar antes de 2 s, y el alta rápida de un producto nuevo solo se ofrece con la segunda lectura igual. Detalle y consejos: concepto «Leer códigos de barra con la cámara del celular» (`conceptos/lectura-codigo-barra-camara.md`).

### Código que no existe (desde 2026-11-26)
Si la cámara lee dos veces seguidas el **mismo** código inexistente (unos 2 s apuntando), pregunta **«¿Desea darlo de alta?»**. Mientras está la pregunta, o el formulario de alta, la cámara **no cambia el código**. Se suelta con **No** (o **Cancelar** en el formulario) o completando el alta con **Sí**; después de «No», ese código no se vuelve a preguntar durante 5 s. Con el teclado o la pistola, cargar otro código cuenta como «No».

**Desde 2026-12-22, el alta solo se ofrece si el código es un número entero** (solo dígitos). Con punto, coma, letras o signos (ej. `1.5`) la pantalla solo avisa que no lo encontró.

## Desplazarse en el celular (2026-11-26)
En el celular, deslizá el dedo hacia arriba o hacia abajo para ver el resto de la pantalla. Deslizar hacia abajo estando al principio no recarga el punto de venta. PENDIENTE: probarlo en un celular real.
- **Fecha y hora al cargar, en el celular (desde 2026-12-25):** calendario para la fecha y, al lado, un botón que abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Es la ventana de **tus expendios**.
