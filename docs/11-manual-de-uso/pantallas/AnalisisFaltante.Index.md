---
pantalla: AnalisisFaltante.Index
titulo: Analizar faltantes
rol: admin
modulo: Stock
orden: 8
permiso: Stock.VerStock (sin el permiso se muestra "Acceso denegado")
revisada: 2026-12-27
alias: con qué código se vendió, faltante, balance, vendido de más, código equivocado
---
## Para qué sirve
Cuando el balance de stock (reporte **Cierre Stock**) da un **faltante** de un producto, muchas veces es porque el vendedor **lo cobró con otro código**. Esta pantalla busca, en la sucursal y el período del balance, **qué otro código pudo haberse usado** y muestra las **ventas sospechosas** (fecha, hora, vendedor y ticket) para revisarlas. Ejemplo real: en San Lorenzo, el 18/11 a las 18:40 se cobraron 2,085 kg de *osobuco* que eran *matambre*.

Es solo de consulta: no cambia ventas ni stock. **Sugiere sospechosos, no prueba qué pasó**: si ningún código encaja, puede ser merma, un error de conteo u otra causa, y la pantalla lo dice.

## Cómo se abre
- Desde **Reportes → Cierre Stock**: en cada fila con faltante positivo (↑ Faltó mercadería) aparece el enlace **¿Con qué se vendió?**. Abre esta pantalla en otra pestaña con la sucursal, los dos cierres, el producto y la cantidad ya cargados, y analiza sola.
- Desde el menú **Stock → Analizar faltantes**, para cargar el caso a mano.

## Cómo se usa
1. Elegí la **Sucursal**.
2. Elegí el período: **Desde (cierre)** y **Hasta (cierre)** son los cierres de stock de esa sucursal (al abrir vienen el anteúltimo y el último). Con **Otras fechas** se eligen fechas libres, pero entonces **no hay balance**: solo se analizan las ventas (se avisa arriba del resultado).
3. En **Faltó** elegí el producto y en **Kg que faltaron** (o **Unidades**, si el producto es por unidad) cuánto faltó. Debajo se ve el peso promedio de la pieza si el producto lo tiene cargado.
4. **Margen ± gramos** (o **± unidades**): el faltante nunca da exacto; una venta o un vendido de más "encaja" si está dentro de lo que faltó ± ese margen y además es al menos la mitad de lo que faltó (o lo que faltó, al menos la mitad de él). Por defecto 200 g y 1 unidad.
5. **Analizar**. Con *— Solo ver el reparto del período —* en *Faltó* se ve solo el reparto (abajo), sin candidatos.

## Leer el resultado
### Candidatos
Tabla con los códigos que pudieron absorber el faltante, ordenados por **Puntaje** (0 a 1; más alto = más sospechoso). Solo aparecen productos de la misma unidad que el faltante, distintos de él, y con al menos una señal fuerte (balance, pesada, pieza o ritmo).
- **Vend. de más**: lo que ese producto dio de más en el balance del período.
- **Impacto**: plata que se dejó de cobrar (−) o que se cobró de más (+) si en realidad era el producto que faltó. Si hay una venta que encaja, se calcula con esa venta; si no, con la cantidad que faltó y la diferencia de precio por kilo.
- **Por qué** (etiquetas):
  - **balance**: su vendido de más se parece a lo que faltó (resaltada si entra en el margen).
  - **su sobrante explica a X**: ese vendido de más ya quedó asignado a otro faltante en el reparto; pesa menos en el puntaje.
  - **pesada N kg**: hay una venta de ese producto que pesa lo que faltó (± margen, y proporcional como en el reparto). Es la señal del caso real.
  - **peso de pieza**: hay ventas de ese producto con un peso **fuera de su promedio por pieza** que, en cambio, encaja con piezas del producto que faltó.
  - **+N sobre su ritmo**: en el período vendió más que su ritmo normal de las semanas anteriores.
  - **código A↔B**: los códigos difieren en un dígito o en dos dígitos invertidos (posible error de tipeo).
  - **precio parecido**: precio por kilo cercano y misma familia de producto.

