-- Repara los dos usuarios que quedaron sin empresa en San Lorenzo (docs/DECISIONS.md 2026-12-30 "El usuario se crea en el paso 1").
--   27 produccion: se le pone empresa, sucursal San Lorenzo y tipo produccion, y queda SIN permisos para darselos desde la ficha.
--   28 Prod (repetido): se borra, solo si ningun registro lo usa.
-- Con @Aplicar = 0 muestra como quedaria y deshace todo. Con @Aplicar = 1 guarda. Compatible con SQL Server 2008.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Aplicar bit;
SET @Aplicar = 0;

DECLARE @IdEmpresa int, @IdSucursal int, @IdProduccion int, @IdRepetido int;
SET @IdEmpresa = 1;
SET @IdSucursal = 1;
SET @IdProduccion = 27;
SET @IdRepetido = 28;

-- Tienen que ser exactamente los que se revisaron, todavia sin empresa: si algo cambio, no se toca nada.
IF NOT EXISTS (SELECT 1 FROM dbo.Usuarios WHERE id = @IdProduccion AND usuario = 'produccion' AND idEmpresa IS NULL)
   OR NOT EXISTS (SELECT 1 FROM dbo.Usuarios WHERE id = @IdRepetido AND usuario = 'Prod' AND idEmpresa IS NULL)
   OR NOT EXISTS (SELECT 1 FROM dbo.Sucursal WHERE idSucursal = @IdSucursal AND idEmpresa = @IdEmpresa)
BEGIN
    RAISERROR('Los usuarios o la sucursal no estan como se esperaba. No se cambio nada.', 16, 1);
    RETURN;
END

-- Registros cargados por el repetido, en todas las columnas que guardan un usuario (los ingresos al sistema no cuentan).
-- Una consulta corta por tabla y sin bloquear, para no frenar las ventas mientras corre.
DECLARE @tabla sysname, @condicion nvarchar(max), @sql nvarchar(max), @usado int;
DECLARE tablas CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.name,
           STUFF((SELECT N' OR ' + QUOTENAME(c.name) + N' = @id'
                  FROM sys.columns c
                  JOIN sys.types y ON y.user_type_id = c.user_type_id
                  WHERE c.object_id = t.object_id AND y.name = 'int'
                    AND (c.name LIKE 'idUsuario%' OR c.name IN ('creadoPor', 'modificadoPor', 'idVendedor', 'usuarioInicio', 'usuarioCierre'))
                  FOR XML PATH('')), 1, 4, N'')
    FROM sys.tables t
    WHERE t.schema_id = SCHEMA_ID('dbo') AND t.name NOT IN ('PermisosUsuarios', 'LoginUbicacionLog');

OPEN tablas;
FETCH NEXT FROM tablas INTO @tabla, @condicion;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @condicion IS NOT NULL
    BEGIN
        SET @usado = 0;
        SET @sql = N'IF EXISTS (SELECT 1 FROM dbo.' + QUOTENAME(@tabla) + N' WITH (NOLOCK) WHERE ' + @condicion + N') SET @usado = 1';
        EXEC sp_executesql @sql, N'@id int, @usado int OUTPUT', @id = @IdRepetido, @usado = @usado OUTPUT;
        IF @usado = 1
        BEGIN
            RAISERROR('El usuario repetido ya tiene registros en la tabla %s. No se cambio nada.', 16, 1, @tabla);
            RETURN;
        END
    END
    FETCH NEXT FROM tablas INTO @tabla, @condicion;
END
CLOSE tablas;
DEALLOCATE tablas;

BEGIN TRAN;

UPDATE dbo.Usuarios
SET idEmpresa = @IdEmpresa, idSucursalUser = @IdSucursal, esUsuarioProduccion = 1
WHERE id = @IdProduccion;

UPDATE dbo.PermisosUsuarios
SET diasPermitidosVer = -1, diasPermitidosEditar = -1, soloRegistrosPropios = 1
WHERE idUsuario = @IdProduccion;

DELETE FROM dbo.PermisosUsuarios WHERE idUsuario = @IdRepetido;
DELETE FROM dbo.Usuarios WHERE id = @IdRepetido;

SELECT u.id, u.usuario, u.activo, u.idEmpresa, u.idSucursalUser, u.esUsuarioProduccion,
       (SELECT COUNT(*) FROM dbo.PermisosUsuarios p WHERE p.idUsuario = u.id AND (p.diasPermitidosVer <> -1 OR p.diasPermitidosEditar <> -1)) AS permisosConAcceso
FROM dbo.Usuarios u
WHERE u.id IN (@IdProduccion, @IdRepetido) OR u.idEmpresa IS NULL;

IF @Aplicar = 1
BEGIN
    COMMIT;
    PRINT 'GUARDADO.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT 'SIMULACION: no se guardo nada. Para guardar, poner @Aplicar = 1.';
END
