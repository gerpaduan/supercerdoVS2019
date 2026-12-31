---
pantalla: Home.Utilidades
titulo: Utilidades (contador de billetes, aplicaciones con ícono propio y agentes locales)
rol: usuario
modulo: Configuración
orden: 1
permiso: ninguno (el ítem Utilidades del menú Configuración lo ve todo usuario; verificado en `Views/Shared/_Layout.cshtml`)
revisada: 2026-12-31
---
## Para qué sirve
Reúne las herramientas auxiliares que cualquier usuario puede necesitar sin entrar a otra pantalla: el **contador de billetes** y la descarga de los **agentes locales** (impresora y balanza) que se instalan en cada PC.

## Instalar los agentes paso a paso
El agente de impresión imprime los tickets y el de balanza lee el peso. Se instalan una sola vez en cada computadora. La primera vez, Chrome y Windows pueden mostrar avisos: es normal, porque todavía son programas poco conocidos.

![Video: instalar los agentes de impresión y balanza, y comprobar el peso](media:Home.Utilidades/tutorial-agentes.mp4)

El video dura 3:11 y la balanza empieza en 1:23. Los avisos están dibujados: en tu computadora pueden verse un poco distintos.

### Agente de impresión
1. En **Agentes de esta PC**, tocá **Instalar** en *Agente de impresión*.
2. Si Chrome frena el archivo, fijate que se llame `CarniSys.PrintAgent.exe` y tocá **Conservar** o **Descargar de todos modos**. Si no ves el aviso, apretá **Ctrl + J**.
3. Tocá el archivo para abrirlo. Si aparece «Windows protegió su PC», tocá **Más información** y después **Ejecutar de todas formas**.
4. Esperá a que termine. No pide ninguna clave.
5. Elegí tu impresora de tickets en la lista y tocá **Guardar**.

### Agente de balanza
Sirve para balanzas Systel y Kretz.
1. Conectá el cable de la balanza a la computadora y prendela.
2. En **Agentes de esta PC**, tocá **Instalar** en *Agente de balanza*. Si ya tenés el de impresión, se baja solo. Si aparecen los avisos, permitilos igual que antes; este archivo se llama `Carnisys.Balanza.Agent.exe`.
3. El instalador busca en qué puerto está la balanza y lo muestra, por ejemplo «Balanza encontrada en COM3 (Systel)».
4. **Comprobá el peso:** hacé doble clic en el ícono de la balanza, junto al reloj de Windows (si no lo ves, tocá la flechita ^). Sin nada encima tiene que marcar 0,000. Poné algo y esperá a que diga **estable**: el número tiene que ser el mismo que muestra la balanza.

**Si no encuentra la balanza:** se abre esa misma ventana. Revisá que esté prendida y con el cable conectado, tocá **Buscar balanza automáticamente** y, cuando diga «Balanza encontrada», tocá **Guardar**.

