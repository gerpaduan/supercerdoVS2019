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

- **Columna** `empresas.es_demo` (bool, default false) + `CHECK ck_empresas_demo_solo_homologacion` (una demo solo puede tener `entorno_homo_prod` con "HOMO"). Migracion `DatosPostgres/DB-Migrations/20261218-Alter_empresas_add_es_demo.sql` (como `carnisys_admin`, antes del codigo; agrega tambien `GRANT SELECT, INSERT ON tiposproducto TO carnisys_sysadmin_bypass`). Aplicada en la base local el 2026-12-18; **PENDIENTE en la VPS**.
- **Pantalla**: switch "Es empresa demo" y, solo en el alta, "Copiar productos de" (las empresas demo existentes) en `EditarEmpresa` y `AltaRapidaEmpresa` (parcial `WebCore/Views/SystemAdministration/_EmpresaDemoCampos.cshtml`); badge "Demo" en `Empresas`.
- **Controller** (`SystemAdministrationController.ValidarDemoYCopiaProductos`): con `EsDemo` fuerza `EntornoHomoProd = "HOMO"` ignorando el form; la copia solo en el alta y solo desde una empresa con `EsDemo`; las dos cosas se rechazan si `DataEngine` no es Postgres (el repo SQL Server las ignora).
- **Copia** (`SystemAdministrationPg.CopiarProductosDeEmpresaDemo`, misma transaccion que el alta, rol `carnisys_sysadmin_bypass`): vuelve a chequear que el origen sea demo; copia `tiposproducto` propios del origen (no los globales `idempresa=0`) y todas las filas de `corte` salvo los codigos que el destino ya tiene (los 2 fijos del alta). Reserva los ids nuevos con `nextval` en un CTE para reconectar `idcortemaestro`; un maestro no copiado queda en 0. `idmarca` no se copia (las marcas son `personas` del origen). No copia stock, puntos de stock, jerarquia por sucursal (`cortejerarquiasucursal`) ni proveedores.
- **Carga de las demos**: `Scripts/empresas-demo/cargar-demo-panaderia.sql` (45 productos de lista propia, tipos PAN/FACTURAS/CONFITERIA/VARIOS), `cargar-demo-fiambreria.sql` (38 de lista propia, tipos FIAMBRES global + QUESOS/ENCURTIDOS), `cargar-demo-verduleria.sql` (40 productos, codigos 1-40, tipos propios FRUTA/VERDURA) y `cargar-demo-carniceria.sql` (57: vacuno 1-32 bajo Media Res Vacuna, cerdo 33-54 con sufijo " Cerdo" bajo Media Res Cerdo, Chorizo/Morcilla/Salchicha Parrillera 55-57). Corren con el rol de la app y `-v idempresa=<id>`; fallan si la empresa no es demo; re-ejecutables.
- **Base local (2026-12-18)**: Demo Verdulería = `idempresa 8` (CUIT ficticio 30000000011), Demo Carnicería = `idempresa 9` (CUIT ficticio 30000000021, `es_carniceria`), Demo Panadería = `idempresa 10` (30000000031), Demo Fiambrería = `idempresa 11` (30000000041), Demo Pollería = 12 (30000000051), Demo Dietética = 13 (30000000061), Demo Pescadería = 14 (30000000071), Demo Fábrica de Pastas = 15 (30000000081). Scripts de lista propia: `cargar-demo-panaderia/-fiambreria/-polleria/-dietetica/-pescaderia/-fabrica-de-pastas.sql` (misma estructura). Los scripts con tildes fijan `SET client_encoding = UTF8` (psql en Windows usa otra codificacion por defecto).
- **Limites conocidos**: no hay vencimiento ni limpieza automatica de demos (el borrado de empresa lo hace otra tarea); los reportes de plataforma no excluyen todavia las demo (no hay reportes cross-empresa que lo necesiten hoy: PENDIENTE revisar si aparecen).

### Sugerencias de "Condicion IVA" en Alta rapida de empresa y Editar empresa

`Empresa.CondicionIVA`/`SystemAdministrationEmpresaEditVm.CondicionIVA` es texto libre (se autocompleta desde AFIP/ARCA via `#btnBuscarAfipAltaRapida` en el alta, ver script inline de `AltaRapidaEmpresa.cshtml`), no un FK -- por eso el input sigue siendo un textbox, no un combo, en las 2 vistas. `ISystemAdministrationRepository.ObtenerCondicionesIva()` precarga un `<datalist>` (mismo `id="condicionesIvaList"` en ambas vistas, cada una con su propia instancia del elemento) con el mismo catalogo (tabla `Iva`/`iva`) que usa el combo de `/Personas` (`Datos/Persona.cs::getIva()` / `DatosPostgres/PersonaPg.cs::getIva()`), poblado en `SystemAdministrationController.OnActionExecuting` junto con `AlicuotasIva` (aplica a las 2 vistas sin repetir el fetch por accion).

Tabla `Iva`/`iva` sin columna `idEmpresa` en ningun motor (verificado en vivo contra Postgres local, 4 filas: Consumidor Final/Responsable Inscripto/Monotributista/Exento) -- catalogo global real, sin scoping por tenant. Ambos motores devuelven `SELECT id, iva FROM Iva/iva ORDER BY iva` sin `WHERE`, igual que `Datos/Persona.cs::getIva()`/`DatosPostgres/PersonaPg.cs::getIva()`.

## Generacion de IDs

- `Empresas.idEmpresa`: gap-fill manual (no es IDENTITY en ningun motor), igual en ambos.
- `Usuarios.id`: SQL Server usa `MAX(id)+1` con `UPDLOCK/HOLDLOCK` (patron marcado como riesgoso por el propio comentario original del SP); Postgres usa la IDENTITY nativa de la columna (`INSERT ... RETURNING id`) -- decision ya tomada para el resto del modulo Usuario (ver `DatosPostgres/UsuarioPg.cs`), no una limitacion nueva.

## Password

`usuarios.clave` (columna legacy) guarda el valor en texto plano en ambos motores -- fidelidad al original, no un descuido. El hash real (`passwordhash`/`passwordsalt`/`passwordhashiterations`) se calcula con `Utilidades.PasswordSecurity.HashPassword` en la capa `Web/` (no alcanzable desde `DatosPostgres`, que es `netstandard2.0`) y se persiste en una UPDATE separada, tanto en alta como en edicion (solo si se ingreso una clave nueva).

## Deuda conocida

- `permisosusuarios` no se siembra para usuarios creados desde este modulo (asimetria real del original, replicada tal cual -- a diferencia de `UsuarioPg.addOrEditUser`, que si siembra 12 permisos por defecto).
- El SP `sp_EmpresaParametros_SetDefaults` (SQL Server) es codigo muerto sin caller -- la copia de plantilla esta inline en `AA_AltaEmpresa` mismo (paso 3). No se porto.
- Backfill de los 2 productos default aplicado una sola vez (2026-08-25) a las empresas Postgres 1-6 ya existentes (excepto la 1, que ya los tenia) -- no es un mecanismo automatico, altas futuras de empresas SQL Server que nunca pasen por este flujo necesitarian el mismo backfill manual.
