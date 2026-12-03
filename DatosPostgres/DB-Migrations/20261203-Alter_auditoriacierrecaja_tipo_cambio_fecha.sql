-- Auditoria de cierres de caja: nuevo tipo CAMBIO_FECHA (2026-12-03, ver docs/DECISIONS.md "Fecha al modificar una venta").
-- Al modificar una venta desde el POS y cambiarle la fecha de forma que sale de la caja ABIERTA de su vendedor (o entra en
-- ella), se deja un registro en esa caja para que el encargado lo vea en el modal de Cajas Abiertas.
-- Solo amplia la lista de valores permitidos del CHECK de "tipo": no toca filas existentes. Aditiva e idempotente
-- (DROP ... IF EXISTS + ADD con la lista completa). Base unica multi-tenant: una sola corrida cubre a todas las empresas.
-- ORDEN DE DEPLOY: correr ESTA migracion ANTES de publicar el codigo nuevo. Si el codigo llega primero, el INSERT del aviso
-- falla y solo se loguea (la venta se guarda igual), pero ese aviso se pierde.
-- Correr conectado a 'carnisys' con el rol carnisys_admin (dueno de la tabla).

ALTER TABLE auditoriacierrecaja DROP CONSTRAINT IF EXISTS ck_auditoriacierrecaja_tipo;
ALTER TABLE auditoriacierrecaja ADD CONSTRAINT ck_auditoriacierrecaja_tipo
    CHECK (tipo IN ('MODIFICACION', 'REAPERTURA', 'CAMBIO_FECHA'));
