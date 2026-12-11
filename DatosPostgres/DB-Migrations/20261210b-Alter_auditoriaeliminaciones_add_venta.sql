-- Eliminar ventas (2026-12-10, ver docs/DECISIONS.md "Eliminar ventas"): "Registros eliminados" suma el modulo VENTA.
-- Espejo SQL Server: Datos/DB-Procedures/20261210b-Alter_AuditoriaEliminaciones_add_Venta.sql.
-- Idempotente y aditivo: solo rehace la restriccion de modulo. Correr con el rol de DDL ANTES de desplegar el codigo
-- (sin esto, eliminar una venta falla y no borra nada).
-- Requiere 20261022-Create_auditoriaeliminaciones.sql y 20261208-Create_egresoscaja_atencion.sql aplicadas.

ALTER TABLE auditoriaeliminaciones DROP CONSTRAINT IF EXISTS ck_auditoriaeliminaciones_modulo;
ALTER TABLE auditoriaeliminaciones ADD CONSTRAINT ck_auditoriaeliminaciones_modulo
    CHECK (modulo IN ('COMPRA', 'STOCK', 'MOVIMIENTO', 'EGRESO', 'VENTA'));
