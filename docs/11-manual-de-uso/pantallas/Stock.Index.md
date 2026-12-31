---
pantalla: Stock.Index
titulo: Stock
rol: usuario
modulo: Stock
orden: 1
permiso: PENDIENTE
revisada: 2026-12-31
---
## Para qué sirve
Ver los **movimientos de stock** de un período (ingresos, egresos, cierres, pesajes y ajustes) por sucursal, con el total de kilos, y cargar uno nuevo.

## Filtros
- En la **computadora** todos los filtros van en **una sola fila**, con las fechas primero: **Desde**, **Hasta**, **Sucursal**, **Acción** y **Buscar**. Así queda más lugar para la lista.
- **Desde / Hasta**: al cambiarlas aparece el aviso; tocá **Buscar** para recargar. En la computadora el aviso es el texto *Cambiaste las fechas: tocá Buscar para actualizar.* de la barra de abajo y el botón **Buscar** se pone **amarillo**; en el celular sigue siendo la alerta amarilla.
- **Sucursal** y **Acción** (Todas, Ingreso, Egreso, Cierre, Pesaje, Control de stock, Ajuste): al cambiarlas, la pantalla se recarga sola.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 registros de stock según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un registro que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados) y no hay **Total Kg**. Los demás filtros buscan dentro de esos últimos.
- Desplegar la fila muestra el detalle; para **abrir** un registro con fecha vieja hace falta el permiso de siempre.

## Botones
- **Ingreso**, **Egreso**, **Cierre**, **Pesaje** y **Ajuste**: abren la carga de un movimiento de ese tipo (ver [Cargar o modificar un movimiento de stock](ayuda:pantalla/Stock.Editar)).
- **Control** (solo bases Postgres): compara lo pesado con el stock sin modificarlo (ver [Control de stock](ayuda:pantalla/Stock.Editar)).
- **Ver lineas** (lleva los filtros ya aplicados) y **Ver eliminados** (solo para quien puede verlos; lleva a [Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index) de stock).
- En la computadora, los siete botones van en la **barra de abajo de los filtros**, junto al **Total Kg**, el texto de estado (*Resultados actualizados.*) y **Ver detalles**. Si la ventana no alcanza, la barra baja a un segundo renglón y el texto de estado inactivo se oculta.

## Botones − / + de ancho (desde 2026-12-31)
- En la **ventana independiente** y en la **app instalada**, a la derecha de la franja azul de arriba están los botones **−** y **+**: cada clic achica o agranda el ancho de la ventana un 10 %. Podés tocar varias veces sin mover el mouse: los botones quedan debajo, aunque la ventana cambie, y vuelven a su lugar al alejarlo. Son los mismos de la carga (ver [detalle](ayuda:pantalla/Stock.Editar)). En una pestaña normal no aparecen.

## Totales y lista
- **De a 100 (desde 2026-12-21):** se muestran los primeros 100 registros y, al bajar, se cargan solos los siguientes (o con **Mostrar más**). Al pie dice cuántos se ven del total (*Mostrando 100 de 685*). El **Total Kg** es de todo el período. Buscar con Ctrl+F del navegador encuentra solo lo ya cargado.
- **Total Kg**: de todos los registros que cumplen los filtros.
- **Ver detalles** despliega el detalle de todos los movimientos.
- PENDIENTE: el detalle de cada columna, de las acciones de fila y del modal *Ver Porcentaje Cortes* (pesajes) no se revisó en esta versión.

## Lista y detalle en la computadora (desde el 2026-11-12)
- **Columnas compactas**: la tabla ya no se estira al ancho de la pantalla; *Fecha*, *Sucursal*, *Acción* y *Cantidad* quedan juntas para no mover la vista de un lado a otro. Si un texto no entra en su columna, baja al renglón siguiente (el resumen del pesaje ya no se corta con «...»).
- **Fecha**, **Sucursal** y **Cantidad** se ven en negrita, igual que la **Acción**.
- **Detalles** abre arriba una franja con el número de registro, la sucursal, la acción, la fecha, el proveedor (en los pesajes), quién lo creó y, si se cambió, quién lo modificó (**Ver Porc(%)** a la derecha en los pesajes). Cada línea pesada con tara la muestra junto al ícono de balanza (en el celular, junto a los kilos). Las observaciones salen en un recuadro amarillo y la compra, el pesaje o el ajuste vinculados en cajas.
- Debajo, las líneas con *Cód.* (15 caracteres), *Producto* (25), *Cantidad / kg* (8), el icono de **balanza** y la hora de carga; al pie, el **Total** de los kilos de las líneas.

