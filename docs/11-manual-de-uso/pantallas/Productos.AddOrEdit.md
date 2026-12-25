---
pantalla: Productos.AddOrEdit
titulo: Alta y edición de un producto
rol: usuario
modulo: Productos
orden: 3
permiso: Producto.NuevoCorte para crear y guardar cambios (el servidor lo valida al guardar; sin él se vuelve al listado con un aviso)
revisada: 2026-12-25
---

## Para qué sirve
Crear un producto nuevo (**Nuevo** en Productos) o ver y modificar uno existente (el ojo de la fila). El mismo formulario sirve para las dos cosas.

## Ver y modificar un producto existente
1. Al abrir un producto el formulario está en **solo lectura**: los datos se ven como ficha (texto oscuro, sin caja) y debajo de **Datos** aparecen el **ID**, el **Nivel** y la etiqueta **Solo lectura**.
2. **Modificar** (Alt + M) habilita los campos. Cambiá lo que haga falta y **Guardar cambios** (Alt + G).
3. **Volver** (Alt + V) regresa al listado.
4. **Carga continua** (interruptor abajo, al lado del botón de guardar): al guardar, abre el siguiente producto visible de la grilla (en edición) o deja el formulario en blanco para cargar otro (en alta; el botón pasa a decir **Crear y cargar otro**). En edición con Carga continua aparece **Siguiente** (Alt + flecha derecha) para pasar al siguiente producto de la grilla.

## Datos
- **Código** (hasta 15 dígitos; se avisa si ya existe o si el dígito verificador del EAN es incorrecto), **Nombre**, **Tipo** e **IVA** son obligatorios. **Precio Kg** es el precio de lista.
- **Marca** es opcional: la lupa (F9) abre el buscador y la **X** la quita.
- Lo que falta completar se marca al lado del nombre del campo (**Obligatorio**, **Elegí un tipo**) al salir del campo o al guardar.
- Con **Enter** se pasa al campo siguiente: Código, Nombre, Precio, Tipo, IVA, Punto de stock, Promedio y los interruptores.

## Stock y estado
- Interruptores **Pesable** y **Habilitado**.
- **Promedio**: valor general del producto.
- **Punto de stock**: la cantidad mínima que querés tener. Es el **general**: vale para todas las sucursales que no tengan otro. Si el stock se cuenta en el producto maestro, dice *Se controla en…* y no se carga acá.

## Producto maestro / Presentación
- **Modo** (tres botones): *Ninguno*, *Producto maestro* o *Presentación*. En los dos últimos se elige el producto maestro (lupa o F10) y se carga **%** y **Desperdicio** (maestro) o las **unidades** (presentación).
- **Desperdicio** tiene que ser menor a 100.
- **¿Dónde se lleva el stock?** (antes *Independiente*; el ícono de información explica el detalle):
  - **En** *(el maestro)*: lo que vendas se descuenta y se cuenta en el maestro. Es para la misma mercadería, por ejemplo Chorizo Bombón y Chorizo.
  - **En este producto**: lleva su propio stock. Es para una parte del maestro, por ejemplo Colita y Carré.
- El sistema **sugiere** una opción: si **%** y **Desperdicio** suman 100, el maestro; si suman menos, este producto. Podés cambiarla. En un producto ya guardado queda lo que tenía.
- **En cierre stock** (al lado de los botones de Modo): el producto aparece como renglón en el reporte de Cierre de stock. Solo se puede prender si lleva su propio stock; si se cuenta en el maestro queda apagado, con un candado. El reporte no muestra los productos sin stock ni movimientos en el período.
- Con **Ninguno** el producto lleva siempre su propio stock. Una **Presentación** lo lleva siempre en el maestro: cada una que vendas descuenta sus unidades.
- El **aviso** de la derecha dice cómo queda el producto. En amarillo, algo para revisar: por ejemplo, que al vender el maestro también se va a descontar de este producto.
- El cambio vale también para los movimientos anteriores: no se guarda cómo estaba antes.

## Por sucursal
Aparece si la empresa tiene **dos o más sucursales**. En las presentaciones no aparece, porque el stock va siempre al maestro.
- Lo que cargás arriba es lo **general** y vale para todas. Acá cambiás solo la sucursal que se maneja distinto.
- **En el alta** hay que prender **Configurar distinto por sucursal**. Si queda apagado, todas usan lo general. Al editar, la lista está siempre a la vista; tocá **Modificar** para cambiarla.
- **Punto de stock**: el de esa sucursal. También se puede cambiar desde **Productos**, con el botón del depósito de la fila.
- **¿Dónde se lleva el stock?** y **En cierre**: solo si el producto tiene un producto maestro. Donde se cuenta en el maestro, el punto de stock no se usa.
- Debajo del nombre dice *Igual que el general* o *Distinta del general*. Una sucursal igual sigue los cambios que hagas arriba; una distinta conserva lo suyo.
- **Usar en todas**: pasa lo de esa sucursal al general y deja a todas iguales. **Volver al general**: descarta lo propio de esa sucursal.
- Todo se guarda junto, con **Guardar cambios** (o **Crear producto**).

## Disposición de la pantalla
Una sola ficha en franjas (*Datos*, *Stock y estado*, *Producto maestro / Presentación* y, al editar, *Por sucursal*) y los botones fijos abajo. En una computadora entra completa sin desplazarse, también dentro de Compras; con muchas sucursales la lista puede pasar de la pantalla. En el celular o en un panel angosto los campos quedan uno debajo del otro.

Verificado en pantalla (2026-12-25, base local): alta, edición con y sin producto maestro, y alta dentro de Compras; 1366 px y celular (390 px); claro y oscuro; avisos, código repetido y paso a edición con **Modificar**. *Por sucursal*: mismo día, con guardados reales en una copia de la base local con dos sucursales y con una sola. Guardados reales probados el mismo día en la empresa demo (una sucursal): alta en los tres modos, alta desde Compras, edición, carga continua en alta y edición, y edición simultánea.

## Leer el código con la cámara (2026-11-20)
El botón de la cámara exige **dos lecturas iguales seguidas**, separadas al menos **0,5 s** (antes la segunda tardaba 2 s), y acepta **EAN-8, EAN-13 y UPC-A** (12 dígitos: un EAN-13 que empieza con 0). Al aceptar, la cámara se cierra sola. El recuadro de la cámara es más alto (120 px) y muestra el **centro** de la imagen, que es lo que se lee. Detalle y consejos: concepto «Leer códigos de barra con la cámara del celular» (`conceptos/lectura-codigo-barra-camara.md`).

## Si otra persona guardó el producto mientras lo tenías abierto (desde 2026-12-24; solo bases Postgres)
Al guardar aparece un aviso con **quién lo modificó y cuándo**, por ejemplo *«Juan modificó … el 24/12/2026 a las 10:32, mientras tenías abierta esta pantalla. No se guardó nada…»*. Lo que cargaste sigue en pantalla: abrí el producto en otra pestaña para ver los datos actuales y hacé tu cambio ahí. También avisa si en el medio alguien le cambió solo el precio.
