# Administracion de sistema (super-admin de plataforma)

## Objetivo

Alta y edicion de Empresas, Sucursales y Usuarios **cruzando todos los tenants** -- distinto de "Mi Empresa"/"Mi Sucursal" (tenant-scoped, un idEmpresa fijo). Acceso restringido a usuarios con `superadmin=true` (columna `usuarios.superadmin`). Ver `docs/DECISIONS.md` 2026-08-25 para el porque de las decisiones de diseno.

## Acceso

`Web/Helpers/SystemAdministrationAccessHelper.PuedeAdministrarSistema(session)` -- lee `session["Usuario"]`, resuelve el repo via `Web.Infrastructure.NegocioFactory.CrearSystemAdministrationRepository()` y llama `EsSuperAdmin(usuario.Id)`. Sin usuario superadmin, la request cae en `~/Views/Shared/AccesoDenegado.cshtml`.

## Arquitectura (SQL Server y Postgres)

Unico modulo del repo cuyo contrato de repositorio (`ISystemAdministrationRepository`) vive en `Web/Helpers/`, no en `Contratos/`: su firma usa `Web.Models.*`/`System.Web.Mvc.SelectListItem`, tipos que no existen en el `netstandard2.0` puro de `Contratos`/`DatosPostgres`.

- `Web/Helpers/ISystemAdministrationRepository.cs` -- contrato.
- `Web/Helpers/SystemAdministrationRepository.cs` -- implementacion SQL Server (`SqlConnection` directo via `Utilidades.Db.OpenAdmin`, llama al SP `dbo.AA_AltaEmpresa`).
- `DatosPostgres/SystemAdministrationPg.cs` -- backend Postgres (Npgsql), habla solo `Entidades.*`/primitivos.
- `Web/Helpers/SystemAdministrationRepositoryPg.cs` -- adaptador que traduce VM<->Entidades y resuelve los defaults de negocio (pais->"Argentina", tenantSlug/basePath autogenerados por slug, etc.), delega el SQL a `SystemAdministrationPg`.
- `Web/Infrastructure/NegocioFactory.CrearSystemAdministrationRepository()` -- rutea segun `DataEngine` (`Web.config`), sin `IEmpresaContext` (el modulo es cross-tenant por diseno).

### Bypass de RLS en Postgres

Rol `carnisys_sysadmin_bypass` (`NOLOGIN BYPASSRLS`, migracion `DatosPostgres/DB-Migrations/20260825b-Create_carnisys_sysadmin_bypass_role.sql`), asumido con `SET LOCAL ROLE` dentro de cada transaccion (`SystemAdministrationPg.AbrirAdmin`) -- equivalente Postgres de `Db.OpenAdmin` (SQL Server, `session_context EsAdminCarniSys=1`). Grants: `empresas, sucursal, usuarios, corte, empresaparametros, cortepuntostocksucursal` (SELECT/INSERT/UPDATE/DELETE) + `alicuotasiva` y `iva` (solo SELECT, esta ultima agregada en `20260825c-Grant_iva_a_carnisys_sysadmin_bypass.sql`) + `USAGE/SELECT` sobre las secuencias identity de esas tablas.

## Alta de empresa (ambos motores)

Logica identica en los dos motores (fuente de verdad: cuerpo real del SP `dbo.AA_AltaEmpresa`, extraido via `sp_helptext` en vivo, 2026-08-25):

1. Validar CUIT unico (si viene).
2. Asignar `idEmpresa`: primer hueco `>= 1` libre, o `MAX+1` si no hay huecos.
3. Insertar la fila de `Empresas`.
4. Copiar `EmpresaParametros` desde la plantilla `idEmpresa = -1` (solo los que no existan ya para la empresa nueva).
5. Crear la Sucursal default: nombre `"Suc." + razonSocialAfip` (recortado a 50 caracteres), resto de campos vacios.
6. Crear 2 productos fijos en `Corte`:
   - Codigo `-1` "Ajuste de Formula": fijo, no editable, `habilitado=false`. Usado exclusivamente por `Negocio.Corte.ObtenerProductoAjusteFormula` (ver `docs/DECISIONS.md` 2026-08-22) -- **no** tiene relacion con el parametro `codProdGenerico`.
   - Codigo configurable (default `999999`) "Codigo Generico": editable en el formulario de alta (nombre/codigo/alicuota IVA), `habilitado=true`.

Concurrencia: SQL Server usa `SERIALIZABLE` + `UPDLOCK/HOLDLOCK` (locks de fila); Postgres usa `LOCK TABLE empresas IN SHARE ROW EXCLUSIVE MODE` (lock de tabla completa) -- decision deliberada, ver `docs/DECISIONS.md` 2026-08-25.

