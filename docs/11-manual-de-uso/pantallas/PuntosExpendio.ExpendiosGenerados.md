---
pantalla: PuntosExpendio.ExpendiosGenerados
titulo: Expendios generados
rol: usuario
modulo: Punto de Expendio
orden: 2
permiso: Venta.PuntosExpendio (solo los sectores elegidos) o Venta.NuevaVenta (todos los sectores); sin ninguno la pantalla y los archivos PDF/Excel redirigen al inicio con un aviso
revisada: 2026-12-27
---
## Para qué sirve
Consultar **todos los expendios** de la empresa de un período (remitos, presupuestos, carnicería…), con sus líneas, de todas las sucursales y usuarios. Se puede ver **una tarjeta por expendio** o **una sola tabla con todas las líneas**, filtrar por cliente (eligiéndolo de una lista), y **exportar a PDF o Excel** lo que se ve.

## Cuenta de producción
- Si la sesión es la **cuenta compartida de producción**, al entrar se pide tu **usuario y contraseña** (desde el 2026-12-22; antes aparecía «Acceso denegado»).
- Los permisos y los días que podés ver son los de **tu usuario**, no los de la cuenta compartida. Si tu usuario no tiene permiso, aparece «Acceso denegado» con el botón **Ingresar con otro usuario**.
- **Cada persona ve solo sus sectores:** el listado, el filtro de sector, el PDF y el Excel muestran únicamente los marcados en su permiso *Puntos de expendio* (se eligen en la [ficha del usuario](ayuda:pantalla/Usuarios.Asistente)).
- La identificación **vale mientras estés en Puntos de expendio**; al ir a otra parte del sistema caduca.

## Filtros
- **Fecha desde / hasta**: al cambiarlas aparece el aviso *Cambiaste las fechas: tocá Buscar para actualizar* y **Buscar** se pone en ámbar; tocá **Buscar** para volver a consultar. Es lo único (junto con el cliente elegido) que se consulta al servidor.
- **Disposición en pantalla grande (desde 2026-10-30)**: los filtros van en **una sola fila** (si la pantalla es más angosta, por ejemplo con el menú lateral abierto, pasan a dos filas) y debajo hay **una barra** con los totales, el aviso de fechas y los botones *Ver solo líneas*, *PDF* y *Excel*. Desde el 2026-12-07 se ve así también en una **ventana angosta con mouse** (ver *En una ventana angosta con mouse*, más abajo). En el celular y la tablet queda como siempre.
- **Estado** (Pendiente / Asignado), **Sucursal**, **Sector**, **Usuario**, **Producto**: se aplican en el momento sobre lo ya cargado.
- **Cliente / Nro remito**: se puede **escribir** (busca por letras en la identificación del expendio o en el nro de remito, en el momento) o **elegir de una lista** con la lupa (o **F10**), de a uno o varios: así filtra **exactamente** por esas personas. Ver [cómo funciona el selector](ayuda:concepto/selector-cliente-vendedor-proveedor). La **✕** del campo quita la selección y vuelve a mostrar todos. Elegir o quitar una persona **vuelve a consultar** al servidor.
- **Producto**: busca por **código o descripción** y deja en cada expendio **solo las líneas de ese producto**; los kilos y el total de la tarjeta y de la barra de totales suman solo esas líneas, y un expendio sin ninguna línea del producto desaparece.

### Qué trae "una persona elegida"
Los expendios cuyo cliente se guardó con su id **o** cuya *Identificación cliente* es **igual** a la identificación de la persona (sin distinguir mayúsculas ni acentos). Es la misma regla del filtro *Persona* del modal de expendios del POS.

## Totales
La barra de arriba suma lo que se ve: **Expendios**, **Líneas**, **Kgs.** y **Total**. Se muestran con la misma letra que los encabezados de la tabla (desde 2026-10-30; antes iban en un tamaño de título). Ese día también se achicó la letra de la tabla *Ver solo líneas* (encabezado y contenido) para que entre sin desplazarse hacia los costados.