## Cómo reconocer cada movimiento (desde el 2026-11-14)
- **Franja de color e ícono por acción**: cada fila lleva una franja a la izquierda y un ícono delante del título. **Azul** con balanza = *Pesaje Cortes*, **verde** con deslizadores = *Ajuste Stock*, **violeta** con candado = *Cierre Stock*, **ámbar** con flecha entrando = *Ingreso Stock*, **rojo** con flecha saliendo = *Egreso Stock*, **gris** con planilla = *Control de stock*. En el celular la franja va en el borde izquierdo de la tarjeta.
- **Vínculos con otros registros**: debajo del título, tras un ícono de eslabón, aparecen chips con el **color del registro al que apuntan**: azul = pesaje (*Pesaje #…*, *Pesaje padre #…*, *N pesajes vinculados* con borde punteado), verde = ajuste (*Ajuste #…*), teal con carrito = compra (*Compra #…*) y violeta con candado = cierre (*Unificado en Cierre #…*, en el pesaje de un sector unificado en un cierre). Un cierre con pesajes unificados muestra *N pesajes unificados* (ver [Unificar pesajes](ayuda:pantalla/Stock.Editar)). Al apoyar el mouse sobre un chip se resaltan esta fila y la vinculada, si está en la página.
- **Un control de stock** muestra *Falta …* y *Sobra …* (solo administradores y quien tenga el permiso *Control de stock: ver diferencia en vivo*), y *Ajustado en #…* o *Sin ajustar*. Son los valores de cuando se guardó. Su ajuste muestra *Control #…*.
- **Clic en un chip**: *Pesaje*, *Pesaje padre*, *Unificado en Cierre* y *Ajuste* saltan a la fila vinculada y la destacan un momento si está en la página; si no está, abren ese registro (con Ctrl o el botón del medio, en otra pestaña). *Compra #…* abre la compra. *N pesajes vinculados* / *unificados* despliega los **Detalles** de la fila, donde se listan.

## En una ventana angosta con mouse (desde el 2026-11-13)
- Con el navegador o la ventana independiente **angostos** (menos de 1200 píxeles) y mouse, los botones (*Ver lineas*, *Ver eliminados*, *Ingreso*, *Egreso*, *Cierre*, *Pesaje*, *Ajuste*) pasan a renglones compactos y los filtros (*Sucursal* y *Acción*, *Desde*, *Hasta* y *Buscar*) también, con la etiqueta a la izquierda del campo. *Total Kg* y *Ver detalles* quedan en una sola línea. Así la lista gana lugar.
- La **lista** también se ajusta: las columnas reservan menos ancho, la letra es un poco menor y el *ID*, la *Fecha* y la fecha de *Creado* no se parten en varios renglones. En una ventana de ~930 píxeles de ancho entra sin barra de desplazamiento horizontal.
- El aviso de fechas sin aplicar sale solo cuando hace falta (y *Buscar* se pone ámbar). En celular y tablet no cambia nada.

## En el celular
- En la tablet la pantalla se ve como antes: **Ver lineas** y **Ver eliminados** arriba, los cinco botones de acción en un recuadro, filtros apilados y, debajo, el **Total Kg** y **Ver detalles**.
- **Celular (desde 2026-11-25):** los cinco botones de acción van en un renglón; debajo la barra de filtros, el **Total Kg** con **Ver detalles**, y **Ver lineas** y **Ver eliminados** como iconos.
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Si cambiás las fechas se abren solos con el aviso.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Si abrís un registro vinculado desde su etiqueta (*Compra #…*, *Ajustado en #…*) también volvés acá, sin resaltado.
