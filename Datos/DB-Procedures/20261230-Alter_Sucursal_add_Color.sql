-- Color de la etiqueta de cada sucursal (2026-12-30, ver docs/DECISIONS.md "Color por sucursal"). Espeja
-- DatosPostgres/DB-Migrations/20261231b-Alter_sucursal_add_color.sql.
--
-- SIN linea USE: ejecutar sobre la base correcta (SM y San Lorenzo: SuperCerdo). Sirve en SQL Server 2008. Pedir aprobacion explicita por servidor.
--
-- Todo aditivo e idempotente: volver a correrlo no cambia los colores elegidos. El codigo nuevo funciona igual si todavia no se corrio (etiqueta neutra).
-- El sistema de escritorio no usa esta columna.
--
-- Sin indice unico, a diferencia de Postgres: un indice filtrado haria fallar cualquier UPDATE de Sucursal que llegue de un procedimiento creado con
-- QUOTED_IDENTIFIER OFF. Que no se repita lo controla Datos/Sucursal.cs (GuardarColor).

IF COL_LENGTH('dbo.Sucursal', 'color') IS NULL
BEGIN
    ALTER TABLE dbo.Sucursal ADD color VARCHAR(20) NULL;
END
GO

-- San Martin y San Lorenzo arrancan con el color que se aprobo en el mockup, si la empresa todavia no lo usa.
UPDATE s SET color = 'teal'
FROM dbo.Sucursal s
WHERE s.color IS NULL
  AND s.idSucursal = (SELECT MIN(x.idSucursal) FROM dbo.Sucursal x WHERE x.idEmpresa = s.idEmpresa AND x.sucursal LIKE 'San Mart%')
  AND NOT EXISTS (SELECT 1 FROM dbo.Sucursal x WHERE x.idEmpresa = s.idEmpresa AND x.color = 'teal');

UPDATE s SET color = 'violet'
FROM dbo.Sucursal s
WHERE s.color IS NULL
  AND s.idSucursal = (SELECT MIN(x.idSucursal) FROM dbo.Sucursal x WHERE x.idEmpresa = s.idEmpresa AND x.sucursal LIKE 'San Lorenzo%')
  AND NOT EXISTS (SELECT 1 FROM dbo.Sucursal x WHERE x.idEmpresa = s.idEmpresa AND x.color = 'violet');
GO

-- El resto: a cada sucursal sin color, el primero libre de su empresa. De la novena en adelante quedan sin color.
WITH paleta AS (
    SELECT 'teal' AS color, 1 AS orden UNION ALL SELECT 'violet', 2 UNION ALL SELECT 'blue', 3 UNION ALL SELECT 'fuchsia', 4
    UNION ALL SELECT 'cyan', 5 UNION ALL SELECT 'green', 6 UNION ALL SELECT 'brown', 7 UNION ALL SELECT 'olive', 8
),
faltan AS (
    SELECT idSucursal, idEmpresa, ROW_NUMBER() OVER (PARTITION BY idEmpresa ORDER BY idSucursal) AS n
    FROM dbo.Sucursal WHERE color IS NULL
),
libres AS (
    SELECT e.idEmpresa, p.color, ROW_NUMBER() OVER (PARTITION BY e.idEmpresa ORDER BY p.orden) AS n
    FROM (SELECT DISTINCT idEmpresa FROM faltan) e
    CROSS JOIN paleta p
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Sucursal x WHERE x.idEmpresa = e.idEmpresa AND x.color = p.color)
)
UPDATE s SET color = l.color
FROM dbo.Sucursal s
INNER JOIN faltan f ON f.idSucursal = s.idSucursal
INNER JOIN libres l ON l.idEmpresa = f.idEmpresa AND l.n = f.n;
GO

SELECT idSucursal, sucursal, idEmpresa, color FROM dbo.Sucursal ORDER BY idEmpresa, idSucursal;
GO
