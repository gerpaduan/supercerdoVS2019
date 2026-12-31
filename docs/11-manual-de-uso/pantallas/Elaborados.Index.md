---
pantalla: Elaborados.Index
titulo: Elaborados
rol: usuario
modulo: Elaborados
orden: 1
permiso: PENDIENTE
revisada: 2026-12-31
---
## Para qué sirve
Listado de los **elaborados registrados** (por sucursal y fechas) con el total de kilos, la cantidad de elaborados mostrados y un detalle desplegable de cada uno.

## Filtros
- En la **computadora** todos los filtros van en **una sola fila**, con las fechas primero: **Fecha desde**, **Fecha hasta** (calendario y botón de hora), **Sucursal**, **Nombre elaborado** y **Buscar**. Las pestañas de Elaborados quedan arriba, como siempre.
- **Sucursal** y las fechas: al cambiarlas aparece el aviso; tocá **Buscar** para recargar. En la computadora el aviso es el texto *Cambiaste sucursal o fechas: tocá Buscar para actualizar.* de la barra de abajo y el botón **Buscar** se pone **amarillo**; en el celular sigue siendo la alerta amarilla.
- **Nombre elaborado** filtra la lista mientras escribís (ver las tarjetas de totales).
- En la computadora, debajo de los filtros hay una barra con **Total Kg**, **Mostrados** (la cantidad de elaborados), el aviso de anulados, el texto de estado (*Resultados actualizados.*) y **Ver detalles**. Si la ventana es angosta, el texto de estado inactivo se oculta.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 elaborados según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un elaborado que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados) y no hay totales. Los demás filtros buscan dentro de esos últimos.
- Desplegar la fila muestra el detalle; para **abrir** un registro con fecha vieja hace falta el permiso de siempre.
- Al modificar un elaborado se anula el anterior y se carga uno nuevo: por eso uno viejo que se modificó hoy aparece arriba, y puede llevar la marca aunque su fecha esté bien.

## Botones − / + de ancho (desde 2026-12-31)
- En la **ventana independiente** y en la **app instalada**, a la derecha de la franja azul de arriba están los botones **−** y **+**: cada clic achica o agranda el ancho de la ventana un 10 %. Podés tocar varias veces sin mover el mouse: los botones quedan debajo, aunque la ventana cambie, y vuelven a su lugar al alejarlo. Son los mismos de la carga (ver [detalle](ayuda:pantalla/Elaborados.Carga)). En una pestaña normal no aparecen.

## Tarjetas de totales
- **Total Kg**: suma de la cantidad de los elaborados visibles en la tabla, **sin contar los anulados** (las filas que tienen algo en *Estado*).
- **Elaborados mostrados**: cuántos elaborados visibles hay en la tabla, **sin contar los anulados**.
- Ambos se recalculan al escribir en *Nombre elaborado* (filtro en vivo). Los anulados siguen apareciendo en la tabla; si hay alguno visible, debajo de las tarjetas, en letra chica, dice cuántos *"anulados excluidos del total y de la cantidad"*.

## Fórmula secreta
En el detalle de un registro, si el producto tiene una fórmula [secreta](ayuda:concepto/formula-secreta), **se ocultan solo los ingredientes que salen de la fórmula** (los que el sistema agrega solo y el producto "Ajuste Fórmula"; en un ingreso rápido, todos los de la fórmula) y la receta. Los ingredientes que el operador cargó a mano siguen visibles. Debajo aparece una fila *"Ingredientes de la fórmula secreta ocultos."* (sin cantidades) con el botón **Ver fórmula**. En la fila del listado, la **Cantidad** no suma los ingredientes ocultos y lleva la etiqueta *"+ ingredientes"* para avisarlo; el total de arriba tampoco los incluye. Abre el selector de usuarios (el mismo de Cerrar Caja): se elige de la lista una persona (la lista muestra solo a quienes tienen permiso sobre fórmulas) y se escribe su contraseña; si valida, el detalle se vuelve a cargar con todos los ingredientes y aparece **Ocultar fórmula**. La fórmula queda visible 5 minutos como máximo.