`CrearAltaRapida` (Empresa+Sucursal+Usuario en un flujo): fase 1 crea la empresa (commit propio), fase 2 (transaccion nueva) busca la sucursal default recien creada, la actualiza con los datos reales del formulario, y crea el usuario admin inicial.

## Empresas demo y copia de productos (solo Postgres, 2026-12-18)

Decision y por que: `docs/DECISIONS.md` "Empresas demo para mostrar a clientes".

- **Columna** `empresas.es_demo` (bool, default false) + `CHECK ck_empresas_demo_solo_homologacion` (una demo solo puede tener `entorno_homo_prod` con "HOMO"). Migracion `DatosPostgres/DB-Migrations/20261218-Alter_empresas_add_es_demo.sql` (como `carnisys_admin`, antes del codigo; agrega tambien `GRANT SELECT, INSERT ON tiposproducto TO carnisys_sysadmin_bypass`). Aplicada en la base local el 2026-12-18 y en la VPS el 2026-12-19 (ver `docs/07-operacion-y-soporte/despliegue-y-publicacion.md` "Empresas demo + borrado de empresas en la VPS luden").
- **Pantalla**: switch "Es empresa demo" y, solo en el alta, "Copiar productos de" (las empresas demo existentes) en `EditarEmpresa` y `AltaRapidaEmpresa` (parcial `WebCore/Views/SystemAdministration/_EmpresaDemoCampos.cshtml`); badge "Demo" en `Empresas`.
- **Controller** (`SystemAdministrationController.ValidarDemoYCopiaProductos`): con `EsDemo` fuerza `EntornoHomoProd = "HOMO"` ignorando el form; la copia solo en el alta y solo desde una empresa con `EsDemo`; las dos cosas se rechazan si `DataEngine` no es Postgres (el repo SQL Server las ignora).
- **Copia** (`SystemAdministrationPg.CopiarProductosDeEmpresaDemo`, misma transaccion que el alta, rol `carnisys_sysadmin_bypass`): vuelve a chequear que el origen sea demo; copia `tiposproducto` propios del origen (no los globales `idempresa=0`) y todas las filas de `corte` salvo los codigos que el destino ya tiene (los 2 fijos del alta). Reserva los ids nuevos con `nextval` en un CTE para reconectar `idcortemaestro`; un maestro no copiado queda en 0. `idmarca` no se copia (las marcas son `personas` del origen). No copia stock, puntos de stock, jerarquia por sucursal (`cortejerarquiasucursal`) ni proveedores.
- **Carga de las demos**: `Scripts/empresas-demo/cargar-demo-panaderia.sql` (45 productos de lista propia, tipos PAN/FACTURAS/CONFITERIA/VARIOS), `cargar-demo-fiambreria.sql` (38 de lista propia, tipos FIAMBRES global + QUESOS/ENCURTIDOS), `cargar-demo-verduleria.sql` (40 productos, codigos 1-40, tipos propios FRUTA/VERDURA) y `cargar-demo-carniceria.sql` (57: vacuno 1-32 bajo Media Res Vacuna, cerdo 33-54 con sufijo " Cerdo" bajo Media Res Cerdo, Chorizo/Morcilla/Salchicha Parrillera 55-57). Corren con el rol de la app y `-v idempresa=<id>`; fallan si la empresa no es demo; re-ejecutables.
- **Base local (2026-12-18)**: Demo Verdulería = `idempresa 8` (CUIT ficticio 30000000011), Demo Carnicería = `idempresa 9` (CUIT ficticio 30000000021, `es_carniceria`), Demo Panadería = `idempresa 10` (30000000031), Demo Fiambrería = `idempresa 11` (30000000041), Demo Pollería = 12 (30000000051), Demo Dietética = 13 (30000000061), Demo Pescadería = 14 (30000000071), Demo Fábrica de Pastas = 15 (30000000081). En la VPS (2026-12-19) las mismas 8, con ids 3 a 10 en ese orden (el alta toma el primer hueco libre). Scripts de lista propia: `cargar-demo-panaderia/-fiambreria/-polleria/-dietetica/-pescaderia/-fabrica-de-pastas.sql` (misma estructura). Los scripts con tildes fijan `SET client_encoding = UTF8` (psql en Windows usa otra codificacion por defecto).
- **Limites conocidos**: no hay vencimiento ni limpieza automatica de demos (se borran a mano: ver "Borrado de empresas"); los reportes de plataforma no excluyen todavia las demo (no hay reportes cross-empresa que lo necesiten hoy: PENDIENTE revisar si aparecen).

## Borrado de empresas (solo Postgres, 2026-12-18)

