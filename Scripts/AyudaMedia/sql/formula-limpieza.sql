-- Borra todo lo que dejo el video "formula" (datos de formula-datos-ejemplo.sql, lo creado en camara y el usuario 9101).
-- SOLO base de DESARROLLO (Postgres local), con el rol admin.
BEGIN;
SELECT set_config('app.id_empresa', '1', true);
CREATE TEMP TABLE prod ON COMMIT DROP AS SELECT idcorte FROM corte WHERE idempresa = 1 AND codigo BETWEEN 9911 AND 9917;
DELETE FROM ventaborradorevento WHERE idusuario = 9101 OR idborrador IN (SELECT id FROM ventaborrador WHERE idoperador = 9101 OR idusuariosesion = 9101);
DELETE FROM ventaborrador WHERE idoperador = 9101 OR idusuariosesion = 9101;
DELETE FROM borradorgenericoevento WHERE idusuario = 9101 OR idborrador IN (SELECT id FROM borradorgenerico WHERE idoperador = 9101 OR idusuariosesion = 9101);
DELETE FROM borradorgenerico WHERE idoperador = 9101 OR idusuariosesion = 9101;
DELETE FROM notificaciones WHERE mensaje ILIKE '%Martín Gómez%';
DELETE FROM posclaveunica WHERE idusuario = 9101 OR idusuariosync = 9101;
DELETE FROM loginubicacionlog WHERE idusuario = 9101;
DELETE FROM auditoriaformulas WHERE idusuario = 9101;
DELETE FROM lineaventa WHERE idventa IN (SELECT idventa FROM ventas WHERE idvendedor = 9101);
DELETE FROM ventas WHERE idvendedor = 9101;
DELETE FROM cierrecaja WHERE usuarioinicio = '9101';
DELETE FROM corteporembutido WHERE idembutido IN (SELECT idembutido FROM embutidos WHERE idcorte IN (SELECT idcorte FROM prod));
DELETE FROM embutidos WHERE idcorte IN (SELECT idcorte FROM prod);
DELETE FROM corteporformula WHERE idformula IN (SELECT idformula FROM formulas WHERE idembutido IN (SELECT idcorte FROM prod));
DELETE FROM formulas WHERE idembutido IN (SELECT idcorte FROM prod);
DELETE FROM corteporcompra WHERE idcompra = 9000011;
DELETE FROM compras WHERE idcompra = 9000011;
DELETE FROM corteproveedor WHERE idproveedor = 9000002;
DELETE FROM actualizacioncorte WHERE idcorte IN (SELECT idcorte FROM prod);
DELETE FROM cortepuntostocksucursal WHERE idcorte IN (SELECT idcorte FROM prod);
DELETE FROM corte WHERE idcorte IN (SELECT idcorte FROM prod);
DELETE FROM personas WHERE idpersona = 9000002;
DELETE FROM usuarios WHERE id = 9101;
COMMIT;
