-- Permiso "Puntos de expendio" por sector (2026-12-22, ver docs/DECISIONS.md "Permisos: Cuentas corrientes, Ventas y puntos
-- de expendio"). Correr conectado a la base con el rol carnisys_admin (dueno de las tablas), ANTES de desplegar el codigo
-- (VentaPg actualiza esta tabla al renombrar o eliminar un sector). Idempotente. No le da el permiso a nadie.
--
-- 1) Fila nueva del catalogo global `formularios` (sin idempresa, sin RLS). Texto sin tildes, como el resto del catalogo.
-- 2) Sectores elegidos por usuario: sin fila = todos los sectores (tambien los nuevos); con fila = solo los de la lista.
--    Los sectores se guardan por nombre porque la tabla `sectores` no tiene id (expendios.sector tambien guarda el nombre).

INSERT INTO formularios (idform, nombreform, descripcion, formconsulta, formedicion)
SELECT 9004, 'Puntos de expendio',
       'Permite registrar puntos de expendio y ver los expendios generados de los sectores elegidos en la ficha del usuario. '
       || 'No da acceso al historial de ventas ni al POS.',
       'formPuntosExpendio', NULL
WHERE NOT EXISTS (SELECT 1 FROM formularios WHERE idform = 9004);

CREATE TABLE IF NOT EXISTS usuariosectoresexpendio (
    idempresa  integer NOT NULL,
    idusuario  integer NOT NULL,
    sectores   text[]  NOT NULL,
    PRIMARY KEY (idempresa, idusuario)
);

ALTER TABLE usuariosectoresexpendio ENABLE ROW LEVEL SECURITY;
DROP POLICY IF EXISTS usuariosectoresexpendio_rls ON usuariosectoresexpendio;
CREATE POLICY usuariosectoresexpendio_rls ON usuariosectoresexpendio FOR ALL
    USING (current_setting('app.id_empresa', true) IS NOT NULL AND current_setting('app.id_empresa', true) <> ''
           AND idempresa = current_setting('app.id_empresa', true)::int)
    WITH CHECK (idempresa = current_setting('app.id_empresa', true)::int);

GRANT SELECT, INSERT, UPDATE, DELETE ON usuariosectoresexpendio TO carnisys_user, cs_admin_pg;

-- Reversion: DROP TABLE usuariosectoresexpendio; DELETE FROM permisosusuarios WHERE idform = 9004;
--            DELETE FROM formularios WHERE idform = 9004;
