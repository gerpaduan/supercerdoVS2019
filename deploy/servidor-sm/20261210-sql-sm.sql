-- Servidor SM, 2026-12-10: lo que falta en la base antes de publicar el codigo (commit 888f56a6). Se aplica con
-- subir-y-publicar-sm.ps1 -ScriptSql <este archivo> (sqlcmd -b -d SuperCerdo). Junta, sin cambios, los dos scripts de
-- Datos/DB-Procedures (20261209 y 20261208). Antes saca un respaldo de la base en la carpeta de backups de la instancia.
BACKUP DATABASE [SuperCerdo] TO DISK = N'SuperCerdo-pre-20261210.bak' WITH COPY_ONLY, INIT, CHECKSUM;
GO
-- Tara de balanza por linea (2026-12-09, ver docs/DECISIONS.md "Taras de balanza"): la tara que tenia la balanza al pesar
-- cada linea en el POS de WebCore (NULL = sin tara, tipeada, de etiqueta o venta vieja). Bases SuperCerdo de SM y SL.
-- Los SP agregarLineaVenta / agregarLineaExpendio NO se tocan (el CarniSys de escritorio los sigue llamando igual): WebCore
-- inserta con el SP y despues completa taraKg con un UPDATE por id. Aditivo e idempotente.
-- ORDEN DE DEPLOY: correr ANTES de publicar el codigo de WebCore (si no, el UPDATE falla con "nombre de columna no valido").

IF COL_LENGTH('dbo.LineaVenta', 'taraKg') IS NULL
    ALTER TABLE dbo.LineaVenta ADD taraKg decimal(10,3) NULL;
GO

IF COL_LENGTH('dbo.LineaExpendio', 'taraKg') IS NULL
    ALTER TABLE dbo.LineaExpendio ADD taraKg decimal(10,3) NULL;
GO

GO
-- Egresos de caja: marca "Requiere atencion" por tipo, "atendido" por egreso, historial de cambios y eliminacion por
-- administradores (2026-12-08, ver docs/DECISIONS.md "Egresos de caja: atencion, historial y eliminacion").
-- Espejo SQL Server de DatosPostgres/DB-Migrations/20261208-Create_egresoscaja_atencion.sql.
-- Idempotente y aditivo: no toca columnas ni procedimientos de EgresosCaja / TiposEgresoCaja (WinForms y Web clasico
-- siguen igual). Sin sintaxis posterior a SQL Server 2008 (corre en ServidorSM / San Lorenzo). Se ejecuta sobre la base
-- activa (sqlcmd -d SuperCerdo). Correr ANTES de desplegar el codigo.
-- Requiere 20261022-Create_AuditoriaEliminaciones.sql aplicado.

IF OBJECT_ID('dbo.EgresosCaja', 'U') IS NULL
   OR OBJECT_ID('dbo.TiposEgresoCaja', 'U') IS NULL
   OR OBJECT_ID('dbo.AuditoriaEliminaciones', 'U') IS NULL
BEGIN
    RAISERROR('Base equivocada o falta 20261022-Create_AuditoriaEliminaciones.sql: no se modifico nada. Correr con sqlcmd -d <base>.', 16, 1);
    SET NOEXEC ON;
END
GO

-- Tipos que requieren atencion: la fila existe = lo requiere, para los egresos CARGADOS desde requiereDesde.
IF OBJECT_ID('dbo.TiposEgresoCajaAtencion', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[TiposEgresoCajaAtencion]
    (
        [idEmpresa]        INT NOT NULL,
        [idTipoEgresoCaja] INT NOT NULL,
        [requiereDesde]    DATETIME NOT NULL CONSTRAINT DF_TiposEgresoCajaAtencion_desde DEFAULT (GETDATE()),
        [idUsuario]        INT NOT NULL,
        CONSTRAINT PK_TiposEgresoCajaAtencion PRIMARY KEY ([idEmpresa], [idTipoEgresoCaja])
    );
END
GO

-- Egresos atendidos (una fila por egreso).
IF OBJECT_ID('dbo.EgresosCajaAtencion', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[EgresosCajaAtencion]
    (
        [idEmpresa]     INT NOT NULL,
        [idEgresoCaja]  INT NOT NULL,
        [fechaAtencion] DATETIME NOT NULL,
        [idUsuario]     INT NOT NULL,
        [marcado]       DATETIME NOT NULL CONSTRAINT DF_EgresosCajaAtencion_marcado DEFAULT (GETDATE()),
        [montoAtendido] FLOAT NOT NULL,
        CONSTRAINT PK_EgresosCajaAtencion PRIMARY KEY ([idEmpresa], [idEgresoCaja])
    );
END
GO

-- Historial append-only: sin FK al egreso, tiene que sobrevivir a su eliminacion.
IF OBJECT_ID('dbo.EgresosCajaHistorial', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[EgresosCajaHistorial]
    (
        [id]           INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [idEmpresa]    INT NOT NULL,
        [idEgresoCaja] INT NOT NULL,
        [accion]       VARCHAR(20) NOT NULL,
        [idUsuario]    INT NOT NULL,
        [fecha]        DATETIME NOT NULL CONSTRAINT DF_EgresosCajaHistorial_fecha DEFAULT (GETDATE()),
        [tipoEgreso]   NVARCHAR(100) NULL,
        [monto]        FLOAT NULL,
        [detalle]      NVARCHAR(MAX) NULL
    );
    CREATE INDEX IX_EgresosCajaHistorial_egreso ON [dbo].[EgresosCajaHistorial] ([idEmpresa], [idEgresoCaja]);
    CREATE INDEX IX_EgresosCajaHistorial_fecha ON [dbo].[EgresosCajaHistorial] ([idEmpresa], [fecha]);
END
GO

-- "Ver eliminados" suma el modulo EGRESO: se rehace la restriccion solo si todavia no lo admite.
IF EXISTS (SELECT 1 FROM sys.check_constraints
           WHERE name = 'CK_AuditoriaEliminaciones_modulo'
             AND parent_object_id = OBJECT_ID('dbo.AuditoriaEliminaciones')
             AND definition NOT LIKE '%EGRESO%')
BEGIN
    ALTER TABLE [dbo].[AuditoriaEliminaciones] DROP CONSTRAINT CK_AuditoriaEliminaciones_modulo;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints
               WHERE name = 'CK_AuditoriaEliminaciones_modulo'
                 AND parent_object_id = OBJECT_ID('dbo.AuditoriaEliminaciones'))
BEGIN
    ALTER TABLE [dbo].[AuditoriaEliminaciones] ADD CONSTRAINT CK_AuditoriaEliminaciones_modulo
        CHECK ([modulo] IN ('COMPRA', 'STOCK', 'MOVIMIENTO', 'EGRESO'));
END
GO

-- Deja la sesion usable si la guarda salteo el script (SSMS conserva NOEXEC entre ejecuciones).
SET NOEXEC OFF
GO
