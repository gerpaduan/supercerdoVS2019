# Manual de uso y ayuda por pantalla

> Este archivo lo **regenera** `scripts/check-ayuda.ps1`: no editarlo a mano.

Fuente de verdad de la ayuda que muestra la app (boton **Ayuda** de la barra superior, panel lateral encima de la pantalla actual, y los manuales por rol en `/Ayuda`). Un `.md` por pantalla; el manual de cada rol se arma solo a partir de ellos. Se **embeben en el .dll** al compilar (`WebCore/WebCore.csproj`). Decision y reglas: `docs/DECISIONS.md` ("Manuales por rol y ayuda en cada pantalla").

## Estructura
- `pantallas/<Controller>.<Action>.md` -- ayuda de UNA pantalla (clave = controller/action de la ruta; `alias:` para otras acciones que muestran la misma vista).
- `conceptos/<slug>.md` -- explicaciones transversales (roles, dispositivo seguro, PIN...).
- `referencia/<slug>.md` -- tablas de consulta (mapa de configuraciones).

## Imagenes y videos
Los archivos viven en `WebCore/wwwroot/ayuda/media/<Controller.Action>/` (NO se embeben en el .dll; viajan con el publish como cualquier estatico). En el `.md`: `![texto alternativo](media:Usuarios.Index/listado.png)`; los `.webm`/`.mp4` salen como `<video controls>` (extension MediaLinks de Markdig). Un clic en una imagen la abre completa en pestana nueva.

Se generan con `scripts/AyudaMedia` (Playwright contra un WebCore local, usuario de la base de DESARROLLO por variables de entorno `AYUDA_MEDIA_USER` / `AYUDA_MEDIA_PASSWORD`; ver cabecera de `scripts/AyudaMedia/Program.cs`): `dotnet run --project scripts/AyudaMedia -- <escenario> [accion]`. Un escenario por pantalla en `scripts/AyudaMedia/Escenarios/`: `usuarios` (capturas con recuadros numerados y clip `.webm` mudo de `Usuarios.Index`) y `tutorial <venta|cliente|ctacte|egreso|lineas|misventas|borradores|cierre|expendios|factura|sinconexion|cargas|compra>` (videos `.mp4` del POS con voz, subtitulo y tecla en una franja debajo de la app; `factura` emite una factura contra AFIP: solo con la empresa de desarrollo en homologacion, el escenario corta si no ve el modo prueba). Regla: si cambia la pantalla, se regeneran sus medios en el mismo commit que el `.md`.

