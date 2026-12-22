---
pantalla: Finanzas.Pagos
titulo: Pagos y cobros
rol: usuario
modulo: Finanzas
orden: 2
permiso: Ver "Pagos"
revisada: 2026-12-22
---
## Para qué sirve
Ver en una sola lista todos los **pagos** y **cobros** de un período. Tocando una fila se abre el [pago o cobro](ayuda:pantalla/Finanzas.AddOrEditPago); **Volver** regresa a esta lista con los mismos filtros.

## Filtros
- **Persona o N° de recibo**, **Desde**, **Hasta** y **Operación** (pagos, cobros o los dos). Al entrar muestra el último mes. Se aplican con el botón de la lupa.
- **Titular:** solo si la empresa tiene 2 o más titulares.
- **Ver eliminados:** viene activado. Los eliminados siguen en la lista con la etiqueta **ELIMINADO** y el importe tachado.

## Últimos cargados (desde 2026-12-22; solo bases Postgres)
- **Por fecha** es el listado de siempre. **Últimos cargados** busca entre los últimos 500 pagos y cobros según **cuándo se cargaron**, del más nuevo al más viejo, tengan la fecha que tengan. Sirve para encontrar un pago o cobro que guardaste con la fecha equivocada y no aparece en el período.
- Si la fecha está a un mes o más del día en que se cargó, aparece la marca **Revisar fecha**.
- **Desde** y **Hasta** no se usan (se ven apagados). Los demás filtros buscan dentro de esos últimos.
- Si tu permiso para ver pagos está limitado por días, acá ves igual los que **cargaste vos**.
- **Cargado por** muestra también el día y la hora de la carga.

## En el celular
Cada pago o cobro se ve como una tarjeta encabezada por la persona.
