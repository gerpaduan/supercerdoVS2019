-- Borra las tablas del intento anterior de Mercado Pago Point (Web clasico, fases 1-3 de 2026-08-31 / 2026-09-01:
-- 20260831-Create_mercadopago_config.sql, 20260831-Create_mercadopago_sucursal_config.sql,
-- 20260831-Create_terminales_mercadopago.sql y 20260901-Alter_mercadopago_fase3_columns.sql).
-- Pedido del usuario del 2026-12-15: la integracion nueva es solo WebCore, por titular de facturacion (tablas mp_*,
-- ver 20261215b) y no reusa nada del plan anterior. Ver docs/DECISIONS.md "Mercado Pago Point por titular".
--
-- Idempotente: si las tablas no existen (caso de la base local y, probablemente, de la VPS), no hace nada.
-- DESTRUCTIVO si existen: antes de correrla en un servidor, contar filas (SELECT count(*) de cada una) e informar;
-- si alguna tiene datos, frenar y confirmar con el usuario. En la VPS, siempre con pg_dump previo (runbook).
-- Las columnas agregadas en la fase 3 (mpuserid, mpstoreid, posid) viven en estas mismas tablas y se van con ellas.
-- Correr conectado a 'carnisys' con el rol carnisys_admin (dueno de las tablas).

DROP TABLE IF EXISTS terminales_mercadopago;
DROP TABLE IF EXISTS mercadopago_sucursal_config;
DROP TABLE IF EXISTS mercadopago_config;
