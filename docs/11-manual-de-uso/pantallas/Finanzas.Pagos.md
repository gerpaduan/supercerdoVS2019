---
pantalla: Finanzas.Pagos
titulo: Pagos y cobros
rol: usuario
modulo: Finanzas
orden: 2
permiso: Finanza.VerCtasCtes (Cuentas corrientes)
revisada: 2026-12-27
---
## Para qué sirve
Ver en una sola lista todos los **pagos** y **cobros** de un período. Tocando una fila se abre el [pago o cobro](ayuda:pantalla/Finanzas.AddOrEditPago); **Volver** regresa a esta lista con los mismos filtros.

## Cuenta de producción
- Si la sesión es la **cuenta compartida de producción**, al entrar se pide tu **usuario y contraseña** (desde el 2026-12-22; antes aparecía «Acceso denegado»).
- Los permisos y los días que podés ver son los de **tu usuario**, no los de la cuenta compartida. Si tu usuario no tiene permiso, aparece «Acceso denegado» con el botón **Ingresar con otro usuario**.
- La identificación **vale mientras estés en Finanzas**; al ir a otra parte del sistema caduca.
- Modificar, cambiar de persona o eliminar un pago o cobro se decide con tu usuario y queda registrado a tu nombre.

## Filtros
- **Persona o N° de recibo**, **Desde**, **Hasta** y **Operación** (pagos, cobros o los dos). Al entrar muestra el último mes. Se aplican con **Buscar**.
- **Titular:** solo si la empresa tiene 2 o más titulares.
- **Ver eliminados:** está en la barra debajo de los filtros y se aplica al tocarlo. Viene activado. Los eliminados siguen en la lista con la etiqueta **ELIMINADO** y el importe tachado.

En la computadora, los nombres, titulares y recibos largos se cortan con «…»; el texto completo aparece al dejar el mouse encima.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 pagos y cobros según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un pago o cobro que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados). Los demás filtros buscan dentro de esos últimos.
- Si tu permiso para ver pagos está limitado por días, acá ves igual los que **cargaste vos**.
- **Días:** la lista muestra hasta los días de *Ve hasta* del permiso **Cuentas corrientes**; si elegís una fecha más vieja, se recorta y un aviso lo dice. Para cargar, modificar o eliminar hace falta **Ver y modificar**, con fecha dentro de *Modifica hasta*.
- **Cargado por** muestra también el día y la hora de la carga.

## En el celular
Cada pago o cobro se ve como una tarjeta encabezada por la persona.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
