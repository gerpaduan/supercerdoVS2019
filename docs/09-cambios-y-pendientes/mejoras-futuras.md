# Mejoras futuras

## Objetivo

Guardar ideas o necesidades detectadas que no forman parte del comportamiento actual confirmado.

## Secciones

- Mejora propuesta
- Problema que resuelve
- Impacto esperado
- Prioridad

## Balanza: historial de pesadas para detectar lo que no se vendió (segunda parte de la etapa 2 del POS sin conexión, AGENDADA el 2026-12-25)

- **Contexto:** la primera parte (aviso si una PC perdió sus datos y tiempo sin conexión en el cierre) está hecha: `docs/DECISIONS.md` 2026-12-26.
- **Balanza (revisado el 2026-12-26):** cruzar pesadas contra líneas de venta. El agente (`Carnisys.Balanza.Agent`) hoy **no guarda historial**: solo unas lecturas recientes en memoria (`BalanzaReaderService`) y un log de errores de 14 días (`AgentLog`). Hay que agregarlo, y publicar una versión nueva del agente en cada PC.
  - **Pedido (usuario):** guardar **todas** las pesadas estables (una por pesada, no cada lectura), con borrado automático a los **60 días** (confirmado el 2026-12-26). La pantalla muestra solo las que no terminaron en una venta, con un botón para ver todas, y el total por caja y por día; sin aviso en la campana por cada una (también quedan sin venta pruebas, tapas y repesadas).
  - **Volumen medido (base local, últimos 90 días):** líneas pesadas por día, 132 de promedio y 349 de máximo en la sucursal 1; 38 y 192 en la 2. Suponiendo 3 pesadas por línea y 500 bytes por registro (lo que ocupa hoy `lineaventa` con índices): 0,25 MB por día, unos 4 MB en 15 días y 15 MB en 60. PENDIENTE medir las pesadas reales por línea.
- **Estudio del 2026-12-26 (contra el código y la base local), lo que falta para empezar:**
  - **Pesada y venta:** `lineaventa` no guarda hora ni PC, así que comparar después por peso daría errores. Propuesta: que el agente numere cada pesada y el POS (normal y sin conexión) guarde ese número en la línea al agregarla.
  - **Agente de balanza:** no habla con el servidor (solo `127.0.0.1:5100`, CORS `*`): el historial lo tendría que subir el navegador, limitado a los orígenes permitidos. Si se cierra el agente o se borra su archivo, el salto en la numeración lo delata.
  - **Qué es una pesada:** falta la regla (de 0 a peso estable a 0, mínimo de kg y de segundos). Se puede ajustar con las capturas de Systel de `WebCore.Tests/js/fixtures`; de Kretz no hay.
  - **Dónde rige:** solo Postgres. En San Lorenzo, además, la balanza la lee el CarniSys de escritorio (COM3), sin agente (verificado el 2026-12-08).
- **Sin evaluar:** que el agente guarde además una copia de la bitácora de ventas sin conexión en un archivo propio y la entregue al volver la conexión.
## Facturación en lote (agendado 2026-11-26)

- **Mejora propuesta:** pantalla para facturar varias ventas juntas, a la que se llega desde el aviso que muestra el POS al subir las ventas hechas sin conexión y también desde Ventas / Facturas.
  - Filtros por fecha, forma de pago (**incluido Efectivo**), sucursal, «hecha sin conexión» y «pendiente de facturar»; elegir todas o algunas.
  - Las que AFIP rechace van a un apartado de errores con su motivo. Si el motivo es una fecha fuera de rango, proponer la fecha actual: revisar una por una o aplicar la misma fecha a todas.
  - Reusar `VentasController.GenerarFactura` / `AFIP.GenerarFacturaService`, de a una y en secuencia (la numeración `FECompUltimoAutorizado`+1 no tiene bloqueo, ver `docs/06-datos-e-integraciones/afip-y-facturacion.md`).
  - PENDIENTE: averiguar cuántos días hacia atrás admite AFIP la fecha de emisión para productos (no inventar el límite).
- **Problema que resuelve:** sin conexión no se puede facturar; las ventas con tarjeta, QR o transferencia quedan «pendiente de facturar» y hoy se facturan de a una desde Mis ventas.
- **Impacto esperado:** menos trabajo manual después de un corte de internet.
- **Prioridad:** media. El usuario pidió dejarlo para después (2026-11-26).

## Mis ventas: marcar y filtrar las ventas hechas sin conexión (2026-11-26)

- **Mejora propuesta:** en Mis ventas y en el listado de Ventas, una marca para las ventas subidas desde el POS sin conexión («llegó tarde», «para facturar», «precio distinto») y un filtro por origen. Los datos ya están en `posclaveunica`.
- **Problema que resuelve:** hoy esas marcas solo se ven en el aviso del cierre de caja.
- **Impacto esperado:** revisar y facturar después de un corte sin buscar a mano.
- **Prioridad:** media. Quedó fuera de la primera entrega del POS sin conexión para no tocar las consultas de los listados (ver `docs/DECISIONS.md` 2026-11-26 e).