Clips con voz (2026-11-09, ver `docs/DECISIONS.md`): voz TTS local con Piper (`AYUDA_MEDIA_PIPER` = ruta a piper.exe, `AYUDA_MEDIA_VOZ` = modelo .onnx; hoy es_AR-daniela-high, CC BY-SA 4.0: citar el origen en la pantalla que la use) y armado con ffmpeg (`AYUDA_MEDIA_FFMPEG`). Herramientas instaladas fuera del repo (PENDIENTE documentar en otra PC: hoy en `C:\Users\FPX\tools\`). Datos ficticios siempre: `AYUDA_MEDIA_FICTICIOS` = JSON fuera del repo con reemplazos texto real -> ficticio (empresa, sucursales, leyendas) que se aplican solo en el navegador que graba; productos de ejemplo cargados antes en la base de desarrollo con `scripts/AyudaMedia/sql/postventa-datos-ejemplo.sql` (el usuario de prueba 9101 se da de alta a mano). El escenario `tutorial` ESCRIBE en la base de desarrollo (caja, ventas, facturas de prueba, pagos, cobros, egresos): `venta` necesita la caja cerrada (correr antes `sql/postventa-limpieza-grabacion.sql`); al final `sql/postventa-limpieza-final.sql`. Control de fugas: el escenario falla si en pantalla aparece un texto real de la tabla de ficticios; los buscadores de clientes (F9), cuentas corrientes (F2) y productos (F10) muestran solo las filas de ejemplo. La impresion es simulada (impresora dibujada con el ticket o el PDF real de la venta, sin la X del encabezado) y el envio de email se responde en el navegador: no sale ningun mail.

Encabezado de cada archivo: `pantalla` (solo pantallas), `titulo`, `rol` (`usuario` | `admin` | `superadmin`), `modulo`, `orden`, `permiso` (informativo), `revisada` (yyyy-MM-dd), `alias` (opcional). Enlaces internos: `[texto](ayuda:pantalla/Usuarios.Index)`, `(ayuda:concepto/slug)`, `(ayuda:referencia/slug)`.

**Regla**: toda vista o comportamiento nuevo/modificado actualiza su `.md` y, si hay una configuracion nueva, `referencia/configuraciones.md`, en el mismo commit. Lo no verificado contra el codigo se marca `PENDIENTE`; si la doc contradice al codigo, manda el codigo. Control: `powershell -File scripts\check-ayuda.ps1`.

## Cobertura (92 de 120 pantallas)

## Manual del usuario

| Tipo | Titulo | Modulo | Archivo | Revisada |
|---|---|---|---|---|
| conceptos | Bloqueo de usuarios por intentos fallidos | Acceso y seguridad | `conceptos/bloqueo-de-usuarios.md` | 2026-10-03 |
| conceptos | Bloqueo por inactividad (sesión y POS) | Acceso y seguridad | `conceptos/bloqueo-por-inactividad.md` | 2026-12-08 |
| conceptos | Clave rápida (PIN) | Acceso y seguridad | `conceptos/clave-rapida-pin.md` | 2026-11-27 |
| conceptos | Elegir tu usuario: los últimos de esta PC aparecen primero | Acceso y seguridad | `conceptos/elegir-usuario-ultimos-primero.md` | 2026-12-08 |
| conceptos | Eliminar compras, stock y movimientos | Acceso y seguridad | `conceptos/eliminar-registros.md` | 2026-12-08 |
| conceptos | Guardar sin permiso: tu clave o la de otro usuario (Elaborados, Stock, Movimientos, Compras) | Acceso y seguridad | `conceptos/autorizacion-de-otro-usuario.md` | 2026-12-12 |
| conceptos | Ingresar con la dirección de tu empresa (CUIT) | Acceso y seguridad | `conceptos/login-por-cuit.md` | 2026-10-04 |
| conceptos | Intentos de clave al autorizar (POS, Cierre de Caja, Ver fórmula) | Acceso y seguridad | `conceptos/intentos-de-clave-al-autorizar.md` | 2026-12-12 |
| conceptos | Aviso «Hasta» anterior a «Desde» | Cargas y ventas | `conceptos/hasta-anterior-a-desde.md` | 2026-12-27 |
| conceptos | Elegir la fecha y la hora desde el celular | Cargas y ventas | `conceptos/hora-en-filtros-celular.md` | 2026-12-25 |
| conceptos | Leer códigos de barra con la cámara del celular | Cargas y ventas | `conceptos/lectura-codigo-barra-camara.md` | 2026-11-26 |
| conceptos | Buscar cliente, vendedor o proveedor en los filtros (F9 / F10) | Conceptos generales | `conceptos/selector-cliente-vendedor-proveedor.md` | 2026-10-13 |
| conceptos | Menú de usuario (arriba a la derecha) | Conceptos generales | `conceptos/menu-de-usuario.md` | 2026-12-30 |
| conceptos | Menú en el pie (celular) | Conceptos generales | `conceptos/menu-en-el-pie-celular.md` | 2026-12-04 |
| conceptos | Menú lateral (contraer y expandir) | Conceptos generales | `conceptos/menu-lateral.md` | 2026-12-16 |
| conceptos | Roles y permisos (quién puede hacer qué) | Conceptos generales | `conceptos/roles-y-permisos.md` | 2026-11-19 |
| conceptos | Sucursal actual (en cuál estás y cómo cambiarla) | Conceptos generales | `conceptos/sucursal-actual.md` | 2026-12-30 |
| conceptos | Fórmula secreta | Elaborados | `conceptos/formula-secreta.md` | 2026-10-20 |
| conceptos | Aviso «Salir sin guardar» | Uso general | `conceptos/aviso-salir-sin-guardar.md` | 2026-11-24 |
| conceptos | Se cortó internet mientras cargaba | Uso general | `conceptos/corte-de-internet-al-cargar.md` | 2026-12-26 |
| conceptos | Un doble clic en Guardar no guarda dos veces | Uso general | `conceptos/guardado-unico.md` | 2026-11-26 |
| pantallas | Cambiar contraseña | Acceso y seguridad | `pantallas/Login.ChangePassword.md` | 2026-12-30 |
| pantallas | Clave rápida (PIN) | Acceso y seguridad | `pantallas/Login.ChangePin.md` | 2026-11-27 |
| pantallas | Desbloquear usuario (enlace del mail) | Acceso y seguridad | `pantallas/Login.UnlockAccount.md` | 2026-12-08 |
| pantallas | Esta página no existe (404) | Acceso y seguridad | `pantallas/Error.NoEncontrada.md` | 2026-12-25 |
| pantallas | Este dispositivo no está autorizado | Acceso y seguridad | `pantallas/Login.DispositivoNoAutorizado.md` | 2026-12-28 |
| pantallas | Ingreso al sistema | Acceso y seguridad | `pantallas/Login.Index.md` | 2026-12-08 |
| pantallas | Recuperar contraseña | Acceso y seguridad | `pantallas/Login.ForgotPassword.md` | 2026-12-08 |
| pantallas | Restablecer contraseña | Acceso y seguridad | `pantallas/Login.ResetPassword.md` | 2026-12-30 |
| pantallas | Egresos de caja | Caja | `pantallas/Cajas.EgresosCaja.md` | 2026-12-27 |
| pantallas | Cargar, modificar o eliminar una compra | Compras | `pantallas/Compras.Editar.md` | 2026-12-27 |
| pantallas | Compras | Compras | `pantallas/Compras.Index.md` | 2026-12-27 |
| pantallas | Líneas de compra | Compras | `pantallas/Compras.Lineas.md` | 2026-12-27 |
| pantallas | Registros eliminados | Configuración | `pantallas/RegistrosEliminados.Index.md` | 2026-12-27 |
| pantallas | Utilidades (contador de billetes, aplicaciones instalables y agentes locales) | Configuración | `pantallas/Home.Utilidades.md` | 2026-12-29 |
| pantallas | Editar fórmula | Elaborados | `pantallas/Elaborados.EditarFormula.md` | 2026-12-22 |
| pantallas | Elaborados | Elaborados | `pantallas/Elaborados.Index.md` | 2026-12-28 |
| pantallas | Fórmulas | Elaborados | `pantallas/Elaborados.Formulas.md` | 2026-12-22 |
| pantallas | Ingreso rápido y desarme de elaborado | Elaborados | `pantallas/Elaborados.EditarIngresoRapido.md` | 2026-12-27 |
| pantallas | Ingreso rápido y desarme de elaborado (listado) | Elaborados | `pantallas/Elaborados.IngresoRapido.md` | 2026-11-13 |
| pantallas | Líneas de elaborado | Elaborados | `pantallas/Elaborados.Lineas.md` | 2026-12-28 |
| pantallas | Nuevo Elaborado (carga manual) | Elaborados | `pantallas/Elaborados.Carga.md` | 2026-12-27 |
| pantallas | Preguntas frecuentes de Lectores Point | Facturación | `pantallas/MercadoPagoAyuda.Preguntas.md` | 2026-12-18 |
| pantallas | Cheques | Finanzas | `pantallas/Finanzas.Cheques.md` | 2026-12-25 |
| pantallas | Cuenta corriente de una persona | Finanzas | `pantallas/Finanzas.CtaCtePersona.md` | 2026-12-27 |
| pantallas | Cuentas corrientes | Finanzas | `pantallas/Finanzas.CtasCtes.md` | 2026-12-26 |
| pantallas | Pago / Cobro | Finanzas | `pantallas/Finanzas.AddOrEditPago.md` | 2026-12-27 |
| pantallas | Pagos y cobros | Finanzas | `pantallas/Finanzas.Pagos.md` | 2026-12-27 |
| pantallas | Pantalla dividida (varios módulos lado a lado) | Inicio | `pantallas/PantallaDividida.Index.md` | 2026-12-30 |
| pantallas | Tablero diario (inicio) | Inicio | `pantallas/Home.Index.md` | 2026-12-30 |
| pantallas | Editar sucursal | Mi empresa | `pantallas/Sucursal.Editar.md` | 2026-12-30 |
| pantallas | Mis Sucursales | Mi empresa | `pantallas/Sucursal.Index.md` | 2026-12-30 |
| pantallas | Líneas de movimiento | Movimientos | `pantallas/Movimientos.Lineas.md` | 2026-12-28 |
| pantallas | Movimientos | Movimientos | `pantallas/Movimientos.Index.md` | 2026-12-28 |
| pantallas | Nuevo movimiento entre sucursales | Movimientos | `pantallas/Movimientos.Editar.md` | 2026-12-27 |
| pantallas | Personas | Personas | `pantallas/Personas.Index.md` | 2026-12-27 |
| pantallas | Ver / modificar persona | Personas | `pantallas/Personas.Editar.md` | 2026-12-27 |
| pantallas | Alta y edición de un producto | Productos | `pantallas/Productos.AddOrEdit.md` | 2026-12-25 |
| pantallas | Edición de productos en planilla | Productos | `pantallas/Productos.Planilla.md` | 2026-12-25 |
| pantallas | Marcas de productos | Productos | `pantallas/Productos.Marcas.md` | 2026-12-25 |
| pantallas | Productos | Productos | `pantallas/Productos.Index.md` | 2026-12-27 |
| pantallas | Tipos de producto | Productos | `pantallas/Productos.Tipos.md` | 2026-12-25 |
| pantallas | Expendios generados | Punto de Expendio | `pantallas/PuntosExpendio.ExpendiosGenerados.md` | 2026-12-27 |
| pantallas | Punto de expendio (pantalla de trabajo y app instalada) | Punto de Expendio | `pantallas/PuntosExpendio.POS.md` | 2026-12-30 |
| pantallas | Cargar o modificar un movimiento de stock | Stock | `pantallas/Stock.Editar.md` | 2026-12-27 |
| pantallas | Líneas de stock | Stock | `pantallas/Stock.Lineas.md` | 2026-12-27 |
| pantallas | Stock | Stock | `pantallas/Stock.Index.md` | 2026-12-27 |
| pantallas | Detalle de venta | Ventas | `pantallas/Ventas.DetalleVenta.md` | 2026-12-28 |
| pantallas | Facturas | Ventas | `pantallas/Ventas.Facturas.md` | 2026-12-27 |
| pantallas | Líneas de venta | Ventas | `pantallas/Ventas.Lineas.md` | 2026-12-27 |
| pantallas | Página de descarga del comprobante (la que abre el cliente) | Ventas | `pantallas/ComprobantePublico.Ver.md` | 2026-12-27 |
| pantallas | Punto de venta (POS) — saldo del cliente y ticket | Ventas | `pantallas/Ventas.POS.md` | 2026-12-30 |
| pantallas | Ventas | Ventas | `pantallas/Ventas.Index.md` | 2026-12-27 |

## Manual del administrador

| Tipo | Titulo | Modulo | Archivo | Revisada |
|---|---|---|---|---|
| conceptos | Dispositivo seguro (qué es y cómo se configura) | Acceso y seguridad | `conceptos/dispositivo-seguro.md` | 2026-12-28 |
| pantallas | Auditoría de accesos | Acceso y seguridad | `pantallas/AuditoriaLogin.Index.md` | 2026-12-27 |
| pantallas | Dispositivos seguros | Acceso y seguridad | `pantallas/DispositivosSeguros.Index.md` | 2026-12-18 |
| pantallas | Cajas abiertas y cierre de caja | Caja | `pantallas/Cajas.CajasAbiertas.md` | 2026-12-26 |
| pantallas | Certificado ARCA | Facturación | `pantallas/CertificadoArca.Index.md` | 2026-10-12 |
| pantallas | Cobros con Mercado Pago | Facturación | `pantallas/MercadoPagoCobros.Index.md` | 2026-12-27 |
| pantallas | Contactar soporte (Lectores Point) | Facturación | `pantallas/MercadoPagoAyuda.Contactar.md` | 2026-12-18 |
| pantallas | Detalle de un cobro con Mercado Pago | Facturación | `pantallas/MercadoPagoCobros.Detalle.md` | 2026-12-18 |
| pantallas | Lectores Point (Mercado Pago) | Facturación | `pantallas/MercadoPago.Index.md` | 2026-12-18 |
| pantallas | Lectores Point de un titular | Facturación | `pantallas/MercadoPagoPoints.Index.md` | 2026-12-18 |
| pantallas | Lectores Point paso a paso | Facturación | `pantallas/MercadoPagoAsistente.Paso.md` | 2026-12-18 |
| pantallas | Lectores Point paso a paso: elegir el titular | Facturación | `pantallas/MercadoPagoAsistente.Index.md` | 2026-12-18 |
| pantallas | Sucursal de Mercado Pago | Facturación | `pantallas/MercadoPagoPoints.Tienda.md` | 2026-12-18 |
| pantallas | Titulares de facturación | Facturación | `pantallas/TitularesFiscales.Index.md` | 2026-12-18 |
| pantallas | Mi Empresa | Mi empresa | `pantallas/Empresa.Index.md` | 2026-10-03 |
| pantallas | Parámetros | Mi empresa | `pantallas/Parametros.Index.md` | 2026-12-03 |
| pantallas | Reportes | Reportes | `pantallas/Reportes.Index.md` | 2026-12-27 |
| pantallas | Analizar faltantes | Stock | `pantallas/AnalisisFaltante.Index.md` | 2026-12-27 |
| pantallas | Existencia por sucursales | Stock | `pantallas/Stock.ExistenciaPorSucursales.md` | 2026-12-27 |
| pantallas | Modificar pedido | Stock | `pantallas/Pedidos.Editar.md` | 2026-10-20 |
| pantallas | Pedido (detalle) | Stock | `pantallas/Pedidos.Detalle.md` | 2026-10-20 |
| pantallas | Pedidos | Stock | `pantallas/Pedidos.Index.md` | 2026-12-27 |
| pantallas | Qué pedir | Stock | `pantallas/Reposicion.Index.md` | 2026-10-13 |
| pantallas | Sugerir puntos de stock | Stock | `pantallas/Reposicion.Puntos.md` | 2026-10-13 |
| pantallas | Asistente de usuarios y permisos | Usuarios | `pantallas/Usuarios.Asistente.md` | 2026-12-30 |
| pantallas | Nuevo / Modificar usuario | Usuarios | `pantallas/Usuarios.Editar.md` | 2026-11-10 |
| pantallas | Permisos del usuario | Usuarios | `pantallas/Usuarios.Permisos.md` | 2026-12-22 |
| pantallas | Usuarios | Usuarios | `pantallas/Usuarios.Index.md` | 2026-11-10 |
| pantallas | Actividades | Ventas | `pantallas/Actividades.Index.md` | 2026-12-27 |
| pantallas | Pesadas de la balanza | Ventas | `pantallas/Pesadas.Index.md` | 2026-12-27 |
| referencia | Mapa de configuraciones de la empresa | Referencia | `referencia/configuraciones.md` | 2026-12-26 |

## Manual del super administrador

| Tipo | Titulo | Modulo | Archivo | Revisada |
|---|---|---|---|---|
| conceptos | Titular compartido entre empresas (mismo CUIT en varias empresas) | Administración de la plataforma | `conceptos/titular-compartido-entre-empresas.md` | 2026-10-12 |
| pantallas | Alta rápida de empresa | Administración de la plataforma | `pantallas/SystemAdministration.AltaRapidaEmpresa.md` | 2026-12-18 |
| pantallas | Eliminar empresa | Administración de la plataforma | `pantallas/SystemAdministration.EliminarEmpresa.md` | 2026-12-18 |
| pantallas | Empresas (administración del sistema) | Administración de la plataforma | `pantallas/SystemAdministration.Empresas.md` | 2026-12-18 |
| pantallas | Nueva / Modificar empresa | Administración de la plataforma | `pantallas/SystemAdministration.EditarEmpresa.md` | 2026-12-18 |
| pantallas | Nuevo / Modificar usuario (administración del sistema) | Administración de la plataforma | `pantallas/SystemAdministration.EditarUsuario.md` | 2026-10-03 |
| pantallas | Usuarios (administración del sistema) | Administración de la plataforma | `pantallas/SystemAdministration.Usuarios.md` | 2026-10-03 |
| pantallas | Visitas y publicidad | Administración de la plataforma | `pantallas/VisitasPlataforma.Index.md` | 2026-12-27 |
| referencia | Mapa de configuraciones de la plataforma | Referencia | `referencia/configuraciones-plataforma.md` | 2026-12-20 |

## Pantallas sin ayuda todavia

- **Cajas**: AutorizarModuloEgresosCaja
- **CodigosBarra**: Editar, Index
- **Compras**: AutorizarModulo
- **DispositivosSeguros**: AutorizarModulo
- **Empleados**: Editar, Historial, Index, Vacaciones
- **InstalarApp**: Index
- **Jornadas**: Fichaje, FichajeConfirmar, Index, MiJornada, MiJornadaProduccion
- **Liquidaciones**: Index, Nueva, Preview
- **OperadorModulo**: Autorizar
- **PadronPlataforma**: Index
- **Productos**: EmbedGuardado
- **PuntosExpendio**: Sectores
- **SeleccionUsuario**: Index
- **SucursalesSpike**: Index
- **SystemAdministration**: EditarSucursal, Sucursales
- **Ventas**: AutorizarModulo, DetalleFactura
