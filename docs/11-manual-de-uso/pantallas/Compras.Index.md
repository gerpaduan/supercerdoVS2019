---
pantalla: Compras.Index
titulo: Compras
rol: usuario
modulo: Compras
orden: 1
permiso: Compra.VerCompras (sin el permiso se muestra "Acceso denegado"; a los usuarios de producción les pide elegir el operador de Compras antes de entrar)
revisada: 2026-12-27
---
## Para qué sirve
Ver las **compras de un período** (proveedor, tipo, cantidad, total, sucursal) y abrir el detalle de cada una.

## Filtros
- En la **computadora** todos los filtros van en **una sola fila** (Desde, Hasta, Sucursal, Tipo compra, Proveedor, Descripción y Buscar) para dejar más lugar a la lista. Las fechas se ven siempre completas, y Proveedor y Descripción conservan un ancho mínimo para leer lo que escribiste.
- **Desde / Hasta**: al cambiarlos aparece el aviso; tocá **Buscar** para recargar. En la computadora el aviso es el texto *Cambiaste las fechas: tocá Buscar para actualizar.* de la barra de abajo y el botón **Buscar** se pone **amarillo**; en el celular sigue siendo la alerta amarilla.
- **Sucursal** y **Tipo compra**: al cambiarlos, la pantalla se recarga sola. *Tipo compra* solo se elige en las empresas que lo usan; en el resto figura fijo como *Productos*.
- **Proveedor**: escribiendo buscás por la razón social; con la **lupa** (o **F9**) elegís de una lista, de a uno o varios, y filtra **exacto** por esos proveedores. Ver [cómo funciona el selector](ayuda:concepto/selector-cliente-vendedor-proveedor). Tocá **Buscar** para aplicarlo.
- **Descripción**: busca texto en el proveedor, el número de documento y las observaciones. Es independiente de **Proveedor**: si usás los dos, se piden las dos condiciones.

## Últimos cargados (desde 2026-12-21; solo bases Postgres)
- Arriba de la lista, **Por fecha** es el listado de siempre y **Últimos cargados** muestra las últimas 500 compras según **cuándo se cargaron**, de la más nueva a la más vieja, tengan la fecha que tengan. Sirve para encontrar una compra que guardaste con la fecha equivocada y no aparece en el período.
- Suma las columnas **Cargado el** y **Cargó**. Si la fecha de la compra está a un mes o más del día en que se cargó, la fila va en amarillo con la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados) y no hay totales. Los demás filtros buscan dentro de esas últimas compras.
- Si tu permiso para ver compras está limitado por días, acá ves igual las que **cargaste vos**. Podés abrirlas; para modificarlas hace falta el permiso de siempre o que autorice otro usuario.

## Botones
- **Ver eliminados**: lleva a [Registros eliminados](ayuda:pantalla/RegistrosEliminados.Index) de compras (solo para administradores y quien puede modificar compras).
- **Nueva compra** (Alt+N) y **Ver lineas** (Alt+V): abren la carga de una compra y las [líneas de compra](ayuda:pantalla/Compras.Lineas). *Ver lineas* lleva los filtros que ya están aplicados (incluido el proveedor).

## Totales y lista
- **De a 100 (desde 2026-12-21):** se muestran las primeras 100 compras y, al bajar, se cargan solas las siguientes (o con **Mostrar más**). Al pie dice cuántas se ven del total (*Mostrando 100 de 685*). Los totales son de todo el período. Buscar con Ctrl+F del navegador encuentra solo lo ya cargado.
- Debajo de los filtros (en la computadora, en una misma barra con **Vista completa** y los botones **Nueva compra**, **Ver lineas** y **Ver eliminados**): **Cant. Medias** (donde corresponde), **Total Un./Kg.** y **Total**, de todas las compras que cumplen los filtros, y el texto de estado (*Resultados actualizados.*). Si la ventana es angosta, los botones bajan a un segundo renglón.
- **Vista completa** despliega el detalle de todas las compras; también se abre el de una sola con el botón de cada fila o con doble clic.

