-- Permiso "Edicion de productos en planilla" (2026-12-24, ver docs/DECISIONS.md 2026-12-24 (h)): cambiar codigos, nombres, precios y
-- demas datos de todos los productos en una sola hoja. Correr con carnisys_admin ANTES de desplegar.
-- Fila del catalogo global `formularios` (sin idempresa, sin RLS), sin tildes como el resto. Idempotente. No se lo da a nadie.
INSERT INTO formularios (idform, nombreform, descripcion, formconsulta, formedicion)
SELECT 9006, 'Productos: edicion en planilla',
       'Permite cambiar codigos, nombres, precios y demas datos de todos los productos en una sola hoja. '
       || 'Marcar solo Puede ver. No hace falta Dias atras ni Alcance.',
       'formProductosPlanilla', NULL
WHERE NOT EXISTS (SELECT 1 FROM formularios WHERE idform = 9006);

-- Reversion: DELETE FROM permisosusuarios WHERE idform = 9006; DELETE FROM formularios WHERE idform = 9006;
