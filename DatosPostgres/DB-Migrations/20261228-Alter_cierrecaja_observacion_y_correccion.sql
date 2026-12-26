-- Observacion del cierre de caja y registro de correcciones (2026-12-26, ver docs/DECISIONS.md 2026-12-26 (f)).
--  - cierrecaja.observacioncierre: comentario del encargado al cerrar o modificar un cierre (hasta 500 caracteres, el limite lo
--    controla la aplicacion). NULL = sin observacion.
--  - auditoriacierrecaja.tipo admite CORRECCION: al modificar un cierre se cambio la caja inicial o la apertura.
-- Aditiva e idempotente; no toca filas existentes. Base unica multi-tenant (RLS por idempresa): una sola corrida cubre a todas las empresas.
-- ORDEN DE DEPLOY: correr ESTA migracion ANTES de publicar el codigo nuevo (el historial de cierres y Cerrar Caja usan la columna).
-- Correr conectado a 'carnisys' con el rol carnisys_admin (dueno de las tablas). Solo Postgres.

ALTER TABLE cierrecaja ADD COLUMN IF NOT EXISTS observacioncierre text NULL;

ALTER TABLE auditoriacierrecaja DROP CONSTRAINT IF EXISTS ck_auditoriacierrecaja_tipo;
ALTER TABLE auditoriacierrecaja ADD CONSTRAINT ck_auditoriacierrecaja_tipo
    CHECK (tipo IN ('MODIFICACION', 'REAPERTURA', 'CAMBIO_FECHA', 'CORRECCION'));
