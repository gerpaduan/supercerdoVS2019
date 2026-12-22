---
pantalla: Elaborados.Formulas
titulo: Fórmulas
rol: usuario
modulo: Elaborados
orden: 4
permiso: Elaborado.VerFormulas (ver) / Elaborado.IngresoFormula (crear, modificar, eliminar)
revisada: 2026-12-22
---
## Para qué sirve
Ver el listado de **fórmulas** de los elaborados y, si tenés permiso de ingresar fórmulas, crearlas, modificarlas o eliminarlas.

## Cuenta de producción
- Si la sesión es la **cuenta compartida de producción**, al entrar se pide tu **usuario y contraseña** (desde el 2026-12-22; antes aparecía «Acceso denegado»).
- Los permisos y los días que podés ver son los de **tu usuario**, no los de la cuenta compartida. Si tu usuario no tiene permiso, aparece «Acceso denegado» con el botón **Ingresar con otro usuario**.
- La identificación **vale mientras estés en Elaborados**; al ir a otra parte del sistema caduca.
- Crear, modificar y eliminar fórmulas se decide con tu usuario. El botón para crear un producto nuevo desde la fórmula sigue el permiso de la cuenta de la sesión.

## Fórmula secreta
Las fórmulas marcadas como [secretas](ayuda:concepto/formula-secreta) llevan un **candado** junto al nombre del elaborado. Esta pantalla muestra el detalle de todas las fórmulas a quien tiene permiso de **ver fórmulas**, sin pedir usuario y contraseña: el permiso es el que protege la pantalla. El pedido de usuario y contraseña se hace en las pantallas donde se carga y consulta la producción (Ingreso rápido, Carga, detalle y líneas).

## Resto de la pantalla
PENDIENTE: documentar búsqueda, detalle desplegable y botones (no verificado contra el código en esta revisión).

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, las **pestañas** de Elaborados van en un solo renglón, más chicas (si no entran, se deslizan de costado).
- Debajo, en un mismo renglón: el filtro *Elaborado* (con la etiqueta a la izquierda) y **Buscar**, el interruptor **Ver detalles** y **Nueva formula**.
- Lo que hay arriba de la tabla pasa de unos 323 a unos 100 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular, la tablet y las pantallas de 1200 píxeles o más no cambia nada.

## En el celular
Cada fórmula se muestra como una **tarjeta**: arriba el elaborado (con el candado si es secreta) y el número de fórmula en gris a la derecha, el código debajo, *Creado* y *Actualizado* en dos columnas, y los botones **Ver**, **Eliminar** y **Detalles**. **Detalles** despliega la receta (si tiene) y los ingredientes como lista: ingrediente y porcentaje arriba, código abajo, y un rayo verde si el ingrediente es **Auto** (se agrega solo al guardar el elaborado) o gris si se carga a mano. En la computadora sigue la tabla de siempre.

## Eliminar una fórmula (desde 2026-12-21)
Hace falta el mismo permiso que para cargarla. Sin él, el sistema responde «No tenés permiso para eliminar fórmulas».
