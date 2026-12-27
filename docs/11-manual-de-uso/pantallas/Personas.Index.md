---
pantalla: Personas.Index
titulo: Personas
rol: usuario
modulo: Personas
orden: 1
permiso: sin permiso propio para entrar; el icono de cuenta corriente exige el permiso Cuentas corrientes o POS - Ctas.Ctes Persona
revisada: 2026-12-27
---
## Para qué sirve
Buscar **clientes, proveedores y demás personas** de la empresa, abrir su ficha y llegar a su cuenta corriente. Se llega desde **Personas** en el menú.

## Buscar y filtrar
- Todo está en **una sola fila**: el cuadro de búsqueda, la **condición de IVA**, **Limpiar** y **Nueva persona**.
- El cuadro filtra **mientras escribís**, por razón social, CUIT o identificación. No hace falta apretar un botón; con **Enter** también se busca.
- **Condición IVA** muestra solo las personas de esa condición (Consumidor Final, Responsable Inscripto, Monotributista, Exento). Se combina con el texto escrito y también filtra al cambiarla. **Todas las condiciones IVA** quita el filtro.
- **Limpiar** vuelve a la lista completa, sin texto ni condición.

## Columnas y acciones
- Columnas: ID, Identificación, Razón social, IVA, CUIT, Teléfono, Domicilio, Ciudad, Otros datos y Acciones. Una persona con **cuenta corriente reservada** lleva la etiqueta **Reservada**.
- **Ver persona** abre la ficha ([Ver / modificar persona](Personas.Editar.md)). Las personas en gris son **globales** (compartidas por todas las empresas): desde una empresa no se pueden abrir y el botón queda deshabilitado.
- El **icono de cuenta corriente** (al lado de Ver persona) abre la [cuenta corriente](Finanzas.CtaCtePersona.md) de esa persona y, al volver, regresa a este listado con el mismo filtro. Lo ven los usuarios con el permiso *Cuentas corrientes* o *POS - Ctas.Ctes Persona* y las cuentas de producción (que se identifican al entrar). Sin ese permiso el icono no aparece.

## En el celular
Cada persona es una tarjeta: arriba la razón social y, debajo, solo los datos que tienen valor. **Ver persona** y el icono de cuenta corriente quedan al pie de la tarjeta. El filtro de IVA ocupa todo el ancho.

## Volver de un registro (2026-12-27)

- Al abrir un registro con **Ver persona** y después tocar **Volver** o **Cancelar**, o al guardarlo o eliminarlo, volvés a este listado con los mismos filtros, a la misma altura, y el registro queda **resaltado en celeste**.
- Lo escrito en la búsqueda y la condición de IVA quedan en la dirección de la página: también se conservan con **F5** y al volver de la cuenta corriente.
