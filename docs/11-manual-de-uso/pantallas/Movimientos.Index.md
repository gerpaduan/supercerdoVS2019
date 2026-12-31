---
pantalla: Movimientos.Index
titulo: Movimientos
rol: usuario
modulo: Movimientos
orden: 1
permiso: PENDIENTE
revisada: 2026-12-31
---
## Para qué sirve
Ver los **movimientos de mercadería entre sucursales** de un período (origen, destino, totales) y abrir el detalle de cada uno.

## Filtros
- En la **computadora** todos los filtros van en **una sola fila**, con las fechas primero: **Fecha desde**, **Fecha hasta**, **Sucursal origen**, **Sucursal destino**, **Expandir todos** y **Buscar**. Así queda más lugar para la lista.
- **Fecha desde / Fecha hasta**: al cambiarlas aparece el aviso; tocá **Buscar** para recargar. En la computadora el aviso es el texto *Cambiaste las fechas: tocá Buscar para actualizar.* de la barra de abajo y el botón **Buscar** se pone **amarillo**; en el celular sigue siendo la alerta amarilla.
- **Expandir todos** (*Ver detalles*): al buscar, la lista viene con el detalle de todos los movimientos desplegado.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 movimientos según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un movimiento que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados). Los demás filtros buscan dentro de esos últimos.
- Desplegar la fila muestra el detalle; para **abrir** un registro con fecha vieja hace falta el permiso de siempre.

## Botones
- Debajo de los filtros, en una misma barra con el texto de estado (*Resultados actualizados.*): **Nuevo movimiento** (Alt+N), **Ver lineas** (Alt+V; lleva las sucursales y fechas ya aplicadas) y **Ver eliminados** (solo para quien puede verlos; lleva a [Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index) de movimientos). Si la ventana es angosta, el texto de estado inactivo se oculta.
- En cada fila: **Ver** (abre el movimiento), **Imprimir** y **Detalle** (despliega las líneas debajo de la fila).
- El **detalle** lista cada línea con *Código*, *Producto*, *Cantidad*, *Kilos*, *Balanza*, *Permitir ingreso* y, desde el 2026-11-11, **Hora de carga**: la **fecha y hora** en que se cargó esa línea al movimiento (en el celular, solo la hora con un reloj; si se cargó otro día que el guardado, con la fecha y en ámbar). Las líneas de movimientos anteriores a ese cambio muestran «-» (o no muestran hora en el celular). Ver [Movimientos](ayuda:pantalla/Movimientos.Editar) y [Líneas de movimiento](ayuda:pantalla/Movimientos.Lineas).

## Botones − / + de ancho (desde 2026-12-31)
- En la **ventana independiente** y en la **app instalada**, a la derecha de la franja azul de arriba están los botones **−** y **+**: cada clic achica o agranda el ancho de la ventana un 10 %. Podés tocar varias veces sin mover el mouse: los botones quedan debajo, aunque la ventana cambie, y vuelven a su lugar al alejarlo. Son los mismos de la carga (ver [detalle](ayuda:pantalla/Movimientos.Editar)). En una pestaña normal no aparecen.

## Lista
- **De a 100 (desde 2026-12-21):** se muestran los primeros 100 movimientos y, al bajar, se cargan solos los siguientes (o con **Mostrar más**). Al pie dice cuántos se ven del total (*Mostrando 100 de 685*). Buscar con Ctrl+F del navegador encuentra solo lo ya cargado.

Columnas: *Fecha movimiento*, *Origen*, *De origen* y *Estado* (solo donde corresponde), *Destino*, *Total unidad*, *Total kilos*, *Obs.* (una marca si tiene observaciones), *Creado* y *Acciones*.

**Creado (desde 2026-12-26):** en la computadora y la tablet va en **un solo renglón**, para que entren más movimientos: día, hora y quién lo cargó. Si se modificó, al lado aparece un **lápiz** con el nombre de quién lo hizo. Con el mouse encima se ven las fechas completas. En el celular se ve todo escrito, como antes.
- **Año en rojo:** la fecha de carga va sin año. Si se cargó en un **año distinto** al de la *Fecha movimiento*, aparece con el año, **en rojo** y con un triángulo de aviso: revisá si la fecha del movimiento está mal. Un movimiento del 31/12 cargado el 1/1 también se marca, aunque esté bien.

## Notas
- PENDIENTE: el permiso exacto para entrar y para ver eliminados, y el detalle de **Imprimir**, no se revisaron en esta versión.

## Lista y detalle en la computadora (desde el 2026-11-12)
- **Columnas compactas**: la tabla ya no se estira al ancho de la pantalla; las columnas quedan juntas (*Fecha*, *Origen*, *Destino* y los totales) para no mover la vista de un lado a otro. Si un texto no entra en su columna, baja al renglón siguiente.
- **Fecha**, **Origen** y **Destino** se ven en negrita. El **Origen** va en **rojo** con una flecha de salida (de ahí sale la mercadería) y el **Destino** en **verde** con una flecha de entrada (ahí ingresa). Los *Total kilos* también van en negrita.
- **Detalle** abre arriba una franja con el número, *Sale de* (rojo) → *Entra a* (verde), quién lo creó y, si se cambió, quién lo modificó. Las observaciones salen en un recuadro amarillo.
- Debajo, las líneas con *Cód.* (15 caracteres), *Producto* (25), *Unidades* (8), *Kilos* (8), los iconos de **balanza** y de **ingreso permitido** y la hora de carga; al pie, el **Total** de unidades y kilos.

## En una ventana angosta con mouse (desde el 2026-11-13)
- Si usás la computadora con el navegador o la ventana independiente **angostos** (menos de 1200 píxeles de ancho), los botones y filtros ocupan **poca altura** para dejar lugar a la lista: *Nuevo movimiento*, *Ver lineas* y *Ver eliminados* quedan en un solo renglón; *Sucursal origen* y *destino* en otro; y *Fecha desde*, *Fecha hasta*, *Expandir todos* y *Buscar* en el siguiente (si el ancho no alcanza, el último baja de renglón). La etiqueta de cada campo va a su izquierda.
- El aviso «Cambiaste las fechas: tocá Buscar para actualizar.» aparece solo cuando hay fechas sin aplicar (y *Buscar* se pone ámbar). Los atajos Alt+N y Alt+V siguen igual.
- En celular y tablet (pantalla táctil) no cambia nada: se ve como en la sección siguiente.

## En el celular
- En la tablet la pantalla se ve como antes: botones arriba, filtros apilados y el estado (*Resultados actualizados.*) debajo del recuadro de filtros.
- **Celular (desde 2026-11-25):** **Nuevo movimiento** ocupa el renglón y **Ver lineas** y **Ver eliminados** son iconos.
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Si cambiás las fechas se abren solos con el aviso.
- Cada movimiento se ve como **tarjeta**: la fecha arriba (con el número de movimiento) y **Ver**, **Imprimir** y **Detalle** al pie.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver movimiento** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Si no tenés permiso para ver ese registro, sale el aviso y te quedás en este listado, igual que estaba (2026-12-28).