## Notas
- PENDIENTE: el detalle de cada columna y el de las acciones de fila no se revisó en esta versión.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, la pantalla toma el diseño compacto de las pantallas grandes: los filtros van en **dos renglones** de campos más bajos, con la etiqueta chica arriba (1: *Desde*, *Hasta*, *Sucursal*, *Tipo compra*, *Factura* y **Buscar**; 2: *Proveedor*, *Descripcion* y *Titular*).
- Debajo, en una barra: los totales como etiquetas de una línea y **Vista completa**; **Nueva compra**, **Ver lineas** y **Ver eliminados** quedan chicos, a la derecha (con el menú lateral abierto bajan a un segundo renglón de la barra).
- El texto *Resultados actualizados.* no se muestra. Si cambiás las fechas sin buscar, **Buscar** se pinta de ámbar y aparece el aviso *Cambiaste las fechas: tocá Buscar para actualizar.* en su propio renglón (en vez de la alerta amarilla grande).
- Lo que hay arriba de la lista pasa de unos 820 a unos 215 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
- En pantallas angostas (celular) cada compra se ve como **tarjeta**: arriba el **proveedor**, después fecha, nro. de remito/factura, tipo, unidades/kg, medias reses, **total** y sucursal. No hace falta desplazarse de costado.
- Al pie de la tarjeta están **Detalle** (abre debajo de la tarjeta el detalle de la compra) y **Ver compra**. Las compras anuladas se ven con la tarjeta en rojo.
- Arriba a la derecha de la tarjeta, en gris, va el **número de compra**.
- **Detalle** en el celular: no se muestra el recuadro de datos del registro (lo principal ya está en la tarjeta). Arriba de las líneas aparecen las **observaciones** (si hay) y la etiqueta **Cta. cte.** si la compra va a cuenta corriente. Cada línea muestra el producto y la cantidad arriba, y abajo el código, la **hora** en que se cargó y el icono de **balanza** (azul = pesada en balanza, gris = no). Si la línea se cargó **otro día** que la compra, en vez de la hora sale la fecha y hora en ámbar.
- En la tablet la pantalla se ve como antes: filtros apilados, con el estado (*Resultados actualizados.*) debajo del recuadro de filtros.
- **Celular (desde 2026-11-25):** **Nueva compra** ocupa el renglón, **Ver lineas** y **Ver eliminados** son iconos y los totales van en línea.
- **Filtros plegados (desde 2026-11-25):** arriba hay una barra **Filtros** con un resumen de lo elegido (sucursal, fechas, etc.). Tocala para abrir los filtros; van de a dos por renglón y **Buscar** a lo ancho. Si cambiás las fechas se abren solos con el aviso.

## Facturas del proveedor y titular (desde 2026-11-09; solo bases Postgres)
- **Factura** (filtro): *Todas*, *Pendiente* (la bandeja de facturas que faltan cargar), *Facturada*, *No lleva factura* y *Sin dato (anteriores)* (compras cargadas antes de esta función: no se llenan de pendientes). Se recarga sola al cambiarlo.
- **Titular** (filtro y columna): aparecen **solo si la empresa tiene 2 o más titulares**. El filtro muestra las compras hechas a nombre de ese titular.
- **Columna Factura:** *Pendiente*, *No lleva*, *Sin dato*, o *Facturada* con el tipo y número de la factura, el total facturado (factura + notas de débito − notas de crédito) y las marcas **+NC** / **+ND** si tiene notas. Las operaciones de stock no llevan factura y la columna queda vacía.
- **Comprobantes** (botón de cada compra de cortes o media res): abre el modal para cargar la factura, notas de crédito o débito, cambiar el titular o marcar «no lleva factura». Al cerrarlo con cambios la lista se recarga con los mismos filtros. Ver [Compras: editar](ayuda:pantalla/Compras.Editar).

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver compra** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
