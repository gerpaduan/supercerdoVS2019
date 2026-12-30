-- Color de la etiqueta de cada sucursal (2026-12-30, ver docs/DECISIONS.md "Color por sucursal"). Espeja
-- Datos/DB-Procedures/20261230-Alter_Sucursal_add_Color.sql.
--  - sucursal.color: codigo de Entidades.ColorSucursal; NULL = sin color (etiqueta neutra).
--  - No se repite dentro de una empresa (indice unico).
--  - Reparte un color libre a cada sucursal que no tenga; de la novena en adelante quedan sin color.
-- Aditiva e idempotente: volver a correrla no cambia los colores elegidos. El codigo nuevo funciona igual si todavia no se corrio.
-- Rol: carnisys_admin (dueno de la tabla). El indice queda cubierto por los permisos que ya tiene la tabla.

BEGIN;

ALTER TABLE sucursal ADD COLUMN IF NOT EXISTS color varchar(20);

-- sucursal tiene RLS por empresa: el reparto recorre todas.
CREATE UNIQUE INDEX IF NOT EXISTS ux_sucursal_empresa_color ON sucursal (idempresa, color) WHERE color IS NOT NULL;

-- San Martin y San Lorenzo arrancan con el color que se aprobo en el mockup, si la empresa todavia no lo usa.
UPDATE sucursal s SET color = 'teal'
WHERE s.color IS NULL
  AND s.idsucursal = (SELECT min(x.idsucursal) FROM sucursal x WHERE x.idempresa = s.idempresa AND x.sucursal ILIKE 'San Mart%')
  AND NOT EXISTS (SELECT 1 FROM sucursal x WHERE x.idempresa = s.idempresa AND x.color = 'teal');

UPDATE sucursal s SET color = 'violet'
WHERE s.color IS NULL
  AND s.idsucursal = (SELECT min(x.idsucursal) FROM sucursal x WHERE x.idempresa = s.idempresa AND x.sucursal ILIKE 'San Lorenzo%')
  AND NOT EXISTS (SELECT 1 FROM sucursal x WHERE x.idempresa = s.idempresa AND x.color = 'violet');

-- El resto: a cada sucursal sin color, el primero libre de su empresa.
WITH paleta(color, orden) AS (
    VALUES ('teal', 1), ('violet', 2), ('blue', 3), ('fuchsia', 4), ('cyan', 5), ('green', 6), ('brown', 7), ('olive', 8)
),
faltan AS (
    SELECT idsucursal, idempresa, row_number() OVER (PARTITION BY idempresa ORDER BY idsucursal) AS n
    FROM sucursal WHERE color IS NULL
),
libres AS (
    SELECT e.idempresa, p.color, row_number() OVER (PARTITION BY e.idempresa ORDER BY p.orden) AS n
    FROM (SELECT DISTINCT idempresa FROM faltan) e
    CROSS JOIN paleta p
    WHERE NOT EXISTS (SELECT 1 FROM sucursal x WHERE x.idempresa = e.idempresa AND x.color = p.color)
)
UPDATE sucursal s SET color = l.color
FROM faltan f JOIN libres l ON l.idempresa = f.idempresa AND l.n = f.n
WHERE s.idsucursal = f.idsucursal;

COMMIT;
