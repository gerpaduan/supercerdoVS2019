---
pantalla: Pesadas.Index
titulo: Pesadas de la balanza
rol: admin
modulo: Ventas
orden: 10
permiso: solo administradores (verificado en `PesadasController.Index`: sin `Admin` muestra "Acceso denegado")
revisada: 2026-12-27
alias: pesado y no cobrado, historial de la balanza, pesada sin venta, kilos sin vender
---
## Para qué sirve
Ver lo que **se pesó en la balanza y no terminó en una venta**. La balanza guarda sola cada pesada, de cualquier marca que lea el agente (hoy Systel y Kretz). El cajero no ve nada nuevo.

**Sin venta no significa que falte plata.** También quedan así las pruebas, tapas, bolsas y repesadas, y las ventas que todavía no se terminaron o no se subieron.

## Cómo se usa
1. Menú **Pesadas de la balanza** (debajo de Actividades). Abre con las de hoy.
2. Filtros: **Desde** y **Hasta** (hasta 7 días por vez), **Sucursal**, **Vendedor** y **Balanza** (nombre de la PC y marca). **Buscar**.
3. Muestra las **sin venta** y las **anuladas**. **Ver todas** agrega las vendidas y las de otras pantallas; **Ver solo sin venta** vuelve.

## Leer el resultado
- Arriba, los totales en cantidad y kilos, y **Sin venta por caja** (y por día, si elegís más de uno). No hay importes: muchas pesadas no tienen producto.
- **Kilos**: el peso quieto más alto. Si hubo varios, abajo aparecen en orden: «1,670 → 1,115».
- **Producto en pantalla**: el que estaba elegido mientras se pesaba. Es una pista: puede haber quedado el del cliente anterior.
- **Resultado**:
  - **Vendida**: con el número de la venta, que la abre. Si se cobraron menos kilos de los que marcó la balanza, lo dice.
  - **Anulada en la venta**: se agregó a la venta y después se quitó.
  - **Sin venta**: no quedó en ninguna venta.
- **Quién**: el usuario que tenía abierta la pantalla. **Sin pantalla abierta**: se pesó sin ninguna pantalla leyendo la balanza.
- Si faltan números de pesada, un aviso dice cuántos: puede que se haya borrado el historial en esa PC, o que esa PC la use también otra empresa.

## Qué cuenta como una pesada
Empieza cuando la balanza sale de cero y termina cuando vuelve a cero. Se guarda si algún peso de **20 gramos o más** quedó quieto. Dos productos pesados sin volver a cero son una sola pesada.

## Qué hace falta
- Base Postgres. Con SQL Server la pantalla avisa y no aparece en el menú.
- El **agente de balanza 2.4.0 o más nuevo** en cada PC con balanza (ver [Utilidades](ayuda:pantalla/Home.Utilidades)). Con uno anterior todo sigue igual, sin historial.
- Que el **punto de venta de Ventas** se abra con conexión en esa PC: ahí se suben, una vez por minuto. Mientras tanto quedan guardadas en la PC.

## Notas y límites
- Se guardan **60 días** y se borran solas ([Configuraciones](ayuda:referencia/configuraciones)).
- Si se cierra el agente o se desenchufa la balanza, no queda registro.
- Si con el producto en la balanza se escribe el peso a mano, la pesada figura **sin venta**. Lo cargado a mano se ve en [Líneas de venta](ayuda:pantalla/Ventas.Lineas).
- Con una tara puesta se guarda el peso que marca la balanza.
- Una balanza por PC. Las que imprimen etiquetas y no están conectadas a la PC no dejan pesadas.
- Para buscar un corte que faltó en el balance: [Analizar faltantes](ayuda:pantalla/AnalisisFaltante.Index), «Qué dicen las pesadas».
- Verificado el 2026-12-26 en la pantalla real con una balanza simulada como Systel y como Kretz. PENDIENTE: probarlo con una balanza real de cada marca.

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Antes la pantalla cambiaba la fecha sola, sin avisar.
