-- Tara de balanza por linea en las pantallas de carga (2026-12-10, ver docs/DECISIONS.md "Taras de balanza"): la tara que
-- tenia la balanza al pesar cada linea de un Movimiento, un Stock o un Elaborado (NULL = sin tara, tipeada o linea vieja).
-- Aditiva e idempotente. ORDEN DE DEPLOY: correr ANTES de publicar el codigo, conectado a 'carnisys' con carnisys_admin.

ALTER TABLE cortepormovimiento ADD COLUMN IF NOT EXISTS tarakg numeric(10,3);
ALTER TABLE corteporcompra ADD COLUMN IF NOT EXISTS tarakg numeric(10,3);
ALTER TABLE corteporembutido ADD COLUMN IF NOT EXISTS tarakg numeric(10,3);
