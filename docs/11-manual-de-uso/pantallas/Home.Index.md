---
pantalla: Home.Index
titulo: Tablero diario (inicio)
rol: usuario
modulo: Inicio
orden: 1
permiso: PENDIENTE (no verificado contra el código en esta revisión; lo que sí se sabe: los datos comerciales los ven solo los administradores, el estado de la balanza lo ve cualquiera)
revisada: 2026-12-30
---
## Para qué sirve
Pantalla de inicio: resumen del negocio en una sola pantalla (ventas, gráficos y últimos movimientos). Cada bloque se carga por separado, así que la pantalla aparece enseguida y los datos van llegando.

## Filtros
- Arriba hay una **franja de una sola línea** con el rótulo *Tablero diario* y los dos filtros: **Periodo** (*Hoy*, *Ultimos 7 dias*, *Este mes*) y **Sucursal**. Antes la franja era más alta y tenía además el título *Resumen del negocio en una sola pantalla* y una frase de ayuda; se quitaron para ganar lugar.
- El tablero abre en **Hoy** y, al cambiar un filtro, refresca cada bloque. El período y la sucursal elegidos quedan en la dirección de la página: al recargar (F5) o al volver de un registro se conservan (desde el 2026-12-27).
- En el celular los dos filtros ocupan cada uno una línea.

## Totales
Debajo de los filtros hay dos bloques:
- **Ventas**: el **total vendido** (la cifra grande), las **operaciones** (ventas cerradas), los **clientes** atendidos y el **ticket promedio** por venta. Arriba a la derecha dice a qué período y sucursal corresponden (por ejemplo *Hoy · Todas las sucursales*).
- **Cuentas corrientes**: lo que hay **a cobrar** (lo que nos deben, flecha verde) y **a pagar** (lo que debemos, flecha roja). Es el **saldo actual** de todo el sistema: no cambia con el período ni con la sucursal.

Los montos se muestran **sin centavos** para que entren en una línea; al pasar el mouse por encima aparece el importe exacto. Mientras cargan se ve un guion (—).

## Actividades
Lista de las **últimas 10** actividades del período (cambios de precio, ventas anuladas o con descuento manual, egresos, movimientos, compras, fórmulas, autorizaciones y advertencias del POS):
- Cada fila tiene un **icono** según el tipo, el tipo en letra chica, la descripción y la **hora** a la derecha: solo la hora si es de hoy, *ayer* y la hora si es de ayer, y si no el día y la hora (*08/11 11:05*).
- Las **advertencias del POS** (por ejemplo una sesión cerrada con una venta sin terminar) se ven en **ámbar**.
- Si la misma actividad se repite seguida, aparece **una sola vez** con un **×2**, **×3**, etc.
- Cuando la actividad es de una venta, el número de venta (*#48213*) abre su detalle, y **Volver** te trae de nuevo al tablero.
- **Ver todas** (arriba a la derecha) abre la pantalla completa de Actividades, con filtros y el detalle de cada advertencia.

## Sucursal en la que estás (desde el 2026-12-30)
En la barra de arriba, en todas las pantallas, está la sucursal en la que trabajás; tocala para cambiarla (ver [Sucursal actual](ayuda:concepto/sucursal-actual)). No es el filtro **Sucursal** del tablero: ese solo elige qué datos ves acá.

## Campana de notificaciones (desde el 2026-12-24)
Está en la barra de arriba de todo el sistema (no solo del Inicio). La ven los administradores; quien puede modificar presupuestos ve únicamente los presupuestos por vencer o vencidos de su sucursal. Los avisos vienen en grupos, con el total de cada uno:
- **Para decidir** (amarillo): presupuestos por vencer (desde 3 días antes) o vencidos, y certificado de ARCA por vencer. En los presupuestos, **Extender** abre el detalle para elegir los días y **Descartar** saca el aviso para siempre, solo para vos.
- **Para controlar** (rojo): pagos y registros eliminados, pagos con otra fecha, productos pesados sin agregar, cajas cerradas con una venta en curso, ventas o cajas sin conexión, una PC que perdió los datos del POS (desde 2026-12-26) y ventas o formularios descartados.
- **Quedó sin guardar** (azul): ventas y formularios que alguien dejó sin terminar.
- Al tocar un aviso de pago eliminado o con otra fecha, registro eliminado o certificado de ARCA se ve el motivo, un botón para **abrir el registro** en otra pestaña y **Marcar atendida**, que lo saca de la campana para todos los administradores.
- Los dos últimos grupos muestran 3 avisos; **Ver más** despliega el resto (hasta 20). Al pasar el mouse por un aviso se ve su fecha y hora exactas.

## Abrir un registro y volver al mismo lugar (desde el 2026-12-27)
Desde el tablero se abren ventas, movimientos, elaborados, pagos, cobros y cuentas corrientes. **Volver** (en pantallas anchas dice *Volver al tablero*) te trae de nuevo acá con el mismo período y sucursal, a la misma altura y con la fila resaltada; si la tenías desplegada, aparece desplegada. También pasa después de **guardar**, **anular** o **cancelar**.

- **Últimas 10 ventas**, **Últimos 5 elaborados** y **Últimos 5 movimientos:** tocar una fila la **despliega ahí mismo**; otro toque la cierra. Para ir a la pantalla del registro: **Abrir detalle** en las ventas y **Abrir completo** en elaborados y movimientos.
- **Top 10 deudores** y **Top 10 acreedores:** tocar la persona abre su **cuenta corriente** con los movimientos del último mes. Si desde ahí abrís una venta, **Volver** va primero a la cuenta y después al tablero.
- **Últimos pagos y cobros:** tocar uno lo abre.
- **Ver todos** (o **Ver todas**), arriba a la derecha de cada bloque, abre el listado completo.

## Elaborados y movimientos (desde el 2026-12-27)
- **Elaborados:** los últimos 5 del período y la sucursal elegidos, con kilos y quién lo hizo. **Los anulados no aparecen ni suman.** Debajo del título está el **total de kilos** y la cantidad de elaborados del período.
- **Fórmula secreta:** si no tenés autorización, el elaborado muestra un candado en lugar de los kilos, no se ven sus ingredientes y no entra en el total; el texto dice cuántos quedaron sin sumar.
- **Movimientos:** los últimos 5 **de todas las sucursales**; no dependen del período ni de la sucursal elegidos. Muestran origen y destino, kilos, cantidad de productos distintos y usuario.

## Tablas
Las tablas chicas del tablero (últimas ventas, elaborados, movimientos y finanzas) tienen los **encabezados** al mismo tamaño compacto que el resto del sistema.

## Resto de la pantalla
PENDIENTE: documentar los gráficos y los cheques, y qué ve quien no es administrador (no verificado contra el código en esta revisión).

## Estado de la balanza (2026-11-20)
- Si la balanza deja de mandar pesos nuevos (agente trabado o que no responde), el estado de la balanza del inicio pasa a **Desconectada** en vez de seguir mostrando el último peso. Mismo criterio que las pantallas de carga: ver `docs/DECISIONS.md` (2026-11-20, «Balanza: lectura vigente»). PENDIENTE: no se probó esta pantalla en el navegador (solo usa el cliente compartido ya probado).
