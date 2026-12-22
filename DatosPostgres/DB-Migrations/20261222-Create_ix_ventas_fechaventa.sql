-- Indice por fecha en ventas (2026-12-22, ver docs/DECISIONS.md "Indice por fecha en Ventas").
-- Sin el, cualquier consulta por periodo recorre la tabla entera aunque se pida un solo dia. Solo agrega el indice:
-- no cambia datos ni columnas y no exige publicar codigo.
--
-- CONCURRENTLY: no frena las ventas mientras se crea. Por eso NO puede ir dentro de una transaccion (no usar psql -1).
-- Correr conectado a la base con el rol carnisys_admin (dueno de las tablas), con poco movimiento.
--
-- Si se corta a la mitad queda un indice invalido, y IF NOT EXISTS lo saltearia: la consulta del final tiene que
-- decir "t". Si dice "f": DROP INDEX CONCURRENTLY ix_ventas_fechaventa; y correr de nuevo.
--
-- Deshacer: DROP INDEX CONCURRENTLY IF EXISTS ix_ventas_fechaventa;

CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_ventas_fechaventa ON public.ventas (fechaventa);

-- Verificacion: valido = t.
SELECT indexrelid::regclass AS indice, indisvalid AS valido, pg_size_pretty(pg_relation_size(indexrelid)) AS tamano
FROM pg_index WHERE indexrelid = 'public.ix_ventas_fechaventa'::regclass;
