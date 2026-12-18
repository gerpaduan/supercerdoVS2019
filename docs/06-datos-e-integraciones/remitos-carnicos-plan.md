# Remitos electrónicos cárnicos (ARCA `wsremcarne`): plan

Estado al 2026-12-15: **propuesta, sin aprobar y sin código**. Nada se probó contra ARCA.

## 1. Objetivo

Que una carnicería cliente de CarniSys vea los remitos cárnicos que le mandan, registre la recepción (total, parcial o rechazo) y cargue la compra, sin entrar a la web de ARCA. Y que conecte su CUIT sola, con un asistente.

**Alcance (decidido 2026-12-15):** solo carnisys.com (Postgres). Servidor SM y San Lorenzo quedan afuera.

**Fuera de alcance:** emitir remitos, redestinos, contingencias, otros remitos (no cárnicos) y "Mis Comprobantes".

## 2. Qué dice ARCA

Fuentes: [manual v3.6](https://www.arca.gob.ar/ws/remitoElecCarnico/Manual_Desarrollador_WSREMCARNE_v3_6.pdf) y [WSDL de homologación](https://fwshomo.afip.gov.ar/wsremcarne/RemCarneService?wsdl).

| Dato | Valor |
|---|---|
| Servicio WSAA | `wsremcarne` |
| URL pruebas | `https://fwshomo.afip.gov.ar/wsremcarne/RemCarneService` |
| URL producción | `https://serviciosjava.afip.gob.ar/wsremcarne/RemCarneService` |
| Clave fiscal | asociar el certificado al servicio "Web Service de Carne" |

| Operación | Uso | Datos |
|---|---|---|
| `dummy` | probar que el servicio responde | |
| `consultarRemitosReceptor` | lista de remitos a mi nombre | estado (pendiente, aceptado total, parcial, rechazado); opcional CUIT emisor, fechas (máx. 31 días, mismo año, solo para los ya recibidos), página (hasta 2000) |
| `consultarRemito` | detalle por `codRemito` | por ítem: `orden`, `codTipoProd`, `tropa`, `kilos`, `unidades`, y `kilosRec`/`unidadesRec` si ya se recibió |
| `registrarRecepcion` | aprobar o rechazar | `codRemito`, `estado`, `categoriaReceptor` (**obligatorio**, verificado en el WSDL), `arrayRecepcionMercaderia` (solo en parcial: **todos** los ítems, con cero en lo que no llegó) |
| `consultarTiposCarne`, `consultarGruposCarne`, `consultarTiposCategoriaReceptor`, `consultarTiposEstado` | tablas de códigos | |

Reglas que condicionan el diseño:
- **Un remito sin respuesta queda aceptado solo** al vencer su plazo de vigencia (manual, generación de remito).
- En la lista de operaciones no hay ninguna para deshacer una recepción.
- El remito **no trae precios** y los kilos son **por ítem**, no por cada media res.

**PENDIENTE de verificar en ARCA:** valores exactos de `estado` al registrar (el manual filtra por `PEN`, `ACE`, `ACP`, `REC`), qué `categoriaReceptor` corresponde a una carnicería, cuánto dura el plazo de vigencia, nombres actuales de menú en clave fiscal y si hubo cambios de normativa posteriores al manual.

## 3. Qué se reutiliza y qué falta

| Pieza | Hoy | Falta |
|---|---|---|
| Ingreso a ARCA | `AFIP/LoginClass.cs` recibe el nombre del servicio; `AfipTicketCache` evita pedidos simultáneos | ticket propio (`AfipRutas.Ticket` hoy solo distingue factura y padrón) |
| Certificado | pantalla *Certificado ARCA*: pedido, carga, clave cifrada, prueba, titulares (**solo Postgres**) | paso para autorizar "Web Service de Carne" y su prueba |
| Cliente SOAP | `AFIP/ServiceReferenceCore/*Compat.cs` | cliente de `wsremcarne`, mismo estilo, sin dependencias nuevas |
| Compra | tipo `Media Res` con `nrotropa`, `kgmedia`, `preciomedia`; `nroRemito` en la compra | precarga desde el remito y vínculo remito-compra (§4.5) |
| Proveedor | `personas.cuit` | buscar por `cuitEmisor`; si no existe, ofrecer el alta |

## 4. Diseño

### 4.1 Datos (Postgres, RLS por empresa)
- `remitoscarnicos`: empresa, titular, entorno, `codremito` (único por empresa y entorno), CUIT emisor, punto de emisión, número, estado, fechas, sucursal, `idcompra` (opcional).
- `remitoscarnicos_items`: orden, `codtipoprod`, tropa, kilos, unidades, kilos y unidades recibidos.
- `remitoscarnicos_recepciones`: quién, cuándo, qué se envió, qué respondió ARCA. Es la constancia; no se borra.

Migración aditiva. Antes del deploy, respaldo de la base y `git tag` (CLAUDE.md §7).

### 4.2 Pantallas (Compras > Remitos electrónicos)
1. **Pendientes:** botón "Actualizar", proveedor, número, kilos y unidades.
2. **Detalle:** ítems con tropa; kilos y unidades recibidos, precargados con lo enviado.
3. **Aceptar / Rechazar:** confirmación que muestra lo que se envía y avisa que no se puede deshacer. Si ARCA no responde, se consulta el remito antes de reintentar.
4. **Cargar o vincular compra:** ver §4.5.

### 4.3 Asistente "Conectar remitos electrónicos"
Para el administrador de la carnicería, por titular (CUIT). Cada paso se marca listo **según una comprobación real**, no por haber apretado "Siguiente"; se puede abandonar y retomar.

| Paso | Qué hace la carnicería | Cómo comprueba CarniSys |
|---|---|---|
| 1. Elegir CUIT | titular y entorno (producción por defecto) | el titular es de la empresa y está habilitado |
| 2. Certificado | si no tiene: baja el pedido, lo sube a ARCA y trae el `.crt` | archivo del CUIT, vigente. Si ya factura electrónicamente, se saltea |
| 3. Autorizar el servicio | en clave fiscal, asocia "Web Service de Carne" al certificado, con guía en pantalla | |
| 4. Probar | un botón, solo lectura | `dummy`, ingreso a `wsremcarne` y `consultarRemitosReceptor`; cada error con su causa y qué tocar |
| 5. Proveedores y carnes | revisa los emisores encontrados y qué tipo de carne es cada producto | todos los tipos de los pendientes tienen destino |
| 6. Listo | ve sus remitos pendientes | |

La guía del paso 3 necesita capturas del portal real (PENDIENTE). El asistente no pide ni guarda la clave fiscal.

### 4.4 Aviso de pendientes
Aviso en la campana, como el de vencimiento del certificado: se consulta a lo sumo una vez por hora cuando un administrador la abre. **Límite:** si nadie entra, no hay aviso y el remito puede quedar aceptado solo. Un proceso en segundo plano queda para después.

### 4.5 Compra y remito (pedido del usuario 2026-12-15)
La compra queda **asociada** al remito, pero **sus medias y sus kilos son propios**: la cantidad de medias y los kilos pueden ser más o menos que los del remito, por separado o los dos a la vez.

- **Vínculo:** cada remito apunta a una compra o a ninguna; una compra puede tener varios remitos (una entrega con dos remitos). Un remito ya vinculado no se vuelve a cargar.
- **Dos caminos:** "Cargar compra" desde el remito (abre `Compras/Editar` precargada) o "Vincular" una compra ya cargada del mismo proveedor. Sirve aunque el remito ya figure aceptado.
- **Medias y kilos:** la precarga sugiere una línea por media del remito (kilos del ítem divididos por sus unidades, con su tropa). El usuario agrega o quita medias y pisa los kilos con lo pesado. Lo que se paga y entra al stock es la compra; el remito guardado no se modifica.
- **Diferencia a la vista:** remito, compra y diferencia en medias y en kilos, en el detalle del remito y en el de la compra. No bloquea el guardado.
- **Lo que se declara a ARCA es aparte** de lo que se carga en la compra: se elige en la pantalla de recepción (D4).
- **PENDIENTE:** si ARCA acepta recibir más medias o más kilos que los del remito. El manual no lo dice; probar en homologación.
- **Borrar la compra** desvincula el remito; no cambia nada en ARCA.

## 5. Etapas

| # | Entrega | Criterio de éxito |
|---|---|---|
| 0 | Prueba de solo lectura en producción con el CUIT del usuario, antes de construir pantallas | lista un remito real y su detalle; se anotan los códigos devueltos y se cierran los PENDIENTE de §2 |
| 1 | Cliente `wsremcarne` con tests sobre respuestas guardadas en la etapa 0 (anonimizadas) | tests verdes; ningún token en logs |
| 2 | Asistente | una carnicería sin certificado llega al paso 6 sin ayuda |
| 3 | Listado y detalle | coincide con la web de ARCA |
| 4 | Registrar recepción, compra precargada y vínculo | aceptación total, parcial y rechazo probados en homologación; compras con más y con menos medias, y con más y con menos kilos, quedan vinculadas y muestran la diferencia; después, un caso real confirmado por el usuario |
| 5 | Aviso, manual de uso (`docs/11-manual-de-uso`), `scripts/check-ayuda.ps1` y `docs/modules` | verificador sin errores |

Para probar en homologación hace falta un remito emitido ahí a nombre del CUIT de prueba (otro CUIT emisor, o un emisor conocido que lo genere).

## 6. Decisiones pendientes

| # | Decisión | Recomendación (opinión) | Alternativa |
|---|---|---|---|
| D2 | Certificado | uno por carnicería (como la facturación): un archivo filtrado afecta a un solo CUIT | delegar en el CUIT de CarniSys: menos pasos para el cliente, pero un solo certificado podría aceptar remitos de todos (delegación sin verificar para este servicio) |
| D3 | Quién puede aceptar o rechazar | permiso nuevo, por defecto solo administrador | reutilizar "Modificar compra" |
| D4 | Qué declarar a ARCA si el peso difiere pero llegaron todas las unidades | aceptación total por defecto, mostrando la diferencia; parcial si el usuario la elige. **Confirmar con el contador** | parcial siempre que haya menos kilos |
