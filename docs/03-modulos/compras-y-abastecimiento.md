# Compras y abastecimiento

## Objetivo

Registrar el proceso de compras, recepcion, ordenes y abastecimiento interno.

## Secciones

- Pantallas involucradas
- Flujo principal
- Validaciones
- Impacto en stock
- Observaciones

## Modificar una compra cuyo egreso está en una caja ya cerrada — 2026-10-06

Solo las compras hechas desde el POS generan egreso de caja (tipo 19, `egresoscaja.idcompra`) y por lo tanto mueven una caja. `ComprasController.Guardar` busca ese egreso (`findEgresoCajaPorCompra`); si está en una caja **ya cerrada** responde `requiereConfirmacion` (libera antes el lock anti doble-submit) y `compras.js` reenvía el formulario con `ConfirmarCajaCerrada=true`. Desde el POS el egreso se actualiza con los datos nuevos; desde otra pantalla **no se toca** y compra y egreso pueden quedar distintos (el aviso lo dice). Queda un aviso en el cierre (`auditoriacierrecaja`, origen `COMPRA`). Solo Postgres. Ver `docs/03-modulos/caja-y-tesoreria.md`.

## Recuperación de borrador sin cerrar

Ver `docs/DECISIONS.md` "Borradores en servidor de Compras/Stock/Movimientos/Embutidos" (2026-09-22).

Alta/edición de una compra (`Compras/Editar`, `ComprasController.Guardar`) autoguarda el formulario en el servidor (tabla `borradorgenerico`, módulo `COMPRA`) mientras se arma, con `BorradorGenerico:Habilitado` (Postgres: prendido por defecto; SQL Server: opt-in desde 2026-09-23, ver `docs/DECISIONS.md` "Borradores en SQL Server"). Cualquier operador de la sucursal puede ver los borradores sin cerrar ("Compras sin cerrar", junto al botón Volver) y recuperarlos o descartarlos; uno ajeno exige autorización de supervisor. Al guardar la compra con éxito, el borrador se marca `FINALIZADA` (JS: `compras.js`, `marcarFinalizado`).

Un borrador **propio** que figura "En uso" (corte de luz/cuelgue, todavía dentro de `BorradorGenerico:MinutosSinLatidoInterrumpida`) se puede cargar igual confirmando "Cargar igual" (desde 2026-10-04; rota el `clientId`, ver `docs/DECISIONS.md` 2026-10-04). Descartar sigue esperando el umbral.

Con el feature apagado por config (default en SQL Server hasta activarlo), sigue el resguardo local de siempre: borrador en `localStorage` (banner "Recuperar/Limpiar borrador") y respaldo por captura de pantalla (`captura-respaldo.js`, botón "Activar respaldo automático", solo Chrome/Edge). Ambos mecanismos son mutuamente excluyentes con el borrador en servidor, nunca conviven.

## Eliminar una compra (2026-10-22)
- `Negocio.Compra.eliminarCompra` / `obtenerVistaPreviaEliminacion`; endpoints `Compras/PrevisualizarEliminar` (GET) y `Compras/Eliminar` (POST). Botón **Eliminar** en `Compras/Editar` (pantalla completa; no dentro del modal del POS ni de la cuenta corriente).
- Borra la compra y sus líneas (`corteporcompra` / `mediares`), guarda la foto completa en `auditoriaeliminaciones` + `auditoriaeliminacionlineas`, genera el **asiento contrario** `ELIMINADO - ...` en la cuenta corriente del proveedor si tenía uno vigente, un **egreso de caja opuesto** (fecha de hoy) si el egreso de la compra tenía monto, y recalcula `corteproveedor`. Todo en una transacción. Aviso al admin (campana).
- Pide motivo (10 a 300 caracteres) y **usuario y contraseña en cada eliminación**. Permiso = `Compra.ModificarCompra` de quien puso la clave. Se bloquea si hay pesajes vinculados a la compra.
- Detalle y alternativas: `docs/DECISIONS.md` (2026-10-22, «Eliminar compras, stock y movimientos»). Manual: `docs/11-manual-de-uso/pantallas/Compras.Editar.md`, `RegistrosEliminados.Index.md` y el concepto `eliminar-registros`.

## Titular propio y comprobantes del proveedor (2026-11-09)

Solo Postgres. Decisiones y alternativas descartadas: `docs/DECISIONS.md` (2026-11-09, «Compras: titular propio y comprobantes del proveedor»).