## Ver solo líneas
El botón **Ver solo líneas** cambia de una tarjeta por expendio a **una tabla con una fila por línea**; *Ver agrupado por expendio* vuelve a las tarjetas.
- Columnas: Fecha, Expendio, Estado, Cliente, Nro remito, Sector, Usuario, Sucursal, Código, Producto, Kgs., Precio, Total y un botón para abrir el **PDF** del expendio.
- **Ordenar**: tocá el título de una columna; otro toque invierte el orden (▲▼ marca la activa). Arranca por **Fecha**, de la más reciente a la más vieja.
- Los filtros y los totales funcionan igual en las dos vistas. El navegador **recuerda la vista elegida**.
- Los botones **Email** y **WhatsApp** de cada expendio solo están en la vista de tarjetas.

## Enviar por WhatsApp (desde el 2026-12-27)
El botón **WhatsApp** de cada tarjeta manda el mismo link de descarga que el [punto de expendio](ayuda:pantalla/PuntosExpendio.POS). En la ventana se ven los links ya enviados de ese expendio y se pueden anular. No aparece si el sistema usa SQL Server.

## Exportar a PDF o Excel
1. Dejá la pantalla como la querés (fechas ya aplicadas con **Buscar** y filtros).
2. Tocá **PDF** o **Excel**, arriba a la derecha. Se descarga `Expendios_generados_AAAAMMDD_HHMM.pdf` o `.xlsx`.
- Es el mismo formato que [Líneas de venta](ayuda:pantalla/Ventas.Lineas): un corte por expendio (banda con fecha, número, estado y total; una línea gris con **cliente, estado, sector, usuario, sucursal y nro de remito**; y sus líneas), el período, los **filtros activos** y los totales generales.
- El archivo respeta **lo que ves**: fechas y persona ya consultadas y todos los filtros. Con *Producto*, el total de cada expendio es el de las líneas listadas.
- Si no hay ningún expendio visible, avisa *No hay expendios para exportar* y no descarga nada.
- Excel: cantidades e importes son números. No hay *Excel compacto* en esta pantalla.

## Límites
- Sin persona elegida se cargan como máximo los **300 expendios más recientes** del rango; con persona, hasta **5000**. Si se llega al máximo, un aviso lo dice: acotá las fechas. Los exportes tienen el mismo tope.
- En **SQL Server** el expendio no guarda el id de la persona, así que elegir una persona filtra solo por identificación.

## En una ventana angosta con mouse (desde el 2026-12-07)
- Con la ventana **angosta** (menos de 1200 píxeles de ancho: ventana achicada, ventana independiente angosta, notebook con Windows al 125 %) y mouse, la pantalla se arma como en la computadora grande: los filtros van **compactos, en dos renglones** (fechas, estado, sucursal, sector y **Buscar**; cliente, producto y usuario) con los mismos anchos (si la ventana es muy angosta, alguno baja a otro renglón), y debajo **la barra** con los totales, el aviso de fechas y *Ver solo líneas*, *PDF* y *Excel* a la derecha.
- Lo que hay arriba del primer expendio pasa de unos 270 a unos 165 píxeles de alto (medido en una ventana de 1100 píxeles con el menú lateral abierto). En el celular y la tablet no cambia nada.

## Notas
- El listado (`ExpendiosGeneradosData`) valida el permiso y los sectores igual que la pantalla (desde el 2026-12-22).

## En el celular
- **Hora de Desde y Hasta (desde 2026-12-25):** al lado de la fecha hay un botón con la hora; abre una sola ventana con las horas y los minutos. Ver el concepto «Elegir la fecha y la hora desde el celular».

## Si «Hasta» queda antes que «Desde» (desde 2026-12-27)
- El campo se pone rojo, un aviso ofrece corregirlo con un toque y **Buscar** no busca hasta que esté bien. Ver [Aviso «Hasta» anterior a «Desde»](ayuda:concepto/hasta-anterior-a-desde).
- Tampoco se exporta a PDF ni a Excel.
