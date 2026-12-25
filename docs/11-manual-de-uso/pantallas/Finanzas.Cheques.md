---
pantalla: Finanzas.Cheques
titulo: Cheques
rol: usuario
modulo: Finanzas
orden: 4
permiso: Finanza.VerCtasCtes (Cuentas corrientes)
revisada: 2026-12-25
---
## Para qué sirve
Ver los **cheques** cargados, filtrarlos por estado, número y fecha desde (al entrar, el último mes).

## Cuenta de producción
- Si la sesión es la **cuenta compartida de producción**, al entrar se pide tu **usuario y contraseña** (desde el 2026-12-22; antes aparecía «Acceso denegado»).
- Los permisos y los días que podés ver son los de **tu usuario**, no los de la cuenta compartida. Si tu usuario no tiene permiso, aparece «Acceso denegado» con el botón **Ingresar con otro usuario**.

## Permiso
Desde el 2026-12-22 es el de **Cuentas corrientes** (el permiso *Cheques* ya no se usa). **Ver** muestra los cheques hasta los días de *Ve hasta*; una fecha más vieja se recorta y se avisa. **Nuevo** y **Modificar** aparecen solo con **Ver y modificar**; se mira la **fecha de pago** del cheque contra los días de *Modifica hasta*.
- La identificación **vale mientras estés en Finanzas**; al ir a otra parte del sistema caduca.
- Un cheque guardado desde acá queda a tu nombre.

## Filtros
**Desde**, **Estado** y **N° de cheque** van en una fila y se aplican solos al cambiarlos (o con **Buscar**). Debajo se ve cuántos cheques hay y, a la derecha, **Nuevo cheque**.

## Resto de la pantalla
PENDIENTE: documentar columnas, alta y edición de cheques (no verificado contra el código en esta revisión).