- **Datos:** `compras.idtitular` (NULL = principal), `compras.estadofactura` (`PENDIENTE` / `FACTURADA` / `NO_LLEVA`; NULL = anterior a la migración) y la tabla `comprobantescompra` (factura, notas de crédito y de débito con baja lógica y motivo). Una factura activa por compra; las notas exigen la factura. Índice único `(idempresa, idproveedor, tipocomprobante, ptovta, numero)` entre los no eliminados.
- **La deuda es el importe de la compra:** los comprobantes nunca tocan `movctacte`.
- **Código:** `Negocio/ComprobanteCompra.cs` (servicio), `Negocio/ValidacionComprobanteCompra.cs` (reglas puras), `Negocio/ResumenCtaCtePorTitular.cs` (resumen por titular), `Negocio/ClasificacionMedioPago.cs` (bancarizado vs efectivo), `DatosPostgres/ComprobanteCompraPg.cs`, `WebCore/Controllers/ComprasController.Comprobantes.cs` (acciones `Comprobantes`, `GuardarComprobante`, `EliminarComprobante`, `MarcarSinFactura`, `CambiarTitularCompra`), vistas `Compras/_ComprobantesCompra*.cshtml` y `wwwroot/Scripts/app/comprobantes-compra.js`.
- **Pantallas:** Compras/Index (filtros Factura y Titular, columnas, botón *Comprobantes* = bandeja de facturas pendientes), Compras/Editar (titular y «La factura vino con la mercadería» en el alta; bloque de solo lectura y botón *Comprobantes* al editar), Compras/Lineas (Titular).
- **Al eliminar una compra** sus comprobantes se dan de baja (`CompraPg.EjecutarEliminarCompra`, paso 5).
- **Configuración:** `Compras:AlicuotaIvaDefault`, `Compras:AlicuotasIva`.

## Lectura en voz alta (2026-12-22)

`compras.js` (`initLecturaVoz`) entrega a `lectura-voz.js` las líneas en el orden que se ve; solo lee, no toca la compra. Uso en `docs/11-manual-de-uso/pantallas/Compras.Editar.md`; decisión en `docs/DECISIONS.md` (2026-12-22 (h)). Tests: `WebCore.Tests/js/lectura-voz.test.js`.

## Últimos cargados y fecha mal escrita (2026-12-21)

- `Compras/Index?recientes=true`: `CompraPg.obtenerUltimasCargadas` (interfaz `Contratos/ICompraRecientesRepository.cs`, solo Postgres), por `creado` descendente. Qué ve cada usuario: `WebCore/Services/RegistrosRecientes.cs`.
- `Compras/Guardar` responde `tipoConfirmacion = "fechaSospechosa"` (`WebCore/Helpers/FechaSospechosaRespuesta.cs`) y `fecha-sospechosa-confirm.js` muestra el aviso. Regla única: `Negocio/FechaSospechosa.cs`; usarla al llevarlo a otros módulos.
- Un reenvío confirmado tiene que sumar su parámetro a lo ya confirmado (fecha, caja cerrada), no partir del formulario original: si no, los dos avisos se repiten sin fin.

Ver `docs/DECISIONS.md` (2026-12-21 (g)).

## Listado de a 100 (2026-12-21)

`Compras/Index` muestra de a 100 registros (`WebCore/Helpers/ListadoPorTramos.cs` + `wwwroot/Scripts/app/listado-por-tramos.js`); los totales salen de la lista completa. La consulta necesita un orden único (fecha + id) o los tramos pueden repetir o saltear filas. Ver `docs/DECISIONS.md` (2026-12-21 (e)).

`Compras/Lineas` también va de a 100 (2026-12-21): los totales, el orden y los filtros salen de `WebCore/Services/LineasListado.cs`; un filtro nuevo va en el servidor, no en `lineas-agrupadas.js`. Ver `docs/DECISIONS.md` (2026-12-21 (h)).

## Carga del listado «Líneas» (2026-12-21)

`Compras/Lineas` pide todas las compras con sus líneas a `Negocio.Compra.cargarComprasConLineas(ids)`. En Postgres son unas pocas consultas en total; en SQL Server las líneas se leen por compra, pero proveedores, sucursales, usuarios y productos una sola vez. No llamar en un bucle a los métodos de un solo registro desde un listado. Ver `docs/DECISIONS.md` (2026-12-21 (d)).

## Autorización al guardar sin permiso (2026-12-12)
`Compras/Guardar` rechaza con `requiereAutorizacion` (solo la pantalla completa ofrece autorizar). Endpoints: `AutorizacionRegistroController` (`ClaveOperador`, `Autorizar`, `Revocar`). Decisión: `WebCore/Helpers/PermisoRegistroHelper.cs`; regla de vigencia: `Negocio/AutorizacionesRegistro.cs`; auditoría: tabla `auditoriaautorizacionesregistro` (Postgres y SQL Server). Detalle en `docs/DECISIONS.md` (2026-12-12).

## Edición simultánea (2026-12-24, solo Postgres)

`Compras/Editar` manda la versión con la que se abrió (`CompraEditVm.VersionEdicion`) y `CompraPg.addOrEditCompra` la exige en el `UPDATE`, antes de borrar las líneas. Si cambió, tira `ConflictoEdicionException` y se deshace toda la transacción. Las acciones de comprobantes devuelven `versionAntes` y `versionDespues` (`ComprobantesOk`) para que el formulario abierto no quede viejo. Porqués y límites: `docs/DECISIONS.md` (2026-12-24 (e)).

El borrador de una compra ya guardada se carga sobre esa compra, no como una nueva: `docs/DECISIONS.md` (2026-12-24 (g)).