Tocá una fila (o Enter) para ver sus **ventas sospechosas** (la primera viene abierta): fecha y hora, venta, vendedor, con qué producto se cobró, kg, $/kg, marcas e impacto. **Ver venta** abre el detalle de la venta en otra pestaña. Marcas:
- **≈ faltante**: la venta pesa lo que faltó.
- **= N piezas de X**: el peso coincide con 1, 2 o 3 piezas promedio del producto que faltó.
- **fuera de su promedio**: el peso no corresponde a piezas del producto con que se cobró.

### Qué dicen las pesadas (desde 2026-12-26, solo administradores)
Debajo de los candidatos, para productos por kilo, compara el faltante con lo que **pesó la balanza** en esa sucursal y ese período. Va de lo más firme a lo más débil, con los kilos que suma cada grupo:
1. **Se pesó con ese corte en pantalla y no se vendió** (o se quitó de la venta). Puede incluir repesadas: el mismo corte pesado de nuevo y después vendido.
2. **Se pesó con ese corte en pantalla y se cobró con otro código**, con el producto cobrado y la venta.
3. **Se vendió ese corte con menos kilos de los que marcó la balanza**, con la diferencia.
4. **Posibles**: pesadas sin venta y sin producto en pantalla cuyo peso se parece al faltante o a piezas de ese corte. No se suman a lo anterior.

Una pesada nunca se cuenta en dos grupos. En las ventas sospechosas se agregan las marcas **balanza N** (lo que marcó la balanza) y **X en pantalla** (el corte que falta estaba elegido al pesar).
- **El puntaje de los candidatos no cambia** por las pesadas.
- Si el período empieza antes que las pesadas guardadas, avisa desde cuándo hay: lo anterior no se puede verificar. Se guardan 60 días.
- Que no aparezca nada no prueba que no pasó: hace falta el agente de balanza 2.4.0 en cada PC. Ver [Pesadas de la balanza](ayuda:pantalla/Pesadas.Index).

### Reparto de sobrantes entre los faltantes del período
Con balance, **debajo de los candidatos y plegado** (se abre tocando el título, que ya dice cuántos faltantes hay, cuántos quedaron explicados y qué pasó con el producto analizado) se listan **todos los faltantes** del período y, para cada uno, el **vendido de más** de otro producto que mejor lo explica: de la misma unidad (kilos con kilos, unidades con unidades), dentro del margen **y proporcional** (la cantidad menor tiene que ser al menos la mitad de la mayor: 1 g vendido de más no explica 55 g que faltaron aunque entre en el margen de 200 g). Si en *Faltó* se eligió *Solo ver el reparto*, viene abierto. Cada vendido de más se usa **una sola vez**, empezando por los pares más parecidos: así un mismo sobrante no "explica" dos faltantes.
- **Explicado**: «Matambre +2,194 ← Osobucco −2,045».
- **Sin explicación**: ningún vendido de más libre encaja. Se muestra el más cercano como pista; si ya explica otro faltante, se dice.
- **Analizar** (en cada faltante) carga ese producto y cantidad y analiza.

## Peso promedio de la pieza
La señal de pieza usa el **peso promedio** que la empresa cargó en cada producto (Productos → editar, campo **Promedio**). Un peso se considera normal si está dentro del **promedio ± 25 %** (con 1 kg de promedio: de 0,75 a 1,25 kg; 0,6 kg o 1,5 kg quedan sospechosos). También se aceptan 2 o 3 piezas juntas, con un margen que crece más despacio que el peso (2 piezas de 1 kg: de 1,65 a 2,35 kg). Sin promedio cargado esa señal no se usa y la pantalla lo avisa.

## Notas y límites
- Solo funciona cuando el sistema usa Postgres; con otro motor la pantalla avisa y no analiza.
- El balance es el mismo del reporte **Cierre Stock** (con la jerarquía de productos madre/hija): un producto vendido como corte cuenta para el que lleva el stock.
- No se cuentan las ventas anuladas ni las líneas anuladas.
- Los valores por defecto (margen, proporción mínima, ±25 %, piezas, semanas de ritmo, pesos del puntaje) se cambian en la configuración del servidor: ver [configuraciones](ayuda:referencia/configuraciones).
- PENDIENTE: capturas de pantalla; ajustar el ±25 % y los pesos del puntaje con más casos reales.

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Acá *Hasta* tiene que ser **posterior**: tampoco pueden ser iguales. Entre cierres no hay botón para corregir: elegí otro cierre.
