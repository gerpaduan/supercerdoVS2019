---
pantalla: SystemAdministration.EliminarEmpresa
titulo: Eliminar empresa
rol: superadmin
modulo: Administración de la plataforma
orden: 3
alias: SystemAdministration.ConfirmarEliminarEmpresa, SystemAdministration.DescargarCopiaEmpresa
permiso: Super administrador
revisada: 2026-12-18
---
## Para qué sirve
Borrar una empresa **con todos sus datos**: productos, ventas, compras, clientes, cajas, usuarios, sucursales, todo. **No se puede deshacer.** Se usa sobre todo para sacar una [empresa demo](ayuda:pantalla/SystemAdministration.EditarEmpresa) cuando el cliente no contrató. Solo lo puede hacer el **super administrador**, y solo funciona con la base Postgres.

## Cómo se borra una empresa demo
1. Entrá a *Administración del sistema → [Empresas](ayuda:pantalla/SystemAdministration.Empresas)*.
2. En la fila de la empresa tocá **Eliminar**.
3. Mirá la lista **Qué se va a borrar**: cuántas filas hay en cada parte del sistema.
4. Abajo, en **Confirmar el borrado**, escribí el **CUIT** de la empresa (con o sin guiones) o su **razón social** tal cual aparece.
5. Escribí **tu contraseña**.
6. Tocá **Eliminar empresa y todos sus datos** y aceptá el último aviso.

Al terminar volvés al listado con el aviso *"Se eliminó la empresa…"* y la cantidad de filas borradas.

## Cómo se borra una empresa real (no demo)
Una empresa real tiene comprobantes que la ley obliga a guardar, por eso hay dos pasos más antes:
1. **Desactivala**: en [Editar empresa](ayuda:pantalla/SystemAdministration.EditarEmpresa) destildá *Empresa activa* y guardá.
2. En la pantalla **Eliminar**, tocá **Bajar copia**: se descarga un archivo `.zip` con todos sus datos. **Guardalo en un lugar seguro**: tiene datos personales de clientes y usuarios (no tiene contraseñas).
3. Después seguí los pasos 4 a 6 de arriba. La copia habilita el borrado por **24 horas**; si pasa más tiempo, bajá otra.

Cuánto tiempo hay que guardar la copia lo define tu contador.

## Cuándo no deja borrar
La pantalla dice el motivo en un recuadro amarillo:
- **Es la empresa con la que estás conectado**: no podés borrar la empresa en la que estás trabajando.
- **Es la empresa propia de la plataforma**: esa nunca se borra.
- **No es una empresa demo y está activa**: primero desactivala.
- **No es una empresa demo: primero bajá la copia**.
- **La empresa tiene un superadministrador** (lo avisa al confirmar): no se puede borrar.

Si escribís mal el CUIT o la razón social, o la contraseña, no se borra nada. Después de 5 contraseñas equivocadas hay que esperar unos minutos.

## Qué no se borra
- Los **datos compartidos** por todas las empresas (catálogo global, alícuotas de IVA, configuración de la plataforma).
- Los **certificados de ARCA** guardados por CUIT (en la base y en el servidor): pueden estar compartidos con otra empresa. Si hace falta sacarlos, se hace aparte.

## Qué queda registrado
Cada copia y cada borrado quedan anotados con quién lo hizo, cuándo, qué empresa y cuántas filas por tabla. Ese registro no se borra con la empresa.

Ver también: [mapa de configuraciones de la plataforma](ayuda:referencia/configuraciones-plataforma)