### Importante
- Permití **solo** archivos que bajaste desde CarniSys y que se llamen como los de arriba. Con cualquier otro, hacele caso al aviso.
- Si Windows no te deja continuar, no desactives nada: escribinos y te ayudamos.
- Cuando haya una versión nueva, tocá **Actualizar** en esta misma pantalla. El detalle está más abajo, en [Agentes de esta PC](#agentes-de-esta-pc-desde-2026-12-09).

Voz del video: Piper, voz «daniela» (es_AR) de rhasspy/piper-voices, entrenada con el corpus OpenSLR 61 (licencia CC BY-SA 4.0).

## Contador de billetes
- Arriba de la pantalla hay una tarjeta **Contador de billetes** con el botón **Abrir contador**. También se abre con **Alt + B** desde esta pantalla y desde cualquier otra pantalla del sistema con menú lateral, siempre que no haya una ventana (modal) abierta; si la hay y no trae su propio botón del contador, Alt + B no hace nada. En el punto de venta Alt + B / F3 abren el mismo contador.
- Se abre la misma calculadora que usa el punto de venta con **F3**: se carga la cantidad de billetes de cada denominación y las monedas, y suma el total.
- Funciona **suelta**: no vuelca el total en ningún campo. Al **Aceptar** con un total mayor a cero ofrece qué hacer con el conteo: no imprimir, ticket, PDF o WhatsApp. Es el mismo modal de siempre, no tiene configuración propia.
- Atajos dentro del contador: **Alt + Enter** acepta, **Esc** o **Alt + C** cierran (si hay algo contado pregunta antes).

## Aplicaciones con ícono propio (desde 2026-12-31)
Podés instalar **Punto de venta**, **Movimientos**, **Elaborados**, **Stock**, **Punto de expendio** y **Existencia por sucursal** como aplicaciones aparte. Cada una tiene su nombre, su ícono y su ventana, sin menú lateral. **CarniSys queda instalada como está:** no hay que desinstalarla.

1. Marcá las que quieras, o tocá **Marcar todas**.
2. Tocá **Instalar seleccionadas**. Abajo aparece el asistente con la primera.
3. Tocá **Instalar …** y confirmá en el cartel del navegador. La primera vez pide además permiso para instalar aplicaciones: tocá **Permitir**.
4. El asistente pasa solo a la siguiente. **Omitir** la saltea.

- El navegador pide un clic y una confirmación **por cada aplicación**: no se pueden instalar todas con un solo clic. Al instalarse, puede abrir su ventana: volvé a CarniSys para seguir con la próxima.
- **Si el cartel dice «Abrir con»**, esa aplicación ya estaba instalada: tocá **Cancelar** y después **Omitir**.
- **Para dejarla en la barra de tareas:** clic derecho sobre el ícono → **Anclar a la barra de tareas**.
- **Qué hace falta:** una computadora con Chrome o Edge **158 o más nuevo**, entrando por la dirección de internet del sistema (https), no por la IP. Si algo falta, la tarjeta lo dice en lugar de mostrar los botones. En el celular no se puede.
- **Si dice que está bloqueado:** en algún momento se tocó **Bloquear**. Se cambia en los permisos del sitio, desde el ícono a la izquierda de la dirección.
- **Tamaño al abrir:** la primera vez, cada aplicación ocupa la **mitad del ancho de la pantalla**. Después se abre con el tamaño que le hayas dejado. Si la desinstalás y la volvés a instalar desde acá, arranca otra vez a la mitad, salvo que la hayas dejado maximizada.
- En cada aplicación solo se usa esa pantalla: los enlaces a otras secciones muestran «No disponible en esta ventana». **Volver** y **Cancelar** llevan al listado de la propia aplicación.
- Para sacar una aplicación: abrila, menú ⋮ → **Desinstalar**.
- El administrador del sistema puede ocultar esta tarjeta con `Pwa:MiniAppsInstalables` (ver [configuraciones de plataforma](ayuda:referencia/configuraciones-plataforma)). Las ya instaladas siguen andando.
- Si por error se instaló una app llamada **CarniSys** (la app general), se desinstala desde `chrome://apps` (clic derecho → Quitar).
- **Menú lateral:** solo las apps instaladas desde acá abren sin menú. La app general **CarniSys** y cualquier pestaña del navegador muestran el menú de siempre, aunque entres a Stock, Movimientos, Elaborados o al POS; la ventana de **Abrir en ventana** va sin menú. Si instalaste Punto de venta, Punto de expendio o Existencia antes del 2026-11-17, desinstalalas y volvé a instalarlas desde acá.
- **Clic derecho en el menú lateral:** sobre cualquier opción del menú (no sobre los encabezados que se despliegan, como «Stock» o «Configuración») se abre un menú propio, para trabajar en otra pantalla **sin salir de la actual** (por ejemplo, con filtros aplicados). En Stock › Gestión de stock, Existencia por sucursales, Movimientos, Elaborados, Punto de venta y Punto de expendio ofrece **Abrir ventana de la app** (una ventana sin menú lateral; repetirla trae al frente la que ya está abierta, sin recargarla). En el resto de las pantallas ofrece **Abrir en ventana independiente**. En **Punto de venta**, si ya hay un POS abierto de tu usuario y sucursal, **Abrir ventana de la app** (y el clic común en el menú) lo trae al frente en vez de abrir otro. El navegador no deja abrir desde una página la app ya instalada: esa ventana es del navegador, igual que «Abrir en ventana»; el ícono instalado se abre desde la barra de tareas o el menú Inicio. Las apps se instalan solo desde esta pantalla. Funciona en cualquier equipo con mouse, con la ventana de cualquier ancho (desde 2026-11-24; antes pedía una ventana ancha y a media pantalla salía el menú de Chrome); en celular o tablet sin mouse queda el menú del navegador.
- **Clic con la rueda del mouse en el menú lateral (desde 2026-11-24):** hace directamente la primera opción del clic derecho (**Abrir ventana de la app** o **Abrir en ventana independiente**), en vez de abrir una pestaña nueva del navegador con el menú. Con **Ctrl** + rueda sigue abriendo la pestaña nueva. La rueda sobre **Pantalla dividida** la abre en su propia ventana independiente. PENDIENTE: probado con eventos simulados, no con un mouse real.
- **Títulos de las ventanas (desde 2026-11-24):** las pantallas ya no agregan «CarniSys» a su título. En la app instalada el navegador antepone siempre el nombre de la app («CarniSys - Inicio», «Stock - Gestión de stock») y eso no se puede quitar desde la página; antes salía repetido («CarniSys - Inicio - CarniSys»).
- **Cerrar sesión dentro de una app instalada (desde 2026-11-21):** al volver a ingresar en esa ventana se vuelve a la misma app, no a Inicio (ver [Ingreso al sistema](ayuda:pantalla/Login.Index)).
- PENDIENTE: no se probó la instalación en Edge ni en los servidores publicados, ni el clic derecho en Chrome real.

## Agentes de esta PC (desde 2026-12-09)
La tarjeta **Agentes de esta PC** muestra los dos agentes (balanza e impresión), cada uno con un botón que se adapta a tu PC: **Instalar**, **Actualizar** o **Reinstalar** (ver abajo). Debajo, el sector **Más herramientas** queda reservado para sumar utilidades.

### Preparar esta PC (asistente)
- El botón **Preparar esta PC** (arriba a la derecha de la tarjeta) te guía en pasos cortos (5, o 4 si este navegador no puede instalar aplicaciones). En cualquier paso podés tocar **Salir**.
  1. **Balanza:** si el agente ya está funcionando y al día lo informa; si está instalado pero hay una **versión nueva** (por ejemplo 2.1.0 con la 2.3.0 publicada) muestra las dos versiones con **Actualizar** y **Seguir sin actualizar** (desde 2026-12-20; antes decía «ya está instalado y funcionando» y no ofrecía actualizar); si no, pregunta «¿Esta PC tiene una balanza conectada?». **Sí, instalar** hace lo mismo que **Instalar** (la descarga guiada, o la instalación por el otro agente si ya está) y espera a que quede instalado; **No, saltar** pasa al paso siguiente.
  2. **Impresora de tickets:** lo mismo con el agente de impresión. Desde la versión 2.2.0 (2026-12-18) este agente también **identifica la PC** para [dispositivo seguro](ayuda:concepto/dispositivo-seguro): conviene instalarlo en las PC del local aunque no impriman tickets.
  3. **Inicio automático** (solo si quedó algún agente instalado, al día o no): tocá **Activar**. El navegador pregunta si querés abrir el agente de CarniSys (el nombre que muestra depende del navegador): tildá **«Permitir siempre…»** y tocá **Abrir**. Así, si alguien cierra un agente, CarniSys lo vuelve a abrir al entrar sin preguntar. Si el navegador no pregunta, puede que ya estuviera permitido.
  4. **Acceso en el escritorio** (de vuelta desde 2026-12-31; no aparece si este navegador no puede instalar aplicaciones): **Punto de venta** o **Punto de expendio** instalan esa aplicación (ver «Aplicaciones con ícono propio»); **Saltar** sigue.
  5. **Resumen** (último paso): qué quedó listo, qué se saltó y qué falta (si un agente no se detectó, volvé a intentar con su botón **Instalar**; si quedó sin actualizar, con **Actualizar**).
- **Aviso en las otras pantallas:** en una PC con Windows donde nunca se instaló un agente, al entrar a CarniSys aparece abajo a la derecha, una vez por sesión, «¿Esta PC pesa con balanza o imprime tickets? Prepará la PC en 2 minutos». **Preparar esta PC** trae a esta pantalla y abre el asistente; **Esta PC no los usa** no lo vuelve a mostrar en esa PC (en ese navegador). No aparece en celulares ni tablets.
- **Aviso de versión nueva (desde 2026-12-20):** si los agentes de esta PC están abiertos pero alguno es más viejo que el publicado, en cualquier pantalla (también el POS) aparece abajo a la derecha, una vez por sesión, «Hay una versión nueva del agente de balanza: 2.3.0 (esta PC tiene la 2.1.0)…» (o los dos, con sus versiones). **Actualizar** trae a esta pantalla con **Preparar esta PC**, que ofrece actualizar cada agente; **Ahora no** lo esconde hasta la próxima sesión. Si un agente no está abierto, primero sale el aviso de «no está abierto». La 2.1.0 y anteriores no se actualizan solas: desde la 2.3.0 sí, así que el aviso sirve para el primer salto o si una actualización automática falla. Lo ve cualquier usuario, solo en PCs con Windows (no es la campanita: esa es solo de administradores y con Postgres).

### Los agentes se abren solos (desde 2026-12-09)
- Una vez instalados, los agentes se abren al prender la PC y además Windows revisa cada 2 minutos que estén abiertos.
- Si en esta PC ya se usó un agente y al entrar a CarniSys no responde, CarniSys lo abre solo (si en el paso 3 no se tildó «Permitir siempre», el navegador pregunta). Si a los pocos segundos sigue sin responder, aparece abajo a la derecha «El agente de … de esta PC no está abierto» con **Iniciar agentes** (vuelve a intentar) y **Cómo instalarlo** (abre el asistente). Si CarniSys ya intentó abrirlo hace menos de 10 minutos, no vuelve a intentar solo: muestra directamente ese aviso.
- **Salir** en el menú del ícono del agente (junto al reloj) ahora pregunta antes de cerrar: sin el agente el POS no pesa o no imprime. Aunque lo cierres, se vuelve a abrir solo a los pocos minutos o al entrar a CarniSys. Para quitarlo del todo hay que desinstalarlo (lo hace soporte).
- Al **Actualizar** un agente que no se actualiza solo (o si falla la actualización automática), la guía espera a que responda la versión nueva antes de decir **Listo** (desde 2026-12-10).
- PENDIENTE: no se probó con Chrome real que el navegador abra el agente sin un clic (si no lo hace, queda el botón **Iniciar agentes**) ni en una PC con un usuario de Windows sin permisos de administrador.

### El segundo agente lo instala el primero (desde 2026-12-19, agentes 2.3.0)
- Si en la PC ya está uno de los dos agentes (versión 2.3.0 o posterior) y tocás **Instalar** en el otro, **no se descarga nada**: el agente que ya está lo baja de CarniSys, comprueba que es auténtico (firmado por CarniSys) y lo instala. Aparece el cartel «Instalando el agente de …» con lo que va haciendo; la ventana azul del instalador puede aparecer unos segundos y se cierra sola. Al final dice «Agente de … instalado». No aparecen los avisos del navegador ni el de Windows.
- Así, en una PC nueva solo el **primer** agente pasa por la descarga guiada y sus avisos; el segundo se instala solo. Lo mismo vale para **Preparar esta PC**.
- Si no se puede (el agente que ya está es más viejo, el sitio no está autorizado —por ejemplo una instalación en red local—, falla la verificación o tarda más de 2 minutos y medio), la pantalla lo avisa y sigue con la descarga guiada de siempre.

### Agente de impresión (desde 2026-12-09, versión 2.0.0)
- Igual que el de balanza: **Instalar** baja `CarniSys.PrintAgent.exe` con la descarga guiada (o lo instala el agente de balanza, ver arriba); al abrirlo se instala solo (sin permisos de administrador), cierra la versión anterior (la del zip), conserva la impresora elegida y queda junto al reloj. Si no había impresora elegida, abre su ventana de configuración.
- **Actualizar:** desde la versión 2.3.0 (2026-12-19) se actualiza solo, igual que el de balanza (ver «Actualizar» en el agente de balanza). Con la 2.2.0 o anterior, **Actualizar** abre la descarga guiada una última vez.

### Agente de balanza (desde 2026-11-20)
- **La tarjeta se adapta a tu PC.** Al abrir Utilidades revisa si el agente está instalado en esa computadora y en qué versión, y muestra un solo botón: **Instalar** (no está instalado), **Actualizar** (hay una versión más nueva) o **Reinstalar** (ya está al día).
- **Instalar:** tocá **Instalar** (o usá **Preparar esta PC**). Si el agente de impresión 2.3.0 ya está en la PC, él instala el de balanza sin descargar nada (ver «El segundo agente lo instala el primero»). Si no, se descarga `Carnisys.Balanza.Agent.exe` y aparece una guía. El navegador no deja ejecutar el archivo solo: abrilo con el botón **Abrir** de la barra de descargas (o desde Descargas). Se abre una ventana azul «Instalar agente de balanza» con cuatro pasos (cerrar la versión anterior, copiar el agente, iniciar solo al prender la PC y buscar la balanza). No pide permisos de administrador. Al terminar dice **Listo**, el agente queda junto al reloj de Windows y la guía de la pantalla lo detecta sola («Agente de balanza instalado»). También podés bajar solo el archivo con **Descargar solo el archivo**.
- **Aviso del navegador (vale para los dos agentes, desde 2026-12-19 lo explica la guía):** como el archivo no está firmado digitalmente y es nuevo, Chrome o Edge pueden avisar que **no se descarga con frecuencia** o que **no está verificado** y retenerlo: en *Descargas* queda como **«Sin confirmar 12345.crdownload»** y no se puede abrir. No es una descarga cortada. Abrí las descargas (ícono de la flecha arriba a la derecha, o **Ctrl+J**) y elegí **Conservar** o **Descargar de todos modos**; recién ahí aparece el `.exe`. Si a los 20 segundos de tocar **Instalar** el agente no aparece, la guía muestra el recuadro **«¿No se abre?»** con estos pasos y un enlace **descargalo de nuevo** (por si se descartó). La nota de cada tarjeta repite el aviso para quien usa **Descargar solo el archivo**. PENDIENTE: los nombres exactos de los botones del navegador no se verificaron en Chrome ni Edge reales (cambian con la versión).
- **Aviso de Windows:** como el archivo no está firmado digitalmente, Windows puede mostrar «Windows protegió su PC». Tocá **Más información** y después **Ejecutar de todas formas**.
- **Actualizar:** tocá **Actualizar**. El propio agente baja la versión nueva, comprueba que es auténtica (está firmada por CarniSys) y se reemplaza solo: aparece un cartel de progreso, la ventana azul se abre unos segundos y se cierra sola, y al final dice **Agente actualizado**. No hay que abrir ningún archivo. Conserva el puerto y la marca elegidos. Si la versión instalada es anterior a esta función, o el sistema no está autorizado a actualizarla (por ejemplo una instalación en red local), la pantalla te lo avisa y pasa a la descarga guiada de Instalar. Es una vez: después se actualiza sola.
- **Si no encuentra la balanza:** se abre la ventana de configuración para elegirla a mano (balanza prendida y con el cable conectado).
- **Ventana de configuración** (doble clic en el ícono, o «Configurar balanza» con clic derecho; también al ejecutar de nuevo el archivo): arriba muestra el **peso en vivo** y si la balanza está conectada y estable (poné algo sobre la balanza: el número tiene que cambiar). Elegí la **marca** y el **puerto** (aparece con el nombre que le da Windows, por ejemplo «USB-SERIAL CH340 (COM3)»). **Buscar balanza automáticamente** prueba todos los puertos con las dos marcas y deja elegida la que responde; **Probar selección** prueba solo el puerto marcado. Después, **Guardar**. Velocidad, intervalo de lectura y puerto local están en **Opciones avanzadas** y casi nunca hace falta tocarlos. **Ver registro** abre la carpeta con el historial del agente.
- **Ícono junto al reloj:** gris = sin configurar, verde = conectada, ámbar = peso inestable o buscando, rojo = sin lectura. Al apoyar el mouse muestra el peso. Si estaba conectada y se pierde la lectura, avisa con un globo.
- La búsqueda automática manda una consulta a **todos** los puertos de la PC: si hay otro aparato conectado por puerto serie (lector, impresora), conviene elegir el puerto a mano.
- PENDIENTE: no se probó con una balanza real ni con Windows al 125 % o 150 %.

## Tamaño de las apps instaladas
Las apps instaladas y las ventanas independientes de carga (Stock, Movimientos, Elaborados, Existencia) tienen los botones **− / +** junto a «… sin guardar», y también en los listados de Stock, Movimientos, Elaborados e Ingreso rápido (desde 2026-12-31), para achicar o agrandar el **ancho** de la ventana un 10 % por clic; ver la sección «Botones − / + de ancho» de cada pantalla (por ejemplo [Stock](ayuda:pantalla/Stock.Editar)).

Además tienen un **marco azul con un filete naranja por fuera** (se distingue del fondo oscuro o claro), para ver y agarrar los bordes: al pasar el cursor por un lado o una esquina se resalta en blanco, y arrastrando se cambia el ancho, el alto o los dos (el borde de enfrente queda fijo). Está en las apps instaladas desde esta pantalla (menos Punto de venta y Punto de expendio) y en **todas** las ventanas que abre «Abrir en ventana», el clic derecho o la rueda del menú lateral, también cuando se abren desde la app instalada (desde 2026-11-24; antes, una ventana abierta desde la app instalada, como Movimientos, salía sin marco, sin franja de título y sin − / +). No lo llevan el Punto de venta y el Punto de expendio (otro diseño de pantalla). PENDIENTE: no se probó el arrastre en una ventana real de Chrome.

**Título claro:** esas mismas ventanas muestran arriba una **franja azul con el nombre de la sección** («Stock», «Movimientos», «Cajas»…) y, al lado, la pantalla; el título del sistema (barra de título, Alt+Tab, barra de tareas) es «Sección · Pantalla», sin «- CarniSys». Arrastrando la franja con el botón izquierdo se mueve la ventana (no sirve si está maximizada). En el punto de venta y el punto de expendio no hay franja.