Pantalla `SystemAdministration/EliminarEmpresa/{id}` (boton **Eliminar** del listado; manual: `docs/11-manual-de-uso/pantallas/SystemAdministration.EliminarEmpresa.md`). Solo superadmin (gate de `OnActionExecuting`) y solo con `DataEngine=Postgres` (`NegocioFactory.CrearBorradoEmpresa()` devuelve null con SQL Server y la pantalla avisa).

- **Base** (migracion `DatosPostgres/DB-Migrations/20261218b-Create_borrado_empresas.sql`, correr como `carnisys_admin` antes del codigo): funciones `SECURITY DEFINER` (duenio `carnisys_admin`, sin FORCE RLS: RLS no lo filtra), ejecutables solo por `carnisys_sysadmin_bypass` (y por `carnisys_user`, que hereda los privilegios de ese rol: misma exposicion que el `SET ROLE` que ya tiene):
  - `empresa_borrado_tablas()`: toda tabla de `public` con columna `idempresa` (menos `empresas`), leida del catalogo en cada llamada (una tabla nueva entra sola), con un `orden` por claves foraneas: hijas primero (`ventataralinea` antes que `ventataraepisodio`, `mp_cobros_eventos` antes que `mp_cobros`).
  - `empresa_borrado_conteo(id)`: vista previa (filas por tabla). `empresa_copia_filas(id, tabla)`: filas de una tabla como jsonb sin las columnas `clave, clave_protegida, passwordhash, passwordsalt, pinhash, pinsalt, tokenhash, accesstokencifrado, refreshtokencifrado`.
  - `empresa_borrar(id, idusuario, usuario, horas_copia)`: reglas duras adentro (rechaza id <= 0, empresa inexistente, `empresa_propia`, empresa con un usuario `superadmin`, y empresa no demo si `activa <> 0` o sin copia registrada en las ultimas `horas_copia`); bloquea la fila (`FOR UPDATE`); borra `loginubicacionlog` de los usuarios de la empresa, luego cada tabla en orden con `WHERE idempresa = id` explicito (las filas `idempresa = 0` son compartidas y no se tocan) y al final `empresas`; registra el borrado. Todo en la transaccion de quien llama: o se borra todo o nada.
  - Tabla `empresas_borrado_registro` (copias y borrados: quien, cuando, empresa, filas por tabla). Sin columna `idempresa` a proposito (si no, el propio borrado la encontraria) y sin RLS; la app solo tiene SELECT/INSERT.
- **Codigo**: `DatosPostgres/BorradoEmpresaPg.cs` (capa fina sobre las funciones), `WebCore/Helpers/BorradoEmpresaReglas.cs` (confirmacion por CUIT o razon social y motivos de bloqueo para la pantalla; tests en `WebCore.Tests/BorradoEmpresaReglasTests.cs`), `WebCore/Helpers/BorradoEmpresaCopia.cs` (zip con un `.jsonl` por tabla + `LEEME.txt`, escrito a un temporal que se borra al terminar de mandarlo), `WebCore/Helpers/BorradoEmpresaStepUpRateLimiter.cs` (intentos de contraseña por sesion, `Security:BorradoEmpresaStepUp*`), acciones `EliminarEmpresa` (GET), `DescargarCopiaEmpresa` y `ConfirmarEliminarEmpresa` (POST con antiforgery) en `SystemAdministrationController`, vista `Views/SystemAdministration/EliminarEmpresa.cshtml`.
- **Doble validacion**: escribir el CUIT (con o sin guiones) o la razon social exacta + la contraseña del propio superadministrador (`Negocio.Usuario.ValidarUsuarioWeb`). Ademas la pantalla no deja borrar la empresa con la que esta conectado el superadmin.
- **Demo vs real**: demo se borra directo (solo facturo en homologacion). Real: desactivada + copia bajada en las ultimas `SystemAdministration:BorradoEmpresaHorasValidezCopia` horas (default 24).
- **Fuera de alcance a proposito**: `certificados_arca_cuit` y los `.pfx` en disco (`AFIP/<cuit>/`): van por CUIT y pueden estar compartidos con otra empresa o titular; quedan. `mp_webhook_eventos` (sin empresa) tambien queda.
- **Limite conocido**: una empresa grande (cientos de miles de ventas) borra y copia en una sola peticion web sin limite de tiempo de comando; puede tardar minutos.

### Sugerencias de "Condicion IVA" en Alta rapida de empresa y Editar empresa

