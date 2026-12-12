-- Servidor SM, 2026-12-12: lo que falta en la base antes de publicar el codigo nuevo. Junta, sin cambios, el script
-- Datos/DB-Procedures/20261212-Create_AuditoriaAutorizacionesRegistro.sql. Antes saca un respaldo de la base en la
-- carpeta de backups de la instancia. En SM la cuenta del SSH no tiene acceso a la base: se corre aparte con un usuario
-- de SQL (sqlcmd -b -d SuperCerdo -i, o SSMS sobre SuperCerdo). Ver despliegue-y-publicacion.md, 2026-12-12.
BACKUP DATABASE [SuperCerdo] TO DISK = N'SuperCerdo-pre-20261212.bak' WITH COPY_ONLY, INIT, CHECKSUM;
GO
-- Autorizacion de otro usuario al guardar Elaborados, Stock, Movimientos y Compras, para SQL Server. Espejo de
-- DatosPostgres/DB-Migrations/20261212-Create_auditoriaautorizacionesregistro.sql; ver docs/DECISIONS.md
-- "Autorizacion de otro usuario al guardar".
-- Idempotente y aditivo. Sin sintaxis posterior a SQL Server 2008 (corre en ServidorSM / San Lorenzo).
-- Se ejecuta sobre la base activa (sqlcmd -d SuperCerdo). Correr ANTES de desplegar el codigo: sin la tabla no se
-- puede autorizar (falla cerrado).

IF OBJECT_ID('dbo.AuditoriaAutorizacionesRegistro', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[AuditoriaAutorizacionesRegistro]
    (
        [id]                INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [idEmpresa]         INT NOT NULL,
        [modulo]            VARCHAR(12) NOT NULL,
        [accion]            VARCHAR(15) NOT NULL,
        [idRegistro]        INT NOT NULL CONSTRAINT DF_AuditoriaAutorizacionesRegistro_idRegistro DEFAULT (0),
        [fechaRegistro]     DATETIME NOT NULL,
        [permiso]           VARCHAR(60) NOT NULL,
        [idOperador]        INT NOT NULL,
        [idAutorizador]     INT NOT NULL,
        [idUsuarioSesion]   INT NOT NULL,
        [fechaAutorizacion] DATETIME NOT NULL CONSTRAINT DF_AuditoriaAutorizacionesRegistro_fecha DEFAULT (GETDATE()),
        [fechaGuardado]     DATETIME NULL,
        CONSTRAINT CK_AuditoriaAutorizacionesRegistro_modulo CHECK ([modulo] IN ('Elaborados', 'Stock', 'Movimientos', 'Compras')),
        CONSTRAINT CK_AuditoriaAutorizacionesRegistro_accion CHECK ([accion] IN ('Alta', 'Modificacion', 'Anulacion'))
    );
    CREATE INDEX IX_AuditoriaAutorizacionesRegistro_fecha ON [dbo].[AuditoriaAutorizacionesRegistro] ([idEmpresa], [fechaAutorizacion]);
    CREATE INDEX IX_AuditoriaAutorizacionesRegistro_registro ON [dbo].[AuditoriaAutorizacionesRegistro] ([idEmpresa], [modulo], [idRegistro]);
END
GO

-- Reversion: DROP TABLE [dbo].[AuditoriaAutorizacionesRegistro];

-- Control: la linea tiene que decir OK.
SELECT 'AuditoriaAutorizacionesRegistro' AS control, CASE WHEN OBJECT_ID('dbo.AuditoriaAutorizacionesRegistro','U') IS NULL THEN 'FALTA' ELSE 'OK' END AS estado;
GO