## Columnas Cantidad y Creado
- **Cantidad** (antes "Kgs"): puede ser unitaria, según el elaborado.
- **Creado**: fecha y hora de creación y, debajo en gris, quién lo creó. Si el registro se **modificó**, aparece además la etiqueta amarilla *Modificado* con la fecha y hora de la última modificación y, debajo, quién la hizo.

## Resto de la pantalla
PENDIENTE: documentar la vista completa y las acciones de fila (no verificado contra el código en esta revisión).

## En una ventana angosta con mouse (desde el 2026-11-13)
- Con el navegador o la ventana independiente **angostos** (menos de 1200 píxeles) y mouse, los filtros (*Sucursal*, *Nombre elaborado*, *Fecha desde*, *Fecha hasta* y *Buscar*) se acomodan en dos renglones compactos, con la etiqueta arriba de cada campo, y *Total Kg*, *mostrados* y *Ver detalles* quedan en una sola línea. Así la lista gana lugar.
- El aviso de filtros sin aplicar sale solo cuando hace falta (y *Buscar* se pone ámbar). En celular y tablet no cambia nada.

## En el celular
- **Pestañas de arriba (desde 2026-12-25):** si no entran todas, una flecha en el borde avisa que hay más de ese lado. Tocala, o deslizá las pestañas con el dedo.
- **Desde y Hasta (desde 2026-12-25):** la fecha se elige con el mismo calendario que en Compras y la hora con el botón de al lado, que abre una sola ventana con las horas y los minutos. Es igual en la computadora y en el celular. Ver el concepto «Elegir la fecha y la hora desde el celular».
- En pantallas angostas (celular) cada elaborado se ve como **tarjeta**: arriba el **nombre y el código**, después fecha, sucursal, **cantidad**, quién lo creó, y el estado y las observaciones si los tiene. No hace falta desplazarse de costado.
- Al pie están **Ver** y **Detalles** (abre debajo de la tarjeta el detalle del elaborado). Los elaborados anulados se ven con la tarjeta en amarillo y los desarmes en celeste.
- Arriba a la derecha del nombre, en gris, va el **número del registro**.
- **Detalles** en el celular: no se muestra el recuadro de datos del registro. Arriba de los ingredientes aparecen las **observaciones** (si hay); la receta no, porque solo se usa en las cargas. Cada ingrediente muestra el producto y los kilos arriba, y abajo el código y el icono de **balanza** (azul = pesado en balanza, gris = no). Si la fórmula es secreta y está oculta, queda el renglón con el candado y **Ver fórmula**.
- En la computadora (desde el 2026-11-12):
  - **Columnas compactas**: la tabla ya no se estira al ancho de la pantalla; *Fecha*, *Sucursal*, *Elaborado* y *Cantidad* quedan juntas. Si un texto no entra en su columna, baja al renglón siguiente.
  - **Fecha**, **Sucursal**, el **nombre del elaborado** (el código queda en gris, más chico) y la **Cantidad** se ven en negrita.
  - **Detalles** abre arriba una franja con el número de registro, el estado (si está anulado), la sucursal, la receta, quién lo creó y, si se cambió, quién lo modificó; las observaciones salen en un recuadro amarillo.
  - Debajo, los ingredientes con *Cód.* (15 caracteres), *Ingrediente utilizado* (25), *Kgs* (8) y el icono de **balanza**; al pie, el **Total** de los kilos (no aparece con la fórmula secreta oculta, porque sería parcial).
- **Celular (desde 2026-11-25):** las pestañas van en un renglón que se desliza; las tarjetas de totales quedan en línea.
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Si cambiás las fechas se abren solos con el aviso.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver elaborado** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Si no tenés permiso para ver ese registro, sale el aviso y te quedás en este listado, igual que estaba (2026-12-28).
- El texto escrito en el filtro sin tocar **Buscar** no se conserva.
