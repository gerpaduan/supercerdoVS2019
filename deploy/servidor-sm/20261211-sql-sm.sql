-- Servidor SM, 2026-12-11: lo que falta en la base antes de publicar el codigo nuevo. Junta, sin cambios, los dos scripts
-- de Datos/DB-Procedures (20261210 y 20261210b). Antes saca un respaldo de la base en la carpeta de backups de la
-- instancia. En SM la cuenta del SSH no tiene acceso a la base: se corre aparte con un usuario de SQL
-- (sqlcmd -b -d SuperCerdo -i, o SSMS sobre SuperCerdo). Ver despliegue-y-publicacion.md, 2026-12-11.
BACKUP DATABASE [SuperCerdo] TO DISK = N'SuperCerdo-pre-20261211.bak' WITH COPY_ONLY, INIT, CHECKSUM;
GO
-- Tara de balanza por linea en las pantallas de carga (2026-12-10, ver docs/DECISIONS.md "Taras de balanza"): la tara que
-- tenia la balanza al pesar cada linea de un Movimiento, un Stock o un Elaborado desde WebCore (NULL = sin tara, tipeada o
-- linea vieja). Bases SuperCerdo de SM y SL. Los SP agregarCortePorMovimiento / agregarCortePorCompra /
-- agregarCortePorEmbutido NO se tocan (el CarniSys de escritorio los sigue llamando igual): WebCore inserta con el SP y
-- despues completa taraKg. Aditivo e idempotente.
-- ORDEN DE DEPLOY: correr ANTES de publicar el codigo de WebCore (sin la columna la tara no se guarda).

IF COL_LENGTH('dbo.CortePorMovimiento', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorMovimiento ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.CortePorCompra', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorCompra ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.CortePorEmbutido', 'taraKg') IS NULL
    ALTER TABLE dbo.CortePorEmbutido ADD taraKg decimal(10,3) NULL;
GO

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

-- Control: las cuatro lineas tienen que decir OK.
SELECT 'CortePorMovimiento.taraKg' AS control, CASE WHEN COL_LENGTH('dbo.CortePorMovimiento','taraKg') IS NULL THEN 'FALTA' ELSE 'OK' END AS estado
UNION ALL SELECT 'CortePorCompra.taraKg', CASE WHEN COL_LENGTH('dbo.CortePorCompra','taraKg') IS NULL THEN 'FALTA' ELSE 'OK' END
UNION ALL SELECT 'CortePorEmbutido.taraKg', CASE WHEN COL_LENGTH('dbo.CortePorEmbutido','taraKg') IS NULL THEN 'FALTA' ELSE 'OK' END
UNION ALL SELECT 'Registros eliminados: VENTA', CASE WHEN EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_AuditoriaEliminaciones_modulo' AND definition LIKE '%VENTA%') THEN 'OK' ELSE 'FALTA' END;
GO
