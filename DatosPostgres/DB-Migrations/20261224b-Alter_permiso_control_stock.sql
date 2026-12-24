-- Permiso "Control de stock: ver diferencia en vivo" (2026-12-24, ver docs/DECISIONS.md 2026-12-24 (c)): sin el, quien carga un
-- control de stock no ve cuanto tendria que haber ni lo que falta o sobra. Correr con carnisys_admin ANTES de desplegar.
-- Fila del catalogo global `formularios` (sin idempresa, sin RLS), sin tildes como el resto. Idempotente. No se lo da a nadie.
INSERT INTO formularios (idform, nombreform, descripcion, formconsulta, formedicion)
SELECT 9005, 'Control de stock: ver diferencia',
       'Permite ver, mientras se carga un control de stock y en el listado, cuanto tendria que haber y lo que falta o sobra. '
       || 'Sin este permiso se puede cargar el control sin ver la diferencia. Marcar solo Puede ver. No hace falta Dias atras ni Alcance.',
       'formControlStockDiferencia', NULL
WHERE NOT EXISTS (SELECT 1 FROM formularios WHERE idform = 9005);

-- Reversion: DELETE FROM permisosusuarios WHERE idform = 9005; DELETE FROM formularios WHERE idform = 9005;

-- Otro usuario con ese permiso puede habilitarle la vista a quien carga, con su usuario y clave: la constancia va a la misma
-- auditoria de las autorizaciones de registros, con una accion nueva.
ALTER TABLE auditoriaautorizacionesregistro DROP CONSTRAINT IF EXISTS ck_auditoriaautorizacionesregistro_accion;
ALTER TABLE auditoriaautorizacionesregistro ADD CONSTRAINT ck_auditoriaautorizacionesregistro_accion
    CHECK (accion IN ('Alta', 'Modificacion', 'Anulacion', 'VerDiferencia'));