`Empresa.CondicionIVA`/`SystemAdministrationEmpresaEditVm.CondicionIVA` es texto libre (se autocompleta desde AFIP/ARCA via `#btnBuscarAfipAltaRapida` en el alta, ver script inline de `AltaRapidaEmpresa.cshtml`), no un FK -- por eso el input sigue siendo un textbox, no un combo, en las 2 vistas. `ISystemAdministrationRepository.ObtenerCondicionesIva()` precarga un `<datalist>` (mismo `id="condicionesIvaList"` en ambas vistas, cada una con su propia instancia del elemento) con el mismo catalogo (tabla `Iva`/`iva`) que usa el combo de `/Personas` (`Datos/Persona.cs::getIva()` / `DatosPostgres/PersonaPg.cs::getIva()`), poblado en `SystemAdministrationController.OnActionExecuting` junto con `AlicuotasIva` (aplica a las 2 vistas sin repetir el fetch por accion).

Tabla `Iva`/`iva` sin columna `idEmpresa` en ningun motor (verificado en vivo contra Postgres local, 4 filas: Consumidor Final/Responsable Inscripto/Monotributista/Exento) -- catalogo global real, sin scoping por tenant. Ambos motores devuelven `SELECT id, iva FROM Iva/iva ORDER BY iva` sin `WHERE`, igual que `Datos/Persona.cs::getIva()`/`DatosPostgres/PersonaPg.cs::getIva()`.

## Visitas y publicidad (solo Postgres, 2026-12-27)

Decision y por que: `docs/DECISIONS.md` 2026-12-27 (g).

- **Pantalla:** `GET VisitasPlataforma/Index?mes=yyyy-MM` y `GET VisitasPlataforma/Qr` (PNG), con el mismo gate de superadmin. Lee `VisitaWebPg.Resumen` con el rol `carnisys_sysadmin_bypass` (de `comprobantelink` solo ve empresa, fecha, visto y descargas).
- **Publico, sin sesion:** `POST /visita/entro` (`o` = marca del link, `r` = sitio anterior), `POST /visita/escribio`, `POST /f/{codigo}/visto` y `GET /f/{codigo}/carnisys`. Los POST responden siempre 204; los manda `wwwroot/Scripts/app/visita.js` desde `Landing/Index` y `ComprobantePublico/Ver`.
- **Tablas** (migracion `20261230-Create_visitaweb.sql`): `visitaweb`, `visitaclave` (clave del mes) e `ipprovincia`. Con RLS y sin politicas: la app escribe solo por `visitaweb_registrar`, `visitaweb_escribio` y `comprobantelink_visto` (SECURITY DEFINER). Borrar una empresa borra tambien las visitas que trajo.
- **Reglas** (origen, robots, IP): `Negocio/VisitaWeb.cs`, tests en `WebCore.Tests/VisitaWebTests.cs`. Cookies: `WebCore/Helpers/VisitasPublicas.cs`.
- **Provincias:** `Scripts/visitas/preparar-provincias.js`; pasos en `docs/07-operacion-y-soporte/despliegue-y-publicacion.md`.

## Generacion de IDs

- `Empresas.idEmpresa`: gap-fill manual (no es IDENTITY en ningun motor), igual en ambos.
- `Usuarios.id`: SQL Server usa `MAX(id)+1` con `UPDLOCK/HOLDLOCK` (patron marcado como riesgoso por el propio comentario original del SP); Postgres usa la IDENTITY nativa de la columna (`INSERT ... RETURNING id`) -- decision ya tomada para el resto del modulo Usuario (ver `DatosPostgres/UsuarioPg.cs`), no una limitacion nueva.

## Password

`usuarios.clave` (columna legacy) guarda el valor en texto plano en ambos motores -- fidelidad al original, no un descuido. El hash real (`passwordhash`/`passwordsalt`/`passwordhashiterations`) se calcula con `Utilidades.PasswordSecurity.HashPassword` en la capa `Web/` (no alcanzable desde `DatosPostgres`, que es `netstandard2.0`) y se persiste en una UPDATE separada, tanto en alta como en edicion (solo si se ingreso una clave nueva). Desde el 2026-12-30, si hay hash la web valida solo contra el hash; `clave` vale unicamente para quien todavia no lo tiene (ver `docs/DECISIONS.md`).

## Deuda conocida

- `permisosusuarios` no se siembra para usuarios creados desde este modulo (asimetria real del original, replicada tal cual -- a diferencia de `UsuarioPg.addOrEditUser`, que si siembra 12 permisos por defecto).
- El SP `sp_EmpresaParametros_SetDefaults` (SQL Server) es codigo muerto sin caller -- la copia de plantilla esta inline en `AA_AltaEmpresa` mismo (paso 3). No se porto.
- Backfill de los 2 productos default aplicado una sola vez (2026-08-25) a las empresas Postgres 1-6 ya existentes (excepto la 1, que ya los tenia) -- no es un mecanismo automatico, altas futuras de empresas SQL Server que nunca pasen por este flujo necesitarian el mismo backfill manual.
