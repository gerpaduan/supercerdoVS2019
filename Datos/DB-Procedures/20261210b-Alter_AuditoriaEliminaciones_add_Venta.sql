-- Eliminar ventas (2026-12-10, ver docs/DECISIONS.md "Eliminar ventas"): "Registros eliminados" suma el modulo VENTA.
-- Espejo SQL Server de DatosPostgres/DB-Migrations/20261210b-Alter_auditoriaeliminaciones_add_venta.sql.
-- Idempotente y aditivo: solo rehace la restriccion de modulo. Sin sintaxis posterior a SQL Server 2008 (corre en
-- ServidorSM / San Lorenzo). Se ejecuta sobre la base activa (sqlcmd -d SuperCerdo). Correr ANTES de desplegar el codigo
-- (sin esto, eliminar una venta falla y no borra nada).
-- Requiere 20261022-Create_AuditoriaEliminaciones.sql y 20261208-Create_EgresosCaja_Atencion.sql aplicados.

IF OBJECT_ID('dbo.AuditoriaEliminaciones', 'U') IS NULL
BEGIN
    RAISERROR('Base equivocada o falta 20261022-Create_AuditoriaEliminaciones.sql: no se modifico nada. Correr con sqlcmd -d <base>.', 16, 1);
    SET NOEXEC ON;
END
GO

IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = 'CK_AuditoriaEliminaciones_modulo'
             AND parent_object_id = OBJECT_ID('dbo.AuditoriaEliminaciones')
             AND definition NOT LIKE '%VENTA%')
BEGIN
    ALTER TABLE [dbo].[AuditoriaEliminaciones] DROP CONSTRAINT CK_AuditoriaEliminaciones_modulo;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = 'CK_AuditoriaEliminaciones_modulo'
                 AND parent_object_id = OBJECT_ID('dbo.AuditoriaEliminaciones'))
BEGIN
    ALTER TABLE [dbo].[AuditoriaEliminaciones] ADD CONSTRAINT CK_AuditoriaEliminaciones_modulo
        CHECK ([modulo] IN ('COMPRA', 'STOCK', 'MOVIMIENTO', 'EGRESO', 'VENTA'));
END
GO

-- Deja la sesion usable si la guarda salteo el script (SSMS conserva NOEXEC entre ejecuciones).
SET NOEXEC OFF
GO
