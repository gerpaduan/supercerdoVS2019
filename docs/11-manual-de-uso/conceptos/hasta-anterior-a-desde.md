---
titulo: Aviso «Hasta» anterior a «Desde»
rol: usuario
modulo: Cargas y ventas
orden: 42
revisada: 2026-12-27
---
# Aviso «Hasta» anterior a «Desde»

En todas las pantallas con **Desde** y **Hasta**, si *Hasta* queda antes que *Desde* (por fecha o por hora), el campo *Hasta* se pone rojo y debajo aparece un aviso: *Es anterior a Desde (27/12 08:00).* Si es el mismo día, *La hora es anterior a Desde (14:00).*

## Cómo se corrige
- **Con un toque:** el botón del aviso, por ejemplo **Usar 27/12 23:59**, pone *Hasta* al final del día de *Desde* (si la pantalla no usa hora, el mismo día). Después tocá **Buscar**. Al elegir entre cierres de stock no hay botón: elegí otro cierre.
- **A mano:** cambiá cualquiera de las dos fechas; el aviso se va solo.

## Qué pasa mientras tanto
- **Buscar** (o Enter) no busca: el campo se mueve un instante y el cursor va a *Hasta*. La lista que estabas viendo queda como estaba.
- El sistema **nunca cambia una fecha por su cuenta**.
- El calendario de *Hasta* muestra en gris los días anteriores a *Desde*.
- Si entrás con un enlace guardado que tiene las fechas al revés, la pantalla abre con el aviso y sin buscar.

## Notas
- **Desde y Hasta iguales** se puede, salvo en **Análisis de faltante** y **Nueva liquidación**, donde *Hasta* tiene que ser posterior.
- Vale para los filtros, los exportes a Excel y PDF, la carga de vacaciones y las comisiones electrónicas.
- En **Últimos cargados** las fechas no se usan, así que no avisa.
