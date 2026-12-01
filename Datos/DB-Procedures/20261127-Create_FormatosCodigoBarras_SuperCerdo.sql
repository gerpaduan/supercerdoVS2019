-- Tabla FormatosCodigoBarras para las bases de una sola empresa (SuperCerdo: Servidor SM y San Lorenzo), 2026-11-27.
-- El script original (20260901-Create_FormatosCodigoBarras.sql) apunta a [CarniSys] y nunca se corrio en SuperCerdo.
-- Sin la tabla, el armado del catalogo del POS sin conexion falla ("Invalid object name 'FormatosCodigoBarras'") y
-- ninguna PC queda preparada. Mismo esquema que el original; queda vacia (los formatos de etiqueta de balanza se cargan
-- desde la pantalla de codigos de barra si hacen falta).
--
-- Aditivo e idempotente, compatible con SQL Server 2008, no requiere republicar la app. Correr sobre SuperCerdo
-- (sqlcmd -d SuperCerdo) con un usuario con permiso de DDL.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.FormatosCodigoBarras', 'U') IS NULL
BEGIN
    CREATE TABLE [dbo].[FormatosCodigoBarras]
    (
        [Id]                    INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        [IdEmpresa]             INT NOT NULL,
        [Nombre]                NVARCHAR(100) NOT NULL,
        [Prefijo]               SMALLINT NOT NULL,
        [LongitudTotal]         SMALLINT NOT NULL,
        [PosicionCodigo]        SMALLINT NOT NULL,
        [LongitudCodigo]        SMALLINT NOT NULL,
        [PosicionValor]         SMALLINT NOT NULL,
        [LongitudValor]         SMALLINT NOT NULL,
        [TipoValor]             NVARCHAR(20) NOT NULL,
        [CantidadDecimales]     SMALLINT NOT NULL CONSTRAINT DF_FormatosCodigoBarras_CantidadDecimales DEFAULT (0),
        [Activo]                BIT NOT NULL CONSTRAINT DF_FormatosCodigoBarras_Activo DEFAULT (1),
        [Prioridad]             INT NOT NULL CONSTRAINT DF_FormatosCodigoBarras_Prioridad DEFAULT (0),
        [CreadoUtc]             DATETIME2 NOT NULL,
        [IdUsuarioCreador]      INT NULL,
        [ModificadoUtc]         DATETIME2 NULL,
        [IdUsuarioModificador]  INT NULL,
        CONSTRAINT [UQ_FormatosCodigoBarras_Empresa_Prefijo] UNIQUE ([IdEmpresa], [Prefijo]),
        CONSTRAINT [CK_FormatosCodigoBarras_Prefijo] CHECK ([Prefijo] BETWEEN 20 AND 29),
        CONSTRAINT [CK_FormatosCodigoBarras_TipoValor] CHECK ([TipoValor] IN (N'Precio', N'Cantidad'))
    );
    PRINT 'FormatosCodigoBarras: tabla creada.';
END
ELSE
    PRINT 'FormatosCodigoBarras: la tabla ya existia, no se cambio nada.';
GO
